// Run from the repository root with dotnet run --project tests/TradeLimits -c Release
// The trade site's limits as TradeClient keeps them, against made-up answers: nothing is sent.
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Poe2Pricer.Core.Market;

var folder = Directory.CreateTempSubdirectory("poe2pricer-limits-").FullName;
var failures = 0;
var book = new PriceBook("Test");
book.AddExchange(JsonNode.Parse("""{"core":{"primary":"divine","rates":{"exalted":100}},"items":[{"id":"a","name":"A"}],"lines":[{"id":"a","primaryValue":1}]}""")!, "Test");
int question = 0;
try
{
    // 5 in 10 s: four go (one in hand), the fifth would wait up to 10 s.
    var clock = new Clock();
    var site = new Site("5:10:60");
    using (var one = Client("shared", site, clock))
    using (var two = Client("shared", site, clock))
    {
        for (int i = 0; i < 4; i++)
            Check($"Two programs, question {i + 1} goes", (await Ask(i % 2 == 0 ? one : two)).Asked);
        clock.Wait = false;
        Check("Two programs together keep to one limit", await Held(one) && await Held(two) && site.Asked == 4);
        clock.Wait = true;
    }
    using (var restarted = Client("shared", site, clock))
    {
        clock.Wait = false;
        Check("A new start knows what was asked before", await Held(restarted) && site.Asked == 4);
        clock.Wait = true;
        clock.Now += TimeSpan.FromSeconds(10);
        Check("After the period questions go again", (await Ask(restarted)).Asked);
    }

    clock = new Clock();
    site = new Site("5:10:60");
    using (var one = Client(null, site, clock))
    using (var two = Client(null, site, clock))
    {
        for (int i = 0; i < 4; i++)
            await Ask(one);
        Check("Without a folder each counts for itself", (await Ask(two)).Asked);
    }

    // The site counts 15 of 15 in a minute, though this program asked once: a browser beside it.
    clock = new Clock();
    site = new Site("15:60:120") { State = "15:60:0" };
    using (var client = Client("state", site, clock))
    {
        await Ask(client);
        var answer = await Ask(client);
        Check("What others asked counts", answer.Why == NotAsked.Limit && site.Asked == 1);
        clock.Now += TimeSpan.FromSeconds(60);
        site.State = null;
        Check("... until its period is over", (await Ask(client)).Asked);
    }

    // The search headers as the site sent them on 24.12.2026: what lies hours back does not hold
    // up the next question.
    clock = new Clock();
    site = new Site("5:10:60,15:60:300,30:300:1800,600:21600:3600") { State = "1:10:0,1:60:0,1:300:0,52:21600:0" };
    using (var client = Client("hours", site, clock))
    {
        await Ask(client);
        clock.Wait = false;
        Check("Questions of hours ago do not fill the short periods", !await Held(client) && site.Asked == 2);
        clock.Wait = true;
    }
    site.State = "1:10:0,1:60:0,1:300:0,599:21600:0";
    using (var client = Client("hours-full", site, clock))
    {
        await Ask(client);
        Check("... but fill the long one", (await Ask(client)).Why == NotAsked.Limit);
    }

    clock = new Clock();
    site = new Site("15:60:120") { State = "3:60:90" };
    using (var client = Client("blocked", site, clock))
    {
        await Ask(client);
        var answer = await Ask(client);
        Check("A block the site states is kept", answer.Why == NotAsked.Limit && Math.Abs(answer.RetryIn.TotalSeconds - 90) < 1);
    }

    clock = new Clock();
    site = new Site("15:60:120") { Refuse = 45 };
    using (var client = Client("refused", site, clock))
        Check("A refusal names its wait", await Ask(client) is { Why: NotAsked.Refused } a && Math.Abs(a.RetryIn.TotalSeconds - 45) < 1);
    site.Refuse = null;
    using (var restarted = Client("refused", site, clock))
        Check("... and a new start keeps to it", (await Ask(restarted)).Why == NotAsked.Limit && site.Asked == 1);

    // A broken file, and a clock set back by a day.
    Directory.CreateDirectory(Path.Combine(folder, "broken"));
    File.WriteAllText(Path.Combine(folder, "broken", "trade-limit-search.json"), "{ not json");
    using (var client = Client("broken", new Site("5:10:60"), new Clock()))
        Check("A broken file does not stop the question", (await Ask(client)).Asked);
    using (var client = Client("refused", site, new Clock { Now = clock.Now - TimeSpan.FromDays(1) }))
        Check("A clock set back does not block", (await Ask(client)).Asked);
}
finally
{
    Directory.Delete(folder, true);
}
return failures;

TradeClient Client(string? name, Site site, Clock clock) => new(() => book, null, site, clock, name is null ? null : Path.Combine(folder, name));

// Another question each time: the same one would come from the client's cache.
Task<TradeAnswer> Ask(TradeClient client) => client.PriceAsync(GemPrices.Query("Gem " + question++, 1), "Test");

// The question waits for its turn (the clock does not run on) and is not sent.
async Task<bool> Held(TradeClient client)
{
    using var cancel = new CancellationTokenSource(200);
    try
    {
        await client.PriceAsync(GemPrices.Query("Gem " + question++, 1), "Test", cancel.Token);
        return false;
    }
    catch (OperationCanceledException)
    {
        return true;
    }
}

void Check(string name, bool pass)
{
    Console.WriteLine($"{(pass ? "PASS" : "FAIL")} {name}");
    if (!pass)
        failures++;
}

// Stands still; a wait moves it on at once, or (Wait false) never ends.
sealed class Clock : TimeProvider
{
    public DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    public bool Wait = true;

    public override DateTimeOffset GetUtcNow() => Now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period)
    {
        if (!Wait)
            return base.CreateTimer(callback, state, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Now += due;
        return base.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
    }
}

sealed class Site(string rules) : HttpMessageHandler
{
    public int Asked;
    public string? State;
    public int? Refuse;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Asked++;
        var answer = new HttpResponseMessage(Refuse is null ? HttpStatusCode.OK : HttpStatusCode.TooManyRequests)
        {
            Content = new StringContent("""{"id":"x","total":0,"result":[]}""", Encoding.UTF8, "application/json"),
        };
        answer.Headers.Add("X-Rate-Limit-Ip", rules);
        if (State is not null)
            answer.Headers.Add("X-Rate-Limit-Ip-State", State);
        if (Refuse is { } wait)
            answer.Headers.Add("Retry-After", wait.ToString());
        return Task.FromResult(answer);
    }
}
