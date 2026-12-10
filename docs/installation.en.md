# Installation & Upgrade

[Back to handbook](README.md) · Next: [Quick Start](quick-start.md)

xRemote is available as a self-contained Windows x64 installer and a portable build. The official download entry is the [xRemote latest release page](https://github.com/yuzhounh/xRemote/releases/latest); choose the package on that page, not the Store or package-manager builds of upstream 1Remote.

## Installed build

1. Download the x64 installer `.exe` from the release page.
2. Exit any running xRemote instance, then run the installer and choose the install directory and the shortcuts you want.
3. When installation finishes, launch `xRemote.exe`.

A fresh install keeps the main configuration and database in `%APPDATA%\1Remote` and local state in `%LOCALAPPDATA%\1Remote`. These folders keep the 1Remote names for data compatibility. For the full file list see [Data locations](data-and-credentials.md#storage).

When installing into an existing portable folder, the installer keeps that folder's portable-mode choice and does not automatically move existing configuration to AppData. Uninstalling keeps the configuration you created, but you should still back it up before uninstalling.

## Portable build

1. Download the Windows x64 `.zip` from the release page.
2. Extract it to a dedicated writable directory and run `xRemote.exe` there. Do not run it directly inside the archive.
3. Keep the bundled `FORCE_INTO_PORTABLE_MODE` marker. Portable mode stores configuration, database and local state in the program folder.

Portable mode makes it easy to manage where the program and data live; passwords protected by the current Windows user still have migration limits, see [Moving between computers](data-and-credentials.md#migration).

## Check version and updates

Open the menu at the top-right of the main window and choose “About” to see the version. In `1.3.0 Rev.15`, `1.3.0` is the upstream baseline and `Rev.15` is xRemote's own release revision. “New version” and the version number are shown on two lines; click the second line to open the release notes.

Click the **×** at the top-right of the About card, or press **Esc**, to close it.

[![About entry in the main menu](images/main-menu.png)](images/main-menu.png)

[![About page showing the xRemote version and help entry](images/about-version.png)](images/about-version.png)

“Settings → General” → “Download updates automatically, install after exit” controls automatic updates. When a formal new release is found, the app downloads the full update package in the background, verifies its signature and checksums, and once ready shows “Update ready; takes effect next launch” in About with a “Restart and update” entry.

Program files are never replaced while the app is running. After a true exit, a standalone helper updates the program silently, with no installer window and no automatic relaunch; the next normal launch uses the new version. Closing the main window to the tray keeps it running and does not trigger installation. Only when you actively click “Restart and update” does it go through the normal save, exit and relaunch flow, and existing local remote sessions disconnect on exit.

If shutdown or installation is interrupted, the next launch first recovers or completes the update before opening the main interface. If download, signature verification or installation fails, the old version is kept or restored, and the update status is shown only inside the app with a later retry. Configuration, connection database, passwords, custom protocols and the previous storage mode stay unchanged. The app never auto-elevates when it cannot write to a protected directory.

Upgrading for the first time from an older build without the updater requires one manual install of a build that includes it; after that, every formal release must provide both the full package and a signed update manifest, and the client will not auto-install a release package that lacks a trusted manifest.

## Upgrade an existing installation

1. Make sure the connection editor has no unsaved changes and wait for saving to finish.
2. Exit xRemote from the tray menu. The main window's close button may only minimize it to the tray.
3. Save the current configuration, database and local state following the [backup steps](data-and-credentials.md#backup).
4. For the installed build, use the new installer; for the portable build, update the original portable folder with the new program files, keeping the existing data and mode marker. Avoid launching the new package as an empty directory and then wrongly concluding the old data is lost.
5. After launching, check the version, connection list and custom connection-program paths. After moving to another computer or Windows account, re-enter locally remembered passwords as needed.

Do not overwrite DLLs or copy a database that is being written while the program is still running. A custom database location follows your actual settings and may not be the default folder.

## First-launch checks

- If the interface is not in Chinese, choose 简体中文 (Simplified Chinese) under “Settings → General → Language”.
- If the list is empty, first confirm you launched from the original install location, storage mode and Windows account, then check the data-source path.
- If the shortcut does not respond, check under “Settings → General” whether the launcher is enabled and whether the shortcut is taken by another program.

Continue reading: [Add your first connection](quick-start.md#first-connection).
