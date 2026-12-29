/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameApp.GameScreen;
using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Multiplayer;

/// <summary>Draws presentation-ready placement-planner diagnostics.</summary>
internal sealed partial class MultiplayerGameRenderer
{
    private static readonly Color PlacementPrimaryColor = new(35, 225, 255, 150);
    private static readonly Color PlacementSecondaryColor = new(255, 185, 45, 135);
    private static readonly Color PlacementResourceColor = new(80, 230, 105, 145);
    private static readonly Color PlacementEnergyColor = new(70, 135, 255, 145);
    private static readonly Color PlacementTrafficColor = new(30, 210, 185, 75);
    private static readonly Color PlacementExitColor = new(250, 235, 90, 100);
    private static readonly Color PlacementDefenseColor = new(235, 75, 225, 125);
    private static readonly Color PlacementApproachColor = new(245, 245, 245, 205);
    private static readonly Color PlacementRouteColor = new(35, 230, 190, 185);
    private static readonly Color PlacementCandidateColor = new(80, 230, 105, 215);
    private static readonly Color PlacementFocusColor = new(255, 235, 70, 240);
    private static readonly Color PlacementErrorColor = new(255, 80, 70, 215);
    // Scales all channels because the sprite batch blends with premultiplied alpha.
    private const float PlacementRegionOpacity = 0.5f;
    private static readonly Color[] PlacementRegionColors =
    [
        new Color(65, 220, 255, 95) * PlacementRegionOpacity,
        new Color(255, 150, 60, 95) * PlacementRegionOpacity,
        new Color(120, 235, 90, 95) * PlacementRegionOpacity,
        new Color(220, 90, 255, 95) * PlacementRegionOpacity,
        new Color(255, 230, 70, 95) * PlacementRegionOpacity,
        new Color(70, 110, 255, 95) * PlacementRegionOpacity,
        new Color(255, 90, 140, 95) * PlacementRegionOpacity,
        new Color(60, 225, 170, 95) * PlacementRegionOpacity,
    ];

    /// <summary>Draws the primitives of all visible placement-planner steps above the map.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="overlay">The immutable debug overlay.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    private void DrawPlacementPlannerWorldOverlay(
        SpriteBatch spriteBatch,
        PlacementPlannerDebugOverlay overlay,
        Rectangle visibleWorldArea)
    {
        PlacementPlannerPlayback playback = overlay.Playback;
        DrawPlacementPlannerMarker(
            spriteBatch,
            new PlacementPlannerDebugMarker(
                PlacementPlannerDebugStyle.Primary,
                playback.StartTile,
                4),
            visibleWorldArea);
        foreach (PlacementPlannerDebugStep step in playback.Steps)
        {
            foreach (PlacementPlannerDebugPath path in step.Paths)
            {
                DrawPlacementPlannerPath(spriteBatch, path, visibleWorldArea);
            }

            foreach (PlacementPlannerDebugRectangle rectangle in step.Rectangles
                .OrderBy(item => item.Layer))
            {
                DrawPlacementPlannerRectangle(
                    spriteBatch,
                    PlacementPlannerDebugGeometry.GetViewBounds(
                        rectangle.Bounds,
                        visibleWorldArea),
                    ApplyPlacementPlannerStrength(
                        GetPlacementPlannerRectangleColor(rectangle),
                        rectangle.Strength),
                    rectangle.DrawBorder);
            }

            foreach (PlacementPlannerDebugMarker marker in step.Markers)
            {
                DrawPlacementPlannerMarker(spriteBatch, marker, visibleWorldArea);
            }
        }
    }

    /// <summary>Draws tile texts, the faction, start, and worker state, and the visible step messages.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="overlay">The immutable debug overlay.</param>
    /// <param name="mapViewport">The map viewport in screen coordinates.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <param name="zoom">The camera zoom from world pixels to screen pixels.</param>
    /// <param name="metrics">The viewport and interface scale.</param>
    /// <param name="headerBottom">The optional screen-space bottom of a preceding status header.</param>
    private void DrawPlacementPlannerLabels(
        SpriteBatch spriteBatch,
        SpriteFont font,
        PlacementPlannerDebugOverlay overlay,
        Rectangle mapViewport,
        Rectangle visibleWorldArea,
        float zoom,
        UiMetrics metrics,
        int? headerBottom = null)
    {
        PlacementPlannerPlayback playback = overlay.Playback;
        DrawPlacementPlannerTileLabels(
            spriteBatch,
            font,
            playback.Steps.SelectMany(step => step.Labels),
            mapViewport,
            visibleWorldArea,
            zoom,
            metrics);

        string header =
            $"{overlay.Faction.ToString().ToUpperInvariant()}  |  " +
            $"START {playback.StartPositionNumber}/{playback.StartPositionCount}  |  " +
            playback.Status.ToString().ToUpperInvariant();
        string text = string.Join(
            '\n',
            playback.Steps
                .Select(step => $"{step.Title.ToUpperInvariant()}: {step.Message}")
                .Prepend(header)
                .Append(playback.Message ?? string.Empty)
                .Where(line => !string.IsNullOrWhiteSpace(line)));
        float scale = 0.34f * metrics.Scale;
        Vector2 size = font.MeasureString(text) * scale;
        int padding = metrics.ScalePixels(7);
        var bounds = new Rectangle(
            mapViewport.Left,
            headerBottom.HasValue ? headerBottom.Value + padding : mapViewport.Top + metrics.ScalePixels(28),
            Math.Min(mapViewport.Width, (int)MathF.Ceiling(size.X) + padding * 2),
            (int)MathF.Ceiling(size.Y) + padding * 2);
        spriteBatch.Draw(_pixel, bounds, new Color(2, 8, 9, 225));
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(bounds.X + padding, bounds.Y + padding),
            GetPlacementPlannerStatusColor(playback.Status),
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
    }

    /// <summary>Draws tile-anchored texts centered on their tiles at interface size.</summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="labels">The texts to draw.</param>
    /// <param name="mapViewport">The map viewport in screen coordinates.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <param name="zoom">The camera zoom from world pixels to screen pixels.</param>
    /// <param name="metrics">The viewport and interface scale.</param>
    private void DrawPlacementPlannerTileLabels(
        SpriteBatch spriteBatch,
        SpriteFont font,
        IEnumerable<PlacementPlannerDebugLabel> labels,
        Rectangle mapViewport,
        Rectangle visibleWorldArea,
        float zoom,
        UiMetrics metrics)
    {
        float scale = 0.3f * metrics.Scale;
        int padding = metrics.ScalePixels(4);
        var layouts = new List<(Rectangle Bounds, string Text)>();
        foreach (PlacementPlannerDebugLabel label in labels)
        {
            // The world pass only scales camera-relative world pixels, so the same scale maps
            // the tile into screen space.
            Vector2 center = PlacementPlannerDebugGeometry.GetViewCenter(
                label.Tile,
                visibleWorldArea) * zoom;
            if (!mapViewport.Contains(center))
            {
                continue;
            }

            // Measuring and drawing both honor the line breaks inside the text.
            Vector2 size = font.MeasureString(label.Text) * scale;
            layouts.Add((
                new Rectangle(
                    (int)(center.X - size.X / 2f) - padding,
                    (int)(center.Y - size.Y / 2f) - padding,
                    (int)MathF.Ceiling(size.X) + padding * 2,
                    (int)MathF.Ceiling(size.Y) + padding * 2),
                label.Text));
        }

        // Fixed-size labels collide when the camera zooms out, so every background is drawn
        // before any text; otherwise a later background would cover an earlier label's text.
        foreach ((Rectangle bounds, _) in layouts)
        {
            spriteBatch.Draw(_pixel, bounds, new Color(2, 8, 9, 190));
        }

        foreach ((Rectangle bounds, string text) in layouts)
        {
            spriteBatch.DrawString(
                font,
                text,
                new Vector2(bounds.X + padding, bounds.Y + padding),
                new Color(235, 245, 235),
                0,
                Vector2.Zero,
                scale,
                SpriteEffects.None,
                0);
        }
    }

    /// <summary>Draws one neutral planner route as connected tile-center strokes.</summary>
    private void DrawPlacementPlannerPath(
        SpriteBatch spriteBatch,
        PlacementPlannerDebugPath path,
        Rectangle visibleWorldArea)
    {
        Color color = GetPlacementPlannerColor(path.Style);
        for (int index = 0; index < path.Tiles.Count; index++)
        {
            Vector2 center = PlacementPlannerDebugGeometry.GetViewCenter(
                path.Tiles[index],
                visibleWorldArea);
            spriteBatch.Draw(
                _pixel,
                new Rectangle((int)center.X - 2, (int)center.Y - 2, 5, 5),
                color);
            if (index > 0)
            {
                Vector2 previous = PlacementPlannerDebugGeometry.GetViewCenter(
                    path.Tiles[index - 1],
                    visibleWorldArea);
                DrawPlacementPlannerSegment(spriteBatch, previous, center, color);
            }
        }
    }

    /// <summary>Draws one route segment between two points.</summary>
    private void DrawPlacementPlannerSegment(
        SpriteBatch spriteBatch,
        Vector2 start,
        Vector2 end,
        Color color)
    {
        Vector2 difference = end - start;
        float length = difference.Length();
        if (length <= 0)
        {
            return;
        }

        spriteBatch.Draw(
            _pixel,
            start,
            null,
            color,
            MathF.Atan2(difference.Y, difference.X),
            new Vector2(0, 0.5f),
            new Vector2(length, 2),
            SpriteEffects.None,
            0);
    }

    /// <summary>Draws one translucent rectangle and its optional opaque frame.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="bounds">The rectangle in camera-relative world pixels.</param>
    /// <param name="color">The translucent fill color.</param>
    /// <param name="drawBorder">Whether an opaque border is drawn.</param>
    private void DrawPlacementPlannerRectangle(
        SpriteBatch spriteBatch,
        Rectangle bounds,
        Color color,
        bool drawBorder)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        spriteBatch.Draw(_pixel, bounds, color);
        if (!drawBorder)
        {
            return;
        }

        Color border = new((int)color.R, color.G, color.B, 235);
        spriteBatch.Draw(_pixel, new Rectangle(bounds.Left, bounds.Top, bounds.Width, 1), border);
        spriteBatch.Draw(_pixel, new Rectangle(bounds.Left, bounds.Bottom - 1, bounds.Width, 1), border);
        spriteBatch.Draw(_pixel, new Rectangle(bounds.Left, bounds.Top, 1, bounds.Height), border);
        spriteBatch.Draw(_pixel, new Rectangle(bounds.Right - 1, bounds.Top, 1, bounds.Height), border);
    }

    /// <summary>Draws one tile-center marker.</summary>
    private void DrawPlacementPlannerMarker(
        SpriteBatch spriteBatch,
        PlacementPlannerDebugMarker marker,
        Rectangle visibleWorldArea)
    {
        int radius = Math.Max(1, marker.Radius);
        Vector2 center = PlacementPlannerDebugGeometry.GetViewCenter(
            marker.Tile,
            visibleWorldArea);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(
                (int)center.X - radius,
                (int)center.Y - radius,
                radius * 2 + 1,
                radius * 2 + 1),
            GetPlacementPlannerColor(marker.Style));
    }

    /// <summary>Gets the fill color of one rectangle, using the palette for regions.</summary>
    /// <param name="rectangle">The rectangle to color.</param>
    /// <returns>The base fill color before strength scaling.</returns>
    private static Color GetPlacementPlannerRectangleColor(
        PlacementPlannerDebugRectangle rectangle) =>
        rectangle.Style == PlacementPlannerDebugStyle.Region
            ? PlacementRegionColors[(int)((uint)rectangle.PaletteIndex % (uint)PlacementRegionColors.Length)]
            : GetPlacementPlannerColor(rectangle.Style);

    /// <summary>Gets the stable color associated with a neutral debug style.</summary>
    private static Color GetPlacementPlannerColor(PlacementPlannerDebugStyle style) => style switch
    {
        PlacementPlannerDebugStyle.Primary => PlacementPrimaryColor,
        PlacementPlannerDebugStyle.Secondary => PlacementSecondaryColor,
        PlacementPlannerDebugStyle.Resource => PlacementResourceColor,
        PlacementPlannerDebugStyle.Energy => PlacementEnergyColor,
        PlacementPlannerDebugStyle.Traffic => PlacementTrafficColor,
        PlacementPlannerDebugStyle.Exit => PlacementExitColor,
        PlacementPlannerDebugStyle.Defense => PlacementDefenseColor,
        PlacementPlannerDebugStyle.Region => PlacementRegionColors[0],
        PlacementPlannerDebugStyle.Approach => PlacementApproachColor,
        PlacementPlannerDebugStyle.Route => PlacementRouteColor,
        PlacementPlannerDebugStyle.Candidate => PlacementCandidateColor,
        PlacementPlannerDebugStyle.Focus => PlacementFocusColor,
        PlacementPlannerDebugStyle.Error => PlacementErrorColor,
        _ => throw new ArgumentOutOfRangeException(nameof(style)),
    };

    /// <summary>Scales one diagnostic color's opacity by a normalized strength.</summary>
    /// <param name="color">The base diagnostic color.</param>
    /// <param name="strength">The requested normalized strength.</param>
    /// <returns>The color with scaled opacity.</returns>
    private static Color ApplyPlacementPlannerStrength(Color color, float strength) => new(
        color.R,
        color.G,
        color.B,
        (byte)MathF.Round(color.A * Math.Clamp(strength, 0f, 1f)));

    /// <summary>Gets the text color for one worker status.</summary>
    private static Color GetPlacementPlannerStatusColor(PlacementPlannerPlaybackStatus status) =>
        status switch
        {
            PlacementPlannerPlaybackStatus.Failed or PlacementPlannerPlaybackStatus.Stalled =>
                new Color(255, 120, 100),
            PlacementPlannerPlaybackStatus.Unavailable => new Color(255, 210, 110),
            _ => new Color(210, 240, 225),
        };
}
