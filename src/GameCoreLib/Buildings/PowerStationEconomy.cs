namespace GameCoreLib.Buildings;

/// <summary>Describes the free units granted by completed power stations.</summary>
public static class PowerStationEconomy
{
    /// <summary>Gets the free tanker definition, or null for another structure.</summary>
    public static int? GetFreeTankerDefinitionId(int definitionId) => definitionId switch
    {
        84 => 48,
        85 => 49,
        86 => 50,
        _ => null,
    };
}
