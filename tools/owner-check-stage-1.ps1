# Walks the owner through the first real use of Sarv, in one sitting of about 20 minutes, and saves the answers.
# Run it from your own PowerShell window, in the repository:  .\tools\owner-check-stage-1.ps1   (or only some: -Steps 4,5)
# Sarv runs here with a folder of its own. Your real settings, Documents\Sarv and Windows' start-up list stay as they are.
param([int[]]$Steps = 1..9, [string]$Program)
. (Join-Path $PSScriptRoot 'dev.ps1')
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$root = Split-Path $PSScriptRoot -Parent
if (-not $Program) { $Program = Join-Path $root 'artifacts\bin\Sarv.Shell\release_win-x64\Sarv.exe' }
$tools = Split-Path $env:SARV_MODELS -Parent

# The first start comes only once in a folder, so step 1 gets a new one. The other steps go on in the newest.
$before = Get-ChildItem $tools -Directory -Filter 'owner-check-stage-1 *' -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
$folder = if ($before -and $Steps -notcontains 1) { $before.FullName } else { Join-Path $tools "owner-check-stage-1 $(Get-Date -Format 'yyyy-MM-dd HH.mm')" }
$log = Join-Path $tools 'owner-check-stage-1.log'

if (-not (Test-Path $Program)) {
    Write-Host 'Sarv is not built yet. Please tell Claude in the chat.' -ForegroundColor Yellow
    exit 1
}

# A program from before the last change would be tried for nothing.
if ($Program -like "$root*") {
    $sources = Get-ChildItem (Join-Path $root 'src'), (Join-Path $root 'skills') -Recurse -File -Include *.cs, *.xaml, *.resw, SKILL.md |
        Where-Object { $_.FullName -notmatch '\\Sarv\.Fakes\\|\\Testing\\' }
    $changed = ($sources | Measure-Object LastWriteTimeUtc -Maximum).Maximum
    $built = (Get-ChildItem (Split-Path $Program -Parent) -Filter 'Sarv*.dll' | Measure-Object LastWriteTimeUtc -Maximum).Maximum
    if ($built -lt $changed) {
        Write-Host 'This Sarv was built before the last change. Please tell Claude in the chat.' -ForegroundColor Yellow
        exit 1
    }
}

function Write-Log([string]$Text) { Add-Content -Path $log -Value $Text -Encoding UTF8 }
function Show-Step([int]$Number, [string]$Title, [int]$Minutes, [string[]]$Lines) {
    Write-Host ''
    Write-Host "=== $Number of 9: $Title (about $Minutes min) ===" -ForegroundColor Cyan
    $Lines | ForEach-Object { Write-Host "  $_" }
    Write-Log "`n== $Number $Title  $(Get-Date -Format s)"
}
function Read-Answer([string]$Question) {
    $answer = Read-Host "  $Question"
    Write-Log "Q: $Question`nA: $answer"
}
function Test-Sarv { [bool](Get-Process Sarv -ErrorAction SilentlyContinue) }
function Start-Sarv {
    # A second start only opens the one that is running.
    Start-Process -FilePath $Program -ArgumentList '--folder', "`"$folder`""
}

Write-Host 'You can answer with yes, no, or a few words. Press Enter to skip a question. Ctrl+C ends it; -Steps goes on later.'
Write-Host 'Steps 2 to 6 and 8 ask your AI. With each question, a PICTURE OF YOUR WHOLE SCREEN is sent to it.' -ForegroundColor Yellow
Write-Host 'Sarv does this whenever you hold Ctrl+Alt, also between the steps, until you quit it.' -ForegroundColor Yellow
Write-Host 'Claude Code itself adds the email address of your Claude account. Sarv cannot switch that off.' -ForegroundColor Yellow
Write-Host 'So first close or minimise everything private: mail, chats, bank, photos. Keep only a harmless page open.' -ForegroundColor Yellow
Write-Host 'A long article with pictures is best, for example the Wikipedia page "Plant cell", in a window that does not fill the screen.'
[void](Read-Host 'Press Enter when only harmless things are on the screen')
if ($Steps -contains 1) {
    while (Test-Sarv) { [void](Read-Host 'Sarv is still running from an earlier trial. Right-click its icon beside the clock, choose Quit, then press Enter') }
}
try {
if ($Steps -notcontains 1) { Start-Sarv }

if ($Steps -contains 1) {
    Start-Sarv
    Show-Step 1 'The first start' 3 @(
        'Sarv is starting. A window asks who will use Sarv. Go through its six cards.'
        'Choose "An adult, 18 or over": only then is Claude Code offered. As the AI, choose Claude Code.'
        'On the card "Keys", try the keys as it says: nothing is sent there.'
        'The last card has a switch "Start with Windows". In this trial it changes nothing in Windows.'
        'You should then see: a small dark pill with a dot, at the top centre of the screen.')
    Read-Answer 'Did the window come up in front of everything else?'
    Read-Answer 'Was any card unclear, or did anything go wrong?'
    Read-Answer 'Is the small pill at the top now?'
}
if ($Steps -contains 2) {
    Show-Step 2 'Your first questions' 3 @(
        'Go to your harmless page. Hold Ctrl+Alt, ask about something you can see, and let go.'
        'You should see: the pill listens, then thinks for about 2 seconds. Then it speaks, and draws on the thing you asked about.'
        'Then ask a second question, in Hindi or mixed. Without a Hindi voice in Windows, Hindi answers are shown and not spoken.')
    Read-Answer 'Did it understand your first word too, or was the beginning lost?'
    Read-Answer 'Were the drawings on the right things?'
    Read-Answer 'Did the wait feel short enough?'
    Read-Answer 'Are the handwriting, its speed and the voice pleasant?'
}
if ($Steps -contains 3) {
    Show-Step 3 'Drawings and a page that moves' 3 @(
        'Ask a third question, and scroll the page a little RIGHT AFTER letting go of the keys, while Sarv still thinks.'
        'You should see: the drawings land on the right things, where they are now. Or they are faint. Never clear on a wrong thing.'
        'Then scroll slowly, scroll in jumps, drag the window to another place, minimise it and bring it back, and put another window over it.'
        'You should see: the drawings stay on their things, and go away with the window.')
    Read-Answer 'After you scrolled while it was thinking: right place, faint, or clear on a wrong thing?'
    Read-Answer 'Did the drawings follow when you scrolled and moved the window?'
    Read-Answer 'Did they go and come back with the minimised or covered window?'
}
if ($Steps -contains 4) {
    Show-Step 4 'Typing, and your own app keeps the keyboard' 4 @(
        'a) Open an empty Notepad beside the page and click in it. Click the pill at the top, type a question, press Enter.'
        '   You should see: your letters go into the pill. After Enter, the cursor blinks in Notepad again, without a click.'
        'b) While Sarv answers, type a few sentences in Notepad. No letter may be missing.'
        'c) Ask one more question with the keys. While it speaks, click in Notepad, then click Stop on the pill, and type on at once.'
        '   You should see: the sound stops at once, and Notepad still has the keyboard. Then click Clear and type on again.')
    Read-Answer 'a) Did Notepad get the keyboard back after Enter?'
    Read-Answer 'b) Was every letter there?'
    Read-Answer 'c) Did Stop stop the sound at once, and could you type on without clicking in Notepad?'
}
if ($Steps -contains 5) {
    Show-Step 5 'Keys that are not for Sarv' 2 @(
        'In Notepad: tap Ctrl+Alt very briefly a few times. You should see: nothing, and no microphone sign in the taskbar.'
        'Press Ctrl+Alt+K quickly, all together. If your keyboard has AltGr, hold it for two seconds and type with it.'
        'You should see: Sarv does not begin to listen, and what you type with AltGr arrives in Notepad.'
        'Then ask one more question about your page, and press Esc while Sarv speaks. You should see: it is silent at once.')
    Read-Answer 'Did Sarv stay quiet each time?'
    Read-Answer 'Did a microphone sign appear when you only tapped?'
    Read-Answer 'Did Esc make it silent at once?'
}
if ($Steps -contains 6) {
    Show-Step 6 'Saving' 1 @(
        'If nothing is drawn now, ask one more question about your harmless page. Then rest the pointer on the pill and click Save.'
        'You should see: "Saved" for some seconds, with "Show in folder". Click that, and open the picture.')
    Read-Answer 'Does the picture show your page with the drawings on the right places, and without the pill?'
}
if ($Steps -contains 7) {
    Show-Step 7 'Not in the way' 1 @(
        'First click Clear on the pill. Then click browser tabs and buttons right beside the pill. Then play any video in full screen.'
        'You should see: every click beside the pill works. During the video only a thin line is left at the very top.')
    Read-Answer 'Did all clicks beside the pill reach the browser?'
    Read-Answer 'Was only a thin line left, and did the video stay in full screen?'
    Read-Answer 'Do you like how the pill looks and moves? What would you change?'
}
if ($Steps -contains 8) {
    Show-Step 8 'Sleep, and a second monitor' 2 @(
        'Put the PC to sleep (Start > Power > Sleep), wait 10 seconds and wake it. Then hold Ctrl+Alt and ask one more question.'
        'You should see: it works as before.'
        'If you have a second monitor connected: move the pointer there. The pill should follow, and a question there should be drawn there.')
    Read-Answer 'Did it work after sleep?'
    Read-Answer 'Second monitor: did the pill and the drawings go there? (Enter if you have none)'
}
if ($Steps -contains 9) {
    Show-Step 9 'The icon beside the clock' 1 @(
        'Find the small Sarv icon beside the clock (perhaps under the arrow). Right-click it and choose Pause.'
        'Hold Ctrl+Alt. You should see: nothing happens. Switch Pause off again: the keys work again.'
        'Last, right-click it and choose Quit. You should see: the pill and the icon are gone.')
    Read-Answer 'Did Pause and Quit do that?'
}
Read-Answer 'Anything else you noticed, good or bad?'

# Times and kinds of faults only. Sarv never writes questions or answers there.
$times = Join-Path $folder 'private\log.txt'
if (Test-Path $times) { Write-Log "`n== Sarv's own log"; Get-Content $times -Encoding UTF8 | ForEach-Object { Write-Log $_ } }

Write-Host ''
Write-Host "Your answers are in $log"
Write-Host "The settings and saved pictures of this trial are in $folder. You can delete that folder once Sarv has quit."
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
