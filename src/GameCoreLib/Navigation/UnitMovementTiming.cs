namespace GameCoreLib.Navigation;

/// <summary>Converts unit speeds into fixed-point distances at normal game speed.</summary>
public static class UnitMovementTiming
{
    /// <summary>Gets the pixel distance travelled in one second without rounding to whole pixels.</summary>
    public static Fixed64 GetPixelsPerSecond(int rawSpeed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(rawSpeed);
        return Fixed64.FromRaw(checked((long)rawSpeed * Fixed64.OneRaw * 30 / 32));
    }

    /// <summary>Gets the raw fixed-point distance travelled in one simulation tick.</summary>
    public static long GetStepPerTick(int rawSpeed) =>
        GetPixelsPerSecond(rawSpeed).RawValue / GameRules.TicksPerSecond;
}
