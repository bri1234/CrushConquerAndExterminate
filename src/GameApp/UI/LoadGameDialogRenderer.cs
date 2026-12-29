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
using GameApp.Saves;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>
/// Draws and hit-tests the save-game list.
/// </summary>
internal sealed class LoadGameDialogRenderer : IDisposable
{
    /// <summary>The number of save rows shown at once.</summary>
    internal const int VisibleRowCount = 10;

    private const int DialogWidth = 860;
    private const int DialogHeight = 596;
    private const int DialogTop = 58;
    private const int RowStartY = 96;
    private const int RowHeight = 34;
    private const int RowSpacing = 4;
    private const int ActionButtonWidth = 190;
    private const int ActionButtonHeight = 52;

    private readonly Texture2D _pixel;
    private readonly Texture2D _button;
    private readonly Texture2D _hoveredButton;

    /// <summary>
    /// Creates the textures used by the save-game list.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    internal LoadGameDialogRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _button = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ActionButtonWidth,
            ActionButtonHeight,
            hovered: false);
        _hoveredButton = IndustrialTextureFactory.CreateButton(
            graphicsDevice,
            ActionButtonWidth,
            ActionButtonHeight,
            hovered: true);
    }

    /// <summary>
    /// Calculates the clickable bounds of one save row.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based visible row index.</param>
    /// <returns>The row rectangle in screen coordinates.</returns>
    internal static Rectangle GetRowBounds(UiMetrics metrics, int index)
    {
        if ((uint)index >= VisibleRowCount)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        Rectangle dialogBounds = GetDialogBounds(metrics);
        int inset = (int)(24 * scale);
        return new Rectangle(
            dialogBounds.X + inset,
            dialogBounds.Y + (int)((RowStartY + index * (RowHeight + RowSpacing)) * scale),
            dialogBounds.Width - inset * 2,
            (int)(RowHeight * scale));
    }

    /// <summary>
    /// Calculates the clickable bounds of the close button.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The button rectangle in screen coordinates.</returns>
    internal static Rectangle GetCloseButtonBounds(UiMetrics metrics)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        Rectangle dialogBounds = GetDialogBounds(metrics);
        int width = (int)(ActionButtonWidth * scale);
        int height = (int)(ActionButtonHeight * scale);
        return new Rectangle(
            dialogBounds.Center.X - width / 2,
            dialogBounds.Bottom - height - (int)(24 * scale),
            width,
            height);
    }

    /// <summary>
    /// Draws the save-game list above the already drawn background screen.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="entries">The listed saves, newest first.</param>
    /// <param name="statusText">The status line below the list.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        IReadOnlyList<GameSaveEntry> entries,
        string statusText,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(entries);
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        Rectangle dialogBounds = GetDialogBounds(metrics);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(0, 0, metrics.Viewport.Width, metrics.Viewport.Height),
            IndustrialPalette.ModalScrim);
        IndustrialUiPrimitives.DrawPanel(
            spriteBatch,
            _pixel,
            dialogBounds,
            IndustrialPalette.PanelFillOpaque,
            IndustrialPalette.BorderOuterBright,
            IndustrialPalette.BorderInnerDim,
            Math.Max(1, (int)(2 * scale)),
            Math.Max(1, (int)(1 * scale)),
            (int)(7 * scale));
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "LOAD GAME",
            dialogBounds,
            dialogBounds.Y + 42 * scale,
            0.72f * scale,
            IndustrialPalette.TextPrimary);

        DrawRows(spriteBatch, font, entries, mousePosition, metrics);
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            statusText,
            dialogBounds,
            dialogBounds.Bottom - 96 * scale,
            0.42f * scale,
            IndustrialPalette.TextMuted);

        Rectangle closeBounds = GetCloseButtonBounds(metrics);
        bool closeHovered = closeBounds.Contains(mousePosition);
        spriteBatch.Draw(closeHovered ? _hoveredButton : _button, closeBounds, Color.White);
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "BACK",
            closeBounds,
            closeBounds.Center.Y - 9 * scale,
            0.5f * scale,
            closeHovered ? IndustrialPalette.ButtonLabelHovered : IndustrialPalette.ButtonLabel);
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
    /// Draws every visible save row, or the empty-list hint.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="entries">The listed saves, newest first.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawRows(
        SpriteBatch spriteBatch,
        SpriteFont font,
        IReadOnlyList<GameSaveEntry> entries,
        Point mousePosition,
        UiMetrics metrics)
    {
        float scale = metrics.Scale;
        if (entries.Count == 0)
        {
            IndustrialUiPrimitives.DrawCenteredText(
                spriteBatch,
                font,
                "No saved games yet",
                GetDialogBounds(metrics),
                GetRowBounds(new UiMetrics(metrics.Viewport, scale), 2).Y,
                0.5f * scale,
                IndustrialPalette.TextMuted);
            return;
        }

        int rowCount = Math.Min(entries.Count, VisibleRowCount);
        for (int index = 0; index < rowCount; index++)
        {
            Rectangle row = GetRowBounds(new UiMetrics(metrics.Viewport, scale), index);
            GameSaveHeader header = entries[index].Header;
            bool hovered = row.Contains(mousePosition);
            spriteBatch.Draw(
                _pixel,
                row,
                hovered ? new Color(20, 47, 59, 245) : new Color(13, 27, 35, 235));
            spriteBatch.Draw(
                _pixel,
                new Rectangle(row.X, row.Bottom - Math.Max(1, (int)scale), row.Width, Math.Max(1, (int)scale)),
                new Color(4, 11, 15));

            float textScale = 0.46f * scale;
            float textY = row.Center.Y - font.MeasureString(header.Label).Y * textScale / 2;
            spriteBatch.DrawString(
                font,
                header.Kind == GameSaveKind.Autosave ? "AUTO" : GameText.Get("SAVE"),
                new Vector2(row.X + 16 * scale, textY),
                header.Kind == GameSaveKind.Autosave
                    ? IndustrialPalette.TextLabel
                    : IndustrialPalette.Accent,
                0,
                Vector2.Zero,
                textScale,
                SpriteEffects.None,
                0);
            UiPointer.Hand |= hovered;
            var load = new Rectangle(row.Right - metrics.ScalePixels(77), row.Y + 2,
                metrics.ScalePixels(73), row.Height - 4);
            ChoiceField.DrawPanel(spriteBatch, _pixel, load, hovered);
            ChoiceField.DrawText(spriteBatch, font, load, GameText.Get("Load >"), textScale, IndustrialPalette.TextPrimary);
            var detail = new Rectangle(load.X - metrics.ScalePixels(317), row.Y, metrics.ScalePixels(312), row.Height);
            ChoiceField.DrawText(spriteBatch, font, detail, FormatDetail(header), textScale, IndustrialPalette.TextMuted);
            int nameX = row.X + metrics.ScalePixels(114);
            var name = new Rectangle(nameX, row.Y, detail.Left - nameX, row.Height);
            ChoiceField.DrawText(spriteBatch, font, name, header.Label, textScale,
                hovered ? IndustrialPalette.ButtonLabelHovered : IndustrialPalette.TextPrimary);
        }
    }

    /// <summary>
    /// Builds the right-hand description of one save row.
    /// </summary>
    /// <param name="header">The save description.</param>
    /// <returns>The formatted match duration and save time.</returns>
    private static string FormatDetail(GameSaveHeader header) =>
        GameText.Format(
            "{0:hh\\:mm\\:ss} played   {1:yyyy-MM-dd HH:mm}",
            header.MatchDuration,
            header.SavedAtUtc.ToLocalTime());

    /// <summary>
    /// Calculates the centered dialog bounds.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The dialog rectangle in screen coordinates.</returns>
    private static Rectangle GetDialogBounds(UiMetrics metrics)
    {
        float scale = metrics.Scale;
        int width = (int)(DialogWidth * scale);
        int height = (int)(DialogHeight * scale);
        return new Rectangle(
            (metrics.Viewport.Width - width) / 2,
            IndustrialUiPrimitives.GetCanvasTop(new UiMetrics(metrics.Viewport, scale)) + (int)(DialogTop * scale),
            width,
            height);
    }
}
