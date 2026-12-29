namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Defines the shared inputs and development/final-test boundary of the four policy trainers.</summary>
/// <param name="Train">Whether to fit a new model instead of evaluating a frozen one.</param>
/// <param name="ConfigurationPath">The configuration to validate before running episodes.</param>
/// <param name="BundlePath">The bundle supplying the frozen companion policies.</param>
/// <param name="OutputDirectory">The new or empty experiment directory.</param>
/// <param name="ModelPath">The frozen model required for evaluation, or null when training.</param>
/// <param name="Split">The selected development or final-test partition.</param>
/// <param name="Case">An optional diagnostic case filter, restricted to development evaluation.</param>
internal sealed record PolicyTrainingOptions(bool Train, string ConfigurationPath, string BundlePath,
    string OutputDirectory, string? ModelPath, string Split, string? Case)
{
    /// <summary>Validates common policy options without opening files or creating an experiment directory.</summary>
    /// <param name="args">The policy command followed by named value options.</param>
    /// <param name="policy">The command prefix, such as combat or exploration.</param>
    /// <param name="allowCaseFilter">Whether this policy supports diagnostic case selection.</param>
    internal static PolicyTrainingOptions Parse(string[] args, string policy, bool allowCaseFilter = false)
    {
        if (args.Length == 0 || (args[0] != policy + "-train" && args[0] != policy + "-evaluate"))
        {
            throw new ArgumentException($"Use {policy}-train or {policy}-evaluate.");
        }

        string[] allowed = allowCaseFilter
            ? ["--config", "--bundle", "--output", "--model", "--split", "--case"]
            : ["--config", "--bundle", "--output", "--model", "--split"];
        var options = TrainingArguments.Parse(args, allowed, "--config", "--bundle", "--output");
        bool train = args[0] == policy + "-train";
        if (train == options.ContainsKey("--model"))
        {
            throw new ArgumentException("--model is required only for evaluation.");
        }

        string split = options.GetValueOrDefault("--split", train ? "development" : "final-test");
        if (split is not ("development" or "final-test") || train && split != "development")
        {
            throw new ArgumentException("Use --split development/final-test; training permits only development.");
        }

        if (options.ContainsKey("--case") && (train || split != "development"))
        {
            throw new ArgumentException("Case filters are diagnostic development evaluations only.");
        }

        return new PolicyTrainingOptions(train, options["--config"], options["--bundle"], options["--output"],
            options.GetValueOrDefault("--model"), split, options.GetValueOrDefault("--case"));
    }
}
