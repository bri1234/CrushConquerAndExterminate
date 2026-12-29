namespace GameAi.EconomyModel.Game;

/// <summary>Calibrated dock times of the model's tanker transport, which the game rules do not define.</summary>
/// <remarks>
/// The dock ticks only matter when tankers queue, so they are fitted to the saturated throughput of one
/// extractor and one station: four tankers at 6, 8, 12 and 20 tiles all deliver about 400 resources per
/// 606 ticks. A queued tanker needs longer than a free one because it drives from its waiting slot, which
/// is why the values exceed the uncontended holds of 222 and 240 ticks. With these values the model still
/// overestimates two or three tankers on one source by up to 20 percent, because tankers also obstruct
/// each other on the road. <c>TankerCalibration</c> in <c>GameAi.EconomyModel.Validation</c> measures them.
/// </remarks>
public static class TankerDocking
{
    /// <summary>Calibrated ticks a queued tanker holds an extractor's entrance besides loading.</summary>
    public const int ExtractorDockTicks = 300;

    /// <summary>Calibrated ticks a queued tanker holds a station's entrance besides unloading.</summary>
    public const int StationDockTicks = 330;
}
