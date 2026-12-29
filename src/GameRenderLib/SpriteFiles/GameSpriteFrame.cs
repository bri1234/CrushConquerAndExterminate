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

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Represents one sprite frame.
/// </summary>
public sealed class GameSpriteFrame
{
    /// <summary>Creates a sprite frame.</summary>
    public GameSpriteFrame(
        int index,
        Rectangle sourceRectangle,
        int originX,
        int originY,
        IEnumerable<GameSpriteCollisionBox> collisionBoxes,
        IEnumerable<GameSpriteAttachmentPoint> attachmentPoints,
        GameSpritePaletteBinding paletteBinding,
        IEnumerable<string> paletteIds)
        : this(index, sourceRectangle, originX, originY, collisionBoxes, attachmentPoints,
            [new GameSpritePaletteSelection(GameSpritePaletteRole.Primary, paletteBinding, paletteIds)])
    {
    }

    /// <summary>Creates a sprite frame with palette choices for its rendering roles.</summary>
    public GameSpriteFrame(
        int index,
        Rectangle sourceRectangle,
        int originX,
        int originY,
        IEnumerable<GameSpriteCollisionBox> collisionBoxes,
        IEnumerable<GameSpriteAttachmentPoint> attachmentPoints,
        IEnumerable<GameSpritePaletteSelection> paletteSelections)
    {
        ArgumentNullException.ThrowIfNull(collisionBoxes);
        ArgumentNullException.ThrowIfNull(attachmentPoints);
        ArgumentNullException.ThrowIfNull(paletteSelections);

        Index = index;
        SourceRectangle = sourceRectangle;
        OriginX = originX;
        OriginY = originY;
        CollisionBoxes = Array.AsReadOnly(collisionBoxes.ToArray());
        AttachmentPoints = Array.AsReadOnly(attachmentPoints.ToArray());
        PaletteSelections = Array.AsReadOnly(paletteSelections.ToArray());
    }

    /// <summary>Gets the frame index within its animation.</summary>
    public int Index
    {
        get;
    }

    /// <summary>Gets the frame rectangle inside the sprite texture.</summary>
    public Rectangle SourceRectangle
    {
        get;
    }

    /// <summary>Gets the horizontal drawing origin in pixels.</summary>
    public int OriginX
    {
        get;
    }

    /// <summary>Gets the vertical drawing origin in pixels.</summary>
    public int OriginY
    {
        get;
    }

    /// <summary>Gets the collision boxes associated with the frame.</summary>
    public IReadOnlyList<GameSpriteCollisionBox> CollisionBoxes
    {
        get;
    }

    /// <summary>Gets the attachment points associated with the frame.</summary>
    public IReadOnlyList<GameSpriteAttachmentPoint> AttachmentPoints
    {
        get;
    }

    /// <summary>Gets the palette source and selection rule for normal object rendering.</summary>
    public GameSpritePaletteBinding PaletteBinding => GetSelection(GameSpritePaletteRole.Primary).Binding;

    /// <summary>Gets whether normal object rendering selects a palette by player color.</summary>
    public bool UsesPlayerColor => PaletteBinding != GameSpritePaletteBinding.LpkDefault;

    /// <summary>
    /// Gets the normal palette identifiers. The LPK default has one; player-color bindings have eight.
    /// </summary>
    public IReadOnlyList<string> PaletteIds => GetSelection(GameSpritePaletteRole.Primary).PaletteIds;

    /// <summary>Gets the palettes available for the frame's rendering roles.</summary>
    public IReadOnlyList<GameSpritePaletteSelection> PaletteSelections { get; }

    /// <summary>Gets the palette identifier for one player color.</summary>
    /// <param name="playerColor">The zero-based player-color identifier.</param>
    /// <param name="role">The use of the sprite frame.</param>
    /// <param name="playerFaction">The owner's faction for sprites without a fixed faction.</param>
    /// <returns>The palette identifier used by the frame.</returns>
    public string GetPaletteId(
        int playerColor = 0,
        GameSpritePaletteRole role = GameSpritePaletteRole.Primary,
        GameSpriteFaction playerFaction = GameSpriteFaction.None)
    {
        return GetSelection(role).GetPaletteId(playerColor, playerFaction);
    }

    /// <summary>Gets the selection for a role, falling back to the normal object palette.</summary>
    private GameSpritePaletteSelection GetSelection(GameSpritePaletteRole role)
    {
        return PaletteSelections.FirstOrDefault(selection => selection.Role == role)
            ?? PaletteSelections.First(selection => selection.Role == GameSpritePaletteRole.Primary);
    }
}
