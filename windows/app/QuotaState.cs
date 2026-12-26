using System;
using System.Collections.Generic;
using System.Linq;

namespace CodexRing;

// Window support survives empty snapshots and errors. Values never do.
internal sealed class QuotaState
{
    readonly Dictionary<string,bool> fiveHours = new();
    readonly Dictionary<int,DateTimeOffset> deadlines = new();
    string activePool = "";
    DateTimeOffset lastRequest;

    public void Requested(DateTimeOffset now) => lastRequest = now;

    public void Observe(Snapshot data, string choice)
    {
        foreach (var (key, windows) in data.Pools)
            if (windows.Length != 0) fiveHours[key] = windows.Any(q => q.Minutes == 300);

        var pool = data.Resolve(choice);
        if (pool.Length == 0) return;
        if (pool != activePool)
        {
            activePool = pool;
            deadlines.Clear();
        }
        // A transient omission after rollover must not cancel the one retry.
        foreach (var row in data.Select(choice))
        {
            if (row.Used == null) continue;
            if (row.Reset is {} reset) deadlines[row.Minutes] = reset;
            else deadlines.Remove(row.Minutes);
        }
    }

    public bool HasHours(Snapshot data, string choice)
    {
        string key = data.Resolve(choice);
        return fiveHours.GetValueOrDefault(key.Length > 0 ? key : activePool);
    }

    public bool Due(DateTimeOffset now) => deadlines.Values.Any(reset =>
        lastRequest < reset && reset <= now ||
        lastRequest < reset.AddSeconds(15) && reset.AddSeconds(15) <= now);

    public static bool Stale(DateTimeOffset fetched, DateTimeOffset now) =>
        fetched != default && (now - fetched).TotalSeconds is > 300 or < -60;

    public static Quota[] Slots(Quota[] raw, bool hours, bool invalid, DateTimeOffset now)
    {
        Quota Slot(int minutes)
        {
            var q = raw.FirstOrDefault(q => q.Minutes == minutes);
            if (q == null || invalid) return new(minutes,null,null);
            return q.Reset <= now ? q with { Used = null } : q;
        }
        return hours ? [Slot(10080),Slot(300)] : [Slot(10080)];
    }

    public static Quota[] Visible(Quota[] slots, bool week, bool hours) =>
        slots.Length == 1 || !hours ? [slots[0]] : week ? slots : [slots[1]];

    public static Quota? Center(Quota[] selected, int preference, int days, DateTimeOffset now)
    {
        if (selected.Length == 1 || preference != 2)
        {
            var fixedSlot = preference == 1 ? selected[^1] : selected[0];
            return fixedSlot.Used.HasValue ? fixedSlot : null;
        }
        return selected.Where(q => q.Used.HasValue)
            .OrderByDescending(q => q.Used >= 100)
            .ThenBy(q => Pace.Calculate(q,now,days)?.Exhaustion ?? DateTimeOffset.MaxValue)
            .ThenByDescending(q => q.Used).FirstOrDefault();
    }

    public static string Percent(double value, bool compact = false)
    {
        var rounded = Math.Round(value,MidpointRounding.AwayFromZero);
        if (compact) return rounded.ToString("0");
        return (Math.Abs(rounded - value) < .05 ? rounded.ToString("0") : value.ToString("0.0")) + "%";
    }
}
