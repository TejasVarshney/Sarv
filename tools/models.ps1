# Downloads the speech models into .tools\models and checks each against the SHA-256 published on
# https://huggingface.co/ggerganov/whisper.cpp
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'dev.ps1')

$models = [ordered]@{
    'ggml-small-q5_1.bin'          = 'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb'
    'ggml-large-v3-turbo-q5_0.bin' = '394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2'
}

foreach ($name in $models.Keys) {
    $file = Join-Path $env:SARV_MODELS $name
    if (-not (Test-Path $file)) {
        # Downloaded under another name first, so a broken download is never taken for a model.
        curl.exe --fail --location --silent --show-error --output "$file.part" "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/$name"
        if ($LASTEXITCODE -ne 0) { throw "Could not download $name." }
        Move-Item "$file.part" $file
    }

    if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $models[$name]) {
        throw "$name does not match its published SHA-256. Delete $file and run this again."
    }

    "$name is ready"
}
