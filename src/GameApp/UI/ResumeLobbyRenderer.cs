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
/// Draws and hit-tests the screen a restored match waits on.
/// </summary>
/// <remarks>
/// This screen shows and never edits. Every value it lists is already part of the restored
/// simulation, so an editable control here could only ever desynchronise the match. Keeping the
/// resume screen separate from the configurable lobby makes that impossible by construction
/// rather than by remembering to disable each control.
/// </remarks>
internal sealed class ResumeLobbyRenderer : IDisposable
{
    /// <summary>The number of participant rows shown.</summary>
    internal const int VisibleRowCount = 8;

    private const int DialogWidth = 760;
    private const int DialogHeight = 560;
    private const int DialogTop = 66;
    private const int RowStartY = 150;
    private const int RowHeight = 32;
    private const int RowSpacing = 4;
    private const int ActionButtonWidth = 190;
    private const int ActionButtonHeight = 52;

    private readonly Texture2D _pixel;
    private readonly Texture2D _button;
    private readonly Texture2D _hoveredButton;

    /// <summary>
    /// Creates the textures used by the resume screen.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    internal ResumeLobbyRenderer(GraphicsDevice graphicsDevice)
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
    /// Calculates the bounds of the button that continues the match.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The button rectangle in screen coordinates.</returns>
    internal static Rectangle GetContinueButtonBounds(UiMetrics metrics) =>
        GetActionButtonBounds(metrics, isRight: false);

    /// <summary>
    /// Calculates the bounds of the button that abandons the resume.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The button rectangle in screen coordinates.</returns>
    internal static Rectangle GetCancelButtonBounds(UiMetrics metrics) =>
        GetActionButtonBounds(metrics, isRight: true);

    /// <summary>
    /// Calculates the bounds of one participant row.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based row index.</param>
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
    /// Draws the resume screen above the already drawn background.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="view">The state of the restored match.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        ResumeLobbyView view,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(view);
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
            "CONTINUE SAVED GAME",
            dialogBounds,
            dialogBounds.Y + 40 * scale,
            0.66f * scale,
            IndustrialPalette.TextPrimary);
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            view.MatchSummary,
            dialogBounds,
            dialogBounds.Y + 86 * scale,
            0.46f * scale,
            IndustrialPalette.TextLabel);

        DrawParticipants(spriteBatch, font, view, metrics);
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            view.StatusText,
            dialogBounds,
            dialogBounds.Bottom - 104 * scale,
            0.44f * scale,
            view.CanContinue
                ? IndustrialPalette.TextMuted
                : IndustrialPalette.Accent);

        DrawActionButton(
            spriteBatch,
            font,
            "CONTINUE",
            GetContinueButtonBounds(metrics),
            view.CanContinue,
            mousePosition,
            scale);
        DrawActionButton(
            spriteBatch,
            font,
            "CANCEL",
            GetCancelButtonBounds(metrics),
            enabled: true,
            mousePosition,
            scale);
        spriteBatch.End();
    }

    /// <summary>
    /// Releases the generated screen textures.
    /// </summary>
    public void Dispose()
    {
        _hoveredButton.Dispose();
        _button.Dispose();
    }

    /// <summary>
    /// Draws every participant the save recorded.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="view">The state of the restored match.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    private void DrawParticipants(
        SpriteBatch spriteBatch,
        SpriteFont font,
        ResumeLobbyView view,
        UiMetrics metrics)
    {
        float scale = metrics.Scale;
        for (int index = 0; index < view.Participants.Count && index < VisibleRowCount; index++)
        {
            ResumeLobbyParticipant participant = view.Participants[index];
            Rectangle row = GetRowBounds(new UiMetrics(metrics.Viewport, scale), index);
            spriteBatch.Draw(_pixel, row, new Color(13, 27, 35, 235));

            float textScale = 0.44f * scale;
            float textY = row.Center.Y - font.MeasureString(participant.Name).Y * textScale / 2;
            spriteBatch.DrawString(
                font,
                participant.Name,
                new Vector2(row.X + 16 * scale, textY),
                IndustrialPalette.TextPrimary,
                0,
                Vector2.Zero,
                textScale,
                SpriteEffects.None,
                0);

            Vector2 stateSize = font.MeasureString(GameText.Get(participant.State)) * textScale;
            spriteBatch.DrawString(
                font,
                GameText.Get(participant.State),
                new Vector2(row.Right - 16 * scale - stateSize.X, textY),
                participant.IsPending ? IndustrialPalette.Accent : IndustrialPalette.TextMuted,
                0,
                Vector2.Zero,
                textScale,
                SpriteEffects.None,
                0);
        }
    }

    /// <summary>
    /// Draws one action button in its enabled or disabled appearance.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="label">The button label.</param>
    /// <param name="bounds">The button bounds.</param>
    /// <param name="enabled">Whether the action can be taken.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    private void DrawActionButton(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string label,
        Rectangle bounds,
        bool enabled,
        Point mousePosition,
        float scale)
    {
        bool hovered = enabled && bounds.Contains(mousePosition);
        spriteBatch.Draw(
            hovered ? _hoveredButton : _button,
            bounds,
            enabled ? Color.White : new Color(120, 120, 120, 190));
        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            label,
            bounds,
            bounds.Center.Y - 9 * scale,
            0.5f * scale,
            enabled
                ? hovered ? IndustrialPalette.ButtonLabelHovered : IndustrialPalette.ButtonLabel
                : IndustrialPalette.TextMuted);
    }

    /// <summary>
    /// Calculates one of the two action buttons below the participant list.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="isRight">Whether the right of the two buttons is requested.</param>
    /// <returns>The button rectangle in screen coordinates.</returns>
    private static Rectangle GetActionButtonBounds(
        UiMetrics metrics,
        bool isRight)
    {
        GameDisplayScale.Validate(metrics.Scale);
        float scale = metrics.Scale;
        Rectangle dialogBounds = GetDialogBounds(metrics);
        int width = (int)(ActionButtonWidth * scale);
        int height = (int)(ActionButtonHeight * scale);
        int gap = (int)(28 * scale);
        int left = dialogBounds.Center.X - (width * 2 + gap) / 2;
        return new Rectangle(
            left + (isRight ? width + gap : 0),
            dialogBounds.Bottom - height - (int)(24 * scale),
            width,
            height);
    }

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
