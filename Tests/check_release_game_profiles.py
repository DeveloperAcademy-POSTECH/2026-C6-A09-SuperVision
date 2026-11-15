"""Verify the non-synthetic height-profile workspaces bundled by Release."""
from hashlib import sha256
from json import loads
from pathlib import Path

root = Path(__file__).resolve().parents[1] / "Native/Assets/ReleaseGameProfiles"
catalog = loads((root / "profiles.json").read_text())
assert catalog["schemaVersion"] == 1
profiles = {profile["id"]: profile for profile in catalog["profiles"]}
assert set(profiles) == {"petite", "short", "medium", "tall", "extraTall"}
expected = {
    "petite": ("height-145-left", "CA9494E9-FF61-4C71-8547-909E9A1D652A"),
    "short": ("height-155-left", "20D74BBD-3AFE-45DA-B77E-D21F9E242E11"),
    "medium": ("height-165-left", "7EC17810-8335-4418-AEBD-89C607120771"),
    "tall": ("height-175-left", "4BAC3761-90DD-4D25-9436-BA2E04EA43D1"),
    "extraTall": ("height-185-left", "DC389C75-339A-4F4B-BFD4-2D6ED316376B"),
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
print("RELEASE_GAME_PROFILE_CHECKS_PASSED: 145cm, 155cm, 165cm, 175cm and 185cm measured profiles")
