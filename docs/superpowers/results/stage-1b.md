# Stage 1b results

Measured on 2026-12-31 on the owner's PC (1920x1200 at 125%, 165 Hz, Intel UHD). Three other sessions worked on it at the
same time. The drawing stage: a better hand, labels that find room, drawings that stay on their page. An independent
review found 7 important faults. Six are fixed; the seventh, a ring on a toolbar that leaves with the page, is fixed for answers
with up to four separate groups of drawings in a window.

| Check, on the final code unless it says otherwise | Goal | Result |
|---|---|---|
| Ink, Overlay and Core tests | all | 77, 117 and 245, all pass; Overlay's five times in a row before that |
| `hand --time`, 40 finished drawings | 3 ms | 95% within 1.47 ms, median 1.17, longest 11.3; the first 44 |
| `overlay` | as in stage 0 | Pass; 95% of frames within 12.2 ms, 0.00% at rest |
| `stage --self-test`, six runs with the finished follower, two of them on the final code: right place after scrolling | 12 of 12 | 12 of 12 each time |
| ... how long after the page stopped | 100 ms | longest 57 to 97 ms, median 5 to 32 |
| ... drawings on the window beside it | never move | never |
| ... page moves while the AI thinks | 6 of 6 | 6 of 6 each time |
| ... the next question while drawings are there | no change | none; right after a scroll during it, too |
| `stage --soak`: 50 still drawings, **with the capture closed and the test's window tracker silent** | under 0.5% of one core | 0.34% |
| ... memory after a minute | within 5 MB | 3.0 MB less; 500 MB in all |
| The same with the capture open on this screen, where pictures kept coming | none set | 10 to 15% of one core |

The 0.34% is the stage alone. The goal is **not shown** for a real capture on a screen that stands still, because this one never did.
Why pictures kept coming is not known: with the test page over everything, 121 of 122 were the same as the one before. The
20 a second that the soak reports are how often the stage looks, not how often they came.

## What failed on the way

- **`stage --self-test`: 10 of 26 runs failed.** The last six, with the finished follower, all passed; the last two of them ran the final code.
  - Three (9, 5 and 8 of 12 stops, up to 603 ms): windows of the island session lay over the test pages. It had not taken the
    shared turn, and says so. Under the same load without them, the one run made then passed. The test's tracker did not
    know those windows. Since then the stage is told of Sarv's own windows (`IWindowTracker.Ours`) and leaves them out.
  - Five with 5 of 6 rounds while thinking, one of them among the three above. In the first, a window had just moved and the stage
    looked at an older picture. In the others a drawing began 1 or 2 px off while the page came to rest. Both fixed, with tests.
  - Three with 127 to 152 ms, after drawings got smaller groups. Searching side by side fixed it.
- **`stage --soak`: the first five of ten runs failed.** They read pictures all the time or counted the test's own work (1.04 to 17.6%).
  Two of them also missed the memory goal (+7.5 and +16.3 MB), and two failed "still there" by a fault in the check.
- **`hand --time`** once took 3.16 ms on a busy PC, over the goal.
- **Tests:** `A_minimised_window_fades...` failed once: the made-up clock did not ring an overdue timer. `An_unplugged_monitor...` failed
  once and showed a real fault: a new list of monitors did not always place drawings again. Both fixed. A stage 0 test of the
  Clear button failed once in about 20 runs: Windows named another window at that point. It was not identified. Commit 7457d7c has a
  fault in a test helper; the next commit fixes it.

## What following costs

Measured in the last two self-tests, while a page scrolled for 15 s. The capture belongs to stage 1c.

| | Capture | All the rest, with the test's own notes |
|---|---|---|
| New memory for each picture | 8.79 MB | 81 to 88 KB |

- Longest pause of .NET 2.5 ms; 33 to 37 ms of pauses in a whole run.
- 67 to 73% of one core while a page scrolls. It was about 40% before drawings were followed apart.

## Not tested

- A second real monitor, another scale, plugging a monitor in or out. Stand-ins cover these.
- A real reset of the graphics driver. Registering for it works; that Windows then tells us is untested.
- HDR screens. The highlight is calculated out of the picture for normal colours only.
- The real window tracker (1c) and Sarv's real windows over a page. The proofs use a small tracker that knows only the test pages.
- Drawings of several questions left in the same window. The limit of four searches is for each answer, so time and memory grow with every
  question. The 100 ms and the 500 MB were measured with a single answer.
- Real browsers and PDF readers with this stage. The pages were test windows with text.
- That a change of windows or pages in the very moment the stage looks is never missed. This was fixed by reading the code; no test can force it.

## For the owner

Later, once everything is joined:

- The handwriting: [before](pictures/hand-stage-0.png), [now](pictures/hand-stage-1b.png), and
  [formulas and Hindi](pictures/hand-stage-1b-formulas.png). Is it better? Is its speed right?
- Drag a window with drawings on it. Minimise it and bring it back. Cover it with another one.
- Scroll a page with drawings, slowly and in jumps, and also right after asking.

## Left for later

- **Reading whole pictures.** Each takes 8.79 MB and about 8 ms, most of what a busy screen costs. Two ideas for the capture: read
  only the part that is needed, or skip pictures whose changes do not touch the followed window.
- **The goal at rest** has to be measured once on an idle PC with the real capture and tracker.
- **The real tracker** is asked from up to five threads at the same time (`Where`, `All`, `Ours`, `VisibleShare`), so it has to allow that.
- A ring on a toolbar can still leave with the page: from about the fifth separate drawing of an answer on, or when the page is marked within
  120 px of it.
- Scrolling more than a page while the AI thinks leaves a faint drawing at its old place.
- After Hide, scroll, Show, drawings fade in at the old place until the capture is open again.
- A failing monitor can delay work that is due sooner by up to a second.
- An overlay that cannot be opened is tried again on every wake, not once a second.
- 50 drawings spread over a whole screen take about 500 MB; many separate questions with drawings left on the screen were not measured.
- Our own windows that lay over the page when the question was asked count as part of the page in that first picture.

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
- Task 4: Ruling: drawings of one answer in one window are grouped as they come while the group stays under 600 px high; the plan splits larger groups per item — same limit, fewer searches — cost if wrong: one condition. **Replaced below.**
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
- Final: Ruling: hidden drawings stop all reading of the screen, also during an answer — spec 4.2 says so, the plan's "from Begin on" gives way (privacy) — cost if wrong: one condition.
- Final: Ruling: drawings are grouped only up to 120 px high, and up to 600 px once an answer has four groups in a window — the plan's 600 px let a ring on a toolbar leave with the page (review 7); more groups than four made it late and dear — cost if wrong: two constants.
- Final: Ruling: up to four searches run side by side — one after another, small groups came 127-152 ms after the page stopped — cost if wrong: one loop; about 75% of a core instead of 40% while a page scrolls.
- Final: Ruling: a new drawing waits up to 35 ms for a picture that is not older than itself — else it began 1-2 px off in about half the runs — cost if wrong: one condition.
- Final: Ruling: text without a target belongs to the window it begins in and is moved onto the monitor before that is decided — an AI does not know how wide its text is — cost if wrong: one method.
- Final: Ruling: under our own window a drawing keeps its last place and stays clear — it is not the page that changed (main session's wish) — cost if wrong: one condition.
- Final: Ruling: "a last movement can be missed" was raised from minor and fixed without a test of its own — it would leave a drawing in the wrong place for good, and no test can force it — cost if wrong: two lines.
