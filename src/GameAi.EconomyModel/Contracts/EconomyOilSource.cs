namespace GameAi.EconomyModel;

/// <summary>
/// One oil deposit of the scenario. Its identifier is its one-based position in
/// <see cref="EconomyScenario.Sources"/>. <paramref name="TravelTicks"/> is the calibrated one-way
/// free drive between the deposit and the camp's power stations. The final approach, backing in and
/// leaving are not included; they hold the dock and belong to the rules' dock ticks.
/// The default assumes a power station built 6 to 8 tiles from the deposit. With the game's dock
/// ticks, fitted one-way drives on a straight layout are about 1 tick at 6 tiles, 30 at 7, 105 at 8,
/// 205 at 12 and 330 at 20 tiles.
/// </summary>
public sealed record EconomyOilSource(long Oil = 100000, int TravelTicks = 35);

/// <summary>Observable stock, extractor and tanker assignment of one oil source.</summary>
public sealed record EconomySourceObservation(int Id, long Oil, int TravelTicks, int ExtractorId, bool Deploying, int Tankers);
