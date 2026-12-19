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
