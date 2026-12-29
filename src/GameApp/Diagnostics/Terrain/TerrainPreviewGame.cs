using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace GameApp.Diagnostics.Terrain;

/// <summary>Standalone visual review of map layers and world scale, independent of the installation dialog.</summary>
internal sealed class TerrainPreviewGame : Game
{
    private static readonly TerrainStyle[] Styles = Enum.GetValues<TerrainStyle>()
        .Where(style => style != TerrainStyle.MapArtwork).ToArray();

    private DryRiverScene? _scene;
    private KeyboardState _previous;
    private TimeSpan _time;
    private bool _paused;
    private float _zoom = 2;
    private Vector2 _center = new(320, 192);
    private TerrainStyle _style = TerrainStyle.DryRiver;
    private GraphicsQuality _quality = GraphicsQuality.High;

    /// <summary>Fits the entire 20 by 12 sample into a two-times view.</summary>
    internal TerrainPreviewGame()
    {
        _ = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1280,
            PreferredBackBufferHeight = 768,
            PreferredDepthStencilFormat = DepthFormat.Depth24,
        };
        IsMouseVisible = true;
    }

    /// <summary>Prepares the initial high quality sample.</summary>
    protected override void LoadContent()
    {
        _scene = new DryRiverScene(GraphicsDevice, _quality, _style);
        UpdateTitle();
    }

    /// <summary>Keeps the review controls and selected preset visible outside the map.</summary>
    private void UpdateTitle() =>
        Window.Title = $"{_style.Label()}  |  T style  |  {_quality}  {_zoom}x  |  1/2/3 quality   Z zoom   Arrows pan   Space pause   Hold Tab for ground   Esc exit";

    /// <summary>Releases the scene when the standalone window closes.</summary>
    protected override void UnloadContent() => _scene?.Dispose();

    /// <summary>Handles preset changes, pause, zoom and movement without writing any settings.</summary>
    protected override void Update(GameTime gameTime)
    {
        var keys = Keyboard.GetState();
        bool Pressed(Keys key) => keys.IsKeyDown(key) && _previous.IsKeyUp(key);
        if (Pressed(Keys.Escape))
        {
            Exit();
        }

        if (Pressed(Keys.Space))
        {
            _paused = !_paused;
        }

        if (Pressed(Keys.Z))
        {
            _zoom = _zoom == 2 ? 4 : 2;
        }

        var preset = Pressed(Keys.D1) ? GraphicsQuality.Low :
            Pressed(Keys.D2) ? GraphicsQuality.Medium : Pressed(Keys.D3) ? GraphicsQuality.High : _quality;
        if (_quality != preset || Pressed(Keys.T))
        {
            if (Pressed(Keys.T))
            {
                _style = Styles[(Array.IndexOf(Styles, _style) + 1) % Styles.Length];
            }

            _scene?.Dispose();
            _quality = preset;
            _scene = new DryRiverScene(GraphicsDevice, _quality, _style);
        }

        if (!_paused)
        {
            _time += gameTime.ElapsedGameTime;
        }

        var direction = new Vector2((keys.IsKeyDown(Keys.Right) ? 1 : 0) - (keys.IsKeyDown(Keys.Left) ? 1 : 0),
            (keys.IsKeyDown(Keys.Down) ? 1 : 0) - (keys.IsKeyDown(Keys.Up) ? 1 : 0));
        _center += direction * (float)gameTime.ElapsedGameTime.TotalSeconds * 152;
        _center = Vector2.Clamp(_center, HalfView, new Vector2(640, 384) - HalfView);
        if (Pressed(Keys.T) || Pressed(Keys.Z) || Pressed(Keys.D1) || Pressed(Keys.D2) || Pressed(Keys.D3))
        {
            UpdateTitle();
        }

        _previous = keys;
    }

    /// <summary>Gets the distance from the camera center to the visible edges in world pixels.</summary>
    private Vector2 HalfView => GraphicsDevice.Viewport.Bounds.Size.ToVector2() / (2 * _zoom);

    /// <summary>Allows direct inspection of the vehicles underneath the foreground.</summary>
    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        _scene!.Draw(_time, _zoom, (_center - HalfView).ToPoint(), _previous.IsKeyUp(Keys.Tab));
    }
}
