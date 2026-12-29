using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.SpriteFiles;
using GameMapGenerationLib.Placement;
using Microsoft.Xna.Framework;
using static GameCoreLib.Enums.TerrainAttribute;

/// <summary>Fits bases and objectives into a finished landscape without reshaping its natural boundaries.</summary>
internal sealed class Arena(string name, int width, int height, int seed, TerrainAttribute cover)
{
    internal Landscape Land { get; } = new(width, height, seed);

    private readonly List<Point> bases = [];
    private readonly List<Point> objectives = [];

    /// <summary>Finds eight clearings close to the intended sites, then checks the result in the game planner.</summary>
    internal void Save(Point[] sites, Point[] reserves, Point[] bunkers)
    {
        foreach (var target in sites)
            bases.Add(FindSite(target, 10, 32, 0));

        var wells = new List<Point>();
        for (int i = 0; i < bases.Count; i++)
            wells.Add(HomeWell(bases[i], i));

        // Keep the first eight wells paired with their starts for placement validation.
        for (int i = 0; i < bases.Count; i++)
            wells.Add(HomeWell(bases[i], i + 6));

        foreach (var target in reserves)
        {
            var well = FindSite(target, 4, 22, 14);
            objectives.Add(well);
            wells.Add(well);
        }
        foreach (var target in bunkers)
        {
            var site = FindSite(target, 3, 19, 10);
            objectives.Add(site);
            Program.Bunker(Land.Map, site.X, site.Y);
        }

        Land.Scatter(cover, bases, objectives);
        var level = new GameLevel(Land.Map);
        level.AddPlayer(new GamePlayer(0, GameSpriteFaction.None, 0));
        MultiplayerMapPlacementPlanner.PlaceAuthoredLayout(level, name, [.. bases], [.. wells]);
        Program.Save(name, level);
    }

    /// <summary>Prefers nearby clear ground with room for a base or a neutral objective.</summary>
    private Point FindSite(Point target, int radius, int baseGap, int objectiveGap)
    {
        Point? best = null;
        int score = int.MaxValue;
        for (int y = Math.Max(radius + 3, target.Y - 19); y <= Math.Min(height - radius - 4, target.Y + 19); y++)
        for (int x = Math.Max(radius + 3, target.X - 19); x <= Math.Min(width - radius - 4, target.X + 19); x++)
        {
            var p = new Point(x, y);
            int cost = Distance(p, target);
            if (cost >= score || bases.Any(b => Distance(b, p) < baseGap * baseGap) ||
                objectives.Any(o => Distance(o, p) < objectiveGap * objectiveGap)) continue;
            if (Land.Map.Tiles[x, y].Terrain != Open || !Clear(p, radius)) continue;
            score = cost;
            best = p;
        }

        return best ?? throw new InvalidOperationException($"{name} has no clearing near {target}.");
    }

    /// <summary>Maintains equal oil distance while varying the approach and avoiding roads.</summary>
    private Point HomeWell(Point p, int index)
    {
        Point[] offsets = [new(10, 0), new(8, 6), new(6, 8), new(0, 10), new(-6, 8), new(-8, 6),
            new(-10, 0), new(-8, -6), new(-6, -8), new(0, -10), new(6, -8), new(8, -6)];
        for (int j = 0; j < offsets.Length; j++)
        {
            Point well = p + offsets[(seed + index * 5 + j * 7) % offsets.Length];
            if (Land.Map.Tiles[well.X, well.Y].Terrain == Open && Clear(well, 3) &&
                objectives.All(other => Distance(well, other) >= 64))
            {
                objectives.Add(well);
                return well;
            }
        }

        throw new InvalidOperationException($"{name} has no suitable well near {p}.");
    }

    /// <summary>Protects buildable terrain around each starting force and drill site.</summary>
    private bool Clear(Point p, int radius)
    {
        for (int dy = -radius; dy <= radius; dy++)
        for (int dx = -radius; dx <= radius; dx++)
        {
            if (dx * dx + dy * dy > radius * radius) continue;
            if (Land.Map.Tiles[p.X + dx, p.Y + dy].Terrain is not (Open or Road)) return false;
        }
        return true;
    }

    /// <summary>Returns squared distance in map cells.</summary>
    private static int Distance(Point a, Point b) =>
        (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
}
