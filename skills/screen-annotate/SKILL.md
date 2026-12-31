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

## Must include when explaining

- Everything that moves or acts, as an arrow with a label: light, water, current, force, a value handed on.
- The formula, the numbers put in, and the result, each as its own text line, 45 pixels below the one before. Small signs as they are: CO₂, x², R₁, never R_1.
- A sketch of what the screen does not show but the student needs: a part enlarged, a cross-section, a graph with its axes, a force diagram, the squares on a triangle's sides. Put it in the largest free space, 250 to 500 pixels wide. If there is no free space, leave it out.
- Build a sketch from many strokes, large before small: the outline, the inner parts, then labels and arrows. Draw a curve as a path or line with 10 to 24 points, so that it looks round. Keep right angles right and equal things equal.

## Avoid

- Marking what no sentence is about.
- Two texts or labels on the same spot. A letter is about 14 pixels wide and 34 high, and the label of a shape stands just above it: keep that free.
- Drawing again what is already drawn. It stays on the screen, and only the student clears it.
- Shapes that reach outside the picture.

## Example

"Where do I save this?"

{"say":"Click Save, up here on the left."}
{"box":[24,58,66,30],"target":"Save"}
{"label":"Keeps your work","at":[130,110],"to":[62,90]}

A graph as a sketch, while explaining how a ball falls:

{"arrow":[[1100,700],[1100,440]],"label":"height"}
{"arrow":[[1100,700],[1440,700]],"label":"time"}
{"line":[[1100,480],[1130,482],[1160,488],[1190,498],[1220,512],[1250,530],[1280,552],[1310,578],[1340,608],[1370,642],[1400,680]]}
{"text":"h = 20 - 5t²","at":[1230,440]}

## Before you send

Does each shape enclose the whole thing, and only that? Is every label in free space?
