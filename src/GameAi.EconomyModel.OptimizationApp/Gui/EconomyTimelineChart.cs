using System.Numerics;
using GameAi.BuildOrder;
using ImGuiNET;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Draws economic time series and the start-to-completion interval of each build-order step.</summary>
internal static class EconomyTimelineChart
{
    private static readonly Vector4 ResourcesColor = new(0.30f, 0.80f, 0.95f, 1f);
    private static readonly Vector4 IncomeColor = new(1f, 0.76f, 0.28f, 1f);
    private static readonly Vector4 StepColor = new(0.34f, 0.76f, 0.50f, 1f);

    /// <summary>Shows both financial curves and a build-step timeline using game ticks as the shared time coordinate.</summary>
    public static void Draw(SimulationOutcome outcome)
    {
        ImGui.Separator();
        ImGui.TextUnformatted("Resources and cumulative earned resources over time");
        ImGui.TextColored(ResourcesColor, "Available resources");
        ImGui.SameLine();
        ImGui.TextColored(IncomeColor, "Earned (oil + passive)");
        DrawFinances(outcome);

        ImGui.Separator();
        ImGui.TextUnformatted("Build order: start to completion (hover a bar for exact times)");
        DrawSteps(outcome);
    }

    /// <summary>Draws the resource balance and cumulative income against actual simulation time.</summary>
    private static void DrawFinances(SimulationOutcome outcome)
    {
        var samples = outcome.Model.History;
        if (samples.Count == 0)
        {
            return;
        }

        Vector2 size = new(Math.Max(440f, ImGui.GetContentRegionAvail().X), 250f);
        ImGui.InvisibleButton("Financial timeline", size);
        Vector2 position = ImGui.GetItemRectMin();
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(position, position + size, ImGui.GetColorU32(new Vector4(0.08f, 0.10f, 0.13f, 1f)));

        float left = position.X + 76f, right = position.X + size.X - 16f;
        float top = position.Y + 18f, bottom = position.Y + size.Y - 32f;
        int finalTick = Math.Max(1, outcome.Model.FinalTick);
        long maximum = Math.Max(1, samples.Max(sample => Math.Max(sample.Resources, sample.TotalIncome)));

        for (int line = 0; line <= 4; line++)
        {
            float y = bottom - (bottom - top) * line / 4f;
            draw.AddLine(new(left, y), new(right, y), ImGui.GetColorU32(new Vector4(0.35f, 0.39f, 0.43f, 0.45f)));
            draw.AddText(new(position.X + 4f, y - 7f), ImGui.GetColorU32(ImGuiCol.TextDisabled),
                $"{maximum * line / 4:N0}");
        }

        for (int mark = 0; mark <= 4; mark++)
        {
            float x = left + (right - left) * mark / 4f;
            draw.AddLine(new(x, top), new(x, bottom), ImGui.GetColorU32(new Vector4(0.35f, 0.39f, 0.43f, 0.25f)));
            float seconds = finalTick * mark / 4f / outcome.Definitions.TicksPerSecond;
            draw.AddText(new(x - 12f, bottom + 7f), ImGui.GetColorU32(ImGuiCol.TextDisabled), $"{seconds:0}s");
        }

        DrawSeries(draw, samples, sample => sample.Resources, ResourcesColor, finalTick, maximum, left, right, top, bottom);
        DrawSeries(draw, samples, sample => sample.TotalIncome, IncomeColor, finalTick, maximum, left, right, top, bottom);

        if (!ImGui.IsItemHovered())
        {
            return;
        }

        float mouseX = ImGui.GetIO().MousePos.X;
        if (mouseX < left || mouseX > right)
        {
            return;
        }

        int tick = (int)Math.Round((mouseX - left) / (right - left) * finalTick);
        var nearest = samples.MinBy(sample => Math.Abs(sample.Tick - tick))!;
        float cursorX = left + (right - left) * nearest.Tick / finalTick;
        draw.AddLine(new(cursorX, top), new(cursorX, bottom), ImGui.GetColorU32(ImGuiCol.Text), 1f);
        ImGui.SetTooltip($"Tick {nearest.Tick} ({nearest.Tick / (float)outcome.Definitions.TicksPerSecond:0.0}s)\n" +
            $"Resources: {nearest.Resources:N0}\nEarned total: {nearest.TotalIncome:N0}\n" +
            $"Oil: {nearest.TankerIncome:N0}  Passive: {nearest.PassiveIncome:N0}");
    }

    /// <summary>Draws a bounded number of segments so long fixed-horizon runs remain responsive.</summary>
    private static void DrawSeries(ImDrawListPtr draw, IReadOnlyList<EconomySample> samples, Func<EconomySample, long> value,
        Vector4 color, int finalTick, long maximum, float left, float right, float top, float bottom)
    {
        int stride = Math.Max(1, samples.Count / Math.Max(1, (int)(right - left)));
        Vector2 previous = Point(samples[0]);
        for (int i = stride; i < samples.Count; i += stride)
        {
            Vector2 current = Point(samples[i]);
            draw.AddLine(previous, current, ImGui.GetColorU32(color), 2f);
            previous = current;
        }
        draw.AddLine(previous, Point(samples[^1]), ImGui.GetColorU32(color), 2f);

        Vector2 Point(EconomySample sample) => new(
            left + (right - left) * sample.Tick / finalTick,
            bottom - (bottom - top) * (float)value(sample) / maximum);
    }

    /// <summary>Draws each normalized step as a bar from its first start tick to its completion tick.</summary>
    private static void DrawSteps(SimulationOutcome outcome)
    {
        if (!ImGui.BeginTable("Build step timeline", 2, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg |
            ImGuiTableFlags.ScrollY | ImGuiTableFlags.Resizable, new Vector2(0, Math.Min(440, 38 + 25 * outcome.Steps.Count))))
        {
            return;
        }

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Step", ImGuiTableColumnFlags.WidthFixed, 220f);
        ImGui.TableSetupColumn("Time: 0 to final tick");
        ImGui.TableHeadersRow();

        int finalTick = Math.Max(1, outcome.Model.FinalTick);
        for (int i = 0; i < outcome.Steps.Count; i++)
        {
            BuildStepProgress step = outcome.Steps[i];
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextUnformatted($"{i + 1}. {outcome.StepTokens[i]}");
            ImGui.TableSetColumnIndex(1);

            float width = Math.Max(100f, ImGui.GetContentRegionAvail().X - 8f);
            ImGui.InvisibleButton($"##Step{i}", new Vector2(width, 18f));
            Vector2 start = ImGui.GetItemRectMin();
            Vector2 end = ImGui.GetItemRectMax();
            var draw = ImGui.GetWindowDrawList();
            float centerY = (start.Y + end.Y) / 2f;
            draw.AddLine(new(start.X, centerY), new(end.X, centerY), ImGui.GetColorU32(ImGuiCol.Border));
            if (step.StartTick is int startTick)
            {
                float from = start.X + width * Math.Min(startTick, finalTick) / finalTick;
                float to = start.X + width * Math.Min(step.CompletionTick ?? finalTick, finalTick) / finalTick;
                draw.AddRectFilled(new(from, start.Y + 3f), new(Math.Max(from + 3f, to), end.Y - 3f),
                    ImGui.GetColorU32(StepColor));
            }

            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip($"{outcome.StepTokens[i]}\nStart: {step.StartTick?.ToString() ?? "not started"}\n" +
                    $"Completed: {step.CompletionTick?.ToString() ?? "open"}" +
                    (step.SkipReason is null ? "" : $"\nSkipped: {step.SkipReason}"));
            }
        }
        ImGui.EndTable();
    }
}
