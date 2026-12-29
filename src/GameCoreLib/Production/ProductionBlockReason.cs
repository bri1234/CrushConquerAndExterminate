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

namespace GameCoreLib.Production;

/// <summary>
/// Explains why a product is hidden or cannot currently be ordered.
/// </summary>
public enum ProductionBlockReason
{
    /// <summary>The product is visible and may be ordered.</summary>
    None,

    /// <summary>The product belongs to another faction.</summary>
    WrongFaction,

    /// <summary>The match technology cap excludes the product.</summary>
    MatchTechnologyLimit,

    /// <summary>No completed matching production building exists.</summary>
    ProducerMissing,

    /// <summary>The selected producer is not owned or operational.</summary>
    ProducerUnavailable,

    /// <summary>The producer has not reached the required upgrade level.</summary>
    UpgradeRequired,

    /// <summary>The owning player has reached this building definition's count limit.</summary>
    BuildingCountLimitReached,
}
