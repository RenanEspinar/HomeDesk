# Windows PowerShell 5.1. Run as administrator only on the PC you manage.
#Requires -RunAsAdministrator
param([switch]$Remove)
$ErrorActionPreference = 'Stop'
$service = 'HomeDeskMetrics'
$location = Join-Path $env:ProgramFiles $service
$store = Join-Path $env:ProgramData $service
$exe = Join-Path $location 'HomeDesk.exe'
$file = Join-Path $store 'link.bin'
if ($Remove) {
    if (Get-Service $service -ErrorAction SilentlyContinue) {
        Stop-Service $service
        sc.exe delete $service
        if ($LASTEXITCODE) { throw 'Service removal failed' }
    }
    foreach ($p in @($file,$exe)) { if(Test-Path -LiteralPath $p){Remove-Item -LiteralPath $p} }
    Write-Host 'Remove the HomeDesk Metrics device in Home Assistant too.'
    exit
}
if ((Get-Service $service -ErrorAction SilentlyContinue) -or (Test-Path $file)) {throw 'Remove the old registration first.'}
$source = Join-Path $PSScriptRoot 'HomeDesk.exe'
if (!(Test-Path $source)) {throw 'HomeDesk.exe is missing.'}
$uri = [uri](Read-Host 'Home Assistant HTTPS origin, e.g. https://ha.example.org')
if (!$uri.IsAbsoluteUri -or $uri.Scheme -ne 'https' -or $uri.UserInfo -or $uri.PathAndQuery -ne '/' -or $uri.Fragment) {throw 'HTTPS origin required'}
foreach ($p in @($location,$store)) {
    if (!(Test-Path $p)) {New-Item -ItemType Directory -Path $p | Out-Null}
    $item = Get-Item -LiteralPath $p -Force
    if (!$item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw 'Invalid installation directory'}
    $acl = Get-Acl $p
    if ($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -notin @('S-1-5-32-544','S-1-5-18')) {throw 'Expected an Administrators-owned directory'}
    icacls.exe $p /reset | Out-Null
    if ($LASTEXITCODE) {throw 'ACL reset failed'}
    icacls.exe $p /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-19:(OI)(CI)RX' | Out-Null
    if ($LASTEXITCODE) {throw 'ACL setup failed'}
}
if (Test-Path $exe) {throw 'Unexpected executable in destination'}
Copy-Item -LiteralPath $source -Destination $exe
Add-Type -AssemblyName System.Security
$secret=Read-Host 'Temporary Home Assistant long-lived access token' -AsSecureString
$id=[guid]::NewGuid().ToString('N')
$body=@{device_id=$id;device_name="$env:COMPUTERNAME Metrics";app_name='HomeDesk Metrics';app_id='io.renanespinar.homedesk.metrics';app_version='0.5.0';os_name='Windows';manufacturer='HomeDesk';model='PC x64';supports_encryption=$false}|ConvertTo-Json
$headers=@{Authorization='Bearer '+[Net.NetworkCredential]::new('',$secret).Password}
try {
    $link=Invoke-RestMethod -Method Post -Uri ($uri.AbsoluteUri+'api/mobile_app/registrations') -MaximumRedirection 0 -Body $body -ContentType 'application/json' -Headers $headers
} finally {$headers.Clear();$secret.Dispose()}
if (!$link.webhook_id) {throw 'Registration failed'}
$bytes=[Text.Encoding]::UTF8.GetBytes((@{Address=$uri.AbsoluteUri;Hook=$link.webhook_id;Id=$id}|ConvertTo-Json))
[IO.File]::WriteAllBytes($file,[Security.Cryptography.ProtectedData]::Protect($bytes,$null,'LocalMachine'))
sc.exe create $service binPath= ('\"'+$exe+'\" --machine-service') start= auto obj= 'NT AUTHORITY\LocalService'
if ($LASTEXITCODE) {throw 'Could not create service'}
Start-Service $service
Write-Host 'Service installed. Revoke the temporary token now.'
