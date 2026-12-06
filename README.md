# TidyPC

A small Windows app that frees up disk space and lets you close apps that are using a lot of memory.
Works on Windows 10 and 11. Nothing to install: it's one file.

## Getting it

1. Open the **Releases** page of this repo and download `TidyPC.exe`.
2. Double-click it.
3. The first time, Windows may say **"Windows protected your PC"**. That happens because the app isn't
   signed with a paid certificate. Click **More info**, then **Run anyway**.
4. Click **Yes** when Windows asks "Do you want to allow this app to make changes?" TidyPC needs this
   to clean Windows' own temp and update folders.

## Clean up storage

TidyPC scans as soon as it opens and shows how much space each item takes. Tick what you want, then click
**Clean selected**. It always asks before deleting anything.

| Item | What it is | Ticked to start |
|---|---|---|
| Your temporary files | Leftovers in your Temp folder (files from the last 24 h are kept) | Yes |
| Windows temporary files | Leftovers in `C:\Windows\Temp` (last 24 h kept) | Yes |
| Recycle Bin | Files you deleted earlier | **No** |
| Chrome / Edge / Firefox cache | Saved copies of websites. Passwords, history, bookmarks and sign-ins are **not** touched. The browser must be closed. | Yes |
| Windows Update leftovers | Update downloads that are already installed | Yes |
| Delivery Optimization files | Update copies shared with other PCs | Yes |
| Crash dumps and error reports | Reports from apps that crashed | Yes |
| Thumbnail cache | Picture previews; Windows rebuilds them | **No** |

**Recommendations:** items with at least 50 MB to free get a **★ Recommended** tip, and the line at the top
shows the total (plus a warning when your C: drive is more than 85% full). **Select recommended** ticks just those.
The Recycle Bin and thumbnails are never recommended; they're your call.

**Never touched:** Documents, Desktop, Downloads, Pictures, Music, Videos, OneDrive, or any of your own files.
TidyPC also refuses to clean any folder that contains them, and it never follows shortcuts or links out of a
cache folder.

## Memory

Shows the apps running for you, biggest memory user first. Tick the ones you don't need and click
**Close selected**.

- Apps with a window are asked to close normally, just like clicking their X, so you get a chance to save.
- If something is still running after 5 seconds, TidyPC asks before forcing it closed.
- Parts of Windows (grey) can't be ticked.
- Apps using 500 MB or more get a **★ Close to free memory** tip, and the line at the top says whether closing them
  would help. Sync apps (OneDrive), antivirus, audio/graphics driver helpers and password managers are never
  recommended. **Select recommended** ticks just those.

## For the developer

- C# / WinForms on .NET Framework 4.8 (built into Windows 10/11), so the exe has no dependencies.
- `src/TidyPC/Core`: the logic, with no UI. `src/TidyPC/UI`: the window.
- `tests/TidyPC.Tests`: NUnit tests, including safety tests (junctions, protected folders, locked files).
- Every push to `main` is built and tested by GitHub Actions (**Actions** tab → latest run →
  **Artifacts** → `TidyPC`).
- To publish a release for family: create and push a tag, for example
  `git tag v1.0.0` then `git push origin v1.0.0`. The exe appears on the Releases page.
- To build locally: install the .NET 8 SDK, then run `dotnet test` and `dotnet build -c Release` from the repo
  folder. The exe is in `src/TidyPC/bin/Release/net48/`.

Notes:
- If someone signs in as a standard user and types an administrator's password, TidyPC runs as that
  administrator, so "Your temporary files" and browser caches will be the administrator's, not theirs.
- Cleaning Windows Update leftovers briefly pauses the Windows Update service. It's best done when Windows
  isn't in the middle of installing updates.
