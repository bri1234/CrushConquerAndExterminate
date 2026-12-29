using System.Text.Json;
using System.Text.Json.Serialization;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Immutable group-action weights with strict feature and weight validation.</summary>
public sealed class NeuralCombatModel
{
    public const string Schema = "neon-combat-model-1";
    public const string Encoder = "neon-combat-features-2";
    private const string ArchivedEncoder = "neon-combat-features-1";
    private const int ArchivedFeatureCount = 29;
    public const int FeatureCount = CombatFeatures.Count;
    private readonly double[] _weights;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public int HiddenUnits { get; }
    /// <summary>Gets the checkpoint's declared input width; archived checkpoints retain their original prefix semantics.</summary>
    public int InputCount { get; }
    public int Seed { get; }
    public int ParameterCount => _weights.Length;

    /// <summary>Copies finite, bounded weights.</summary>
    public NeuralCombatModel(int hiddenUnits, IEnumerable<double> weights, int seed)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (hiddenUnits is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(hiddenUnits));
        _weights = weights.ToArray();
        InputCount = _weights.Length == DenseRankingNetwork.WeightCount(hiddenUnits, ArchivedFeatureCount)
            ? ArchivedFeatureCount : FeatureCount;
        if (_weights.Length != DenseRankingNetwork.WeightCount(hiddenUnits, InputCount) ||
            _weights.Any(value => !double.IsFinite(value) || Math.Abs(value) > 100))
            throw new ArgumentException("Invalid combat weights.");
        HiddenUnits = hiddenUnits;
        Seed = seed;
    }

    /// <summary>Scores a candidate without shared mutable inference buffers.</summary>
    public double Score(double[] features)
    {
        if (features.Length != FeatureCount || features.Any(value => !double.IsFinite(value) || value is < -1 or > 1))
            throw new ArgumentException("Invalid combat features.", nameof(features));
        return DenseRankingNetwork.Score(_weights, HiddenUnits, features.AsSpan(0, InputCount), []);
    }

    /// <summary>Returns detached training parameters.</summary>
    public double[] CopyWeights() => (double[])_weights.Clone();

    /// <summary>Writes the complete checkpoint including its observation contract.</summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new ModelData
    { Format = Schema, Features = InputCount == FeatureCount ? Encoder : ArchivedEncoder, HiddenUnits = HiddenUnits, Seed = Seed, Weights = _weights }, Json));

    /// <summary>Loads and validates a checkpoint from a file.</summary>
    public static NeuralCombatModel Load(string path)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream);
    }

    /// <summary>Loads a checkpoint without taking ownership of the stream.</summary>
    public static NeuralCombatModel Load(Stream stream)
    {
        var data = JsonSerializer.Deserialize<ModelData>(stream, Json) ?? throw new InvalidDataException("Missing combat model.");
        if (data.Format != Schema || data.Features is not (Encoder or ArchivedEncoder) || data.Weights is null ||
            data.HiddenUnits is < 1 or > 256 || data.Weights.Length != DenseRankingNetwork.WeightCount(data.HiddenUnits,
                data.Features == Encoder ? FeatureCount : ArchivedFeatureCount))
            throw new InvalidDataException("Incompatible combat model.");
        return new(data.HiddenUnits, data.Weights, data.Seed);
    }

    /// <summary>Strict serialized model fields, independent of immutable inference storage.</summary>
    private sealed class ModelData
    {
        public string? Format { get; set; }
        public string? Features { get; set; }
        public int HiddenUnits { get; set; }
        public int Seed { get; set; }
        public double[]? Weights { get; set; }
    }
}
