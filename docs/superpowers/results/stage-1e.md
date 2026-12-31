# Stage 1e results

Measured on 2026-12-31 on the owner's laptop: Windows 11, 1920x1200 at 125% and 165 Hz, Intel graphics driving the screen,
plus an RTX 5050. Numbers are as measured, failures included.

## The island's window

**Way 1 is used:** a WinUI window without a frame, see-through, cut to the pill. Ways 2 and 3 were not needed.

| Check (`Sarv.Proof island`) | Goal | Measured | Result |
|---|---|---|---|
| Focus during 50 changes of size and text | Unchanged, every time | Unchanged at 300 of 300 looks; the test window counted no loss of the front or the keyboard | Pass |
| 12 points 2 px outside the pill | The test window, 12 of 12 | 60 of 60, for five shapes | Pass |
| The same while the pill moves (added) | Free again within 100 ms | 54 ms at most | Pass |
| A click on the pill does not bring it to the front (added) | Yes | Asked by a message: yes. No real click was made | Pass |
| Edge of the pill | Smooth, no fringe on light and dark | Looked at, enlarged 8 times: smooth on both | Pass |
| Size changes on the screen | 95% of gaps within 17.5 ms | 7.6 ms; median 6.0, longest 12.9 (an earlier run: 6.6, 6.1, 8.2) | Pass |
| Content outside the shape during changes | Never | 0 of 318 pictures | Pass |
| Nothing but the pill to be seen (added) | Nothing | 5 of 5 shapes | Pass |
| Windows' full-screen state | Unchanged | Unchanged | Pass |
| Left out of captures at all times | Yes | In 0 of 161 pictures, taken while it changed size | Pass |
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
- `Sarv.Proof island --pictures` saves every state (33) on light and dark at 100%, 125% and 200%. All of them were looked at.
  The first round showed the names of texts instead of texts, buttons cut to their first letters, lines at two different
  heights, a dot too low, and opened details that slid up. All of that is fixed.
- `Sarv.Proof island --demo` leads the app with a real `Teacher` on stand-ins through the same steps as `Sarv.exe --demo`:

| Check | Measured | Result |
|---|---|---|
| Every state shows when it should | 25 of 25 | Pass |
| The app in front keeps the front and the keyboard during them | 0 losses | Pass |
| Full-screen app | A line of 100x5 px at the very top; grows while the student talks, then a line again; the app stays in front and Windows' full-screen state is the same | Pass |
| Tab and Esc (as messages to our own window) | Text box, Settings, text box; Esc closes and gives the keyboard back | Pass |
| Nothing going on, goal below 1% of one core | Last run 0.31%, and 0.00% early in the same run | Pass, but see below |
| Memory of its own | 75 to 89 MB, without the speech model | Goal 250 |

The idle load was not steady between runs: 0.78, 0.78, 0.78, 2.18, 0.62 and 1.56%, before the last run. Three of those
ran beside another session's checks. The run with 1.56% did not, and failed the goal. The cause was not found; nothing in
the island draws or counts while it is a dot, apart from a look at the pointer twice a second. Measure it again in part B.

**Faults this found**

- Every announcement for screen readers ended the app: a WinUI `UserControl` gives them nothing to hold on to unless it says so.
- WinUI ends the whole program when anything queued to its thread meets a fault, without asking the app first. Everything
  the app queues now goes through `Safely`, which logs the fault and goes on. **Part B must do the same** for what the real
  parts queue.
- The check that keeps the owner's screen out of pictures missed the 8 invisible pixels that Windows counts as part of a
  window with a frame. Text from another session's test page was visible there. Those pictures were deleted, only the
  visible part is saved now, and what lies round it must be ours too. Pictures of the island itself were not affected.

- Some of my checks ran beside those of the drawing session at first, because the program was started without `tools/dev.ps1`,
  which tells it where the shared turn is. Those results are not used here, and that session was told. `ScreenTurn` should
  refuse to start instead of quietly using a file of its own.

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

## For part B

- `Parts.StandIns` is the one place to replace. `SarvApp.Do` has an empty case for Save.
- Load the speech model only after the island is on the screen (`Graphics.LetTheDriverChooseAgainOnceDrawn`), or it ends up
  on the slow graphics card. The proof checks this (`speech-card`).
- `AppLog` keeps the fixed words before the first ": " of what the core and other parts write to `Trace`. Nobody may put
  text of the student's before that colon.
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
