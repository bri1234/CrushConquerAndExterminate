using Microsoft.Xna.Framework.Graphics;

namespace GameApp.UI;

/// <summary>Owns the two button textures for one dialog.</summary>
internal sealed class DialogButtonTextures : IDisposable
{
    private readonly Texture2D _normal;
    private readonly Texture2D _hovered;

    /// <summary>Creates the button surfaces at their reference size.</summary>
    internal DialogButtonTextures(GraphicsDevice device, int width, int height)
    {
        _normal = IndustrialTextureFactory.CreateButton(device, width, height, hovered: false);
        _hovered = IndustrialTextureFactory.CreateButton(device, width, height, hovered: true);
    }

    /// <summary>Returns the surface for the current pointer state.</summary>
    internal Texture2D Get(bool hovered) => hovered ? _hovered : _normal;

    /// <inheritdoc/>
    public void Dispose()
    {
        _hovered.Dispose();
        _normal.Dispose();
    }
}
