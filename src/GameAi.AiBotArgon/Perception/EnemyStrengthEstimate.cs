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

using GameCoreLib.Ai.Support;
using GameCoreLib.Map.Analysis;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Perception;

/// <summary>Estimates the enemy's fighting strength from the remembered enemy units and structures.</summary>
/// <remarks>
/// Every remembered armed unit counts with the hit points it had when it was last seen, also when its
/// position is stale; ground units and aircraft are kept apart because only some defenders can hit
/// aircraft. Armed structures do not move, so they are summed per terrain region, where an attack would
/// meet them. Without a region map, every structure counts in region zero.
/// </remarks>
public sealed class EnemyStrengthEstimate
{
    private readonly Dictionary<int, CombatStrength> _structuresByRegion;

    /// <summary>Creates an estimate from summed strengths.</summary>
    private EnemyStrengthEstimate(CombatStrength groundUnits, CombatStrength aircraft,
        Dictionary<int, CombatStrength> structuresByRegion)
    {
        GroundUnits = groundUnits;
        Aircraft = aircraft;
        _structuresByRegion = structuresByRegion;
    }

    /// <summary>Gets the strength of the remembered armed enemy units that move on the ground.</summary>
    public CombatStrength GroundUnits
    {
        get;
    }

    /// <summary>Gets the strength of the remembered armed enemy aircraft.</summary>
    public CombatStrength Aircraft
    {
        get;
    }

    /// <summary>Gets the strength of every remembered armed enemy structure.</summary>
    public CombatStrength Structures => _structuresByRegion.Values.Aggregate(default(CombatStrength), (sum, item) => sum + item);

    /// <summary>Gets the strength of the remembered armed enemy structures in one terrain region.</summary>
    /// <param name="regionId">The region identifier, zero for tiles outside every region.</param>
    /// <returns>The strength, or zero strength when the region holds no armed structure.</returns>
    public CombatStrength GetStructures(int regionId) => _structuresByRegion.GetValueOrDefault(regionId);

    /// <summary>Sums the strength of the remembered enemies.</summary>
    /// <param name="units">The remembered enemy units.</param>
    /// <param name="structures">The remembered enemy structures.</param>
    /// <param name="regions">The terrain regions of the map, or null when they are unknown.</param>
    /// <returns>The estimate.</returns>
    internal static EnemyStrengthEstimate Create(IEnumerable<RememberedUnit> units,
        IEnumerable<RememberedStructure> structures, RegionMap? regions)
    {
        CombatStrength groundUnits = default;
        CombatStrength aircraft = default;
        foreach (RememberedUnit unit in units)
        {
            var strength = new CombatStrength(CombatPower.Of(unit, againstAir: false), CombatPower.Of(unit, againstAir: true));
            if (unit.Kind == ProductionProductKind.Aircraft)
            {
                aircraft += strength;
            }
            else
            {
                groundUnits += strength;
            }
        }

        var structuresByRegion = new Dictionary<int, CombatStrength>();
        foreach (RememberedStructure structure in structures)
        {
            var strength = new CombatStrength(CombatPower.Of(structure, againstAir: false),
                CombatPower.Of(structure, againstAir: true));
            if (strength == default)
            {
                continue;
            }

            Point tile = AiGeometry.GetTile(structure.Position);
            int regionId = regions is not null && (uint)tile.X < (uint)regions.WidthInTiles &&
                (uint)tile.Y < (uint)regions.HeightInTiles
                    ? regions.GetRegionId(tile.X, tile.Y)
                    : 0;
            structuresByRegion[regionId] = structuresByRegion.GetValueOrDefault(regionId) + strength;
        }

        return new EnemyStrengthEstimate(groundUnits, aircraft, structuresByRegion);
    }
}
