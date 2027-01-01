# Drawing script, version 2

Every AI answers in this format. It is one JSON object per line, and each line is acted on as soon as it is
complete, which is what makes the drawing appear live. The version number is `ScriptFormat.Version` in
`Sarv.Core`; saved scenes use the same commands.

## Rules

- One command per line, with a line end after each. No line may be split, and nothing may be written around them.
- Coordinates are pixels of the picture that was sent, from its top left corner. The app converts them to the
  screen. Inside a sketch they are the sketch's own.
- A line that cannot be read is skipped and logged with the reason. It never stops the answer. Code fences and
  empty lines are passed over silently; other prose is skipped and logged. Words, commas, brackets or a fence around
  a command on its line are ignored.
- A line should have one command. If it has more, all are read, in order, and a bad one does not spoil the others. A
  `label` then belongs to the first. `label`, `target`, `at`, `to` and `closed` are parts of other commands, except
  that `label` alone is a command.
- Texts may be in any language. A command's own text must not be empty; an empty or `null` optional part counts as
  left out. Numbers must be plain JSON numbers.
- A shape that lies wholly outside the picture, or is more than four times as wide or high, is dropped by
  `ScriptPlacement`.
- **There is no command to clear or remove drawings.** Only the student clears. `change` writes a block of the board
  anew, and the student can undo that.

## Commands

A `?` marks a part that may be left out.

### Speech

| Line | Meaning | Record |
|---|---|---|
| `{"say":"This is the nucleus."}` | Speak this | `Say` |

### Screen

These are the only commands allowed inside a sketch.

| Line | Meaning | Record |
|---|---|---|
| `{"circle":[cx,cy,rx,ry],"label"?:"...","target"?:"..."}` | Circle or oval around something. The sizes must be above zero | `Circle` |
| `{"box":[x,y,w,h],"label"?:"...","target"?:"..."}` | Outline of a box | `Box` |
| `{"highlight":[x,y,w,h],"label"?:"...","target"?:"..."}` | See-through filled box | `Box`, `Filled` |
| `{"underline":[x1,y1,x2,y2],"target"?:"..."}` | Line under something | `Underline` |
| `{"arrow":[[x,y],...],"label"?:"..."}` | Arrow through two or more points; the head is at the last | `Polyline` |
| `{"line":[[x,y],...],"label"?:"..."}` | Line through two or more points | `Polyline` |
| `{"path":[[x,y],...],"closed"?:true,"label"?:"..."}` | Free shape, joined back to its start when closed | `Polyline` |
| `{"text":"...","at":[x,y]}` | Handwriting, starting at this top left corner | `WrittenText` |
| `{"label":"...","at":[x,y],"to"?:[x,y]}` | Name for something, with a line to it if `to` is given | `PointedLabel` |

`target` is the visible name of the thing drawn on, such as `Save button`. If Windows reports something with that
name there, the shape snaps to its exact edges.

### Board

| Line | Meaning | Record |
|---|---|---|
| `{"board":"open"}` | Go to the blackboard | `OpenBoard` |
| `{"board":"offer"}` | The board would help, but the student did not ask for it. The app only offers it | `OfferBoard` |
| `{"heading":"..."}`, `{"note":"..."}`, `{"fact":"..."}` | Heading, quick note, key fact | `BoardText` |
| `{"definition":{"term":"...","meaning":"..."}}` | Definition | `Definition` |
| `{"formula":{"latex":"...","note"?:"..."}}` | Formula in LaTeX | `Formula` |
| `{"table":{"columns":["..."],"rows":[["..."]]}}` | Table. Every row has one text per column | `Table` |
| `{"steps":["...","..."]}` | Numbered steps | `Steps` |
| `{"sketch":{"size":[w,h],"commands":[...]}}` | A drawing on the board. Commands that are not screen commands are dropped, the rest stay | `Sketch` |
| `{"picture":{"search":"...","caption":"..."}}` | A picture from the Wikipedia article with this English title. When there is none, its caption as a note | `Picture` |
| `{"change":"b3","to":{"note":"..."}}` | Write block `b3` anew. `to` is one block: any command of this table from `heading` to `picture` | `Change` |
| `{"prefer":"short notes"}` | How the student wants all answers from now on | `Prefer` |

### Models and simulations

`model3d`, `model2d` and `simulation` all carry a brief. A second request builds the real thing from it.

| Line | Record |
|---|---|
| `{"model3d":{"title":"...","purpose":"...","level":"...","must_include":["..."],"interactions"?:["..."]}}` | `Generate` with a `Brief` |

### Quizzes

| Line | Meaning | Record |
|---|---|---|
| `{"question":{"id":"...","type":"...","text":"...","options"?:["..."],"answer":"...","hint":"..."}}` | Types: `choice`, `short`, `diagram`, `recall`. `choice` needs two or more options | `Question` |
| `{"feedback":{"id":"...","correct":true,"text":"..."}}` | Reply to an answer | `Feedback` |
| `{"result":{"score":3,"total":5,"weak"?:["..."]}}` | End of the quiz, with topics to work on | `QuizResult` |

## Example

```
{"say":"This is the nucleus."}
{"circle":[510,350,90,90],"label":"Nucleus"}
{"arrow":[[700,200],[600,300]]}
```
