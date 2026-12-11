# KOVA RAM

KOVARAM monitors physical memory on Windows and selectively trims idle background helpers when memory pressure persists.

[Download KOVARAM for Windows x64](https://github.com/mthblnnn/KOVARAM/releases/latest/download/Kovaram.exe)

![KOVA RAM dashboard with live memory readings and plugin controls](images/dashboard.png)

## Installation and updates

Download Kovaram.exe for Windows 10 or 11 x64. The runtime is included. Run the executable and choose **Install the plugin** to enable monitoring at sign-in.

The first public release includes live pressure readings, a standalone tray plugin, manual optimization, temporary CPU and GPU scheduling adjustments for eligible background helpers, and dated release notes. The plugin checks GitHub at startup and every six hours. When a newer stable release appears, it opens the dashboard once for that version. Choose **Update available**, download and run the new executable, then choose **Update the plugin**.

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

Close the dashboard to keep the plugin running. Right-click the tray icon to open KOVARAM, clear the standby cache or stop monitoring for the session. Open the dashboard to restart a stopped plugin. The dashboard cycles through recent release notes. Open **History** for the complete list.

## What happens under pressure

The plugin waits for three consecutive pressure readings and allows at least three minutes between automatic passes. It checks the identity, memory use, visibility, CPU activity and I/O of recognized background helpers such as Windows Search, Microsoft Widgets, OneDrive and Dropbox. Games, Discord and unknown processes are excluded from trimming.

Each pass handles at most one eligible process. After a trim, KOVARAM measures resident memory again after 5.5 seconds. It gives the executable ten minutes before another attempt, or thirty minutes if the initial gain was small or more than half of the released memory returned. Windows controls how long pages stay out of memory.

Under pressure, a busy eligible helper may briefly yield CPU and GPU scheduling priority. The plugin attempts to restore its previous priorities within five seconds. This manages scheduling and does not clear GPU memory. **Clear standby cache** explicitly asks Windows to purge standby pages, with administrator approval. This manual action works independently of the automatic pressure threshold.

![Startup and system detection](images/startup.png)

## Local files and network access

The plugin installs under %LOCALAPPDATA%/Programs/Kovaram/Plugin. Recent activity is recorded under %APPDATA%/Kovaram/plugin.log. Update checks read public release metadata from the GitHub API.

## Verify the download

SHA-256 for version 1.1.2: `1b725ae25a8c9e0ba431229c4abe083c5d471c7e568baea7bae7ad95d117a1a7`

## Contact

Discord: mth.blnn  
Instagram: mth.blnn
