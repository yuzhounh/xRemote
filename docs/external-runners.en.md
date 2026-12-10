# External Runners & Argument Macros

[Back to handbook](README.md) · Previous: [Launcher & Sessions](launcher-and-sessions.md) · Next: [Data & Credentials](data-and-credentials.md)

A runner is the connection program that actually opens a session. xRemote provides built-in connection methods and can also call a local PuTTY, KiTTY, WinSCP or VNC client. The “Default connection program” in settings decides which one a protocol uses by default.

<a id="configuration"></a>
## View and choose a connection program

1. Open “Settings → Protocols”.
2. Select VNC, SSH, Telnet, Serial, SFTP or FTP on the left.
3. Expand the program you need and check its path and arguments. When a built-in program needs no extra configuration, the page says so directly.
4. Confirm the external program is installed on the current computer, then choose the default connection program at the top.

The RDP system-client option lives in the connection editor; see [System Remote Desktop mode](connection-editing.md#mstsc-mode). To create just a standalone program entry, use an [APP connection](connection-editing.md#app).

## WinSCP configuration example

In SFTP settings, expand WinSCP:

1. Click “Select” and pick the `WinSCP.exe` that actually exists on this computer. The sample default path does not mean it was installed automatically.
2. Check the arguments for “Sign in with password” and “Sign in with private key” respectively.
3. To use WinSCP by default, choose it under “Default connection program” at the top.
4. Return to the connection list and test with an SFTP connection you are authorized to access.

[![WinSCP configuration expanded under SFTP](images/runner-winscp.png)](images/runner-winscp.png)

The built-in password-mode argument example is:

```text
sftp://%1RM_USERNAME%:%1RM_PASSWORD%@%1RM_HOSTNAME%:%1RM_PORT%
```

The private-key mode uses a separate argument template:

```text
sftp://%1RM_USERNAME%@%1RM_HOSTNAME%:%1RM_PORT% /privatekey=%1RM_PRIVATE_KEY_PATH%
```

The arguments must match the syntax of your WinSCP version. Quote paths containing spaces according to the external program's rules; when checking generated arguments, never paste real passwords or private-key content into public issue reports.

<a id="macros"></a>
## Argument macros

Click the circled **i** to the right of the argument input area to see the variables available for that protocol. Click the **×** at the top-right or press **Esc** to close the help window. The circled **?** opens this configuration guide.

[![In-app argument help window](images/runner-macros.png)](images/runner-macros.png)

Common variables include:

- `%1RM_HOSTNAME%`: the connection address.
- `%1RM_PORT%`: the port.
- `%1RM_USERNAME%`: the username.
- `%1RM_PASSWORD%`: the password.
- `%1RM_PRIVATE_KEY_PATH%`: the private-key file path used by the external program.
- `%STARTUP_PATH%`: the application startup path.

Available variables differ by protocol; the **i** popup is authoritative. The variables keep the `1RM` prefix for compatibility with existing configuration; do not rename them to `%XREMOTE_...%`, and do not copy old names such as `%HOSTNAME%` from older tutorials.

## Add a custom program

Click the **＋** to the right of “Default connection program”, enter a unique program name, then configure the program path, command line and any required environment variables. Which values the arguments support depends on the chosen protocol and the external program's own command-line interface.

Unless you explicitly need to change the default program for the whole protocol, keep the existing default and switch after finishing the configuration. The program's configuration is stored in [`Protocols/` in the data directory](data-and-credentials.md#storage).

<a id="special-characters"></a>
## Environment variables, special characters and integration

**Environment variables** are set before the external program starts. They are a different way of passing values than command-line arguments and should be filled in as the external program requires.

**Special characters** replace particular characters in argument values. For example, in a WinSCP session URL a username containing `@` usually needs to become `%40`. The built-in WinSCP configuration already has common replacement rules; keep valid rules and avoid double-encoding.

**Integration** attempts to embed the external program inside xRemote. Compatibility depends on the program; if the window misbehaves or cannot be operated, turn integration off and use a separate window.

## Still cannot connect after configuration

First confirm the program path is valid, then check the protocol, port, authentication method and macro names. If the external program cannot connect on its own either, resolve that program's network or authentication problem first. Setting a default program does not install software, configure a server or grant login permissions.
