namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Prevents training and diagnostic commands from overwriting previous experiments.</summary>
internal static class ExperimentDirectory
{
    /// <summary>Checks the output location without creating it or changing existing contents.</summary>
    /// <param name="path">The intended experiment directory.</param>
    /// <param name="requireNew">Whether even an existing empty directory must be rejected.</param>
    internal static void EnsureAvailable(string path, bool requireNew = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (File.Exists(path) || Directory.Exists(path) &&
            (requireNew || Directory.EnumerateFileSystemEntries(path).Any()))
        {
            throw new IOException(requireNew
                ? "Use a new output directory."
                : "Use a new or empty output directory to preserve earlier runs.");
        }
    }

    /// <summary>Creates an experiment directory only after verifying that no previous output is present.</summary>
    internal static void Create(string path, bool requireNew = false)
    {
        EnsureAvailable(path, requireNew);
        Directory.CreateDirectory(path);
    }
}
