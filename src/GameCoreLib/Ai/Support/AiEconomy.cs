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

using GameCoreLib.Economy;
using GameCoreLib.Entity;

namespace GameCoreLib.Ai.Support;

/// <summary>
/// Answers the oil-economy rules a computer player needs without exposing economy internals.
/// </summary>
/// <remarks>
/// "My operational structure that accepts oil deliveries" is the same answer the simulation's
/// pairing rule gives in every ordinary match, because a player owns only its own faction's
/// buildings. That makes the assumption safe but unverifiable, which is precisely why the rule is
/// worth asking rather than assuming.
/// </remarks>
public static class AiEconomy
{
    /// <summary>The oil one tanker carries when its tank is full.</summary>
    public const int MaximumTankerLoad = Vehicle.MaximumTankerContent;

    /// <summary>The oil a tanker loads per second after its initial docking delay.</summary>
    public const int OilLoadingPerSecond = TankerTiming.StepsPerSecond;

    /// <summary>
    /// Determines whether a unit definition transports oil.
    /// </summary>
    /// <remarks>
    /// <see cref="AiMobileObservation.IsOilTanker"/> answers this for a tanker that already
    /// exists, which is too late for the decision that matters: a computer player has to
    /// recognise the tanker among its <em>producible</em> products before it owns one, and it may
    /// not do so by naming a definition. Deriving it from
    /// <see cref="IsTankerTarget"/> over every structure definition would answer the question
    /// only for a faction whose catalog also holds the matching structure.
    /// </remarks>
    /// <param name="unitDefinitionId">The prospective tanker's unit-definition identifier.</param>
    /// <returns>Whether the definition is one of the faction tankers.</returns>
    public static bool IsTanker(int unitDefinitionId) =>
        TankerTargetPolicy.IsTankerDefinition(unitDefinitionId);

    /// <summary>
    /// Determines whether a tanker may service a structure at all.
    /// </summary>
    /// <remarks>
    /// The pairing covers both legs of a route: the oil extractor a tanker loads at and the power
    /// station it delivers to. Ownership and operational state are the caller's business, because
    /// an observation already carries both.
    /// </remarks>
    /// <param name="tankerDefinitionId">The tanker's unit-definition identifier.</param>
    /// <param name="buildingDefinitionId">The structure's building-definition identifier.</param>
    /// <returns>Whether the two definitions form a serviceable pair.</returns>
    public static bool IsTankerTarget(int tankerDefinitionId, int buildingDefinitionId) =>
        TankerTargetPolicy.IsCompatible(tankerDefinitionId, buildingDefinitionId);
}
