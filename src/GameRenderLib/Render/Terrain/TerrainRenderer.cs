using GameCoreLib.Map;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>Renders a continuous surface and merges visible static objects into the ground pass.</summary>
internal sealed class TerrainRenderer : IDisposable
{
    private readonly Effect _effect;
    private readonly Texture2D _noise;
    private TerrainArt? _art;
    private WeakReference<GameMap>? _map;
    private Texture2D? _surface;
    private Texture2D? _features;
    private Scenery[] _objects = [];
    private readonly List<Scenery> _visible = [];
    private int _next;
    private Rectangle _area;

    /// <summary>Optional authored placements for the standalone review map.</summary>
    internal IEnumerable<Scenery>? Placements { get; init; }

    /// <summary>Loads one shader and a small tileable noise texture independent of the selected style.</summary>
    internal TerrainRenderer(GraphicsDevice device)
    {
        using var stream = typeof(TerrainRenderer).Assembly.GetManifestResourceStream("Terrain.mgfxo")!;
        var code = new byte[stream.Length];
        stream.ReadExactly(code);
        _effect = new Effect(device, code);
        var bytes = new byte[128 * 128 * 4];
        new Random(5143).NextBytes(bytes);
        _noise = new Texture2D(device, 128, 128);
        _noise.SetData(bytes);
        _effect.Parameters["Grain"].SetValue(_noise);
    }

    /// <summary>Prepares a replacement pass or leaves the authored map artwork active.</summary>
    internal TerrainRenderer? Select(TerrainStyle style, GraphicsQuality quality)
    {
        bool low = quality == GraphicsQuality.Low;
        if (_art is null && style == TerrainStyle.MapArtwork) return null;

        if (_art?.Style != style || _art.Low != low)
        {
            if (_art?.Style != style)
            {
                _map = null;
            }

            _art?.Dispose();
            _art = null;
            if (style == TerrainStyle.MapArtwork)
            {
                _effect.Parameters["Materials"].SetValue((Texture2D?)null);
                _effect.Parameters["SceneryAtlas"].SetValue((Texture2D?)null);
                return null;
            }

            _art = new TerrainArt(_noise.GraphicsDevice, style, low);
            _effect.CurrentTechnique = _effect.Techniques[style.IsClassic() ? "Classic" : "Ground"];
            _effect.Parameters["LandscapeKind"].SetValue(style switch
            {
                TerrainStyle.OchreDesert => Vector3.UnitX,
                TerrainStyle.OliveGrassland => Vector3.UnitY,
                TerrainStyle.RuinedCity => Vector3.UnitZ,
                _ => Vector3.Zero,
            });
            _effect.Parameters["Materials"].SetValue(_art.Materials);
            _effect.Parameters["MaterialMeans"].SetValue(_art.MaterialMeans);
            _effect.Parameters["SceneryAtlas"].SetValue(_art.Props);
            _effect.Parameters["Shallow"].SetValue(style.Shallows().ToVector3());
        }

        return this;
    }

    /// <summary>Creates two RGBA control texels per tile. The pixel cost of the ground depends on the viewport.</summary>
    private void SetMap(GameMap map)
    {
        var style = _art!.Style;
        int width = map.WidthInTiles;
        int height = map.HeightInTiles;
        var surface = new Color[width * height];
        var features = new Color[surface.Length];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var type = TerrainLayout.VisualType(map, x, y, style);
                Color material = TerrainLayout.Surface(type, style);
                if (style == TerrainStyle.OchreDesert && type == Enums.TerrainAttribute.Open)
                {
                    material.A = TerrainLayout.DesertErosion(x, y);
                }

                surface[y * width + x] = material;
                features[y * width + x] = TerrainLayout.Detail(map, x, y, type);
            }
        }

        _surface?.Dispose();
        _features?.Dispose();
        _surface = new Texture2D(_noise.GraphicsDevice, width, height);
        _surface.SetData(surface);
        _features = new Texture2D(_noise.GraphicsDevice, width, height);
        _features.SetData(features);
        _effect.Parameters["Features"].SetValue(_features);
        _effect.Parameters["Dimensions"].SetValue(new Vector2(width, height));
        _objects = (Placements ?? TerrainLayout.Populate(map, style)).OrderBy(o => o.Depth).ToArray();
        _map = new WeakReference<GameMap>(map);
    }

    /// <summary>Draws the ground in one pass and selects visible objects for the subsequent depth merge.</summary>
    internal void Begin(SpriteBatch batch, GameMap map, Rectangle area, ModelView view,
        TimeSpan? time, bool ground, bool scenery)
    {
        if (_map is null || !_map.TryGetTarget(out var active) || !ReferenceEquals(map, active))
        {
            SetMap(map);
        }

        _area = area;
        _visible.Clear();
        _next = 0;
        bool high = view.Quality == GraphicsQuality.High;
        if (scenery)
        {
            var bounds = area;
            bounds.Inflate(128, 128);
            foreach (var item in _objects)
            {
                if (item.Depth > bounds.Bottom + 64) break;
                if ((high || !item.Detail) && bounds.Contains((int)(item.X * MapTile.WidthInPixels),
                    (int)(item.Y * MapTile.HeightInPixels)))
                {
                    _visible.Add(item);
                }
            }
        }

        if (!ground) return;

        _effect.Parameters["Time"].SetValue(high ? (float)(time.GetValueOrDefault().TotalSeconds % 2000) : 0);
        _effect.Parameters["Extra"].SetValue(high ? 1f : 0f);
        // Fade fine detail out at overview scale to limit shimmering while panning.
        _effect.Parameters["Sharpness"].SetValue(MathHelper.SmoothStep(0f, 1f, (view.Zoom - .25f) / .95f));
        batch.End();
        var transform = Matrix.CreateScale(view.Zoom);
        batch.Begin(blendState: BlendState.Opaque, samplerState: SamplerState.LinearClamp,
            rasterizerState: view.Rasterizer, effect: _effect, transformMatrix: transform);
        batch.Draw(_surface!, new Rectangle(-area.X, -area.Y, map.WidthInPixels, map.HeightInPixels), Color.White);
        batch.End();
        batch.Begin(samplerState: SamplerState.LinearClamp, rasterizerState: view.Rasterizer, transformMatrix: transform);
    }

    /// <summary>Flushes queued models only where scenery intervenes in depth order.</summary>
    internal void DrawUntil(SpriteBatch batch, int depth, ModelRenderer? models = null)
    {
        if (_next == _visible.Count || _visible[_next].Depth > depth) return;
        models?.Flush(batch);
        while (_next < _visible.Count && _visible[_next].Depth <= depth)
        {
            Scenery obj = _visible[_next++];
            Rectangle region = _art!.Source(obj.Kind);
            var position = new Vector2(obj.X * MapTile.WidthInPixels - _area.X, obj.Y * MapTile.HeightInPixels - _area.Y);
            int variant = ((int)(obj.X * 397) ^ (int)(obj.Y * 701)) & 15;
            bool vary = _art.Style == TerrainStyle.OchreDesert && obj.Kind != SceneryKind.Station;
            Color tint = vary ? new Color(255 - variant * 2, 247 - variant, 225 + variant * 2) : Color.White;
            SpriteEffects flip = vary && (variant & 1) != 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            batch.Draw(_art.Props, position, region, tint, 0, region.Size.ToVector2() * .5f,
                obj.Scale * (_art.Low ? .5f : .25f), flip, 0);
        }
    }

    /// <summary>Releases the active map, material and noise textures.</summary>
    public void Dispose()
    {
        _effect.Dispose();
        _surface?.Dispose();
        _features?.Dispose();
        _art?.Dispose();
        _noise.Dispose();
    }
}
