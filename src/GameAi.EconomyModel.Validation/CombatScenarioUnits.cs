using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Enums;

namespace GameAi.EconomyModel.Validation;

/// <summary>Creates deterministic real units for isolated combat training and regression scenarios.</summary>
public static class CombatScenarioUnits
{
    /// <summary>Assigns an explicit scenario identity before inserting the unit into a simulation map.</summary>
    public static MobileEntity Create(int definitionId, int owner, FixedVector2 position, Guid identity)
    {
        var definition = UnitDefinitionCatalog.Get(definitionId);
        var kind = ProductionDefinitionCatalog.All.Single(product => product.DefinitionId == definitionId).Kind;
        MobileEntity unit = kind switch
        {
            ProductionProductKind.Infantry => new Infantry(position, definition.MaximumHitPoints, owner, definitionId, definition.SpriteId),
            ProductionProductKind.Aircraft => new Aircraft(position, definition.MaximumHitPoints, owner, definitionId, definition.SpriteId),
            _ => new Vehicle(position, definition.MaximumHitPoints, owner, definitionId, definition.SpriteId),
        };
        if (unit is Aircraft aircraft) aircraft.RestoreFlightState(AircraftFlightState.Flying, Fixed64.FromInt32(32), 0);
        unit.RestorePersistentState(identity);
        return unit;
    }
}
