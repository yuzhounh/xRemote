# xRemote Original Workspace

- Follow the [shared maintenance rules](<D:/Archives/20260924 Multi-Repo Maintenance/AGENTS.md>) for the active workspace, builds, releases and snapshots.
- Public manuals and release notes belong in `docs/` (the MkDocs source). Local development records and deployment-specific instructions belong in Git-ignored `docs-internal/`, outside the public site source; do not publish them or move them into `docs/`. Existing actual review records remain in `review/`.
- Follow the [shared Windows update rules and implementation status](<D:/Archives/20260924 Multi-Repo Maintenance/AGENTS.md#default-windows-exe-update-behavior>) and the project’s mechanism in `docs-internal/windows-update-design.md`. Preserve portable data, profiles, storage mode, credentials and settings.
- See `review/auto_update_feasibility.md` for xRemote’s historical validation and delivery.
- Release signing private keys are ignored under `update-signing-private/`; never print, commit, upload, regenerate or replace an existing signing key during ordinary builds. Only the public verification key belongs in source control.
- The daily Windows GUI installation is `C:\ProgramData\xRemote\app\` (user-confirmed five-PC layout, 2026-10-30, covering ASUS, Lenovo, Erying, X1 and T530 Windows). Desktop and existing enabled startup entries must use its `xRemote.exe`. The xRemoteControl service uses the sibling `code\control-host\` and `data\control\` directories; GUI updates must stay inside `app` and preserve that computer's profiles and databases. Current device status belongs in the Disks project's generated `docs/server_project_map.md`. Source development stays in this original workspace; `artifacts/xRemote-daily/` is now a retained former runtime, and versioned artifacts remain historical builds.
- Determine the installed version from program metadata and `AppVersion`. Keep launcher, app host and application versions matched in a release package.

## xRemote release versioning

- From 2.0.0, use xRemote's own `major.minor.patch` version across Windows desktop, Windows ControlHost and Android. The three components come from `Ui/AppVersion.cs`. Build Windows file versions as `major.minor.patch.0` and derive Android `versionCode` as `major × 100000000 + minor × 1000000 + patch × 10000`.
- For significant release or daily-update batches, choose the next version proactively under the [shared versioning rules](<D:/Archives/20260924 Multi-Repo Maintenance/docs/Release and Packaging.md#versioning>). Keep upstream provenance in the changelog.
- Use tags such as `v2.0.0` and Windows packages such as `xRemote-v2.0.0-x64.zip`. The new updater accepts signed historical revision tags. Install 2.0.0 over Rev.24 with the signed local installer for the first transition.
