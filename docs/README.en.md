# xRemote Handbook (English)

xRemote brings Windows remote desktop, terminal and file-transfer connections together in one place. The handbook starts with installation and then covers connection editing, quick launching, external connection programs, and data backup.

## Reading order

1. [Installation & Upgrade](installation.md): installed and portable builds, version checks and pre-upgrade preparation.
2. [Quick Start](quick-start.md): add your first connection, connect a device, import, and adjust the interface.
3. [Connection Editing](connection-editing.md): autosave, protocol preview, RDP, RemoteApp and APP configuration.
4. [Launcher & Sessions](launcher-and-sessions.md): Alt + M, Ctrl + F, quick connect and session operations.
5. [External Runners & Macros](external-runners.md): choosing a connection program, the WinSCP example, and variable substitution.
6. [Data & Credentials](data-and-credentials.md): data sources, credential reuse, backup and moving between computers.

[![xRemote sample connection list](images/main-window.png)](images/main-window.png)

## Applicable version

This handbook covers **xRemote 1.3.0 Rev.13 for Windows (16 October 2026)**, based on 1Remote 1.3.0. When reading another release, also check the documentation and [version history](https://github.com/yuzhounh/xRemote/blob/main/CHANGELOG.md) under that tag. The Android client is out of scope for this handbook.

Screenshots were captured with Computer Use on an independent sample instance and exported as cursor-free, click-highlight-free PNGs at the window's native pixels; click an image to open the full-size version. The sample uses the complete theme preset and the current list layout, with independent names, tags and notes; tags and notes are hidden by default and can be enabled from the column-header right-click menu. `192.0.2.10`, `192.0.2.20` and `demo` are demonstration data; the port-status illustrations do not represent a real device connection test. The tutorial screenshots show the light theme, while the README also shows the full dark-theme card view.

## How to open help

The online handbook is published on [GitHub Pages](https://yuzhounh.github.io/xRemote/) and requires a network connection. After downloading the source, you can also open this directory with any Markdown-capable reader; images live alongside the documents in `images/`. The circled **i** opens the in-app parameter help and needs no network.

## Documentation maintenance and sources

Historical release note: [Windows 1.3.0 Rev.9](releases/release-v1.3.0-r9.md). That note corresponds to Rev.9 and does not describe the current version.

The documentation and screenshots are maintained with the application source, and the same Markdown generates the MkDocs site automatically. When a feature or the interface changes, update the corresponding chapter, screenshots and help entry together; never bump only the version number while leaving mismatched steps.

This handbook is written for xRemote and its screenshots come from xRemote. For concepts and advanced features you can also refer to the [1Remote official documentation](https://1remote.github.io/); the upstream origin and open-source license are described in the [project description](https://github.com/yuzhounh/xRemote) and [LICENSE](https://github.com/yuzhounh/xRemote/blob/main/LICENSE).
