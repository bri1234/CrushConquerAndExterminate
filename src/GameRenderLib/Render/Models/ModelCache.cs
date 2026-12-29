using System.Text.Json;
using GameCoreLib.Entity;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Shares a single calibration across the detail levels loaded for each definition.</summary>
internal sealed class ModelCache : IDisposable
{
    /// <summary>One entry in the supplied model manifest.</summary>
    private sealed record Entry(string Name, string Faction, string[] Lods, ModelCalibration Calibration);

    private bool _detailed = true;
    private readonly GraphicsDevice _device;
    private readonly string _root;
    private readonly Dictionary<string, Entry> _entries = [];
    private readonly Dictionary<(int Id, int Detail), ModelMesh?> _meshes = [];

    /// <summary>Reads the local catalog once. Missing files leave the model unavailable.</summary>
    internal ModelCache(GraphicsDevice device, string root)
    {
        _device = device;
        _root = root;
        string manifest = Path.Combine(root, "models.json");
        if (!File.Exists(manifest))
        {
            return;
        }

        try
        {
            var entries = JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(manifest), JsonSerializerOptions.Web);
            foreach (Entry entry in entries ?? [])
            {
                if (entry is { Name.Length: > 0, Lods.Length: > 0, Calibration.IsValid: true })
                {
                    _entries[entry.Name] = entry;
                }
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Cannot read {0}: {1}", manifest, error.Message);
        }
    }

    /// <summary>Release unused normal and material maps when switching to or from basic shading.</summary>
    internal void SetQuality(GraphicsQuality quality)
    {
        bool detailed = quality != GraphicsQuality.Low;
        if (_detailed != detailed)
        {
            ClearMeshes();
            _detailed = detailed;
        }
    }

    /// <summary>Selects the required geometry directly from the calibrated diameter.</summary>
    internal ModelMesh? Resolve(int id, GameEntity entity, float zoom)
    {
        if (ModelCatalog.Name(id) is not string name || !_entries.TryGetValue(name, out Entry? entry))
        {
            return null;
        }

        int detail = DetailLevel(entity, entry.Calibration.Diameter * zoom);
        return Load(id, detail, entry) ?? Load(id, 2, entry) ?? Load(id, 1, entry) ?? Load(id, 0, entry);
    }

    /// <summary>Keeps structures at full detail and selects unit geometry by projected diameter.</summary>
    internal static int DetailLevel(GameEntity entity, float diameter) => entity is StructureEntity ? 0 : diameter switch
    {
        < 48 => 2,
        < 108 => 1,
        _ => 0,
    };

    /// <summary>Uploads an asset once and remembers unavailable levels to avoid repeated disk access.</summary>
    private ModelMesh? Load(int id, int detail, Entry entry)
    {
        if (_meshes.TryGetValue((id, detail), out ModelMesh? mesh))
        {
            return mesh;
        }

        if (detail < entry.Lods.Length && !string.IsNullOrEmpty(entry.Lods[detail]))
        {
            string path = Path.Combine(_root, entry.Lods[detail]);
            try
            {
                if (File.Exists(path))
                {
                    Enum.TryParse(entry.Faction, out GameSpriteFaction faction);
                    mesh = ModelMesh.Load(_device, path, entry.Calibration, faction, _detailed);
                }
            }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
                or SharpGLTF.Validation.ModelException)
            {
                System.Diagnostics.Trace.TraceWarning("Cannot load {0}: {1}", path, error.Message);
            }
        }

        _meshes[(id, detail)] = mesh;
        return mesh;
    }

    /// <summary>Releases all detail levels when the map is disposed.</summary>
    public void Dispose() => ClearMeshes();

    /// <summary>Releases the loaded mesh buffers but retains the asset manifest.</summary>
    private void ClearMeshes()
    {
        foreach (ModelMesh? mesh in _meshes.Values)
        {
            mesh?.Dispose();
        }

        _meshes.Clear();
    }
}
