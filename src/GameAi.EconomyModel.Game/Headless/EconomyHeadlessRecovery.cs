using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;

namespace GameAi.EconomyModel.Game;

/// <summary>Records actual intervention targets and useful effects after their replacement.</summary>
public sealed record EconomyHeadlessLossResult(EconomyHeadlessDisruption Disruption, IReadOnlyList<Guid> DestroyedIds,
    int? ReplacementTick, long IncomeAtReplacement, long IncomeAfterReplacement, int NewUnitsAfterReplacement);

/// <summary>Records natural source exhaustion and deliveries after another source became operational.</summary>
public sealed record EconomyHeadlessDepletionResult(int? DepletionTick, int? RestorationTick,
    long IncomeAtRestoration, long IncomeAfterRestoration)
{
    /// <summary>Gets oil actually loaded from a source brought online after exhaustion.</summary>
    public int FreshOilLoaded { get; init; }
    /// <summary>Gets oil from those loads subsequently unloaded at an operational station.</summary>
    public int FreshOilDelivered { get; init; }
}

/// <summary>Measures recovery using authoritative entities; no future intervention data enters player observations.</summary>
internal sealed class EconomyHeadlessRecovery
{
    private readonly List<Loss> _losses = [];
    private readonly HashSet<Guid> _depletedSources = [];
    private int? _depletionTick;
    private int? _restorationTick;
    private long _incomeAtRestoration;
    private readonly Dictionary<Guid, (int Content, int Fresh)> _tankerLoads = [];
    private int _freshOilLoaded;
    private int _freshOilDelivered;

    /// <summary>Records the exact living targets removed at a scripted tick.</summary>
    internal void Add(EconomyHeadlessDisruption disruption, DamageableEntity[] targets, EconomyProduct product, IEnumerable<Guid> existingIds)
    {
        _losses.Add(new(disruption, targets.Select(target => target.Id).ToArray(), product, existingIds.ToHashSet()));
    }

    /// <summary>Recognizes completed replacement assets and later income/output on every simulation tick.</summary>
    internal void Observe(HeadlessMatch match, EconomyDefinitions definitions)
    {
        var player = match.State.Production.Players[1];
        var buildings = match.State.Map.Entities.OfType<Building>().Where(building => building.OwnerId == 1 &&
            !building.IsDestroyed && building.State == StructureState.Operational).ToArray();
        var units = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1 && !unit.IsDestroyed).ToArray();
        foreach (var loss in _losses.Where(loss => loss.ReplacementTick is null && loss.DestroyedIds.Length == loss.Disruption.Count))
        {
            int definition = loss.Product.GameDefinitionId == 0 ? loss.Product.Id : loss.Product.GameDefinitionId;
            bool replaced = loss.Product.IsBuilding
                ? buildings.Count(building => building.DefinitionId == definition && !loss.ExistingIds.Contains(building.Id)) >= loss.Disruption.Count
                : units.Count(unit => unit.DefinitionId == definition && !loss.ExistingIds.Contains(unit.Id)) >= loss.Disruption.Count;
            if (replaced)
            {
                loss.ReplacementTick = match.CurrentTick;
                loss.IncomeAtReplacement = player.EarnedResources;
                loss.UnitsAtReplacement = units.Select(unit => unit.Id).ToHashSet();
            }
        }
        foreach (var extractor in buildings.Where(building => definitions.Products.TryGetValue(building.DefinitionId, out var product) && product.IsExtractor))
        {
            var source = match.State.Map.Entities.OfType<OilPatch>().FirstOrDefault(source => source.OccupyingExtractorId == extractor.Id);
            if (source is null)
            {
                continue;
            }
            if (extractor.OilContent == 0)
            {
                _depletionTick ??= match.CurrentTick;
                _depletedSources.Add(source.Id);
            }
            else if (_depletionTick is not null && _restorationTick is null && !_depletedSources.Contains(source.Id))
            {
                _restorationTick = match.CurrentTick;
                _incomeAtRestoration = player.EarnedResources;
            }
        }
        foreach (var tanker in units.OfType<Vehicle>().Where(unit => unit.IsTanker))
        {
            var previous = _tankerLoads.GetValueOrDefault(tanker.Id);
            int fresh = previous.Fresh;
            if (_restorationTick is not null && tanker.TankContent > previous.Content &&
                tanker.AutomaticOilExtractorId is Guid extractorId && buildings.Any(building =>
                    building.Id == extractorId && match.State.Map.Entities.OfType<OilPatch>().Any(source =>
                        source.OccupyingExtractorId == extractorId && !_depletedSources.Contains(source.Id))))
            {
                int loaded = tanker.TankContent - previous.Content;
                fresh += loaded;
                _freshOilLoaded += loaded;
            }
            if (tanker.TankContent < previous.Content)
            {
                int delivered = Math.Min(fresh, previous.Content - tanker.TankContent);
                _freshOilDelivered += delivered;
                fresh -= delivered;
            }
            _tankerLoads[tanker.Id] = (tanker.TankContent, fresh);
        }
    }

    /// <summary>Returns completed loss evidence with final useful deliveries and new unit identities.</summary>
    internal IReadOnlyList<EconomyHeadlessLossResult> LossResults(HeadlessMatch match, EconomyHeadlessEpisode episode, EconomyDefinitions definitions)
    {
        long earned = match.State.Production.Players[1].EarnedResources;
        var requestedUnits = episode.PhaseAt(match.CurrentTick).Goals.Where(goal => goal.Kind == EconomyHeadlessGoalKind.Units)
            .Select(goal => definitions.Resolve(goal.Role)!.GameDefinitionId).ToHashSet();
        return _losses.Select(loss => new EconomyHeadlessLossResult(loss.Disruption, loss.DestroyedIds,
            loss.ReplacementTick, loss.IncomeAtReplacement, loss.ReplacementTick is null ? 0 : earned - loss.IncomeAtReplacement,
            loss.UnitsAtReplacement is null ? 0 : match.State.Map.Entities.OfType<MobileEntity>().Count(unit =>
                unit.OwnerId == 1 && !unit.IsDestroyed && !unit.IsLeavingProducer && requestedUnits.Contains(unit.DefinitionId) &&
                !loss.UnitsAtReplacement.Contains(unit.Id)))).ToArray();
    }

    /// <summary>Returns depletion evidence separately from ordinary asset destruction.</summary>
    internal EconomyHeadlessDepletionResult DepletionResult(long earned) => new(_depletionTick, _restorationTick,
        _incomeAtRestoration, _restorationTick is null ? 0 : earned - _incomeAtRestoration)
        { FreshOilLoaded = _freshOilLoaded, FreshOilDelivered = _freshOilDelivered };

    /// <summary>Retains only detached intervention identities and measured completion times.</summary>
    private sealed class Loss(EconomyHeadlessDisruption disruption, Guid[] destroyedIds, EconomyProduct product, HashSet<Guid> existingIds)
    {
        internal EconomyHeadlessDisruption Disruption { get; } = disruption;
        internal Guid[] DestroyedIds { get; } = destroyedIds;
        internal EconomyProduct Product { get; } = product;
        internal HashSet<Guid> ExistingIds { get; } = existingIds;
        internal int? ReplacementTick { get; set; }
        internal long IncomeAtReplacement { get; set; }
        internal HashSet<Guid>? UnitsAtReplacement { get; set; }
    }
}
