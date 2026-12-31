# Stage 0: Foundation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove the three risky parts of Sarv (see-through drawing, following a scrolling page, response time) and commit the shared base every later session builds on.

**Architecture:** A C# solution of small libraries. `Sarv.Core` holds pure logic and contracts with no Windows code. A console app, `Sarv.Proof`, runs each risky part on the real PC and prints measured numbers. The overlay is a plain Win32 window drawn with Direct2D through DirectComposition; the same Direct2D ink code will later draw the blackboard.

**Tech Stack:** .NET 10, C#, Vortice 3.9.0 (Direct2D, Direct3D 11, DXGI, DirectComposition), CsWin32, Whisper.net 1.9.6, NAudio.Wasapi, Windows App SDK 2.7.2 (WinUI 3), xUnit v3.

**Spec:** `docs/superpowers/specs/2026-12-31-sarv-teaching-app-design.md` (approved by the owner)

## Global Constraints

- C# on .NET 10. Windows projects target `net10.0-windows10.0.22621.0` with `SupportedOSPlatformVersion` `10.0.19041.0`; `Sarv.Core`, `Sarv.AI` target `net10.0`.
- `Sarv.Core` depends on nothing. Project references follow the table in spec section 5 exactly.
- The overlay is "always on top, never focused and always click-through".
- The app never saves or sends images used for following a scroll. A screenshot reaches an AI only when the student asks something.
- "The AI has no clear command."
- Claude Code runs unmodified, with its tools switched off, in an empty folder. Never read, store or alter its sign-in.
- English and Hindi both work wherever text appears.
- Tools, packages, models and build output stay on E:. Never install to C:.
- Never send the owner's real screen to an AI in this stage. Use the proof app's own full-screen test picture.
- Do not move the mouse, click or type on the owner's PC from code.
- Each proof run finishes in about a minute.
- Work on branch `stage-0-foundation`. End commit messages with `Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>`.
- Every `dotnet` command below is run in PowerShell after `. .\tools\dev.ps1`.

## Review Focus

1. Repeating content, such as spreadsheet rows, looks the same at many scroll positions: the drawing fades instead of jumping to the wrong row. (Task 4)
2. The AI wraps its lines in code fences or adds a sentence of prose: the shapes are still drawn. (Task 5)
3. A second monitor to the left (negative coordinates) with a different scale: drawings land in the right place. (Task 3)
4. The display changes, the PC sleeps or a full-screen game starts, and capture is cut off: the next capture works without a restart. (Task 3)
5. Claude Code exits or is signed out in the middle of an answer: a clear reason is reported and the next question works. (Task 7)

## File Structure

| Path | Responsibility |
|---|---|
| `tools/dev.ps1`, `tools/setup.ps1` | Point the shell at the tools on E:; install them |
| `Sarv.slnx`, `Directory.Build.props`, `Directory.Packages.props`, `.gitignore`, `.gitattributes` | Solution, shared settings, one list of package versions |
| `src/Sarv.Core/Geometry/` | `Pt`, `RectD`, `MonitorInfo`, `PixelMap` |
| `src/Sarv.Core/Tracking/` | `GrayFrame`, `ShiftEstimator`, `ScrollFollower` |
| `src/Sarv.Core/Script/` | Drawing-script commands and `ScriptParser` |
| `src/Sarv.Core/Scenes/` | `Scene`, `SceneItem`, `Anchor`, `SceneFile` |
| `src/Sarv.Core/Ai/` | `IAiConnection`, `IAiConversation`, turn, status and failure types |
| `src/Sarv.AI/ClaudeCode/` | Claude Code connection |
| `src/Sarv.Ink/` | `StrokeBuilder`, `StrokeClock`, `TextReveal`, `InkRenderer` |
| `src/Sarv.Windows/` | `Monitors`, `ScreenCapture`, `WhisperRecognizer` |
| `src/Sarv.Overlay/OverlayWindow.cs` | The see-through window |
| `src/Sarv.Shell/` | Empty WinUI 3 app that starts |
| `proof/Sarv.Proof/` | Console app with one command per proof |
| `tests/Sarv.Core.Tests/`, `tests/Sarv.AI.Tests/`, `tests/Sarv.Ink.Tests/`, `tests/Sarv.Windows.Tests/` | Tests |
| `docs/script-format.md` | The drawing-script contract, version 1 |
| `docs/superpowers/results/stage-0.md` | Measured results and pass or fail |

`Sarv.Board` is created in stage 2.

---

### Task 1: Tools and solution

**Files:** Create everything in the first two rows above, `src/Sarv.Core/Sarv.Core.csproj`, `src/Sarv.Core/Geometry/Pt.cs`, `src/Sarv.Core/Geometry/RectD.cs`, `tests/Sarv.Core.Tests/RectDTests.cs`

**Interfaces:**
- Produces: `readonly record struct Pt(double X, double Y)`; `readonly record struct RectD(double X, double Y, double Width, double Height)` with `double Right`, `double Bottom`, `bool Contains(Pt p)`, `RectD Inflate(double by)`, `RectD Intersect(RectD other)`

**Needs the owner's yes before step 1:** downloading the .NET 10 SDK (about 300 MB) from Microsoft into `E:\Sarv\.tools`.

- [ ] **Step 1: Write `tools/setup.ps1` and `tools/dev.ps1`**

  The tools folder is `.tools` in the main checkout, found with `git rev-parse --path-format=absolute --git-common-dir`, so worktrees share it. `setup.ps1` downloads Microsoft's `https://dot.net/v1/dotnet-install.ps1` and runs it with `-Channel 10.0 -InstallDir <tools>\dotnet -NoPath`. `dev.ps1` sets, for the current shell only: `DOTNET_ROOT`, `PATH` (tools dotnet first), `NUGET_PACKAGES=<tools>\nuget`, `DOTNET_CLI_HOME=<tools>\home`, `DOTNET_CLI_TELEMETRY_OPTOUT=1`, `SARV_MODELS=<tools>\models`.

- [ ] **Step 2: Run setup**

  Run: `.\tools\setup.ps1; . .\tools\dev.ps1; dotnet --version`
  Expected: `10.0.4xx`, and `(Get-Command dotnet).Source` is under `E:\Sarv\.tools`

- [ ] **Step 3: Create the solution**

  `.gitignore` covers `.tools/`, `bin/`, `obj/`, `artifacts/`, `*.user`. `.gitattributes` is `* text=auto`. `Directory.Build.props` sets nullable on, implicit usings on, warnings as errors, and `UseArtifactsOutput`. `Directory.Packages.props` holds all versions.

- [ ] **Step 4: Write the failing test**

```csharp
[Fact] public void Intersect_of_separate_rects_is_empty()
{
    var r = new RectD(0, 0, 10, 10).Intersect(new RectD(20, 20, 5, 5));
    Assert.Equal(0, r.Width); Assert.Equal(0, r.Height);
}
[Fact] public void Contains_works_with_negative_origin() =>
    Assert.True(new RectD(-1920, 0, 1920, 1080).Contains(new Pt(-5, 100)));
```

- [ ] **Step 5: Run `dotnet test`.** Expected: build error, `RectD` not found
- [ ] **Step 6: Implement `Pt` and `RectD`**
- [ ] **Step 7: Run `dotnet test`.** Expected: 2 passed
- [ ] **Step 8: Commit** `chore: set up solution and local tools`

---

### Task 2: Prove the overlay

This is the project's biggest risk. **Stop and report to the owner if neither approach below passes.**

**Files:** Create `src/Sarv.Core/Geometry/MonitorInfo.cs`, `src/Sarv.Windows/Monitors.cs`, `src/Sarv.Overlay/OverlayWindow.cs`, `proof/Sarv.Proof/Program.cs`, `proof/Sarv.Proof/OverlayProof.cs`, `docs/superpowers/results/stage-0.md`

**Interfaces:**
- Produces:
  - `record MonitorInfo(string DeviceName, RectD Bounds, double Scale, bool IsPrimary)`; bounds are physical pixels on the virtual desktop
  - `static class Monitors { IReadOnlyList<MonitorInfo> All(); MonitorInfo AtPointer(); }`
  - `sealed class OverlayWindow(MonitorInfo monitor) : IDisposable` with `nint Handle`, `void Show()`, `void Hide()`, `void Render(Action<ID2D1DeviceContext> draw)` (clears to transparent, draws, presents on vsync), `void SetExcludedFromCapture(bool excluded)`

- [ ] **Step 1: Implement `Monitors` and `OverlayWindow`**

  Per-monitor-v2 DPI aware. Window style `WS_POPUP`; extended styles `WS_EX_NOREDIRECTIONBITMAP | WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW`. Shown with `SW_SHOWNOACTIVATE`. Premultiplied-alpha flip-model swap chain for composition, with a DirectComposition visual as its host. `SetExcludedFromCapture` uses `SetWindowDisplayAffinity` with `WDA_EXCLUDEFROMCAPTURE` or `WDA_NONE`.

- [ ] **Step 2: Write `Sarv.Proof overlay`**

  It opens a maximised test window in a second process, playing a constantly changing picture, then shows the overlay above it and animates 40 strokes for 10 seconds. It prints one line per check:

  | Check | Pass |
  |---|---|
  | `click-through` | `WindowFromPoint` at 9 grid points, 3 of them on a stroke, never returns the overlay |
  | `focus` | `GetForegroundWindow` is the same before and after `Show()` |
  | `topmost` | The overlay is above the test window after that window is brought to the front |
  | `frame-time` | 95% of the gaps between frames are 17.5 ms or less |
  | `idle` | With still drawings and nothing to render, under 0.5% processor use over 5 s |

- [ ] **Step 3: Run it**

  Run: `dotnet run --project proof/Sarv.Proof -c Release -- overlay`
  Expected: `PASS` on all five lines

- [ ] **Step 4: If any line fails after a real attempt to fix it, use the spec's fallback**

  Keep `OverlayWindow`'s public members identical and replace the inside with a layered window updated through `UpdateLayeredWindowIndirect`, redrawing only changed areas. Run step 3 again.

- [ ] **Step 5: Ask the owner to look**

  With the strokes on screen, the owner checks: they look smooth over a real video, clicking and typing in the app underneath works, and it still lines up after changing Windows display scaling from the current value to another and back.

- [ ] **Step 6: Record numbers, approach used and the owner's answers in `stage-0.md`; commit** `feat: prove see-through overlay`

---

### Task 3: Screen capture and coordinates

**Files:** Create `src/Sarv.Core/Geometry/PixelMap.cs`, `src/Sarv.Windows/ScreenCapture.cs`, `src/Sarv.Windows/IFrameSource.cs`, `src/Sarv.Windows/DuplicationFrameSource.cs`, `proof/Sarv.Proof/CaptureProof.cs`, `tests/Sarv.Core.Tests/PixelMapTests.cs`, `tests/Sarv.Windows.Tests/ScreenCaptureTests.cs`

**Interfaces:**
- Consumes: `MonitorInfo`, `OverlayWindow.SetExcludedFromCapture`
- Produces:
  - `sealed record PixelMap(RectD Monitor, int ImageWidth, int ImageHeight)` with `static PixelMap For(MonitorInfo m, int maxLongEdge = 1568)`, `Pt ToScreen(Pt image)`, `Pt ToImage(Pt screen)`. `ToScreen` clamps to the monitor
  - `sealed record CapturedFrame(byte[] Bgra, int Width, int Height, int Stride, MonitorInfo Monitor)` with `byte[] ToPng(int width, int height)`
  - `enum FrameStatus { Ok, NoChange, AccessLost }`
  - `interface IFrameSource : IDisposable { FrameStatus TryNext(TimeSpan timeout, out CapturedFrame? frame); }`
  - `sealed class ScreenCapture(Func<MonitorInfo, IFrameSource> open) : IDisposable` with `CapturedFrame Capture(MonitorInfo m)` and `CapturedFrame CaptureWithout(OverlayWindow overlay, MonitorInfo m)`

- [ ] **Step 1: Write the failing tests**

```csharp
static MonitorInfo Left => new("L", new RectD(-2560, 100, 2560, 1440), 1.5, false);

[Fact] public void Large_screens_shrink_to_1568_on_the_long_edge()
{
    var map = PixelMap.For(new("P", new RectD(0, 0, 1920, 1200), 1.25, true));
    Assert.Equal((1568, 980), (map.ImageWidth, map.ImageHeight));
}
[Fact] public void Small_screens_are_not_enlarged() =>
    Assert.Equal(1280, PixelMap.For(new("S", new RectD(0, 0, 1280, 800), 1, true)).ImageWidth);
[Fact] public void Maps_to_a_monitor_left_of_the_main_one()
{
    var p = PixelMap.For(Left).ToScreen(new Pt(784, 441));
    Assert.Equal(-1280, p.X, 1.0); Assert.Equal(820, p.Y, 1.0);
}
[Fact] public void Points_outside_the_picture_stay_on_the_monitor() =>
    Assert.Equal(new Pt(0, 1540), PixelMap.For(Left).ToScreen(new Pt(99999, 99999)));

[Fact] public void Capture_reopens_once_after_access_is_lost()
{
    var opened = 0;
    using var capture = new ScreenCapture(m => new FakeSource(++opened == 1 ? FrameStatus.AccessLost : FrameStatus.Ok, m));
    Assert.NotNull(capture.Capture(Left)); Assert.Equal(2, opened);
}
[Fact] public void No_change_returns_the_previous_frame()
{
    using var capture = new ScreenCapture(m => new FakeSource([FrameStatus.Ok, FrameStatus.NoChange], m));
    Assert.Same(capture.Capture(Left), capture.Capture(Left));
}
```

- [ ] **Step 2: Run `dotnet test`.** Expected: build error, `PixelMap` not found
- [ ] **Step 3: Implement**

  `DuplicationFrameSource` uses DXGI desktop duplication on the adapter that owns the monitor (this PC has two). If reopening after `AccessLost` fails, `Capture` throws `ScreenUnavailableException`. `CaptureWithout` turns exclusion on, waits for two `DwmFlush` calls, captures, and always turns it off again in `finally`.

- [ ] **Step 4: Run `dotnet test`.** Expected: all passed
- [ ] **Step 5: Write and run `Sarv.Proof capture`**

  It shows a solid magenta shape on the overlay above a blank grey test window. Pass lines: `visible` (a normal capture contains magenta, so screen sharing shows drawings), `excluded` (`CaptureWithout` contains none), `restored` (the next normal capture contains it again), `time` (`CaptureWithout` takes 80 ms or less). The owner confirms that the shape does not flicker during 20 captures.

- [ ] **Step 6: Record results; commit** `feat: capture the screen without the drawings`

---

### Task 4: Follow a scrolling page

**Files:** Create `src/Sarv.Core/Tracking/GrayFrame.cs`, `ShiftEstimator.cs`, `ScrollFollower.cs`, `proof/Sarv.Proof/ScrollProof.cs`, `tests/Sarv.Core.Tests/ShiftEstimatorTests.cs`, `tests/Sarv.Core.Tests/ScrollFollowerTests.cs`

**Interfaces:**
- Consumes: `CapturedFrame`, `RectD`
- Produces:
  - `sealed record GrayFrame(byte[] Pixels, int Width, int Height, bool[]? Ignore = null)`; `Ignore` marks pixels covered by our own drawings
  - `readonly record struct Shift(int Dx, int Dy, bool Found)`
  - `static class ShiftEstimator { static Shift Estimate(GrayFrame reference, GrayFrame current); }`
  - `enum FollowState { Following, OffScreen, Lost }`
  - `sealed class ScrollFollower(GrayFrame first, RectD drawing)` with `FollowState Update(GrayFrame current)`, `Pt Offset`, `FollowState State`

  Frames are the part of the window around the drawing: its left and right edges widened by 160 px, over the window's full height.

- [ ] **Step 1: Write the failing tests**, using a helper `Page(seed)` that makes an 800x3000 page of random text-like blocks and `View(page, x, y)` that cuts a 600x900 view

```csharp
[Theory] [InlineData(0, 37)] [InlineData(0, -210)] [InlineData(0, 780)] [InlineData(-12, 0)] [InlineData(0, 0)]
public void Finds_the_shift(int dx, int dy)   // 780 of 900 rows is a Page Down
{
    var s = ShiftEstimator.Estimate(View(P, 100, 900), View(P, 100 + dx, 900 + dy));
    Assert.Equal(new Shift(-dx, -dy, true), s);
}
[Fact] public void Ignores_our_own_drawings()          // a 200x200 drawing that did not move, marked in Ignore
    => Assert.Equal(-120, ShiftEstimator.Estimate(View(P, 0, 0), WithInk(View(P, 0, 120))).Dy);
[Fact] public void Ignores_a_fixed_header()            // top 80 rows identical in both views
    => Assert.Equal(-120, ShiftEstimator.Estimate(WithHeader(View(P, 0, 0)), WithHeader(View(P, 0, 120))).Dy);
[Fact] public void Does_not_guess_on_repeating_rows()  // identical 24 px rows, scrolled by 60
    => Assert.False(ShiftEstimator.Estimate(Rows(0), Rows(60)).Found);
[Fact] public void Does_not_guess_on_a_blank_page() => Assert.False(ShiftEstimator.Estimate(Blank, Blank2).Found);
[Fact] public void Does_not_match_a_different_page()
    => Assert.False(ShiftEstimator.Estimate(View(P, 0, 0), View(Page(99), 0, 0)).Found);

[Fact] public void Follows_off_the_screen_and_back()
{
    var f = new ScrollFollower(View(P, 0, 0), new RectD(100, 300, 200, 100));
    foreach (var y in new[] { 200, 400, 600 }) f.Update(View(P, 0, y));
    Assert.Equal(FollowState.OffScreen, f.State);
    foreach (var y in new[] { 400, 200, 0 }) f.Update(View(P, 0, y));
    Assert.Equal((FollowState.Following, new Pt(0, 0)), (f.State, f.Offset));
}
[Fact] public void Is_lost_when_the_page_changes_and_recovers_when_it_returns()
{
    var f = new ScrollFollower(View(P, 0, 0), new RectD(100, 300, 200, 100));
    Assert.Equal(FollowState.Lost, f.Update(View(Page(99), 0, 0)));
    Assert.Equal(FollowState.Following, f.Update(View(P, 0, 0)));
}
```

- [ ] **Step 2: Run `dotnet test --filter Tracking`.** Expected: build error
- [ ] **Step 3: Implement**

  `Estimate` tests vertical shifts with no horizontal shift, then horizontal with no vertical. Only pixels with local contrast above 8 grey levels, not ignored in either frame, count. A shift's score is the share of counted pixels within 10 grey levels of each other. Search at quarter size, then refine by ±4 px at full size. `Found` needs: at least 200 counted pixels, at least 8% overlap, best score at least 0.6, and at least 0.1 better than the best score more than 3 px away. An unchanged picture that is not blank returns `(0, 0, true)` directly, before the uniqueness rule. `ScrollFollower` keeps a reference frame; when a found shift leaves less than half overlapping, the current frame becomes the new reference and the offset accumulates. It also keeps the first frame and tries it when lost.

- [ ] **Step 4: Run `dotnet test --filter Tracking`.** Expected: all passed; one `Estimate` on 600x1200 takes 25 ms or less in Release
- [ ] **Step 5: Write and run `Sarv.Proof scroll`**

  It draws a circle where the owner's pointer is, follows that window for 40 seconds, and prints state, offset and delay. The owner scrolls in a browser article, a PDF and a code editor, one run each. Pass: the circle is back on its spot within 100 ms of scrolling stopping, and it never settles on the wrong thing. If one kind of app fails, `Lost` must be reported there; that is acceptable and is written down.

- [ ] **Step 6: Record results per app; commit** `feat: follow scrolling content`

---

### Task 5: The drawing script

**Files:** Create `docs/script-format.md`, `src/Sarv.Core/Script/ScriptCommand.cs`, `src/Sarv.Core/Script/ScriptParser.cs`, `tests/Sarv.Core.Tests/ScriptParserTests.cs`

**Interfaces:**
- Produces: `const int ScriptFormat.Version = 1`; the records below; and

```csharp
public sealed class ScriptParser
{
    public IReadOnlyList<ScriptCommand> Feed(string chunk);   // commands completed by this chunk
    public IReadOnlyList<ScriptCommand> Complete();           // the last line, if it had no newline
    public IReadOnlyList<SkippedLine> Skipped { get; }        // record SkippedLine(string Text, string Reason)
}
```

| JSON line | Record (all derive from `abstract record ScriptCommand`) |
|---|---|
| `{"say":"..."}` | `Say(string Text)` |
| `{"circle":[cx,cy,rx,ry]}` | `Circle(Pt Center, double Rx, double Ry, string? Label, string? Target)` |
| `{"box":[x,y,w,h]}`, `{"highlight":[x,y,w,h]}` | `Box(RectD Rect, bool Filled, string? Label, string? Target)` |
| `{"underline":[x1,y1,x2,y2]}` | `Underline(Pt From, Pt To, string? Target)` |
| `{"arrow":[[x,y],...]}`, `{"line":[[x,y],...]}`, `{"path":[[x,y],...],"closed":true}` | `Polyline(PolylineKind Kind, IReadOnlyList<Pt> Points, bool Closed, string? Label)` |
| `{"text":"...","at":[x,y]}` | `WrittenText(string Text, Pt At)` |
| `{"label":"...","at":[x,y],"to":[x,y]}` (only when no shape key is present) | `PointedLabel(string Text, Pt At, Pt? To)` |
| `{"board":"open"}` | `OpenBoard()` |
| `{"heading":"..."}`, `{"note":"..."}`, `{"fact":"..."}` | `BoardText(BoardTextKind Kind, string Text)` |
| `{"definition":{"term","meaning"}}` | `Definition(string Term, string Meaning)` |
| `{"formula":{"latex","note"?}}` | `Formula(string Latex, string? Note)` |
| `{"table":{"columns":[],"rows":[[]]}}` | `Table(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows)` |
| `{"steps":["..."]}` | `Steps(IReadOnlyList<string> Items)` |
| `{"sketch":{"size":[w,h],"commands":[...]}}` | `Sketch(double Width, double Height, IReadOnlyList<ScriptCommand> Commands)`, screen commands only |
| `{"picture":{"search","caption"}}` | `Picture(string Search, string Caption)` |
| `{"model3d":{...}}`, `{"model2d":{...}}`, `{"simulation":{...}}` | `Generate(GenerateKind Kind, Brief Brief)`; `Brief(string Title, string Purpose, string Level, IReadOnlyList<string> MustInclude, IReadOnlyList<string> Interactions)` |
| `{"question":{"id","type","text","options"?,"answer","hint"}}` | `Question(string Id, QuestionType Type, string Text, IReadOnlyList<string> Options, string Answer, string Hint)`; types `choice`, `short`, `diagram`, `recall` |
| `{"feedback":{"id","correct","text"}}` | `Feedback(string Id, bool Correct, string Text)` |
| `{"result":{"score","total","weak":[]}}` | `QuizResult(int Score, int Total, IReadOnlyList<string> WeakTopics)` |

- [ ] **Step 1: Write the failing tests**

```csharp
static IReadOnlyList<ScriptCommand> Parse(string s) { var p = new ScriptParser(); return [.. p.Feed(s), .. p.Complete()]; }

[Fact] public void A_line_split_across_chunks_arrives_once_whole()
{
    var p = new ScriptParser();
    Assert.Empty(p.Feed("{\"circle\":[510,3"));
    var c = Assert.IsType<Circle>(Assert.Single(p.Feed("50,90,90],\"label\":\"Nucleus\"}\n")));
    Assert.Equal((new Pt(510, 350), "Nucleus"), (c.Center, c.Label));
}
[Fact] public void One_bad_line_does_not_stop_the_answer()
{
    var p = new ScriptParser();
    Assert.Equal(2, p.Feed("{\"say\":\"a\"}\n{\"circle\":[1,2}\n{\"say\":\"b\"}\n").Count);
    Assert.Single(p.Skipped);
}
[Fact] public void Code_fences_and_prose_are_passed_over() =>
    Assert.IsType<Say>(Assert.Single(Parse("Here you go:\n```json\n{\"say\":\"hi\"}\n```\n")));
[Theory]
[InlineData("{\"circle\":[1,2,-3,4]}")] [InlineData("{\"arrow\":[[1,2]]}")] [InlineData("{\"clear\":true}")] [InlineData("{\"box\":[1,2,3]}")]
public void Impossible_or_unknown_commands_are_skipped(string line) => Assert.Empty(Parse(line));
[Fact] public void Hindi_text_is_kept() => Assert.Equal("यह केंद्रक है", ((Say)Parse("{\"say\":\"यह केंद्रक है\"}")[0]).Text);
[Fact] public void A_label_on_a_shape_is_not_a_separate_label() => Assert.IsType<Circle>(Assert.Single(Parse("{\"label\":\"x\",\"circle\":[1,2,3,4]}")));
[Fact] public void A_sketch_cannot_open_the_board() =>
    Assert.Empty(((Sketch)Parse("{\"sketch\":{\"size\":[10,10],\"commands\":[{\"board\":\"open\"}]}}")[0]).Commands);
```

  Also one test per table row that parses the row's example and checks every field.

- [ ] **Step 2: Run `dotnet test --filter Script`.** Expected: build error
- [ ] **Step 3: Implement with `System.Text.Json`; write the table and rules into `docs/script-format.md`**
- [ ] **Step 4: Run `dotnet test --filter Script`.** Expected: all passed
- [ ] **Step 5: Commit** `feat: drawing script version 1`

---

### Task 6: Scenes and ink

**Files:** Create `src/Sarv.Core/Scenes/Scene.cs`, `SceneItem.cs`, `SceneFile.cs`, `src/Sarv.Ink/StrokeBuilder.cs`, `StrokeClock.cs`, `TextReveal.cs`, `InkRenderer.cs`, `tests/Sarv.Core.Tests/SceneTests.cs`, `tests/Sarv.Ink.Tests/StrokeTests.cs`, `tests/Sarv.Ink.Tests/TextRevealTests.cs`

**Interfaces:**
- Consumes: `ScriptCommand` records, `Pt`, `RectD`, `OverlayWindow.Render`
- Produces:
  - `sealed record Anchor(long WindowId, RectD WindowAtDrawing)`
  - `sealed record SceneItem(Guid Id, Guid AnswerId, ScriptCommand Command, Anchor? Anchor)`; commands here are already in screen pixels
  - `sealed class Scene` with `IReadOnlyList<SceneItem> Items`, `SceneItem Add(Guid answerId, ScriptCommand command, Anchor? anchor)`, `bool UndoLastAnswer()`, `void Clear()`, `event Action? Changed`
  - `static class SceneFile { static string Write(Scene s); static Scene Read(string json); }` with `"version": 1`; an unknown version throws `NotSupportedException`
  - `sealed record Stroke(IReadOnlyList<Pt> Points, double Width, double Length)`
  - `static class StrokeBuilder { static IReadOnlyList<Stroke> Build(ScriptCommand command, int seed); }`
  - `sealed class StrokeClock(IReadOnlyList<Stroke> strokes, double pixelsPerSecond = 900)` with `double VisibleLength(int stroke, TimeSpan elapsed)`, `TimeSpan Duration`
  - `static class TextReveal { static IReadOnlyList<string> Units(string text); }`
  - `sealed class InkRenderer(ID2D1DeviceContext context)` with `void Draw(SceneItem item, TimeSpan sinceStart, float opacity)`

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Undo_removes_the_whole_last_answer()
{
    var s = new Scene(); var first = Guid.NewGuid(); var second = Guid.NewGuid();
    s.Add(first, C, null); s.Add(second, C, null); s.Add(second, C, null);
    Assert.True(s.UndoLastAnswer());
    Assert.Equal(first, Assert.Single(s.Items).AnswerId);
}
[Fact] public void Every_command_survives_saving() => Assert.Equal(Sample.Items, SceneFile.Read(SceneFile.Write(Sample)).Items, ItemComparer);

[Fact] public void The_same_seed_draws_the_same_circle() =>
    Assert.Equal(StrokeBuilder.Build(C, 7)[0].Points, StrokeBuilder.Build(C, 7)[0].Points);
[Fact] public void A_hand_drawn_circle_stays_close_to_the_real_one() =>
    Assert.All(StrokeBuilder.Build(new Circle(new(0, 0), 100, 100, null, null), 7)[0].Points,
        p => Assert.InRange(Math.Sqrt(p.X * p.X + p.Y * p.Y), 94, 106));
[Fact] public void Strokes_are_drawn_one_after_another()
{
    var clock = new StrokeClock([S(900), S(900)]);
    Assert.Equal(450, clock.VisibleLength(0, TimeSpan.FromSeconds(.5)), 1.0);
    Assert.Equal(0, clock.VisibleLength(1, TimeSpan.FromSeconds(.5)));
    Assert.Equal(TimeSpan.FromSeconds(2), clock.Duration);
}
[Theory]
[InlineData("Cell", new[] { "C", "e", "l", "l" })]
[InlineData("क्षेत्र", new[] { "क्षे", "त्र" })]
[InlineData("हिन्दी", new[] { "हि", "न्दी" })]
public void Text_is_revealed_in_whole_written_units(string text, string[] units) => Assert.Equal(units, TextReveal.Units(text));
```

- [ ] **Step 2: Run `dotnet test --filter "Scene|Stroke|TextReveal"`.** Expected: build error
- [ ] **Step 3: Implement**

  `Units` starts from `StringInfo` text elements, then joins a unit to the next while it ends in a virama (U+094D), with or without a following U+200D. `InkRenderer` lays out the full text once with DirectWrite and reveals it unit by unit, so joined letters never change shape while being written. Use the installed `Segoe Print` (Latin) and `Nirmala UI` (Devanagari) for now; the final fonts are chosen in stage 1.

- [ ] **Step 4: Run the same tests.** Expected: all passed
- [ ] **Step 5: Add `Sarv.Proof draw`**, which draws one of each screen command plus the labels "Nucleus" and "केंद्रक" on the overlay. The owner confirms that it looks hand-drawn and the Hindi is written correctly
- [ ] **Step 6: Commit** `feat: scenes and hand-drawn ink`

---

### Task 7: AI interface and Claude Code

**Files:** Create `src/Sarv.Core/Ai/AiTypes.cs`, `src/Sarv.AI/ClaudeCode/ClaudeCodeConnection.cs`, `ClaudeCodeConversation.cs`, `IJsonLineProcess.cs`, `JsonLineProcess.cs`, `tests/Sarv.AI.Tests/ClaudeCodeConversationTests.cs`, `tests/Sarv.AI.Tests/recordings/*.jsonl`

**Interfaces:**
- Produces:

```csharp
public sealed record AiImage(byte[] Png, int Width, int Height);
public sealed record AiTurn(string Text, AiImage? Image);
public sealed record AiOptions(string Instructions, string Model);
public enum AiFailure { NotInstalled, SignedOut, Offline, UsageLimit, Refused, Stopped, Unknown }
public sealed class AiException(AiFailure failure, string detail) : Exception(detail) { public AiFailure Failure => failure; }
public sealed record AiStatus(bool Ready, AiFailure? Problem, string Detail);
public interface IAiConnection
{
    string Id { get; }
    Task<AiStatus> CheckAsync(CancellationToken ct);
    Task<IAiConversation> StartAsync(AiOptions options, CancellationToken ct);
}
public interface IAiConversation : IAsyncDisposable
{
    IAsyncEnumerable<string> SendAsync(AiTurn turn, CancellationToken ct);   // text chunks, as they arrive
}
```

  Internal: `interface IJsonLineProcess : IAsyncDisposable { Task WriteAsync(string line, CancellationToken ct); IAsyncEnumerable<string> ReadAsync(CancellationToken ct); }`

- [ ] **Step 1: Record real conversations**

  Run Claude Code with the arguments in step 4 on a drawn test picture and save its output for: a normal answer, and two turns in a row. Remove session ids, folder paths and account details from the recordings before saving them. Write the signed-out, usage-limit and early-exit recordings by hand from the same message shapes.

- [ ] **Step 2: Write the failing tests** against a fake `IJsonLineProcess` that replays a recording

```csharp
[Fact] public async Task Text_arrives_in_pieces_in_order()          // joined pieces equal the recorded answer; more than one piece
[Fact] public async Task The_picture_is_sent_before_the_question()  // written line: content[0].type == "image", content[1].text == question
[Fact] public async Task A_second_question_uses_the_same_process()  // process factory called once for two turns
[Fact] public async Task Signed_out_is_reported_as_signed_out()     // AiException.Failure == SignedOut
[Fact] public async Task An_early_exit_is_reported_and_the_next_question_works()
    // first SendAsync throws AiException(Unknown) after yielding the text so far; the second succeeds, factory called twice
[Fact] public async Task Cancelling_interrupts_and_the_next_question_works()
    // an "interrupt" control request is written; no text from the cancelled answer appears in the next one
```

- [ ] **Step 3: Run `dotnet test --filter ClaudeCode`.** Expected: build error
- [ ] **Step 4: Implement**

  These arguments were tested on Claude Code 2.1.358 on 2026-12-31. The interrupt message below was not; confirm it
  first, and if it does not work, always restart the process on cancel.

```
claude -p --model <model> --effort low --input-format stream-json --output-format stream-json --verbose
  --include-partial-messages --system-prompt <instructions> --tools "" --setting-sources ""
  --strict-mcp-config --disable-slash-commands --no-session-persistence
```

  Text is in `stream_event` messages at `event.delta.text`; a `result` message ends the turn. A question is one line: `{"type":"user","message":{"role":"user","content":[image, text]}}`. Interrupt with `{"type":"control_request","request_id":"<id>","request":{"subtype":"interrupt"}}`; if no `result` arrives within 2 s, stop only the process this conversation started and start a new one. The working folder is a new empty folder under the app's private data. `CheckAsync` finds `claude` on `PATH`, runs `claude --version`, then `claude auth status`.

- [ ] **Step 5: Run `dotnet test --filter ClaudeCode`.** Expected: all passed
- [ ] **Step 6: Commit** `feat: AI interface and Claude Code connection`

---

### Task 8: Time the whole path

**Files:** Create `src/Sarv.Windows/WhisperRecognizer.cs`, `proof/Sarv.Proof/SpeechProof.cs`, `proof/Sarv.Proof/AskProof.cs`, `proof/Sarv.Proof/assets/plant-cell.png` (drawn by code, 1920x1200)

**Interfaces:**
- Consumes: everything above
- Produces: `sealed class WhisperRecognizer(string modelPath) : IAsyncDisposable` with `Task WarmUpAsync(CancellationToken ct)`, `Task<string> TranscribeAsync(ReadOnlyMemory<float> mono16k, CancellationToken ct)`

**Needs the owner's yes before step 2:** downloading two speech models from `https://huggingface.co/ggerganov/whisper.cpp` into `E:\Sarv\.tools\models`: `ggml-small-q5_1.bin` (190 MB) and `ggml-large-v3-turbo-q5_0.bin` (574 MB).

- [ ] **Step 1: Implement `WhisperRecognizer`**: multilingual, automatic language detection, graphics card through Vulkan with the processor as fallback
- [ ] **Step 2: Download both models; add a check of each file's SHA-256 against the value published on its Hugging Face page**
- [ ] **Step 3: Write `Sarv.Proof speech`**

  `--record <name>` records 5 seconds from the microphone when the owner starts it. Without it, every recording in `.tools/recordings` is transcribed by both models, on the graphics card and on the processor, printing text and time. The owner records three sentences: English, Hindi and mixed. Recordings stay in `.tools`, which git ignores.

- [ ] **Step 4: Pick the model**

  Use the smallest model whose text for all three the owner accepts and whose time is 800 ms or less on the graphics card. Record processor-only times too, since many students have no graphics card.

- [ ] **Step 5: Write and run `Sarv.Proof ask`**

  It fills the screen with `plant-cell.png`, takes a recorded question, and runs: transcribe, `CaptureWithout`, Claude Code, `ScriptParser`, `PixelMap`, `Scene`, `InkRenderer`. The AI's instructions are the screen commands from `docs/script-format.md`, "start with one short say line, then draw at once", and "answer in the language of the question". It prints the time since key release for: text ready, picture ready, first AI text, first command, first stroke; and whether each circle covers its part. Run 5 questions each with `claude-haiku-5-5` and `claude-sonnet-5-6`.

  Goal: the first line, spoken or drawn, starts within 2.5 s in at least 4 of 5. Target for circles: 90% cover the right part.

- [ ] **Step 6: Record all numbers and the chosen model; commit** `feat: measure the full question path`

---

### Task 9: WinUI start-up and stage report

**Files:** Create `src/Sarv.Shell/` (`App.xaml`, `MainWindow.xaml` and their code), finish `docs/superpowers/results/stage-0.md`, create `README.md`

**Interfaces:**
- Produces: a WinUI 3 app that builds and starts with only the `dotnet` command, ready for the island work

- [ ] **Step 1: Create `Sarv.Shell`**

  `UseWinUI` on, `WindowsPackageType` `None`, `WindowsAppSDKSelfContained` true, `EnableMsixTooling` true, x64. Packaging for the Copilot key comes in stage 5. One window showing "Sarv" in both scripts: `Sarv` and `सर्व`.

- [ ] **Step 2: Build and start it**

  Run: `dotnet build src/Sarv.Shell -c Release`, then start the built `Sarv.Shell.exe`
  Expected: the window appears with both words shown correctly. Record its memory use after 30 s against the 250 MB limit

- [ ] **Step 3: Run every test:** `dotnet test -c Release`. Expected: all passed
- [ ] **Step 4: Finish `stage-0.md`** with one row per proof (goal, measured, pass or fail, decision) and a list of anything stage 1 must do differently. `README.md` covers set-up, building, tests and the proof commands
- [ ] **Step 5: Commit** `feat: shell starts; stage 0 report`

## Finishing

Stage 1 sessions start only when the owner has seen `stage-0.md`. If the overlay failed both ways, stop. If scroll following or speed missed its goal, the report says so with the recommended change, and the owner decides.
Codex, the Anthropic API, key handling, the island and the 20-picture accuracy set are stage 1.
