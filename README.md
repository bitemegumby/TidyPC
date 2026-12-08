<img src="build/icon/png-128.png" width="96" alt="TidyPC icon">

# TidyPC

A small app that frees up disk space, lets you close apps that are using a lot of memory, and tells you when
system updates are waiting. For **Windows 10/11**, **macOS 11 or newer on Apple-chip Macs**, and **Ubuntu** (beta).

## Getting it

Open the **Releases** page of this repo and download the file for your computer.

| Computer | Download | Notes |
|---|---|---|
| Windows | `TidyPC.exe` | One file, nothing to install. |
| Mac with an Apple chip (M1, M2, M3, M4...) | `TidyPC-mac-apple-silicon.zip` | Older Intel Macs aren't supported. |
| Ubuntu (beta) | `TidyPC-ubuntu-beta.deb` | Ubuntu 22.04 or newer, regular (x64) PCs. |

**Windows**
1. Double-click `TidyPC.exe`.
2. If Windows says **"Windows protected your PC"**, click **More info**, then **Run anyway**. (The app isn't signed
   with a paid certificate.)
3. Click **Yes** when Windows asks to allow changes. TidyPC needs this to clean Windows' own temp and update folders.

**Mac**
1. Double-click the zip to unzip it, then drag **TidyPC** into your **Applications** folder.
2. Open it. The first time, macOS says it can't verify the app (it isn't signed with a paid Apple Developer
   account). Click **Done**, then open **System Settings → Privacy & Security**, scroll down, and click
   **Open Anyway** next to TidyPC. Confirm with your password.
3. Optional: to let TidyPC empty the Trash, add it under **System Settings → Privacy & Security → Full Disk Access**.

**Ubuntu (beta)**
1. Double-click `TidyPC-ubuntu-beta.deb` and click **Install** in the App Center
   (or run `sudo apt install ./TidyPC-ubuntu-beta.deb`).
2. Open **TidyPC** from your app list.

## Clean up storage

TidyPC scans as soon as it opens and shows how much space each item takes. Tick what you want, then click
**Clean selected**. It always asks before deleting anything.

| Windows | Mac | Ubuntu | Ticked to start |
|---|---|---|---|
| Your temporary files (last 24 h kept) | App caches, including browsers (last 24 h kept) | App caches, including browsers (last 24 h kept) | Yes |
| Windows temporary files | App logs | Downloaded update packages\* | Yes |
| Chrome / Edge / Firefox cache (browser must be closed) | Xcode build leftovers (if you have Xcode) | Old system logs, older than 7 days\* | Yes |
| Windows Update leftovers, Delivery Optimization files | | Crash reports\* | Yes |
| Crash dumps and error reports | | | Yes |
| Recycle Bin, Thumbnail cache | Trash | Trash, Thumbnail cache | **No** |

\* Needs your password. Ubuntu asks for it once.

Browser passwords, history, bookmarks and sign-ins are **never** touched.

**Recommendations:** items with at least 50 MB to free get a **★ Recommended** tip, and the line at the top
shows the total (plus a warning when your disk is more than 85% full). **Select recommended** ticks just those.
The Trash/Recycle Bin and thumbnails are never recommended; they're your call.

**Never touched:** Documents, Desktop, Downloads, Pictures, Music, Videos/Movies, iCloud Drive, OneDrive, or any of
your own files. TidyPC refuses to clean any folder that contains them, and never follows shortcuts or links out of
a cache folder.

## Memory

Shows the apps running for you, biggest memory user first. Tick the ones you don't need and click
**Close selected**.

- Apps are asked to close normally, so you get a chance to save your work.
- If something is still running after 5 seconds, TidyPC asks before forcing it closed.
- Parts of the system can't be closed (greyed out on Windows, hidden on Mac and Ubuntu).
- Apps using 500 MB or more get a **★ Close to free memory** tip, and the line at the top says whether closing
  them would help. Sync apps, antivirus, driver helpers and password managers are never recommended.

## Updates

Checks for waiting system updates (Windows Update, macOS Software Update, or Ubuntu's package updates), says how
many there are and whether any are security updates, and lists them. **Open updater** opens the system's own
updater to install them. TidyPC never installs updates itself, so restarts and failures are handled by the system.

## Drivers and BIOS (Windows, beta)

Shows this PC's model, BIOS version and date, and graphics card. **Check for updates** compares them with the
manufacturer's latest:

| PC | How it checks | Install |
|---|---|---|
| HP business PCs (ZBook, Z Workstations, EliteBook...) | HP Image Assistant, HP's own tool. TidyPC downloads it from HP the first time and checks HP's digital signature before every use. | **Install selected** has HP Image Assistant install exactly the ticked updates with HP's installers, including BIOS (BitLocker and restarts handled by HP). |
| NVIDIA graphics (custom builds, other brands, HP models HP Image Assistant doesn't cover) | NVIDIA's driver lookup for the newest Game Ready driver | Downloads NVIDIA's installer, checks NVIDIA's signature, and opens it for you to follow. |
| ASUS motherboards | Shows the BIOS version and date, and flags a BIOS over a year old | **Open support page**: ASUS BIOS updates are done from the BIOS screen (EZ Flash). |

- Nothing installs without a confirmation. BIOS updates are never pre-ticked and get an extra warning.
- Downloads that aren't signed by HP or NVIDIA are deleted, never run.
- Files are kept in `C:\Program Files\TidyPC`, where only administrators can change them.
- Anything that can't be checked or installed automatically has an **Open support page** button
  (HP's page asks for the serial number, which TidyPC copies for you).

## For the developer

- `src/TidyPC`: Windows app. C# / WinForms on .NET Framework 4.8 (built into Windows), so the exe has no dependencies.
- `src/TidyPC.Desktop`: Mac and Ubuntu app. C# / [Avalonia](https://avaloniaui.net/) on .NET 8, self-contained.
- `src/Shared`: code used by both.
- `tests/`: NUnit tests for each app, including safety tests (links, protected folders, locked files) and an
  off-screen test that opens the Mac/Ubuntu window and visits every tab.
- `build/`: scripts that package the Mac `.app` zips and the Ubuntu `.deb`.
- CI also runs "online" tests against HP's and NVIDIA's real servers (download and verify HP Image Assistant, run it,
  look up an NVIDIA driver). They're informational, so an outage on their side doesn't fail the build.
- Every push to `main` is built and tested on Windows, Mac and Ubuntu by GitHub Actions
  (**Actions** tab → latest run → **Artifacts**).
- **To publish a release:** Releases → **Draft a new release** → choose a new tag like `v1.1.0` → **Publish**.
  GitHub builds all three downloads with that version number and attaches them to the release.

Notes:
- Windows: if someone signs in as a standard user and types an administrator's password, TidyPC runs as that
  administrator, so "Your temporary files" and browser caches will be the administrator's, not theirs.
- Windows: cleaning Windows Update leftovers briefly pauses the Windows Update service. It's best done when
  Windows isn't in the middle of installing updates.
- Ubuntu: Firefox and Chrome are asked to close with the standard "please quit" signal, which keeps your tabs but
  doesn't show a "save changes?" prompt in apps that have one. Save your work first.
