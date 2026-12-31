# Editor regression assessment manifest

Use the [selective regression policy](qualification-supervisor.md#selective-regression-qualification)
to decide whether to prepare a combined assessment. This Windows Python reader
supports retained supervisor v1 Unity Editor EditMode and PlayMode evidence
using H1F4 exact discovery and the existing input inventory and preservation
receipts. NUnit result IDs identify leaves within their own report. NUnit display
names can differ from discovery names. The stable inventory key is the captured
Unity `UniqueName`, including its full parameterization.

## Run the reader

From the repository checkout with the required source commits available, run
the command below with the repository-supported Windows Python 3.12 or later.
Choose a new output path outside the retained evidence roots.

```powershell
python -B Tools/Presentation/qualification_reconciliation.py reviewed-assessment.json --evidence-root C:/qualification/TestResults > candidate-coverage.json
```

The reader emits deterministic JSON on stdout and a concise summary on stderr.
Exit `0` means complete candidate coverage. Exit `1` means the valid evidence
leaves missing, failed or invalidated coverage. Exit `2` means evidence or manifest
validation failed. Every candidate requires independent gate acceptance. The
reader opens evidence read-only and never opens a save lease or reservation.
The default Git checkout for identity verification and source comparison is
the working directory. Use `--repository` to supply a different checkout.
The target and each execution's source and runtime identities must resolve to
Git commit objects in that repository, including equal SHAs. Commit existence
establishes object identity. The reviewer still verifies historical execution
and applicability.

## Prepare the reviewed JSON

Each file reference has `path` and `sha256`. Paths use forward slashes relative
to the supplied root. The root must be the retained evidence location identified
in the campaign and invocation records. Redirected paths are rejected. Keep
the manifest and assessment alongside the PR's working evidence, with artifact
ownership and retention recorded under the existing lifecycle policy.

| Top-level field | Value |
| --- | --- |
| `schema` | Integer `1`. |
| `target` | `repository` (`gdg3417/Dungeon-Lord`), exact 40-character Git `source` and relevant `runtime` SHAs, `mode` (`EditMode` or `PlayMode`), and `case_count`. |
| `discovery` | A completed evidence entry with the pinned Unity inventory as its `report`. |
| `executions` | Completed entries with NUnit XML as `report`. Include every relevant eligible execution reviewed for this inventory, including corroborating executions that contribute no coverage credit. |
| `expected_skips` | Object keyed by exact inventory `UniqueName`. Each value has the common review fields plus the skip `reason` and exact XML `label`. Use an empty object when no skip is authorized. |
| `adverse` | Array of dispositions for adverse observations in the included results. Each has `campaign`, `case`, original `result`, `outcome` (`corrected` or `intermittent`), later credited `recovery_campaign`, `risk_assessment` and the common review fields. Record adverse executions outside the tool's supported evidence in the independent review packet, with their original records and disposition. |

Every evidence entry has `campaign` (reference to the terminal `campaign.json`),
`stage`, `report`, `original_inputs` (reference to the exact pre-preparation
four-root file-to-SHA256 map), `preservation` (reference to the normal final
`preservation.json` or exact failed-campaign `recovery-receipt.json`), and
`review`. The reader verifies selected stage records, command and process
completion, recorded artifact file sets and hashes on the preflight, assessed
stage and applicable final preservation stage, the prepared four-root map and
its exact restoration. The recorded toolchain includes the supervisor
modules and the planned tool pins and selected executable hashes. The
supervisor identity is one complete chain of exactly one of these five sets,
all in one folder, each with a SHA256 digest. Today's set is
`qualification_supervisor.py`, `qualification_inputs.py`,
`qualification_windows.py`, `qualification_tiers.py`, `storage_budget.py` and
`storage_windows.py`. Campaigns from before 2026-12-31 also list
`qualification_planned_stop.py`, which was removed then, and have one of four
older sets: the four original modules (`qualification_supervisor.py`,
`qualification_inputs.py`, `qualification_windows.py`,
`qualification_planned_stop.py`); those four plus
`qualification_tiers.py`; those four plus the storage pair
(`storage_budget.py`, `storage_windows.py`); or those four plus
`qualification_tiers.py` and the storage pair. A partial chain is rejected.
A plan may also pin a supervisor module in its own tool pins, but only
with the same digest the supervisor recorded for that path. A path that
appears in both with different digests is rejected as an invalid pinned
tool identity, and a matching overlap is accepted. The reader
checks retained identities without requiring the historical tools to be
installed. It checks selected dependency order and requires final preservation
to depend on every preceding selected stage. Additional selected ordinary
Unity Editor test stages in the assessment mode require verified normal
completion, exact input identity, retained artifacts, and matching NUnit and
recorded counts. These additional stages supply no coverage credit. Other
additional stage arrangements and additional input transitions are outside
the supported format.

The normal final adapter receipt includes the source,
product, original/prepared fingerprints, restored paths and protection result.
Failed-campaign restoration requires the existing authority's receipt under
the verified lease with quiescent owned processes, original verdict and exact
restored fingerprint. A failed stage must have a supported terminal test-failure
classification and a complete NUnit report. The Unity `Failed(Child)` root
spelling is accepted by this reader only when independently corroborated by
the complete failed campaign evidence. Supervisor semantics are unchanged.

Each execution also has `selection` (`"all"` for a full unfiltered suite,
`"regular"` or `"soak"` for a tier selected by category with the exact set
derived from the recorded discovery, or an array of exact selected inventory
keys), `credit` (`"prior"` or `"fresh"`),
`claim` (the specific inventory keys credited from that report), and `aliases`.
Keep overlapping observations and claim each case once. Use fresh credit only
for exact target source, executable identity and original inputs. A focused
report must account for the whole reviewed selection. A full report must
account for the entire target inventory even where individual results cannot
be credited.

An authorized expected skip retains its prior or fresh credit provenance. A
case with invalidated prior evidence can receive fresh skip credit only
from an eligible target execution with the exact case identity and the
current gate's reviewed skip condition and recorded label. A skip cannot
resolve an adverse failure.

An alias row has the common review fields, exact original XML `id`, `fullname`,
`name`, `classname`, `methodname`, target inventory `case` and exact
`discovery_name`. Tie it to retained identity evidence for that specific
execution. For a display collision, corroborate each mapped case independently
of XML ordering. Use an empty array for exact, unambiguous names.

### Review fields and differences

All review records include `reviewer`, `reference` and `rationale`. A reference
identifies the review or supporting evidence rather than recording a Boolean
approval. Both discovery and executions also require `runtime`, the hash of the
exact invocation array (`invocation_sha256`, using the supervisor's JSON
`signature`), and `generated_changes`. This object keys each recorded generated
input change by path with its applicability and restoration explanation.

An execution review also records the following fields.

- `assertions` describes assertion identity and any affected test contract.
- `runtime_dependencies` covers affected systems, shared authorities and transitive dependencies.
- `configuration` explains the mode, platform, invocation, fixture inputs and isolated product/save conditions.
- `source_changes` and `runtime_changes` map each changed Git path to its applicability rationale. Git verifies the exact changed path sets for differing commits.
- `tools_changes`, `original_changes` and `prepared_changes` record each exact changed tool key or input path against discovery, with the supported rationale. Use empty objects for identical evidence.
- `affected_cases` names cases whose dependencies make that execution inapplicable. If any supplied decision invalidates a case, the assessment requires applicable fresh evidence for it.

The output preserves original case and result identities, observations, credit,
source and execution provenance, evidence digests and review records. The
manifest is a reviewed input, and hashes bind byte identity. The reader
cannot prove completeness of a human's dependency analysis, effectiveness of
a fixture or assertion, authenticity of an arbitrary review reference, or
applicability outside the supplied inventory. Independent review checks those
claims, confirms relevant omitted or external adverse evidence was considered,
and decides whether the gate is eligible to use the combined assessment.
