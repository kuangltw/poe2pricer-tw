// Run from the repository root with dotnet run --project tests/StartPrices -c Release
// What a start shows before poe.ninja has answered, against made-up answers: nothing is sent.
using System.Net;
using System.Text;
using OpenCvSharp;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

var folder = Directory.CreateTempSubdirectory("poe2pricer-prices-").FullName;
var failures = 0;
try
{
    var site = new Site();
    using (var first = Prices(site))
    {
        site.Hold();
        var asked = first.GetAsync();
        await Task.Delay(200);
        Check("Without kept prices the load is waited for", !asked.IsCompleted && first.Ready is null);
        site.Go();
        Check("... and ends with the prices", (await asked.WaitAsync(TimeSpan.FromSeconds(10))).Match("Divine Orb")?.Name == "Divine Orb");
    }

    Age(TimeSpan.FromHours(2));
    site = new Site();
    site.Hold();
    using (var again = Prices(site))
    {
        var book = await again.GetAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Check("A new start uses the kept prices at once", book.Match("Divine Orb") is not null && !site.Released);
        site.Go();
        Check("... and takes the new ones when they are there", await Until(() => !ReferenceEquals(again.Ready, book)));
    }

    Age(TimeSpan.FromHours(2));
    site = new Site { League = "Next" };
    site.Hold();
    using (var league = Prices(site))
    {
        var asked = league.GetAsync();
        await Task.Delay(200);
        Check("Another league's kept prices are not used", !asked.IsCompleted);
        site.Go();
        await asked.WaitAsync(TimeSpan.FromSeconds(10));
    }

    Age(TimeSpan.FromDays(2));
    site = new Site();
    site.Hold();
    using (var old = Prices(site))
    {
        var asked = old.GetAsync();
        await Task.Delay(200);
        Check("Prices older than a day are not used at a start", !asked.IsCompleted);
        site.Go();
        await asked.WaitAsync(TimeSpan.FromSeconds(10));
    }

    // The scan finds the window, the prices are still loading, the player presses the key.
    var late = new LatePrices();
    var window = new Window();
    using (var engine = new OverlayEngine(new GameWindows([window]), new Screen(), late, () => null!, new Settings { AutoIntervalSeconds = .2 }, TimeProvider.System, _ => { }))
    {
        Check("The scan finds the window", await Until(() => window.Labelling));
        engine.Toggle();
        await Task.Delay(200);
        late.Book.SetResult(new PriceBook("Test"));
        Check("The key while the prices load does not drop the window", await Until(() => engine.Shown is { Labels.Length: 1 }));
        engine.Toggle();
        Check("The key on a window that is shown hides it", await Until(() => engine.Shown is null && engine.Open is null));
        await Task.Delay(600);
        Check("... and the scan leaves it hidden", engine.Open is null);
    }

    late = new LatePrices();
    window = new Window();
    using (var engine = new OverlayEngine(new GameWindows([window]), new Screen(), late, () => null!, new Settings { AutoIntervalSeconds = .2 }, TimeProvider.System, _ => { }))
    {
        await Until(() => window.Labelling);
        engine.Toggle();
        engine.Toggle();
        Check("The key twice while the prices load hides", await Until(() => engine.Open is null));
    }
}
finally
{
    Directory.Delete(folder, recursive: true);
}
Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
return failures;

NinjaPrices Prices(Site site) => new(new Settings(), new NinjaClient(folder, site, TimeSpan.Zero));

// The kept files as if they had been fetched that long ago.
void Age(TimeSpan by)
{
    foreach (var file in Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories))
    {
        var entry = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
        entry["FetchedAt"] = DateTimeOffset.UtcNow - by;
        File.WriteAllText(file, entry.ToJsonString());
    }
}

void Check(string what, bool good)
{
    Console.WriteLine((good ? "PASS " : "FAIL ") + what);
    if (!good)
        failures++;
}

static async Task<bool> Until(Func<bool> there)
{
    for (int i = 0; i < 100; i++)
    {
        if (there())
            return true;
        await Task.Delay(50);
    }
    return false;
}

// poe.ninja: the league list at once, the prices only once released.
sealed class Site : HttpMessageHandler
{
    private TaskCompletionSource gate = Open();
    public string League = "Test";
    public bool Released => gate.Task.IsCompleted;
    public void Hold() => gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public void Go() => gate.TrySetResult();
    private static TaskCompletionSource Open()
    {
        var open = new TaskCompletionSource();
        open.SetResult();
        return open;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        bool leagues = request.RequestUri!.AbsolutePath.EndsWith("/leagues");
        if (!leagues)
            await gate.Task.WaitAsync(token);
        string body = leagues
            ? $$"""[{"name":"{{League}}"}]"""
            : """{"core":{"primary":"divine","rates":{"exalted":100}},"items":[{"id":"a","name":"Divine Orb"}],"lines":[{"id":"a","primaryValue":1,"name":"U"}]}""";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}

sealed class LatePrices : IPrices
{
    public readonly TaskCompletionSource<PriceBook> Book = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<PriceBook> GetAsync() => Book.Task;
    public PriceBook? Ready => Book.Task.IsCompletedSuccessfully ? Book.Task.Result : null;
}

sealed class Screen : IGameScreen
{
    public bool InFront => true;
    public GameCapture.Frame? Capture(Box? area = null) => new(new Mat(4, 4, MatType.CV_8UC3, Scalar.Black), new Box(0, 0, 4, 4));
    public GameCapture.Shot? Snapshot() => null;
}

// A window that is always there, with one label once the prices are.
sealed class Window : IGameWindow, IOpenWindow
{
    public volatile bool Labelling;
    public WindowProfile Profile { get; } = new("Test", AutoSwitch.Remnant);
    IGameWindow IOpenWindow.Window => this;
    public bool IsThere(GameCapture.Frame frame) => true;
    public Task<IOpenWindow?> LookAsync(GameCapture.Frame frame, LookContext context) => Task.FromResult<IOpenWindow?>(this);
    public Task<IOpenWindow?> FollowAsync(GameCapture.Frame frame, LookContext context) => Task.FromResult<IOpenWindow?>(this);
    public Glance Glance(Mat frame, PriceBook? ready, LookContext context) => Poe2Pricer.Core.Glance.Unchanged;
    public async Task<Picture> LabelAsync(GameCapture.Frame frame, Task<PriceBook> prices, LookContext context)
    {
        Labelling = true;
        await prices;
        return new Picture(this, [new Label(new Box(0, 0, 1, 1), "1 ex", null, "ex", Tier.Normal, false)], null, "", "test", new { });
    }
}
