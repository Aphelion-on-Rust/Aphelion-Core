# Unity Component Parity (v0.0.4-alpha)

Based on the Unity built-in component catalog. ✅ implemented · 🟡 partial · ⏳ planned · ➖ not planned.

## 1. Transforming
| Unity | Aphelion | |
|---|---|---|
| Transform | `Transform` (on every Entity) | ✅ |
| RectTransform | – | ⏳ with UI (0.0.4) |

## 2. Physics 3D
| Unity | Aphelion | |
|---|---|---|
| Rigidbody | `Rigidbody3D` (linear; no contact torque) | 🟡 |
| Box/Sphere/Capsule/Mesh/Terrain Collider | `BoxCollider`, `SphereCollider`, `CapsuleCollider`, `MeshCollider`, `TerrainCollider` | ✅ |
| (extra) | `CylinderCollider`, `ConeCollider`, `PrismCollider`, `ConvexHullCollider` | ✅ |
| CharacterController | `CharacterController3D` | ✅ |
| WheelCollider | – | ⏳ |
| Character/Hinge/Fixed/Spring/ConfigurableJoint | – | ⏳ (0.0.5) |
| ConstantForce | `ConstantForce3D` | ✅ |

## 2. Physics 2D
| Unity | Aphelion | |
|---|---|---|
| Rigidbody2D | `Rigidbody2D` | 🟡 |
| Box/Circle/Capsule/Polygon/Edge/Composite Collider2D | same names with `2D` | ✅ (Composite = convex parts) |
| Joints 2D | – | ⏳ |
| ConstantForce2D | – | ⏳ |

## 3. Graphics
| Unity | Aphelion | |
|---|---|---|
| MeshFilter + MeshRenderer | `MeshRenderer` (holds the mesh) | ✅ |
| SkinnedMeshRenderer | – | ⏳ |
| SpriteRenderer | `SpriteRenderer` | ✅ |
| TilemapRenderer / Tilemap | `Tilemap` + `TileSet` (orthogonal) | ✅ |
| SpriteShapeRenderer | – | ⏳ |
| Camera | `Camera` (ortho + perspective) | ✅ |
| Light (Dir/Point/Spot/Area) | `Light` | ✅ (shadows pending) |
| LightProbeGroup | `LightProbeGroup` + baking | ✅ |
| LightProbeProxyVolume | – | ⏳ |
| ReflectionProbe | `ReflectionProbe` + baking | 🟡 (no shader sampling yet) |
| ParticleSystem | `ParticleSystem` (CPU, sprites) | 🟡 |
| VFX Graph | – | ➖ |
| Trail/LineRenderer | – | ⏳ |
| Skybox | `Camera.ClearColor` only | ⏳ |
| Projector, LensFlare | – | ➖ / ⏳ |
| LODGroup | `LodGroup` | ✅ |
| BillboardRenderer | sprites face the camera by construction | 🟡 |
| Shader Graph | code-only `ShaderGraph` | ✅ |

## 4. UI & Input
| Unity | Aphelion | |
|---|---|---|
| Canvas, Button, Text, Slider, Toggle (uGUI) | `Gui` immediate-mode: Label/Button/Checkbox/Slider/Panel | 🟡 (no layout containers/text input yet) |
| EventSystem, raycasters | `Input`, physics queries | 🟡 |
| TextMeshPro | `TextRenderer` (bitmap font), `DebugOverlay` | 🟡 (TTF/SDF in 0.0.3) |
| UIDocument (UI Toolkit) | – | ➖ |

## 5. Audio
| AudioListener / AudioSource | `AudioListener`, `AudioSource` (2D/3D, loop, pitch, groups) | ✅ |
| AudioMixer | `Sound` groups + master volume | 🟡 |
| Audio filters, reverb zones | – | ⏳ |

## 6. Animation
| Animator (sprite clips) | `Animator2D` + `SpriteClip` | 🟡 (no state-machine graph yet) |
| Animation (legacy) / PlayableDirector | – / `TweenSystem` for code-driven motion | ⏳ |

## 7. AI & Navigation
| Unity | Aphelion | |
|---|---|---|
| NavMeshAgent | `IsoAgent` + `AStar` (grid) | 🟡 |
| NavMeshObstacle / OffMeshLink | `IsoGrid.SetBlocked` / – | 🟡 / ⏳ |

## 7b. Scripting helpers
| Unity | Aphelion | |
|---|---|---|
| Coroutines (`StartCoroutine`, `WaitForSeconds`, …) | `Aphelion.Coroutines` | ✅ |
| Input System actions / gamepad | `InputMap`, `GamepadButton/Axis` | ✅ |
| `Time.timeScale` | `Game.TimeScale` | ✅ |
| ObjectPool | `ObjectPool<T>`, `EntityPool` | ✅ |
| Prefabs | `PrefabLibrary` (code factories) | 🟡 |

## 8. Misc
VideoPlayer ➖ · WindZone ⏳.
