# Walks the owner through the checks only a person can do, and saves the answers.
# Run from the repository: .\tools\owner-check.ps1   (or only some: .\tools\owner-check.ps1 -Steps 4,6 -Pages browser)
param([int[]]$Steps = 1..6, [string[]]$Pages = @('browser', 'pdf', 'editor', 'toolbar', 'sheet'))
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
    $names = @{ browser = 'a long article in your browser'; pdf = 'a PDF'; editor = 'a long file in a code editor (VS Code, or Notepad)'
        sheet = 'a spreadsheet with many filled rows (Excel, or Google Sheets)' }
    if ($Pages -contains 'toolbar') {
        Show-Step 4 'Something that does not scroll' @(
            'First: open a long page in your browser, then come back here and press Enter.'
            'Then rest the pointer on the web address at the very top of the browser window. Do not click it.'
            'After 2 seconds a pink circle appears there. Now move the pointer down onto the page, and scroll for 30 seconds.'
            'This time the circle should NOT move with the page. It should stay on the address.')
        Invoke-Proof @('scroll')
        Read-Answer 'Did the circle stay on the address while the page scrolled?'
    }
    foreach ($page in $Pages | Where-Object { $_ -ne 'toolbar' }) {
        $app = $names[$page]
        Show-Step 4 "Following a page: $app" @(
            "First: open $app, then come back here and press Enter."
            'Then switch to that page and rest the pointer on a word, without moving it. Take your time.'
            'After 2 seconds of rest a pink circle appears round the word. If it is not round your word, tell us below.'
            'For the next 30 seconds: scroll up and down, slowly and fast, stopping now and then. Let the word leave the screen'
            'and come back. The circle should stay on the word. If it goes faint, it has lost the place and says so honestly.')
        if ($page -eq 'sheet') {
            Write-Host '  In a spreadsheet the circle may go faint as soon as you scroll. That is fine. What must not happen is'
            Write-Host '  a clear circle on the wrong row. Please leave text size and other settings alone.'
        }
        Invoke-Proof @('scroll')
        Read-Answer 'Did the circle first appear round your word?'
        Read-Answer 'When you stopped scrolling, was the circle on your word?'
        Read-Answer 'Did a clear, not faint, circle ever come to rest on the wrong thing?'
    }
}
if ($Steps -contains 5) {
    Show-Step 5 'How the drawing looks' @(
        'First: put something plain and light on the screen, such as an empty Notepad window, full size.'
        'After Enter you have 5 seconds. Then circles, arrows and words draw themselves for about 20 seconds.'
        'A small dark Clear button is at the top centre of the screen. When you have seen enough, click it.')
    Invoke-Proof @('draw')
    Read-Answer 'Did one click on Clear remove every drawing, and the button too?'
    Read-Answer 'Does it look drawn by hand?'
    Read-Answer 'Is all the Hindi written correctly, also while it was being written?'
}
if ($Steps -contains 6) {
    Show-Step 6 'Your voice' @(
        'You will see five questions, one at a time. For each one:'
        '   1. Press Enter.'
        '   2. When it says SPEAK NOW, read the question aloud in your normal voice.'
        '   3. Press Enter again when you have finished speaking.'
        'Then it shows what the app heard, and you say whether that is right. You can record any question again.'
        'The recordings stay on this PC, in E:\Sarv\.tools\recordings.')
    & $proof speech --record
}

Write-Host ''
Write-Host 'All done, thank you. Please tell Claude in the chat that you have finished.' -ForegroundColor Green
