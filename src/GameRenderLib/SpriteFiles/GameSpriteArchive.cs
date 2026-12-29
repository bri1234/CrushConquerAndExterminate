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

using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Owns runtime sprites, palettes, and static sprite relationships.
/// </summary>
public sealed class GameSpriteArchive : IDisposable
{
    private readonly IReadOnlyDictionary<int, GameSprite> _sprites;
    private readonly IReadOnlyDictionary<string, GameSpritePalette> _palettes;
    private readonly IReadOnlyDictionary<int, GameSpriteLink> _spriteLinksByPrimarySpriteId;
    private readonly IReadOnlyDictionary<int, GameSpriteDirectionalAnimationSet>
        _directionalAnimationSetsByDefinitionId;
    private readonly IReadOnlyDictionary<int, GameSpritePrototypeAnimationSet>
        _prototypeAnimationSetsByWeaponIndex;
    private bool _isDisposed;

    /// <summary>
    /// Creates a loaded sprite archive that owns all supplied resources.
    /// </summary>
    /// <param name="sprites">The sprites keyed by their stable identifiers.</param>
    /// <param name="palettes">The palettes keyed by their unique identifiers.</param>
    /// <param name="spriteLinks">The primary-to-secondary sprite relationships.</param>
    /// <param name="directionalAnimationSets">The definition-specific directional animation sets.</param>
    /// <param name="prototypeAnimationSets">The module-specific prototype upper animation sets.</param>
    internal GameSpriteArchive(
        IDictionary<int, GameSprite> sprites,
        IDictionary<string, GameSpritePalette> palettes,
        IEnumerable<GameSpriteLink> spriteLinks,
        IEnumerable<GameSpriteDirectionalAnimationSet> directionalAnimationSets,
        IEnumerable<GameSpritePrototypeAnimationSet> prototypeAnimationSets)
    {
        ArgumentNullException.ThrowIfNull(sprites);
        ArgumentNullException.ThrowIfNull(palettes);
        ArgumentNullException.ThrowIfNull(spriteLinks);
        ArgumentNullException.ThrowIfNull(directionalAnimationSets);
        ArgumentNullException.ThrowIfNull(prototypeAnimationSets);
        _sprites = new Dictionary<int, GameSprite>(sprites);
        _palettes = new Dictionary<string, GameSpritePalette>(palettes, StringComparer.Ordinal);
        _spriteLinksByPrimarySpriteId = spriteLinks.ToDictionary(link => link.PrimarySpriteId);
        _directionalAnimationSetsByDefinitionId = directionalAnimationSets.ToDictionary(
            set => set.DefinitionId);
        _prototypeAnimationSetsByWeaponIndex = prototypeAnimationSets.ToDictionary(
            set => set.WeaponIndex);
    }

    /// <summary>
    /// Gets the loaded sprites keyed by their stable identifiers.
    /// </summary>
    public IReadOnlyDictionary<int, GameSprite> Sprites => _sprites;

    /// <summary>
    /// Gets the loaded palettes keyed by their unique identifiers.
    /// </summary>
    public IReadOnlyDictionary<string, GameSpritePalette> Palettes => _palettes;

    /// <summary>
    /// Gets the definition-specific directional animation sets.
    /// </summary>
    public IReadOnlyDictionary<int, GameSpriteDirectionalAnimationSet> DirectionalAnimationSets =>
        _directionalAnimationSetsByDefinitionId;

    /// <summary>Gets prototype upper animation sets keyed by module-table index.</summary>
    public IReadOnlyDictionary<int, GameSpritePrototypeAnimationSet> PrototypeAnimationSets =>
        _prototypeAnimationSetsByWeaponIndex;

    /// <summary>
    /// Gets a directional animation set by object-definition identifier.
    /// </summary>
    /// <param name="definitionId">The stable object-definition identifier.</param>
    /// <returns>The matching directional animation set.</returns>
    public GameSpriteDirectionalAnimationSet GetDirectionalAnimationSet(int definitionId)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return _directionalAnimationSetsByDefinitionId[definitionId];
    }

    /// <summary>
    /// Tries to get a directional animation set by object-definition identifier.
    /// </summary>
    /// <param name="definitionId">The stable object-definition identifier.</param>
    /// <param name="set">Receives the matching set.</param>
    /// <returns><see langword="true"/> when the definition exists.</returns>
    public bool TryGetDirectionalAnimationSet(
        int definitionId,
        [NotNullWhen(true)] out GameSpriteDirectionalAnimationSet? set)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return _directionalAnimationSetsByDefinitionId.TryGetValue(definitionId, out set);
    }

    /// <summary>Tries to get a prototype upper animation set.</summary>
    /// <param name="weaponIndex">The prototype module-table index.</param>
    /// <param name="set">Receives the matching set.</param>
    /// <returns><see langword="true"/> when the module exists.</returns>
    public bool TryGetPrototypeAnimationSet(
        int weaponIndex,
        [NotNullWhen(true)] out GameSpritePrototypeAnimationSet? set)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return _prototypeAnimationSetsByWeaponIndex.TryGetValue(weaponIndex, out set);
    }

    /// <summary>
    /// Gets a sprite by its stable identifier.
    /// </summary>
    /// <param name="spriteId">The sprite identifier to find.</param>
    /// <returns>The matching sprite.</returns>
    /// <exception cref="KeyNotFoundException">The archive does not contain the identifier.</exception>
    public GameSprite GetSprite(int spriteId)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        return _sprites[spriteId];
    }

    /// <summary>
    /// Gets a palette by its unique identifier.
    /// </summary>
    /// <param name="paletteId">The palette identifier to find.</param>
    /// <returns>The matching palette.</returns>
    /// <exception cref="KeyNotFoundException">The archive does not contain the identifier.</exception>
    public GameSpritePalette GetPalette(string paletteId)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(paletteId);
        return _palettes[paletteId];
    }

    /// <summary>
    /// Initializes missing secondary sprite states from the static CCS relationships.
    /// Existing explicit entity states remain unchanged.
    /// </summary>
    /// <param name="entities">The entities whose missing secondary sprite states are initialized.</param>
    internal void InitializeSecondarySpriteStates(IEnumerable<GameEntity> entities)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        ArgumentNullException.ThrowIfNull(entities);

        foreach (GameEntity entity in entities)
        {
            if (entity.SecondarySprite is not null ||
                !_spriteLinksByPrimarySpriteId.TryGetValue(entity.SpriteId, out GameSpriteLink? link))
            {
                continue;
            }

            entity.SecondarySprite = new SecondarySpriteState(link.SecondarySpriteId)
            {
                Direction = entity.Direction,
                Angle = entity is MobileEntity mobile
                    ? mobile.BodyAngle
                    : KkndDirectionAngle.FromEightDirection(entity.Direction),
            };
        }
    }

    /// <summary>
    /// Releases all sprite textures owned by the archive.
    /// </summary>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        foreach (GameSprite sprite in _sprites.Values)
        {
            sprite.Dispose();
        }

        _isDisposed = true;
    }
}
