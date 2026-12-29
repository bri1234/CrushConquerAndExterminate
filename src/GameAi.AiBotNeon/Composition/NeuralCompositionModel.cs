using System.Text.Json;
using System.Text.Json.Serialization;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Composition;

/// <summary>Immutable composition weights with strict feature and weight validation.</summary>
public sealed class NeuralCompositionModel
{
    public const string Schema = "neon-composition-model-1";
    public const string Encoder = "neon-composition-features-2";
    public const int FeatureCount = 74;
    private readonly double[] _weights;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public int HiddenUnits { get; }
    public int Seed { get; }
    /// <summary>Enables the additional vehicle formation only for checkpoints trained with that option.</summary>
    public bool Motorized { get; }
    public int ParameterCount => _weights.Length;

    /// <summary>Copies finite, bounded weights.</summary>
    public NeuralCompositionModel(int hiddenUnits, IEnumerable<double> weights, int seed, bool motorized = false)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (hiddenUnits is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(hiddenUnits));
        _weights = weights.ToArray();
        if (_weights.Length != DenseRankingNetwork.WeightCount(hiddenUnits, FeatureCount) ||
            _weights.Any(value => !double.IsFinite(value) || Math.Abs(value) > 100))
            throw new ArgumentException("Invalid composition weights.");
        HiddenUnits = hiddenUnits;
        Seed = seed;
        Motorized = motorized;
    }

    /// <summary>Scores a candidate without shared mutable inference buffers.</summary>
    public double Score(double[] features)
    {
        if (features.Length != FeatureCount || features.Any(value => !double.IsFinite(value) || value is < -1 or > 1))
            throw new ArgumentException("Invalid composition features.", nameof(features));
        return DenseRankingNetwork.Score(_weights, HiddenUnits, features, []);
    }

    /// <summary>Returns detached training parameters.</summary>
    public double[] CopyWeights() => (double[])_weights.Clone();

    /// <summary>Writes the complete checkpoint including its observation contract.</summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new ModelData
    { Format = Schema, Features = Encoder, HiddenUnits = HiddenUnits, Seed = Seed, Weights = _weights, Motorized = Motorized }, Json));

    /// <summary>Loads and validates a checkpoint from a file.</summary>
    public static NeuralCompositionModel Load(string path)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream);
    }

    /// <summary>Loads a checkpoint without taking ownership of the stream.</summary>
    public static NeuralCompositionModel Load(Stream stream)
    {
        var data = JsonSerializer.Deserialize<ModelData>(stream, Json) ?? throw new InvalidDataException("Missing composition model.");
        if (data.Format != Schema || data.Features is not (Encoder or "neon-composition-features-1") || data.Weights is null)
            throw new InvalidDataException("Incompatible composition model.");
        if (data.Features == "neon-composition-features-1")
            data.Weights = ExtendLegacyInputs(data.HiddenUnits, data.Weights);
        return new(data.HiddenUnits, data.Weights, data.Seed, data.Motorized);
    }

    /// <summary>Initializes added capability inputs to zero when continuing training from a frozen NN4 checkpoint.</summary>
    private static double[] ExtendLegacyInputs(int hidden, double[] weights)
    {
        if (hidden is < 1 or > 256 || weights.Length != DenseRankingNetwork.WeightCount(hidden, 64))
            throw new InvalidDataException("Invalid legacy composition dimensions.");
        var expanded = new double[DenseRankingNetwork.WeightCount(hidden, FeatureCount)];
        for (int unit = 0; unit < hidden; unit++)
        {
            Array.Copy(weights, unit * 65, expanded, unit * (FeatureCount + 1), 64);
            expanded[unit * (FeatureCount + 1) + FeatureCount] = weights[unit * 65 + 64];
            expanded[hidden * (FeatureCount + 1) + unit] = weights[hidden * 65 + unit];
        }
        return expanded;
    }

    /// <summary>Strict serialized model fields, independent of immutable inference storage.</summary>
    private sealed class ModelData
    {
        public string? Format { get; set; }
        public string? Features { get; set; }
        public int HiddenUnits { get; set; }
        public int Seed { get; set; }
        public double[]? Weights { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Motorized { get; set; }
    }
}
