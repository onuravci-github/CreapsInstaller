# Builds the installer stub and creaps-pack. Called by Build.cmd and Package.cmd.
#   (none)   : developer build into App\ (includes the local Tests\ code when that folder exists)
#   -Release : no test code; creaps-pack.exe and CreapsHub.exe into Dist\ (what apps use for real setups; the Hub to publish)
#   -Test    : no local test code, but with test hooks (CREAPS_GITHUB_API); stub + creaps-pack into Tests\bin\ (git-ignored),
#              for apps' update tests against a fake GitHub server
param([switch]$Release, [switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$log = Join-Path $root 'build.log'
$kind = if ($Release) { 'release' } elseif ($Test) { 'test' } else { 'dev' }
"=== $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') build $kind" | Out-File $log -Encoding utf8

$dargs = @('build', (Join-Path $root 'src\Pack\creaps-pack.csproj'), '-c', 'Release', '-nologo', '-v', 'minimal')
if ($Release -or $Test) { $dargs += '-p:NoTests=true' }
if ($Test) { $dargs += '-p:TestHooks=true' }
$output = & dotnet @dargs 2>&1
$output | Out-File $log -Append -Encoding utf8
$output | Where-Object { "$_" -match ': (error|warning) ' } | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) { Write-Host "Build FAILED - see build.log" -ForegroundColor Red; exit 1 }

# The Hub: built from the same props (release builds without test switches).
$hargs = @('build', (Join-Path $root 'src\Hub\CreapsHub.csproj'), '-c', 'Release', '-nologo', '-v', 'minimal')
if ($Release -or $Test) { $hargs += '-p:NoTests=true' }
if ($Test) { $hargs += '-p:TestHooks=true' }
$output = & dotnet @hargs 2>&1
$output | Out-File $log -Append -Encoding utf8
$output | Where-Object { "$_" -match ': (error|warning) ' } | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) { Write-Host "Hub build FAILED - see build.log" -ForegroundColor Red; exit 1 }

$out = Join-Path $root $(if ($Release) { 'Dist' } elseif ($Test) { 'Tests\bin' } else { 'App' })
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item (Join-Path $root 'src\Pack\bin\Release\creaps-pack.exe') $out -Force
Copy-Item (Join-Path $root 'src\Hub\bin\Release\CreapsHub.exe') $out -Force
# Release asset for the Hub's self-update: CreapsHub.exe + CreapsHub.exe.sha256
$hubHash = (Get-FileHash (Join-Path $out 'CreapsHub.exe') -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $out 'CreapsHub.exe.sha256'), "$hubHash  CreapsHub.exe`n")
if (-not $Release) { Copy-Item (Join-Path $root 'src\Setup\bin\Release\CreapsSetup.exe') $out -Force }
Write-Host "OK ($kind): $out" -ForegroundColor Green
