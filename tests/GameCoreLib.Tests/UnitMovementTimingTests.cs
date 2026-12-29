using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks distance travelled against the normal-speed reference values.</summary>
public sealed class UnitMovementTimingTests
{
    /// <summary>Unobstructed cardinal movement retains fractional pixels for troops, vehicles and aircraft.</summary>
    [Theory]
    [InlineData(6, 42.1875)]
    [InlineData(48, 18.75)]
    [InlineData(51, 93.75)]
    [InlineData(124, 112.5)]
    public void TravelsReferenceDistancePerSecond(int definitionId, double expectedPixels)
    {
        var map = new GameMap(48, 48);
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(definitionId),
            FixedVector2.FromPixels(168, 168), 1, Guid.NewGuid(), 0);
        AssertTravel(map, unit, expectedPixels);
    }

    /// <summary>The speed module truncates the middle-chassis speed to 67 before conversion.</summary>
    [Theory]
    [InlineData(false, 42.1875)]
    [InlineData(true, 62.8125)]
    public void PrototypeSpeedModuleRoundsBeforePixelConversion(bool accelerated, double expectedPixels)
    {
        var map = new GameMap(48, 48);
        var configuration = new PrototypeConfiguration(PrototypeChassisSize.Medium, 0,
            accelerated ? PrototypeSupportModules.Speed : PrototypeSupportModules.None);
        MobileEntity unit = UnitFactory.Create(UnitDefinitionCatalog.Get(136),
            FixedVector2.FromPixels(168, 168), 1, Guid.NewGuid(), 0, configuration.ToConfigurationWord());
        AssertTravel(map, unit, expectedPixels);
    }

    /// <summary>Measures one second on a straight route without intermediate waypoint stops or takeoff.</summary>
    private static void AssertTravel(GameMap map, MobileEntity unit, double expectedPixels)
    {
        map.AddEntity(unit);
        unit.BodyAngle = 64;
        unit.AssignDestination(FixedVector2.FromPixels(1000, 168));
        unit.SetNavigationPath([unit.Destination]);
        if (unit is Aircraft aircraft)
        {
            aircraft.RestoreFlightState(AircraftFlightState.Flying, AircraftFlightRules.CruiseHeight, 0);
        }

        FixedVector2 origin = unit.Position;
        var movement = new UnitMovementSystem(map);
        for (int tick = 0; tick < GameRules.TicksPerSecond; tick++)
        {
            movement.AdvanceTick();
        }

        Assert.Equal(expectedPixels, (unit.Position.X.RawValue - origin.X.RawValue) / (double)Fixed64.OneRaw, precision: 6);
        Assert.Equal(origin.Y, unit.Position.Y);
    }
}
