# MediaRenamer — Working Instructions

| | |
| :--- | :--- |
| **Need** | A session with no memory of this repository: four projects, a Windows-only runtime that still cross-compiles on Linux, the metadata fallback chain, and the README that describes a directory layout the tree does not have. |
| **Why** | Every change here touches real media files. A wrong timestamp or a rename applied on the wrong pass is unrecoverable, and a build-flag mistake turns a working Linux build into `NETSDK1100`. |
| **What** | Project map, build and run split by platform, the metadata fallback chain, the rename plan's collision rule, the machine-level agent configuration it relies on, and the drift already found. Deliberately not repeated: `TODOS.md`, which owns planned features. |
| **DoD** | A session can build on either platform, predict which timestamp a file will be renamed from, and know why a dry run is the only safe first move. |
| **Top risk** | Renaming a folder of originals without a dry run, or trusting the EXIF path for a format it does not cover, so the files end up named from a copy time. |

Loaded automatically as workspace instructions for anything under `mediarenamer/`.

## What this repository is

One solution, `MediaRenamer.sln`, with four `net10.0-windows` projects:

| Project | Assembly | Role |
| :--- | :--- | :--- |
| `Models/` | `MediaRenamer.Core.Models` | `MediaFileInfo`, `RenamePlanItem` — data only |
| `Services/` | `MediaRenamer.Core.Services` | `IMetadataProvider`, `ExifMetadataProvider`, `FileRenamer` |
| `WpfApp/` | `MediaRenamer.WpfApp` | WPF window, references both libraries |
| `MediaRenamer.Tests/` | test project | Rename plan, collision rule, counts and pattern gate |

The tool renames photos by capture time. It reads EXIF, falls back to filesystem time, builds a rename plan first, and only then applies it. `MediaRenamer.Tests` covers the rename plan, the collision rule, the moved/skipped counts and the pattern gate; metadata extraction and the WPF window remain untested (the open items are in `TODOS.md`).

## Build and run

```bash
dotnet build MediaRenamer.sln                      # works on Linux and Windows
dotnet run --project WpfApp                        # Windows only
```

The split is the point: the build cross-compiles everywhere, the app runs only on Windows. `net10.0-windows` needs the targeting pack, and the XAML compiler runs cross-platform because the repository-root `Directory.Build.props` sets `EnableWindowsTargeting=true`. Removing that property breaks the build on Linux and macOS with `NETSDK1100`.

`Models` and `Services` set `UseWPF` even though they are libraries. That is deliberate — they use WPF-dependent types — and clearing it will not compile.

Where `$HOME` is not writable — the agent sandbox — source `local_dev/scripts/sandbox-env.sh` before restoring, or the first restore fails on a read-only NuGet cache.

## The timestamp chain

Each item's name comes from `MediaFileInfo.GetBestTimestamp()`, which is `MetadataTimestamp ?? FileCreationTime`. Four things follow:

- **Only images are read.** `ExifMetadataProvider` accepts `.jpg`, `.jpeg`, `.tif`, `.tiff` and `.png`; anything else returns `null` immediately.
- **The window scans more than the provider reads.** `Scan` filters in `.mp4` and `.mov` as well, but nothing extracts their metadata, so those files are always named from filesystem time.
- **A file with no EXIF silently falls back to `FileCreationTime`.** The provider wraps the whole read in `catch { return null; }`, so a corrupt file and a file without EXIF are indistinguishable to the caller — both get the fallback, and the plan's `Reason` records which one was used.
- **On Linux, "creation time" is the inode birth time**, which is often the copy time, not the capture time. Naming a folder on Linux therefore produces different results than the same folder on Windows.

Video metadata is not implemented. `TODOS.md` and `README.md` describe a `CompositeMetadataProvider` + ffprobe design; nothing in the tree implements it. When adding one, implement `IMetadataProvider` and compose it with EXIF rather than editing `FileRenamer`.

## The rename plan

`FileRenamer.BuildRenamePlan(files, pattern = "yyyyMMdd_HHmmss")` returns `RenamePlanItem`s and touches no files. `ApplyRename(plan, dryRun)` then moves them.

- The name is `timestamp + lowercased extension`, formatted with `CultureInfo.InvariantCulture` — keep the culture argument, or a machine with a non-Gregorian locale changes the output.
- **Collisions are resolved against the filesystem and the batch.** The `_1` suffix loop tests `File.Exists` and a set of names already planned in this run, so two files that share a timestamp receive `name` and `name_1` rather than one target.
- `ApplyRename` returns a `RenameResult` with the moved and skipped counts; the status text shows both. A missing source and an existing target are counted as skipped, not silently dropped.
- The pattern is validated once in `BuildRenamePlan` (`FileRenamer.ValidatePattern`): a bad format or a name containing a path separator is rejected with an `ArgumentException`, and the window shows the message instead of crashing.

`Scan` rebuilds the plan into a grid, and `Rename` applies exactly what the grid holds, with the dry-run checkbox deciding whether anything moves. Never add a code path that renames without going through that plan.

## Agent surfaces

`AGENTS.md` is the only agent configuration file in this repository. The skills, the hooks and the
shared rules are installed machine-wide from the prototype-k checkout (`~/.agents/skills/<name>`,
`~/.agents/hooks`, `~/.agents/githooks`), so there is no `.agents/` directory here to keep in step.

The commit gate is the same one the sibling repositories run: `core.hooksPath` is set globally to
`~/.agents/githooks`, which runs `scripts/scan-publication-leaks.sh` and then
`.agents/hooks/pre-commit-build-check.sh` from the prototype-k checkout. It builds the solution when
staged `.cs`/`.csproj`/`.props`/`.targets`/`.sln`/`.slnx` files exist, retries once, and exits 2 to
block the commit.

## Verification

```bash
dotnet build MediaRenamer.sln    # exit 0, every error with file and line
dotnet test MediaRenamer.sln     # the planner, collision and pattern-gate suite
```

There is no test for the WPF window or the EXIF reader, so evidence for those remains a dry run against a scratch folder:

```bash
# build a plan only, never apply it
dotnet run --project WpfApp
```

On Linux only the build is provable; the window needs Windows. State which platform a claim came from.

## Known drift — do not rediscover these

| Claim or symptom | Reality | Action |
| :--- | :--- | :--- |
| `README.md` shows `MediaRenamer.Core/` and `MediaRenamer.Wpf/` folders | The tree has `Models/`, `Services/`, `WpfApp/`; the assemblies carry the `MediaRenamer.Core.*` names, which is where the confusion started | Follow the tree, not the README's diagram |
| `README.md` describes `[Inject]` and `CompositeMetadataProvider` | Neither exists; the tree is plain constructor injection | Treat it as a design sketch |
| The tool "preserves creation time" | It names files from EXIF where available and falls back to filesystem time; `File.Move` preserves the file's timestamps but the tool does not set them | Describe what the code does |
| `TODOS.md` lists metadata and integration tests, video support, batch processing | The rename plan now has tests; metadata, window, video and batch are still absent — do not assume they exist | Read the code |

## Where work is recorded

Planned features live in `TODOS.md` and are the owner's list; adding to it is fine, silently implementing from it is not. Investigation output goes to `local_user_files/`, which is git-ignored except for its README.

Documentation: this file is the agent entry point. The per-tool files (`.clinerules`, `.claudeignore`, `.github/copilot-instructions.md`, `.agents/settings.json`) were removed on 2026-11-11 so nothing duplicates it.
