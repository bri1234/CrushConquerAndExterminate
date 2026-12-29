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


namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>What a squad is doing.</summary>
internal enum SquadState
{
    /// <summary>The members drive to the staging point and wait there until they can depart together.</summary>
    Gathering,

    /// <summary>The squad drives along its route toward the target, waiting for stragglers at the waypoints.</summary>
    Advancing,

    /// <summary>The squad attacks the enemies around it.</summary>
    Fighting,

    /// <summary>The squad drives back to the staging point, because the enemy around it is too strong.</summary>
    Retreating,

    /// <summary>The squad drives back to the staging point, because nothing is left to destroy at the target.</summary>
    Returning,
}
