namespace GameAi.EconomyModel.Game;

/// <summary>Converts the tanker route between an oil source and a power station into model travel ticks.</summary>
/// <remarks>
/// The points are the fitted one-way free drives of <see cref="EconomyOilSource.TravelTicks"/> on a straight
/// layout, measured with the dock ticks of <see cref="TankerDocking"/>. Between them the value is interpolated
/// linearly; below the shortest measured route it stays at its value, beyond the longest it continues with
/// the last slope.
/// </remarks>
public static class TankerTravel
{
    private static readonly (double Tiles, int Ticks)[] Points = [(6, 1), (7, 30), (8, 105), (12, 205), (20, 330)];

    /// <summary>Gets the model travel ticks of a tanker route.</summary>
    /// <param name="tiles">The route length between oil source and power station in tiles.</param>
    /// <returns>The one-way free drive in ticks, at least the shortest measured value.</returns>
    public static int TicksForDistance(double tiles)
    {
        if (tiles <= Points[0].Tiles)
        {
            return Points[0].Ticks;
        }

        for (int i = 1; i < Points.Length; i++)
        {
            if (tiles <= Points[i].Tiles || i == Points.Length - 1)
            {
                var (fromTiles, fromTicks) = Points[i - 1];
                var (toTiles, toTicks) = Points[i];
                return (int)Math.Round(fromTicks + (tiles - fromTiles) * (toTicks - fromTicks) / (toTiles - fromTiles));
            }
        }

        return Points[^1].Ticks;
    }
}
