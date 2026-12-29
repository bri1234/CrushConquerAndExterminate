using Microsoft.Xna.Framework.Input;

namespace GameApp.UI;

/// <summary>Collects hover feedback for one frame and avoids repeatedly setting the system cursor.</summary>
internal static class UiPointer
{
    private static bool _wasHand;
    internal static bool Hand { get; set; }

    /// <summary>Restores the default cursor when leaving a clickable control.</summary>
    internal static void Apply()
    {
        if (_wasHand == Hand) return;
        Mouse.SetCursor(Hand ? MouseCursor.Hand : MouseCursor.Arrow);
        _wasHand = Hand;
    }
}
