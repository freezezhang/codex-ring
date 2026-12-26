using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexRing;

internal sealed class Reminders
{
    // Samples live only for the current session. Only sent-event receipts persist.
    readonly Dictionary<int,(DateTimeOffset At,Quota Value)> previous = new();
    string context = "";

    internal record Options(bool Low, bool Prediction, bool Restored, bool Cards, int Lead, int CardLead, int Days);
    internal record Notice(string Kind,int Minutes,double Value,DateTimeOffset? Date = null);
    internal record Result(List<Notice> Notices,bool Recovered,bool Changed);

    public Result Evaluate(Dictionary<string,string> history,string account,Quota[] rows,DateTimeOffset[] cards,
        DateTimeOffset fetched,DateTimeOffset now,Options options)
    {
        var notices = new List<Notice>();
        if (fetched == default || QuotaState.Stale(fetched,now)) return new(notices,false,false);
        int original = history.Count;
        Prune(history,now);
        bool changed = original != history.Count;
        bool Record(string key)
        {
            if (!Once(history,key,now)) return false;
            changed = true;
            return true;
        }
        bool recovered = false;
        foreach (var row in rows)
        {
            if (row.Used is not double used || row.Reset <= now ||
                context == account && previous.TryGetValue(row.Minutes,out var sample) && sample.At >= fetched) continue;
            string cycle = $"{account}/{row.Minutes}/" + (row.Reset?.ToUnixTimeSeconds().ToString() ?? "unknown");
            double left = 100-used;
            if (Recovered(account,row,fetched) && Record("restore/"+cycle))
            {
                recovered = true;
                if (options.Restored) notices.Add(new("restored",row.Minutes,left));
            }
            if (options.Low && Level(left) is int level && Record($"low/{cycle}/{level}"))
            {
                notices.Add(new("low",row.Minutes,left));
                foreach (int n in new[] { 5,10 }) if (n > level) Record($"low/{cycle}/{n}");
            }
            if (options.Prediction && left > 0 && Pace.Calculate(row,now,options.Days)?.Exhaustion is {} due &&
                due > now && due <= now.AddMinutes(options.Lead) && Record("prediction/"+cycle))
                notices.Add(new("prediction",row.Minutes,Math.Max(1,Math.Ceiling((due-now).TotalMinutes))));
        }
        if (options.Cards)
            foreach (var card in cards.Where(t => t > now && t <= now.AddDays(options.CardLead)))
                if (Record($"card/{account}/{card.ToUnixTimeSeconds()}")) notices.Add(new("card",0,0,card));
        return new(notices,recovered,changed);
    }

    public void Reset() => previous.Clear();

    public bool Recovered(string account, Quota q, DateTimeOffset fetched)
    {
        if (context != account) { Reset(); context = account; }
        if (q.Used is not double used || q.Reset <= fetched) return false;
        bool known = previous.TryGetValue(q.Minutes,out var old);
        if (known && old.At >= fetched) return false;
        previous[q.Minutes] = (fetched,q);
        if (!known || fetched-old.At > TimeSpan.FromMinutes(10)) return false;
        bool advanced = q.Reset - old.Value.Reset > TimeSpan.FromSeconds(60);
        return old.Value.Used >= 100 && used < 100 ||
            old.Value.Used - used >= 10 && (advanced || used <= 1);
    }

    public static int? Level(double left) => left switch { <= 1 => 1, <= 5 => 5, <= 10 => 10, _ => null };

    public static bool Once(Dictionary<string,string> history, string key, DateTimeOffset now) =>
        history.TryAdd(key,now.ToUnixTimeSeconds().ToString());

    public static void Prune(Dictionary<string,string> history, DateTimeOffset now)
    {
        long cutoff = now.AddDays(-35).ToUnixTimeSeconds();
        foreach (var key in history.Keys.ToArray())
            if (!long.TryParse(history[key],out long time) || time <= cutoff) history.Remove(key);
    }
}
