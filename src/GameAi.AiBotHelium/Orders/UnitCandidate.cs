/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Keeps the entity and mounted weapon together while ranking production candidates.</summary>
/// <param name="DefinitionId">The regular unit or prototype chassis definition.</param>
/// <param name="Configuration">The modular chassis and weapon, or null for a regular unit.</param>
internal sealed record UnitCandidate(int DefinitionId, PrototypeConfiguration? Configuration = null);
