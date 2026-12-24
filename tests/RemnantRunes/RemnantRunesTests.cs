// Run from the repository root with dotnet run --project tests/RemnantRunes -c Release
// Which crowns of a remnant row are believed, and how a list Windows reads as vertical
// writing is taken apart into its names.
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Runes;

var failures = 0;
Check("One crown stays", Crowns(false, true, false) == 1);
Check("Two crowns stay (\"Double or Nothing\")", Crowns(true, false, true) == 2);
Check("Three crowns are the chat over the row", Crowns(false, true, true, true) == 0);
Check("The tiles themselves stay", RuneBook.Uncovered(Row(true, true, true, false)).Length == 4);
Check("Characters below each other are vertical writing", RemnantReader.Vertical(Line((800, 530), (800, 640), (800, 750))));
Check("A name side by side is not", !RemnantReader.Vertical(Line((740, 530), (765, 531), (790, 530))));
Check("A single character is not", !RemnantReader.Vertical(Line((800, 530))));

// Four plates with a name each, a thin edge and the window's dark lower end.
var list = new Box(171, 346, 670, 745);
using (var picture = new Mat(1440, 1000, MatType.CV_8UC3, Scalar.All(180)))
{
    int[] names = [433, 541, 649, 757];
    foreach (int y in names)
        for (int x = list.Right - 100; x < list.Right - 20; x += 12)
            Cv2.Rectangle(picture, new Rect(x, y - 11, 4, 22), Scalar.All(20), -1);
    Cv2.Rectangle(picture, new Rect(list.X, 900, list.Width, 6), Scalar.All(20), -1);
    Cv2.Rectangle(picture, new Rect(list.X, 1070, list.Width, 21), Scalar.All(20), -1);
    var found = RemnantReader.NameCentres(picture, list);
    Check($"Every name is found, nothing else ({string.Join(", ", found)})", found.Length == names.Length && found.Zip(names).All(p => Math.Abs(p.First - p.Second) <= 2));
}
Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
return failures;

static RuneTile[] Row(params bool[] crowned) => crowned.Select((c, i) => new RuneTile(i, 98 + 54 * i, 800, c, null, 0, 0)).ToArray();
static int Crowns(params bool[] crowned) => RuneBook.Uncovered(Row(crowned)).Count(t => t.Crowned);

static OcrLine Line(params (int X, int Y)[] at) => new("", at.Select(p => new OcrWord("石", new Rect(p.X, p.Y, 22, 22))).ToArray());

void Check(string what, bool good)
{
    Console.WriteLine((good ? "PASS " : "FAIL ") + what);
    if (!good)
        failures++;
}
