/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Defense;

/// <summary>Describes one traffic-safe defense-tower placement candidate.</summary>
/// <param name="LeftAnchor">The first tower anchor.</param>
/// <param name="RightAnchor">The second tower anchor, or null for a single-tower candidate.</param>
/// <param name="Score">The geometric score; lower values are preferred.</param>
public sealed record DefenseTowerSiteCandidate(Point LeftAnchor, Point? RightAnchor, float Score);
