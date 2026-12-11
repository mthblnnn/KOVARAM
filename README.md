# KOVARAM

KOVARAM monitors physical memory on Windows and selectively trims idle background helpers when memory pressure persists.

[Download KOVARAM for Windows x64](https://github.com/mthblnnn/KOVARAM/releases/latest/download/Kovaram.exe)

![KOVARAM dashboard with live memory readings and the active plugin](images/dashboard.png)

## Installation and updates

Download Kovaram.exe for Windows 10 or 11 x64. The runtime is included. Run the executable and choose **Install the plugin** to enable monitoring at sign-in.

The first public release includes live pressure readings, a standalone tray plugin, manual optimization, temporary CPU and GPU scheduling adjustments for eligible background helpers, and dated release notes. The plugin checks GitHub at startup and every six hours. When a newer stable release appears, it opens the dashboard once for that version. Choose **Update available**, download and run the new executable, then choose **Update the plugin**.

## Using the tray plugin

Close the dashboard to keep the plugin running. Right-click the tray icon to open KOVARAM, free resources or stop monitoring for the session. Open the dashboard to restart a stopped plugin. **Release notes** shows the changes included in the installed version.

## What happens under pressure

The plugin waits for three consecutive pressure readings and allows at least three minutes between automatic passes. It checks the identity, memory use, visibility, CPU activity and I/O of recognized background helpers such as Windows Search, Microsoft Widgets, OneDrive and Dropbox. Games, Discord and unknown processes are excluded from trimming.

Each pass handles at most one eligible process. After a trim, KOVARAM measures resident memory again after 5.5 seconds. It gives the executable ten minutes before another attempt, or thirty minutes if the initial gain was small or more than half of the released memory returned. Windows controls how long pages stay out of memory.

Under pressure, a busy eligible helper may briefly yield CPU and GPU scheduling priority. The plugin attempts to restore its previous priorities within five seconds. This manages scheduling and does not clear GPU memory. **Free resources** runs a manual check and reports when no helper qualifies.

![Startup and system detection](images/startup.png)

## Local files and network access

The plugin installs under %LOCALAPPDATA%/Programs/Kovaram/Plugin. Recent activity is recorded under %APPDATA%/Kovaram/plugin.log. Update checks read public release metadata from the GitHub API.

## Verify the download

SHA-256 for version 1.0.0: `720b7755728e3eee37acc36c9354dc3da01db4d7c7bed8ded3ae01545eacc21e`

## Contact

Discord: mth.blnn  
Instagram: mth.blnn
