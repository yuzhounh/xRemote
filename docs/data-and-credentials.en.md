# Data & Credentials

[Back to handbook](README.md) · Previous: [External Runners](external-runners.md)

“Settings → Data & Credentials” centrally manages the connection database and reusable account information. Connection data, local UI state and locally remembered RDP passwords are stored separately, so consider all of them together when backing up or migrating.

[![Data & Credentials page showing local SQLite and an empty credential vault](images/data-and-credentials.png)](images/data-and-credentials.png)

<a id="storage"></a>
## Data locations

In a fresh installed build the main configuration is in `%APPDATA%\1Remote` and local state in `%LOCALAPPDATA%\1Remote`. In portable mode both kinds of files are in the program folder. The retained `1Remote` file names are a compatibility design; there is no need to rename them by hand.

The main configuration includes:

- `1Remote.json`: settings for General, Appearance, the launcher and the local database location.
- `1Remote.db`: the default SQLite database, storing connections and credential-vault records. If you changed the path, the actual file shown on the data-source page applies.
- `1Remote.dataSources.json`: additional database configuration.
- `Protocols/`: paths, arguments and configuration for external connection programs.

Local state includes the UI and connection-usage records in `.locality/`, custom icons in `.icons/`, and directories such as `KiTTY/` and `PuTTY/` used by the local terminal programs. Remembered RDP passwords are in `.locality/.rdp-passwords.json`.

An installed build's data may be spread across two AppData directories, so copying only the install directory is not a complete backup. Custom private keys, external programs and other file references must be kept separately too.

## Credential vault and connection credentials

Click “Add” next to the credential-vault title to name a set of account information. When editing a connection that supports a credential-source choice, you can choose between “This connection” and “Credential vault”.

“This connection” stores that connection's own information; referencing the credential vault lets several connections reuse the same account. Before changing a shared credential, confirm which connections reference it, so a change intended for one device does not apply to others.

<a id="rdp-passwords"></a>
## Locally remembered RDP passwords

xRemote's local RDP password cache uses the current Windows user's data-protection mechanism (DPAPI) and is matched to the connection identifier, address, port and username. When the matching information changes, the cache is missing, or decryption fails, you must re-enter the password.

This cache is a different storage layer from the connection records and credential vault in the database. Copying the database can restore the connection list but does not guarantee restoring locally cached passwords; copying the cache file to another computer or another Windows account does not guarantee decryption either.

“Verify Windows identity before viewing passwords” controls identity verification before sensitive actions. It should not be understood as the entire database or all exported files having the same Windows-user binding protection.

<a id="online-database"></a>
## Online database

Click “Add” next to the data-source title to configure MySQL or PostgreSQL. They require an accessible database, account and permissions that you prepare yourself; the add menu does not create the remote database service for you.

[![MySQL and PostgreSQL in the add data-source menu](images/data-source-types.png)](images/data-source-types.png)

Fill in the database address, port, database name and authentication information, use the configuration window's connection check to confirm availability, then save. Do not treat a remote database password as the login password of the target RDP or SSH; the two serve different purposes.

For detailed server-side configuration examples you can still refer to the [1Remote online database documentation](https://1remote.github.io/usage/database/use-online-database/); this guide is authoritative for xRemote's menu locations.

<a id="team-sharing"></a>
## Team sharing

A shared database lets several clients read the same set of connections, but editing depends on the actual database account permissions and the data source's writable state. Connections in a read-only data source cannot be modified like locally writable connections.

A team deployment should assign database-maintainer and user permissions separately; do not equate “the UI does not show the password” with the recipient being unable to obtain credentials. For further configuration refer to the [upstream team-sharing guide](https://1remote.github.io/usage/team/team-sharing/).

Do not place a SQLite file that is being written into several clients for simultaneous editing and then rely on cloud-drive conflict merging. When several people need to maintain connections in parallel, plan an online database and explicit write permissions.

<a id="backup"></a>
## Backup steps

1. Finish editing and confirm saving, then exit the program from the tray menu.
2. Copy the main configuration directory and the local state directory; the portable build can copy the whole portable folder. If the database is in a custom location, copy the actual database file too.
3. Save referenced files such as custom private keys and note their original paths. Remote MySQL/PostgreSQL content must be backed up separately through the database's own backup method.
4. Keep the backup in a controlled location. Both connection exports and configuration backups may contain addresses, accounts or credential information and should not be committed to a public source repository.

## Export connections

Exporting suits transferring selected connections; a complete backup also includes settings, runners, custom icons and local state. Do not treat an exported connection set as a full backup of all files, every password and the remote database content.

<a id="migration"></a>
## Moving between computers

First install the program on the target computer and exit it, then restore configuration or import connections as needed. Check the local database path, external connection-program paths and private-key paths; after changing a directory or drive letter, old absolute paths may need updating.

Locally cached RDP passwords and other information protected by the Windows user must be re-entered on the target computer as needed. After restoring, first confirm the connection list, accounts and targets, then verify common protocols one by one; keep the old computer's backup until the migration is confirmed complete.
