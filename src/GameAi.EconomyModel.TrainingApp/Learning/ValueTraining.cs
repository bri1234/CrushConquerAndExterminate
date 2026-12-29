using System.Diagnostics;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using static GameAi.EconomyModel.TrainingApp.Learning.NeonExperiment;

namespace GameAi.EconomyModel.TrainingApp.Learning;

/// <summary>Keeps all observations from one game in the same partition.</summary>
internal sealed record OutcomeGame(int Family, int Seed, GameSpriteFaction Faction, string Opponent,
    float[][] Observations, double? Result);

/// <summary>Fits only terminal outcomes and scores tactical continuations independently.</summary>
internal static class ValueTraining
{
    /// <summary>Builds a small balanced schedule of real unit endgames with no production delay.</summary>
    internal static void Run(string output, string data, string? cache, CancellationToken token)
    {
        var trials = DecisionTrials.Load(data);
        var timer = Stopwatch.StartNew();
        var games = cache is null
            ? Enumerable.Range(0, 24).AsParallel().AsOrdered().WithDegreeOfParallelism(4)
                .WithCancellation(token).Select(i => Endgame(i, token)).ToArray()
            : JsonSerializer.Deserialize<OutcomeGame[]>(File.ReadAllText(cache), TrainingJson.CompactStrictWithEnums)!;
        if (games.Length != 24 || games.Where((game, i) => game.Family != i / 12 || game.Seed != 7500 + i ||
            game.Faction != Factions[i % 3] || game.Result is not (null or 0 or .5 or 1)).Any())
            throw new InvalidDataException("Cached endgames must match the registered split.");
        Write(output, "games.json", games);
        double simulationSeconds = timer.Elapsed.TotalSeconds;
        timer.Restart();
        var training = games.Where(g => g.Family == 0 && g.Result.HasValue && g.Observations.Length > 0).ToArray();
        if (training.Select(g => g.Result).Distinct().Count() < 2)
            throw new InvalidDataException("Need varied completed games.");

        var model = Fit(training, token);
        model.Save(Path.Combine(output, "value.json"));
        double fittingSeconds = timer.Elapsed.TotalSeconds;
        var validation = games.Where(g => g.Family == 1 && g.Result.HasValue && g.Observations.Length > 0).ToArray();
        var pairs = trials.Where(t => t.Episode.MapFamily == 1 && t.Preference != 0 &&
            t.Reference[0].Tick > t.Tick && t.Changed[0].Tick > t.Tick).ToArray();
        var rankings = pairs.Select(t => new { t.Episode.Seed, t.Preference,
            Delta = model.Predict(t.Reference[0].State) - model.Predict(t.Changed[0].State) }).ToArray();
        var report = new { Reused = cache is not null, simulationSeconds, fittingSeconds, Training = training.Length, Validation = validation.Length,
            Timeouts = games.Count(g => !g.Result.HasValue), Overall = Summarize(validation),
            Groups = validation.GroupBy(g => (g.Faction, g.Opponent)).Select(group =>
                new { group.Key.Faction, group.Key.Opponent, Start = Summarize(group, 0), Later = Summarize(group, 1) }),
            rankings, Correct = rankings.Count(r => r.Delta * r.Preference > 0), Deployment = "offline" };
        Write(output, "calibration.json", report);
        Console.WriteLine($"Value training {training.Length}, validation {validation.Length}, fit {fittingSeconds:F3}s");

        /// <summary>Reduces positions within each game before computing calibration or squared error.</summary>
        object? Summarize(IEnumerable<OutcomeGame> source, int? stage = null)
        {
            var rows = source.Where(g => g.Observations.Length > (stage ?? 0)).Select(g =>
            {
                float[][] observations = stage is null ? g.Observations : [g.Observations[stage.Value]];
                double actual = g.Result!.Value;
                return new { actual, predicted = observations.Average(x => model.Predict(x)),
                    network = observations.Average(x => Math.Pow(model.Predict(x) - actual, 2)),
                    constant = Math.Pow(.5 - actual, 2), simple = observations.Average(x => Math.Pow(Simple(x) - actual, 2)) };
            }).ToArray();
            return rows.Length == 0 ? null : new { Games = rows.Length, Predicted = rows.Average(r => r.predicted),
                Actual = rows.Average(r => r.actual), Mse = rows.Average(r => r.network),
                ConstantMse = rows.Average(r => r.constant), SimpleMse = rows.Average(r => r.simple) };
        }
    }

    /// <summary>Samples one observation per game per epoch, independent of game duration.</summary>
    internal static NeonValueNetwork Fit(OutcomeGame[] games, CancellationToken token)
    {
        if (games.Length == 0 || games.Any(g => g.Family != 0 || g.Result is null || g.Observations.Length == 0))
            throw new ArgumentException("Only labeled training games are permitted.");
        var random = new Random(991);
        var model = new NeonValueNetwork(241225, games[0].Observations[0].Length);
        var order = games.ToArray();
        for (int epoch = 0; epoch < 32; epoch++)
        {
            random.Shuffle(order);
            foreach (var game in order)
            {
                token.ThrowIfCancellationRequested();
                model.Train(game.Observations[epoch % game.Observations.Length], game.Result!.Value, .025);
            }
        }
        return model;
    }

    /// <summary>Uses the encoded resource balance, own army and visible enemy strength.</summary>
    internal static double Simple(float[] x) =>
        1 / (1 + Math.Exp(-(.25 * x[0] + .2 * (100 * x[6] - 50 * x[26]))));

    /// <summary>Varies starting strength and terrain dimensions before sampling the player's normal observations.</summary>
    private static OutcomeGame Endgame(int index, CancellationToken token)
    {
        int family = index / 12;
        int seed = 7500 + index;
        var faction = Factions[index % 3];
        var level = new GameLevel(new GameMap(64 + family * 8, 64 + family * 8));
        level.AddStartPosition(new StartPosition { PosX = 20 * 32, PosY = 20 * 32 });
        int right = 28 + family;
        level.AddStartPosition(new StartPosition { PosX = right * 32, PosY = 20 * 32 });
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new(1, faction, 1, aiSelection: new(NeonPlayerAiFactory.FactoryId)),
             new(2, faction, 2, aiSelection: new(NeonPlayerAiFactory.FactoryId))])
        {
            Resources = 5000, RandomSeed = seed, FogOfWarMode = MultiplayerFogOfWarMode.Off,
            StartingForce = HeadlessStartingForce.UnitsWithoutProducers,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 }
        });
        int owner = index / 3 % 2 + 1;
        int infantry = GameEconomyDefinitions.Capture(faction).Roles[BuildOrderRoles.InfantryType1];
        for (int i = 0; i < 4 + index / 6 % 2 * 3; i++)
            match.State.Map.AddEntity(CombatScenarioUnits.Create(infantry, owner,
                FixedVector2.FromPixels(((owner == 1 ? 21 : right - 1) + i % 2) * 32, (17 + i / 2 * 2) * 32),
                new Guid(8600 + i, 1, 1, new byte[8])));
        var inputs = new List<float[]>();
        for (int tick = 20; tick <= 1200 && !match.IsComplete; tick += 40)
        {
            Advance(match, tick, token);
            if (!match.IsComplete) inputs.Add(DecisionTrials.Manager<StrategyManager>(match).LastFeatures.ToArray());
        }
        Advance(match, 1200, token);
        var final = DecisionTrials.Read(match);
        return new(family, seed, faction, "reference", inputs.ToArray(), final.Outcome);
    }
}
