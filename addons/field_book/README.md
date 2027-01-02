# field_book

A menu that is a book in the player's hands: parchment pages, brass tabs, pages that turn. Engine only: copy the folder into any Godot 4 C# project.

| Part | What it is |
| --- | --- |
| `Reader` | Brings the book up in front of the eyes, turns its pages, puts it away, and hears pad, keys and mouse while it is open |
| `Leaf` | One tab. Derive from it: `Tab`, `Fill()` gives the rows on the left page, `DrawRight()` draws the right one for `Picked`, `Pick(row)` is the accept button |
| `Gallery` | A `Leaf` of pictures in place of rows: three by three on each side, `Cards()` gives them. `AsRows = true` makes it a page of rows for a while, for what a picture opens |
| `Book` | The 3D book. Its pages and tabs are one picture, `Sheet` |
| `Ink` | Colours, fonts, the parchment, and a shader that turns any picture into a pen sketch |

```csharp
var reader = new Reader { Eye = () => eye, Ahead = () => facing, BackActions = ["ui_cancel"] };
reader.Add(new MyLeaf());
AddChild(reader);
reader.Open();
```

- The host pauses the game and hides its own overlays. `demo/book/FieldBookMenu.cs` shows both, and the hands on the covers.
- While the book lies still nothing is redrawn (`OS.LowProcessorUsageMode`), so a paused game costs next to nothing. After changing a page from outside, call its `QueueRedraw`.
- Pictures on a page go through the pen-sketch shader. Shrink them to the size of their frame first, as `demo/book/OptionsPage.cs` does: a page of full screenshots is tens of MB of video memory.
- To quit from a page, call `reader.Close(() => GetTree().Quit())`. Quitting while nothing is being drawn has hung in the software Vulkan driver.

Tests: `tests/field_book_test.tscn`. Pictures: `tests/field_book_shots.tscn` (`-- page=Map`, `film=1`), needs a window.

## Credits

| What | From | Licence |
| --- | --- | --- |
| IM Fell English | Igino Marini, via Google Fonts | SIL OFL 1.1, `fonts/IMFellEnglish-OFL.txt` |
| Alegreya Sans | Juan Pablo del Peral, Huerta Tipográfica, via Google Fonts | SIL OFL 1.1, `fonts/AlegreyaSans-OFL.txt` |
| `leather.png` | This repository, `addons/parkour_weapons` | as the repository |
| Parchment, tabs, sketches | Drawn by shaders here | as the repository |
