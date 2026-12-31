# Points the current shell at the tools in .tools on the project drive. Run as: . .\tools\dev.ps1
$common = git -C $PSScriptRoot rev-parse --path-format=absolute --git-common-dir
if (-not $common) { throw 'Run this from inside the Sarv repository.' }
$tools = Join-Path (Split-Path $common -Parent) '.tools'

$env:DOTNET_ROOT = Join-Path $tools 'dotnet'
$env:DOTNET_CLI_HOME = Join-Path $tools 'home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:NUGET_PACKAGES = Join-Path $tools 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $tools 'nuget-http'
$env:NUGET_SCRATCH = Join-Path $tools 'nuget-scratch'
$env:SARV_MODELS = Join-Path $tools 'models'

# Build tools write large temporary files; keep those off C: too.
$env:TEMP = Join-Path $tools 'tmp'
$env:TMP = $env:TEMP
$null = New-Item -ItemType Directory -Force $env:TEMP, $env:DOTNET_CLI_HOME, $env:SARV_MODELS

if (($env:PATH -split ';')[0] -ne $env:DOTNET_ROOT) { $env:PATH = "$env:DOTNET_ROOT;$env:PATH" }
