# Sarv सर्व

A teaching app for Windows. The student holds a key and asks aloud; the app looks at the screen and answers by speaking
and by drawing live on it.

For longer explanations there is a blackboard over the whole screen. Sarv writes there while it speaks: notes, formulas, tables, sketches
and pictures, in English and Hindi. The student can move and change everything, draw on it, ask for changes ("make the notes shorter"), and
export it as pictures or as a PDF. Boards save themselves in `Documents\Sarv\Boards`.

The app works and is being tried out. It is not ready for students yet: see [docs/before-shipping.md](docs/before-shipping.md).
Results with numbers: [stage 0](docs/superpowers/results/stage-0.md), [stage 1](docs/superpowers/results/stage-1.md),
[stage 2, the blackboard](docs/superpowers/results/stage-2.md).

## Set up

Needs Windows 11, git and an internet connection. Everything is installed into `.tools` in this folder, which git
ignores, so nothing is added to the system.

```powershell
powershell -ExecutionPolicy Bypass -File .\tools\setup.ps1    # the .NET 10 SDK
. .\tools\dev.ps1                                            # in every new PowerShell window
powershell -ExecutionPolicy Bypass -File .\tools\models.ps1   # two speech models, 764 MB
```

If PowerShell refuses to run `dev.ps1`, run `Set-ExecutionPolicy -Scope Process Bypass` in that window first.

To ask questions you also need [Claude Code](https://claude.com/claude-code), installed and signed in. Sarv starts it
unmodified and never reads its sign-in.

## Build, test, start

```powershell
dotnet build Sarv.slnx -c Release
dotnet test Sarv.slnx -c Release
.\artifacts\bin\Sarv.Shell\release_win-x64\Sarv.exe
```

Use Release for the tests: the page-following tests are slow in Debug. The speech test is skipped without the models.

## Proofs

`Sarv.Proof` measures the parts on the real screen. Run timings with nothing else busy on the PC.

```powershell
$proof = ".\artifacts\bin\Sarv.Proof\release\Sarv.Proof.exe"
& $proof                            # lists every command
& $proof overlay                    # the see-through window
& $proof capture                    # the screen without the drawings
& $proof scroll --self-test         # following a page
& $proof draw                       # one of each drawing, until you click Clear
& $proof speech                     # both speech models, needs recordings
& $proof ask claude-sonnet-5-6      # a whole question, needs recordings; add --typed to do without
& $proof circles claude-sonnet-5-6  # how exactly the AI circles things
& $proof board --pictures           # the blackboard, beside the screen: nothing can be seen
& $proof whole --board --apart      # a question to the blackboard and back, beside the screen, speaks aloud
```

`ask` and `circles` use your Claude Code account. They only ever send the project's own plant cell picture: `ask` stops
if anything else is on the screen.

`.\tools\owner-check-stage-2.ps1` leads a person through the blackboard, and `owner-check-stage-1.ps1` through the rest: what needs eyes, hands
and a voice.

## Folders

| Folder | What it holds |
|---|---|
| `src/Sarv.Core` | Shared types: positions, the drawing script, scenes, page following, the AI interface. Depends on nothing |
| `src/Sarv.AI` | The connection to Claude Code |
| `src/Sarv.Board` | The blackboard: its window, and how it is drawn |
| `src/Sarv.Ink` | Hand-drawn lines and writing |
| `src/Sarv.Windows` | Monitors, screen capture, speech to text |
| `src/Sarv.Overlay` | The see-through drawing window, and the Clear button |
| `src/Sarv.Shell` | The app |
| `proof/Sarv.Proof` | The measurements |

The drawing commands the AI may use are described in [docs/script-format.md](docs/script-format.md).
