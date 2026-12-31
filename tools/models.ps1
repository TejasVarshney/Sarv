# Downloads the speech models into .tools\models and checks each against the SHA-256 published on
# https://huggingface.co/ggerganov/whisper.cpp and https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'dev.ps1')

$whisper = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main'
$kokoro = 'https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/1939ad2a8e416c0acfeecc08a694d14ef25f2231'

$models = [ordered]@{
    'ggml-small-q5_1.bin'          = 'ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb'
    'ggml-large-v3-turbo-q5_0.bin' = '394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2'
    'kokoro-v1.0/model.onnx'       = '8fbea51ea711f2af382e88c833d9e288c6dc82ce5e98421ea61c058ce21a34cb'
    'kokoro-v1.0/tokenizer.json'   = '77a02c8e164413299b4b4c403b14f8e0e1c1b727db4d46a09d6327b861060a34'
    'kokoro-v1.0/af_heart.bin'     = 'd583ccff3cdca2f7fae535cb998ac07e9fcb90f09737b9a41fa2734ec44a8f0b'
    'kokoro-v1.0/am_michael.bin'   = '1d1f21dd8da39c30705cd4c75d039d265e9bc4a2a93ed09bc9e1b1225eb95ba1'
    'kokoro-v1.0/bf_emma.bin'      = '669fe0647f9dd04fcab92f1439a40eeb4c8b4ab1f82e4996fe3d918ce4a63b73'
    'kokoro-v1.0/bm_george.bin'    = 'c4b235a4c1f2cd3b939fed08b899ce9385638b763f7b73a59616c4fc9bd6c9bc'
    'kokoro-v1.0/hf_alpha.bin'     = '040be6a4425411cc01fda5fd06693c76bfa78572632852bc8cda9c99232ffb56'
    'kokoro-v1.0/hf_beta.bin'      = 'cd83ae0bb9b2e4e4fb92b4973bd8d1822ca0036d3c498bf4fc89aa8e33917cc7'
    'kokoro-v1.0/hm_omega.bin'     = 'b02d9222d9ed00ce26b302173a862c2c93f96cc40b5c422b8d14910b9ff34137'
    'kokoro-v1.0/hm_psi.bin'       = '644daf88ba8aeb7bd08950bbdcd4453bb280864e49dc4df93fabc6be32e03f37'
}

# Where each kind of file is kept there.
function Get-Address($name) {
    $file = Split-Path $name -Leaf
    if ($name -notlike 'kokoro*') { return "$whisper/$file" }
    $folder = switch ([IO.Path]::GetExtension($file)) { '.onnx' { 'onnx/' } '.bin' { 'voices/' } default { '' } }
    "$kokoro/$folder$file"
}

foreach ($name in $models.Keys) {
    $file = Join-Path $env:SARV_MODELS $name
    if (-not (Test-Path $file)) {
        $null = New-Item -ItemType Directory -Force (Split-Path $file)

        # Downloaded under another name first, so a broken download is never taken for a model.
        curl.exe --fail --location --silent --show-error --output "$file.part" (Get-Address $name)
        if ($LASTEXITCODE -ne 0) { throw "Could not download $name." }
        Move-Item "$file.part" $file
    }

    if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $models[$name]) {
        throw "$name does not match its published SHA-256. Delete $file and run this again."
    }

    "$name is ready"
}
