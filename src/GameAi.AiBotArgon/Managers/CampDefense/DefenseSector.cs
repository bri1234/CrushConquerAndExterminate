/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.CampDefense;

/// <summary>A camp approach with several separated firing positions.</summary>
internal sealed class DefenseSector
{
    /// <summary>Gets the sector identifier shared by its positions.</summary>
    internal int Id { get; }

    /// <summary>Gets the feature watched from this sector.</summary>
    internal DefensePositionKind Kind { get; }

    /// <summary>Gets the priority used when defenders are scarce.</summary>
    internal int Priority { get; }

    /// <summary>Gets the center used to locate nearby attacks.</summary>
    internal Point Center { get; }

    /// <summary>Gets a free post near the center where groups gather before taking their posts.</summary>
    internal Point Staging { get; }

    /// <summary>Gets the desired number of permanent defenders.</summary>
    internal int Minimum { get; }

    /// <summary>Gets the number of positions that can be filled with the required spacing.</summary>
    internal int Capacity { get; }

    /// <summary>Creates a sector from positions prepared for one approach.</summary>
    /// <param name="positions">The nonempty positions of one sector.</param>
    /// <param name="previous">The sector identity to preserve after replanning.</param>
    /// <param name="extraMinimum">The defenders the configuration adds to the minimum of an approach.</param>
    internal DefenseSector(IReadOnlyList<DefensePosition> positions, DefenseSector? previous = null,
        int extraMinimum = 0)
    {
        DefensePosition first = positions[0];
        Id = first.SectorId;
        Kind = previous?.Kind ?? first.Kind;
        Priority = previous?.Priority ?? first.Priority;
        DefensePosition[] frontline = positions
            .Where(position => position.Kind != DefensePositionKind.Support)
            .ToArray();
        IReadOnlyList<DefensePosition> centerPositions = frontline.Length > 0 ? frontline : positions;
        Center = previous is not null && frontline.Length == 0 ? previous.Center : new Point(
            (int)Math.Round(centerPositions.Average(position => position.Anchor.X)),
            (int)Math.Round(centerPositions.Average(position => position.Anchor.Y)));
        Point center = Center;
        Staging = previous is not null && frontline.Length == 0 ? previous.Staging : centerPositions
            .OrderBy(position => Math.Max(Math.Abs(position.Anchor.X - center.X),
                Math.Abs(position.Anchor.Y - center.Y)))
            .First().Anchor;

        var separated = new List<Point>();
        foreach (DefensePosition position in positions)
        {
            if (separated.All(anchor => Math.Max(
                    Math.Abs(anchor.X - position.Anchor.X),
                    Math.Abs(anchor.Y - position.Anchor.Y)) >= 3))
            {
                separated.Add(position.Anchor);
            }
        }

        Capacity = separated.Count;
        int desired = Kind switch
        {
            DefensePositionKind.Passage => 4,
            DefensePositionKind.Cliff => 3,
            DefensePositionKind.OpenRoute => 3,
            _ => 3,
        };
        Minimum = Math.Min(desired + extraMinimum, Capacity);
    }

    /// <summary>Preserves a sector's identity when it temporarily has no usable post.</summary>
    /// <param name="previous">The sector before replanning.</param>
    internal DefenseSector(DefenseSector previous)
    {
        Id = previous.Id;
        Kind = previous.Kind;
        Priority = previous.Priority;
        Center = previous.Center;
        Staging = previous.Staging;
        Capacity = 0;
        Minimum = 0;
    }
}
