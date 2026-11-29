# Theme Park Inc: the native park writer

OpenTPW's writer for Theme Park Inc park files (`.TPWS`) in the original's own format, so that a zone's park can be stored
natively (user decisions D1 (a), 2026-11-24, and D-W1 (a), 2026-11-25: strictly native, no trailer and no sidecar file).
Static research only, on the no-CD `Game.exe` (SHA-256 `77ea0c41…`); the original was not run. The one Theme Park Inc park
file that exists, the Science `PreBuilt/prebuilt.TPWS`, is read at test time from the user's own CD data and never committed.

Status: **phase N1, container and pass-through** (November 29, 2026). Every block is carried; nothing in the game calls the
writer yet. The container format is in [SAVE-CONTAINER.md](../SAVE-CONTAINER.md), the payload layout in
[THEME-PARK-INC.md](../THEME-PARK-INC.md#theme-park-inc-park-save-layout).

## 1. The save path

| Step | Address | OpenTPW |
| --- | --- | --- |
| Save entry | `0x43EE20(path, online, mode)` | `SaveContainerWriter.WriteThemeParkInc` (offline save, mode 2) |
| Magic | `0x43EE96`: the u32 500 at `0x93A544` | `SaveContainerFields.WriterMagic`; a Theme Park Inc container must carry it |
| Version block | `0x43EA60`: `fopen("data\Ver.txt", "rb")`, `fgets(buffer, 0x80)`; `u8 1`, `u32 strlen + 1`, the line and its NUL, or `u8 0` alone when the file does not open | `ThemeParkIncVersionBlock` (`Text` null for the one-byte form); `ThemeParkIncVersionBlock.FromVersionFile` reads the line as `fgets` does |
| Header | `0x440A20`: language byte, 0x500-byte banner from `0xA0B7FC`, 0x100-byte block with the 8 words at `0xAD3F24`, `htonl(0x01221985)`, online flag `arg != 0` | shared with tp.exe's header writer |
| Pre-save hooks | `0x64E160` (pending thing destructions), `0x41B8D0` (clock snapshot) | not modelled in N1 (N2, load semantics) |
| Payload | `0x441060` into a memory file | `ThemeParkIncSavePayload.Write` |
| Compress | `0x7CFF80` → `0x7F9170`: zlib 1.1.3 `deflateInit2(-1, 8, 15, 9, 0)`, one `deflate(Z_FINISH)`; header `BILZ`, source length, compressed length + 0x1C, 15, 9, 0, 0 | `ClassicZlibDeflater` (shared) |

`0x43F05D` gives the compressor the payload length as both the source length and the destination capacity, and `0x7F9170`
fails unless the stream ends inside `capacity − 0x1C` bytes. A payload whose chunk would not fit therefore cannot be saved by
the original, and `WriteThemeParkInc` refuses it (lead decision, November 29, 2026).

`0x43EA60` does not check the result of `fgets`: an empty `Ver.txt` leaves the line buffer uninitialised and the block would
carry whatever `strlen` finds there. Retail data always has the line, so `FromVersionFile` and `WriteThemeParkInc` refuse an
empty line instead of inventing one (lead decision, November 29, 2026). A line longer than 0x7F characters is cut as `fgets`
cuts it; a byte the reader would not take for version text is refused. `SaveContainerFields.Of` now returns a Theme Park Inc container's fields with
its version block (it threw before); `SaveContainerWriter.Write` stays the Theme Park World writer and refuses them.

## 2. The payload (`0x441060`)

The 19 blocks in the writer's order, each followed by its byte-reversed delimiter from the string at `0x93A4D4`
(`DLRW CSPS TRAP SSEM KART RYLF ESSR EMAK KOLC TNAV SYSG SYSR SAOC NUOS SVDA STHC CSDA`, written from successive offsets in
the order below); the action recording and the UI block have none.

| # | Block | Writer | Delimiter | N1 model |
| ---: | --- | --- | --- | --- |
| 1 | ActionRecording | `0x41C6D0` (this `0xA03C70`) | — | `SaveActionRecordingData` (shared) |
| 2 | World | `0x64A230` (this `0xAA1484`) | `DLRW` | `ThemeParkIncSaveWorldData` (section 3) |
| 3 | Scripts | `0x4E4300` | `CSPS` | `SaveScriptsData` (shared) |
| 4 | Particles | `0x6586B0` | `TRAP` | `SaveParticlesData` (shared) |
| 5 | MessageCentre | `0x440830` → `0x437020` | `SSEM` | 45 lists (section 4) |
| 6 | Clock | `0x41B850` (this `0xA03BC0`) | `KOLC` | 2 words |
| 7 | VanillaTime | `0x41BE70` (this `0xA03C50`) | `TNAV` | 1 word |
| 8 | GameSystem | `0x6A2160` | `SYSG` | 9 words |
| 9 | RideSystem | `0x4C4F80` | `SYSR` | length and raw records |
| 10 | TrackRides | `0x6912E0` | `KART` | type, word and the raw chunks |
| 11 | FlyingRides | `0x6B6510` | `RYLF` | `SaveFlyingRidesData` (shared) |
| 12 | RSSE | `0x6AF820` | `ESSR` | `SaveRsseData` (shared) |
| 13 | Camera | `0x469FA0`: writes of 4, 4, 4, 12, 12, 4, 4, 4 bytes | `EMAK` | 12 words, the last two `gf_SavedRideXRotation` and `gf_SavedRideYRotation` |
| 14 | Coasters | `0x477870` | `SAOC` | `SaveCoastersData` (shared) |
| 15 | Advisor | `0x717370` | `SVDA` | `'ADV_'` and two counted buffers |
| 16 | Sound | `0x652D70` | `NUOS` | `SaveSoundData` (shared) |
| 17 | Cheat | `0x423840` → `0x423CC0` | `STHC` | 2 bytes |
| 18 | AdvisorScoring | `0x71B6B0` → `0x71C340` | `CSDA` | 1 word |
| 19 | UI | `0x4F8630` (a bare `ret`) | — | nothing; the reader refuses bytes after `CSDA` |

Mode 1 (the online path) returns after the action recording (`0x441121`); OpenTPW writes the offline save only. The blocks
Theme Park Inc shares with Theme Park World use `OriginalSavePayload`'s models, readers and writers unchanged; the prebuilt's
blocks read and write back byte for byte with them.

## 3. The World framing (`0x64A230`)

1. The 29 labelled variables (labels `0x9A8FC4`, `0x9D58BC`..`0x9D56B8`; 70 bytes, version 3: `ThemeParkIncWorldVariables`).
2. The control manager (`0x5CF9B0`): 150 records of 36 bytes, kept raw as Theme Park World's table is, the count and the key.
3. The macro AI (`0x5D6500`): the staff pool (`0x6308A0`, 32 candidates of 31 bytes through `0x62F980`, six role pairs, the
   time stamp, the opening flag; the flags stay bytes so the `0xCD` of free slots survive), the calendar (`0x607F70`, 32 bytes)
   and the arrivals (`0x5BC670`, 18 bytes, raw).
4. The map (`0x5D6D40`): 0x4000 cells, each its status byte and the 56-byte map cell, 31-byte track cell and 10-byte effects
   record its bits 0, 1 and 2 add. The save branch first rebuilds the cell view through `0x67F970(0)` (`0x5D6DEE`); N1 carries
   the cells as read.
5. The thing list: `Used Thing Head` (the id at `+4` of the used list's head node `0xAA116C`, read without a null check, so a
   World always has a thing), the marker `EATC`, then per node of the used list from its head: `Used Thing Next` (the id of
   the node at `+8`, or 0), `thingmodel` (the thing's class byte `+2`), the marker `LDMT` and the dispatch case; after the last
   node `ENOD`.
6. The special rides (`0x6244B0`): `u32` count, then per record a `u16` id and 20 slots of 10 bytes. The game's table has room
   for four records.

The dispatch table `0x64B43C` (model − 1, bound `0x16`) writes the model's tag and calls its serializer with
`(stream, 1 = save, 1, id)`: the same routine the loader runs with 0, so the readers' layouts are the writer's field order.
Model 2 (and 0, or above 23) writes the header's three words and nothing more. The loader sends such a header to `0x64D709`: it reads no tag and goes on with the next header, and the free-list rebuild after `ENOD` (`0x64D759`) then links that node too, because it has no thing. So the original loads such a file and is left with a corrupt state; OpenTPW's reader and writer refuse it.

**Model 18** (corrected November 29, 2026; the plan listed it with model 2 as skipped). Both tables give 18 the
challenge system's case: the writer's `0x64B298` (tag `QHHC`, serializer `0x5C7C70`) and the loader's `0x64D4AF`, which
builds a challenge-system object and stores the saved model, 18, as its class byte (`0x64D553`). The reader and the writer
now take it (`ThemeParkIncThingModel.ChallengeSystem18`), with the challenge system's tag and body layout; the body is carried
raw, and `ThemeParkIncSaveWorld.ChallengeSystem` stays the class-19 thing. The game's only challenge-system constructor
(`0x5C7400`, through `0x637100`) makes class 19 (no call of `0x637100` passes 18 was found), so a model-18 thing comes from a
loaded file, not from play.

The writer refuses what the original cannot have written or OpenTPW's reader would refuse: a model without a tag in
`ThemeParkIncSaveWorld.Tags` (0, 2, above 23), a list whose `next` words do not chain (or a repeated, zero or out-of-range
id, or no thing at all), a body its model's reader does not read to its end, a map cell whose length is not its status byte's,
more than four special rides, and wrong field counts. It then reads the written payload back with the strict readers
(`SavePayloadLayout.ParseThemeParkInc`, `ThemeParkIncSaveWorld.Parse`), which also checks that each variable names a thing of
its model. Thing bodies stay raw in N1.

Two refusals of OpenTPW's reader go further than the original's loader: a negative list count, which the original loads as an
empty list (the message centre's signed `jle` at `0x437215` and the special-ride count at `0x624524`), is refused by the layout
splitter (`SaveBlockWidths`, which reads the count unsigned). The original's writers cannot produce such a count.

## 4. The message centre

The 45 lists are 45 `std::set<unsigned short>` objects (`0x440830`: 45 × 0x14 bytes at `0xA09728`); list `i` holds the ids of
the things subscribed to message `i`. The writer `0x437020` stores the constant 45, then each set's size and its ids in an
in-order walk, so **every list is ascending and has no repeats** whatever the order the things subscribed in. The loader
`0x437140` ignores the count word, always reads 45 lists, inserts each id into its set (`0x437680`), so any order loads and a
load followed by a save writes the list ascending, and fails on a repeated id. Things subscribe once (`0x436AC0`, from their
constructors) and leave every list when destroyed (`0x436CF0`); there is no single unsubscribe. OpenTPW's reader does the same:
it ignores the count word, keeps each list sorted and refuses a repeated id; the writer writes 45 and ascending lists and refuses
a list that is not. Deriving the lists from the live things is phase N4.

## 5. The field-level diff (T1)

`ThemeParkIncPayloadDiff.Fields` names every field of a payload from the readers' layouts: the World variables, the control
records, the staff candidates, the calendar, the arrivals, the map cells' records, the thing headers, each thing body by its
model's traced layout (`ThemeParkIncBodyLayout`) or the attraction serializer's order (`0x5DC430`) and history rings, the small
things' members, the special-ride slots, and each other block's fields. Paths are keyed by identity (a thing by id and model, a
message subscription by its list and thing id, a cell by its index), so a moved thing shows as changed `next` words. The fields
cover every byte of the payload exactly once. `ThemeParkIncPayloadDiff.Compare` returns the differing fields, with the first
differing byte inside raw runs, and takes a mask predicate for the T1 masks (`0xCD` runs, wall-clock words).

## 6. Tests

`ThemeParkIncSaveWriterTests`:
- synthetic (no original data): block order and delimiters, the exact bytes of the thing list and special-ride tail, the
  message centre's constant, order and load semantics, a model-18 thing framed as the challenge system and written back,
  the strictness cases (a model-2 thing, models 0 and 24, a broken chain, more than four
  special rides, bytes after `CSDA`, wrong bodies, cells and counts, a variable naming the wrong model), the container with
  both forms of the version block, the container writers' refusals, the `Ver.txt` line, and the field map and diff;
- with `OPENTPW_TPI_PATH`: **T0**, the prebuilt read into the model and written again is the same file, 37,718 bytes, and the
  same decoded payload; the written file, saved and read back, imports through `OriginalParkImport.ImportThemeParkInc`; the
  installation's `Ver.txt` gives the prebuilt's version line; the field map covers the prebuilt and a written copy differs in
  no field; the prebuilt with its challenge system saved as model 18 reads, writes back and imports.

The private Theme Park World corpus (`OPENTPW_TPWS_SAVES`) holds no Theme Park Inc save, so the prebuilt is the only native
witness.

## 7. Next phases

N2 imports and exports the world scalars and the load semantics (the free-list rebuild, the pre-save hooks, the constructor
defaults); N3 the singletons; N4 objects, cells and the message centre; N5 the park analyser; N6 staff and N7 guests (after
the navigator port of D-W1); N8 the engine blocks (D-W2); N9 the zone switch uses the writer.
