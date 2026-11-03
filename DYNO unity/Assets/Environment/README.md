# Climb Environment

Open `ClimbEnvironment.prefab` and edit its **Forest Climb Environment** component to tune the climbing background.

- **Skybox**: 360 forest panorama material. Replace this to use another panorama.
- **Atmosphere**: fog can be disabled or adjusted without code changes.
- **Ambient light**: colors and intensity affect the procedural cliff and hold lighting.
- **Forest floor**: `Terrain Data`, `Terrain Material`, and `Terrain Position` use the unmodified values from `Lv_Forest`. `Align Floor To Cliff Base` moves the whole visual environment only on Y so the ground meets the generated cliff's bottom edge. Do not move the referenced Terrain Layer folders independently.
- **Forest lighting**: directional light and the global volume profile reproduce the source scene lighting.
- **Cliff-base rocks**: five mossy rocks make a natural perimeter around the climbing wall. Their X/Z positions are wall-relative, and `Snap To Floor` makes each one follow the terrain height. They contain no holds, logos, or gameplay components.

The profile is instantiated only during a climbing run. It restores the previous skybox, fog, and ambient settings when the run ends. The black pre-game transition remains in place; forest floor, rocks, and skybox become visible as the course is revealed.
