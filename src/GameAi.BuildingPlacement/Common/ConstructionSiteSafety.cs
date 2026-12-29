/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameCoreLib.Ai;
using Microsoft.Xna.Framework;

namespace GameAi.BuildingPlacement.Common;

/// <summary>Rejects construction and clearance footprints covered by known enemy weapons.</summary>
public static class ConstructionSiteSafety
{
    /// <summary>Checks every tile of an in-map footprint using only currently known threats.</summary>
    public static bool IsSafe(AiSpatialQueries spatial, Rectangle bounds)
    {
        for (int y = bounds.Top; y < bounds.Bottom; y++)
        {
            for (int x = bounds.Left; x < bounds.Right; x++)
            {
                if (spatial.GetKnownThreat(new Point(x, y)) > 0)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
