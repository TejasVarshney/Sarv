# Stage 1a: Shared Base Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Commit every contract, fake, package and test project that the four parallel stage 1 sessions share, and the teaching flow that joins them, so no two sessions ever edit the same file.

**Architecture:** All contracts and the `Teacher` (the state machine from key press to finished answer) live in `Sarv.Core` and have no Windows code. Each contract has a fake in `Sarv.Fakes`, so the teaching flow is tested in full before any real part exists, and the island can be built against it.

**Tech Stack:** .NET 10, C#, xUnit v3. New package: `Anthropic` 13.25.0 (referenced only by `Sarv.AI`).

**Spec:** `docs/superpowers/specs/2026-12-31-sarv-teaching-app-design.md`. Read with it: `docs/superpowers/results/stage-0.md`, `docs/superpowers/results/stage-0-decisions.md`, `docs/script-format.md`.

**Who:** the main session, on `main`, before any other stage 1 session starts.

**The other stage 1 plans:** 1b drawing, 1c Windows, 1d AI, 1e island and joining up. They run at the same time, except 1e part B, which runs last.

## Global Constraints

These hold for **every** stage 1 plan. The other plans refer here instead of repeating them.

*Product*

- Drawings are removed only by the student. "The AI has no clear command."
- The screen reaches an AI only when the student uses the key or sends a typed question. Pictures used for following a page are never saved or sent. A picture reaches the disk only through Save.
- "It never takes focus by itself", and nothing Sarv shows blocks a click outside its own visible shape.
- English and Hindi both work wherever text appears, also mixed in one sentence.
- Names, email addresses and ages are never sent to an AI. The level is.
- Claude Code and Codex run unmodified, tools off, in an empty folder. Their sign-in is never read, stored or changed.
- Stage 1 has no board, models, quizzes, Ollama, OpenAI API or custom address. The AI is not told about commands for them.

*Code*

- C# on .NET 10. `Sarv.Core`, `Sarv.AI` and `Sarv.Fakes` target `net10.0`; Windows projects target `$(WindowsTargetFramework)`. Project references follow spec section 5.
- Every wait has a time limit, and every contract method that takes a `CancellationToken` honours it.
- Only the main session changes `src/Sarv.Core`, `src/Sarv.Fakes`, `Directory.*.props`, `Sarv.slnx`, `docs/script-format.md` and `tools/`. Another session that needs a change there says exactly what and why in a message to the main session, and goes on with something else.
- Nobody edits the stage 0 proof files (`AskProof`, `CaptureProof`, `CircleProof`, `DrawProof`, `OverlayProof`, `ScrollProof`, `SpeechProof` and their helpers) before 1e part B. A public member they use keeps working, as an overload if it has to change, so that the whole solution builds on every branch.
- No package beyond those in `Directory.Packages.props`. No downloads, installs or Windows setting changes.

*Working on the owner's PC*

- Tools, packages, models and build output stay on E:. Build and test in Release only, so that one worktree stays near 1.2 GB. E: has about 12 GB free.
- Run every `dotnet` command in PowerShell after `. .\tools\dev.ps1`. In a worktree, build only the projects the plan names; never run two builds at once.
- Anything that shows a window, captures the screen, or plays or records sound takes the shared turn first (task 6) and holds it for about a minute at most.
- Never move the pointer, press keys, click or type on the PC from code. Send window messages to our own test windows instead.
- Never send the owner's real screen to an AI. Live AI checks use pictures the proof app draws.
- Never ask for, read or type a password or API key.
- Do not ask the owner for checks during 1b to 1e part A. Write what a person must judge under "For the owner" in the results file. They are done once, in 1e part B.

*Git*

- One branch per session, cut from `main` after this plan has landed. Never merge or push. End commit messages with `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`.
- Each session ends with `docs/superpowers/results/stage-1<letter>.md`: what passed with numbers, what failed, what was not tested, decisions the plan did not settle, and "For the owner".

*Where to find things, now that 1a is built*

- The contracts are the code in `src/Sarv.Core`, not the listings below. They differ in small ways: `IDrawingStage.End` and `Remove`; `ScriptPlacement.Area`; `ScreenPicture.Windows`, the window places at the moment of the picture; `TutorQuestion.GoesOn` and `HeardLast`; `Caption` with `IsSpoken` and `Length`; `ISpokenSentence.Length`; `TeacherProblem.MicrophoneInUse`. Read the comments: they say what must return at once and what may be called while something else runs.
- Tests that show windows, read the screen or use sound carry `[Collection(ScreenCollection.Name)]`; new test projects link `tests/Shared/ScreenCollection.cs` as `Sarv.Overlay.Tests` does. Proof commands say `UsesScreen: true`.
- Tests that depend on time use `ManualTime` from `Sarv.Fakes`.

## Calls made in this plan

The design leaves these open. Each can still be changed.

| Question | Call |
|---|---|
| Normal AI model | Claude Code with Sonnet 5.6, changeable in settings |
| PCs without a usable graphics card | The large speech model stays the default. A "Faster, less exact" choice uses the small model. Nothing is chosen silently |
| Clear while an answer is still coming | Also stops the answer. The same for Undo, which then removes that answer |
| Hide while an answer is still coming | The answer goes on, unseen. A new question shows drawings again |
| When the next sentence starts | When the last one has been spoken and its drawings are finished |
| Esc | Stops Sarv, and still reaches the student's app. Sarv never swallows a key |
| What Save stores | A fresh picture of the screen as it is, with the drawings where they are now. Drawings hidden because their window is closed, covered or minimised are stored on the picture they were made on. No picture is sent anywhere |
| Reopening a saved file | Comes with the blackboard in stage 2. Stage 1 writes the file and a PNG |
| Age | Asked once at first start. It decides which AIs are offered, as in spec section 6. The adult's PIN comes in stage 5 |
| Handwriting font | Kalam (Open Font License), which has both Latin and Devanagari letters |

## Review Focus

1. The student holds the key again while the last answer is still being spoken and drawn: the old one goes silent at once, its unfinished drawing is completed, and nothing from it appears later. (Task 4)
2. An answer has only lines that cannot be used, or only board commands: the student is told, instead of the island going idle without a word. (Task 4)
3. The key is let go before the microphone has finished opening: no hang, and no microphone left on. (Task 4)
4. The settings file is damaged or from a newer version: the app starts with defaults and keeps the old file beside the new one. (Task 2)
5. The student presses Clear, Undo or Save while a drawing is halfway: no crash, no leftover stroke, no half-written file. (Tasks 3, 4)

## File Structure

| Path | Responsibility |
|---|---|
| `src/Sarv.Core/Settings/` | `SarvSettings`, `ISettingsStore`, `SettingsFile`, `ISecretStore`, `AgeRules` |
| `src/Sarv.Core/Listening/` | `ITalkKey`, `IMicrophone`, `IRecording`, `ISpeechRecognizer` |
| `src/Sarv.Core/Speaking/` | `ISpeaker`, `ISpokenSentence` |
| `src/Sarv.Core/Seeing/` | `IScreenReader`, `ScreenPicture`, `IElementFinder`, `IWindowTracker` |
| `src/Sarv.Core/Scenes/` | adds `IDrawingStage`, `SavedDrawing`, `SavedDrawingFile` |
| `src/Sarv.Core/Teaching/` | `ITutor`, `Teacher`, `TeacherView` |
| `src/Sarv.Fakes/` | A fake for every contract, used by tests and by the island's demo mode |
| `proof/Sarv.Proof/Commands/*.cs` | One command list per session |
| `proof/Sarv.Proof/ScreenTurn.cs` | The shared turn |

---

### Task 1: Listening, speaking and seeing contracts

**Files:** Create the files in `Listening/`, `Speaking/`, `Seeing/`, and `src/Sarv.Fakes/Sarv.Fakes.csproj` with one fake per interface. Modify `Sarv.slnx`, `src/Sarv.Windows/WhisperRecognizer.cs` (implements `ISpeechRecognizer`; its members already fit). Move `ScreenUnavailableException` from `src/Sarv.Windows/IFrameSource.cs` to `Sarv.Core.Seeing`, because the teacher has to catch it.

**Produces:**

```csharp
namespace Sarv.Core.Listening;

public enum TalkKeyEvent
{
    Pressed,    // both keys went down; show nothing, but get things ready
    Started,    // held for 200 ms: the student is talking
    Released,   // let go after Started
    Cancelled,  // another key was pressed, before or after Started
    Tapped,     // Copilot key only: a single tap
}

public interface ITalkKey : IDisposable
{
    event Action<TalkKeyEvent>? Happened;      // never raised on the thread that watches the keyboard
    event Action? EscapePressed;               // raised only while WatchEscape is true
    bool WatchEscape { get; set; }
    TalkShortcut Shortcut { get; set; }
    bool Paused { get; set; }
}

public enum TalkShortcut { CtrlAlt, CtrlShift, CtrlWin }

public sealed record MicrophoneInfo(string Id, string Name);

public interface IMicrophone
{
    IReadOnlyList<MicrophoneInfo> List();
    /// <param name="deviceId">Null for Windows' default.</param>
    /// <exception cref="MicrophoneUnavailableException"/>
    Task<IRecording> StartAsync(string? deviceId, CancellationToken ct);
}

public enum MicrophoneProblem { NoneConnected, BlockedByWindows, InUse, Unknown }
public sealed class MicrophoneUnavailableException(MicrophoneProblem problem, Exception? inner = null) : Exception(null, inner) { public MicrophoneProblem Problem => problem; }
/// <summary>The chosen speech model is not on this PC.</summary>
public sealed class SpeechModelMissingException(string file) : Exception(file);

/// <summary>Disposing without stopping throws the sound away.</summary>
public interface IRecording : IAsyncDisposable
{
    event Action<float>? Level;                // 0 to 1, about 30 times a second
    Task<float[]> StopAsync();                 // one channel, 16,000 samples a second, from -1 to 1
}

public interface ISpeechRecognizer : IAsyncDisposable
{
    Task WarmUpAsync(CancellationToken ct);
    Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct);
}

namespace Sarv.Core.Speaking;

/// <param name="Speed">1 is the voice's own speed.</param>
public sealed record SpeakingOptions(string? EnglishVoiceId, string? HindiVoiceId, double Speed);

public sealed record VoiceInfo(string Id, string Name, string Language); // "en-IN", "hi-IN"

public interface ISpeaker : IDisposable
{
    IReadOnlyList<VoiceInfo> Voices { get; }
    /// <summary>False when no installed voice can read this text, such as Hindi without a Hindi voice.</summary>
    bool CanSpeak(string text);
    Task<ISpokenSentence> PrepareAsync(string text, SpeakingOptions options, CancellationToken ct);
}

public interface ISpokenSentence : IDisposable
{
    /// <summary>Ends when the sentence was heard in full. Cancelling goes silent within 50 ms.</summary>
    Task PlayAsync(Action started, CancellationToken ct);
}

namespace Sarv.Core.Seeing;

/// <param name="Image">What the AI gets, at most 1568 px on the long edge, with password fields blacked out.</param>
/// <param name="Grey">The same moment in full size, for finding out whether the page moved since. In memory only.</param>
/// <param name="FullPng">The full-size picture for Save, in memory only. Made in the background, so that asking never waits for it.</param>
public sealed record ScreenPicture(AiImage Image, PixelMap Map, MonitorInfo Monitor, GrayFrame Grey, Task<byte[]> FullPng);

public interface IScreenReader : IDisposable
{
    /// <summary>Called when the key goes down, so that the picture is quick later. Safe to call often.</summary>
    void Prepare();
    /// <summary>The monitor under the pointer, without anything Sarv shows.</summary>
    Task<ScreenPicture> TakeAsync(CancellationToken ct);
    Task<ScreenPicture> TakeAsync(MonitorInfo monitor, CancellationToken ct);
}

public interface IElementFinder
{
    /// <summary>The edges of the thing with this name nearest to <paramref name="near"/>, in screen pixels. Null when there is none, or it took over 150 ms.</summary>
    Task<RectD?> FindAsync(string name, RectD near, CancellationToken ct);
}

public sealed record WindowPlace(long Id, RectD Bounds, bool Minimised);

public interface IWindowTracker : IDisposable
{
    event Action? Changed;                     // any window moved, opened, closed or changed order; at most once per 8 ms
    IReadOnlyList<WindowPlace> All();          // every window that is not ours, topmost first, as it is now
    long? WindowAt(Pt point);                  // the topmost window there that is not ours
    WindowPlace? Where(long windowId);         // null when closed; Minimised also covers another virtual desktop
    double VisibleShare(long windowId, RectD area); // 0 to 1: how much of the area this window shows, not hidden by others
}
```

`Sarv.Fakes`: `FakeTalkKey` (`Raise(TalkKeyEvent)`, `Escape()`), `FakeMicrophone` (`NextSound`, `Fail`, `OpenDelay`, `OpenRecordings`), `FakeRecognizer` (`NextText`, `Delay`), `FakeSpeaker` (sentences take `Length`, uses the given `TimeProvider`; `Log`), `FakeScreenReader`, `FakeElementFinder`, `FakeWindowTracker`.

- [ ] **Step 1:** Create the contracts and fakes. `IScreenReader.TakeAsync` fails with `ScreenUnavailableException`. Each fake only records calls and returns what the test set.
- [ ] **Step 2:** `dotnet build Sarv.slnx -c Release` — no warnings.
- [ ] **Step 3:** Commit `feat: contracts for listening, speaking and seeing`.

### Task 2: Settings, secrets and age rules

**Files:** Create `src/Sarv.Core/Settings/*.cs`, `src/Sarv.Fakes/FakeAiChecks.cs`, `FakeSecretStore.cs`, `tests/Sarv.Core.Tests/SettingsFileTests.cs`, `AgeRulesTests.cs`.

**Produces:**

```csharp
public enum Level { Grade1, Grade2, /* … */ Grade12, College, PhD }
public enum AgeBand { NotAsked, Under13, From13To17, Adult }
public enum AnswerLanguage { AsAsked, English, Hindi }
public enum SpeechModel { Exact, Fast }        // ggml-large-v3-turbo-q5_0.bin, ggml-small-q5_1.bin
public sealed record AiChoice(string ConnectionId, string Model);

public sealed record SarvSettings
{
    public AgeBand Age { get; init; } = AgeBand.NotAsked;
    public Level Level { get; init; } = Level.Grade9;
    public AnswerLanguage Language { get; init; } = AnswerLanguage.AsAsked;
    public AiChoice Quick { get; init; } = new("claude-code", "claude-sonnet-5-6");
    public string? MicrophoneId { get; init; }
    public SpeechModel SpeechModel { get; init; } = SpeechModel.Exact;
    public SpeakingOptions Speaking { get; init; } = new(null, null, 1);
    public bool Muted { get; init; }
    public bool Captions { get; init; } = true;
    public TalkShortcut Shortcut { get; init; } = TalkShortcut.CtrlAlt;
    public string PenColour { get; init; } = "#FF3B6B";
    public bool StartWithWindows { get; init; }  // the shell turns this on once, after the first-run question
}

public interface ISettingsStore { SarvSettings Current { get; } event Action<SarvSettings>? Changed; void Save(SarvSettings settings); }
public sealed class SettingsFile(string path) : ISettingsStore;

/// <param name="Normal">Used when the student did not choose a model.</param>
public sealed record AiOffer(string ConnectionId, string Name, string Normal, IReadOnlyList<AiModel> Models);
public sealed record AiModel(string Id, string Name);
public sealed record AiTestResult(bool Works, bool DrawsWell, TimeSpan FirstLine, string? Problem);

/// <summary>What the settings page needs to know about AIs. The tutor in Sarv.AI implements it.</summary>
public interface IAiChecks
{
    IReadOnlyList<AiOffer> Offers { get; }     // all connections; the page shows those AgeRules allows
    Task<AiStatus> CheckAsync(string connectionId, CancellationToken ct);
    Task<AiTestResult> TestAsync(AiChoice choice, CancellationToken ct);
}

public interface ISecretStore { bool Has(string name); string? Read(string name); void Write(string name, string secret); void Delete(string name); }

public static class AgeRules { public static IReadOnlyList<string> Allowed(AgeBand age); }
```

Connection ids: `claude-code`, `codex`, `anthropic-api`.

- [ ] **Step 1: Failing tests**
  - `Settings_come_back_as_they_were_saved`: a changed value in every property survives a new `SettingsFile` on the same path.
  - `A_missing_file_gives_defaults`; `An_unknown_property_is_ignored`; `An_unknown_enum_value_gives_the_default_for_that_setting_only`.
  - `A_damaged_file_gives_defaults_and_is_kept`: after loading `"{oops"`, `Current == new SarvSettings()` and `settings.json.old` holds `{oops`.
  - `Saving_never_leaves_half_a_file`: with the target held open by another reader, `Save` throws `IOException` and the file still has the old content (write to a temporary file, then `File.Replace`).
  - `AgeRules`: `Under13 → ["anthropic-api"]`; `From13To17 → ["anthropic-api", "codex"]`; `Adult → ["claude-code", "codex", "anthropic-api"]`; `NotAsked → []`.
- [ ] **Step 2:** `dotnet test tests/Sarv.Core.Tests -c Release --filter "SettingsFile|AgeRules"` — FAIL.
- [ ] **Step 3:** Implement with `System.Text.Json`, enums as names. **Step 4:** the same command — PASS. **Step 5:** Commit `feat: settings, secrets and age rules`.

### Task 3: Drawing stage contract, saved drawings and describing drawings

**Files:** Create `src/Sarv.Core/Scenes/IDrawingStage.cs`, `SavedDrawing.cs`, `SavedDrawingFile.cs`; `src/Sarv.Fakes/FakeDrawingStage.cs`; `tests/Sarv.Core.Tests/SavedDrawingTests.cs`. Modify `ScriptPlacement.cs`, `ScriptWriter.cs`, `ScriptPlacementTests.cs`.

**Produces:**

```csharp
/// <summary>The drawings on the screen. Any thread may use it.</summary>
public interface IDrawingStage : IDisposable
{
    event Action? Changed;                     // HasDrawings, Hidden or Items changed
    bool HasDrawings { get; }
    bool Hidden { get; set; }
    /// <summary>
    /// Call as soon as the picture was taken, before the AI is asked: the stage notes which windows are where at
    /// that moment. The student may scroll or move windows while the AI thinks.
    /// </summary>
    void Begin(Guid answer, ScreenPicture picture);
    /// <summary>
    /// Draws one command, in screen pixels as they were in the picture, at the place where that spot is now. Ends when the pen has finished. Cancelling completes this
    /// drawing at once, so nothing stays half drawn. After Clear or Undo removed the answer it does nothing.
    /// </summary>
    Task DrawAsync(Guid answer, ScriptCommand command, CancellationToken ct);
    /// <summary>Whether this area shows the same thing now as in the answer's picture, at the same place.</summary>
    bool IsUnmoved(Guid answer, RectD area);
    void UndoLast();
    void Clear();
    /// <summary>What is drawn and where it is now, for telling the AI and for saving.</summary>
    IReadOnlyList<DrawnItem> Items { get; }
}

/// <param name="Command">Where it is now, in screen pixels.</param>
/// <param name="AsMade">Where it is in the picture it was made on, in screen pixels.</param>
/// <param name="Picture">The picture it was made on.</param>
public sealed record DrawnItem(Guid Answer, ScriptCommand Command, ScriptCommand AsMade, DrawnState State, ScreenPicture Picture);

public enum DrawnState { Visible, Faint, ScrolledAway, WindowHidden, WindowClosed }

/// <param name="Commands">In pixels of this page's picture.</param>
public sealed record SavedPage(byte[] Png, int Width, int Height, IReadOnlyList<ScriptCommand> Commands);

public sealed record SavedDrawing(DateTimeOffset SavedAt, IReadOnlyList<SavedPage> Pages)
{
    /// <param name="now">A fresh picture of each monitor that shows drawings.</param>
    public static Task<SavedDrawing> FromAsync(IReadOnlyList<DrawnItem> items, IReadOnlyList<ScreenPicture> now, DateTimeOffset at);
}

public static class SavedDrawingFile { public static void Write(Stream to, SavedDrawing drawing); public static SavedDrawing Read(Stream from); }

// ScriptPlacement
public static ScriptCommand ToPicture(this PixelMap map, ScriptCommand onScreen);     // the reverse of ToScreen
public static ScriptCommand Moved(this ScriptCommand command, Pt by);
// ScriptWriter becomes public with
public static string Line(ScriptCommand command);
```

File `.sarv`: a zip with `drawing.json` (`{"version":1,"saved":"…","pages":[{"picture":"page-1.png","size":[w,h],"commands":[…]}]}`) and the PNGs.

- [ ] **Step 1: Failing tests**
  - `To_the_screen_and_back_gives_the_same_place`: for each screen command, on a monitor at (-1920, 40), 2560x1440, coordinates agree within 0.01.
  - `Moved_moves_every_point` for each screen command by (10, -300).
  - `Visible_drawings_go_on_the_fresh_picture_where_they_are_now`: item with `AsMade` at y 500, `Command` at y 200, picture monitor at x -1920 → one page, picture = that monitor's `FullPng`, command at y 200 and x counted from the monitor's left edge.
  - `Drawings_of_a_closed_window_go_on_the_picture_they_were_made_on`: two closed items from one picture and one visible → two pages, fresh one first. `Two_monitors_give_two_pages`.
  - `Faint_ones_count_as_visible_and_scrolled_away_ones_as_hidden`.
  - `A_saved_file_opens_with_the_same_pages` (Hindi label included); `A_file_of_another_version_is_refused` (`NotSupportedException`); `A_file_that_is_no_zip_is_damaged` (`InvalidDataException`); `A_page_name_that_leaves_the_file_is_refused` (`../x.png` → `InvalidDataException`).
- [ ] **Step 2:** Run — FAIL. **Step 3:** Implement. **Step 4:** `dotnet test tests/Sarv.Core.Tests -c Release` — PASS. **Step 5:** Commit `feat: drawing stage contract and saved drawings`.

### Task 4: The teacher

**Files:** Create `src/Sarv.Core/Teaching/ITutor.cs`, `Teacher.cs`, `TeacherView.cs`; `src/Sarv.Fakes/FakeTutor.cs`; `tests/Sarv.Core.Tests/TeacherTests.cs`.

**Consumes:** every contract above.

**Produces:**

```csharp
/// <param name="AlreadyDrawn">In pixels of the picture.</param>
public sealed record TutorQuestion(string Text, ScreenPicture Picture, IReadOnlyList<ScriptCommand> AlreadyDrawn);

/// <summary>Everything about asking an AI: which one, its instructions, the level, and what was said before.</summary>
public interface ITutor : IAsyncDisposable
{
    Task PrepareAsync(CancellationToken ct);
    /// <summary>Commands in pixels of the picture. Fails with <see cref="AiException"/>.</summary>
    IAsyncEnumerable<ScriptCommand> AskAsync(TutorQuestion question, CancellationToken ct);
}

public enum TeacherState { Idle, Listening, Thinking, StillThinking, Answering, Problem }

public enum TeacherProblem
{
    NothingHeard, NoMicrophone, MicrophoneBlocked, SpeechModelMissing, ScreenUnavailable,
    AiNotConnected, AiSignedOut, Offline, UsageLimit, Refused, CutShort, NothingUsable, TooSlow, Unknown,
}

/// <param name="Caption">The sentence being spoken, or null.</param>
/// <param name="Detail">The provider's own words, for UsageLimit and Unknown.</param>
public sealed record TeacherView(TeacherState State, string? Caption, TeacherProblem? Problem, string? Detail, bool CanRetry, bool CanContinue);

public sealed record TeacherParts(
    ITalkKey Key, IMicrophone Microphone, ISpeechRecognizer Recognizer, IScreenReader Screen,
    IElementFinder Elements, ISpeaker Speaker, IDrawingStage Stage, ITutor Tutor, ISettingsStore Settings, TimeProvider Time);

public sealed class Teacher(TeacherParts parts) : IAsyncDisposable
{
    public TeacherView View { get; }
    public event Action<TeacherView>? Changed;
    public event Action<float>? Level;
    public event Action? TextBoxWanted;        // key tapped, or the microphone cannot be used
    public void Ask(string typed);
    public void Stop();
    public void Retry();                       // the same question and picture again
    public void Continue();                    // asks "Please go on from where you stopped." with the same picture
    public void Clear(); public void Undo();   // stop a running answer first
}
```

All work runs on one loop fed by a `Channel`, so key events, buttons and answers cannot overlap. Each question has its own `CancellationTokenSource`; anything that arrives for an older question is dropped.

Rules the tests pin:

| Rule | Value |
|---|---|
| `Pressed` | `Screen.Prepare()`, `Recognizer.WarmUpAsync`, `Tutor.PrepareAsync`, all without waiting |
| `Released` | picture and transcription run at the same time; the picture is taken first, and `Stage.Begin` is called with it before the AI is asked |
| Spoken commands, the whole question ignoring case and end punctuation | "clear that", "clear", "clear everything", "साफ करो", "मिटा दो", "सब मिटा दो", "undo", "undo that" → no AI is asked |
| Lines before the first `say` | drawn at once |
| Lines after a `say` | drawn from the moment that sentence starts; the next `say` waits for the sentence and its drawings |
| Muted, or `CanSpeak` is false | the caption shows for `max(1.5 s, 65 ms × letters)` in place of sound |
| Next sentence | prepared while the current one plays |
| `target` on Circle, Box or Underline | asked from `Elements`; used only if the found area overlaps the shape's own area, or is within 40 px of it. The finder says where the thing is **now**, so the snap is skipped unless the window under it stands where it stood when the picture was taken, and the page has not scrolled (`Stage.IsUnmoved(answer, area)`) |
| No command after 5 s | `StillThinking`; after 45 s `Problem(TooSlow)` with Retry, and the request is cancelled |
| Ends in failure after something was shown | `CutShort`, `CanContinue` true, except UsageLimit, which keeps its own problem |
| `WatchEscape` | true exactly while Listening, Thinking, StillThinking or Answering |

- [ ] **Step 1: Failing tests** with the fakes and `FakeTimeProvider`-style time in `Sarv.Fakes` (`ManualTime`, written here; no package):
  - `Hold_speak_release_gives_a_spoken_and_drawn_answer`: states Listening → Thinking → Answering → Idle, in order; fake logs show the `say` started before its circle.
  - `Another_key_while_holding_cancels_silently`: back to Idle, the recording disposed, no picture taken, no AI asked.
  - `Releasing_before_the_microphone_opened_leaves_none_open`.
  - `Silence_says_so_and_sends_nothing` (`NothingHeard`).
  - `Holding_again_stops_the_old_answer`: after the second Started, nothing with the first answer's id reaches speaker or stage.
  - `Escape_stops_and_keeps_the_drawings`; `Clear_stops_the_answer_and_removes_it`; `Undo_during_an_answer_removes_only_that_answer`.
  - `Clear_that_by_voice_asks_no_AI`, for each phrase in the table.
  - `A_shape_snaps_to_its_target`; `A_target_far_from_the_shape_is_ignored`; `A_target_is_ignored_when_the_page_has_moved`.
  - `The_stage_knows_the_picture_before_the_AI_is_asked`: `Begin` comes before `AskAsync` in the fakes' shared log.
  - `Drawings_go_on_with_captions_when_muted`; `Hindi_without_a_Hindi_voice_is_shown_as_a_caption`.
  - `Still_thinking_after_5_s_and_retry_after_45`.
  - `An_answer_that_breaks_off_offers_to_continue`; `Nothing_usable_is_a_problem_not_silence` (only `OpenBoard` arrives → `NothingUsable`).
  - One per `AiFailure`: NotInstalled → AiNotConnected, SignedOut → AiSignedOut, Offline, UsageLimit with Detail, Refused, Stopped → CutShort, Unknown with Detail.
  - `A_blocked_microphone_opens_the_text_box`; `A_missing_speech_model_is_said` (`SpeechModelMissing`); `No_picture_of_the_screen_is_said` (`ScreenUnavailable`), and nothing is sent.
  - `What_is_drawn_is_told_to_the_tutor_in_the_new_pictures_pixels`; closed-window and scrolled-away items are left out.
- [ ] **Step 2:** `dotnet test tests/Sarv.Core.Tests -c Release --filter Teacher` — FAIL. **Step 3:** Implement. **Step 4:** PASS, then run it 20 times in a row to catch timing faults — 20 passes. **Step 5:** Commit `feat: the teacher, from key press to finished answer`.

### Task 5: Conversations that say when they have forgotten

**Files:** Modify `src/Sarv.Core/Ai/AiTypes.cs`, `src/Sarv.AI/ClaudeCode/ClaudeCodeConversation.cs`, `tests/Sarv.AI.Tests/ClaudeCodeConversationTests.cs`.

**Produces:** on `IAiConversation`: `/// <summary>False when the next question will go to a new process or session that does not know the earlier ones.</summary> bool Remembers { get; }`

- [ ] **Step 1: Failing test** `It_says_when_the_process_ended_and_the_questions_are_forgotten`: true before the first question and after a normal answer; false after the fake process ends; true again after the next answer.
- [ ] **Step 2–4:** FAIL, implement, `dotnet test tests/Sarv.AI.Tests -c Release` PASS. **Step 5:** Commit `feat: conversations say when they have forgotten`.

### Task 6: Room for four sessions

**Files:** Modify `Directory.Packages.props` (add `Anthropic` 13.25.0), `src/Sarv.AI/Sarv.AI.csproj` (reference it), `src/Sarv.Windows/Sarv.Windows.csproj` (reference `NAudio.Wasapi`), `src/Sarv.Shell/Sarv.Shell.csproj` (reference CsWin32 and `Sarv.Fakes`), `proof/Sarv.Proof/Program.cs`, `Sarv.slnx`. Create `proof/Sarv.Proof/ScreenTurn.cs`, `proof/Sarv.Proof/Commands/{Stage0,Drawing,Windows,Ai,Island}Commands.cs`, `tests/Sarv.Shell.Tests/Sarv.Shell.Tests.csproj`, `assets/fonts/Kalam-Regular.ttf`, `Kalam-Bold.ttf`, `OFL.txt`, `tools/fonts.ps1`.

**Produces:**

```csharp
/// <summary>One program at a time may use the screen and sound for checks, across all worktrees.</summary>
public static class ScreenTurn { public static IDisposable Take(string who); } // waits 15 minutes at most, says who it waits for

internal static class DrawingCommands { public static IReadOnlyList<ProofCommand> All { get; } }
internal sealed record ProofCommand(string Name, string Help, bool UsesScreen, Func<string[], Task<int>> Run);
```

The turn is a file, `.tools/screen-turn`, opened so that nobody else can write to it, with the holder's name inside. `.tools` is found through the git common folder, as `tools/dev.ps1` does, so all worktrees share it. Windows lets go of it when the holder ends, however it ends. (A named mutex does not work here: it must be released by the thread that took it, and the commands are asynchronous.)

`Program.cs` joins the five lists and takes the turn for commands with `UsesScreen`. `Sarv.Shell.Tests` targets `net10.0`, references `Sarv.Core` and `Sarv.Fakes`, and compiles `src/Sarv.Shell/Logic/**/*.cs` as linked files, so logic in that folder must not use WinUI.

`tools/fonts.ps1` downloads the three files from `https://raw.githubusercontent.com/google/fonts/main/ofl/kalam/` and checks the SHA-256 written into the script on first download. The fonts are committed, with their licence.

- [ ] **Step 1:** Test `Only_one_holder_at_a_time` for `ScreenTurn` in `tests/Sarv.Windows.Tests` (linked file): a second taker waits until the first is disposed, also when that happens on another thread; `A_killed_holder_frees_it`: a small helper process takes the turn and is ended, and the next taker gets it. FAIL → implement → PASS. Make the existing tests in `RealScreenTests` and `ClearButtonTests` take the turn.
- [ ] **Step 2:** Move the stage 0 commands into `Stage0Commands.cs`. Run `Sarv.Proof` with no arguments: the same commands are listed. Run `overlay` and `capture`: both pass as in stage 0.
- [ ] **Step 3:** Run `tools/fonts.ps1`. Check with DirectWrite that Kalam-Regular has glyphs for every letter of `क्षेत्र हिन्दी प्रकाश संश्लेषण Nucleus 0123456789 °±×÷→`; list any missing sign in the commit message, since those fall back to the current fonts.
- [ ] **Step 4:** `dotnet build Sarv.slnx -c Release`, then all test projects — PASS. **Step 5:** Commit `chore: packages, fonts, test projects and a shared turn for stage 1`.

### Task 7: Check

- [ ] Read this plan's Review Focus against the code. Run all tests once more in a fresh worktree under `.claude/worktrees` (on E:, never on C:), to be sure nothing depends on files that git ignores except `.tools`. Remove that worktree afterwards.
- [ ] Note the commit. Every stage 1 session starts from it.
