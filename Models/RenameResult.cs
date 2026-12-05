namespace MediaRenamer.Core.Models;

/// <summary>
/// Counts produced by applying a rename plan.
/// </summary>
/// <param name="Moved">Files moved to their planned name.</param>
/// <param name="Skipped">Files skipped because the source vanished or the target already existed.</param>
public sealed record RenameResult(int Moved, int Skipped);
