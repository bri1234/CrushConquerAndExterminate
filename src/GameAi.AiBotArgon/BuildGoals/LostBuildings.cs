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

using GameAi.AiBotArgon.Managers;
using GameAi.AiBotArgon.Perception;
using GameCoreLib;

namespace GameAi.AiBotArgon.BuildGoals;

/// <summary>Remembers the own structures lost recently, so that a plan does not build into the fire.</summary>
/// <remarks>
/// After a loss, a plan waits <see cref="RebuildDelayTicks"/> for every loss of the same definition in the last
/// <see cref="MemoryTicks"/> before it requests the building again. Without the wait, a tower at a besieged entrance
/// came back as a construction site every few seconds and was destroyed again, more than 800 times in one match.
/// </remarks>
internal sealed class LostBuildings
{
    /// <summary>The wait after a loss, per loss of the same definition in the memory: one minute.</summary>
    internal const int RebuildDelayTicks = 60 * GameRules.TicksPerSecond;

    /// <summary>How long a loss is remembered: ten minutes.</summary>
    internal const int MemoryTicks = 10 * 60 * GameRules.TicksPerSecond;

    /// <summary>The losses in the memory, with their tick and definition.</summary>
    private readonly List<(int Tick, int DefinitionId)> _losses = [];

    /// <summary>The tick of the decision whose losses were recorded last.</summary>
    private int _recordedTick = -1;

    /// <summary>Records the own structures lost since the previous decision and forgets the old losses.</summary>
    /// <param name="context">The current decision.</param>
    /// <remarks>Calling it again in the same decision records nothing twice.</remarks>
    internal void Update(DecisionContext context)
    {
        if (_recordedTick == context.CurrentTick)
        {
            return;
        }

        _recordedTick = context.CurrentTick;
        foreach (WorldEvent lost in context.Events.Where(change => change.Kind == WorldEventKind.OwnStructureLost))
        {
            _losses.Add((lost.Tick, lost.DefinitionId));
        }

        _losses.RemoveAll(loss => loss.Tick < context.CurrentTick - MemoryTicks);
    }

    /// <summary>Counts the remembered losses of a definition.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <returns>The losses of the last <see cref="MemoryTicks"/>.</returns>
    internal int Count(int definitionId) => _losses.Count(loss => loss.DefinitionId == definitionId);

    /// <summary>Checks whether a definition waits after its losses.</summary>
    /// <param name="definitionId">The building definition.</param>
    /// <param name="tick">The current tick.</param>
    /// <returns>Whether the last loss lies less than the wait for all remembered losses back.</returns>
    internal bool IsWaiting(int definitionId, int tick)
    {
        int count = Count(definitionId);
        return count > 0 &&
            tick - _losses.Where(loss => loss.DefinitionId == definitionId).Max(loss => loss.Tick) <
            count * RebuildDelayTicks;
    }
}
