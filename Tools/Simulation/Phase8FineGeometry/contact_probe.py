"""Exact rational transit experiment, with synthetic planes/effects and no production authority."""
import dataclasses
import fractions
import hashlib
import heapq
import json
import time
import tracemalloc

Q = fractions.Fraction


def unit_overlap(anchor, delta, trigger):
    """Open positive-area parameter interval for a moving unit square vs a stationary rectangle."""
    lo, hi = Q(0), Q(1)
    for i in range(2):
        left, right = trigger[i], trigger[i+2]
        p, d = anchor[i], delta[i]
        if d == 0:
            if not (p < right and p + 1 > left):
                return None
            continue
        a, b = sorted(((left - p - 1) / Q(d), (right - p) / Q(d)))
        lo, hi = max(lo, a), min(hi, b)
    return (lo, hi) if lo < hi else None


@dataclasses.dataclass(frozen=True)
class Contact:
    name: str
    leading_plane: Q
    damage: int = 0
    hold_us: int = 0


@dataclasses.dataclass
class Moving:
    row: int
    anchor: Q = Q(0)
    hp: int = 5
    start: Q = Q(0)
    from_anchor: Q = Q(0)
    due: Q = Q(200_000)
    generation: int = 0
    reserved: bool = True

    def pose_at(self, now):
        if not self.reserved:
            return self.anchor
        assert self.start <= now <= self.due
        return self.from_anchor + (now - self.start) / 200_000

    def halt(self, now):
        self.anchor = self.pose_at(now)
        self.reserved = False
        self.generation += 1

    def resume(self, now):
        assert not self.reserved and self.hp > 0 and self.anchor < 1
        self.from_anchor = self.anchor
        self.start = now
        self.due = now + (1 - self.anchor) * 200_000
        self.generation += 1
        self.reserved = True


class Expedition:
    def __init__(self):
        self.now = Q(0)
        self.people = {name: Moving(i*3) for i, name in enumerate("abcde")}
        self.contacts = {
            "a": [Contact("a.hit", Q(9, 4), 1), Contact("a.hold", Q(5, 2), hold_us=60_000),
                  Contact("a.zero", Q(23, 8))],
            "b": [Contact("b.fatal", Q(11, 4), 5)],
            "c": [Contact("c.zero", Q(5, 2))],
        }
        self.ready = {contact.name for contacts in self.contacts.values() for contact in contacts}
        self.authorized = set()
        self.corpses = {}
        self.queue = []
        self.trace = []
        self.cuts = []
        self.work = 0
        for actor in self.people:
            self.queue_transit(actor)
        self.push(50_000, 2, "a", "contact", ("a.hit", 0))
        self.push(25_000, 1, "a", "withdraw_readiness", "a.zero")
        self.push(125_000, 2, "e", "cancel", None)
        self.push(150_000, 3, "b", "pending_action", None)

    def push(self, at, phase, actor, kind, value):
        heapq.heappush(self.queue, (Q(at), phase, actor, kind, value))

    def queue_transit(self, actor):
        state = self.people[actor]
        self.push(state.due, 0, actor, "complete", state.generation)
        for trap in self.contacts.get(actor, ()):
            at_anchor = trap.leading_plane - 2
            if state.from_anchor < at_anchor < 1:
                self.push(state.start + (at_anchor - state.from_anchor) * 200_000, 2,
                          actor, "contact", (trap.name, state.generation))

    def reservations(self, actor):
        state = self.people[actor]
        if not state.hp:
            return None
        x = state.pose_at(self.now)
        return (x, state.row, Q(3) if state.reserved else x + 2, state.row + 2)

    def report(self, name, actor, value=None):
        person = self.people[actor]
        self.trace.append({"time_us": str(self.now), "event": name, "actor": actor,
                           "x_feet": str(person.pose_at(self.now)), "hp": person.hp,
                           "reservation": [str(item) for item in self.reservations(actor)]
                           if self.reservations(actor) is not None else None, "detail": value})

    def snapshot(self):
        # Internal forensic comparison after authenticated-admission reconstruction only.
        return (self.now, tuple((key, self.people[key].pose_at(self.now), dataclasses.astuple(self.people[key]))
                               for key in sorted(self.people)),
                tuple(sorted(self.authorized)), tuple(sorted(self.ready)),
                tuple(sorted(self.corpses.items())), tuple(sorted(self.queue)))

    def advance(self, event_budget):
        for _ in range(event_budget):
            if not self.queue:
                return
            at, phase, actor, kind, value = heapq.heappop(self.queue)
            self.work += 1
            assert self.now <= at
            state = self.people[actor]
            if kind == "contact" and (not state.reserved or state.generation != value[1]):
                continue
            self.now = at
            if kind == "complete":
                # Absolute-time due group completes atomically. Unit budget cannot split it.
                group = [(actor, value)]
                while self.queue and self.queue[0][:2] == (at, phase):
                    _, _, other, tag, generation = heapq.heappop(self.queue)
                    assert tag == "complete"
                    group.append((other, generation))
                    self.work += 1
                completed = []
                for member, generation in group:
                    closing = self.people[member]
                    if closing.reserved and closing.generation == generation:
                        assert closing.pose_at(self.now) == 1
                        closing.halt(self.now)
                        completed.append(member)
                for member in completed:
                    self.report("arrival", member, completed)
            elif kind == "withdraw_readiness":
                self.ready.remove(value)
                self.report("apparatus_not_ready", actor, value)
            elif kind == "resume":
                state.resume(self.now)
                self.queue_transit(actor)
                self.report("resumed", actor)
            elif kind == "cancel":
                state.halt(self.now)
                self.report("cancelled_without_rewind", actor)
            elif kind == "pending_action":
                assert state.hp == 0
                self.report("stale_action_invalidated", actor)
            else:
                name, _ = value
                trap = next(trap for trap in self.contacts[actor] if trap.name == name)
                assert state.pose_at(self.now) + 2 == trap.leading_plane
                if name in self.authorized or name not in self.ready:
                    self.report("suppressed_contact", actor, name)
                else:
                    self.authorized.add(name)
                    self.ready.remove(name)
                    state.hp -= trap.damage
                    if state.hp == 0:
                        state.halt(self.now)
                        self.corpses[actor] = (state.anchor, state.row, state.anchor + 2, state.row + 2)
                        self.report("defeated_at_contact", actor, name)
                    elif trap.hold_us:
                        state.halt(self.now)
                        self.push(self.now + trap.hold_us, 1, actor, "resume", None)
                        self.report("movement_held", actor, name)
                    else:
                        self.report("nonlethal_contact" if trap.damage else "authorized_zero_effect", actor, name)
            self.cuts.append(self.snapshot())


def run():
    # Existing coarse trigger uses reached route tiles, not this swept predicate.
    # With full integer masks first positive overlap has no minimum in this example.
    full_cell = unit_overlap((1, 0), (1, 0), (2, 0, 3, 1))
    diagonal_only = unit_overlap((0, 0), (1, 1), (1, 0, 2, 1))
    assert full_cell == diagonal_only == (0, 1)
    landing_cells = {(1, 1)}
    assert (1, 0) not in landing_cells   # Discrete arrival misses the side cell during a diagonal.
    assert unit_overlap((0, 0), (0, 1), (1, 0, 2, 1)) is None   # Border-only graze.
    assert unit_overlap((0, 0), (1, 0), (Q(5, 4), 0, 2, 1)) == (Q(1, 4), Q(1))
    assert Q(282_843, 2) != Q(1_414_214, 10)

    whole = Expedition()
    whole.advance(512)
    assert not whole.queue
    for budget in (1, 2, 3, 7):
        partitioned = Expedition()
        while partitioned.queue:
            partitioned.advance(budget)
        assert partitioned.cuts == whole.cuts
        assert partitioned.trace == whole.trace

    # Cold replay restarts from the immutable admitted scenario and recomputes each cut.
    # No state or candidate digest is imported.
    for ordinal, expected in enumerate(whole.cuts):
        replayed = Expedition()
        while len(replayed.cuts) <= ordinal:
            assert replayed.queue
            replayed.advance(1)
        assert replayed.cuts[-1] == expected

    output = {entry["event"]: entry for entry in whole.trace}
    assert output["nonlethal_contact"]["time_us"] == "50000"
    assert output["movement_held"]["time_us"] == "100000"
    assert output["resumed"]["time_us"] == "160000"
    assert output["cancelled_without_rewind"]["x_feet"] == "5/8"
    assert output["cancelled_without_rewind"]["reservation"] == ["5/8", "12", "21/8", "14"]
    assert output["defeated_at_contact"]["x_feet"] == "3/4"
    assert output["stale_action_invalidated"]["time_us"] == "150000"
    assert output["suppressed_contact"]["time_us"] == "235000"
    assert [event["detail"] for event in whole.trace if event["event"] == "arrival"] == [
        ["c", "d"], ["c", "d"], ["a"]]
    assert whole.authorized == {"a.hit", "a.hold", "b.fatal", "c.zero"}
    assert output["authorized_zero_effect"]["hp"] == 5 and "c.zero" not in whole.ready
    assert [event["detail"] for event in whole.trace if event["event"] == "suppressed_contact"] == ["a.hit", "a.zero"]
    # Historical-style +1s effect alternative does not permit retroactive death at the earlier contact pose.
    return {"integral_overlap_open_interval": [str(p) for p in full_cell],
            "diagonal_side_cell_open_interval": [str(p) for p in diagonal_only],
            "first_positive_overlap_in_integer_probe": None,
            "rounded_vs_exact_half_diagonal_us": ["282843/2", "707107/5"],
            "synthetic_delayed_lethal_due_us": 1_150_000,
            "cold_reconstructed_cuts": len(whole.cuts), "event_work": whole.work,
            "corpse_rectangle": [str(value) for value in whole.corpses["b"]],
            "trace": whole.trace,
            "trace_sha256": hashlib.sha256(json.dumps(whole.trace, sort_keys=True).encode()).hexdigest()}


if __name__ == "__main__":
    tracemalloc.start()
    started = time.perf_counter()
    report = run()
    report["python_wall_ms"] = round((time.perf_counter() - started) * 1000, 3)
    report["python_peak_traced_bytes"] = tracemalloc.get_traced_memory()[1]
    print(json.dumps(report, indent=2, sort_keys=True))
