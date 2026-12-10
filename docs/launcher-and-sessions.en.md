# Launcher & Sessions

[Back to handbook](README.md) · Previous: [Connection Editing](connection-editing.md) · Next: [External Runners](external-runners.md)

xRemote provides a main-window search and a global quick launcher. The former filters the current list; the latter finds and launches a connection quickly.

## Main-window search

Press `Ctrl + F` in the main window to open the search bar and type a name, target address or account. The number of matches after filtering is shown on the right; click the search bar's close button or press `Esc` to exit search.

[![Main-window search bar opened with Ctrl + F](images/main-search.png)](images/main-search.png)

Tags can also filter connections. Column widths can be dragged and are saved; the “View” item in the main-window menu switches between list, card and other display modes.

<a id="launcher"></a>
## Alt + M quick launcher

While the app is running, press `Alt + M` by default to open the launcher. Type keywords, use the up/down arrow keys to select a result, press `Enter` to connect, and press `Esc` to close the launcher.

[![Sample connections and protocol labels in the launcher](images/launcher.png)](images/launcher.png)

The launcher shows the name, target and protocol, and also the account when the relevant option is enabled. When names are similar, check the target and account before connecting.

Under “Settings → General → Launcher” you can enable the launcher, change its shortcut, and control whether account information is shown. If the default shortcut conflicts with another program, switch to an unused combination.

[![Launcher options and shortcut under General settings](images/launcher-settings.png)](images/launcher-settings.png)

<a id="quick-connect"></a>
## Quick connect

In the launcher search screen press `Tab` to switch to quick connect, then choose a protocol and fill in the target. It suits temporary connections; frequently used targets can be saved as their own connections.

“Allow quick connect to remember entered addresses” controls the address history and does not mean remembering the target's login password. Accounts and passwords are still handled by each connection and its authentication method.

<a id="sessions"></a>
## Session tabs and windows

When using a built-in connection program or one that supports integration, sessions can appear in xRemote's tabbed window. Click a tab to switch sessions and use the tab's close button to end the corresponding session. Connections set to “Always open in a new window” create a separate window as chosen.

When using the system `mstsc.exe` mode or an external program without integration, the remote session appears in that program's own window. The external program's tabs, shortcuts and close behavior follow its own rules.

“Settings → General” configures options such as confirming before closing a remote session and the session icon. Disconnecting, closing the client and signing out in the remote system are not the same; to end the remote login, sign out within the target system.

## Tray and exit

The behavior of the main window's close button is set in General settings; it may only minimize to the tray, and remote sessions may keep running. To upgrade the program or end all local processes, choose Exit from the tray menu and handle unsaved changes and session confirmations.

The tray can show recently used connections; “Hide recent sessions” controls whether that list appears.

## Connection status and remote usage

“Online” in the main window primarily means the target TCP port is reachable. It does not prove the password is correct, nor that no other user has a session on the target.

Features such as remote-session queries and pairing with a management service require additional configuration on the corresponding device; do not treat port status as proof that the management service is installed or paired. Basic RDP, SSH and similar connections do not need the management service just to view port status.
