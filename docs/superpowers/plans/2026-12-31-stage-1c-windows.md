# Stage 1c: Keys, Capture and Speech Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Also use superpowers:test-driven-development, superpowers:systematic-debugging and superpowers:verification-before-completion.

**Goal:** Real Windows parts behind the stage 1 contracts: the talk key, microphone, speech in and out, the screen picture without Sarv or passwords in it, window tracking, element lookup and safe key storage.

**Architecture:** Every part is one class in `Sarv.Windows` that implements a contract from `Sarv.Core`. The deciding logic of each is separate from the Windows calls, so it is tested with fed-in events; no test presses a real key.

**Tech Stack:** CsWin32, NAudio.Wasapi 3.4.0, Whisper.net, Windows.Media.SpeechSynthesis, UI Automation through COM, Windows Credential Manager.

**Spec:** `docs/superpowers/specs/2026-12-31-sarv-teaching-app-design.md` sections 4.1, 4.2, 5.3, 5.6. **Read first:** `2026-12-31-stage-1a-shared.md` (Global Constraints and Calls hold here), `docs/superpowers/results/stage-0.md`.

**Owns:** `src/Sarv.Windows`, `tests/Sarv.Windows.Tests`, `proof/Sarv.Proof/Commands/WindowsCommands.cs` and new proof files beside it. **Branch:** `stage-1-windows`.

**Out of scope:** the Copilot key itself (needs the signed package of stage 5; `TalkKeyEvent.Tapped` stays unused), OpenAI voices.

## Review Focus

1. Ctrl+Alt is held and Windows swallows the key-up, as when Ctrl+Alt+Del, the lock screen or an elevated window takes over: the app must not stay "listening". (Task 1)
2. A Bluetooth headset or USB microphone is unplugged during a sentence. (Task 2)
3. A sentence mixes both languages with formulas, such as "H₂O में दो hydrogen होते हैं". (Task 4)
4. A browser takes seconds to answer UI Automation, or never does: the answer is not held up. (Tasks 5, 6)
5. A password field that was scrolled partly out of view, or sits in a browser page. (Task 5)

---

### Task 1: The talk key

**Files:** Create `src/Sarv.Windows/Keys/TalkKeyLogic.cs`, `TalkKey.cs`; `tests/Sarv.Windows.Tests/TalkKeyLogicTests.cs`.

**Produces:** `public sealed class TalkKey : ITalkKey`; `internal sealed class TalkKeyLogic(TimeProvider time)` with `void Key(ushort virtualKey, bool down, bool extended, bool injected)` and `event Action<TalkKeyEvent>`.

A low-level keyboard hook on its own thread with a message loop only copies the event into a queue and always calls the next hook. It never blocks a key.

- [ ] **Step 1: Failing tests** (times on a manual clock)
  - `Held_200_ms_starts_and_letting_go_releases`: Pressed at 0, Started at 200, Released when either key goes up.
  - `Let_go_before_200_ms_is_nothing`: Pressed, Cancelled.
  - `Another_key_cancels` before and after Started, and nothing more comes until both keys are up.
  - `AltGr_never_starts`: right Alt, which arrives as left Ctrl plus extended Alt; and left Ctrl held with a real right Alt.
  - `Right_Ctrl_with_left_Alt_works`. `Repeats_of_a_held_key_change_nothing`.
  - `A_missed_key_up_is_noticed`: while held, `GetAsyncKeyState` (behind a delegate) is asked every 100 ms; both up for two checks → Released if Started, else Cancelled.
  - `Paused_gives_no_events`. `Changing_the_shortcut_while_held_cancels`. `Escape_only_while_watched`. `Injected_keys_are_ignored`.
- [ ] **Step 2–4:** FAIL, implement, PASS with `dotnet test tests/Sarv.Windows.Tests -c Release --filter TalkKey`.
- [ ] **Step 5:** Proof command `keys` prints each event for 60 s, for the owner later. Measure in it that the hook returns in under 1 ms at the 99th percentile. Commit `feat: hold Ctrl+Alt to talk`.

### Task 2: Microphone

**Files:** Create `src/Sarv.Windows/Sound/Microphone.cs`, `Recording.cs`, `SoundLevel.cs`; tests `RecordingTests.cs`. Start from `RecordOne` in `proof/Sarv.Proof/SpeechProof.cs`.

**Produces:** `public sealed class Microphone : IMicrophone`.

- [ ] **Step 1: Failing tests** against a stand-in capture device: `Sound_comes_back_as_16_kHz_mono`; `Stopping_keeps_the_last_buffer` (the final 100 ms are there); `Level_is_0_for_silence_and_near_1_for_loud` (RMS on a -50 to 0 dB scale), about 30 a second; `A_device_that_vanishes_ends_the_recording_with_what_was_heard`; `Disposing_without_stopping_turns_the_microphone_off`; `Recording_ends_by_itself_after_2_minutes`; HRESULTs map to problems: `0x80070490` → NoneConnected, `0x80070005` → BlockedByWindows, `0x8889000A` → InUse.
- [ ] **Step 2–4:** FAIL, implement, PASS.
- [ ] **Step 5:** Proof command `microphone` (takes the turn): opens and closes the default microphone 10 times, prints only the time to the first buffer, and keeps no sound. Goal: median 150 ms or less. Commit `feat: microphone`.

### Task 3: Speech model that comes and goes

**Files:** Create `src/Sarv.Windows/Sound/SpeechModelHost.cs`; tests `SpeechModelHostTests.cs`. Modify `WhisperRecognizer.cs` (allow only English and Hindi).

**Produces:** `public sealed class SpeechModelHost(Func<SpeechModel, string?> findFile, ISettingsStore settings, TimeProvider time) : ISpeechRecognizer`, plus `bool IsMissing`. A missing file throws `SpeechModelMissingException`.

- [ ] Failing tests with a stand-in recognizer: `Loaded_once_for_many_warm_ups`; `Released_after_10_idle_minutes_and_loaded_again`; `Never_released_during_a_transcription`; `Another_model_in_settings_is_used_from_the_next_sentence`; `A_language_other_than_English_or_Hindi_is_read_again_as_the_more_likely_of_the_two`.
- [ ] Implement, PASS. Run stage 0's `speech` command: the large model's five results are as in `stage-0.md`, 800 ms or less each on the graphics card. Commit `feat: speech model loads on demand`.

### Task 4: Speaking

**Files:** Create `src/Sarv.Windows/Sound/Speaker.cs`, `VoiceChoice.cs`, `SpokenText.cs`; tests `VoiceChoiceTests.cs`, `SpokenTextTests.cs`, `SpeakerTests.cs`.

**Produces:** `public sealed class Speaker : ISpeaker`. The voice is `SpeechSynthesizer`; sound is played through NAudio so that it can stop at once.

Voice rule: the chosen voice for the language, else the best installed one. For Hindi: `hi-IN`. For English: `en-IN`, then any `en`. A sentence is Hindi if at least one word is in Devanagari; the Hindi voice then reads all of it. `CanSpeak` is false for text with Devanagari when no `hi` voice is installed. **This PC has none today** (only English ones: Heera, Ravi, David, Mark, Zira).

- [ ] **Step 1: Failing tests:** the voice rule, one test per line above; `SpokenText.For` turns signs into words the voice can read, in the sentence's language: `H₂O` → "H 2 O", `x²` → "x squared" / "x का वर्ग", `→` → "gives" / "से", `°C` → "degrees Celsius" / "डिग्री सेल्सियस"; other text unchanged; `Cancelling_is_silent_within_50_ms` (against a stand-in output); `Started_comes_when_sound_begins`; `The_output_device_changing_goes_on_with_the_new_one`.
- [ ] **Step 2–4:** FAIL, implement, PASS.
- [ ] **Step 5:** Proof command `speak` (takes the turn): prepares ten sentences and prints the preparation time, playing only one short one. Goal: 200 ms or less each. Commit `feat: speaking with Windows' own voices`.

### Task 5: The screen picture

**Files:** Create `src/Sarv.Windows/Seeing/ScreenReader.cs`, `PasswordFields.cs`, `Blackout.cs`; tests `ScreenReaderTests.cs`, `BlackoutTests.cs`.

**Consumes:** `ScreenCapture`, `ICaptureExcludable`.

**Produces:** `public sealed class ScreenReader(Func<ICaptureExcludable?> drawings, Func<MonitorInfo, IFrameSource> open, IWindowTracker windows, TimeProvider time) : IScreenReader`.

- `Prepare` opens the capture on the monitor under the pointer, on another thread. It closes 10 s after the last `Prepare` or `TakeAsync`.
- `CaptureWithout` must now say when no picture newer than the hiding came. That is normal when no ink was in sight, so it is no failure by itself. The second try closes and opens the capture again while the drawings are still left out, and uses its first picture, which is always new. Only if that fails too, throw `ScreenUnavailableException` rather than return a picture that may show drawings (stage 0, review finding 8). The present `CaptureWithout(drawings, monitor)` keeps working for the stage 0 proofs.
- `Windows` comes from `IWindowTracker.All()`, read right after the picture was taken. The reader gets the tracker in its constructor.
- `Grey` and the small PNG are made before `TakeAsync` returns; `FullPng` is made afterwards in the background.
- Password fields: the focused element and every element with `IsPassword` in the windows visible on that monitor, found through UI Automation in at most 300 ms, started at `Prepare` and refreshed at `TakeAsync`. Each is painted black in both the small and the full picture, 4 px larger on every side. If the search does not finish, the focused element alone is still checked; if even that fails, the picture is used and the log says so.

- [ ] **Step 1: Failing tests:** `A_password_field_is_black_in_both_pictures` (at 100% and 150% scaling, on a monitor at negative positions); `A_field_partly_outside_is_clipped`; `A_slow_search_does_not_hold_up_the_picture` (search never ends → picture within 400 ms); `It_closes_after_10_s`; `A_picture_that_may_show_drawings_is_never_returned`; `A_still_screen_with_no_visible_ink_still_gives_a_picture`; `A_screen_that_stalls_past_the_wait_is_taken_again` (**seen on 2026-12-31:** 1 of 100 captures over a moving picture showed ink; that capture run had one of 62 ms, longer than the 50 ms wait, after which the old picture is returned); `The_full_picture_does_not_hold_up_TakeAsync`; `The_small_picture_is_1568_on_its_long_edge`; `The_window_places_are_those_of_the_picture`.
- [ ] **Step 2–4:** FAIL, implement, PASS.
- [ ] **Step 5:** Proof command `picture` (takes the turn): a test window of our own with a real password box, on a full-screen test page; checks in memory that the box is black and that a drawing is not visible, 20 times. Goal: 20 of 20, `TakeAsync` 150 ms or less after a `Prepare` 300 ms earlier. Then `capture` five times over a moving picture: 500 of 500 without ink. Nothing is saved. Commit `feat: the screen picture, without passwords or drawings`.

### Task 6: Windows and the things in them

**Files:** Create `src/Sarv.Windows/Seeing/WindowTracker.cs`, `WindowOrder.cs`, `ElementFinder.cs`, `NameMatch.cs`; tests `WindowOrderTests.cs`, `NameMatchTests.cs`, `WindowTrackerTests.cs`.

**Produces:** `public sealed class WindowTracker : IWindowTracker` (`SetWinEventHook` out of context for move, order, minimise, show, hide, destroy, cloak; bounds from `DWMWA_EXTENDED_FRAME_BOUNDS`); `public sealed class ElementFinder : IElementFinder`.

- `WindowOrder` is pure: from a list of windows, top first, it computes `All`, `WindowAt` and `VisibleShare`. Windows of our own process, click-through (`WS_EX_TRANSPARENT`) and cloaked ones do not count.
- `NameMatch`: ignores case, `&`, a trailing `…`, and the words "button", "menu", "icon", "tab", "link", "box", "field" in the AI's name. Exact match wins over starts-with; nearest to `near` wins among equals; an area over 60% of its window never matches.
- Element search runs on its own thread, one at a time, only in the window at the centre of `near`, and is dropped after 150 ms.

- [ ] **Step 1: Failing tests:** `VisibleShare` for a window covered half, fully, and by two overlapping ones; ours and click-through ones ignored; each `NameMatch` rule; `WindowTrackerTests` with two test windows of our own, moved by `SetWindowPos`: `Changed` within 50 ms, the right bounds, null after closing.
- [ ] **Step 2–4:** FAIL, implement, PASS. **Step 5:** Commit `feat: window tracking and element lookup`.

### Task 7: Secrets, and starting with Windows

**Files:** Create `src/Sarv.Windows/CredentialStore.cs`, `StartWithWindows.cs`; tests.

**Produces:** `public sealed class CredentialStore(string prefix = "Sarv/") : ISecretStore`; `public static class StartWithWindows { static bool IsOn { get; } static void Set(bool on); }` (current user's Run key).

- [ ] Failing tests with prefix `Sarv.Tests/`: write, read, overwrite, delete, missing → null; cleaned up afterwards, also when a test fails. `A_secret_is_not_in_any_exception_text`. `StartWithWindows` is tested against a stand-in for the registry only: do not change the owner's start-up list.
- [ ] Implement, PASS, commit `feat: keys are kept in Windows Credential Manager`.

### Task 8: Results

- [ ] Run all tests of `Sarv.Windows.Tests` and every proof command above. Write `docs/superpowers/results/stage-1c.md`. "For the owner": real keys (hold, tap, Ctrl+Alt+another key, AltGr, Esc), their microphone, how the voices sound, and installing a Hindi voice (Windows Settings > Time & language > Speech > Manage voices > Add voices > Hindi). Commit.
