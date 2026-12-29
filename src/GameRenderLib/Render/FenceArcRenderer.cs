/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Buffers.Binary;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>
/// Draws the electric arcs standing between the pylons of an energy fence.
/// </summary>
internal sealed class FenceArcRenderer
{
    /// <summary>The number of nodes of a short arc.</summary>
    private const int ShortNodeCount = 4;

    /// <summary>The number of nodes of a long arc.</summary>
    private const int LongNodeCount = 10;

    /// <summary>The span above which an arc counts as long, in pixels.</summary>
    private const int LongArcSpanInPixels = 64;

    /// <summary>The largest sideways displacement of an intermediate node, in pixels.</summary>
    private const int LateralJitterInPixels = 16;

    /// <summary>The presentation time one shape of an arc stands, in milliseconds.</summary>
    private const int ShapeDurationInMilliseconds = 100;

    /// <summary>The attachment point identifiers of the four connection directions.</summary>
    private const uint AnchorUp = 3;
    private const uint AnchorRight = 4;
    private const uint AnchorDown = 5;
    private const uint AnchorLeft = 6;

    /// <summary>
    /// The colours of each faction's arc, from the centre line outwards.
    /// </summary>
    private static readonly Color[] RemnantColors =
        [new Color(255, 255, 255), new Color(41, 222, 247), new Color(99, 99, 156)];
    private static readonly Color[] AshbornColors =
        [new Color(255, 255, 255), new Color(0, 239, 0), new Color(25, 115, 0)];
    private static readonly Color[] MechanoidsColors =
        [new Color(255, 255, 255), new Color(197, 123, 255), new Color(115, 0, 197)];

    private readonly BoltPainter _painter;

    /// <summary>The state of the presentation random stream of the arc being drawn.</summary>
    private uint _random;

    /// <summary>
    /// Creates an arc renderer drawing through a shared painter.
    /// </summary>
    /// <param name="painter">The painter drawing the individual segments.</param>
    internal FenceArcRenderer(BoltPainter painter)
    {
        ArgumentNullException.ThrowIfNull(painter);
        _painter = painter;
    }

    /// <summary>
    /// Draws every arc that currently stands and is switched on.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="map">The map resolving the pylon at the other end.</param>
    /// <param name="fences">The fences of the level.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="animationElapsedTime">The monotonic presentation time.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        GameMap map,
        IEnumerable<Fence> fences,
        Rectangle visibleWorldArea,
        TimeSpan? animationElapsedTime)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(fences);

        long shapeIndex = animationElapsedTime is TimeSpan elapsed
            ? (long)(elapsed.TotalMilliseconds / ShapeDurationInMilliseconds)
            : 0;
        foreach (Fence pylon in fences)
        {
            DrawArc(spriteBatch, map, pylon, pylon.ArcToRight, true, visibleWorldArea, shapeIndex);
            DrawArc(spriteBatch, map, pylon, pylon.ArcDown, false, visibleWorldArea, shapeIndex);
        }
    }

    /// <summary>
    /// Draws one arc as two jagged polylines between the anchors of both pylons.
    /// </summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="map">The map resolving the pylon at the other end.</param>
    /// <param name="pylon">The pylon holding the arc.</param>
    /// <param name="arc">The arc, when one stands.</param>
    /// <param name="horizontal">Whether the arc runs to the right instead of downwards.</param>
    /// <param name="visibleWorldArea">The visible rectangle in world coordinates.</param>
    /// <param name="shapeIndex">The number of shape spans elapsed since the match began.</param>
    private void DrawArc(
        SpriteBatch spriteBatch,
        GameMap map,
        Fence pylon,
        FenceArc? arc,
        bool horizontal,
        Rectangle visibleWorldArea,
        long shapeIndex)
    {
        if (arc is null ||
            arc.IsSuppressed ||
            !map.TryGetEntity(arc.PartnerId, out GameEntity? entity) ||
            entity is not Fence partner)
        {
            return;
        }

        Vector2 from = GetAnchor(pylon, horizontal ? AnchorRight : AnchorDown);
        Vector2 to = GetAnchor(partner, horizontal ? AnchorLeft : AnchorUp);
        Color[] colors = GetColors(pylon);
        var cameraOffset = new Vector2(visibleWorldArea.X, visibleWorldArea.Y);

        Vector2 axis = to - from;
        float length = axis.Length();
        if (length < 1f)
        {
            return;
        }

        // Seeding the stream from the arc and the elapsed shape span makes every frame of one
        // span draw the same two bolts, without keeping a shape around between frames.
        _random = CreateShapeSeed(pylon.Id, horizontal, shapeIndex);
        Vector2 direction = axis / length;
        var normal = new Vector2(-direction.Y, direction.X);
        int nodeCount = length < LongArcSpanInPixels ? ShortNodeCount : LongNodeCount;
        float segment = length / nodeCount;

        for (int bolt = 0; bolt < 2; bolt++)
        {
            Vector2 previous = from;
            for (int node = 1; node <= nodeCount; node++)
            {
                Vector2 current = node == nodeCount
                    ? to
                    : from +
                        (direction * ((node * segment) + NextRandom((int)(segment / 2)))) +
                        (normal * GetLateralOffset(node, bolt));
                if (BoltPainter.IsSegmentVisible(previous, current, visibleWorldArea))
                {
                    _painter.DrawSegment(
                        spriteBatch,
                        previous - cameraOffset,
                        current - cameraOffset,
                        colors);
                }

                previous = current;
            }
        }
    }

    /// <summary>
    /// Displaces one node sideways, alternating the side from node to node.
    /// </summary>
    /// <param name="node">The one-based node index.</param>
    /// <param name="bolt">The index of the bolt being drawn.</param>
    /// <returns>The signed sideways displacement in pixels.</returns>
    /// <remarks>
    /// Both bolts of an arc zigzag in opposite phase, which is what makes the pair read as one
    /// flickering discharge rather than as two parallel lines.
    /// </remarks>
    private float GetLateralOffset(int node, int bolt)
    {
        int offset = NextRandom(LateralJitterInPixels);
        return (node & 1) == bolt ? offset : -offset;
    }

    /// <summary>
    /// Derives the random seed one arc draws its current shape from.
    /// </summary>
    /// <param name="pylonId">The identifier of the pylon holding the arc.</param>
    /// <param name="horizontal">Whether the arc runs to the right instead of downwards.</param>
    /// <param name="shapeIndex">The number of shape spans elapsed since the match began.</param>
    /// <returns>The sixteen-bit seed of the presentation random stream.</returns>
    private static uint CreateShapeSeed(Guid pylonId, bool horizontal, long shapeIndex)
    {
        Span<byte> bytes = stackalloc byte[16];
        pylonId.TryWriteBytes(bytes);
        uint seed = BinaryPrimitives.ReadUInt32LittleEndian(bytes) ^ (uint)shapeIndex;
        if (horizontal)
        {
            seed = ~seed;
        }

        return seed & 0xFFFF;
    }

    /// <summary>
    /// Draws the next value of the presentation random stream.
    /// </summary>
    /// <param name="exclusiveMaximum">The exclusive upper bound.</param>
    /// <returns>A value below the bound, or zero when the bound is not positive.</returns>
    private int NextRandom(int exclusiveMaximum)
    {
        _random = ((_random * 0xC45) + 0x362B) & 0xFFFF;
        return exclusiveMaximum > 0 ? (int)(_random % (uint)exclusiveMaximum) : 0;
    }

    /// <summary>
    /// Resolves the point of a pylon one arc direction starts at.
    /// </summary>
    /// <param name="pylon">The pylon holding the anchor.</param>
    /// <param name="pointId">The attachment point identifier of the direction.</param>
    /// <returns>The anchor in world coordinates.</returns>
    /// <remarks>
    /// The completed pylon carries one attachment point per direction, so an arc leaves the
    /// side of the mast it points at rather than the middle of the tile.
    /// </remarks>
    private static Vector2 GetAnchor(Fence pylon, uint pointId)
    {
        // Project the electrode centers of the three calibrated LOD0 pylons.
        float height = pylon.DefinitionId switch { 119 => 39, 120 => 33, _ => 29 };
        Vector2 direction = pointId switch
        {
            AnchorRight => new Vector2(6, 0),
            AnchorLeft => new Vector2(-6, 0),
            AnchorUp => new Vector2(0, -4),
            _ => new Vector2(0, 4),
        };
        return pylon.Position.ToVector2() + direction - Vector2.UnitY * height;
    }

    /// <summary>
    /// Selects the arc colours of a pylon's faction.
    /// </summary>
    /// <param name="pylon">The pylon holding the arc.</param>
    /// <returns>The colours from the centre line outwards.</returns>
    private static Color[] GetColors(Fence pylon) =>
        pylon.DefinitionId switch
        {
            119 => AshbornColors,
            120 => MechanoidsColors,
            _ => RemnantColors,
        };
}
