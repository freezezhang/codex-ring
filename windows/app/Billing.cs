using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace CodexRing;

internal readonly record struct BillingPeriod(DateTimeOffset Start, DateTimeOffset End)
{
    public const int DefaultDay = 7;
    public static BillingPeriod At(DateTimeOffset now, int day, TimeZoneInfo region)
    {
        var date = TimeZoneInfo.ConvertTime(now, region);
        var month = new DateTime(date.Year,date.Month,1);
        DateTimeOffset Boundary(DateTime first)
        {
            // Count from the day after renewal, clamping short months before advancing.
            int renewalDay = Math.Clamp(day,1,DateTime.DaysInMonth(first.Year,first.Month));
            var local = first.AddDays(renewalDay);
            return new(local,region.GetUtcOffset(local));
        }
        var current = Boundary(month);
        return now < current ? new(Boundary(month.AddMonths(-1)),current)
                             : new(current,Boundary(month.AddMonths(1)));
    }

    public bool Current(DateTimeOffset fetched, DateTimeOffset now) =>
        now >= Start && now < End && fetched >= Start && now >= fetched && (now-fetched).TotalSeconds < 900;
}

internal static class CostPages
{
    // A cutoff within today's UTC bucket excludes its reported costs.
    public static DateTimeOffset QueryEnd(DateTimeOffset now) =>
        new DateTimeOffset(now.UtcDateTime.Date.AddDays(1));

    // Publish only after an explicit final page. Never present a partial sum as a bill.
    public static async Task<decimal> Read(Func<string?,Task<JsonNode?>> load, CancellationToken token)
    {
        decimal total = 0;
        string? cursor = null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int page = 0; page < 100; page++)
        {
            token.ThrowIfCancellationRequested();
            var response = await load(cursor);
            token.ThrowIfCancellationRequested();
            if (response is not JsonObject json || json["data"] is not JsonArray buckets ||
                json["has_more"] is not JsonValue flag || !flag.TryGetValue<bool>(out var more))
                throw new InvalidDataException();
            foreach (var bucket in buckets)
            {
                if (bucket is not JsonObject item || item["results"] is not JsonArray results)
                    throw new InvalidDataException();
                foreach (var result in results)
                {
                    if (result is not JsonObject obj || obj["object"]?.ToString() != "organization.costs.result" ||
                        obj["amount"] is not JsonObject amount ||
                        !string.Equals(amount["currency"]?.ToString(),"usd",StringComparison.OrdinalIgnoreCase) ||
                        amount["value"] is not JsonValue value || !value.TryGetValue<decimal>(out var number))
                        throw new InvalidDataException();
                    total += number;
                }
            }
            if (!more) return total;
            if (json["next_page"] is not JsonValue next || !next.TryGetValue<string>(out cursor) ||
                string.IsNullOrWhiteSpace(cursor) || !seen.Add(cursor)) throw new EndOfStreamException();
        }
        throw new EndOfStreamException();
    }
}
