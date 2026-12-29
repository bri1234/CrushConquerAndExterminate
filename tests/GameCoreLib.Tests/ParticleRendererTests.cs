using GameCoreLib.Combat;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks the connection between simulation events and the world-space particles.</summary>
public sealed class ParticleRendererTests
{
    /// <summary>All three flame weapons must project along each of their sixteen firing headings.</summary>
    [Fact]
    public void FlameDirectionsMatchWeaponBanks()
    {
        WeaponDefinition[] weapons = WeaponCatalog.All.Where(w => w.Kind == ProjectileKind.Flame).ToArray();
        Assert.NotEmpty(weapons);
        foreach (WeaponDefinition weapon in weapons)
        {
            for (int direction = 0; direction < 16; direction++)
            {
                float angle = direction * MathF.Tau / 16;
                Vector2 expected = new(MathF.Sin(angle), -MathF.Cos(angle));
                int variant = weapon.GetFlightAnimationIndex(direction);
                Assert.InRange(Vector2.Distance(expected, ParticleRenderer.JetDirection(variant)), 0, .00001f);
            }
        }
    }

    /// <summary>Bullet strikes, unit losses and major destruction must remain visually distinct.</summary>
    [Fact]
    public void BlastSizeFollowsTheDestructionClasses()
    {
        int[] variants = [7, 6, 4, 2, 1, 10, 0];
        for (int index = 1; index < variants.Length; index++)
        {
            Assert.True(ParticleRenderer.BlastRadius(variants[index - 1]) <
                ParticleRenderer.BlastRadius(variants[index]));
        }

        Assert.Equal(ParticleRenderer.BlastRadius(4), ParticleRenderer.BlastRadius(5));
        Assert.Equal(ParticleRenderer.BlastRadius(2), ParticleRenderer.BlastRadius(3));
    }
}
