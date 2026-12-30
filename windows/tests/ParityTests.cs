using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CodexRing;

static class ParityTests
{
    sealed class Unavailable : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,
            System.Threading.CancellationToken token) => Task.FromResult(new System.Net.Http.HttpResponseMessage(
                System.Net.HttpStatusCode.ServiceUnavailable));
    }

    sealed class Limited(string tag,bool package,bool signed) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,System.Threading.CancellationToken token)
        {
            var result=new HttpResponseMessage(HttpStatusCode.Found);
            var uri=request.RequestUri!;
            if (uri.Host=="api.github.com")
            {
                result.StatusCode=HttpStatusCode.Forbidden;
                result.Headers.Add("X-RateLimit-Remaining","0");
            }
            else if (uri.AbsoluteUri=="https://github.com/freezezhang/codex-ring/releases/latest")
                result.Headers.Location=new Uri("https://github.com/freezezhang/codex-ring/releases/tag/"+tag);
            else if (request.Method==HttpMethod.Head &&
                uri.AbsolutePath.StartsWith("/freezezhang/codex-ring/releases/download/v1.2.4/CodexRing-1.2.4-Windows-x64.exe"))
            {
                if (package && (signed || !uri.AbsolutePath.EndsWith(".sig")))
                    result.Headers.Location=new Uri("https://release-assets.githubusercontent.com/download");
                else result.StatusCode=HttpStatusCode.NotFound;
            }
            else throw new InvalidOperationException("Unexpected network request");
            return Task.FromResult(result);
        }
    }

    public static async Task Run(Action<string,bool> expect)
    {
        Environment.SetEnvironmentVariable("CODExRING_TEST_SENTINEL", "only-for-child-test");
        var launch = AppServer.StartInfo("codex.exe");
        expect("F06 restricted environment", !launch.Environment.ContainsKey("CODExRING_TEST_SENTINEL")
            && !launch.Environment.ContainsKey("OPENAI_API_KEY") && launch.WorkingDirectory == Path.GetTempPath());
        Environment.SetEnvironmentVariable("CODExRING_TEST_SENTINEL", null);

        var now = DateTimeOffset.Parse("2026-12-08T00:00:00Z");
        var period = BillingPeriod.At(now,BillingPeriod.DefaultDay,TimeZoneInfo.Utc);
        expect("B01 default cycle",period.Start == now && period.End == now.AddMonths(1));
        var before = BillingPeriod.At(now.AddSeconds(-1),7,TimeZoneInfo.Utc);
        expect("B02 rollover", before.End == now && !before.Current(now.AddMinutes(-1),now));
        expect("B02 freshness",period.Current(now,now.AddSeconds(899)) && !period.Current(now,now.AddSeconds(900)));
        var feb = BillingPeriod.At(DateTimeOffset.Parse("2024-02-29T01:00:00Z"),31,TimeZoneInfo.Utc);
        expect("B10 short month", feb.Start == DateTimeOffset.Parse("2024-02-01T00:00:00Z") &&
            feb.End == DateTimeOffset.Parse("2024-03-01T00:00:00Z"));
        expect("B10 current UTC day", CostPages.QueryEnd(now.AddSeconds(-1).ToOffset(TimeSpan.FromHours(8))) == now &&
            CostPages.QueryEnd(now) == now.AddDays(1));
        var ny = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var march = BillingPeriod.At(DateTimeOffset.Parse("2026-03-15T10:00:00Z"),7,ny);
        expect("B10 DST", march.Start.Hour == 0 && march.End.Hour == 0 && march.Start.Offset != march.End.Offset);
        var sat = DateTimeOffset.Parse("2026-03-07T00:00:00-05:00");
        var sun = DateTimeOffset.Parse("2026-03-08T12:00:00-04:00");
        var sample = new Quota(10080,80,sat.AddDays(4));
        Pace? At(DateTimeOffset time,int days) => Pace.Calculate(sample,time,days,ny);
        expect("T03 DST weekend", At(sat,5) == At(sun,5) &&
            At(sat,5)?.Exhaustion == DateTimeOffset.Parse("2026-03-09T18:00:00-04:00"));
        expect("T03 4/5/6 days",Math.Abs(At(sun,4)!.Elapsed-48d/97)<1e-9 &&
            Math.Abs(At(sun,5)!.Elapsed-72d/121)<1e-9 && Math.Abs(At(sun,6)!.Elapsed-96d/145)<1e-9);
        expect("T03 midnight",At(sat.AddSeconds(-1),5)!.Elapsed < At(sat,5)!.Elapsed &&
            At(sat,7)==At(sat,0) && At(sat,7)!.Elapsed<At(sun,7)!.Elapsed);
        expect("T03 short cycle",Pace.Calculate(new(300,50,sun.AddHours(4)),sun,4,ny)?.Exhaustion == sun.AddHours(1));
        const string first = """
            {"data":[{"results":[{"object":"organization.costs.result","amount":{"value":12.50,"currency":"usd"}}]}],"has_more":true,"next_page":"p2"}
            """;
        const string empty = """{"data":[],"has_more":false}""";
        var final = first.Replace("true","false");
        Task<decimal> Pages(params string[] pages)
        {
            int count = 0;
            return CostPages.Read(cursor => Task.FromResult(JsonNode.Parse(pages[count++])),default);
        }
        expect("B03 valid empty", await Pages(empty) == 0);
        expect("B03 complete", await Pages(first,final) == 25m);
        foreach (string bad in new[] { """{"data":[]}""","{}",first,first.Replace("p2",""),
            final.Replace("usd","eur"),final.Replace("organization.costs.result","other"),final.Replace("12.50","null") })
        {
            try { await Pages(first,bad); expect("B03 invalid data accepted",false); }
            catch (Exception error) when (error is InvalidDataException or EndOfStreamException) { }
        }
        var hundred = Enumerable.Range(0,100).Select(i => first.Replace("p2",i.ToString())).ToArray();
        try { await Pages(hundred); expect("B03 runaway pages",false); } catch (EndOfStreamException) { }
        hundred[99] = final;
        expect("B03 page 100",await Pages(hundred) == 1250m);

        var installed=new Version(1,2,3);
        var asset="CodexRing-1.2.4-Windows-x64.exe";
        Updates.Release? Candidate(string name,string tag="v1.2.4",bool preview=false)
        {
            var item = new JsonObject { ["tag_name"]=tag, ["prerelease"]=preview,
                ["assets"]=new JsonArray(new JsonObject { ["name"]=name },new JsonObject { ["name"]=name+".sig" }) };
            return Updates.Candidate(item,installed);
        }
        expect("R01 target package",Candidate(asset) is {Signed:true} && Candidate(asset,preview:true)==null &&
            Candidate(asset.Replace("x64","arm64"))==null && Candidate("CodexRing.dmg")==null &&
            Candidate("CodexRing-1.2.3-Windows-x64.exe","v1.2.3")==null &&
            Candidate("CodexRing-1.1.1-Windows-x64.exe","v1.1.1")==null);
        var signed = Candidate(asset)!;
        expect("R02 install policy", Updates.ShouldInstall(signed,true,true,true) &&
            !Updates.ShouldInstall(null,true,true,true) && !Updates.ShouldInstall(signed,false,true,true) &&
            !Updates.ShouldInstall(signed,true,false,true) && !Updates.ShouldInstall(signed,true,true,false) &&
            !Updates.ShouldInstall(signed with { Signed=false },true,true,true));
        expect("R02 installed names", Updates.AppFilename("CodexRing.exe") && Updates.AppFilename(asset) &&
            !Updates.AppFilename("dotnet.exe") && !Updates.AppFilename("CodexRing-test-Windows-x64.exe"));
        var machineRoot=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var legacyRoot=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        expect("R02 legacy machine install", Updates.MachineInstall(Path.Combine(legacyRoot,"CodexRing","CodexRing.exe")));
        expect("R02 Program Files install", Updates.MachineInstall(System.IO.Path.Combine(machineRoot,"CodexRing","CodexRing.exe")) &&
            !Updates.MachineInstall(System.IO.Path.Combine(machineRoot,"Other","CodexRing.exe")) &&
            !Updates.MachineInstall(System.IO.Path.Combine(machineRoot,"CodexRing",asset)) &&
            !Updates.MachineInstall("CodexRing.exe") && !Updates.MachineInstall(null));
        async Task<Updates.Release?> LimitedLatest(string tag,bool package=true,bool signed=true)
        {
            using var client=new HttpClient(new Limited(tag,package,signed));
            return await Updates.Latest(client,installed,default);
        }
        expect("R01 rate limit fallback", await LimitedLatest("v1.2.4") is { Signed:true } &&
            await LimitedLatest("v1.2.4",true,false) is {Signed:false} && await LimitedLatest("v1.2.4",false)==null &&
            await LimitedLatest("v1.2.3")==null);
        try { await LimitedLatest("v1.2.4-beta"); expect("R01 invalid redirect",false); }
        catch (HttpRequestException) { }
        using var failed = new System.Net.Http.HttpClient(new Unavailable());
        try { await Updates.Latest(failed,installed,default); expect("R01 server failure",false); }
        catch (System.Net.Http.HttpRequestException) { }
        var engine = new Reminders();
        bool Recovery(int from, int to, int gap, int delta)
        {
            engine.Reset();
            engine.Recovered("a",new(300,from,now.AddHours(2)),now);
            return engine.Recovered("a",new(300,to,now.AddHours(2).AddSeconds(delta)),now.AddSeconds(gap));
        }
        expect("N01 jitter",!Recovery(90,89,60,120));
        expect("N01 boundary",!Recovery(90,80,60,60) && Recovery(90,80,600,61));
        expect("N01 601s gap",!Recovery(90,0,601,120));
        expect("N01 depleted",Recovery(100,99,60,0) && Recovery(15,1,60,0));
        expect("N01 switch",!engine.Recovered("b",new(300,0,now.AddHours(3)),now.AddMinutes(3)));
        expect("N04 thresholds",Reminders.Level(10)==10 && Reminders.Level(5)==5 && Reminders.Level(1)==1 && Reminders.Level(11)==null);
        var receipts = new Dictionary<string,string>();
        expect("N04 duplicate",Reminders.Once(receipts,"a",now) && !Reminders.Once(receipts,"a",now));
        Reminders.Prune(receipts,now.AddDays(35));
        expect("N04 prune",receipts.Count == 0);
        var all = new Reminders.Options(true,true,true,true,60,3,7);
        Reminders.Result Sample(double left,int seconds,DateTimeOffset? end = null,Reminders.Options? config = null,
            string pool = "a",DateTimeOffset[]? cards = null)
        {
            var t = now.AddSeconds(seconds);
            return engine.Evaluate(receipts,pool,[new(300,100-left,end)],cards ?? [],t,t,config ?? all);
        }
        engine.Reset();
        expect("N02 no reset",Sample(9,0).Notices.Count == 1 && Sample(9,1).Notices.Count == 0 &&
            Sample(4,2).Notices.Count == 1 && Sample(1,3).Notices.Count == 1);
        expect("N02 missing reset restored",!Sample(12,4,now.AddHours(1)).Recovered);
        foreach (int lead in new[] { 15,30,60,120 })
        {
            receipts.Clear();
            engine.Reset();
            var config = all with { Lead = lead };
            var notices = Sample(5,0,now.AddHours(4),config).Notices;
            expect("N03 both "+lead,notices.Select(n=>n.Kind).SequenceEqual(["low","prediction"]));
            expect("N03 no repeats",Sample(5,1,now.AddHours(4),config).Notices.Count == 0);
        }
        receipts.Clear();
        engine.Reset();
        expect("N03 no warmup",Sample(5,0,now.AddMinutes(299),all with { Low=false }).Notices.Count == 0);
        expect("N03 depleted",Sample(0,1,now.AddHours(2)).Notices.All(n=>n.Kind!="prediction"));
        receipts.Clear();
        engine.Reset();
        expect("N04 jump",Sample(12,0).Notices.Count == 0 && Sample(1,1).Notices.Count == 1 && receipts.Count == 3);
        engine.Reset();
        expect("N04 restart",Sample(5,2).Notices.Count == 0 && Sample(5,2,pool:"b").Notices.Count == 1);
        var cards = new[] {now,now.AddSeconds(-1),now.AddDays(1),now.AddDays(1),now.AddDays(30)};
        receipts.Clear();
        engine.Reset();
        expect("N05 expiry",Sample(90,0,cards:cards).Notices is [{ Kind:"card" }] &&
            Sample(90,1,config:all with { CardLead=30 },cards:cards).Notices is [{ Kind:"card" }]);
        receipts.Clear();
        engine.Reset();
        var off = new Reminders.Options(false,false,false,false,60,3,7);
        engine.Evaluate(receipts,"a",[new(300,100,null),new(10080,100,null)],[],now,now,off);
        var result = engine.Evaluate(receipts,"a",[new(300,0,null),new(10080,0,null)],[],now.AddSeconds(5),now.AddSeconds(5),off);
        expect("N07 two recoveries one celebration",result.Notices.Count == 0 && result.Recovered && receipts.Count==2);
    }
}
