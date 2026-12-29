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
using GameCoreLib.Map;
using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Maps eligible members of active movement groups to shared flow-field keys.
/// </summary>
internal sealed class FlowFieldGroupCatalog
{
    internal const int MinimumUnitCount = 8;
    private const int ApproachPaddingInTiles = 2;

    private readonly IReadOnlyDictionary<Guid, FlowFieldKey> _keysByUnitId;

    /// <summary>Gets every distinct field referenced by an eligible unit.</summary>
    internal IReadOnlySet<FlowFieldKey> ActiveKeys
    {
        get;
    }

    /// <summary>
    /// Creates one immutable group lookup.
    /// </summary>
    /// <param name="keysByUnitId">The eligible unit-to-field mapping.</param>
    private FlowFieldGroupCatalog(Dictionary<Guid, FlowFieldKey> keysByUnitId)
    {
        _keysByUnitId = keysByUnitId;
        ActiveKeys = keysByUnitId.Values.ToHashSet();
    }

    /// <summary>
    /// Creates all eligible profile groups from the current mobile entities.
    /// </summary>
    /// <param name="map">The current gameplay map.</param>
    /// <param name="units">The stable living-unit sequence for the current tick.</param>
    /// <returns>The unit-to-field lookup for groups meeting the size threshold.</returns>
    internal static FlowFieldGroupCatalog Create(
        GameMap map,
        IEnumerable<MobileEntity> units)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(units);
        var mappings = new Dictionary<Guid, FlowFieldKey>();
        var groups = units
            .Where(unit => unit.MovementGroupId != 0 && unit is not Vehicle { IsTanker: true })
            .Select(unit => new GroupMember(
                unit,
                UnitDefinitionCatalog.Get(unit.DefinitionId)))
            .GroupBy(member => new GroupIdentity(
                member.Unit.OwnerId,
                member.Unit.MovementGroupId,
                FlowFieldNavigationProfile.Create(member.Definition)))
            .OrderBy(group => group.Key.PlayerId)
            .ThenBy(group => group.Key.MovementGroupId)
            .ThenBy(group => group.Key.Profile.MovementType)
            .ThenBy(group => group.Key.Profile.MovementMask)
            .ThenBy(group => group.Key.Profile.SizeInTiles);

        foreach (IGrouping<GroupIdentity, GroupMember> group in groups)
        {
            GroupMember[] members = group.OrderBy(member => member.Unit.Id).ToArray();
            if (members.Length < MinimumUnitCount)
            {
                continue;
            }

            Rectangle approachBounds = CreateApproachBounds(map, members);
            var key = new FlowFieldKey(
                group.Key.PlayerId,
                group.Key.MovementGroupId,
                group.Key.Profile,
                approachBounds,
                map.NavigationRevision);
            foreach (GroupMember member in members)
            {
                mappings.Add(member.Unit.Id, key);
            }
        }

        return new FlowFieldGroupCatalog(mappings);
    }

    /// <summary>
    /// Tries to get the shared field key of one unit.
    /// </summary>
    /// <param name="unitId">The stable unit identifier.</param>
    /// <param name="key">Receives the shared field key.</param>
    /// <returns>Whether the unit belongs to an eligible group profile.</returns>
    internal bool TryGetKey(Guid unitId, out FlowFieldKey key) =>
        _keysByUnitId.TryGetValue(unitId, out key);

    /// <summary>
    /// Creates the clipped final approach bounds around all profile destinations.
    /// </summary>
    /// <param name="map">The map providing clipping bounds.</param>
    /// <param name="members">The stable members of one profile group.</param>
    /// <returns>The non-empty clipped approach rectangle.</returns>
    private static Rectangle CreateApproachBounds(GameMap map, IReadOnlyList<GroupMember> members)
    {
        Point first = UnitNavigationGrid.GetCell(members[0].Unit.Destination);
        int left = first.X;
        int top = first.Y;
        int right = first.X;
        int bottom = first.Y;
        for (int index = 1; index < members.Count; index++)
        {
            Point destination = UnitNavigationGrid.GetCell(members[index].Unit.Destination);
            left = Math.Min(left, destination.X);
            top = Math.Min(top, destination.Y);
            right = Math.Max(right, destination.X);
            bottom = Math.Max(bottom, destination.Y);
        }

        left = Math.Max(0, left - ApproachPaddingInTiles);
        top = Math.Max(0, top - ApproachPaddingInTiles);
        right = Math.Min(map.WidthInTiles - 1, right + ApproachPaddingInTiles);
        bottom = Math.Min(map.HeightInTiles - 1, bottom + ApproachPaddingInTiles);
        return new Rectangle(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>
    /// Identifies one player-local movement group and compatible traversal profile.
    /// </summary>
    /// <param name="PlayerId">The group owner.</param>
    /// <param name="MovementGroupId">The player-local movement group identifier.</param>
    /// <param name="Profile">The compatible traversal profile.</param>
    private readonly record struct GroupIdentity(
        int PlayerId,
        uint MovementGroupId,
        FlowFieldNavigationProfile Profile);

    /// <summary>
    /// Associates one unit with its resolved definition during grouping.
    /// </summary>
    /// <param name="Unit">The group unit.</param>
    /// <param name="Definition">The unit's navigation definition.</param>
    private readonly record struct GroupMember(MobileEntity Unit, UnitDefinition Definition);
}
