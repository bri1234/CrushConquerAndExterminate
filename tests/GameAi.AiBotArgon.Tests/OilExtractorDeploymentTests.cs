/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameAi.BuildingPlacement.Opening;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies which oil source a mobile extractor drives to when its first source is taken.</summary>
public sealed class OilExtractorDeploymentTests
{
    /// <summary>
    /// A distant source in a better defended region wins the plain ranking, but a caller's route cost limit puts
    /// the near source first, as for Argon's expansion on MLTI_02.
    /// </summary>
    [Fact]
    public void RouteCostLimitPrefersNearSourceOverSaferDistantOne()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        HeadquartersSite site = Opening(match).Site!;
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId, new AiCommandSequenceSource(), _ => true,
            10, scope);
        AiMobileObservation vehicle = world.OwnUnitObservations.Single(unit =>
            AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId));

        IReadOnlyList<AiOilPatchObservation> patches =
            PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches;
        AiPathCostMap routes = OilSourceRanking.TankerRoutes(world, camp, site);
        (AiOilPatchObservation Patch, int Cost)[] others = patches
            .Where(patch => patch.Id != site.OilPatchId)
            .Select(patch => (Patch: patch, Cost: routes.GetCost(AiGeometry.GetTile(patch.Position))))
            .Where(source => source.Cost is not null)
            .Select(source => (source.Patch, Cost: source.Cost!.Value))
            .OrderBy(source => source.Cost)
            .ToArray();
        (AiOilPatchObservation near, int nearCost) = others[0];
        AiOilPatchObservation far = others[^1].Patch;
        Assert.True(others[^1].Cost > nearCost);

        Dictionary<Guid, OilPatchSafety> safety = patches.ToDictionary(patch => patch.Id,
            patch => new OilPatchSafety(IsThreatened: false, IsInsideCamp: false, IsAtCampEdge: false,
                DefenseScore: patch.Id == far.Id ? 0.63 : 0.49));
        var reserved = new HashSet<Guid> { site.OilPatchId };

        var unlimited = new OilExtractorDeployment();
        unlimited.Update(world, commands, camp, vehicle, site, safety, reserved);
        var limited = new OilExtractorDeployment(maximumRouteCost: nearCost);
        limited.Update(world, commands, camp, vehicle, site, safety, reserved);

        Assert.Equal(far.Id, unlimited.Source);
        Assert.Equal(near.Id, limited.Source);
        scope.Invalidate();
    }

    /// <summary>
    /// The source the extractor was ordered for wins over the ranking, so that it meets the power station built
    /// there in advance; and a vehicle still walking out of its factory gets no order yet.
    /// </summary>
    [Fact]
    public void OrderedSourceWinsAndAVehicleLeavingItsFactoryWaits()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        HeadquartersSite site = Opening(match).Site!;
        (AiDecisionScope scope, AiWorldView world, AiCommandIssuer commands) = CreateDecision(match);
        AiMobileObservation vehicle = world.OwnUnitObservations.Single(unit =>
            AiDeployableVehicles.IsMobileOilExtractor(unit.DefinitionId));
        IReadOnlyList<AiOilPatchObservation> patches =
            PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches;
        AiPathCostMap routes = OilSourceRanking.TankerRoutes(world, camp, site);
        AiOilPatchObservation[] others = [.. patches
            .Where(patch => patch.Id != site.OilPatchId &&
                routes.GetCost(AiGeometry.GetTile(patch.Position)) is not null)
            .OrderBy(patch => routes.GetCost(AiGeometry.GetTile(patch.Position)))];
        AiOilPatchObservation far = others[^1];
        int nearCost = routes.GetCost(AiGeometry.GetTile(others[0].Position))!.Value;
        Dictionary<Guid, OilPatchSafety> safety = patches.ToDictionary(patch => patch.Id,
            _ => new OilPatchSafety(IsThreatened: false, IsInsideCamp: false, IsAtCampEdge: false, DefenseScore: 0.5));
        var reserved = new HashSet<Guid> { site.OilPatchId };

        var ordered = new OilExtractorDeployment(maximumRouteCost: nearCost, source: far.Id);
        int budget = commands.RemainingBudget;
        ordered.Update(world, commands, camp, vehicle, site, safety, reserved);

        Assert.Equal(far.Id, ordered.Source);
        Assert.Equal(budget - 1, commands.RemainingBudget);
        scope.Invalidate();

        Vehicle entity = match.State.Map.Entities.OfType<Vehicle>().Single(unit => unit.Id == vehicle.Id);
        entity.BeginLeavingProducer(entity.Position, timeoutTicks: 10);
        (scope, world, commands) = CreateDecision(match);
        AiMobileObservation leaving = world.OwnUnitObservations.Single(unit => unit.Id == vehicle.Id);
        var waiting = new OilExtractorDeployment(maximumRouteCost: nearCost);
        budget = commands.RemainingBudget;
        waiting.Update(world, commands, camp, leaving, site, safety, reserved);

        Assert.True(leaving.IsLeavingProducer);
        Assert.Null(waiting.Source);
        Assert.Equal(budget, commands.RemainingBudget);
        scope.Invalidate();
    }

    /// <summary>Creates the world view and command issuer of one decision of Argon.</summary>
    /// <param name="match">The match.</param>
    /// <returns>The decision scope, which the caller invalidates, the world view and the command issuer.</returns>
    private static (AiDecisionScope Scope, AiWorldView World, AiCommandIssuer Commands) CreateDecision(
        HeadlessMatch match)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        var commands = new AiCommandIssuer(match.State, ArgonPlayerId, new AiCommandSequenceSource(), _ => true,
            10, scope);
        return (scope, world, commands);
    }
}
