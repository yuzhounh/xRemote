<p align="center">
  <img src="assets/branding/xremote.svg" width="112" alt="xRemote logo">
</p>

<h1 align="center">xRemote</h1>

<p align="center"><strong>Manage your remote connections in one place and reach every device from a clean tabbed window and a quick launcher.</strong></p>

<p align="center">
  <a href="https://github.com/yuzhounh/xRemote/releases/latest"><img src="https://img.shields.io/github/v/release/yuzhounh/xRemote?style=flat&amp;color=0969da&amp;label=Release" alt="Latest stable release"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-GPL--3.0-f59e0b?style=flat" alt="License: GPL-3.0"></a>
  <img src="https://img.shields.io/badge/Platform-Windows-0078d4?style=flat" alt="Platform: Windows">
  <img src="https://img.shields.io/badge/C%23-.NET-512bd4?style=flat&amp;logo=dotnet&amp;logoColor=white" alt="C#: .NET">
</p>

<p align="center">
  <a href="https://github.com/yuzhounh/xRemote/releases/latest">Download release</a> · <a href="#quick-start">Quick start</a> · <a href="https://yuzhounh.github.io/xRemote/">Handbook (中文/English)</a> · <a href="CHANGELOG.md">Changelog</a> · <a href="LICENSE">License</a>
</p>

xRemote is a Windows remote-session manager customized from [1Remote](https://github.com/1Remote/1Remote). It brings remote desktop, terminal and file-transfer connections together with tabs, quick search and multiple themes. The current release is **xRemote 1.3.0 Rev.24**, which can download the full update package in the background, upgrade silently after a true exit, and use the new version on the next launch.

<p align="center">
  <strong>Light theme · List view</strong><br>
  <img src="assets/screenshots/main-window-light.png" width="958" alt="xRemote main window in light theme, showing the connection list and online status">
</p>

<p align="center">
  <strong>Dark theme · Card view</strong><br>
  <img src="assets/screenshots/main-window.png" width="958" alt="xRemote main window in dark theme, showing device cards and online status">
</p>

## Key improvements over 1Remote

- **Session controls**: a redesigned Chrome-style rounded tab bar, a menu for the current tab and recent successful connections, and native Windows title-bar buttons in both the main and session windows.
- **Connection management**: independent online and remote-usage status, device details, a Ctrl+F search bar, and a saved column order/visibility/width. RDP passwords are stored and reused with in-app DPAPI encryption.
- **UI cleanup**: unified branding, light-gray/dark themes, rounded menus and Chinese settings, a redesigned launcher, and a tidied protocol-settings layout.
- **Release maintenance**: independent xRemote versions, a project-owned GitHub update source, and self-contained portable and installed builds.

The [release list](https://github.com/yuzhounh/xRemote/releases) shows the changes release by release; the [version history](CHANGELOG.md) provides a summary. Rev.1–Rev.6 are retrospective log entries whose archives contain documentation only; standalone application source tags and formal installers are provided from Rev.7 onward, and the first public Rev.7 source already includes the earlier work.

## Features

- **Multi-protocol**: RDP, SSH, VNC, Telnet, FTP, SFTP, RemoteApp and custom external programs.
- **Tabbed sessions**: manage several remote sessions in one window and switch devices by tab; RDP supports multiple monitors and HiDPI.
- **Quick launcher**: press `Alt + M` to search and launch a connection, with full keyboard support.
- **Connection management**: organize devices with groups, tags, icons, colors and notes, configure connection scripts, and import mRemoteNG connections.
- **Look and feel**: light and dark themes, a multilingual UI, and custom protocol runners.
- **Own update source**: by default it checks this repository's formal releases, downloads and verifies the full package in the background, installs silently after a true exit, and uses the new version on the next launch.
- **Two install options**: a self-contained Windows x64 portable package and an installer, so you can choose what fits your workflow.

## Quick start

1. Open the [latest release page](https://github.com/yuzhounh/xRemote/releases/latest) and download the Windows x64 installer (`.exe`) or portable package (`.zip`).
2. Install and launch xRemote, or extract the portable package and run `xRemote.exe`.
3. Create a connection, choose the protocol and fill in the device address and account; after saving you can connect, or use `Alt + M` to search and launch it.

The installer keeps its configuration in Windows AppData by default; the portable build keeps it in the program folder. Before upgrading, exit the old version and keep your existing configuration, database and credential files. Uninstalling the installed build keeps your user configuration.

For the full illustrated guide (Chinese and English), see the [handbook](https://yuzhounh.github.io/xRemote/), covering installation and upgrade, quick start, connection editing, launcher and sessions, external runners, and data and credentials. The [documentation source](docs/README.md) is maintained with the project.

## Build from source

Install the .NET 10 SDK, then on Windows initialize the submodules and apply the dependency patches maintained by the project:

```powershell
git submodule update --init --recursive
.\scripts\Prepare-Dependencies.ps1
dotnet publish Ui/Ui.csproj -c Release -r win-x64 --self-contained true -o artifacts/publish
.\scripts\Package-WindowsRelease.ps1 -PublishDirectory artifacts/publish
.\scripts\Build-WindowsInstaller.ps1 -PackageDirectory artifacts/package-2.0.0
```

Building the installer also requires Inno Setup 6; building the runtime-independent launcher at release time requires the Visual C++ Build Tools. The release entry point is the native `xRemote.exe`, which handles an unfinished update before the .NET runtime is loaded; the main program host `1Remote.exe` is renamed to `xRemote.App.exe` when packaging and still uses the internal `1Remote.dll`. A release package contains only program files and the portable-mode marker, never local connection configuration, databases or credentials.

Each release ships an `xRemote-update-win-x64.json` signed manifest together with the full ZIP; the packaging script signs with the private key in the local ignored directory `update-signing-private/release-key.xml`, while the client only embeds the public key `Updater/update-public-key.xml`. The private key must never be committed, uploaded or regenerated during ordinary rebuilds. A build machine without the private key can still compile, but it must obtain the existing signing capability before producing a package for automatic updates. Updates download in the background, apply silently after a true exit, and take effect on the next launch; see [Installation & Upgrade](docs/installation.md).

## Internal maintenance documentation

The public handbook lives in `docs/` and is published by MkDocs. `docs-internal/` holds local internal material; it is excluded from Git commits and is not part of the documentation site source:

- Documentation and help-entry maintenance log: `docs-internal/documentation.md`
- Build and validation log: `docs-internal/baseline_validation.md`
- Local and remote integration update log: `docs-internal/local_integration.md`
- New-device ControlHost install guide: `docs-internal/new-device-controlhost-install.md`, with local deployment conventions maintained as internal operation material.
- Current Android design: `docs-internal/android-design.md`
- Windows update design: `docs-internal/windows-update-design.md`
- Connection editor design: `docs-internal/editor-design.md`
- Session-control design and implementation boundaries: `docs-internal/session-control-design.md`

These paths are for the local workspace; the public repository and documentation site do not contain the corresponding files.

## Versioning

- Starting with `2.0.0`, the Windows desktop, Windows ControlHost, and Android builds share the xRemote version in `Ui/AppVersion.cs`. The Windows file version is `2.0.0.0` and the Android version code is `200000000`.
- New versions use Git tags such as `v2.0.0` and Windows packages such as `xRemote-v2.0.0-x64.zip`. For the first upgrade from Rev.24 to 2.0.0, exit xRemote and use the signed local update package.
- For data compatibility, the internal assembly, configuration file names and credential storage identifiers continue to use 1Remote.

## License and acknowledgements

This project is developed from [1Remote](https://github.com/1Remote/1Remote) and released under the [GNU GPL v3](LICENSE). Thanks to the original author and contributors for the remote-session management foundation.

<!-- server-map 2026-10-24 -->
## Server directory

- `D:\WangJing\xRemote` on three servers (shared with `20261014 SSH`).
- Master mapping: `D:\Archives\20261022 Disks\docs\server_project_map.md`; directory rules are in the global “Directory and file management” policy.
