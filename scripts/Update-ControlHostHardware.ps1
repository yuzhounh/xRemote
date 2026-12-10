param([Parameter(Mandatory=$true)][string]$PackageDirectory)
throw "This one-shot hardware update is retired. Use scripts/Update-ControlHost.ps1 -PackageDirectory '$PackageDirectory' with a full ControlHost folder. It keeps the current service path and rolls back if startup fails."
