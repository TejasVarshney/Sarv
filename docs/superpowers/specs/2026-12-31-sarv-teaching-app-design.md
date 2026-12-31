# Sarv: a teacher that draws on your screen

Date: 2026-12-31. Status: awaiting approval.
"Sarv" is a working name taken from the project folder.

Items marked **(call)** were decided by the designer, not by the owner. They can be changed.

## 1. Intent

A Windows app that always runs in the background. The student holds a key, asks a question out loud and
lets go. The app looks at the screen, then answers by speaking and by drawing, labelling and highlighting
on the screen, live, like a teacher standing beside them.

When the student wants depth, the screen softly gives way to a full-screen blackboard with a faint dot
grid. There the teacher writes quick notes and facts, places pictures, and builds 3D models, 2D models and
simulations. Quizzes happen only when the student wants them.

It is for students from grade 1 to PhD.

**Why it matters:** students learn better when an explanation happens on the thing they are looking at, at
their level, in front of their eyes. Real-time drawing and writing is the heart of the product, not
decoration.

### Reference: HeyClicky

HeyClicky (heyclicky.com) is the closest product and the owner's stated reference.

| Take from it | Do differently |
|---|---|
| Hold a key, talk, let go | Works with the student's own AI (agent, API key or local model) |
| A small island at the top as the only permanent UI | Drawings stay until the student clears them |
| Hand-drawn look for screen drawings | A full-screen blackboard whose product is notes |
| The AI sees the screen only when the student asks something | Level-aware from grade 1 to PhD |
| Teaching skills that steer the AI | Quizzes and exam preparation |
| Drawings follow the page when it scrolls | No task-running agents, app integrations or computer control |

No blackboard, notes board, quizzes or choice of AI were found on HeyClicky's site or changelog. Its April
2026 source is MIT licensed but is macOS Swift; use it for ideas (the pointing prompt, the state machine),
not as a base.

## 2. Goals, non-goals, anti-goals

**Goals**

1. Hold Ctrl+Alt or the Copilot key, speak, release: the answer starts being drawn quickly.
2. Draw circles, highlights, arrows, labels and handwriting accurately on what is on screen.
3. Drawings stay until cleared by the student, and can be saved.
4. A blackboard focused on notes, with pictures, models and simulations.
5. In-app skills that tell the AI the purpose of each generation and what it must include.
6. Quizzes on request, and exam preparation once the student says they have an exam.
7. A simple interface: island, blackboard, settings. Nothing else.
8. Choice of AI: Claude Code, Codex, or APIs.

**Non-goals**

- Textbook import (removed by the owner).
- Controlling the computer, running errands, email or calendar integrations.
- Accounts, a server, payments, or paying for students' AI use.
- macOS, Linux or mobile.
- Letting the student draw on the live screen to point at things (possible later).
- Several students sharing a board.

**Anti-goals: it has failed if**

- the drawing appears all at once instead of being drawn;
- a drawing points at the wrong thing and stays that way;
- it blocks clicks, steals focus or slows down the app the student is using;
- it offers quizzes nobody asked for;
- it sends or saves the screen when the student did not ask.

## 3. Approaches considered

| | A. Web-based desktop app (Electron) | B. Native Windows app (C#) |
|---|---|---|
| For | One drawing engine; fastest to build | Lighter in the background; closest fit to Windows |
| Against | More memory; Windows add-on for the Copilot key | Risk of building the drawing engine twice; slower to build |

Starting from HeyClicky's source was ruled out: it is macOS only. The designer recommended A.
**The owner picked B.**

To remove B's main weakness, one native drawing engine serves both the screen and the blackboard. Web views
are used only inside the blackboard, for model and simulation cards. **(call)**

## 4. How it behaves

### 4.1 Talking to it

| Action | Result |
|---|---|
| Hold Ctrl+Alt for 200 ms | Island shows "Listening" with a live waveform |
| Release | The screen under the pointer is captured, the question is sent, island shows "Thinking" |
| Press another key while holding | Listening is cancelled silently; the key combination works as normal |
| Esc while listening, thinking or answering | Stops. Whatever is drawn stays |
| Hold again during an answer | The current answer stops and the new question starts |
| Click the island | A text box opens, for typing instead of talking |

- Right Alt (AltGr) never triggers it, because many keyboards use it to type characters.
- The Copilot key behaves the same. Windows only reports a hold after about 300 ms. A single tap opens the
  island's text box. **(call)**
- Only the monitor under the pointer is captured, at the moment of release. Password fields that Windows
  reports as such are blacked out before the picture leaves the PC. **(call)**
- With no question heard, the island says "I didn't catch that" and nothing is sent.

### 4.2 Drawing on the screen

- Strokes are animated as if by hand, with slightly rough lines. Text is written letter by letter.
- Speech and drawing are synchronised: a sentence starts, and the drawing that belongs to it is drawn while
  it is spoken. Speech can be muted; drawing then runs on its own timing with captions in the island.
- The student can keep clicking and typing through the drawings.
- Drawings from one answer form a group.

**Clearing.** Only the student clears. The AI has no clear command. While anything is drawn, the island
shows Clear, Undo last, Hide/Show and Save. "Clear that" by voice does the same as Clear. A new question
adds to what is there.

**Keeping drawings honest.** Each drawing remembers the window and the spot it belongs to.

| What happens | Drawing does |
|---|---|
| Window moves | Moves with it |
| Window is minimised, closed or covered | Hides; returns if the window does. A closed window's drawings can still be saved until cleared |
| Page scrolls | Follows the content; hides when it leaves the visible area and returns with it |
| Content under it changes and the spot cannot be found | Fades to a faint outline. Never deleted automatically |

**What the app may look at.** The owner decided: while drawings are visible, the app may keep comparing the
screen on the PC so they stay in place. Those images are never saved or sent, and comparing stops when the
drawings are cleared or hidden. The AI receives a screenshot only when the student uses the key or sends a
typed question.

**Saving.** Save stores the captured picture with its drawings, both as a PNG and as a reopenable file. It
opens again on the blackboard. A screenshot reaches the disk only when the student presses Save, or chooses
"Keep screenshot" on a board.

**Screen sharing.** Drawings are visible in the student's own screenshots, recordings and video calls. **(call)**

### 4.3 The blackboard

**Opens when**

1. the student asks for depth ("explain in depth", "go deeper", "teach me this properly");
2. the student asks for something that needs it (notes, a 3D model, a simulation, a quiz); or
3. the student clicks Board on the island.

If the AI believes the board would help but was not asked, the island shows a small "Open on the board?"
pill. It never switches by itself. **(call)**

**Look.** Full screen on the monitor in use, fading and settling in over about 400 ms. Deep slate board,
soft dots only (no lines), chalk-like colours. A light board is available in settings. Reduced-motion
settings in Windows are respected.

**Writing.** The AI sends content, not positions; the app lays it out in columns that flow downwards, so
notes never overlap. Blocks: heading, note, key fact, definition, formula, table, steps, sketch, picture,
model, simulation, quiz. Notes are quick notes: short lines, one idea each, not paragraphs.

**Flow and free placement.** New blocks flow into columns. A block the student moves is pinned: it stays
exactly where it was put, and new content flows around it. Pen strokes belong to the block beneath them and
move with it; strokes on empty board stay put. If a block grows, unpinned blocks below it shift down. **(call)**

**The student can** type their own notes anywhere, draw with a pen, move, edit or delete any block, pan and
zoom, and talk to the board exactly as they talk to the screen. "Note this down", "make it shorter" and "use
simpler words" edit the notes. Style preferences expressed this way are remembered and shown in settings,
where they can be removed.

**Leaving.** Esc or the close button fades back to the desktop, with screen drawings as they were. Boards
save themselves. The island's Boards list reopens them. Export is PNG or PDF.

**Pictures** come from Wikimedia Commons, with credit shown on the card. No AI image generation in this
version. Commons is not filtered for children, so under 18 the AI checks each picture for relevance and
suitability before it is shown, and a failed or uncertain check means a sketch instead. The adult can switch
pictures off. **(call)**

### 4.4 Models and simulations

- Models are detailed and built from many shaped parts, with correct structure and relationships. They are
  teaching models, not photorealistic or medical-grade. Typical build time is under 2 minutes. **(call)**
- 3D models can be turned, zoomed, taken apart where that helps, and have labelled parts. Clicking a part
  asks about it.
- 2D models are animated or interactive diagrams.
- Simulations have controls (sliders, play, reset), visible values and units, and state their assumptions.
- The teacher keeps talking and writing while a model is being built. The card shows what is being made.
- A model card can be enlarged to fill the board, and is saved with the board.

### 4.5 Quizzes and exams

- Never offered by default. It starts when the student asks ("quiz me", "test me", "mental test").
- If the student says they are studying for an exam, the app asks for the exam and date once, saves it, and
  from then on may show a "Quick test?" pill after an explanation on that subject, until the exam date
  passes or the student turns it off. **(call: reading of "if he is studying for exam then show him")**
- Types: multiple choice, short answer, label the diagram, and quick mental recall answered by voice.
- One question at a time on the board. A wrong answer gets a hint first, then a short explanation. The end
  shows the score, weak topics, and offers notes on them.

### 4.6 Level

Chosen once at setup: grades 1 to 12, college, PhD. It can be changed per question by asking.

| Level | Style |
|---|---|
| Grades 1-3 | A few short words, big drawings, mostly voice, everyday examples |
| Grades 4-8 | Short sentences, labelled drawings, simple formulas |
| Grades 9-12 | Proper terms, formulas, worked steps, common exam mistakes |
| College | Derivations, assumptions, precise notation |
| PhD | Dense and technical, limits of validity, open questions; says when it is unsure |

### 4.7 Languages

The owner chose English and Hindi for the first version: understanding, speaking and writing, including
switching between them within a sentence. The app answers in the language or mix the student used.

- Handwriting works in Latin and Devanagari. Devanagari is written by whole syllable, not by single code
  point, so joined letters are never shown broken.
- The app's own buttons and settings start in English, with all text kept translatable. **(call)**
- Every skill is tested in both languages.

### 4.8 The island

A small rounded pill, centred at the top, floating just below the edge. It is the only thing always
visible.

```
idle                     ( o )
listening           (  |||||||  Listening  )
answering       (  "The nucleus holds..."   [stop] )
drawings exist  (  Clear   Undo   Hide   Save  )
hover / click   ( [ Ask anything...            ] )
                (  Board    Boards    Settings   )
```

- It changes size smoothly with its content, wraps on small screens, scales with Windows display scaling
  and moves to the monitor with the pointer.
- In full-screen apps it shrinks to a thin line until the key is held.
- Keyboard and screen-reader usable once opened. It never takes focus by itself.
- The notification-area icon offers Open, Pause and Quit. Starting with Windows is on, with a switch.

### 4.9 Settings

| Section | Contents |
|---|---|
| AI | Choose and connect an AI for **Quick** answers (screen) and **Deep** work (board, models); test button |
| Learning | Level, language, exam, remembered preferences |
| Voice | Microphone, voice, speed, mute, captions |
| Shortcut | Ctrl+Alt or another combination; Copilot key status and how to assign it |
| Look | Dark or light board, pen colour, reduced motion |
| Privacy | What is sent and where, saved files location, delete everything |

## 5. How it is built

C# on .NET 10, WinUI 3 (Windows App SDK) for the island, blackboard and settings. Windows 11, plus Windows 10
where the libraries allow. Packaged as MSIX, which the Copilot key requires. Library versions are the
builder's choice at the time of building.

| Part | Job | Depends on |
|---|---|---|
| Sarv.Core | Drawing-script format, scene model, AI interface, teaching flow, levels, age rules, storage. No UI | nothing |
| Sarv.AI | The AI connections and skill selection | Core |
| Sarv.Ink | Turns scenes into animated hand-drawn strokes with Direct2D/Win2D. Used by screen and board | Core |
| Sarv.Windows | Key hook, Copilot key, screen capture, element lookup, window and scroll tracking, microphone, speech | Core |
| Sarv.Overlay | The see-through drawing window | Core, Ink, Windows |
| Sarv.Board | Blackboard, blocks, web-view cards, quizzes | Core, Ink |
| Sarv.Shell | The app itself: island, settings, start-up, joining all parts together | all |

### 5.1 The overlay: the biggest technical risk

WinUI's own windows do not combine cleanly with see-through click-through windows. The overlay is therefore
a separate plain Win32 window per monitor, drawn with Direct2D through DirectComposition, always on top,
never focused and always click-through.

**This is proven first**, before anything else is built: a stroke animating at 60 fps over a video, with
clicks passing through, on the owner's laptop at 1920x1200 and at more than one display scale. If it fails,
fall back to a layered window that redraws only changed areas.

The overlay is left out of the app's own captures only for the instant of capture, since Windows' exclusion
flag hides a window from everyone's captures. The proof checks this causes no visible flicker. Existing
drawings are described to the AI as text, so it is not confused by them.

**Following a scrolling page is also unproven** and is part of the same proof, tested in a browser, a PDF
viewer and an editor. Where the spot cannot be tracked reliably, the drawing fades as section 4.2 describes;
it never guesses.

### 5.2 The drawing script

Every AI answers in the same format: one JSON object per line, acted on as each line arrives. That is what
makes real-time drawing work with any AI.

```
{"say":"This is the nucleus."}
{"circle":[510,350,90,90],"label":"Nucleus"}
{"arrow":[[700,200],[600,300]]}
```

| Group | Commands |
|---|---|
| Speech | say |
| Screen | circle, box, highlight, underline, arrow, line, path, text, label |
| Board | board (open), heading, note, fact, definition, formula, table, steps, sketch, picture |
| Generated | model3d, model2d, simulation: each carries a brief (see 5.4) |
| Quiz | question, feedback, result |

- Coordinates are pixels of the picture that was sent; the app converts them to the real screen.
- A shape may name its `target` ("Save button"). If Windows reports an element there with that name, the
  shape snaps to its exact edges.
- A line that cannot be read is skipped and logged. One bad line never stops an answer.
- The full schema, with version number, lives in Core and is agreed before parallel work starts.

### 5.3 AI connections

One interface: start a conversation, send text and a picture with instructions, stream lines back, cancel.

| Connection | How | First line of the answer (speech), simple 1280x800 test picture |
|---|---|---|
| Claude Code | The student's own installed, unmodified copy, kept running | 0.8-1.6 s; positions accurate |
| Codex | `codex app-server`, kept running | About 4.6 s, then 2.5 s; positions accurate |
| Anthropic API | Key | Not measured |
| OpenAI API | Key | Not measured |
| Local model | Ollama on the same PC | Not measured |
| Custom address | OpenAI-compatible services such as OpenRouter, with a key | Not measured |

- Agents run with their tools switched off, in an empty folder. They answer; they do not act.
- Keys are kept in Windows Credential Manager, never in files or logs.
- Local models vary widely in drawing accuracy. The test button checks this with a built-in picture and says
  plainly whether the model is good enough for screen drawing.
- **Gemini's API is not offered.** Its terms (effective March 23, 2026) forbid use in apps directed at or
  likely to be used by under-18s.

**Quick and Deep.** Every question on the screen goes to Quick. If it asks for depth or needs the board,
Quick's first line says so (`{"board":"open"}`) and the app hands over to Deep, passing the question, the
screenshot (in memory only) and a short text summary of the conversation. Everything asked on the board goes
to Deep. Clear phrases such as "explain in depth" skip Quick. Both may be the same AI. **(call)**

### 5.4 In-app skills

Skills are instruction files shipped with the app in `skills/<name>/SKILL.md`. Each states: purpose, when it
is used, what the result **must include**, what it must avoid, the output format, a final checklist and one
good example.

| Skill | Steers |
|---|---|
| screen-annotate | What to mark, how much, placing labels without covering content |
| board-notes | Quick notes, key facts, structure |
| model-3d | Correct parts and proportions, labels, controls |
| model-2d | Diagrams and animated explanations |
| simulation | Real equations, units, assumptions, controls |
| quiz | Question quality, hints, marking |
| exam-prep | Weak topics, revision order |
| level | Language and depth for each level |
| subject packs | Maths, physics, chemistry, biology, computing, history and geography, languages |

The tutor always has the drawing-script rules plus the level skill and the skill for the current mode. When
it wants a model it sends a brief, and a second request to the Deep AI builds it using the matching skill:

```
{"model3d":{"title":"Human heart","purpose":"show how blood moves through four chambers",
 "level":"grade 9","must_include":["four chambers","valves","blood direction"],"interactions":["turn","open"]}}
```

### 5.5 Generated models run safely

- Each is one HTML document shown in an isolated web view: no internet, no access to files or to the app,
  apart from a small message channel (ready, part clicked, error, picture of itself).
- three.js and a small Sarv helper library (labels, sliders, colours, camera) ship with the app.
- Before being shown, a model must load without errors, report ready within 10 seconds, and answer for every
  `must_include` item, each being a named part, an animation or a control. The Deep AI then looks at pictures
  of it from three angles and checks that it looks right. If either check fails, the AI gets one attempt to
  repair it. If that fails, the teacher
  draws a sketch instead and says so.

### 5.6 Speech

Coding agents have no voice, so speech is separate from the AI choice.

- **Listening:** Whisper running on the PC, using a multilingual model that handles English and Hindi. Audio never leaves it. The speech model is downloaded at first
  setup after asking, with its size shown. **(call)**
- **Speaking:** the English and Hindi voices built into Windows by default, with help installing the Hindi one
  if it is missing; OpenAI voices as an option with a key. **(call)**

### 5.7 Storage

Everything stays on the PC. Boards and saved drawings go to `Documents\Sarv`, as files that hold the scene,
pictures and models together. Settings and preferences go to the app's private folder. Conversation text is
kept with its board; screen-only conversations are kept in memory until the app closes. No analytics.

## 6. Children, privacy and provider rules

The setup asks for an age band and who is setting it up. Under 18, an adult does the setup and sets a PIN
that protects the AI and Privacy settings.

| Age | Connections offered |
|---|---|
| Under 13 | Anthropic API with the adult's key, or a local model on this PC. OpenAI API only if the adult confirms zero data retention is on |
| 13-17 | The above, plus OpenAI API, and Codex with the student's own ChatGPT account, both with a parent's permission |
| 18 and over | All, including Claude Code (Claude plans are for adults) and custom addresses |

- The app always says it is an AI, and includes age-appropriate content instructions under 18.
- Names, email addresses and ages are never sent to an AI. The level is.

**Before anyone but the owner uses it,** these must be done. They do not block building:

1. Accept Anthropic's Commercial Terms, required for running Claude Code inside a product.
2. Re-read each provider's rules on minors, and take advice on children's privacy law (COPPA and local
   equivalents). This document is not legal advice.
3. Obtain a code-signing certificate, needed for the Copilot key and to avoid Windows warnings.

## 7. When things go wrong

| Problem | What the student sees |
|---|---|
| AI not connected or signed out | "Your AI isn't connected" with a button to the right setting |
| No internet | Says so. A local model keeps working |
| No answer after 5 s | Island shows "Still thinking"; after 45 s offers Retry |
| Answer stops halfway | What is drawn stays; "Continue?" appears |
| Usage limit reached | The provider's message in plain words, and the option to switch AI |
| Microphone missing or blocked | Opens the text box and explains how to allow the microphone |
| AI refuses | Says so plainly |

## 8. Targets

- Goal: the answer starts within 2.5 s of releasing the key with Claude Code on a good connection, including
  speech recognition. Speech recognition is not yet timed; stage 0 measures the whole path at 1920x1200.
- 60 fps drawing. No noticeable processor use when idle.
- Under 250 MB for the app itself with the board closed, not counting the speech model or the AI agent. The
  speech model starts loading when the key goes down and is released after 10 idle minutes. Where speed and
  memory conflict, speed wins. **(call)**
- On a built-in set of 20 screen pictures with known targets, at least 90% of circles overlap the right
  thing, using the recommended Quick model.

## 9. Testing

- **Core:** written test-first: script parsing with broken and split lines, coordinate conversion, layout,
  level and skill selection, age rules.
- **AI connections:** recorded conversations replayed without using any AI, plus a small live check run by
  hand.
- **Drawing:** scenes rendered and compared with approved pictures.
- **Windows behaviour:** a checklist on a real PC: click-through, focus, several monitors and scales, video
  underneath, scrolling, sleep and wake.
- **Skills:** a fixed set of requests per skill, checked against its must-include list.

## 10. Order of work

This is several projects. Each stage gets its own plan and ends in something usable.

| Stage | Result |
|---|---|
| 0. Foundation | Overlay, scroll-following and speed proven; project set up; drawing script, scene model and AI interface agreed and committed |
| 1. Talk and draw | Island, hold to talk, Claude Code, Codex and Anthropic API, screen drawing, clear, undo, save, basic settings |
| 2. Blackboard | Board, notes, pictures, saving, export, remaining AI connections |
| 3. Models | 3D, 2D and simulations, with their skills |
| 4. Quizzes | Quizzes, exam preparation |
| 5. Release | Installer, Copilot key, adult setup, section 6 checks |

### Separate sessions

The owner asked for separate sessions, each with suitable skills, on Opus 5.6 at high effort. Stage 0 runs
alone, because every other session builds on it. After that, sessions own separate folders so they never
edit the same files.

| Session | Stage | Owns | Skills to use |
|---|---|---|---|
| Foundation | 0 | everything | test-driven-development, systematic-debugging |
| Drawing and overlay | 1 | Ink, Overlay | test-driven-development, ui-animation |
| Keys, capture and speech | 1 | Windows | test-driven-development, systematic-debugging |
| AI connections | 1 | AI | claude-api, test-driven-development |
| Island, settings and joining up | 1 | Shell | microinteractions, ui-animation, frontend-design |
| Blackboard and notes | 2 | Board | frontend-design, ui-animation |
| Models, simulations and skills | 3 | Board/Models, skills | threejs-fundamentals, threejs-geometry, threejs-materials, threejs-animation, writing-skills |
| Quizzes | 4 | Board/Quiz | test-driven-development, writing-skills |
| Release | 5 | installer | systematic-debugging, security-review |

Changes to Core after stage 0 are made by the main session only. The joining-up session finishes each stage
last, once the others are merged.

Every session also uses verification-before-completion, and each works on its own git branch.

**Needed before stage 0:** the .NET 10 SDK and Microsoft's Windows App command-line tool, plus Windows Developer
Mode. None of these is set up by this document; each needs the owner's yes. The C: drive has about 5.5 GB free,
so package caches and build output go on E:.

## 11. Left to the builder

Library versions; how strokes are roughened and timed; the handwriting fonts for both scripts (must be free to redistribute);
how formulas are rendered; how scrolling is detected; file format details; the size of the speech model;
exact colours and motion curves within section 4.
