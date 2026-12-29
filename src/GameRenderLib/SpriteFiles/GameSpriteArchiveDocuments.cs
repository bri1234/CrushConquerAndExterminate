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
/// Describes the identity and version of a CCS archive.
/// </summary>
internal sealed class SpriteArchiveManifestDocument
{
    /// <summary>Gets or sets the CCS format identifier.</summary>
    public string Format { get; set; } = string.Empty;

    /// <summary>Gets or sets the CCS format version.</summary>
    public int Version
    {
        get; set;
    }
}

/// <summary>
/// Describes one sprite sheet and its animations.
/// </summary>
internal sealed class SpriteDocument
{
    /// <summary>Gets or sets the stable sprite identifier.</summary>
    public int Id
    {
        get; set;
    }

    /// <summary>Gets or sets the imported sprite name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the gameplay category.</summary>
    public GameSpriteCategory Category
    {
        get; set;
    }

    /// <summary>Gets or sets the associated faction.</summary>
    public GameSpriteFaction Faction
    {
        get; set;
    }

    /// <summary>Gets or sets the PNG ZIP entry name.</summary>
    public string Image { get; set; } = string.Empty;

    /// <summary>Gets or sets the PNG width.</summary>
    public int ImageWidth
    {
        get; set;
    }

    /// <summary>Gets or sets the PNG height.</summary>
    public int ImageHeight
    {
        get; set;
    }

    /// <summary>Gets or sets the sprite animations.</summary>
    public AnimationDocument[]? Animations
    {
        get; set;
    }

    /// <summary>Gets or sets the sprite direction tables.</summary>
    public DirectionTableDocument[]? DirectionTables
    {
        get; set;
    }
}

/// <summary>
/// Describes one sprite animation.
/// </summary>
internal sealed class AnimationDocument
{
    /// <summary>Gets or sets the animation index.</summary>
    public int Index
    {
        get; set;
    }

    /// <summary>Gets or sets the sequence offset relative to the MOBD sprite root.</summary>
    public int SequenceOffset
    {
        get; set;
    }

    /// <summary>Gets or sets the raw MOBD timing value.</summary>
    public uint TimingRaw
    {
        get; set;
    }

    /// <summary>Gets or sets the sequence terminator.</summary>
    public int Terminator
    {
        get; set;
    }

    /// <summary>Gets or sets the ordered animation frames.</summary>
    public FrameDocument[]? Frames
    {
        get; set;
    }
}

/// <summary>
/// Describes one definition-specific directional animation set.
/// </summary>
internal sealed class DirectionalAnimationSetDocument
{
    /// <summary>Gets or sets the stable object-definition identifier.</summary>
    public int DefinitionId
    {
        get; set;
    }

    /// <summary>Gets or sets the required primary layer.</summary>
    public DirectionalAnimationLayerDocument? Primary
    {
        get; set;
    }

    /// <summary>Gets or sets the optional attached layer.</summary>
    public DirectionalAnimationLayerDocument? Secondary
    {
        get; set;
    }
}

/// <summary>
/// Describes the directional animations of one prototype upper assembly.
/// </summary>
internal sealed class PrototypeAnimationSetDocument
{
    /// <summary>Gets or sets the prototype module-table index.</summary>
    public int WeaponIndex
    {
        get; set;
    }

    /// <summary>Gets or sets the upper sprite layer.</summary>
    public DirectionalAnimationLayerDocument? Layer
    {
        get; set;
    }
}

/// <summary>
/// Describes the directional animation banks of one sprite layer.
/// </summary>
internal sealed class DirectionalAnimationLayerDocument
{
    /// <summary>Gets or sets the stable CCS sprite identifier.</summary>
    public int SpriteId
    {
        get; set;
    }

    /// <summary>Gets or sets the state-dependent banks.</summary>
    public DirectionalAnimationBankDocument[]? Banks
    {
        get; set;
    }
}

/// <summary>
/// Describes one state-dependent direction-to-animation mapping.
/// </summary>
internal sealed class DirectionalAnimationBankDocument
{
    /// <summary>Gets or sets the state selecting this bank.</summary>
    public GameSpriteDirectionalAnimationState State
    {
        get; set;
    }

    /// <summary>Gets or sets nullable animation indices ordered clockwise from north.</summary>
    public int?[]? AnimationIndicesByDirection
    {
        get; set;
    }
}

/// <summary>
/// Describes one frame and its placement in a sprite sheet.
/// </summary>
internal sealed class FrameDocument
{
    /// <summary>Gets or sets the frame index.</summary>
    public int Index
    {
        get; set;
    }

    /// <summary>Gets or sets the frame X coordinate.</summary>
    public int X
    {
        get; set;
    }

    /// <summary>Gets or sets the frame Y coordinate.</summary>
    public int Y
    {
        get; set;
    }

    /// <summary>Gets or sets the frame width.</summary>
    public int Width
    {
        get; set;
    }

    /// <summary>Gets or sets the frame height.</summary>
    public int Height
    {
        get; set;
    }

    /// <summary>Gets or sets the horizontal origin.</summary>
    public int OriginX
    {
        get; set;
    }

    /// <summary>Gets or sets the vertical origin.</summary>
    public int OriginY
    {
        get; set;
    }

    /// <summary>Gets or sets the collision boxes.</summary>
    public GameSpriteCollisionBox[]? CollisionBoxes
    {
        get; set;
    }

    /// <summary>Gets or sets the attachment points.</summary>
    public GameSpriteAttachmentPoint[]? AttachmentPoints
    {
        get; set;
    }

    /// <summary>Gets or sets the palettes available for the frame's rendering roles.</summary>
    public PaletteSelectionDocument[]? PaletteSelections
    {
        get; set;
    }
}

/// <summary>Describes a palette choice for one frame rendering role.</summary>
internal sealed class PaletteSelectionDocument
{
    /// <summary>Gets or sets the rendering role.</summary>
    public GameSpritePaletteRole Role { get; set; }

    /// <summary>Gets or sets the palette source and color selection rule.</summary>
    public GameSpritePaletteBinding Binding { get; set; }

    /// <summary>Gets or sets the palette identifiers selected by player color.</summary>
    public string[]? PaletteIds { get; set; }
}

/// <summary>
/// Describes one direction-to-animation mapping.
/// </summary>
internal sealed class DirectionTableDocument
{
    /// <summary>Gets or sets the direction-table index.</summary>
    public int Index
    {
        get; set;
    }

    /// <summary>Gets or sets animation indices ordered by direction.</summary>
    public int[]? AnimationIndicesByDirection
    {
        get; set;
    }
}

/// <summary>
/// Describes one normalized primary-to-secondary sprite relationship.
/// </summary>
internal sealed class SpriteLinkDocument
{
    /// <summary>Gets or sets the stable source object-definition identifier.</summary>
    public int DefinitionId
    {
        get; set;
    }

    /// <summary>Gets or sets the primary sprite identifier.</summary>
    public int PrimarySpriteId
    {
        get; set;
    }

    /// <summary>Gets or sets the permanently attached secondary sprite identifier.</summary>
    public int SecondarySpriteId
    {
        get; set;
    }
}

/// <summary>
/// Describes one palette stored by a CCS archive.
/// </summary>
internal sealed class PaletteDocument
{
    /// <summary>Gets or sets the unique palette identifier.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the logical palette-set identifier.</summary>
    public string PaletteSet { get; set; } = string.Empty;

    /// <summary>Gets or sets the associated faction.</summary>
    public GameSpriteFaction Faction
    {
        get; set;
    }

    /// <summary>Gets or sets the optional player-color identifier.</summary>
    public int? PlayerColor
    {
        get; set;
    }

    /// <summary>Gets or sets colors as <c>#AARRGGBB</c> strings.</summary>
    public string[]? Colors
    {
        get; set;
    }
}
