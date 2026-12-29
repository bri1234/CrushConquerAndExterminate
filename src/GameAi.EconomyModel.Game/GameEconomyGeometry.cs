using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Buildings;
using GameCoreLib.Ai.Support;

namespace GameAi.EconomyModel.Game;

/// <summary>Small detached geometry helpers for live economic observations and execution.</summary>
public static class GameEconomyGeometry
{
    /// <summary>Matches tile anchors even when odd building footprints use a half-tile position offset.</summary>
    public static bool SameTile(FixedVector2 first, FixedVector2 second) => AiGeometry.GetTile(first) == AiGeometry.GetTile(second);

    /// <summary>Uses the authoritative footprint alignment of a building at the supplied source tile.</summary>
    public static FixedVector2 BuildingAnchor(int definitionId, FixedVector2 position)
    {
        var cell = AiGeometry.GetTile(position);
        return BuildingDefinitionCatalog.Get(definitionId).Footprint.GetAnchorPosition(cell.X, cell.Y);
    }

    /// <summary>Measures straight-line tile distance for ordering; actual movement uses the game's pathfinder.</summary>
    public static double DistanceInTiles(FixedVector2 first, FixedVector2 second)
    {
        double x = first.X.ToSingle() - second.X.ToSingle();
        double y = first.Y.ToSingle() - second.Y.ToSingle();
        return Math.Sqrt(x * x + y * y) / MapTile.WidthInPixels;
    }
}
