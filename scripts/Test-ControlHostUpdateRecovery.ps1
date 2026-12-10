param([string]$Fixture, [switch]$InterruptedChild)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Update-ControlHost.ps1')
if (!$Fixture) {
    $root = Split-Path $PSScriptRoot -Parent
    $Fixture = Join-Path $root ('tmp\auto-update\control-recovery-test-' + [guid]::NewGuid().ToString('N'))
}
$target = Join-Path $Fixture 'installed\code\control-host'
$configuration = Join-Path $Fixture 'installed\data\control'
$package = Join-Path $Fixture 'package'
$backup = Join-Path $Fixture 'backup'
$configPath = Join-Path $configuration 'server.json'
$journal = Join-Path $configuration 'update-transaction.json'
$marker = Join-Path $Fixture 'switched.txt'
$statusFile = Join-Path $Fixture 'service-state.txt'

# Simulate SCM only. The production updater still moves and restores the actual fixture directories.
function Get-Service([string]$Name) {
    if ($Name -ne 'xRemoteControl') { throw 'Unexpected fixture service access' }
    return [pscustomobject]@{ Status = [IO.File]::ReadAllText($statusFile) }
}
function Stop-ControlUpdateService { [IO.File]::WriteAllText($statusFile, 'Stopped') }
function Start-ControlUpdateService {
    if ($InterruptedChild) {
        [IO.File]::WriteAllText($marker, 'new program directory is in place; service has not started')
        Start-Sleep -Seconds 120
        throw 'The child should have been terminated'
    }
    [IO.File]::WriteAllText($statusFile, 'Running')
}

if ($InterruptedChild) {
    Invoke-ControlHostUpdate $target $configPath $package $backup
    throw 'The updater unexpectedly ran past the interruption checkpoint'
}

function Confirm-Test([bool]$Condition, [string]$Message) {
    if (!$Condition) { throw $Message }
    Write-Output ('PASS: ' + $Message)
}

New-Item -ItemType Directory -Path $target,$configuration,$package,$backup -Force | Out-Null
[IO.File]::WriteAllText($configPath, '{"certificatePath":"server.pfx"}')
[IO.File]::WriteAllText((Join-Path $configuration 'server.pfx'), 'fixture certificate')
$pairing = Join-Path $configuration 'pairing.json'
[IO.File]::WriteAllText($pairing, 'fixture pairing')
[IO.File]::WriteAllText($statusFile, 'Running')
[IO.File]::WriteAllText((Join-Path $target 'xRemote.ControlHost.exe'), 'old host')
[IO.File]::WriteAllText((Join-Path $target 'dependency.dll'), 'old dependency')
[IO.File]::WriteAllText((Join-Path $package 'xRemote.ControlHost.exe'), 'new host')
[IO.File]::WriteAllText((Join-Path $package 'dependency.dll'), 'new dependency')
[IO.File]::WriteAllText((Join-Path $package 'added.dll'), 'new component')

$engine = (Get-Process -Id $PID).Path
$arguments = @('-NoProfile','-NonInteractive','-File',('"{0}"' -f $PSCommandPath),'-Fixture',('"{0}"' -f $Fixture),'-InterruptedChild')
$child = Start-Process -FilePath $engine -ArgumentList $arguments -WindowStyle Hidden -PassThru
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while (!(Test-Path -LiteralPath $marker) -and !$child.HasExited -and [DateTime]::UtcNow -lt $deadline) {
        Start-Sleep -Milliseconds 50
    }
    Confirm-Test ((Test-Path -LiteralPath $marker) -and !$child.HasExited) 'Child reached the service-start checkpoint after the directory switch'
    Confirm-Test (([IO.File]::ReadAllText((Join-Path $target 'xRemote.ControlHost.exe')) -eq 'new host') -and
        ([IO.File]::ReadAllText($statusFile) -eq 'Stopped')) 'The new program directory is in place before the service starts'
} finally {
    if (!$child.HasExited) { $child.Kill() }
    if (!$child.WaitForExit(5000)) { throw 'Could not terminate the fixture updater process' }
    $child.Dispose()
}

Confirm-Test (Test-Path -LiteralPath $journal) 'Hard stop leaves a recoverable journal'
Invoke-ControlHostUpdate $target $configPath '' $backup -RecoverOnly
Confirm-Test (([IO.File]::ReadAllText((Join-Path $target 'xRemote.ControlHost.exe')) -eq 'old host') -and
    ([IO.File]::ReadAllText((Join-Path $target 'dependency.dll')) -eq 'old dependency') -and
    !(Test-Path -LiteralPath (Join-Path $target 'added.dll'))) 'Recovery restores a complete old program set'
Confirm-Test (([IO.File]::ReadAllText($statusFile) -eq 'Running') -and
    ([IO.File]::ReadAllText($pairing) -eq 'fixture pairing') -and !(Test-Path -LiteralPath $journal)) 'Recovery restarts the fixture service and preserves pairing'

# Exercise the smaller interruption window immediately after moving the old directory aside.
$id = [guid]::NewGuid().ToString('N')
$work = Get-ControlUpdateWorkPath $configuration $id
New-Item -ItemType Directory -Path $work | Out-Null
Write-ControlUpdateRecord $journal @{Schema=1;Target=$target;Id=$id;WasRunning=$true;Committed=$false}
Stop-ControlUpdateService
[IO.Directory]::Move($target, (Join-Path $work 'previous'))
Invoke-ControlHostUpdate $target $configPath '' $backup -RecoverOnly
Confirm-Test (([IO.File]::ReadAllText((Join-Path $target 'xRemote.ControlHost.exe')) -eq 'old host') -and
    ([IO.File]::ReadAllText($statusFile) -eq 'Running')) 'Recovery also works when the program directory name was temporarily absent'

Invoke-ControlHostUpdate $target $configPath $package $backup
Confirm-Test (([IO.File]::ReadAllText((Join-Path $target 'xRemote.ControlHost.exe')) -eq 'new host') -and
    ([IO.File]::ReadAllText((Join-Path $target 'dependency.dll')) -eq 'new dependency') -and
    !(Test-Path -LiteralPath $journal)) 'A retry completes the new program set and commits'
