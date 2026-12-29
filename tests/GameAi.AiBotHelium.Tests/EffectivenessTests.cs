/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Combat;
using GameCoreLib.Production.Prototypes;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies combat effectiveness vectors.</summary>
public sealed class EffectivenessTests
{
    /// <summary>Checks expected damage rates for representative combat definitions.</summary>
    /// <param name="definitionId">The rated definition.</param>
    /// <param name="infantry">The expected value against infantry.</param>
    /// <param name="vehicle">The expected value against vehicles.</param>
    /// <param name="beast">The expected value against beasts.</param>
    /// <param name="building">The expected value against buildings.</param>
    /// <param name="aircraft">The expected value against aircraft.</param>
    [Theory]
    [InlineData(6, 93, 18, 18, 9, 1)] // Machine Gunner, the Remnants basic infantry
    [InlineData(9, 40, 121, 121, 11, 1)] // Grenadier
    [InlineData(12, 50, 152, 152, 45, 1)]
    [InlineData(15, 29, 29, 29, 11, 63)] // Rocketeer, anti-air infantry
    [InlineData(18, 1024, 102, 102, 30, 1)] // Laser Rifleman
    [InlineData(57, 987, 2303, 2303, 329, 1)] // Behemoth, a turret with two channels
    [InlineData(70, 566, 252, 252, 75, 1)] // Arc Strider, a turret with the mount's firing rate
    [InlineData(109, 1, 1, 1, 1, 658)] // Remnants anti-air tower
    [InlineData(114, 799, 1853, 1853, 261, 1)] // Mechanoids heavy tower
    [InlineData(124, 612, 816, 816, 306, 816)] // Falcon, the fixed aircraft cycle
    [InlineData(127, 478, 382, 382, 286, 1)] // Condor
    public void VectorsMatchTheOriginalFormula(int definitionId, int infantry, int vehicle, int beast, int building, int aircraft)
    {
        Effectiveness effectiveness = Effectiveness.ForDefinition(definitionId);

        Assert.Equal(
            [infantry, vehicle, beast, building, aircraft],
            Enum.GetValues<DamageClass>().Select(targetClass => effectiveness[targetClass]));
    }

    /// <summary>Gives every definition at least one point against every class.</summary>
    [Fact]
    public void EveryValueIsAtLeastOne()
    {
        foreach (CombatDefinition definition in CombatDefinitionCatalog.All)
        {
            Effectiveness effectiveness = Effectiveness.ForDefinition(definition.DefinitionId);
            Assert.All(Enum.GetValues<DamageClass>(), targetClass => Assert.True(effectiveness[targetClass] >= 1));
        }
    }

    /// <summary>Rates a definition above one against aircraft only when one of its weapons can target air.</summary>
    [Fact]
    public void OnlyAntiAirWeaponsCountAgainstAircraft()
    {
        foreach (CombatDefinition definition in CombatDefinitionCatalog.All)
        {
            bool canTargetAir = CombatDefinitionCatalog.GetWeapons(definition)
                .Any(weapon => weapon.Flags.HasFlag(WeaponFlags.CanTargetAir));
            if (!canTargetAir)
            {
                Assert.Equal(1, Effectiveness.ForDefinition(definition.DefinitionId)[DamageClass.Aircraft]);
            }
        }
    }

    /// <summary>Gives technicians, suicide units, fences and buildings the neutral vector.</summary>
    /// <param name="definitionId">A definition that does not fight with a weapon.</param>
    [Theory]
    [InlineData(21)] // Technician
    [InlineData(24)] // Kamikaze
    [InlineData(118)] // Force Wall, which shocks but is a fence
    [InlineData(84)] // Remnants power station
    public void NonCombatantsAreUnarmed(int definitionId)
    {
        Assert.Same(Effectiveness.Unarmed, Effectiveness.ForDefinition(definitionId));
    }

    /// <summary>Rates a modular vehicle by its mounted weapon, so only an anti-air weapon counts against aircraft.</summary>
    [Fact]
    public void AModularVehicleIsRatedByItsMountedWeapon()
    {
        bool sawAntiAir = false;
        foreach (PrototypeWeaponDefinition weapon in PrototypeWeaponCatalog.All.Where(weapon => weapon.WeaponId is not null))
        {
            foreach (int chassisId in PrototypeChassisResolver.AllDefinitionIds.Where(id =>
                PrototypeChassisResolver.GetFactionColumn(id) == weapon.WeaponIndex % PrototypeModuleCatalog.FactionVariantCount))
            {
                int word = new PrototypeConfiguration(PrototypeChassisResolver.GetChassisSize(chassisId), weapon.WeaponIndex)
                    .ToConfigurationWord();
                Effectiveness effectiveness = Effectiveness.ForUnit(chassisId, word);
                bool antiAir = WeaponCatalog.Get(weapon.WeaponId!.Value).Flags.HasFlag(WeaponFlags.CanTargetAir);

                Assert.True(effectiveness.Sum > Effectiveness.ClassCount, $"Weapon {weapon.WeaponIndex} is rated as harmless.");
                Assert.Equal(antiAir, effectiveness[DamageClass.Aircraft] > 1);
                sawAntiAir |= antiAir;
            }
        }

        Assert.True(sawAntiAir);
        Assert.Same(Effectiveness.Unarmed, Effectiveness.ForUnit(PrototypeChassisResolver.AllDefinitionIds[0], 0));
    }
}
