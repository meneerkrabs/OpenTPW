## Theme Park Inc: the native park writer, phase N2 (November 29, 2026)

The second phase of the Theme Park Inc native park writer: a native loader for the world scalars and the economy families that have a live counterpart, the writer for the same families, and the load and save semantics around the payload. The Science prebuilt, loaded through a developer path into a running park and written back from it, is the same file byte for byte. The new-career Science start is unchanged.

- **The thing pool of a load.** Theme Park Inc's pool has 10249 slots, ten more than Theme Park World's, and takes the loader's classes 21 to 23 (`OBJH`, `CUTS`, `TRNR`). A native load keeps the file's thing order and rebuilds the free list ascending, as the original's World loader does.
- **The load runs no constructor.** The original's World loader allocates each thing from a pool that is not cleared and runs only its serializer and a few stores, so a member it neither saves nor sets has no defined value after a load. Nothing of this phase's families depends on one; the later families will meet the question. No step of the load path draws a random number.
- **The save's hooks.** Pending thing destructions are carried out before the payload, the last request first, and the writer refuses a park that still holds one.
- **The families.** The turn, the world generator, the park gate, the calendar, the bank, the staff hiring pool (including the records its empty slots keep), the mission controller, the cutscene thing and the mechanic HQ's cursor are read into the live economy and written from it. A park file with a guest or staff member is refused until those phases.
- **The timer words.** The Clock, VanillaTime and GameSystem blocks are real-time counters and the main loop's fixed-step timestamps, which their loads rebase on the current time; they stay carried until the engine-block phase.
- **The oracles.** The prebuilt loaded and written from live state (one cache field masked), written twice, an economy-only park played, saved, loaded and continued for 600 turns against the original's load semantics, and the original's own serializers run on written records in an emulator.
- **A developer path.** `--load-native-tpi-park` and `--save-native-tpi-park`, silent and offscreen only.

No new approximation or extension label is added, and Theme Park World saves, behaviour and pins are unchanged. Details: [the park writer](../reverse/TPI-PARK-WRITER.md#8-phase-n2-the-native-loader-part-1).

Verified with new tests for the pool, the flush, the loaded scalars, the round trips and the refusals; the developer path's round trip of the prebuilt in the game; the emulator check of the four serializers; the full test project with each game's data; and the web build with the determinism pins.

The original game was not launched, and no binary or data is included.
