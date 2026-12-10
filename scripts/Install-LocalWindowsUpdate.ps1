param(
    [Parameter(Mandatory=$true)][string]$ManifestPath,
    [Parameter(Mandatory=$true)][string]$UpdaterPath,
    [string]$TargetDirectory = 'C:\ProgramData\xRemote\app'
)

$ErrorActionPreference = 'Stop'
$target = (Resolve-Path -LiteralPath $TargetDirectory).Path
$manifest = (Resolve-Path -LiteralPath $ManifestPath).Path
$updater = (Resolve-Path -LiteralPath $UpdaterPath).Path
if ($updater.StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Run the updater from the prepared package, outside the installed program directory.'
}

$arguments = @('--install-local', ('"{0}"' -f $target.TrimEnd('\')), ('"{0}"' -f $manifest))
$process = Start-Process -FilePath $updater -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
$state = Join-Path $target '.xremote-local-update'
$resultPath = Join-Path $state 'result.json'
if ($process.ExitCode -eq 3) { throw 'Exit xRemote completely before updating.' }
if ($process.ExitCode -ne 0) {
    if (Test-Path -LiteralPath (Join-Path $state 'transaction.json')) {
        throw 'Update recovery is pending. Run the local installer again with write access to the installed program directory.'
    }
    if (Test-Path -LiteralPath $resultPath) {
        $message = (Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json).message
        if ($message) { throw $message }
    }
    throw ('Updater exited with code ' + $process.ExitCode)
}
Get-Content -LiteralPath $resultPath -Raw
