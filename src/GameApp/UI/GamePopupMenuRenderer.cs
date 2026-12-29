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

using GameApp.Simulation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>
/// Identifies an action in the centered in-game popup menu.
/// </summary>
internal enum GamePopupMenuItem
{
    /// <summary>Opens the application settings.</summary>
    Options,

    /// <summary>Writes a save game of the running match.</summary>
    SaveGame,

    /// <summary>Closes the popup and returns to the match.</summary>
    Back,

    /// <summary>Ends the current match.</summary>
    EndGame,

    /// <summary>Cycles the authoritative match speed.</summary>
    Speed,

    /// <summary>Shows the control reference.</summary>
    Controls,
}

/// <summary>
/// Draws and hit-tests the centered in-game popup menu.
/// </summary>
internal sealed class GamePopupMenuRenderer : IDisposable
{
    private const int ReferencePanelWidth = 300;
    private const int ReferencePanelHeight = 332;
    private const int ReferenceButtonWidth = 240;
    private const int ReferenceButtonHeight = 42;
    private const int ReferenceButtonSpacing = 8;
    private const int ReferencePanelPadding = 20;
    private const float ReferenceTextScale = 0.5f;

    private static readonly (GamePopupMenuItem Item, string Label)[] MenuItems =
    [
        (GamePopupMenuItem.Options, "Game Options"),
        (GamePopupMenuItem.SaveGame, "Save Game"),
        (GamePopupMenuItem.Back, "Resume Game"),
        (GamePopupMenuItem.EndGame, "End Game"),
        (GamePopupMenuItem.Speed, "Speed"),
        (GamePopupMenuItem.Controls, "Controls"),
    ];

    private readonly Texture2D _pixel;
    private readonly DialogButtonTextures _buttons;

    /// <summary>
    /// Creates the reusable popup-menu textures.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create textures.</param>
    internal GamePopupMenuRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _pixel = IndustrialUiTextures.GetWhitePixel(graphicsDevice);
        _buttons = new DialogButtonTextures(graphicsDevice, ReferenceButtonWidth, ReferenceButtonHeight);
    }

    /// <summary>
    /// Gets the centered popup panel bounds.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <returns>The centered panel rectangle.</returns>
    internal static Rectangle GetPanelBounds(UiMetrics metrics)
    {
        return DialogLayout.CenterPanel(metrics, ReferencePanelWidth, ReferencePanelHeight);
    }

    /// <summary>
    /// Gets the bounds of one popup-menu row.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="index">The zero-based menu-row index.</param>
    /// <returns>The centered row rectangle.</returns>
    internal static Rectangle GetItemBounds(UiMetrics metrics, int index)
    {
        if ((uint)index >= MenuItems.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        Rectangle panelBounds = GetPanelBounds(metrics);
        int width = metrics.ScalePixels(ReferenceButtonWidth);
        int height = metrics.ScalePixels(ReferenceButtonHeight);
        int spacing = metrics.ScalePixels(ReferenceButtonSpacing);
        int padding = metrics.ScalePixels(ReferencePanelPadding);
        return new Rectangle(
            panelBounds.Center.X - width / 2,
            panelBounds.Y + padding + index * (height + spacing),
            width,
            height);
    }

    /// <summary>
    /// Finds the popup-menu action at a screen position.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="position">The screen position to inspect.</param>
    /// <param name="item">The matching menu action when one exists.</param>
    /// <returns>Whether a popup-menu row contains the position.</returns>
    internal static bool TryGetItem(
        UiMetrics metrics,
        Point position,
        out GamePopupMenuItem item)
    {
        for (int index = 0; index < MenuItems.Length; index++)
        {
            if (GetItemBounds(metrics, index).Contains(position))
            {
                item = MenuItems[index].Item;
                return true;
            }
        }

        item = default;
        return false;
    }

    /// <summary>
    /// Draws the dimmed backdrop, centered panel, and menu rows, including host-only pacing.
    /// </summary>
    /// <param name="spriteBatch">The sprite batch used for rendering.</param>
    /// <param name="font">The interface font.</param>
    /// <param name="mousePosition">The current mouse position.</param>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="speed">The current authoritative speed.</param>
    /// <param name="canChangeSpeed">Whether this peer controls match pacing.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        SpriteFont font,
        Point mousePosition,
        UiMetrics metrics,
        SimulationSpeed speed = SimulationSpeed.Normal,
        bool canChangeSpeed = true)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(font);

        Rectangle panelBounds = GetPanelBounds(metrics);
        int outerBorder = metrics.ScalePixels(2);
        int innerBorder = metrics.ScalePixels(1);
        int innerInset = metrics.ScalePixels(7);

        spriteBatch.Begin(samplerState: SamplerState.LinearClamp);
        spriteBatch.Draw(
            _pixel,
            new Rectangle(metrics.Viewport.X, metrics.Viewport.Y, metrics.Viewport.Width, metrics.Viewport.Height),
            new Color(0, 3, 6, 165));
        IndustrialUiPrimitives.DrawPanel(
            spriteBatch,
            _pixel,
            panelBounds,
            IndustrialPalette.PanelFillOpaque,
            IndustrialPalette.BorderOuterBright,
            IndustrialPalette.BorderInnerDim,
            outerBorder,
            innerBorder,
            innerInset);

        for (int index = 0; index < MenuItems.Length; index++)
        {
            Rectangle bounds = GetItemBounds(metrics, index);
            bool enabled = MenuItems[index].Item != GamePopupMenuItem.Speed || canChangeSpeed;
            bool hovered = enabled && bounds.Contains(mousePosition);
            string label = MenuItems[index].Item == GamePopupMenuItem.Speed
                ? GameText.Format("Speed: {0}", SimulationSpeeds.Label(speed)) +
                    (canChangeSpeed ? "" : GameText.Get(" (host)"))
                : GameText.Get(MenuItems[index].Label);
            UiPointer.Hand |= hovered;
            if (enabled && MenuItems[index].Item == GamePopupMenuItem.Speed)
            {
                ChoiceField.Draw(spriteBatch, font, _pixel, bounds, label, ReferenceTextScale * metrics.Scale, hovered);
                continue;
            }

            spriteBatch.Draw(_buttons.Get(hovered), bounds, Color.White);

            float textScale = ReferenceTextScale * metrics.Scale;
            Vector2 textSize = font.MeasureString(label) * textScale;
            spriteBatch.DrawString(
                font,
                label,
                new Vector2(
                    bounds.Center.X - textSize.X / 2,
                    bounds.Center.Y - textSize.Y / 2),
                !enabled ? Color.Gray : hovered ? new Color(224, 247, 255) : new Color(184, 207, 219),
                0,
                Vector2.Zero,
                textScale,
                SpriteEffects.None,
                0);
        }

        spriteBatch.End();
    }

    /// <summary>
    /// Releases the generated popup-menu textures.
    /// </summary>
    public void Dispose()
    {
        _buttons.Dispose();
    }
}
