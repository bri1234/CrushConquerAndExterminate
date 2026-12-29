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

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.AiBotHelium.Military;

/// <summary>The values of one own unit that squads read in a decision.</summary>
/// <param name="Id">The unit.</param>
/// <param name="DefinitionId">The unit definition.</param>
/// <param name="PrototypeConfigurationWord">The configuration of a modular vehicle, else 0.</param>
/// <param name="HitPoints">The current hit points.</param>
/// <param name="MaximumHitPoints">The maximum hit points.</param>
/// <param name="Position">The position in pixels.</param>
/// <param name="RoutePathId">The identifier of the route the unit drives, 0 without a route.</param>
internal readonly record struct SquadMember(
    Guid Id,
    int DefinitionId,
    int PrototypeConfigurationWord,
    int HitPoints,
    int MaximumHitPoints,
    FixedVector2 Position,
    uint RoutePathId = 0)
{
    /// <summary>Gets the movement mask: 1 ground vehicle, 3 hovercraft, 5 infantry, 7 aircraft.</summary>
    public int MovementMask => UnitDefinitionCatalog.Get(DefinitionId).MovementMask;

    /// <summary>Gets the class the unit receives damage as.</summary>
    public DamageClass TargetClass => DefinitionTraits.GetTargetClass(DefinitionId, DamageClass.Vehicle);

    /// <summary>Gets the effectiveness of the unit, of a modular vehicle by its mounted weapon.</summary>
    public Effectiveness Effectiveness => Effectiveness.ForUnit(DefinitionId, PrototypeConfigurationWord);

    /// <summary>Gets whether one of the unit's weapons can attack aircraft.</summary>
    public bool CanAttackAircraft =>
        CombatLoadoutResolver.TryResolve(DefinitionId, PrototypeConfigurationWord, out CombatDefinition? definition) &&
        CombatDefinitionCatalog.GetWeapons(definition).Any(weapon => weapon.Flags.HasFlag(WeaponFlags.CanTargetAir));

    /// <summary>Gets the larger of sight and weapon range in tiles.</summary>
    public int RadiusInTiles =>
        CombatLoadoutResolver.TryResolve(DefinitionId, PrototypeConfigurationWord, out CombatDefinition? definition)
            ? Math.Max(definition.SightRangeInTiles, (definition.MaximumRangeInPixels + MapTile.WidthInPixels - 1) / MapTile.WidthInPixels)
            : 0;

    /// <summary>Takes the values of an observed unit.</summary>
    /// <param name="unit">The observed own unit.</param>
    /// <returns>The member values.</returns>
    public static SquadMember From(AiMobileObservation unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        return new SquadMember(
            unit.Id,
            unit.DefinitionId,
            unit.PrototypeConfigurationWord,
            unit.HitPoints,
            unit.MaximumHitPoints,
            unit.Position,
            unit.RoutePathId);
    }

    /// <summary>Adds the unit's maximum hit points to a combat profile.</summary>
    /// <param name="profile">The profile.</param>
    public void AddTo(CombatProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        profile.Add(Effectiveness, TargetClass, MaximumHitPoints);
    }
}
