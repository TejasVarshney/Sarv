# Walks the owner through the blackboard, in one sitting of about 12 minutes, and saves the answers.
# Run it from your own PowerShell window, in the repository:  .\tools\owner-check-stage-2.ps1   (or only some: -Steps 4,5)
# Sarv runs here with a folder of its own. Your real settings, Documents\Sarv and Windows' start-up list stay as they are.
# -CheckOnly looks whether everything is there, makes the folder's settings, and starts and asks nothing.
param([int[]]$Steps = 1..6, [string]$Program, [switch]$CheckOnly)
. (Join-Path $PSScriptRoot 'dev.ps1')
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot -Parent
if (-not $Program) { $Program = Join-Path $root 'artifacts\bin\Sarv.Shell\release_win-x64\Sarv.exe' }
$tools = Split-Path $env:SARV_MODELS -Parent

# Step 1 begins in a new folder. The other steps go on in the newest, where the boards of step 1 are.
function Get-Newest([string]$Stage) {
    Get-ChildItem $tools -Directory -Filter "owner-check-$Stage *" -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
}
$before = Get-Newest 'stage-2'
$folder = if ($before -and $Steps -notcontains 1) { $before.FullName } else { Join-Path $tools "owner-check-stage-2 $(Get-Date -Format 'yyyy-MM-dd HH.mm')" }
$log = Join-Path $tools 'owner-check-stage-2.log'

if (-not (Test-Path $Program)) {
    Write-Host 'Sarv is not built yet. Please tell Claude in the chat.' -ForegroundColor Yellow
    exit 1
}

# A program from before the last change would be tried for nothing.
if ($Program -like "$root*") {
    $sources = Get-ChildItem (Join-Path $root 'src'), (Join-Path $root 'skills') -Recurse -File -Include *.cs, *.xaml, *.resw, SKILL.md |
        Where-Object { $_.FullName -notmatch '\\Sarv\.Fakes\\|\\Testing\\' }
    $changed = ($sources | Measure-Object LastWriteTimeUtc -Maximum).Maximum
    # Sarv's words are in the .pri files. When only those changed, no .dll is written anew.
    $built = (Get-ChildItem (Join-Path (Split-Path $Program -Parent) '*') -Include 'Sarv*.dll', 'Sarv*.pri' | Measure-Object LastWriteTimeUtc -Maximum).Maximum
    if ($built -lt $changed) {
        Write-Host 'This Sarv was built before the last change. Please tell Claude in the chat.' -ForegroundColor Yellow
        exit 1
    }
}

# The AI and the keys that were chosen in the last trial are used again, so the cards of the first start do not come.
$private = Join-Path $folder 'private'
$last = @($before, (Get-Newest 'stage-1')) | Where-Object { $_ -and (Test-Path (Join-Path $_.FullName 'private\settings.json')) } | Select-Object -First 1
$isNew = -not (Test-Path (Join-Path $private 'settings.json'))
if ($isNew -and $last) {
    $null = New-Item -ItemType Directory -Force $private
    foreach ($file in 'settings.json', 'first-start.txt') {
        $from = Join-Path $last.FullName "private\$file"
        if (Test-Path $from) { Copy-Item $from $private }
    }
}
$hasSettings = Test-Path (Join-Path $private 'settings.json')
$hasHindi = [bool](Get-WinUserLanguageList | Where-Object { $_.LanguageTag -like 'hi*' })
if ($CheckOnly) {
    Write-Host "Program: $Program"
    Write-Host "Folder: $folder"
    Write-Host "Settings taken from: $(if ($isNew -and $last) { $last.Name } elseif ($hasSettings) { 'the same folder' } else { 'nowhere, so the first start comes' })"
    Write-Host "Hindi keyboard: $hasHindi"
    exit 0
}

function Write-Log([string]$Text) { Add-Content -Path $log -Value $Text -Encoding UTF8 }
function Show-Step([int]$Number, [string]$Title, [int]$Minutes, [string[]]$Lines) {
    Write-Host ''
    Write-Host "=== $Number of 6: $Title (about $Minutes min) ===" -ForegroundColor Cyan
    $Lines | ForEach-Object { Write-Host "  $_" }
    Write-Log "`n== $Number $Title  $(Get-Date -Format s)"
}
function Read-Answer([string]$Question) {
    $answer = Read-Host "  $Question"
    Write-Log "Q: $Question`nA: $answer"
}
function Test-Sarv { [bool](Get-Process Sarv -ErrorAction SilentlyContinue) }
function Start-Sarv { Start-Process -FilePath $Program -ArgumentList '--folder', "`"$folder`"" }

Write-Host 'You can answer with yes, no, or a few words. Press Enter to skip a question. Ctrl+C ends it; -Steps goes on later.'
Write-Host 'Each question you ask from your screen sends a PICTURE OF YOUR WHOLE SCREEN to your AI.' -ForegroundColor Yellow
Write-Host 'While the blackboard is open, the picture is of the screen it is on, with ANY WINDOW THAT LIES OVER IT.' -ForegroundColor Yellow
Write-Host 'The first question on an empty blackboard sends the page it was opened from, unless a window lies over the blackboard. All this goes on between the steps, until you quit Sarv.' -ForegroundColor Yellow
Write-Host 'Claude Code itself adds the email address of your Claude account. Sarv cannot switch that off.' -ForegroundColor Yellow
Write-Host 'So first close or minimise everything private: mail, chats, bank, photos. Keep only a harmless page open.' -ForegroundColor Yellow
Write-Host 'For pictures on the blackboard, a few words such as "Plant cell" are sent to Wikipedia.' -ForegroundColor Yellow
Write-Host 'The Wikipedia page "Plant cell" is good, or a page of a schoolbook.'
[void](Read-Host 'Press Enter when only harmless things are on the screen')
while (Test-Sarv) { [void](Read-Host 'Sarv is still running from an earlier trial. Right-click its icon beside the clock, choose Quit, then press Enter') }
try {
Start-Sarv
if (-not $hasSettings) {
    Write-Host ''
    Write-Host 'A window with cards opens first. Go through them, choose your AI, and wait for the small pill at the top of the screen.' -ForegroundColor Cyan
    [void](Read-Host 'Press Enter when the pill is there')
}

if ($Steps -contains 1) {
    Show-Step 1 'Open the blackboard by voice' 3 @(
        'Go to your harmless page. Hold Ctrl+Alt, say "Explain this in depth on the board", and let go.'
        'You should see: a dark blackboard over the whole screen. After a few seconds Sarv speaks and writes at the same time.'
        'Watch until it has finished. Turn the mouse wheel to go up and down; with Ctrl held, it makes things larger and smaller.'
        'Then hold Ctrl+Alt again and ask something about what is written there.')
    Read-Answer 'Did the board come quickly enough? Was the wait until the first word short enough?'
    Read-Answer 'Did voice and writing go together?'
    Read-Answer 'Did you understand the lesson? Was anything wrong, too long or missing?'
    Read-Answer 'Did the pictures fit what was said? (Enter if there were none)'
}
if ($Steps -contains 2) {
    Show-Step 2 'Open it with a button, and Esc' 2 @(
        'Press Esc until the board is gone. You should see: your page as it was before, and its window has the keyboard again.'
        'Click the pill at the top, then "Board". You should see: the board of before, with everything on it (an empty one if there was none).'
        'Click "New". You should see: an empty board. Hold Ctrl+Alt and ask something. Close the board with Esc.'
        'Sometimes the pill offers "Go deeper" after a short answer on your page. If you see that, click it too.'
        'Now play any video in full screen. Hold Ctrl+Alt and say "Explain photosynthesis on the board".'
        'When the board is there, press Esc twice, slowly: the first stops the answer, the second closes the board.'
        'You should see: the video is STILL in full screen. Only one more Esc ends that.')
    Read-Answer 'Did the button "Board" open it? If you saw "Go deeper": did it go on from your question?'
    Read-Answer 'Did the video stay in full screen when Esc closed the board?'
    Read-Answer 'Did Esc ever do something you did not expect?'
}
if ($Steps -contains 3) {
    Show-Step 3 'In Hindi' 2 @(
        'For Hindi answers, this setting must be right: click the pill, then Settings, then the page "Learning".'
        'There, "Answers in" must say "The language I ask in". Close the settings.'
        'Hold Ctrl+Alt and ask in Hindi for an explanation on the board, for example how rain is made.'
        'You should see: Hindi writing with all its signs in the right places, and hear a Hindi voice.')
    Read-Answer 'Was the answer in Hindi, both spoken and written?'
    Read-Answer 'Is the Hindi handwriting right and easy to read? Which word was wrong?'
}
if ($Steps -contains 4) {
    $typing = if ($hasHindi) { 'Write another text in Hindi: press Windows+Space for your Hindi keyboard. Enter must choose the word and not close the box.' }
        else { 'This PC has no Hindi keyboard, so Hindi typing is left out.' }
    Show-Step 4 'Your own hand' 2 @(
        'On the board: click "Pen" and draw some QUICK curves and circles, with the mouse or a pen. Click "Pen" again to stop drawing.'
        'Drag a note to another place. Double-click a note and change a word. Double-click an empty place and write a few words.'
        $typing
        'Click "Undo" a few times.'
        'Then hold Ctrl+Alt and say "Make the notes shorter". You should see: the notes change where they are.')
    Read-Answer 'Were quick curves round and smooth, and right under the pointer?'
    Read-Answer 'Did dragging, writing and Undo do what you wanted?'
    Read-Answer 'If you typed Hindi: was every letter right? Did Enter or Esc do anything strange?'
    Read-Answer 'Did the notes get shorter in their places, and were your own notes left alone?'
}
if ($Steps -contains 5) {
    Show-Step 5 'Export' 1 @(
        'On the board, click "Export", then "PDF". You should see: "Exported" on the pill, with "Show in folder". Click that, and open the file.'
        'If the folder is hidden behind the board, close the board with Esc.'
        'Then do the same with "Picture": you get one picture for each page.')
    Read-Answer 'Does the PDF show everything that is on the board, with your own drawing and notes?'
    Read-Answer 'Would you print it or send it to somebody like this? What should be different?'
}
if ($Steps -contains 6) {
    Show-Step 6 'Close everything, and find it again' 2 @(
        'Right-click the Sarv icon beside the clock (perhaps under the arrow) and choose Quit. Sarv starts again when you press Enter below.')
    while (Test-Sarv) { [void](Read-Host '  Press Enter when you have chosen Quit') }
    Start-Sarv
    @('Wait for the pill. Click it, then "Boards". You should see: the board with a list of all your boards.'
      'Open the first one and look whether everything is there. Then close the board and quit Sarv once more.') | ForEach-Object { Write-Host "  $_" }
    Read-Answer 'Was every board in the list, and was everything still on the one you opened?'
    Read-Answer 'What looks GOOD on the blackboard?'
    Read-Answer 'What does NOT look good, or got in your way?'
}
Read-Answer 'Anything else you noticed, good or bad?'

# Times and kinds of faults only. Sarv never writes questions or answers there.
$times = Join-Path $private 'log.txt'
if (Test-Path $times) { Write-Log "`n== Sarv's own log"; Get-Content $times -Encoding UTF8 | ForEach-Object { Write-Log $_ } }

Write-Host ''
Write-Host "Your answers are in $log"
Write-Host "The boards and exports of this trial are in $folder. You can delete that folder once Sarv has quit."
Write-Host 'All done, thank you. Please tell Claude in the chat that you have finished.' -ForegroundColor Green
}
finally {
    # Also after Ctrl+C.
    if (Test-Sarv) {
        Write-Host ''
        Write-Host 'Sarv is STILL RUNNING and sends a picture of the screen when you hold Ctrl+Alt and speak.' -ForegroundColor Yellow
        Write-Host 'To end it, right-click its icon beside the clock (perhaps under the arrow) and choose Quit.' -ForegroundColor Yellow
    }
}
