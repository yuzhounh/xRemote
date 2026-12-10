# xRemote Changelog and Development History

xRemote is developed from [1Remote 1.3.0](https://github.com/1Remote/1Remote/tree/1.3.0); the upstream baseline commit is `792d78d9eceb9e1a72b1b5317f501f373998cb2d`. This page records xRemote's own feature iteration; the foundational capabilities such as RDP, SSH, VNC, SFTP, multi-protocol management, tabs and the quick launcher come from upstream.

## Scope and historical versions

- The development records for Rev.1–Rev.8 below all took place on **2026-10-15 (Asia/Shanghai)**; Rev.1 includes several rounds of changes that were not given their own incrementing revision and is summarized by the final implementation of that stage.
- Rev.1–Rev.6 were originally local iterations without standalone source tags per version; their development logs have now been back-filled release by release in the [release list](https://github.com/yuzhounh/xRemote/releases). The historical entries use the tags `history/v1.3.0-r01` to `history/v1.3.0-r06`, which link only the historical notes; GitHub's auto-generated Source code archives also contain documentation only. The first public Rev.7 source commit consolidates the accumulated earlier changes, so not every item in it should be treated as new in Rev.7.
- The local machine still keeps the Rev.1–Rev.6 run artifacts, and Rev.6 additionally keeps the Windows portable ZIP and installer EXE. These artifacts are not equivalent to per-version standalone source snapshots; this back-fill adds each version's log while the run directories and old installers stay local.
- [Rev.7](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r07) and [Rev.8](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r08) have formal source tags, Windows portable packages, installers and SHA-256 files.
- The early entries were compiled from the development records, build logs, version metadata and install receipts kept by the project. Original machine deployments, connection addresses, accounts and credential records stay local; the public log keeps only product changes. Features that the original records merged together for Rev.6–Rev.7 are described by stage below, without back-filling per-item commit times that no standalone source proves.
- This page covers the Windows release history up to Rev.15.

## Main changes relative to 1Remote 1.3.0 (up to Rev.8)

### Session window and daily operation

- Redesigned Chrome-style tab bar: fixed rounded corners, outward bottom curves, hidden dividers on both sides of the active tab, and fixed clipping of the first/last tab corners.
- The tab dropdown is split into the current tab and recent successful connections; the current item switches directly, recent items open a connection, already-open items are excluded, and at most 8 are listed.
- The main and session windows adopt Windows App SDK native title-bar buttons, reserving space for DPI and the system button area; the session window's close button closes all tabs in that window, while single tabs can still be closed individually.
- Full screen uses a dedicated button to enter and the RDP top connection bar to exit; F11 is left to remote applications.

### Connection management and credentials

- Added periodic TCP port reachability checks, showing connection status in the list and cards, with check time and connect latency. The status reflects target-port reachability and performs no login authentication.
- Added a dedicated search bar in the main window supporting Ctrl+F, a match count, Esc to clear and collapse, and narrow-window layout fallback.
- The Status, Name, Target and Protocol columns support dragging widths and saving them; when notes are hidden the whole column collapses while its original width is kept.
- Sort field and direction are chosen separately, record-number descending is added, and list and tree-view behavior is synchronized.
- Added an in-app RDP password path: entered by the user, encrypted with the current Windows user's DPAPI, matched and reused by connection ID, address, port and username; re-prompted when unreadable or when the target changes. It is meant for environments with Credential Guard enabled while keeping system protection settings.

### Appearance, menus and settings

- Adopted the xRemote name, gradient-monitor-and-arrow logo, and unified branding across program, desktop, tray, main UI and About page; the main UI and About page use shared vector controls.
- Unified light/dark title bars, rounded menus, submenu sizes, selection marks and hover feedback; the light theme finally uses a neutral light gray, keeping custom colors and fonts.
- Slimmed the tray menu, added a main-menu theme quick toggle; windows located off-screen are restored to the visible workspace.
- Completed Simplified Chinese settings text and tidied the About page and component acknowledgements.
- Redesigned the quick launcher's search area, result rows, name/address hierarchy, account info, protocol labels and theme selection state; unified plain keyword search.
- Tidied the protocol-settings card width, padding, input columns, title separator and add button, and changed protocol navigation to a flat list.

### Updates, releases and builds

- Updates are checked against the self-owned GitHub repository, comparing the upstream baseline with the continuously increasing Rev. revision; checking is on by default and opens the corresponding release page for manual install.
- When the anonymous GitHub API is rate-limited, it falls back to checking the same repository's formal release page.
- Provides a self-contained Windows x64 portable ZIP and an Inno Setup installer EXE; the installed build uses AppData by default and the portable build uses the program folder, and uninstalling the installed build keeps user configuration.
- Dependency changes are saved as patches with a preparation script; the upstream assembly, configuration and credential identifiers are kept for data compatibility.

## Per-release development log

### 1.3.0 Rev.15 — Resolution presets, network advice and unified menus

2026-10-20; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r15), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r15).

- Added nine common resolution presets to RDP connection editing; choosing one fills width and height automatically, manual entry remains available, the picture fits the window, and it takes effect after reconnecting.
- When an embedded RDP connection keeps reporting the lowest network quality for 20 seconds, it prompts once that the resolution can be lowered; the user chooses “lower this session” or “keep current”, it never disconnects proactively and never auto-raises back to high resolution. Multi-monitor and external mstsc sessions do not use this prompt.
- Rebuilt the connection-check and alternate-address switching UI, showing countdown, latency and failure reason, with cancel, re-check, and selectable/copyable address.
- Unified the connection row, connection card action menu and the list/tree add-import menu into the hamburger menu's rounded corners, padding, border and theme colors.
- Added remote-access monitoring: when other remote-control software is detected controlling this machine, it stops this RDP connection and its drive redirection; when the state is unknown it keeps the connection and warns, and asks you to close the tab manually when it cannot confirm.
- Custom device icons were added to candidates and using an already-used server icon is supported.
- The update helper handles Windows file-replacement error 1175 with a same-volume atomic rename fallback within a durable transaction and full rollback set; the signed manifest version is compared numerically and is compatible with two-digit revision tags.
- The source repository adds the Android client project (experimental, not part of this Windows release package), the device-control service and its checks, and the control-service install script.
- The release is a self-contained Windows x64 full package; updating keeps configuration, connections, credentials and storage mode.

### 1.3.0 Rev.14 — Version-info layout and consolidation of complete changes

2026-10-16; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r14), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r14).

- In About, both “Version” and “New version” are shown with the label and version number on two lines, and the two labels use the same font, size and color.
- Only the version number on the second line of the new version links to the release notes; when an update is ready a separate “Restart and update” button is kept.
- Kept the About top-right × and Esc to close, without a bottom “Close” button.
- Shortcuts created by the app and installer use the English note `xRemote - Based on 1Remote`, removing a version number that would go stale.
- The complete release package retains device details, resizable column layout, background cache refresh, edit-save protection, and the shared controls' theme, menu, input and scrollbar changes; updating program files keeps configuration, connections, credentials and storage mode.
- The source uses a publicly obtainable shared-library baseline plus in-repo patches, keeps the same implementation, and supports a full checkout and build.

### 1.3.0 Rev.13 — Device-details layout and unified background refresh

2026-10-16; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r13), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r13).

- The details left column shows device info then storage, and the right column shows remote sessions; full session fields are shown directly, removing the “More session information” collapse entry.
- Pairing, manage-connection and refresh actions are placed in the remote-sessions title row; the desktop preview feature was removed.
- The scrollbar sits closer to the window's right side with dedicated content spacing to avoid overlapping card borders.
- Storage usage above 90% uses red `#C42B1C`, otherwise blue `#0070CB`, colors taken from the local Windows native capacity-bar theme.
- Unified background cache checking while the app runs, including when minimized to the tray; device info older than 24 hours and storage older than 1 hour are re-read, fresh cache is reused, and manual refresh is kept.
- Remote sessions share the main window's 30-second polling and in-flight requests, so details no longer start a separate poll; disk snapshots from hardware collection can be reused for an expired storage cache, reducing duplicate collection.

### 1.3.0 Rev.12 — Streamlined device details and default column visibility

2026-10-16; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r12), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r12).

- The main list's “Remote usage” column is hidden by default and can be enabled from the column-header right-click menu as needed; restoring default columns keeps it hidden, and existing manual visibility settings are kept.
- Actions in device details such as refresh, pairing, connection management and preview image are unified as blue text links, removing the persistent gray background and border.
- Details keep only three outer cards — remote sessions, device information and storage; internal content such as account and disks is separated by whitespace and dividers, and the desktop preview and notes are merged into device information.
- The storage usage bar is fixed to the Windows-style blue and no longer appears gray under the light theme.

### 1.3.0 Rev.11 — Device details, remote-usage state and resizable column layout

2026-10-16; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r11), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r11).

- Port online status and remote-usage status are shown in separate columns; the active remote connection count is shown, and unpaired, failed or expired data explicitly shows unknown.
- Added a device-details entry showing account and sessions, connection source, Windows, boot time, CPU, memory, GPU, physical disks and partition space; it reuses the existing device-management service's pairing authentication.
- The details window is wider and uses a two-column layout that switches with window width; each card title has a unified “Refresh” on the right, with hardware and storage refreshed independently.
- Dragging column headers reorders them, and visibility, order and width are saved locally; name, tags and notes stay independent.
- Clicking the normal area of a list row launches the connection; the blue “Details” link, checkbox and menu keep independent actions to prevent accidental double-launch.
- Unified the header hand cursor, usage-column alignment, details hover effect, and circle-free collapse arrows under light and dark themes.
- Provides a Windows x64 installer, complete portable package and signed update manifest containing all the above features, reusing Rev.10's silent auto-update.

Device information and remote usage require the target device to run a compatible management service and be paired; this release does not include a new Android APK or device-side service release.

### 1.3.0 Rev.10 — Silent auto-update and popup title-bar fix

2026-10-16; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r10), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r10).

- After a higher formal release is found, downloads the full update package in the background, verifies the RSA signature, version, size and each program component's SHA-256, then stages it.
- After the program truly exits, a windowless helper upgrades silently; closing the main window to the tray does not install, and it never pops up, steals focus, forces exit or restarts.
- About shows downloading, preparing, ready and retry states with a user-clicked “Restart and update” entry; disabling auto-update stops automatic download and application.
- Added a standalone native launcher that completes or recovers an unfinished upgrade before .NET is loaded; on failure it restores the original program file set, keeping data, settings, credentials and the original storage mode.
- The desktop shortcut and auto-start keep using the `xRemote.exe` entry, with the internal host as `xRemote.App.exe`, preserving the original launch arguments and working directory.
- Fixed a read-only property binding exception in the About page's update action.
- Fixed the top-right native buttons staying light when the popup mask appears; the buttons darken with the mask and return to the theme color when the popup closes.
- Provides a self-contained Windows x64 installer EXE, complete portable ZIP, their SHA-256 files, and the `xRemote-update-win-x64.json` signed manifest needed for auto-update.

This release targets the Windows client only; it does not include an Android APK or device-side service. An older build without the updater must be upgraded manually once before auto-update can be used.

### 1.3.0 Rev.9 — UI, connection editing and interaction updates

2026-10-16; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r09), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r09).

#### Windows formal release

- Connection editing became a separate window with unified Add, Duplicate, Edit and Bulk edit entries; reopening the same connection activates the existing window, and pending saves are handled when switching the edited object.
- Existing connections autosave and show status; new connections and bulk edits keep explicit saving, wait for saving on close, and can retry on failure.
- Switching protocols previews the form first; the saved protocol changes only after explicit confirmation, and you can return to the original protocol and keep editing.
- Changes confirmed in popups for credentials, arguments, icons and more are included in the save; fixed an issue where reselecting the same credential source overwrote the input.
- Fixed the multi-line editor being unable to redo after undo, unified the below-field validation hints, and improved button keyboard navigation, focus and saving.
- Settings became a separate window that restores and activates the existing window when reopened; tidied the data-source and credential management entries.
- Unified the grouping, input columns and spacing of RDP, RemoteApp, SSH, SFTP, FTP, Telnet, VNC, serial and local-program forms.
- Tidied external runners, command arguments and alternate-credential layouts, and unified dropdown options, help buttons, collapsible groups and themes.
- Unified input, message, password, icon, alternate-address and error-report popups, improving long text, narrow windows and workspace adaptation.
- Added 14 languages to settings, edit forms, the main menu and popups, and improved option, hint and post-language-switch text updates.
- Menus use background feedback without a black border on hover and focus; optimized dark menus, status columns, top separators, scrollbars and button click areas.
- Added paired-device remote-session view, refresh and confirmed-disconnect entry; requires the device-side management service and separate pairing, and the installer does not include the service.
- Separated port reachability from remote-usage state; after an active disconnect, remote disconnect or takeover it does not reconnect automatically, and network errors retry per policy.
- In-app help links to the Chinese illustrated handbook, and the source adds shared models and dependency style patches.
- Released the Windows x64 portable ZIP, installer EXE and their SHA-256 files.

### 1.3.0 Rev.8 — Update-check rate-limit compatibility

2026-10-15; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r08), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r08).

- On top of Rev.7, added a fallback update-check path when the GitHub API returns 403/429, getting the formal version via the same repository's latest-release redirect.
- Kept the self-owned repository, formal release tags and full revision-number comparison rule.
- Released the Windows x64 portable package, installer and their SHA-256 files.

### 1.3.0 Rev.7 — First public GitHub release and launcher tidy-up

2026-10-15; [release and download](https://github.com/yuzhounh/xRemote/releases/tag/v1.3.0-r07), [source](https://github.com/yuzhounh/xRemote/tree/v1.3.0-r07).

- Created the self-owned public repository; the first commit contains the accumulated Rev.1–Rev.6 customization; kept upstream history and pinned submodules, and reproduces the customized build via dependency patches and scripts.
- In the Rev.6–Rev.7 stage, reworked the quick launcher: larger search and result areas, a distinct name/address hierarchy, tidied account info, small protocol labels, theme feedback and omittable highlighted text.
- Simplified launcher settings, removed the matcher option, unified case-insensitive plain keyword matching, and fixed a mix-up of result count and corner radius.
- In the same stage, tidied the protocol card's adaptive width, flexible input columns, title and divider, add button, terminal-theme preview and flat navigation.
- For the first time provided a Windows portable package, installer and checksum files together on GitHub.

### 1.3.0 Rev.6 — Own update source and dual-format packaging

2026-10-15; local build and daily-use version, [history back-fill](https://github.com/yuzhounh/xRemote/releases/tag/history/v1.3.0-r06), no standalone source archive for this version.

- In the Rev.6–Rev.7 stage, switched the update source to `yuzhounh/xRemote`, comparing baseline and revision via formal release tags, excluding drafts, pre-releases and upstream tags.
- Changed “Do not check for new version” to the positive “Check for new version”, default-on for new configuration while staying compatible with the old config key; disabling the option stops scheduled checks.
- Removed the original upstream HTML update check and the Microsoft Store update jump.
- Generated a self-contained portable ZIP and installer EXE with version `1.3.0.6`; the local install receipt confirmed the switch to Rev.6, keeping existing configuration, database, passwords and protocol files.

### 1.3.0 Rev.5 — Theme-following menus and compact submenus

2026-10-15; local build and daily-use version, [history back-fill](https://github.com/yuzhounh/xRemote/releases/tag/history/v1.3.0-r05).

- Light popup menus now use the current theme's primary color directly, matching the title bar; the main menu, all submenus and context menus share surface, border and hover resources.
- Second-level menus drop a fixed width and lay out by content, keeping the unified font, line height, selection mark, rounded corners and padding.
- Completed the Release build and switched the local run version, verifying user data files stayed consistent during migration.

### 1.3.0 Rev.4 — Neutral light-gray theme and rounded menus

2026-10-15; local build and daily-use version, [history back-fill](https://github.com/yuzhounh/xRemote/releases/tag/history/v1.3.0-r04).

- Adjusted Rev.3's light-blue Light theme to a neutral light gray: the main window and session bar use `#F5F5F5`, content and the active tab use white, and text and controls use grayscale emphasis.
- Automatically migrated the previous default Light colors, keeping custom colors, fonts and the Dark base colors.
- Unified the rounded corners and inner padding of the main menu, submenus, shared context menus, session-tab menu and settings dropdown; adjusted the tray light separator.

### 1.3.0 Rev.3 — Chinese settings, unified menus and theme

2026-10-15; local build and daily-use version, [history back-fill](https://github.com/yuzhounh/xRemote/releases/tag/history/v1.3.0-r03).

- Completed Simplified Chinese text for General, Launcher, Theme and protocol settings while keeping protocol, software, font names and internal identifiers.
- Unified the font, line height and selection mark of the View, Sort and Theme submenus, completed radio state in the theme menu, and displayed sort ID as “Record number”.
- Tidied the centered and symmetric padding of protocol-settings cards.
- Unified theme feedback between the main window and session bar; Light used light blue at the time and was adjusted to neutral light gray in Rev.4.

### 1.3.0 Rev.2 — Consolidated native session title bar and light tab bar

2026-10-15; local build and daily-use version, [history back-fill](https://github.com/yuzhounh/xRemote/releases/tag/history/v1.3.0-r02).

- Consolidated the native session title bar, unified thin-line icons and light tab bar completed late in Rev.1 into an explicitly numbered `1.3.0.2` build.
- Continued the main window's native-title-bar approach: the session window uses the system minimize, maximize/restore and close buttons while keeping a separate full-screen entry; the remote content size is adjusted to the actual client and title-bar height.
- Removed the obsolete “close button on the left” settings entry, and updated the drag area and placeholder per the native button area and DPI.
- Completed the local switch and a subsequent program update on another computer; migration validation kept the existing connections and configuration. This version mainly consolidates the previous stage's results; not all of the above features first appeared in Rev.2.

### 1.3.0 Rev.1 — Initial xRemote customization

2026-10-15; local multi-round iteration, reusing `1.3.0.1` within the stage, [history back-fill](https://github.com/yuzhounh/xRemote/releases/tag/history/v1.3.0-r01).

- Established the xRemote product name and the versioning rule of upstream baseline plus an independent Rev., and provided a Release daily build without a debug console.
- Designed the Chrome-style tab bar, iterating the top/bottom rounded corners, outward bottom curves, first/last clipping, tab width and active dividers.
- Added the current-tab and recent-successful-connection dropdown and adjusted window and single-tab close behavior.
- Added the in-app DPAPI RDP password store and target-matched reuse.
- Added TCP online status, card status text, a dedicated search bar, sort direction and saved column widths; hiding notes collapses that whole column.
- Completed the gradient-monitor-and-arrow logo, shared vector controls, About-page tidy-up, and a redesigned, slimmed tray menu.
- The main window adopted the native Tall title bar, added a theme quick menu and off-screen window position recovery, and adjusted in-title-bar search and narrow-window fallback.
- Full-screen interaction finally uses a button to enter and the connection bar to exit, withdrawing the briefly adopted F11 interception during development and leaving keys to remote applications.
- At the end of the stage, completed the native session title bar and light tab bar, later consolidated into Rev.2.

## Ongoing maintenance

At a formal release, add the corresponding version entry on this page, state the changes relative to the previous version, and synchronize the source tag, release notes and artifacts. Work still under local review stays in development state before release to avoid confusion with existing Releases.
