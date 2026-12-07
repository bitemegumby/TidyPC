# TidyPC: design

## Why
The user wants a simple Windows cleanup tool to share with friends and family.
The people using it are not technical, so it must be easy to run and hard to misuse.
It has two jobs: free up disk space by removing junk files, and show which apps use the most memory so the user can close them.

## Goals
- Run by double-clicking one small `.exe` on Windows 10 and 11, with no install and no extra downloads.
- **Clean tab:** scan first, show how much space each category takes, then let the user tick categories and press Clean. Report how much space was freed.
- **Memory tab:** list running apps by memory use, show which ones have a window and which run in the background, and let the user close the ones they select.
- Make it safe by default: system-critical processes can't be selected, and nothing in a user's personal folders is ever touched.

## Non-goals (v1)
- Scheduled or automatic cleaning
- Startup-program manager
- Uninstaller
- Auto-updates

## Anti-goals (failures even if the app "works")
- Deleting anything the user made or downloaded (Documents, Desktop, Downloads, Pictures and so on)
- Being able to close Windows itself (csrss, lsass, winlogon, dwm, explorer and the like)
- Registry "cleaning", or fake "boost" claims and scare numbers
- Sending any data over the network

## Constraints
- The user develops on a Windows laptop and has a GitHub account.
- The exe is unsigned, so the first time someone runs it, Windows SmartScreen shows a one-time warning ("More info → Run anyway"). The README explains this.

## Approaches considered
1. **PowerShell script with a WinForms window:** no build needed, but it looks plain, Windows' execution policy and SmartScreen get in the way, and antivirus programs are wary of it.
2. **C# Windows app (.exe), built for free by GitHub Actions:** feels like a real app and is a true double-click for family. **Chosen.**
3. Python with PyInstaller: often flagged by antivirus. Dropped.

## Decisions (builder's calls; tell me if you disagree)
- **Framework:** C# WinForms targeting **.NET Framework 4.8**. It's already built into every Windows 10/11 PC, so the exe stays a few hundred KB and needs no runtime install. (.NET 8 would mean a roughly 60 MB exe or a separate runtime install.)
- **Admin rights:** the manifest requests administrator access, so Windows asks "Allow this app to make changes?" when the app starts. Cleaning the Windows temp folder and the Windows Update cache needs it.
- **Clean categories:**

  | Category | Ticked by default |
  |---|---|
  | Your temp files (`%TEMP%`) | ✔ |
  | Windows temp files (`C:\Windows\Temp`) | ✔ |
  | Recycle Bin | ☐ (people sometimes keep things there) |
  | Browser caches: Chrome, Edge, Firefox (cache only; passwords, history and cookies are never touched; a browser is skipped while it's open) | ✔ |
  | Windows Update leftovers (`SoftwareDistribution\Download`; the update service is stopped and restarted around it) | ✔ |
  | Thumbnail cache | ☐ |
  | Crash dumps & error reports | ✔ |
  | Delivery Optimization cache | ✔ |

  Files that are in use are skipped quietly. Nothing is deleted without a confirmation dialog that shows the total.
- **Memory tab:** processes are grouped by app name (for example, all Chrome processes count as one "Chrome"), with total memory, Background/Window status and a description. A built-in protected list greys out Windows' core processes. **Close selected** first asks each app to close nicely, so it can prompt to save work. Apps still running after 5 seconds are listed, and the user can choose **Force close**.
- **Build:** a GitHub Actions workflow on `windows-latest` builds every push and uploads the exe as a downloadable artifact. Pushing a version tag (`v1.0.0`) creates a GitHub Release with the exe attached, which is the link to send to family.
- **Name:** "TidyPC" is a placeholder and easy to rename.

## Left to the builder
- Exact layout and wording of the window, and the icon
- How memory sizes are rounded and shown

---

## Addendum (2026-12-07): Updates tab, macOS and Ubuntu

**Approved by the user:** option 1 (keep the Windows app; add one Avalonia app for Mac and Ubuntu that shares code
with it), plus an Updates tab on all three systems that **checks and opens the system updater, never installs**.

- **Windows Updates tab:** Windows Update Agent (COM) search `IsInstalled=0 and IsHidden=0`, security from
  MSRC severity or the "Security Updates" category, plus restart-pending; opens `ms-settings:windowsupdate`.
- **Mac:** `softwareupdate --list`; opens System Settings → Software Update. Cleans `~/Library/Caches` and
  `~/Library/Logs` (24 h kept), Xcode DerivedData if present, and the Trash (unticked, needs Full Disk Access).
  Apps are closed politely with `NSRunningApplication terminate` (no Automation permission needed).
- **Ubuntu (beta, no test machine yet):** `apt list --upgradable` (no password needed) and `/var/run/reboot-required`;
  opens Software Updater. Cleans `~/.cache` (24 h kept; thumbnails separate and unticked) and the Trash without a
  password; apt package cache, journal older than 7 days and crash reports with one `pkexec` password prompt.
  Polite close is SIGTERM.
- **Same rules everywhere:** safety guard on every folder, links never followed, scan then confirm,
  ★ recommendations with the same thresholds, force close only after asking.
- **Packaging:** Mac `.app` zip for Apple chips only (Intel dropped 2026-12-07 at the user's request; ad-hoc signed, so Gatekeeper's "Open Anyway" applies);
  Ubuntu `.deb` installing to `/opt/tidypc`. One GitHub release carries all three downloads.
- **Builder's calls:** system processes are hidden (not greyed) on Mac/Ubuntu because there are hundreds of them;
  code shared via linked files in `src/Shared` so the Windows exe stays a single small file.

---

## Addendum (2026-12-07): Drivers and BIOS tab (Windows, beta)

**User's direction:** check installed versions against the manufacturer's latest; install when possible,
otherwise give the download link. For HP, do what HP Image Assistant does.

- **HP:** drive HP Image Assistant (HPIA) rather than re-implement it: download `hp-hpia-<ver>.exe` (latest from HP's
  release page, fallback 5.3.7), require an "HP Inc." Authenticode signature, extract with `/s /e /f`, run
  `/Operation:Analyze /Category:BIOS,Drivers,Firmware /Selection:All /Action:List /Silent /ReportFolder`, read the XML
  (versions) and JSON (SoftPaq IDs) reports, install with `/Action:Install /SPList`. Exit codes per the HPIA User Guide.
- **NVIDIA:** NVIDIA's lookupValueSearch (product IDs) + AjaxDriverService (`upCRD=0` = Game Ready, verified live in CI),
  compare with the installed version, download over https, require an "NVIDIA Corporation" signature, open the installer.
- **ASUS boards:** no machine-readable source exists; show BIOS version/date, flag >12 months, link to ASUS support.
- **Safety:** confirm every install; BIOS never pre-ticked plus an extra warning; storage in Program Files (admin-only)
  with HPIA's signature re-checked before every run; links opened un-elevated via Explorer, https only.
- **Review findings fixed:** SoftPaq ID taken from the URL's file name, not its folder range; ProgramData storage
  replaced (any user could plant files there); HPIA refreshed after 60 days; partial downloads cleaned up; HP models
  HPIA doesn't support fall back to the NVIDIA check.
