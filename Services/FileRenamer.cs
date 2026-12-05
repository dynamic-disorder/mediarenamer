using System.Globalization;
using System.IO;

using MediaRenamer.Core.Models;

namespace MediaRenamer.Core.Services;

/// <summary>
/// Builds and applies a rename plan from media capture timestamps.
/// </summary>
public class FileRenamer
{
    /// <summary>
    /// The pattern used when the caller does not supply one.
    /// </summary>
    public const string DefaultPattern = "yyyyMMdd_HHmmss";

    private readonly IMetadataProvider _metadataProvider;

    /// <summary>
    /// Initializes a new instance of the <see cref="FileRenamer"/> class.
    /// </summary>
    /// <param name="metadataProvider">The provider that reads a file's capture timestamp.</param>
    public FileRenamer(IMetadataProvider metadataProvider)
    {
        _metadataProvider = metadataProvider;
    }

    /// <summary>
    /// Builds a rename plan without touching any file. Targets are made unique against both the
    /// file system and the names already planned in this batch, so two files that share a timestamp
    /// never receive the same target.
    /// </summary>
    /// <param name="files">The files to rename.</param>
    /// <param name="pattern">A <see cref="DateTime"/> format pattern for the new base name.</param>
    /// <returns>One plan item per input file, in input order.</returns>
    /// <exception cref="ArgumentException">The pattern is empty or produces an invalid filename.</exception>
    public IReadOnlyList<RenamePlanItem> BuildRenamePlan(
        IEnumerable<string> files,
        string pattern = DefaultPattern)
    {
        var validatedPattern = ValidatePattern(pattern);
        var result = new List<RenamePlanItem>();
        var plannedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            var metaTs = _metadataProvider.GetMetadataTimestamp(file);
            var info = new MediaFileInfo(file, metaTs);
            var ts = info.GetBestTimestamp();

            var baseName = ts.ToString(validatedPattern, CultureInfo.InvariantCulture);
            var ext = System.IO.Path.GetExtension(file).ToLowerInvariant();

            var newName = baseName + ext;
            var reason = metaTs.HasValue ? "EXIF/metadata" : "File creation time";

            // A bare filename has no directory; GetFullPath resolves it against the current folder.
            var directory = Path.GetDirectoryName(Path.GetFullPath(file));
            if (string.IsNullOrEmpty(directory))
            {
                throw new ArgumentException($"The file path has no directory: {file}", nameof(files));
            }

            var finalName = newName;
            var counter = 1;
            while (File.Exists(Path.Combine(directory, finalName)) || plannedNames.Contains(finalName))
            {
                finalName = $"{baseName}_{counter}{ext}";
                counter++;
            }

            plannedNames.Add(finalName);
            result.Add(new RenamePlanItem(file, finalName, reason));
        }

        return result;
    }

    /// <summary>
    /// Applies a rename plan, reporting how many files moved and how many were skipped because the
    /// source disappeared or the target already existed.
    /// </summary>
    /// <param name="plan">The plan to apply.</param>
    /// <param name="dryRun">When true, nothing is moved and both counts are zero.</param>
    /// <returns>The moved and skipped counts.</returns>
#pragma warning disable CA1822 // Mark members as static - kept as instance method for API consistency
    public RenameResult ApplyRename(IEnumerable<RenamePlanItem> plan, bool dryRun)
#pragma warning restore CA1822
    {
        var moved = 0;
        var skipped = 0;

        foreach (var item in plan)
        {
            if (dryRun)
            {
                continue;
            }

            if (!File.Exists(item.OriginalPath) || File.Exists(item.NewPath))
            {
                skipped++;
                continue;
            }

            File.Move(item.OriginalPath, item.NewPath);
            moved++;
        }

        return new RenameResult(moved, skipped);
    }

    /// <summary>
    /// Validates a date format pattern by formatting a sample and checking the result is a filename.
    /// </summary>
    /// <param name="pattern">The candidate pattern.</param>
    /// <returns>The pattern, unchanged, when it is valid.</returns>
    /// <exception cref="ArgumentException">The pattern is empty or produces an invalid filename.</exception>
    public static string ValidatePattern(string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            throw new ArgumentException("A filename pattern is required.", nameof(pattern));
        }

        string sample;
        try
        {
            sample = new DateTime(2000, 12, 31, 23, 59, 58)
                .ToString(pattern, CultureInfo.InvariantCulture);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException($"'{pattern}' is not a valid date pattern: {ex.Message}", nameof(pattern), ex);
        }

        // Path.GetInvalidFileNameChars is OS-specific; the backslash is rejected everywhere so a
        // pattern that works here cannot name a subdirectory on another machine.
        var invalidChars = Path.GetInvalidFileNameChars().Concat(['/', '\\']).ToArray();
        if (string.IsNullOrWhiteSpace(sample) || sample.IndexOfAny(invalidChars) >= 0)
        {
            throw new ArgumentException(
                $"'{pattern}' produces a name that is not a valid filename: '{sample}'",
                nameof(pattern));
        }

        return pattern;
    }
}
