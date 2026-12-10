param(
    [Parameter(Mandatory=$true)][string]$PackagePath,
    [string]$SigningKeyPath = (Join-Path (Split-Path $PSScriptRoot -Parent) 'update-signing-private\release-key.xml'),
    [switch]$LocalRecovery
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path $PSScriptRoot -Parent
$taskPackage = (Resolve-Path -LiteralPath $PackagePath).Path
if ((Split-Path $taskPackage -Leaf) -cnotmatch '\AxRemote-(v([0-9]+\.[0-9]+\.[0-9]+)(?:-r([0-9]+))?)-x64\.zip\z') { throw 'Not a versioned Windows x64 release package' }
$taskTag = $Matches[1]
$taskRevision = if ($Matches[3]) { $Matches[3] } else { '0' }
$taskVersion = ([version]($Matches[2] + '.' + $taskRevision)).ToString()
if (-not (Test-Path -LiteralPath $SigningKeyPath)) { throw 'Release signing key is required; preserve the existing private key outside version control' }
$taskRsa = [System.Security.Cryptography.RSA]::Create()
try {
    $taskRsa.FromXmlString([IO.File]::ReadAllText((Resolve-Path -LiteralPath $SigningKeyPath).Path))
    if ($taskRsa.ToXmlString($false) -ne [IO.File]::ReadAllText((Join-Path $taskRoot 'Updater\update-public-key.xml')).Trim()) { throw 'Signing key does not match the application trust key' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $taskArchive = [IO.Compression.ZipFile]::OpenRead($taskPackage)
    try {
        if ($LocalRecovery) {
            $launcher = $taskArchive.GetEntry('xRemote.exe')
            if (!$launcher -or $launcher.Length -gt 4MB) { throw 'Expected a native recovery-aware launcher.' }
            $stream = $launcher.Open()
            $memory = New-Object IO.MemoryStream
            try {
                $stream.CopyTo($memory)
                # A native launcher built before local recovery cannot guard an interrupted local update.
                $marker = [Text.Encoding]::ASCII.GetString([Text.Encoding]::Unicode.GetBytes('--resume-local'))
                if (![Text.Encoding]::ASCII.GetString($memory.ToArray()).Contains($marker)) {
                    throw 'Build the recovery-aware launcher before signing a local update.'
                }
            } finally { $stream.Dispose(); $memory.Dispose() }
        }
        $taskFiles = @($taskArchive.Entries | Where-Object { $_.Name -and $_.FullName -ne 'FORCE_INTO_PORTABLE_MODE' } | Sort-Object FullName | ForEach-Object {
            $taskEntry = $_
            if ($taskEntry.FullName -match '(^|/)(\.\.?|\.[^/]*|data|Protocols|KiTTY|PuTTY|unins[^/]*)(/|$)|[\\:]|^1Remote\.(json|db|dataSources\.json)|\.(db|sqlite|sqlite3)(-wal|-shm)?$') { throw 'Package contains protected data or an unsafe path' }
            $taskStream = $taskEntry.Open()
            $taskSha = [Security.Cryptography.SHA256]::Create()
            try { $taskHash = [BitConverter]::ToString($taskSha.ComputeHash($taskStream)).Replace('-','').ToLowerInvariant() }
            finally { $taskStream.Dispose(); $taskSha.Dispose() }
            [ordered]@{ Path=$taskEntry.FullName; Sha256=$taskHash; Size=$taskEntry.Length }
        })
    } finally { $taskArchive.Dispose() }
    foreach($taskRequired in @('xRemote.exe','xRemote.App.exe','1Remote.dll','updater/xRemote.Updater.exe')) {
        if ($taskRequired -notin @($taskFiles | ForEach-Object { $_.Path })) { throw ('Missing required program component: '+$taskRequired) }
    }
    $taskManifest = [ordered]@{ Schema=1; Version=$taskVersion; Tag=$taskTag; Package=(Split-Path $taskPackage -Leaf); Sha256=(Get-FileHash -LiteralPath $taskPackage -Algorithm SHA256).Hash.ToLowerInvariant(); Size=(Get-Item -LiteralPath $taskPackage).Length; Files=$taskFiles }
    if ($LocalRecovery) { $taskManifest.LocalRecovery = $true }
    $taskBytes = [Text.Encoding]::UTF8.GetBytes(($taskManifest | ConvertTo-Json -Depth 5 -Compress))
    $taskSignature = $taskRsa.SignData($taskBytes,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $taskEnvelope = [ordered]@{ Payload=[Convert]::ToBase64String($taskBytes); Signature=[Convert]::ToBase64String($taskSignature) }
    $taskOutput = Join-Path (Split-Path $taskPackage -Parent) 'xRemote-update-win-x64.json'
    [IO.File]::WriteAllText($taskOutput,($taskEnvelope | ConvertTo-Json -Compress),[Text.UTF8Encoding]::new($false))
    Write-Output $taskOutput
} finally { $taskRsa.Dispose() }
