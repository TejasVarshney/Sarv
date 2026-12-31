# Walks the owner through the checks only a person can do, and saves the answers.
# Run from the repository: .\tools\owner-check.ps1   (or with step numbers: .\tools\owner-check.ps1 4 5)
param([int[]]$Steps = 1..6)
. (Join-Path $PSScriptRoot 'dev.ps1')
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot -Parent
$proof = Join-Path $root 'artifacts\bin\Sarv.Proof\release\Sarv.Proof.exe'
$log = Join-Path (Split-Path $env:SARV_MODELS -Parent) 'owner-check.log'

function Write-Log([string]$Text) { Add-Content -Path $log -Value $Text -Encoding UTF8 }
function Show-Step([int]$Number, [string]$Title, [string[]]$Lines) {
    Write-Host ''
    Write-Host "=== $Number of 6: $Title ===" -ForegroundColor Cyan
    $Lines | ForEach-Object { Write-Host "  $_" }
    Write-Log "`n== $Number $Title  $(Get-Date -Format s)"
}
function Invoke-Proof([string[]]$Arguments) {
    [void](Read-Host '  Press Enter when you are ready')
    & $proof @Arguments | ForEach-Object { Write-Host "  $_"; Write-Log $_ }
}
function Read-Answer([string]$Question) {
    $answer = Read-Host "  $Question"
    Write-Log "Q: $Question`nA: $answer"
}

Write-Host 'Nothing here sends your screen anywhere. You can answer with yes, no, or a few words.'

if ($Steps -contains 1) {
    Show-Step 1 'Drawing over a video' @(
        'First: start any video (YouTube is fine) and open Notepad beside it. Then come back here.'
        'After Enter you have 5 seconds. Then pink wavy lines draw themselves over the whole screen for 60 seconds.'
        'Meanwhile: watch whether the lines move smoothly. Click in the video and type in Notepad, right through the lines.')
    Invoke-Proof @('overlay', '--watch', '60')
    Read-Answer 'Did the lines move smoothly over the video?'
    Read-Answer 'Did clicking and typing underneath work as normal?'
}
if ($Steps -contains 2) {
    Show-Step 2 'Changing the display size setting' @(
        'First: open Windows Settings > System > Display, and find "Scale" (now 125%).'
        'After Enter the pink lines come back for 75 seconds, with a pink frame along all four edges of the screen.'
        'Meanwhile: change Scale to 150%, look at the frame, then change it back to 125% and look again.')
    Invoke-Proof @('overlay', '--watch', '75')
    Read-Answer 'Did the frame stay exactly on all four edges, after both changes?'
}
if ($Steps -contains 3) {
    Show-Step 3 'Looking for flicker' @(
        'After Enter you have 5 seconds. Then one pink disc shows in the middle for about 15 seconds.'
        'Meanwhile: just look at it. In secret, the app takes 20 pictures of the screen without the disc.')
    Invoke-Proof @('capture', '--watch')
    Read-Answer 'Did the disc ever blink or flicker?'
}
if ($Steps -contains 4) {
    foreach ($app in 'a long article in your browser', 'a PDF', 'a code editor with a long file (VS Code, or Notepad)') {
        Show-Step 4 "Following a page: $app" @(
            "First: open $app."
            'After Enter you have 5 seconds to rest the pointer on a word you will recognise. A pink circle appears round it.'
            'For the next 40 seconds: scroll up and down, slowly and fast, stopping now and then. Let the word leave the screen'
            'and come back. The circle should stay on the word. If it goes faint, it has lost the place and says so honestly.')
        Invoke-Proof @('scroll')
        Read-Answer 'When you stopped scrolling, was the circle on your word?'
        Read-Answer 'Did it ever come to rest on the wrong thing?'
    }
}
if ($Steps -contains 5) {
    Show-Step 5 'How the drawing looks' @(
        'First: put something plain and light on the screen, such as an empty Notepad window, full size.'
        'After Enter you have 5 seconds. Then circles, arrows and words draw themselves for about 35 seconds.')
    Invoke-Proof @('draw')
    Read-Answer 'Does it look drawn by hand?'
    Read-Answer 'Is all the Hindi written correctly, also while it was being written?'
}
if ($Steps -contains 6) {
    Show-Step 6 'Your voice' @(
        'Please say these five questions in your normal voice. For each: press Enter, speak, and wait for "Done".'
        'The recordings stay on this PC, in E:\Sarv\.tools\recordings.'
        ''
        '  q1-english   What does the nucleus do?'
        '  q2-hindi     कोशिका भित्ति क्या काम करती है?'
        '  q3-mixed     Chloroplast क्या होता है? Show me where it is.'
        '  q4-english   Where is the vacuole, and why is it so big?'
        '  q5-hindi     माइटोकॉन्ड्रिया कहाँ है और क्या करता है?')
    & $proof speech --record q1-english q2-hindi q3-mixed q4-english q5-hindi
    Write-Log 'Recorded.'
}

Write-Host ''
Write-Host 'All done, thank you. Please tell Claude in the chat that you have finished.' -ForegroundColor Green
