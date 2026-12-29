using GameAi.BuildOrder;
using GameAi.EconomyModel;

namespace GameAi.BuildPlanner;

/// <summary>Selects one fixed build order by name or randomly from presets valid for a scenario.</summary>
public sealed class StrategyBuildOrderPlanner
{
    private readonly IReadOnlyList<StrategyBuildPlan> _available;

    /// <summary>
    /// Normalizes the supplied presets for the scenario. Without a list, the six built-in openings
    /// are used. An unavailable preset stays in the list for a descriptive explicit-selection error.
    /// </summary>
    public StrategyBuildOrderPlanner(EconomyDefinitions definitions, EconomyScenario scenario,
        IReadOnlyList<StrategyBuildOrderPreset>? presets = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(scenario);
        scenario.Validate(definitions);
        var catalog = BuildOrderEconomyPolicy.Catalog(definitions, scenario.MaximumTechnologyLevel);
        var initial = BuildOrderEconomyPolicy.InitialState(scenario);
        var source = presets ?? StrategyBuildOrderPresets.Create(catalog);
        if (source.Count == 0 || source.Any(preset => preset is null || string.IsNullOrWhiteSpace(preset.Id) ||
            preset.Strategy is null || preset.MinimumTechnologyLevel < 0 || preset.MinimumOilSources < 0))
        {
            throw new ArgumentException("Presets need a name, an order and nonnegative limits.", nameof(presets));
        }
        if (source.Select(preset => preset.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != source.Count)
        {
            throw new ArgumentException("Preset names must be unique.", nameof(presets));
        }

        var available = new List<StrategyBuildPlan>();
        var unavailable = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        int oilSources = scenario.Sources.Count(oil => oil.Oil > 0);
        foreach (var preset in source)
        {
            string? reason = UnavailableReason(preset, catalog, initial, scenario.MaximumTechnologyLevel, oilSources);
            if (reason is not null)
            {
                unavailable.Add(preset.Id, reason);
                continue;
            }

            var normalized = BuildOrderNormalizer.Normalize(preset.Strategy, catalog, initial);
            available.Add(new StrategyBuildPlan(preset.Id, normalized));
        }

        _available = available.AsReadOnly();
        Unavailable = unavailable;
    }

    /// <summary>Names of the presets that can be chosen in this scenario, in list order.</summary>
    public IReadOnlyList<string> AvailablePresetIds => _available.Select(plan => plan.PresetId).ToArray();

    /// <summary>Reasons why configured presets cannot be chosen in this scenario.</summary>
    public IReadOnlyDictionary<string, string> Unavailable
    {
        get;
    }

    /// <summary>
    /// Selects a named preset, or one available preset uniformly at random. A seed makes random
    /// selection reproducible for the same ordered preset list and scenario.
    /// </summary>
    public StrategyBuildPlan Plan(string? presetId = null, int? seed = null)
    {
        if (presetId is not null)
        {
            var selected = _available.FirstOrDefault(plan => string.Equals(plan.PresetId, presetId, StringComparison.OrdinalIgnoreCase));
            if (selected is not null)
            {
                return selected;
            }

            if (Unavailable.TryGetValue(presetId, out string? reason))
            {
                throw new InvalidOperationException($"Preset {presetId} is unavailable: {reason}");
            }

            throw new ArgumentException($"Unknown build-order preset: {presetId}.", nameof(presetId));
        }

        if (_available.Count == 0)
        {
            throw new InvalidOperationException("No build-order preset is available for this scenario.");
        }

        int index = seed is int value ? new Random(value).Next(_available.Count) : Random.Shared.Next(_available.Count);
        return _available[index];
    }

    /// <summary>Checks the preset's scenario conditions and whether normalization would discard an unreachable step.</summary>
    private static string? UnavailableReason(StrategyBuildOrderPreset preset, BuildOrderCatalog catalog,
        BuildOrderInitialState initial, int technologyLevel, int oilSources)
    {
        if (technologyLevel < preset.MinimumTechnologyLevel)
        {
            return $"technology level {preset.MinimumTechnologyLevel} is required.";
        }
        if (oilSources < preset.MinimumOilSources)
        {
            return $"{preset.MinimumOilSources} oil sources with remaining oil are required.";
        }

        var unreachable = BuildOrderValidator.Validate(preset.Strategy, catalog, initial).Diagnostics
            .FirstOrDefault(diagnostic => diagnostic.Kind == BuildOrderDiagnosticKind.Unreachable);
        return unreachable?.Message;
    }
}
