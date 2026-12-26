using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CodexRing;

static class ParityTests
{
    public static async Task Run(Action<string,bool> expect)
    {
        Environment.SetEnvironmentVariable("CODExRING_TEST_SENTINEL", "only-for-child-test");
        var launch = AppServer.StartInfo("codex.exe");
        expect("F06 restricted environment", !launch.Environment.ContainsKey("CODExRING_TEST_SENTINEL")
            && !launch.Environment.ContainsKey("OPENAI_API_KEY") && launch.WorkingDirectory == Path.GetTempPath());
        Environment.SetEnvironmentVariable("CODExRING_TEST_SENTINEL", null);

        var now = DateTimeOffset.Parse("2026-12-07T00:00:00Z");
        var period = BillingPeriod.At(now,BillingPeriod.DefaultDay,TimeZoneInfo.Utc);
        expect("B01 default cycle",period.Start == now && period.End == now.AddMonths(1));
        var before = BillingPeriod.At(now.AddSeconds(-1),7,TimeZoneInfo.Utc);
        expect("B02 rollover", before.End == now && !before.Current(now.AddMinutes(-1),now));
        expect("B02 freshness",period.Current(now,now.AddSeconds(899)) && !period.Current(now,now.AddSeconds(900)));
        var feb = BillingPeriod.At(DateTimeOffset.Parse("2024-02-29T01:00:00Z"),31,TimeZoneInfo.Utc);
        expect("B10 short month", feb.Start.Day == 29 && feb.End.Day == 31);
        var ny = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var march = BillingPeriod.At(DateTimeOffset.Parse("2026-03-15T10:00:00Z"),7,ny);
        expect("B10 DST", march.Start.Hour == 0 && march.End.Hour == 0 && march.Start.Offset != march.End.Offset);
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
    }
}
