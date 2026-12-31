# Installs the .NET 10 SDK into .tools. Nothing is written outside the repository's drive.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'dev.ps1')

$installer = Join-Path $env:TEMP 'dotnet-install.ps1'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$ProgressPreference = 'SilentlyContinue'
Invoke-WebRequest 'https://dot.net/v1/dotnet-install.ps1' -OutFile $installer -UseBasicParsing
& $installer -Channel 10.0 -InstallDir $env:DOTNET_ROOT -NoPath
