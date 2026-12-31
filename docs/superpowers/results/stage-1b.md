# Stage 1b results

Measured on 2026-12-31 on the owner's PC (1920x1200 at 125%, 165 Hz, Intel UHD). Three other sessions worked on it at the
same time. The drawing stage: a better hand, labels that find room, drawings that stay on their page.

| Check | Goal | Result |
|---|---|---|
| Ink tests | all | 77 of 77 |
| Overlay tests | all | 93 of 93 |
| Core tests, with the change to `ScrollFollower` | all | 243 of 243 |
| `hand --time`, 40 finished drawings | 3 ms | 95% within 1.60 ms, median 1.18, longest 13.1; the first 50. Once on a busy PC 3.16: **failed** |
| `overlay` | as in stage 0 | Pass; 95% of frames within 12.0 ms, 0.00% at rest |
| `stage --self-test`: right place after scrolling | 12 of 12 | 12 of 12 in 7 of 10 runs, see below |
| ... how long after the page stopped | 100 ms | longest 71 to 98 ms in those 7 runs |
| ... drawings on the window beside it | never move | 0 changes in those 7 runs |
| ... page moves while the AI thinks | 6 of 6 | 6 of 6 in 8 of 10 runs, 5 of 6 in two |
| `stage --soak`: 50 still drawings, nothing else moving | under 0.5% of one core | 0.22% |
| ... memory after a minute | within 5 MB | 0.8 MB more; 216 MB in all |
| The same while another program moves on the screen | none set | **13 to 19% of one core**, at 20 pictures a second |

## What failed

- **`stage --self-test`, three of ten runs failed badly** (9, 5 and 8 of 12 stops; up to 603 ms). In the last two, a settings-sized
  window of the Sarv app, always on top, lay over the test pages. It belonged to another worktree. The first of the three was
  not looked into while it ran; it looked the same. Under the same processor load but without that window all passed.
  **This can happen to a student**: `IWindowTracker` leaves our own windows out, so the stage cannot know that the settings or
  the island cover a page. A change to the contract was proposed to the main session. It is not made yet.
- **While thinking, two rounds failed.** In the first run a window had just moved and the stage looked at an older picture; fixed, with
  a test. In the seventh, under load, a drawing began 2 px off while the page came to rest, and was put right at once. Not fixed.
- **`stage --soak` failed five times** before the last run. Up to 17.6% of one core went into reading pictures, because other programs
  kept moving on this screen. The last run closes the capture and silences the test's own window tracker for the "at rest" part, so
  0.22% is the stage alone on a still screen. Two of these runs also missed the memory goal (+7.5 and +16.3 MB; others went
  down by up to 17.6), because every picture leaves 9 MB to clean up.

## What following costs

Measured while a page scrolled for 15 to 18 s. The capture belongs to stage 1c.

| | Capture | All the rest, with the test's own notes |
|---|---|---|
| New memory for each picture | 8.79 MB | 28 to 77 KB |

- The longest pause of .NET was 1.9 ms, with 44 to 66 ms of pauses in a whole run.
- Following took 38 to 69% of one core while scrolling.
- Each picture costs about 8 ms, nearly all of it for copying the whole screen. **For 1c:** reading only the part that is needed, or skipping
  pictures whose changes do not touch the window, would save most of it.

## Not tested

- A second real monitor, another scale, plugging a monitor in or out. Stand-ins cover these.
- A real reset of the graphics driver. Registering for it works; that Windows then tells us is untested.
- HDR screens. The highlight is calculated out of the picture for normal colours only.
- The real window tracker (1c). The proofs use a small one that knows only the test pages.
- Real browsers and PDF readers with this stage. The pages were test windows with text.

## For the owner

Later, once everything is joined:

- The handwriting: [before](pictures/hand-stage-0.png), [now](pictures/hand-stage-1b.png), and
  [formulas and Hindi](pictures/hand-stage-1b-formulas.png). Is it better? Is its speed right?
- Drag a window with drawings on it. Minimise it and bring it back. Cover it with another one.
- Scroll a page with drawings, slowly and in jumps, and also right after asking.

## Decisions the plan did not settle

- Pre-flight: T1 produces InkRenderer(context, style)/Draw(labelAt)/LabelSize, T3 consumes them: fits, but T3+T4 need durations, text sizes and stroke bounds without a graphics card -> Ruling: device-independent PreparedInk class in Sarv.Ink, renderer adds only cached shapes — cost if wrong: internal.
- Pre-flight: T2 Place(shape,size,monitor,taken) has no scale although the gap is "x scale" -> Ruling: optional last parameter scale = 1 — cost if wrong: none.
- Pre-flight: T1 new timing vs existing StrokeClock tests (even 900 px/s must keep passing) -> Ruling: the old constructor stays; hand timing is a second one — cost if wrong: none.
- Task 1: Ruling: the font is chosen per written unit, not per letter; missing signs try Segoe Print, Nirmala UI, Segoe UI, Segoe UI Symbol, scaled to Kalam's capital height — keeps joined letters whole — cost if wrong: one list.
- Task 1: Ruling: text wraps at 900 px x scale — a long note would leave the screen — cost if wrong: one constant.
- Task 1: Ruling: the 1.5 s limit is for a whole shape (all its strokes), 2.5 s for its text — the plan names both separately, so a labelled shape can take 4 s — cost if wrong: two constants.
- Task 2: Ruling: an arrow's label goes beside its first point and off its own line; written text is only moved onto the monitor — the plan names neither — cost if wrong: one switch case each.
- Task 3: Ruling: what is drawn is kept under a short lock instead of being handed to the drawing thread, so HasDrawings and Items are right the moment Clear or Undo returns — cost if wrong: internal.
- Task 3: Ruling: a drawing on the desktop hides when windows cover it (same 50/60% rule) — spec 4.2 says covered means hidden; otherwise it marks something in the window above — cost if wrong: one rule.
- Task 3: Ruling: a drawing with half or more outside its window is judged by the part inside; none inside = ScrolledAway — cost if wrong: one rule.
- Task 3: Ruling: a pointed label belongs to the window under what it points at, not under its own centre — cost if wrong: one switch case.
- Task 3: Ruling: labels avoid small shapes as a whole but only the lines of large ones (120 px x scale), else no label could stand inside a circled diagram — cost if wrong: one constant.
- Task 3: Ruling: removed drawings fade out over 120 ms; HasDrawings is false at once — table says all other opacity changes take 120 ms — cost if wrong: a few lines.
- Task 3: Ruling: the overlay opens at Begin, not at the first stroke — opening takes 50-190 ms — cost if wrong: none.
- Task 3: Ruling: a new pen colour applies to new drawings only — cost if wrong: small.
- Task 4: Ruling: drawings of one answer in one window are grouped as they come while the group stays under 600 px high; the plan splits larger groups per item — same limit, fewer searches — cost if wrong: one condition.
- Task 4: Ruling: a finished highlight is calculated out of the picture instead of being left out — it covers all it marks, so on a fixed bar it left with the page (test) — cost if wrong: highlights fade on displays that mix colours another way.
- Task 4: Ruling: while nothing scrolls for 1 s, frames are read about 30 times a second, not at the screen's rate — a film would cost half a core — cost if wrong: one constant.
- Task 4: Ruling: 35 ms wait for a picture after a window moved — pictures lag behind window positions — cost if wrong: one constant.
- Task 5: Ruling: a graphics reset at rest is noticed with RegisterDeviceRemovedEvent and told as MonitorChanged — nothing paints at rest, so nothing else would notice — cost if wrong: one small class.
- Task 5: Ruling: the monitors are listed anew when an answer begins — a monitor plugged in before the first overlay exists was unknown and its drawings never showed (test) — cost if wrong: one call per question.
- Task 5: Ruling: the soak makes "at rest" by hand (capture closed, test tracker silent), because other programs move on this shared screen; their cost is measured apart — cost if wrong: the 0.5% goal has to be measured again on an idle PC.
- Task 4: Ruling: a new drawing after a long scroll joins the group of its answer that already knows where the page is — searching from the old picture would find nothing — cost if wrong: one condition.
- Task 4: Ruling: 14 px around a spot are compared as well — our own ink hides most of a small spot — cost if wrong: one constant.
- Task 4: Ruling: a window that went to a monitor with another scale is found again by comparing resized pictures, and counts as found from a likeness of 0.5 — the plan names no way — cost if wrong: one method.
- Task 4: Ruling: IsUnmoved answers false when there is no picture to compare — a wrong yes would let the AI draw on a moved page — cost if wrong: one line.
- Task 4: Ruling: drawings on the desktop are followed too — same rule for all — cost if wrong: one condition.
- Task 4: Ruling: the proof brings its own test pages and window tracker (StageWindow, StageCosts, OverlayState) — stage 0's files may not change and 1c's tracker does not exist yet — cost if wrong: none.
