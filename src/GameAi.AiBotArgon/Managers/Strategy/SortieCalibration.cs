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

/// <summary>Corrects the sortie forecast against each enemy by the sorties of the match against it.</summary>
/// <remarks>
/// After every sortie the difference between its observed and its forecast logarithmic trade is added up per enemy.
/// The correction is that sum divided by the sorties plus <see cref="PriorSorties"/>, so that one sortie moves the
/// forecast by a fraction of its error and the correction approaches the mean error as sorties accumulate. A strong
/// opponent therefore makes the army wait for more, a weak one lets it attack sooner, whatever the fitted model
/// assumed. The correction is limited to <see cref="MaximumCorrection"/> either way.
/// </remarks>
internal sealed class SortieCalibration
{
    /// <summary>The sorties the fitted model counts as, before the match adds its own.</summary>
    internal const int PriorSorties = 3;

    /// <summary>The largest correction of the logarithmic trade, a factor of about 2.7.</summary>
    internal const double MaximumCorrection = 1.0;

    /// <summary>The sum of the errors and the number of sorties per enemy.</summary>
    private readonly Dictionary<int, (double Error, int Sorties)> _errors = [];

    /// <summary>Gets the correction of the logarithmic trade against an enemy.</summary>
    /// <param name="ownerId">The enemy player.</param>
    /// <returns>The value added to the forecast.</returns>
    internal double Correction(int ownerId)
    {
        (double error, int sorties) = _errors.GetValueOrDefault(ownerId);
        return Math.Clamp(error / (sorties + PriorSorties), -MaximumCorrection, MaximumCorrection);
    }

    /// <summary>Gets the number of sorties recorded against an enemy.</summary>
    /// <param name="ownerId">The enemy player.</param>
    /// <returns>The sorties.</returns>
    internal int Sorties(int ownerId) => _errors.GetValueOrDefault(ownerId).Sorties;

    /// <summary>Records the outcome of a sortie.</summary>
    /// <param name="ownerId">The enemy the sortie attacked.</param>
    /// <param name="forecast">The logarithmic trade the model forecast, without the correction.</param>
    /// <param name="killed">The value the sortie destroyed.</param>
    /// <param name="lost">The value the sortie lost.</param>
    internal void Record(int ownerId, double forecast, int killed, int lost)
    {
        (double error, int sorties) = _errors.GetValueOrDefault(ownerId);
        _errors[ownerId] = (error + SortieForecast.ObservedLogTrade(killed, lost) - forecast, sorties + 1);
    }
}
