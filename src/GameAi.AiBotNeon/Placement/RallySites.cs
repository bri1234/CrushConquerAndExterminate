using GameCoreLib.Ai;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Placement;

/// <summary>Offers camp-relative alternatives on every side, without imposing a tactical preference.</summary>
public static class RallySites
{
    /// <summary>Enumerates a bounded set of distinct interior tiles; the caller verifies paths and building clearance.</summary>
    public static IEnumerable<Point> Create(AiWorldView world, Point home)
    {
        var seen = new HashSet<Point>();
        Point[] offsets = [new(10, 12), new(16, 12), new(10, 18), new(16, 18),
            new(-12, 0), new(12, 0), new(0, -12), new(0, 12), new(-12, -12), new(12, -12), new(-12, 12),
            new(-20, 0), new(20, 0), new(0, -20), new(0, 20), new(-16, -16)];
        foreach (var offset in offsets)
        {
            var point = home + offset;
            if (point.X < 3 || point.X >= world.MapView.WidthInTiles - 3) point.X = home.X - offset.X;
            if (point.Y < 3 || point.Y >= world.MapView.HeightInTiles - 3) point.Y = home.Y - offset.Y;
            if (world.MapView.IsInside(point.X, point.Y) && seen.Add(point)) yield return point;
        }
    }
}
