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

using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;

namespace GameAi.BuildingPlacement.Opening;

/// <summary>Sends the mobile oil extractor to the site's source, or to the next usable source when that one fails.</summary>
/// <remarks>
/// A vehicle still walking out of its factory gets no order yet, because no route starts inside the factory.
/// The game drives the vehicle to the source and deploys it there. It drops the order when the vehicle stays
/// blocked or the source cannot take it; the next decision then sees no order and gives it again. A source is given
/// up when it is gone or occupied, or when its order has been lost too often. An occupied source is given up even
/// while its order still runs, because the game lets the vehicle wait beside a source that another extractor took
/// before it arrived. The next source follows the order
/// of the build plan (<see cref="OilSourceRanking"/>): the safest first, then the shortest tanker route. A caller
/// that orders extractors only for sources within a route cost limit passes that limit, so that the sources within
/// it come first and the extractor goes where its order was justified; beyond the limit the shortest tanker route
/// comes first, because a safe source across the map earns almost nothing. Without a chosen site, which rates the
/// sources, the extractor goes to the nearest usable source it can reach.
/// </remarks>
public sealed class OilExtractorDeployment
{
    /// <summary>The orders one source gets; a further lost order gives the source up.</summary>
    private const int MaximumOrders = 3;

    /// <summary>The number of best ranked sources explained to the diagnostics sink.</summary>
    private const int RecordedCandidates = 3;

    /// <summary>The tanker route cost up to which a source is preferred over every more distant one.</summary>
    private readonly int _maximumRouteCost;

    /// <summary>The sources given up so far.</summary>
    private readonly HashSet<Guid> _rejected = [];

    /// <summary>The source currently driven to, or null while none is chosen yet.</summary>
    private Guid? _source;

    /// <summary>The orders given for the current source.</summary>
    private int _orders;

    /// <summary>Creates the deployment of one mobile oil extractor.</summary>
    /// <param name="maximumRouteCost">
    /// The tanker route cost from the site's power station up to which a source is preferred. A more distant
    /// source is used only when no source within the limit is usable, so the vehicle never waits idle.
    /// </param>
    /// <param name="source">
    /// The source the extractor was ordered for, or null for the site's source. A caller that builds the source's
    /// power station before the extractor arrives passes it, so that both meet at the same source.
    /// </param>
    public OilExtractorDeployment(int maximumRouteCost = int.MaxValue, Guid? source = null)
    {
        _maximumRouteCost = maximumRouteCost;
        _source = source;
    }

    /// <summary>Gets the source currently driven to, or null while none is chosen yet.</summary>
    public Guid? Source => _source;

    /// <summary>Advances the deployment by one decision.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="commands">The command issuer of the current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="extractor">The mobile oil extractor.</param>
    /// <param name="site">The chosen headquarters site with its oil source, or null when no site was found.</param>
    /// <param name="oilSafety">The safety of every oil source relative to the chosen camp.</param>
    /// <param name="reservedSources">Sources assigned to other mobile extractors.</param>
    public void Update(AiWorldView world, AiCommandIssuer commands, CampBuildingSet camp, AiMobileObservation extractor,
        HeadquartersSite? site, IReadOnlyDictionary<Guid, OilPatchSafety> oilSafety,
        IReadOnlySet<Guid>? reservedSources = null)
    {
        if (extractor.IsLeavingProducer)
        {
            return;
        }

        IReadOnlyList<AiOilPatchObservation> patches = PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches;
        if (_source is { } current && extractor.PendingActionKind == UnitActionKind.DeployOilExtractor &&
            extractor.TargetEntityId == current && IsFree(patches, current) &&
            reservedSources?.Contains(current) != true)
        {
            return;
        }

        _source ??= site?.OilPatchId;
        if (_source is not { } source || _orders >= MaximumOrders || !IsFree(patches, source) ||
            reservedSources?.Contains(source) == true)
        {
            if (_source is { } failed && reservedSources?.Contains(failed) != true)
            {
                _rejected.Add(failed);
                world.Decisions.Record(nameof(OilExtractorDeployment), "RejectOilSource",
                    _orders >= MaximumOrders ? "deployment orders did not succeed" : "the source is no longer free",
                    extractor.Id, failed);
            }

            _orders = 0;
            _source = FindNextSource(world, camp, extractor, site, oilSafety,
                patches.Where(patch => !_rejected.Contains(patch.Id) && reservedSources?.Contains(patch.Id) != true));
            if (_source is null)
            {
                world.Decisions.Record(nameof(OilExtractorDeployment), "NoOilSource",
                    "no free source is reachable; rejected sources become eligible again", extractor.Id);
                _rejected.Clear();
                return;
            }
        }

        commands.DeployOilExtractor(extractor.Id, _source.Value);
        _orders++;
    }

    /// <summary>Gets whether a source still exists and no extractor stands on it.</summary>
    /// <param name="patches">The oil sources of the current decision.</param>
    /// <param name="source">The source.</param>
    /// <returns>Whether the source can still take the extractor.</returns>
    private static bool IsFree(IReadOnlyList<AiOilPatchObservation> patches, Guid source) =>
        patches.FirstOrDefault(patch => patch.Id == source) is { IsOccupied: false };

    /// <summary>
    /// Finds the next source: with a site, the sources within the route cost limit first in the build plan's order,
    /// then the others by tanker route cost; without a site, the nearest the extractor reaches.
    /// </summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="extractor">The mobile oil extractor.</param>
    /// <param name="site">The chosen headquarters site, or null when no site was found.</param>
    /// <param name="oilSafety">The safety of every oil source relative to the chosen camp.</param>
    /// <param name="patches">The sources not given up yet.</param>
    /// <returns>The next source, or null when none is usable.</returns>
    private Guid? FindNextSource(AiWorldView world, CampBuildingSet camp, AiMobileObservation extractor,
        HeadquartersSite? site, IReadOnlyDictionary<Guid, OilPatchSafety> oilSafety, IEnumerable<AiOilPatchObservation> patches)
    {
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        AiPathCostMap vehicleReach =
            spatial.FindPathCosts(extractor.DefinitionId, AiGeometry.GetCell(extractor.Position), int.MaxValue);
        AiOilPatchObservation[] reachable = patches
            .Where(patch => vehicleReach.GetCost(AiGeometry.GetTile(patch.Position)) is not null).ToArray();
        if (site is null)
        {
            AiOilPatchObservation? nearest = OilSourceRanking.Nearest(reachable, vehicleReach, camp, spatial)
                .FirstOrDefault();
            if (nearest is not null)
            {
                world.Decisions.Record(nameof(OilExtractorDeployment), "SelectOilSource",
                    "nearest reachable source without a camp site", extractor.Id, nearest.Id,
                    new Dictionary<string, object?> { ["tile"] = AiGeometry.GetTile(nearest.Position) });
            }

            return nearest?.Id;
        }

        (AiOilPatchObservation Patch, int Cost)[] ranked =
            OilSourceRanking.Rank(reachable, oilSafety, OilSourceRanking.TankerRoutes(world, camp, site), camp)
                .OrderBy(candidate => candidate.Cost > _maximumRouteCost ? candidate.Cost : 0)
                .Take(RecordedCandidates)
                .ToArray();
        RecordSelection(world, extractor, ranked, oilSafety);
        return ranked.Length > 0 ? ranked[0].Patch.Id : null;
    }

    /// <summary>
    /// Explains the chosen source together with the runners-up of the ranking.
    /// </summary>
    /// <param name="world">The world view of the decision.</param>
    /// <param name="extractor">The mobile extractor that will deploy.</param>
    /// <param name="ranked">The best ranked sources, the chosen one first.</param>
    /// <param name="oilSafety">The safety rating of every source.</param>
    private void RecordSelection(AiWorldView world, AiMobileObservation extractor,
        IReadOnlyList<(AiOilPatchObservation Patch, int Cost)> ranked,
        IReadOnlyDictionary<Guid, OilPatchSafety> oilSafety)
    {
        if (!world.Decisions.IsEnabled || ranked.Count == 0)
        {
            return;
        }

        object?[] candidates = ranked
            .Select(candidate => (object?)new Dictionary<string, object?>
            {
                ["id"] = candidate.Patch.Id,
                ["tile"] = AiGeometry.GetTile(candidate.Patch.Position),
                ["tankerRouteCost"] = candidate.Cost,
                ["threatened"] = oilSafety[candidate.Patch.Id].IsThreatened,
                ["insideCamp"] = oilSafety[candidate.Patch.Id].IsInsideCamp,
                ["campEdge"] = oilSafety[candidate.Patch.Id].IsAtCampEdge,
                ["regionDefenseScore"] = oilSafety[candidate.Patch.Id].DefenseScore,
            })
            .ToArray();
        bool limited = _maximumRouteCost != int.MaxValue;
        const string Order =
            "not threatened, inside the camp, at the camp's edge, region defense score, then tanker route cost";
        world.Decisions.Record(nameof(OilExtractorDeployment), "SelectOilSource",
            limited ? $"best ranked source: within the route cost limit, {Order}; beyond it the shortest tanker route"
                : $"best ranked source: {Order}",
            extractor.Id, ranked[0].Patch.Id, new Dictionary<string, object?>
            {
                ["tile"] = AiGeometry.GetTile(ranked[0].Patch.Position),
                ["tankerRouteCost"] = ranked[0].Cost,
                ["maximumRouteCost"] = limited ? _maximumRouteCost : null,
                ["candidates"] = candidates,
            });
    }
}
