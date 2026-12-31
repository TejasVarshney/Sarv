---
name: screen-annotate
description: Use when marking, naming or pointing at things in the picture of a student's screen.
---

# Drawing on the screen

The student must see at a glance which thing you mean, and still be able to read what is there.

## Output

Coordinates are whole pixels of the picture, from its top left corner.

- {"circle":[cx,cy,rx,ry],"label":"..."} is a circle or oval: its centre, half its width, half its height.
- {"box":[x,y,w,h],"label":"..."} outlines a box: its left top corner, width, height.
- {"highlight":[x,y,w,h]} fills a box lightly, so what is under it stays readable.
- {"underline":[x1,y1,x2,y2]} is a line under words.
- {"arrow":[[x,y],[x,y]],"label":"..."} has two or more points. Its head is at the last.
- {"line":[[x,y],[x,y]]} is the same without a head.
- {"path":[[x,y],[x,y],[x,y]],"closed":true} follows any other outline.
- {"text":"...","at":[x,y]} writes by hand, starting at that top left corner.
- {"label":"...","at":[x,y],"to":[x,y]} names something from a free place, with a line to it.

Circle, box and highlight can also have "target":"...".

## Must include

- The whole part, edge to edge. Find its left, right, top and bottom first. The centre is halfway between them, and the shape touches all four. Never mark only its written name, or something inside it.
- One name for each thing: the label on its shape, short, the same as in your speech.
- For a button, menu, link or field: a box with "target" set to its visible text, exactly as written.
- Arrows for flow, direction, cause. Underline or highlight for words, tightly around them.
- Text and labels in free space, never over something the student has to read.

## Avoid

- Marking everything. Mark only what the sentence is about.
- Drawing again what is already drawn. It stays on the screen, and only the student clears it.
- Shapes that reach outside the picture.

## Example

"Where do I save this?"

{"say":"Click Save, up here on the left."}
{"box":[24,58,66,30],"target":"Save"}
{"label":"Keeps your work","at":[130,110],"to":[62,90]}

## Before you send

Does each shape enclose the whole thing, and only that? Is every label in free space?
