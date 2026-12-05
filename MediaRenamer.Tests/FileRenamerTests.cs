using System.IO;

using MediaRenamer.Core.Models;
using MediaRenamer.Core.Services;

using Shouldly;

using Xunit;

namespace MediaRenamer.Tests;

/// <summary>
/// Covers the rename plan and the pattern gate without a window: two files that share a timestamp
/// receive distinct targets, an existing target moves to the next suffix, a skipped file is counted,
/// and a pattern that would name a path is refused.
/// </summary>
public sealed class FileRenamerTests : IDisposable
{
    private static readonly DateTime Timestamp = new(2024, 5, 6, 7, 8, 9, DateTimeKind.Unspecified);

    private readonly string _folder = Path.Combine(
        Path.GetTempPath(),
        "mediarenamer-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>
    /// Creates the scratch folder the tests plan against.
    /// </summary>
    public FileRenamerTests()
    {
        Directory.CreateDirectory(_folder);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>
    /// Verifies two files with the same timestamp get two names, which the old plan did not do.
    /// </summary>
    [Fact]
    public void BuildRenamePlan_TwoFilesWithOneTimestamp_PlansDistinctNames()
    {
        // Given: two files and a provider that reports the same capture time for both
        string first = Touch("first.jpg");
        string second = Touch("second.jpg");
        var renamer = new FileRenamer(new FixedTimestampProvider(Timestamp));

        // When: the plan is built
        IReadOnlyList<RenamePlanItem> plan = renamer.BuildRenamePlan([first, second]);

        // Then: the targets differ, with the second taking the suffix
        plan.Select(item => item.NewName).ShouldBe(["20240506_070809.jpg", "20240506_070809_1.jpg"]);
    }

    /// <summary>
    /// Verifies an existing target is skipped, so the plan does not overwrite it.
    /// </summary>
    [Fact]
    public void BuildRenamePlan_TargetAlreadyExists_UsesTheNextSuffix()
    {
        // Given: one file and an existing file at the unsuffixed target
        string source = Touch("photo.jpg");
        Touch("20240506_070809.jpg");
        var renamer = new FileRenamer(new FixedTimestampProvider(Timestamp));

        // When: the plan is built
        IReadOnlyList<RenamePlanItem> plan = renamer.BuildRenamePlan([source]);

        // Then: the planned name carries the suffix
        plan.ShouldHaveSingleItem().NewName.ShouldBe("20240506_070809_1.jpg");
    }

    /// <summary>
    /// Verifies applying a plan counts a missing source as skipped instead of reporting success.
    /// </summary>
    [Fact]
    public void ApplyRename_OneMissingSource_ReportsMovedAndSkipped()
    {
        // Given: a plan with one present file and one missing file
        string present = Touch("present.jpg");
        var renamer = new FileRenamer(new FixedTimestampProvider(Timestamp));
        IReadOnlyList<RenamePlanItem> plan =
        [
            new(present, "renamed.jpg", "test"),
            new(Path.Combine(_folder, "gone.jpg"), "gone-renamed.jpg", "test"),
        ];

        // When: the plan is applied
        RenameResult result = renamer.ApplyRename(plan, dryRun: false);

        // Then: one move happened and one file was skipped
        result.Moved.ShouldBe(1);
        result.Skipped.ShouldBe(1);
        File.Exists(Path.Combine(_folder, "renamed.jpg")).ShouldBeTrue();
    }

    /// <summary>
    /// Verifies a pattern is accepted only when it formats a valid filename.
    /// </summary>
    [Fact]
    public void ValidatePattern_SeparatorOrInvalidFormat_IsRefused()
    {
        // When/Then: the default is accepted and the two bad shapes are refused
        FileRenamer.ValidatePattern("yyyyMMdd_HHmmss").ShouldBe("yyyyMMdd_HHmmss");
        Should.Throw<ArgumentException>(() => FileRenamer.ValidatePattern("yyyy/MM"));
        Should.Throw<ArgumentException>(() => FileRenamer.ValidatePattern("yyyy-MM-dd HH:mm"));
    }

    private string Touch(string name)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, "x");

        return path;
    }

    private sealed class FixedTimestampProvider : IMetadataProvider
    {
        private readonly DateTime _timestamp;

        public FixedTimestampProvider(DateTime timestamp)
        {
            _timestamp = timestamp;
        }

        public DateTime? GetMetadataTimestamp(string path)
        {
            return _timestamp;
        }
    }
}
