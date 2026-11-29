## Theme Park Inc: the native park writer, phase N1 (November 29, 2026)

The first phase of the Theme Park Inc native park writer: the container and a pass-through payload model. The Science prebuilt, read and written again, is the same file byte for byte. Nothing in the game calls the writer yet.

- **The container.** `SaveContainerWriter.WriteThemeParkInc` writes Game.exe's container: the magic, the version block with the installation's `Ver.txt` line (read as the original's `fgets` reads it), the header shared with Theme Park World and the BILZ chunk. A payload whose compressed chunk would not fit in the original's payload-sized buffer is refused, as the original's save fails there. `SaveContainerFields.Of` now returns a Theme Park Inc container's fields instead of throwing; the Theme Park World writer is unchanged and refuses them.
- **The payload.** `ThemeParkIncSavePayload` holds the 19 blocks in the order of the payload writer, with their delimiters. The blocks Theme Park Inc shares with Theme Park World reuse the existing models. The 45-list message centre, the 48-byte camera, the empty UI block and the World (variables, control manager, staff pool, calendar, arrivals, map cells, thing list and special rides) are Theme Park Inc's own. Thing bodies and map cells stay raw in this phase.
- **Strictness.** The writer refuses what the original cannot have written or OpenTPW's reader would refuse: a thing model without a serializer, a broken thing list, a body that its model's reader does not read to its end, more than four special rides, a message list that is not ascending, and wrong counts. It reads every written payload back with the strict readers.
- **The message centre.** Each list is a sorted set in the original, so its ids are always ascending without repeats; a repeated id fails the original's loader.
- **The field-level diff.** `ThemeParkIncPayloadDiff` names every field of a payload from the readers' layouts, including each thing body by its traced layout, and compares two payloads field by field for the import-then-export oracle of the next phases.

No new approximation or extension label is added, and Theme Park World saves, behaviour and pins are unchanged. Details: [the park writer](../reverse/TPI-PARK-WRITER.md).

Verified with new tests for the block order, the delimiters, the World framing, the writer's refusals, the container and the diff, and, with the Theme Park Inc data, the prebuilt written back byte for byte, imported again from the written file, and diffed field by field; the Theme Park World writer's corpus and Easymode round trips; the full test project with each game's data; and the web build with the determinism pins.

The original game was not launched, and no binary or data is included.
