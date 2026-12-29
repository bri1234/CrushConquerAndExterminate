using System.Text.Json;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.TerrainAnalysis;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Map.Analysis;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Guards decision-scoped cache reuse against source-order-dependent layout choices and diagnostics.</summary>
public sealed class SharedSitePreparationTests
{
    /// <summary>Shared preparation must reproduce independent complete searches, including reverse-order reuse.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    [InlineData(GameSpriteFaction.Ashborn)]
    public void SourcesKeepIndependentCandidatesAndDiagnostics(GameSpriteFaction faction)
    {
        var match = Create(argonFaction: faction);
        var scope = new AiDecisionScope();
        try
        {
            var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
            var camp = CampBuildingSet.Resolve(faction);
            var spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
            var map = PlacementMapSnapshot.Create(world, ignoreFogOfWar: true);
            var regions = RegionMap.Create(map.WidthInTiles, map.HeightInTiles, map.GetTerrain);
            var evaluations = TerrainRegionEvaluator.Evaluate(regions);
            var mobile = world.OwnUnitObservations.First(unit => unit.DefinitionId == camp.MobileHeadquartersDefinitionId);
            var travel = spatial.FindPathCosts(mobile.DefinitionId, AiGeometry.GetCell(mobile.Position), int.MaxValue);
            var patches = map.OilPatches.OrderBy(patch => travel.GetCost(AiGeometry.GetTile(patch.Position)) ?? int.MaxValue).Take(2).ToArray();
            Assert.Equal(2, patches.Length);

            /// <summary>Creates a search with identical permitted observations and independent internal caches.</summary>
            HeadquartersSiteSelector CreateSelector(IReadOnlyList<AiOilPatchObservation> sources) => new(
                spatial, map.GetTerrain, regions, evaluations, sources, camp, travel,
                HeadquartersSiteOptions.Default, 123, minimumCandidates: 4);

            var json = new JsonSerializerOptions { IncludeFields = true };
            var expected = patches.ToDictionary(patch => patch.Id,
                patch => JsonSerializer.Serialize(CreateSelector([patch]).Select(), json));
            var shared = CreateSelector(patches);
            foreach (var patch in patches.Concat(patches.Reverse()))
            {
                var actual = shared.SelectSource(patch.Id);
                Assert.NotNull(actual.Selected);
                Assert.Equal(expected[patch.Id], JsonSerializer.Serialize(actual, json));
            }
        }
        finally
        {
            scope.Invalidate();
        }
    }
}
