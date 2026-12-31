# Stage 0 results

Measured on 2026-12-31 on the owner's HP OMEN laptop: Windows 11, 1920x1200 screen at 125% scaling, Intel UHD
graphics driving the display, plus an RTX 5050. Numbers are as measured, including failures.

An independent review found eleven problems. All were changed since, but two only in part: the fix for a graphics card
that is reset without a word has no test and was never seen at work, and `CaptureWithout` still does not tell its caller
if no picture newer than the hiding came; it returns the last one, which means that the screen had stopped changing.
The self-running proofs were then repeated on the fixed
code; where both runs are given, the second is the later one. The owner's checks were made before the fixes unless a
row says "final code".

Decisions the plan did not settle, and small problems left for later, are in [stage-0-decisions.md](stage-0-decisions.md).

## Summary

| Proof | Goal | Measured | Result | Decision |
|---|---|---|---|---|
| See-through overlay | 95% of frame gaps within 17.5 ms; clicks pass through; never takes focus | 6.7 ms; 9 of 9; focus unchanged | Pass, also by the owner | Win32 window with DirectComposition; no fallback needed |
| Screen capture without the drawings | Clean every time, in 80 ms or less, no flicker | 400 of 400 clean in two runs, longest 35 ms | Pass, also by the owner | Windows Graphics Capture instead of desktop duplication |
| Following a scrolling page | On its spot within 100 ms, never on the wrong thing | Self-test 12 of 12, longest 62 ms; owner's browser 49, PDF 18, code editor 51 ms | Self-test pass. By the owner, on the final code: browser and PDF pass, **code editor fail** (faint at 17 of 25 stops) | It never rests on a wrong place any more, but fades too often in code editors. The owner decided to leave it for now |
| Clear button (added at the owner's request) | One click removes every drawing; never takes the keyboard; never in a capture | All six tests pass on a real window, with clicks sent to it as messages | Pass, also by the owner with a real click | A small window of its own, top centre, shown while anything is drawn |
| Drawing by hand | Looks hand-drawn, Hindi correct | Owner: "can be better but we can take it"; Hindi correct | Pass | Keep the engine, improve the look |
| Claude Code connection | Unmodified, tools off, cancel works | Works on 2.1.358; cancel in under 10 ms | Pass | Keep one process running per conversation |
| Speech to text | Words accepted by the owner, 800 ms or less on the graphics card | 709 to 789 ms; accepted 5 of 5 | Pass; 16.2 s without a graphics card | `ggml-large-v3-turbo-q5_0.bin` |
| First line of the answer | 2.5 s or less in 4 of 5 | Sonnet 4 of 5; Haiku 5 of 5; the same in both runs | Pass | Sonnet 5.6 |
| Circles on the right part | 90% | Sonnet 54 of 54; Haiku 36 of 43 | Sonnet pass, **Haiku fail** | Sonnet 5.6 |
| App shell | Builds with `dotnet` alone, under 250 MB | Builds; 30 MB private, 118 MB in total after 30 s | Pass | WinUI 3, unpackaged until stage 5 |

**For the owner to decide:**

1. What students without a graphics card should get, as the chosen speech model takes 16 s there.
2. Whether Sonnet 5.6 as the normal model is right, or Haiku 5.5, which is about half a second faster but marked the
   wrong part in 7 of 43 circles.

## Overlay

**Approach used:** the plan's first one, a Win32 window with DirectComposition and Direct2D. The layered-window
fallback was not needed.

| Check | Goal | Measured | Result |
|---|---|---|---|
| Clicks pass through | 9 of 9 points reach the window below, 3 of them on a stroke | 9 of 9; strokes were really visible at all 3 | Pass |
| Focus | Foreground window unchanged by showing the overlay | Unchanged | Pass |
| Always on top | Above the test window after that comes to the front | Above | Pass |
| Smoothness, 40 strokes for 10 s over a moving picture | 95% of gaps between frames within 17.5 ms | 6.7 ms; median 6.1, 99% 11.8, longest 14.7; 159 frames a second | Pass |
| Idle cost over 5 s | Under 0.5% processor | 0.00% of one core | Pass |
| Can be left out of captures (added) | Gone while excluded, back afterwards | Both | Pass |
| Not taken for a full-screen app (added) | Windows' notification state unchanged | Unchanged, after a fix | Pass |
| Owner: smooth over a real video | Yes | "yes it was all wavy" | Pass |
| Owner: clicking and typing underneath | Work as normal | "yes only drawback was i was unable to see much", because the test covers the whole screen with lines | Pass |
| Owner: lines up after a scaling change | On all four edges | "yes", at 100%, 175%, 200% and back at 125%. 150% was not tried | Pass |

- Repeated three times after the fixes: 95% of gaps within 6.7, 11.9 and 6.6 ms, idle 0.31, 0.00 and 0.00%, and
  everything passed, except **click-through in the first repeat: 0 of 9**. Most likely the points landed on another
  window: one had come in front of the test window during that run. That run did not record which window was hit; the
  check now does. The two later runs gave 9 of 9.
- Frame gaps are measured in the app, from one completed frame to the next. The screen runs at 165 Hz.
- **Use the graphics card that drives the screen.** This PC's NVIDIA driver makes every app start on the NVIDIA
  card, and Windows' graphics library then says that card has the screen, although Intel drives it. Drawing there
  gave only 60 frames a second. `MonitorGraphics` asks the display settings instead, which gave 159.
- The first frame takes 50 to 190 ms, and took about 1 s the very first time, because the graphics card has to be
  opened.
- At first the overlay made Windows report a full-screen app, which holds back the student's notifications.
  Marking the window with the `NonRudeHWND` property fixed it.

## Screen capture

**Approach used:** Windows Graphics Capture, not the plan's desktop duplication. Duplication fails on this PC with
"not supported" for the graphics card reason above, and could only work if the student changed a setting.

| Check | Goal | Measured, still / moving picture below | Result |
|---|---|---|---|
| Drawings visible in a normal capture | Yes | Yes / yes | Pass |
| Drawings left out by `CaptureWithout` | Every time | 100 of 100 / 100 of 100 | Pass |
| Drawings back in the next normal capture | Every time | 100 of 100 / 100 of 100 | Pass |
| Time of `CaptureWithout` | 80 ms or less | Longest 32 / 35 ms, median 20 / 23. Repeated: longest 33 / 31, median 23 / 21 | Pass |
| Owner: no flicker during 20 captures | None seen | "no" | Pass |

- Waiting for two `DwmFlush` calls, as planned, left the drawings in some pictures. A picture that Windows is already
  putting together keeps them, for up to one refresh. `CaptureWithout` now only accepts a picture dated at least one
  and a half refreshes after hiding, counted at the slowest rate among this monitor, the main one and Windows itself.
  Before the review it used the main monitor's rate for every monitor. That was only ever measured on this one 165 Hz
  screen.
- **Not tested:** waking from sleep, a driver reset, a display change or a full-screen game while capture is open. The
  code reopens the capture in those cases, checked with stand-ins only.
- Opening the screen takes about 100 ms, but 1 to 3 s the first time a new program does it.
- On Windows 10, Windows draws a yellow frame around the screen while capture is open. Windows 11 does not. Not
  tested: there is no Windows 10 PC here.

## Following a scrolling page

Self-test: a test window scrolls real text by itself through 12 glides and jumps of up to 1600 px, at known
positions, so every stop can be checked exactly.

| Check | Goal | Measured (two runs) | Result |
|---|---|---|---|
| Circle on the right spot at each stop | Every stop, never a wrong one | 12 of 12 / 12 of 12; after the fix 12 of 12 | Pass |
| Delay after the page stops | 100 ms or less | Longest 42 / 62 ms, median 6 / 9; after the fix 42, median 10 | Pass |
| Time to find one shift, 440x1150 px | 25 ms or less | Median 8.4 / 8.3 ms, longest 28 / 37; after the fix 8.4, longest 21 | Pass |
| Owner: browser article (Brave), first try | On its spot within 100 ms, never on the wrong thing | "it was never on a word in first place", and "yes", it came to rest on the wrong thing. 1 stop, lost; median search 92.7 ms, goal 25 | **Fail** |
| Owner: browser article, second try, before the fix | Same | On the word, never on the wrong thing. 16 of 20 stops found, 4 lost; longest 49 ms | Pass |
| Owner: PDF, before the review's fix | Same | On the word, never on the wrong thing. 3 of 7 stops found, 4 lost; longest 18 ms | Pass |
| Owner: code editor, two tries before the fix | Same | On the word both times, never on the wrong thing. 10 of 14 and 11 of 16 stops found, 1 off screen, 3 and 5 lost; longest 51 / 36 ms | Pass |
| Owner: browser article, final code | Same | On the word, never clear on the wrong thing. 6 of 14 stops found, 8 lost, partly from switching desktops; longest 17 ms | Pass |
| Owner: PDF, final code | Same | On the word, never clear on the wrong thing. 3 of 6 stops found, 1 off screen, 2 lost; longest 16 ms | Pass |
| Owner: code editor, final code | Same | **Not on the word when scrolling stopped**, never clear on the wrong thing. 8 of 25 stops found, 17 lost; longest 62 ms | **Fail** |
| Owner: spreadsheet, final code | Fades rather than marks the wrong row | Faint after scrolling, never clear on the wrong row. 13 of 28 stops found, 15 lost | Pass |
| Owner: something that does not scroll, final code | Stays put | The owner said it stayed on the web address, but the marked thing moved 114 px with the page, so it was not the address | **Not shown** |

- **Code editor:** the fix made this worse. Only 33% of the marked area looked the same, and the same 33% at every stop.
  The likely reason, not proven, is that the editor's box about the word under the pointer covered part of the area
  when it was marked, and the new check compares the area as a whole. Comparing it in small parts should help. The owner
  decided on 2026-12-31 to leave word tracking as it is.
- **The review found a serious fault that these checks had missed.** The follower could say it was sure while the drawing
  was on the wrong thing: on another row after a sheet of similar rows scrolled by whole rows, sliding off a fixed
  toolbar button when the page scrolled, or staying put in a scrolling pane beside a larger still one. Now a page only
  counts as unchanged if nothing in it moved, and the marked thing itself must look the same where the drawing goes.
  Otherwise the drawing stays with the marked thing or fades. Tests with made-up pictures cover all three.
- **First browser try:** most likely the circle was placed before the article was in front, as the check gave 5 seconds
  to switch windows. That was not proven. The check now waits for the pointer to rest and names the program it follows.
- **"Lost" stops** are shown by a faint circle. They came mostly when the word was scrolled away, and the place was
  found again when it came back. Changing the text size loses the place for good, which is a real limit.
- **A second, independent check** compares the marked word's pixels with what is inside the circle at each stop. It
  agreed exactly at 5 of 5 stops of the self-test and 11 of 12 in the browser. The 12th was the only stop on the other
  side of the starting place, and only 29% alike; why is not known. In VS Code it could not confirm any of
  6: only 61% of the word's pixels looked the same, the same share at every stop. The likely reason is that the word
  looked different when it was marked, for example highlighted under the pointer. The owner saw the circle on the word.

## Drawing by hand

| Check | Goal | Measured | Result |
|---|---|---|---|
| Hindi letters joined correctly, finished and half-written | No broken letters | Checked in rendered pictures of क्षेत्र, हिन्दी, केंद्रक, प्रकाश संश्लेषण | Pass |
| Owner: looks hand-drawn | Yes | "sure but it can be better but we can take it"; asked again with the Clear button: "yes" | Pass, improve in stage 1 |
| Owner: Hindi correct, also while being written | Yes | "yes" | Pass |

## Understanding speech

Five questions recorded by the owner. The owner judged whether each model wrote down what was said. Times are for one
question; on the graphics card the slowest of three runs.

| | small (190 MB) | large-v3-turbo (574 MB) |
|---|---|---|
| English, 2 questions | Both accepted | Both accepted |
| Hindi, 2 questions | None accepted; one came out in Urdu letters | Both accepted |
| Mixed, 1 question | Not accepted | Accepted |
| Time on the RTX 5050, goal 800 ms or less | 310 to 442 ms | 709 to 789 ms |
| Time on the processor alone | 3.0 to 3.2 s | 16.2 s |

**Decision: `ggml-large-v3-turbo-q5_0.bin`.** It is the only one the owner accepted for Hindi, and it meets the time
goal, narrowly: inside the full path below it took 770 to 883 ms.

- **Without a graphics card this is far too slow.** Such students need another answer; see the list for stage 1.
- Sound that Whisper could not read once kept it busy for 6.8 s, because it tried again and again. It now tries once
  (1.1 s for the same recording). Results without a single letter are dropped.

## The whole path: from letting go of the key to the first line

Five questions about our own plant cell picture, with the owner's recordings, through Claude Code 2.1.358.
Times in ms after the key is released, in the order asked. This is the first run; the repeat after the fixes follows.

| | Haiku 5.5 | Sonnet 5.6 |
|---|---|---|
| Question understood | 824, 883, 835, 770, 787 | 874, 844, 853, 789, 792 |
| Picture ready | 84, 59, 56, 60, 59 | 67, 45, 55, 47, 57 |
| First AI text | 1683, 1558, 1669, 1547, 1570 | 2077, 2137, 2234, 1688, 1759 |
| **First line; goal 2500 or less in 4 of 5** | 1754, 1722, 1834, 1626, 1776: 5 of 5, **Pass** | 2432, 2364, 2535, 2034, 2097: 4 of 5, **Pass** |
| First stroke drawn | 1889, 1888, 1975, 1710, 1924 | 2462, 2484, 2696, 2047, 2447 |
| **Circles on the right part; goal 90%** | 4 of 5, **Fail** | 9 of 9, **Pass** |
| Circles, separate check | 16 of 18, **Fail** | 18 of 18, **Pass** |
| *Repeat:* first line | 1769, 1801, 1804, 1533, 1612: 5 of 5, **Pass** | 2181, 2528, 2455, 2149, 2123: 4 of 5, **Pass** |
| *Repeat:* circles, recorded questions | 2 of 4, **Fail** | 9 of 9, **Pass** |
| *Repeat:* circles, separate check | 14 of 16, **Fail** | 18 of 18, **Pass** |

**Decision: Sonnet 5.6 for answers.** It is the only one that met both goals.

- Both place circles very exactly, usually within 1 px. Six of Haiku's seven misses are one mistake: asked for the
  nucleus, it circles the nucleolus inside it. In the seventh it circled a chloroplast as a mitochondrion.
- A sharper picture (1920 instead of 1568 px wide) did not help, so 1568 stays.
- Both answered in the language of the question.
- With typed questions the first line came after 0.8 to 1.1 s (Haiku) and 1.3 to 1.8 s (Sonnet), so understanding
  speech costs about 0.8 s of the wait.
- This is one simple, clean picture and few questions. The 20-picture set in stage 1 has to confirm it.

## App shell

| Check | Goal | Measured | Result |
|---|---|---|---|
| Builds with only the `dotnet` command | Yes | Yes, together with all other projects | Pass |
| Window shows `Sarv` and `सर्व` | Both correct | Both correct in a picture of the window | Pass |
| Memory after 30 s | Under 250 MB | 30 MB private working set, 118 MB working set | Pass |

- The window appeared after 4.8 s the very first time and after about 0.2 s from then on.
- It is an empty window. The overlay, capture and speech are not running in it yet, so their memory comes on top.
- The built folder is 283 MB. 117 MB of that is the speech engine for graphics cards.

## What stage 1 must do differently

**Names and formats that differ from the plan**

- `ScreenCapture.CaptureWithout` takes an `ICaptureExcludable`, which `OverlayWindow` implements, so that
  `Sarv.Windows` need not know `Sarv.Overlay`.
- `GraphicsCaptureFrameSource` replaces `DuplicationFrameSource`.
- Added: `CapturedFrame.ComposedAt`, `ToGray` and `ToPng`; `OverlayWindow.Monitor` and `MonitorChanged`;
  `MonitorGraphics`; `ScriptPlacement.ToScreen(map, command)`; `InkRenderer.Duration(item)`.
- `InkRenderer` must be disposed. Make one per drawing context and a new one when the context changes.
- `WhisperRecognizer` has an optional second parameter, `useGraphicsCard`.
- Cancelling an answer ends with `OperationCanceledException`, not `AiException`. Every other failure is an
  `AiException`.
- `ScriptPlacement.ToScreen` returns null for a shape that lies wholly outside the picture. Do not draw it.
- A line with several commands gives all of them; see `docs/script-format.md`.
- `SceneFile.Read` leaves out drawings it cannot read. An overload lists them.
- **Decide before saving is built:** a saved scene has no place yet for the picture under it or the monitor's position,
  though the spec says Save keeps the picture.

**Speed**

- Open the overlay, the capture, the speech model and Claude Code when the app starts. First use costs up to 3 s for
  capture, 1 s for the overlay and, the first time ever, 11 s for the speech model.
- That keeps a capture session open all the time, which sits badly with "no processor use when idle" and with privacy, and
  on Windows 10 would show its yellow frame permanently. Opening it when the key goes down is worth trying: opening took
  39 to 131 ms once the app had done it before.
- Get graphics devices from `MonitorGraphics`, never from the default card.
- First lines from Sonnet are close to the limit. Speaking the first words before the whole line has arrived could
  save about 0.3 s, and starting to read the speech while the key is still held up to 0.8 s. Neither was tried.
- A lost drawing costs up to three searches per frame. Search less often while lost.
- One full-screen picture takes about 9 MB of memory. Reuse the buffers when following a page.

**Speech**

- Allow only English and Hindi. The small model once took Hindi for Urdu.
- Decide what happens without a graphics card, and test it on such a PC.

**AI**

- Keep pictures at 1568 px on the long edge. Claude models before 4.7 shrink a 1568x980 picture without saying so,
  which would shift every circle. For those the picture must also stay within 1568 tiles of 28x28 px.
- Tell the AI to circle the whole part, not something inside it, if Haiku is offered.
- A restarted Claude Code process forgets the earlier questions, so the app has to give it a summary.
- Only `claude.exe` is found. Installations through npm have a `claude.cmd` instead and need support.

**Drawing**

- `ClearButton` (in `Sarv.Overlay`) was added at the owner's request. Call `Show` while the scene has drawings and `Hide`
  when it has none. `Clicked` comes on the button's own thread, so hand it to the scene's thread. Stage 1's island should
  take it over, with Undo, Hide, Save and "clear that" by voice, which do not exist yet.
- Clear during an answer removes what is there, but the rest of that answer is still drawn. Decide whether it should be.
- The owner accepts the hand-drawn look but wants it better.
- Labels are put in a simple default place and can cover things. Pen width and text size ignore display scaling.
- **Page following fades too often in code editors.** Compare the marked area in small parts, so that a box covering some
  of it does not matter, and try again with the owner.
- Changing a page's text size loses the drawing's place, and in a sheet of similar rows it fades after scrolling.
- `InkRenderer` keeps every drawing it has prepared, also after Clear. Make a new one then, or memory grows.
- Labels on shapes at the top edge land above the screen. Very long lines take very long to draw.
- An overlay whose monitor is unplugged is not hidden, and after a graphics reset still drawings need a redraw.

**Not tested**

- Windows 10, where a yellow frame shows while the screen is captured.
- More than one real monitor. Tests cover positions and refresh rates with stand-ins only.
- Sleep and wake, a driver reset, a display change or a full-screen game while capture is open.
- 150% scaling in person; 100%, 175% and 200% were tried.
