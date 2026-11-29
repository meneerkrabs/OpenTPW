# Theme Park Inc: the native park writer

OpenTPW's writer for Theme Park Inc park files (`.TPWS`) in the original's own format, so that a zone's park can be stored
natively (user decisions D1 (a), 2026-11-24, and D-W1 (a), 2026-11-25: strictly native, no trailer and no sidecar file).
Static research only, on the no-CD `Game.exe` (SHA-256 `77ea0c41…`); the original was not run. The one Theme Park Inc park
file that exists, the Science `PreBuilt/prebuilt.TPWS`, is read at test time from the user's own CD data and never committed.

Status: **phase N2, native loader part 1: the world scalars and the load semantics** (November 29, 2026), on top of phase N1
(container and pass-through). A developer path loads the Science park from a native file and writes it back; nothing in the
normal game calls the writer yet. The container format is in [SAVE-CONTAINER.md](../SAVE-CONTAINER.md), the payload layout in
[THEME-PARK-INC.md](../THEME-PARK-INC.md#theme-park-inc-park-save-layout).

## 1. The save path

| Step | Address | OpenTPW |
| --- | --- | --- |
| Save entry | `0x43EE20(path, online, mode)` | `SaveContainerWriter.WriteThemeParkInc` (offline save, mode 2) |
| Magic | `0x43EE96`: the u32 500 at `0x93A544` | `SaveContainerFields.WriterMagic`; a Theme Park Inc container must carry it |
| Version block | `0x43EA60`: `fopen("data\Ver.txt", "rb")`, `fgets(buffer, 0x80)`; `u8 1`, `u32 strlen + 1`, the line and its NUL, or `u8 0` alone when the file does not open | `ThemeParkIncVersionBlock` (`Text` null for the one-byte form); `ThemeParkIncVersionBlock.FromVersionFile` reads the line as `fgets` does |
| Header | `0x440A20`: language byte, 0x500-byte banner from `0xA0B7FC`, 0x100-byte block with the 8 words at `0xAD3F24`, `htonl(0x01221985)`, online flag `arg != 0` | shared with tp.exe's header writer |
| Pre-save hooks | `0x64E160` (pending thing destructions), `0x41B8D0` (clock snapshot), run by `0x441F50` | `ThemeParkIncNativeLoadSemantics.FlushBeforeSave`, `SnapshotClock` (section 8) |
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

`ThemeParkIncNativeParkTests` (phase N2, section 8): without original data, the Theme Park Inc pool's 10249 slots and classes up to 23, the load's file order and ascending free list,
and the save's flush; with `OPENTPW_TPI_PATH`, the prebuilt's scalars as loaded, T1, T3, T2, the load path's other steps, and the refusals (a person, a world state, a gate word, a
calendar, a flag byte, a changed thing list, pending destructions, a candidate's draw without a bank count).

The private Theme Park World corpus (`OPENTPW_TPWS_SAVES`) holds no Theme Park Inc save, so the prebuilt is the only native
witness.

## 7. Next phases

N2 is section 8. N3 the singletons; N4 objects, cells and the message centre; N5 the park analyser; N6 staff and N7 guests (after
the navigator port of D-W1); N8 the engine blocks (D-W2); N9 the zone switch uses the writer.

## 8. Phase N2: the native loader, part 1

Phase N2 loads a native park file's world scalars and the economy families that have a live counterpart, writes them back from live state, and ports the load and save semantics the
original applies around its payload. It has three layers:

- `ThemeParkIncNativeLoadSemantics`: the save's two hooks, the thing pool of a load, and the live state a native load leaves different from the park that was saved. The loader and the
  continuation oracle's reference both use it.
- `ThemeParkIncNativePark.Import` and `Export`: the families of the economy (below). `ParkEconomyRuntime.ForThemeParkIncNativePark` builds the Theme Park Inc economy as the default start
  does, then imports the file.
- The developer path `--load-native-tpi-park <file>` (silent, offscreen only): the Science park comes from the file through the import the prebuilt already uses (objects, object list,
  special rides, research, current obstacle), its economy through `ForThemeParkIncNativePark` and its thing pool through the World loader's rebuild. `--save-native-tpi-park <file>`
  writes the built park back before its first tick (`Level.WriteNativeThemeParkIncPark`). The new-career Science start is unchanged (user decision D-W3: after N5), so no determinism pin
  moves.

### 8.1 The thing pool (R-W1)

| Step | Address | OpenTPW |
| --- | --- | --- |
| Pool init | `0x648DF0`: slots of 0x14 bytes from `0xAA18C4` (id 1) to `0xAD3964` (id `0x2809` = 10249); thing pointer, links and free link cleared; free list ascending from slot 1 | `ThingPool.ThemeParkIncCapacity` = 10249 (Theme Park World keeps 10239); `ThingPool.Slots` |
| Load start | the World loader calls the pool init first (`0x64BC21`); the load path `0x43F370` also runs it before the payload (`0x43F68A`) | `ThemeParkIncNativeLoadSemantics.RestorePool` empties the pool |
| Used list | `Used Thing Head` becomes the head (`0x64C623`); each node's older link `+8` is the saved next (`0x64C6CE`), its newer link `+0xC` the previous node (`0x64C6E2`) | the file's order, its head first (`ThingPool.Restore`) |
| Free list | after `ENOD`, `0x64D759`..`0x64D790`: each slot's free link cleared, and each slot without a thing pointer appended | ascending, the unused slots |
| Classes | the loader's table `0x64D7E0` builds 1 and 3 to 23; the update dispatch `0x6375E0` runs to class `0x16` | a Theme Park Inc pool takes models 21 (`OBJH`), 22 (`CUTS`) and 23 (`TRNR`): `SaveThingModel.ThemeParkIncObjh`, `ThemeParkIncCuts`, `ThemeParkIncTrnr` |

**The loader runs no class constructor.** Each case of `0x64D7E0` allocates the body from the game's pool allocator (`0x638120` → `0x7CA490` → `0x7CA070`, which does not clear the
block), stores the class byte and the id (`0x637210`), runs only the sub-object constructors listed below and a few stores, then the class's serializer with mode 0:

| Model | Case | Size | Set before the serializer |
| --- | --- | ---: | --- |
| 1 guest | `0x64CB89` | | `0x64DF50` (the thought object `0x638410` at `+0x44`, the navigator `0x63ED10` at `+0xEC`), a sub-array through `0x418F20` |
| 3 attraction | `0x64CC9D` | | nothing |
| 4..8, 20 staff | `0x64C785`.. | | `0x64DF80` (as the guest's, plus `+0x208 = 0` and more) |
| 9 staff HQ | `0x64CD3E` | | two arrays through `0x418F20`, `0x6394A0` |
| 10 mechanic HQ | `0x64CE07` | 0x18 | nothing |
| 13 park analyser | `0x64CF8E` | 0x22878 | `0x5AC9B0`, three arrays, eight lists (`0x650A80`, `0x650950`, `0x650AB0`..`0x650B30`) |
| 14 research lab | `0x64D21D` | 0x2508 | four arrays |
| 15 weather | `0x64D31D` | | `0x6430E0` twice |
| 16 bank | `0x64D3CA` | 0x130 | nothing |
| 17 UI receiver | `0x64D441` | 0x14 | nothing |
| 18, 19 challenge system | `0x64D4AF` | | `0x5C21A0` |
| 21 `OBJH` | `0x64D583` | 0x1C | nothing |
| 22 `CUTS` | `0x64D5F7` | 0x30 | `+0x28 = 0`, `0xA9D230 = 0` |
| 23 `TRNR` | `0x64D687` | 0x18 | `+0x14 = 3` |

So a member that is neither saved nor set there has **no defined load value**: it keeps whatever the allocator's block held before. Plan section 2.3 assumed the constructors' values; that
holds for no thing of a native load. For the families of N2 nothing the simulation reads is left so: the mechanic HQ, UI receiver, `OBJH` and `TRNR` bodies are their saved members, the
bank's are all saved, and the mission controller's and the cutscene thing's restores already follow the stores above (`ThemeParkIncMissionController.Restore`,
`ThemeParkIncCutscene.Restore`). The other families meet the question in their phases (open question 1 below).

**No draw.** A direct-call scan (depth 6, indirect calls not followed) from the World loader `0x64BC00`, the allocator, every sub-object constructor above and the serializers of
N2's families reaches neither the world generator `0x6493E0` nor the C runtime's `rand` `0x870D38`, except through the map serializer's save branch `0x67F970`, which the load branch does
not call (plan section 7.1). The scan finds the opening pool's draws (`0x631F30` → `0x6302C0`), so it does find draws where they are.

### 8.2 The save hooks

- **Flush** (`0x64E160`, through `0x441F50` from the save entry `0x43EE20`): while the queue `0xAD3DCC` (count `0xAD3DD4`) holds an id, its head is taken, the slot leaves the used list and
  becomes the head of the free list, and the thing is deleted (`0x638160`). Requests are pushed at the head (`0x650990`), so the last request goes first, as at the turn's end
  (`0x649F2F`). `ThemeParkIncNativeLoadSemantics.FlushBeforeSave` is `ThingPool.DestroyQueued`; the writer refuses a pool that still holds requests.
- **Clock snapshot** (`0x41B8D0`): see section 8.4. OpenTPW keeps no counterpart of the clock's counters, so `SnapshotClock` stores nothing yet and the Clock block stays carried (N8).

### 8.3 The families N2 reads and writes

| Family | Original | Live state | Load semantics |
| --- | --- | --- | --- |
| `mGameTick` | world `+0x1EAB40` (`0x64A4D3`) | `ParkEconomy.StartAtOriginalTurn` | the clock at the turn's first tick; the file keeps whole turns |
| `mRandomSeed` | the world generator `0x6493E0`'s whole state | `ParkEconomy.World` | as saved |
| `mParkClosed` | world `+0x1EAB44`; the constructor writes 1 (`0x6475AD`) | `ParkEconomy.IsParkOpen` (`RestoreNativeParkGate`) | as saved; no opening event, and the park does not open when guests attach |
| `mWorldState` | world `+0x1EAB78`; after the load, 4 clears `0x9D6FF8` and anything else sets it (`0x64D7AB`, `0x68E200`/`0x68E220`) | — | only 0 loads in N2 |
| Calendar | constructor `0x607E90`: start 2000-01-01, `mSessionStart` the local time, month 0, day -1, year 0, rate 15000; the step `0x6083D0` stores the turn's date | derived from the turn | the start and rate must be the constructor's; the caches must be the turn's date, or the constructor's at turn 0 (a pending first day); `mSessionStart` is carried, as only the constructor writes it |
| Bank (`KNAB`) | `0x5BFD50`, the Theme Park World layout | the ledger, fee, loans and bank words (`OriginalEconomyImport.ImportBank`, `OriginalParkExport.WriteBank`) | the ledger restarts at the balance (the bank keeps no month history; the analyser's finance rings are N5) |
| Staff pool | `0x6308A0` / `0x62F980` | `ThemeParkIncStaff` (`ThemeParkIncNativePool`) | candidates numbered 1 upwards in slot order (OpenTPW's ids have no native home); a candidate's sprite byte becomes the draw `byte << 2`, which reduces to it; the people-in-category words are kept as they are (the prebuilt's are `0xCDCDCDCD`: its park maximum check never ran) |
| Empty pool slots | expiry and eviction clear the valid byte only (`0x631B85`); a completed placement clears the being-placed byte, then the valid byte (`0x6319E0`) | `ThemeParkIncStaff.VacatedAt`: the candidate that left, or the stale record a load brought; not part of OpenTPW's own save | a native save writes the record the slot still holds |
| `OBJH` | `0x5F03C0`: `mCutsceneObject` (u16, `+0x18`), `mCutsceneState` (u32, `+0x14`) | `ThemeParkIncMissionController` | its restore sets `+0x1B = 0`, `+0x1A = 1` |
| `CUTS` | `0x5D0160`: the thing base and `0xA9D230` | `ThemeParkIncCutscene` | the load clears `0xA9D230` and `+0x28` |
| Mechanic HQ | `0x5DA990`: `mNextObject` (u16, `+0x14`) | `ParkEconomy.MechanicCursor` (a thing without an object as its negated id until the level links it) | as saved |
| Special rides | `0x6244B0` | `ThemeParkIncSpecialRides` (the level imports them with the objects) | as saved; a headless economy carries them |

A park file holding a person (models 1, 4 to 8, 20) is refused: the person serializer is phases N6 and N7. Everything else is carried from the file the park was loaded from: the object
controls (research is imported by the level, built counts and placement counts have no live counterpart yet), the arrival block, the visitors to date (a level may pass the guest
simulation's count), the map, every other thing's body, the message centre and the engine blocks. The writer refuses a park whose thing list differs from the file's.

**The control manager's search key.** `mPreviousSearchKey` (`+0x151C`, with the cached record `+0x1520`) is a lookup cache of the 63 call sites of `0x5CFCF0`, `0x5CFD70`, `0x5CFE10`
and `0x5CFEB0`. The load half clears both (`0x5CFC04`, `0x5CFC0A`), and the post-load fix-up `0x43F900` calls `0x5CFEB0`, which walks every object type of the info table `0xA09AC8`, adds
a control record for a type without one (none for the prebuilt: its 87 records cover the Science catalogue's 79 types) and leaves the key at the last type it found. So no original
load-then-save writes the prebuilt's 1414 back. N2 carries the file's word; T1 masks it (open question 2).

### 8.4 The timer words (R-W5)

- **Clock** (`0xA03BC0`, block 6): two millisecond counters of real time (`0x7CCB50`). The first (`+0x28`..`+0x4C`) is scaled by a rate (`+0x20`); the second is the sub-object at `+0x50`.
  The snapshot `0x41B8D0` stores counter plus offset into `+0x4C` and `+0x74`; the block writes those two words; the load reads them back and `0x41B900` turns them into offsets from the
  current counters again, so the game clock continues from the saved value. `0x41B760` is the clock's current value.
- **VanillaTime** (`0xA03C50`, block 7): the real-time counter plus an offset; the save writes `now + offset` (`0x41BE70`), the load stores `saved - now` (`0x41BEC0`).
- **GameSystem** (block 8, `0x6A2160`/`0x6A2390`): the fixed-step scheduler of the main loop `0x6A4FD0`. `0xB8B49C` is the clock's value at the frame; `0xB8BB0C` the time of the last
  31 ms step (catch-up capped at 2000 ms); `0xB8AC38` the step counter; every second step `0xB8B5AC` takes the step's time (the ride and script updates `0x6B25F0`, `0x4E3A70`); every
  eighth step `0xB8B844` does (the world update `0x649450`). `0xB8B4A0` is cleared at two resets and otherwise only loaded. The block writes the five globals raw, then four derived
  words: an uninitialised stack word, and `0xB8BB0C`, `0xB8B5AC` and `0xB8B844` less `0xB8B49C`. The load reads all nine and then rebases the three timestamps on the current
  `0xB8B49C` (`0x6A2524`..`0x6A254A`), so their raw words and the stack word are never used.
- **`mSessionStart`**: see the calendar above; it is a wall-clock time that only the constructor writes, so carrying it is exact.
- **RSSE deadlines** against the Clock: not re-read in N2 (plan, the Theme Park World finding); phase N8.

### 8.5 Oracles

- **T1** (`ThePrebuiltLoadedAndWrittenFromLiveStateIsThePrebuilt`, and the developer path): the prebuilt loaded into a live economy and written from it is the prebuilt, byte for byte,
  with one masked field (the search key, carried). Through the developer path the whole park (level, objects, pool, economy) written back is the prebuilt file, 37,718 bytes.
- **T3**: a park played 120 turns, written, loaded and written again is the same.
- **T2** (economy-only): the prebuilt loaded and played 900 turns, saved and loaded natively, against a reference built from the played park in memory with
  `ThemeParkIncNativeLoadSemantics.ApplyToEconomy`; the two economies' saves are equal at the load and for 600 turns after it. The played park's emptied pool slots are written as the
  candidates that left them.
- **T4** (`tools/tpi-layouts/blocks.py`): the staff pool, control manager, calendar and special-ride serializers run load then save in the original's code, on distinct bytes and on a
  file the developer path wrote; the save gives the record back, except the control manager's search key, which the load clears.

### 8.6 Seams for other branches

- `IThemeParkIncNativeLoadSteps`: `BeforePayload` (the advisor's scan statics, advisor P3, start at 0 in a native load) and `AfterPayload` (the post-load fix-ups `0x43F900`, advisor P5)
  are called by `ThemeParkIncNativePark.Import` at the original's points.
- The navigator's re-route on load (`0x609B55`, NV5's `ThemeParkIncNativeWalk.LoadAll`, decision N-1) runs per person after the map load; N2 has no call site, because a file with a person
  is refused until N6 and N7.

### 8.7 Open questions

1. A loaded thing's members that are neither saved nor set by the loader's case keep the allocator's old contents in the original (section 8.1). Which value should OpenTPW's loader give
   them when a later family's simulation reads one: the class constructor's (the plan's assumption), or one the user chooses? None arises in N2.
2. `mPreviousSearchKey` moves with every control lookup. An exact writer needs the key ported at the 63 lookups (with the info table's order for the post-load walk); until then (N4) it is
   carried.
3. The pool's empty slots are written exactly within a session; OpenTPW's own JSON save does not keep their records (so the pins do not move), so a park continued from it writes the file's
   record for them.
