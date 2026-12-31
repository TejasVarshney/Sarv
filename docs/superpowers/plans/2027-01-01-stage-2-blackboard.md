# Stage 2: The Blackboard Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Also use frontend-design and ui-animation (tasks 3, 8) and superpowers:writing-skills (task 4).

**Goal:** When the student wants depth, the screen softly gives way to a full-screen dot-grid blackboard where the teacher writes notes, formulas, sketches and pictures live while speaking, and which the student can edit, save, reopen and export.

**Architecture:** The board's content, layout and file live in `Sarv.Core/Boards` without any UI. `Sarv.Ink` turns a block into ink with the same pen as on the screen. A new project `Sarv.Board` shows it in a WinUI window: one Direct2D surface for the board, WinUI controls only for the toolbar and for typing. The existing `Teacher` leads the answer on the board too; the `Tutor` gets a second conversation, Deep.

**Tech Stack:** C# / .NET 10, WinUI 3 (Windows App SDK 2.7.2), Vortice 3.9.0, CSharpMath.Rendering 0.5.1 (new, for formulas), xUnit v3.

**Spec:** `docs/superpowers/specs/2026-12-31-sarv-teaching-app-design.md`, sections 4.3, 5.2 to 5.4, 5.7. Read also `docs/script-format.md` and `docs/superpowers/results/owner-round-1.md`.

## What was tried before this plan (2027-01-01, on the owner's PC)

| Question | Result | What the plan does with it |
|---|---|---|
| Can our pen draw inside a WinUI window? | Yes, through a swap chain in a `SwapChainPanel`, with WinUI controls above it. 120 drawings and the dots at 1920x1200: 60 frames/s, 3.8 ms each | Task 3 is built this way. No web view for notes |
| How long does it take to open? | 2.7 s for the first graphics device | The device is made in advance, after the island is ready |
| What does it cost? | About 60% of one core while drawing every frame | Draw only while something changes; finished ink goes into a picture |
| Where do pictures come from? | The search of Wikimedia Commons said "too busy" three times out of three. The pictures of a Wikipedia article, asked by its title, came in 1.0 s with licence and author | Task 6 asks Wikipedia by article title. The files are mostly the same ones from Commons |
| How are formulas drawn? | CSharpMath (MIT, 0.9 MB in all) gives outlines through an interface we implement | Task 2 draws them with Direct2D in chalk |

## Global Constraints

- Everything of stage 1 stays as it is: hold to talk, drawings that stay on their spot, Kokoro, island. `DrawingsFollow` stays off.
- "Full screen on the monitor in use, fading and settling in over about 400 ms. Deep slate board, soft dots only (no lines), chalk-like colours." Windows' setting for less motion is respected.
- "The AI sends content, not positions; the app lays it out in columns that flow downwards, so notes never overlap."
- "Notes are quick notes: short lines, one idea each, not paragraphs."
- The AI has no command that removes anything. It may change a block; the student can undo that.
- The board never opens by itself: only when the student asks for depth or for something that needs it, or clicks.
- "A screenshot reaches the disk only when the student presses Save, or chooses 'Keep screenshot' on a board."
- English and Hindi everywhere; Devanagari is written by whole syllable.
- First sentence at most 8 words, as on the screen. Dark board by default.
- Testing phase, at the owner's wish: no age rules or adult controls now; note them in `docs/before-shipping.md`.
- `. .\tools\dev.ps1` before any `dotnet` command; Release builds; 0 warnings; no user name, project name or email in any web request. Never push.
- Build and test: `dotnet build Sarv.slnx -c Release`, then the test projects at the same time with `--no-build`.

## Calls made here

- **Board size.** A board is as wide as the window it was made in and grows downwards in pages of that height, with as many columns of 560 as fit. Its page size is saved, so it looks the same on another monitor.
- **"Clear" on the board** starts a new board. The old one stays in Boards, so nothing is lost by a misheard word.
- **Screen drawings** are hidden while the board is open and come back as they were.
- **Deep** is the same AI as Quick until the student chooses another.
- **Export** draws the pages into a small PDF writer of our own: pictures of the pages, not selectable text.
- **Names.** The class is `Blackboard`, because `Board` would be hidden by the namespace `Sarv.Board`.
- **Models and simulations** (stage 3) and quizzes (stage 4) are not in this plan. If the AI sends one, the line is left out and logged; the board skill does not offer them.

## Review Focus

1. The student asks something new while the board is still being written: the old answer stops, its half-written block is finished, the new one goes below. (Task 5)
2. Broken or unknown LaTeX, or a formula wider than its column. (Task 2)
3. No internet, or no picture of that name: the lesson goes on, and no empty frame stays. (Task 6)
4. The PC sleeps, the graphics card is reset or the monitor is unplugged while the board is open: the board is still there, with everything on it. (Task 3)
5. Sarv is ended by force, or the disk is full, during autosave: the last good file stays readable. (Task 7)

## Files

| File | Job |
|---|---|
| `src/Sarv.Core/Boards/Blackboard.cs`, `BoardLayout.cs`, `BoardFile.cs`, `IBoardStage.cs`, `DepthWish.cs` | What is on a board, where it goes, its file, what the teacher needs from it, when it is wanted |
| `src/Sarv.Ink/BlockInk.cs`, `BlockMaker.cs`, `FormulaInk.cs`, `Chalk.cs` | A block as ink: parts, sizes, formulas, colours |
| `src/Sarv.Board/BlackboardWindow.cs`, `BoardSurface.cs`, `BoardView.cs`, `BoardStage.cs`, `BoardTools.cs`, `PageMaker.cs`, `PdfWriter.cs` | The window, its Direct2D surface, camera and hit-testing, the `IBoardStage`, toolbar, export |
| `src/Sarv.Board/Pictures/WikipediaPictures.cs` | Finding pictures |
| `src/Sarv.Board/BoardKeeper.cs` | Autosave and the list of boards |
| `skills/board-notes/SKILL.md` | What good notes are |
| `src/Sarv.Shell/BoardWindow.*` → `SlateWindow.*` (`BoardPage` → `SlatePage`) | The settings window gives up the name; it was never the blackboard |

---

### Task 1: Boards without a screen

**Files:** Create the five files in `src/Sarv.Core/Boards/`, `src/Sarv.Core/Geometry/SizeD.cs`. Modify `Script/ScriptCommand.cs`, `ScriptParser.cs`, `ScriptWriter.cs`, `docs/script-format.md`. Test: `tests/Sarv.Core.Tests/Boards/*Tests.cs`, `ScriptParserTests.cs`.

**Interfaces, produces:**

```csharp
public readonly record struct SizeD(double Width, double Height);
public sealed record OfferBoard : ScriptCommand;                               // {"board":"offer"}
public sealed record Change(string Block, ScriptCommand To) : ScriptCommand;   // {"change":"b3","to":{"note":"..."}}
public sealed record Prefer(string Text) : ScriptCommand;                      // {"prefer":"short notes"}

public enum Writer { Teacher, Student }
public sealed record PenStroke(IReadOnlyList<Pt> Points, string Colour, double Width);
public sealed record PictureData(byte[] Png, int Width, int Height, string Credit, string? Source);
public sealed record BoardBlock(string Id, Guid Answer, Writer By, ScriptCommand Content)
{ public Pt? PinnedAt { get; init; } public PictureData? Picture { get; init; } public IReadOnlyList<PenStroke> Strokes { get; init; } = []; }
public sealed record TalkLine(bool IsStudent, string Text);
public sealed record BoardState(Guid Id, string Title, DateTimeOffset Made, SizeD Page,
    IReadOnlyList<BoardBlock> Blocks, IReadOnlyList<PenStroke> Strokes, IReadOnlyList<TalkLine> Talk);

public sealed class Blackboard(BoardState state)   // one thread; every change keeps the state before it for Undo
{ public BoardState State { get; } public event Action? Changed;
  public BoardBlock Add(Guid answer, Writer by, ScriptCommand content);        // ids "b1", "b2", ... never reused
  public bool Replace(string id, ScriptCommand content); public bool SetPicture(string id, PictureData picture);
  public bool Pin(string id, Pt at); public bool Remove(string id);
  public void AddStroke(PenStroke stroke, string? block); public void AddTalk(TalkLine line);
  public bool Undo(); public static bool IsBlock(ScriptCommand content); }

public static class BoardLayout
{ public const double Column = 560, Gap = 48, Margin = 64, Between = 24;
  public static int Columns(SizeD page);
  public static IReadOnlyDictionary<string, RectD> Place(IReadOnlyList<BoardBlock> blocks, Func<BoardBlock, SizeD> size, SizeD page); }

public static class BoardFile { public static void Write(Stream to, BoardState board); public static BoardState Read(Stream from); }
public static class DepthWish { public static bool IsIn(string question); }

public sealed record BoardSight(Guid Id, string Title, IReadOnlyList<(string Id, Writer By, ScriptCommand Content)> Blocks);
public interface IBoardStage : IDisposable
{ event Action? Changed; bool IsOpen { get; } MonitorInfo? Monitor { get; } BoardSight Sight { get; }
  Task OpenAsync(MonitorInfo monitor, ScreenPicture? from, CancellationToken ct); // ends when it is on the screen; the last board of this run, or a new one
  bool CanKeepScreen { get; } void KeepScreen();                               // puts `from` on the board; until then it is only in memory
  Task WriteAsync(Guid answer, ScriptCommand command, CancellationToken ct);   // ends when written; cancelling finishes the block at once
  void AddTalk(TalkLine line); void Undo(); void StartNew(); void Close(); }
```

`BoardLayout.Place`, for each block in order: a pinned one stays at `PinnedAt`. Any other goes at the cursor; if it would touch a pinned block, the cursor goes to `Between` below that one and it is tried again; if it would pass the page's bottom margin, it goes to the next column, and after the last column to the next page. A heading also goes on when less than 160 is left. A block higher than a page gets a column of its own and its real height; `BlockMaker` keeps blocks below that.

- [ ] **Step 1: Failing tests for script and depth**

```csharp
[Fact] void Offer() => Assert.Equal(new OfferBoard(), One("""{"board":"offer"}"""));
[Fact] void Change_holds_a_board_command() => Assert.Equal(new Change("b3", new BoardText(BoardTextKind.Note, "Short")), One("""{"change":"b3","to":{"note":"Short"}}"""));
[Theory, InlineData("""{"change":"b3","to":{"say":"x"}}"""), InlineData("""{"change":"","to":{"note":"x"}}"""), InlineData("""{"change":"b3"}""")] void Bad_change_is_skipped(string line);
[Fact] void Prefer() => Assert.Equal(new Prefer("short notes"), One("""{"prefer":"short notes"}"""));
// every new command also goes through the round trip in SceneTests
[Theory, InlineData("Explain this in depth", true), InlineData("go deeper", true), InlineData("teach me this properly", true),
 InlineData("make notes on this", true), InlineData("इसे विस्तार से समझाओ", true), InlineData("iske notes banao", true),
 InlineData("What is the depth of this lake?", false), InlineData("What does this note say?", false), InlineData("Where is the nucleus?", false)]
void Depth(string question, bool wanted) => Assert.Equal(wanted, DepthWish.IsIn(question));
```

- [ ] **Step 2: Failing tests for board, layout and file**

```csharp
// page 1512x960 gives 2 columns. Sizes are given, not measured.
[Fact] void Flows_down_then_right_then_to_the_next_page();   // five blocks of 560x400: x 64,64,672,672,64; y 64,488,64,488,1024
[Fact] void A_pinned_block_stays_and_others_go_around();     // pinned (64,200) 560x100; two flowing 560x120: y 64 and 324
[Fact] void A_heading_does_not_stay_alone_at_the_bottom();   // 760 used, a heading of 60: x 672, y 64
[Fact] void No_two_flowing_blocks_ever_overlap();            // 200 random boards with a fixed seed, pinned blocks among them
[Fact] void Ids_are_not_used_again_after_remove();           // b1, b2, remove b2, add: b3
[Fact] void Undo_brings_back_a_changed_block();              // Replace then Undo gives the old text; a second Undo removes the block
[Fact] void Changing_a_block_that_is_not_there_does_nothing(); // false, no Changed
[Fact] void A_file_gives_back_everything();                  // blocks of every kind, Hindi, picture bytes, strokes, pins, talk
[Fact] void A_damaged_file_says_so();                        // cut in half: InvalidDataException; version 99: NotSupportedException
```

- [ ] **Step 3:** Run them. Expected: they do not compile.
- [ ] **Step 4:** Implement. `BoardFile` is a zip like `SavedDrawingFile`: `board.json`, version 1, and `picture-b3.png`; ending `.sarvboard`. `ScriptFormat.Version` becomes 2. `DepthWish` matches whole phrases after `SpokenCommand`'s way of plain text, with the phrases above, "in detail", "step by step in depth", "open the board", "ब्लैकबोर्ड", "नोट्स बनाओ", "gehrai se".
- [ ] **Step 5:** Core tests. Expected: all pass, 247 old ones included. Commit `feat: boards, their layout and their file`.

---

### Task 2: Blocks as ink

**Files:** Create `src/Sarv.Ink/BlockMaker.cs`, `BlockInk.cs`, `FormulaInk.cs`, `Chalk.cs`. Modify `InkStyle.cs` (`TextSize` and `LineWidth` can be set with `init`; the values of today stay the default), `Directory.Packages.props`, `Sarv.Ink.csproj` (CSharpMath.Rendering 0.5.1). Test: `tests/Sarv.Ink.Tests/BlockTests.cs`, `FormulaTests.cs`.

**Interfaces.** Consumes Task 1. Produces:

```csharp
public sealed record Chalk(string Board, string Dot, string Text, string Heading, string Fact, string Term, string Formula, string Student)
{ public static Chalk Dark { get; } public static Chalk Light { get; } }
public sealed class BlockInk : IDisposable
{ public SizeD Size { get; } public TimeSpan Duration { get; }
  public void Draw(ID2D1DeviceContext context, Pt at, TimeSpan sinceStart, float opacity); }
public sealed class BlockMaker(ID2D1DeviceContext context, Chalk chalk) : IDisposable
{ public BlockInk Make(BoardBlock block, double width, double mostHeight); }
```

How each kind looks, in text sizes at scale 1: heading 38 with a hand-drawn line under it; note 24 with a small dash before it; fact 25 in the fact colour inside a hand-drawn box; definition: term 26 in its colour, meaning 24 under it; formula 32, centred, its note 20 under it; table 21 with hand-drawn lines, columns by content; steps 24 with the numbers in circles; sketch drawn from its commands, scaled to the column; picture with a thin frame, caption 20, credit 13. Dark: board `#14211F`, dots white at 13%, text `#F2EFE4`, heading `#FFD479`, fact `#8FE3B0`, term `#8CC8FF`, formula `#FFFFFF`, student `#FFB3C7`.

- [ ] **Step 1: Failing tests**

```csharp
[Theory] /* every kind of block, English and Hindi */ void Has_a_size_within_its_column(BoardBlock block); // 0 < Width <= 560, Height > 0, Duration > 0
[Fact] void Long_text_wraps_and_grows_downwards();       // 300 letters: Width <= 560, higher than 3 lines
[Fact] void A_table_of_40_rows_is_shrunk_to_a_page();    // Height <= mostHeight
[Fact] void The_same_block_gives_the_same_picture();     // drawn twice, equal bytes
[Fact] void Nothing_is_drawn_at_the_start_and_all_at_the_end(); // ink pixels: 0 at 0 s; the same at Duration and one hour later
[Theory, InlineData(@"\frac{-b \pm \sqrt{b^2-4ac}}{2a}"), InlineData(@"\int_0^\infty e^{-x^2}\,dx = \frac{\sqrt{\pi}}{2}"), InlineData(@"\nabla \cdot \vec{E} = \frac{\rho}{\varepsilon_0}"),
 InlineData(@"\sum_{n=1}^{\infty} \frac{1}{n^2}"), InlineData(@"\begin{pmatrix} a & b \\ c & d \end{pmatrix}"), InlineData(@"\text{CO}_2 + \text{H}_2\text{O}"), InlineData(@"\lim_{x \to 0} \frac{\sin x}{x} = 1")]
void Formulas_are_typeset(string latex);                 // FormulaInk.IsTypeset
[Theory, InlineData(@"\frac{1"), InlineData(@"\unknown{x}"), InlineData("")] void Broken_formulas_are_written_as_text(string latex); // IsTypeset false, still has ink unless empty
[Fact] void A_wide_formula_is_shrunk_to_its_column();    // 40 terms: Width <= 560
```

- [ ] **Step 2:** Run them. Expected: they do not compile.
- [ ] **Step 3:** Implement. Text and shapes go through `PreparedInk` and `InkRenderer`, so handwriting and Hindi stay as they are. `FormulaInk` derives from `MathPainter` and collects its outlines through `ICanvas` into Direct2D geometries; it appears from left to right in 1.5 s at most. If more than one of the seven formulas fails with 0.5.1, take 1.0.0-pre.2 of the same package and say so in the results.
- [ ] **Step 4:** Ink tests. Expected: all pass. Command `board-blocks <png>` in `DrawingCommands.cs` draws one of each kind on the dark and the light board. Look at both: nothing cut off, nothing touching, Hindi whole.
- [ ] **Step 5:** Commit `feat: notes, formulas, tables and sketches as chalk`.

---

### Task 3: The board on the screen

**Files:** Create project `src/Sarv.Board` (WinUI library; Core, Ink, Vortice), `BoardSurface.cs`, `BoardView.cs`, `BlackboardWindow.cs`, `BoardStage.cs`; `tests/Sarv.Board.Tests`; `proof/Sarv.Proof/Commands/BoardCommands.cs`. Modify `Sarv.slnx`, `Sarv.Shell.csproj`, `Testing/` (`--test-board` obeying lines like the island), rename `BoardWindow` to `SlateWindow`.

**Interfaces.** Consumes Tasks 1 and 2. Produces `BoardStage : IBoardStage` with `BoardStage(DispatcherQueue ui, ISettingsStore settings, TimeProvider time)`, `Task GetReadyAsync()`, `Blackboard Current { get; }`; and `BoardView` (camera, no UI): `Pt ToBoard(Pt window)`, `Pt ToWindow(Pt board)`, `void Follow(RectD block)`, `void Zoom(double by, Pt around)` (0.4 to 3), `void Pan(double dx, double dy)`, `string? BlockAt(Pt board)`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] void Follows_the_writing();                 // a block below the window: visible in full, with 64 to spare
[Fact] void Does_not_follow_while_the_student_looks_elsewhere(); // after Pan, Follow does nothing until the next answer begins
[Fact] void Zoom_keeps_the_place_under_the_pointer();            // ToBoard(p) before == after, within 0.01
[Fact] void Zoom_stays_between_its_limits();
[Fact] void Cancelling_finishes_the_block_at_once();             // WriteAsync ends within 100 ms and the block is whole
[Fact] void A_block_that_cannot_be_drawn_is_left_out();          // the next one is written
```

- [ ] **Step 2:** Run them, see them fail, implement. The surface: swap chain for composition set on the panel through `ISwapChainPanelNative` (`63aad0b8-7c24-40ff-85a8-640d944cc325`), device from `MonitorGraphics.CreateDevice`, drawing on a thread of its own. Finished blocks go into a bitmap; without anything moving, nothing is drawn. On a reset or another scaling, the surface is made anew from the `Blackboard`. The window: borderless, exactly the monitor's bounds, not always on top; fades in from 0 to 1 while the content settles from 98.5% to 100% in 400 ms; without motion it just appears. Blocks that shift move in 200 ms. Close button top right.
- [ ] **Step 3:** Proof command `board`, which leads `Sarv.exe --test-board` for about 30 s and saves pictures:

| Check | Goal |
|---|---|
| From the call to the first frame, after `GetReadyAsync` | ≤ 150 ms, and shown in full after ≤ 600 ms |
| Frames while three blocks are written | 95% of gaps ≤ 17.5 ms |
| Processor use of the open, finished board over 5 s | < 2% of one core |
| Memory of the open board with 60 blocks | < 250 MB more than without |
| Graphics device thrown away while open | the same picture again within 2 s |
| Close | the window that was in front before is in front again |

- [ ] **Step 4:** Expected: all PASS. Look at the pictures, dark and light. Commit `feat: a full-screen blackboard that writes live`.

---

### Task 4: An AI that writes good notes

**Files:** Create `skills/board-notes/SKILL.md`. Modify `Tutor.cs`, `Instructions.cs`, `Wording.cs`, `skills/tutor/SKILL.md`, `Teaching/ITutor.cs`, `Settings/SarvSettings.cs`. Test: `InstructionsTests.cs`, `TutorTests.cs`.

**Interfaces.** Consumes Task 1. Produces: `TutorQuestion` gets a last parameter `BoardSight? Board = null` (not null means: ask Deep, answer on the board); `ITutor.PrepareAsync(bool forBoard, CancellationToken ct)`; `SarvSettings.Deep` (`AiChoice?`, null = same as Quick) and `Preferences` (`IReadOnlyList<string>`, at most 10); `Instructions.ForBoard(SarvSettings settings, int width, int height)`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] void A_board_question_goes_to_Deep();              // Quick claude-code/A, Deep claude-code/B: the conversation is started with B
[Fact] void Both_conversations_stay_open();               // screen, board, screen: two starts in all
[Fact] void Deep_is_told_what_was_said_on_the_screen();   // its first text holds the summary with the screen's question
[Fact] void Deep_knows_the_blocks_by_name();              // text holds: b3 {"note":"..."}
[Fact] void Preferences_reach_both();                     // "short notes" in both instructions
[Fact] void Screen_instructions_say_when_to_open_the_board(); // name {"board":"open"} and {"board":"offer"}
[Fact] void Board_instructions_hold_board_commands_only();    // no circle, highlight or underline outside a sketch; no model3d, question
[Fact] void Board_instructions_stay_under_1700_words();
```

- [ ] **Step 2:** Run them, see them fail, implement. Two `Talk`s, one for each kind; the memory is shared.
- [ ] **Step 3:** Write the skill with purpose, "Must include", "Avoid", "Output", "Example", "Before you send". It must fix: a heading first; then in turns one sentence and one to three blocks; 10 to 22 blocks for a lesson, at least 5 kinds among them; every note at most 14 words; the big idea as a fact; at least one sketch with 12 or more strokes for anything that has a shape or a process; one worked example with real numbers as steps; one common mistake as a fact; at the end what to remember. A picture only where a real photo or a detailed diagram says more than a sketch, with the English title of a Wikipedia article as `search`. `change` when the student asks to alter something that is there; `prefer` only when the student says how they always want it.
- [ ] **Step 4:** Command `board-lessons <connection> <model> <level> <name>` in `AiCommands.cs`, after the model of `lessons`: four lessons (photosynthesis from our cell picture, Ohm's law from our circuit, eigenvalues without a picture, "प्रकाश संश्लेषण विस्तार से समझाओ"), drawn into PNGs. Run it once with `claude-code claude-opus-5-6 PhD`. Goals: first line ≤ 5 s, every line readable, the counts of step 3 kept in 4 of 4. Look at the pictures and improve the skill until each looks like good notes (three rounds at most; it uses the owner's plan).
- [ ] **Step 5:** AI tests. Expected: all pass. Commit `feat: a second conversation for depth, and a skill for notes`.

---

### Task 5: From question to board

After this task the owner can use it.

**Files:** Modify `Teaching/Teacher.cs`, `Turn.cs`, `TeacherView.cs`, `Sarv.Fakes` (new `FakeBoardStage.cs`), `Parts.cs`, `SarvApp.cs`, `Logic/IslandLogic.cs`, `IslandView.cs`, `IslandPresenter.cs`, `Texts.cs`, `Resources.resw`. Test: `tests/Sarv.Core.Tests/TeacherBoardTests.cs`, `IslandLogicTests.cs`.

**Interfaces.** Consumes Tasks 1, 3, 4. Produces: `TeacherParts.Board` (`IBoardStage`); `Teacher.OpenBoard()`; `Teacher.GoDeeper()` (the last question again, on the board); `TeacherView.OffersBoard`; `IslandAction.Board`, `IslandAction.GoDeeper`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] void In_depth_goes_straight_to_the_board();         // DepthWish: the tutor is asked once, with Board set
[Fact] void The_AI_can_send_a_question_to_the_board();     // Quick answers OpenBoard: rest of Quick ignored, Deep asked with the same words and picture
[Fact] void An_offer_only_shows_a_button();                // OfferBoard: board stays closed, OffersBoard true; gone with the next question
[Fact] void Speech_and_writing_go_together();              // order in CallLog: say 1, write 1, say 2, write 2
[Fact] void On_an_open_board_every_question_is_for_it();   // no DepthWish needed; picture taken of the board's monitor
[Fact] void A_new_question_stops_the_writing();            // old WriteAsync cancelled, new blocks after it, none of the old answer follow
[Fact] void Escape_first_stops_then_closes();              // answering: stop, board stays; idle: Close
[Fact] void Clear_on_the_board_starts_a_new_one();         // StartNew, not Stage.Clear; "साफ करो" too
[Fact] void Screen_drawings_are_hidden_and_come_back();    // Hidden true after opening, as before after closing
[Fact] void Drawings_for_the_screen_are_left_out_on_the_board(); // a circle outside a sketch: not drawn anywhere
[Fact] void The_board_that_cannot_open_is_a_problem_with_retry();
[Fact] void The_island_keeps_its_size_over_the_board();    // our own full-screen window does not make it a line
```

- [ ] **Step 2:** Run them, see them fail, implement. While the board opens, Deep is asked already. `WatchEscape` is also on while the board is open. The island gets Board in its open state and "Go deeper" after an answer that offers it. `GetReadyAsync` runs 5 s after `LogNote.Ready`.
- [ ] **Step 3:** `whole --board`: the fake AI, spoken question "explain this in depth", real board. Goals: from the end of thinking to the first writing ≤ 1 s with the board opening; a drawing begins ≤ 150 ms after its sentence; Esc twice leaves the desktop as it was. Then `whole --app claude-code claude-opus-5-6 --board` once, on our own page: first writing ≤ 6 s after letting go.
- [ ] **Step 4:** All tests, `whole`, `island --start`. Expected: PASS, first sound on the screen not slower than 0.5 s. Commit `feat: go deeper on the blackboard`.

---

### Task 6: Pictures

**Files:** Create `src/Sarv.Board/Pictures/WikipediaPictures.cs`. Modify `BoardStage.cs`, `SarvSettings.cs` (`Pictures`, true), the privacy text. Test: `tests/Sarv.Board.Tests/WikipediaPicturesTests.cs` with stored answers.

**Interfaces.** Produces `interface IPictureFinder { Task<PictureData?> FindAsync(string search, string caption, CancellationToken ct); }`, `WikipediaPictures(HttpMessageHandler? handler = null)`.

It asks `en.wikipedia.org/w/api.php` for the images of the article with that title (`redirects=1`, `generator=images`, 40 at most, thumbnails 900 wide, licence, author, description); if there is no such article, `opensearch` gives the nearest title once. Out: smaller than 300 px (SVG: file names with icon, logo, symbol, flag, shackle, metro), no licence, other than JPEG, PNG or SVG. The best has the most words of the caption and search in its name and description; a tie goes to the first in the article. Only `https` addresses under `wikimedia.org` are downloaded, 8 MB at most, 6 s in all. User agent `teaching-app/1.0`, nothing else about the student. Asked 2 at a time.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] void Picks_the_picture_the_caption_names();      // Photosynthesis, "The light reactions in the thylakoid membrane": Thylakoid membrane 3.svg
[Fact] void Icons_and_small_pictures_are_left_out();
[Fact] void Credit_has_author_and_licence_as_plain_text(); // no HTML tags; "Name, CC BY-SA 4.0, Wikimedia Commons"
[Theory] /* no article, error answer, time-out, not a picture, other host */ void Gives_null(string answer);
[Fact] void A_missing_picture_becomes_its_caption();    // the block turns into a note; nothing waits for it
[Fact] void Switched_off_asks_nobody();
```

- [ ] **Step 2:** Run them, see them fail, implement. The writing goes on while a picture loads: its frame and caption are drawn first, the picture fades in.
- [ ] **Step 3:** Command `pictures`: ten real topics (mitochondrion, Krebs cycle, French Revolution, transistor, Taj Mahal, water cycle, supply and demand, black hole, DNA replication, Pythagorean theorem). Goals: 8 of 10 fit their caption (look at the sheet it makes), each ≤ 3 s. Commit `feat: pictures from Wikipedia's articles`.

---

### Task 7: Boards are kept

**Files:** Create `src/Sarv.Board/BoardKeeper.cs`. Modify `BoardStage.cs`, `SarvApp.cs`, `Logic/SettingsLogic.cs` (delete everything), island logic. Test: `tests/Sarv.Board.Tests/BoardKeeperTests.cs`.

**Interfaces.** Produces `BoardKeeper(string folder, TimeProvider time)`: `void Keep(BoardState board)` (2 s after the last change, and at once on close or quit), `IReadOnlyList<KeptBoard> List()`, `BoardState Open(string path)`, `Task FlushAsync()`; `record KeptBoard(string Path, string Title, DateTimeOffset Changed, bool IsDrawing)`; `event Action<string>? Failed`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] void Written_once_after_many_quick_changes();       // 20 changes in 1 s: one file, one write
[Fact] void Broken_off_writing_leaves_the_old_file();      // the stream fails halfway: the old board can be read, no other file stays
[Fact] void A_full_disk_is_said_once_and_tried_again();
[Fact] void Empty_boards_are_not_kept();
[Fact] void The_list_is_newest_first_and_leaves_out_damaged_ones_quietly();
[Fact] void Titles_make_safe_file_names();                 // "AC/DC: what?" and a Hindi title; two boards of the same title get two files
[Fact] void The_screen_picture_is_only_kept_when_chosen(); // OpenAsync with a picture: none in the file until KeepScreen()
[Fact] void A_saved_drawing_opens_as_a_picture_on_a_board(); // .sarv with two pages: two picture blocks
```

- [ ] **Step 2:** Run them, see them fail, implement. Folder `Documents\Sarv\Boards`, title = first heading. Written to a file beside it, then replaced. "Keep screenshot" is on the board's toolbar while the picture is still in memory. A reopened board gives Deep its kept talk as the summary.
- [ ] **Step 3:** The board's toolbar gets Boards: a list with title and day, saved drawings among them; also on the island beside Board. Checks use a folder of their own, never the owner's Documents. Commit `feat: boards save themselves and open again`.

---

### Task 8: The student's own hand

**Files:** Create `src/Sarv.Board/BoardTools.cs`. Modify `BlackboardWindow.cs`, `BoardView.cs`. Test: `tests/Sarv.Board.Tests/BoardToolsTests.cs`.

**Interfaces.** Produces `BoardTools(Blackboard board, BoardView view)`, which gets pointer and key events as plain values (`Down`, `Move`, `Up`, `DoubleClick`, `Key`, in window coordinates) and has `Tool` (`Select`, `Pen`).

| Student does | Result |
|---|---|
| Wheel; Ctrl and wheel; drag on empty board | Scrolls; zooms round the pointer; pans |
| Drag a block by more than 4 px | It moves and is pinned there |
| Double-click a note, fact, heading, step or definition | A text box at that place; Enter or a click beside it keeps, Esc leaves it as it was |
| Double-click empty board | A new note of their own there, in the student's colour |
| Delete with a block chosen | It goes; Ctrl+Z brings it back |
| Pen (button or P) | Draws, with pressure where the pen has it; the stroke belongs to the block under its first point |

- [ ] **Step 1: Failing tests:** one for each line of the table, and `Strokes_move_with_their_block`, `Typing_while_the_teacher_writes_is_not_disturbed` (a new block during an open text box changes neither its place nor its text), `Undo_covers_everything_the_student_did` (move, edit, delete, stroke, in reverse).
- [ ] **Step 2:** Run them, see them fail, implement. The text box is a WinUI `TextBox`, so Hindi keyboards work. A chosen block has a thin hand-drawn frame. The toolbar stands at the bottom centre: Pen, Undo, New, Boards, Export, Close; it fades while the teacher writes and the pointer rests. Every button has a name for screen readers and a key.
- [ ] **Step 3:** Pictures of the toolbar, a chosen block and an open text box through `--test-board`, dark and light. Look at them. Commit `feat: type, draw, move and undo on the board`.

---

### Task 9: "Make it shorter", and the settings

**Files:** Modify `BoardStage.cs`, `Teacher.cs`, `Settings/AiBlock.cs`, `Pages.cs`, `SettingsLogic.cs`, `Texts.cs`, `Resources.resw`. Test: `TeacherBoardTests.cs`, `SettingsLogicTests.cs`.

- [ ] **Step 1: Failing tests**

```csharp
[Fact] void A_change_rewrites_the_block_in_its_place();   // Change("b3", ...): same id, same place when pinned; Undo brings the old one back
[Fact] void A_change_of_a_missing_block_is_left_out();
[Fact] void A_preference_is_remembered_and_can_be_removed(); // saved; twice the same: once; an 11th pushes out the oldest
[Fact] void Deep_can_be_another_AI();                     // ChooseDeep("codex"): Quick unchanged; ChooseDeep(null): same as Quick
[Fact] void Deleting_everything_removes_boards_when_asked(); // with the saved drawings, not without
```

- [ ] **Step 2:** Run them, see them fail, implement. A changed block is wiped in 200 ms and written anew. Settings: AI page gets "For the blackboard" (same as above, or another, with test button); Learning shows the preferences with a remove button; Look gets the light board; Privacy gets the switch for pictures and says that the words searched for go to Wikipedia.
- [ ] **Step 3:** `island --windows`, look at the changed pages. Then once with Claude Code on a board of ours: "make the notes shorter" and "I always want examples from cricket". Expected: blocks change in place, and the preference is in the settings. Commit `feat: change notes by asking; settings for the board`.

---

### Task 10: Export, and the whole thing

**Files:** Create `src/Sarv.Board/PageMaker.cs`, `PdfWriter.cs`, `tools/owner-check-stage-2.ps1`, `docs/superpowers/results/stage-2.md`. Modify `docs/before-shipping.md`, `README.md`.

**Interfaces.** Produces `PageMaker.Pages(BoardState board, Chalk chalk, double scale)` → one picture for each page; `PdfWriter.Write(Stream to, IReadOnlyList<(byte[] Jpeg, int Width, int Height)> pages)`.

- [ ] **Step 1: Failing tests:** `A_pdf_has_a_page_for_each_page` (header `%PDF-1.7`, `/Count 2`, every offset in the xref table points at its object, opened by `Windows.Data.Pdf` with 2 pages of the right size), `A_moved_block_below_the_last_page_is_still_exported`, `Export_shows_what_the_board_shows` (page 1 at scale 1 equals the board's surface).
- [ ] **Step 2:** Run them, see them fail, implement: PNG for one page or several, PDF for all, into `Documents\Sarv`, then "Show in folder" as with Save.
- [ ] **Step 3:** All tests of all projects; proofs `board`, `whole`, `whole --board`, `island --start`, `island --windows`, `pictures`. Then one long run: 15 questions on one board with the fake AI. Expected: all PASS, memory not growing by more than 50 MB after the fifth question, frames as in Task 3.
- [ ] **Step 4:** `docs/before-shipping.md`: checking pictures for students under 18, Wikipedia's rules for programs that ask it (a contact address), the licence of CSharpMath and its fonts. Results with the real numbers. The owner's script: 6 steps of about 12 minutes in all (open by voice, by button, in Hindi; edit; export; reopen; what looks good, what does not).
- [ ] **Step 5:** Review of the whole branch, fixes, merge into `main` on this PC, build after the merge. Commit `docs: stage 2 results`.
