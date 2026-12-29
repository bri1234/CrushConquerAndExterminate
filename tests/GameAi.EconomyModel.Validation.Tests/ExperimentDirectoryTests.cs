using GameAi.EconomyModel.TrainingApp;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Ensures shared output preparation preserves existing experiments and checkpoint directories.</summary>
public sealed class ExperimentDirectoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "training-output-test-" + Guid.NewGuid().ToString("N"));

    /// <summary>Availability checks do not create output; creation accepts new and empty directories.</summary>
    [Fact]
    public void NewAndEmptyDirectoriesAreAccepted()
    {
        ExperimentDirectory.EnsureAvailable(_root);
        Assert.False(Directory.Exists(_root));

        ExperimentDirectory.Create(_root);
        ExperimentDirectory.Create(_root);

        Assert.True(Directory.Exists(_root));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    /// <summary>Existing files and even empty subdirectories protect a previous experiment from reuse.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExistingContentsArePreserved(bool subdirectory)
    {
        Directory.CreateDirectory(_root);
        string existing = Path.Combine(_root, "checkpoint");
        if (subdirectory)
        {
            Directory.CreateDirectory(existing);
        }
        else
        {
            File.WriteAllText(existing, "retained model");
        }

        Assert.Throws<IOException>(() => ExperimentDirectory.Create(_root));
        Assert.Single(Directory.EnumerateFileSystemEntries(_root));
        if (subdirectory)
        {
            Assert.True(Directory.Exists(existing));
        }
        else
        {
            Assert.Equal("retained model", File.ReadAllText(existing));
        }
    }

    /// <summary>Diagnosis commands that require a new directory also reject empty existing directories.</summary>
    [Fact]
    public void NewOnlyModeRejectsAnExistingEmptyDirectory()
    {
        ExperimentDirectory.Create(_root, requireNew: true);
        Assert.Throws<IOException>(() => ExperimentDirectory.Create(_root, requireNew: true));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    /// <summary>A file at the requested output path is rejected without being changed.</summary>
    [Fact]
    public void OutputCannotReplaceAFile()
    {
        Directory.CreateDirectory(_root);
        string path = Path.Combine(_root, "existing.json");
        File.WriteAllText(path, "retained");

        Assert.Throws<IOException>(() => ExperimentDirectory.Create(path));
        Assert.Equal("retained", File.ReadAllText(path));
    }

    /// <summary>Deletes only this test's uniquely named temporary directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
