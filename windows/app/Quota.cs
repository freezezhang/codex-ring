using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace CodexRing;

public record Quota(int Minutes, double Used, DateTimeOffset? Reset)
{
    public static Quota[] Parse(JsonNode? result)
    {
        var bucket = result?["rateLimits"];
        if (result?["rateLimitsByLimitId"] is JsonNode limits)
        {
            var map = limits.AsObject();
            bucket = map["codex"] ?? map.OrderBy(x => x.Key, StringComparer.Ordinal).FirstOrDefault().Value;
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
