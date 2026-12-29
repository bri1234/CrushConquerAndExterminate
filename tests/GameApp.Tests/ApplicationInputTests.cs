using GameApp.Application;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Xunit;

namespace GameApp.Tests;

/// <summary>Verifies edge detection across normal and reduced frames.</summary>
public sealed class ApplicationInputTests
{
    /// <summary>A held button must not produce another action until it has been released.</summary>
    [Fact]
    public void HeldButtonsDoNotRepeatAcrossFrames()
    {
        var input = new ApplicationInput();
        var mouse = new MouseState(34, 18, 0, ButtonState.Pressed, ButtonState.Released,
            ButtonState.Pressed, ButtonState.Released, ButtonState.Released);
        var keyboard = new KeyboardState(Keys.Escape);
        var pad = new GamePadState(Vector2.Zero, Vector2.Zero, 0, 0, Buttons.Back);

        Assert.True(input.LeftClicked(mouse));
        Assert.True(input.RightClicked(mouse));
        Assert.True(input.KeysSinceLastFrame(keyboard).IsNewPress(Keys.Escape));
        Assert.True(input.BackPressed(pad));

        input.Remember(mouse, keyboard, pad);
        Assert.Equal(mouse.Position, input.PreviousMouse.Position);
        Assert.False(input.LeftClicked(mouse));
        Assert.False(input.RightClicked(mouse));
        Assert.False(input.KeysSinceLastFrame(keyboard).IsNewPress(Keys.Escape));
        Assert.False(input.BackPressed(pad));

        input.Remember(default, default, default);
        Assert.True(input.LeftClicked(mouse));
        Assert.True(input.RightClicked(mouse));
        Assert.True(input.KeysSinceLastFrame(keyboard).IsNewPress(Keys.Escape));
        Assert.True(input.BackPressed(pad));
    }
}
