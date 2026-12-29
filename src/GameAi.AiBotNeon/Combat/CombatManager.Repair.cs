using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Production;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Executes repair-bay visits for damaged vehicles without replacing active military or economic ownership.</summary>
public sealed partial class CombatManager
{
    private readonly Dictionary<Guid, int> _repairStarted = [];

    /// <summary>Reserves active visitors, releases stalled visits and admits at most one new vehicle per decision.</summary>
    private void MaintainRepairs(AiWorldView world, AiCommandIssuer commands)
    {
        foreach (var id in _repairStarted.Keys.ToArray())
        {
            var unit = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == id);
            if (isReserved?.Invoke(id) == true) continue;
            if (unit is null || unit.RepairBayState == RepairBayState.None || unit.HitPoints >= unit.MaximumHitPoints)
            {
                _repairStarted.Remove(id);
                continue;
            }
            _claimed.Add(id);
            if (world.CurrentTick - _repairStarted[id] >= 1200 &&
                unit.RepairBayState is not (RepairBayState.Repairing or RepairBayState.BackingIntoRepairBay) &&
                commands.RemainingBudget > 0 && commands.Stop(id).Accepted)
                _repairStarted.Remove(id);
        }
        foreach (var unit in world.OwnUnitObservations.Where(unit => unit.RepairBayState != RepairBayState.None && isReserved?.Invoke(unit.Id) != true))
            _claimed.Add(unit.Id);
        if (commands.RemainingBudget == 0) return;

        var bays = world.OwnStructureObservations.Where(building => building.State == StructureState.Operational &&
            BuildingDefinitionCatalog.TryGet(building.DefinitionId, out var definition) && definition.IsRepairBay &&
            world.OwnUnitObservations.Count(unit => unit.RepairBayEntityId == building.Id) < 2).ToArray();
        if (bays.Length == 0) return;
        foreach (var unit in world.OwnUnitObservations.Where(unit => _supported.Contains(unit.DefinitionId) &&
            unit.Kind == ProductionProductKind.Vehicle && !unit.IsOilTanker && !unit.IsLeavingProducer &&
            unit.ContainerEntityId is null && !_claimed.Contains(unit.Id) && isReserved?.Invoke(unit.Id) != true &&
            CombatStrength.HealthFraction(unit) < 0.6).OrderBy(CombatStrength.HealthFraction).ThenBy(unit => unit.Id))
        {
            var bay = bays.OrderBy(bay => CombatCandidates.Distance(unit.Position, bay.Position)).ThenBy(bay => bay.Id)
                .FirstOrDefault(bay => !world.VisibleEnemyUnitObservations.Any(enemy => CombatCandidates.Distance(enemy.Position, bay.Position) < 12) &&
                    CombatCandidates.Reach(world, unit, bay.Position) is not null);
            if (bay is null) continue;
            var result = commands.RepairVehicle(unit.Id, bay.Id);
            if (result.Accepted)
            {
                placement?.Learning.Cancel(unit.Id);
                _repairStarted[unit.Id] = world.CurrentTick;
                _claimed.Add(unit.Id);
                world.Decisions.Record(Name, "RepairVehicle", "damaged combat vehicle visits an available repair bay", unit.Id, bay.Id);
            }
            return;
        }
    }
}
