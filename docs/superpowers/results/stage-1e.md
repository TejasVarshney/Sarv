# Stage 1e results

Measured on 2026-12-31 on the owner's laptop: Windows 11, 1920x1200 at 125% and 165 Hz, Intel graphics driving the screen,
plus an RTX 5050. Numbers are as measured, failures included. Unless it says otherwise they come from the final code.
The times for speech on the two graphics cards and the look at stage 0's overlay are from an earlier run of the same day.

Shell tests: 139 of 139 pass. The whole solution builds without warnings, and all 473 of its tests pass.

## The island's window

**Way 1 is used:** a WinUI window without a frame, see-through, cut to the pill. Ways 2 and 3 were not needed.

| Check (`Sarv.Proof island`) | Goal | Measured | Result |
|---|---|---|---|
| Focus during 50 changes of size and text | Unchanged, every time | Unchanged at 300 of 300 looks; the test window counted no loss of the front or the keyboard | Pass |
| 12 points 2 px outside the pill | The test window, 12 of 12 | 60 of 60, for five shapes | Pass |
| The same while the pill moves (added) | Free again within 100 ms | 54 ms at most | Pass |
| A click on the pill does not bring it to the front (added) | Yes | Asked by a message: yes. No real click was made | Pass |
| Edge of the pill | Smooth, no fringe on light and dark | Looked at, enlarged 8 times: smooth on both | Pass |
| Size changes on the screen | 95% of gaps within 17.5 ms | 7.3 ms; median 6.0, longest 12.2 (earlier runs: 6.6 and 7.6) | Pass |
| Content outside the shape during changes | Never | 0 of 316 pictures | Pass |
| Nothing but the pill to be seen (added) | Nothing | 5 of 5 shapes | Pass |
| Windows' full-screen state | Unchanged | Unchanged | Pass |
| Left out of captures at all times | Yes | In 0 of 162 pictures, taken while it changed size | Pass |
| Text box | Gets the keyboard; closing gives it back | Both, asked for in code, not by a click | Pass |

**What went wrong on the way**

- WinUI gave the window a thin frame, round corners, an edge and a shadow, all of the whole window and not only of the
  pill. The first pictures of the pill alone did not show the shadow. The check "nothing but the pill" was added for that.
- A shrinking pill lost its ends for a moment (85, then 6 and 5 of about 316 pictures): a new region counts at once, but
  a drawing reaches the screen some frames later. The region now also covers the shapes of the last 60 ms.
- **At first the pill moved at 55 pictures a second: 95% of gaps within 18.8 ms, a fail.** The cause is the graphics card.
  NVIDIA's driver puts every program on this laptop on its own card, although Intel drives the screen, so each picture
  has to cross over. Stage 0 found the same for the overlay. WinUI lets nobody choose the card.
  - `Graphics.cs` asks the driver for the other card, through the environment variable `SHIM_MCCOMPAT` of this one
    program, and only while WinUI starts. After five frames the old value is back.
  - It must not stay: with it, the speech model needed **18.6 s instead of 0.7 s** for 4 s of sound. With it only during
    the start, speech in the same program took 719 ms.
  - The variable is not documented by NVIDIA. If a driver ignores it, the island moves at 55 pictures a second again.
    It is not used when an NVIDIA card drives any screen.
- Windows' screen capture gives about 60 pictures a second at most, so it cannot judge the goal of 17.5 ms. The check reads
  one row of pixels off the screen every 6 ms instead. The same look at stage 0's overlay, which draws 163 times a
  second, gave 6.1 ms.

## What the island shows, and how it looks

- All states of the plan, the messages in English and Hindi, and the timing (300 ms to open, 400 ms to close, 8 s for a
  message without a button) are tested without a window.
- `Sarv.Proof island --pictures` saves every state (34) on light and dark at 100%, 125% and 200%, and at 200% on a monitor of
  1024x768 pixels (a smaller part of the real one). All 272 were looked at.
  The first round showed the names of texts instead of texts, buttons cut to their first letters, lines at two different
  heights, a dot too low, and opened details that slid up. All of that is fixed.
- `Sarv.Proof island --demo` leads the app with a real `Teacher` on stand-ins through the same steps as `Sarv.exe --demo`:

| Check | Measured | Result |
|---|---|---|
| Every state shows when it should | 25 of 25 | Pass |
| The app in front keeps the front and the keyboard during them | 0 losses | Pass |
| Full-screen app | A line of 100x5 px at the very top; grows while the student talks, then a line again; the app stays in front and Windows' full-screen state is the same | Pass |
| Tab and Esc (as messages to our own window) | Text box, Settings, text box; Esc closes and gives the keyboard back | Pass |
| The drawings' buttons stay in place when the island opens under the pointer (added) | Clear stays at the same pixel; before the fix it moved 47 px down | Pass |
| A half-typed question is still there after a look at another window (added) | Yes; before the fix it was lost | Pass |
| After a question that is over at once ("clear that") the island closes and gives the keyboard back (added) | 12 of 12; before the fix 6 of 12 | Pass |
| A click on a message without a text box gives one (added) | Yes; before the fix the click took the keyboard and gave no box | Pass |
| Nothing going on | 0.19% of one core at the end of the run, 0.13% at its start; goal below 1% | Pass |
| Memory of its own | 91 MB, without the speech model; goal 250 | Pass |

The idle load first came out between 0.62 and 2.18%, twice above the goal. Two things were wrong with that check: the
demo's timer for a pretended voice went on after the voice, and Windows' processor times are too coarse (steps of
15.6 ms). Both were changed together, so which of them caused the high readings was not measured. The check now counts
processor cycles, at the start of the run and at the end.

**Faults this found**

- Every announcement for screen readers ended the app: a WinUI `UserControl` gives them nothing to hold on to unless it says so.
- WinUI ends the whole program when anything queued to its thread meets a fault, without asking the app first. Everything
  the app queues now goes through `Safely`, which logs the fault and goes on. **Part B must do the same** for what the real
  parts queue.
- The check that keeps the owner's screen out of pictures missed the 8 invisible pixels that Windows counts as part of a
  window with a frame. Text from another session's test page was visible there. Those pictures were deleted, only the
  visible part is saved now, and what lies round it must be ours too. Pictures of the island itself were not affected.
- Some checks ran without the shared screen turn, about 20:35 to 20:37, 20:46 to 20:49 and 20:54 to 20:59, because the
  program was started without `tools/dev.ps1`. Those results are not used here. The sessions for drawing and for Windows
  were told, because their checks in those minutes may be wrong too.
  A settings window of these checks lay over the drawing session's, because the picture mode kept it on top of everything.
  It no longer does, and when a check is killed in the middle its windows are gone after 0.2 s. The settings window that
  students see was always an ordinary window; only the island stays on top.

## The review

A fresh reviewer read the whole branch and found nothing critical, seven important and fifteen minor things. The
important ones are fixed:

- **A caption of more than two lines went blank after its second line.** Until then every picture was taken before the
  caption moved. There is now one of the last lines, in Hindi, at every size.
- The four marked "added" in the table above. Each check failed first.
- "Open" on the icon gave no way to type or to reach Settings without a mouse. It now counts as a click on the pill. The
  check sends the message for a click and sees the island open; that the keyboard really arrives is for a person to try.
- "Delete everything" could say it was done when the settings could not be reset or a folder could not be read.

Of the minor ones, these were fixed as well: the try-out of the keys said "It works" when the microphone had failed; the
page about privacy left out two things that are sent; `--visible-to-capture` worked outside `--test-island`; a second start
right after Quit was swallowed; a failed start would have left an unseen Sarv; closing a message with the mouse opened the
text box; every settings change rebuilt the island; faults inside Windows' messages could end the program; a message whose
time was up could stop a question that had just begun; the first start could stay open across "Delete everything". Only the
first two have tests.

Left as they are:

- A message with a button stays on its monitor while the student works on another; when that monitor is unplugged, it
  returns only once the teacher is idle.
- After typing over a full-screen video the dot can show for half a second before the line.
- A saved model or voice that no longer exists looks like the first one in the list.
- When `first-start.txt` cannot be read, some cards come again, and the last one switches "Start with Windows" on again.
- A second start while the message about held settings is open does nothing.
- A click on the opened details of a problem closes them, because it counts as a click on the island to type. Seen in the
  code, not tried. The details can be opened again, and then copied. Better settled in part B.

## Settings

Six pages, each change saved at once. A stored key is never read by the page; a test fails if it is. Pictures of all pages
and cards in light and dark (`Sarv.Proof island --windows`, 38) were looked at.

## Start, first start, icon

`Sarv.Proof island --start` starts the real program with a folder of its own:

| Check | Measured | Result |
|---|---|---|
| First start | Asks who uses Sarv; can be quit in the middle | Pass |
| A second copy | Ends by itself after 0.2 s; the first opens its island | Pass |
| Icon | Pauses and goes on; the message Windows sends for a click opens the island | Pass |
| Settings held by another program | Says so; still held after Try again; once free, starts with the saved settings, not with defaults | Pass |
| Giving up then | Ends; the file is as it was | Pass |
| Log | Has starts, pauses, the held file and a fault made on purpose, but not the fault's message | Pass |
| Windows' start-up list | As before | Pass |

- A question reaches only an AI that the age allows, and none before the age is known. This is checked with a real
  `Teacher`, and holds also when somebody changes `settings.json` by hand.
- The log keeps no free text: of a fault its kind and place, never its message. The test asks questions, breaks drawings and
  lets providers repeat the question in their errors, and then looks for every word of it in the log.
- `StartWithWindows` changes only the setting. Windows' start-up list was compared before and after: unchanged.

## Not tested

- **Real clicks and keys.** No code may click or type here. That a click on Stop, Clear or the pill does not take the
  keyboard from the student's app was only asked for by a message to our own windows. The same goes for the icon's menu.
- Typing in a real app (Word, a browser) while the island changes; a real full-screen game or video.
- A second monitor, and moving between monitors with different scaling. There is one monitor.
- Windows' switch for animations turned off: the code for it runs in the pictures, but the switch itself was not touched.
- Narrator. Names and announcements exist, but nobody has listened to them.
- The first start with a real microphone, real keys and a real AI. All parts but the settings file are stand-ins until part B.
- "Delete everything" was tested on folders of its own, never on the owner's.
- High contrast themes, and Windows 10.
- No picture shows a message after a click gave it a text box. The microphone messages look the same, but a long message
  with its buttons below the text box was never seen.

## Decisions the plan did not settle

What was decided, why, and what it costs if it was wrong.

- tests can only compile Logic/** (net10.0, no WinUI) — anything worth testing goes into Logic — cost if wrong: none.
- Task 1: the window itself has no unit tests; the proof command `island` is written first and is its failing test, and the arithmetic (spring, places) lives in Logic with unit tests — windows cannot be tested without a screen — cost if wrong: none.
- Task 1: the island's window keeps one size and only its region and the pill inside change — resizing a WinUI window flickers and Windows sets a smallest size — cost if wrong: internal to IslandWindow.
- Task 1: the click on the text box is proven through the same code called over standard input, not with a click, because no code may click — a real click is for the owner — cost if wrong: a fault in the owner's round.
- Task 2: full screen leaves a line even while drawings exist; hover or click opens it, and open also shows the drawings' buttons — plan silent on both — cost if wrong: one case in IslandLogic.
- Task 2: while the teacher listens, thinks or answers, that shows, even if the island was open; asking closes it — plan silent — cost if wrong: order of cases.
- Task 2: problems with a button also get a Close button — otherwise a message the student will not act on stays at the top of the screen for ever — cost if wrong: one button.
- Task 2: MicrophoneBlocked gets the text box besides its button — spec section 7 says so, and Teacher asks for it — cost if wrong: one line.
- Task 2: an answer that draws before its first sentence says "Drawing" — there is no caption yet — cost if wrong: one text.
- Task 2: a text box offered after a microphone problem never takes the keyboard; the student clicks it. Unused it closes after 8 s — spec "never takes focus by itself" — cost if wrong: one more click.
- Task 2: texts come from an enum whose names are the keys of the resource file, for settings too — one test covers every text — cost if wrong: none.
- Task 3: the waveform of speaking without captions moves on its own, not by loudness, because no contract gives the loudness of the voice — cost if wrong: an event on ISpeaker later.
- Task 1: RectangleClip corners set per frame, sides animated by the compositor with our own spring in 16 ms steps (WinUI's spring is slower than its settings say).
- Task 4: secret name anthropic-api-key as in plan 1d; saved drawings = .sarv plus .png of the same name (or name-2.png); other files in Documents\Sarv stay.
- Task 1: way 1 is used. The program asks NVIDIA's driver for the screen's card only while WinUI starts (Graphics.cs), and takes that back after 5 frames, before the speech model is loaded — goal of 17.5 ms is missed otherwise (18.8) — undocumented variable; cost if a driver ignores it: 55 instead of 165 pictures a second, nothing else.
- Task 3: a message with buttons goes on one line when it fits, otherwise its buttons go below it on the right — plan silent — cost if wrong: one method in IslandFace.
- Task 3: in a full-screen app the line has no ink and needs no frames — plan says "a thin line" — cost if wrong: none.
- Task 4: one window class (BoardWindow) for settings and first start: slate with names in Kalam, the page being read underlined in the student's pen; controls are Windows' own and follow its theme — plan leaves the look open — cost if wrong: one XAML file.
- Task 4: the microphone's live level needs a click on "Try it" and goes off after 15 s, or it would record as soon as the page opens — cost if wrong: one more click.
- Task 4: who uses Sarv can be changed on the Learning page; Start with Windows is on the Shortcut page — neither has a place in the plan's table — cost if wrong: two lines in Pages.
- Task 5: how far the first start came is kept in first-start.txt beside the settings, because SarvSettings has no place for it — cost if wrong: some cards come again.
- Task 5: TutorGate stands before every AI and lets nothing through that the age does not allow, also when settings.json was changed by hand; the student then sees "Your AI isn't connected" — cost if wrong: one class.
- Task 5: while the keys are tried out in the first start nothing goes to an AI — a try would send a picture of the screen — cost if wrong: one flag.
- Task 5: the log keeps no free text at all: of a fault its kind and place, never its message — cost if wrong: harder to find a fault.
- Task 5: a held settings file is told by Windows' own message window with Try again and Cancel — it works before any of our windows exist — cost if wrong: look only.
- Task 5: Save on the island does nothing in part A — SavedDrawing.FromAsync comes with part B (task 6) — cost if wrong: none, the branch is not shipped.
- Task 5: a normal start uses the real settings file and stand-ins for everything else until part B — cost if wrong: none.
- "Open" on the icon and a second start take the keyboard like a click on the pill: it is the student's own act, and the only way without a mouse — cost if wrong: their window loses the keyboard until they press Esc.
- Ten of the review's minor points were fixed with the important ones, because they told the student something untrue, broke the plan's word, or were one line in code that was being changed anyway — cost if wrong: more change than was asked for.

What the reviewer set aside, and what holds:

- Pause does not show on the island and does not stop typed questions: a typed question is the student's own act, and the
  icon shows the pause — cost if wrong: one more state on the island.
- "Your AI isn't connected" offers no Retry after connecting: the plan's table has only Connect; the student asks again —
  cost if wrong: one button.
- The talk key works on the other cards of the first start once the age is known: the plan forbids it only before that —
  cost if wrong: one flag.
- The line in a full-screen app opens when the pointer rests on it: stays as decided above — cost if wrong: one case.
- Whether a minimised settings window comes back when it is asked for again was not tried — cost if wrong: one line.
- Save, the entry in Windows' start-up list, getting the speech model, and letting the AI forget its conversation on
  "Delete everything" belong to part B; a PIN or a parent's proof to stage 5.
- Real clicks, real apps, a second monitor, Narrator and the look need a person; see "Not tested" and "For the owner".

## For part B

Part B is done; its results are in [stage-1.md](stage-1.md). What follows is what it started from.

- `Parts.StandIns` is the one place to replace. `SarvApp.Do` has an empty case for Save.
- Load the speech model only after the island is on the screen (`Graphics.LetTheDriverChooseAgainOnceDrawn`), or it ends up
  on the slow graphics card. The proof checks this (`speech-card`).
- `AppLog` keeps the fixed words before the first ": " of what the core and other parts write to `Trace`. Nobody may put
  text of the student's before that colon. The AI branch does: `Tutor.cs` writes "A line of an answer was skipped, because
  {Reason}: …", and the reason can hold a word of the answer.
- `ScreenTurn` (not mine to change) quietly uses a file of its own when `SARV_MODELS` is missing. In `Shared`, replace
  `?? Path.GetTempPath()` with `?? throw new InvalidOperationException("Run . .\\tools\\dev.ps1 first: without SARV_MODELS the screen turn is not shared.")`.
- `TalkKey` should say nothing while paused; the icon sets `Paused`.

## For the owner

Later, in one sitting with the real parts:

1. Click the pill, type a question, press Enter, press Esc. Does your app get the keyboard back?
2. Type in Word or a browser while the island changes: no letter may get lost.
3. Click Stop and Clear while you work in another app. That app must keep the keyboard.
4. Use browser tabs right beside the pill.
5. Watch a video in full screen: only a thin line may be left at the top.
6. Is the movement calm enough? Is the pill in the way?
7. Do you like the look: a dark slate, words like chalk, your pen's colour as the only colour, handwritten titles?
8. The icon beside the clock: Open, Pause, Quit.
