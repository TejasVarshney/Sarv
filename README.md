# Sarv सर्व

A teaching app for Windows. The student holds a key and asks aloud; the app looks at the screen and answers by speaking
and by drawing live on it.

This is stage 0: the risky parts, proved and measured. The results are in
[docs/superpowers/results/stage-0.md](docs/superpowers/results/stage-0.md). The app itself is still an empty window.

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
.\artifacts\bin\Sarv.Shell\release_win-x64\Sarv.Shell.exe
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
```

`ask` and `circles` use your Claude Code account. They only ever send the project's own plant cell picture: `ask` stops
if anything else is on the screen.

`.\tools\owner-check.ps1` leads a person through the checks that need eyes, hands and a voice.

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
