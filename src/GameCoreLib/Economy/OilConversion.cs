namespace GameCoreLib.Economy;

/// <summary>Shared fixed-point oil conversion for actual unloading and economic projections.</summary>
public static class OilConversion
{
    /// <summary>Converts an oil amount while preserving the current unloading remainder.</summary>
    public static (int Resources, int Remainder) Convert(int amount, int factor, int remainder)
    {
        long accumulated = checked((long)remainder + (long)factor * amount);
        return (checked((int)(accumulated >> 16)), checked((int)(accumulated & 0xFFFF)));
    }
}
