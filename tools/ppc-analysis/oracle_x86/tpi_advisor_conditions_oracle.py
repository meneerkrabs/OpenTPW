#!/usr/bin/env python3
"""Verify TPI's advisor condition rows of phase P6 (docs/reverse/TPI-ADVISOR.md section 10.7) against the executable.

- the helper oracle: the analyser's statistics 0x5B2DB0..0x5B46D0 over synthetic thing lists (staff things with their class,
  destroyed byte, display category, state, energy and patrol rectangle; attraction things with their type record, special-ride
  record, upgrade level, open word, usage flags, gauge and plant script variables);
- the staff room coverage 0x5B7E40, which answers 0 whatever the map holds;
- the callback oracle: every P6 score callback with its statistics stubbed to the DataRow's values, the scorer words bound
  from the row's Advisor.sam keys, the tool mode, the park door, the park's months, the staff maxima, the hire pool and the
  littered share; the score and the locate words.
Each expected value is a DataRow of source/OpenTPW.Tests/ThemeParkIncAdvisorConditionTests.cs, which the managed tests replay.
The game is never launched; nothing is written.
"""
import argparse
import re
import struct
from pathlib import Path

from x86_harness import Image, Sandbox, executable_path

SCORER = 0xC65220
WORLD_GLOBAL = 0xADE6B0
THINGS = 0xAA18B0
THING_HEAD = 0xAA116C
TOOL_MODE = 0xB20024
REST_LEVEL = 0xA02254
STAFF_ROOM_CAPACITY = 0xA0229C
MAX_IN_PARK = {5: 0xA021FC, 4: 0xA02200, 6: 0xA02204, 7: 0xA02208, 8: 0xA0220C, 0x14: 0xA02210}
THUNKS = (0x401000, 0x40D000)


def check(actual, expected, label):
    if actual != expected:
        raise AssertionError(f'{label}: expected {expected!r}, got {actual!r}')


def rows_of(text, method):
    match = re.search(r'((?:(?:\[DataRow\((?:[^\r\n]|\r?\n\t\t(?!\[))*\)\]|//[^\r\n]*)\s*)+)public void ' + method + r'\(', text)
    if match is None:
        raise AssertionError(f'{method} has no DataRows')
    rows = re.findall(r'\[DataRow\(((?:[^\r\n]|\r?\n\t\t(?!\[))*)\)\]', match.group(1))
    return [split(re.sub(r'\r?\n\t\t', ' ', row)) for row in rows]


def constants(text):
    """The string constants of the test class, so a DataRow may name one."""
    found = {}
    for name, body in re.findall(r'private const string (\w+) = ((?:"[^"]*"\s*\+?\s*)+);', text):
        found[name] = ''.join(re.findall(r'"([^"]*)"', body))
    return found


def split(text):
    parts, current, quoted = [], '', False
    for character in text:
        if character == '"':
            quoted = not quoted
        if character == ',' and not quoted:
            parts.append(current.strip())
            current = ''
            continue
        current += character
    parts.append(current.strip())
    return parts


def value(text, names=None):
    text = text.strip()
    if '+' in text and not text.startswith('"'):
        return ''.join(value(part, names) for part in text.split('+'))
    if text.startswith('"'):
        return text.strip('"')
    if names and text in names:
        return names[text]
    if text in ('true', 'false'):
        return text == 'true'
    text = text.replace('_', '').rstrip('uU').rstrip('f')
    if text.startswith('0x') or text.startswith('-0x'):
        return int(text, 16)
    return float(text) if '.' in text else int(text)


def number(text):
    return int(text, 16) if text.startswith('0x') else int(text)


# ---------------------------------------------------------------- the Advisor.sam schema (the scorer's words by key)
def scorer_offsets(schema_path):
    """Key -> scorer offset, bound as the scorer's constructor 0x71B6B0 binds Advisor.sam through 0x418F60 (ThemeParkIncSamObject):
    each leaf takes the next dword slot from slot 1 (the scorer's +0x14 + 4 slot), an array's leaves repeat with its stride
    and its end takes one more slot."""
    records = []
    for line in Path(schema_path).read_text(encoding='utf-8').splitlines():
        match = re.match(r'\s*\{ kind = (\d+), name = "([^"]*)"(?:, minimum = -?\d+, maximum = -?\d+)?(?:, count = (\d+))?', line)
        if match:
            records.append((int(match.group(1)), match.group(2), int(match.group(3) or 0)))
    leaf = lambda kind: kind not in (0, 1, 2, 3, 12)
    slot, pending, stack, bound = 1, [], [], {}
    for index, (kind, name, count) in enumerate(records):
        if kind == 12:
            break
        if leaf(kind):
            pending.append((name, slot))
            slot += 1
        elif kind == 2:
            close = index + 1
            while records[close][0] != 3:
                close += 1
            stack.append((sum(1 for record in records[index + 1:close] if leaf(record[0])), records[close][2], len(pending)))
        elif kind == 3:
            width, elements, start = stack.pop()
            inner, pending = pending[start:], pending[:start]
            for key, at in inner:
                for element in range(elements):
                    bound[f'{name}[{element}].{key}'] = 0x14 + 4 * (at + element * width)
            slot += (elements - 1) * width + 1
        elif kind == 1:
            for key, at in pending:
                bound[f'{name}.{key}'] = 0x14 + 4 * at
            pending = []
    return bound


def write_words(arena, offsets, words):
    for line in filter(None, (part.strip() for part in words.split(';'))):
        key, text = line.rsplit(' ', 1)
        if key not in offsets:
            raise AssertionError(f'{key} is no Advisor.sam key')
        arena.write(SCORER + offsets[key], 'i', int(text))


# ---------------------------------------------------------------- the synthetic lists
def parse_staff(text):
    staff = []
    for part in filter(None, text.split(';')):
        kind, destroyed, category, state, energy, area = part.split(':')
        staff.append((number(kind), int(destroyed), int(category), number(state), float(energy), [int(item) for item in area.split(',')]))
    return staff


def parse_attractions(text):
    attractions = []
    for part in filter(None, text.split(';')):
        f = part.split(':')
        attractions.append(dict(kind=int(f[0]), free=int(f[1]), level=int(f[2]), open=int(f[3]), flags=number(f[4]), gauge=float(f[5]), condition=int(f[6]),
                                dead=int(f[7]), infodesk=int(f[8]), photo=int(f[9]), gender=int(f[10])))
    return attractions


def link_things(arena, things):
    """The thing list newest first: slots 0xAA18B0 + 20·handle (+0 the thing, +4 its handle, +8 the older slot), the head at 0xAA116C."""
    slots = []
    for handle, thing in things:
        entry = THINGS + 20 * handle
        arena.write(entry, 'I', thing)
        arena.write(entry + 4, 'H', handle)
        slots.append(entry)
    for entry, older in zip(slots, slots[1:] + [0]):
        arena.write(entry + 8, 'I', older)
    arena.write(THING_HEAD, 'I', slots[0] if slots else 0)


HELPERS = {
    # name: (address, arguments, out pointers)
    'StaffOfKind': (0x5B2DB0, 1, 0), 'StaffNotWorking': (0x5B2E70, 1, 0), 'StaffTotal': (0x5B2F40, 0, 0), 'TiredStaff': (0x5B2FE0, 0, 0),
    'PatrollingStaff': (0x5B3160, 1, 0), 'TrainingStaff': (0x5B30A0, 0, 0),
    'AttractionsOfKind': (0x5B5590, 2, 0), 'ClosedRides': (0x5B58C0, 0, 0), 'ClosedOfKind': (0x5B57F0, 1, 0),
    'Relief': (0x5B3840, 0, 0), 'ClosedRelief': (0x5B3A20, 0, 0), 'StaffRooms': (0x5B3EC0, 0, 0), 'ClosedStaffRooms': (0x5B3F50, 0, 0),
    'TrainingRooms': (0x5B3FF0, 0, 0), 'ClosedTrainingRooms': (0x5B4080, 0, 0), 'ResearchRooms': (0x5B37B0, 0, 0), 'Plants': (0x5B4450, 0, 0),
    'MaleRelief': (0x5B38E0, 0, 0), 'FemaleRelief': (0x5B3980, 0, 0), 'ClosedMaleRelief': (0x5B3AC0, 0, 0), 'ClosedFemaleRelief': (0x5B3B80, 0, 0),
    'InfoDesks': (0x5B3C40, 0, 0), 'ClosedInfoDesks': (0x5B3CE0, 0, 0), 'PhotoBooths': (0x5B3D80, 0, 0), 'ClosedPhotoBooths': (0x5B3E20, 0, 0),
    'DyingPlants': (0x5B44E0, 0, 0), 'MostWitheredDyingPlant': (0x5B4570, 0, 1), 'DeadPlants': (0x5B4640, 0, 0), 'FirstDeadPlant': (0x5B46D0, 0, 1),
    'AverageToiletFilth': (0x5B4120, 0, 0), 'FilthiestToilet': (0x5B41E0, 0, 2),
}

# the helper bodies and what they call (the thing walk, the closed test, the tired test, the patrol test, __ftol, the cache stamp)
HELPER_RANGES = [
    (0x5B2DB0, 0x5B2E3C), (0x5B2E70, 0x5B2F0A), (0x5B2F40, 0x5B2FB1), (0x5B2FE0, 0x5B3065), (0x5B3160, 0x5B31F6), (0x5B30A0, 0x5B3121),
    (0x5B5590, 0x5B564E), (0x5B58C0, 0x5B5963), (0x5B57F0, 0x5B588A), (0x5B3840, 0x5B38BC), (0x5B3A20, 0x5B3A96), (0x5B38E0, 0x5B395D),
    (0x5B3980, 0x5B39F8), (0x5B3AC0, 0x5B3B48), (0x5B3B80, 0x5B3C03), (0x5B3C40, 0x5B3CB5), (0x5B3CE0, 0x5B3D60), (0x5B3D80, 0x5B3DF5),
    (0x5B3E20, 0x5B3EA0), (0x5B3EC0, 0x5B3F22), (0x5B3F50, 0x5B3FC6), (0x5B3FF0, 0x5B4052), (0x5B4080, 0x5B40F6), (0x5B37B0, 0x5B3812),
    (0x5B4450, 0x5B44B2), (0x5B44E0, 0x5B454A), (0x5B4570, 0x5B460C), (0x5B4640, 0x5B46A9), (0x5B46D0, 0x5B474A), (0x5B4120, 0x5B41AD),
    (0x5B41E0, 0x5B42AB), (0x5B7E40, 0x5B8030), (0x62B3B0, 0x62B3D0), (0x62C5C0, 0x62C5FC), (0x5E3C20, 0x5E3C2B), (0x649060, 0x649082),
    (0x6490A0, 0x6490F0), (0x6375C0, 0x6375CD), (0x67F6F0, 0x67F706), (0x448DA0, 0x448DAE), (0x5DF6D0, 0x5DF6EB), (0x86FAB0, 0x86FAD7), THUNKS,
]


def helper_sandbox(image, state):
    def type_record(arena):
        return state['records'][arena.arg(0) & 0xFFFF], 4

    def free(arena):
        return state['free'][arena.arg(0) & 0xFFFF], 0

    def instance(arena):
        return arena.arg(0), 0

    def variable(arena):
        return state['scripts'][arena.arg(0)].get(arena.arg(1), 0), 0

    def category(arena):
        return state['categories'][arena.reg('ecx')], 0

    return Sandbox(image, HELPER_RANGES, stubs={0x43C700: type_record, 0x6242F0: free, 0x6B0740: instance, 0x6B0C90: variable, 0x62B010: category},
                   budget=2_000_000)


def build_world(arena):
    world = arena.object(0x1EAB90)
    arena.write(WORLD_GLOBAL, 'I', world)
    arena.write(0xAA1484, 'I', world)
    arena.write(0xAA131C, 'I', arena.object(4, {0: ('I', world)}))
    return world


def place_staff(arena, state, staff):
    things = []
    for index, (kind, destroyed, category, state_word, energy, (x0, y0, x1, y1)) in enumerate(staff):
        handle = 0x40 + index
        thing = arena.object(0x600, {0: ('H', handle), 2: ('B', kind), 3: ('B', destroyed), 0x1B4: ('i', state_word), 0x238: ('f', energy),
                                     0x24C: ('i', x0), 0x250: ('i', y0), 0x254: ('i', x1), 0x258: ('i', y1)})
        state['categories'][thing] = category
        things.append((handle, thing))
    return things


def place_attractions(arena, state, world, attractions):
    """Attraction things 0x60.. (types 3000..) on the thing list and the object list (world +0x1EAB88, each object's +0x14), newest first."""
    things = []
    for index, item in enumerate(attractions):
        handle, type_id = 0x60 + index, 3000 + index
        state['records'][type_id] = arena.object(0x700, {0x600: ('i', item['kind']), 0x244: ('i', item['infodesk']), 0xCC: ('i', item['photo']),
                                                         0x78: ('i', item['gender'])})
        state['free'][handle] = item['free']
        state['scripts'][index + 1] = {0: item['condition'], 4: item['dead']}
        thing = arena.object(0x140, {0: ('H', handle), 2: ('B', 3), 0x16: ('H', type_id), 0x2C: ('I', index + 1), 0x42: ('H', item['flags']),
                                     0x54: ('f', item['gauge']), 0x64: ('B', item['level']), 0x7C: ('i', item['open'])})
        things.append((handle, thing))
    arena.write(world + 0x1EAB88, 'H', things[0][0] if things else 0)
    for (handle, thing), following in zip(things, things[1:] + [(0, 0)]):
        arena.write(thing + 0x14, 'H', following[0])
    return things


def call_helper(arena, name, arguments, analyser):
    address, count, outs = HELPERS[name]
    if outs == 1:
        out = arena.object(4)
        arena.call(address, (out,), this=analyser)
        return arena.read(out, 'H')
    if outs == 2:
        out, filth = arena.object(4), arena.object(4)
        arena.call(address, (out, filth), this=analyser)
        return arena.read(out, 'H')
    result = arena.call(address, tuple(arguments[:count]), this=analyser).eax
    return struct.unpack('<i', struct.pack('<I', result))[0]


def check_staff(image, test_text):
    state = {'records': {}, 'free': {}, 'scripts': {}, 'categories': {}}
    arena = helper_sandbox(image, state)
    cases = 0
    for row in rows_of(test_text, 'TheStaffStatisticsMatchTheExecutable'):
        name, argument, staff, rest, expected = (value(item) for item in row)
        arena.reset()
        arena.set_fpcw(0x7F)
        state['categories'].clear()
        build_world(arena)
        arena.write(REST_LEVEL, 'i', rest)
        link_things(arena, place_staff(arena, state, parse_staff(staff)))
        check(call_helper(arena, name, (argument,), arena.object(0x40)), expected, f'staff {row}')
        cases += 1
    return cases


def check_attractions(image, test_text):
    names = constants(test_text)
    state = {'records': {}, 'free': {}, 'scripts': {}, 'categories': {}}
    arena = helper_sandbox(image, state)
    cases = 0
    for row in rows_of(test_text, 'TheAttractionStatisticsMatchTheExecutable'):
        name, argument, second, attractions, expected = (value(item, names) for item in row)
        arena.reset()
        arena.set_fpcw(0x7F)
        for table in ('records', 'free', 'scripts'):
            state[table].clear()
        world = build_world(arena)
        link_things(arena, place_attractions(arena, state, world, parse_attractions(attractions)))
        check(call_helper(arena, name, (argument, second), arena.object(0x40)), expected, f'attractions {row}')
        cases += 1
    return cases


def check_staff_room_coverage(image):
    """0x5B7E40 marks the staff rooms' squares and counts the type-0x1E cells whose +0x24 is 0, but its uncovered count never rises
    (it tests a function address at 0x5B7FF2): 0 with no such cell, with such cells far from any room, and with a radius covering them."""
    state = {'records': {}, 'free': {}, 'scripts': {}, 'categories': {}}
    arena = helper_sandbox(image, state)
    cases = 0
    for cells, radius in (((), 10), (((40, 40), (41, 40), (100, 7)), 0), (((40, 40), (41, 40)), 127)):
        arena.reset()
        world = build_world(arena)
        arena.write(0xADE6B4, 'I', world)
        for x, y in cells:
            arena.write(world + 0x460 + 0x48 * (y * 128 + x) + 8, 'i', 0x1E)
        shape = arena.object(8, {0: ('i', 2), 4: ('i', 2)})
        state['records'][3000] = arena.object(0x700, {0x1C: ('I', shape)})
        room = arena.object(0x140, {0: ('H', 0x60), 2: ('B', 3), 5: ('B', 10), 7: ('B', 12), 0x16: ('H', 3000), 0x42: ('H', 2)})
        link_things(arena, [(0x60, room)])
        check(arena.call(0x5B7E40, (radius,), this=arena.object(0x40)).eax, 0, f'staff room coverage over {cells} with radius {radius}')
        cases += 1
    return cases


# ---------------------------------------------------------------- the callbacks over given statistics
ROW_BODIES = {
    0x40B73F: (0x720530, 0x720597), 0x406BAE: (0x7205C0, 0x720627), 0x4016AE: (0x720650, 0x7206B7), 0x4025BD: (0x7206E0, 0x720747), 0x40638E: (0x720770, 0x7207D7),
    0x40B410: (0x7208E0, 0x720937), 0x40A5BF: (0x7209B0, 0x720A07), 0x405858: (0x720A80, 0x720AD7), 0x408729: (0x720B50, 0x720BA7), 0x40B843: (0x720C20, 0x720C77),
    0x40864D: (0x724E20, 0x724E54), 0x4027FC: (0x723810, 0x723883), 0x405786: (0x723470, 0x723510), 0x40CC93: (0x723540, 0x7235FE), 0x40A20E: (0x723630, 0x7236D0),
    0x40A3D0: (0x723700, 0x7237BE), 0x401271: (0x723F20, 0x723F9E), 0x40AFBF: (0x71F780, 0x71F85C), 0x40C716: (0x71F8A0, 0x71F97A), 0x40B4C9: (0x71F9C0, 0x71FA64),
    0x405AF6: (0x71FAA0, 0x71FB42), 0x40BF69: (0x71F710, 0x71F755), 0x40AE70: (0x7227C0, 0x722839), 0x40653C: (0x722860, 0x7228D4), 0x4090CF: (0x722900, 0x722974),
    0x404FD9: (0x7229A0, 0x722A0F), 0x40529F: (0x723FC0, 0x72400F), 0x4027D9: (0x724030, 0x724080), 0x40762B: (0x7240A0, 0x7240F0), 0x40CC20: (0x724110, 0x72415B),
    0x40AE7F: (0x724180, 0x7241CB), 0x40A6AF: (0x7241F0, 0x72423B), 0x40A493: (0x724260, 0x7242CB), 0x406064: (0x7242F0, 0x724356), 0x40C333: (0x724380, 0x7243EB),
    0x4075AE: (0x724410, 0x7244BF), 0x40376F: (0x7244F0, 0x724546), 0x40293C: (0x7245E0, 0x724630), 0x403CEC: (0x7219F0, 0x721A82), 0x4019F1: (0x721AC0, 0x721B1C),
    0x402EF0: (0x721B40, 0x721B8D), 0x40BE6A: (0x724850, 0x724889), 0x40AACE: (0x71C4D0, 0x71C555), 0x40153C: (0x71C930, 0x71C9E5), 0x4061A9: (0x71CA20, 0x71CAAE),
}

# what the callbacks call besides the statistics: the analyser getters, the tool mode and its filter, the park door, __alldiv, the hire pool slot, the toilets'
# average queue 0x5B74F0 (over an empty list), the staff room coverage 0x5B7E40 (run, over an empty list)
CALLBACK_RANGES = [
    (0x64EA90, 0x64EAA4), (0x64EAC0, 0x64EAD4), (0x674280, 0x674286), (0x71C380, 0x71C3B2), (0x64FA30, 0x64FA37), (0x5B1D30, 0x5B1D41), (0x871A30, 0x871AD9),
    (0x630CE0, 0x630D00), (0x5B74F0, 0x5B7587), (0x5B7E40, 0x5B8030), (0x649060, 0x649082), (0x6490A0, 0x6490F0), (0x6375C0, 0x6375CD), (0x67F6F0, 0x67F706),
    THUNKS,
]


def given_of(text):
    given = {}
    for part in filter(None, text.split(';')):
        key, number_text = part.split('=')
        given[key] = number(number_text)
    return given


def check_rows(image, test_text, offsets):
    state = {'given': {}, 'months': 0, 'calls': []}

    def statistic(name):
        address, count, outs = HELPERS[name]

        def stub(arena):
            arguments = tuple(struct.unpack('<i', struct.pack('<I', arena.arg(index)))[0] for index in range(count))
            key = f'{name}({",".join(str(item) for item in arguments)})'
            state['calls'].append(key)
            if key not in state['given']:
                raise AssertionError(f'the native callback asks for {key}, which the row does not give')
            result = state['given'][key]
            if outs:
                out = arena.arg(0)
                arena.write(out, 'H', result)
                if outs == 2:
                    arena.write(arena.arg(1), 'i', 0)
                return out, 4 * outs
            return result, 4 * count
        return stub

    def single(key, pop):
        def stub(arena):
            if key not in state['given']:
                raise AssertionError(f'the native callback asks for {key}, which the row does not give')
            return state['given'][key], pop
        return stub

    def age(arena):
        out = arena.arg(0)
        arena.write(out, 'Q', state['months'] * 0x1792F8648000 + 7)
        return out, 4

    stubs = {address: statistic(name) for name, (address, _, _) in HELPERS.items() if address != 0x5B7E40}
    stubs[0x5B80D0] = single('Litter', 0)
    stubs[0x5B2560] = single('LifetimeVisitors', 0)
    stubs[0x608C70] = age
    arena = Sandbox(image, [*ROW_BODIES.values(), *CALLBACK_RANGES], stubs=stubs, budget=3_000_000)
    cases = 0
    names = constants(test_text)
    for row in rows_of(test_text, 'TheFacilityRowsScoreTheirStatistics'):
        callback, statistics, words, tool, park_open, months, expected, locate, locate_data = (value(item, names) for item in row)
        arena.reset()
        arena.set_fpcw(0x7F)
        world = build_world(arena)
        arena.write(0xADE6B4, 'I', world)
        arena.write(world + 0x1EAB54, 'H', 5)
        arena.write(THINGS + 20 * 5, 'I', arena.object(0x22900))
        arena.write(world + 0x1EAB44, 'i', 0 if park_open else 1)
        arena.write(THING_HEAD, 'I', 0)
        # a few type-0x1E cells for the staff room coverage to count
        for x, y in ((3, 3), (90, 90)):
            arena.write(world + 0x460 + 0x48 * (y * 128 + x) + 8, 'i', 0x1E)
        given = given_of(statistics)
        state.update(given=given, months=months, calls=[])
        for key, number_value in given.items():
            if key.startswith('Max('):
                arena.write(MAX_IN_PARK[int(key[4:-1])], 'i', number_value)
            elif key == 'StaffRoomCapacity':
                arena.write(STAFF_ROOM_CAPACITY, 'i', number_value)
            elif key.startswith('Pool(') and number_value:
                # the candidate in slot 5 of the pool at the world's +32·i: its type +0 and its valid byte +0x11
                slot = world + 32 * 5
                arena.write(slot, 'i', int(key[5:-1]))
                arena.write(slot + 0x11, 'B', 1)
            elif key in ('MostWitheredDyingPlant()', 'FirstDeadPlant()', 'FilthiestToilet()') and number_value:
                arena.write(THINGS + 20 * number_value, 'I', arena.object(0x20, {0x16: ('H', (number_value * 7 + 3) & 0xFFFF)}))
        for offset in range(0x18, 0x900, 4):
            arena.write(SCORER + offset, 'i', 0)
        write_words(arena, offsets, words)
        arena.write(TOOL_MODE, 'I', tool)
        arena.write(SCORER + 4, 'H', 0)
        arena.write(SCORER + 8, 'I', 0)
        score = struct.unpack('<i', struct.pack('<I', arena.call(ROW_BODIES[callback][0], this=SCORER).eax))[0]
        check((score, arena.read(SCORER + 4, 'H'), arena.read(SCORER + 8, 'I')), (expected, locate, locate_data), f'row {row} (asked {state["calls"]})')
        cases += 1
    return cases


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--tests', type=Path, default=Path('source/OpenTPW.Tests/ThemeParkIncAdvisorConditionTests.cs'))
    parser.add_argument('--schema', type=Path, default=Path('content/data/tpi-advisor-schema.toml'))
    args = parser.parse_args()
    print(run(Image.load(executable_path('tpi')), args.tests.read_text(encoding='utf-8'), args.schema))


def run(image, test_text, schema):
    offsets = scorer_offsets(schema)
    staff = check_staff(image, test_text)
    attractions = check_attractions(image, test_text)
    coverage = check_staff_room_coverage(image)
    rows = check_rows(image, test_text, offsets)
    return f'{staff} staff statistics, {attractions} attraction statistics, {coverage} staff room coverages and {rows} P6 callback rows match'


if __name__ == '__main__':
    main()
