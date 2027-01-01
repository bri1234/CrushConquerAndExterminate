/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameApp.GameScreen;
using GameCoreLib.Render;
using GameApp.UI;
using Microsoft.Extensions.Logging;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application;

/// <summary>
/// Owns the editable settings state, its dialog, and the persistence of confirmed settings.
/// </summary>
internal sealed class SettingsScreenController : IDisposable
{
    private const int MusicVolumeStepPercent = 10;
    private const int SoundEffectsVolumeStepPercent = 10;

    private readonly ISettingsScreenHost _host;
    private readonly GameSettings _settings;
    private readonly GameSettingsStore _settingsStore;
    private readonly ILogger _logger;
    private SettingsDialogRenderer? _renderer;
    private MapDragMode _selectedMapDragMode = MapDragMode.MoveViewport;
    private GameLanguage _selectedLanguage;
    private GraphicsQuality? _selectedGraphicsQuality;
    private GraphicsQuality? _recommendation;

    /// <summary>Gets the world scale to preview when running the graphics test.</summary>
    internal float SelectedRenderScale { get; private set; }

    private int _selectedFrameRateLimit;
    internal event Action? GraphicsTestRequested;
    private TerrainStyle _selectedTerrainStyle;
    private MinimapSize _selectedMinimapSize = GameSettings.DefaultMinimapSize;
    private int _selectedMusicVolumePercent = GameSettings.DefaultMusicVolumePercent;
    private int _selectedSoundEffectsVolumePercent =
        GameSettings.DefaultSoundEffectsVolumePercent;
    private int _selectedAutosaveIntervalMinutes = GameSettings.DefaultAutosaveIntervalMinutes;
    private bool _selectedControlHints;
    private bool? _draggingMusic;
    private bool _selectedHttpDiagnosticsEnabled = true;
    private readonly Func<string>? _httpDiagnosticsStatus;

    /// <summary>Gets the screen restored after the settings dialog closes.</summary>
    internal ApplicationScreen ReturnScreen { get; private set; } = ApplicationScreen.MainMenu;

    /// <summary>Gets the status line shown below the settings rows.</summary>
    internal string StatusText { get; private set; } = "Configure game settings";

    /// <summary>
    /// Gets whether the settings dialog was opened from a running match.
    /// </summary>
    private bool IsOpenedDuringMatch => ReturnScreen == ApplicationScreen.MultiplayerGame;

    /// <summary>
    /// Creates the settings controller for the loaded application settings.
    /// </summary>
    /// <param name="host">The application services the settings screen depends on.</param>
    /// <param name="settings">The currently applied settings.</param>
    /// <param name="settingsStore">The store persisting confirmed settings.</param>
    /// <param name="logger">The logger recording recoverable settings failures.</param>
    /// <param name="httpDiagnosticsStatus">The current HTTP listener status, when hosted by the application.</param>
    internal SettingsScreenController(
        ISettingsScreenHost host,
        GameSettings settings,
        GameSettingsStore settingsStore,
        ILogger logger,
        Func<string>? httpDiagnosticsStatus = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(logger);
        _host = host;
        _settings = settings;
        _settingsStore = settingsStore;
        _logger = logger;
        _httpDiagnosticsStatus = httpDiagnosticsStatus;
        _selectedHttpDiagnosticsEnabled = settings.HttpDiagnosticsEnabled;
        _selectedMusicVolumePercent = settings.MusicVolumePercent;
        _selectedSoundEffectsVolumePercent = settings.SoundEffectsVolumePercent;
        _selectedAutosaveIntervalMinutes = settings.AutosaveIntervalMinutes;
        _selectedLanguage = settings.Language;
        LoadGraphicsSelection();
        _selectedTerrainStyle = settings.TerrainStyle;
        _selectedMinimapSize = settings.MinimapSize;
    }

    /// <summary>
    /// Creates the dialog graphics after the graphics device became available.
    /// </summary>
    /// <param name="graphicsDevice">The device the dialog textures are created on.</param>
    internal void LoadContent(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _renderer = new SettingsDialogRenderer(graphicsDevice);
    }

    /// <summary>
    /// Replaces the status line, for example after a failed startup asset load.
    /// </summary>
    /// <param name="status">The new status text.</param>
    internal void SetStatus(string status)
    {
        ArgumentNullException.ThrowIfNull(status);
        StatusText = status;
    }

    /// <summary>
    /// Opens the settings dialog with editable values reset to the applied settings.
    /// </summary>
    /// <param name="returnScreen">The screen restored after closing settings.</param>
    internal void Open(ApplicationScreen returnScreen)
    {
        ReturnScreen = returnScreen;
        _selectedMapDragMode = _host.MapDragMode;
        _selectedLanguage = _settings.Language;
        LoadGraphicsSelection();
        _selectedTerrainStyle = _settings.TerrainStyle;
        _selectedMinimapSize = _host.MinimapSize;
        _selectedMusicVolumePercent = _settings.MusicVolumePercent;
        _selectedSoundEffectsVolumePercent = _settings.SoundEffectsVolumePercent;
        _selectedAutosaveIntervalMinutes = _settings.AutosaveIntervalMinutes;
        _draggingMusic = null;
        _selectedControlHints = _settings.ShowControlHints;
        _selectedHttpDiagnosticsEnabled = _settings.HttpDiagnosticsEnabled;
        StatusText = "Configure game settings";
    }

    /// <summary>
    /// Marks the settings dialog as opened by a synchronized match pause.
    /// </summary>
    internal void PrepareForMatchPause()
    {
        ReturnScreen = ApplicationScreen.MultiplayerGame;
        _selectedMapDragMode = _host.MapDragMode;
        _selectedLanguage = _settings.Language;
        LoadGraphicsSelection();
        _selectedTerrainStyle = _settings.TerrainStyle;
        _selectedMinimapSize = _host.MinimapSize;
    }

    /// <summary>
    /// Discards the previewed values and restores the applied volumes.
    /// </summary>
    internal void Close()
    {
        _host.PreviewMusicVolume(_settings.MusicVolumePercent);
        _host.PreviewSoundEffectsVolume(_settings.SoundEffectsVolumePercent);
        _selectedMusicVolumePercent = _settings.MusicVolumePercent;
        _selectedSoundEffectsVolumePercent = _settings.SoundEffectsVolumePercent;
        _host.CloseSettings(ReturnScreen);
    }

    /// <summary>
    /// The settings rows whose value is cycled by clicking them.
    /// </summary>
    /// <remarks>
    /// Left and right click do the same thing to these rows in opposite directions, which is
    /// why they are declared once here instead of as two mirrored chains of hit tests. Rows
    /// that only answer a left click - the action buttons - stay in the
    /// left-click handler, because they have no opposite.
    /// </remarks>
    private static readonly (
        Func<UiMetrics, Rectangle> Bounds,
        Action<SettingsScreenController, int> Change)[] ValueRows =
    [
        (SettingsDialogRenderer.GetMapDragSettingBounds,
            static (controller, _) => controller.ToggleMapDragMode()),
        (SettingsDialogRenderer.GetMinimapSizeSettingBounds,
            static (controller, direction) => controller.CycleMinimapSize(direction)),
        (SettingsDialogRenderer.GetLanguageSettingBounds,
            static (controller, _) => controller.ToggleLanguage()),
        (SettingsDialogRenderer.GetGraphicsQualitySettingBounds,
            static (controller, direction) => controller.CycleGraphicsQuality(direction)),
        (SettingsDialogRenderer.GetRenderScaleSettingBounds,
            static (controller, direction) => controller.CycleRenderScale(direction)),
        (SettingsDialogRenderer.GetFrameRateLimitSettingBounds,
            static (controller, direction) => controller.CycleFrameRateLimit(direction)),
        (SettingsDialogRenderer.GetTerrainStyleSettingBounds,
            static (controller, direction) => controller.CycleTerrainStyle(direction)),
        (SettingsDialogRenderer.GetMusicVolumeSettingBounds,
            static (controller, direction) =>
                controller.ChangeMusicVolume(direction * MusicVolumeStepPercent)),
        (SettingsDialogRenderer.GetAutosaveSettingBounds,
            static (controller, direction) => controller.CycleAutosaveInterval(direction)),
        (SettingsDialogRenderer.GetControlHintsBounds,
            static (controller, _) => controller._selectedControlHints = !controller._selectedControlHints),
        (SettingsDialogRenderer.GetHttpDiagnosticsSettingBounds,
            static (controller, _) => controller.ToggleHttpDiagnostics()),
        (SettingsDialogRenderer.GetSoundEffectsVolumeSettingBounds,
            static (controller, direction) =>
                controller.ChangeSoundEffectsVolume(direction * SoundEffectsVolumeStepPercent)),
    ];

    /// <summary>
    /// Cycles the value of a clicked settings row.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="direction">One for the next value, minus one for the previous one.</param>
    /// <returns>Whether a row answered the click.</returns>
    private bool TryChangeSettingValue(
        Point mousePosition,
        UiMetrics metrics,
        int direction)
    {
        foreach ((Func<UiMetrics, Rectangle> bounds,
            Action<SettingsScreenController, int> change) in ValueRows)
        {
            Rectangle field = bounds(metrics);
            if (SettingsDialogRenderer.RowForValue(field, metrics.Scale).Contains(mousePosition))
            {
                change(this, ChoiceField.Direction(field, mousePosition, direction < 0));
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Processes a left click on one of the settings dialog actions.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void ProcessLeftClick(Point mousePosition, UiMetrics metrics)
    {
        if (CanTestGraphics && SettingsDialogRenderer.GetGraphicsTestBounds(metrics).Contains(mousePosition))
        {
            GraphicsTestRequested?.Invoke();
            return;
        }

        Rectangle music = SettingsDialogRenderer.GetMusicVolumeSettingBounds(metrics);
        Rectangle effects = SettingsDialogRenderer.GetSoundEffectsVolumeSettingBounds(metrics);
        if (SettingsDialogRenderer.SliderBounds(music, metrics.Scale).Contains(mousePosition) ||
            SettingsDialogRenderer.SliderBounds(effects, metrics.Scale).Contains(mousePosition))
        {
            _draggingMusic = music.Contains(mousePosition);
            UpdateSlider(mousePosition.X, true, metrics);
            return;
        }

        if (_renderer is null ||
            TryChangeSettingValue(mousePosition, metrics, direction: 1))
        {
            return;
        }

        if (SettingsDialogRenderer.GetApplyButtonBounds(metrics)
            .Contains(mousePosition))
        {
            Apply();
        }
        else if (SettingsDialogRenderer.GetBackButtonBounds(metrics)
            .Contains(mousePosition))
        {
            Close();
        }
    }

    /// <summary>Captures the pressed slider until release, even when the pointer leaves its track.</summary>
    internal void UpdateSlider(int x, bool held, UiMetrics metrics)
    {
        if (!held) _draggingMusic = null;
        if (_draggingMusic is not bool music) return;

        Rectangle field = music ? SettingsDialogRenderer.GetMusicVolumeSettingBounds(metrics)
            : SettingsDialogRenderer.GetSoundEffectsVolumeSettingBounds(metrics);
        int value = SettingsDialogRenderer.SliderPercent(SettingsDialogRenderer.SliderBounds(field, metrics.Scale), x);
        if (music && value != _selectedMusicVolumePercent) ChangeMusicVolume(value - _selectedMusicVolumePercent);
        if (!music && value != _selectedSoundEffectsVolumePercent) ChangeSoundEffectsVolume(value - _selectedSoundEffectsVolumePercent);
    }

    /// <summary>
    /// Processes a right click on a selectable settings value.
    /// </summary>
    /// <param name="mousePosition">The clicked screen position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void ProcessRightClick(Point mousePosition, UiMetrics metrics)
    {
        if (_renderer is not null &&
            !(CanTestGraphics && SettingsDialogRenderer.GetGraphicsTestBounds(metrics).Contains(mousePosition)))
        {
            TryChangeSettingValue(mousePosition, metrics, direction: -1);
        }
    }

    /// <summary>Previews the language name until the player applies the change.</summary>
    private void ToggleLanguage()
    {
        _selectedLanguage = _selectedLanguage == GameLanguage.English ? GameLanguage.German : GameLanguage.English;
        _host.PlayUiSelectionSound();
        StatusText = "Press Apply to change text and speech";
    }

    /// <summary>Changes the pending artwork preference without touching the map.</summary>
    private void CycleTerrainStyle(int direction)
    {
        TerrainStyle[] styles = Enum.GetValues<TerrainStyle>();
        int index = Array.IndexOf(styles, _selectedTerrainStyle);
        _selectedTerrainStyle = styles[(index + direction + styles.Length) % styles.Length];
        _host.PlayUiSelectionSound();
        StatusText = _selectedTerrainStyle.Label();
    }

    /// <summary>Changes the pending world scale without resizing the window.</summary>
    private void CycleRenderScale(int direction)
    {
        float[] values = GameSettings.RenderScales;
        int index = Array.IndexOf(values, SelectedRenderScale);
        SelectedRenderScale = values[(index + direction + values.Length) % values.Length];
        _host.PlayUiSelectionSound();
        StatusText = "Scales the game world while keeping the interface sharp";
    }

    /// <summary>Cycles through frame limits, including unlimited rendering.</summary>
    private void CycleFrameRateLimit(int direction)
    {
        int[] values = GameSettings.FrameRateLimits;
        int index = Array.IndexOf(values, _selectedFrameRateLimit);
        _selectedFrameRateLimit = values[(index + direction + values.Length) % values.Length];
        _host.PlayUiSelectionSound();
        StatusText = "Lower frame rates can reduce GPU load";
    }

    private bool CanTestGraphics => !IsOpenedDuringMatch;

    /// <summary>Restores the last applied preset and keeps the measured value across manual changes.</summary>
    private void LoadGraphicsSelection()
    {
        SelectedRenderScale = _settings.RenderScale;
        _selectedFrameRateLimit = _settings.FrameRateLimit;
        _recommendation = _settings.RecommendedGraphicsQuality;
        _selectedGraphicsQuality = _settings.AutomaticGraphicsQuality && _recommendation.HasValue
            ? null : _settings.GraphicsQuality;
    }

    /// <summary>Stages a new measurement until the player accepts the settings.</summary>
    internal void PreviewRecommendation(GraphicsQuality quality)
    {
        _recommendation = quality;
        _selectedGraphicsQuality = null;
        StatusText = GameText.Format("Recommended: {0}. Press Apply to use it.", GameText.Get(quality.ToString()));
    }

    /// <summary>Cycles through automatic and the three manual presets without changing the live renderer.</summary>
    private void CycleGraphicsQuality(int direction)
    {
        GraphicsQuality?[] values = IsOpenedDuringMatch && _recommendation is null
            ? [GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High]
            : [null, GraphicsQuality.Low, GraphicsQuality.Medium, GraphicsQuality.High];
        int index = Array.IndexOf(values, _selectedGraphicsQuality);
        _selectedGraphicsQuality = values[(index + direction + values.Length) % values.Length];
        _host.PlayUiSelectionSound();
        StatusText = _selectedGraphicsQuality switch
        {
            null when _recommendation is null => "Press Apply to run the graphics test",
            null => "Use the last graphics test result",
            GraphicsQuality.Low => "Basic lighting for slower graphics cards",
            GraphicsQuality.Medium => "Detailed materials and environment reflections",
            _ => "Detailed materials, dynamic shadows and ambient occlusion",
        };
    }

    /// <summary>
    /// Steps the minimap size through its five supported values.
    /// </summary>
    /// <param name="direction">Positive for the next size, negative for the previous one.</param>
    private void CycleMinimapSize(int direction)
    {
        MinimapSize[] values = Enum.GetValues<MinimapSize>();
        int index = Array.IndexOf(values, _selectedMinimapSize);
        _selectedMinimapSize =
            values[((index + direction) % values.Length + values.Length) % values.Length];
        _host.PlayUiSelectionSound();
        StatusText = "Press Apply to save the selected minimap size";
    }

    /// <summary>
    /// Steps the autosave interval through its supported values.
    /// </summary>
    /// <param name="direction">Positive for the next value, negative for the previous one.</param>
    private void CycleAutosaveInterval(int direction)
    {
        int[] values = GameSettings.AutosaveIntervalMinuteValues;
        int index = Array.IndexOf(values, _selectedAutosaveIntervalMinutes);
        if (index < 0)
        {
            index = Array.IndexOf(values, GameSettings.DefaultAutosaveIntervalMinutes);
        }

        _selectedAutosaveIntervalMinutes =
            values[((index + direction) % values.Length + values.Length) % values.Length];
        _host.PlayUiSelectionSound();
    }

    /// <summary>
    /// Draws the settings dialog above the already drawn background screen.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics)
    {
        _renderer?.Draw(
            spriteBatch,
            font,
            new SettingsDialogView(
                StatusText,
                _selectedMapDragMode,
                _selectedMinimapSize,
                _selectedMusicVolumePercent,
                _selectedSoundEffectsVolumePercent,
                _selectedAutosaveIntervalMinutes)
            {
                Language = _selectedLanguage,
                RenderScale = SelectedRenderScale,
                FrameRateLimit = _selectedFrameRateLimit,
                GraphicsQuality = _selectedGraphicsQuality,
                Recommendation = _recommendation,
                CanTestGraphics = CanTestGraphics,
                TerrainStyle = _selectedTerrainStyle,
                ShowControlHints = _selectedControlHints,
                HttpDiagnosticsEnabled = _selectedHttpDiagnosticsEnabled,
                HttpDiagnosticsStatus = _selectedHttpDiagnosticsEnabled && _settings.HttpDiagnosticsEnabled
                    ? _httpDiagnosticsStatus?.Invoke() : null
            },
            mousePosition,
            metrics);
    }

    /// <summary>
    /// Releases the generated dialog textures.
    /// </summary>
    public void Dispose() => _renderer?.Dispose();

    /// <summary>Toggles the persisted local diagnostic listener option without applying it prematurely.</summary>
    private void ToggleHttpDiagnostics()
    {
        _selectedHttpDiagnosticsEnabled = !_selectedHttpDiagnosticsEnabled;
        _host.PlayUiSelectionSound();
        StatusText = "Press Apply to change HTTP diagnostics (127.0.0.1:18765)";
    }

    /// <summary>
    /// Switches between the two supported map drag behaviors.
    /// </summary>
    private void ToggleMapDragMode()
    {
        _selectedMapDragMode = _selectedMapDragMode == MapDragMode.MoveViewport
            ? MapDragMode.MoveLandscape
            : MapDragMode.MoveViewport;
        StatusText = "Press Apply to save the selected map-drag behavior";
    }

    /// <summary>
    /// Changes the selected music volume and previews it immediately.
    /// </summary>
    /// <param name="changePercent">The signed volume change in percent.</param>
    private void ChangeMusicVolume(int changePercent)
    {
        _selectedMusicVolumePercent = Math.Clamp(
            _selectedMusicVolumePercent + changePercent,
            GameSettings.MinimumMusicVolumePercent,
            GameSettings.MaximumMusicVolumePercent);
        _host.PreviewMusicVolume(_selectedMusicVolumePercent);
        StatusText = "Press Apply to save the selected music volume";
    }

    /// <summary>
    /// Changes the selected sound-effect volume and previews a valid UI sound immediately.
    /// </summary>
    /// <param name="changePercent">The signed volume change in percent.</param>
    private void ChangeSoundEffectsVolume(int changePercent)
    {
        _selectedSoundEffectsVolumePercent = Math.Clamp(
            _selectedSoundEffectsVolumePercent + changePercent,
            GameSettings.MinimumSoundEffectsVolumePercent,
            GameSettings.MaximumSoundEffectsVolumePercent);
        _host.PreviewSoundEffectsVolume(_selectedSoundEffectsVolumePercent);
        _host.PlayUiSelectionSound();
        StatusText = "Press Apply to save the selected sound-effect volume";
    }

    /// <summary>Saves the selected game preferences.</summary>
    private void Apply()
    {
        if (_selectedGraphicsQuality is null && _recommendation is null)
        {
            if (CanTestGraphics) GraphicsTestRequested?.Invoke();
            else StatusText = "Run the graphics test from the main menu first";
            return;
        }

        try
        {
            _host.ApplyMapDragMode(_selectedMapDragMode);
            _host.ApplyMinimapSize(_selectedMinimapSize);
            _settings.MapDragMode = _selectedMapDragMode;
            _settings.RenderScale = SelectedRenderScale;
            _settings.FrameRateLimit = _selectedFrameRateLimit;
            _settings.AutomaticGraphicsQuality = _selectedGraphicsQuality is null;
            _settings.RecommendedGraphicsQuality = _recommendation;
            _settings.GraphicsQuality = _selectedGraphicsQuality ?? _recommendation ?? GraphicsQuality.Medium;
            _settings.TerrainStyle = _selectedTerrainStyle;
            _settings.MinimapSize = _selectedMinimapSize;
            _settings.MusicVolumePercent = _selectedMusicVolumePercent;
            _settings.SoundEffectsVolumePercent = _selectedSoundEffectsVolumePercent;
            _settings.AutosaveIntervalMinutes = _selectedAutosaveIntervalMinutes;
            _settings.ShowControlHints = _selectedControlHints;
            _settings.HttpDiagnosticsEnabled = _selectedHttpDiagnosticsEnabled;
            _host.PreviewMusicVolume(_settings.MusicVolumePercent);
            _host.PreviewSoundEffectsVolume(_settings.SoundEffectsVolumePercent);
            _settings.Language = _selectedLanguage;
            _settingsStore.Save(_settings);
            GameText.Language = _settings.Language;
        }
        catch (Exception exception) when (
            exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            _settings.Language = GameText.Language;
            _logger.LogWarning(exception, "Could not save game settings");
            StatusText = GameText.Format("Could not save settings: {0}", exception.Message);
            return;
        }

        StatusText = "Settings applied";
    }
}
