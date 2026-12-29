using GameAi.BuildOrder;

namespace GameAi.BuildPlanner;

/// <summary>
/// Assembles the build order of a <see cref="PlanCandidate"/>: the economic backbone with the defense
/// and attack packages inserted at their positions. Every building, unit and extractor step receives an
/// explicit target that counts the initial buildings and units and the tankers granted by power
/// stations, so that "20 more infantry" never counts the starting infantry. The normalizer adds the
/// prerequisites of the packages, such as the weapons building and its upgrades before a tower.
/// </summary>
internal sealed class CandidateBuilder
{
    private readonly BuildOrderCatalog _catalog;
    private readonly BuildOrderInitialState _initial;
    private readonly BuildPlannerOptions _options;

    /// <summary>Creates a builder for one catalog and initial state.</summary>
    public CandidateBuilder(BuildOrderCatalog catalog, BuildOrderInitialState initial, BuildPlannerOptions options)
    {
        _catalog = catalog;
        _initial = initial;
        _options = options;
    }

    /// <summary>Gets the number of backbone entries of a candidate, the last tower position.</summary>
    public static int BackboneLength(PlanCandidate candidate) => EconomyBackbone.Create(candidate).Count;

    /// <summary>Builds the normalized build order of a candidate.</summary>
    public BuildOrderStrategy Build(PlanCandidate candidate) =>
        BuildOrderNormalizer.Normalize(BuildRaw(candidate), _catalog, _initial);

    /// <summary>
    /// Builds the build order of a candidate before normalization. The towers are inserted into the
    /// backbone first; the attack position counts in the resulting list, so the attack package can also
    /// start between two towers.
    /// </summary>
    public BuildOrderStrategy BuildRaw(PlanCandidate candidate)
    {
        var items = EconomyBackbone.Create(candidate).ToList();
        items.InsertRange(Position(candidate.TowerPosition, items.Count), Defense(candidate));
        items.InsertRange(Position(candidate.AttackPosition, items.Count), Attack(candidate));
        return new BuildOrderStrategy(AssignTargets(items), [], _options.Credits[candidate.CreditIndex],
            _options.OrderLimits[candidate.OrderLimitIndex]);
    }

    /// <summary>Clamps a package position to the allowed positions of a list.</summary>
    private static int Position(int position, int length) => Math.Clamp(position, EconomyBackbone.FirstPackagePosition, length);

    /// <summary>Creates the tower steps of the defense package.</summary>
    private IEnumerable<PlanItem> Defense(PlanCandidate candidate) =>
        Enumerable.Repeat(new PlanItem(BuildStepKind.Building, _options.TowerRoles[candidate.TowerIndex]), candidate.TowerCount);

    /// <summary>
    /// Creates the attack package: the factories that produce the unit, then enough units to reach the
    /// package value. Existing factories count towards the number of factories.
    /// </summary>
    private IEnumerable<PlanItem> Attack(PlanCandidate candidate)
    {
        if (candidate.AttackValueLevel == 0)
        {
            yield break;
        }

        string role = _options.AttackUnitRoles[candidate.AttackUnitIndex];
        var unit = Product(role);
        string factory = _catalog.Roles.First(pair => pair.Value == unit.ProducerId).Key;
        for (int i = 0; i < candidate.AttackFactories; i++)
        {
            yield return new PlanItem(BuildStepKind.Building, factory, AtLeast: i + 1);
        }

        int value = candidate.AttackValueLevel * _options.AttackValueStep;
        yield return new PlanItem(BuildStepKind.Unit, role, Copies: (value + unit.Cost - 1) / unit.Cost);
    }

    /// <summary>
    /// Resolves the roles and gives every step an absolute target. Factory steps of the attack package
    /// only raise the number of factories to their position in the package, so they add nothing when
    /// enough factories exist.
    /// </summary>
    private List<BuildStep> AssignTargets(IEnumerable<PlanItem> items)
    {
        var counts = new Dictionary<int, int>();
        foreach (var building in _initial.Buildings)
        {
            counts[building.DefinitionId] = counts.GetValueOrDefault(building.DefinitionId) + 1;
        }

        foreach (var (id, count) in _initial.Units)
        {
            counts[id] = counts.GetValueOrDefault(id) + count;
        }

        var steps = new List<BuildStep>();
        foreach (var item in items)
        {
            var product = Product(item.Role);
            if (item.Kind == BuildStepKind.Upgrade)
            {
                steps.Add(new BuildStep(BuildStepKind.Upgrade, product.Id, item.ToLevel, item.Buildings));
                continue;
            }

            int count = counts.GetValueOrDefault(product.Id);
            int target = item.AtLeast > 0 ? Math.Max(count, item.AtLeast) : count + item.Copies;
            counts[product.Id] = target;
            if (product.GrantedUnitId is int granted)
            {
                counts[granted] = counts.GetValueOrDefault(granted) + target - count;
            }

            steps.Add(new BuildStep(item.Kind, product.Id, target));
        }

        return steps;
    }

    /// <summary>Resolves a role to its product.</summary>
    private BuildOrderProduct Product(string role) => _catalog.Roles.TryGetValue(role, out int id)
        ? _catalog.Products[id]
        : throw new ArgumentException($"The catalog has no product for the role {role}.");
}
