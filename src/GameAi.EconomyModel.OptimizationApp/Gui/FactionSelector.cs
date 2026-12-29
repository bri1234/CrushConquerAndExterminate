using GameCoreLib.SpriteFiles;
using ImGuiNET;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Draws the faction selection shared by the simulation and optimization tabs.</summary>
internal static class FactionSelector
{
    private static readonly GameSpriteFaction[] Factions =
        [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];

    /// <summary>Draws a combo box that selects one of the playable factions.</summary>
    public static void Draw(ref GameSpriteFaction faction)
    {
        bool open = ImGui.BeginCombo("Faction", faction.ToString());
        if (!open)
        {
            UiTooltip.Show("Choose the faction whose units and buildings are used.");
            return;
        }
        foreach (GameSpriteFaction candidate in Factions)
        {
            if (ImGui.Selectable(candidate.ToString(), faction == candidate))
            {
                faction = candidate;
            }

            UiTooltip.Show($"Use {candidate} definitions for this run.");
            if (faction == candidate)
            {
                ImGui.SetItemDefaultFocus();
            }
        }
        ImGui.EndCombo();
    }
}
