$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../Ui/AppVersion.cs') -Raw
$parts = foreach ($name in 'Major', 'Minor', 'Patch') {
    $match = [regex]::Match($source, "public const uint ${name} = ([0-9]+);")
    if (!$match.Success) { throw "Missing version field: $name" }
    $match.Groups[1].Value
}
"BuildVersion=$($parts -join '.')" >> $env:GITHUB_ENV
"ProductName=xRemote" >> $env:GITHUB_ENV
"PreRelease=" >> $env:GITHUB_ENV
