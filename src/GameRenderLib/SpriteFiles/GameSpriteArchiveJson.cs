/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Provides strict JSON settings and document conversions for CCS archives.
/// </summary>
internal static class GameSpriteArchiveJson
{
    /// <summary>
    /// Gets the strict JSON settings shared by the CCS saver and loader.
    /// </summary>
    internal static JsonSerializerOptions Options { get; } = CreateOptions();

    /// <summary>
    /// Converts imported archive data into sprite, palette, and sprite-link JSON documents.
    /// </summary>
    /// <param name="data">The imported archive data.</param>
    /// <returns>The sprite, palette, and sprite-link documents.</returns>
    internal static (
        SpriteDocument[] Sprites,
        PaletteDocument[] Palettes,
        SpriteLinkDocument[] SpriteLinks,
        DirectionalAnimationSetDocument[] DirectionalAnimationSets,
        PrototypeAnimationSetDocument[] PrototypeAnimationSets) CreateDocuments(
        GameSpriteArchiveData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return (
            data.Sprites.Select(CreateSpriteDocument).ToArray(),
            data.Palettes.Select(CreatePaletteDocument).ToArray(),
            data.SpriteLinks.Select(link => new SpriteLinkDocument
            {
                DefinitionId = link.DefinitionId,
                PrimarySpriteId = link.PrimarySpriteId,
                SecondarySpriteId = link.SecondarySpriteId,
            }).ToArray(),
            data.DirectionalAnimationSets.Select(CreateDirectionalAnimationSetDocument).ToArray(),
            data.PrototypeAnimationSets.Select(set => new PrototypeAnimationSetDocument
            {
                WeaponIndex = set.WeaponIndex,
                Layer = CreateDirectionalAnimationLayerDocument(set.Layer),
            }).ToArray());
    }

    /// <summary>
    /// Parses one <c>#AARRGGBB</c> color string.
    /// </summary>
    /// <param name="value">The color string to parse.</param>
    /// <returns>The parsed color in <c>0xAARRGGBB</c> format.</returns>
    internal static uint ParseColor(string value)
    {
        if (value is null ||
            value.Length != 9 ||
            value[0] != '#' ||
            !uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint color))
        {
            throw new InvalidDataException($"Invalid CCS palette color '{value}'.");
        }

        return color;
    }

    /// <summary>
    /// Converts one imported sprite into its JSON document.
    /// </summary>
    /// <param name="sprite">The imported sprite.</param>
    /// <returns>The serializable sprite document.</returns>
    private static SpriteDocument CreateSpriteDocument(GameSpriteData sprite)
    {
        return new SpriteDocument
        {
            Id = sprite.Id,
            Name = sprite.Name,
            Category = sprite.Category,
            Faction = sprite.Faction,
            Image = GameSpriteArchiveFileFormat.GetSpriteImageEntryName(sprite.Id),
            ImageWidth = sprite.ImageWidth,
            ImageHeight = sprite.ImageHeight,
            Animations = sprite.Animations.Select(CreateAnimationDocument).ToArray(),
            DirectionTables = sprite.DirectionTables.Select(table => new DirectionTableDocument
            {
                Index = table.Index,
                AnimationIndicesByDirection = table.AnimationIndicesByDirection.ToArray(),
            }).ToArray(),
        };
    }

    /// <summary>
    /// Converts one imported animation into its JSON document.
    /// </summary>
    /// <param name="animation">The imported animation.</param>
    /// <returns>The serializable animation document.</returns>
    private static AnimationDocument CreateAnimationDocument(GameSpriteAnimation animation)
    {
        return new AnimationDocument
        {
            Index = animation.Index,
            SequenceOffset = animation.SequenceOffset,
            TimingRaw = animation.TimingRaw,
            Terminator = animation.Terminator,
            Frames = animation.Frames.Select(CreateFrameDocument).ToArray(),
        };
    }

    /// <summary>
    /// Converts one directional animation set into its JSON document.
    /// </summary>
    /// <param name="set">The directional animation set.</param>
    /// <returns>The serializable document.</returns>
    private static DirectionalAnimationSetDocument CreateDirectionalAnimationSetDocument(
        GameSpriteDirectionalAnimationSet set) =>
        new()
        {
            DefinitionId = set.DefinitionId,
            Primary = CreateDirectionalAnimationLayerDocument(set.Primary),
            Secondary = set.Secondary is null
                ? null
                : CreateDirectionalAnimationLayerDocument(set.Secondary),
        };

    /// <summary>
    /// Converts one directional animation layer into its JSON document.
    /// </summary>
    /// <param name="layer">The directional animation layer.</param>
    /// <returns>The serializable document.</returns>
    private static DirectionalAnimationLayerDocument CreateDirectionalAnimationLayerDocument(
        GameSpriteDirectionalAnimationLayer layer) =>
        new()
        {
            SpriteId = layer.SpriteId,
            Banks = layer.Banks.Select(bank => new DirectionalAnimationBankDocument
            {
                State = bank.State,
                AnimationIndicesByDirection = bank.AnimationIndicesByDirection.ToArray(),
            }).ToArray(),
        };

    /// <summary>
    /// Converts one imported frame into its JSON document.
    /// </summary>
    /// <param name="frame">The imported frame.</param>
    /// <returns>The serializable frame document.</returns>
    private static FrameDocument CreateFrameDocument(GameSpriteFrame frame)
    {
        return new FrameDocument
        {
            Index = frame.Index,
            X = frame.SourceRectangle.X,
            Y = frame.SourceRectangle.Y,
            Width = frame.SourceRectangle.Width,
            Height = frame.SourceRectangle.Height,
            OriginX = frame.OriginX,
            OriginY = frame.OriginY,
            CollisionBoxes = frame.CollisionBoxes.ToArray(),
            AttachmentPoints = frame.AttachmentPoints.ToArray(),
            PaletteSelections = frame.PaletteSelections.Select(selection => new PaletteSelectionDocument
            {
                Role = selection.Role,
                Binding = selection.Binding,
                PaletteIds = selection.PaletteIds.ToArray(),
            }).ToArray(),
        };
    }

    /// <summary>
    /// Converts one imported palette into its JSON document.
    /// </summary>
    /// <param name="palette">The imported palette.</param>
    /// <returns>The serializable palette document.</returns>
    private static PaletteDocument CreatePaletteDocument(GameSpritePalette palette)
    {
        return new PaletteDocument
        {
            Id = palette.Id,
            PaletteSet = palette.PaletteSet,
            Faction = palette.Faction,
            PlayerColor = palette.PlayerColor,
            Colors = palette.ColorsArgb.Select(color => $"#{color:X8}").ToArray(),
        };
    }

    /// <summary>
    /// Creates strict, human-readable JSON serializer settings for CCS documents.
    /// </summary>
    /// <returns>The configured serializer options.</returns>
    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }
}
