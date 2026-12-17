using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace CodexRing;

public record Quota(int Minutes, double Used, DateTimeOffset? Reset)
{
    public static Quota[] Parse(JsonNode? result, string pool = "")
    {
        var bucket = result?["rateLimits"];
        if (result?["rateLimitsByLimitId"] is JsonNode limits)
        {
            var map = limits.AsObject();
            bucket = map[pool] ?? map["codex"] ?? map.OrderBy(x => x.Key, StringComparer.Ordinal).FirstOrDefault().Value;
        }

        var rows = new List<Quota>();
        foreach (var slot in new[] { "primary", "secondary" })
        {
            if (bucket?[slot] is not JsonObject window ||
                window["windowDurationMins"] is not JsonValue duration ||
                !duration.TryGetValue<double>(out var minutes) || minutes is not (300 or 10080) ||
                window["usedPercent"] is not JsonValue percent ||
                !percent.TryGetValue<double>(out var used) || !double.IsFinite(used)) continue;

            DateTimeOffset? reset = null;
            if (window["resetsAt"] is JsonValue time && time.TryGetValue<double>(out var epoch)
                && epoch is > 0 and < 253402300800)
                reset = DateTimeOffset.FromUnixTimeSeconds((long)epoch);
            rows.Add(new((int)minutes, Math.Clamp(used, 0, 100), reset));
        }
        return rows.DistinctBy(q => q.Minutes).OrderByDescending(q => q.Minutes).ToArray();
    }
}

public record Snapshot(Dictionary<string, Quota[]> Pools, string Email, string Plan, int Count, DateTimeOffset[] Cards)
{
    public static Snapshot Empty => new(new(), "", "", 0, []);
    public Quota[] Select(string key) => Pools.GetValueOrDefault(key) ?? Pools.GetValueOrDefault("codex")
        ?? Pools.OrderBy(x => x.Key, StringComparer.Ordinal).FirstOrDefault().Value ?? [];

    public static Snapshot Parse(JsonNode? response, JsonNode? account)
    {
        var pools = new Dictionary<string, Quota[]>();
        if (response?["rateLimitsByLimitId"] is JsonObject map)
        {
            foreach (var pair in map)
                if (pair.Value is JsonObject && Quota.Parse(response, pair.Key) is { Length: > 0 } rows)
                    pools[pair.Key] = rows;
        }
        else if (Quota.Parse(response) is { Length: > 0 } rows) pools["codex"] = rows;

        var cards = response?["rateLimitResetCredits"];
        var dates = new List<DateTimeOffset>();
        int count = 0;
        if (cards?["credits"] is JsonArray credits)
            foreach (var card in credits.OfType<JsonObject>())
            {
                if (card["status"]?.ToString() != "available") continue;
                count++;
                if (long.TryParse(card["expiresAt"]?.ToString(), out var epoch) && epoch is > 0 and < 253402300800)
                    dates.Add(DateTimeOffset.FromUnixTimeSeconds(epoch));
            }
        if (int.TryParse(cards?["availableCount"]?.ToString(), out var total) && total >= 0) count = total;
        string email = account?["email"]?.ToString().Trim() ?? "";
        if (email.Length > 320 || email.Any(char.IsControl)) email = "";
        return new(pools, email, account?["planType"]?.ToString().ToLowerInvariant() ?? "",
            count, dates.Order().ToArray());
    }
}

public record Pace(double Elapsed, DateTimeOffset? Exhaustion)
{
    public static Pace? Calculate(Quota q, DateTimeOffset now, int workDays)
    {
        if (q.Reset is not { } end || end <= now) return null;
        var start = end.AddMinutes(-q.Minutes);
        if (now <= start) return null;
        int days = q.Minutes == 300 || workDays < 4 ? 7 : workDays;
        var parts = new List<(DateTimeOffset From, DateTimeOffset To)>();
        for (var at = start; at < end;)
        {
            DateTimeOffset next = at.LocalDateTime.Date.AddDays(1);
            if (next > end) next = end;
            if (((int)at.LocalDateTime.DayOfWeek + 6) % 7 < days) parts.Add((at, next));
            at = next;
        }
        double total = parts.Sum(t => (t.To - t.From).TotalMinutes);
        double passed = parts.Sum(t => Math.Clamp((now - t.From).TotalMinutes, 0, (t.To - t.From).TotalMinutes));
        if (total <= 0) return null;
        double target = q.Used > 0 && passed >= 1 ? passed * 100 / q.Used : double.PositiveInfinity;
        if (target < total)
            foreach (var (from, to) in parts)
            {
                if (target <= (to - from).TotalMinutes) return new(passed / total, from.AddMinutes(target));
                target -= (to - from).TotalMinutes;
            }
        return new(passed / total, null);
    }
}
