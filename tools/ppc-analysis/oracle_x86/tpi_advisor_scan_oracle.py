#!/usr/bin/env python3
"""Verify TPI's advisor condition scan (P3) against the executable.

The descriptor initializer 0x729530 fills the real table in the sandbox; then:
- the gate lists 0x73D290 and the row gates 0x73D480 against the lists in ThemeParkIncAdvisorScan.cs;
- the gate check 0x73D310 at both boundaries (minutes against MinTimeUntilFirstMessage, the timer's age against
  MinTimeForMessage);
- the scan 0x71C0B0 walking the real table with synthetic callbacks and a synthetic acceptance: one kind-0 row
  per call, kind-1 rows passed, the wrap at the terminator, the best accepted score and the /3 rule by group;
- the pricing chance 0x725090 and the twenty pricing callbacks with a scripted world generator (the draw count
  of each evaluation);
- the price finders 0x5B9B70 and 0x5B9F10 over a synthetic object list with history rings;
- the money callbacks 0x71FEF0..0x720210 over a synthetic bank;
- the stranded scan 0x5B7860 behind 0x722A90 and 0x7264D0 over a synthetic thing list and map (the stamp
  counter's increments);
- the full update 0x718190 of one winning pricing row: its draws at the scan, the second score, the record's score
  and the playback's score;
- the caption tag records the P3 and P6 rows' responses use, against ThemeParkIncAdviceResponse.cs;
- the P6 rows and the analyser's statistics they call (tpi_advisor_conditions_oracle.py).
Each expected value is a DataRow of source/OpenTPW.Tests/ThemeParkIncAdvisorScanTests.cs, which the managed tests
replay. The game is never launched; nothing is written.
"""
import argparse
import re
import struct
from pathlib import Path

import tpi_advisor_conditions_oracle
from x86_harness import Image, Sandbox, executable_path, x86

SCORER = 0xC65220
TABLE = 0x9DE020
ROW = 56
WORLD_GLOBAL = 0xADE6B0
WORLD_CLOCK = 0x1EAB40
FIRST_HOUR = 0xBFCC4C
TIMERS = 0xBF8CEC
MODE = 0xC65B80
GAME_OBJECT = 0xA6E158
CUTSCENE = 0xA9D230
THINGS = 0xAA18B0
THING_HEAD = 0xAA116C
COUNTER = 0xA9D2E8
TOOL_MODE = 0xB20024
CAREER_GLOBAL = 0xBFC484
HISTORY = 0x14F0


def check(actual, expected, label):
    if actual != expected:
        raise AssertionError(f'{label}: expected {expected!r}, got {actual!r}')


def rows_of(text, method):
    # one white-space run after each row (two would let the regex split the same run in many ways and backtrack exponentially on a failed match)
    match = re.search(r'((?:\[DataRow\([^\r\n]*\)\]\s*)+)public void ' + method + r'\(', text)
    if match is None:
        raise AssertionError(f'{method} has no DataRows')
    return [split(row) for row in re.findall(r'\[DataRow\(([^\r\n]*)\)\]', match.group(1))]


def split(text):
    parts, depth, current, quoted = [], 0, '', False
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


def value(text):
    text = text.strip()
    if text.startswith('"'):
        return text.strip('"')
    if text in ('true', 'false'):
        return text == 'true'
    text = text.rstrip('uU').rstrip('f')
    if text.startswith('0x') or text.startswith('-0x'):
        return int(text, 16)
    return float(text) if '.' in text else int(text)


def f32(number):
    return struct.unpack('<I', struct.pack('<f', number))[0]


def thunk_target(image, address):
    raw = bytes(image.data[address - image.base:address - image.base + 5])
    return address + 5 + struct.unpack_from('<i', raw, 1)[0] if raw[0] == 0xE9 else address


def native_rows(arena):
    count = arena.read(0x9E7198, 'I')
    return [struct.unpack('<14i', bytes(arena.uc.mem_read(TABLE + ROW * index, ROW))) for index in range(count)]


# ---------------------------------------------------------------- the gate lists and the row gates
def check_gates(image, scan_source, test_text):
    arena = Sandbox(image, [(0x729530, 0x7392B1), (0x73D290, 0x73D2ED), (0x73D480, 0x73D4CE), (0x73D310, 0x73D3BA),
                            (0x6508C0, 0x6508D1), (0x720E20, 0x720E4E), (0x448EA0, 0x448EB6),
                            *((address, address + 5) for address in (0x40C18F, 0x407257, 0x40AC27, 0x404872))], budget=400_000)
    arena.call(0x729530)
    arena.call(0x73D290)
    lists = []
    for gate in range(6):
        pointer, ids = arena.read(0xBF8CE8 + 8 * gate, 'I'), []
        while (item := arena.read(pointer, 'I')) != 0:
            ids.append(item)
            pointer += 4
        lists.append(ids)
        check(arena.read(TIMERS + 8 * gate, 'I'), 0, f'gate {gate} timer starts at 0')
    source = re.search(r'Lists =\s*\{(.*?)\};', scan_source, re.S).group(1)
    managed = [[int(item, 16) for item in re.findall(r'0x[0-9A-F]+', line)] for line in re.findall(r'new\[\] \{([^}]*)\}', source)]
    check(managed, lists, 'gate lists')
    arena.call(0x73D480, (TABLE,))
    rows = native_rows(arena)
    for index, row in enumerate(rows[:-1]):
        expected = next((gate for gate, ids in enumerate(lists) if row[1] in ids), -1)
        check(row[13], expected, f'row {index} gate')
    cases = 0
    # the gate check at its boundaries
    arena.write(0xC64DC7, 'B', 1)
    world = arena.object(4)
    arena.write(WORLD_GLOBAL, 'I', world - WORLD_CLOCK)
    descriptor = arena.object(ROW)
    for row in rows_of(test_text, 'TheGateCheckAllowsUntilTheFirstMinutesThenSkipsAnOldTimer'):
        gate, counter, word, timer, minimum_for, minimum_first, skips = (value(item) for item in row)
        arena.write(descriptor + 0x34, 'i', gate)
        arena.write(FIRST_HOUR, 'I', counter & 0xFFFFFFFF)
        arena.write(world, 'I', word & 0xFFFFFFFF)
        if gate >= 0:
            arena.write(TIMERS + 8 * gate, 'I', timer & 0xFFFFFFFF)
            arena.write(SCORER + 0x120 + 8 * gate, 'i', minimum_for)
            arena.write(SCORER + 0x124 + 8 * gate, 'i', minimum_first)
        arena.executed = 0
        check(arena.call(0x73D310, (descriptor,)).eax & 0xFF, int(skips), f'gate check {row}')
        cases += 1
    return lists, cases


# ---------------------------------------------------------------- the scan's walk
def synthetic_score(row_index):
    """The callbacks' stand-in score of a row: a fixed hash of its index, -100 to 299."""
    return ((row_index * 2654435761) & 0xFFFFFFFF) % 400 - 100


def check_scan(image, test_text):
    calls = []
    holder = {}

    def callback(arena):
        cursor = arena.read(SCORER, 'I')
        calls.append(cursor)
        return holder['score'](cursor) & 0xFFFFFFFF, 0

    def accept(arena):
        return int(holder['accept'](arena.arg(0))), 8

    arena = Sandbox(image, [(0x729530, 0x7392B1), (0x71C0B0, 0x71C27A), (0x71BDC0, 0x71BFA4), (0x73D310, 0x73D3BA), (0x6508C0, 0x6508D1),
                            (0x720E20, 0x720E4E), (0x448EA0, 0x448EB6), (0x5BEEA0, 0x5BEEE4), (0x5D0770, 0x5D0810),
                            *((address, address + 5) for address in (0x408F7B, 0x406CF8, 0x40C18F, 0x407257, 0x40AC27, 0x404872, 0x404B51,
                                                                     0x40BD57, 0x408413, 0x40371A, 0x40B7E9)),
                            (0x64ED60, 0x64ED74), (0x64E9D0, 0x64E9E4), (0x73D290, 0x73D2ED), (0x73D480, 0x73D4CE)],
                    stubs={0x4077F2: lambda _: (holder['advisor'], 0), 0x40489A: accept}, budget=2_000_000)
    arena.call(0x729530)
    # the gate lists and the rows' gates, as the scorer's constructor leaves them
    arena.call(0x73D290)
    arena.executed = 0
    arena.call(0x73D480, (TABLE,))
    rows = native_rows(arena)
    for row in rows[:-1]:
        if row[0] == 0:
            arena.stubs[row[4] & 0xFFFFFFFF] = callback
    world = arena.object(0x1EAB90)
    arena.write(WORLD_GLOBAL, 'I', world)
    arena.write(0xAA131C, 'I', arena.object(4, {0: ('I', world)}))
    arena.write(0xAA1484, 'I', world)
    arena.write(0xC64DC7, 'B', 1)  # the scorer is constructed
    arena.write(0xC64DB5, 'B', 1)  # the game object 0xC65B80 is constructed
    advisor = arena.object(0x118)
    holder['advisor'] = advisor
    # 0x64E9D0 and 0x64ED60 read handles at +0x1EAB72 / +0x1EAB.. of the world; both resolve to the stubbed advisor
    for gate in range(6):
        arena.write(SCORER + 0x124 + 8 * gate, 'i', 30)
    first = {}
    for row in rows[:-1]:
        first.setdefault(row[1], row)
    cases = 0
    for row in rows_of(test_text, 'TheScanEvaluatesOneScanRowPerCall'):
        start, count, mode, panel, refuse, end, best = (value(item) for item in row)
        holder['score'] = synthetic_score
        holder['accept'] = lambda message: refuse == 0 or message % refuse != 0
        arena.write(SCORER, 'I', start)
        arena.write(MODE, 'I', mode)
        arena.write(advisor + 0xDC, 'B', int(panel))
        calls.clear()
        arena.executed = 0
        result = arena.call(0x71C0B0, (count,), this=SCORER).eax
        check((arena.read(SCORER, 'I'), result), (end, best), f'scan {row}')
        check(len(calls) <= count, True, f'scan {row}: at most one callback per counted row')
        cases += 1
    for row in rows_of(test_text, 'TheDivisionByThreeSparesGroupOne'):
        start, score_a, score_b, panel, best = (value(item) for item in row)
        scan_rows = [index for index in range(start, len(rows) - 1) if rows[index][0] == 0][:2]
        scores = {scan_rows[0]: score_a, scan_rows[1]: score_b}
        holder['score'] = lambda cursor: scores[cursor]
        holder['accept'] = lambda message: True
        arena.write(SCORER, 'I', start)
        arena.write(MODE, 'I', 0)
        arena.write(advisor + 0xDC, 'B', int(panel))
        arena.executed = 0
        check(arena.call(0x71C0B0, (2,), this=SCORER).eax, best, f'/3 {row} (groups {first[rows[scan_rows[0]][1]][2]}, {first[rows[scan_rows[1]][1]][2]})')
        cases += 1
    return cases


# ---------------------------------------------------------------- the pricing chance and callbacks
PRICING = (0x725170, 0x725210, 0x7252B0, 0x725350, 0x7253F0, 0x725490, 0x725530, 0x7255D0, 0x725670, 0x725710, 0x7257D0, 0x7258A0, 0x725960,
           0x725A30, 0x725AF0, 0x725BC0, 0x725C80, 0x725D50, 0x725E10, 0x725ED0)


def pricing_sandbox(image, state):
    def open_(_):
        return int(state['open']), 0

    def draw(_):
        state['draws'] += 1
        return state['draw'], 0

    def age(arena):
        out = arena.arg(0)
        time = state['months'] * 0x1792F8648000 + state['extra']
        arena.write(out, 'Q', time)
        return out, 4

    def finder(arena):
        state['finder'].append(arena.arg(0))
        return state['result'], 4

    arena = Sandbox(image, [(0x725090, 0x725133), *((entry, entry + 0x9A) for entry in PRICING), (0x71C380, 0x71C3B2), (0x674280, 0x674286),
                            (0x871A30, 0x871AD9), (0x64EAC0, 0x64EAD4),
                            (0x64EA90, 0x64EAA4), *((address, address + 5) for address in (0x4093C2, 0x40A501, 0x404A70, 0x40144C, 0x408BD4))],
                    stubs={0x403594: open_, 0x40A92F: draw, 0x4075FE: age, 0x401DE8: finder, 0x403404: finder}, budget=20_000)
    world = arena.object(0x1EAB90)
    arena.write(0xAA1484, 'I', world)
    arena.write(0xAA131C, 'I', arena.object(4, {0: ('I', world)}))
    return arena


def check_pricing(image, test_text):
    state = {'open': True, 'draw': 0, 'draws': 0, 'months': 0, 'extra': 0, 'result': 0, 'finder': []}
    arena = pricing_sandbox(image, state)
    cases = 0
    for row in rows_of(test_text, 'ThePricingChanceDrawsOnlyWhileTheParkIsOpen'):
        index, park_open, draw, months, chance, minimum, expected, draws = (value(item) for item in row)
        state.update({'open': park_open, 'draw': draw & 0xFFFFFFFF, 'draws': 0, 'months': months, 'extra': 0x1792F8647FFF})
        if index >= 0:
            arena.write(SCORER + 0x168 + 24 * index, 'i', chance)
            arena.write(SCORER + 0x164 + 24 * index, 'i', minimum)
        else:
            arena.write(SCORER + 0x1EC, 'i', chance)
            arena.write(SCORER + 0x1E8, 'i', minimum)
        arena.executed = 0
        check((arena.call(0x725090, (index & 0xFFFFFFFF,), this=SCORER).eax & 0xFF, state['draws']), (int(expected), draws), f'pricing chance {row}')
        cases += 1
    thing = arena.object(0x20, {0x16: ('H', 1234)})
    arena.write(THINGS + 20 * 0x2A, 'I', thing)
    for row in rows_of(test_text, 'ThePricingRowsScoreTheFindersResult'):
        callback, filtered_on, tool, result, lots, expected, locate, locate_data, draws = (value(item) for item in row)
        entry = thunk_target(image, callback)
        state.update({'open': True, 'draw': 0, 'draws': 0, 'months': 100, 'extra': 0, 'result': result & 0xFFFFFFFF, 'finder': []})
        arena.write(SCORER + 0x28, 'i', int(filtered_on))
        arena.write(TOOL_MODE, 'I', tool)
        arena.write(SCORER + 0x1F0, 'i', lots)
        for offset in range(0x154, 0x1F0, 4):
            arena.write(SCORER + offset, 'I', 0)
        for index in range(6):
            arena.write(SCORER + 0x168 + 24 * index, 'i', 100)
            arena.write(SCORER + 0x164 + 24 * index, 'i', 0)
            for word in (0x15C, 0x160):
                arena.write(SCORER + word + 24 * index, 'i', 1000 + 24 * index + word)
        arena.write(SCORER + 4, 'H', 0)
        arena.write(SCORER + 8, 'I', 0)
        arena.executed = 0
        score = arena.call(entry, this=SCORER).eax
        check((score, arena.read(SCORER + 4, 'H'), arena.read(SCORER + 8, 'I'), state['draws']), (expected, locate, locate_data, draws), f'pricing row {row}')
        cases += 1
    return cases


# ---------------------------------------------------------------- the price finders
def parse_objects(text):
    objects = []
    for part in filter(None, text.split(';')):
        kind, photo, relief, special, activated, history, days, customers, walkaways, complaints = (int(item) for item in part.split(','))
        objects.append((kind, photo, relief, special, activated, history, days, customers, walkaways, complaints))
    return objects


def write_ring(arena, base, per_day, days):
    """A 30-entry ring holding `days` closed days of `per_day` (the newest last written), as the daily roll 0x5DF19F leaves it."""
    head = -1
    full = 0
    for _ in range(days):
        head += 1
        if head >= 30:
            head, full = 0, 1
        arena.write(base + 4 + 4 * head, 'I', per_day)
    arena.write(base + 0x7C, 'i', head)
    arena.write(base + 0x80, 'i', 30)
    arena.write(base + 0x84, 'B', full)


def check_finders(image, test_text):
    records = {}

    def info(arena):
        return records[arena.arg(0) & 0xFFFF], 4

    arena = Sandbox(image, [(0x5B9B70, 0x5B9E2A), (0x5B9F10, 0x5BA1D6), (0x5E81D0, 0x5E81F2), (0x5E8210, 0x5E8217), (0x5E9A40, 0x5E9AE8),
                            (0x5E9C00, 0x5E9CA8), (0x57A230, 0x57A27C), (0x86FAB0, 0x86FAD7),
                            *((address, address + 5) for address in (0x4048A9, 0x40608C, 0x401113, 0x4098B8, 0x409E12))],
                    stubs={0x40C1D0: info, 0x86F844: lambda _: (0, 0)}, budget=200_000)
    cases = 0
    for row in rows_of(test_text, 'TheFindersCountTheShareOfComplainingVisitors'):
        category, cheap, threshold, text, expected = (value(item) for item in row)
        arena.reset()
        arena.set_fpcw(0x7F)
        records.clear()
        world = arena.object(0x1EAB90)
        arena.write(WORLD_GLOBAL, 'I', world)
        arena.write(0xC64F09, 'B', 1)
        arena.write(SCORER + (0x158 if cheap else 0x154) + 24 * category, 'I', f32(threshold))
        handles = []
        for number, (kind, photo, relief, special, activated, history, days, customers, walkaways, complaints) in enumerate(parse_objects(text)):
            handle = 10 + number
            type_id = 2000 + number
            records[type_id] = arena.object(0x700, {0x600: ('i', kind), 0xCC: ('i', photo), 0x5C: ('i', special)})
            thing = arena.object(0x140, {0x16: ('H', type_id), 0x42: ('H', relief), 0x12C: ('B', activated)})
            if history:
                block = arena.object(0x14C8)
                arena.write(thing + 0x130, 'I', block)
                write_ring(arena, block + 0x110, customers, days)
                write_ring(arena, block + 0x198, walkaways, days)
                write_ring(arena, block + (0x5D8 if cheap else 0x660), complaints, days)
            arena.write(THINGS + 20 * handle, 'I', thing)
            handles.append((handle, thing))
        # the list from the world's +0x1EAB88 through each object's +0x14, in the given order
        arena.write(world + 0x1EAB88, 'H', handles[0][0] if handles else 0)
        for (handle, thing), following in zip(handles, handles[1:] + [(0, 0)]):
            arena.write(thing + 0x14, 'H', following[0])
        result = arena.call(0x5B9F10 if cheap else 0x5B9B70, (category,), this=world).eax
        check(result, expected & 0xFFFFFFFF, f'finder {row}')
        cases += 1
    return cases


# ---------------------------------------------------------------- the money callbacks
MONEY = {0x4088D2: 0x71FEF0, 0x404AE8: 0x71FF70, 0x404CE1: 0x720080, 0x40C38D: 0x7200D0, 0x407D60: 0x720170, 0x40686B: 0x720210}


def check_money(image, test_text):
    state = {'worth': 0, 'months': 0}

    def worth(arena):
        return state['worth'], 4

    def red(arena):
        out = arena.arg(0)
        arena.write(out, 'Q', state['months'] * 0x1792F8648000 + 7)
        return out, 4

    arena = Sandbox(image, [(0x71FEF0, 0x720290), (0x5C0740, 0x5C0744), (0x5C0EB0, 0x5C0EC7), (0x5C10A0, 0x5C10DF),
                            (0x5C0EE0, 0x5C0F82), (0x5C1230, 0x5C1252), (0x5C1270, 0x5C12B2), (0x5C1300, 0x5C132D), (0x674280, 0x674286),
                            (0x64EBB0, 0x64EBC4), (0x64EBE0, 0x64EBF4), (0x64EAC0, 0x64EAD4), (0x871A30, 0x871AD9), (0x86FAB0, 0x86FAD7),
                            *((address, address + 5) for address in (0x409A4D, 0x402AF9, 0x405542, 0x402928, 0x40BC4E, 0x408FCB, 0x4074AA, 0x404A70,
                                                                     0x40222F, 0x40AE2A, 0x40144C))],
                    stubs={0x404F34: worth, 0x40A2F9: red}, budget=50_000)
    cases = 0
    for row in rows_of(test_text, 'TheMoneyRowsReadTheBank'):
        callback, balance, loans, worth_value, months, tool, expected = (value(item) for item in row)
        arena.reset()
        arena.set_fpcw(0x7F)
        world = arena.object(0x1EAB90)
        arena.write(WORLD_GLOBAL, 'I', world)
        arena.write(0xAA1484, 'I', world)
        arena.write(0xAA131C, 'I', arena.object(4, {0: ('I', world)}))
        bank = arena.object(0x140)
        arena.write(world + 0x1EAB5A, 'H', 9)
        arena.write(THINGS + 20 * 9, 'I', bank)
        arena.write(bank + 0x14, 'i', balance)
        # loans: "amount:term:instalment:bought:repaid" per record
        for index, record in enumerate(filter(None, loans.split(';'))):
            amount, term, instalment, bought, repaid = (int(item) for item in record.split(':'))
            base = bank + 0x20 + 32 * index
            for offset, word in ((0, amount), (8, term), (0xC, instalment), (0x10, bought), (0x14, repaid)):
                arena.write(base + offset, 'i', word)
        state['worth'], state['months'] = worth_value, months
        arena.write(TOOL_MODE, 'I', tool)
        for offset, word in ((0x28, 1), (0x4A4, 200000), (0x4A8, 40), (0x4AC, f32(1.2)), (0x4B0, 90), (0x4B4, 70), (0x4B8, 75), (0x4BC, 50), (0x4C0, 110)):
            arena.write(SCORER + offset, 'I', word)
        check(arena.call(MONEY[callback], this=SCORER).eax, expected & 0xFFFFFFFF, f'money {row}')
        cases += 1
    return cases


# ---------------------------------------------------------------- the stranded scan
def check_stranded(image, test_text):
    arena = Sandbox(image, [(0x722A90, 0x722AED), (0x7264D0, 0x7264FF), (0x5B7860, 0x5B79BE), (0x60BA30, 0x60BA65), (0x5D81F0, 0x5D8200),
                            (0x649060, 0x649080), (0x6490A0, 0x6490F8), (0x6375C0, 0x6375CD), (0x4F93E0, 0x4F9404), (0x67F5B0, 0x67F5BC),
                            (0x65CC40, 0x65CC44), (0x5D92E0, 0x5D940B), (0x5D9530, 0x5D9543), (0x5D91B0, 0x5D9269), (0x5D92A0, 0x5D92D0),
                            (0x5D7260, 0x5D7288), (0x67F620, 0x67F62C), (0x5D9560, 0x5D95AD), (0x5DF6D0, 0x5DF6EB), (0x64EAC0, 0x64EAD4),
                            (0x71B4F0, 0x71B506), (0x42A3B0, 0x42A41D), (0x64EA00, 0x64EA14),
                            *((entry, entry + 0x30) for entry in (0x5D95D0, 0x5D9630, 0x5D9690, 0x5D96F0, 0x5D9750, 0x5D97B0, 0x5D9810, 0x5D9870)),
                            *((address, address + 5) for address in (0x408445, 0x4074E1, 0x401938, 0x401F37, 0x406F6E, 0x4080E9, 0x407C2A,
                                                                     0x40609B, 0x408779, 0x406E15, 0x407D5B, 0x406CFD, 0x4022F2, 0x4062DF,
                                                                     0x40C04F, 0x4087E7, 0x407B67, 0x40144C, 0x40B23A, 0x406753, 0x4077F2, 0x40B528))],
                    stubs={0x86FA6D: lambda _: (0, 0), 0x40C1D0: lambda arena: (stranded_records[arena.arg(0) & 0xFFFF], 4)},
                    budget=500_000)
    cases = 0
    for row in rows_of(test_text, 'TheStrandedScanRaisesTheCounterOncePerPersonExamined'):
        things, link, kind, counter, plays, callback, expected, raised, cleared = (value(item) for item in row)
        arena.reset()
        for entry in (0x5D95D0, 0x5D9630, 0x5D9690, 0x5D96F0, 0x5D9750, 0x5D97B0, 0x5D9810, 0x5D9870):
            arena.call(entry)
        world = arena.object(0x1EAB90)
        arena.write(WORLD_GLOBAL, 'I', world)
        arena.write(0xAA1484, 'I', world)
        career = arena.object(0x4740)
        arena.write(CAREER_GLOBAL, 'I', career)
        arena.write(career + HISTORY + 20 * 0x18E + 0x10, 'i', plays)
        arena.write(world + 0x1EAB72, 'H', 3)
        arena.write(THINGS + 20 * 3, 'I', arena.object(0x118))
        arena.write(COUNTER, 'I', counter & 0xFFFFFFFF)
        arena.write(SCORER + 0x73C, 'i', 87)
        # the map: the path cells one step from the exit (6, 5) in each of the eight directions, each with the row's link byte; the exit owned by (9, 9), whose chain holds the ride thing 0x30
        def record(x, y):
            return world + 0x418 + 72 * (y * 128 + x + 1)
        paths = ((5, 5), (6, 6), (5, 6), (5, 4), (6, 4), (7, 4), (7, 5), (7, 6))
        for x, y in ((6, 5), (9, 9), (4, 5), (4, 4), (4, 6), *paths):
            arena.write(record(x, y), 'H', y * 128 + x + 1)
        for x, y in paths:
            arena.write(record(x, y) + 8, 'I', 1)
            arena.write(record(x, y) + 0xD, 'B', link)
        arena.write(record(6, 5) + 8, 'I', 0xA)
        arena.write(record(6, 5) + 0x10, 'H', 9 * 128 + 9 + 1)
        ride = arena.object(0x140, {2: ('B', 3), 0x16: ('H', 4321)})
        arena.write(THINGS + 20 * 0x30, 'I', ride)
        arena.write(record(9, 9) + 0x28, 'H', 0x30)
        stranded_records[4321] = arena.object(0x700, {0x600: ('i', kind)})
        # the thing list: "class:mark:x:y" newest first, handles 0x40 on
        slots = []
        marks = []
        for number, part in enumerate(filter(None, things.split(';'))):
            klass, mark, x, y = (int(item) for item in part.split(':'))
            handle = 0x40 + number
            thing = arena.object(0x200, {0: ('H', handle), 2: ('B', klass), 5: ('B', x), 7: ('B', y), 0x1B0: ('I', mark)})
            entry = THINGS + 20 * handle
            arena.write(entry, 'I', thing)
            arena.write(entry + 4, 'H', handle)
            slots.append(entry)
            marks.append(thing + 0x1B0)
        for entry, older in zip(slots, slots[1:] + [0]):
            arena.write(entry + 8, 'I', older)
        arena.write(THING_HEAD, 'I', slots[0] if slots else 0)
        arena.write(SCORER + 4, 'H', 0)
        arena.write(SCORER + 8, 'I', 0)
        score = arena.call(thunk_target(image, callback), this=SCORER).eax
        clears = sum(1 for address in marks if arena.read(address, 'I') == 0) - sum(1 for part in filter(None, things.split(';')) if int(part.split(':')[1]) == 0)
        check((score, arena.read(SCORER + 4, 'H'), (arena.read(COUNTER, 'I') - counter) & 0xFFFFFFFF, clears), (expected, 0x30 if expected else 0, raised, cleared),
              f'stranded {row}')
        cases += 1
    return cases


stranded_records = {}


# ---------------------------------------------------------------- the caption tag records
def check_tags(image, response_source):
    known = re.search(r'ThemeParkIncAdviceTag\[\] Known =\s*\{(.*?)\};', response_source, re.S).group(1)
    rows = [tuple(int(item, 0) for item in match.split(',')) for match in re.findall(r'new\(\s*([^)]*)\)', known)]
    for tag, kind, body, goto, expiry, formatter, sender, subject, category in rows:
        words = struct.unpack('<10i', bytes(image.data[0x9D3480 + 40 * tag - image.base:0x9D3480 + 40 * tag + 40 - image.base]))
        check(words, (tag, kind, body, goto, 0, expiry, formatter, sender, subject, category), f'tag {tag:#x} record')
    return len(rows)

# ---------------------------------------------------------------- one winning pricing row through the update
def check_update_chain(image):
    """The update 0x718190 with the cursor on the 0x15E row and the finder naming one object: the scan, the intake's second score, the record's
    score and the playback's score each draw once (AWinningPricingRowDrawsAtEachOfItsFourEvaluations)."""
    state = {'draws': 0, 'result': 0, 'speech': [], 'points': []}
    # the return addresses of the four evaluations: the scan's callback (0x71C16A), the intake's 0x71B7E0 (0x7182B5), the record's (0x71A991) and the playback's 0x71B870 (0x71AA92)
    points = {0x71C16A: 'scan', 0x7182B5: 'intake', 0x71A991: 'record', 0x71AA92: 'playback'}

    def draw(arena):
        state['draws'] += 1
        esp = arena.reg('esp')
        state['points'].append(next((points[word] for word in (arena.read(esp + offset, 'I') for offset in range(0, 0x400, 4)) if word in points), '?'))
        return 0, 0

    def age(arena):
        out = arena.arg(0)
        arena.write(out, 'Q', 100 * 0x1792F8648000)
        return out, 4

    def speech(arena):
        state['speech'].append(arena.arg(0))
        return 2_750, 0

    holder = {}
    arena = Sandbox(image, [
        (0x729530, 0x7392B1), (0x718190, 0x718628), (0x71C0B0, 0x71C27A), (0x71B7E0, 0x71B84F), (0x71A930, 0x71A9B1), (0x718820, 0x71893E),
        (0x718B40, 0x718DB2), (0x718E90, 0x718F4E), (0x718F80, 0x719058), (0x71A9F0, 0x71AC6F), (0x71B870, 0x71B90E), (0x71B940, 0x71BA17),
        (0x71BA40, 0x71BA97), (0x71BAC0, 0x71BD9B), (0x71C030, 0x71C08D), (0x71B770, 0x71B7B6), (0x71BDC0, 0x71BFA4), (0x73D310, 0x73D3BA),
        (0x73D3F0, 0x73D416), (0x6508C0, 0x6508D1), (0x720E20, 0x720E4E), (0x448EA0, 0x448EB6), (0x448DA0, 0x448DAE), (0x448E50, 0x448E56),
        (0x42A3B0, 0x42A41D), (0x5BEEA0, 0x5BEEE4), (0x5D0770, 0x5D0810), (0x5D0820, 0x5D082C), (0x501440, 0x50144E), (0x4313D0, 0x4313DD),
        (0x725170, 0x7251EA), (0x725090, 0x725133), (0x71C380, 0x71C3B2), (0x674280, 0x674286), (0x871A30, 0x871AD9), (0x64EAC0, 0x64EAD4),
        (0x64EA90, 0x64EAA4), (0x64ED60, 0x64ED74), (0x64E9D0, 0x64E9E4),
        (0x73D290, 0x73D2ED), (0x73D480, 0x73D4CE),
        *((address, address + 5) for address in (
            0x40C25C, 0x40AC2C, 0x40A592, 0x40A600, 0x40489A, 0x408F7B, 0x406CF8, 0x40C18F, 0x407257, 0x40AC27, 0x404872, 0x404B51, 0x40BD57,
            0x408413, 0x40371A, 0x406A14, 0x407CBB, 0x4049BC, 0x40B285, 0x401D52, 0x405E98, 0x402BB2, 0x40BCDF, 0x40AE2F, 0x40B6A9, 0x40367A,
            0x40B528, 0x40BB68, 0x404764, 0x40C789, 0x4048EA, 0x403BD4, 0x406483, 0x40B618, 0x402F13, 0x40C1F3, 0x403517, 0x4093C2, 0x40A501,
            0x404A70, 0x40144C, 0x408BD4)),
    ], stubs={
        0x40C211: lambda _: (5_000, 0),  # the presentation clock, past the window
        0x408477: speech,  # the speech 0x716230 (P2's), its duration
        0x4036E3: lambda _: (0x97, 0),  # the response's tag 0x716D10 (cdecl): none, so no broadcast
        0x403594: lambda _: (1, 0),  # the park open
        0x40A92F: draw,
        0x4075FE: age,
        0x401DE8: lambda _: (state['result'], 4),  # the too-expensive finder 0x5B9B70
        0x4077F2: lambda _: (holder['advisor'], 0),  # 0x64EA00: the world's advisor thing
        0x40B7E9: lambda _: (holder['advisor'], 0),  # 0x64E9D0: the same
    }, budget=2_000_000)
    arena.call(0x729530)
    # the gate lists (a static initialiser) and the rows' gates, which the scorer's constructor writes (0x71B711)
    arena.call(0x73D290)
    arena.executed = 0
    arena.call(0x73D480, (TABLE,))
    rows = native_rows(arena)
    row = next(index for index, item in enumerate(rows) if item[0] == 0 and item[1] == 0x15E)
    world = arena.object(0x1EAB90)
    arena.write(WORLD_GLOBAL, 'I', world)
    arena.write(world + WORLD_CLOCK, 'I', 400)
    arena.write(0xAA1484, 'I', world)
    arena.write(0xAA131C, 'I', arena.object(4, {0: ('I', world)}))
    career = arena.object(0x4740)
    arena.write(CAREER_GLOBAL, 'I', career)
    for message in range(0x285):
        arena.write(career + HISTORY + 20 * message + 4, 'i', -1)
    arena.write(0xC64DC7, 'B', 1)
    arena.write(0xC64DB5, 'B', 1)
    arena.write(0x9DDBEC, 'I', 0x285)
    arena.write(0xA10219, 'B', 1)
    for offset, word in ((0x20, 10), (0x28, 1), (0x168, 100), (0x164, 0), (0x15C, 150)):
        arena.write(SCORER + offset, 'i', word)
    for gate in range(6):
        arena.write(SCORER + 0x124 + 8 * gate, 'i', 30)
    thing = arena.object(0x20, {0x16: ('H', 1234)})
    arena.write(THINGS + 20 * 0x2A, 'I', thing)
    cases = 0
    for result, draws, played in ((0x00C0402A, 4, 1), (0x00C00000, 1, 0)):
        advisor = arena.object(0x118)
        holder['advisor'] = advisor
        for slot in range(8):
            arena.write(advisor + 0x1C + 24 * slot + 8, 'i', -1)
        arena.write(SCORER, 'I', row)
        arena.write(TIMERS + 8 * 5, 'I', 0)
        arena.write(career + HISTORY + 20 * 0x15E + 8, 'B', 0)
        state.update({'draws': 0, 'result': result, 'speech': [], 'points': []})
        arena.executed = 0
        arena.call(0x718190, this=advisor)
        check(state['draws'], draws, f'draws of one update with finder result {result:#x}')
        check(state['points'], ['scan', 'intake', 'record', 'playback'][:draws], 'the evaluation each draw belongs to')
        check(arena.read(SCORER, 'I'), row + 1, 'the cursor moved on by one scan row')
        check(arena.read(career + HISTORY + 20 * 0x15E + 8, 'B'), played, '0x15E played')
        if played:
            check(state['speech'], [rows[row][9]], 'the speech of its first response')
            check(arena.read(TIMERS + 8 * 5, 'I'), 400, 'gate 5 reset to the world word')
        cases += 1
    return cases


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--tests', type=Path, default=Path('source/OpenTPW.Tests/ThemeParkIncAdvisorScanTests.cs'))
    parser.add_argument('--scan', type=Path, default=Path('source/OpenTPW/Economy/ThemeParkIncAdvisorScan.cs'))
    parser.add_argument('--responses', type=Path, default=Path('source/OpenTPW/Economy/ThemeParkIncAdviceResponse.cs'))
    parser.add_argument('--conditions', type=Path, default=Path('source/OpenTPW.Tests/ThemeParkIncAdvisorConditionTests.cs'))
    parser.add_argument('--schema', type=Path, default=Path('content/data/tpi-advisor-schema.toml'))
    args = parser.parse_args()
    image = Image.load(executable_path('tpi'))
    test_text = args.tests.read_text(encoding='utf-8')
    _, gates = check_gates(image, args.scan.read_text(encoding='utf-8'), test_text)
    scans = check_scan(image, test_text)
    pricing = check_pricing(image, test_text)
    finders = check_finders(image, test_text)
    money = check_money(image, test_text)
    stranded = check_stranded(image, test_text)
    chain = check_update_chain(image)
    tags = check_tags(image, args.responses.read_text(encoding='utf-8'))
    print(f'6 gate lists and 664 row gates, {gates} gate checks, {scans} scans, {pricing} pricing cases, {finders} finder cases, {money} money cases, '
          f'{stranded} stranded scans, {chain} update chains and {tags} tag records match')
    # the P6 rows and their statistics (tpi_advisor_conditions_oracle.py)
    print(tpi_advisor_conditions_oracle.run(image, args.conditions.read_text(encoding='utf-8'), args.schema))


if __name__ == '__main__':
    main()
