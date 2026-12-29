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
using GameCoreLib.Production;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that the identifiers the simulation derives at run time never collide.
/// </summary>
public sealed class DeterministicEntityIdTests
{
    /// <summary>The production order the first collision was found in: player 1, command 29.</summary>
    private static readonly Guid LongRunningOrderId = new("00000001-001d-0000-0100-00000000005a");

    /// <summary>
    /// Keeps the children of a produced unit apart from the other units of the same order.
    /// </summary>
    /// <remarks>
    /// A factory merges a new order for the same product into the queued one, so a player who
    /// keeps a product queued completes hundreds of copies under one order identifier. The
    /// death effect of copy 193 once took the identifier of the living copy 127.
    /// </remarks>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ChildrenOfProducedUnitsNeverTakeTheIdentifierOfASibling(int playerId)
    {
        var units = new HashSet<Guid>();
        for (int count = 0; count < 1024; count++)
        {
            Assert.True(units.Add(ProductionSystem.CreateProducedEntityId(LongRunningOrderId, playerId, count)));
        }

        byte[] salts =
        [
            DeterministicEntityId.EffectSalt,
            DeterministicEntityId.ProjectileSalt,
            DeterministicEntityId.BeamSalt,
            DeterministicEntityId.FlameJetSalt,
            DeterministicEntityId.WaveSalt,
            DeterministicEntityId.GroundDecalSalt,
        ];
        foreach (Guid unitId in units)
        {
            foreach (byte salt in salts)
            {
                for (uint sequence = 0; sequence < 4; sequence++)
                {
                    Guid child = DeterministicEntityId.Derive(unitId, sequence, salt);
                    Assert.DoesNotContain(child, units);

                    Guid impact = DeterministicEntityId.Derive(child, 0, DeterministicEntityId.EffectSalt);
                    Assert.DoesNotContain(impact, units);
                }
            }
        }
    }
}
