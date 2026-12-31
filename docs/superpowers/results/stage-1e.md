# Stage 1e results

Measured on 2026-12-31 on the owner's laptop: Windows 11, 1920x1200 at 125% and 165 Hz, Intel graphics driving the screen,
plus an RTX 5050. Numbers are as measured, failures included.

## The island's window

**Way 1 is used:** a WinUI window without a frame, see-through, cut to the pill. Ways 2 and 3 were not needed.

| Check (`Sarv.Proof island`) | Goal | Measured | Result |
|---|---|---|---|
| Focus during 50 changes of size and text | Unchanged, every time | Unchanged at 300 of 300 looks; the test window counted no loss of the front or the keyboard | Pass |
| 12 points 2 px outside the pill | The test window, 12 of 12 | 60 of 60, for five shapes | Pass |
| The same while the pill moves (added) | Free again within 100 ms | 54 ms at most | Pass |
| A click on the pill does not bring it to the front (added) | Yes | Asked by a message: yes. No real click was made | Pass |
| Edge of the pill | Smooth, no fringe on light and dark | Looked at, enlarged 8 times: smooth on both | Pass |
| Size changes on the screen | 95% of gaps within 17.5 ms | 6.6 ms; median 6.1, longest 8.2 | Pass |
| Content outside the shape during changes | Never | 0 of 316 pictures | Pass |
| Nothing but the pill to be seen (added) | Nothing | 5 of 5 shapes | Pass |
| Windows' full-screen state | Unchanged | Unchanged | Pass |
| Left out of captures at all times | Yes | In 0 of 162 pictures, taken while it changed size | Pass |
| Text box | Gets the keyboard; closing gives it back | Both, asked for in code, not by a click | Pass |

**What went wrong on the way**

- WinUI gave the window a thin frame, round corners, an edge and a shadow, all of the whole window and not only of the
  pill. The first pictures of the pill alone did not show the shadow. The check "nothing but the pill" was added for that.
- A shrinking pill lost its ends for a moment (85, then 6 and 5 of about 316 pictures): a new region counts at once, but
  a drawing reaches the screen some frames later. The region now also covers the shapes of the last 60 ms.
- **At first the pill moved at 55 pictures a second: 95% of gaps within 18.8 ms, a fail.** The cause is the graphics card.
  NVIDIA's driver puts every program on this laptop on its own card, although Intel drives the screen, so each picture
  has to cross over. Stage 0 found the same for the overlay. WinUI lets nobody choose the card.
  - `Graphics.cs` asks the driver for the other card, through the environment variable `SHIM_MCCOMPAT` of this one
    program, and only while WinUI starts. After five frames the old value is back.
  - It must not stay: with it, the speech model needed **18.6 s instead of 0.7 s** for 4 s of sound. With it only during
    the start, speech in the same program took 719 ms.
  - The variable is not documented by NVIDIA. If a driver ignores it, the island moves at 55 pictures a second again.
    It is not used when an NVIDIA card drives any screen.
- Windows' screen capture gives about 60 pictures a second at most, so it cannot judge the goal of 17.5 ms. The check reads
  one row of pixels off the screen every 6 ms instead. The same look at stage 0's overlay, which draws 163 times a
  second, gave 6.1 ms.
