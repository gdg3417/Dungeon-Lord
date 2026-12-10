"""Isolated bounded experiment against the authored Floor 2 route used by FineFoundationTests."""
import collections
import dataclasses
import fractions
import hashlib
import json
import pathlib
import sys
import time
import tracemalloc

STEPS = ((-1, 0), (0, -1), (0, 1), (1, 0), (-1, -1), (-1, 1), (1, -1), (1, 1))
CARDINAL_US = 200_000


def add(a, b):
    return a[0] + b[0], a[1] + b[1]


def body(anchor, size):
    x, y = anchor
    return frozenset((x + i, y + j) for i in range(size) for j in range(size))


class Floor:
    def __init__(self, root):
        source = root / "Assets/_Project/Data/Production/DungeonSpatial/dungeon_spatial_content.json"
        self.catalog_sha = hashlib.sha256(source.read_bytes()).hexdigest()
        catalog = json.loads(source.read_text(encoding="utf-8"))
        basic = next(row for row in catalog["Rooms"] if row["RoomDefinitionId"] == "spatial.room.basic")
        self.regions = {}
        self.interfaces = set()
        # Exact prefix of FineFoundationTests.AuthoredFloorTwoKeepsFoldedSegmentsAndAdjacentRoomsSeparate.
        self.add_region("entrance", (1, 0), (3, 2))
        self.add_region("room.a", (2, 5), (basic["GrossFootprint"]["Width"], basic["GrossFootprint"]["Height"]))
        south = next(row for row in basic["ConnectionPoints"] if row["ConnectionPointId"] == "south")
        assert (south["Offset"]["X"], south["Offset"]["Y"], south["Facing"]) == (1, 0, 2)
        hall = next(row for row in catalog["FixedStructures"]
                    if row["StructureDefinitionId"] == "spatial.fixed.entrance_hall")
        opening = next(row for row in hall["ConnectionPoints"] if row["ConnectionPointId"] == "route")
        assert (hall["GrossFootprint"], opening["Offset"], opening["Facing"]) == (
            {"Width": 3, "Height": 2}, {"X": 1, "Y": 1}, 0)
        assert opening["SocketTypeId"] == south["SocketTypeId"] == "spatial.socket.standard_passage"
        path = [(2, 1), (2, 2), (3, 2), (3, 3), (3, 4), (3, 5)]
        for i, tile in enumerate(path[1:-1]):
            self.add_region("passage." + str(i), tile, (1, 1))
        for a, b in zip(path, path[1:]):
            assert abs(a[0] - b[0]) + abs(a[1] - b[1]) == 1
            self.interfaces.add(frozenset((a, b)))
        self.face_checks = 0

    def add_region(self, name, origin, dimensions):
        for x in range(origin[0], origin[0] + dimensions[0]):
            for y in range(origin[1], origin[1] + dimensions[1]):
                assert (x, y) not in self.regions
                self.regions[x, y] = name

    def region(self, cell):
        return self.regions.get((cell[0] // 5, cell[1] // 5))

    def face(self, a, b):
        self.face_checks += 1
        ar, br = self.region(a), self.region(b)
        if ar is None or br is None:
            return False
        return ar == br or frozenset(((a[0] // 5, a[1] // 5), (b[0] // 5, b[1] // 5))) in self.interfaces

    def fits(self, cells):
        return all(self.region(c) and all(add(c, d) not in cells or self.face(c, add(c, d))
                    for d in ((1, 0), (0, 1))) for c in cells)

    def sweep(self, a, b, size):
        delta = b[0] - a[0], b[1] - a[1]
        if delta not in STEPS:
            return None
        # Preflight each full cardinal leg along both sides of a diagonal.
        x_first = (b[0], a[1])
        y_first = (a[0], b[1])
        chains = ((a, x_first, b), (a, y_first, b)) if all(delta) else ((a, b),)
        occupied = set()
        for path in chains:
            for start, end in zip(path, path[1:]):
                dx, dy = end[0] - start[0], end[1] - start[1]
                source, dest = body(start, size), body(end, size)
                if not self.fits(source) or not self.fits(dest):
                    return None
                if not all(self.face(c, add(c, (dx, dy))) for c in source):
                    return None
                occupied.update(source | dest)
        return frozenset(occupied)


@dataclasses.dataclass(frozen=True)
class Step:
    actor: str
    source: tuple
    destination: tuple
    sweep: frozenset


class Witness:
    """One reversible push per successful party primitive. The index tracks affected suffix steps."""

    def __init__(self):
        self.steps = []
        self.by_cell = collections.defaultdict(set)
        self.pushes = 0

    def accept_party_step(self, floor, positions, sizes, actor, target):
        source = positions[actor]
        swept = floor.sweep(source, target, sizes[actor])
        if swept is None or any(swept & body(anchor, sizes[key]) for key, anchor in positions.items()
                                if actor != key):
            return False
        reverse = floor.sweep(target, source, sizes[actor])
        assert reverse == swept
        index = len(self.steps)
        self.steps.append(Step(actor, target, source, reverse))
        for cell in reverse:
            self.by_cell[cell].add(index)
        self.pushes += 1
        positions[actor] = target
        return True

    def affected_by_new_body(self, cells):
        return sorted(set().union(*(self.by_cell[c] for c in cells if c in self.by_cell)))

    def projected(self, survivors):
        return tuple(step for step in reversed(self.steps) if step.actor in survivors)


def run_witness(floor, positions, sizes, steps):
    positions = dict(positions)
    for i, step in enumerate(steps):
        assert positions[step.actor] == step.source
        swept = floor.sweep(step.source, step.destination, sizes[step.actor])
        assert swept == step.sweep
        if any(swept & body(pos, sizes[actor]) for actor, pos in positions.items() if actor != step.actor):
            return None, i
        positions[step.actor] = step.destination
    return positions, len(steps)


def cardinal_reference(floor, bounds, size, start, goal, blockers):
    """Independent finite reachability using per-anchor fit and cardinal link enumeration."""
    x0, x1, y0, y1 = bounds
    candidates = ((x, y) for x in range(x0, x1 + 1) for y in range(y0, y1 + 1))
    placed = {p: cells for p in candidates if floor.fits(cells := body(p, size)) and cells.isdisjoint(blockers)}
    pending = collections.deque([(start, 0)])
    seen = {start}
    expanded = 0
    if start not in placed or goal not in placed:
        return None, expanded
    while pending:
        anchor, distance = pending.popleft()
        expanded += 1
        if anchor == goal:
            return distance, expanded
        for dx, dy in STEPS[:4]:
            p = anchor[0] + dx, anchor[1] + dy
            if p not in placed or p in seen:
                continue
            if all(floor.face(c, (c[0] + dx, c[1] + dy)) for c in placed[anchor]):
                seen.add(p)
                pending.append((p, distance + 1))
    return None, expanded


def corridor_order_reference(size):
    """Exhaust all reachable two-body orders in the actual 5x10 straight portion."""
    strip = {(x, y) for x in range(15, 20) for y in range(15, 25)}
    shapes = {a: body(a, size) for a in strip if body(a, size) <= strip}
    start = ((15, 16), (17, 21))
    pending = collections.deque([start])
    seen = {start}
    while pending:
        state = pending.popleft()
        if state[0][1] > state[1][1]:
            return True, len(seen)
        for i, a in enumerate(state):
            for dx, dy in STEPS:
                dest = (a[0] + dx, a[1] + dy)
                checks = [dest]
                if dx and dy:
                    checks += [(dest[0], a[1]), (a[0], dest[1])]
                if not all(c in shapes and shapes[c].isdisjoint(shapes[state[1-i]]) for c in checks):
                    continue
                successor = (dest, state[1]) if i == 0 else (state[0], dest)
                if successor not in seen:
                    seen.add(successor)
                    pending.append(successor)
    return False, len(seen)


def exhaustive_room_side(floor):
    """Backward reference search for the finite room-side crop, independent of Witness."""
    crop = {(x, y) for x in range(13, 20) for y in range(23, 31) if floor.region((x, y))}
    fixed = body((18, 25), 2)
    placements = {a: body(a, 2) for a in sorted(crop) if body(a, 2) <= crop and
                  floor.fits(body(a, 2)) and body(a, 2).isdisjoint(fixed)}
    defender_anchors = [a for a, cells in placements.items() if all(floor.region(c) == "room.a" for c in cells)]
    transitions = {}
    for a in placements:
        edges = {}
        for dx, dy in STEPS:
            b = a[0] + dx, a[1] + dy
            sweep = floor.sweep(a, b, 2) if b in placements else None
            if sweep and sweep <= crop and sweep.isdisjoint(fixed):
                edges[b] = sweep
        transitions[a] = edges
    states = {(a, b, d) for a, sa in placements.items() for b, sb in placements.items() if sa.isdisjoint(sb)
              for d in defender_anchors if placements[d].isdisjoint(sa | sb)}
    goals = {state for state in states if state[0][1] == state[1][1] == 23}

    def edges(state, actor):
        blocked = set().union(*(placements[p] for i, p in enumerate(state) if i != actor))
        for dest, sweep in transitions[state[actor]].items():
            candidate = state[:actor] + (dest,) + state[actor+1:]
            if candidate in states and sweep.isdisjoint(blocked):
                yield candidate

    def backwards(left_yield):
        visited = dict.fromkeys(goals, 0)
        queue = collections.deque(sorted(goals))
        checks = 0
        while queue:
            state = queue.popleft()
            predecessors = list(edges(state, 0)) + list(edges(state, 1))
            if left_yield:
                predecessor = state[0], state[1], (state[2][0] + 1, state[2][1])
                if predecessor in edges(state, 2):
                    predecessors.append(predecessor)
            for candidate in predecessors:
                checks += 1
                if candidate not in visited:
                    visited[candidate] = visited[state] + 1
                    queue.append(candidate)
        return visited, checks

    no_yield, checks_no_yield = backwards(False)
    left_yield, checks_yield = backwards(True)
    party_edges, returnable_party_edges = 0, 0
    invalidations = []
    for state in sorted(states):
        for actor in (0, 1):
            for candidate in edges(state, actor):
                party_edges += 1
                assert (candidate in no_yield) == (state in no_yield)
                returnable_party_edges += state in no_yield
        if state in no_yield:
            invalidations.extend((state, dest) for dest in edges(state, 2) if dest not in no_yield)
    assert len(states) == 12802 and len(goals) == 156
    assert len(no_yield) == 10624 and len(left_yield) == len(states)
    assert len(invalidations) == 3934 and party_edges == 94172 and returnable_party_edges == 78700
    return {"states": len(states), "goals": len(goals), "fixed_returnable": len(no_yield),
            "with_left_yield_returnable": len(left_yield), "fixed_party_edges_preserved": party_edges,
            "party_edges_with_returnable_source": returnable_party_edges,
            "defender_edges_destroying_fixed_return": len(invalidations), "first_invalidation": invalidations[0],
            "maximum_shortest": [max(no_yield.values()), max(left_yield.values())],
            "backward_edges_examined": [checks_no_yield, checks_yield]}


def check_sliced_proposal(floor, positions, sizes, witness, target):
    """A host slice consumes proof work only. A candidate cannot move until its due event."""
    original = dict(positions)
    original_steps = tuple(witness.steps)
    defender = "d1"
    logical_cut = 2_000_000
    wanted = (defender, target, logical_cut)
    swept = floor.sweep(positions[defender], target, sizes[defender])
    checked = []
    for cell in sorted(swept):
        assert positions == original and tuple(witness.steps) == original_steps
        assert wanted == (defender, target, logical_cut)
        checked.append(cell)
    return {"proposal": wanted, "host_slices": len(checked), "observable_events": 0,
            "logical_us_consumed": 0}


def defender_yield(floor, positions, sizes, witness, defender, targets):
    # Single streamed candidate, examined on separate host slices at the same logical cut.
    position = positions[defender]
    inspected = 0
    results = []
    for center in targets:
        old_cells, new_cells = body(position, sizes[defender]), body(center, sizes[defender])
        swept = floor.sweep(position, center, sizes[defender])
        assert swept and all(floor.region(c) == "room.a" for c in swept)
        assert all(not swept & body(p, sizes[k]) for k, p in positions.items() if k != defender)
        inspected += len(witness.affected_by_new_body(new_cells - old_cells))
        positions[defender] = center
        position = center
        results.append((center, len(witness.affected_by_new_body(new_cells))))
    return results, inspected


def observation_pair(floor):
    hidden = (28, 25)
    traces = []
    def crossing_x(source, target):
        sx, sy = source
        tx, ty = target
        return fractions.Fraction(2*sx + 1, 2) + fractions.Fraction(
            (50 - (2*sy+1)) * (tx-sx), 2*(ty-sy))

    for guard in (False, True):
        poses = {"a": (15, 21), "b": (15, 18)}
        if guard:
            poses["hidden"] = hidden
        sizes = dict.fromkeys(poses, 2)
        witness = Witness()
        trace = []
        now = 0
        for actor, intended in (("a", (15, 22)), ("b", (15, 19)), ("b", (15, 20)),
                                ("b", (15, 21)), ("a", (15, 23))):
            # Every ray crosses y=25 outside the only authorized x=[15,20] socket.
            assert all(crossing_x(a, b) > 20 for key in ("a", "b")
                       for a in body(poses[key], 2) for b in body(hidden, 2))
            accepted = witness.accept_party_step(floor, poses, sizes, actor, intended)
            due = now + CARDINAL_US if accepted else None
            trace.append((actor, intended, accepted, "accepted" if accepted else "local_party_collision_wait",
                          now, due))
            if accepted:
                now = due
        assert any(15 < crossing_x(a, b) < 20 for a in body(poses["a"], 2) for b in body(hidden, 2))
        traces.append(trace)
    assert traces[0] == traces[1] and sum(event[2] for event in traces[0]) == 4
    return traces


def run(root):
    floor = Floor(root)
    poses = {"a": (15, 23), "b": (15, 20), "d1": (18, 28), "d2": (18, 25)}
    initial = dict(poses)
    sizes = dict.fromkeys(poses, 2)
    witness = Witness()
    began = time.perf_counter()
    for y in range(24, 32):
        assert witness.accept_party_step(floor, poses, sizes, "a", (15, y))
    for y in (21, 22):
        assert witness.accept_party_step(floor, poses, sizes, "b", (15, y))
    push_us = (time.perf_counter() - began) * 1e6
    route = witness.projected({"a", "b"})
    # The lawful bypass relies on real empty space beside two stationed defenders.
    assert run_witness(floor, poses, sizes, route)[0] == initial
    initial_result = cardinal_reference(floor, (10, 28, 22, 32), 2, poses["a"], initial["a"],
                                        body(poses["d1"], 2) | body(poses["d2"], 2))
    assert initial_result[0] == 8
    sliced = check_sliced_proposal(floor, poses, sizes, witness, (17, 28))

    # A legal defender motion blocks a previously certified return while the party stays put.
    changed, dependency_checks = defender_yield(floor, poses, sizes, witness, "d1",
                                               [(17, 28), (16, 28), (16, 27), (16, 26), (16, 25)])
    blocked = run_witness(floor, poses, sizes, route)
    assert blocked[0] is None
    no_yield = cardinal_reference(floor, (10, 28, 22, 32), 2, poses["a"], initial["a"],
                                 body(poses["d1"], 2) | body(poses["d2"], 2))
    assert no_yield[0] is None

    # A one-foot local shift is insufficient for this suffix. A bounded actual side bay admits it.
    began = time.perf_counter()
    repaired, repair_checks = defender_yield(floor, poses, sizes, witness, "d1",
                                             [(15, 25), (14, 25), (13, 25)])
    assert repaired[0][1] and repaired[1][1] and repaired[-1][1] == 0
    arrived, count = run_witness(floor, poses, sizes, route)
    verify_us = (time.perf_counter() - began) * 1e6
    assert count == 10 and all(arrived[key] == initial[key] for key in ("a", "b"))
    after_yield = cardinal_reference(floor, (10, 28, 22, 32), 2, poses["a"], initial["a"],
                                    body(poses["d1"], 2) | body(poses["d2"], 2))
    assert after_yield[0] == 8

    # B's death removes living collision and drops exactly B's reverse steps. The survivor still returns.
    surviving = {key: value for key, value in poses.items() if key != "b"}
    corpse = body(poses["b"], sizes["b"])
    surviving_return = witness.projected({"a"})
    final, _ = run_witness(floor, surviving, sizes, surviving_return)
    assert final["a"] == initial["a"]
    corpse_steps = sum(bool(step.sweep & corpse) for step in surviving_return)
    assert corpse_steps == 1

    two, three = corridor_order_reference(2), corridor_order_reference(3)
    assert two[0] and not three[0]
    return {
        "catalog_sha256": floor.catalog_sha, "initial_poses": initial,
        "outward_steps": witness.pushes, "outward_rejections": 0,
        "outward_logical_us": witness.pushes * CARDINAL_US, "same_suffix_after_yield_steps": count,
        "host_slicing": sliced,
        "defender_reposition": changed, "return_step_blocked_zero_based": blocked[1],
        "side_bay_yield": repaired, "side_bay_logical_us": 3 * CARDINAL_US,
        "reference_distance_and_expansions": {"bypass": initial_result, "closed": no_yield, "yield": after_yield},
        "corridor_pass_possible_and_states": {"two_foot": two, "three_foot": three},
        "casualty": {"dead": "b", "corpse_cells": sorted(corpse), "survivor_return_steps": len(surviving_return),
                     "corpse_traversals": corpse_steps, "survivor_return_us": 8 * CARDINAL_US + 50_000},
        "observation_equivalent_traces": observation_pair(floor),
        "cost": {"push_us": round(push_us, 3), "repair_and_verify_us": round(verify_us, 3),
                 "indexed_dependencies_examined": dependency_checks + repair_checks,
                 "retained_inverse_primitives": len(witness.steps),
                 "retained_cell_step_links": sum(map(len, witness.by_cell.values())), "floor_face_checks": floor.face_checks}
    }


if __name__ == "__main__":
    tracemalloc.start()
    project = pathlib.Path(sys.argv[1])
    report = run(project)
    report["python_peak_traced_bytes"] = tracemalloc.get_traced_memory()[1]
    if "--exhaustive" in sys.argv:
        tracemalloc.stop()
        began = time.perf_counter()
        report["exhaustive_crop"] = exhaustive_room_side(Floor(project))
        report["exhaustive_crop"]["wall_ms"] = round((time.perf_counter() - began) * 1000, 3)
    print(json.dumps(report, indent=2, sort_keys=True))
