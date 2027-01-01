# Stage 2 results: the blackboard

Measured on 2027-01-01 on the owner's laptop (i7-14650HX, 1920x1200 at 125%, 165 Hz, Intel graphics for the screen, RTX 5050). Numbers are as
measured, failures included. **The owner's round has not taken place yet**: nobody has used the board with a real mouse, pen or keyboard.

## What there is now

- A full-screen board that writes while Sarv speaks: notes, facts, definitions, formulas, tables, steps, sketches and pictures, in English and Hindi.
  It opens by asking ("in depth", "on the board"), by a button, or when the AI hands a question over.
- Two conversations: a quick one for the screen, a deeper one for the board. They can have different AIs.
- The student can move, change, write, draw, undo, and ask for changes. "I always want ..." is kept for all answers.
- Pictures from Wikipedia's articles, with their credit.
- Boards save themselves. A list opens old ones.
- **Export** as one picture for each page, or as a PDF, into `Documents\Sarv`. In the board's colours of that moment, twice as fine as the screen.
  An older export is never overwritten. "Delete everything" with the saved drawings removes the exports too.
- What a page of the export is: as the board shows it. What reaches over the edge makes the page larger. A block or a free stroke does that to each side by half a page at most; what is
  further away, or below or above all pages, gets a page of its own. A stroke that belongs to a block stays with it however far it reaches, and makes that page as large as it takes.
  Empty pages are left out, also those that a slanting stroke only goes past. No page has more than 16 million points (an ordinary one has 6); a larger one is drawn a little coarser.
  A picture that is still looked for is left as its caption.

Decisions made on the way, and small faults left: [stage-2-decisions.md](stage-2-decisions.md).

## The goals

| Check | Goal | Measured | Result |
|---|---|---|---|
| Board opens: first frame / in full | 150 / 600 ms | 47 to 119 / 389 to 423 ms | Pass |
| Gaps between frames while it writes, 95% | 17.5 ms | 6.4 to 6.8 ms; over 15 questions 6.6, longest 12.8 | Pass |
| A board that stands still | 2% of a core | 0.00 to 0.94% | Pass |
| Memory with 60 blocks | 250 MB | 132 to 152 MB more | Pass |
| Closed again with 60 blocks, two minutes later (shortened to 1 s in the check) | (none) | 170 to 172 MB more than the empty app while closed, **93 to 100 after letting go**. Before, all of it stayed until Sarv quit | |
| Opening after that, first frame | 150 ms | 119 to 123 ms, against 26 to 27 when the board was closed only a moment ago | Pass |
| Graphics card lost | Same picture in 2 s | 84 to 124 ms | Pass |
| Drawn after the pen moved / a block was dragged, at most | 16.7 ms | 5.8 to 7.2 / 4.2 to 6.4 ms | Pass |
| List of 200 boards, the newest 50 | 200 ms | 4 ms | Pass |
| A kept board is there again | 1 s | 45 to 55 ms | Pass |
| Ready without ever being opened | 60 MB | 13 to 15 MB | Pass |
| End of thinking to the first writing, spoken question | 1 s | Before today's fix 558 to **1119** ms, missed in several runs. **After it 472 to 529 ms** | Fail, then pass |
| The same, sent to the board by the AI | 1 s | 713 and 725 ms before, 400 to 428 after | Pass |
| First line to first sound (`whole`) | 300 ms | 370 to 666 ms before, **310 to 376 after**. See below | **Fail** |
| First writing, live | 6 s | 3.7, 2.1, 2.7 s (and 3.8 in an earlier run) | Pass |
| First sentence, live | 8 words | 7, 7, 8 in the three answers that explain; **9 and 12** in the two that carry out a wish | **Fail** in 2 of 5 |
| Pictures from Wikipedia that fit, 10 topics | 8 | 9, slowest 1.0 s (goal 3). **The two runs at the end got 5 and 7 of 10**, see below | Pass, then **fail** |
| Export: PDF / pictures, 3 pages | (none) | 0.3 / 0.4 s; 1.2 MB | |
| Export of 60 blocks while the board writes on | 17.5 ms between frames | 0.6 s, 4.2 MB with its pictures; gaps mostly 6.4 to 12.7 ms at 95%, but **18.0 to 18.3 in 5 of 34 runs**, also with the code of before the last fixes | Mostly pass |
| Memory during that export, above the empty app | A limit of its own of 400 MB; 250 is for the open board | **357 to 363 MB at the most, so over the 250**, for about half a second; 159 to 163 right before it. At first it was 485 to 608. See below for several exports in a row | Pass |
| What 10 more exports leave behind | 50 MB | Mostly nothing, 42 MB at the most; once 79. At first every export left up to 50 MB for good | Pass, once fail |
| 15 questions on one board: memory after the 5th and the 15th | 50 MB more | 237 and 210 MB, 239 at most | Pass |
| The file of a board | (none) | 3 KB for the live board of 37 blocks without pictures; 15 MB for 60 blocks with 5 large pictures, written in 14 ms | |

All 2,019 tests pass, all run on the final code: Core 434, AI 297, Board 405, Ink 278, Overlay 114, Shell 215, Windows 276.

**Several exports in a row.** .NET clears away later what the exports before have used, when it likes. Until then the peak of the next one was up to **458 MB**, and the board at rest
after 13 exports stood at 215 to 347 MB more than the empty app, so also over the 250. The check clears that away first, because it is about one export.

**Checks that cover the screen**, run while nobody used the PC: `board`, `whole --board`, `island --start` and `board --app` pass. `whole` fails in one line, `first-sound`. Beside the screen:
`board --pictures`, `whole --board --apart`, `island --windows`, `whole --long` pass; `pictures` fails, see "Wikipedia refused".

**The way students get it** (`board --app`): their program, a folder of its own, a board opened from the list, exported, quit, started again, opened again and exported again. **The first run
failed:** after the new start both formulas in the PDF were written by hand instead of typeset. The board and the export had typeset them at the same moment, which the formulas' package
does not bear. That is fixed, and the second run gives the same PDF as before the restart, byte for byte.

All of these were run again on the final code, except `pictures`, `whole --long` and the live questions. `whole --board --apart` gave 830 ms once for the first writing of a spoken question and 491 the next time (goal 1000).

## Why the voice came late

Every part was measured by itself, without a sound being heard. For "This is the nucleus.", 1.4 s long:

| Part | Before | Now |
|---|---|---|
| Kokoro makes the sentence | 285 ms (265 to 312) | the same |
| The loudspeaker is set up | 115 ms, **after** the voice was made | at the same time |
| The loudspeaker wakes up | **450 ms more**, when nothing was heard for about 5 s. That is before almost every answer | 0: it stays awake from the moment the keys go down until 20 s after the last sentence **began** |
| From "play" to the first sound | 125 ms, or 565 to 600 after a rest | 2 to 11 ms |

1. **The loudspeaker fell asleep.** Sarv held it open, but without playing. That was not enough: after 3 s of quiet it was still awake, after 6 s it was not.
   This is also why the numbers jumped from run to run. Now silence is played into it.
2. **Two things were done in order that can be done at once:** making the sentence and setting up the loudspeaker.

An earlier version of this page named a third cause: that getting the second language ready made the first sentence wait. **That was wrong.** A test shows that a sentence that was waiting already
came first before. What is true: when the second language is being made ready at that very moment, a sentence waits for it, up to 0.4 s, and it still does.
The second language now gives way to the first sentences. So it can come in the middle of the first answer, and hold up the next sentence there by as much as 0.4 s.

**What is left is Kokoro itself.** The shortest sentence costs it 285 ms on this processor, so 300 ms from line to sound leaves 15 ms for everything else. Two
to sixteen threads and five settings of its runtime were tried: none is faster than the 8 threads it has. The goal was set when Windows' own voices spoke.
It was not lowered here. What would help: a faster model, or beginning to play before the sentence is complete.

**The PC's state** was not the cause today. It ran at 190% of its basic speed while speaking, so neither heat nor a saving mode held it back. But load matters: with every
processor busy the same sentence took 885 to 1741 ms, and in Windows' saving mode for programs about 1300. C: is 99% full and 2.4 of 24.8 GB of memory were
free; neither showed in the numbers.

## Five live questions

Claude Code with Opus 5.6, our own picture of a plant cell, the board beside the screen and muted, once. Only "short notes, please" was kept at first.

| # | Question | First writing | Words of the first sentence | What came |
|---|---|---|---|---|
| 1 | Explain this in depth. | 3.7 s | 7 | 16 blocks of 8 kinds; the sketch has all six parts in the right places |
| 2 | Why does this cell need a wall? | 2.1 s | 7 | Three blocks: osmosis, the wall pushes back, plant cell against animal cell |
| 3 | Make the notes shorter. | 2.8 s (first change) | **9** | 11 of 19 blocks changed in place, 165 words became 108. Writing them took 41 s |
| 4 | I always want examples from cricket. | 4.7 s (first line) | **12** | The wish is kept; a table "cell part, in cricket, why"; the worked example now has a cricket ball |
| 5 | What is Newton's second law? | 2.7 s | 8 | 17 blocks. Bat and ball in the sketch, and the example is "a cricket catch" with right numbers |

- **The wish is followed by name now.** Earlier a ball was all that was left of it.
- **No cricket in the first three answers**, when only the other wish was kept. The instructions no longer name a field. One run is no proof, but there is nothing left in them to pick up.
- As a teacher: the order is good, the facts are right, each answer ends with a typical mistake and one line to remember. Less good: after shortening, "They have both" no
  longer says both of what; the word over the arrow in photosynthesis stands behind it instead of on it; the last third of a page often stays empty, because a sketch or an example moves to the next one.

## Wikipedia refused

At the end the ten topics were asked for twice more, less than ten minutes apart. First five pictures came and then seven; the rest were
**refused with 429, too many requests**. It was not tried again. In a lesson the picture then
stays a caption, so nothing breaks. After a refusal Sarv asks nothing more for that picture. The check asks for ten
topics within a few seconds, which no lesson does. Still, Sarv does not say who makes it, and Wikimedia is stricter with such programs. It is on the list for shipping.

## Not run, and what only a hand can prove

`tools/owner-check-stage-2.ps1` leads through most of this in about 12 minutes. **Its questions and steps were never run**, only its checks at the start.

- A real mouse, wheel, pen with pressure, fingers, and the ball of the hand.
- The keys through the real keyboard: Esc over a full-screen video, Enter and Delete, Ctrl+Z, Ctrl+Alt inside a text box.
- Typing Hindi, where Enter must choose the word. This PC has no Hindi keyboard, so the script leaves it out here.
- What a screen reader really says. The names were read, but by our own check.
- A second monitor, and scales of 150 and 200%.
- The loudspeaker being changed or unplugged in the 20 seconds in which it is now set up ahead. The tests only know stand-ins.
- A headset over Bluetooth with the loudspeaker kept awake.
- A full disk during an export. Only the message for it is tested.

## Known and left

- `Rename` for a board has no button. The list has no small pictures.
- A wrong picture can stand under a right caption: a painted quasar for "the first image of a black hole".
- The words on the buttons are English only.
- Two buttons say "Undo", and during an answer they differ: the one on the island stops the answer before it takes back the last step, the one on the board only
  takes back the last step, and the answer goes on.
- There is no redo.
- With two monitors, the AI sees the one the board is on, also when the student asks while looking at the other.
- Only the newest 60 blocks are told to the AI. It hears how many older ones there are, but not what is in them.
- The first question on an empty board sends the page it was opened from. After "New" there is none any more, and then the AI sees the empty board. Any window of another program over the board, however small,
  makes the picture one of now.
- **For a later stage:** whoever adds fields to blocks that exist already must raise the version in the file of a board (`BoardFile.Version`). An older Sarv would otherwise open it and drop them without a word.
- `Teacher.cs` has about 1,160 lines and `BoardStage.cs` about 1,070. They should be split before more is added.
- A question from another window while the board is open behind it: the picture of that window is taken first, and then the board comes to the front with the first block of the answer, with the
  keyboard. Whoever types on in the other window by then types into the board.
