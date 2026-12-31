# Stage 1b: Drawing and Overlay Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking. Also use superpowers:test-driven-development, ui-animation and superpowers:verification-before-completion.

**Goal:** A `DrawingStage` that draws an answer by hand on the right monitor, keeps every drawing on its spot while windows move and pages scroll, and removes drawings only when told to.

**Architecture:** `DrawingStage` in `Sarv.Overlay` implements `IDrawingStage`. One drawing thread owns the scene, the clock and all overlays; public methods hand work to it. A second thread follows pages while something is visible. `Sarv.Ink` gets a better hand, a font for both scripts and label placement.

**Tech Stack:** as stage 0: Direct2D and DirectWrite through Vortice, CsWin32.

**Spec:** `docs/superpowers/specs/2026-12-31-sarv-teaching-app-design.md` sections 4.2, 5.1. **Read first:** `2026-12-31-stage-1a-shared.md` (Global Constraints and Calls hold here), `docs/superpowers/results/stage-0.md`.

**Owns:** `src/Sarv.Ink`, `src/Sarv.Overlay`, `tests/Sarv.Ink.Tests`, `tests/Sarv.Overlay.Tests`, `proof/Sarv.Proof/Commands/DrawingCommands.cs` and new proof files beside it. **Branch:** `stage-1-drawing`.

**Out of scope:** better following in code editors (the owner chose to leave it), the Clear button's replacement (1e), the board.

## Review Focus

1. Two drawings on two different windows, one of which scrolls: only its drawing moves. (Task 4)
2. The student drags a window to a second monitor with another scale: its drawings go along and keep their size relative to the window's content. (Task 3)
3. The display changes or the graphics card resets while finished drawings stand still: they are drawn again without a new question. (Task 5)
4. A drawing on the desktop itself, or on a window that another window covered while the AI was thinking. (Task 3)
5. Fifty drawings on screen for an hour: no processor use while nothing moves, and memory does not grow. (Task 5)

Task 4 also covers the most likely fault of all: the student scrolls, moves or closes the window while the AI is still thinking.

---

### Task 1: A better hand

**Files:** Modify `src/Sarv.Ink/StrokeBuilder.cs`, `StrokeClock.cs`, `InkRenderer.cs`. Create `src/Sarv.Ink/InkStyle.cs`, `Handwriting.cs`. Tests: `StrokeTests.cs`, `HandwritingTests.cs`.

**Produces:**

```csharp
/// <param name="Scale">The monitor's scaling. Pen 4 and text 26 are for scale 1.</param>
public sealed record InkStyle(string Colour, double Scale);
public sealed class InkRenderer(ID2D1DeviceContext context, InkStyle style) : IDisposable
{
    public TimeSpan Duration(SceneItem item);
    public void Draw(SceneItem item, TimeSpan sinceStart, float opacity, Vector2 labelAt); // labelAt from LabelPlacer
    public Vector2 LabelSize(SceneItem item);
    // The stage 0 constructor and Draw stay as overloads, because the stage 0 proofs use them.
    public void Forget(IEnumerable<Guid> gone);
}
```

`Handwriting` loads `assets/fonts/Kalam-*.ttf` from beside the program into a private DirectWrite font set; the current two fonts remain as fallback for missing signs. Copy the font files and `OFL.txt` to the output from `Sarv.Ink`'s project. Kalam has no `→`, no subscripts (`H₂O`), and none of the Greek letters tried (θ Δ Σ α β λ μ), so the fallback is used often in science: its size and weight must sit well beside Kalam.

- [ ] **Step 1: Failing tests**
  - `The_pen_slows_at_the_ends_and_in_tight_curves`: for a straight 600 px line, the first and last 10% of the length take more than 14% of the time each; total time for a stroke of length L is within 10% of `0.12 s + L / (1100 × Scale)`.
  - `A_long_shape_never_takes_over_1_5_s`; `Text_never_takes_over_2_5_s` (it speeds up instead).
  - `A_circle_overshoots_its_start`: the end passes the start by 4 to 12% of its length and does not meet it exactly.
  - `The_pen_is_thinner_when_fast`: stroke width varies between 0.75 and 1.15 of the style's width along one stroke, without steps above 5% between neighbouring points.
  - `Twice_the_scale_gives_twice_the_pen_and_text`.
  - `Devanagari_and_Latin_use_the_same_font`: the font found for "न" and "n" is Kalam. `A_missing_sign_falls_back` for each of `→ ₂ θ Δ`, in the middle of a word.
  - `Forget_frees_what_was_prepared`: after 1,000 adds and forgets, the count of prepared items is 0.
  - Existing tests keep passing, including whole syllables.
- [ ] **Step 2–4:** FAIL, implement (a varying width needs filled outlines or short segments; keep a frame with 40 finished items under 3 ms), `dotnet test tests/Sarv.Ink.Tests -c Release` PASS.
- [ ] **Step 5:** Render `draw --file` at 0.3, 1 and 30 s. Look at the pictures: Hindi joins correctly, nothing is cut off. Commit `feat: a better hand and one font for both scripts`.

### Task 2: Placing labels

**Files:** Create `src/Sarv.Ink/LabelPlacer.cs`, `tests/Sarv.Ink.Tests/LabelPlacerTests.cs`.

**Produces:** `public static RectD Place(ScriptCommand shape, Vector2 size, RectD monitor, IReadOnlyList<RectD> taken);` — `taken` are the bounds of other drawings and labels.

Order tried: above, below, right, left (6 px gap × scale), then the same at 2 and 3 times the gap. The first that lies fully on the monitor and touches nothing taken wins. If none does, the one with the least overlap, moved onto the monitor. A `PointedLabel` keeps the AI's place unless it leaves the monitor or overlaps something taken by more than 20%.

- [ ] **Steps:** failing tests `Above_when_free`, `Below_at_the_top_edge`, `Not_on_another_label`, `Always_fully_on_the_monitor` (200 random shapes, sizes and a monitor at negative positions; fixed seed), `The_AIs_place_is_kept_when_it_is_good`; implement; PASS; commit `feat: labels keep clear of other drawings and the screen's edge`.

### Task 3: The stage

**Files:** Create `src/Sarv.Overlay/DrawingStage.cs`, `StageItem.cs`, `StageLogic.cs`; `tests/Sarv.Overlay.Tests/StageLogicTests.cs`, `DrawingStageTests.cs`.

**Consumes:** `IDrawingStage`, `IWindowTracker` (use `FakeWindowTracker`; the real one comes from 1c), `InkRenderer`, `LabelPlacer`, `OverlayWindow`.

**Produces:**

```csharp
public sealed class DrawingStage(IWindowTracker windows, Func<MonitorInfo, IFrameSource> open, ISettingsStore settings, TimeProvider time) : IDrawingStage, ICaptureExcludable;
```

`StageLogic` is pure: given items, window places and follower results at a moment, it returns for each item its offset, opacity and `DrawnState`. All rules below are tested there.

| What happens | Result |
|---|---|
| Drawn on a window: the one that was under the shape's centre when the picture was taken, from the order and places noted in `Begin` | anchored to it; on the desktop, not anchored |
| That window has moved since the picture | drawn where the window is now |
| That window was closed or minimised since | not shown: `WindowClosed` or `WindowHidden` |
| Window moves | moves by the same amount, in the next frame |
| Minimised, other virtual desktop, or closed | `WindowHidden` / `WindowClosed`, opacity 0; comes back with the window |
| Less than half of the shape's area visible | `WindowHidden`; back when at least 60% is visible |
| Scrolled away | `ScrolledAway`, opacity 0 |
| Spot not found | `Faint`: opacity goes to 0.25 over 200 ms |
| All other changes of opacity | 120 ms |
| `End` of an answer | its picture is let go unless something was drawn on it, and the page is no longer read for it alone |
| Window resized | page following decides the place |

One overlay per monitor that has drawings, made on first use and hidden when it has none.

- [ ] **Step 1: Failing tests:** one per row of the table, plus `Two_answers_undo_one_at_a_time`; `Undo_skips_an_answer_without_drawings`; `Removing_an_answer_while_it_is_drawn_ends_it`; `Cancelling_completes_the_drawing_at_once` (`DrawAsync` ends within 50 ms and the item is whole); `Drawing_for_a_removed_answer_does_nothing`; `Clear_during_a_drawing_ends_DrawAsync`; `Items_say_where_a_moved_drawing_is_now`; `A_window_opened_over_the_spot_while_thinking_does_not_get_the_drawing`; `Hidden_keeps_everything_and_shows_it_again`.
- [ ] **Step 2–4:** FAIL, implement, `dotnet test tests/Sarv.Overlay.Tests -c Release` PASS. **Step 5:** Commit `feat: the drawing stage`.

### Task 4: Following pages

**Files:** Create `src/Sarv.Overlay/PageFollower.cs`, `InkMask.cs`; `tests/Sarv.Overlay.Tests/PageFollowerTests.cs`. Start from `Follow` in `proof/Sarv.Proof/ScrollProof.cs`.

**Produces:** `PageFollower` keeps one `ScrollFollower` per group of drawings of one answer on one window (their bounds joined, at most 600 px high; larger groups are split per item). It reads frames from one `IFrameSource` per monitor.

- **The page may have scrolled while the AI was thinking.** Each follower starts from the answer's picture (`ScreenPicture.Grey`), not from a new frame. Before a drawing's first stroke, one `Update` with the current frame decides its place; if the spot is not found, it is drawn `Faint` from the start. If the current frame is not there within 100 ms, drawing begins and is moved when it comes.
- `IsUnmoved` compares the area in the answer's picture with the latest frame.
- Frames are read from `Begin` on, and otherwise only while at least one drawing is `Visible`, `Faint` or `ScrolledAway` and drawings are not hidden. Otherwise the source is closed within 1 s.
- `InkMask` marks our own ink, labels included, at its current place and every place within the last 60 ms, from the bounds of each stroke segment.
- While lost, search at most 5 times a second.
- Buffers are reused; no array above 85 KB is allocated per frame.

- [ ] **Step 1: Failing tests** with made-up frames (`TestPages` in Core.Tests shows how): `Scrolled_while_thinking_lands_on_the_right_spot`; `Scrolled_out_of_sight_while_thinking_is_not_shown_until_it_returns`; `Changed_beyond_recognition_while_thinking_is_faint_from_the_first_stroke`; `Only_the_scrolled_windows_drawing_moves`; `Our_own_ink_does_not_hold_the_drawing_in_place`; `Nothing_is_read_while_hidden_or_empty`; `A_lost_drawing_is_searched_five_times_a_second`; `It_reopens_after_the_source_was_cut_off`; `Frames_are_never_written_anywhere` (no reference to file or AI types from `PageFollower`, checked by a test on the assembly's references in that class).
- [ ] **Step 2–4:** FAIL, implement, PASS.
- [ ] **Step 5:** Proof command `stage --self-test` (uses the screen): two test windows, one of which scrolls through the 12 known positions while three drawings with labels stand on each. Goal: right at 12 of 12 stops, delay 100 ms or less, the still window's drawings never move. Then six rounds in which the page scrolls, or the window moves, between `Begin` and the first drawing: 6 of 6 on the right spot. Commit `feat: drawings follow their page`.

### Task 5: Staying healthy

**Files:** `DrawingStage.cs`, `OverlaySurface.cs`, `OverlayWindow.cs`, tests beside them.

- [ ] Failing tests, then fixes, for each:
  - `Nothing_is_rendered_while_nothing_changes`: 0 calls of `Render` in 2 s with 10 finished items.
  - `Still_drawings_are_drawn_again_after_MonitorChanged` and after a reset (`DXGI_ERROR_DEVICE_REMOVED` from a stand-in surface).
  - `An_unplugged_monitor_hides_its_drawings_and_they_return_with_it`.
  - `The_first_drawing_error_is_the_one_reported` (stage 0's `EndDraw` note). `The_factory_reference_is_released_once`.
- [ ] Proof command `stage --soak`: 50 drawings for 60 s, still. Goal: under 0.5% of one core, and private memory after minute 1 within 5 MB of second 10.
- [ ] Commit `fix: drawings survive display changes and cost nothing at rest`.

### Task 6: Results

- [ ] Run all Ink and Overlay tests, then `overlay`, `stage --self-test` and `stage --soak`. Write `docs/superpowers/results/stage-1b.md` with the numbers and, under "For the owner": the new handwriting next to the old (one PNG each in `docs/superpowers/results/pictures/`), a window dragged, minimised and covered, a page scrolled. Commit.
