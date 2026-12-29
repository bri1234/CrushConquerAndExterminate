using System.Text.Json;
using System.Text.Json.Nodes;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using SharpGLTF.Schema2;

namespace GameSpriteExportApp;

/// <summary>Writes only numerical measurements into the existing model manifest.</summary>
internal static class ModelCalibrator
{
    /// <summary>Validates every model before replacing the catalog, preserving unrelated fields.</summary>
    internal static int Update(GameSpriteArchive archive, string manifest)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(manifest))!;
        var definitions = UnitDefinitionCatalog.All.Concat(UnitDefinitionCatalog.BunkerUnits)
            .Select(unit => unit.DefinitionId)
            .Concat(BuildingDefinitionCatalog.All.Select(building => building.Id))
            .Where(id => ModelCatalog.Name(id) is not null)
            .ToDictionary(id => ModelCatalog.Name(id)!, id => id);
        var entries = JsonNode.Parse(File.ReadAllText(manifest))?.AsArray()
            ?? throw new InvalidDataException("Missing model catalog.");
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
        foreach (JsonNode? entry in entries)
        {
            string? name = entry?["name"]?.GetValue<string>();
            if (name is null || !definitions.Remove(name, out int id) || entry?["lods"] is not JsonArray { Count: 3 } lods)
            {
                throw new InvalidDataException($"Invalid or duplicate model entry: {name}");
            }

            GameEntity entity = BuildingDefinitionCatalog.TryGet(id, out var building)
                ? StructureFactory.Create(building, FixedVector2.Zero, 0)
                : UnitFactory.Create(UnitDefinitionCatalog.Get(id), FixedVector2.Zero, 0, Guid.NewGuid(), 0);

            // Match the former runtime reference exactly, including its projected shadow and LOD thresholds.
            List<Vector3> points = ReadVertices(Path.Combine(directory, lods[2]!.GetValue<string>()));
            ModelAlignment fit = SpriteMeasurement.Measure(archive, entity, points);
            BoundingBox bounds = BoundingBox.CreateFromPoints(points);
            Vector3 size = (bounds.Max - bounds.Min) * fit.Scale;
            if (entity is StructureEntity)
            {
                bounds = BoundingBox.CreateFromPoints(ReadVertices(Path.Combine(directory, lods[0]!.GetValue<string>())));
            }

            var calibration = new ModelCalibration(fit.Scale, fit.Offset.X, fit.Offset.Y,
                Math.Max(size.X, Math.Max(size.Y, size.Z)), size.X * 1.1f,
                size.Z * ModelAlignment.SinElevation * 1.1f, bounds.Min.Y * fit.Scale, bounds.Max.Y * fit.Scale);
            if (!calibration.IsValid)
            {
                throw new InvalidDataException($"Invalid calibration for {name}.");
            }

            entry["calibration"] = JsonSerializer.SerializeToNode(calibration, options);
        }

        if (definitions.Count != 0)
        {
            throw new InvalidDataException($"Missing models: {string.Join(", ", definitions.Keys)}");
        }

        string temporary = manifest + ".tmp";
        File.WriteAllText(temporary, entries.ToJsonString(options) + Environment.NewLine);
        File.Move(temporary, manifest, overwrite: true);
        return entries.Count;
    }

    /// <summary>Transforms all mesh primitives into the same rest space used by the renderer.</summary>
    private static List<Vector3> ReadVertices(string path)
    {
        var points = new List<Vector3>();
        foreach (Node node in ModelRoot.Load(path).LogicalNodes)
        {
            if (node.Mesh is null)
            {
                continue;
            }

            Matrix transform = (Matrix)node.WorldMatrix;
            foreach (MeshPrimitive primitive in node.Mesh.Primitives)
            {
                foreach (var vertex in primitive.GetVertexAccessor("POSITION").AsVector3Array())
                {
                    points.Add(Vector3.Transform(vertex, transform));
                }
            }
        }

        return points;
    }
}
