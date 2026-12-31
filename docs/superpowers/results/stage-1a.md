# Stage 1a results

Measured on 2026-12-31. The shared base for stage 1: contracts, fakes, settings, saved drawings, and the `Teacher`,
which leads a question from the key press to the finished answer.

| Check | Result |
|---|---|
| All tests | 335 of 335 in six projects; Core's 241 also 21 times in a row |
| A fresh worktree builds and passes with nothing but `.tools` | Yes (322 tests at that point, before the review's fixes); 1.1 GB per worktree |
| Independent review | No critical fault, 7 important ones, all fixed, each with a test that failed first |
| Stage 0's `overlay` and `capture` checks | Pass, except the two runs below |

- **`overlay`, first run:** 0 of 9 clicks reached the test window, because another window had come in front. The repeat gave 9 of 9.
- **`capture`, first run:** 1 of 100 pictures over a moving picture still showed ink. Two repeats: 400 of 400 clean. That run had
  a capture of 62 ms, longer than the 50 ms the code waits, after which it returns the old picture. Plan 1c, task 5 fixes this.
- **Kalam** has all Hindi letters tried, but no `→`, no subscripts and no Greek letters. The fallback fonts write those.

## Not tested

Nothing here has met a real microphone, voice, AI or window yet. The fakes stand in for all of them.

## Decisions the plan did not settle

- Setup: Ruling: work on branch stage-1-shared and fast-forward main after the final check, although the plan says main — keeps main always checked — cost if wrong: none.
- Task 3: Ruling: ToPicture rounds to 2 decimals; Area(command) added to ScriptPlacement — short lines for the AI, one place that knows shapes' bounds — cost if wrong: none.
- Task 4: Ruling: IDrawingStage gets End(answer) and Remove(answer); UndoLast skips answers without drawings — otherwise a spoken-only answer eats an Undo, and pictures of finished answers stay in memory — cost if wrong: two small members.
- Task 4: Ruling: Retry and Continue take a fresh picture instead of the old one — the old one's window places are gone and the page may have moved — cost if wrong: one line each.
- Task 4: Ruling: 45 s without a new line in the middle of an answer counts as cut short — every wait needs a limit — cost if wrong: one constant.
- Task 6: Ruling: ScreenTurn finds .tools through SARV_MODELS, which tools/dev.ps1 sets from the git common folder, and falls back to the temp folder — no git call from code — cost if wrong: one method.
- Task 6: Ruling: a command's name can include an option ("draw --file"), so that UsesScreen stays a plain yes or no; test-window never takes the turn, because a command holding it starts test-window — cost if wrong: none.
- Final: Ruling: window places go into ScreenPicture (noted at capture) instead of calling Begin earlier — exact moment, no empty answers to undo — cost if wrong: one property.
- Final: Ruling: "साफ कर दो" and a few more ways to say clear are commands too — the AI cannot clear, so the student would get talk instead — cost if wrong: a list entry.

## Small problems left for later

- Remembers can miss a restart between the look and the send (tutor loses context once, 1d told).
- hand-edited pen colour or speed is not validated.
