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

using GameApp.UI;
using GameCoreLib.Map;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>
/// Renders and caches the selected multiplayer map preview and its start-position markers.
/// </summary>
internal sealed class LobbyMapPreviewRenderer : IDisposable
{
    private const int PreviewWidth = 214;
    private const int PreviewHeight = 188;

    private static readonly Rectangle PanelRectangle = new(1024, 386, 230, 230);
    private static readonly Rectangle ContentRectangle = new(1032, 420, PreviewWidth, PreviewHeight);

    private RenderTarget2D? _mapPreview;
    private RenderableLevel? _previewedMap;
    private TerrainStyle _style;

    /// <summary>
    /// Renders and caches a terrain preview when the selected map changes.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used to render map tiles.</param>
    /// <param name="map">The selected map.</param>
    /// <param name="style">The applied terrain preference.</param>
    internal void Prepare(SpriteBatch spriteBatch, RenderableLevel? map, TerrainStyle style)
    {
        if (ReferenceEquals(map, _previewedMap) && style == _style)
        {
            return;
        }

        _mapPreview?.Dispose();
        _mapPreview = null;
        _previewedMap = null;
        if (map is null)
        {
            return;
        }

        GraphicsDevice graphicsDevice = spriteBatch.GraphicsDevice;
        var preview = new RenderTarget2D(
            graphicsDevice,
            PreviewWidth,
            PreviewHeight,
            false,
            SurfaceFormat.Color,
            DepthFormat.None,
            0,
            RenderTargetUsage.PreserveContents);
        Rectangle visibleArea = GetVisibleArea(map.Level.Map);

        try
        {
            graphicsDevice.SetRenderTarget(preview);
            graphicsDevice.Clear(new Color(3, 10, 12));
            TerrainOverview.Draw(spriteBatch, map, visibleArea, new Point(PreviewWidth, PreviewHeight), style);
            _style = style;
            _mapPreview = preview;
            _previewedMap = map;
        }
        catch
        {
            preview.Dispose();
            throw;
        }
        finally
        {
            graphicsDevice.SetRenderTarget(null);
        }
    }

    /// <summary>
    /// Draws the minimap panel and the cached selected-map preview.
    /// </summary>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        UiMetrics metrics)
    {
        float scale = metrics.Scale;
        Rectangle bounds = IndustrialUiPrimitives.ScaleRectangle(new UiMetrics(metrics.Viewport, scale), PanelRectangle);
        spriteBatch.Draw(pixel, bounds, new Color(6, 18, 22, 242));

        if (_mapPreview is not null)
        {
            Rectangle previewBounds = IndustrialUiPrimitives.ScaleRectangle(new UiMetrics(metrics.Viewport, scale),
                ContentRectangle);
            spriteBatch.Draw(_mapPreview, previewBounds, Color.White);
            if (_previewedMap is not null)
            {
                DrawStartPositions(
                    spriteBatch,
                    font,
                    pixel,
                    _previewedMap.Level,
                    previewBounds,
                    scale);
            }

            IndustrialUiPrimitives.DrawBorder(
                spriteBatch,
                pixel,
                previewBounds,
                Math.Max(1, (int)scale),
                new Color(43, 76, 87));
        }

        IndustrialUiPrimitives.DrawBorder(
            spriteBatch,
            pixel,
            bounds,
            Math.Max(1, (int)(2 * scale)),
            new Color(75, 113, 124));
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "MINI MAP",
            bounds,
            bounds.Y + 8 * scale,
            0.38f * scale,
            IndustrialPalette.TextLabel);
    }

    /// <summary>
    /// Releases the cached render target.
    /// </summary>
    public void Dispose()
    {
        _mapPreview?.Dispose();
        _mapPreview = null;
        _previewedMap = null;
    }

    /// <summary>
    /// Calculates the centered map area represented by the fixed-size preview.
    /// </summary>
    /// <param name="map">The map shown in the minimap.</param>
    /// <returns>The visible world rectangle used to render the preview.</returns>
    internal static Rectangle GetVisibleArea(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        float previewAspectRatio = PreviewWidth / (float)PreviewHeight;
        float mapAspectRatio = map.WidthInPixels / (float)map.HeightInPixels;
        int visibleWidth = map.WidthInPixels;
        int visibleHeight = map.HeightInPixels;
        if (mapAspectRatio > previewAspectRatio)
        {
            visibleHeight = (int)MathF.Ceiling(visibleWidth / previewAspectRatio);
        }
        else
        {
            visibleWidth = (int)MathF.Ceiling(visibleHeight * previewAspectRatio);
        }

        return new Rectangle(
            (map.WidthInPixels - visibleWidth) / 2,
            (map.HeightInPixels - visibleHeight) / 2,
            visibleWidth,
            visibleHeight);
    }

    /// <summary>
    /// Maps one world-space start position into minimap screen coordinates.
    /// </summary>
    internal static Point GetStartPosition(
        GameMap map,
        StartPosition startPosition,
        Rectangle previewBounds)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (previewBounds.Width <= 0 || previewBounds.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(previewBounds));
        }

        Rectangle visibleArea = GetVisibleArea(map);
        int x = previewBounds.X + (int)MathF.Round(
            (startPosition.PosX - visibleArea.X) * previewBounds.Width /
            (float)visibleArea.Width);
        int y = previewBounds.Y + (int)MathF.Round(
            (startPosition.PosY - visibleArea.Y) * previewBounds.Height /
            (float)visibleArea.Height);
        return new Point(
            Math.Clamp(x, previewBounds.Left, previewBounds.Right - 1),
            Math.Clamp(y, previewBounds.Top, previewBounds.Bottom - 1));
    }

    /// <summary>
    /// Draws numbered start-position markers over the selected map preview.
    /// </summary>
    private static void DrawStartPositions(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        GameLevel level,
        Rectangle previewBounds,
        float scale)
    {
        if (previewBounds.Width <= 2 || previewBounds.Height <= 2)
        {
            return;
        }

        int markerSize = Math.Min(
            GetStartMarkerSize(scale),
            Math.Min(previewBounds.Width, previewBounds.Height));
        for (int index = 0; index < level.StartPositions.Count; index++)
        {
            Point center = GetStartPosition(
                level.Map,
                level.StartPositions[index],
                previewBounds);
            int left = Math.Clamp(
                center.X - markerSize / 2,
                previewBounds.Left,
                previewBounds.Right - markerSize);
            int top = Math.Clamp(
                center.Y - markerSize / 2,
                previewBounds.Top,
                previewBounds.Bottom - markerSize);
            DrawStartPositionMarker(
                spriteBatch,
                font,
                pixel,
                new Rectangle(left, top, markerSize, markerSize),
                index + 1,
                scale);
        }
    }

    /// <summary>
    /// Gets the edge length of one numbered start-position marker.
    /// </summary>
    /// <param name="scale">The interface scale.</param>
    /// <returns>The marker size in screen pixels.</returns>
    internal static int GetStartMarkerSize(float scale) =>
        Math.Max(9, (int)MathF.Round(15 * scale));

    /// <summary>
    /// Draws one numbered start-position marker.
    /// </summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="pixel">The white pixel texture.</param>
    /// <param name="markerBounds">The square marker bounds in screen pixels.</param>
    /// <param name="number">The one-based start-position number.</param>
    /// <param name="scale">The interface scale.</param>
    internal static void DrawStartPositionMarker(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Texture2D pixel,
        Rectangle markerBounds,
        int number,
        float scale)
    {
        int borderSize = Math.Min(
            Math.Max(1, (int)MathF.Round(2 * scale)),
            (markerBounds.Width - 1) / 2);
        Color markerColor = new(245, 149, 31, 245);
        Color borderColor = new(50, 28, 8, 255);
        Color textColor = new(31, 20, 8, 255);
        spriteBatch.Draw(pixel, markerBounds, borderColor);
        spriteBatch.Draw(
            pixel,
            new Rectangle(
                markerBounds.X + borderSize,
                markerBounds.Y + borderSize,
                markerBounds.Width - borderSize * 2,
                markerBounds.Height - borderSize * 2),
            markerColor);

        string label = number.ToString();
        float textScale = 0.28f * scale;
        Vector2 textSize = font.MeasureString(label) * textScale;
        spriteBatch.DrawString(
            font,
            label,
            new Vector2(
                markerBounds.Center.X - textSize.X / 2,
                markerBounds.Center.Y - textSize.Y / 2),
            textColor,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }
}
