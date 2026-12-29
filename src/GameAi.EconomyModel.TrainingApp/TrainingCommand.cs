using GameAi.EconomyModel.TrainingApp.Combat;
using GameAi.EconomyModel.TrainingApp.Composition;
using GameAi.EconomyModel.TrainingApp.Exploration;
using GameAi.EconomyModel.TrainingApp.FullGame;
using GameAi.EconomyModel.TrainingApp.Placement;
using GameAi.EconomyModel.TrainingApp.Strategy;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Pairs the usage of one training command with its existing option parser and handler.</summary>
internal sealed record TrainingCommand(string Name, string Usage, Action<string[], CancellationToken> Handler)
{
    /// <summary>Commands in the order displayed by the console help.</summary>
    internal static IReadOnlyList<TrainingCommand> All { get; } =
    [
        new("neon-encounter-fit", "--output DIR --data DIR [--prior FILE] [--seconds N]",
            Learning.EncounterStudy.Run),
        new("neon-sequence-fit", "--output DIR --data DIR [--seconds N]",
            Learning.SequenceStudy.Run),
        new("neon-field", "--output DIR [--bundle FILE] [--seconds N]",
            Learning.FieldStudy.Run),
        new("neon-outcomes", "--output DIR [--seconds N]",
            Learning.OutcomeStudy.Run),
        new("neon-field-report", "--reference DIR --data DIR --output DIR",
            (args, _) => Learning.FieldStudy.Report(args)),
        new("neon-campaign", "--output DIR --bundle FILE [--mode standard|motorized] [--seconds N]",
            Learning.CampaignStudy.Run),
        new("neon-forces", "--output DIR --bundle FILE [--seconds N]",
            Learning.ForceReview.Run),
        new("neon-stalls", "--output DIR --bundle FILE [--mode full|contact] [--seconds N]",
            Learning.StallReview.Run),
        new("neon-campaign-review", "--output DIR --bundle FILE [--seconds N]",
            Learning.CampaignReview.Run),
        new("neon-campaign-export", "--output DIR --recipe FILE",
            Learning.CampaignRecipe.Run),
        new("neon-sequences", "--output DIR [--count N] [--seconds N]",
            Learning.SequenceStore.Run),
        new("neon-encounters", "--output DIR [--count N] [--seconds N]",
            Learning.EncounterStore.Run),
        new("neon-experience", "--output DIR [--batch N] [--bundle FILE] [--seconds N]",
            Learning.ExperienceStore.Run),
        new("neon-trends", "--output DIR --data STORE [--seconds N]",
            Learning.TrendStudy.Run),
        new("neon-combat-fit", "--output DIR --data STORE --value FILE --bundle FILE [--seconds N]",
            Learning.CombatStudy.Run),
        new("neon-generation", "--output DIR [--generations N] [--encounters DIR] [--pause-after N] [--previous FILE] [--seconds N]",
            Learning.Generation.Run),
        new("neon-memory", "--output DIR [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-specialists", "--output DIR [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-missions", "--output DIR [--kind oil|raid|transport] [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-report", "--data DIR --output DIR",
            (args, _) => Learning.LeagueReport.Run(args)),
        new("neon-league", "--bundle FILE --output DIR [--mode screen|explore|train|fixed|extension|barrier|final] [--seconds N] [--previous FILE] [--reuse DIR] [--workers N]",
            Learning.NeonLeague.Run),
        new("neon-collect", "--output DIR [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-value", "--output DIR --data DIR [--games FILE] [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-continue", "--output DIR --data DIR --value FILE [--model FILE] [--replay true|false] [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-objectives", "--output DIR --value FILE [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-benchmark", "--output DIR [--seconds N]",
            Learning.NeonExperiment.Run),
        new("neon-widen", "--output DIR",
            Widen),
        new("release-evaluate", "--output DIR",
            ReleaseEvaluationCommand.Run),
        new("release-profile", "[SEED] --output DIR",
            ReleaseEvaluationCommand.Run),
        new("release-development", "--output DIR",
            ReleaseEvaluationCommand.Run),
        new("release-diagnose", "DEVELOPMENT_SEED --output DIR",
            ReleaseEvaluationCommand.Run),
        new("full-game-train", "--config FILE --bundle FILE --output DIR",
            FullGameTrainingCommand.Run),
        new("full-game-evaluate", "--config FILE --bundle FILE --output DIR [--split training/validation/final-test] [--case Faction/opponent] [--record true/false]",
            FullGameTrainingCommand.Run),
        new("placement-train", "--config FILE --bundle FILE --output DIR",
            PlacementTrainingCommand.Run),
        new("placement-evaluate", "--config FILE --bundle FILE --model FILE --output DIR [--split development/final-test]",
            PlacementTrainingCommand.Run),
        new("exploration-train", "--config FILE --bundle FILE --output DIR",
            ExplorationTrainingCommand.Run),
        new("exploration-evaluate", "--config FILE --bundle FILE --model FILE --output DIR [--split development/final-test]",
            ExplorationTrainingCommand.Run),
        new("composition-train", "--config FILE --bundle FILE --output DIR",
            CompositionTrainingCommand.Run),
        new("composition-evaluate", "--config FILE --bundle FILE --model FILE --output DIR [--split development/final-test]",
            CompositionTrainingCommand.Run),
        new("combat-train", "--config FILE --bundle FILE --output DIR",
            CombatTrainingCommand.Run),
        new("combat-evaluate", "--config FILE --bundle FILE --model FILE --output DIR [--split development/final-test]",
            CombatTrainingCommand.Run),
        new("neon-strategy-economy-repair", "--strategy-config FILE --economy-config FILE --model FILE --output DIR",
            StrategyEconomyRepairCommand.Run),
        new("strategy-correct", "--config FILE --model FILE --economy-model FILE --previous-run DIR --output DIR",
            StrategyCorrectionCommand.Run),
        new("headless-output-calibrate", "--config FILE --model FILE --examples FILE --output DIR",
            HeadlessOutputCalibrationCommand.Run),
        new("headless-finetune", "--config FILE --model FILE --counterexample FILE --output DIR",
            HeadlessFineTuningCommand.Run),
        new("headless-stress-screen", "--config FILE --models DIR --output DIR",
            HeadlessStressScreenCommand.Run),
        new("headless-recover", "--experiment DIR --output DIR",
            HeadlessOptimizationRecoveryCommand.Run),
        new("headless-calibrate", "--config FILE --model FILE --output DIR",
            HeadlessMutationCalibrationCommand.Run),
        new("headless-optimize", "--config FILE --model FILE --output DIR [--anchors FILE]",
            HeadlessOptimizationCommand.Run),
        new("neon-economy-intervene", "--experiment DIR --model FILE --output DIR",
            NeonEconomyInterventionCommand.Run),
        new("neon-economy-diagnose", "--experiment DIR --model FILE --output DIR",
            NeonEconomyDiagnosisCommand.Run),
        new("neon-economy-replay", "--experiment DIR --output DIR",
            NeonEconomyReplayCommand.Run),
        new("neon-baseline", "--output DIR [--reference-economy]",
            NeonBaselineCommand.Run),
        new("train", "--output DIR [--config FILE]",
            Program.Run),
        new("evaluate", "--model FILE --output DIR [--config FILE]",
            Program.Run),
        new("headless-train", "--output DIR [--config FILE] [--baseline FILE] [--split all/development]",
            HeadlessTrainingCommand.Run),
        new("headless-evaluate", "--model FILE --output DIR [--config FILE] [--baseline FILE] [--split all/training/validation/final-test/development]",
            HeadlessTrainingCommand.Run),
        new("headless-reference", "--output DIR [--config FILE] [--split all/training/validation/final-test/development]",
            HeadlessTrainingCommand.Run),
        new("headless-benchmark", "--output DIR [--config FILE]",
            HeadlessTrainingCommand.Run),
        new("strategy-train", "--output DIR [--config FILE] [--economy-model FILE]",
            StrategyTrainingCommand.Run),
        new("strategy-evaluate", "--model FILE --output DIR [--config FILE] [--economy-model FILE] [--split all/final-test]",
            StrategyTrainingCommand.Run),
    ];

    /// <summary>Writes the same commands that dispatch recognizes.</summary>
    internal static void WriteHelp(TextWriter output)
    {
        foreach (TrainingCommand command in All)
        {
            output.WriteLine($"{command.Name} {command.Usage}");
        }

        output.WriteLine("Output directories must be new or empty.");
    }

    /// <summary>Uses the more specific command before falling back to each family's validation.</summary>
    internal static Action<string[], CancellationToken> Resolve(string name)
    {
        foreach (TrainingCommand command in All)
        {
            if (command.Name == name)
            {
                return command.Handler;
            }
        }

        if (name.StartsWith("strategy-", StringComparison.Ordinal)) return StrategyTrainingCommand.Run;
        if (name.StartsWith("headless-", StringComparison.Ordinal)) return HeadlessTrainingCommand.Run;
        return Program.Run;
    }

    /// <summary>Dispatches a nonempty argument list after checking for early cancellation.</summary>
    internal static void Execute(string[] args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Resolve(args[0])(args, token);
    }

    /// <summary>Creates the widened model artifacts.</summary>
    private static void Widen(string[] args, CancellationToken token)
    {
        var options = TrainingArguments.ParseRequired(args, "--output");
        NeonWideModels.Create(options["--output"]);
    }
}
