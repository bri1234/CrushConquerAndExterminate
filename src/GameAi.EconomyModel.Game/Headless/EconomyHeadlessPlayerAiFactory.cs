using System.Collections.Concurrent;
using System.Globalization;
using GameCoreLib.Ai;

namespace GameAi.EconomyModel.Game;

/// <summary>Creates isolated bots from temporary immutable configurations; register once before parallel matches.</summary>
public sealed class EconomyHeadlessPlayerAiFactory : IPlayerAiFactory
{
    private readonly ConcurrentDictionary<string, Configuration> _configurations = new();
    private long _nextConfiguration;
    private readonly Func<AiPlayerSetup, IGameEconomyTrainingController>? _controllers;

    /// <summary>Optionally creates the live bot's manager integration independently for every match.</summary>
    public EconomyHeadlessPlayerAiFactory(Func<AiPlayerSetup, IGameEconomyTrainingController>? controllers = null,
        string id = "neural-economy-training")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
        _controllers = controllers;
    }

    /// <summary>Gets the registered economic training bot identifier.</summary>
    public string Id { get; }

    /// <inheritdoc/>
    public string DisplayName => "Shared neural economy training";

    /// <summary>Adds one temporary match configuration without mutating the global AI catalog.</summary>
    public string Add(EconomyDefinitions definitions, EconomyHeadlessEpisode episode, NeuralEconomyModel? model,
        List<EconomyImitationSample>? demonstrations, Func<AiPlayerSetup, IEconomyHeadlessPlayerAi>? playerFactory = null,
        List<EconomyImitationSample>? corrections = null)
    {
        string id = Interlocked.Increment(ref _nextConfiguration).ToString(CultureInfo.InvariantCulture);
        _configurations[id] = new(definitions, episode, model, demonstrations, playerFactory, corrections);
        return id;
    }

    /// <summary>Releases a configuration after synchronous match creation or a failed attempt.</summary>
    public void Remove(string id) => _configurations.TryRemove(id, out _);

    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        if (configurationId is null || !_configurations.TryGetValue(configurationId, out var configuration))
        {
            throw new ArgumentException("Unknown headless economy configuration.", nameof(configurationId));
        }
        return configuration.PlayerFactory?.Invoke(setup) ?? new EconomyHeadlessPlayerAi(setup, configuration.Definitions, configuration.Episode,
            configuration.Model, configuration.Demonstrations, _controllers?.Invoke(setup), configuration.Corrections);
    }

    /// <summary>Immutable factory inputs; the optional demonstration sink belongs to just one match.</summary>
    private sealed record Configuration(EconomyDefinitions Definitions, EconomyHeadlessEpisode Episode,
        NeuralEconomyModel? Model, List<EconomyImitationSample>? Demonstrations,
        Func<AiPlayerSetup, IEconomyHeadlessPlayerAi>? PlayerFactory, List<EconomyImitationSample>? Corrections);
}
