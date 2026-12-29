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

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Forecasts the trade of a sortie, the value it destroys per value it loses, before it departs (A4).</summary>
/// <remarks>
/// <para>
/// The forecast is a linear model of the logarithmic trade, fitted on the recorded sorties of the benchmark matrix
/// (<c>training-runs/argon-structure-20261126/fit_forecast.py</c>). Its inputs are the strength ratio of
/// <see cref="AttackDecision"/>, the value of the towers at the target per army value, the share of the army that
/// reaches as far as those towers, the enemy's known army per army strength and the army's size.
/// </para>
/// <para>
/// Fitted on the 437 sorties of the baseline matrices <c>full-fair-c3e</c> and <c>a1-full</c> against Helium Extreme: R² 0.41,
/// five-fold cross-validated 0.39, the strength ratio alone 0.26. Sorties just above any threshold of the ratio
/// failed, because it knows neither the towers' reach nor the army's size. The reach weighs most beside the ratio;
/// the tower value itself adds little once the ratio and the reach are known, and a larger army trades worse at the
/// same ratio, because the large sorties met the fortified main camps.
/// </para>
/// </remarks>
internal static class SortieForecast
{
    /// <summary>The value added to both sides of an observed trade, so that a sortie without losses stays finite.</summary>
    internal const int TradeSmoothing = 500;

    /// <summary>The strength ratio used for an undefended target.</summary>
    internal const double UndefendedRatio = 20;

    /// <summary>The largest tower value per army value that counts.</summary>
    private const double MaximumTowerShare = 5;

    /// <summary>The coefficients: constant, log ratio, towers per army, outranging share, log enemy army, log units.</summary>
    private static readonly double[] Coefficients = [1.116, 0.407, 0.027, 0.306, -0.173, -0.520];

    /// <summary>Forecasts the logarithmic trade of a sortie.</summary>
    /// <param name="armyPower">The army's strength.</param>
    /// <param name="defense">The defense of the target on the scale of the army's strength.</param>
    /// <param name="enemyArmy">The known army of the target's owner on the same scale.</param>
    /// <param name="armyUnits">The army's units.</param>
    /// <param name="features">The towers at the target and the army's reach.</param>
    /// <returns>The forecast natural logarithm of the trade; zero means as much destroyed as lost.</returns>
    internal static double LogTrade(int armyPower, int defense, int enemyArmy, int armyUnits, SortieFeatures features)
    {
        double[] inputs = Inputs(armyPower, defense, enemyArmy, armyUnits, features);
        double forecast = 0;
        for (int index = 0; index < inputs.Length; index++)
        {
            forecast += Coefficients[index] * inputs[index];
        }

        return forecast;
    }

    /// <summary>Gets the model's inputs, in the order of the coefficients.</summary>
    /// <param name="armyPower">The army's strength.</param>
    /// <param name="defense">The defense of the target.</param>
    /// <param name="enemyArmy">The known army of the target's owner.</param>
    /// <param name="armyUnits">The army's units.</param>
    /// <param name="features">The towers at the target and the army's reach.</param>
    /// <returns>The inputs, the constant first.</returns>
    internal static double[] Inputs(int armyPower, int defense, int enemyArmy, int armyUnits, SortieFeatures features)
    {
        double ratio = defense > 0 ? Math.Min(UndefendedRatio, (double)armyPower / defense) : UndefendedRatio;
        double towerShare = Math.Min(MaximumTowerShare, (double)features.TowerValue / Math.Max(1, features.ArmyValue));
        double outranging = features.TowerValue > 0 ? features.OutrangingShare : 1;
        return
        [
            1,
            Math.Log(Math.Max(0.05, ratio)),
            towerShare,
            outranging,
            Math.Log((enemyArmy + 100.0) / (armyPower + 100.0)),
            Math.Log(Math.Max(1, armyUnits)),
        ];
    }

    /// <summary>Gets the logarithmic trade a sortie achieved.</summary>
    /// <param name="killed">The value it destroyed.</param>
    /// <param name="lost">The value it lost.</param>
    /// <returns>The natural logarithm of the smoothed trade.</returns>
    internal static double ObservedLogTrade(int killed, int lost) =>
        Math.Log((killed + (double)TradeSmoothing) / (lost + TradeSmoothing));
}
