using ImGuiNET;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Shows short explanations for the most recently drawn UI item.</summary>
internal static class UiTooltip
{
    /// <summary>Shows a tooltip while the item is hovered, including when it is disabled.</summary>
    public static void Show(string explanation)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.SetTooltip(explanation);
        }
    }
}
