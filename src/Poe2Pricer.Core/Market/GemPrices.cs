using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Poe2Pricer.Core.Market;

// The skill gems of the remnant list: a row "Skill Level 20: Skyfall" or "Support: Healing
// Runes" (Chinese client: "技能等級 20：天墜", "輔助：治癒符文") gives that gem, at that level,
// with its sockets — an item the trade site sells, but poe.ninja lists no cut gems. So the
// site is asked, one gem after the other in the background (TradeClient keeps to the site's
// limit, shared with the tooltip prices, and keeps an answer for ten minutes); the list shows
// "…" until the answer is in. Version counts the answers: a list labelled before the last one
// came is labelled again (RemnantGameWindow.Open.Glance).
// The question: the gem by its English name, at least the row's level, not corrupted,
// Instant Buyout, cheapest first.
public sealed partial class GemPrices(ITradePrices trade, Action<string>? log = null)
{
    // A question the site was not asked (its limit, a failure) is tried again this often, after
    // the wait the answer names (at most MaxRetryWait).
    private const int Attempts = 4;
    private static readonly TimeSpan MaxRetryWait = TimeSpan.FromSeconds(30);

    private readonly Action<string> log = log ?? (_ => { });
    private readonly object gate = new();
    private readonly Dictionary<string, Task<TradeAnswer>> asked = [];
    private int version;

    public int Version => Volatile.Read(ref version);

    // The gem a row names: its English name and level (null: a support gem, shown without
    // one); null when the row names no gem, or a Chinese name not known.
    public static (string Name, int? Level)? Parse(string text, string language)
    {
        string t = text.Trim();
        string? name = null;
        int? level = null;
        if (SkillRow().Match(t) is { Success: true } skill)
            (name, level) = (skill.Groups[2].Value, int.Parse(skill.Groups[1].Value));
        else if (SupportRow().Match(t) is { Success: true } support)
            name = support.Groups[1].Value;
        if (name is null)
            return null;
        name = name.Trim();
        if (language == GameLanguage.Chinese || name.Any(c => c > 0x2E80))
            name = ChineseNames.GemEnglish(name);
        return string.IsNullOrWhiteSpace(name) ? null : (name, level);
    }

    // The row's gem: (false, price) once the site answered (price null: no listing, or the site
    // not asked after all attempts); (true, null) while it is asked. null: the row names no gem.
    public (bool Pending, TradePrice? Price)? For(string rowText, string language, string league)
    {
        if (Parse(rowText, language) is not { } gem)
            return null;
        string key = league + "\n" + gem.Name + "\n" + gem.Level;
        Task<TradeAnswer> task;
        lock (gate)
        {
            if (!asked.TryGetValue(key, out task!) || task.IsCompleted && Stale(task.Result))
                asked[key] = task = AskAsync(gem.Name, gem.Level, league);
        }
        if (!task.IsCompleted)
            return (true, null);
        return (false, task.IsCompletedSuccessfully ? task.Result.Price : null);
    }

    // Kept ten minutes, as TradeClient keeps it: then asked again; not asked after all
    // attempts: asked again when the list is labelled next.
    private static bool Stale(TradeAnswer answer) =>
        !answer.Asked || answer.Price is { } p && DateTimeOffset.UtcNow - p.At >= TradeClient.CacheFor;

    public static JsonObject Query(string name, int? level)
    {
        var misc = new JsonObject { ["corrupted"] = new JsonObject { ["option"] = "false" } };
        if (level is { } l)
            misc["gem_level"] = new JsonObject { ["min"] = l };
        return new JsonObject
        {
            ["query"] = new JsonObject
            {
                ["status"] = new JsonObject { ["option"] = TradeClient.InstantBuyout },
                ["type"] = name,
                ["filters"] = new JsonObject { ["misc_filters"] = new JsonObject { ["filters"] = misc } },
            },
            ["sort"] = new JsonObject { ["price"] = "asc" },
        };
    }

    private async Task<TradeAnswer> AskAsync(string name, int? level, string league)
    {
        await Task.Yield();
        TradeAnswer answer = TradeAnswer.NoListing;
        try
        {
            for (int i = 0; i < Attempts; i++)
            {
                answer = await trade.PriceAsync(Query(name, level), league);
                if (answer.Asked)
                    break;
                var wait = answer.RetryIn > MaxRetryWait || answer.RetryIn <= TimeSpan.Zero ? MaxRetryWait : answer.RetryIn;
                await Task.Delay(wait);
            }
            log(answer.Price is { } p
                ? $"gem price: {name} {level}: {p.Divine:0.####} div, {p.Listings} listings"
                : $"gem price: {name} {level}: {(answer.Asked ? "no listing" : "not asked (" + answer.Why + ")")}");
        }
        catch (Exception e)
        {
            log($"gem price: {name} {level}: {e.Message}");
        }
        finally
        {
            Interlocked.Increment(ref version);
        }
        return answer;
    }

    [GeneratedRegex(@"^(?:skill\s*level|技能等級)\s*(\d{1,2})\s*[:：;]\s*(\S.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex SkillRow();

    [GeneratedRegex(@"^(?:support|輔助)\s*[:：;]\s*(\S.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex SupportRow();
}
