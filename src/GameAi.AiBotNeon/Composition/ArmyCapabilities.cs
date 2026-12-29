using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameCoreLib.Combat;
using GameCoreLib.Production;
using GameAi.AiBotNeon.Strategy;
using GameCoreLib.Ai;

namespace GameAi.AiBotNeon.Composition;

/// <summary>Resolves ordinary armed units from the faction catalog, without prototype or transport designs.</summary>
public static class ArmyCapabilities
{
    /// <summary>Finds the cheapest ground air-defense product, preferring accessible technology.</summary>
    public static EconomyProduct? AirDefense(EconomyDefinitions definitions) => definitions.Products.Values
        .Where(product => IsCombatUnit(product.Id) && UnitDefinitionCatalog.Get(product.Id).Kind != ProductionProductKind.Aircraft &&
            CombatDefinitionCatalog.Get(product.Id).WeaponIds.Select(WeaponCatalog.Get)
                .Any(weapon => weapon.Flags.HasFlag(WeaponFlags.CanTargetAir) || weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly)))
        .OrderBy(product => Math.Max(product.RequiredLevel, product.RequiredWeaponsLevel)).ThenBy(product => product.Cost).ThenBy(product => product.Id).FirstOrDefault();

    /// <summary>Checks an ordinary unit's usable armament before giving it military ownership.</summary>
    public static bool IsCombatUnit(int id) => UnitDefinitionCatalog.TryGet(id, out var unit) && unit.CanAttack &&
        CombatDefinitionCatalog.TryGet(id, out var combat) && combat.IsArmed && combat.HasUsableRange;

    /// <summary>Finds a durable initial ground vehicle without requiring any technology upgrades.</summary>
    public static EconomyProduct? MotorizedUnit(EconomyDefinitions definitions) =>
        definitions.Products.Values.Where(product => !product.IsBuilding && !product.IsTanker &&
            product.DeploymentTarget == 0 && product.RequiredLevel == 0 && product.RequiredWeaponsLevel == 0 &&
            IsCombatUnit(product.Id) && UnitDefinitionCatalog.Get(product.Id).Kind == ProductionProductKind.Vehicle)
            .OrderByDescending(product => UnitDefinitionCatalog.Get(product.Id).MaximumHitPoints)
            .ThenBy(product => product.Cost).ThenBy(product => product.Id).FirstOrDefault();

    /// <summary>Returns the basic ground roles followed by optional aircraft and air defense.</summary>
    public static EconomyProduct?[] Products(EconomyDefinitions definitions) =>
        [definitions.Resolve(BuildOrderRoles.InfantryType1), definitions.Resolve(BuildOrderRoles.InfantryType2),
         definitions.Resolve(BuildOrderRoles.VehicleType1), definitions.Resolve(BuildOrderRoles.AircraftType1), AirDefense(definitions)];

    /// <summary>Resolves a legal ground counter by public damage, range and durability within the current technology ceiling.</summary>
    public static EconomyProduct? GroundCounter(EconomyDefinitions definitions, StrategyObservation observation, DamageClass target)
    {
        return definitions.Products.Values.Where(product => IsCombatUnit(product.Id) &&
                UnitDefinitionCatalog.Get(product.Id).Kind == ProductionProductKind.Vehicle &&
                StrategyCandidates.CanRequest(product, observation, definitions))
            .OrderByDescending(product => CounterStrength(product, target))
            .ThenBy(product => product.Cost).ThenBy(product => product.Id).FirstOrDefault();
    }

    /// <summary>Estimates a normal catalog unit's sustained capability per resource without accessing opponent internals.</summary>
    private static double CounterStrength(EconomyProduct product, DamageClass target)
    {
        int id = product.Id;
        var combat = CombatDefinitionCatalog.Get(id);
        var unit = UnitDefinitionCatalog.Get(id);
        double damage = combat.WeaponIds.Select(WeaponCatalog.Get)
            .Where(weapon => !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly))
            .Select(weapon => AiCombatBalance.Current.GetBaseDamage(weapon.WeaponId, target)).DefaultIfEmpty().Max();
        int shots = Math.Max(1, combat.ShotsPerVolley);
        int cycle = Math.Max(1, (shots - 1) * combat.FireDelayTicks + combat.ReloadTicks);
        return Math.Sqrt(unit.MaximumHitPoints * damage * shots / cycle) * (combat.MaximumRangeInPixels + 64) /
            Math.Max(1, product.Cost);
    }
}
