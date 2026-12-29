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

namespace GameApp.Sidebar;

/// <summary>Draws the faction atlas owned by the content manager.</summary>
internal sealed class GameSidebarIconSet(Texture2D atlas)
{
    private const int Size = 128;
    private const int Columns = 16;

    /// <summary>Maps a production or command identifier to its atlas cell.</summary>
    internal static Rectangle Cell(int index) =>
        new(index % Columns * Size, index / Columns * Size, Size, Size);

    /// <summary>Draws a command with optional selection brackets in cell zero.</summary>
    internal void Draw(SpriteBatch batch, int index, Rectangle bounds, Color tint, bool selected = false)
    {
        batch.Draw(atlas, bounds, Cell(index), tint);
        if (selected)
        {
            batch.Draw(atlas, bounds, Cell(0), Color.White);
        }
    }
}
