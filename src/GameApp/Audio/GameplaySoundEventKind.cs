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

namespace GameApp.Audio;

/// <summary>Identifies gameplay transitions that trigger sound events.</summary>
internal enum GameplaySoundEventKind
{
    ConstructionStarted,
    BuildingCompleted,
    BuildingDestroyed,
    BuildingRecycled,

    /// <summary>An own building lost hit points to hostile fire.</summary>
    BuildingAttacked,

    ResearchStarted,
    ResearchPaused,
    ResearchCompleted,

    /// <summary>A tanker started a loading cycle at an almost exhausted oil extractor.</summary>
    ResourceLow,

    /// <summary>An oil extractor ran out of oil.</summary>
    ResourceDepleted,

    /// <summary>A weapon fired a shot.</summary>
    WeaponFired,

    /// <summary>A shot landed.</summary>
    WeaponImpact,

    /// <summary>A destruction state or one of its timed sub-effects began.</summary>
    Destruction,

    /// <summary>An energy fence switched its arc on or off.</summary>
    FenceArcSwitched,
}
