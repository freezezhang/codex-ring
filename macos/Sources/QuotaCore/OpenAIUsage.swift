import Foundation

public struct OpenAIUsageConfiguration:Codable,Equatable {
    public var enabled=false
    public var projectID=""
    public var subscriptionDay=7
    public var manualBudget:Double?
    private enum CodingKeys:String,CodingKey {
        case enabled,projectID,manualBudget
        // Retain the user's selected day across upgrades, without storing the offset.
        case subscriptionDay = "cycleStartDay"
    }
    public init() {}
    public func expectedAmount(plan:CodexAccountPlan?)->Double? {
        if let manualBudget { return manualBudget.isFinite && manualBudget>0 ? manualBudget:nil }
        return plan?.expectedAPICredits
    }
}

public struct OpenAIUsageSnapshot:Equatable {
    public let spent:Double
    public let budget:Double?
    public let manualBudget:Bool
    public let fetchedAt:Date
    public let periodStart:Date
    public let periodEnd:Date
    public var budgetNotice:String? { budget == nil ? L10n.string("api.budgetMissing"):nil }
    public var usedPercent:Double? { budget.flatMap { $0>0 ? max(0,spent)/$0*100:nil } }
    public init(spent:Double,budget:Double?,manualBudget:Bool,fetchedAt:Date,periodStart:Date,periodEnd:Date) {
        self.spent=spent;self.budget=budget;self.manualBudget=manualBudget;self.fetchedAt=fetchedAt
        self.periodStart=periodStart;self.periodEnd=periodEnd
    }
    public func isCurrent(at now:Date)->Bool { now>=periodStart && now<periodEnd && now.timeIntervalSince(fetchedAt)<900 }
    public func withExpectedAmount(_ amount:Double?,manual:Bool)->Self {
        Self(spent:spent,budget:amount,manualBudget:manual,fetchedAt:fetchedAt,periodStart:periodStart,periodEnd:periodEnd)
    }
    public static func money(_ value:Double)->String { String(format:"$%.2f",locale:Locale(identifier:"en_US_POSIX"),value) }
}

public enum OpenAIUsageError:Error,LocalizedError {
    case authorization,permission,rateLimited,server,invalidResponse,invalidProject,incomplete
    public var errorDescription:String? {
        switch self {
        case .authorization:return L10n.string("api.error.authorization")
        case .permission:return L10n.string("api.error.permission")
        case .rateLimited:return L10n.string("api.error.rateLimited")
        case .server:return L10n.string("api.error.server")
        case .invalidResponse:return L10n.string("api.error.invalidResponse")
        case .invalidProject:return L10n.string("api.error.invalidProject")
        case .incomplete:return L10n.string("api.error.incomplete")
        }
    }
}

public struct OpenAIUsageClient {
    public typealias Transport=(URLRequest) async throws -> (Data,HTTPURLResponse)
    private let transport:Transport
    public init(transport:@escaping Transport) { self.transport=transport }
    /// Estimate each grant boundary as the local day after the subscription anniversary.
    public static func period(at now:Date,subscriptionDay:Int,timeZone:TimeZone = .current)->DateInterval {
        var calendar=Calendar(identifier:.gregorian);calendar.timeZone=timeZone
        let month=calendar.dateInterval(of:.month,for:now)!.start
        let day=min(31,max(1,subscriptionDay))
        func boundary(_ first:Date)->Date {
            let last=calendar.range(of:.day,in:.month,for:first)!.count
            // From the first, advancing N days lands on the day after the Nth.
            // Clamp before advancing so a month-end renewal rolls into the next month.
            return calendar.date(byAdding:.day,value:min(day,last),to:first)!
        }
        let current=boundary(month)
        if now>=current {
            return DateInterval(start:current,end:boundary(calendar.date(byAdding:.month,value:1,to:month)!))
        }
        return DateInterval(start:boundary(calendar.date(byAdding:.month,value:-1,to:month)!),end:current)
    }
    public static func validProject(_ value:String)->Bool {
        value.isEmpty || (value.hasPrefix("proj_") && value.count>5 && value.unicodeScalars.allSatisfy { CharacterSet.alphanumerics.union(CharacterSet(charactersIn:"_-" )).contains($0) })
    }
    public func fetch(key:String,configuration:OpenAIUsageConfiguration,plan:CodexAccountPlan?=nil,now:Date=Date()) async throws -> OpenAIUsageSnapshot {
        guard Self.validProject(configuration.projectID) else { throw OpenAIUsageError.invalidProject }
        let period=Self.period(at:now,subscriptionDay:configuration.subscriptionDay)
        // Costs omits the current UTC bucket when end_time falls inside it.
        // Keep the exclusive upper bound fixed across all pages.
        var utc=Calendar(identifier:.gregorian)
        utc.timeZone=TimeZone(secondsFromGMT:0)!
        let queryEnd=utc.dateInterval(of:.day,for:now)!.end
        var total=0.0,cursor:String?
        var seen=Set<String>()
        for pageIndex in 0..<100 {
            try Task.checkCancellation()
            var query=[URLQueryItem(name:"start_time",value:String(Int(period.start.timeIntervalSince1970))),
                       URLQueryItem(name:"end_time",value:String(Int(queryEnd.timeIntervalSince1970))),
                       URLQueryItem(name:"bucket_width",value:"1d"),URLQueryItem(name:"limit",value:"31")]
            if !configuration.projectID.isEmpty { query.append(URLQueryItem(name:"project_ids",value:configuration.projectID)) }
            if let cursor { query.append(URLQueryItem(name:"page",value:cursor)) }
            let (bytes,response)=try await request("organization/costs",query:query,key:key)
            try validate(response.statusCode)
            let page:CostPage
            do { page=try JSONDecoder().decode(CostPage.self,from:bytes) } catch { throw OpenAIUsageError.invalidResponse }
            for bucket in page.data {
                for result in bucket.results {
                    guard result.object == "organization.costs.result",result.amount.currency.lowercased() == "usd",result.amount.value.isFinite else { throw OpenAIUsageError.invalidResponse }
                    total += result.amount.value
                }
            }
            if !page.has_more { break }
            guard let next=page.next_page,!next.isEmpty,seen.insert(next).inserted,pageIndex<99 else { throw OpenAIUsageError.incomplete }
            cursor=next
        }
        guard total.isFinite else { throw OpenAIUsageError.invalidResponse }
        let budget=configuration.expectedAmount(plan:plan)
        try Task.checkCancellation()
        return OpenAIUsageSnapshot(spent:total,budget:budget,manualBudget:configuration.manualBudget != nil,fetchedAt:now,periodStart:period.start,periodEnd:period.end)
    }
    private func request(_ path:String,query:[URLQueryItem]=[],key:String) async throws -> (Data,HTTPURLResponse) {
        var components=URLComponents(string:"https://api.openai.com/v1/"+path)!
        if !query.isEmpty { components.queryItems=query }
        var request=URLRequest(url:components.url!);request.timeoutInterval=30
        request.setValue("Bearer "+key,forHTTPHeaderField:"Authorization")
        request.setValue("application/json",forHTTPHeaderField:"Accept")
        return try await transport(request)
    }
    private func validate(_ status:Int)throws {
        switch status {
        case 200..<300:return
        case 401:throw OpenAIUsageError.authorization
        case 403:throw OpenAIUsageError.permission
        case 429:throw OpenAIUsageError.rateLimited
        case 500...599:throw OpenAIUsageError.server
        default:throw OpenAIUsageError.invalidResponse
        }
    }
    private struct CostPage:Decodable {
        let data:[Bucket];let has_more:Bool;let next_page:String?
        struct Bucket:Decodable { let results:[Cost] }
        struct Cost:Decodable { let object:String;let amount:Amount }
        struct Amount:Decodable { let value:Double;let currency:String }
    }
}
