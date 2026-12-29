/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Entity;
using Microsoft.Xna.Framework.Graphics;

namespace GameCoreLib.Render;

/// <summary>
/// Draws wave weapons as expanding translucent rings.
/// </summary>
internal sealed class WaveEffectRenderer : IDisposable
{
    private const int SegmentCount = 32;
    private readonly Texture2D _line;

    /// <summary>Creates a renderer with a reusable single-pixel texture.</summary>
    /// <param name="graphicsDevice">The device creating the texture.</param>
    internal WaveEffectRenderer(GraphicsDevice graphicsDevice)
    {
        ArgumentNullException.ThrowIfNull(graphicsDevice);
        _line = new Texture2D(graphicsDevice, 1, 1);
        _line.SetData([Color.White]);
    }

    /// <summary>Draws every wave overlapping the visible world area.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="waves">The current wave entities.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    internal void Draw(
        SpriteBatch spriteBatch,
        IEnumerable<WaveEffectEntity> waves,
        Rectangle visibleWorldArea)
    {
        ArgumentNullException.ThrowIfNull(spriteBatch);
        ArgumentNullException.ThrowIfNull(waves);
        foreach (WaveEffectEntity wave in waves)
        {
            int radius = wave.RadiusInPixels;
            Vector2 centre = wave.Position.ToVector2();
            if (radius <= 0 || !visibleWorldArea.Intersects(new Rectangle(
                    (int)centre.X - radius,
                    (int)centre.Y - radius,
                    radius * 2 + 1,
                    radius * 2 + 1)))
            {
                continue;
            }

            int alpha = (int)Math.Clamp(
                255 - ((long)wave.ElapsedTicks * 192 / wave.DurationTicks),
                0,
                255);
            Vector2 screenCentre = centre - new Vector2(visibleWorldArea.X, visibleWorldArea.Y);
            DrawRing(spriteBatch, screenCentre, radius, new Color(160, 220, 255, alpha));
            if (radius > 5)
            {
                DrawRing(spriteBatch, screenCentre, radius - 4, new Color(255, 255, 255, alpha));
            }
        }
    }

    /// <summary>Draws one ring as short connected line segments.</summary>
    /// <param name="spriteBatch">The active sprite batch.</param>
    /// <param name="centre">The ring centre in screen coordinates.</param>
    /// <param name="radius">The positive ring radius.</param>
    /// <param name="color">The line colour.</param>
    private void DrawRing(SpriteBatch spriteBatch, Vector2 centre, int radius, Color color)
    {
        Vector2 previous = centre + new Vector2(radius, 0);
        for (int segment = 1; segment <= SegmentCount; segment++)
        {
            float angle = MathF.Tau * segment / SegmentCount;
            var current = centre + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
            Vector2 delta = current - previous;
            float length = delta.Length();
            spriteBatch.Draw(
                _line,
                previous,
                null,
                color,
                MathF.Atan2(delta.Y, delta.X),
                Vector2.Zero,
                new Vector2(length, 1f),
                SpriteEffects.None,
                0f);
            previous = current;
        }
    }

    /// <summary>Releases the line texture.</summary>
    public void Dispose() => _line.Dispose();
}
