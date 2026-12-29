/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotHelium.Tests;

/// <summary>Verifies that the role definitions resolve for every playable faction.</summary>
public sealed class HeliumRolesTests
{
    /// <summary>Resolves every role to the appropriate faction definition.</summary>
    /// <param name="faction">The faction.</param>
    /// <param name="mobileOilExtractor">The expected mobile oil extractor.</param>
    /// <param name="transporter">The expected transport aircraft.</param>
    /// <param name="fighter">The expected fighter.</param>
    /// <param name="bomber">The expected bomber.</param>
    /// <param name="basicInfantry">The expected basic infantry.</param>
    /// <param name="antiAirInfantry">The expected anti-air infantry.</param>
    /// <param name="simplePassiveIncome">The expected cheaper passive income building, or zero for none.</param>
    /// <param name="advancedPassiveIncome">The expected more expensive passive income building, or zero for none.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 45, 130, 124, 127, 6, 15, 93, 90)]
    [InlineData(GameSpriteFaction.Ashborn, 46, 131, 125, 128, 7, 16, 94, 91)]
    [InlineData(GameSpriteFaction.Mechanoids, 47, 132, 126, 129, 8, 17, 95, 92)]
    public void RolesResolveForEveryFaction(
        GameSpriteFaction faction,
        int mobileOilExtractor,
        int transporter,
        int fighter,
        int bomber,
        int basicInfantry,
        int antiAirInfantry,
        int simplePassiveIncome,
        int advancedPassiveIncome)
    {
        HeliumRoles roles = HeliumRoles.Resolve(faction);

        Assert.Equal(mobileOilExtractor, roles.MobileOilExtractorDefinitionId);
        Assert.Equal(transporter, roles.TransporterDefinitionId);
        Assert.Equal(fighter, roles.FighterDefinitionId);
        Assert.Equal(bomber, roles.BomberDefinitionId);
        Assert.Equal(basicInfantry, roles.BasicInfantryDefinitionId);
        Assert.Equal(antiAirInfantry, roles.AntiAirInfantryDefinitionId);
        Assert.Equal(simplePassiveIncome, roles.SimplePassiveIncomeDefinitionId ?? 0);
        Assert.Equal(advancedPassiveIncome, roles.AdvancedPassiveIncomeDefinitionId ?? 0);
        Assert.NotEqual(roles.Camp.HeadquartersDefinitionId, roles.Camp.MobileHeadquartersDefinitionId);
    }
}
