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

namespace GameApp.Saves;

/// <summary>
/// Contains one complete save game: its description and its canonical simulation state.
/// </summary>
/// <remarks>
/// The state travels as the bytes produced by <c>GameStateSnapshotCodec</c>, the same encoding
/// the host already builds once a second for its state hash. A save therefore stores no terrain
/// and no map: only the map name is kept, and the terrain comes from the map the player owns
/// when the save is loaded. The map archive stays on the local machine.
/// </remarks>
/// <param name="Header">The description of the save.</param>
/// <param name="Snapshot">The canonical simulation state.</param>
internal sealed record GameSaveDocument(GameSaveHeader Header, ReadOnlyMemory<byte> Snapshot)
{
    /// <summary>Gets host-only computer-player memory captured at the snapshot tick.</summary>
    public IReadOnlyDictionary<int, string> AiStates { get; init; } = new Dictionary<int, string>();
}
