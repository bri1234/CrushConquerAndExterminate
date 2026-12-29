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

using GameCoreLib.Navigation;

namespace GameCoreLib.Entity;

/// <summary>
/// Represents an indestructible oil source placed in the game world.
/// </summary>
public sealed class OilPatch : GameEntity
{
    /// <summary>
    /// The width and height of an oil source footprint in map tiles.
    /// </summary>
    public const int FootprintSizeInTiles = 2;

    /// <summary>Horizontal oil reservation radius in tiles.</summary>
    internal const int ConstructionExclusionHorizontalRadius = 4;

    /// <summary>Vertical oil reservation radius in tiles.</summary>
    internal const int ConstructionExclusionVerticalRadius = 3;

    /// <summary>
    /// The maximum oil amount contained in one oil source.
    /// </summary>
    public const int MaximumOilContent = 100_000;

    /// <summary>
    /// The initial oil amount used for low-deposit multiplayer matches.
    /// </summary>
    public const int LowOilContent = 25_000;

    /// <summary>
    /// The initial oil amount used for normal-deposit multiplayer matches.
    /// </summary>
    public const int NormalOilContent = 50_000;

    /// <summary>
    /// The ticks between two pulses of a burning source.
    /// </summary>
    public const int BurnIntervalTicks = 5;

    /// <summary>
    /// The oil one pulse of a burning source consumes.
    /// </summary>
    public const int BurnOilPerPulse = 10;

    /// <summary>
    /// The damage one pulse of a burning source deals to every target class.
    /// </summary>
    public const int BurnDamagePerPulse = 5;

    /// <summary>
    /// The radius one pulse of a burning source scorches, in world pixels.
    /// </summary>
    public const int BurnRadiusInPixels = 15;

    /// <summary>
    /// Gets the oil-extractor structure currently hiding and occupying this source.
    /// </summary>
    public Guid? OccupyingExtractorId
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether an oil extractor currently occupies and hides this source.
    /// </summary>
    public bool IsOccupied => OccupyingExtractorId.HasValue;

    /// <summary>
    /// Gets the remaining deterministic oil amount.
    /// </summary>
    public int OilContent
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether extraction leaves the oil content unchanged.
    /// </summary>
    public bool IsOilUnlimited
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the source is alight and burning its own content away.
    /// </summary>
    public bool IsBurning
    {
        get; private set;
    }

    /// <summary>
    /// Gets the remaining ticks until the fire consumes oil and scorches its surroundings again.
    /// </summary>
    public int BurnCooldownTicks
    {
        get; private set;
    }

    /// <summary>
    /// Creates an oil source at the tile-grid anchor containing the specified position.
    /// </summary>
    /// <param name="position">The source position in world pixels.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    public OilPatch(FixedVector2 position, int ownerId, int spriteId)
        : base(SnapToTileGrid(position), ownerId, spriteId)
    {
        OilContent = MaximumOilContent;
    }

    /// <summary>Creates an oil source with an explicitly stable level-entity identifier.</summary>
    /// <param name="position">The source position in world pixels.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    /// <param name="id">The non-empty level-entity identifier.</param>
    public OilPatch(FixedVector2 position, int ownerId, int spriteId, Guid id)
        : base(SnapToTileGrid(position), ownerId, spriteId, id)
    {
        OilContent = MaximumOilContent;
    }

    /// <summary>
    /// Gets the tile-grid cell used as the common anchor for this source and its extractor.
    /// </summary>
    internal Point AnchorCell => UnitNavigationGrid.GetContainingCell(Position);

    /// <summary>
    /// Gets the complete tile-coordinate footprint centered on this oil source.
    /// </summary>
    /// <returns>The two-by-two oil-source footprint.</returns>
    internal Rectangle GetFootprintBounds() =>
        UnitNavigationGrid.GetFootprintBounds(
            AnchorCell,
            FootprintSizeInTiles);

    /// <summary>
    /// Aligns an imported source position to the tile boundary used by its even footprint.
    /// </summary>
    /// <param name="position">The unaligned source position.</param>
    /// <returns>The containing tile's world anchor.</returns>
    private static FixedVector2 SnapToTileGrid(FixedVector2 position) =>
        UnitNavigationGrid.GetWorldPosition(UnitNavigationGrid.GetContainingCell(position));

    /// <summary>
    /// Configures or restores the deterministic oil state.
    /// </summary>
    /// <param name="oilContent">The amount from zero through the maximum source capacity.</param>
    /// <param name="isOilUnlimited">Whether extraction leaves the amount unchanged.</param>
    internal void RestoreOilState(int oilContent, bool isOilUnlimited)
    {
        if ((uint)oilContent > MaximumOilContent ||
            isOilUnlimited && oilContent != MaximumOilContent)
        {
            throw new ArgumentOutOfRangeException(nameof(oilContent));
        }

        OilContent = oilContent;
        IsOilUnlimited = isOilUnlimited;
    }

    /// <summary>
    /// Removes up to the requested oil amount and returns the amount actually extracted.
    /// </summary>
    /// <param name="requestedAmount">The positive amount requested by an extractor.</param>
    /// <returns>The extracted amount, limited by the remaining source content.</returns>
    internal int ExtractOil(int requestedAmount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(requestedAmount);
        int extractedAmount = Math.Min(requestedAmount, OilContent);
        if (!IsOilUnlimited)
        {
            OilContent -= extractedAmount;
        }

        return extractedAmount;
    }

    /// <summary>
    /// Sets this source alight.
    /// </summary>
    internal void Ignite()
    {
        if (IsBurning || IsOccupied || OilContent == 0)
        {
            return;
        }

        IsBurning = true;
        BurnCooldownTicks = BurnIntervalTicks;
    }

    /// <summary>
    /// Puts the fire out, as building a new oil rig on the source does.
    /// </summary>
    internal void Extinguish()
    {
        IsBurning = false;
        BurnCooldownTicks = 0;
    }

    /// <summary>
    /// Counts the fire down by one tick and reports whether it consumes oil now.
    /// </summary>
    /// <returns>Whether the fire reached its next pulse.</returns>
    internal bool AdvanceBurnTick()
    {
        if (!IsBurning)
        {
            return false;
        }

        if (--BurnCooldownTicks > 0)
        {
            return false;
        }

        BurnCooldownTicks = BurnIntervalTicks;
        return true;
    }

    /// <summary>
    /// Restores the deterministic fire state.
    /// </summary>
    /// <param name="isBurning">Whether the source is alight.</param>
    /// <param name="burnCooldownTicks">The remaining ticks until the next pulse.</param>
    internal void RestoreBurnState(bool isBurning, int burnCooldownTicks)
    {
        if (isBurning
            ? burnCooldownTicks is < 1 or > BurnIntervalTicks
            : burnCooldownTicks != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(burnCooldownTicks));
        }

        IsBurning = isBurning;
        BurnCooldownTicks = burnCooldownTicks;
    }

    /// <summary>
    /// Marks this source as occupied by one oil extractor.
    /// </summary>
    /// <param name="extractorId">The non-empty extractor identifier.</param>
    internal void Occupy(Guid extractorId)
    {
        if (extractorId == Guid.Empty)
        {
            throw new ArgumentException("The extractor identifier must not be empty.", nameof(extractorId));
        }

        if (OccupyingExtractorId is not null)
        {
            throw new InvalidOperationException("The oil source is already occupied.");
        }

        OccupyingExtractorId = extractorId;
    }

    /// <summary>
    /// Releases this source from its occupying oil extractor.
    /// </summary>
    /// <param name="extractorId">The extractor identifier expected to occupy the source.</param>
    internal void Release(Guid extractorId)
    {
        if (OccupyingExtractorId != extractorId)
        {
            throw new InvalidOperationException("The oil source is occupied by a different extractor.");
        }

        OccupyingExtractorId = null;
    }

    /// <summary>
    /// Restores optional oil-extractor occupancy from persisted state.
    /// </summary>
    /// <param name="extractorId">The persisted extractor identifier, when occupied.</param>
    internal void RestoreOccupancy(Guid? extractorId)
    {
        if (extractorId == Guid.Empty)
        {
            throw new ArgumentException("The persisted extractor identifier must not be empty.");
        }

        OccupyingExtractorId = extractorId;
    }
}
