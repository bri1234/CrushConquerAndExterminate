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
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Sidebar;

/// <summary>Calculates the popup panel placed left of one sidebar icon.</summary>
internal static class GameSidebarHoverPopupLayout
{
    private const int OriginalTileSize = 32;
    private const int OriginalPanelHeight = 26;
    private const int OriginalPadding = 4;
    private const int OriginalVerticalOffset = 2;
    private const int BorderThickness = 1;

    /// <summary>The panel height converted to the sidebar reference size.</summary>
    internal const int PanelHeight =
        OriginalPanelHeight * GameSidebarLayout.TileSize / OriginalTileSize;

    /// <summary>The inner text padding converted to the sidebar reference size.</summary>
    internal const int Padding = OriginalPadding * GameSidebarLayout.TileSize / OriginalTileSize;

    /// <summary>The popup border color.</summary>
    internal static readonly Color BorderColor = new(112, 112, 88, 255);

    /// <summary>The popup background color.</summary>
    internal static readonly Color BackgroundColor = new(6, 8, 6, 245);

    /// <summary>The popup text color.</summary>
    internal static readonly Color TextColor = new(255, 214, 148);

    /// <summary>
    /// Gets the popup panel placed immediately left of the hovered icon.
    /// </summary>
    /// <param name="metrics">The viewport and interface scale of the frame.</param>
    /// <param name="iconBounds">The hovered icon bounds.</param>
    /// <param name="textSize">The unscaled font measurement.</param>
    /// <returns>The popup panel bounds clamped to the viewport.</returns>
    internal static Rectangle GetPanelBounds(
        UiMetrics metrics,
        Rectangle iconBounds,
        Vector2 textSize)
    {
        int padding = metrics.ScalePixels(Padding);
        int requestedWidth = (int)MathF.Ceiling(textSize.X * metrics.Scale) + 2 * padding;
        int width = Math.Min(requestedWidth, metrics.Viewport.Width);
        int height = Math.Min(
            Math.Max(metrics.ScalePixels(PanelHeight), (int)MathF.Ceiling(textSize.Y * metrics.Scale) + 2 * padding),
            metrics.Viewport.Height);
        int x = Math.Max(metrics.Viewport.X, iconBounds.Left - width);
        int requestedY = iconBounds.Top + metrics.ScalePixels(OriginalVerticalOffset * GameSidebarLayout.TileSize / OriginalTileSize);
        int y = Math.Clamp(requestedY, metrics.Viewport.Y, metrics.Viewport.Y + metrics.Viewport.Height - height);
        return new Rectangle(x, y, width, height);
    }

    /// <summary>
    /// Gets the panel interior inside its scaled one-pixel border.
    /// </summary>
    /// <param name="panelBounds">The complete popup panel.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The inner background bounds.</returns>
    internal static Rectangle GetInteriorBounds(Rectangle panelBounds, float displayScale)
    {
        int border = GameDisplayScale.ScalePixels(BorderThickness, displayScale);
        return new Rectangle(
            panelBounds.X + border,
            panelBounds.Y + border,
            Math.Max(0, panelBounds.Width - 2 * border),
            Math.Max(0, panelBounds.Height - 2 * border));
    }

    /// <summary>
    /// Gets the vertically centered text origin inside one popup panel.
    /// </summary>
    /// <param name="panelBounds">The complete popup panel.</param>
    /// <param name="textSize">The unscaled font measurement.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The text origin in screen pixels.</returns>
    internal static Vector2 GetTextPosition(
        Rectangle panelBounds,
        Vector2 textSize,
        float displayScale)
    {
        int padding = GameDisplayScale.ScalePixels(Padding, displayScale);
        float textHeight = textSize.Y * displayScale;
        return new Vector2(
            panelBounds.X + padding,
            panelBounds.Y + Math.Max(0, (panelBounds.Height - textHeight) / 2f));
    }
}
