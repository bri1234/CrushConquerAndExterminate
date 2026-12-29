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

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>
/// Draws the winner and final player statistics after a multiplayer match ends.
/// </summary>
internal sealed class MatchResultDialogRenderer : IDisposable
{
    private const int ReferencePanelWidth = 1000;
    private const int ReferencePanelHeight = 540;
    private const int ReferenceTableInset = 30;
    private const int ReferenceTableTop = 108;
    private const int ReferenceHeaderHeight = 32;
    private const int ReferenceRowHeight = 32;
    private const int ReferenceButtonWidth = 220;
    private const int ReferenceButtonHeight = 44;
    private const float ReferenceTitleScale = 0.68f;
    private const float ReferenceSubtitleScale = 0.42f;
    private const float ReferenceHeaderScale = 0.34f;
    private const float ReferenceRowScale = 0.38f;
    private const float ReferenceButtonScale = 0.48f;
    private static readonly int[] ReferenceColumns = [0, 180, 270, 335, 400, 495, 570, 680, 940];
    private static readonly string[] Headings =
        ["PLAYER", "RESULT", "KILLS", "LOSSES", "FRIENDLY FIRE", "CRUSHED", "RESOURCES", "RANK"];

    private readonly Texture2D _pixel;
    private readonly DialogButtonTextures _buttons;

    /// <summary>
    /// Creates reusable textures for the result dialog.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    internal MatchResultDialogRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _buttons = new DialogButtonTextures(graphicsDevice, ReferenceButtonWidth, ReferenceButtonHeight);
    }

    /// <summary>Gets the centered result panel.</summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The result-panel rectangle.</returns>
    internal static Rectangle GetPanelBounds(UiMetrics metrics)
    {
        return DialogLayout.CenterPanel(metrics, ReferencePanelWidth, ReferencePanelHeight);
    }

    /// <summary>Gets the confirmation button returning to the main menu.</summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The confirmation-button rectangle.</returns>
    internal static Rectangle GetConfirmBounds(UiMetrics metrics)
    {
        return DialogLayout.ButtonBounds(metrics, GetPanelBounds(metrics), ReferenceButtonWidth,
            ReferenceButtonHeight, 0, 1, 0, bottomOffset: 64);
    }

    /// <summary>Gets one final-statistics row.</summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="rowIndex">The zero-based player row.</param>
    /// <returns>The player-row rectangle.</returns>
    internal static Rectangle GetPlayerRowBounds(
        UiMetrics metrics,
        int rowIndex)
    {
        if ((uint)rowIndex >= GameCoreLib.GameRules.MaximumPlayerCount)
        {
            throw new ArgumentOutOfRangeException(nameof(rowIndex));
        }

        Rectangle panel = GetPanelBounds(metrics);
        int inset = metrics.ScalePixels(ReferenceTableInset);
        int tableTop = metrics.ScalePixels(ReferenceTableTop);
        int headerHeight = metrics.ScalePixels(ReferenceHeaderHeight);
        int rowHeight = metrics.ScalePixels(ReferenceRowHeight);
        return new Rectangle(
            panel.X + inset,
            panel.Y + tableTop + headerHeight + rowIndex * rowHeight,
            panel.Width - inset * 2,
            rowHeight);
    }

    /// <summary>Gets whether the confirmation button contains a screen position.</summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The position to hit-test.</param>
    /// <returns>Whether the result dialog was confirmed.</returns>
    internal static bool IsConfirm(
        UiMetrics metrics,
        Point position) =>
        GetConfirmBounds(metrics).Contains(position);

    /// <summary>
    /// Draws the modal winner heading, statistics table, and confirmation button.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="view">The completed match values to display.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        MatchResultDialogView view,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(view);
        if (view.Players.Count is < 1 or > GameCoreLib.GameRules.MaximumPlayerCount)
        {
            throw new ArgumentException("The result table requires one through eight players.", nameof(view));
        }

        Rectangle panel = GetPanelBounds(metrics);
        int border = metrics.ScalePixels(2);
        int innerBorder = metrics.ScalePixels(1);
        int innerInset = metrics.ScalePixels(7);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(metrics.Viewport.X, metrics.Viewport.Y, metrics.Viewport.Width, metrics.Viewport.Height),
            IndustrialPalette.ModalScrim);
        IndustrialUiPrimitives.DrawPanel(
            spriteBatch,
            _pixel,
            panel,
            IndustrialPalette.PanelFillOpaque,
            IndustrialPalette.BorderOuterBright,
            IndustrialPalette.BorderInnerDim,
            border,
            innerBorder,
            innerInset);

        DrawFittedCenteredText(
            spriteBatch,
            font,
            view.Title,
            panel,
            panel.Y + metrics.ScalePixels(24),
            ReferenceTitleScale * metrics.Scale,
            IndustrialPalette.Accent,
            panel.Width - metrics.ScalePixels(70));
        if (view.Subtitle.Length > 0)
        {
            DrawFittedCenteredText(
                spriteBatch,
                font,
                view.Subtitle,
                panel,
                panel.Y + metrics.ScalePixels(68),
                ReferenceSubtitleScale * metrics.Scale,
                IndustrialPalette.TextPrimary,
                panel.Width - metrics.ScalePixels(90));
        }

        DrawTable(spriteBatch, font, view.Players, metrics, panel);
        Rectangle confirmBounds = GetConfirmBounds(metrics);
        bool hovered = confirmBounds.Contains(mousePosition);
        spriteBatch.Draw(_buttons.Get(hovered), confirmBounds, Color.White);
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "Confirm",
            confirmBounds,
            confirmBounds.Center.Y - font.LineSpacing * ReferenceButtonScale * metrics.Scale / 2,
            ReferenceButtonScale * metrics.Scale,
            hovered ? IndustrialPalette.ButtonLabelHovered : IndustrialPalette.ButtonLabel);
        spriteBatch.End();
    }

    /// <summary>Draws the statistics header, rows, dividers, and outer border.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="players">The ordered final statistics.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="panel">The containing result panel.</param>
    private void DrawTable(
        SpriteBatch spriteBatch,
        SpriteFont font,
        IReadOnlyList<MatchResultPlayerRow> players,
        UiMetrics metrics,
        Rectangle panel)
    {
        int inset = metrics.ScalePixels(ReferenceTableInset);
        int headerHeight = metrics.ScalePixels(ReferenceHeaderHeight);
        var header = new Rectangle(
            panel.X + inset,
            panel.Y + metrics.ScalePixels(ReferenceTableTop),
            panel.Width - inset * 2,
            headerHeight);
        spriteBatch.Draw(_pixel, header, IndustrialPalette.PanelHeaderFill);
        for (int column = 0; column < Headings.Length; column++)
        {
            DrawCellText(
                spriteBatch,
                font,
                GameText.Get(Headings[column]),
                GetCellBounds(header, column, metrics.Scale),
                ReferenceHeaderScale * metrics.Scale,
                IndustrialPalette.TextLabel);
        }

        for (int rowIndex = 0; rowIndex < players.Count; rowIndex++)
        {
            MatchResultPlayerRow player = players[rowIndex];
            Rectangle row = GetPlayerRowBounds(metrics, rowIndex);
            spriteBatch.Draw(
                _pixel,
                row,
                rowIndex % 2 == 0 ? new Color(7, 23, 30, 248) : new Color(10, 29, 37, 248));
            string[] values =
            [
                player.PlayerName,
                GameText.Get(player.IsWinner ? "WINNER" : "ELIMINATED"),
                player.Kills.ToString(),
                player.Losses.ToString(),
                player.FriendlyFireKills.ToString(),
                player.CrushedLosses.ToString(),
                player.EarnedResources.ToString(),
                GameText.Get(player.RankName),
            ];
            for (int column = 0; column < values.Length; column++)
            {
                Color color = column == 1 && player.IsWinner
                    ? IndustrialPalette.Accent
                    : player.IsWinner
                        ? IndustrialPalette.TextPrimary
                        : IndustrialPalette.TextMuted;
                DrawCellText(
                    spriteBatch,
                    font,
                    values[column],
                    GetCellBounds(row, column, metrics.Scale),
                    ReferenceRowScale * metrics.Scale,
                    color);
            }
        }

        int lineThickness = Math.Max(1, metrics.ScalePixels(1));
        int tableBottom = GetPlayerRowBounds(metrics, players.Count - 1).Bottom;
        for (int column = 1; column < ReferenceColumns.Length - 1; column++)
        {
            int x = header.X + metrics.ScalePixels(ReferenceColumns[column]);
            spriteBatch.Draw(
                _pixel,
                new Rectangle(x, header.Y, lineThickness, tableBottom - header.Y),
                new Color(43, 76, 87));
        }

        IndustrialUiPrimitives.DrawBorder(
            spriteBatch,
            _pixel,
            new Rectangle(header.X, header.Y, header.Width, tableBottom - header.Y),
            Math.Max(1, metrics.ScalePixels(1)),
            IndustrialPalette.BorderOuterBright);
    }

    /// <summary>Gets one table cell from reference-space column offsets.</summary>
    /// <param name="row">The complete table row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The cell rectangle.</returns>
    internal static Rectangle GetCellBounds(Rectangle row, int column, float displayScale)
    {
        int logicalOffset = ReferenceColumns[column];
        int offset = logicalOffset == 0
            ? 0
            : GameDisplayScale.ScalePixels(logicalOffset, displayScale);
        int x = row.X + offset;
        int width = GameDisplayScale.ScalePixels(
            ReferenceColumns[column + 1] - ReferenceColumns[column],
            displayScale);
        return new Rectangle(x, row.Y, width, row.Height);
    }

    /// <summary>Fits left-aligned text inside one table cell and centers it vertically.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="text">The displayed value.</param>
    /// <param name="bounds">The containing cell.</param>
    /// <param name="scale">The final text scale.</param>
    /// <param name="color">The text color.</param>
    private static void DrawCellText(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string text,
        Rectangle bounds,
        float scale,
        Color color)
    {
        int inset = Math.Max(4, bounds.Height / 4);
        Vector2 measured = font.MeasureString(text);
        if (measured.X > 0)
        {
            scale = Math.Min(scale, Math.Max(1, bounds.Width - 2 * inset) / measured.X);
        }
        Vector2 size = measured * scale;
        spriteBatch.DrawString(
            font,
            text,
            new Vector2(
                bounds.X + inset,
                bounds.Center.Y - size.Y / 2),
            color,
            0,
            Vector2.Zero,
            scale,
            SpriteEffects.None,
            0);
    }

    /// <summary>Draws centered text, reducing its scale only when needed to fit.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="text">The displayed text.</param>
    /// <param name="bounds">The horizontal centering bounds.</param>
    /// <param name="y">The top position.</param>
    /// <param name="scale">The preferred final scale.</param>
    /// <param name="color">The text color.</param>
    /// <param name="maximumWidth">The maximum rendered width.</param>
    private static void DrawFittedCenteredText(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string text,
        Rectangle bounds,
        float y,
        float scale,
        Color color,
        float maximumWidth)
    {
        float naturalWidth = font.MeasureString(text).X * scale;
        float fittedScale = naturalWidth > maximumWidth
            ? scale * maximumWidth / naturalWidth
            : scale;
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            text,
            bounds,
            y,
            fittedScale,
            color);
    }

    /// <summary>Releases the generated button textures.</summary>
    public void Dispose()
    {
        _buttons.Dispose();
    }
}
