"""T4 of the native park writer, phase N2 (docs/reverse/TPI-PARK-WRITER.md): the World's scalar serializers round trip in the original's own code.

The staff hiring pool 0x6308A0, the control manager 0x5CF9B0, the calendar 0x607F70 and the special-ride table 0x6244B0 are each run on a record: the load half
(mode 0, version 1) reads it into an object filled with 0xab (the special rides into their global table 0xAA0330 and count 0xAA071C), then the save half
(mode 1) writes it again. The two must be equal, every byte must be read, and the member names the field-name helper 0x441da0 logs are listed. One
exception, which is load semantics: the control manager's load half clears mPreviousSearchKey and its cached record (0x5CFC04..0x5CFC0A), so its save half
writes 0 there; the check requires exactly that.

Without an argument the records are distinct bytes (with the counts a loader needs kept in range); with a native park file (.TPWS, for example the one
`--save-native-tpi-park` wrote) the records are that file's own, as OpenTPW wrote them. Run: python3 blocks.py [file.TPWS] (needs TPI_GAME_EXE).
"""
import struct
import sys
import zlib
from unicorn.x86_const import UC_X86_REG_ESP, UC_X86_REG_EAX
from emu import Emu
from models import THIS

POOL, CONTROLS, CALENDAR, SPECIAL_RIDES = 0x6308A0, 0x5CF9B0, 0x607F70, 0x6244B0
SPECIAL_TABLE, SPECIAL_COUNT = 0xAA0330, 0xAA071C
SIZES = {'pool': 1027, 'controls': 5406, 'calendar': 32}


def distinct(size, seed):
    return bytearray((index * 37 + seed) & 0xFF for index in range(size))


def synthetic():
    controls = distinct(SIZES['controls'], 3)
    struct.pack_into('<I', controls, 150 * 36, 150)       # mNumObjectControls: every record
    rides = bytearray(struct.pack('<I', 4))
    for record in range(4):
        body = distinct(202, 11 + record)
        struct.pack_into('<H', body, 0, 0)                 # SpecialRideThingId 0: the record builder 0x623DC0 stores it and returns before the slots
        rides += body
    calendar = distinct(SIZES['calendar'], 7)
    return {'pool': bytes(distinct(SIZES['pool'], 5)), 'controls': bytes(controls), 'calendar': bytes(calendar), 'rides': bytes(rides)}


def from_file(path):
    data = open(path, 'rb').read()
    chunk = data.find(b'BILZ')
    payload = zlib.decompress(data[chunk + 0x1C:])
    world = 8 + struct.unpack_from('<I', payload, 4)[0]          # after the action recording: published, size, bytes
    controls = world + 70
    pool = controls + SIZES['controls']
    calendar = pool + SIZES['pool']
    end = payload.find(b'ENOD')
    count = struct.unpack_from('<I', payload, end + 4)[0]
    if count > 4 or payload[end + 8 + count * 202:end + 12 + count * 202] != b'DLRW':
        sys.exit('The special rides do not end at the World delimiter.')
    rides = bytearray(payload[end + 4:end + 8 + count * 202])
    for record in range(count):
        struct.pack_into('<H', rides, 4 + record * 202, 0)    # the emulator has no attraction things for the record builder; the 20 slots stay as written
    return {'pool': payload[pool:pool + SIZES['pool']], 'controls': payload[controls:controls + SIZES['controls']],
            'calendar': payload[calendar:calendar + SIZES['calendar']], 'rides': bytes(rides)}


def round_trip(name, routine, record, this=None, cleared=None):
    e = Emu()
    e.hooks[0x441da0] = e.h_name
    e.hooks[0x4052a4] = e.hook_new
    e.hooks[0x86fed9] = e.hook_new
    written = bytearray()

    def write():
        esp = e.reg(UC_X86_REG_ESP)
        data, size = e.r32(esp + 4), e.r32(esp + 8)
        written.extend(e.uc.mem_read(data, size))
        e.uc.reg_write(UC_X86_REG_EAX, size)
        e.ret(8)
    e.hooks[0x7f000110] = write
    if this is not None:
        e.uc.mem_write(this, b'\xab' * 0x2000)
    e.buf = record
    loaded = e.call(routine, (0x20000000, 0, 1, 0), ecx=this or 0)
    reads = list(e.events)
    load_fail = e.fail
    e.events.clear()
    saved = e.call(routine, (0x20000000, 1, 1, 0), ecx=this or 0)
    names = sorted({event[4] for event in reads if event[4]})
    expected = bytearray(record)
    if cleared:
        start, size = cleared
        expected[start:start + size] = bytes(size)
    ok = load_fail is None and e.fail is None and e.cur == len(record) and bytes(written) == bytes(expected)
    print(f'{name}: {len(reads)} reads of {e.cur} of {len(record)} bytes, the save half wrote {len(written)} bytes, '
          f'{"equal" if bytes(written) == bytes(expected) else "DIFFERENT"}{" (with the cleared field 0)" if cleared else ""}; load {loaded} {load_fail or ""}, save {saved} {e.fail or ""}')
    print(f'  members: {", ".join(names)}')
    if bytes(written) != bytes(expected):
        first = next((index for index in range(min(len(written), len(expected))) if written[index] != expected[index]), min(len(written), len(expected)))
        print(f'  first difference at byte {first}')
    return ok


def main():
    records = from_file(sys.argv[1]) if len(sys.argv) > 1 else synthetic()
    results = [
        round_trip('staff pool 0x6308A0', POOL, records['pool'], THIS),
        round_trip('control manager 0x5CF9B0', CONTROLS, records['controls'], THIS, cleared=(150 * 36 + 4, 2)),
        round_trip('calendar 0x607F70', CALENDAR, records['calendar'], THIS),
        round_trip('special rides 0x6244B0', SPECIAL_RIDES, records['rides']),
    ]
    print('round trips ok' if all(results) else 'ROUND TRIP FAILED')
    return 0 if all(results) else 1


if __name__ == '__main__':
    sys.exit(main())
