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

using System.Globalization;
using GameApp.Application;
using GameApp.BuildingInteraction;
using GameApp.GameScreen;
using GameApp.Networking;
using GameApp.Sidebar;
using GameApp.UI;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Render;
using GameCoreLib.Production;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using GameCoreLib;

namespace GameApp.Multiplayer;

/// <summary>
/// Draws the interactive overlays of <see cref="MultiplayerGameRenderer"/>: collision boxes,
/// selection rectangles, placement tiles, entity status bars, and the debug overlay.
/// </summary>
internal sealed partial class MultiplayerGameRenderer
{
    /// <summary>
    /// The world-pixel border a technology field keeps around its filled interior.
    /// </summary>
    private const int TechnologyFieldBorderWidth = 2;

    /// <summary>
    /// Draws translucent entity footprints above every other layer.
    /// </summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="state">The current deterministic game state.</param>
    /// <param name="visibleWorldArea">The currently visible world rectangle.</param>
    /// <param name="mapViewport">The map viewport in screen pixels.</param>
    /// <param name="zoom">The current world-to-screen zoom.</param>
    /// <param name="visibleEntityIds">The entity identifiers allowed by fog of war.</param>
    private void DrawCollisionOverlay(
        SpriteBatch spriteBatch,
        LockstepGameState state,
        Rectangle visibleWorldArea,
        Rectangle mapViewport,
        float zoom,
        IReadOnlySet<Guid>? visibleEntityIds)
    {
        foreach (GameEntity entity in state.Map.Entities)
        {
            if (visibleEntityIds is not null && !visibleEntityIds.Contains(entity.Id))
            {
                continue;
            }

            Rectangle worldBounds = EntityCollisionOverlayLayout.GetWorldBounds(entity);
            if (!worldBounds.Intersects(visibleWorldArea))
            {
                continue;
            }

            foreach (Rectangle blockingBounds in
                EntityCollisionOverlayLayout.EnumerateCollisionBounds(entity))
            {
                Rectangle screenBounds = EntityCollisionOverlayLayout.GetScreenBounds(
                    blockingBounds,
                    visibleWorldArea,
                    mapViewport,
                    zoom);
                Rectangle clippedBounds = Rectangle.Intersect(screenBounds, mapViewport);
                if (clippedBounds.Width > 0 && clippedBounds.Height > 0)
                {
                    spriteBatch.Draw(_pixel, clippedBounds, CollisionOverlayColor);
                }
            }
        }
    }

    /// <summary>
    /// Draws a one-pixel dashed border around an active drag selection.
    /// </summary>
    /// <param name="spriteBatch">The active screen-space sprite batch.</param>
    /// <param name="bounds">The positive-size selection bounds.</param>
    /// <param name="displayScale">The physical-pixel display scale.</param>
    private void DrawDashedSelectionRectangle(
        SpriteBatch spriteBatch,
        Rectangle bounds,
        float displayScale)
    {
        Color color = new(130, 230, 145);
        int dashLength = Math.Max(1, (int)MathF.Round(SelectionDashLength * displayScale));
        int dashGap = Math.Max(1, (int)MathF.Round(SelectionDashGap * displayScale));
        int lineThickness = Math.Max(
            1,
            (int)MathF.Round(SelectionLineThickness * displayScale));
        int step = dashLength + dashGap;
        for (int x = bounds.Left; x < bounds.Right; x += step)
        {
            int width = Math.Min(dashLength, bounds.Right - x);
            spriteBatch.Draw(
                _pixel,
                new Rectangle(x, bounds.Top, width, lineThickness),
                color);
            if (bounds.Height > lineThickness)
            {
                spriteBatch.Draw(
                    _pixel,
                    new Rectangle(
                        x,
                        bounds.Bottom - lineThickness,
                        width,
                        lineThickness),
                    color);
            }
        }

        for (int y = bounds.Top; y < bounds.Bottom; y += step)
        {
            int height = Math.Min(dashLength, bounds.Bottom - y);
            spriteBatch.Draw(
                _pixel,
                new Rectangle(bounds.Left, y, lineThickness, height),
                color);
            if (bounds.Width > lineThickness)
            {
                spriteBatch.Draw(
                    _pixel,
                    new Rectangle(
                        bounds.Right - lineThickness,
                        y,
                        lineThickness,
                        height),
                    color);
            }
        }
    }

    /// <summary>
    /// Draws the animated dashed line from a selected producer to its gathering point.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="status">The selected entity's presentation state.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <param name="animationElapsedTime">The monotonic presentation time.</param>
    /// <remarks>
    /// The line starts in the middle of the building and ends in a cross on the gathering
    /// point.
    /// </remarks>
    private void DrawRallyPointLine(
        SpriteBatch spriteBatch,
        EntitySelectionStatus status,
        Rectangle visibleWorldArea,
        TimeSpan animationElapsedTime)
    {
        if (status.RallyPoint is not Point rallyPoint)
        {
            return;
        }

        var cameraOffset = new Vector2(visibleWorldArea.X, visibleWorldArea.Y);
        Vector2 start = new Vector2(
            status.WorldBounds.Center.X,
            status.WorldBounds.Center.Y) - cameraOffset;
        Vector2 end = new Vector2(rallyPoint.X, rallyPoint.Y) - cameraOffset;
        DrawDashedSegment(spriteBatch, start, end, animationElapsedTime);
        DrawRallyPointCross(spriteBatch, end);
    }

    /// <summary>
    /// Draws the route a selected unit still has to drive.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="status">The selected unit's presentation state.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <param name="animationElapsedTime">The monotonic presentation time.</param>
    /// <remarks>
    /// The line leaves the unit, runs through every stop that is still ahead of it and marks
    /// each of them with a cross, so the order the player laid out reads from the picture.
    /// </remarks>
    private void DrawRouteLine(
        SpriteBatch spriteBatch,
        EntitySelectionStatus status,
        Rectangle visibleWorldArea,
        TimeSpan animationElapsedTime)
    {
        if (status.RoutePoints is not IReadOnlyList<Point> routePoints ||
            routePoints.Count == 0)
        {
            return;
        }

        var cameraOffset = new Vector2(visibleWorldArea.X, visibleWorldArea.Y);
        Vector2 from = new Vector2(
            status.WorldBounds.Center.X,
            status.WorldBounds.Center.Y) - cameraOffset;
        foreach (Point routePoint in routePoints)
        {
            Vector2 to = new Vector2(routePoint.X, routePoint.Y) - cameraOffset;
            DrawDashedSegment(spriteBatch, from, to, animationElapsedTime);
            DrawRallyPointCross(spriteBatch, to);
            from = to;
        }
    }

    /// <summary>
    /// Draws one straight run of marching dashes between two view positions.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="start">The starting point in view coordinates.</param>
    /// <param name="end">The end point in view coordinates.</param>
    /// <param name="animationElapsedTime">The monotonic presentation time.</param>
    /// <remarks>
    /// The dashes march along the line so the direction units will take is readable at a
    /// glance. A run shorter than a pixel has no direction and is left out.
    /// </remarks>
    private void DrawDashedSegment(
        SpriteBatch spriteBatch,
        Vector2 start,
        Vector2 end,
        TimeSpan animationElapsedTime)
    {
        Vector2 line = end - start;
        float length = line.Length();
        if (length < 1f)
        {
            return;
        }

        Vector2 direction = line / length;
        float rotation = MathF.Atan2(direction.Y, direction.X);
        float step = RallyDashLength + RallyDashGap;
        float phase = (float)(animationElapsedTime.TotalSeconds * RallyDashSpeed) % step;
        for (float offset = phase - step; offset < length; offset += step)
        {
            float from = Math.Max(0f, offset);
            float to = Math.Min(length, offset + RallyDashLength);
            if (to <= from)
            {
                continue;
            }

            DrawRallyStroke(
                spriteBatch,
                start + (direction * from),
                to - from,
                rotation,
                SelectionLineThickness);
        }
    }

    /// <summary>
    /// Draws the diagonal cross that marks a gathering point.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="centre">The gathering point in view coordinates.</param>
    /// <remarks>
    /// The two strokes run corner to corner of the marker's square, so the mark reads as an X
    /// and stays distinguishable from the upright bars of the status overlays.
    /// </remarks>
    private void DrawRallyPointCross(SpriteBatch spriteBatch, Vector2 centre)
    {
        const float quarterTurn = MathF.PI / 4f;
        float diagonal = RallyCrossRadius * 2f * MathF.Sqrt(2f);
        DrawRallyStroke(
            spriteBatch,
            centre + new Vector2(-RallyCrossRadius, -RallyCrossRadius),
            diagonal,
            quarterTurn,
            RallyCrossThickness);
        DrawRallyStroke(
            spriteBatch,
            centre + new Vector2(-RallyCrossRadius, RallyCrossRadius),
            diagonal,
            -quarterTurn,
            RallyCrossThickness);
    }

    /// <summary>
    /// Draws one straight stroke of a gathering-point marker.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="start">The stroke's starting point in view coordinates.</param>
    /// <param name="length">The stroke length along its own direction.</param>
    /// <param name="rotation">The stroke direction in radians.</param>
    /// <param name="thickness">The stroke width across its own direction.</param>
    /// <remarks>
    /// The single pixel is anchored on the middle of its left edge, so a thick stroke grows to
    /// both sides of the line instead of hanging off it.
    /// </remarks>
    private void DrawRallyStroke(
        SpriteBatch spriteBatch,
        Vector2 start,
        float length,
        float rotation,
        float thickness)
    {
        spriteBatch.Draw(
            _pixel,
            start,
            null,
            RallyPointColor,
            rotation,
            new Vector2(0f, 0.5f),
            new Vector2(length, thickness),
            SpriteEffects.None,
            0f);
    }

    /// <summary>
    /// Draws translucent placement tiles over the selected building preview.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="preview">The current placement preview.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    private void DrawPlacementTiles(
        SpriteBatch spriteBatch,
        BuildingPlacementPreview preview,
        Rectangle visibleWorldArea)
    {
        IReadOnlyList<Rectangle> tileBounds = GetPlacementTileBounds(preview, visibleWorldArea);
        IReadOnlyList<bool> tileValidity = GetPlacementTileValidity(preview);
        for (int index = 0; index < tileBounds.Count; index++)
        {
            Color color = tileValidity[index]
                ? new Color(255, 214, 32) * 0.45f
                : new Color(220, 40, 40) * 0.45f;
            spriteBatch.Draw(_pixel, tileBounds[index], color);
        }
    }

    /// <summary>
    /// Draws the selected entity's framed health bar and optional tanker or technology state.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="status">The selected entity presentation state.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="bottomReservedHeight">Additional space reserved between the status and entity.</param>
    private void DrawEntityStatus(
        SpriteBatch spriteBatch,
        EntitySelectionStatus status,
        Rectangle visibleWorldArea,
        int bottomReservedHeight)
    {
        Color frameColor = new(64, 68, 68);
        Color emptyColor = new(22, 25, 24);
        Rectangle healthBar = EntitySelectionOverlayLayout.GetHealthBarBounds(
            status,
            visibleWorldArea,
            bottomReservedHeight);
        bool isOilSource = status.OilContent.HasValue && !status.IsBuilding;
        var healthInterior = new Rectangle(
            healthBar.X + 1,
            healthBar.Y + 1,
            healthBar.Width - 2,
            healthBar.Height - 2);
        Rectangle healthFill = EntitySelectionOverlayLayout.GetHealthFillBounds(
            healthBar,
            status.HitPoints,
            status.MaximumHitPoints);

        if (!isOilSource)
        {
            spriteBatch.Draw(_pixel, healthBar, frameColor);
            spriteBatch.Draw(_pixel, healthInterior, emptyColor);
            if (healthFill.Width > 0 && healthFill.Height > 0)
            {
                spriteBatch.Draw(
                    _pixel,
                    healthFill,
                    EntitySelectionOverlayLayout.GetHealthColor(
                        status.HitPoints,
                        status.MaximumHitPoints));
            }
        }

        if (status.TankContent is int tankContent &&
            status.MaximumTankContent is int maximumTankContent)
        {
            Rectangle tankBar = EntitySelectionOverlayLayout.GetTankBarBounds(healthBar);
            DrawBlueContentBar(
                spriteBatch,
                tankBar,
                tankContent,
                maximumTankContent,
                frameColor);
        }

        // A transport assembly shows how full it is where a tanker shows its content: both are
        // the one number the player needs before giving the next order.
        if (status.UsedTransportCapacity is int usedPlaces &&
            status.TransportCapacity is int totalPlaces)
        {
            DrawBlueContentBar(
                spriteBatch,
                EntitySelectionOverlayLayout.GetTankBarBounds(healthBar),
                usedPlaces,
                totalPlaces,
                frameColor);
        }

        if (status.OilContent is int oilContent &&
            status.MaximumOilContent is int maximumOilContent)
        {
            Rectangle oilBar = status.IsBuilding
                ? EntitySelectionOverlayLayout.GetTankBarBounds(healthBar)
                : healthBar;
            DrawBlueContentBar(
                spriteBatch,
                oilBar,
                oilContent,
                maximumOilContent,
                frameColor);
        }

        if (status.ProducerNumber is int producerNumber)
        {
            DrawProducerNumber(spriteBatch, healthBar, producerNumber);
        }

        if (status.ControlGroup is int controlGroup)
        {
            DrawControlGroup(spriteBatch, healthBar, controlGroup);
        }

        if (!status.IsBuilding || status.OilContent.HasValue)
        {
            return;
        }

        IReadOnlyList<Rectangle> fields =
            EntitySelectionOverlayLayout.GetTechnologyFieldBounds(healthBar);
        for (int index = 0; index < fields.Count; index++)
        {
            Rectangle field = fields[index];
            var interior = new Rectangle(
                field.X + TechnologyFieldBorderWidth,
                field.Y + TechnologyFieldBorderWidth,
                field.Width - 2 * TechnologyFieldBorderWidth,
                field.Height - 2 * TechnologyFieldBorderWidth);
            spriteBatch.Draw(_pixel, field, frameColor);
            spriteBatch.Draw(
                _pixel,
                interior,
                index < status.TechnologyLevel
                    ? EntitySelectionOverlayLayout.TechnologyFillColor
                    : emptyColor);
        }
    }

    /// <summary>
    /// Draws the sidebar column number of a selected unit-production building.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="healthBarBounds">The health-bar bounds the label is placed above.</param>
    /// <param name="producerNumber">The one-based sidebar column number.</param>
    private void DrawProducerNumber(
        SpriteBatch spriteBatch,
        Rectangle healthBarBounds,
        int producerNumber)
    {
        Rectangle bounds = EntitySelectionOverlayLayout.GetProducerNumberBounds(healthBarBounds);
        string text = GameSidebarProductionBadgeLayout.GetColumnNumberText(producerNumber);
        Vector2 textSize = _resourceFont.MeasureString(text);
        float textScale = bounds.Height / textSize.Y;
        int textWidth = (int)MathF.Ceiling(textSize.X * textScale);
        int padding = GameSidebarProductionBadgeLayout.CounterBackgroundPadding;
        var background = new Rectangle(
            bounds.X + (bounds.Width - textWidth) / 2 - padding,
            bounds.Y - padding,
            textWidth + 2 * padding,
            bounds.Height + 2 * padding);
        spriteBatch.Draw(
            _pixel,
            background,
            GameSidebarProductionBadgeLayout.CounterBackgroundColor);
        spriteBatch.DrawString(
            _resourceFont,
            text,
            new Vector2(background.X + padding, bounds.Y),
            GameSidebarProductionBadgeLayout.ColumnNumberColor,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }

    /// <summary>
    /// Draws the numbered group of a selected unit beside its health bar.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="healthBarBounds">The health-bar bounds the digit is placed beside.</param>
    /// <param name="controlGroup">The group digit from zero through nine.</param>
    private void DrawControlGroup(
        SpriteBatch spriteBatch,
        Rectangle healthBarBounds,
        int controlGroup)
    {
        Rectangle bounds = EntitySelectionOverlayLayout.GetControlGroupBounds(healthBarBounds);
        string text = controlGroup.ToString(CultureInfo.InvariantCulture);
        Vector2 textSize = _resourceFont.MeasureString(text);
        float textScale = bounds.Height / textSize.Y;
        int textWidth = (int)MathF.Ceiling(textSize.X * textScale);
        spriteBatch.DrawString(
            _resourceFont,
            text,
            new Vector2(bounds.Right - textWidth, bounds.Y),
            GameSidebarProductionBadgeLayout.ColumnNumberColor,
            0,
            Vector2.Zero,
            textScale,
            SpriteEffects.None,
            0);
    }

    /// <summary>
    /// Draws every active building upgrade as a gray-framed, white, red-filled arrow bar.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="state">The deterministic state containing buildings and upgrade orders.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="visibleEntityIds">The entity identifiers allowed by fog of war.</param>
    private void DrawBuildingUpgradeProgressBars(
        SpriteBatch spriteBatch,
        LockstepGameState state,
        Rectangle visibleWorldArea,
        IReadOnlySet<Guid>? visibleEntityIds)
    {
        foreach (ProductionOrder order in state.Production.Orders.Where(order =>
                     order.Kind == ProductionOrderKind.BuildingUpgrade && !order.IsPaused))
        {
            Building? target = state.Map.Entities.OfType<Building>().FirstOrDefault(building =>
                building.Id == order.TargetEntityId);
            if (target is null ||
                visibleEntityIds is not null && !visibleEntityIds.Contains(target.Id))
            {
                continue;
            }

            Rectangle bounds = BuildingUpgradeProgressBarLayout.GetBounds(
                EntitySelectionHitTester.GetWorldBounds(target),
                visibleWorldArea);
            int filledSegmentCount =
                BuildingUpgradeProgressBarLayout.GetFilledSegmentCount(order.Progress);
            for (int row = 0; row < BuildingUpgradeProgressBarLayout.Height; row++)
            {
                Rectangle frameRow = BuildingUpgradeProgressBarLayout.GetFrameRowBounds(
                    bounds,
                    row);
                spriteBatch.Draw(
                    _pixel,
                    frameRow,
                    row < BuildingUpgradeProgressBarLayout.Height / 2
                        ? new Color(154, 154, 154)
                        : new Color(58, 58, 58));

                Rectangle interior = BuildingUpgradeProgressBarLayout.GetInteriorRowBounds(
                    bounds,
                    row);
                if (!interior.IsEmpty)
                {
                    spriteBatch.Draw(_pixel, interior, new Color(8, 8, 8));
                }

                for (int segment = 0;
                     segment < BuildingUpgradeProgressBarLayout.SegmentCount;
                     segment++)
                {
                    Rectangle chevron = BuildingUpgradeProgressBarLayout.GetChevronBounds(
                        bounds,
                        row,
                        segment);
                    if (chevron.IsEmpty)
                    {
                        continue;
                    }

                    spriteBatch.Draw(
                        _pixel,
                        chevron,
                        segment < filledSegmentCount
                            ? GetUpgradeProgressColor(row)
                            : Color.White);
                }
            }
        }
    }

    /// <summary>
    /// Gets the world bounds of buildings whose upgrades are currently advancing.
    /// </summary>
    /// <param name="state">The deterministic state containing buildings and upgrade orders.</param>
    /// <param name="visibleEntityIds">The entity identifiers allowed by fog of war.</param>
    /// <returns>The active upgrade-target bounds.</returns>
    private static IReadOnlySet<Rectangle> GetActiveUpgradeTargetBounds(
        LockstepGameState state,
        IReadOnlySet<Guid>? visibleEntityIds)
    {
        ArgumentNullException.ThrowIfNull(state);
        HashSet<Guid> targetIds = state.Production.Orders
            .Where(order =>
                order.Kind == ProductionOrderKind.BuildingUpgrade &&
                !order.IsPaused &&
                order.TargetEntityId.HasValue)
            .Select(order => order.TargetEntityId!.Value)
            .ToHashSet();
        return state.Map.Entities
            .OfType<Building>()
            .Where(building =>
                targetIds.Contains(building.Id) &&
                (visibleEntityIds is null || visibleEntityIds.Contains(building.Id)))
            .Select(EntitySelectionHitTester.GetWorldBounds)
            .ToHashSet();
    }

    /// <summary>
    /// Gets the vertically shaded red used by active upgrade chevrons.
    /// </summary>
    /// <param name="row">The zero-based bar row.</param>
    /// <returns>The red shade for the requested chevron stroke.</returns>
    private static Color GetUpgradeProgressColor(int row) => row switch
    {
        3 => new Color(248, 112, 96),
        4 => new Color(232, 62, 48),
        5 or 6 => new Color(206, 36, 30),
        7 => new Color(174, 24, 22),
        _ => new Color(136, 18, 18),
    };

    /// <summary>
    /// Draws one framed blue content bar shared by tankers and oil sources.
    /// </summary>
    /// <param name="spriteBatch">The active map sprite batch.</param>
    /// <param name="barBounds">The complete framed bar bounds.</param>
    /// <param name="content">The current content.</param>
    /// <param name="maximumContent">The positive maximum content.</param>
    /// <param name="frameColor">The one-pixel frame color.</param>
    private void DrawBlueContentBar(
        SpriteBatch spriteBatch,
        Rectangle barBounds,
        int content,
        int maximumContent,
        Color frameColor)
    {
        var interior = new Rectangle(
            barBounds.X + 1,
            barBounds.Y + 1,
            barBounds.Width - 2,
            barBounds.Height - 2);
        Rectangle fill = EntitySelectionOverlayLayout.GetTankFillBounds(
            barBounds,
            content,
            maximumContent);
        spriteBatch.Draw(_pixel, barBounds, frameColor);
        spriteBatch.Draw(_pixel, interior, new Color(10, 28, 48));
        if (fill.Width > 0 && fill.Height > 0)
        {
            spriteBatch.Draw(_pixel, fill, EntitySelectionOverlayLayout.TankFillColor);
        }
    }

    /// <summary>
    /// Draws lockstep, hash, latency, recovery, and map-control information.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The diagnostics font.</param>
    /// <param name="session">The multiplayer session to present.</param>
    /// <param name="performanceMetrics">The current smoothed frame and draw timing values.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawDebugOverlay(
        SpriteBatch spriteBatch,
        SpriteFont font,
        MultiplayerSession session,
        FramePerformanceMetrics performanceMetrics,
        UiMetrics metrics)
    {
        int contentTop = GameResourceCounterRenderer.GetBounds(metrics).Bottom;
        int panelHeight = metrics.ScalePixels(138);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(metrics.Viewport.X, contentTop, metrics.Viewport.Width, panelHeight),
            new Color(2, 8, 9, 220));
        float scale = metrics.Scale;
        int tick = session.State?.CurrentTick ?? 0;
        string localRole = GameText.Get(session.IsObserver ? "OBSERVING" : "PLAYER");
        string firstLine =
            $"LOCKSTEP {GameRules.TicksPerSecond} Hz    TICK {tick}    RTT {session.RoundTripTime} ms" +
            $"    {localRole} {session.LocalPlayerId}";
        string secondLine =
            $"HASH {session.LastStateHash:X16}    RECOVERIES {session.DesyncRecoveryCount}" +
            $"    ROLLBACKS {session.RollbackRecoveryCount}    {session.StatusText}";
        spriteBatch.DrawString(
            font,
            firstLine,
            new Vector2(24 * scale, contentTop + 15 * scale),
            new Color(193, 218, 218),
            0,
            Vector2.Zero,
            0.48f * scale,
            SpriteEffects.None,
            0);
        spriteBatch.DrawString(
            font,
            secondLine,
            new Vector2(24 * scale, contentTop + 52 * scale),
            session.IsRecoveringFromDesync
                ? new Color(239, 146, 58)
                : new Color(123, 178, 159),
            0,
            Vector2.Zero,
            0.40f * scale,
            SpriteEffects.None,
            0);
        string performanceLine = performanceMetrics.HasSamples
            ? $"FRAME {performanceMetrics.FrameMilliseconds:F2} ms / {performanceMetrics.FramesPerSecond:F1} FPS" +
                $"    DRAW CPU {performanceMetrics.DrawMilliseconds:F2} ms" +
                $"    DRAW BUDGET {performanceMetrics.DrawBudgetPercentage:F0}%"
            : GameText.Get("PERFORMANCE: COLLECTING FRAME TIMINGS");
        Color performanceColor = performanceMetrics.DrawBudgetPercentage switch
        {
            > 100 => new Color(239, 92, 72),
            > 70 => new Color(239, 180, 72),
            _ => new Color(123, 196, 159),
        };
        spriteBatch.DrawString(
            font,
            performanceLine,
            new Vector2(24 * scale, contentTop + 87 * scale),
            performanceColor,
            0,
            Vector2.Zero,
            0.40f * scale,
            SpriteEffects.None,
            0);
        string help =
            GameText.Get("WHEEL: ZOOM    MIDDLE CLICK: 1X    RIGHT DRAG: PAN    F9: NETWORK TEST    F10: HIDE DEBUG    F12: DESYNC    ESC: END GAME");
        Vector2 size = font.MeasureString(help) * (0.32f * scale);
        spriteBatch.DrawString(
            font,
            help,
            new Vector2(
                metrics.Viewport.Width - size.X - 18 * scale,
                metrics.Viewport.Height - size.Y - 14 * scale),
            new Color(136, 153, 148),
            0,
            Vector2.Zero,
            0.32f * scale,
            SpriteEffects.None,
            0);
    }
}
