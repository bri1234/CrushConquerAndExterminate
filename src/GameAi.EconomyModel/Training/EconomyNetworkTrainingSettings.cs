namespace GameAi.EconomyModel;

/// <summary>CPU training controls; all randomness is generated serially from Seed before parallel evaluation.</summary>
public sealed record EconomyNetworkTrainingSettings
{
    public int Seed { get; init; } = 1729;
    public int HiddenUnits { get; init; } = 16;
    public int Epochs { get; init; } = 30;
    public double LearningRate { get; init; } = 0.02;
    public int Generations { get; init; } = 8;
    public int Population { get; init; } = 8;
    public double MutationScale { get; init; } = 0.08;
    public int Workers { get; init; } = 4;
    /// <summary>Collects matched-observation teacher corrections on training-only neural trajectories before mutation.</summary>
    public int CorrectionPasses { get; init; }
    /// <summary>Balances teacher action groups within each headless training episode at the same sample count.</summary>
    public bool BalanceActions { get; init; }
    /// <summary>Resamples actor disagreements at four times the weight within each correction episode.</summary>
    public bool FocusCorrections { get; init; }
    /// <summary>Uses the equal-width ablation with upgrade-context inputs zeroed during fitting and inference.</summary>
    public bool MaskUpgradeContext { get; init; }

    /// <summary>Rejects unusable or nonfinite learning controls before any episodes execute.</summary>
    public void Validate()
    {
        if (HiddenUnits is < 1 or > NeuralEconomyModel.MaximumHiddenUnits || Epochs < 1 || Generations < 0 || Population < 1 || Workers < 1 ||
            CorrectionPasses is < 0 or > 8 || BalanceActions && FocusCorrections ||
            !double.IsFinite(LearningRate) || LearningRate is <= 0 or > 1 ||
            !double.IsFinite(MutationScale) || MutationScale is <= 0 or > 1)
        {
            throw new ArgumentException("Invalid neural economy training settings.");
        }
    }
}

/// <summary>Named progress from imitation, optimization or validation checkpoint selection.</summary>
public sealed record EconomyTrainingProgress(string Phase, int Iteration, double Value);

/// <summary>Selected weights, initial imitation checkpoint and training diagnostics.</summary>
public sealed record EconomyNetworkTrainingResult(NeuralEconomyModel Model, NeuralEconomyModel ImitationModel,
    int Samples, double InitialLoss, double FinalLoss, double TrainingFitness, IReadOnlyList<EconomyTrainingProgress> Progress)
{
    /// <summary>Gets actual demonstration and optimization rollouts when recorded by a real-game trainer.</summary>
    public int TrainingMatches { get; init; }

    /// <summary>Gets actual validation-selection rollouts, which exclude untouched final tests.</summary>
    public int ValidationMatches { get; init; }

    /// <summary>Reports eligibility under an explicit validation screen; null means no screen was supplied.</summary>
    public bool? ValidationAccepted { get; init; }
}
