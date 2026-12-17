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
Console.WriteLine("Quota checks passed");
if (args.Contains("--live"))
{
    var live = await AppServer.Fetch(default);
    Console.WriteLine("Live windows (minutes): " + string.Join(", ", live.Select(q => q.Minutes)));
    Check(live.Length > 0);
}
