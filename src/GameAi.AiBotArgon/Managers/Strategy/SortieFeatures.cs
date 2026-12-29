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

using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>What the army knows about a sortie before it departs, beyond the strength ratio.</summary>
/// <param name="TowerValue">The catalog value of the armed enemy structures within the clear radius of the target.</param>
/// <param name="TowerRange">The farthest range of those structures in pixels, or zero without any.</param>
/// <param name="ArmyValue">The catalog value of the army's units.</param>
/// <param name="OutrangingShare">The share of the army's value in units whose range reaches the farthest tower.</param>
internal readonly record struct SortieFeatures(int TowerValue, int TowerRange, int ArmyValue, double OutrangingShare)
{
    /// <summary>Measures the features of a sortie against a target.</summary>
    /// <param name="model">The world model with the remembered structures.</param>
    /// <param name="army">The army's units.</param>
    /// <param name="target">The target tile.</param>
    /// <returns>The features.</returns>
    /// <remarks>
    /// Against Helium Extreme, 127 of 149 sorties against a defended target met towers there; they traded 0.81 of
    /// their value and cleared 6 targets, the others traded 3.06. In the median no member reached as far as the towers.
    /// </remarks>
    internal static SortieFeatures Measure(WorldModel model, IReadOnlyList<AiMobileObservation> army, Point target)
    {
        const int radiusSquared = Squad.ClearRadiusInTiles * Squad.ClearRadiusInTiles;
        int towerValue = 0;
        int towerRange = 0;
        foreach (RememberedStructure structure in model.EnemyStructures)
        {
            if (SquadTargeting.SquaredDistance(AiGeometry.GetTile(structure.Position), target) <= radiusSquared &&
                CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? combat) &&
                combat.IsArmed && combat.HasUsableRange &&
                CombatPower.DamageRate(combat, DamageClass.Vehicle, isAirborneTarget: false) > 0)
            {
                towerValue += Price(structure.DefinitionId, fallback: 1000);
                towerRange = Math.Max(towerRange, combat.MaximumRangeInPixels);
            }
        }

        int armyValue = 0;
        int outranging = 0;
        foreach (AiMobileObservation unit in army)
        {
            int price = Price(unit.DefinitionId, fallback: 0);
            armyValue += price;
            if (CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord,
                    out CombatDefinition? combat) && combat.MaximumRangeInPixels >= towerRange)
            {
                outranging += price;
            }
        }

        return new SortieFeatures(towerValue, towerRange, armyValue,
            armyValue == 0 ? 0 : (double)outranging / armyValue);
    }

    /// <summary>Gets the catalog price of a product, or a fallback for one that cannot be produced.</summary>
    private static int Price(int definitionId, int fallback) =>
        ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product) ? product.Cost : fallback;
}
