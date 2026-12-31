# Stage 0 decisions

Decisions made while building stage 0 that the plan or the design did not settle, in order, each with what it costs if it
turns out wrong. Measurements and what stage 1 must do differently are in [stage-0.md](stage-0.md).

## Decisions

- **Pre-flight:** Add ICaptureExcludable { SetExcludedFromCapture(bool) } in Sarv.Windows, implemented by OverlayWindow, taken by CaptureWithout — keeps spec reference table; call sites unchanged — cost if wrong: one signature to change.
- **Task 1:** IsTestingPlatformApplication=false in tests/Directory.Build.props — xunit.v3 4.x otherwise refuses `dotnet test` with the plan's --filter syntax on SDK 10 — cost if wrong: switch one property and the filter syntax.
- **Task 1:** Dev.ps1 also moves TEMP/TMP and NuGet http cache/scratch into .tools — "nothing on C:" constraint — cost if wrong: none.
- **Task 2:** CPU % measured against ONE core (stricter than Task Manager's whole-CPU figure) — cost if wrong: none.
- **Task 2:** Added checks `excludable` and `not-fullscreen`, OverlayWindow.Monitor and MonitorChanged — excludability is needed by Task 3; QUNS_BUSY was a real side effect; still drawings need a redraw signal after a scaling change — cost if wrong: two extra public members.
- **Task 2:** MonitorGraphics (public helper in Sarv.Windows) finds the adapter that owns a monitor; shared by overlay and capture — two GPUs — cost if wrong: none.
- **Task 2:** Owner's look is grouped with Task 3's flicker check (owner asked for grouping); marked Pending until answered.
- **Task 3:** Windows.Graphics.Capture source (GraphicsCaptureFrameSource) replaces DuplicationFrameSource — duplication cannot work here without changing the student's settings; WGC measured 2-3 ms per full picture on both cards, no border on Windows 11 — cost if wrong: one class behind IFrameSource; Windows 10 shows a yellow border while capturing.
- **Task 3:** CapturedFrame gets an init property ComposedAt, so CaptureWithout can reject pictures composed before the drawings were hidden — cost if wrong: one property.
- **Task 3:** MonitorGraphics asks the display configuration (QueryDisplayConfig) which card drives a monitor instead of DXGI outputs — DXGI's answer is wrong under a driver-wide preference — cost if wrong: falls back to DXGI's answer.
- **Task 3:** CaptureWithout waits for a picture composed at least 1.5 refreshes after hiding, instead of two DwmFlush calls — measured: with two flushes 0 of 20 captures were clean; pictures composed up to 5.8 ms after hiding still have ink at 165 Hz, none from 6.8 ms — cost if wrong: one method.
- **Task 4:** The search compares every whole-pixel shift on a few rows, then the close ones on more rows, instead of searching a quarter-size picture — shrinking blurs text so odd shifts (37 px) no longer match — cost if wrong: internal to ShiftEstimator.
- **Task 4:** ScrollFollower also tries the last matched picture before the first one — self-test lost the page on a jump right after a scroll — cost if wrong: up to one more search while lost.
- **Task 4:** Tests run in Release — Debug takes 16 s for the search tests — cost if wrong: none.
- **Task 4:** Added `scroll --self-test` with known positions; added CapturedFrame.ToGray — objective check before the owner's runs.
- **Task 5:** A line with several command keys is read as the first one only; code fences are dropped silently, other prose is logged as skipped — plan silent; one command per line is the contract — cost if wrong: small parser change. **Replaced by the later decision below: all commands on a line are read.**
- **Task 6:** SceneFile stores each drawing as its script line, read back by ScriptParser (one format, not two); damaged files throw InvalidDataException — plan only names the unknown-version case — cost if wrong: internal.
- **Task 6:** InkRenderer is IDisposable and has Duration(item); one renderer per device context — COM resources need freeing, and callers must know when to stop redrawing — cost if wrong: two extra members.
- **Task 6:** Speech recorder and model download (Task 8 steps 2-3) built before Task 7 so the owner has one sitting — cost if wrong: none.
- **Task 7:** Signed-out and offline recordings are real (separate empty CLAUDE_CONFIG_DIR / dead proxy, owner's sign-in untouched), only usage-limit is hand-written — better evidence than hand-writing — cost if wrong: none.
- **Task 7:** Report Offline after the 3rd api_retry without a status — spec s7 "No internet: says so" — cost if wrong: one constant.
- **Task 7:** Cancelling ends with OperationCanceledException (not AiException); AiFailure.Stopped = answer cut short by the output limit — .NET convention — cost if wrong: one mapping.
- **Task 8:** `ScriptPlacement.ToScreen(map, command)` added to Core — every stage 1 session needs it — cost if wrong: one extra extension method.
- **Task 8:** WhisperRecognizer got optional `useGraphicsCard`, a silence gate (0.01) and drops bracketed notes like [Music] — plan needs CPU timing; Whisper invents text for silence — cost if wrong: very quiet speech could be ignored.
- **Task 8:** `ask --typed` and `circles` commands added — separates AI errors from speech errors, and gives 18 circles per setting instead of about 5 — cost if wrong: proof code only.
- **Task 8:** A circle "covers" a part when overlap/union of bounding boxes >= 0.5; cell wall/membrane by touching the edge — plan gives no rule — cost if wrong: pass rate shifts.
- **Task 8:** Whisper's repeated decoding (temperature fallback) switched off; unreadable clip 6785 -> 1122 ms — cost if wrong: slightly worse text for hard audio. A synthetic test did not reproduce it, so there is no unit test; evidence is the owner's clip.
- **Task 8:** Text without any letter or digit counts as nothing said; processor threads = half the logical ones, max 12 (small model on processor 5.7 -> 3.0 s, large 33 -> 16 s) — cost if wrong: one constant.
- **Task 8:** Owner checks for voice and scrolling redesigned (shows the sentence, ends on Enter, shows what was heard; scroll waits for a resting pointer, names the program, measures the distance at every stop).
- **Task 9:** Sarv.Shell already references all other projects — spec s5 says it joins all parts; proves that WinUI, the overlay and speech build together — cost if wrong: remove references.
- **Final:** The reviewer's advice to change the one-command-per-line contract accepted: all commands on a line are read, label goes to the first shape — losing a shape silently is worse — cost if wrong: small parser change before stage 1 only.
- **Final:** A shape wholly outside the picture is dropped, not moved to the edge as the plan's clamping suggests — at the edge it marks the wrong thing — cost if wrong: one method.
- **Final:** Repeating rows that scrolled fade even where the right shift might be found — spec: fading is honest, wrong place is not — cost if wrong: drawings fade in spreadsheets when scrolling.
- **Final:** CaptureWithout still returns its frame without a signal when no newer picture came in the wait (review finding 8, second half) — the wait is now four refreshes, so no newer picture means the screen stopped changing after the drawings went — cost if wrong: a picture with ink goes to the AI unnoticed.
- **By the owner, 2026-12-31:** Leave word tracking as it is, although it fades too often in code editors, and add a Clear button.

## Small problems left for later

- InkRenderer keeps prepared items after Clear/Undo, memory grows.
- InkRenderer fetches context.Factory a second time and does not release that reference.
- Labels on shapes near the top edge land above the screen.
- Absurdly long lines are not limited in drawing time (circles and boxes now are, on the screen).
- Overlay on an unplugged monitor is neither hidden nor reported; after a graphics reset still drawings are not redrawn by themselves.
- An EndDraw error in finally hides the original one in OverlaySurface.
- SceneFile version 1 has no place for the picture or the monitor's position (spec 4.2 Save).
