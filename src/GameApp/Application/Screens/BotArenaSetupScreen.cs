using GameApp.UI;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace GameApp.Application.Screens;

/// <summary>Collects bot settings immediately before the simulated arena starts.</summary>
internal sealed class BotArenaSetupScreen : ApplicationScreenBase
{
    private readonly Action<BotArenaOptions> _start;
    private readonly Action _back;
    private BotArenaSetupRenderer? _renderer;

    /// <summary>Gets the editable settings retained while this application is open.</summary>
    internal BotArenaSetupState State { get; } = new();

    /// <summary>Gets the message shown below the controls.</summary>
    internal string Status { get; private set; } = "Choose the bot settings, then start the arena.";

    /// <inheritdoc/>
    public override ApplicationScreen Id => ApplicationScreen.BotArenaSetup;

    /// <summary>Creates the setup screen with navigation callbacks.</summary>
    internal BotArenaSetupScreen(Action<BotArenaOptions> start, Action back)
    {
        _start = start ?? throw new ArgumentNullException(nameof(start));
        _back = back ?? throw new ArgumentNullException(nameof(back));
    }

    /// <summary>Creates the graphics used by the setup screen.</summary>
    internal void LoadContent(GraphicsDevice graphicsDevice) => _renderer = new BotArenaSetupRenderer(graphicsDevice);

    /// <summary>Shows a startup error without losing the chosen settings.</summary>
    internal void SetStatus(string status) => Status = status;

    /// <summary>Restores the regular prompt when returning from a finished arena run.</summary>
    internal void PrepareReturn() => Status = "Choose the bot settings, then start the arena.";

    /// <inheritdoc/>
    public override void ProcessLeftClick(Point mousePosition, UiMetrics metrics)
    {
        if (BotArenaSetupRenderer.GetActionBounds(metrics, 0).Contains(mousePosition))
        {
            if (State.TryCreateOptions(out BotArenaOptions? options, out string? error))
            {
                _start(options!);
            }
            else
            {
                Status = error!;
            }
            return;
        }

        if (BotArenaSetupRenderer.GetActionBounds(metrics, 1).Contains(mousePosition))
        {
            _back();
            return;
        }

        for (int row = 0; row < State.VisibleSettings.Count; row++)
        {
            if (!BotArenaSetupRenderer.GetRowBounds(metrics, row).Contains(mousePosition))
            {
                continue;
            }

            if (!State.IsTextInputRow(row))
            {
                State.Cycle(row, 1);
            }
            else
            {
                State.Focus(row);
            }
            Status = "Choose the bot settings, then start the arena.";
            return;
        }
    }

    /// <inheritdoc/>
    public override void ProcessRightClick(Point mousePosition, UiMetrics metrics)
    {
        for (int row = 0; row < State.VisibleSettings.Count; row++)
        {
            if (BotArenaSetupRenderer.GetRowBounds(metrics, row).Contains(mousePosition))
            {
                if (!State.IsTextInputRow(row))
                {
                    State.Cycle(row, -1);
                }
                return;
            }
        }
    }

    /// <summary>Applies one typed character to the focused numeric setting.</summary>
    internal void ApplyCharacter(char character) => State.ApplyCharacter(character);

    /// <summary>Applies text navigation and clipboard shortcuts to the focused numeric setting.</summary>
    internal void ProcessTextNavigation(TextInputController textInput, KeyboardEdge keyboard)
    {
        if (State.FocusedInput is { } input)
        {
            textInput.ProcessKeys(input, keyboard, State.ApplyText);
        }
    }

    /// <inheritdoc/>
    public override void Draw(SpriteBatch spriteBatch, SpriteFont font, Point mousePosition, UiMetrics metrics) =>
        _renderer?.Draw(spriteBatch, font, State, Status, mousePosition, metrics);
}
