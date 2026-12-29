using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Placement;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.Strategy;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Placement;

/// <summary>Collects legal spatial alternatives in varied real maps, including visible pressure and detours.</summary>
internal sealed class PlacementContextSamples(NeonModelBundle bundle, List<RankingImitationSample> samples) : IPlayerAiFactory
{
    public string Id { get; } = "placement-context-" + Guid.NewGuid().ToString("N");
    public string DisplayName => Id;

    /// <summary>Charges twelve small, real-engine training-only scenes to the same training budget.</summary>
    internal void Collect(int seed, StrategyTrainingBudget budget)
    {
        PlayerAiCatalog.Register(this);
        foreach (var faction in new[] { GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids })
            for (int variant = 0; variant < 4; variant++)
            {
                budget.StartMatch();
                var level = new GameLevel(new GameMap(96, 96));
                level.AddStartPosition(new StartPosition { PosX = 24 * 32, PosY = 24 * 32 });
                level.AddStartPosition(new StartPosition { PosX = 80 * 32, PosY = 80 * 32 });
                if (variant >= 2)
                    for (int y = 8; y < 52; y++)
                        if (y < 18 || y > 22) level.Map.Tiles[32, y].Terrain = TerrainAttribute.CliffSouth;
                var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
                    [new HeadlessPlayerSetup(1, faction, 1, aiSelection: new(Id)), new HeadlessPlayerSetup(2, faction, 2)])
                { RandomSeed = seed + (int)faction * 10 + variant, StartingForce = HeadlessStartingForce.UnitsWithoutProducers,
                    StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 } });
                var definitions = GameEconomyDefinitions.Capture(faction);
                for (int index = 0; index < variant * 4; index++)
                    match.State.Map.AddEntity(CombatScenarioUnits.Create(definitions.Roles[variant % 2 == 0 ? "VehicleType1" : "InfantryType1"], 2,
                        FixedVector2.FromPixels((36 + index % 4 * 2) * 32, (24 + index / 4 * 2) * 32), new Guid(index + 100, 2, 3, new byte[8])));
                for (int tick = 0; tick < 40; tick++) { budget.Token.ThrowIfCancellationRequested(); match.AdvanceTick(); }
                if (match.CreateResult().AiFailures.Count != 0) throw new InvalidOperationException("Spatial context collection failed.");
            }
    }

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new Player(setup,
        bundle.PlacementModel ?? new NeuralPlacementModel(1,
            new double[DenseRankingNetwork.WeightCount(1, NeuralPlacementModel.FeatureCount)], setup.RandomSeed), samples);

    /// <summary>Observes executable site alternatives without issuing privileged teacher commands.</summary>
    private sealed class Player(AiPlayerSetup setup, NeuralPlacementModel model, List<RankingImitationSample> samples) : IPlayerAi
    {
        private readonly PlacementController _placement = new(model);
        public int PlayerId => setup.PlayerId;
        public AiSkillProfile Profile => AiSkillProfile.FromSkill(setup.Skill);
        /// <inheritdoc/>
        public void Prepare(AiWorldView world)
        {
            _placement.Learning.Enabled = false;
            _placement.DecisionObserver = (choices, _) =>
            {
                if (choices.Count > 1) samples.Add(new(choices.Select(choice => choice.Features), PlacementTeacher.Select(choices)));
            };
        }
        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands)
        {
            foreach (var unit in world.OwnUnitObservations.Take(2))
                _placement.Rally(world, FixedVector2.FromPixels(24 * 32, 24 * 32), unit.DefinitionId, unit.Position);
        }
    }
}
