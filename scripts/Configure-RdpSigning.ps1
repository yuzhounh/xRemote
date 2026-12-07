param(
    [Parameter(Mandatory=$true)][string]$LocalityDirectory,
    [Parameter(Mandatory=$true)][string]$ProfileId,
    [switch]$SkipTrust,
    [string]$ResultPath
)
$ErrorActionPreference = 'Stop'
$taskConfigPath = Join-Path $LocalityDirectory 'rdp-signing.json'
if (-not (Test-Path -LiteralPath $LocalityDirectory -PathType Container)) { throw 'Existing locality directory required' }
$taskSha = [Security.Cryptography.SHA256]::Create()
function Get-CertificateSha256($Certificate) {
    [BitConverter]::ToString($taskSha.ComputeHash($Certificate.RawData)).Replace('-','')
}
try {
    if (Test-Path -LiteralPath $taskConfigPath) {
        $taskConfig = Get-Content -LiteralPath $taskConfigPath -Raw | ConvertFrom-Json
        $taskCertificate = @(Get-ChildItem Cert:\CurrentUser\My | Where-Object { (Get-CertificateSha256 $_) -eq $taskConfig.CertificateSha256 })
        if ($taskCertificate.Count -ne 1 -or -not $taskCertificate[0].HasPrivateKey) { throw 'Configured signing certificate unavailable; refusing to replace its identity' }
        $taskCertificate = $taskCertificate[0]
    } else {
        $taskExisting = @(Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq 'CN=xRemote RDP Publisher' })
        if ($taskExisting.Count -gt 1) { throw 'Multiple xRemote publisher certificates require explicit selection' }
        $taskCertificate = if ($taskExisting.Count -eq 1) { $taskExisting[0] } else { New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=xRemote RDP Publisher' -FriendlyName 'xRemote RDP Publisher (local user)' -CertStoreLocation Cert:\CurrentUser\My -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 -KeyUsage DigitalSignature -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(3) }
        $taskConfig = [pscustomobject]@{ CertificateSha256=(Get-CertificateSha256 $taskCertificate); ProfileIds=@() }
    }
    $taskConfig.ProfileIds = @(@($taskConfig.ProfileIds) + $ProfileId | Select-Object -Unique)
    [IO.File]::WriteAllText($taskConfigPath, ($taskConfig | ConvertTo-Json -Depth 3), [Text.UTF8Encoding]::new($false))
    if ($SkipTrust) { Write-Output 'Signing configuration prepared; publisher trust not changed'; return }
    # Trust only this publisher for this Windows user; preserve other existing pins.
    $taskPolicy = 'HKCU:\Software\Policies\Microsoft\Windows NT\Terminal Services'
    $taskPin = 'sha256:' + (Get-CertificateSha256 $taskCertificate)
    $taskPins = @(((Get-ItemProperty -LiteralPath $taskPolicy -Name TrustedCertThumbprints -ErrorAction SilentlyContinue).TrustedCertThumbprints -split ',') | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    if ($taskPin -notin $taskPins) { $taskPins += $taskPin }
    New-Item -Path $taskPolicy -Force | Out-Null
    New-ItemProperty -LiteralPath $taskPolicy -Name TrustedCertThumbprints -PropertyType String -Value ($taskPins -join ',') -Force | Out-Null
    Write-Output ('RDP publisher configured for current user: ' + $taskPin)
    Write-Output ('Enabled profile: ' + $ProfileId)
    if ($ResultPath) { [IO.File]::WriteAllText($ResultPath, '{"state":"applied","scope":"current-user","policy":"TrustedCertThumbprints"}') }
} catch {
    if ($ResultPath) { [IO.File]::WriteAllText($ResultPath, (@{state='failed';error=$_.Exception.Message} | ConvertTo-Json)) }
    throw
} finally { $taskSha.Dispose() }
