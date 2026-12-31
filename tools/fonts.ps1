# Downloads the handwriting font into assets\fonts and checks each file against the version chosen on 2026-12-31.
# The files are committed, so this is only needed to get them again. Kalam is under the SIL Open Font License.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'dev.ps1')

$folder = Join-Path (Split-Path $PSScriptRoot -Parent) 'assets\fonts'
$null = New-Item -ItemType Directory -Force $folder
$files = [ordered]@{
    'Kalam-Regular.ttf' = '57cecb63d4608019371954274ae1d8c397764debd5b19d4a33c1efa4dc923c0b'
    'Kalam-Bold.ttf'    = '2f6576601db015d4f6c08678120277fc8510b98c06e932ce7a6a9cbff4cbdded'
    'OFL.txt'           = 'f62ef357d3a1c3d27edd35a6e1ba350e8a8d13499797964eeadefbf0b3b15d1f'
}

foreach ($name in $files.Keys) {
    $new = Join-Path $env:TEMP $name
    curl.exe --fail --location --silent --show-error --output $new "https://raw.githubusercontent.com/google/fonts/main/ofl/kalam/$name"
    if ($LASTEXITCODE -ne 0) { throw "Could not download $name." }
    if ((Get-FileHash $new -Algorithm SHA256).Hash -ne $files[$name]) { throw "$name is not the version this script knows." }
    Move-Item -Force $new (Join-Path $folder $name)
    "$name is ready"
}
