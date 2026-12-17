using System;
using System.Linq;
using System.Text.Json.Nodes;
using CodexRing;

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
Check(Parse("""{"rateLimits":{"primary":{"windowDurationMins":300,"usedPercent":null}}}""").Length == 0);
var now = DateTimeOffset.UtcNow;
var pace = Pace.Calculate(new Quota(300, 50, now.AddMinutes(240)), now, 7);
Check(pace != null && Math.Abs(pace.Elapsed-.2) < .001 && pace.Exhaustion == now.AddMinutes(60));
Check(Pace.Calculate(new Quota(300, 25, now), now, 5) == null);
Check(Pace.Calculate(new Quota(10080, 0, now.AddDays(3)), now, 4)?.Exhaustion == null);
var account = Snapshot.Parse(JsonNode.Parse("""
    {"rateLimitsByLimitId":{"other":{"primary":{"windowDurationMins":300,"usedPercent":11}},
    "codex":{"secondary":{"windowDurationMins":10080,"usedPercent":33}}},
    "rateLimitResetCredits":{"availableCount":1,"credits":[{"status":"available","expiresAt":1900000000},{"status":"expired","expiresAt":1800000000}]}}
    """), JsonNode.Parse("""{"email":"demo@example.com","planType":"Pro"}"""));
Check(account.Plan == "pro" && account.Cards.Length == 1 && account.Count == 1);
Check(account.Select("other").Single().Used == 11 && account.Select("").Single().Used == 33);
Check(Snapshot.Empty.Select("").Length == 0);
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
Console.WriteLine("Quota and signature checks passed");
if (args.Contains("--live"))
{
    var snapshot = await AppServer.Fetch(default);
    var live = snapshot.Select("");
    Console.WriteLine($"Account present: {snapshot.Email.Length > 0}, plan present: {snapshot.Plan.Length > 0}");
    Console.WriteLine("Live windows (minutes): " + string.Join(", ", live.Select(q => q.Minutes)));
    Check(live.Length > 0);
}
