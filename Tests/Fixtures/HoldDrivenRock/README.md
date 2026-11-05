# Final fitted geometry inputs

The two synthetic course snapshots use `dyno-game-terrain-fixture/2`. They were
exported by the separate generated-game integration's Unity Play check on
2026-11-05. This terrain change does not generate or alter the courses.

`contact` is the final fitted front contact, `orientation` preserves the holder
rotation, `corners` contains all eight fitted bounds corners (rear corners 4–7),
and `mount` is the authoritative backing plane point after the existing 8mm
mount overlap. `minimumSummitHeight` and summit edge/landing positions are kept
as separate inputs. These snapshots contain synthetic data, not patient data.

Exact input hashes and test environments are recorded in
`../../HoldDrivenRock/evidence.json`. The runtime host's eight conservative
unfitted fixtures are additional local integration evidence, not substitutes for
these fitted inputs. They are not required to run the committed test suite.
