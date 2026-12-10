param(
    [string]$PackageDirectory,
    [string]$BackupRoot,
    [switch]$RecoverOnly
)

function Write-ControlUpdateRecord($Path, $Record) {
    $temporary = $Path + '.new'
    $bytes = [Text.Encoding]::UTF8.GetBytes(($Record | ConvertTo-Json -Compress))
    $stream = [IO.File]::Open($temporary, [IO.FileMode]::Create, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
    if ([IO.File]::Exists($Path)) { [IO.File]::Replace($temporary, $Path, [NullString]::Value) }
    else { [IO.File]::Move($temporary, $Path) }
}

function Stop-ControlUpdateService {
    Stop-Service xRemoteControl -ErrorAction Stop
    (Get-Service xRemoteControl).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
}

function Start-ControlUpdateService {
    Start-Service xRemoteControl -ErrorAction Stop
    (Get-Service xRemoteControl).WaitForStatus('Running', [TimeSpan]::FromSeconds(150))
}

function Get-ControlUpdateWorkPath([string]$Configuration, [string]$Id) {
    if ($Id -cnotmatch '^[a-f0-9]{32}$') { throw 'Invalid ControlHost transaction ID' }
    $work = Join-Path $Configuration ('.update-' + $Id)
    if (Test-Path -LiteralPath $work) {
        $item = Get-Item -LiteralPath $work -Force
        if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.FullName -ine [IO.Path]::GetFullPath($work)) { throw 'Unexpected ControlHost transaction directory' }
    }
    return $work
}

function Resume-ControlHostUpdate([string]$Target, [string]$Configuration, [string]$Journal) {
    if (!(Test-Path -LiteralPath $Journal -PathType Leaf)) { return }
    $record = Get-Content -LiteralPath $Journal -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($record.Schema -ne 1 -or $record.Target -ine $Target -or $record.Committed -isnot [bool] -or
        $record.WasRunning -isnot [bool]) { throw 'Invalid ControlHost update journal' }

    $work = Get-ControlUpdateWorkPath $Configuration $record.Id
    $previous = Join-Path $work 'previous'
    $discarded = Join-Path $work 'discarded'
    if (!$record.Committed) {
        if ([IO.Directory]::Exists($previous)) {
            Stop-ControlUpdateService
            if ([IO.Directory]::Exists($Target)) { [IO.Directory]::Move($Target, $discarded) }
            [IO.Directory]::Move($previous, $Target)
        }
        if (!(Test-Path -LiteralPath (Join-Path $Target 'xRemote.ControlHost.exe') -PathType Leaf)) {
            throw 'ControlHost rollback payload unavailable. The update journal has been retained.'
        }
        if ($record.WasRunning) { Start-ControlUpdateService }
        Write-Output 'Recovered the previous ControlHost installation.'
    }
    elseif (!(Test-Path -LiteralPath (Join-Path $Target 'xRemote.ControlHost.exe') -PathType Leaf)) {
        throw 'Committed ControlHost payload unavailable. The update journal has been retained.'
    }
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
    Remove-Item -LiteralPath $Journal -Force
}

function Invoke-ControlHostUpdate([string]$Target, [string]$ConfigPath, [string]$PackageDirectory, [string]$BackupRoot, [switch]$RecoverOnly) {
    $ErrorActionPreference = 'Stop'
    $configuration = Split-Path $ConfigPath -Parent
    if ($configuration -ieq $Target -or $configuration.StartsWith($Target + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'ControlHost configuration must be outside its replaceable program directory.'
    }
    $journal = Join-Path $configuration 'update-transaction.json'
    $gate = [IO.File]::Open((Join-Path $configuration 'update.lock'), [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        Resume-ControlHostUpdate $Target $configuration $journal
        if ($RecoverOnly) { return }
        if (!$PackageDirectory) { throw 'Supply the full ControlHost package directory.' }
        if ([IO.Path]::GetPathRoot($Target) -ine [IO.Path]::GetPathRoot($configuration)) {
            throw 'ControlHost program and configuration directories must be on the same volume for a recoverable switch.'
        }
        $package = (Resolve-Path -LiteralPath $PackageDirectory).Path
        if (!(Test-Path -LiteralPath (Join-Path $package 'xRemote.ControlHost.exe') -PathType Leaf)) { throw 'ControlHost package missing' }
        if (Get-ChildItem -LiteralPath $package -Recurse -File | Where-Object { $_.Name -in @('server.json','pairing.json') -or $_.Extension -eq '.pfx' }) {
            throw 'The package must not contain service configuration or a certificate'
        }
        if (!(Test-Path -LiteralPath (Join-Path $Target 'xRemote.ControlHost.exe') -PathType Leaf)) { throw 'ControlHost program files missing' }

        $hostConfig = Get-Content -LiteralPath $ConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $certificatePath = [IO.Path]::Combine($configuration, [string]$hostConfig.CertificatePath)
        $pairingPath = Join-Path $configuration 'pairing.json'
        $protectedFiles = @($ConfigPath, $certificatePath)
        if (Test-Path -LiteralPath $pairingPath -PathType Leaf) { $protectedFiles += $pairingPath }
        $before = @{}
        foreach ($file in $protectedFiles) { $before[$file] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash }

        $record = [pscustomobject]@{
            Schema = 1
            Target = $Target
            Id = [guid]::NewGuid().ToString('N')
            WasRunning = (Get-Service xRemoteControl).Status -ne 'Stopped'
            Committed = $false
        }
        $work = Get-ControlUpdateWorkPath $configuration $record.Id
        $staged = Join-Path $work 'staged'
        $previous = Join-Path $work 'previous'
        $rollback = Join-Path $BackupRoot ('control-host-update-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + $record.Id.Substring(0, 8))
        Write-ControlUpdateRecord $journal $record
        try {
            New-Item -ItemType Directory -Path $rollback,$work | Out-Null
            $snapshot = Join-Path $rollback 'code'
            Copy-Item -LiteralPath $Target -Destination $snapshot -Recurse
            Copy-Item -LiteralPath $snapshot -Destination $staged -Recurse
            foreach ($item in Get-ChildItem -LiteralPath $package -Force) {
                Copy-Item -LiteralPath $item.FullName -Destination $staged -Recurse -Force
            }
            Set-Acl -LiteralPath $staged -AclObject (Get-Acl -LiteralPath $Target)
            if ((Get-FileHash -LiteralPath (Join-Path $staged 'xRemote.ControlHost.exe')).Hash -ne
                (Get-FileHash -LiteralPath (Join-Path $package 'xRemote.ControlHost.exe')).Hash) { throw 'Staged payload mismatch' }

            Stop-ControlUpdateService
            [IO.Directory]::Move($Target, $previous)
            [IO.Directory]::Move($staged, $Target)
            Start-ControlUpdateService
            foreach ($file in $before.Keys) {
                if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $before[$file]) { throw 'Protected configuration changed' }
            }
            $record.Committed = $true
            Write-ControlUpdateRecord $journal $record
        } catch {
            $failure = $_
            Resume-ControlHostUpdate $Target $configuration $journal
            if (Test-Path -LiteralPath $rollback -PathType Container) {
                [ordered]@{machine=$env:COMPUTERNAME;state='Failed';error=$failure.Exception.Message;rollback=$rollback} |
                    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $rollback 'receipt.json') -Encoding UTF8
            }
            throw $failure
        }
        Resume-ControlHostUpdate $Target $configuration $journal
        [ordered]@{machine=$env:COMPUTERNAME;state='Running';updatedAt=[DateTime]::UtcNow.ToString('o');target=$Target;configurationUnchanged=$true;rollback=$rollback} |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $rollback 'receipt.json') -Encoding UTF8
        # Keep only the 3 most recent ControlHost rollback snapshots in BackupRoot to prevent unbounded growth.
        try {
            $oldRollbacks = Get-ChildItem -LiteralPath $BackupRoot -Directory -Filter 'control-host-update-*' -ErrorAction SilentlyContinue |
                Sort-Object LastWriteTimeUtc -Descending | Select-Object -Skip 3
            foreach ($old in $oldRollbacks) {
                if ($old.FullName -ine $rollback) { Remove-Item -LiteralPath $old.FullName -Recurse -Force -ErrorAction SilentlyContinue }
            }
        } catch { }
        Write-Output ('Updated ' + $env:COMPUTERNAME + '; configuration unchanged; rollback ' + $rollback)
    } finally { $gate.Dispose() }
}

if ($MyInvocation.InvocationName -eq '.') { return }
$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if (!(New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Administrator rights are required to update xRemoteControl'
}
$service = Get-CimInstance Win32_Service -Filter "Name='xRemoteControl'"
if (!$service -or $service.PathName -notmatch '^\s*(?:"([^"]+)"|(.+?\.exe))\s+--config\s+(?:"([^"]+)"|(.+?))\s*$') {
    throw 'Unexpected service registration'
}
$exe = [IO.Path]::GetFullPath($(if ($Matches[1]) { $Matches[1] } else { $Matches[2] }))
$configPath = [IO.Path]::GetFullPath($(if ($Matches[3]) { $Matches[3] } else { $Matches[4] }))
if ([IO.Path]::GetFileName($exe) -ne 'xRemote.ControlHost.exe' -or [IO.Path]::GetFileName($configPath) -ne 'server.json') {
    throw 'Unexpected service files'
}
$target = Split-Path $exe -Parent
if (!$BackupRoot) {
    $serviceRoot = Split-Path (Split-Path $target -Parent) -Parent
    $BackupRoot = Join-Path $serviceRoot 'tmp'
}
Invoke-ControlHostUpdate $target $configPath $PackageDirectory $BackupRoot -RecoverOnly:$RecoverOnly
