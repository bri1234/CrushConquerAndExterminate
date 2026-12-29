/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

namespace GameCoreLib.Production;

/// <summary>Provides the technology bunker reward catalog.</summary>
internal static class BunkerUnitDefinitions
{
    /// <summary>Creates non-producible units using the entity and sprite tables.</summary>
    internal static UnitDefinition[] Create() =>
    [
        new(147, 266, 10000, ProductionProductKind.Aircraft, 800, UnitMovementType.Air, 7,
            new UnitFootprint(3, UnitFootprintKind.Tile), true, false, 1000,
            transportCapacity: 0, secondarySpriteId: null),
        new(148, 258, 10000, ProductionProductKind.Vehicle, 60, UnitMovementType.Ground, 1,
            new UnitFootprint(2, UnitFootprintKind.Tile), true, false, 10,
            transportCapacity: 0, secondarySpriteId: 259),
        new(149, 260, 10000, ProductionProductKind.Vehicle, 60, UnitMovementType.Ground, 1,
            new UnitFootprint(2, UnitFootprintKind.Tile), true, false, 10,
            transportCapacity: 0, secondarySpriteId: 261),
        new(150, 265, 10000, ProductionProductKind.Vehicle, 60, UnitMovementType.Ground, 1,
            new UnitFootprint(2, UnitFootprintKind.Tile), true, false, 10,
            transportCapacity: 0, secondarySpriteId: 264),
        new(154, 263, 10000, ProductionProductKind.Vehicle, 60, UnitMovementType.Ground, 1,
            new UnitFootprint(2, UnitFootprintKind.Tile), true, false, 10,
            transportCapacity: 0, secondarySpriteId: 262),
        new(155, 253, 10000, ProductionProductKind.Aircraft, 250, UnitMovementType.Air, 7,
            new UnitFootprint(3, UnitFootprintKind.Tile), false, false, 2000,
            transportCapacity: 10, secondarySpriteId: null),
    ];
}
