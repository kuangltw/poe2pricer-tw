using System.Text.Json.Nodes;
using Poe2Pricer.Core.Tablets;
using Poe2Pricer.Core.Waystones;

namespace Poe2Pricer.Core.Market;

// One divine for everything the trade site would be asked, and nothing asked: for comparing
// two builds on stored pictures (--render with POE2PRICER_TRADE=fixed). The question is built
// and logged as the site would get it, so a change in it still shows.
public sealed class FixedTradePrices(Action<string> log) : ITradePrices
{
    public Task<TradeAnswer> ForAsync(WaystoneReading reading, WaystoneProfile? profile, int tolerance, string league, CancellationToken token = default) =>
        PriceAsync(TradeQuery.ForReading(reading, profile, tolerance), league, token);

    public Task<TradeAnswer> ForAsync(TabletReading reading, TabletProfile? profile, int tolerance, string league, CancellationToken token = default) =>
        PriceAsync(TabletTradeQuery.ForReading(reading, profile, tolerance), league, token);

    public Task<TradeAnswer> PriceAsync(JsonObject query, string league, CancellationToken token = default)
    {
        log("trade (fixed price, not asked): " + query.ToJsonString());
        return Task.FromResult(new TradeAnswer(new TradePrice(1, 1, DateTimeOffset.UtcNow, TradeEnvelope.Describe(query))));
    }
}
