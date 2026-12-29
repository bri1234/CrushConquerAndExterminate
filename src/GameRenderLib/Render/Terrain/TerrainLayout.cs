using GameCoreLib.Enums;
using GameCoreLib.Map;

namespace GameCoreLib.Render;

/// <summary>Scenery roles shared by all material sets. Values match the order of the packed sprites.</summary>
internal enum SceneryKind { Cliff, Station, Tree, Rocks, Plant, Brush, Outcrop, Scrap, Thicket }

/// <summary>Center in tile coordinates and independent depth at the object's ground contact.</summary>
internal readonly record struct Scenery(SceneryKind Kind, float X, float Y, float Scale, bool Detail = false)
{
    internal int Depth => Kind is SceneryKind.Brush or SceneryKind.Plant ? int.MinValue : (int)((Y + Scale * (Kind switch
    {
        SceneryKind.Tree => .82f,
        SceneryKind.Station => .75f,
        SceneryKind.Cliff => .56f,
        SceneryKind.Outcrop or SceneryKind.Thicket => .38f,
        _ => .14f,
    })) * MapTile.HeightInPixels);
}

/// <summary>Builds compact control maps and scenery anchors from the simulation grid.</summary>
internal static class TerrainLayout
{
    /// <summary>Chooses the same visual terrain for the map and its overview.</summary>
    internal static TerrainAttribute VisualType(GameMap map, int x, int y, TerrainStyle style)
    {
        var type = style == TerrainStyle.RuinedCity ? CityTerrain.Classify(map, x, y) : map.Tiles[x, y].Terrain;
        if (type is not (TerrainAttribute.CliffSouthWest or TerrainAttribute.CliffSouthEast)) return type;

        // At an inside corner the side bank continues towards the camera. Stop
        // the front wall at that bank instead of projecting it across the shelf.
        var side = type == TerrainAttribute.CliffSouthWest ? TerrainAttribute.CliffWest : TerrainAttribute.CliffEast;
        int row = y + 1;
        while (row < map.HeightInTiles && map.Tiles[x, row].Terrain == type) row++;
        return row < map.HeightInTiles && map.Tiles[x, row].Terrain == side ? side : type;
    }

    /// <summary>Encodes road, water coverage, depth and eroded ground for linear interpolation.</summary>
    internal static Color Surface(TerrainAttribute type, TerrainStyle style = TerrainStyle.MapArtwork) => type switch
    {
        TerrainAttribute.Road or >= TerrainAttribute.DownhillRoadSouth and <= TerrainAttribute.DownhillRoadSouthEast
            => new Color(255, 0, 0, 0),
        TerrainAttribute.ShallowWater => new Color(0, 255, 45, 0),
        TerrainAttribute.MediumWater => new Color(0, 255, 152, 0),
        TerrainAttribute.DeepWater => new Color(0, 255, 255, 0),
        TerrainAttribute.Swamp => new Color(0, 164, 0, 200),
        TerrainAttribute.Open => Color.Transparent,
        TerrainAttribute.NoBuild when style == TerrainStyle.RuinedCity => new Color(255, 0, 0, 0),
        TerrainAttribute.NoBuild => new Color(0, 0, 0, 130),
        TerrainAttribute.InfantryOnly => new Color(0, 0, 0, 190),
        _ => new Color(0, 0, 0, 255),
    };

    /// <summary>Encodes slope lighting, cliff faces, road crossings and a categorical terrain marker.</summary>
    internal static Color Detail(GameMap map, int x, int y)
        => Detail(map, x, y, map.Tiles[x, y].Terrain);

    /// <summary>Computes features for the visible terrain without writing to the simulation grid.</summary>
    internal static Color Detail(GameMap map, int x, int y, TerrainAttribute type)
    {
        // The map names the lower side. Store the downhill unit vector in R/B and
        // coverage in G so the shader can interpolate corners without blending angles.
        // Components use 128 as zero, with diagonal offsets of round(127 / sqrt(2)).
        if (type is >= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast)
        {
            return type switch
            {
                TerrainAttribute.CliffSouth => new Color(128, 255, 255, 0),
                TerrainAttribute.CliffNorth => new Color(128, 255, 1, 0),
                TerrainAttribute.CliffWest => new Color(1, 255, 128, 0),
                TerrainAttribute.CliffEast => new Color(255, 255, 128, 0),
                TerrainAttribute.CliffNorthWest => new Color(38, 255, 38, 0),
                TerrainAttribute.CliffNorthEast => new Color(218, 255, 38, 0),
                TerrainAttribute.CliffSouthWest => new Color(38, 255, 218, 0),
                _ => new Color(218, 255, 218, 0),
            };
        }

        if (type is >= TerrainAttribute.DownhillSouth and <= TerrainAttribute.DownhillRoadSouthEast)
        {
            int direction = (type - TerrainAttribute.DownhillSouth) % 8;
            int light = direction switch { 0 or 2 => 187, 1 or 3 => 67, 6 => 215, 5 => 42, _ => 128 };
            return new Color(light, 0, 0, 0);
        }

        if (type == TerrainAttribute.Road)
        {
            bool Water(int u, int v) => u >= 0 && v >= 0 && u < map.WidthInTiles && v < map.HeightInTiles &&
                map.Tiles[u, v].Terrain is >= TerrainAttribute.ShallowWater and <= TerrainAttribute.DeepWater;
            bool Bank(int dx, int dy) => Water(x + dx, y + dy) ||
                (map.Tiles[x + dx, y + dy].Terrain == TerrainAttribute.Road && Water(x + 2 * dx, y + 2 * dy));
            if (x > 0 && y > 0 && x < map.WidthInTiles - 1 && y < map.HeightInTiles - 1)
            {
                if (Bank(0, 1) && Bank(0, -1)) return new Color(128, 0, 122, 0);
                if (Bank(1, 0) && Bank(-1, 0)) return new Color(128, 0, 255, 0);
            }
        }

        int marker = type switch
        {
            TerrainAttribute.Underground => 255,
            TerrainAttribute.NoGo or TerrainAttribute.Impassable => 194,
            TerrainAttribute.InfantryOnly => 131,
            TerrainAttribute.NoBuild => 67,
            _ => 0,
        };
        return new Color(128, 0, 0, marker);
    }

    /// <summary>Derives repeatable prop placements. Large ruins require an entirely blocked footprint.</summary>
    internal static IEnumerable<Scenery> Populate(GameMap map, TerrainStyle style = TerrainStyle.MapArtwork)
    {
        int width = map.WidthInTiles;
        int height = map.HeightInTiles;
        bool classic = style.IsClassic();
        bool city = style == TerrainStyle.RuinedCity;
        var occupied = new bool[width, height];
        var stations = new bool[width, height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (occupied[x, y]) continue;

                var type = VisualType(map, x, y, style);
                int seed = Variant(x, y);
                float cx = x + .35f + (seed >> 5) % 31 * .01f;
                float cy = y + .36f + (seed >> 11) % 27 * .01f;
                float scale = .8f + seed % 39 * .01f;
                switch (type)
                {
                    case >= TerrainAttribute.CliffSouth and <= TerrainAttribute.CliffSouthEast:
                        // Only the camera-facing slopes can carry full-height rock sprites.
                        if (classic || !FacesCamera(type)) break;

                        int span = 1;
                        int limit = 3 + seed % 3;
                        while (span < limit && x + span < width &&
                            FacesCamera(VisualType(map, x + span, y, style)))
                        {
                            occupied[x + span, y] = true;
                            span++;
                        }

                        if (span < 3)
                        {
                            yield return new(SceneryKind.Outcrop, cx, cy - .32f, scale * 1.21f);
                            if (span == 2)
                            {
                                yield return new(SceneryKind.Outcrop, cx + .96f, cy - .4f, 1.33f - (scale - .8f));
                            }
                        }
                        else
                        {
                            yield return new(SceneryKind.Cliff, x + span * .5f, cy - .24f, span * .224f);
                        }

                        if (seed % 3 == 0)
                        {
                            yield return new(SceneryKind.Brush, cx, cy + .27f, .52f * scale, true);
                        }
                        break;
                    case TerrainAttribute.NoGo:
                    case TerrainAttribute.Impassable:
                        if (classic && type == TerrainAttribute.NoGo)
                        {
                            if (NearBank(map, x, y)) break;
                            if (city)
                            {
                                if (seed % 7 == 0)
                                    yield return new(SceneryKind.Tree, cx, cy - .62f, .84f);
                                else if (seed % 3 == 0)
                                    yield return new(SceneryKind.Plant, cx, cy, .57f * scale);
                            }
                            else if (style == TerrainStyle.OchreDesert)
                            {
                                if (seed % 5 < 2)
                                    yield return new(SceneryKind.Thicket, cx, cy - .24f, scale * 1.18f);
                                else if (seed % 5 == 2)
                                    yield return new(SceneryKind.Plant, cx, cy, scale * .64f);
                                else
                                    yield return new(SceneryKind.Tree, cx, cy - .57f, scale * .86f);
                            }
                            else
                            {
                                yield return new(SceneryKind.Outcrop, cx, cy - .23f, scale * .83f);
                            }
                            break;
                        }

                        if ((city || seed % 6 == 0) && FitsStation(x, y))
                        {
                            for (int v = y; v < y + 2; v++)
                            {
                                for (int u = x; u < x + 3; u++)
                                {
                                    occupied[u, v] = true;
                                }
                            }

                            stations[x, y] = true;
                            float size = style switch
                            {
                                TerrainStyle.OliveGrassland => 1.29f,
                                TerrainStyle.RuinedCity => .91f + (seed % 32) * .01f,
                                _ => .78f,
                            };
                            float centerY = classic ? y + .95f - size * .72f : cy + .03f;
                            yield return new(SceneryKind.Station, x + 1.5f, centerY, size);
                        }
                        else
                        {
                            if (city)
                            {
                                if (seed % 4 == 0)
                                    yield return new(seed % 12 == 0 ? SceneryKind.Scrap : SceneryKind.Plant, cx, cy, scale);
                                break;
                            }

                            var kind = (seed % 11) switch
                            {
                                0 when !NearBank(map, x, y) => SceneryKind.Scrap,
                                1 or 2 => SceneryKind.Thicket,
                                3 or 4 => SceneryKind.Outcrop,
                                _ => SceneryKind.Rocks,
                            };
                            yield return new(kind, cx, cy - .13f, scale * .82f);
                        }
                        break;
                    case TerrainAttribute.Trees:
                        if (!city && seed % 4 == 0)
                            yield return new(SceneryKind.Thicket, cx, cy - .32f, scale);
                        else
                            yield return new(SceneryKind.Tree, cx, cy - .59f * scale, .73f * scale);
                        break;
                    case TerrainAttribute.InfantryOnly:
                    case TerrainAttribute.Swamp:
                        if (seed % 2 == 0) yield return new(SceneryKind.Brush, cx, cy, .61f * scale);
                        break;
                    case TerrainAttribute.NoBuild:
                        if (!city && seed % 3 == 0) yield return new(SceneryKind.Plant, cx, cy, .48f * scale);
                        break;
                    case TerrainAttribute.Open:
                        if (city) break;
                        if (seed % (style == TerrainStyle.OchreDesert ? 13 : 29) == 0)
                        {
                            float grassSize = style == TerrainStyle.OchreDesert ? .51f : .34f;
                            yield return new(SceneryKind.Brush, cx, cy, grassSize * scale, true);
                        }
                        else if (seed % 8 == 0 && NearBank(map, x, y))
                        {
                            yield return new(SceneryKind.Plant, cx, cy, .38f * scale, true);
                        }
                        break;
                }
            }
        }

        bool FitsStation(int left, int top)
        {
            if (left + 3 > width || top + 2 > height) return false;

            // Reserve room between large silhouettes on continuous blocks of rubble.
            for (int v = Math.Max(0, top - 4); v <= top; v++)
            {
                int gap = city ? 3 : 6;
                for (int u = Math.Max(0, left - gap); u <= Math.Min(width - 1, left + gap); u++)
                {
                    if (stations[u, v]) return false;
                }
            }

            for (int v = top; v < top + 2; v++)
            {
                for (int u = left; u < left + 3; u++)
                {
                    if (classic && map.Tiles[u, v].Terrain != TerrainAttribute.Impassable) return false;
                    if (occupied[u, v] || map.Tiles[u, v].Terrain is not
                        (TerrainAttribute.Impassable or TerrainAttribute.NoGo))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    /// <summary>The isometric camera looks north, so a southward drop exposes its face.</summary>
    private static bool FacesCamera(TerrainAttribute type) =>
        type is TerrainAttribute.CliffSouth or TerrainAttribute.CliffSouthWest or TerrainAttribute.CliffSouthEast;

    /// <summary>Identifies shoreline edges for small vegetation outside the water.</summary>
    private static bool NearBank(GameMap map, int x, int y)
    {
        for (int v = Math.Max(0, y - 1); v <= Math.Min(map.HeightInTiles - 1, y + 1); v++)
        {
            for (int u = Math.Max(0, x - 1); u <= Math.Min(map.WidthInTiles - 1, x + 1); u++)
            {
                if (map.Tiles[u, v].Terrain is >= TerrainAttribute.ShallowWater and <= TerrainAttribute.DeepWater)
                    return true;
            }
        }

        return false;
    }

    /// <summary>Blend sand and exposed soil in irregular patches several tiles wide.</summary>
    internal static byte DesertErosion(int x, int y)
    {
        float u = x / 5f;
        float v = y / 4f;
        int left = (int)u;
        int top = (int)v;
        float a = MathHelper.SmoothStep(Variant(left, top) & 255, Variant(left + 1, top) & 255, u - left);
        float b = MathHelper.SmoothStep(Variant(left, top + 1) & 255, Variant(left + 1, top + 1) & 255, u - left);
        return (byte)(MathHelper.SmoothStep(a, b, v - top) * .8f + (Variant(x, y) & 31));
    }

    /// <summary>Stable per-cell variation without consuming gameplay randomness.</summary>
    private static int Variant(int x, int y)
    {
        uint value = unchecked((uint)x * 374761393u + (uint)y * 668265263u);
        value = unchecked((value ^ (value >> 13)) * 1274126177u);
        return (int)((value ^ (value >> 16)) & int.MaxValue);
    }
}
