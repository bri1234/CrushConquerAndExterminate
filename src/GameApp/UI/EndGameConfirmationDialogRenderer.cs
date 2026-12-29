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
/// Identifies one action in the end-game confirmation dialog.
/// </summary>
internal enum EndGameConfirmationAction
{
    /// <summary>Ends the current match.</summary>
    Yes,

    /// <summary>Closes the dialog and returns to the paused game popup.</summary>
    No,
}

/// <summary>
/// Draws and hit-tests the modal confirmation shown before ending a match.
/// </summary>
internal sealed class EndGameConfirmationDialogRenderer : IDisposable
{
    private const int ReferencePanelWidth = 500;
    private const int ReferencePanelHeight = 190;
    private const int ReferenceButtonWidth = 170;
    private const int ReferenceButtonHeight = 44;
    private const int ReferenceButtonGap = 24;
    private const float ReferenceQuestionScale = 0.5f;
    private const float ReferenceButtonTextScale = 0.48f;
    private static readonly (EndGameConfirmationAction Action, string Label)[] Actions =
    [
        (EndGameConfirmationAction.Yes, "Yes"),
        (EndGameConfirmationAction.No, "No"),
    ];

    private readonly Texture2D _pixel;
    private readonly DialogButtonTextures _buttons;

    /// <summary>
    /// Creates the dialog's reusable textures.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    internal EndGameConfirmationDialogRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _buttons = new DialogButtonTextures(graphicsDevice, ReferenceButtonWidth, ReferenceButtonHeight);
    }

    /// <summary>
    /// Gets the centered dialog bounds.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The dialog rectangle.</returns>
    internal static Rectangle GetPanelBounds(UiMetrics metrics)
    {
        return DialogLayout.CenterPanel(metrics, ReferencePanelWidth, ReferencePanelHeight);
    }

    /// <summary>
    /// Gets one confirmation button's bounds.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based action index.</param>
    /// <returns>The button rectangle.</returns>
    internal static Rectangle GetActionBounds(UiMetrics metrics, int index)
    {
        if ((uint)index >= Actions.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        return DialogLayout.ButtonBounds(metrics, GetPanelBounds(metrics), ReferenceButtonWidth,
            ReferenceButtonHeight, index, Actions.Length, ReferenceButtonGap, bottomOffset: 66);
    }

    /// <summary>
    /// Finds the confirmation action at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The position to inspect.</param>
    /// <param name="action">The matching action when found.</param>
    /// <returns>Whether an action button contains the position.</returns>
    internal static bool TryGetAction(
        UiMetrics metrics,
        Point position,
        out EndGameConfirmationAction action)
    {
        for (int index = 0; index < Actions.Length; index++)
        {
            if (GetActionBounds(metrics, index).Contains(position))
            {
                action = Actions[index].Action;
                return true;
            }
        }

        action = default;
        return false;
    }

    /// <summary>
    /// Draws the dimmed backdrop, question, and confirmation buttons.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        Rectangle panel = GetPanelBounds(metrics);
        int outerBorder = metrics.ScalePixels(2);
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
            outerBorder,
            innerBorder,
            innerInset);

        string question = GameText.Get("Do you really want to end the game?");
        float questionScale = ReferenceQuestionScale * metrics.Scale;
        Vector2 questionSize = font.MeasureString(question) * questionScale;
        spriteBatch.DrawString(
            font,
            question,
            new Vector2(
                panel.Center.X - questionSize.X / 2,
                panel.Y + metrics.ScalePixels(42)),
            IndustrialPalette.TextPrimary,
            0,
            Vector2.Zero,
            questionScale,
            SpriteEffects.None,
            0);

        for (int index = 0; index < Actions.Length; index++)
        {
            Rectangle bounds = GetActionBounds(metrics, index);
            bool hovered = bounds.Contains(mousePosition);
            spriteBatch.Draw(_buttons.Get(hovered), bounds, Color.White);
            float textScale = ReferenceButtonTextScale * metrics.Scale;
            Vector2 textSize = font.MeasureString(GameText.Get(Actions[index].Label)) * textScale;
            spriteBatch.DrawString(
                font,
                GameText.Get(Actions[index].Label),
                new Vector2(
                    bounds.Center.X - textSize.X / 2,
                    bounds.Center.Y - textSize.Y / 2),
                hovered ? new Color(224, 247, 255) : new Color(184, 207, 219),
                0,
                Vector2.Zero,
                textScale,
                SpriteEffects.None,
                0);
        }

        spriteBatch.End();
    }

    /// <summary>
    /// Releases generated dialog textures.
    /// </summary>
    public void Dispose()
    {
        _buttons.Dispose();
    }
}
