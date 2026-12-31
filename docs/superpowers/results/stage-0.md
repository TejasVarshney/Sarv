# Stage 0 results

Measured on 2026-12-31 on the owner's HP OMEN laptop: Windows 11, 1920x1200 screen at 125% scaling, Intel UHD
graphics driving the display, plus an RTX 5050. Numbers are as measured, including failures.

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
| Owner: smooth over a real video, clicking and typing work, lines up after a scaling change | Yes | | Pending |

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
| Time of `CaptureWithout` | 80 ms or less | Longest 32 / 35 ms, median 20 / 23 | Pass |
| Owner: no flicker during 20 captures | None seen | | Pending |

- Waiting for two `DwmFlush` calls, as planned, left the drawings in some pictures. A picture that Windows is already
  putting together keeps them, for up to one refresh. `CaptureWithout` now only accepts a picture dated at least one
  and a half refreshes after hiding.
- Opening the screen takes about 100 ms, but 1 to 3 s the first time a new program does it.
- On Windows 10, Windows draws a yellow frame around the screen while capture is open. Windows 11 does not. Not
  tested: there is no Windows 10 PC here.

## Following a scrolling page

Self-test: a test window scrolls real text by itself through 12 glides and jumps of up to 1600 px, at known
positions, so every stop can be checked exactly.

| Check | Goal | Measured (two runs) | Result |
|---|---|---|---|
| Circle on the right spot at each stop | Every stop, never a wrong one | 12 of 12 / 12 of 12 | Pass |
| Delay after the page stops | 100 ms or less | Longest 42 / 62 ms, median 6 / 9 | Pass |
| Time to find one shift, 440x1150 px | 25 ms or less | Median 8.4 / 8.3 ms, longest 28 / 37 | Pass |
| Owner: browser article | On its spot within 100 ms, never on the wrong thing | | Pending |
| Owner: PDF | Same | | Pending |
| Owner: code editor | Same | | Pending |

## Drawing by hand

| Check | Goal | Measured | Result |
|---|---|---|---|
| Hindi letters joined correctly, finished and half-written | No broken letters | Checked in rendered pictures of क्षेत्र, हिन्दी, केंद्रक, प्रकाश संश्लेषण | Pass |
| Owner: looks hand-drawn, Hindi correct | Yes | | Pending |
