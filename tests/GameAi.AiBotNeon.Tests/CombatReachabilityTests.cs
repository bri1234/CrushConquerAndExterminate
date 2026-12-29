using GameAi.AiBotNeon.Combat;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Checks cached combat reachability against the original bounded queries on costly detours and disconnected terrain.</summary>
public sealed class CombatReachabilityTests
{
    /// <summary>A reachable detour must not become a candidate when the original A* query exceeds its node budget.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedRouteProofsPreserveEveryOriginalApproach(bool gap)
    {
        var level = new GameLevel(new GameMap(200, 200));
        level.AddStartPosition(new StartPosition { PosX = 190 * 32, PosY = 190 * 32 });
        level.AddStartPosition(new StartPosition { PosX = 10 * 32, PosY = 10 * 32 });
        for (int row = 0; row < (gap ? 191 : 200); row++)
            level.Map.Tiles[100, row].Terrain = TerrainAttribute.Impassable;
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, GameSpriteFaction.Remnants, 1), new HeadlessPlayerSetup(2, GameSpriteFaction.Remnants, 2)])
        {
            StartingForce = HeadlessStartingForce.DeployedBase,
            FogOfWarMode = MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        });
        foreach (var mobile in match.State.Map.Entities.OfType<MobileEntity>().ToArray())
            match.State.Map.RemoveEntity(mobile);
        var definitions = GameEconomyDefinitions.Capture(GameSpriteFaction.Remnants);
        int definitionId = definitions.Roles[BuildOrderRoles.InfantryType1];
        var definition = UnitDefinitionCatalog.Get(definitionId);

        /// <summary>Adds real infantry so command eligibility and navigation use production rules.</summary>
        void Add(int player, int column, int row) => match.State.Map.AddEntity(new Infantry(
            FixedVector2.FromPixels(column * 32, row * 32), definition.MaximumHitPoints, player, definitionId, definition.SpriteId));

        Add(1, 185, 185);
        Add(2, 178, 185);
        for (int index = 0; index < 7; index++) Add(2, 25 + 2 * index, 25);
        var scope = new AiDecisionScope();
        try
        {
            var world = new AiWorldView(match.State, match.State.Production.Players[1], scope);
            var unit = Assert.Single(world.OwnUnitObservations);
            var far = new Microsoft.Xna.Framework.Point(25, 25);
            Assert.Equal(AiSpatialQueryStatus.BudgetExceeded,
                world.Spatial.FindPathCost(unit.DefinitionId, AiGeometry.GetCell(unit.Position), far, 4096).Status);
            var component = world.Spatial.FindPathCosts(unit.DefinitionId, AiGeometry.GetCell(unit.Position), int.MaxValue);
            Assert.Equal(gap, component.GetCost(far) is not null);
            var expected = world.VisibleEnemyUnitObservations.Cast<IAiObservation>()
                .Concat(world.VisibleEnemyStructureObservations)
                .OrderBy(enemy => CombatCandidates.Distance(enemy.Position, unit.Position)).ThenBy(enemy => enemy.Id).Take(8)
                .Where(enemy => world.Spatial.EvaluateAttack(unit.Id, enemy.Id).CanIssueOrder)
                .ToDictionary(enemy => enemy.Id, enemy => CombatCandidates.Reach(world, unit, enemy.Position));
            var choices = CombatCandidates.Create(world, [unit], unit.Position, null, new Dictionary<Guid, int>(),
                rallyDestination: unit.Position, usesPlacement: true);
            Assert.Contains(expected.Values, destination => destination is not null);
            Assert.Contains(expected.Values, destination => destination is null);
            foreach (var (target, destination) in expected)
            {
                var attacks = choices.Where(choice => choice.Target == target && choice.Action is CombatAction.AttackUnit or CombatAction.AttackStructure).ToArray();
                if (destination is null) Assert.Empty(attacks);
                else Assert.Equal(destination.Value, Assert.Single(attacks).Destination);
            }
        }
        finally { scope.Invalidate(); }
    }
}
