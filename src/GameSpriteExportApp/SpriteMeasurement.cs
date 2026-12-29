using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.SpriteFiles;
using State = GameCoreLib.SpriteFiles.GameSpriteDirectionalAnimationState;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using Microsoft.Xna.Framework;
using static GameCoreLib.Render.ModelAlignment;

namespace GameSpriteExportApp;

/// <summary>Fits a common model scale and pivot to the opaque sprite silhouettes.</summary>
internal static class SpriteMeasurement
{
    /// <summary>Measures eight unit headings or the complete operational building silhouette.</summary>
    internal static ModelAlignment Measure(GameSpriteArchive archive, GameEntity entity, List<Vector3> vertices)
    {
        var samples = new List<(Rectangle Sprite, Vector2 Size, Vector2 Center)>();
        if (entity is MobileEntity unit &&
            archive.TryGetDirectionalAnimationSet(unit.DefinitionId, out var set))
        {
            for (int i = 0; i < 256; i += 32)
            {
                byte angle = (byte)i;
                Rectangle sprite = MeasureUnit(archive, unit, set!, angle);
                AddSample(sprite, Yaw(angle));
            }
        }
        else if (entity is StructureEntity structure)
        {
            if (structure is Fence { DefinitionId: >= 115 and <= 117 })
            {
                structure.Direction = 15;
            }

            AddSample(MeasureStructure(archive, structure), ModelPose.BodyYaw(structure));
        }

        if (samples.Count == 0)
        {
            GameSprite sprite = archive.GetSprite(entity.SpriteId);
            AddSample(Bounds(archive, sprite, sprite.Animations[0].Frames[0], Vector2.Zero), 0);
        }

        return Fit(samples);

        // Only the rest pose is measured. Turret turns and walk cycles must never change scale.
        void AddSample(Rectangle sprite, float yaw)
        {
            if (sprite.IsEmpty)
            {
                return;
            }

            Matrix rotation = Matrix.CreateRotationY(yaw);
            Vector2 min = new(float.MaxValue);
            Vector2 max = new(float.MinValue);
            foreach (Vector3 vertex in vertices)
            {
                Vector2 pixel = Project(Vector3.Transform(vertex, rotation));
                min = Vector2.Min(min, pixel);
                max = Vector2.Max(max, pixel);
            }

            samples.Add((sprite, max - min, (min + max) / 2));
        }
    }

    /// <summary>Matches the geometric mean of the width and height ratios without stretching the mesh.</summary>
    internal static ModelAlignment Fit(IReadOnlyList<(Rectangle Sprite, Vector2 Size, Vector2 Center)> samples)
    {
        float sum = 0;
        foreach (var sample in samples)
        {
            sum += MathF.Sqrt(sample.Sprite.Width * sample.Sprite.Height / (sample.Size.X * sample.Size.Y));
        }

        float scale = sum / samples.Count;
        if (!float.IsFinite(scale) || scale <= 0)
        {
            throw new InvalidDataException("The sprite or model has no measurable silhouette.");
        }

        Vector2 offset = Vector2.Zero;
        foreach (var sample in samples)
        {
            Vector2 center = sample.Sprite.Location.ToVector2() + sample.Sprite.Size.ToVector2() / 2;
            offset += center - sample.Center * scale;
        }

        return new ModelAlignment(scale, offset / samples.Count);
    }

    /// <summary>Combines the normal body and its independently attached weapon.</summary>
    private static Rectangle MeasureUnit(GameSpriteArchive archive, MobileEntity unit,
        GameSpriteDirectionalAnimationSet set, byte angle)
    {
        GameSprite sprite = archive.GetSprite(set.Primary.SpriteId);
        GameSpriteFrame? body = FindFrame(sprite, set.Primary, angle);
        if (body is null)
        {
            return Rectangle.Empty;
        }

        Rectangle bounds = Bounds(archive, sprite, body, Vector2.Zero);
        if (set.Secondary is { } layer)
        {
            GameSprite secondary = archive.GetSprite(layer.SpriteId);
            if (FindFrame(secondary, layer, angle) is GameSpriteFrame head)
            {
                Vector2 anchor = LegacyFrameSelection.GetSecondaryAnchor(unit, Vector2.Zero, body);
                bounds = Combine(bounds, Bounds(archive, secondary, head, anchor));
            }
        }

        return bounds;
    }

    /// <summary>Chooses a representative resting or flight frame for one heading.</summary>
    private static GameSpriteFrame? FindFrame(GameSprite sprite, GameSpriteDirectionalAnimationLayer layer,
        byte angle)
    {
        ReadOnlySpan<State> states = [State.IdleOrTurn, State.Idle, State.Flight, State.Normal, State.Move];
        foreach (State state in states)
        {
            if (layer.TryGetBank(state, out var bank) && bank!.GetAnimationIndex(angle) is int index)
            {
                return sprite.Animations.First(animation => animation.Index == index).Frames[0];
            }
        }

        return null;
    }

    /// <summary>Includes production overlays and tower heads, excluding the ground shadow.</summary>
    private static Rectangle MeasureStructure(GameSpriteArchive archive, StructureEntity structure)
    {
        Rectangle bounds = Rectangle.Empty;
        GameSpriteFrame? body = null;
        Rectangle shadow = Rectangle.Empty;
        foreach (var layer in BuildingVisualResolver.Resolve(structure))
        {
            GameSprite sprite = archive.GetSprite(layer.SpriteId);
            GameSpriteFrame frame = LegacyFrameSelection.GetFrame(sprite, layer.AnimationIndex, layer.DirectionTableIndex,
                layer.Direction, layer.FrameIndex, structure, layer.Kind.ToString());
            if (layer.Kind == BuildingVisualLayerKind.Shadow)
            {
                shadow = Bounds(archive, sprite, frame, Vector2.Zero);
                continue;
            }

            body ??= frame;
            Vector2 anchor = layer.Kind == BuildingVisualLayerKind.Secondary
                ? LegacyFrameSelection.GetSecondaryAnchor(structure, Vector2.Zero, body)
                : Vector2.Zero;
            bounds = Combine(bounds, Bounds(archive, sprite, frame, anchor));
        }

        // The altar frame contains stray pixels far beyond the footprint. Its shadow
        // still describes the correct horizontal extent about the placement anchor.
        if (shadow.Width > 0 && bounds.Width > 2 * shadow.Width)
        {
            bounds.X = shadow.X;
            bounds.Width = shadow.Width;
        }

        return bounds;
    }

    /// <summary>Unites two nonempty silhouettes in coordinates relative to the visual anchor.</summary>
    private static Rectangle Combine(Rectangle first, Rectangle second) =>
        first.IsEmpty ? second : second.IsEmpty ? first : Rectangle.Union(first, second);

    /// <summary>Reads actual palette alpha so transparent margins do not affect scale.</summary>
    private static Rectangle Bounds(GameSpriteArchive archive, GameSprite sprite, GameSpriteFrame frame,
        Vector2 anchor)
    {
        string palette = frame.GetPaletteId(playerFaction: GameSpriteFaction.Remnants);
        Color[] pixels = sprite.CreateColoredPixels(frame, archive.GetPalette(palette), false);
        return VisibleBounds(pixels, frame.SourceRectangle.Width,
            anchor.ToPoint() - new Point(frame.OriginX, frame.OriginY));
    }

    /// <summary>Returns the smallest rectangle covering the nontransparent pixels.</summary>
    internal static Rectangle VisibleBounds(Color[] pixels, int width, Point origin)
    {
        int left = width, right = -1, top = pixels.Length, bottom = -1;
        for (int i = 0; i < pixels.Length; i++)
        {
            if (pixels[i].A == 0)
            {
                continue;
            }

            left = Math.Min(left, i % width);
            right = Math.Max(right, i % width);
            top = Math.Min(top, i / width);
            bottom = i / width;
        }

        return right < 0 ? Rectangle.Empty :
            new Rectangle(left + origin.X, top + origin.Y, right - left + 1, bottom - top + 1);
    }
}
