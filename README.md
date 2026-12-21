# Optimize PC Usage | KovaRam

KOVARAM monitors physical memory on Windows and selectively trims idle background helpers when memory pressure persists.

[Download KOVARAM for Windows x64](https://github.com/mthblnnn/KOVARAM/releases/latest/download/Kovaram.exe)

![KOVA RAM dashboard with live memory readings and plugin controls](images/dashboard.png)

## Installation and updates

Download Kovaram.exe for Windows 10 or 11 x64. The runtime is included. Run the executable and choose **Install the plugin** to enable monitoring at sign-in.

The first public release includes live pressure readings, a standalone tray plugin, manual optimization, temporary CPU and GPU scheduling adjustments for eligible background helpers, and dated release notes. The plugin checks GitHub at startup, every six hours, and on demand from its tray menu. When a newer stable release appears, the dashboard offers it. Choose **Update available**: KOVARAM downloads the release, verifies its size, SHA-256 and file version, installs it and restarts. An older executable is never installed or kept.

## Changes in 1.5.1

Updates now install themselves instead of only opening GitHub. The app detects the latest release, verifies the downloaded executable, replaces every managed copy through a detached installer and restarts. A newer copy can no longer be replaced by an older one, and a newer executable closes an older running instance instead of silently showing its window. The window design is unchanged.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.4.1

The violet, red and blue-green backdrop returns to the dashboard, startup screen and live cleanup view. The repository screenshots show the updated palette in version 1.4.1.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.4.0

Manual cleanup now reports each command as it runs. The dashboard shows actual step progress and measured changes in RAM in use, available RAM and standby cache. The numbers are system readings and can move in either direction while other apps work.

Starting cleanup from the tray uses the same dashboard. The animated K stays in the same position while startup becomes the dashboard. The header controls sit closer to the window edges, and the background now uses a restrained dark gradient.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.3.1

The new dial shows live CPU load with a needle that moves between samples. The illuminated outer ring shows how much physical memory is in use. During startup, the needle follows the setup progress.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.3.0

**Run full cleanup** runs the five Windows memory commands in sequence from the dashboard or tray. Approve Windows once to run the batch. The operation reports failed steps after it finishes. **Memory tools** also makes each command available individually.

The background plugin keeps separate pressure thresholds for memory, CPU and GPU. When CPU or GPU scheduling is enabled, sustained high utilization can trigger a temporary priority reduction for one recognized background helper that contributes to the load. Games, Discord and other applications outside the helper list are excluded from those automatic actions.

The dashboard now groups plugin status and memory pressure, uses an animated activity ring, and lets you browse release notes at your own pace. Startup traces the background K and shows preparation steps. Window controls show their icons on hover and fade during window changes.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.2.0

**Memory tools** is available in the dashboard and tray menu. Each command runs separately and requests administrator approval where needed.

- Empty working sets
- Empty system working set
- Empty modified page list
- Empty standby list
- Empty priority 0 standby list

The working-set command can reclaim resident pages from running applications and services. Applications may need to load those pages again. Automatic background passes keep their separate, selective behavior.

The dashboard now shows live CPU utilization and the busiest GPU engine, above the independent scheduling controls. Values come from Windows performance counters. A dash indicates a reading is unavailable.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.1.2

The dashboard now shows release notes as soon as it opens. The notes advance every eight seconds and return to the newest entry after the oldest one. Use the arrows to browse, pause to keep a note on screen, or open **History** to read the complete scrollable list.

Command icons identify plugin actions, standby-cache cleanup, download and update actions, and CPU and GPU scheduling. The footer has distinct Discord and Instagram icons with the handle **mth.blnn** under each label.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.1.1

The dashboard brings back the outlined K, the two-line headline and the animated circular mark. Memory readings, plugin actions and CPU and GPU controls now share one column. The footer keeps contact credits visible and opens release notes inside the main window.

The screenshots in the repository show the complete Windows window at startup and on the dashboard, including its rounded corners.

Download Kovaram.exe for Windows x64, run it and select **Update the plugin** if prompted.

## Changes in 1.1.0

KOVA RAM 1.1.0 adds the angular violet K to the window and tray, an animated dashboard mark, rounded window corners, redesigned controls and visible contact credits.

**Clear standby cache** requests the Windows standby-list purge directly. Windows asks for administrator approval. Standby pages already count as available memory, so clearing them may leave available RAM unchanged and can require Windows to read data again. Automatic monitoring continues to use the selective background policy.

CPU and GPU scheduling are independently switchable from the dashboard or tray. Both options start off. These controls affect temporary scheduling priority during automatic passes.

Download Kovaram.exe for Windows x64, run it, then use **Update the plugin** if prompted.

## Using the tray plugin

Close the dashboard to keep the plugin running. Right-click the tray icon to open KOVARAM, open **Memory tools** or stop monitoring for the session. Open the dashboard to restart a stopped plugin. Use the arrows on the dashboard to browse the release notes. Open **History** for the complete list.

## What happens under pressure

The plugin waits for three consecutive pressure readings and allows at least three minutes between automatic passes. It checks the identity, memory use, visibility, CPU activity and I/O of recognized background helpers such as Windows Search, Microsoft Widgets, OneDrive and Dropbox. Games, Discord and unknown processes are excluded from trimming.

Each pass handles at most one eligible process. After a trim, KOVARAM measures resident memory again after 5.5 seconds. It gives the executable ten minutes before another attempt, or thirty minutes if the initial gain was small or more than half of the released memory returned. Windows controls how long pages stay out of memory.

Under pressure, a busy eligible helper may briefly yield CPU and GPU scheduling priority. The plugin attempts to restore its previous priorities within five seconds. This manages scheduling and does not clear GPU memory. The five **Memory tools** commands are manual and work independently of the automatic pressure threshold.

![Startup and system detection](images/startup.png)

## Local files and network access

The plugin installs under %LOCALAPPDATA%/Programs/Kovaram/Plugin. Recent activity is recorded under %APPDATA%/Kovaram/plugin.log. Update checks read public release metadata from the GitHub API.

## Verify the download

SHA-256 for version 1.5.1: `7e75bb2ab434e5bea0c46497421ca65dc8c416510e38c87620f6ae35f271e307`

## Build from source

The source in this repository targets Windows 10/11 x64 with the .NET 11 SDK and WinForms.

```powershell
dotnet build .\Kovaram.csproj -c Release
dotnet publish .\Kovaram.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o .\dist
```

The version lives in `<Version>` inside `Kovaram.csproj`. Increment it before publishing a GitHub release: the app compares it with the release tag and refuses anything older.

## Contact

Discord: mth.blnn  
Instagram: mth.blnn
