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

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Production.Prototypes;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>
/// Draws the translucent dome a Mechanoids shield assembly projects around itself.
/// </summary>
internal sealed class ShieldDomeRenderer : IDisposable
{
    /// <summary>The alpha in the middle of the dome, where it barely tints.</summary>
    private const int CentreAlpha = 18;

    /// <summary>The alpha at the rim of the dome, where the bubble is visible.</summary>
    private const int RimAlpha = 110;

    /// <summary>How sharply the dome gathers its opacity towards the rim.</summary>
    private const float RimExponent = 6f;

    private readonly Texture2D _dome;

    /// <summary>
    /// Creates a renderer holding the prepared dome texture.
    /// </summary>
    /// <param name="graphicsDevice">The device creating the texture.</param>
    internal ShieldDomeRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _dome = CreateDomeTexture(graphicsDevice);
    }

    /// <summary>
    /// Draws the dome of every shield carrier overlapping the visible world area.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="entities">The entities to inspect.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        IEnumerable<GameEntity> entities,
        Rectangle visibleWorldArea)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(entities);

        int radius = PrototypeAuraSystem.AuraRadiusInPixels;
        foreach (GameEntity carrier in entities.Where(IsShieldCarrier))
        {
            Vector2 centre = carrier.Position.ToVector2();
            var bounds = new Rectangle(
                (int)centre.X - radius,
                (int)centre.Y - radius,
                _dome.Width,
                _dome.Height);
            if (!visibleWorldArea.Intersects(bounds))
            {
                continue;
            }

            spriteBatch.Draw(
                _dome,
                new Vector2(bounds.X - visibleWorldArea.X, bounds.Y - visibleWorldArea.Y),
                Color.White);
        }
    }

    /// <summary>Releases the dome texture.</summary>
    public void Dispose() => _dome.Dispose();

    /// <summary>
    /// Determines whether one entity projects a shield.
    /// </summary>
    /// <param name="entity">The entity to inspect.</param>
    /// <returns><see langword="true"/> for a living vehicle carrying the shield assembly.</returns>
    internal static bool IsShieldCarrier(GameEntity entity) =>
        entity is DamageableEntity { IsDestroyed: false } &&
        CombatLoadoutResolver.TryGetUpperAssembly(entity, out PrototypeWeaponDefinition? weapon) &&
        weapon.Role == PrototypeWeaponRole.Shield;

    /// <summary>
    /// Draws the dome once into a texture the size of the aura.
    /// </summary>
    /// <param name="graphicsDevice">The device creating the texture.</param>
    /// <returns>The prepared texture with premultiplied alpha.</returns>
    /// <remarks>
    /// The sprite batch blends with premultiplied alpha, so the colour channels are scaled by
    /// the alpha here instead of being tinted at draw time.
    /// </remarks>
    private static Texture2D CreateDomeTexture(GraphicsDevice graphicsDevice)
    {
        int radius = PrototypeAuraSystem.AuraRadiusInPixels;
        int diameter = (radius * 2) + 1;
        var pixels = new Color[diameter * diameter];
        for (int y = 0; y < diameter; y++)
        {
            for (int x = 0; x < diameter; x++)
            {
                int deltaX = x - radius;
                int deltaY = y - radius;
                float distance = MathF.Sqrt((deltaX * deltaX) + (deltaY * deltaY));
                pixels[(y * diameter) + x] = distance > radius
                    ? Color.Transparent
                    : CreateDomePixel(distance / radius);
            }
        }

        var texture = new Texture2D(graphicsDevice, diameter, diameter);
        texture.SetData(pixels);
        return texture;
    }

    /// <summary>
    /// Gets the premultiplied colour of one point of the dome.
    /// </summary>
    /// <param name="rimDistance">Zero in the middle of the dome, one at its rim.</param>
    /// <returns>The premultiplied pixel colour.</returns>
    private static Color CreateDomePixel(float rimDistance)
    {
        int alpha = CentreAlpha +
            (int)((RimAlpha - CentreAlpha) * MathF.Pow(rimDistance, RimExponent));
        return new Color(
            140 * alpha / 255,
            210 * alpha / 255,
            255 * alpha / 255,
            alpha);
    }
}
