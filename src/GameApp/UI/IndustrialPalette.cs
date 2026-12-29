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

namespace GameApp.UI;

/// <summary>
/// Provides the named colors of the industrial interface theme.
/// Renderers reference these instead of repeating raw channel values.
/// </summary>
internal static class IndustrialPalette
{
    /// <summary>The saturated orange used for primary headlines.</summary>
    internal static readonly Color Accent = new(231, 88, 42);

    /// <summary>The slightly darker orange used for secondary highlights.</summary>
    internal static readonly Color AccentDim = new(225, 82, 37);

    /// <summary>The near-black background of the application window.</summary>
    internal static readonly Color Background = new(8, 10, 9);

    /// <summary>The opaque fill of a modal dialog panel.</summary>
    internal static readonly Color PanelFill = new(7, 16, 22, 245);

    /// <summary>The fill of a modal dialog panel drawn above a running match.</summary>
    internal static readonly Color PanelFillOpaque = new(7, 16, 22, 250);

    /// <summary>The fill of the header strip inside a dialog panel.</summary>
    internal static readonly Color PanelHeaderFill = new(11, 29, 39, 235);

    /// <summary>The drop shadow cast by a dialog panel.</summary>
    internal static readonly Color PanelShadow = new(0, 0, 0, 190);

    /// <summary>The dimming layer drawn behind a modal dialog.</summary>
    internal static readonly Color ModalScrim = new(0, 3, 6, 185);

    /// <summary>The bright outer border of a dialog panel.</summary>
    internal static readonly Color BorderOuter = new(59, 104, 125);

    /// <summary>The bright outer border of a dialog panel drawn above a running match.</summary>
    internal static readonly Color BorderOuterBright = new(84, 126, 146);

    /// <summary>The dim inner border of a dialog panel.</summary>
    internal static readonly Color BorderInner = new(25, 57, 72);

    /// <summary>The dim inner border of a dialog panel drawn above a running match.</summary>
    internal static readonly Color BorderInnerDim = new(30, 62, 77);

    /// <summary>The separator drawn below a dialog header strip.</summary>
    internal static readonly Color HeaderSeparator = new(78, 133, 153);

    /// <summary>The primary text color of the industrial theme.</summary>
    internal static readonly Color TextPrimary = new(210, 231, 238);

    /// <summary>The muted text color used for captions and hints.</summary>
    internal static readonly Color TextMuted = new(142, 183, 200);

    /// <summary>The muted text color used for table and section labels.</summary>
    internal static readonly Color TextLabel = new(154, 190, 202);

    /// <summary>The bright text color of a hovered button label.</summary>
    internal static readonly Color ButtonLabelHovered = new(224, 242, 250);

    /// <summary>The regular text color of a button label.</summary>
    internal static readonly Color ButtonLabel = new(205, 219, 224);
}
