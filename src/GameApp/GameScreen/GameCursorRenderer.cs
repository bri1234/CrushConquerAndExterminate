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

namespace GameApp.GameScreen;

/// <summary>Draws centered map pointers from the project atlas owned by MonoGame.</summary>
internal sealed class GameCursorRenderer(Texture2D atlas)
{
    private const int Size = 128;
    private const int Confirmation = 11;
    private const float ConfirmationSeconds = .45f;

    /// <summary>Returns the pointer cell in the four-column map atlas.</summary>
    internal static int GetCell(GameCursorMode mode) => mode switch
    {
        GameCursorMode.MapDrag => 0,
        GameCursorMode.EntitySelection => 1,
        GameCursorMode.MoveTarget => 2,
        GameCursorMode.ActionTarget => 3,
        GameCursorMode.RepairTarget => 4,
        GameCursorMode.TankerTarget => 5,
        GameCursorMode.HeadquartersDeployment => 6,
        GameCursorMode.RecycleBuildingUnavailable or GameCursorMode.UpgradeBuildingUnavailable => 7,
        GameCursorMode.RecycleBuilding => 8,
        GameCursorMode.UpgradeBuilding => 9,
        GameCursorMode.CancelBuildingUpgrade => 10,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>Pulses interactive cursors about the hotspot. Dragging stays still.</summary>
    internal void DrawCursor(SpriteBatch batch, GameCursorMode mode, Point mouse, TimeSpan time, float scale)
    {
        if (mode == GameCursorMode.Default)
        {
            return;
        }

        float pulse = mode == GameCursorMode.MapDrag ? 0f : MathF.Sin((float)time.TotalSeconds * 6f);
        Draw(batch, GetCell(mode), mouse.ToVector2(), (36f + pulse * 1.8f) * scale, Color.White);
    }

    /// <summary>Shrinks and fades the destination marker once per command.</summary>
    internal void DrawTargetConfirmation(SpriteBatch batch, Vector2 position, TimeSpan time, float scale)
    {
        float age = (float)time.TotalSeconds / ConfirmationSeconds;
        if (age is >= 0 and < 1)
        {
            Draw(batch, Confirmation, position, (54f - 32f * age) * scale, Color.White * (1f - age * age));
        }
    }

    /// <summary>Rocks the gold repair wrench using match time so it freezes while paused.</summary>
    internal void DrawRepairMarker(SpriteBatch batch, Vector2 position, float width, TimeSpan time)
    {
        float angle = .24f * MathF.Sin((float)time.TotalSeconds * 6f);
        Draw(batch, GetCell(GameCursorMode.RepairTarget), position, width, new Color(255, 207, 72), angle);
    }

    /// <summary>Places the center of the scaled source cell at the supplied position.</summary>
    private void Draw(SpriteBatch batch, int cell, Vector2 position, float width, Color tint, float angle = 0)
    {
        var source = new Rectangle(cell % 4 * Size, cell / 4 * Size, Size, Size);
        batch.Draw(atlas, position, source, tint, angle, new Vector2(Size / 2), width / Size, SpriteEffects.None, 0);
    }
}
