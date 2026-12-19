namespace Poe2Pricer.Core;

// The language the game client runs in — not the language of the program window (Texts): a
// German client may be priced by an English program. Read from the game's settings file
// (GameConfig), entry "language" below [LANGUAGE]. What the game writes in its own language
// and the program reads as text or draws as a picture depends on it: so far the rumour lines
// (RumourTexts, RumourLineArt).
// Traditional Chinese (zh-TW) is read in part: the remnant list and the names of greyed-out
// omens in the Ritual window, with the Chinese text recognition of Windows and the item names
// of the Chinese client (GameNames, data/names/zh-TW.json). Tooltips of waystones and tablets
// and the rumour panel are not read in it (Program.CheckGameConfig still warns).
public static class GameLanguage
{
    public const string English = "en";
    public const string German = "de";
    public const string Chinese = "zh-TW";

    // Windows' text recognition for the Chinese client.
    public const string ChineseRecognition = "zh-Hant-TW";

    // The languages the program can read the game in; any other counts as English.
    public static string Known(string? code) =>
        code switch
        {
            German => German,
            Chinese => Chinese,
            _ => English,
        };

    // Read in part only (see above): the window keeps a warning that says what works.
    public static bool Partly(string language) => language == Chinese;
}
