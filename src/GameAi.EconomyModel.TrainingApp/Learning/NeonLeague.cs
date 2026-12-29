using GameAi.AiBotArgon;
using GameAi.AiBotHelium;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.TrainingApp.FullGame;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Freezes a pairing before either controller plays on either side.</summary>
internal sealed record LeagueCase(int Seed, GameSpriteFaction Own, GameSpriteFaction Enemy, string Opponent,
    int Family, bool Barrier, bool Fog, int Tech, int Resources, int Ticks, bool Micro);

/// <summary>Preserves timeouts as unknown and records real damage separately from strategy variety.</summary>
internal sealed record LeagueGame(bool Candidate, bool Swapped, double? Result, int Ticks, ulong Hash,
    int Damage, int LastDamage, int Failures, int Illegal, bool Conflict, long[] Times, string[] Strategies, int Deviations = 0);

/// <summary>The minimum independent unit for comparison is a complete four-game block.</summary>
internal sealed record LeagueBlock(LeagueCase Case, LeagueGame[] Games);

/// <summary>Hosts different frozen Neon generations without changing the registered ordinary bot.</summary>
internal sealed class LeagueBot(string id, NeonModelBundle models) : IPlayerAiFactory
{
    private readonly NeonPlayerAiFactory _factory = new(models);
    public string Id => id;
    public string DisplayName => id;

    /// <inheritdoc/>
    public AiSkillSettings GetSkillSettings(MultiplayerAiSkill skill) => _factory.GetSkillSettings(skill);

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        if (configurationId != "raid") return _factory.Create(setup, configurationId);
        var target = setup.StartPositions[1];
        return new ScriptedRaidPlayer(setup, FixedVector2.FromPixels(target.PosX, target.PosY), 0);
    }
}

/// <summary>Schedules short development screens separately from full fixed and fresh qualification games.</summary>
internal static class NeonLeague
{
    private static readonly string[] Mix =
    [
        "previous", "current", "argon", "helium", "previous", "current", "raid", "argon", "previous",
        "helium", "current", "previous", "argon", "current", "previous", "raid", "helium", "argon", "current", "previous"
    ];

    /// <summary>Registers opponents once before parallel simulation. Saves only complete paired blocks.</summary>
    internal static void Run(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.Parse(args, ["--output", "--mode", "--bundle", "--previous", "--seconds", "--reuse", "--workers"],
            "--output", "--bundle");
        string output = options["--output"];
        string mode = options.GetValueOrDefault("--mode", "screen");
        var cases = Schedule(mode);
        int workers = int.Parse(options.GetValueOrDefault("--workers", "4"));
        if (workers is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(workers));
        int seconds = NeonExperiment.Seconds(options);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(seconds));
        var reference = NeonModelBundle.LoadEmbedded();
        var candidate = NeonModelBundle.Load(options["--bundle"]);
        var previous = options.TryGetValue("--previous", out var path) ? NeonModelBundle.Load(path) : reference;
        previous.ValidateComplete();
        candidate.ValidateComplete();
        ExperimentDirectory.Create(output);
        var builds = Register(reference, previous, candidate);
        Write(output, "league.json", new { mode, seconds, builds, Reference = reference.Id, Candidate = candidate.Id,
            Previous = previous.Id, cases });
        if (options.TryGetValue("--reuse", out var previousRun))
        {
            LeagueReport.Reuse(previousRun, output);
            cases = cases.Where(item => !File.Exists(Path.Combine(output, $"block-{item.Seed}.json"))).ToArray();
        }
        // Interleave opponents on the longer suites while preserving each predeclared four-game block.
        var queue = cases.OrderBy(c => c.Seed % 9).ThenBy(c => c.Seed).ToArray();
        Parallel.ForEach(queue, new ParallelOptions { MaxDegreeOfParallelism = workers, CancellationToken = limit.Token }, item =>
        {
            var games = new List<LeagueGame>();
            foreach (bool swapped in new[] { false, true })
            {
                foreach (bool challenger in new[] { swapped, !swapped })
                {
                    var game = Play(item, swapped, challenger, mode, limit.Token);
                    games.Add(game);
                    Console.WriteLine($"{item.Seed} swapped={swapped} candidate={challenger} ticks={game.Ticks} result={game.Result}");
                }
            }
            Write(output, $"block-{item.Seed}.json", new LeagueBlock(item, games.ToArray()));
            Console.WriteLine($"{item.Seed} {item.Own}/{item.Enemy} {item.Opponent} completed");
        });
    }

    /// <summary>Cycles all nine faction pairs. A twenty-pair screen uses the exact declared mix.</summary>
    internal static LeagueCase[] Schedule(string mode)
    {
        // A short development screen with no overlap with the reserved final families.
        if (mode == "barrier")
            return (from family in new[] { 0, 1 }
                    from faction in Factions
                    select new LeagueCase(46000 + family * 3 + Array.IndexOf(Factions, faction),
                        faction, GameSpriteFaction.Remnants, "helium", family, true, true, 5, 22000, 36000, false)).ToArray();

        var (count, offset) = mode switch
        {
            "explore" => (20, 41000), "screen" => (20, 41000), "train" => (180, 42000), "fixed" => (45, 43000),
            "extension" => (45, 45000), "final" => (135, 44000), _ => throw new ArgumentException("Unknown league mode.")
        };
        var cases = new List<LeagueCase>();
        for (int i = 0; i < count; i++)
        {
            int family = mode switch { "final" => 4 + i / 45, "fixed" => 3, "train" => i % 2, _ => 2 };
            string opponent = mode is "screen" or "explore" or "train" ? Mix[i % Mix.Length] :
                new[] { "argon", "helium", "previous", "current", "raid" }[i / 9 % 5];
            bool micro = mode is "screen" or "explore";
            // Rotate all three starting conditions for the independent, shorter-distance land repeat.
            int setup = mode == "extension" ? (i + 1) % count : i;
            cases.Add(new(offset + i, Factions[i % 3], Factions[i / 3 % 3], opponent, family,
                family >= 5 || mode == "train" && i % 7 == 0, setup % 2 == 0, setup % 4 == 0 ? 3 : 5,
                setup % 5 == 0 ? 5000 : 22000, micro ? 600 : mode == "train" ? 6000 : 96000, micro));
        }
        return cases.ToArray();
    }

    /// <summary>Compares a candidate to the reference, or seeded exploration to the same frozen candidate in training.</summary>
    internal static LeagueGame Play(LeagueCase item, bool swapped, bool challenger, string mode, CancellationToken token,
        string? actor = null, int spacing = 10, int vertical = 0)
    {
        var trace = new LeagueObserver();
        bool exploring = mode is "train" or "explore";
        var match = Create(item, swapped, actor ?? (challenger || exploring ? "current" : NeonPlayerAiFactory.FactoryId), trace, spacing, vertical: vertical);
        int deviations = 0;
        if (exploring && challenger)
        {
            var random = new Random(item.Seed);
            var combat = DecisionTrials.Manager<CombatManager>(match);
            combat.DecisionOverride = (choices, selected) =>
            {
                if (random.Next(10) != 0 || choices[selected].Action is CombatAction.Retreat or CombatAction.Defend)
                    return selected;
                var credible = Enumerable.Range(0, choices.Count).Where(i => combat.LastScores[i] >= combat.LastScores[selected] - 1)
                    .OrderByDescending(i => combat.LastScores[i]).Take(3).ToArray();
                int next = credible[random.Next(credible.Length)];
                if (next != selected) deviations++;
                return next;
            };
        }
        Advance(match, item.Ticks, token);
        return Result(match, trace, challenger, swapped, deviations);
    }

    /// <summary>Scores diagnostic replays and ordinary league games with the same timeout and safety rules.</summary>
    internal static LeagueGame Result(HeadlessMatch match, LeagueObserver trace, bool challenger, bool swapped, int deviations = 0)
    {
        var result = match.CreateResult();
        double? score = !match.IsComplete ? null : result.WinningTeamId switch { 1 => 1, 2 => 0, _ => .5 };
        return new(challenger, swapped, score, match.CurrentTick, result.StateHash, trace.Damage, trace.LastDamage,
            result.AiFailures.Count, trace.Illegal, trace.Conflict, trace.Times.ToArray(), trace.Strategies.Order().ToArray(), deviations);
    }

    /// <summary>Registers the frozen controllers before any worker starts.</summary>
    internal static Dictionary<string, string> Register(NeonModelBundle reference, NeonModelBundle previous, NeonModelBundle candidate)
    {
        PlayerAiCatalog.Register(new NeonPlayerAiFactory(reference));
        PlayerAiCatalog.Register(new LeagueBot("previous", previous));
        PlayerAiCatalog.Register(new LeagueBot("current", candidate));
        PlayerAiCatalog.Register(new ArgonPlayerAiFactory());
        PlayerAiCatalog.Register(new HeliumPlayerAiFactory());
        return new[] { typeof(HeadlessMatch), typeof(NeonPlayerAi), typeof(NeonLeague),
            typeof(ArgonPlayerAiFactory), typeof(HeliumPlayerAiFactory) }.ToDictionary(t => t.Name, t => Hash(t.Assembly.Location));
    }

    /// <summary>Shares the exact map, controller and starting forces with replay diagnostics.</summary>
    internal static HeadlessMatch Create(LeagueCase item, bool swapped, string actor, LeagueObserver trace, int spacing = 10, int oil = 0, int vertical = 0)
    {
        int size = item.Micro ? 64 : 104 + item.Family * 8;
        int far = item.Micro ? 22 + spacing : size - 22;
        var level = new GameLevel(new GameMap(size, size));
        foreach (int x in new[] { 22, far })
        {
            int y = item.Micro ? 22 + (x == far ? vertical : 0) : x;
            level.AddStartPosition(new StartPosition { PosX = x * 32, PosY = y * 32 });
            if (!item.Micro || oil > 0)
                foreach (int step in item.Micro ? new[] { -6, -12 }.Take(oil) : new[] { 8, 14 })
                    level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((x + (x == 22 ? step : -step)) * 32,
                        (y + (x == 22 ? 6 : -6)) * 32), 0, 16, new Guid(item.Seed, (short)x, (short)step, new byte[8])));
        }
        if (item.Barrier)
        {
            for (int i = 0; i < size; i++)
            {
                if (item.Family == 6) level.Map.Tiles[size / 2, i].Terrain = TerrainAttribute.CliffSouth;
                else level.Map.Tiles[i, size / 2].Terrain = TerrainAttribute.CliffSouth;
            }
        }

        PlayerAiSelection opponent = item.Opponent == "raid" ? new("previous", "raid") : new(item.Opponent);
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new(1, item.Own, 1, aiSelection: new(actor)), new(2, item.Enemy, 2, aiSelection: opponent)])
        {
            Resources = item.Resources, RandomSeed = item.Seed, MaximumTechLevel = item.Tech,
            FogOfWarMode = item.Fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartingForce = item.Micro ? HeadlessStartingForce.UnitsWithoutProducers : HeadlessStartingForce.Standard,
            StartPositionIndices = new Dictionary<int, int> { [1] = swapped ? 1 : 0, [2] = swapped ? 0 : 1 }
        }, trace);
        foreach (var player in match.ComputerPlayers.OfType<NeonPlayerAi>())
        {
            var placement = player.Commander.Managers.OfType<OpeningManager>().Single().Placement!;
            placement.Learning.ExplorationEnabled = false;
        }
        if (item.Opponent == "raid")
        {
            int unit = GameEconomyDefinitions.Capture(item.Enemy).Roles[BuildOrderRoles.InfantryType1];
            int x = swapped ? 22 : far;
            for (int i = 0; i < 6; i++)
                match.State.Map.AddEntity(CombatScenarioUnits.Create(unit, 2,
                    FixedVector2.FromPixels((x + i % 3) * 32, ((item.Micro ? 22 : x) + 3 + i / 3) * 32),
                    new Guid(0x70000000 + i, 1, 1, new byte[8])));
        }
        return match;
    }
}
