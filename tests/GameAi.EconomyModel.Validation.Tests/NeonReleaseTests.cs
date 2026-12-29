using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotArgon;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Exploration;
using GameAi.AiBotNeon.Models;
using GameAi.EconomyModel.TrainingApp.FullGame;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;
using Xunit.Abstractions;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Exercises the release contract through real headless saves with all factions and visibility modes.</summary>
public sealed class NeonReleaseTests(ITestOutputHelper output)
{
    /// <summary>The registered matrix contains exactly 24 distinct, untouched cases for each opponent.</summary>
    [Fact]
    public void MatrixCoversEveryRequiredCombination()
    {
        var episodes = ReleaseEvaluationCommand.Episodes();
        Assert.Equal(48, episodes.Length);
        Assert.Equal(48, episodes.Select(episode => episode.Seed).Distinct().Count());
        foreach (var opponent in new[] { "passive", "argon" })
            Assert.Equal(24, episodes.Where(episode => episode.Opponent == opponent)
                .Select(episode => (episode.MapFamily, episode.Faction, episode.Swapped, episode.Fog)).Distinct().Count());
        Assert.All(episodes, episode => Assert.True(episode.MapFamily > 3));
    }

    /// <summary>A scout must be offered revealed frontiers after its entire local neighborhood is explored.</summary>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void DistantRevealedFrontierPreventsPassiveEndgameStall()
    {
        var result = new FullGameScenario().Run(new("passive", GameSpriteFaction.Remnants, 20800107, 4, true, true),
            new FullGameConfiguration { MaximumTicks = 60000 }, NeonModelBundle.LoadEmbedded(), CancellationToken.None);
        output.WriteLine(JsonSerializer.Serialize(result));
        Assert.True(result.Functional, result.Diagnostic);
        Assert.Equal(FullGameOutcome.Victory, result.Outcome);
    }

    /// <summary>A lost scout must leave a revisitable position even after its mobile threat estimate expires.</summary>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void LostScoutDoesNotEraseTheEnemySearchObjective()
    {
        var result = new FullGameScenario().Run(new("passive", GameSpriteFaction.Ashborn, 20810139, 7, true, true),
            new FullGameConfiguration { MaximumTicks = 60000 }, NeonModelBundle.LoadEmbedded(), CancellationToken.None);
        output.WriteLine(JsonSerializer.Serialize(result));
        Assert.True(result.Functional, result.Diagnostic);
        Assert.Equal(FullGameOutcome.Victory, result.Outcome);
    }

    /// <summary>A stationary source watcher must yield a retained construction footprint before scouting orders.</summary>
    [Fact]
    [Trait("Category", "LongRunning")]
    public void SourceWatcherCannotBlockInitialPowerStationIndefinitely()
    {
        var result = new FullGameScenario().Run(new("argon", GameSpriteFaction.Mechanoids, 20820122, 8, true, false),
            new FullGameConfiguration { ContestTicks = 10000 }, NeonModelBundle.LoadEmbedded(), CancellationToken.None);
        output.WriteLine(JsonSerializer.Serialize(result));
        Assert.True(result.Functional, result.Diagnostic);
        Assert.InRange(result.FirstIncomeTick ?? int.MaxValue, 1, 9000);
        Assert.True(result.ProducedCombatUnits > 0);
        Assert.Equal(0, result.Rejections);
        Assert.False(result.OwnershipConflict);
    }

    /// <summary>Opening commitments survive a real snapshot round trip before deployment finishes.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void OpeningSaveRetainsTheSelectedSite(GameSpriteFaction faction)
    {
        var factory = new ReleaseFactory();
        PlayerAiCatalog.Register(factory);
        using var observer = new ResumeObserver([201]);
        var match = Create(factory.Id, faction, true, [201], observer);
        for (int tick = 0; tick < 400; tick++) { match.AdvanceTick(); observer.VerifyResume(match); }
        Assert.Empty(match.CreateResult().AiFailures);
        Assert.Equal(1, observer.Saves);
        Assert.NotNull(observer.Before);
        using var saved = JsonDocument.Parse(observer.Before!);
        using var after = JsonDocument.Parse(observer.After!);
        Assert.Equal(saved.RootElement.GetProperty("Managers").GetProperty("OpeningManager").GetProperty("Site").GetRawText(),
            after.RootElement.GetProperty("Managers").GetProperty("OpeningManager").GetProperty("Site").GetRawText());
    }

    /// <summary>Repeated opening, economy and combat resumes preserve ownership, knowledge and deterministic commands.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants, false)]
    [InlineData(GameSpriteFaction.Ashborn, false)]
    [InlineData(GameSpriteFaction.Mechanoids, false)]
    [InlineData(GameSpriteFaction.Remnants, true)]
    [InlineData(GameSpriteFaction.Ashborn, true)]
    [InlineData(GameSpriteFaction.Mechanoids, true)]
    public void ResumedGamesRepeatWithoutConflicts(GameSpriteFaction faction, bool fog)
    {
        var first = Run();
        var second = Run();
        Assert.Equal(first, second);

        /// <summary>Uses the same fixed inputs and three real snapshot/recreation boundaries.</summary>
        (ulong State, string Commands) Run()
        {
            var factory = new ReleaseFactory();
            PlayerAiCatalog.Register(factory);
            int[] ticks = [201, 6201, 10001];
            using var observer = new ResumeObserver(ticks);
            var match = Create(factory.Id, faction, fog, ticks, observer);
            while (!match.IsComplete && match.CurrentTick < 16000)
            {
                match.AdvanceTick();
                observer.VerifyResume(match);
                var player = (NeonPlayerAi)match.ComputerPlayers.Single(player => player.PlayerId == 1);
                var clearing = player.Commander.Managers.OfType<GameAi.AiBotNeon.Managers.Economy.EconomyManager>().Single().Placement.ClearingUnitIds;
                Assert.False(clearing.Overlaps(player.Commander.Managers.OfType<ExplorationManager>().Single().ClaimedUnits));
                Assert.False(clearing.Overlaps(player.Commander.Managers.OfType<CombatManager>().Single().ClaimedUnits));
                Assert.False(player.Commander.Managers.OfType<CombatManager>().Single().ClaimedUnits
                    .Overlaps(player.Commander.Managers.OfType<ExplorationManager>().Single().ClaimedUnits));
            }
            var result = match.CreateResult();
            output.WriteLine(JsonSerializer.Serialize(new { faction, fog, observer.Saves, result }));
            Assert.Equal(3, observer.Saves);
            Assert.Empty(result.AiFailures);
            Assert.True(match.State.Production.Players[1].EarnedResources > 0);
            Assert.True(observer.Commands > 10);
            return (result.StateHash, observer.FinishHash());
        }
    }

    /// <summary>Actual post-depletion deliveries survive recreation during expansion and combat under both sight rules.</summary>
    [Theory]
    [Trait("Category", "LongRunning")]
    [InlineData(GameSpriteFaction.Remnants, false)]
    [InlineData(GameSpriteFaction.Ashborn, false)]
    [InlineData(GameSpriteFaction.Mechanoids, false)]
    [InlineData(GameSpriteFaction.Remnants, true)]
    [InlineData(GameSpriteFaction.Ashborn, true)]
    [InlineData(GameSpriteFaction.Mechanoids, true)]
    public void ResumedExpansionRestoresActualIncome(GameSpriteFaction faction, bool fog)
    {
        var result = new ExplorationScenario().Run(new("depletion", faction, 20860101, 1),
            new ExplorationConfiguration { MaximumTicks = 60000 }, NeonModelBundle.LoadEmbedded(), false, null,
            CancellationToken.None, observeDistantSource: true, resumeTicks: [6201, 10001],
            fog: fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off);
        output.WriteLine(JsonSerializer.Serialize(result));
        Assert.True(result.Passed, result.Diagnostic);
        Assert.True(result.DeliveredOil > 0);
        Assert.True(result.RestoredIncomeTick > 6201);
    }

    /// <summary>Builds a development fixture disjoint from the final maps and seeds.</summary>
    private static HeadlessMatch Create(string factory, GameSpriteFaction faction, bool fog, int[] resumes, IMatchObserver observer)
    {
        var level = new GameLevel(new GameMap(120, 120));
        foreach (int start in new[] { 24, 96 })
        {
            level.AddStartPosition(new StartPosition { PosX = start * 32, PosY = start * 32 });
            int direction = start == 24 ? 1 : -1;
            foreach (int distance in new[] { 8, 14 })
                level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((start + direction * distance) * 32,
                    (start + direction * 5) * 32), 0, 16, new Guid(20850101, (short)start, (short)distance, new byte[8])));
        }
        return HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new(1, faction, 1, aiSelection: new(factory)), new(2, faction, 2, aiSelection: new(factory, "argon"))])
        {
            RandomSeed = 20850101, Resources = 26000, StartingForce = HeadlessStartingForce.Standard,
            FogOfWarMode = fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 }, ResumeTicks = resumes,
        }, observer);
    }

    /// <summary>Uses the ordinary embedded prototype and a frozen ordinary Argon.</summary>
    private sealed class ReleaseFactory : IPlayerAiFactory
    {
        private readonly NeonPlayerAiFactory _neon = new();
        public string Id { get; } = "neon-release-test-" + Guid.NewGuid().ToString("N");
        public string DisplayName => "Release test";
        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => configurationId == "argon"
            ? new ArgonPlayerAiFactory().Create(setup, "balanced") : _neon.Create(setup, configurationId);
    }

    /// <summary>Checks the simulation snapshot at each resume and hashes authoritative command payloads.</summary>
    private sealed class ResumeObserver(int[] ticks) : IMatchObserver, IDisposable
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        private NeonPlayerAi? _beforePlayer;
        private ulong _beforeHash;
        public int Saves { get; private set; }
        public int Commands { get; private set; }
        public string? Before { get; private set; }
        public string? After { get; private set; }
        /// <inheritdoc/>
        public void OnStarted(HeadlessMatch match) { }

        /// <summary>Observes both sides of recreation without issuing or changing any orders.</summary>
        public void OnTickApplied(HeadlessMatch match, IReadOnlyList<GameCommand> commands)
        {
            var player = (NeonPlayerAi)match.ComputerPlayers.Single(player => player.PlayerId == 1);
            if (ticks.Contains(match.CurrentTick))
            {
                Before = player.SaveState();
                _beforePlayer = player;
                _beforeHash = GameStateHasher.Compute(match.State);
            }
            foreach (var command in commands.Where(command => command.PlayerId == 1))
            {
                Commands++;
                _hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(command, new JsonSerializerOptions { IncludeFields = true }));
            }
        }

        /// <summary>Compares the completed tick immediately before and after recreation.</summary>
        internal void VerifyResume(HeadlessMatch match)
        {
            if (!ticks.Contains(match.CurrentTick)) return;
            var player = (NeonPlayerAi)match.ComputerPlayers.Single(player => player.PlayerId == 1);
            Assert.NotSame(_beforePlayer, player);
            Assert.Equal(_beforeHash, GameStateHasher.Compute(match.State));
            After = player.SaveState();
            using var before = JsonDocument.Parse(Before!);
            using var after = JsonDocument.Parse(After);
            foreach (string manager in new[] { "CombatManager", "ExplorationManager", "EconomyManager" })
            {
                var oldState = before.RootElement.GetProperty("Managers").GetProperty(manager);
                var newState = after.RootElement.GetProperty("Managers").GetProperty(manager);
                if (manager == "ExplorationManager")
                {
                    // Preparation may refresh visible contact timestamps, but source/scout commitments must survive.
                    foreach (string field in new[] { "Scout", "Group", "Claimed", "SelectedSource", "KnownSources", "SourceCommittedTick" })
                        Assert.Equal(oldState.GetProperty(field).GetRawText(), newState.GetProperty(field).GetRawText());
                }
                else Assert.Equal(oldState.GetRawText(), newState.GetRawText());
            }
            _beforePlayer = null;
            Saves++;
        }

        /// <summary>Finishes the authoritative command digest after the repeated match.</summary>
        public string FinishHash() => Convert.ToHexString(_hash.GetHashAndReset());
        /// <inheritdoc/>
        public void Dispose() => _hash.Dispose();
    }
}
