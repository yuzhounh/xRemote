# Quick Start

[Back to handbook](README.md) · Previous: [Installation & Upgrade](installation.md) · Next: [Connection Editing](connection-editing.md)

Prepare a device with the matching remote service already enabled, together with a usable address, port and account. xRemote manages and initiates connections; the target device's RDP, SSH or file service must be configured in advance.

<a id="first-connection"></a>
## Add your first connection

1. Click the **＋** at the top-right of the main window and choose “Add”.
2. Choose a protocol at the top of the window, for example RDP for a Windows remote desktop or SSH for a Linux terminal.
3. Fill in the name, address and port, then scroll down for credentials and protocol options. An example name such as “Office PC” is fine; the example address `192.0.2.10` is illustrative only and should be replaced with your own device address.
4. Enter the required account details; if you need to enter the password when connecting, use the matching password-prompt option.
5. Click “Create” at the bottom. A new connection must be created explicitly; simply closing the window does not create it.

[![Add and import menu](images/add-menu.png)](images/add-menu.png)

[![New RDP connection with the Create button at the bottom](images/connection-new-rdp.png)](images/connection-new-rdp.png)

Default ports are usually RDP `3389`, SSH/SFTP `22`, VNC `5900`, FTP `21` and Telnet `23`. If the target service uses a different port, follow the actual configuration.

## Start a connection

In list view, click the normal area of a connection row to launch it; “Details”, the checkbox and the menu perform their own actions. Card view still supports double-click to connect, and you can press `Alt + M` to open the launcher, search by name and press `Enter`. Some connections ask for a password or perform target-service authentication; complete them as prompted.

[![Main window with RDP, SSH and SFTP sample connections](images/main-window.png)](images/main-window.png)

“Online” means the target port was reachable during the check; it does not mean account authentication succeeded. “Remote usage” independently shows the number of active remote sessions on the far end, local use, or no active remote connection; when unpaired, unreadable or expired it shows unknown. Port checks and real connections use the same target address, but network proxies, service state and similar factors can affect the result.

<a id="device-details"></a>
## View device details

Click the blue “Details” next to a name to see the device overview, account and remote sessions, hardware and storage. The details window uses a two-column layout by default and switches to one column when narrowed; a manual “Refresh” remains at the right of the card title. As long as xRemote is running, including minimized to the tray, device info older than 24 hours and storage cache older than 1 hour are re-read automatically; opening details reuses fresh cache, and reads immediately when there is no cache. Remote sessions use the main window's 30-second polling and details do not start a separate poll. Times shown on the card are the actual data-collection times; background checks stop after you exit xRemote.

Remote sessions and device information require a compatible xRemote management service on the target device. On first use, click “Import device pairing file” in the “Remote sessions” title row and choose the pairing file generated for that device; a reachable plain RDP port cannot replace management-service pairing. The “Manage connection” item in the same title row uses the existing session-management entry; viewing details and refreshing never sign out the remote account.

## Edit an existing connection

Right-click a connection in the list to open the editor. Valid changes to an existing connection are saved automatically, with the save status shown at the bottom. Creating, bulk editing and changing protocols each have their own confirmation rules, see [Connection Editing](connection-editing.md).

<a id="columns"></a>
## Choose which columns the list shows

Right-click any column header or the blank area of the header row and tick the columns to show. “Name” is always kept; “Status”, “Target” and “Protocol” are shown by default, while “Remote usage”, “Tags” and “Notes” are hidden by default. Saved visibility preferences are preserved; “Restore default columns” restores the default combination above.

The name column shows only the connection name, while tags appear in a separate “Tags” column; the notes column shows a summary of the connection's description and is independent of tags. Hiding a column does not delete tag or note content.

[![Right-click a column header to select Status, Target, Protocol, Tags and Notes](images/columns-menu.png)](images/columns-menu.png)

Drag a column header to reorder whole columns; the device icon before the name moves with it. Hover the right edge of a column to see a drag line and resize that column left or right. Visibility, order and width are saved locally and restored after a restart. “Restore default columns” restores the default visibility and order while keeping your adjusted widths.

## Import existing connections

Click **＋** at the top-right and choose the import that matches your file type: JSON, mRemoteNG CSV, RDP file or PRemoteM database. Back up current data first, then select a file from a trusted source.

Importing connection information does not guarantee that passwords saved by third-party software can be reused directly. After importing, check the protocol, address, port and account before connecting; private keys and external program paths must also exist on the current computer.

## Set language and theme

Open “Settings” from the top-right menu of the main window:

- **General**: language, close-button behavior, the launcher and other daily options.
- **Appearance**: theme, font and font size; expand custom colors when needed.
- **Data & Credentials**: manage the connection database and reusable credentials.
- **Protocols**: choose the built-in or external program used for each connection type.

[![Language and close-button behavior in General settings](images/settings-general.png)](images/settings-general.png)

[![Theme and font in Appearance settings](images/settings-appearance.png)](images/settings-appearance.png)

## What to check first when a connection fails

First check that the address and port are correct, that the target service is enabled, and that the current network or VPN can reach the device. If the port is reachable but login fails, check the account format, password, private key and permissions on the target. When using an external program, also check that it is installed and that its path is valid.

Continue reading: [Editing and saving rules](connection-editing.md#saving) or [Quick search](launcher-and-sessions.md).
