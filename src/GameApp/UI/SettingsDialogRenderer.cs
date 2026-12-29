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
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using GameCoreLib.Render;

namespace GameApp.UI;

/// <summary>
/// Draws the settings dialog in the industrial menu style.
/// </summary>
internal sealed class SettingsDialogRenderer : IDisposable
{
    private static readonly string[] ActionLabels = ["Apply", "Back"];

    private const int DialogWidth = 760;
    private const int DialogHeight = 610;
    private const int DialogTop = 55;
    private const int ActionButtonWidth = 190;
    private const int ActionButtonHeight = 52;
    private const int LanguageSettingIndex = 0;
    private const int MapDragSettingIndex = LanguageSettingIndex + 1;
    private const int MinimapSizeSettingIndex = MapDragSettingIndex + 1;
    private const int GraphicsQualitySettingIndex = MinimapSizeSettingIndex + 1;
    private const int TerrainStyleSettingIndex = GraphicsQualitySettingIndex + 1;
    private const int MusicVolumeSettingIndex = TerrainStyleSettingIndex + 1;
    private const int SoundEffectsVolumeSettingIndex = MusicVolumeSettingIndex + 1;
    private const int AutosaveSettingIndex = SoundEffectsVolumeSettingIndex + 1;
    private const int HttpDiagnosticsSettingIndex = AutosaveSettingIndex + 1;
    private const int ControlHintsSettingIndex = HttpDiagnosticsSettingIndex + 1;
    private const int SettingRowStartY = 98;

    private const int SettingRowSpacing = 39;
    private const int SettingRowHeight = 36;

    private readonly Texture2D _pixel;
    private readonly Texture2D _button;
    private readonly Texture2D _hoveredButton;

    /// <summary>
    /// Creates the textures used by the settings dialog.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    public SettingsDialogRenderer(GraphicsDevice graphicsDevice)
    {
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _button = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ActionButtonWidth,
            ActionButtonHeight,
            false);
        _hoveredButton = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ActionButtonWidth,
            ActionButtonHeight,
            true);
    }

    /// <summary>
    /// Calculates the screen bounds of an action button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based action button index.</param>
    /// <returns>The action button rectangle in screen coordinates.</returns>
    public static Rectangle GetActionButtonBounds(UiMetrics metrics, int index)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int width = (int)(ActionButtonWidth * scale);
        int height = (int)(ActionButtonHeight * scale);
        int gap = (int)(28 * scale);
        int groupWidth = width * ActionLabels.Length + gap * (ActionLabels.Length - 1);
        int x = (metrics.Viewport.Width - groupWidth) / 2 + index * (width + gap);
        int contentTop = IndustrialUiPrimitives.GetCanvasTop(metrics);
        int y = contentTop + (int)((DialogTop + DialogHeight - ActionButtonHeight - 20) * scale);
        return new Rectangle(x, y, width, height);
    }

    /// <summary>
    /// Calculates the bounds of the button that applies the selected settings.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The apply button rectangle in screen coordinates.</returns>
    internal static Rectangle GetApplyButtonBounds(UiMetrics metrics) =>
        GetActionButtonBounds(metrics, 0);

    /// <summary>
    /// Calculates the bounds of the button that closes the settings dialog.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The back button rectangle in screen coordinates.</returns>
    internal static Rectangle GetBackButtonBounds(UiMetrics metrics) =>
        GetActionButtonBounds(metrics, 1);

    /// <summary>
    /// Calculates the clickable bounds of the map-drag setting.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The map-drag setting rectangle in screen coordinates.</returns>
    internal static Rectangle GetMapDragSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int contentTop = IndustrialUiPrimitives.GetCanvasTop(metrics);
        Rectangle dialogBounds = GetDialogBounds(metrics, contentTop);
        return GetSettingValueBounds(GetSettingRowBounds(dialogBounds, MapDragSettingIndex, scale), scale);
    }

    /// <summary>
    /// Calculates the clickable bounds of the minimap-size setting.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The minimap-size setting rectangle in screen coordinates.</returns>
    internal static Rectangle GetMinimapSizeSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int contentTop = IndustrialUiPrimitives.GetCanvasTop(metrics);
        Rectangle dialogBounds = GetDialogBounds(metrics, contentTop);
        Rectangle row = GetSettingRowBounds(dialogBounds, MinimapSizeSettingIndex, scale);
        return GetSettingValueBounds(row, scale);
    }

    /// <summary>
    /// Calculates the clickable bounds of the background-music volume setting.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The music-volume setting rectangle in screen coordinates.</returns>
    internal static Rectangle GetMusicVolumeSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int contentTop = IndustrialUiPrimitives.GetCanvasTop(metrics);
        Rectangle dialogBounds = GetDialogBounds(metrics, contentTop);
        Rectangle row = GetSettingRowBounds(dialogBounds, MusicVolumeSettingIndex, scale);
        return GetSettingValueBounds(row, scale);
    }

    /// <summary>
    /// Calculates the clickable bounds of the sound-effect volume setting.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The sound-effect-volume setting rectangle in screen coordinates.</returns>
    internal static Rectangle GetSoundEffectsVolumeSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int contentTop = IndustrialUiPrimitives.GetCanvasTop(metrics);
        Rectangle dialogBounds = GetDialogBounds(metrics, contentTop);
        Rectangle row = GetSettingRowBounds(dialogBounds, SoundEffectsVolumeSettingIndex, scale);
        return GetSettingValueBounds(row, scale);
    }

    /// <summary>
    /// Calculates the clickable bounds of the autosave interval setting.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The autosave setting rectangle in screen coordinates.</returns>
    internal static Rectangle GetAutosaveSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int contentTop = IndustrialUiPrimitives.GetCanvasTop(metrics);
        Rectangle dialogBounds = GetDialogBounds(metrics, contentTop);
        Rectangle row = GetSettingRowBounds(dialogBounds, AutosaveSettingIndex, scale);
        return GetSettingValueBounds(row, scale);
    }

    /// <summary>Calculates the clickable bounds of the shading preset.</summary>
    internal static Rectangle GetGraphicsQualitySettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        Rectangle dialog = GetDialogBounds(metrics, IndustrialUiPrimitives.GetCanvasTop(metrics));
        Rectangle row = GetSettingRowBounds(dialog, GraphicsQualitySettingIndex, metrics.Scale);
        return GetSettingValueBounds(row, metrics.Scale);
    }

    /// <summary>Returns the clickable terrain preference field.</summary>
    internal static Rectangle GetTerrainStyleSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        Rectangle dialog = GetDialogBounds(metrics, IndustrialUiPrimitives.GetCanvasTop(metrics));
        return GetSettingValueBounds(GetSettingRowBounds(dialog, TerrainStyleSettingIndex, metrics.Scale), metrics.Scale);
    }

    /// <summary>Gets the value field for the language shared by text and speech.</summary>
    internal static Rectangle GetLanguageSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        Rectangle dialog = GetDialogBounds(metrics, IndustrialUiPrimitives.GetCanvasTop(metrics));
        Rectangle row = GetSettingRowBounds(dialog, LanguageSettingIndex, metrics.Scale);
        return GetSettingValueBounds(row, metrics.Scale);
    }

    /// <summary>Calculates the clickable bounds of the local HTTP diagnostics option.</summary>
    internal static Rectangle GetHttpDiagnosticsSettingBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        Rectangle dialog = GetDialogBounds(metrics, IndustrialUiPrimitives.GetCanvasTop(metrics));
        return GetSettingValueBounds(GetSettingRowBounds(dialog, HttpDiagnosticsSettingIndex, metrics.Scale), metrics.Scale);
    }

    /// <summary>Returns the in-game control hints switch.</summary>
    internal static Rectangle GetControlHintsBounds(UiMetrics metrics)
    {
        Rectangle dialog = GetDialogBounds(metrics, IndustrialUiPrimitives.GetCanvasTop(metrics));
        return GetSettingValueBounds(GetSettingRowBounds(dialog, ControlHintsSettingIndex, metrics.Scale), metrics.Scale);
    }

    /// <summary>Reconstructs the clickable row from its value field.</summary>
    internal static Rectangle RowForValue(Rectangle field, float scale) => new(
        field.X - (int)(390 * scale), field.Y - (int)(3 * scale),
        field.Width + (int)(410 * scale), field.Height + (int)(6 * scale));


    /// <summary>Places the test action between the label and the preset picker.</summary>
    internal static Rectangle GetGraphicsTestBounds(UiMetrics metrics)
    {
        Rectangle field = GetGraphicsQualitySettingBounds(metrics);
        return new Rectangle(field.X - metrics.ScalePixels(148), field.Y, metrics.ScalePixels(137), field.Height);
    }

    /// <summary>
    /// Draws the complete settings dialog.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="view">The editable settings state to render.</param>
    /// <param name="mousePosition">The mouse position in screen coordinates.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    public void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        SettingsDialogView view,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(view);
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        int contentTop = IndustrialUiPrimitives.GetCanvasTop(metrics);
        Rectangle dialogBounds = GetDialogBounds(metrics, contentTop);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(_pixel, new Rectangle(0, 0, metrics.Viewport.Width, metrics.Viewport.Height), new Color(0, 4, 7, 150));
        DrawDialogPanel(spriteBatch, dialogBounds, scale);
        DrawHeader(spriteBatch, font, dialogBounds, scale);

        Rectangle languageBounds = GetSettingRowBounds(dialogBounds, LanguageSettingIndex, scale);
        DrawChoiceSetting(spriteBatch, font, languageBounds, "Language",
            view.Language == GameLanguage.German ? "Deutsch" : "English",
            languageBounds.Contains(mousePosition), scale);

        Rectangle mapDragBounds = GetSettingRowBounds(dialogBounds, MapDragSettingIndex, scale);
        DrawMapDragSetting(
            spriteBatch,
            font,
            mapDragBounds,
            view.MapDragMode,
            mapDragBounds.Contains(mousePosition),
            scale);

        Rectangle minimapSizeBounds = GetSettingRowBounds(
            dialogBounds,
            MinimapSizeSettingIndex,
            scale);
        DrawChoiceSetting(
            spriteBatch,
            font,
            minimapSizeBounds,
            "Minimap Size",
            FormatMinimapSize(view.MinimapSize),
            minimapSizeBounds.Contains(mousePosition),
            scale);

        Rectangle qualityBounds = GetSettingRowBounds(dialogBounds, GraphicsQualitySettingIndex, scale);
        Rectangle test = GetGraphicsTestBounds(metrics);
        bool testHovered = view.CanTestGraphics && test.Contains(mousePosition);
        string quality = view.GraphicsQuality?.ToString() ?? (view.Recommendation is { } recommendation
            ? GameText.Format("Automatic ({0})", GameText.Get(recommendation.ToString()))
            : "Automatic");
        DrawChoiceSetting(spriteBatch, font, qualityBounds, "Graphics Quality", quality,
            qualityBounds.Contains(mousePosition) && !testHovered, scale);
        if (view.CanTestGraphics)
        {
            UiPointer.Hand |= testHovered;
            ChoiceField.DrawPanel(spriteBatch, _pixel, test, testHovered);
            ChoiceField.DrawText(spriteBatch, font, test, GameText.Get("Test graphics"), 0.52f * scale,
                testHovered ? Color.White : IndustrialPalette.Accent);
        }

        Rectangle terrainBounds = GetSettingRowBounds(dialogBounds, TerrainStyleSettingIndex, scale);
        DrawChoiceSetting(spriteBatch, font, terrainBounds, "Terrain Style", view.TerrainStyle.Label(),
            terrainBounds.Contains(mousePosition), scale);

        Rectangle musicVolumeBounds = GetSettingRowBounds(
            dialogBounds,
            MusicVolumeSettingIndex,
            scale);
        DrawVolumeSetting(
            spriteBatch,
            font,
            musicVolumeBounds,
            "Music Volume",
            view.MusicVolumePercent,
            musicVolumeBounds.Contains(mousePosition),
            scale);

        Rectangle soundEffectsVolumeBounds = GetSettingRowBounds(
            dialogBounds,
            SoundEffectsVolumeSettingIndex,
            scale);
        DrawVolumeSetting(
            spriteBatch,
            font,
            soundEffectsVolumeBounds,
            "Effects Volume",
            view.SoundEffectsVolumePercent,
            soundEffectsVolumeBounds.Contains(mousePosition),
            scale);

        Rectangle autosaveBounds = GetSettingRowBounds(dialogBounds, AutosaveSettingIndex, scale);
        DrawChoiceSetting(
            spriteBatch,
            font,
            autosaveBounds,
            "Autosave",
            FormatAutosaveInterval(view.AutosaveIntervalMinutes),
            autosaveBounds.Contains(mousePosition),
            scale);

        Rectangle httpBounds = GetSettingRowBounds(dialogBounds, HttpDiagnosticsSettingIndex, scale);
        DrawChoiceSetting(spriteBatch, font, httpBounds, "HTTP Diagnostics",
            view.HttpDiagnosticsEnabled ? view.HttpDiagnosticsStatus ?? "On" : "Off",
            httpBounds.Contains(mousePosition), scale, view.HttpDiagnosticsEnabled);

        Rectangle hints = GetSettingRowBounds(dialogBounds, ControlHintsSettingIndex, scale);
        DrawChoiceSetting(spriteBatch, font, hints, "Control hints", view.ShowControlHints ? "On" : "Off",
            hints.Contains(mousePosition), scale, view.ShowControlHints);

        DrawStatus(spriteBatch, font, view.StatusText, dialogBounds, scale);
        for (int i = 0; i < ActionLabels.Length; i++)
        {
            Rectangle bounds = GetActionButtonBounds(metrics, i);
            UiPointer.Hand |= bounds.Contains(mousePosition);
            DrawActionButton(
                spriteBatch,
                font,
                ActionLabels[i],
                bounds,
                bounds.Contains(mousePosition),
                scale);
        }

        spriteBatch.End();
    }

    /// <summary>
    /// Releases the generated dialog textures.
    /// </summary>
    public void Dispose()
    {
        _hoveredButton.Dispose();
        _button.Dispose();
    }

    /// <summary>
    /// Calculates the dialog bounds within the scaled reference canvas.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="contentTop">The top of the scaled reference canvas.</param>
    /// <returns>The dialog rectangle.</returns>
    private static Rectangle GetDialogBounds(UiMetrics metrics, int contentTop)
    {
        float scale = metrics.Scale;
        int width = (int)(DialogWidth * scale);
        int height = (int)(DialogHeight * scale);
        return new Rectangle(
            (metrics.Viewport.Width - width) / 2,
            contentTop + (int)(DialogTop * scale),
            width,
            height);
    }

    /// <summary>
    /// Draws the layered metal dialog panel.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="bounds">The dialog bounds.</param>
    /// <param name="scale">The interface scale.</param>
    private void DrawDialogPanel(SpriteBatch spriteBatch, Rectangle bounds, float scale)
    {
        int shadowOffset = Math.Max(2, (int)(9 * scale));
        var shadow = new Rectangle(
            bounds.X + shadowOffset,
            bounds.Y + shadowOffset,
            bounds.Width,
            bounds.Height);

        spriteBatch.Draw(_pixel, shadow, IndustrialPalette.PanelShadow);
        int innerBorder = Math.Max(1, (int)(2 * scale));
        Rectangle inner = IndustrialUiPrimitives.DrawPanel(
            spriteBatch,
            _pixel,
            bounds,
            IndustrialPalette.PanelFill,
            IndustrialPalette.BorderOuter,
            IndustrialPalette.BorderInner,
            Math.Max(1, (int)(3 * scale)),
            innerBorder,
            (int)(9 * scale));

        int headerHeight = (int)(85 * scale);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(inner.X, inner.Y, inner.Width, headerHeight),
            IndustrialPalette.PanelHeaderFill);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(inner.X, inner.Y + headerHeight - innerBorder, inner.Width, innerBorder),
            IndustrialPalette.HeaderSeparator);
    }

    /// <summary>
    /// Draws the dialog title and subtitle.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The dialog font.</param>
    /// <param name="bounds">The dialog bounds.</param>
    /// <param name="scale">The interface scale.</param>
    private static void DrawHeader(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Rectangle bounds,
        float scale)
    {
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "SETTINGS",
            bounds,
            bounds.Y + 23 * scale,
            0.92f * scale,
            IndustrialPalette.AccentDim);
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "SYSTEM CONFIGURATION",
            bounds,
            bounds.Y + 66 * scale,
            0.43f * scale,
            new Color(137, 169, 181));
    }

    /// <summary>
    /// Draws the map-drag setting and its selected value.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The dialog font.</param>
    /// <param name="row">The setting row bounds.</param>
    /// <param name="mapDragMode">The currently selected map-drag behavior.</param>
    /// <param name="isHovered">Whether the selectable row is hovered.</param>
    /// <param name="scale">The interface scale.</param>
    private void DrawMapDragSetting(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Rectangle row,
        MapDragMode mapDragMode,
        bool isHovered,
        float scale) =>
        DrawChoiceSetting(
            spriteBatch,
            font,
            row,
            "Map Drag",
            mapDragMode == MapDragMode.MoveViewport ? "Move Viewport" : "Move Landscape",
            isHovered,
            scale);

    /// <summary>
    /// Formats the autosave interval for its settings row.
    /// </summary>
    /// <param name="intervalMinutes">The configured interval, or zero when autosave is off.</param>
    /// <returns>The displayed value.</returns>
    private static string FormatAutosaveInterval(int intervalMinutes) =>
        intervalMinutes <= 0 ? "Off" : GameText.Format("Every {0} min", intervalMinutes);

    /// <summary>
    /// Formats one minimap size for its settings row.
    /// </summary>
    /// <param name="size">The selected minimap size.</param>
    /// <returns>The displayed value.</returns>
    private static string FormatMinimapSize(MinimapSize size) => size switch
    {
        MinimapSize.Tiny => "Tiny",
        MinimapSize.Small => "Small",
        MinimapSize.Normal => "Normal",
        MinimapSize.Large => "Large",
        MinimapSize.Huge => "Huge",
        _ => throw new ArgumentOutOfRangeException(nameof(size)),
    };

    /// <summary>
    /// Draws one settings row whose value is cycled by clicking it.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="row">The row bounds.</param>
    /// <param name="label">The setting name.</param>
    /// <param name="value">The displayed value.</param>
    /// <param name="isHovered">Whether the row's value field is hovered.</param>
    /// <param name="scale">The current DPI scale.</param>
    /// <param name="toggle">State of a binary option, if applicable.</param>
    /// <param name="volume">Position of a volume slider, if applicable.</param>
    private void DrawChoiceSetting(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Rectangle row,
        string label,
        string value,
        bool isHovered,
        float scale,
        bool? toggle = null,
        int? volume = null)
    {
        UiPointer.Hand |= isHovered;
        int lineThickness = Math.Max(1, (int)(2 * scale));

        spriteBatch.Draw(
            _pixel,
            row,
            isHovered ? new Color(20, 47, 59, 245) : new Color(13, 27, 35, 235));
        spriteBatch.Draw(_pixel, new Rectangle(row.X, row.Y, row.Width, lineThickness), new Color(49, 78, 91));
        spriteBatch.Draw(_pixel, new Rectangle(row.X, row.Bottom - lineThickness, row.Width, lineThickness), new Color(4, 11, 15));

        label = GameText.Get(label);
        float labelScale = 0.59f * scale;
        Vector2 labelSize = font.MeasureString(label.ToUpperInvariant()) * labelScale;
        spriteBatch.DrawString(
            font,
            label.ToUpperInvariant(),
            new Vector2(row.X + 22 * scale, row.Center.Y - labelSize.Y / 2),
            new Color(184, 203, 209),
            0,
            Vector2.Zero,
            labelScale,
            SpriteEffects.None,
            0);

        Rectangle valueBounds = GetSettingValueBounds(row, scale);
        if (volume is int percent)
        {
            DrawSlider(spriteBatch, font, valueBounds, percent, isHovered, scale);
        }
        else
        {
            ChoiceField.Draw(spriteBatch, font, _pixel, valueBounds, GameText.Get(value).ToUpperInvariant(),
                0.48f * scale, isHovered, toggle: toggle);
        }
    }

    /// <summary>
    /// Draws one selectable volume setting.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The dialog font.</param>
    /// <param name="row">The setting row bounds.</param>
    /// <param name="label">The displayed volume label.</param>
    /// <param name="volumePercent">The selected volume in percent.</param>
    /// <param name="isHovered">Whether the selectable row is hovered.</param>
    /// <param name="scale">The interface scale.</param>
    private void DrawVolumeSetting(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Rectangle row,
        string label,
        int volumePercent,
        bool isHovered,
        float scale)
    {
        DrawChoiceSetting(spriteBatch, font, row, label, string.Empty, isHovered, scale, volume: volumePercent);
    }

    /// <summary>Gets the draggable portion of a volume field, excluding the percentage readout.</summary>
    internal static Rectangle SliderBounds(Rectangle field, float scale) =>
        new(field.X, field.Y, field.Width - (int)(64 * scale), field.Height);

    /// <summary>Maps pointer coordinates to the ten-percent steps supported by the volume controls.</summary>
    internal static int SliderPercent(Rectangle track, int x) =>
        Math.Clamp((int)Math.Round((x - track.Left) * 10d / track.Width), 0, 10) * 10;

    /// <summary>Draws the volume track, thumb and percentage.</summary>
    private void DrawSlider(SpriteBatch batch, SpriteFont font, Rectangle field, int percent, bool hovered, float scale)
    {
        Rectangle track = SliderBounds(field, scale);
        int x = track.X + track.Width * percent / 100;
        int line = Math.Max(1, (int)(4 * scale));
        batch.Draw(_pixel, new Rectangle(track.X, track.Center.Y - line / 2, track.Width, line), IndustrialPalette.BorderOuter);
        batch.Draw(_pixel, new Rectangle(track.X, track.Center.Y - line / 2, x - track.X, line), IndustrialPalette.Accent);
        batch.Draw(_pixel, new Rectangle(x - line, track.Top + 2, line * 2, track.Height - 4),
            hovered ? Color.White : IndustrialPalette.TextMuted);
        var label = new Rectangle(track.Right, field.Top, field.Right - track.Right, field.Height);
        ChoiceField.DrawText(batch, font, label, $"{percent}%", 0.48f * scale, IndustrialPalette.TextPrimary);
    }

    /// <summary>
    /// Calculates one setting-row rectangle within the dialog.
    /// </summary>
    /// <param name="dialogBounds">The dialog bounds.</param>
    /// <param name="index">The zero-based setting index.</param>
    /// <param name="scale">The interface scale.</param>
    /// <returns>The scaled setting-row rectangle.</returns>
    private static Rectangle GetSettingRowBounds(
        Rectangle dialogBounds,
        int index,
        float scale)
    {
        return new Rectangle(
            dialogBounds.X + (int)(42 * scale),
            dialogBounds.Y + (int)((SettingRowStartY + index * SettingRowSpacing) * scale),
            dialogBounds.Width - (int)(84 * scale),
            (int)(SettingRowHeight * scale));
    }

    /// <summary>
    /// Calculates the value-field rectangle within a setting row.
    /// </summary>
    /// <param name="row">The setting row bounds.</param>
    /// <param name="scale">The interface scale.</param>
    /// <returns>The scaled value-field rectangle.</returns>
    private static Rectangle GetSettingValueBounds(Rectangle row, float scale) => new(
        row.X + (int)(390 * scale),
        row.Y + (int)(3 * scale),
        row.Width - (int)(410 * scale),
        row.Height - (int)(6 * scale));

    /// <summary>
    /// Draws the status message above the action buttons.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The dialog font.</param>
    /// <param name="statusText">The status message.</param>
    /// <param name="dialogBounds">The dialog bounds.</param>
    /// <param name="scale">The interface scale.</param>
    private static void DrawStatus(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string statusText,
        Rectangle dialogBounds,
        float scale)
    {
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            statusText,
            dialogBounds,
            dialogBounds.Y + 499 * scale,
            0.42f * scale,
            new Color(116, 144, 154));
    }

    /// <summary>
    /// Draws one settings dialog action button.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The dialog font.</param>
    /// <param name="text">The button label.</param>
    /// <param name="bounds">The button bounds.</param>
    /// <param name="isHovered">Whether the mouse is over the button.</param>
    /// <param name="scale">The interface scale.</param>
    private void DrawActionButton(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string text,
        Rectangle bounds,
        bool isHovered,
        float scale)
    {
        Rectangle shadow = new(
            bounds.X + (int)(4 * scale),
            bounds.Y + (int)(5 * scale),
            bounds.Width,
            bounds.Height);
        spriteBatch.Draw(_button, shadow, new Color(0, 0, 0, 155));
        spriteBatch.Draw(isHovered ? _hoveredButton : _button, bounds, Color.White);

        string displayText = GameText.Get(text).ToUpperInvariant();
        float textScale = Math.Min(
            0.63f * scale,
            (bounds.Width - 42 * scale) / font.MeasureString(displayText).X);
        Vector2 size = font.MeasureString(displayText) * textScale;
        spriteBatch.DrawString(
            font,
            displayText,
            new Vector2(bounds.Center.X - size.X / 2, bounds.Center.Y - size.Y / 2),
            isHovered ? IndustrialPalette.ButtonLabelHovered : IndustrialPalette.ButtonLabel,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }


}
