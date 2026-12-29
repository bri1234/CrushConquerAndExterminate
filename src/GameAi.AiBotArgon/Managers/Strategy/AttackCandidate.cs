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

using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>A place the army may attack: a group of remembered enemy structures, or an occupied enemy start.</summary>
/// <param name="Tile">The tile the squad attacks; it clears every enemy structure within the clear radius of it.</param>
/// <param name="OwnerId">The enemy the place belongs to, whose army the attack decision weighs.</param>
/// <param name="Value">The price of the remembered enemy structures within the clear radius, or of the remembered
/// enemy units there when the place is an enemy start without a known structure.</param>
/// <param name="Defense">The estimated enemy strength at the tile on the scale of the own army's strength: the armed
/// structures within the clear radius and the armed units known within
/// <see cref="AttackDecision.DefenseRadiusInTiles"/>.</param>
/// <param name="Distance">The distance from the own headquarters in tiles.</param>
internal sealed record AttackCandidate(Point Tile, int OwnerId, int Value, int Defense, int Distance);
