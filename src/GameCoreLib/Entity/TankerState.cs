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

namespace GameCoreLib.Entity;

/// <summary>
/// Identifies the current movement or oil-delivery phase of a tanker vehicle.
/// </summary>
public enum TankerState
{
    /// <summary>The tanker is waiting for its next compatible structure.</summary>
    Idle,

    /// <summary>The tanker is travelling normally to an oil extractor.</summary>
    TravellingToOilExtractor,

    /// <summary>The tanker waits on a waiting slot until its oil extractor becomes free.</summary>
    WaitingForOilExtractor,

    /// <summary>The tanker is moving backwards into an oil extractor.</summary>
    BackingIntoOilExtractor,

    /// <summary>The tanker is stopped and receiving oil from an extractor.</summary>
    Loading,

    /// <summary>The filled tanker is driving forward out of an oil extractor.</summary>
    LeavingOilExtractor,

    /// <summary>The tanker is travelling normally to a power station.</summary>
    TravellingToPowerStation,

    /// <summary>The tanker waits on a waiting slot until its power station becomes free.</summary>
    WaitingForPowerStation,

    /// <summary>The tanker is moving backwards into a power station.</summary>
    BackingIntoPowerStation,

    /// <summary>The tanker is stopped and converting its oil into resources.</summary>
    Unloading,

    /// <summary>The empty tanker is driving forward out of a power station.</summary>
    LeavingPowerStation,

    /// <summary>The tanker is moving to a free map position selected by the player.</summary>
    MovingToManualPosition,

    /// <summary>The tanker remains stopped at a position selected by the player.</summary>
    Parked,
}
