using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace CodexRing;

public record Quota(int Minutes, double? Used, DateTimeOffset? Reset)
{
    public static Quota[] Parse(JsonNode? result, string pool = "")
    {
        var bucket = result?["rateLimits"];
        if (result?["rateLimitsByLimitId"] is JsonNode limits)
        {
            if (limits is not JsonObject map) return [];
            bucket = pool != "" ? map[Snapshot.Normalize(pool)]
                : map["codex"] ?? map.OrderBy(x => x.Key, StringComparer.Ordinal).FirstOrDefault().Value;
        }

        if (bucket is not JsonObject) return [];
        var rows = new List<Quota>();
        foreach (var slot in new[] { "primary", "secondary" })
        {
            if (bucket?[slot] is not JsonObject window ||
                window["windowDurationMins"] is not JsonValue duration ||
                !duration.TryGetValue<double>(out var minutes) || minutes is not (300 or 10080)) continue;

            double? used = window["usedPercent"] is JsonValue percent &&
                percent.TryGetValue<double>(out var number) && double.IsFinite(number)
                ? Math.Clamp(number,0,100) : null;

            DateTimeOffset? reset = null;
            if (window["resetsAt"] is JsonValue time && time.TryGetValue<double>(out var epoch)
                && epoch is > 0 and < 253402300800)
                reset = DateTimeOffset.FromUnixTimeSeconds((long)epoch);
            rows.Add(new((int)minutes, used, reset));
        }
        return rows.DistinctBy(q => q.Minutes).OrderByDescending(q => q.Minutes).ToArray();
    }
}

public record Snapshot(Dictionary<string, Quota[]> Pools, string Email, string Plan, int Count, DateTimeOffset[] Cards)
{
    public static Snapshot Empty => new(new(), "", "", 0, []);
    public bool CountKnown { get; init; } = true;
    public int MissingDates { get; init; }
    public Dictionary<string,string> Labels { get; } = new();
    public static string Normalize(string key) =>
        key.EndsWith("/primary",StringComparison.Ordinal) || key.EndsWith("/secondary",StringComparison.Ordinal)
            ? key[..key.LastIndexOf('/')] : key;
    public string Resolve(string key) => key != "" ? Normalize(key) :
        Pools.ContainsKey("codex") ? "codex" : Pools.Keys.Order(StringComparer.Ordinal).FirstOrDefault() ?? "";
    public Quota[] Select(string key) => Pools.GetValueOrDefault(Resolve(key)) ?? [];

    public static Snapshot Parse(JsonNode? response, JsonNode? account)
    {
        var pools = new Dictionary<string, Quota[]>();
        if (response?["rateLimitsByLimitId"] is JsonObject map)
        {
            foreach (var pair in map)
                if (pair.Value is JsonObject && Quota.Parse(response, pair.Key) is { Length: > 0 } rows)
                    pools[pair.Key] = rows;
        }
        else if (Quota.Parse(response) is { Length: > 0 } rows)
            pools[response?["rateLimits"]?["limitId"]?.ToString() ?? "codex"] = rows;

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
        int missing = count - dates.Count;
        bool known = cards?["availableCount"] is JsonValue counter && counter.TryGetValue<int>(out var total) &&
            total is >= 0 and < 1000000000;
        if (known) count = cards!["availableCount"]!.GetValue<int>();
        if (account?["type"]?.ToString() != "chatgpt") account = null;
        string email = account?["email"] is JsonValue value && value.TryGetValue<string>(out var emailText)
            ? emailText.Trim() : "";
        if (email.Length > 320 || email.Any(char.IsControl)) email = "";
        var plan = account?["planType"]?.ToString().ToLowerInvariant();
        if (plan is not ("free" or "go" or "plus" or "pro" or "prolite" or "promax" or "team" or
            "business" or "self_serve_business_prolite")) plan = null;
        var result = new Snapshot(pools,email,plan ?? "",count,dates.ToArray()) { CountKnown = known, MissingDates = missing };
        foreach (var key in pools.Keys)
        {
            var label = (response?["rateLimitsByLimitId"]?[key] ?? response?["rateLimits"])?["limitName"]?.ToString();
            result.Labels[key] = string.IsNullOrWhiteSpace(label) ? key : label;
        }
        return result;
    }
}

public record Pace(double Elapsed, DateTimeOffset? Exhaustion)
{
    public static Pace? Calculate(Quota q, DateTimeOffset now, int workDays, TimeZoneInfo? zone = null)
    {
        if (q.Used is not (>= 0 and < 100) || q.Reset is not { } end || end <= now ||
            end - now > TimeSpan.FromMinutes(q.Minutes)) return null;
        var start = end.AddMinutes(-q.Minutes);
        if (now <= start) return null;
        int days = q.Minutes == 10080 && workDays is >= 4 and <= 6 ? workDays : 7;
        zone ??= TimeZoneInfo.Local;
        var parts = new List<(DateTimeOffset From, DateTimeOffset To)>();
        for (var at = start; at < end;)
        {
            var local = TimeZoneInfo.ConvertTime(at,zone);
            var next = end;
            if (days < 7)
            {
                var midnight = local.Date.AddDays(1);
                while (zone.IsInvalidTime(midnight)) midnight = midnight.AddMinutes(1);
                var boundary = new DateTimeOffset(midnight,zone.GetUtcOffset(midnight));
                if (boundary <= at) return null;
                if (boundary < end) next = boundary;
            }
            if (((int)local.DayOfWeek + 6) % 7 < days) parts.Add((at,next));
            at = next;
        }
        double total = parts.Sum(t => (t.To - t.From).TotalMinutes);
        double passed = parts.Sum(t => Math.Clamp((now - t.From).TotalMinutes, 0, (t.To - t.From).TotalMinutes));
        if (total <= 0 || passed / total < 0.03) return null;
        double target = q.Used > 0 ? passed * 100 / q.Used.Value : double.PositiveInfinity;
        if (target < total)
            foreach (var (from, to) in parts)
            {
                if (target <= (to - from).TotalMinutes) return new(passed / total, from.AddMinutes(target));
                target -= (to - from).TotalMinutes;
            }
        return new(passed / total, null);
    }
}
