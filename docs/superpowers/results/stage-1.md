# Stage 1 results: everything joined

Measured on 2026-12-31 and 2027-01-01 on the owner's laptop (1920x1200 at 125%, 165 Hz, Intel graphics for the screen, RTX 5050).
Numbers are as measured, failures included. **The owner's round has not taken place yet**, so nothing here was tried with
real keys, clicks or a real microphone. The parts by themselves: [1b](stage-1b.md), [1c](stage-1c.md), [1d](stage-1d.md), [1e](stage-1e.md).

## First: Claude Code tells the AI the student's email address

**The rule "names and email addresses are never sent to an AI" does not hold with Claude Code on a Claude plan.**

**Decided by the owner on 2027-01-01:** Claude Code stays while Sarv is being tried out, pictures are sent without waiting longer for password fields, and
there are no age controls yet. What has to be done before shipping is in [before-shipping.md](../../before-shipping.md).

Claude Code 2.1.358 adds a text of its own to the first question of each conversation. It was read on this PC with an invented account and
a made-up server on this same PC; nothing went out, and the real sign-in was not used. It contained:

- "The user's email address is ...", the address of the signed-in account. **There is no switch for it.** Claude Code's own list of open problems has
  this one ([116371](https://github.com/anthropics/claude-code/issues/116371), [81138](https://github.com/anthropics/claude-code/issues/81138)). `CLAUDE_CODE_USER_EMAIL` changes nothing. `--bare`
  leaves it out, but does not work with a plan.
- The path of the folder it runs in, which had the Windows user name in it. **Fixed:** it now runs in `C:\Program Files\Common Files`.
- The Windows version. The student's account number goes along as well, but beside the question.

It goes to Anthropic, which has the address already, since it is the account's. Still, the model gets to read it. All live questions to Claude Code since
stage 0 had both in them. Codex's request held neither, read in the same way, but with a made-up provider and not with a ChatGPT account.

What Sarv does now: the page "What is sent" says that Claude Code adds the address. The choices are:

1. **Keep it so (recommended for now).** Only adults may use Claude Code in Sarv, the address goes only to the company that has it, and it is said openly.
2. Offer Claude Code only with an API key, where `--bare` works. Then it costs money per question, and Anthropic's API is offered already.
3. Take the text out of Claude Code's messages on their way. Not recommended: it means reading the traffic with the student's sign-in.

## The whole path

`Sarv.Proof whole` makes the parts as the app makes them (`Parts.Real`) and replaces only the keyboard, the microphone and, without
`--live`, the AI. It shows our own page with the plant cell over the whole screen. Right before a question goes to the AI, the very picture
that would be sent is compared with that page, and nothing is sent if it differs. This never had to stop a question.

| Check | Goal | Measured | Result |
|---|---|---|---|
| Key released to first line, 5 recorded questions, twice, Sonnet 5.6 | 2.5 s in 4 of 5 | **First run 7 of 10** (2.07 to 2.96 s). After one change, 9 of 10 (2.11 to 2.58 s) | Fail, then pass; see below |
| The same with Codex (GPT-6.1 Terra), one round of 5 while the page moves | 2.5 s in 4 of 5 | **2 of 5**: 3.55, 2.35, 2.60, 2.36, 2.65 s. The first may include the start of the agent | **Fail** |
| First line to first sound | 300 ms | 113 to 238 ms, 8 English answers; 67 to 192 with prepared ones | Pass |
| A drawing begins with its sentence | 300 ms | 66 of 66 in the two runs, longest 178 ms. **In the scrolling round with Codex 3 of 5 took 373 to 509 ms** | Pass with Claude Code, not with Codex |
| Circles on the right part | 90% | 20 of 20 | Pass |
| Page scrolled while the AI thinks, 5 questions | Right or faint | With Codex, 5 drawings: 4 clear and right (0 px off), 1 faint, none wrong | Pass |
| The same with prepared answers | Right or faint | 15 of 15 clear and right, every run | Pass |
| Second question during an answer | Old sound silent in 100 ms | 4 to 5 ms | Pass |
| Saving | (none) | 0.2 s; the picture under the drawings is clean, the ink is in the PNG | Pass |
| Memory of the real program, no speech model, no AI | 250 MB | 79 MB of its own | Pass |
| Real program for 60 s, nothing drawn | 0.5% of one core | 0.13 and 0.18% | Pass |
| Save, and Quit right after it | Saved | At first the drawing was lost without a word. Now both files are there | Fail, then pass |
| No capture open then | None | None, with the same parts in the measuring program, 12 s after the last drawing went | Pass |
| Island on the screen and key working | 1 s | 0.5 s; 1.0 s for the first start of the day | Pass |

**The first line.** Understanding speech takes about 745 ms. The picture is ready after 115 ms, at the same time. All the rest, 1.3 to 2.2 s,
is the AI until its first line is complete. The slow ones began with long Hindi sentences, and a line can only be spoken when it
is whole. The tutor's instructions now ask for a first sentence of at most 8 words. That was the only change between the two runs.
It is one run each: the average went from 2.40 to 2.25 s, which could partly be chance. **The goal is met with Claude Code and Sonnet 5.6, but
without much room. With Codex it is not met** in the only round there is. That matters, because Codex is the one plan that 13 to 17-year-olds may use.

**Late drawings with Codex.** All three were in Hindi answers, which are only shown on this PC. Then the sentence appears at once, while the AI may still be writing
the circle; a spoken sentence takes 0.1 to 0.2 s to begin. That would explain it, but it was not measured.

**Idle with drawings.** With 9 drawings on a page that stands still, the real capture and the real window tracker, Sarv used 17 to 18% of
one core. Windows sent 20 pictures a second. It sent just as many (20.2) of the same page without any drawing of ours. So it is
not Sarv that keeps the screen moving; which program it is was not looked for, and none was closed. What Sarv costs on a
screen that really stands still is therefore still **not shown**. With nothing drawn it costs nothing.

**The program that students get** (`whole --app`), one question each. It understood a recording in 0.8 s, circled the nucleus on the real screen,
and ended within 0.6 s of Quit with none of its 2 helper programs left. The answer began after 2.4 s with Claude Code and after 4.2 and 4.5 s with
Codex, in both cases with the start of the agent. This was the first time that Codex went the whole path.

**All checks on the final code:** 1,099 tests; `whole`, `whole --app`, `whole --idle`; `island --start`, `--private`, `--windows`, `--pictures` pass. `overlay`, `capture`,
`scroll --self-test`, `stage --self-test` and `picture` passed on the code before the review's fixes, which touch neither the overlay nor the capture.
**`island --demo` could not be repeated at the end:** Windows did not let its test window take the front, because another program had it, and without that the check stops by itself.
It last passed, 26 of 26, on commit 8112d31; the island's own code is the same since then, but `SarvApp` around it is not.

## What changed with the joining

- **No window of Sarv is ever in a picture.** Settings and first start are left out of captures from before they are first shown. Lists, hints and
  menus are windows of their own; without the extra watch, an open list and a hint were in the picture with 6,522 pixels. `island --private` checks it.
- `WindowTracker.Ours()` no longer counts windows that are left out of pictures.
- **`island --windows` passed on wrong pictures** (`first-1-who`). The check now wants the window itself in front at every point. The cause was an order of closing in
  the test mode only: in the real program, the first start came up in front of another program's window before and after.
- Opened details of a problem stay open after a click on them, so that they can be copied.
- The demo and the picture modes are a second build of the same program (`WithStandIns`). They could not move into the proof app, because it
  cannot show WinUI. The program for students has no stand-ins and no way to show its windows in a picture.
- The speech model is offered as a download, with its size, on the Voice page and in the first start. Its checksum is checked. **No real download was made**;
  the tests use made-up answers.
- "Delete everything" ends the conversation first, and never touches `SARV_MODELS`. Runs with `--folder` have their own keys and
  leave Windows' start-up list alone.

## The review

A fresh reviewer read the whole branch: nothing critical, five important faults. All are fixed, each with a check that failed first.

- **Quit right after Save lost the drawing**, and could leave unfinished files with a picture of the screen. Quit and "Delete everything" now wait for
  the save, and "Delete everything" removes unfinished files.
- **"Delete everything" could leave the AI its memory** if the AI was just starting. It no longer waits for that, and whatever could not be forgotten in time is
  forgotten before anything else is sent.
- **The first start did not say that there is a smaller speech model** for PCs without a graphics card. It now offers the choice.
- **`whole` could have passed on some faults.** It now also looks at the pixels on the screen, counts drawings that never began, wants drawings to be clear and not only
  "not wrong", and checks that the page has really moved. All of it was run again. The first scrolling round with an AI did not count: the page had
  moved before the question was sent.
- **The owner's script** was wrong or silent in five places.

Two of its smaller points weighed more than it thought. `--obey`, the switch for our checks, also worked on the student's own settings; now it needs `--folder`. And its guess that
an agent may pass on the Windows name led to the finding at the top.

Left as they are:

- The card "Keys" says "It works" even if the speech model was skipped. The first question then says what is missing.
- A download that breaks starts again from zero (up to 574 MB). A folder without the right to write is reported as a full disk.
- If Windows refuses the watch over lists and hints, the log does not say so.
- If another program makes a file of the same name in the second of saving, cleaning up could remove it.
- On a Windows without media features, Sarv does not start, instead of being silent.
- Any shortcut that begins with Ctrl+Alt starts the agent, which then stays until Quit.


## Not tested

- Everything in the owner's round (`tools/owner-check-stage-1.ps1`): real keys and clicks, typing in other apps, sleep, full screen, a second monitor.
- A real download, and the Anthropic API with a key.
- Claude Code with real questions since it runs in another folder. Its start there and its first request were checked, but only with the invented account.
- Memory after the first question. The 79 MB are from a fresh start.
- Hindi speech output: there is no Hindi voice on this PC, so Hindi answers were only shown.
- The entry in Windows' start-up list from the app itself. No check may write it.
- Questions about anything but our test page.

## For the main session

1. The owner decides about the email address **before** the round, because its first step chooses Claude Code.
2. After the merge, build the program for students in the folder where the owner will run the script. The script refuses a program that is older than the last change:

   ```powershell
   . .\tools\dev.ps1; dotnet build proof\Sarv.Proof -c Release
   ```

3. If Claude Code stays, run `whole --app claude-code claude-sonnet-5-6` once before the round. No real question has gone through Claude Code since it runs in its new folder.
4. Change the comment of `IWindowTracker.Ours` in `src/Sarv.Core`. It still names the island, the settings and the buttons, which no longer count:

   > What our own windows cover now in a picture of the screen, in screen pixels, but not the drawings, which cover nothing. Windows that are left out of
   > pictures, as all of Sarv's are, do not count: the picture shows the page beneath them. `Changed` does not tell when they move.

## What stage 2 must do differently

- Any text or option that an agent adds by itself has to be read before it is offered, as was done here. The script for it is short: a made-up server, an invented account.
- A check must also count what is missing, and not only judge what is there.
- What must be finished at Quit or "Delete everything" has to be a task that both can wait for.

## Left for later

- `IFrameSource.Recycle` is still unused, because `IsUnmoved` reads pictures outside the lock. It belongs together with the idea from 1b to read
  only the needed part of each picture. Both would lower the cost while a drawing is followed.
- First line: sending the first words to the voice before the whole line has arrived would save the most.
- Open with the owner: what happens when a program has not said within 300 ms where its password fields are.

## For the owner

1. Claude Code and the email address: see the top.
2. `.\tools\owner-check-stage-1.ps1`, from your own PowerShell window, about 20 minutes.
3. The questions in [1d](stage-1d.md#for-the-owner) that need no trial: the tone at each level, "College" and "PhD" under 18, and declined questions.
