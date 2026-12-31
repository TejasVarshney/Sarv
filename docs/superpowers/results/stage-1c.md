# Stage 1c results: keys, capture and speech

Measured on 2026-12-31 on the owner's HP OMEN laptop (Windows 11, 1920x1200 at 125%, 165 Hz, RTX 5050), while three other
sessions were building and testing on it. Numbers are as measured, failures included.

**Disturbed runs.** Stage 1e said afterwards that its full-screen test windows had been in front without the shared turn, at about 20:35 to 20:37, 20:46 to 20:49
and 20:54 to 20:59. `capture`, `speak` and `picture` were run again after 21:33 under the shared turn, and passed. The disturbed runs are kept below and marked.

## Summary

| Part | Goal | Measured | Result |
|---|---|---|---|
| All tests of `Sarv.Windows.Tests` | All pass | 249 of 249 | Pass |
| Talk key | The keyboard waits under 1 ms (99%) | 1.8 µs, longest 241 µs, over 4000 fed-in keys | Pass; **no real key was pressed** |
| Microphone, first sound, opened without warning | 150 ms (median) | 222 ms; earlier runs 224 to 273 | **Fail** |
| Microphone, got ready 200 ms before | the same | 61 ms, longest 65; other runs 61 to 83, one of them longest 575 | Pass |
| Speech to text, large model | As in stage 0, 800 ms or less each | The same five texts; 740 to 806 ms, second run 755 to 844 | **Fail** in 1 and 2 of 5 |
| Preparing a spoken sentence | 200 ms or less | Longest 47 ms; earlier 34 to 139 | Pass |
| Going silent | 50 ms or less | 2 to 3 ms until the device is stopped, 9 sentences | Pass; measured at the device, not by ear |
| Picture without drawings and passwords | 20 of 20, in 150 ms or less | see below | Passwords: pass since the fixes, 3 earlier runs failed. Drawings: pass, but **2 early pictures with ink are not explained** |
| Password fields on a very long web page | Black in every picture, 150 ms | **Both visible in the first picture**; 329 to 342 ms (median) | **Fail** |
| `capture` five times, moving picture | 500 of 500 without ink | 500 of 500, and 500 of 500 over a still one, repeated after 21:33 | Pass; an earlier disturbed run proves nothing, see below |
| `capture --sure`, stricter | All without ink | 3000 of 3000, 6 runs | Pass |
| `capture`, time | 80 ms or less | 5 undisturbed runs: longest 32 to 43 ms. Before that, 2 of 8 runs took up to 114 and 166 ms, both at disturbed times | Pass when undisturbed |

## The screen picture

**A cause of the fault of stage 1a was found and is guarded against.** When Windows is held up for longer than the wait, or when a new picture is
dated too early to be sure, `CaptureWithout` used to return the old picture. Now it opens the screen again while the drawings
are still hidden, and takes only a picture that Windows put together after the hiding. If that fails too, it throws. It also
used to count from before the call that hides the drawings, not from after it.

**Not explained:** two pictures of the early `picture` runs had ink-coloured pixels, and they were taken with this same capture code. Stage 1e's
windows are the likely reason for the first, at about 20:37. The second came at about 20:40, just after the times it named, so for that one it is only possible. Since then no picture of any proof had ink.

500 clean pictures alone would not prove much, because the fault came about once in several hundred. So it was forced:

| Check | Result |
|---|---|
| First picture after opening again (still and moving, with and without ink) | 80 of 80 put together after the hiding, none with ink; it costs 33 to 65 ms |
| No new picture comes after hiding (forced), still and moving page, drawing in sight | 20 of 20 and 20 of 20 clean in every run; 118 to 142 ms (median), up to 189 |
| `capture --sure`: a picture counts only if the drawing could be seen just before and just after it | 3000 of 3000 clean in 6 runs (the first 5 with an earlier form of the command); 421 of them after opening the screen again |

**One disturbed run of `capture`.** In its 7th run, at about 20:58, the drawing was back in only 82 and 4 of 100 normal pictures, 50 ms later. Most likely
a full-screen window of stage 1e covered it; nothing recorded that at the time. Its "100 of 100 without ink" therefore proves nothing. All other runs had it
back every time. `capture --sure` was written for this and says what lay on top, but it did not happen again.

**Picture proof** (`picture`): 20 pictures each over a still and a moving page with a real password box and a drawing.
Median 44 to 55 ms, longest 119.

- **A real leak was found this way, and fixed.** Now and then the password box was not black in 2 or 3 pictures in a row. The proof was
  made to write down which windows were on top, and caught it: a window that leaves itself out of pictures (the island of another
  session's test) lay over the box. The search took the field for hidden and did not paint it, but the picture shows what is under
  such a window. Now only windows that surely hide what is below them count: not those left out of pictures, and not those that can be
  seen through. Tests: `A_field_under_a_window_that_is_left_out_of_pictures_is_found` and `A_field_under_a_window_is_found_if_that_can_be_seen_through`.
  Sarv's own island would not have caused it in the finished app, because our own windows never count; recorders and chat programs could have.
- **The review found a second leak, also fixed.** One program that hangs held up the search of all windows, and a search still running from
  when the key went down was used again, so a field that was scrolled meanwhile could be painted at its old place only. Now every picture asks
  every window anew, all at once. This helps only when the window answers within 300 ms, see the long page below. While one program hung, another one's window answered within 5 ms. Tests: `A_field_that_moved_while_another_program_hangs_is_found_at_its_new_place`,
  `Another_monitor_is_searched_while_a_program_on_the_first_one_hangs`.
- That two earlier runs, without this record, failed for the same reason is likely, but not proven. Each also had one picture with
  ink-coloured pixels (see above).
- Before that, the proof's own test page answered other programs too slowly, like a program that hangs. The search for password
  fields then ran out of its 300 ms, and the box was left visible in 2 to 16 of 20 pictures. This is the plan's limit at work, and it can happen
  with a real program that hangs, unless the password field has the keyboard.

**Password fields in a browser** (`picture --browser`, Edge with a page of ours; one field is half scrolled out of view):

| Page | First picture after the browser started | Next 11 | Search out of time | Time (median) |
|---|---|---|---|---|
| Short | Clean | 11 clean | 0 of 12 | 47 to 74 ms |
| 4000 paragraphs | **Both fields visible** | 11 clean | **3 of 12** | 329 to 342 ms, longest 369 |

The same in all three runs that count. In the other tries Edge's window stayed under other windows, so the fields were not in sight and
the tries prove nothing; the command says so (`FAIL seen`). Before every picture searched anew, the long page took 118 ms.

A browser builds its list of what is on the page only when first asked, and on a very long page every search is slow. The picture waits
300 ms at most, as planned. When the search is not done by then:

- For the first picture nothing is known yet, and the fields are visible.
- Later, the places from when the key went down are painted. That is right only if nothing was scrolled since. The test page does not scroll, so
  its 11 clean pictures do not show this. **A field that is scrolled on such a page while the key is held can still be visible.**

Waiting longer would close both gaps and slow down answers about such pages. **To decide.**

## The microphone

- Windows needs about 200 ms to open this microphone, in every mode tried. Turning on an open one takes 7 ms.
- `Prepare` holds a stream that is never started. It lets go 1 s after the last call, does not ask a hanging driver twice, and does nothing for
  Bluetooth or an unknown connection. `StartAsync` waits for it, 1 s at most.
- After `Prepare` alone, Windows calls our sound session inactive; during a real recording, active. Windows' record for its
  privacy page did not change after `Prepare`, but not after real recordings either, so it proves nothing here.
- `StopAsync` waits until the sound up to the key's release has arrived: 6 to 9 ms. What was recorded is as long as it took, within 15 ms.
- Windows' own "follow the default device" was tried and dropped for the microphone: once it failed with 0x80040154, once it took 1.1 s to stop.

## Speech

- Whisper now reads only English and Hindi. A question of the owner that the small model had taken for Urdu comes out in Hindi. Only such a
  sentence is read twice (951 instead of about 400 ms with the small model). Asking about the two languages first would have cost 180 ms every time.
- Without a graphics card the large model took 19.7 s, as slow as before.
- Opening the loudspeaker takes 310 ms, which would be a gap before every sentence. `Speaker` keeps it ready for 20 s after the last one: 149 ms remain. The
  first sentence after a pause can begin about a second late.
- Windows cuts off the last 30 ms of a sound, so 60 ms of silence follow each sentence.
- **No Hindi voice is installed**, so no Hindi was spoken. `CanSpeak` says so, and the caption is shown.

## For the main session: how to make the parts

```csharp
new TalkKey()                                   // set Shortcut, WatchEscape, Paused
new Microphone()
new SpeechModelHost(findFile, settings, time)   // SpeechModelHost.FileName(model) names the file; IsMissing
new Speaker()
new WindowTracker()
new ElementFinder(windows)                      // the tracker
new ScreenReader(drawings, m => new GraphicsCaptureFrameSource(m), windows, time)
new CredentialStore()
StartWithWindows.Set(on)                        // only when the student asked
```

- `drawings` returns null while nothing is drawn. Otherwise every picture of a still screen pays about 90 ms for certainty.
- **Our own windows must leave themselves out of pictures**, as all of them now do (`OutOfPictures`, part B of 1e). For the settings window this is a must: the search skips our own windows, so a box
  with an API key in it would be in the picture unless it has the keyboard.
- `WindowTracker.Ours()` takes 0.09 ms (median; 95% within 0.4 ms) with 10 other windows open. `Changed` stays silent for our windows. Windows that are
  left out of pictures no longer count (part B of 1e), and all of Sarv's are.
- `IFrameSource.Recycle` is for the page follower only. `ScreenCapture` and `ScreenReader` never call it.
- Raise nothing slow from `ITalkKey` events or `IWindowTracker.Changed`: the next event waits.

## Not tested

- Real keys, a real voice through `Microphone`, and anything by ear.
- Bluetooth headsets, USB microphones, and unplugging one during a sentence: with stand-ins only.
- Ctrl+Alt+Del, the lock screen and windows with more rights: with stand-ins only. Windows can also remove a keyboard hook without a word when a PC
  is badly overloaded; Sarv would not notice.
- More than one monitor, other scaling than 125%, Windows 10, sleep and wake: positions with stand-ins only.
- Password fields in windows with more rights than Sarv (administrator): UI Automation may not see them.
- Browsers other than Edge. Element search in real programs: only our own test window.
- The taskbar's microphone sign.
- Someone who switches Sarv off in Task Manager's start-up list: `StartWithWindows.IsOn` still says yes.

## For the owner

1. **Keys** (`Sarv.Proof keys`): hold Ctrl+Alt; tap it; Ctrl+Alt with another key; AltGr; Esc. Each should show what it says, and nothing may be swallowed.
2. **Microphone:** press Ctrl+Alt briefly a few times. No microphone sign may appear in the taskbar. Then ask a question: is the first word there?
3. **Voices** (`Sarv.Proof speak`): is Heera pleasant enough, are the pauses between sentences right?
4. **A Hindi voice:** Settings > Time & language > Speech > Manage voices > Add voices > Hindi. Then ask in Hindi.
5. **To decide:** when a program has not said within 300 ms where its password fields are, the picture is sent all the same. Should Sarv wait longer (about a second, on
   very long pages only), or not send the picture and say why?

## Known and left as they are

Small faults that the review found, not fixed:

- Just after "clear", a picture taken at that moment can still show the old drawing, because nothing is hidden then.
- If Windows refuses to hide the drawings, or a PNG cannot be made, `TakeAsync` throws that error and not `ScreenUnavailableException`. The teacher catches it all the same.
- When the release of Esc gets lost, the next Esc does nothing.
- An error in a handler of a `TalkKey` or `WindowTracker` event ends the app. Handlers must not throw.
- When the loudspeaker fails to open several times during a sentence, up to 0.4 s is repeated.
- Each `Prepare` of the microphone leaves a small Windows object to the garbage collector.
- `WhisperRecognizer` stops reading early when it hears another language and asks the same model again. Whether the library allows that could not be looked up; it worked in every run.

## Decisions the plan did not settle

- Pre-flight: order 1,2,3,4,7,6,5,8 — task 5's proof needs the real tracker, both share UI Automation code — cost if wrong: none.
- Pre-flight: internal constructor says which process to ignore — cost if wrong: none.
- Task 1: either key really up (not only both) for two checks ends the talking; both for a spoilt press — one swallowed key-up is as bad as two — cost if wrong: one condition.
- Task 1: pausing while the key is held cancels first, then gives no events — else the app stays "listening" — cost if wrong: one line.
- Task 1: hook time measured with fed-in keys in a test (no key may be pressed by code); `keys` shows it for real keys when the owner tries — cost if wrong: none.
- Task 2: Windows does the conversion to 16 kHz mono (as in stage 0); no converter of our own — it is asked for in the format, so a second one would never run — cost if wrong: one class.
- Task 2: goal of 150 ms missed when opened cold (265 ms, all of it inside Windows, all modes tried); added Microphone.Prepare(id), which holds a stream that never listens, for 1 s after the last call: 61 ms. Contract change made on main (IMicrophone.Prepare + Teacher at Pressed) — cost if wrong: one method.
- Task 2: default device opened directly, not with Windows' stream routing — routing failed once with 0x80040154 and once took 1.1 s to stop — cost if wrong: unplugging a headset mid-sentence ends that sentence instead of going on with the next microphone.
- Task 2: a chosen microphone that is gone gives way to the default — cost if wrong: one catch.
- Task 2: unplugged before any sound -> StopAsync throws MicrophoneUnavailableException — better than "I didn't catch that" — cost if wrong: one line.
- Task 3: the choice between English and Hindi sits in WhisperRecognizer (plan: SpeechModelHostTests) and is tested with the real small model on the owner's Hindi question that came out in Urdu — the host does not see languages — cost if wrong: none.
- Task 3: a model that failed is dropped and loaded anew at the next question — cost if wrong: none.
- Task 4: Speaker holds the loudspeaker ready (a stream never started) for 20 s after the latest sentence — opening takes 310 ms, heard as a gap before every sentence; now 149 ms — cost if wrong: one class (KeptReady, also used by Microphone.Prepare).
- Task 4: SpokenText also says powers, ion signs and CO₂ as "C O 2" — the plan names four signs, but x³ or 10⁻³ would be read wrongly by the same rule — cost if wrong: one regex.
- Task 4: PlayAsync fails after 4 tries (about 1 s) without a loudspeaker; the Teacher then shows the caption — a wait needs a limit — cost if wrong: none.
- Task 7: IsOn is true only when the entry starts this very program — after Sarv was moved Windows would start nothing — cost if wrong: one comparison. Not covered: a student who switched it off in Task Manager (Windows keeps that elsewhere) still sees "on".
- Task 6: a fully transparent window counts as click-through, and the desktop (Progman, WorkerW) as no window — WindowAt has to be null there — cost if wrong: one condition.
- Task 6: ElementFinder takes the IWindowTracker in its constructor — it needs the window under the shape — cost if wrong: none; 1e has to pass it.
- Task 6: the word "&" and "Save & close": Windows is asked for the longest word only, NameMatch then decides — cost if wrong: none.
- Task 5: CaptureWithout itself reopens and throws (no second method); the old signature stays — stage 0 proofs get the safe behaviour as well — cost if wrong: `capture` could now fail loudly instead of returning an old picture.
- Task 5: also the first picture after reopening must be dated after the hiding — it always was (80 of 80), so the check is free — cost if wrong: none.
- Task 5: Grey is not blacked out — it is compared with later raw pictures, and never leaves the memory — cost if wrong: one line.
- Task 5: log = System.Diagnostics.Trace, as the Teacher does.
- Task 5: a field is painted also when its program says it is out of sight; clipped to its window; fields of fully covered windows are not — too much black beats a password — cost if wrong: a black box on a toolbar.
- Task 5: test page answers must come from a normal message loop; the first two pages napped 15 ms per answer, so the search ran into its limit (leaks 4-16 of 20). That is what a hung program looks like: noted in results.
- Task 5: a window counts as hiding a password field only if it is not left out of pictures and not layered with transparency; WinUI windows with a see-through background are not recognised — the others Windows tells about — cost if wrong: a field under such a window stays visible.
- Task 5: every picture searches anew instead of reusing the search from key-down — a scrolled field must be painted where it is now — cost if wrong: very long web pages take about 340 ms instead of 118. It holds only for windows that answer within 300 ms; else the places from key-down are used.
- Final review: a "show password" button turns the field into plain text, and Windows no longer calls it a password, so it is not painted — nothing tells it apart from other text — cost if wrong: such a password is sent; the first-start text should say so.
- Final review: Ctrl+Alt+Del after 200 ms counts as letting go, so what was said until then is sent as a question — the plan says so — cost if wrong: one half question.
- Final review: a microphone that is unplugged during a sentence ends it, and what was heard is answered without a word about it — as planned — cost if wrong: one message.
- Final review: `SpeechModelHost.DisposeAsync` does not wait for a sentence still being read — only at the app's end — cost if wrong: a crash message while closing.
- Final review: fields of windows with more rights, and our own windows: listed above as untested, and as a must for 1e.
- Final review: the fault "the microphone could stay on" was graded higher than the reviewer did, and fixed — a microphone left on is a privacy fault — cost if wrong: none.
