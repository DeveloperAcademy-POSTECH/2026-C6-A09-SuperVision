# Reusable Climbing Hold

Use this hierarchy for every new hold. Keep gameplay data on the root and replace only `Visual` when the model changes.

```
Hold_Base                        # ClimbingHold + HoldFeedbackController + HoldPlacementAuthoring + Collider
├── Visual                      # model root; may contain any number of renderers
├── Audio Source                # optional 3D AudioSource
└── ContactDust                 # optional ParticleSystem
```

## Fast placement workflow

1. Duplicate `Hold_Base.prefab`, then add the new model beneath its `Visual` child. The prefab already contains `ClimbingHold`, `HoldFeedbackController`, and **Hold Placement Authoring**.
2. Place the model below a child called `Visual` and assign that child to **Visual** in the component.
3. Set the hold ID, left/right hand, grab area, and `HoldStyle_Default` (or a duplicated visual profile). Give every playable hold a unique ID.
4. Press **Build / Update Hold** in the Inspector. It wires visual feedback and fits a `SphereCollider` when there is no manually authored collider. Use **Visual Bounds** for automatic model-sized grabs, or **Root Collider** for a designer-authored grab volume.

`SwiftReachCourse` uses the same surface-distance calculation for contact and release. Its **Release Completion Mode** can be set to **Any Direction** for natural release, or **Pull Direction Only** to ignore sideways tracking jumps.

## Runtime placement from code

Course-generation code should call `HoldRuntimeSpawner.SpawnAndRegister` with `Hold_Base.prefab`. It configures the ID and hand before the hold chooses its stable-random model, then refreshes the same feedback used by manually placed holds.

```csharp
ClimbingHold hold = HoldRuntimeSpawner.SpawnAndRegister(
    reachCourse,
    holdBasePrefab,
    holdParent,
    localPosition,
    Quaternion.identity,
    Vector3.one,
    "CourseA_H05",
    HoldHand.Left);
```

`SpawnAndRegister` adds the result to `SwiftReachCourse`, so hand filtering, grab evaluation, state colors, dust, sound, chalk, and completion all work without updating the course's Inspector array. `Spawn` remains available for decorative holds or systems that register holds themselves. `SpawnAndRegister` resolves duplicate IDs to a unique suffix such as `CourseA_H05_02`.

For data-driven generation, keep each placement in a `HoldSpawnDefinition` and use the matching overload:

```csharp
HoldSpawnDefinition definition = new HoldSpawnDefinition {
    prefab = holdBasePrefab,
    holdId = "CourseA_H06",
    requiredHand = HoldHand.Right,
    grabArea = HoldGrabArea.VisualBounds,
    localPosition = localPosition,
    localEulerAngles = new Vector3(0f, 15f, 0f),
    localScale = Vector3.one
};
HoldRuntimeSpawner.SpawnAndRegister(reachCourse, holdParent, definition);
```

Keep `VisualBounds` for a quick model-sized range. Use `RootCollider` when the root's collider is the intended volume. For a narrow, concave, or unusually shaped hold, add a simplified child `MeshCollider` or `BoxCollider`, assign it to **Custom Grab Collider**, and select `CustomCollider`; its actual closest surface becomes the grab range.

The component keeps the placement data in one Inspector. To change a model later, replace the contents of `Visual`, reassign the profile if necessary, then press **Build / Update Hold** again. A custom `BoxCollider` or `MeshCollider` is intentionally preserved rather than overwritten.

On a successful grab, `HoldFeedbackController` emits chalk dust and blends the chalk-contact texture directly onto the hold using `HoldChalkSurface.shader`. The mark cannot extend outside the model silhouette and is cleared when the course restarts. The shader preserves the model's base-map, base color, tiling, and normal-map data when it adds the chalk layer.

## Advanced/manual workflow

1. Duplicate an existing hold root or create the hierarchy above.
2. Drag the new mesh/model under `Visual`; never put it on the root.
3. In `HoldFeedbackController`, assign the `Visual` child and use **Refresh Visual Model and Profile**.
4. Create a `SuperVision/Climbing/Hold Visual Profile` asset to change surface materials and feedback colors. Assign the same profile to matching holds, or duplicate it to create a variant.

The root's collider stays stable when models, materials, or visual scale change.

Existing legacy holds that still have their mesh on the root are also supported: they receive profile materials and state colors, but do not scale, so their collider remains stable. Use the hierarchy above for new or remodeled holds.
