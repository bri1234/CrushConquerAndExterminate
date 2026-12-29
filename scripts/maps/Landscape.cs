using GameCoreLib.Enums;
using GameCoreLib.Map;
using Microsoft.Xna.Framework;
using static System.Math;
using static GameCoreLib.Enums.TerrainAttribute;

/// <summary>Paints map-scale landforms in tile coordinates. All variation is baked into the CCE.</summary>
internal sealed class Landscape(int width, int height, int seed)
{
    internal GameMap Map { get; } = new(width, height);

    /// <summary>Interpolates a reproducible grid of signed samples at the desired wavelength.</summary>
    private double Noise(double x, double y, double scale, int channel)
    {
        x /= scale;
        y /= scale;
        int i = (int)Floor(x), j = (int)Floor(y);
        double u = x - i, v = y - j;
        u *= u * (3 - 2 * u);
        v *= v * (3 - 2 * v);

        double top = Hash(i, j, channel) * (1 - u) + Hash(i + 1, j, channel) * u;
        double bottom = Hash(i, j + 1, channel) * (1 - u) + Hash(i + 1, j + 1, channel) * u;
        return top * (1 - v) + bottom * v;
    }

    /// <summary>Uses the same integer mixing on every platform and does not depend on paint order.</summary>
    private double Hash(int x, int y, int channel)
    {
        uint h = unchecked((uint)(x * 73856093 ^ y * 19349663 ^ seed * 83492791 ^ channel * 390187));
        h = unchecked((h ^ h >> 16) * 0x7feb352d);
        h = unchecked((h ^ h >> 15) * 0x846ca68b);
        return (h ^ h >> 16) / 2147483648.0 - 1;
    }

    /// <summary>Draws a river, inlet or lake with widening bends and irregular banks.</summary>
    internal void Water(params (int X, int Y, int Radius)[] points) => Paint(DeepWater, points);

    /// <summary>Draws a dense stand or an eroded belt of boulders and rubble.</summary>
    internal void Patch(TerrainAttribute type, params (int X, int Y, int Radius)[] points) => Paint(type, points);

    /// <summary>Follows a contour. The lower ground is to the right in the direction of travel.</summary>
    internal void Ridge(params (int X, int Y)[] points) =>
        Paint(CliffSouth, points.Select(p => (p.X, p.Y, 1)).ToArray());

    /// <summary>Creates a narrow track and widens it where it crosses water or a rock ledge.</summary>
    internal void Track(params (int X, int Y)[] points) =>
        Paint(Road, points.Select(p => (p.X, p.Y, 1)).ToArray());

    /// <summary>Paints connected tapered segments, with less lateral variation for roads and cliffs.</summary>
    private void Paint(TerrainAttribute type, (int X, int Y, int Radius)[] points)
    {
        bool linear = type is CliffSouth or Road;
        int margin = points.Max(p => p.Radius) + 7;
        int left = Max(0, points.Min(p => p.X) - margin);
        int right = Min(width - 1, points.Max(p => p.X) + margin);
        int top = Max(0, points.Min(p => p.Y) - margin);
        int bottom = Min(height - 1, points.Max(p => p.Y) + margin);
        for (int y = top; y <= bottom; y++)
        for (int x = left; x <= right; x++)
        {
            double u = x + Bend(x, y, 0) * (linear ? .42 : 1);
            double v = y + Bend(x, y, 3) * (linear ? .42 : 1);
            double distance = double.MaxValue;
            var terrain = type;
            for (int i = 0; i < Max(1, points.Length - 1); i++)
            {
                var a = points[i];
                var b = points[Min(i + 1, points.Length - 1)];
                double dx = b.X - a.X, dy = b.Y - a.Y;
                double t = Clamp(((u - a.X) * dx + (v - a.Y) * dy) / Max(1, dx * dx + dy * dy), 0, 1);
                double ex = u - a.X - dx * t, ey = v - a.Y - dy * t;
                double d = Sqrt(ex * ex + ey * ey) - (a.Radius + t * (b.Radius - a.Radius));
                if (d >= distance) continue;
                distance = d;
                if (type == CliffSouth) terrain = Downhill(-dy, dx);
            }

            ref var tile = ref Map.Tiles[x, y];
            if (type == Road)
            {
                bool crossing = tile.Terrain is >= ShallowWater and <= CliffSouthEast;
                if (distance <= (crossing ? 1.9 : .4)) tile.Terrain = Road;
            }
            else if (type == DeepWater)
            {
                if (distance <= 0 && tile.Terrain != DeepWater)
                    tile.Terrain = distance < -1.65 ? DeepWater : MediumWater;
                else if (distance <= 1.1 && tile.Terrain == Open) tile.Terrain = ShallowWater;
            }
            else if (distance <= (linear ? .12 : .75 * Noise(x, y, 1.8, 7)))
                tile.Terrain = terrain;
        }
    }

    /// <summary>Combines broad bends, short spurs and fine weathering without a repeating pattern.</summary>
    private double Bend(int x, int y, int channel) =>
        3.9 * Noise(x, y, 15, channel) + 1.6 * Noise(x, y, 6, channel + 1) + .56 * Noise(x, y, 2.4, channel + 2);

    /// <summary>Converts a screen-space normal to one of the eight downhill tile directions.</summary>
    private static TerrainAttribute Downhill(double x, double y)
    {
        if (Abs(x) < Abs(y) * .414) return y > 0 ? CliffSouth : CliffNorth;
        if (Abs(y) < Abs(x) * .414) return x > 0 ? CliffEast : CliffWest;
        if (x < 0) return y > 0 ? CliffSouthWest : CliffNorthWest;
        return y > 0 ? CliffSouthEast : CliffNorthEast;
    }

    /// <summary>Draws a surveyed section of street, dock, industrial block or shipping channel.</summary>
    internal void Block(TerrainAttribute terrain, int x, int y, int w, int h) =>
        GameMapGenerationLib.Terrain.TerrainShapes.Fill(Map, new(x, y, w, h), terrain);

    /// <summary>Places local groups of vegetation and rocky ground in the gaps between large features.</summary>
    internal void Scatter(TerrainAttribute cover, List<Point> bases, List<Point> objectives)
    {
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            ref var tile = ref Map.Tiles[x, y];
            if (tile.Terrain != Open) continue;
            double field = .51 * Noise(x, y, 17, 8) + .36 * Noise(x, y, 5, 9) + .23 * Noise(x, y, 2, 10);
            if (Abs(field) < .44) continue;
            var cell = new Point(x, y);
            if (bases.Any(p => (p - cell).ToVector2().LengthSquared() <= 121) ||
                objectives.Any(p => (p - cell).ToVector2().LengthSquared() <= 16)) continue;
            if (field > .51) tile.Terrain = cover;
            else if (field < -.50) tile.Terrain = Impassable;
            else if (field > .44 && cover != Impassable) tile.Terrain = InfantryOnly;
        }
    }
}
