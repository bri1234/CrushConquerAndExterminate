namespace GameCoreLib.Render;

/// <summary>One stable conversion from GLB coordinates to unzoomed map pixels per definition.</summary>
internal readonly record struct ModelAlignment(float Scale, Vector2 Offset)
{
    internal const float SinElevation = 0.577350269f;
    internal const float CosElevation = 0.816496581f;

    /// <summary>Converts a clockwise screen heading to the model's positive Z forward axis.</summary>
    internal static float Yaw(byte angle)
    {
        float radians = angle * MathF.Tau / 256;
        return MathF.Atan2(MathF.Sin(radians), -MathF.Cos(radians) / SinElevation);
    }

    /// <summary>Projects a map anchor onto the camera's ground plane.</summary>
    internal static Vector3 Ground(Vector2 point) => new(point.X, 0, point.Y / SinElevation);

    /// <summary>Projects one rotated model vertex onto the map.</summary>
    internal static Vector2 Project(Vector3 point) =>
        new(point.X, point.Z * SinElevation - point.Y * CosElevation);
}
