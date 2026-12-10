# Connection Editing

[Back to handbook](README.md) · Previous: [Quick Start](quick-start.md) · Next: [Launcher & Sessions](launcher-and-sessions.md)

In the connection editor, choose the protocol at the top; the body sets the name, tags, target address, credentials and protocol options. Scroll down when the content is long, and expand “More connection options” when needed.

<a id="saving"></a>
## Editing and saving rules

- **Existing single connection**: opened by right-clicking in the main window. Valid changes are saved automatically: text saves when you leave the field, and checkbox changes save immediately. Clicking “Save” at the bottom-right or pressing `Ctrl+S` saves immediately; a grayed-out button means there is nothing pending. “Saved” at the bottom means the write completed; if an error appears, fill in the required fields or fix the content, then click “Save”.
- **New connection**: fill it in and click “Create”.
- **Bulk edit**: review the fields that will be applied to multiple connections, then save.
- **Closing the window**: if an unsaved-changes prompt appears, you can save, discard or keep editing. Changes already saved automatically are not undone by closing the window.

[![Editor for an existing connection with save status at the bottom](images/connection-edit.png)](images/connection-edit.png)

[![Choice shown when closing an unsaved draft](images/connection-unsaved.png)](images/connection-unsaved.png)

Invalid input never overwrites the last valid saved value. If a save-failure prompt appears, keep the window open and address the error; do not treat closing the window or the status prompt disappearing as a successful write.

<a id="protocol-change"></a>
## Changing the protocol requires confirmation

When editing an existing connection, clicking another protocol tab first enters a preview. The bottom shows the current protocol and the one being viewed; changes made during preview are not applied to the original connection yet.

To actually convert, click “Change to …” and confirm as prompted; to just inspect fields, click “Return to current protocol”. After converting, verify the port, account and protocol-specific fields.

[![Viewing SSH from RDP: preview and change buttons at the bottom](images/connection-protocol-preview.png)](images/connection-protocol-preview.png)

## Name, tags and alternate connections

The name is used in the list and for search. Add tags via the tag dropdown; tags can filter, and pinning them makes grouping in the main window easier. Color, icon and notes help you recognize a device.

Protocols that support alternate connections can store multiple address/account sets. When automatic address switching is enabled, if the default address is unavailable the alternates are tried in order. Alternate addresses and credentials should point to devices you are actually authorized to access.

## RDP display and redirection

Configure resolution, scaling, full screen, multiple monitors, audio, clipboard and drives as needed. Redirect only the local resources you require. The domain information in the username should match the target Windows sign-in method.

<a id="mstsc-mode"></a>
## System Remote Desktop mode

The `mstsc.exe` mode in the RDP form opens the generated RDP file with the Windows system Remote Desktop, so the session opens in the system client. It suits cases that need system client options.

By default the built-in Remote Desktop control is used. When you select full screen with multiple monitors at different scaling factors, the program may also switch to the system client automatically, depending on that connection's display configuration.

<a id="additional-settings"></a>
## Additional directives

Enter additional directives **one per line** following the example in the edit area. For system Remote Desktop mode, RDP file directives use the `name:type:value` format, for example:

```text
redirectclipboard:i:1
audiomode:i:0
```

Additional settings for the built-in control use control property paths and types, whose syntax differs from RDP file directives. Follow the example shown in the current edit area and do not interchange the two formats.

Ordinary additional settings can supplement or override the corresponding configuration, but program-managed options such as reconnect protection still follow the connection policy. When available, click “Preview connection file” to inspect the generated content; never openly share a file that contains address or account information.

## Sending text and files in a Mac session

Right-click a connected Mac session tab and use “Send local clipboard text to Mac” or “Send files to Mac”. After text is sent successfully, press `⌘V` at the destination on the Mac to paste; the send action itself does not type into the current window.

Files are sent to a separate `xRemote_date-time_id` folder in the Mac download directory, and the receiving folder is shown when done. Duplicate names in the same batch are given different names. The transfer window shows the current file and supports cancellation; cancelling may leave incomplete files. Both features reuse an already configured and trusted local OpenSSH connection and do not use the VNC password to sign in to SSH.

<a id="remoteapp"></a>
## RemoteApp

RemoteApp runs a specified application on the remote computer. Fill in the remote device address, port and credentials, then fill in “Program name” and “Server path” below. The server path is **the program path on the remote computer**, not a local path.

[![RemoteApp program name, server path and additional directives](images/connection-remoteapp.png)](images/connection-remoteapp.png)

The target server must be configured and authorized for RemoteApp in advance; entering a path only in xRemote does not complete the server configuration. If a prompt such as “the program is not in the list of authorized programs” appears, check the server's publishing and authorization settings. Fill in audio and other RDP options as needed.

<a id="app"></a>
## Custom APP connection

APP starts a local program or command with arguments. Enter the local program path and add command-line arguments as needed. The argument name, type, values and reference method follow the argument editor.

[![APP program path, integration options and add-argument entry](images/connection-app.png)](images/connection-app.png)

The program must support the command line itself. Before choosing “Integrate”, confirm it can be embedded in xRemote; use a separate window if it is incompatible. To change the connection program for existing SSH, SFTP, VNC and similar protocols uniformly, see [External runners](external-runners.md).
