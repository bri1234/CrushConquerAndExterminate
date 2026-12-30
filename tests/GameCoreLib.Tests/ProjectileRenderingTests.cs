using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Checks flight animations and ordnance orientation against simulation geometry.</summary>
public sealed class ProjectileRenderingTests
{
    /// <summary>Checks that only the missile and foam turn with the flight path.</summary>
    [Theory]
    [InlineData(55, false)]
    [InlineData(80, false)]
    [InlineData(54, false)]
    [InlineData(56, true)]
    [InlineData(49, false)]
    [InlineData(51, true)]
    [InlineData(38, false)]
    public void FlightFramesLoopAndRespectHeading(int weaponId, bool directional)
    {
        const float heading = 1.2f;
        var first = ProjectileAtlas.GetFrame(weaponId, 0, heading);
        Assert.True(first.HasValue);
        Assert.Equal(directional ? heading : 0, first.Value.Rotation);
        Assert.NotEqual(first, ProjectileAtlas.GetFrame(weaponId, 1, heading));
        Assert.Equal(first, ProjectileAtlas.GetFrame(weaponId, ProjectileAtlas.FrameCount, heading));
    }

    /// <summary>Checks all flight animations for distinct frames and clear borders under texture filtering.</summary>
    [Fact]
    public void FlightFramesAreDistinctAndStayInsideTheirCells()
    {
        Color[] pixels = ProjectileAtlas.CreatePixels();
        var frames = new List<Color[]>();
        foreach (WeaponDefinition weapon in WeaponCatalog.All)
        {
            if (ProjectileAtlas.GetFrame(weapon.WeaponId, 0, 0) is null)
            {
                continue;
            }

            for (int tick = 0; tick < ProjectileAtlas.FrameCount; tick++)
            {
                var frame = ProjectileAtlas.GetFrame(weapon.WeaponId, tick, 0);
                Assert.True(frame.HasValue);
                Color[] cell = ReadFrame(pixels, frame.Value.Source);
                Assert.Contains(cell, pixel => pixel != Color.Transparent);
                Assert.DoesNotContain(frames, previous => previous.SequenceEqual(cell));
                frames.Add(cell);

                if (weapon.WeaponId is 55 or 80)
                {
                    Assert.All(cell, pixel => Assert.Equal(0, pixel.A));
                }
            }
        }

        Assert.Equal(7 * ProjectileAtlas.FrameCount, frames.Count);
    }

    /// <summary>Reads one frame and verifies its outermost pixels cannot bleed into a neighbour.</summary>
    private static Color[] ReadFrame(Color[] pixels, Rectangle source)
    {
        var cell = new Color[source.Width * source.Height];
        for (int y = 0; y < source.Height; y++)
        {
            int offset = (source.Top + y) * ProjectileAtlas.Width + source.Left;
            Array.Copy(pixels, offset, cell, y * source.Width, source.Width);
            Assert.Equal(Color.Transparent, pixels[offset]);
            Assert.Equal(Color.Transparent, pixels[offset + source.Width - 1]);
        }

        Assert.All(cell[..source.Width], pixel => Assert.Equal(Color.Transparent, pixel));
        Assert.All(cell[^source.Width..], pixel => Assert.Equal(Color.Transparent, pixel));
        return cell;
    }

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
