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

using GameCoreLib.Audio;

namespace GameApp.Audio;

/// <summary>
/// Names the unit that answers one interface action and the pool it draws from.
/// </summary>
/// <param name="Kind">The occasion the unit answers.</param>
/// <param name="DefinitionId">The definition of the unit that speaks for the selection.</param>
/// <param name="VeteranRank">The highest veteran rank in the selection.</param>
internal readonly record struct UnitVoiceRequest(
    UnitVoiceKind Kind,
    int DefinitionId,
    int VeteranRank);
