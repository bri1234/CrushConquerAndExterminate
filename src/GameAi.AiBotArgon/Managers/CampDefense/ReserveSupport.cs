/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>Sends part of the reserve to an approach whose threat needs more defenders than its posts hold.</summary>
/// <remarks>
/// The supporters first gather at the reserve post nearest to the approach. They advance together
/// once all of them have arrived or the gathering takes too long, so they do not reach the fight
/// one by one. The reserve keeps a home guard for intruders.
/// </remarks>
internal sealed class ReserveSupport
{
    private const int GatherRadiusInTiles = 4;
    private const int MaximumGatherTicks = 20 * GameRules.TicksPerSecond;

    private readonly HashSet<Guid> _supporters = [];
    private int _startTick;

    /// <summary>Gets the supported approach, or null while the whole reserve stays at home.</summary>
    internal int? AreaId { get; private set; }

    /// <summary>Gets whether the supporters have gathered and move to the approach.</summary>
    internal bool IsAdvancing { get; private set; }

    /// <summary>Gets the reserve post where the supporters gather.</summary>
    internal Point GatheringPoint { get; private set; }

    /// <summary>Gets the post at the approach that the supporters advance to.</summary>
    internal Point Staging { get; private set; }

    /// <summary>Gets the reserve defenders that currently support the approach.</summary>
    internal IReadOnlySet<Guid> SupporterIds => _supporters;

    /// <summary>Gets where a supporter waits while it does not fight.</summary>
    internal Point Destination => IsAdvancing ? Staging : GatheringPoint;

    /// <summary>Starts supporting an approach.</summary>
    /// <param name="areaId">The approach that needs more defenders than its posts hold.</param>
    /// <param name="gatheringPoint">The reserve post nearest to the approach.</param>
    /// <param name="staging">The approach post where the supporters assemble.</param>
    /// <param name="tick">The current tick.</param>
    internal void Start(int areaId, Point gatheringPoint, Point staging, int tick)
    {
        AreaId = areaId;
        GatheringPoint = gatheringPoint;
        Staging = staging;
        IsAdvancing = false;
        _startTick = tick;
        _supporters.Clear();
    }

    /// <summary>Ends the support, so that the supporters return to their reserve posts.</summary>
    internal void End()
    {
        AreaId = null;
        IsAdvancing = false;
        _supporters.Clear();
    }

    /// <summary>Chooses the supporters and lets them advance once they have gathered.</summary>
    /// <param name="candidates">Fit reserve defenders that can fight the approach's threat.</param>
    /// <param name="homeGuard">How many of the candidates stay at home.</param>
    /// <param name="tick">The current tick.</param>
    /// <remarks>The candidates nearest to the gathering point support, so the choice stays stable while they move.</remarks>
    internal void Update(IReadOnlyList<AiMobileObservation> candidates, int homeGuard, int tick)
    {
        _supporters.Clear();
        foreach (AiMobileObservation unit in candidates
            .OrderBy(unit => Distance(AiGeometry.GetCell(unit.Position), GatheringPoint))
            .ThenBy(unit => unit.Id)
            .Take(candidates.Count - homeGuard))
        {
            _supporters.Add(unit.Id);
        }

        bool hasGathered = _supporters.Count > 0 && candidates
            .Where(unit => _supporters.Contains(unit.Id))
            .All(unit => Distance(AiGeometry.GetCell(unit.Position), GatheringPoint) <= GatherRadiusInTiles);
        if (hasGathered || tick - _startTick >= MaximumGatherTicks)
        {
            IsAdvancing = true;
        }
    }

    /// <summary>Gets the Chebyshev distance between two tiles.</summary>
    private static int Distance(Point first, Point second) =>
        Math.Max(Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
}
