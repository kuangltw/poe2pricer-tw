using System.Net.Http.Headers;
using System.Text.Json;

namespace Poe2Pricer.Core.Market;

// One of the trade site's limits per request kind (search, fetch), as its headers state it:
// rules of "max:period:penalty" (X-Rate-Limit-Ip), and the requests sent per period. Until the
// first answer the rule is one narrower than those seen on 20.10.2026 (search 5:10, fetch 12:4).
// The site counts per address, not per program. So, with a file, the count is kept there and
// shared: by a second program running beside this one (24.12.2026: eight pictures drawn at once
// with --render, each counting for itself, got the address blocked, the overlay's prices with
// it), and by the next start, which else began at nothing within a block still running. What
// others behind the address ask (a browser, another price checker) shows in the site's own
// count (X-Rate-Limit-Ip-State), taken over when it is higher.
// file: null keeps the count in this object only. A file that cannot be read or written costs
// the sharing, never the question.
public sealed class TradeLimit(string? file = null)
{
    // Rules: requests and seconds. Sent and BlockedUntil: UTC.
    private sealed record State(int[][] Rules, DateTimeOffset[] Sent, DateTimeOffset BlockedUntil);

    private static readonly State Start = new([[3, 10]], [], DateTimeOffset.MinValue);

    // A block or a request further ahead than this is a clock set back, not the site.
    private static readonly TimeSpan LongestBlock = TimeSpan.FromHours(1);

    private readonly Lock gate = new();
    private State state = Start;

    // null: waited (if need be) and counted, the request may go. A time: the limit would take
    // longer than maxWait to pass, the request is not to go; that long until it may.
    public async Task<TimeSpan?> WaitAsync(TimeProvider clock, TimeSpan maxWait, CancellationToken token)
    {
        var deadline = clock.GetUtcNow() + maxWait;
        while (true)
        {
            var now = clock.GetUtcNow();
            var due = now;
            Change(now, s =>
            {
                due = Due(s, now);
                return due > now ? s : s with { Sent = [.. s.Sent, now] };
            });
            if (due <= now)
                return null;
            if (due > deadline)
                return due - now;
            // Looked at again after the wait: another program may have taken the place.
            await Task.Delay(due - now, clock, token);
        }
    }

    // How long the site's own block (Retry-After) still lasts; none given: a short pause.
    // Without a Retry-After the short pause is a block of its own: the next question waits
    // for it too, not only the one refused (review before 1.2.0).
    public TimeSpan Blocked(TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        var until = now;
        Change(now, s =>
        {
            until = s.BlockedUntil > now ? s.BlockedUntil : now + TimeSpan.FromSeconds(10);
            return s with { BlockedUntil = until };
        });
        return until - now;
    }

    public void Learn(HttpResponseHeaders headers, TimeProvider clock)
    {
        var now = clock.GetUtcNow();
        var rules = Triples(headers, "X-Rate-Limit-Ip").Where(r => r[0] > 0 && r[1] > 0).Select(r => new[] { r[0], r[1] }).ToArray();
        // "used:period:seconds still blocked", one per rule.
        var used = Triples(headers, "X-Rate-Limit-Ip-State").Where(r => r[1] > 0).ToArray();
        Change(now, s =>
        {
            if (rules.Length > 0)
                s = s with { Rules = rules };
            var until = s.BlockedUntil;
            if (headers.RetryAfter?.Delta is { } delta && now + delta > until)
                until = now + delta;
            // Shortest period first: what is added for it counts for the longer ones as well. What
            // only a longer one counts lies before the shorter one, at its edge at the latest (the
            // site states 1:10:0,1:60:0,1:300:0,52:21600:0: 51 of the 52 are over 300 s old).
            var shorter = TimeSpan.Zero;
            foreach (var r in used.OrderBy(r => r[1]))
            {
                int known = s.Sent.Count(t => now - t < TimeSpan.FromSeconds(r[1]));
                if (r[0] > known)
                    s = s with { Sent = [.. s.Sent, .. Enumerable.Repeat(now - shorter, r[0] - known)] };
                shorter = TimeSpan.FromSeconds(r[1]);
                if (r.Length > 2 && r[2] > 0 && now + TimeSpan.FromSeconds(r[2]) is var end && end > until)
                    until = end;
            }
            return s with { BlockedUntil = until };
        });
    }

    private static IEnumerable<int[]> Triples(HttpResponseHeaders headers, string name)
    {
        if (!headers.TryGetValues(name, out var values))
            yield break;
        foreach (var rule in string.Join(",", values).Split(','))
        {
            var parts = rule.Split(':').Select(p => int.TryParse(p, out int n) ? n : -1).ToArray();
            if (parts.Length >= 2 && parts.All(n => n >= 0))
                yield return parts;
        }
    }

    // When the next request may go: after the block, and when within every rule's period
    // fewer than its maximum were sent (one in hand for what the site counted differently).
    private static DateTimeOffset Due(State s, DateTimeOffset now)
    {
        var due = s.BlockedUntil > now ? s.BlockedUntil : now;
        foreach (var rule in s.Rules)
        {
            var period = TimeSpan.FromSeconds(rule[1]);
            int most = Math.Max(1, rule[0] - 1);
            var within = s.Sent.Where(t => now - t < period).OrderBy(t => t).ToArray();
            if (within.Length >= most && within[^most] + period > due)
                due = within[^most] + period;
        }
        return due;
    }

    // What no rule counts any more goes, and what a clock set back left in the future.
    private static State Current(State s, DateTimeOffset now)
    {
        var longest = TimeSpan.FromSeconds(s.Rules.Max(r => r[1]));
        return s with
        {
            Sent = s.Sent.Where(t => now - t < longest && t <= now).ToArray(),
            BlockedUntil = s.BlockedUntil - now > LongestBlock ? now : s.BlockedUntil,
        };
    }

    // Read, changed and written as one step: the file stays locked meanwhile.
    private void Change(DateTimeOffset now, Func<State, State> change)
    {
        lock (gate)
        {
            using var shared = Open();
            if (shared is not null && Read(shared) is { } there)
                state = there;
            state = change(Current(state, now));
            if (shared is null)
                return;
            try
            {
                shared.SetLength(0);
                JsonSerializer.Serialize(shared, state);
                shared.Flush();
            }
            catch (IOException) { }
        }
    }

    private FileStream? Open()
    {
        if (file is null)
            return null;
        // Another program holds it for a millisecond or so.
        for (int i = 0; i < 20; i++)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
                return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                Thread.Sleep(10);
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }

    private static State? Read(FileStream shared)
    {
        try
        {
            var s = shared.Length == 0 ? null : JsonSerializer.Deserialize<State>(shared);
            return s is { Rules.Length: > 0, Sent: not null } && s.Rules.All(r => r is { Length: 2 } && r[0] > 0 && r[1] > 0) ? s : null;
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return null;
        }
        finally
        {
            shared.Position = 0;
        }
    }
}
