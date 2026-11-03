"""Check hold sightlines exported by NaturalCliffChecks.Run (standard library only)."""
import argparse
import json
from pathlib import Path


def subtract(a, b):
    return tuple(x - y for x, y in zip(a, b))


def dot(a, b):
    return sum(x * y for x, y in zip(a, b))


def cross(a, b):
    return (a[1] * b[2] - a[2] * b[1],
            a[2] * b[0] - a[0] * b[2],
            a[0] * b[1] - a[1] * b[0])


def intersects(eye, direction, triangle):
    """Two-sided Moller-Trumbore intersection, limited to eye-to-hold segment."""
    a, edge1, edge2 = triangle
    perpendicular = cross(direction, edge2)
    determinant = dot(edge1, perpendicular)
    if abs(determinant) <= 1e-9:
        return False
    relative = subtract(eye, a)
    u = dot(relative, perpendicular) / determinant
    q = cross(relative, edge1)
    v = dot(q, direction) / determinant
    distance = dot(edge2, q) / determinant
    return u >= 0 and v >= 0 and u + v <= 1 and 0 < distance < 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("snapshot", nargs="?", type=Path,
                        default=Path(".local-work/natural-mesh.json"))
    args = parser.parse_args()
    snapshot = json.loads(args.snapshot.read_text())
    vertices = [tuple(p[axis] for axis in "xyz") for p in snapshot["vertices"]]
    indices = snapshot["triangles"]
    if not indices or len(indices) % 3 or not snapshot["holds"]:
        raise ValueError("Snapshot requires triangles and hold positions")
    triangles = []
    for i in range(0, len(indices), 3):
        a, b, c = (vertices[index] for index in indices[i:i + 3])
        triangles.append((a, subtract(b, a), subtract(c, a)))
    failures = []
    count = 0
    for hold, point in enumerate(snapshot["holds"]):
        target = (point["x"], point["y"], point["z"] - .08)
        for dx in (-.15, 0, .15):
            for dy in (-.15, .15, .35):
                eye = (dx, point["y"] + dy, 0)
                direction = subtract(target, eye)
                count += 1
                if any(intersects(eye, direction, triangle) for triangle in triangles):
                    failures.append((hold, dx, dy))
    print(f"View ray samples: {count}, occluded: {len(failures)}")
    if failures:
        print(failures[:15])
        raise SystemExit(1)


if __name__ == "__main__":
    main()
