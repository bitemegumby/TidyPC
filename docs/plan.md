# TidyPC Implementation Plan

**Goal:** Build a double-click Windows cleanup app (Clean tab + Memory tab), compiled and tested by GitHub Actions.

**Architecture:** WinForms app on .NET Framework 4.8. `Core/` holds logic with no UI (path safety, file cleaning, cleanup catalog, process grouping, protected list) and is unit-tested. `UI/` holds the window and calls Core on background threads.

**Tech Stack:** C# 7.3, .NET Framework 4.8, WinForms, NUnit 3, GitHub Actions `windows-latest`.

**Spec:** `docs/design.md`

## Global Constraints
- Target `net48`; the shipped exe must have no NuGet runtime dependencies (single file).
- `requireAdministrator` manifest.
- Never touch user personal folders; never close protected Windows processes; no network calls.
- C# 7.3 only (`<LangVersion>7.3</LangVersion>`).

## Review Focus
1. Junctions/symlinks inside cache folders → must not be followed (could escape into real data). Test: `CleanFolder_DoesNotFollowJunction` (made by `mklink /J` in the test).
2. Files in use / read-only → skipped or deleted without crashing. Tests: `CleanFolder_SkipsLockedFile`, `CleanFolder_DeletesReadOnlyFile`.
3. A cleanup target pointing at a dangerous root (drive root, profile root, Windows dir, Documents) → refused. Test: `PathGuard_*`, `Catalog_NoTargetInsidePersonalFolders`.
4. Fresh temp files (an installer running right now) → kept (min age 24 h). Test: `CleanFolder_RespectsMinAge`.
5. Processes that vanish or deny access mid-listing → ignored, not a crash. Covered by the grouping being a pure function over snapshots; the provider catches per-process errors.

## Tasks
1. **Scaffold + CI:** sln, both csproj files, manifest, workflow, `ByteFormat` + tests. Deliverable: green CI.
2. **PathGuard + FileCleaner:** `PathGuard.IsSafeToClean(string) : bool`, `FileCleaner.Measure(FolderTarget, TimeSpan minAge) : long`, `FileCleaner.Clean(FolderTarget, TimeSpan minAge) : CleanResult`. Tests listed above.
3. **Cleanup catalog:** `CleanupCategory` (Scan/Clean), `FolderCategory`, `RecycleBinCategory`, `CleanupCatalog.Build(KnownPaths)`. Test: categories, defaults, and personal-folder safety.
4. **Memory core:** `ProcessSnapshot`, `AppGroup`, `AppGrouper.Group(IEnumerable<ProcessSnapshot>)`, `ProtectedProcesses.IsProtected(string)`, `ProcessProvider.Snapshot()`, `AppCloser`. Tests: grouping, sorting, protection.
5. **UI:** `MainForm`, `CleanTab`, `MemoryTab`. Manual check on the user's laptop.
6. **README:** how to download, the SmartScreen step, and what is cleaned.
