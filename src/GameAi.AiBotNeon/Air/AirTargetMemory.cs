using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Multiplayer;

namespace GameAi.AiBotNeon.Air;

/// <summary>Bounds pursuit of a previously observed building without consulting hidden entities.</summary>
public static class AirTargetMemory
{
    /// <summary>Rejects witnessed destruction, a visibly empty location, or information older than three minutes.</summary>
    public static bool Expired(AiWorldView world, Guid target, FixedVector2 position, int lastSeenTick)
    {
        if (world.VisibleEnemyStructureObservations.Any(building => building.Id == target)) return false;
        var tile = AiGeometry.GetCell(position);
        return world.ObservedDestroyedEntityIds.Contains(target) ||
            world.CurrentTick - lastSeenTick >= 180 * GameRules.TicksPerSecond ||
            world.MapView.IsInside(tile.X, tile.Y) && world.MapView.GetVisibility(tile.X, tile.Y) == FogOfWarTileState.Visible;
    }
}
