## Theme Park Inc: the guests' own state machine, phase 4a (November 28, 2026)

The guests of Theme Park Inc's own state machine (the hidden switch `--tpi-native-guests`, still off by default) now play their pranks on litter bins, plants and toilets as Theme Park Inc's
guests do. With the switch off, Theme Park Inc and Theme Park World behave exactly as before. Phase 4b turns the switch on. [TPI-GUESTS.md](../reverse/TPI-GUESTS.md) has the details.

- **The bin prank (state 10, `0x617140`)**: a prankster of code 3 whose bin search finds a bin not yet pranked walks to it. There it sets the bin's `VAR_BOMB` (a bin fuller than its fire risk catches fire, any
  other smokes), reports the prank (kind 3) and cheers up by one. A bin pranked in the meantime, or a stuck walk, sends the guest back to idle.
- **The plant prank (the plant search `0x618EF0` and state 11, `0x617440`)**: a prankster of code 4 looks for the nearest plant within six cells that is neither pranked nor burning. Its path
  cell must be reachable (the drop fallback `0x5E9320`, which also links that cell, as for the gardener). At the plant the guest sets vegetation.rse's `VAR_SETFIRE` and reports the prank (kind 4):
  a plant in condition 2 or 3 (dry or dead) catches fire and ends dead, a healthier one smokes and withers a step.
- **The toilet prank (`0x612FD7`)**: a prankster whose toilet prank is pending (state 6's case 1) primes the next toilet it uses with its id. The next visitor is the victim: the prank is
  reported (kind 2, with the prankster's id), the victim loses `BigHappinessChange` and gets illness 95, which the toilet's illness test then cures for 50 happiness. The primed word
  (`+0x3C`, `mBooby`) is saved with the object (`TpiPrimedBy`, written only while set).
- **The winners line**: every successful use of an attraction raises its daily winners ring (`0x5E61D0`, from the use routine at `0x611ACB`). The original Theme Park Inc keeps that ring but
  shows no winners gauge (its only reader, `0x5E71B0`, has no caller), so a Theme Park Inc park's sideshow window now leaves its winners row blank.
- **The guest's sex** is the gender byte of the bank its own sprite words (`+0x34`, `+0x30`) name, read from the game data's ESP headers (byte `0x10D`) at the level's load, whether or not the
  sprites are drawn: the mood animation and the saved sprite mode no longer depend on loaded sprite banks.
- **A prankster leaving on the vehicle** flags the tag tube's rows keyed by its id (`0x636B10`, from state 30 at `0x6187A6`).
- **Original saves**: a Theme Park Inc save's burst-balloon litter (types 9 to 12) is imported.
- **Tests and oracles**: the guest oracles run states 10 and 11, the plant search and the prank switch's cases 3 and 5 natively, plus the toilet prank and the winners ring in the use routine,
  with no mismatch. New tests pin a third balloon-litter site (state 20's entry at an umbrella shop) and the error bound of `DetMath.Log2` behind the won play's gain.

Labels:
- `[EXT:tpi-capability-gates]` no longer covers states 10 and 11, the plant search, the toilet prank, the winners ring or state 30's prankster mark. It still covers the prank thought 0x15
  (Theme Park Inc's thought object has it, but OpenTPW draws a native guest's bubbles through Theme Park World's, whose id 21 is the staff's strike bubble) and the victim's particle 0x26.
- `[EXT:tpi-no-maintenance-wear]` covers a pranked bin's RegionFX rows and a victim's toilet wear.
- `[EXT:original-undefined-reads]` covers a prank target that no bin or plant holds (states 10 and 11).
