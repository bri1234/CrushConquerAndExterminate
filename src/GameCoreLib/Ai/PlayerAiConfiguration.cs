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

namespace GameCoreLib.Ai;

/// <summary>Describes one named configuration offered by a computer-player factory.</summary>
public sealed record PlayerAiConfiguration
{
    /// <summary>Gets the stable factory-owned identifier.</summary>
    public string Id
    {
        get;
    }

    /// <summary>Gets the human-readable name shown in a user interface.</summary>
    public string DisplayName
    {
        get;
    }

    /// <summary>Creates and validates a named computer-player configuration.</summary>
    /// <param name="id">The stable factory-owned identifier.</param>
    /// <param name="displayName">The human-readable name shown in a user interface.</param>
    public PlayerAiConfiguration(string id, string displayName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(displayName);
        Id = id;
        DisplayName = displayName;
    }
}
