using System.Text.Json;

namespace Poe2Pricer.Core;

// The Traditional Chinese wording of the waystone and tablet mod lines and of the kinds of
// tablets, as the Chinese client writes them: shown in the Waystones and Tablets tabs while
// the program window is set to 繁中. Display only — profiles, stash searches and trade queries
// keep the English text, so nothing saved depends on it. From data/names/zh-TW-ui.json
// (tools/zh_tw_ui_text.py), built into the program; read once, when first asked for.
public static class ChineseNames
{
    public const string Language = "zh-TW";

    // The window is set to Traditional Chinese.
    public static bool Shown => Texts.Language == Language;

    private static readonly Lazy<(Dictionary<string, string> Names, Dictionary<string, string> Lines)> Data = new(Load);

    // The Chinese name for an English one (a kind of tablet); null without one.
    public static string? Name(string english) => Data.Value.Names.GetValueOrDefault(english);

    // The Chinese wording of an English mod line ("#% increased Monster Damage"); null without one.
    public static string? Line(string english) => Data.Value.Lines.GetValueOrDefault(english);

    // Every Chinese wording of an English mod line: the game files hold several for some
    // ("增加#%經驗獲得", "增加#%地圖內所獲取的經驗量"), and the client shows one of them (the
    // tablet tooltip of 21.12.2026 the last). Tooltip lines are read against all of them, the
    // stash search asks for any. Empty without a wording.
    public static IReadOnlyList<string> Variants(string english) =>
        Variant.Value.TryGetValue(english, out var all) ? all : Line(english) is { } one ? [one] : [];

    private static readonly Lazy<Dictionary<string, string[]>> Variant = new(() =>
    {
        using var stream = typeof(ChineseNames).Assembly.GetManifestResourceStream("Names.zh-TW-ui.json");
        if (stream is null)
            return [];
        var root = JsonDocument.Parse(stream).RootElement;
        var variants = new Dictionary<string, string[]>();
        if (root.TryGetProperty("variants", out var all))
            foreach (var p in all.EnumerateObject())
                variants[p.Name] = p.Value.EnumerateArray().Select(v => v.GetString()).OfType<string>().ToArray();
        return variants;
    });

    // Skill gems: the English name for the Chinese one as the OCR reads it ("天墜" → "Skyfall"),
    // spaces left out; one character off at most for names of four and more. null: none.
    public static string? GemEnglish(string chinese)
    {
        string key = new(chinese.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (key.Length == 0)
            return null;
        var gems = Gems.Value;
        if (gems.TryGetValue(key, out var english))
            return english;
        if (key.Length < 4)
            return null;
        var near = gems.Where(g => Math.Abs(g.Key.Length - key.Length) <= 1 && TitleReader.Distance(g.Key, key) <= 1).Take(2).ToArray();
        return near.Length == 1 ? near[0].Value : null;
    }

    private static readonly Lazy<Dictionary<string, string>> Gems = new(() =>
    {
        using var stream = typeof(ChineseNames).Assembly.GetManifestResourceStream("Names.zh-TW-ui.json");
        if (stream is null)
            return [];
        var root = JsonDocument.Parse(stream).RootElement;
        var gems = new Dictionary<string, string>();
        if (root.TryGetProperty("gems", out var all))
            foreach (var p in all.EnumerateObject())
                if (p.Value.GetString() is { } zh)
                    gems.TryAdd(zh, p.Name);
        return gems;
    });

    // Island rumours, islands and Expedition runes (data/names/zh-TW-expedition.json,
    // tools/zh_tw_poe2db.py, from poe2db.tw).
    private sealed record Expedition(Dictionary<string, string> Islands, Dictionary<string, string> Rumours, Dictionary<string, (string Name, string[]? Effect)> Runes);

    private static readonly Lazy<Expedition> Expeditions = new(LoadExpedition);

    // The island by its English name ("Castaway" → "漂流者之所"); null without one.
    public static string? Island(string english) => Expeditions.Value.Islands.GetValueOrDefault(english.Trim());

    // A rumour as the Chinese client writes it, by its English text ("All that glitters..." →
    // "閃光的未必是金……"); null without one.
    public static string? Rumour(string english) => Expeditions.Value.Rumours.GetValueOrDefault(english);

    // The rumour of an island, as the Chinese client writes it ("閃光的未必是金……"), found by
    // the island's English name: the rumour table names a rumour in its own words, which
    // differ from the game's now and then; the island it hints at does not.
    public static string? RumourOf(string island) =>
        RumourTexts.All.FirstOrDefault(t => string.Equals(t.Island, island.Trim(), StringComparison.OrdinalIgnoreCase)) is { } t
            ? Expeditions.Value.Rumours.GetValueOrDefault(t.Text)
            : null;

    // A rune's Chinese name and effect lines by its id ("Fire"); null without them.
    public static string? RuneName(string id) => Expeditions.Value.Runes.TryGetValue(id, out var r) ? r.Name : null;

    public static string[]? RuneEffect(string id) => Expeditions.Value.Runes.TryGetValue(id, out var r) ? r.Effect : null;

    private static Expedition LoadExpedition()
    {
        using var stream = typeof(ChineseNames).Assembly.GetManifestResourceStream("Names.zh-TW-expedition.json");
        if (stream is null)
            return new([], [], []);
        var root = JsonDocument.Parse(stream).RootElement;
        static Dictionary<string, string> Of(JsonElement root, string name) =>
            root.TryGetProperty(name, out var e)
                ? e.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!)
                : [];
        var runes = new Dictionary<string, (string, string[]?)>();
        if (root.TryGetProperty("runes", out var all))
            foreach (var rune in all.EnumerateObject())
                if (rune.Value.TryGetProperty("name", out var name) && name.GetString() is { } n)
                    runes[rune.Name] = (n, rune.Value.TryGetProperty("effect", out var effect) ? effect.EnumerateArray().Select(l => l.GetString() ?? "").ToArray() : null);
        return new(Of(root, "islands"), Of(root, "rumours"), runes);
    }

    private static (Dictionary<string, string>, Dictionary<string, string>) Load()
    {
        using var stream = typeof(ChineseNames).Assembly.GetManifestResourceStream("Names.zh-TW-ui.json");
        if (stream is null)
            return ([], []);
        var root = JsonDocument.Parse(stream).RootElement;
        static Dictionary<string, string> Of(JsonElement e) =>
            e.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.String).ToDictionary(p => p.Name, p => p.Value.GetString()!);
        return (
            root.TryGetProperty("names", out var names) ? Of(names) : [],
            root.TryGetProperty("lines", out var lines) ? Of(lines) : []
        );
    }
}
