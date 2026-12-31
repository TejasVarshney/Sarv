# Stage 1e: Island, Settings and Joining Up Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Also use frontend-design, microinteractions and ui-animation (tasks 2 to 5), superpowers:test-driven-development and superpowers:verification-before-completion.

**Goal:** The app a student uses: a small island at the top of the screen, settings, first start, and (part B) all real parts joined so that holding Ctrl+Alt gives a spoken, drawn answer.

**Architecture:** Part A builds the shell against `Sarv.Fakes`, at the same time as the other sessions. All decisions about what to show live in `src/Sarv.Shell/Logic` without WinUI, so they are tested. Part B replaces the fakes once 1b, 1c and 1d are on `main`.

**Tech Stack:** WinUI 3 (Windows App SDK 2.7.2), CsWin32.

**Spec:** `docs/superpowers/specs/2026-12-31-sarv-teaching-app-design.md` sections 4.1, 4.2, 4.8, 4.9, 6, 7, 8. **Read first:** `2026-12-31-stage-1a-shared.md` (Global Constraints and Calls hold here), `docs/superpowers/results/stage-0.md`.

**Owns:** `src/Sarv.Shell`, `tests/Sarv.Shell.Tests`, `proof/Sarv.Proof/Commands/IslandCommands.cs`. In part B also whatever joining needs, except `src/Sarv.Core`. **Branches:** `stage-1-island`, then `stage-1-joined`.

**Out of scope:** Board and Boards buttons, models, quizzes, exam settings, PIN, installer, Copilot key set-up (settings show it as "comes later").

## Review Focus

1. The student types in Word while the island grows, shrinks and changes text: not one letter is lost, and the title bar of their window never turns grey. (Task 1)
2. The island sits over a browser's tabs: everything beside the pill can be clicked. (Task 1)
3. A full-screen video or game: the island shrinks to a line and does not make the game leave full screen. (Task 3)
4. A long Hindi caption at 200% scaling on a small screen. (Task 2)
5. Two copies of the app are started. (Task 5)

---

## Part A: at the same time as 1b, 1c and 1d

### Task 1: Prove the island's window

The design warns that WinUI windows and see-through, never-focused ones do not combine cleanly. Prove it before building on it.

**Files:** Create `src/Sarv.Shell/Island/IslandWindow.xaml(.cs)`, `src/Sarv.Shell/NativeMethods.txt`; commands in `IslandCommands.cs`. Set `<AssemblyName>Sarv</AssemblyName>` in the shell's project, so the program is `Sarv.exe`.

**Tried in this order; the first that passes is used:**
1. A borderless WinUI window with a transparent backdrop, `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`, its window region cut to the pill on every size change.
2. A plain Win32 window holding the pill through `DesktopWindowXamlSource`.
3. A plain Win32 window drawn with Direct2D like `ClearButton`; WinUI then serves only the text box and settings.

- [ ] Proof command `island` (takes the turn). The proof app cannot host WinUI, so it starts `Sarv.exe --test-island`, which obeys lines on standard input (`size`, `text`, `state`) and prints its window handle. The island is always left out of captures, so `--test-island --visible-to-capture` turns that off for the edge check and for `island --pictures`; no other switch or setting can. Measured on the real PC with a test window of our own that has the focus:

| Check | Goal |
|---|---|
| Foreground window and focus while the island shows, resizes 50 times and changes text | Unchanged, every time |
| `WindowFromPoint` at 12 points round the pill, 2 px outside its edge | The test window, 12 of 12 |
| Edge of the pill | Smooth, no black or white fringe on light and dark: look at the picture |
| Size changes | 95% of frame gaps within 17.5 ms, and no moment in which the content is outside the shape |
| Windows' full-screen state (`SHQueryUserNotificationState`) | Unchanged |
| Left out of captures at all times | Yes |
| Click on the island's text box | Focus goes there; closing it gives focus back to the window that had it |

- [ ] Write the result and the choice into `docs/superpowers/results/stage-1e.md`. If all three fail, stop and tell the main session. Commit `feat: prove the island window`.

### Task 2: What the island shows

**Files:** Create `src/Sarv.Shell/Logic/IslandLogic.cs`, `IslandView.cs`, `Texts.cs`; `tests/Sarv.Shell.Tests/IslandLogicTests.cs`; `src/Sarv.Shell/Strings/en-US/Resources.resw`.

**Consumes:** `TeacherView`, `IDrawingStage.HasDrawings`, `Hidden`.

**Produces:** `IslandView Show(TeacherView teacher, bool hasDrawings, bool hidden, bool open, bool fullScreen, SarvSettings settings)`: a pure function giving shape, text, buttons.

| State | Shows |
|---|---|
| Idle, nothing drawn | a small dot pill |
| Idle, drawings | Clear, Undo, Hide or Show, Save |
| Listening | live waveform and "Listening" |
| Thinking / StillThinking | "Thinking" / "Still thinking", and Stop |
| Answering | the caption (two lines at most, then it moves along evenly over `Caption.Length`), Stop, and Clear |
| Open by click or hover for 300 ms | "Ask anything…" box, Settings |
| Problem | the message, and Retry, Continue, or the button to the right setting |
| Full screen | a thin line until the key is held |

Messages, exact: NothingHeard "I didn't catch that"; AiNotConnected and AiSignedOut "Your AI isn't connected" + Connect; Offline "No internet connection" + Retry; UsageLimit the provider's message + "Switch AI"; Refused "The AI won't answer this one"; CutShort "The answer stopped halfway" + Continue; NothingUsable "That answer didn't come out right" + Retry; TooSlow "This is taking too long" + Retry; NoMicrophone "No microphone found" + the text box; MicrophoneInUse "Another app is using the microphone" + the text box; MicrophoneBlocked "Windows is blocking the microphone" + "How to allow it"; SpeechModelMissing "Speech isn't set up yet" + Set up; ScreenUnavailable "I can't see the screen right now" + Retry; Unknown "Something went wrong" + Retry, with the detail behind "More".

- [ ] Failing tests: one per row and message; `Problems_go_away_after_8_s_unless_they_have_a_button`; `Every_text_is_in_the_resource_file`; `Captions_off_shows_the_waveform_of_speaking_instead`; `A_sentence_without_sound_is_always_shown` (`Caption.IsSpoken` is false, also with captions off). Implement, PASS with `dotnet test tests/Sarv.Shell.Tests -c Release`. Commit `feat: what the island shows`.

### Task 3: How the island looks and moves

**Files:** `src/Sarv.Shell/Island/*.xaml(.cs)`, `src/Sarv.Shell/Theme.xaml`.

- One dark pill, 12 px below the top edge, centred. Idle 44x12; content height 40; widest `min(560, monitor width − 48)` before text wraps. All sizes in scaled units.
- Size changes run on one spring (about 350 ms, no visible overshoot); content crosses over in 120 ms. With Windows' animation setting off, changes are immediate.
- The waveform follows `Teacher.Level` with a rise of 40 ms and a fall of 160 ms.
- It moves to the monitor with the pointer when idle, never while listening or answering.
- Keyboard and Narrator: once opened by click, Tab reaches everything, Esc closes; each button has a name; state changes are announced politely.
- Demo mode (`Sarv.exe --demo`) runs a real `Teacher` on `Sarv.Fakes`, going through every state every 3 s.

- [ ] Build it with frontend-design and ui-animation. Proof command `island --pictures` saves one picture per state, on light and dark backgrounds, at 100%, 125% and 200%, in English and Hindi, of our own test window only. Look at every picture. Commit `feat: the island`.

### Task 4: Settings

**Files:** `src/Sarv.Shell/Settings/*.xaml(.cs)`, `src/Sarv.Shell/Logic/SettingsLogic.cs`, tests.

One window, six pages as in spec section 4.9, with what exists in stage 1:

| Page | Contents |
|---|---|
| AI | Connections allowed for the age, each with its state from `CheckAsync`; model; Test button (`TestAsync`: works, draws well, time); key box for the Anthropic API that never shows a stored key; sign-in help as text, never a sign-in of our own |
| Learning | Level, answer language |
| Voice | Microphone with a live level, exact or fast speech model with size, English and Hindi voice, speed, mute, captions; when there is no Hindi voice, how to add one, with a button that opens Windows' page |
| Shortcut | Three choices; Copilot key "comes later" |
| Look | Pen colour (6 colours that show on light and dark) |
| Privacy | What is sent and to whom for the chosen AI; the saved files' folder; "Delete everything" with a second question |

The AI page uses `IAiChecks` from Core, with `FakeAiChecks` until part B.

- [ ] Failing tests: `Only_allowed_connections_are_offered` per age band; `Changing_the_age_to_one_that_forbids_the_AI_picks_the_first_allowed_with_its_normal_model`; `A_stored_key_is_never_given_to_the_page`; `Delete_everything_removes_settings_keys_and_private_files_but_asks_about_saved_drawings`; `Each_change_is_saved_at_once`. Implement, PASS, look at pictures of each page. Commit `feat: settings`.

### Task 5: Start, first start and the icon

**Files:** `App.xaml.cs`, `src/Sarv.Shell/FirstStart/*`, `TrayIcon.cs`, `SingleCopy.cs`, `Logic/FirstStartLogic.cs`, tests.

- First start asks, one card at a time: age band ("Who will use Sarv?"; under 18 says an adult should set it up), level, AI (with its state), microphone and shortcut try-out. It can be left and continued. Then `StartWithWindows` is on, and the last card says so with a switch.
- The icon offers Open, Pause and Quit. Paused shows in the icon and stops the key.
- If `SettingsFile` throws because another program holds the file, say so and offer to try again. Do not start with defaults.
- A second copy tells the first to open the island, and ends.
- The app writes a log of times and failures, without questions, answers, pictures or keys: `%LOCALAPPDATA%\Sarv\log.txt`, 1 MB at most.

- [ ] Failing tests for `FirstStartLogic` (order, resuming, `NotAsked` means no question reaches an AI) and the log (`A_question_never_reaches_the_log`). Implement, PASS. Remove nothing from the owner's start-up list and add nothing in part A. Commit `feat: first start and tray icon`.
- [ ] Update `stage-1e.md`, commit, and end the turn. Part B starts when the main session says that 1b, 1c and 1d are on `main`.

---

## Part B: joining up, after 1b, 1c and 1d are on `main`

### Task 6: Real parts

**Files:** Create `src/Sarv.Shell/Parts.cs` (the one place where everything is made and disposed), `Saving.cs`. Remove the `Sarv.Fakes` reference from the shell (demo mode moves to the proof app). Delete `ClearButton` and its uses. The stage 0 proof files may be changed or removed from here on; keep `overlay`, `capture`, `scroll --self-test` and `speech` working.

- [ ] Branch `stage-1-joined` from `main`, bring in `stage-1-island`, run every test project: PASS.
- [ ] `Parts` makes: `TalkKey`, `Microphone`, `SpeechModelHost`, `ScreenReader`, `ElementFinder`, `Speaker`, `WindowTracker`, `DrawingStage`, `Tutor` with the three connections, `CredentialStore`, `SettingsFile`, `Teacher`. The start-up shows the island within 1 s and prepares the rest behind it.
- [ ] `Saving`: `SavedDrawing.FromAsync`, written to `Documents\Sarv\<date> <time>.sarv` and `.png`(s) with the drawings on them, through a temporary name. Says "Saved" with "Show in folder". Failing test first: `A_full_disk_says_so_and_leaves_no_half_file`.
- [ ] Speech model files: found in the app's private folder, or `SARV_MODELS` while developing. Settings offer the download with its size and check the SHA-256 from `tools/models.ps1`. **Do not start a download here; the files are already in `.tools\models`.**
- [ ] Commit `feat: everything joined`.

### Task 7: Measure it all

- [ ] Proof command `whole` (takes the turn; nothing else running): stage 0's `ask` with the real `Teacher`, `DrawingStage`, `ScreenReader`, `Speaker` and `Tutor`, over our full-screen test picture. It checks that the whole screen shows our picture before anything is sent, as `AskProof.IsOurPicture` does. Five recorded questions, run twice.

| Check | Goal |
|---|---|
| Key released → first line | 2.5 s or less in 4 of 5 |
| First line → first sound | 300 ms or less |
| Say and draw together | each drawing begins within 300 ms of its sentence |
| Circles on the right part | 90% |
| Page scrolled while the AI is thinking, 5 questions | every drawing on the right spot or faint, none clear on a wrong one |
| Second question during an answer | old sound silent within 100 ms |
| Memory with the board closed, without speech model and AI | under 250 MB |
| Idle for 60 s, nothing drawn | under 0.5% of one core; no capture open |

- [ ] If the first goal is missed, find the slowest step from the log before changing anything (superpowers:systematic-debugging). Commit.

### Task 8: The owner's round

- [ ] Collect "For the owner" from all four results files into `tools/owner-check-stage-1.ps1`, in the style of `tools/owner-check.ps1`: one sitting of 20 minutes at most. It includes typing in another app while the island changes, real keys, AltGr, Esc, saving, a moved and a minimised window, a page scrolled, two monitors if there are any, sleep and wake, and five free questions about something harmless on their own screen, with a clear note that this picture goes to their chosen AI.
- [ ] Tell the main session that it is ready. After the owner's answers: fix failures, write them down as they are, run all tests and `whole` again, and have a fresh reviewer read the whole branch.
- [ ] Write `docs/superpowers/results/stage-1.md`: results, what is not tested, what stage 2 must do differently. Commit.
