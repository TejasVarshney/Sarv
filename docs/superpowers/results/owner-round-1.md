# The owner's first round with the app, 2027-01-01

Nine steps of `tools/owner-check-stage-1.ps1`, with Claude Code and Opus 5.6 at level PhD.

| What the owner said | What it was | What was done |
|---|---|---|
| "There was no voice"; later "I can't hear Hindi voice" | Windows has no Hindi voice, so Hindi answers were only shown. English sound does come out of the headset: its own microphone hears it | Kokoro speaks both languages, on this PC. Windows' voices only step in when it is missing or fails |
| Seven questions were lost at the first try ("nothing heard") and worked at the second | Not found. The owner's voice is loud enough (0.6 to 1.0), and the headset's microphone was awake after 40 s of quiet, three times out of three | Speech may be three times quieter now, and the log says how long and loud each recording was, so the next time tells |
| "Make it generic so any API can be connected" | | Anthropic's own connection is gone. Any address in OpenAI's chat format works, with seven providers and Ollama to choose from |
| "Stop the scrolling effect for now. Just draw and don't change the place" | | `DrawingsFollow` is off: a drawing stays on its spot until it is cleared |
| "Drawings are not detailed", "teaching more resourceful" | The AI was told to use 10 lines at most | It teaches in small lessons: 16 to 23 drawings instead of 3 to 5, with sketches, steps and worked numbers. Quick questions stay short |
| Saved picture "could be better", the pill needs "fine detailing" | Not said what | Still open |

Kokoro on this PC (i7-14650HX): a sentence takes 0.3 to 0.8 s to make, about 5 to 7 times faster than it is spoken; 800 MB of memory while loaded, let go of
after 10 minutes. The first sound comes 0.4 s after the first line (0.07 with the old voice, goal 0.3). The graphics card was tried through DirectML: it needs 10 to 20 s for each new length of sentence, so it is not used.
