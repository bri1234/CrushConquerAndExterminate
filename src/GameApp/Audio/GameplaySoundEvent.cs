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

using GameCoreLib.Numerics;

namespace GameApp.Audio;

/// <summary>
/// Describes one local presentation-only gameplay sound event.
/// </summary>
/// <param name="Kind">The confirmed semantic event kind.</param>
/// <param name="WorldPosition">The related world position when one exists.</param>
/// <param name="SoundId">
/// The direct SOUN slot, for events whose sound comes from game data rather than from a
/// faction-dependent mapping. Minus one means the sound is resolved from the kind.
/// </param>
/// <param name="IsOilExtractor">Whether the building in this event is an oil extractor.</param>
internal readonly record struct GameplaySoundEvent(
    GameplaySoundEventKind Kind,
    FixedVector2? WorldPosition = null,
    int SoundId = -1,
    bool IsOilExtractor = false);
