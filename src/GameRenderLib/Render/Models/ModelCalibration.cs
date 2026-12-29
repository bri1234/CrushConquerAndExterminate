namespace GameCoreLib.Render;

/// <summary>Offline measurements in unzoomed world pixels shared by every LOD of one model.</summary>
internal sealed record ModelCalibration(float Scale, float OffsetX, float OffsetY, float Diameter,
    float ShadowWidth, float ShadowHeight, float Bottom, float Top)
{
    internal Vector2 Offset => new(OffsetX, OffsetY);
    internal Vector2 ShadowSize => new(ShadowWidth, ShadowHeight);

    /// <summary>Only accept a complete, usable projection, including the construction interval.</summary>
    internal bool IsValid => Scale > 0 && Diameter > 0 && ShadowWidth > 0 && ShadowHeight > 0 && Top > Bottom &&
        float.IsFinite(Scale + Diameter + ShadowWidth + ShadowHeight + MathF.Abs(OffsetX) + MathF.Abs(OffsetY)
            + MathF.Abs(Bottom) + MathF.Abs(Top));
}
