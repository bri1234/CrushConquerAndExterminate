/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;

namespace GameApp.Networking;

/// <summary>Reconstructs a saved computer player with one documented deterministic fallback.</summary>
/// <remarks>
/// A missing preset falls back to the selected factory's default configuration. A missing or
/// unusable factory falls back to the legacy shipped factory. Fresh lobby selections remain
/// strict; this policy applies only while a saved match is reconstructed.
/// </remarks>
internal static class SavedPlayerAiResolver
{
    /// <summary>Creates the saved AI or its deterministic default replacement.</summary>
    /// <param name="selection">The factory and preset stored by the save game.</param>
    /// <param name="setup">The reconstructed player slot and original deterministic seed.</param>
    /// <param name="resolvedSelection">The selection that actually created the player.</param>
    /// <returns>A fresh AI whose memory will be rebuilt from its first legal world view.</returns>
    internal static IPlayerAi Create(
        PlayerAiSelection selection,
        AiPlayerSetup setup,
        out PlayerAiSelection resolvedSelection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(setup);
        if (PlayerAiCatalog.TryGet(selection.FactoryId, out IPlayerAiFactory? selectedFactory))
        {
            try
            {
                IPlayerAi player = selectedFactory.Create(setup, selection.ConfigurationId);
                resolvedSelection = selection;
                return player;
            }
            catch (Exception exception) when (
                selection.ConfigurationId is not null && !IsFatal(exception))
            {
                try
                {
                    IPlayerAi player = selectedFactory.Create(setup, configurationId: null);
                    resolvedSelection = new PlayerAiSelection(selection.FactoryId);
                    return player;
                }
                catch (Exception fallbackException) when (!IsFatal(fallbackException))
                {
                    // The selected implementation cannot reconstruct even its default.
                }
            }
            catch (Exception exception) when (!IsFatal(exception))
            {
                // A saved implementation which can no longer initialize is treated as unusable.
            }
        }

        if (!PlayerAiCatalog.TryGet(
                PlayerAiSelection.LegacyDefaultFactoryId,
                out IPlayerAiFactory? fallbackFactory))
        {
            throw new InvalidOperationException(
                $"Cannot resume computer player {setup.PlayerId}: saved factory " +
                $"'{selection.FactoryId}' is unavailable and fallback factory " +
                $"'{PlayerAiSelection.LegacyDefaultFactoryId}' is not registered.");
        }

        try
        {
            IPlayerAi fallback = fallbackFactory.Create(setup, configurationId: null);
            resolvedSelection = PlayerAiSelection.LegacyDefault;
            return fallback;
        }
        catch (Exception exception) when (!IsFatal(exception))
        {
            throw new InvalidOperationException(
                $"Cannot resume computer player {setup.PlayerId}: fallback factory " +
                $"'{PlayerAiSelection.LegacyDefaultFactoryId}' rejected its default configuration.",
                exception);
        }
    }

    /// <summary>Determines whether continuing in the current process would be unsafe.</summary>
    /// <param name="exception">The factory exception to classify.</param>
    /// <returns>Whether the failure must cross the resume fallback boundary.</returns>
    private static bool IsFatal(Exception exception) =>
        exception is AccessViolationException or AppDomainUnloadedException or
            BadImageFormatException or CannotUnloadAppDomainException or OutOfMemoryException or
            StackOverflowException;
}
