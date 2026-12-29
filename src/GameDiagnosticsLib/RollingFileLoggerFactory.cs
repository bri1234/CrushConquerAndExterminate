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

using Microsoft.Extensions.Logging;
using Serilog;

namespace GameDiagnosticsLib;

/// <summary>
/// Creates the file-backed logging infrastructure shared by all applications of this solution.
/// </summary>
public static class RollingFileLoggerFactory
{
    private const long LogFileSizeLimitBytes = 10 * 1024 * 1024;
    private const int RetainedLogFileCount = 14;

    /// <summary>
    /// Gets the directory used when no explicit log directory is configured.
    /// </summary>
    /// <returns>The directory log files are written to when no directory is configured.</returns>
    public static string GetDefaultLogDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CrushConquerAndExterminate",
        "Logs");

    /// <summary>
    /// Creates a logger factory that writes structured events to rolling log files.
    /// </summary>
    /// <param name="applicationName">The application name recorded in every log event.</param>
    /// <param name="logFilePrefix">The log file name prefix, for example <c>game-</c>.</param>
    /// <param name="logDirectory">
    /// The optional log directory, or <see langword="null"/> for the application data directory.
    /// </param>
    /// <returns>The configured logger factory.</returns>
    public static ILoggerFactory Create(
        string applicationName,
        string logFilePrefix,
        string? logDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationName);
        ArgumentException.ThrowIfNullOrWhiteSpace(logFilePrefix);
        logDirectory ??= GetDefaultLogDirectory();
        Directory.CreateDirectory(logDirectory);

        Serilog.ILogger logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .Enrich.WithProperty("Application", applicationName)
            .WriteTo.File(
                Path.Combine(logDirectory, logFilePrefix + ".log"),
                rollingInterval: RollingInterval.Day,
                rollOnFileSizeLimit: true,
                fileSizeLimitBytes: LogFileSizeLimitBytes,
                retainedFileCountLimit: RetainedLogFileCount,
                outputTemplate:
                    "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] " +
                    "({Application}/{SourceContext}) {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        return LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Debug);
            builder.AddSerilog(logger, dispose: true);
        });
    }
}
