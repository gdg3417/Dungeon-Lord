"""Two-tier (regular / soak) and impacted qualification selection.

Adapter-side helpers for the policy in Docs/testing/qualification-supervisor.md
("Two-tier regression and soak qualification"). Nothing here launches Unity.

The tier of every discovered case comes from the recorded discovery inventory
(H1F4QualificationInventory, field Categories). Counts are derived, never typed:
regular = discovered - Soak, soak = discovered Soak. A filter that misbehaves
therefore changes the exact count and fails the stage; it cannot silently run a
soak case in PlayMode or drop a regular case.
"""
import hashlib
import json
import re
import subprocess

SOAK = "Soak"
TIERS = ("regular", "soak", "impacted")
CATEGORY_FILTER = {"regular": "!" + SOAK, "soak": SOAK, "impacted": None}
PLATFORMS = ("EditMode", "PlayMode")
# CreateProcess accepts at most 32,767 characters including the terminating null.
WINDOWS_COMMAND_LINE_LIMIT = 32767
COMMAND_LINE_MARGIN = 1500


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True).encode()).hexdigest()


def categories(case):
    """Recorded categories of one discovery row. A row without the field fails closed."""
    require(isinstance(case, dict) and isinstance(case.get("Categories"), list)
            and all(isinstance(item, str) for item in case["Categories"]),
            "Discovery row lacks Categories; rerun discovery with the tiered inventory collector")
    return case["Categories"]


def partition(inventory, platform):
    """Exact regular and soak case names for one platform, checked for a clean partition."""
    require(platform in PLATFORMS, "Unknown test platform")
    rows = inventory[platform]
    require(rows and len({row["Id"] for row in rows}) == len(rows), "Discovery identities are empty or duplicated")
    soak = sorted(row["Name"] for row in rows if SOAK in categories(row))
    regular = sorted(row["Name"] for row in rows if SOAK not in categories(row))
    require(not set(soak) & set(regular), "A display name is shared by both tiers")
    require(len(soak) + len(regular) == len(rows), "Tier partition does not cover discovery")
    return {"regular": regular, "soak": soak}


def tier_cases(inventory, platform, tier, names=None):
    """Exact case names a stage of this tier must execute."""
    require(tier in TIERS, "Unknown tier")
    if tier == "impacted":
        require(names, "An impacted stage names its cases")
        known = {row["Name"] for row in inventory[platform]}
        missing = sorted(set(names) - known)
        require(not missing, "Impacted case is not in discovery: " + (missing[0] if missing else ""))
        return sorted(names)
    parts = partition(inventory, platform)
    if tier == "soak":
        require(platform == "EditMode", "The soak tier is EditMode only")
        require(parts["soak"], "No soak case discovered")
    return parts[tier]


def stage_fields(inventory, inventory_sha256, platform, tier, names=None):
    """Plan fields for a tiered test stage. expected_tests is derived from discovery."""
    cases = tier_cases(inventory, platform, tier, names)
    fields = dict(tier=tier, platform=platform, discovery_sha256=inventory_sha256,
                  cases_sha256=digest(cases), expected_tests=len(cases))
    if CATEGORY_FILTER[tier]:
        fields["category_filter"] = CATEGORY_FILTER[tier]
    return fields, cases


def name_filter(names):
    """Positive -testFilter value: anchored, escaped, one entry per exact full name."""
    return ";".join("^" + re.escape(name) + "$" for name in names)


def fixture_filter(fixtures):
    """Fixture-level -testFilter value: every case below each fixture's full name."""
    return ";".join("^" + re.escape(fixture) + r"\." for fixture in fixtures)


def unity_test_arguments(platform, tier, names=None, fixtures=None):
    """Unity test arguments for a tier. -testCategory and -testFilter are never combined."""
    require(platform in PLATFORMS and tier in TIERS, "Unknown platform or tier")
    arguments = ["-runTests", "-testPlatform", platform]
    if tier == "impacted":
        require(bool(names) != bool(fixtures), "Impacted selection names cases or fixtures, not both")
        arguments += ["-testFilter", name_filter(names) if names else fixture_filter(fixtures)]
    else:
        require(not names and not fixtures, "A tier selection by category names no cases")
        require(tier != "soak" or platform == "EditMode", "The soak tier is EditMode only")
        arguments += ["-testCategory", CATEGORY_FILTER[tier]]
    return arguments


def command_line_length(command):
    return len(subprocess.list2cmdline([str(part) for part in command]))


def split_impacted(names, base_command, limit=WINDOWS_COMMAND_LINE_LIMIT - COMMAND_LINE_MARGIN):
    """Split impacted case names into groups whose full Unity command line stays under the limit.

    base_command is the complete command without the -testFilter pair. Each group becomes one
    `tier: impacted` stage. A single name that cannot fit alone fails closed (select its fixture).
    """
    groups, current = [], []
    for name in sorted(names):
        trial = current + [name]
        if command_line_length([*base_command, "-testFilter", name_filter(trial)]) <= limit:
            current = trial
            continue
        require(current, "One case name alone exceeds the command line limit; select its fixture instead")
        groups.append(current)
        current = [name]
        require(command_line_length([*base_command, "-testFilter", name_filter(current)]) <= limit,
                "One case name alone exceeds the command line limit; select its fixture instead")
    if current:
        groups.append(current)
    return groups


def validate_stage(stage):
    """Reject an inconsistent tier declaration. Stages without a tier are untouched."""
    command = stage.get("command", [])
    categories_used = [command[i + 1] for i, v in enumerate(command[:-1]) if v == "-testCategory"]
    filters_used = [command[i + 1] for i, v in enumerate(command[:-1]) if v == "-testFilter"]
    platforms_used = [command[i + 1] for i, v in enumerate(command[:-1]) if v == "-testPlatform"]
    require("-testCategory" not in command or len(categories_used) == 1, "Repeated or valueless -testCategory")
    require("-testFilter" not in command or len(filters_used) == 1, "Repeated or valueless -testFilter")
    require(not (categories_used and filters_used), "-testFilter cannot be combined with -testCategory")
    tier = stage.get("tier")
    if tier is None:
        require(not categories_used, "A -testCategory selection requires a declared tier")
        for field in ("category_filter", "platform", "discovery_sha256", "cases_sha256"):
            require(field not in stage, field + " requires a declared tier")
        return
    require(tier in TIERS and stage.get("role") == "test", "Tier is valid only for test stages")
    platform = stage.get("platform")
    require(platform in PLATFORMS, "A tiered stage declares its platform")
    require(re.fullmatch("[0-9a-f]{64}", str(stage.get("discovery_sha256", ""))) is not None
            and re.fullmatch("[0-9a-f]{64}", str(stage.get("cases_sha256", ""))) is not None,
            "A tiered stage records its discovery and case-set hashes")
    require(stage.get("category_filter") == CATEGORY_FILTER[tier],
            "category_filter must be " + repr(CATEGORY_FILTER[tier]) + " for the " + tier + " tier")
    require(tier != "soak" or platform == "EditMode", "The soak tier is EditMode only")
    require(not platforms_used or platforms_used == [platform], "-testPlatform differs from the declared platform")
    if tier == "impacted":
        require(not categories_used, "An impacted stage selects by -testFilter, not -testCategory")
    else:
        require(not filters_used, "A tier selection by category cannot add a -testFilter")
        require(not command or categories_used in ([], [CATEGORY_FILTER[tier]]),
                "-testCategory differs from the declared category_filter")


def validate_selection(stages):
    """Selected tiered stages of one platform share one discovery record and name disjoint cases."""
    by_platform = {}
    for stage in stages:
        if stage.get("tier"):
            by_platform.setdefault(stage["platform"], []).append(stage)
    for platform, group in by_platform.items():
        require(len({stage["discovery_sha256"] for stage in group}) == 1,
                "Tiers on " + platform + " must derive their counts from the same discovery record")
        tiers = [stage["tier"] for stage in group]
        require(tiers.count("regular") <= 1 and tiers.count("soak") <= 1, "Duplicate tier stage on " + platform)
        regular = [stage for stage in group if stage["tier"] == "regular"]
        soak = [stage for stage in group if stage["tier"] == "soak"]
        require(not (regular and soak) or regular[0]["cases_sha256"] != soak[0]["cases_sha256"],
                "Regular and soak stages must name disjoint case sets")


def compare_case_identities(expected_names, xml_leaves):
    """Executed leaf names must equal the derived tier names exactly (multiset), as in the adapters."""
    from collections import Counter
    normalize = lambda name: re.sub(r"(\(.*) GeneratedTestCase\d+\)$", r"\1)", name)
    expected = Counter(normalize(name) for name in expected_names)
    executed = Counter(xml_leaves)
    return dict(expected=sorted(expected.elements()), executed=sorted(executed.elements()),
                missing=sorted((expected - executed).elements()),
                unexpected=sorted((executed - expected).elements()), equal=executed == expected)
