using Xunit;

namespace GameAi.EconomyModel.Tests;

/// <summary>Checks conservation, shared docks and the automatic tanker assignment rule.</summary>
public sealed class TransportTests
{
    /// <summary>Two sources feeding one station cannot unload simultaneously, and all oil is paid once.</summary>
    [Fact]
    public void TwoSourcesShareOneStationDock()
    {
        var transport = Create([new(10, 1), new(10, 1)]);
        transport.Synchronize(0, [Station(1), Extractor(2, 1), Extractor(3, 2)], 2);
        Assert.Equal(1, transport.Tankers(1));
        Assert.Equal(1, transport.Tankers(2));
        var payments = Enumerable.Range(1, 300).Select(transport.AdvanceTo).ToArray();
        Assert.Equal(20, payments.Sum());
        Assert.All(payments, p => Assert.InRange(p, 0, 1));
        Assert.Equal(0, transport.RemainingOil);
        Assert.False(transport.HasPendingIncome);
    }

    /// <summary>A tanker chooses the source with the fewest tankers, then the shorter trip, then the lower identifier.</summary>
    [Fact]
    public void TankersSpreadOverSourcesAndPreferShorterTrips()
    {
        var transport = Create([new(100, 5), new(100, 2)]);
        transport.Synchronize(0, [Station(1), Extractor(2, 1), Extractor(3, 2)], 3);
        Assert.Equal(1, transport.Tankers(1));
        Assert.Equal(2, transport.Tankers(2));
    }

    /// <summary>Equal-distance sources and stations use their identifiers rather than building enumeration order.</summary>
    [Fact]
    public void ReorderedBuildingsPreserveAssignmentsAndPayments()
    {
        var first = Create([new(30, 2), new(30, 2)]);
        var second = Create([new(30, 2), new(30, 2)]);
        EconomyBuilding[] buildings = [Station(1), Station(2, level: 1), Extractor(3, 1), Extractor(4, 2)];
        first.Synchronize(0, buildings, 3);
        second.Synchronize(0, buildings.Reverse().ToArray(), 3);

        Assert.Equal(2, first.Tankers(1));
        Assert.Equal(1, first.Tankers(2));
        Assert.Equal(first.Tankers(1), second.Tankers(1));
        for (int tick = 1; tick <= 400; tick++)
        {
            Assert.Equal(first.AdvanceTo(tick), second.AdvanceTo(tick));
        }
    }

    /// <summary>Tankers keep their source until it is exhausted and then move to a source with oil left.</summary>
    [Fact]
    public void ExhaustedSourceMovesTankerToRemainingSource()
    {
        var transport = Create([new(10, 1), new(30, 1)]);
        transport.Synchronize(0, [Station(1), Extractor(2, 1), Extractor(3, 2)], 1);
        Assert.Equal(1, transport.Tankers(1));
        long paid = Enumerable.Range(1, 400).Sum(transport.AdvanceTo);
        Assert.Equal(40, paid);
        Assert.Equal(0, transport.RemainingOil);
        Assert.Equal(0, transport.Tankers(1) + transport.Tankers(2));
    }

    /// <summary>Without an extractor a tanker is parked; a new extractor puts it to work.</summary>
    [Fact]
    public void ParkedTankerStartsWhenExtractorAppears()
    {
        var transport = Create([new(10, 1)]);
        transport.Synchronize(0, [Station(1)], 1);
        Assert.False(transport.HasPendingIncome);
        transport.Synchronize(5, [Station(1), Extractor(2, 1)], 1);
        Assert.Equal(6, transport.NextEventTick);
        Assert.Equal(10, Enumerable.Range(6, 100).Sum(transport.AdvanceTo));
    }

    /// <summary>Tankers spread over stations, and each delivery uses the station level at the start of unloading.</summary>
    [Fact]
    public void StationsShareTankersAndUseTheirCurrentLevel()
    {
        var transport = Create([new(30, 1)]);
        List<EconomyBuilding> buildings = [Station(1), Station(2, level: 1), Extractor(3, 1)];
        transport.Synchronize(0, buildings, 2);
        long paid = 0;
        int tick = 0;
        while (paid < 10)
        {
            paid += transport.AdvanceTo(++tick);
        }

        Assert.Equal(10, paid);
        // Upgrade the first station before its tanker returns with the last load.
        buildings[0] = Station(1, level: 1);
        while (tick < 400)
        {
            paid += transport.AdvanceTo(++tick);
        }

        Assert.Equal(50, paid);
    }

    /// <summary>A dock is held for its dock ticks plus the transfer, so further tankers cannot exceed that limit.</summary>
    [Fact]
    public void DockTicksLimitTheThroughputOfOneSource()
    {
        long Paid(int tankers)
        {
            var transport = Create([new(100000, 1)], dockTicks: 20);
            transport.Synchronize(0, [Station(1), Extractor(2, 1)], tankers);
            return Enumerable.Range(1, 3000).Sum(transport.AdvanceTo);
        }
        // Each dock serves one load of ten per 30 ticks: 20 dock ticks and 10 transfer ticks.
        Assert.InRange(Paid(3), 3000 / 30 * 10 - 20, 3000 / 30 * 10);
        Assert.Equal(Paid(3), Paid(6));
        Assert.True(Paid(1) < Paid(3) * 0.6);
    }

    /// <summary>Creates a station that grants the test tanker.</summary>
    private static EconomyBuilding Station(int id, int level = 0) => new(id, 1, level);

    /// <summary>Creates an extractor on a one-based source.</summary>
    private static EconomyBuilding Extractor(int id, int source) => new(id, 2, 0, source);

    /// <summary>Creates a transport over a small catalog with exact one-resource payments and ten-oil tanker capacity.</summary>
    private static ScheduledTransport Create(EconomyOilSource[] sources, int dockTicks = 0)
    {
        var definitions = new EconomyDefinitions([new(1, "Station", 1, 1, 0, 0, true, GrantedUnitId: 3),
            new(2, "Extractor", 1, 1, 0, 0, true, IsExtractor: true), new(3, "Tanker", 1, 1, 0, 0, false, IsTanker: true)],
            [new(1, 1, 65536), new(1, 1, 131072)], 1, 1, 1, 10, 20, "transport-test", new Rules(dockTicks));
        return new(definitions, sources);
    }

    /// <summary>Supplies deliberately transparent timing and conversion rules for accounting assertions.</summary>
    private sealed class Rules(int dockTicks) : IEconomyRules
    {
        public int ResourcesPerPayment => 1;
        /// <inheritdoc/>
        public int ExtractorDockTicks => dockTicks;
        /// <inheritdoc/>
        public int StationDockTicks => dockTicks;
        /// <inheritdoc/>
        public int EffectiveRate(int baseRate, int sharedProducts, bool construction, int buildingSpeed) => baseRate;
        /// <inheritdoc/>
        public int LoadingCompletionTick(int startTick, int oilAmount) => startTick + oilAmount;
        /// <inheritdoc/>
        public int NextPaymentTick(int tick) => tick + 1;
        /// <inheritdoc/>
        public int UnloadingCompletionTick(int startTick, int resources) => startTick + resources;
        /// <inheritdoc/>
        public (int Resources, int Remainder) ConvertOil(int amount, int factor, int remainder) => (amount * factor / 65536, 0);
    }
}
