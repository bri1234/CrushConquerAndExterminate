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

using System.Diagnostics.CodeAnalysis;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Ai;

/// <summary>
/// Holds every registered computer-player play style.
/// </summary>
/// <remarks>
/// Registration is expected to happen during start-up on the thread that later runs the match.
/// The catalog is not synchronized because nothing registers a play style while a match is
/// running.
/// </remarks>
public static class PlayerAiCatalog
{
    private static readonly Dictionary<string, IPlayerAiFactory> FactoriesById =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a player's economy using the selected AI's factors, or normal values without an AI.</summary>
    public static PlayerProductionState CreateProductionState(
        int playerId,
        GameSpriteFaction faction,
        int resources,
        int maximumTechnologyLevel,
        PlayerAiSelection? selection,
        MultiplayerAiSkill skill)
    {
        IPlayerAiFactory? factory = null;
        if (selection is not null && !TryGet(selection.FactoryId, out factory))
        {
            throw new InvalidOperationException(
                $"The computer-player style '{selection.FactoryId}' for slot {playerId} is not registered.");
        }

        AiSkillSettings? settings = factory?.GetSkillSettings(skill);
        return new PlayerProductionState(playerId, faction, resources, maximumTechnologyLevel,
            settings?.CostPercent ?? 100, settings?.TimePercent ?? 100);
    }

    /// <summary>Gets every registered play style ordered by identifier.</summary>
    public static IReadOnlyList<IPlayerAiFactory> All =>
        Array.AsReadOnly(FactoriesById.Values
            .OrderBy(factory => factory.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    /// <summary>
    /// Adds one play style.
    /// </summary>
    /// <param name="factory">The play style to make selectable.</param>
    public static void Register(IPlayerAiFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        if (string.IsNullOrWhiteSpace(factory.Id))
        {
            throw new ArgumentException("A play style requires a non-empty identifier.", nameof(factory));
        }

        if (!FactoriesById.TryAdd(factory.Id, factory))
        {
            throw new ArgumentException(
                $"A computer-player factory with identifier '{factory.Id}' is already registered.",
                nameof(factory));
        }
    }

    /// <summary>
    /// Looks up one registered play style.
    /// </summary>
    /// <param name="id">The play-style identifier, compared case-insensitively.</param>
    /// <param name="factory">Receives the registered play style.</param>
    /// <returns>Whether the identifier is registered.</returns>
    public static bool TryGet(string id, [NotNullWhen(true)] out IPlayerAiFactory? factory)
    {
        ArgumentNullException.ThrowIfNull(id);
        return FactoriesById.TryGetValue(id, out factory);
    }

    /// <summary>
    /// Lists every selectable computer player in a stable user-interface order.
    /// </summary>
    /// <remarks>
    /// Registration happens once during start-up, so a caller may keep the returned snapshot for
    /// as long as it needs a stable list, such as while a lobby cycles through the options.
    /// </remarks>
    /// <returns>One option per factory, or per named configuration of a factory.</returns>
    public static IReadOnlyList<PlayerAiOption> CreateOptions()
    {
        var options = new List<PlayerAiOption>();
        foreach (IPlayerAiFactory factory in All)
        {
            IReadOnlyList<PlayerAiConfiguration> configurations =
                (factory as IPlayerAiConfigurationCatalog)?.Configurations ?? [];
            if (configurations.Count == 0)
            {
                options.Add(new PlayerAiOption(
                    new PlayerAiSelection(factory.Id),
                    factory.DisplayName));
                continue;
            }

            options.AddRange(configurations.Select(configuration => new PlayerAiOption(
                new PlayerAiSelection(factory.Id, configuration.Id),
                $"{factory.DisplayName} / {configuration.DisplayName}")));
        }

        return options.AsReadOnly();
    }

    /// <summary>
    /// Creates one computer player of the requested play style.
    /// </summary>
    /// <param name="selection">The selected factory and its optional configuration.</param>
    /// <param name="setup">The lobby slot the created instance controls.</param>
    /// <returns>The computer player driving that slot.</returns>
    public static IPlayerAi Create(PlayerAiSelection selection, AiPlayerSetup setup)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(setup);
        if (!TryGet(selection.FactoryId, out IPlayerAiFactory? factory))
        {
            throw new ArgumentException(
                $"The computer-player style '{selection.FactoryId}' is not registered.",
                nameof(selection));
        }

        return factory.Create(setup, selection.ConfigurationId);
    }
}
