using GameCoreLib.Ai;
using GameCoreLib.Combat;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Deterministic public combat statistics used as observations, never as runtime policy.</summary>
public static class CombatStrength
{
    /// <summary>Estimates a force against the observed opposing classes, armor and firing ranges.</summary>
    public static double Against(IEnumerable<IAiObservation> attackers, IReadOnlyList<IAiObservation> targets)
    {
        if (targets.Count == 0) return attackers.Sum(Power);
        double total = 0;
        foreach (var attacker in attackers)
        {
            var definition = Definition(attacker);
            if (definition is null || !definition.IsArmed || !definition.HasUsableRange) continue;
            double damage = targets.Average(target => DamageRate(attacker, target));
            double range = targets.Average(target => Definition(target)?.MaximumRangeInPixels ?? 0);
            double reach = Math.Clamp((definition.MaximumRangeInPixels + 64.0) / (range + 64), 0.5, 2);
            total += Math.Sqrt(Health(attacker) * damage * reach);
        }
        return total;
    }

    /// <summary>Uses legal weapon domains and target-specific damage without querying hidden state.</summary>
    public static double DamageRate(IAiObservation attacker, IAiObservation target)
    {
        var definition = Definition(attacker);
        var targetDefinition = Definition(target);
        if (definition is null || targetDefinition is null || !definition.HasUsableRange) return 0;
        bool air = target is AiMobileObservation { IsAirborne: true };
        double damage = definition.WeaponIds.Select(WeaponCatalog.Get)
            .Where(weapon => weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly) ? air : !air || weapon.Flags.HasFlag(WeaponFlags.CanTargetAir))
            .Select(weapon => AiCombatBalance.Current.GetBaseDamage(weapon.WeaponId, targetDefinition.TargetClass))
            .DefaultIfEmpty().Max();
        int armor = target is AiMobileObservation unit ? unit.ArmorPercent : ((AiStructureObservation)target).ArmorPercent;
        int shots = Math.Max(1, definition.ShotsPerVolley);
        int cycle = Math.Max(1, (shots - 1) * definition.FireDelayTicks + definition.ReloadTicks);
        return damage * shots * 20.0 / cycle * Math.Max(0, 100 - armor) / 100 * definition.AccuracyPercent / 100;
    }

    /// <summary>Resolves a visible unit or structure's weapon definition.</summary>
    public static CombatDefinition? Definition(IAiObservation entity)
    {
        if (entity is AiMobileObservation unit)
            return CombatLoadoutResolver.TryResolve(unit.DefinitionId, unit.PrototypeConfigurationWord, out var definition) ? definition : null;
        return entity is AiStructureObservation building && CombatDefinitionCatalog.TryGet(building.DefinitionId, out var value) ? value : null;
    }

    /// <summary>Combines remaining health, armor and ground damage rate into a bounded strength input.</summary>
    public static double Power(IAiObservation entity)
    {
        var definition = Definition(entity);
        if (definition is null || !definition.IsArmed || !definition.HasUsableRange) return 0;
        double damage = definition.WeaponIds.Select(WeaponCatalog.Get)
            .Where(weapon => !weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly))
            .Select(weapon => Math.Max(
                AiCombatBalance.Current.GetBaseDamage(weapon.WeaponId, DamageClass.Infantry),
                AiCombatBalance.Current.GetBaseDamage(weapon.WeaponId, DamageClass.Vehicle)))
            .DefaultIfEmpty().Max();
        int shots = Math.Max(1, definition.ShotsPerVolley);
        int cycle = Math.Max(1, (shots - 1) * definition.FireDelayTicks + definition.ReloadTicks);
        int armor = entity is AiMobileObservation mobile ? mobile.ArmorPercent : ((AiStructureObservation)entity).ArmorPercent;
        return Math.Sqrt(Health(entity) * damage * shots * 400 / cycle * 100 / Math.Max(10, 100 - armor));
    }

    /// <summary>Reads current hit points from a visible combat entity.</summary>
    public static int Health(IAiObservation entity) => entity is AiMobileObservation unit ? unit.HitPoints : ((AiStructureObservation)entity).HitPoints;

    /// <summary>Reads the remaining health fraction without hidden state.</summary>
    public static double HealthFraction(IAiObservation entity) => entity is AiMobileObservation unit
        ? (double)unit.HitPoints / Math.Max(1, unit.MaximumHitPoints)
        : (double)((AiStructureObservation)entity).HitPoints / Math.Max(1, ((AiStructureObservation)entity).MaximumHitPoints);
}
