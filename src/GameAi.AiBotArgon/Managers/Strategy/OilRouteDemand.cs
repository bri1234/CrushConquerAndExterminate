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

/// <summary>Limits desired oil income to available stations and the configured skill.</summary>
internal static class OilRouteDemand
{
    /// <summary>Determines the route count and the reason recorded by the strategy.</summary>
    internal static (int Routes, string Reason) Evaluate(bool ready, bool attacked, bool hadFullArmyLate,
        int extraRoutes, bool needsReplacement, int? stationLimit, int skillLimit)
    {
        (int routes, string reason) = !ready
            ? (1, "the opening's first route is not complete")
            : attacked ? (3, "the army attacks")
            : hadFullArmyLate ? (3, "the army was full after 20 min")
            : (2, "the opening's first route is complete");
        if (ready)
        {
            routes += extraRoutes;
            if (needsReplacement)
            {
                routes++;
                reason = "secure a successor before the last reserves run dry";
            }
        }

        if (stationLimit is int stations)
        {
            routes = Math.Min(routes, stations);
        }

        return routes > skillLimit
            ? (skillLimit, "the skill level allows no more routes")
            : (routes, reason);
    }
}
