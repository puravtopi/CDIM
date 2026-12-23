<#
 Installs / removes the "CDIM Pickup Service" Windows service. Run PowerShell as Administrator.

 Install :  .\Install-CdimService.ps1 -Action Install
 Remove  :  .\Install-CdimService.ps1 -Action Uninstall
 Restart :  .\Install-CdimService.ps1 -Action Restart

 First publish the worker (from the solution folder):
   dotnet publish src\CDIM.Worker\CDIM.Worker.csproj -c Release -o C:\CDIM\PickupService
 Then edit C:\CDIM\PickupService\appsettings.json (connection string, Email).
#>
param(
  [ValidateSet('Install','Uninstall','Restart')][string]$Action = 'Install',
  [string]$Path = 'C:\CDIM\PickupService\CDIM.Worker.exe',
  [string]$Name = 'CDIM Pickup Service'
)
$ErrorActionPreference = 'Stop'
switch ($Action) {
  'Install' {
    if (-not (Test-Path $Path)) { throw "Not found: $Path. Publish the worker first." }
    if (Get-Service -Name $Name -ErrorAction SilentlyContinue) { throw "Service '$Name' already exists." }
    New-Service -Name $Name -BinaryPathName "`"$Path`"" -DisplayName $Name `
      -Description 'Runs the CDIM SFTP pickup and file processing jobs on their schedule, without the website.' `
      -StartupType Automatic | Out-Null
    # restart automatically after a failure
    sc.exe failure $Name reset= 86400 actions= restart/60000/restart/60000/restart/60000 | Out-Null
    Start-Service $Name
    Write-Host "Installed and started '$Name'."
  }
  'Uninstall' {
    if (Get-Service -Name $Name -ErrorAction SilentlyContinue) {
      Stop-Service $Name -Force -ErrorAction SilentlyContinue
      sc.exe delete $Name | Out-Null
      Write-Host "Removed '$Name'."
    } else { Write-Host "Service '$Name' not found." }
  }
  'Restart' { Restart-Service $Name; Write-Host "Restarted '$Name'." }
}
