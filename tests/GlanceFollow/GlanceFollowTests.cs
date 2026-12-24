// Run from the repository root with dotnet run --project tests/GlanceFollow -c Release
// What a glance finds while a follow runs must not be lost: at a glance interval of 1 s both
// come at the same moment, every time.
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

var failures = 0;
var window = new Kind();
int drawn = 0, cleared = 0;
using (var engine = new OverlayEngine(new GameWindows([window]), new Screen(), new Prices(), () => null!, new Settings { AutoIntervalSeconds = .2, GlanceIntervalSeconds = 1 }, TimeProvider.System, _ => { }))
{
    engine.Draw += scene =>
    {
        if (scene is { Labels.Length: 1 })
            drawn++;
        else if (drawn > 0)
            cleared++;
    };
    await Task.Delay(4500);
    Check("A window seen at rest during a follow is drawn", drawn > 0 && engine.Shown is { Labels.Length: 1 });
    Check("... and stays drawn", cleared == 0);
    Check("The glance repeated is one, not a chain of them", window.Glances <= 12);
}
Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
return failures;

void Check(string what, bool good)
{
    Console.WriteLine((good ? "PASS " : "FAIL ") + what);
    if (!good)
        failures++;
}

sealed class Prices : IPrices
{
    public PriceBook Ready { get; } = new("Test");
    PriceBook? IPrices.Ready => Ready;
    public Task<PriceBook> GetAsync() => Task.FromResult(Ready);
}

sealed class Screen : IGameScreen
{
    public bool InFront => true;
    public GameCapture.Frame? Capture(Box? area = null) => new(new Mat(4, 4, MatType.CV_8UC3, Scalar.Black), new Box(0, 0, 4, 4));
    public GameCapture.Shot? Snapshot() => null;
}

// As the rumour panel: drawn only once a glance has seen it at rest. Its follow takes longer
// than its glance.
sealed class Kind : IGameWindow
{
    public int Glances;
    public WindowProfile Profile { get; } = new("Test", AutoSwitch.Rumours);
    public bool IsThere(GameCapture.Frame frame) => true;
    public Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context) => Task.FromResult<IOpenWindow?>(new Open(this, false));

    private sealed record Open(Kind Of, bool Resting) : IOpenWindow
    {
        public IGameWindow Window => Of;
        public Glance Glance(Mat frame, PriceBook? ready, LookContext context)
        {
            Interlocked.Increment(ref Of.Glances);
            return Resting ? Poe2Pricer.Core.Glance.Unchanged : new Glance.Relabel(this with { Resting = true });
        }

        public async Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context)
        {
            await Task.Delay(150);
            return this;
        }

        public Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context) =>
            Task.FromResult(new Picture(this, Resting ? [new Label(new Box(0, 0, 1, 1), "1 ex", null, "ex", Tier.Normal, false)] : [], null, "", "test", new { }));
    }
}
