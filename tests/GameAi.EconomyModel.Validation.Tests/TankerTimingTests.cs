using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks that economy forecasts use delayed loading and global resource packets.</summary>
public sealed class TankerTimingTests
{
    /// <summary>
    /// Every predicted payment follows the reference grid and retains the level captured at entry. Loading starts
    /// after the extractor's 300 dock ticks at tick 301, the tanker takes the station at tick 609 and unloading
    /// starts after its 330 dock ticks at tick 939, so the first packet is paid on the 45th global boundary.
    /// </summary>
    [Theory]
    [InlineData(0, 400, 1216)]
    [InlineData(5, 500, 1280)]
    public void ForecastPaysPacketsAtReferenceTimes(int level, int total, int lastTick)
    {
        var definitions = GameEconomyDefinitions.Capture();
        var transport = new ScheduledTransport(definitions, [new(400, 1)]);
        List<EconomyBuilding> buildings = [new(1, 84, level), new(2, 87, 0, 1)];
        transport.Synchronize(0, buildings, 1);
        long income = 0;
        for (int tick = 1; tick <= lastTick + 1; tick++)
        {
            buildings[0] = new(1, 84, tick <= 609 ? level : 5 - level);
            income += transport.AdvanceTo(tick);
            int expected = Math.Clamp((tick * 30 / 20 / 32 - 44) * 32, 0, total);
            Assert.Equal(expected, income);
        }
        Assert.Equal(total, income);
        Assert.False(transport.HasPendingIncome);
        Assert.Equal(18.75, definitions.Products[48].MovementSpeed);
    }

    /// <summary>A queued tanker captures upgrades when its dock becomes free, extending its own service.</summary>
    [Fact]
    public void UpgradeAffectsQueuedDeliveryWithoutChangingCurrentDelivery()
    {
        var definitions = GameEconomyDefinitions.Capture();
        // Two sources with one dock each load simultaneously; the single station serves one tanker at a time.
        var transport = new ScheduledTransport(definitions, [new(400, 1), new(400, 1)]);
        List<EconomyBuilding> buildings = [new(1, 84, 0), new(2, 87, 0, 1), new(3, 87, 0, 2)];
        transport.Synchronize(0, buildings, 2);
        long income = 0;
        // The first tanker takes the station at tick 609, the queued one when the first finishes at tick 1216.
        for (int tick = 1; tick <= 1878; tick++)
        {
            buildings[0] = new(1, 84, tick < 1000 ? 0 : 5);
            income += transport.AdvanceTo(tick);
            if (tick == 1216)
            {
                Assert.Equal(400, income);
            }

            if (tick == 1877)
            {
                Assert.Equal(880, income);
            }
        }
        Assert.Equal(900, income);
    }
}
