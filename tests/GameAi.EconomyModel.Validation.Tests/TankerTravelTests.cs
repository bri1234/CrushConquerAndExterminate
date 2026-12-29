using GameAi.EconomyModel.Game;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Verifies the conversion of tanker routes into model travel ticks.</summary>
public sealed class TankerTravelTests
{
    /// <summary>Measured points are met exactly, values between them lie on the line, and short routes keep the shortest value.</summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(6, 1)]
    [InlineData(8, 105)]
    [InlineData(10, 155)]
    [InlineData(20, 330)]
    [InlineData(28, 455)]
    public void RoutesAreInterpolatedBetweenTheMeasuredPoints(double tiles, int ticks) =>
        Assert.Equal(ticks, TankerTravel.TicksForDistance(tiles));
}
