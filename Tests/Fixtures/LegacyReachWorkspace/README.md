# Legacy reach workspace fixtures

These are synthetic v2 and v3 raw/workspace pairs exported from the retired
measurement flow. `python3 Tests/check_unaffected_reach.py` reads and validates
them without starting a measurement. Pass `--output <folder>` to also unpack
the original JSON for `UnaffectedReachReaderChecks.Run` in Unity.
