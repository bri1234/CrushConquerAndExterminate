using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.EconomyModel.Validation;

/// <summary>Explicit scenario interventions, never available through the bot's command interface.</summary>
public static class CompositionScenarioSetup
{
    /// <summary>Creates a reproducible completed building for a production-capability exercise.</summary>
    public static Building Building(int definitionId, int x, int y, int identity, int owner = 1)
    {
        var definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(FixedVector2.FromPixels(x * 32, y * 32), definition.MaximumHitPoints, owner, definitionId, definition.SpriteId)
        { State = StructureState.Operational };
        building.RestorePersistentState(new Guid(identity, 0, 0, new byte[8]));
        return building;
    }

    /// <summary>Applies a registered funding shock without changing income statistics or production multipliers.</summary>
    public static void SetFunds(PlayerProductionState player, int resources) => player.Restore(resources);
}
