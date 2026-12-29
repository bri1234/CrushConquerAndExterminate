using System.Text.Json;
using System.Text.Json.Serialization;
using GameAi.EconomyModel;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Immutable exploration weights with strict feature and weight validation.</summary>
public sealed class NeuralExplorationModel
{
    public const string Schema = "neon-exploration-model-1";
    public const string Encoder = "neon-exploration-features-1";
    public const int FeatureCount = 20;
    private readonly double[] _weights;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public int HiddenUnits { get; }
    public int Seed { get; }
    public int ParameterCount => _weights.Length;

    /// <summary>Copies finite, bounded weights.</summary>
    public NeuralExplorationModel(int hiddenUnits, IEnumerable<double> weights, int seed)
    {
        ArgumentNullException.ThrowIfNull(weights);
        if (hiddenUnits is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(hiddenUnits));
        _weights = weights.ToArray();
        if (_weights.Length != DenseRankingNetwork.WeightCount(hiddenUnits, FeatureCount) ||
            _weights.Any(value => !double.IsFinite(value) || Math.Abs(value) > 100))
            throw new ArgumentException("Invalid exploration weights.");
        HiddenUnits = hiddenUnits;
        Seed = seed;
    }

    /// <summary>Scores a candidate without shared mutable inference buffers.</summary>
    public double Score(double[] features)
    {
        if (features.Length != FeatureCount || features.Any(value => !double.IsFinite(value) || value is < -1 or > 1))
            throw new ArgumentException("Invalid exploration features.", nameof(features));
        return DenseRankingNetwork.Score(_weights, HiddenUnits, features, []);
    }

    /// <summary>Returns detached training parameters.</summary>
    public double[] CopyWeights() => (double[])_weights.Clone();

    /// <summary>Writes the complete checkpoint including its observation contract.</summary>
    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new ModelData
    { Format = Schema, Features = Encoder, HiddenUnits = HiddenUnits, Seed = Seed, Weights = _weights }, Json));

    /// <summary>Loads and validates a checkpoint from a file.</summary>
    public static NeuralExplorationModel Load(string path)
    {
        using Stream stream = File.OpenRead(path);
        return Load(stream);
    }

    /// <summary>Loads a checkpoint without taking ownership of the stream.</summary>
    public static NeuralExplorationModel Load(Stream stream)
    {
        var data = JsonSerializer.Deserialize<ModelData>(stream, Json) ?? throw new InvalidDataException("Missing exploration model.");
        if (data.Format != Schema || data.Features != Encoder || data.Weights is null)
            throw new InvalidDataException("Incompatible exploration model.");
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
