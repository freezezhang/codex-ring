using System;
using System.Linq;
using System.Text.Json.Nodes;
using CodexRing;
using System.Collections.Generic;

if (args.FirstOrDefault() == "app-server")
{
    await FakeServer.Serve(args[1]);
    return;
}

static Quota[] Parse(string json) => Quota.Parse(JsonNode.Parse(json));
static void Check(bool condition)
{
    if (!condition) throw new Exception("Unexpected quota");
}

var rows = Parse("""
    {"rateLimitsByLimitId":{"other":{},"codex":{
      "primary":{"windowDurationMins":300,"usedPercent":-4},
      "secondary":{"windowDurationMins":10080,"usedPercent":73.5,"resetsAt":1900000000}
    }}}
    """);
Check(rows.Length == 2 && rows[0] == new Quota(10080, 73.5, DateTimeOffset.FromUnixTimeSeconds(1900000000)));
Check(rows[1] == new Quota(300, 0, null));
Check(Parse("""{"rateLimits":{"primary":{"windowDurationMins":300,"usedPercent":120}}}""").Single().Used == 100);
Check(Parse("""{"rateLimits":{"primary":{"windowDurationMins":60,"usedPercent":10}}}""").Length == 0);
var failures = new List<string>();
void Expect(string name, bool condition)
{
    if (!condition) failures.Add(name);
}
Expect("Q02 null usage retains window", Parse("""{"rateLimits":{"primary":{"windowDurationMins":300,"usedPercent":null}}}""") is [{ Minutes: 300 }]);
var now = DateTimeOffset.UtcNow;
var pace = Pace.Calculate(new Quota(300, 50, now.AddMinutes(240)), now, 7);
Check(pace != null && Math.Abs(pace.Elapsed-.2) < .001 && pace.Exhaustion == now.AddMinutes(60));
Check(Pace.Calculate(new Quota(300, 25, now), now, 5) == null);
Check(Pace.Calculate(new Quota(10080, 0, now.AddDays(3)), now, 4)?.Exhaustion == null);
var account = Snapshot.Parse(JsonNode.Parse("""
    {"rateLimitsByLimitId":{"other":{"primary":{"windowDurationMins":300,"usedPercent":11}},
    "codex":{"secondary":{"windowDurationMins":10080,"usedPercent":33}}},
    "rateLimitResetCredits":{"availableCount":1,"credits":[{"status":"available","expiresAt":1900000000},{"status":"expired","expiresAt":1800000000}]}}
    """), JsonNode.Parse("""{"type":"chatgpt","email":"demo@example.com","planType":"Pro"}"""));
Check(account.Plan == "pro" && account.Cards.Length == 1 && account.Count == 1);
Check(account.Select("other").Single().Used == 11 && account.Select("").Single().Used == 33);
Check(Snapshot.Empty.Select("").Length == 0);
Expect("Q01 selected pool missing", account.Select("missing").Length == 0);
Expect("T01 early pace", Pace.Calculate(new(300,10,now.AddMinutes(298)),now,7) == null);
Expect("T01 below 3%", Pace.Calculate(new(300,10,now.AddMinutes(291).AddSeconds(1)),now,7) == null);
Expect("T01 exactly 3%", Pace.Calculate(new(300,10,now.AddMinutes(291)),now,7) != null);
Expect("T02 exhausted", Pace.Calculate(new(300,100,now.AddMinutes(200)),now,7) == null);
var state = new QuotaState();
var reset = now.AddMinutes(2);
var windows = new Snapshot(new() { ["codex"]=[new(10080,38,now.AddDays(2)),new(300,77,reset)],
    ["other"]=[new(10080,4,null)] },"","",0,[]);
state.Observe(windows,"");
Expect("Q01 legacy pool id", windows.Select("other/primary").Single().Used == 4);
Expect("Q02 null preserves reset", Parse("""{"rateLimits":{"secondary":{"windowDurationMins":300,"resetsAt":1900000000}}}""")
    is [{ Used:null, Reset:not null }]);
Expect("Q04 per pool capability", state.HasHours(windows,"") && !state.HasHours(windows,"other"));
state.Observe(Snapshot.Empty,"");
Expect("Q04 survives failure", state.HasHours(Snapshot.Empty,""));
var slots = QuotaState.Slots(windows.Select(""),true,false,reset);
Expect("Q03 expiry retains positions", slots is [{Used:38},{Used:null}] &&
    QuotaState.Center(slots,1,7,reset) == null && QuotaState.Center(slots,2,7,reset)?.Minutes == 10080);
Expect("Q03 five hours only", QuotaState.Visible(slots,false,true) is [{Minutes:300,Used:null}]);
Expect("Q07 earlier exhaustion", QuotaState.Center([new(10080,80,now.AddDays(3)),new(300,50,now.AddHours(4))],2,7,now)?.Minutes == 300);
Expect("Q07 depleted first", QuotaState.Center([new(10080,100,null),new(300,99,now.AddHours(4))],2,7,now)?.Minutes == 10080);
Expect("F01 time bounds", !QuotaState.Stale(now.AddSeconds(-300),now) && QuotaState.Stale(now.AddSeconds(-301),now) &&
    !QuotaState.Stale(now.AddSeconds(60),now) && QuotaState.Stale(now.AddSeconds(61),now));
Expect("F01 no stale numbers", QuotaState.Slots(windows.Select(""),true,true,now).All(q => q.Used == null));
state.Requested(now);
Expect("F02 due only at deadline", !state.Due(reset.AddTicks(-1)) && state.Due(reset));
state.Requested(reset);
state.Observe(new(new() {["codex"]=[windows.Select("")[0]]},"","",0,[]),"");
Expect("F02 missing window retry", !state.Due(reset.AddSeconds(14)) && state.Due(reset.AddSeconds(15)));
state.Requested(reset.AddSeconds(15));
Expect("F02 no second retry", !state.Due(reset.AddSeconds(50)));
state.Requested(reset);
state.Observe(new(new() {["codex"]=[new(300,0,reset.AddHours(5))]},"","",0,[]),"");
Expect("F02 cancel on new window", !state.Due(reset.AddSeconds(15)));
state.Observe(windows,"other");
Expect("F02 cancel on pool change", !state.Due(reset.AddDays(4)));
using (var net = new Connectivity())
{
    var old = net.Token;
    Expect("F03 cancel on disconnect", net.SetOffline(true) && old.IsCancellationRequested && !net.SetOffline(true));
    Expect("F03 reconnect once", net.SetOffline(false) && !net.SetOffline(false) && !net.Token.IsCancellationRequested && old.IsCancellationRequested);
}
Expect("U05 precision", QuotaState.Percent(26.5) == 26.5.ToString("0.0")+"%" && QuotaState.Percent(26.5,true) == "27");
Expect("U05 integer endpoints",QuotaState.Percent(0) == "0%" && QuotaState.Percent(100) == "100%" &&
    QuotaState.Percent(0.01) == "0%" && QuotaState.Percent(99.95,true) == "100");
Expect("Q06 explicit empty map",Parse("""{"rateLimitsByLimitId":{},"rateLimits":{"primary":{"windowDurationMins":300,"usedPercent":10}}}""").Length == 0);
Expect("Q06 null map",Parse("""{"rateLimitsByLimitId":null,"rateLimits":{"primary":{"windowDurationMins":300,"usedPercent":10}}}""")
    is [{Minutes:300,Used:10}]);
Expect("Q06 fractional duration",Parse("""{"rateLimits":{"primary":{"windowDurationMins":300.2,"usedPercent":2}}}""").Length == 0);
var labeled = Snapshot.Parse(JsonNode.Parse("""{"rateLimitsByLimitId":{"alpha":{"limitName":"Premium","secondary":{"windowDurationMins":300,"usedPercent":50}}}}"""),null);
Expect("Q05 label and legacy alias",labeled.Labels["alpha"] == "Premium" && labeled.Select("alpha/secondary").Single().Used == 50);
Expect("Q07 unknown never selected",QuotaState.Center([new(10080,0,null),new(300,null,null)],2,7,now)?.Minutes == 10080);
Expect("Q07 earlier by 100 ms",QuotaState.Center([new(10080,60,now.AddMinutes(10080-180)),new(300,50,now.AddMinutes(180).AddMilliseconds(100))],2,7,now)?.Minutes == 300);
Expect("T02 invalid reset",Pace.Calculate(new(300,50,null),now,7) == null && Pace.Calculate(new(300,80,now.AddMinutes(301)),now,7) == null);
Expect("T02 balanced to reset",Pace.Calculate(new(300,20,now.AddMinutes(240)),now,7) is { Exhaustion:null });
var unknown = Snapshot.Parse(JsonNode.Parse("""{"rateLimitResetCredits":{"credits":[{"status":"available"},{"status":"used","expiresAt":1900000000}]}}"""),null);
Expect("T06 unknown total",!unknown.CountKnown && unknown.MissingDates == 1 && unknown.Cards.Length == 0);
var credits = Snapshot.Parse(JsonNode.Parse("""{"rateLimitResetCredits":{"availableCount":4,"credits":[{"status":"available","expiresAt":1900000000},{"status":"available","expiresAt":1800000000},{"status":"available"}]}}"""),null);
Expect("T06 partial credit details",credits.CountKnown && credits.Count == 4 && credits.MissingDates == 1 && credits.Cards.Length == 2 && credits.Cards[0] > credits.Cards[1]);
Expect("T06 zero total",Snapshot.Parse(JsonNode.Parse("""{"rateLimitResetCredits":{"availableCount":0,"credits":[{"status":"available"}]}}"""),null) is {CountKnown:true,Count:0});
Expect("B08 non-chatgpt",Snapshot.Parse(null,JsonNode.Parse("""{"type":"apiKey","planType":"pro","email":"demo@example.com"}""")) is { Plan:"", Email:"" });
Expect("B08 unknown plan",Snapshot.Parse(null,JsonNode.Parse("""{"type":"chatgpt","planType":"newplan"}""")).Plan == "");
await ParityTests.Run(Expect);
await FakeServer.Test(Expect);
if (failures.Count > 0) { Console.Error.WriteLine(string.Join("\n",failures)); Environment.ExitCode = 1; return; }
using (var key = System.Security.Cryptography.ECDsa.Create())
{
    var pub = key.ExportSubjectPublicKeyInfoPem();
    var digest = System.Security.Cryptography.SHA256.HashData("fixture"u8);
    var signature = key.SignData(Updates.Manifest("v1",digest),System.Security.Cryptography.HashAlgorithmName.SHA256);
    Check(Updates.Verify(pub,"v1",digest,signature));
    Check(!Updates.Verify(pub,"v2",digest,signature));
    digest[0] ^= 1;
    Check(!Updates.Verify(pub,"v1",digest,signature));
}
Console.WriteLine("Quota, billing, reminder, process and signature checks passed");
if (args.Contains("--live"))
{
    var snapshot = await AppServer.FetchAccount(default);
    var live = (await AppServer.Fetch(default)).Select("");
    Console.WriteLine($"Account present: {snapshot.Email.Length > 0}, plan present: {snapshot.Plan.Length > 0}");
    Console.WriteLine("Live windows (minutes): " + string.Join(", ", live.Select(q => q.Minutes)));
    Check(live.Length > 0);
}
