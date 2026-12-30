# paper_journal

A bound book of 12 blank pages to draw in by hand. Engine only: copy the folder into any Godot 4 C# project.

It is a canvas and nothing else. Never add anything that draws, names, corrects or reads what is on a page: no markers, no position, no map code.

| Entry point | What it does |
| --- | --- |
| `Journal` (a `CanvasLayer`) | `Open()`, `Close()`, `Turn(by)`, `Undo()`, `SaveAll()`, `Folder`; events `Opened`, `Closed`, `Turned`, `Drawing` |
| `SketchPage` | One page: `Line`, `Begin`, `End`, `Undo`, `Save` to PNG |

| Hand | Draw | Rub out | Undo | Turn the page | Close |
| --- | --- | --- | --- | --- | --- |
| Mouse | left button | right button | Z | A / D, wheel | Esc |
| Pad, left stick moves | right trigger | left trigger | X | LB / RB | B |

Values: page 1024 x 720 points, charcoal 7, eraser 44, 20 steps of undo, hand 620 points a second.
Pages are `page_01.png` to `page_12.png` in `Folder`, written on closing and on turning a page. Give each save its own folder.
The host keeps the player still and the world running.

Depends on: nothing. Must not reference another addon or `demo/`.
Tests: `tests/paper_journal_test.tscn`.
