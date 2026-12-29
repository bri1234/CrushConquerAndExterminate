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
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Combat;

/// <summary>
/// Provides the muzzles every armed definition fires from.
/// </summary>
public static class MuzzleCatalog
{
    /// <summary>The number of directions a compiled muzzle row covers.</summary>
    internal const int DirectionCount = 16;

    /// <summary>Firing duration in combat steps for a channel without muzzle geometry.</summary>
    private const int DefaultFiringDurationSteps = 5;

    private static readonly IReadOnlyDictionary<(int DefinitionId, int ChannelIndex), CompiledRow>
        RowsByChannel = Load();
    private static readonly IReadOnlyDictionary<(int DefinitionId, int WeaponIndex), CompiledRow>
        PrototypeRowsByAssembly = LoadPrototypes();

    /// <summary>
    /// Gets the muzzles one shot leaves from.
    /// </summary>
    /// <param name="definitionId">The shooter's object-definition identifier.</param>
    /// <param name="channelIndex">The zero-based attack channel being fired.</param>
    /// <param name="aimAngle">The eight-bit clockwise angle the weapon points at.</param>
    /// <param name="groupIndex">The number of shots the channel has already fired.</param>
    /// <returns>
    /// The muzzles of the group in firing order, or an empty list when the definition has no
    /// recovered muzzle for that channel and direction.
    /// </returns>
    /// <remarks>
    /// This geometry-only view omits empty frames. Combat uses the complete frame schedule
    /// through <see cref="GetFiringEvents"/> instead of cycling groups once per trigger.
    /// </remarks>
    public static IReadOnlyList<MuzzleOffset> GetMuzzles(
        int definitionId,
        int channelIndex,
        byte aimAngle,
        int groupIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(groupIndex);
        if (!RowsByChannel.TryGetValue((definitionId, channelIndex), out CompiledRow? row))
        {
            return [];
        }

        MuzzleOffset[][] groups = row.GroupsByDirection[KkndDirectionAngle.ToSixteenDirection(aimAngle)]
            .Where(frame => frame.Length > 0).ToArray();
        return groups.Length == 0 ? [] : groups[groupIndex % groups.Length];
    }

    /// <summary>
    /// Gets how long one shot of a channel stays visible.
    /// </summary>
    /// <param name="definitionId">The shooter's object-definition identifier.</param>
    /// <param name="channelIndex">The zero-based attack channel being fired.</param>
    /// <param name="aimAngle">The initial aim, or null for the common geometry-view duration.</param>
    /// <returns>The positive number of simulation ticks the firing animation occupies.</returns>
    public static int GetFiringDurationTicks(int definitionId, int channelIndex, byte? aimAngle = null) =>
        RowsByChannel.TryGetValue((definitionId, channelIndex), out CompiledRow? row)
            ? GetDuration(row, aimAngle)
            : CombatTiming.ToSimulationTicks(DefaultFiringDurationSteps);

    /// <summary>
    /// Gets the muzzles one shot of a modular vehicle leaves from.
    /// </summary>
    /// <param name="definitionId">The chassis entity-definition identifier.</param>
    /// <param name="weaponIndex">The module-table index of the mounted upper assembly.</param>
    /// <param name="aimAngle">The eight-bit clockwise angle the assembly points at.</param>
    /// <param name="groupIndex">The number of shots the assembly has already fired.</param>
    /// <returns>
    /// The muzzles of the group in firing order, or an empty list when the assembly carries
    /// no weapon or does not fit the chassis.
    /// </returns>
    public static IReadOnlyList<MuzzleOffset> GetPrototypeMuzzles(
        int definitionId,
        int weaponIndex,
        byte aimAngle,
        int groupIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(groupIndex);
        if (!PrototypeRowsByAssembly.TryGetValue((definitionId, weaponIndex), out CompiledRow? row))
        {
            return [];
        }

        MuzzleOffset[][] groups = row.GroupsByDirection[KkndDirectionAngle.ToSixteenDirection(aimAngle)]
            .Where(frame => frame.Length > 0).ToArray();
        return groups.Length == 0 ? [] : groups[groupIndex % groups.Length];
    }

    /// <summary>
    /// Gets how long one shot of a modular vehicle stays visible.
    /// </summary>
    /// <param name="definitionId">The chassis entity-definition identifier.</param>
    /// <param name="weaponIndex">The module-table index of the mounted upper assembly.</param>
    /// <param name="aimAngle">The initial aim, or null for the common geometry-view duration.</param>
    /// <returns>The positive number of simulation ticks the firing animation occupies.</returns>
    public static int GetPrototypeFiringDurationTicks(int definitionId, int weaponIndex, byte? aimAngle = null) =>
        PrototypeRowsByAssembly.TryGetValue((definitionId, weaponIndex), out CompiledRow? row)
            ? GetDuration(row, aimAngle)
            : CombatTiming.ToSimulationTicks(DefaultFiringDurationSteps);

    /// <summary>
    /// Gets the firing animation of one attack channel.
    /// </summary>
    /// <param name="definitionId">The shooter's object-definition identifier.</param>
    /// <param name="channelIndex">The zero-based attack channel.</param>
    /// <returns>
    /// The animation, or <see langword="null"/> when the channel has no recovered firing animation.
    /// </returns>
    public static FiringAnimation? GetFiringAnimation(int definitionId, int channelIndex) =>
        RowsByChannel.TryGetValue((definitionId, channelIndex), out CompiledRow? row) ? row.Animation : null;

    /// <summary>
    /// Gets the firing animation of one modular vehicle's upper assembly.
    /// </summary>
    /// <param name="definitionId">The chassis entity-definition identifier.</param>
    /// <param name="weaponIndex">The module-table index of the mounted upper assembly.</param>
    /// <returns>
    /// The animation, or <see langword="null"/> when the assembly carries no weapon or does not fit
    /// the chassis.
    /// </returns>
    public static FiringAnimation? GetPrototypeFiringAnimation(int definitionId, int weaponIndex) =>
        PrototypeRowsByAssembly.TryGetValue((definitionId, weaponIndex), out CompiledRow? row) ? row.Animation : null;

    /// <summary>
    /// Loads and validates the compiled muzzle rows.
    /// </summary>
    /// <returns>The muzzles keyed by definition and attack channel.</returns>
    private static IReadOnlyDictionary<(int, int), CompiledRow> Load()
    {
        var rowsByChannel = new Dictionary<(int, int), CompiledRow>();
        foreach (MuzzleRow row in MuzzleData.Create())
        {
            if (row.GroupsByDirection.Length != DirectionCount || row.TimingValuesByDirection.Length != DirectionCount)
            {
                throw new InvalidDataException(
                    $"Muzzle row {row.DefinitionId}/{row.ChannelIndex} needs {DirectionCount} directions.");
            }

            if (row.FiringFrameCount <= 0 || row.FiringTimingValue == 0)
            {
                throw new InvalidDataException(
                    $"Muzzle row {row.DefinitionId}/{row.ChannelIndex} has no firing animation.");
            }

            MuzzleOffset[][][] groups = row.GroupsByDirection.Select(Convert).ToArray();
            var compiled = new CompiledRow(
                groups,
                CreateSchedules(row.GroupsByDirection, row.TimingValuesByDirection, row.FiringTimingValue, row.FiringStep),
                CombatTiming.CreateFrameSteps(row.FiringFrameCount, row.FiringTimingValue, row.FiringStep),
                CreateAnimation(row.FiringFrameCount, row.FiringTimingValue, row.FiringStep, groups));
            if (!rowsByChannel.TryAdd((row.DefinitionId, row.ChannelIndex), compiled))
            {
                throw new InvalidDataException(
                    $"Muzzle row {row.DefinitionId}/{row.ChannelIndex} is declared twice.");
            }
        }

        return rowsByChannel;
    }

    /// <summary>
    /// Combines every prototype assembly with the chassis it can be mounted on.
    /// </summary>
    /// <returns>The muzzles keyed by chassis definition and module-table index.</returns>
    /// <remarks>
    /// The generated table stores an assembly once; the offset it is drawn at differs per
    /// chassis. Adding the two here keeps the lookup a plain dictionary hit, exactly like the
    /// one for a regular definition, and keeps the arithmetic out of the firing path.
    /// </remarks>
    private static IReadOnlyDictionary<(int, int), CompiledRow> LoadPrototypes()
    {
        (int DefinitionId, MuzzleOffset Offset)[] mounts = PrototypeMuzzleData.CreateMountOffsets();
        var rowsByAssembly = new Dictionary<(int, int), CompiledRow>();
        foreach (PrototypeMuzzleRow row in PrototypeMuzzleData.Create())
        {
            if (row.GroupsByDirection.Length != DirectionCount || row.TimingValuesByDirection.Length != DirectionCount)
            {
                throw new InvalidDataException(
                    $"Prototype muzzle row {row.WeaponIndex} needs {DirectionCount} directions.");
            }

            if (row.FiringFrameCount <= 0 || row.FiringTimingValue == 0)
            {
                throw new InvalidDataException(
                    $"Prototype muzzle row {row.WeaponIndex} has no firing animation.");
            }

            MuzzleOffset[][][] groups = row.GroupsByDirection.Select(Convert).ToArray();
            int[][] schedules = CreateSchedules(row.GroupsByDirection, row.TimingValuesByDirection,
                row.FiringTimingValue, row.FiringStep);
            int[] common = CombatTiming.CreateFrameSteps(row.FiringFrameCount, row.FiringTimingValue, row.FiringStep);
            FiringAnimation animation = CreateAnimation(row.FiringFrameCount, row.FiringTimingValue, row.FiringStep, groups);
            foreach ((int definitionId, MuzzleOffset mount) in mounts)
            {
                if (PrototypeChassisResolver.GetFactionColumn(definitionId) !=
                    row.WeaponIndex % PrototypeModuleCatalog.FactionVariantCount)
                {
                    continue;
                }

                var compiled = new CompiledRow(Translate(groups, mount), schedules, common, animation);
                if (!rowsByAssembly.TryAdd((definitionId, row.WeaponIndex), compiled))
                {
                    throw new InvalidDataException(
                        $"Prototype muzzle row {row.WeaponIndex} is declared twice.");
                }
            }
        }

        return rowsByAssembly;
    }

    /// <summary>
    /// Moves every muzzle of one assembly by the offset its chassis draws it at.
    /// </summary>
    /// <param name="groups">The muzzle groups of all sixteen directions.</param>
    /// <param name="mount">The constant offset of the chassis.</param>
    /// <returns>The moved groups.</returns>
    private static MuzzleOffset[][][] Translate(MuzzleOffset[][][] groups, MuzzleOffset mount) =>
        groups
            .Select(direction => direction
                .Select(group => group
                    .Select(muzzle => new MuzzleOffset(
                        muzzle.XInPixels + mount.XInPixels,
                        muzzle.YInPixels + mount.YInPixels))
                    .ToArray())
                .ToArray())
            .ToArray();

    /// <summary>
    /// Converts the flat coordinate pairs of one direction into muzzle groups.
    /// </summary>
    /// <param name="groups">The groups of one direction, each a flat list of coordinate pairs.</param>
    /// <returns>The decoded groups.</returns>
    private static MuzzleOffset[][] Convert(int[][] groups) =>
        groups.Select(group =>
        {
            if (group.Length % 2 != 0)
            {
                throw new InvalidDataException(
                    "A muzzle group needs at least one complete coordinate pair.");
            }

            return Enumerable
                .Range(0, group.Length / 2)
                .Select(index => new MuzzleOffset(group[index * 2], group[(index * 2) + 1]))
                .ToArray();
        }).ToArray();

    /// <summary>Describes the firing animation of one row as the computer player rates it.</summary>
    /// <param name="frameCount">The number of animation frames.</param>
    /// <param name="timingValue">The decoded MOBD timing value of the animation.</param>
    /// <param name="mountStep">The weapon mount's firing-rate override, or zero.</param>
    /// <param name="groups">The decoded muzzle groups of all sixteen directions.</param>
    /// <returns>The animation, with the shots of the northward direction.</returns>
    /// <remarks>Every compiled row launches the same number of shots in each direction.</remarks>
    private static FiringAnimation CreateAnimation(
        int frameCount,
        uint timingValue,
        uint mountStep,
        MuzzleOffset[][][] groups) =>
        new(frameCount, CombatTiming.GetFrameStep(timingValue, mountStep), groups[0].Sum(group => group.Length));

    /// <summary>One decoded muzzle row, its combat clock frame arrivals and its firing animation.</summary>
    private sealed record CompiledRow(
        MuzzleOffset[][][] GroupsByDirection,
        int[][] FrameStepsByDirection,
        int[] CommonFrameSteps,
        FiringAnimation Animation);

    /// <summary>Precomputes native and mount-overridden frame schedules for every direction.</summary>
    private static int[][] CreateSchedules(int[][][] groups, uint[] timing, uint common, uint mountStep) =>
        groups.Select((frames, direction) => CombatTiming.CreateFrameSteps(
            Math.Max(1, frames.Length), timing[direction] == 0 ? common : timing[direction], mountStep)).ToArray();

    /// <summary>Gets the combat clock frame schedule selected when firing started.</summary>
    private static int[] GetSchedule(CompiledRow row, byte? angle) => angle is byte aim
        ? row.FrameStepsByDirection[KkndDirectionAngle.ToSixteenDirection(aim)] : row.CommonFrameSteps;

    /// <summary>Gets the projected simulation duration for presentation and AI.</summary>
    private static int GetDuration(CompiledRow row, byte? aimAngle) =>
        CombatTiming.ToSimulationTicks(GetSchedule(row, aimAngle)[^1]);

    /// <summary>Finds a normal weapon or a mounted prototype's compiled muzzle row.</summary>
    private static CompiledRow? FindRow(int definitionId, int channelIndex, int? weaponIndex) =>
        (weaponIndex is int weapon
            ? PrototypeRowsByAssembly.GetValueOrDefault((definitionId, weapon))
            : RowsByChannel.GetValueOrDefault((definitionId, channelIndex)));

    /// <summary>Gets the exact combat clock duration used by combat.</summary>
    internal static int GetFiringDurationSteps(int definitionId, int channelIndex, int? weaponIndex, byte angle) =>
        FindRow(definitionId, channelIndex, weaponIndex) is CompiledRow row
            ? GetSchedule(row, angle)[^1] : DefaultFiringDurationSteps;

    /// <summary>Gets the firing frame from authoritative simulation state, without a visual clock.</summary>
    public static int GetFiringFrameIndex(DamageableEntity attacker)
    {
        int id = attacker switch
        {
            MobileEntity unit => unit.DefinitionId,
            Tower tower => tower.DefinitionId,
            _ => -1
        };
        int? weapon = CombatLoadoutResolver.TryGetUpperAssembly(attacker, out var assembly) ? assembly.WeaponIndex : null;
        if (!attacker.IsFiring || FindRow(id, 0, weapon) is not CompiledRow row)
        {
            return 0;
        }
        int[] schedule = GetSchedule(row, attacker.FiringStartAngle);
        int elapsed = schedule[^1] - attacker.FiringSteps;
        int frame = 0;
        while (frame + 1 < schedule.Length - 1 && schedule[frame + 1] <= elapsed)
        {
            frame++;
        }
        return frame;
    }

    /// <summary>Gets muzzle events arriving on one 30-Hz combat step.</summary>
    internal static IReadOnlyList<IReadOnlyList<MuzzleOffset>> GetFiringEvents(
        int definitionId, int channelIndex, int? prototypeWeaponIndex, byte aimAngle, int elapsedSteps,
        byte? timingAngle = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elapsedSteps);
        if (FindRow(definitionId, channelIndex, prototypeWeaponIndex) is not CompiledRow row)
        {
            return elapsedSteps == 0 ? [[default(MuzzleOffset)]] : [];
        }
        MuzzleOffset[][] frames = row.GroupsByDirection[KkndDirectionAngle.ToSixteenDirection(aimAngle)];
        int[] schedule = GetSchedule(row, timingAngle ?? aimAngle);
        var events = new List<IReadOnlyList<MuzzleOffset>>();
        for (int frame = 0; frame < frames.Length && frame < schedule.Length - 1; frame++)
        {
            if (schedule[frame] == elapsedSteps && frames[frame].Length > 0)
            {
                events.Add(frames[frame]);
            }
        }
        return events;
    }
}
