// Run from the repository root with dotnet run --project tests/RemnantRunes -c Release
// Which crowns of a remnant row are believed.
using Poe2Pricer.Core.Runes;

var failures = 0;
Check("One crown stays", Crowns(false, true, false) == 1);
Check("Two crowns stay (\"Double or Nothing\")", Crowns(true, false, true) == 2);
Check("Three crowns are the chat over the row", Crowns(false, true, true, true) == 0);
Check("The tiles themselves stay", RuneBook.Uncovered(Row(true, true, true, false)).Length == 4);
Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
return failures;

static RuneTile[] Row(params bool[] crowned) => crowned.Select((c, i) => new RuneTile(i, 98 + 54 * i, 800, c, null, 0, 0)).ToArray();
static int Crowns(params bool[] crowned) => RuneBook.Uncovered(Row(crowned)).Count(t => t.Crowned);

void Check(string what, bool good)
{
    Console.WriteLine((good ? "PASS " : "FAIL ") + what);
    if (!good)
        failures++;
}
