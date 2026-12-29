using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Learning;
using GameAi.AiBotNeon.Managers;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameAi.BuildOrder;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameAi.AiBotNeon.Air;

/// <summary>Owns at most one raid and one transport mission, ahead of ordinary combat and gathering.</summary>
public sealed partial class AirMissionManager(NeuralCombatModel model, Func<Guid, bool> reserved,
    Exploration.ExplorationManager? exploration = null) : GameManager
{
    /// <summary>Shares witnessed raid outcomes with this player only.</summary>
    internal StrategicMemory? RouteHistory { get; set; }

    /// <summary>Optional experimental ordering of transport and raid requests before the shared budget is allocated.</summary>
    internal Func<StrategyObservation, int?, int?, bool>? PrioritizeTransport { get; set; }

    private readonly HashSet<Guid> _claimed = [];
    private int _nextPlan;
    private int _raidAfter;
    private int _transportAfter;
    private int? _raidProduct;
    private int? _transportProduct;
    private EconomyDefinitions _definitions = null!;

    /// <summary>The active bounded raid, or null between missions.</summary>
    public AirRaidMission? Raid { get; private set; }
    /// <summary>The active single-carrier airlift, or null between missions.</summary>
    public AirTransportMission? Transport { get; private set; }
    /// <summary>The units unavailable to scouts, construction clearance, combat and gathering.</summary>
    public IReadOnlySet<Guid> ClaimedUnits => _claimed;
    /// <summary>The shared bounded, decaying mission outcome memory.</summary>
    public ActionExperience Experience { get; } = new();
    /// <summary>The number of completed raid feedback windows.</summary>
    public int CompletedRaids { get; private set; }
    /// <summary>The number of completed transport feedback windows.</summary>
    public int CompletedTransports { get; private set; }
    /// <summary>The number of passengers successfully delivered over completed missions.</summary>
    public int DeliveredUnits { get; private set; }

    /// <inheritdoc/>
    protected override void OnPrepare(AiWorldView world)
    {
        _definitions = GameEconomyDefinitions.Capture(world);
    }

    /// <inheritdoc/>
    protected override void OnDecide(AiWorldView world, AiCommandIssuer commands)
    {
        _claimed.Clear();
        if (Raid is { } raid)
        {
            foreach (var id in raid.Members.Where(id => !reserved(id))) _claimed.Add(id);
            if (raid.Advance(world, commands, reserved))
            {
                double damage = (raid.InitialTargetHealth - raid.TargetHealth) / (double)Math.Max(1, raid.InitialTargetHealth);
                double loss = 1 - raid.RemainingHealth / (double)Math.Max(1, raid.InitialHealth);
                double reward = Math.Clamp(damage - loss, -1, 1);
                Experience.Record(raid.Context, world.CurrentTick, raid.Aborted ? Math.Min(-0.25, reward) : reward);
                world.Decisions.Record(Name, "AirRaidOutcome", "observed damage, survival and abort status", targetId: raid.Target,
                    values: new Dictionary<string, object?> { ["damageFraction"] = damage, ["lossFraction"] = loss,
                        ["aborted"] = raid.Aborted, ["successful"] = !raid.Aborted && damage > 0 && raid.RemainingHealth > 0 });
                RouteHistory?.Record(raid.TargetPosition, world.CurrentTick, raid.Aborted ? Math.Min(-.25, reward) : reward, "raid", raid.Target);
                CompletedRaids++;
                Raid = null;
                _raidAfter = world.CurrentTick + 30 * GameRules.TicksPerSecond;
            }
        }
        if (Transport is { } transport)
        {
            _claimed.Add(transport.Carrier);
            if (transport.Delivered == 0 || transport.Phase != AirTransportPhase.Returning)
                foreach (var id in transport.Passengers.Where(id => !reserved(id))) _claimed.Add(id);
            if (transport.Advance(world, commands, reserved))
            {
                double reward = transport.Delivered / (double)Math.Max(1, transport.Passengers.Length) - (transport.Returned ? 0 : 1);
                Experience.Record(transport.Context, world.CurrentTick, transport.Aborted ? Math.Min(-0.25, reward) : Math.Clamp(reward, -1, 1));
                world.Decisions.Record(Name, "AirTransportOutcome", "observed delivery and carrier return", targetId: transport.Target,
                    values: new Dictionary<string, object?> { ["delivered"] = transport.Delivered, ["returned"] = transport.Returned,
                        ["aborted"] = transport.Aborted, ["successful"] = !transport.Aborted && transport.Delivered > 0 && transport.Returned });
                CompletedTransports++;
                DeliveredUnits += transport.Delivered;
                Transport = null;
                _transportAfter = world.CurrentTick + 30 * GameRules.TicksPerSecond;
            }
        }
        if (world.CurrentTick < _nextPlan) return;
        _nextPlan = world.CurrentTick + 10 * GameRules.TicksPerSecond;
        _raidProduct = null;
        _transportProduct = null;
        var home = world.OwnStructureObservations.FirstOrDefault()?.Position;
        if (home is null) return;
        if (Raid is null && world.CurrentTick >= _raidAfter) PlanRaid(world, home.Value);
        if (Transport is null && world.CurrentTick >= _transportAfter) PlanTransport(world, home.Value);
    }

    /// <summary>Ranks legal raid alternatives with the existing neural combat model plus bounded local feedback.</summary>
    private void PlanRaid(AiWorldView world, FixedVector2 home)
    {
        var aircraft = world.OwnUnitObservations.Where(unit => Available(unit) && unit.Kind == ProductionProductKind.Aircraft &&
            ArmyCapabilities.IsCombatUnit(unit.DefinitionId) && CanDamageBuildings(unit.DefinitionId) && CombatStrength.HealthFraction(unit) >= 0.75)
            .OrderBy(unit => CombatCandidates.Distance(unit.Position, home)).ThenBy(unit => unit.Id).Take(4).ToArray();
        var targets = world.VisibleEnemyStructureObservations.OrderByDescending(CombatTargets.EconomicValue).ThenBy(building => building.Id).Take(8).ToArray();
        var opportunity = targets.FirstOrDefault(target => AirMissionPlanner.Lane(world, home, target.Position) is not null);
        if (opportunity is null) return;
        _raidProduct = _definitions.Products.Values.Where(product => UnitDefinitionCatalog.TryGet(product.Id, out var unit) &&
            unit.Kind == ProductionProductKind.Aircraft && ArmyCapabilities.IsCombatUnit(product.Id) &&
            CanDamageBuildings(product.Id))
            .OrderBy(product => product.RequiredLevel).ThenBy(product => product.Cost).Select(product => (int?)product.Id).FirstOrDefault();
        if (aircraft.Length < 2) return;
        var staging = AirMissionPlanner.Landing(world, aircraft[0].DefinitionId, home);
        if (staging is null) return;
        var choices = CombatCandidates.Create(world, aircraft, home, null, new Dictionary<Guid, int>())
            .Where(choice => choice.Action == CombatAction.AttackStructure && targets.Any(target => target.Id == choice.Target) &&
                aircraft.All(unit => world.Spatial.EvaluateAttack(unit.Id, choice.Target!.Value).CanIssueOrder) &&
                AirMissionPlanner.Lane(world, staging.Value, choice.Destination) is not null)
            .OrderByDescending(choice => model.Score(choice.Features) + Experience.Correction(RaidContext(targets.First(target => target.Id == choice.Target)), world.CurrentTick))
            .ThenBy(choice => choice.Target).ToArray();
        if (choices.Length == 0) return;
        var selected = choices[0];
        var enemy = targets.First(target => target.Id == selected.Target);
        Raid = new()
        {
            Members = aircraft.Select(unit => unit.Id).ToArray(), Target = enemy.Id, TargetPosition = enemy.Position, Destination = selected.Destination,
            Home = staging.Value, Lane = AirMissionPlanner.Lane(world, staging.Value, selected.Destination)!.Value,
            Since = world.CurrentTick, LastSeenTick = world.CurrentTick, InitialTargetHealth = enemy.HitPoints, TargetHealth = enemy.HitPoints,
            InitialHealth = aircraft.Sum(unit => unit.HitPoints), RemainingHealth = aircraft.Sum(unit => unit.HitPoints), Context = RaidContext(enemy),
        };
        _claimed.UnionWith(Raid.Members);
        world.Decisions.Record(Name, "AirRaid", "neural target ranking with checked flight lane", targetId: enemy.Id);
    }

    /// <summary>Finds a useful crossing and assigns only seats whose passengers can reach both ends.</summary>
    private void PlanTransport(AiWorldView world, FixedVector2 home)
    {
        var product = _definitions.Products.Values.FirstOrDefault(product => UnitDefinitionCatalog.TryGet(product.Id, out var unit) &&
            unit.Kind == ProductionProductKind.Aircraft && unit.TransportCapacity > 0);
        if (product is null) return;
        var ground = world.OwnUnitObservations.Where(unit => Available(unit) && AirMissionPlanner.Passenger(unit))
            .OrderBy(unit => CombatCandidates.Distance(unit.Position, home)).ThenBy(unit => unit.Id).Take(12).ToArray();
        if (ground.Length == 0) return;
        var carrier = world.OwnUnitObservations.Where(unit => Available(unit) && unit.DefinitionId == product.Id &&
            CombatStrength.HealthFraction(unit) >= 0.75 && world.Transport.GetState(unit.Id)?.UsedCapacity == 0).OrderBy(unit => unit.Id).FirstOrDefault();
        foreach (var target in world.VisibleEnemyStructureObservations.OrderByDescending(target => CombatTargets.EconomicValue(target) +
            Experience.Correction(TransportContext(target), world.CurrentTick)).ThenBy(target => target.Id).Take(4))
        {
            foreach (var passenger in ground.Take(3))
            {
                if (CombatStrength.DamageRate(passenger, target) <= 0) continue;
                var plan = AirMissionPlanner.Drop(world, product.Id, passenger, target);
                if (plan is null) continue;
                _transportProduct = product.Id;
                if (carrier is null) return;
                var loading = AirMissionPlanner.Landing(world, product.Id, passenger.Position, carrier.Id);
                if (loading is null || AirMissionPlanner.Lane(world, loading.Value, plan.Landing) is null) continue;
                int free = UnitDefinitionCatalog.Get(product.Id).TransportCapacity;
                var seated = new List<Guid>();
                foreach (var unit in ground)
                {
                    int cost = UnitDefinitionCatalog.Get(unit.DefinitionId).TransportCost;
                    if (cost > free || CombatStrength.DamageRate(unit, target) <= 0 || !AirMissionPlanner.CanAttackFrom(world, unit, plan.Landing, target.Position) ||
                        CombatCandidates.Reach(world, unit, loading.Value) is null) continue;
                    seated.Add(unit.Id);
                    free -= cost;
                    if (seated.Count == 6) break;
                }
                if (seated.Count == 0) continue;
                Transport = new()
                {
                    Carrier = carrier.Id, Passengers = seated.ToArray(), Target = target.Id, TargetPosition = target.Position,
                    LastSeenTick = world.CurrentTick, Home = loading.Value,
                    Landing = plan.Landing, Lane = plan.Lane, Since = world.CurrentTick, Context = TransportContext(target),
                };
                _claimed.Add(carrier.Id);
                _claimed.UnionWith(seated);
                world.Decisions.Record(Name, "AirTransport", "ground barrier or substantial route saving", targetId: target.Id);
                return;
            }
        }
    }

    /// <summary>Rejects any unit owned elsewhere or already committed to the other air mission.</summary>
    private bool Available(AiMobileObservation unit) => !reserved(unit.Id) && !_claimed.Contains(unit.Id) &&
        !unit.IsLeavingProducer && !unit.IsDormant && unit.ContainerEntityId is null;

    /// <summary>Excludes air-only interceptors from building raids and their production requests.</summary>
    private static bool CanDamageBuildings(int id) => CombatDefinitionCatalog.Get(id).WeaponIds.Select(WeaponCatalog.Get)
        .Any(weapon => !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly) &&
            AiCombatBalance.Current.GetBaseDamage(weapon.WeaponId, DamageClass.Building) > 0);

    /// <summary>Groups raid results by observable target role.</summary>
    private static string RaidContext(AiStructureObservation target) => $"raid:{target.DefinitionId}";

    /// <summary>Groups airlift results by observable destination role.</summary>
    private static string TransportContext(AiStructureObservation target) => $"transport:{target.DefinitionId}";

    /// <summary>Adds affordable absolute aircraft targets through the single existing economic spender.</summary>
    public StrategyPlan Apply(AiWorldView world, StrategyObservation observation, StrategyPlan plan)
    {
        if (plan.IsEmergency) return plan;
        int? scoutProduct = exploration?.NeedsAirScout == true ? _definitions.Products.Values
            .Where(product => UnitDefinitionCatalog.TryGet(product.Id, out var unit) &&
                unit.Kind == ProductionProductKind.Aircraft && unit.TransportCapacity == 0 &&
                StrategyCandidates.CanRequest(product, observation, _definitions))
            .OrderBy(product => product.RequiredLevel).ThenBy(product => product.Cost).ThenBy(product => product.Id)
            .Select(product => (int?)product.Id).FirstOrDefault() : null;

        // Keep one scout slot separate from the two available aircraft needed to start a raid.
        bool reserveScoutSlot = _raidProduct is int raidProduct && (scoutProduct == raidProduct ||
            world.OwnUnitObservations.Any(unit => unit.DefinitionId == raidProduct && reserved(unit.Id)));
        int raidCount = reserveScoutSlot ? 3 : 2;

        if (PrioritizeTransport?.Invoke(observation, _transportProduct, _raidProduct) == true)
            return SupportProduction.Apply(world, observation, _definitions, plan,
                [(_transportProduct, 1), (scoutProduct, 1), (_raidProduct, raidCount)]);
        return SupportProduction.Apply(world, observation, _definitions, plan,
            [(scoutProduct, 1), (_raidProduct, raidCount), (_transportProduct, 1)]);
    }

    /// <inheritdoc/>
    internal override void DescribeState(ICollection<AiStateEntry> entries) => entries.Add(new(Name, "AirMissions",
        new Dictionary<string, object?> { ["raid"] = Raid?.Phase.ToString(), ["transport"] = Transport?.Phase.ToString(),
            ["members"] = _claimed.Order().ToArray(), ["completedRaids"] = CompletedRaids,
            ["completedTransports"] = CompletedTransports, ["delivered"] = DeliveredUnits, ["learnedMissions"] = Experience.Outcomes }));
}
