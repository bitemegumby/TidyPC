<img src="build/icon/png-128.png" width="96" alt="TidyPC icon">

# TidyPC

I made TidyPC so my family and friends can keep their computers in shape without calling me every time.
It clears out junk files, shows which apps are using up memory, tells you when system updates are waiting,
and on HP computers it can update drivers and the BIOS.

It runs on Windows 10/11, Macs with Apple chips (M1 or newer), and Ubuntu. The Ubuntu version is still a beta.

## Download

Grab the file for your computer from the [Releases](../../releases) page.

| Computer | File |
|---|---|
| Windows | `TidyPC.exe` |
| Mac (M1 or newer) | `TidyPC-mac-apple-silicon.zip` |
| Ubuntu | `TidyPC-ubuntu-beta.deb` |

### Windows

1. Double-click `TidyPC.exe`. There's nothing to install.
2. Windows will probably say **"Windows protected your PC"**. That's because the app isn't signed with a paid
   certificate. Click **More info**, then **Run anyway**. (Or right-click the file, choose **Properties**, tick
   **Unblock**, and click OK before opening it.)
3. Click **Yes** when it asks to make changes. It needs admin rights to clean Windows' own folders and install drivers.

### Mac

1. Unzip it and drag **TidyPC** into Applications.
2. The first time you open it, macOS will say it can't verify the app. Click **Done**, go to
   **System Settings → Privacy & Security**, scroll down and click **Open Anyway**.
3. If you want it to empty the Trash too, add TidyPC under **Privacy & Security → Full Disk Access**.

### Ubuntu

Double-click the `.deb` and click **Install**, or run `sudo apt install ./TidyPC-ubuntu-beta.deb`.
Then open TidyPC from your app list.

## What it does

### Clean up storage

It scans when it opens and shows how much space each thing is taking. Tick what you want gone and click
**Clean selected**. It always asks before deleting.

- **Windows:** temp files, Windows temp files, browser caches (Chrome, Edge, Firefox), leftover Windows Update
  downloads, crash reports, and optionally the Recycle Bin and thumbnail cache.
- **Mac:** app caches (browsers included), app logs, Xcode build files if you have Xcode, and optionally the Trash.
- **Ubuntu:** app caches, downloaded update packages, system logs older than a week, crash reports, and optionally
  the Trash. Some of these ask for your password.

Anything worth cleaning (50 MB or more) gets a ★, and **Select recommended** ticks just those. Temp files from the
last 24 hours are left alone in case something is still using them.

It never touches your own files: Documents, Desktop, Downloads, Pictures, Music, Videos, iCloud Drive or OneDrive.
Browser passwords, history and bookmarks are left alone too.

### Memory

Lists what's running, biggest first. Tick the apps you don't need and click **Close selected**. Apps get asked to
close normally so you can save your work. If one is still open after a few seconds, TidyPC asks before forcing it.
Windows itself can't be closed from here.

Apps using 500 MB or more get a ★. Things like OneDrive, antivirus and password managers never do.

### Updates

Checks for system updates (Windows Update, macOS Software Update, or Ubuntu's updates) and tells you how many are
waiting and whether any are security updates. **Open updater** takes you to the system's own updater to install
them. TidyPC doesn't install system updates itself.

### Drivers and BIOS (Windows, beta)

Shows your PC's model, BIOS version and graphics card, and compares them with what the manufacturer has.

- **HP PCs (ZBook, Z Workstation, EliteBook and so on):** uses HP Image Assistant, HP's own update tool.
  TidyPC downloads it from HP the first time. Tick the updates you want and click **Install selected**.
  BIOS updates are never ticked for you. Keep the laptop plugged in for those.
- **NVIDIA graphics cards:** checks for the newest Game Ready driver, downloads it from NVIDIA and opens
  NVIDIA's installer.
- **ASUS motherboards:** ASUS doesn't have a way for apps to check BIOS versions, so TidyPC shows your BIOS
  version and date and opens the ASUS support page. ASUS BIOS updates are done from the BIOS screen with EZ Flash.

TidyPC checks that anything it downloads is really from HP or NVIDIA (by its digital signature) before running it.
If the check fails, the file gets deleted.

## Something not working?

Open an [issue](../../issues) with a screenshot and what you were doing. That's the fastest way for me to fix it.

## Building it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download).

```
dotnet test tests/TidyPC.Tests            # Windows app (run on Windows)
dotnet build src/TidyPC -c Release

dotnet test tests/TidyPC.Desktop.Tests    # Mac/Ubuntu app (run on Mac or Linux)
build/package-mac.sh 1.0.0 osx-arm64 TidyPC-mac-apple-silicon.zip
build/package-linux.sh 1.0.0 TidyPC-ubuntu-beta.deb
```

How the code is laid out:

- `src/TidyPC`: the Windows app (WinForms on .NET Framework 4.8, so it's a single small exe)
- `src/TidyPC.Desktop`: the Mac and Ubuntu app (Avalonia on .NET 8)
- `src/Shared`: code both apps use
- `tests/`: tests for both, including the safety checks
- `build/`: packaging scripts and the icon

Every push gets built and tested on Windows, Mac and Ubuntu with GitHub Actions. To make a release, create a new
release on GitHub with a tag like `v1.0.1` and the build attaches the downloads to it. (If you type `V1.0.1` by
mistake, the build renames it to lowercase.)

## Good to know

- On Windows, if someone without admin rights types in an admin's password, TidyPC runs as that admin. The temp
  files and browser caches it cleans will be the admin's, not theirs.
- Cleaning Windows Update leftovers pauses the Windows Update service for a moment. Best not to do it while
  Windows is in the middle of installing updates.
- On Ubuntu, closing Firefox or Chrome keeps your tabs, but apps that would normally ask "save changes?" won't
  get the chance. Save your work first.
