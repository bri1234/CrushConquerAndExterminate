/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Identifies a reachable camp passage and the axis along which its two flanking towers belong.</summary>
/// <param name="Id">The chokepoint identity, or a negative identity for an open-terrain access route.</param>
/// <param name="Center">The vehicle anchor that must remain reachable.</param>
/// <param name="Across">The normalized transverse direction from the left flank to the right flank.</param>
/// <param name="Outward">The normalized direction away from the camp.</param>
/// <param name="Passage">The passage tiles kept clear of tower footprints.</param>
public sealed record CampEntrance(int Id, Point Center, Vector2 Across, Vector2 Outward, IReadOnlyList<Point> Passage);
