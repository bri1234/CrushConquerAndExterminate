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
/// Identifies one action in the runtime-error dialog shown above a paused match.
/// </summary>
internal enum MatchRuntimeErrorAction
{
    /// <summary>Retries match presentation and resumes the synchronized match.</summary>
    Continue,

    /// <summary>Ends the affected match and returns to the main menu.</summary>
    EndGame,
}

/// <summary>
/// Draws and hit-tests the modal error shown after a recoverable in-match failure.
/// </summary>
internal sealed class MatchRuntimeErrorDialogRenderer : IDisposable
{
    private const int ReferencePanelWidth = 720;
    private const int ReferencePanelHeight = 320;
    private const int ReferenceButtonWidth = 220;
    private const int ReferenceButtonHeight = 44;
    private const int ReferenceButtonGap = 24;
    private const float ReferenceTitleScale = 0.62f;
    private const float ReferenceMessageScale = 0.46f;
    private const float ReferenceButtonTextScale = 0.48f;
    private const int MaximumMessageLines = 5;
    private static readonly (MatchRuntimeErrorAction Action, string Label)[] Actions =
    [
        (MatchRuntimeErrorAction.Continue, "Continue"),
        (MatchRuntimeErrorAction.EndGame, "End Game"),
    ];

    private readonly Texture2D _pixel;
    private readonly DialogButtonTextures _buttons;

    /// <summary>
    /// Creates the dialog's reusable textures.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    internal MatchRuntimeErrorDialogRenderer(GraphicsDevice graphicsDevice)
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
    /// Gets one action button's bounds.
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
            ReferenceButtonHeight, index, Actions.Length, ReferenceButtonGap, bottomOffset: 70);
    }

    /// <summary>
    /// Finds the runtime-error action at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The position to inspect.</param>
    /// <param name="action">The matching action when found.</param>
    /// <returns>Whether an action button contains the position.</returns>
    internal static bool TryGetAction(
        UiMetrics metrics,
        Point position,
        out MatchRuntimeErrorAction action)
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
    /// Draws the error message and its available recovery actions.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="message">The concise exception description.</param>
    /// <param name="canContinue">Whether retrying presentation is safe and currently available.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        string message,
        bool canContinue,
        Point mousePosition,
        UiMetrics metrics)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        Rectangle panel = GetPanelBounds(metrics);
        int outerBorder = metrics.ScalePixels(2);
        int innerBorder = metrics.ScalePixels(1);
        int innerInset = metrics.ScalePixels(7);
        float messageScale = ReferenceMessageScale * metrics.Scale;
        float maximumMessageWidth = panel.Width - metrics.ScalePixels(70);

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

        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "The match encountered an error",
            panel,
            panel.Y + metrics.ScalePixels(32),
            ReferenceTitleScale * metrics.Scale,
            IndustrialPalette.Accent);

        IReadOnlyList<string> lines = WrapMessage(
            font,
            message,
            messageScale,
            maximumMessageWidth);
        float lineHeight = font.LineSpacing * messageScale;
        float messageY = panel.Y + metrics.ScalePixels(92);
        foreach (string line in lines)
        {
            IndustrialUiPrimitives.DrawCenteredText(
                spriteBatch,
                font,
                line,
                panel,
                messageY,
                messageScale,
                IndustrialPalette.TextPrimary);
            messageY += lineHeight;
        }

        IndustrialUiPrimitives.DrawCenteredText(
            spriteBatch,
            font,
            "The complete exception was written to the log file.",
            panel,
            panel.Bottom - metrics.ScalePixels(116),
            ReferenceMessageScale * metrics.Scale,
            IndustrialPalette.TextMuted);

        for (int index = 0; index < Actions.Length; index++)
        {
            Rectangle bounds = GetActionBounds(metrics, index);
            bool enabled = Actions[index].Action != MatchRuntimeErrorAction.Continue || canContinue;
            bool hovered = enabled && bounds.Contains(mousePosition);
            spriteBatch.Draw(_buttons.Get(hovered), bounds, Color.White);
            float textScale = ReferenceButtonTextScale * metrics.Scale;
            Color textColor = enabled
                ? hovered ? IndustrialPalette.ButtonLabelHovered : IndustrialPalette.ButtonLabel
                : new Color(85, 105, 113);
            IndustrialUiPrimitives.DrawCenteredText(
                spriteBatch,
                font,
                Actions[index].Label,
                bounds,
                bounds.Center.Y - font.LineSpacing * textScale / 2,
                textScale,
                textColor);
        }

        spriteBatch.End();
    }

    /// <summary>
    /// Wraps and truncates an exception message so it remains inside the dialog.
    /// </summary>
    /// <param name="font">The font used to measure words.</param>
    /// <param name="message">The message to wrap.</param>
    /// <param name="scale">The final text scale.</param>
    /// <param name="maximumWidth">The maximum line width in screen pixels.</param>
    /// <returns>The lines that can be rendered safely.</returns>
    private static IReadOnlyList<string> WrapMessage(
        SpriteFont font,
        string message,
        float scale,
        float maximumWidth)
    {
        string normalized = string.Join(' ', message.Split(
            (char[]?)null,
            StringSplitOptions.RemoveEmptyEntries));
        var lines = new List<string>();
        string line = string.Empty;
        foreach (string word in normalized.Split(' '))
        {
            string candidate = line.Length == 0 ? word : line + " " + word;
            if (line.Length == 0 || font.MeasureString(candidate).X * scale <= maximumWidth)
            {
                line = candidate;
                continue;
            }

            lines.Add(line);
            line = word;
            if (lines.Count == MaximumMessageLines)
            {
                break;
            }
        }

        if (lines.Count < MaximumMessageLines && line.Length > 0)
        {
            lines.Add(line);
        }

        if (string.Join(' ', lines) != normalized && lines.Count > 0)
        {
            lines[^1] = lines[^1].TrimEnd('.', '…') + "…";
        }

        return lines;
    }

    /// <summary>
    /// Releases generated dialog textures.
    /// </summary>
    public void Dispose()
    {
        _buttons.Dispose();
    }
}
