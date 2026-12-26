using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexRing;

internal sealed class Reminders
{
    // Samples live only for the current session. Only sent-event receipts persist.
    readonly Dictionary<int,(DateTimeOffset At,Quota Value)> previous = new();
    string context = "";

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
