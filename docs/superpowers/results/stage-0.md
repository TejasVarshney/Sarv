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
| Smoothness, 40 strokes for 10 s over a moving picture | 95% of gaps between frames within 17.5 ms | 16.9 ms; median 16.7, 99% 17.0, longest 17.3 | Pass |
| Idle cost over 5 s | Under 0.5% processor | 0.00% of one core | Pass |
| Can be left out of captures (added) | Gone while excluded, back afterwards | Both | Pass |
| Not taken for a full-screen app (added) | Windows' notification state unchanged | Unchanged, after a fix | Pass |
| Owner: smooth over a real video, clicking and typing work, lines up after a scaling change | Yes | | Pending |

- Frame gaps are measured in the app, from one completed frame to the next, at the screen's refresh rate of 60 Hz.
- The first frame takes 190 ms, and took about 1 s the very first time, because the graphics card has to be opened.
- At first the overlay made Windows report a full-screen app, which holds back the student's notifications.
  Marking the window with the `NonRudeHWND` property fixed it.
