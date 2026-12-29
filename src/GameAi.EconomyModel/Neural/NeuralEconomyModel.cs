using System.Text.Json;

namespace GameAi.EconomyModel;

/// <summary>Immutable, shareable weights with strict encoder and candidate compatibility metadata.</summary>
public sealed class NeuralEconomyModel
{
    public const string Schema = "neural-economy-1";
    /// <summary>Bounds supported widths while allowing controlled capacity comparisons on CPU hardware.</summary>
    public const int MaximumHiddenUnits = 1024;
    private readonly double[] _weights;

    /// <summary>Gets the supported observation width; archived models retain their original feature semantics.</summary>
    public int FeatureCount { get; }

    /// <summary>Identifies the equal-width ablation that zeros only the three upgrade-context inputs.</summary>
    public bool MaskUpgradeContext { get; }

    /// <summary>Gets whether this model is the archived baseline rather than a newly trained policy.</summary>
    public bool IsLegacy => FeatureCount == EconomyFeatureEncoder.LegacyCount;

    /// <summary>Gets the exact input semantics associated with these weights, including frozen comparison models.</summary>
    public string EncoderSchema => FeatureCount switch
    {
        EconomyFeatureEncoder.LegacyCount => "economy-features-1",
        EconomyFeatureEncoder.PreviousCount => "economy-features-2",
        EconomyFeatureEncoder.SchedulingCount => "economy-features-3",
        _ => MaskUpgradeContext ? "economy-features-4-ablated" : EconomyFeatureEncoder.Schema,
    };

    public int HiddenUnits { get; }
    public int Seed { get; }
    public int ParameterCount => _weights.Length;

    /// <summary>Detaches and validates dimensions and bounded finite weights.</summary>
    public NeuralEconomyModel(int hiddenUnits, IEnumerable<double> weights, int seed, int featureCount = EconomyFeatureEncoder.Count, bool maskUpgradeContext = false)
    {
        if (hiddenUnits is < 1 or > MaximumHiddenUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(hiddenUnits));
        }
        if (featureCount is not (EconomyFeatureEncoder.Count or EconomyFeatureEncoder.SchedulingCount or EconomyFeatureEncoder.PreviousCount or EconomyFeatureEncoder.LegacyCount))
        {
            throw new ArgumentOutOfRangeException(nameof(featureCount));
        }
        if (maskUpgradeContext && featureCount != EconomyFeatureEncoder.Count)
        {
            throw new ArgumentException("Only the current encoder supports upgrade-context ablation.", nameof(maskUpgradeContext));
        }
        FeatureCount = featureCount;
        MaskUpgradeContext = maskUpgradeContext;
        _weights = weights.ToArray();
        if (_weights.Length != EconomyNetwork.WeightCount(hiddenUnits, featureCount) || _weights.Any(weight => !double.IsFinite(weight) || Math.Abs(weight) > 100))
        {
            throw new ArgumentException("Invalid network weights.");
        }
        HiddenUnits = hiddenUnits;
        Seed = seed;
    }

    /// <summary>Scores one finite, versioned feature vector without mutable inference buffers.</summary>
    public double Score(ReadOnlySpan<double> features)
    {
        if (features.Length != FeatureCount)
        {
            throw new ArgumentException("Feature dimensions do not match the encoder.", nameof(features));
        }
        foreach (double value in features)
        {
            if (!double.IsFinite(value) || value is < -1 or > 1)
            {
                throw new ArgumentException("Features must be finite and normalized.", nameof(features));
            }
        }
        if (MaskUpgradeContext)
        {
            Span<double> masked = stackalloc double[EconomyFeatureEncoder.Count];
            features.CopyTo(masked);
            masked[EconomyFeatureEncoder.SchedulingCount..].Clear();
            return EconomyNetwork.Score(_weights, HiddenUnits, masked, []);
        }
        return EconomyNetwork.Score(_weights, HiddenUnits, features, []);
    }

    /// <summary>Copies parameters for a trainer without exposing model storage.</summary>
    public double[] CopyWeights() => (double[])_weights.Clone();

    /// <summary>Writes a complete model; the caller controls path creation and checkpoint replacement.</summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new ModelData
    {
        Format = Schema, Encoder = EncoderSchema,
        Candidates = IsLegacy ? "economy-candidates-1" : EconomyActionCandidates.Schema,
        HiddenUnits = HiddenUnits, Seed = Seed, Weights = _weights,
    }, new JsonSerializerOptions { WriteIndented = true }));

    /// <summary>Loads only the exact supported schemas and validates all numeric metadata.</summary>
    public static NeuralEconomyModel Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    /// <summary>Loads an embedded or external model without taking ownership of the supplied stream.</summary>
    public static NeuralEconomyModel Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var data = JsonSerializer.Deserialize<ModelData>(stream) ?? throw new InvalidDataException("Missing model data.");
        bool legacy = data.Encoder == "economy-features-1" && data.Candidates == "economy-candidates-1";
        bool previous = data.Encoder == "economy-features-2" && data.Candidates == EconomyActionCandidates.Schema;
        bool scheduling = data.Encoder == "economy-features-3" && data.Candidates == EconomyActionCandidates.Schema;
        bool masked = data.Encoder == "economy-features-4-ablated" && data.Candidates == EconomyActionCandidates.Schema;
        bool current = data.Encoder == EconomyFeatureEncoder.Schema && data.Candidates == EconomyActionCandidates.Schema;
        if (data.Format != Schema || !(legacy || previous || scheduling || masked || current) ||
            data.Weights is null)
        {
            throw new InvalidDataException("Incompatible or incomplete neural economy model.");
        }
        return new(data.HiddenUnits, data.Weights, data.Seed,
            legacy ? EconomyFeatureEncoder.LegacyCount : previous ? EconomyFeatureEncoder.PreviousCount :
                scheduling ? EconomyFeatureEncoder.SchedulingCount : EconomyFeatureEncoder.Count, masked);
    }

    /// <summary>Serialization envelope, separate from immutable inference storage.</summary>
    private sealed class ModelData
    {
        public string? Format { get; set; }
        public string? Encoder { get; set; }
        public string? Candidates { get; set; }
        public int HiddenUnits { get; set; }
        public int Seed { get; set; }
        public double[]? Weights { get; set; }
    }
}
