"""Verify the non-synthetic height-profile workspaces bundled by Release."""
from hashlib import sha256
from json import loads
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "Native/Assets/ReleaseGameProfiles"
catalog = loads((root / "profiles.json").read_text())
assert catalog["schemaVersion"] == 1
profiles = {profile["id"]: profile for profile in catalog["profiles"]}
assert set(profiles) == {"medium", "tall"}
expected = {
    "medium": ("height-165-left", "7EC17810-8335-4418-AEBD-89C607120771"),
    "tall": ("height-175-left", "4BAC3761-90DD-4D25-9436-BA2E04EA43D1"),
}
for profile_id, (resource, attempt_id) in expected.items():
    profile = profiles[profile_id]
    assert profile["resource"] == resource
    data = (root / f"{resource}.json").read_bytes()
    assert sha256(data).hexdigest() == profile["workspaceSHA256"]
    workspace = loads(data)
    assert workspace["attemptID"] == attempt_id
    assert workspace["isSynthetic"] is False
    assert workspace["workflowStatus"] == "completed"
    assert workspace["measurementProtocol"] == "affected-three-plane-v1"
    affected = next(arm for arm in workspace["arms"] if arm["hand"] == workspace["affectedSide"])
    assert affected["workflowStatus"] == "completed"
    assert affected["workspace"] is not None
    assert affected["assumedRegion"]["parameters"]["maximumCenterExtrapolationFraction"] == 0.3
    assert affected["boundaryModel"]["status"] == "partial"
    assert affected["boundaryModel"]["bins"]
print("RELEASE_GAME_PROFILE_CHECKS_PASSED: 165cm and 175cm measured profiles")
