using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks ordnance orientation against simulation geometry.</summary>
public sealed class ProjectileRenderingTests
{
    /// <summary>A ballistic rocket climbs, crosses the apex and then dives.</summary>
    [Fact]
    public void SalvoFollowsArc()
    {
        var shot = new Projectile(FixedVector2.Zero, 0, 102, 28, Guid.NewGuid(), Guid.Empty,
            FixedVector2.FromPixels(100, 0), new int[5]);
        shot.SetFlightProfile(10, 50);
        Assert.True(Vector3.Distance(Vector3.Up, ProjectileRenderer.Heading(shot, ProjectileKind.SalvoArc)) < .001f);
        for (int i = 1; i <= 9; i++)
        {
            shot.AdvanceTo(FixedVector2.FromPixels(i * i, 0));
            Vector3 axis = ProjectileRenderer.Heading(shot, ProjectileKind.SalvoArc);
            Assert.Equal(Math.Sign(5 - i), Math.Sign(axis.Y));
            Assert.True(axis.X > 0);
        }
    }

    /// <summary>Vertical drops retain a well-defined basis for the tail fins.</summary>
    [Fact]
    public void BombPointsDown()
    {
        var shot = new Projectile(FixedVector2.Zero, 0, 102, 62, Guid.NewGuid(), Guid.Empty,
            FixedVector2.Zero, new int[5]);
        shot.SetFlightProfile(10, 0, 80);
        Assert.True(Vector3.Distance(Vector3.Down, ProjectileRenderer.Heading(shot, ProjectileKind.Bomb)) < .001f);
    }
}
