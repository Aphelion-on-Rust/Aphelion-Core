# Gameplay Toolkit (v0.0.4)

## Coroutines
```csharp
public sealed class Door : Component
{
    protected override void OnStart() => this.StartCoroutine(OpenSequence());

    IEnumerator OpenSequence()
    {
        PlaySound();
        yield return new WaitForSeconds(0.5f);          // game time (pauses with TimeScale = 0)
        yield return Slide(Transform, new Vector3(0, 2, 0), 0.4f);   // nested coroutine
        yield return new WaitUntil(() => PlayerIsNear);
        yield return null;                              // next frame
    }
}
var handle = scene.StartCoroutine(Routine());           // not tied to a component
handle.Stop();  yield return handle;                    // stop it / wait for it to finish
```
Waits: `WaitForSeconds`, `WaitForFrames`, `WaitUntil`, `WaitWhile`, `null`, another `Coroutine`, or a nested `IEnumerator`. Coroutines owned by a component end when its entity is destroyed.

## Controls: actions, axes, gamepad
```csharp
readonly InputMap _controls = new();     // instance field (not static, see hot reload note)
_controls.Action("jump").Key(Key.Space, Key.W).Button(GamepadButton.A);
_controls.Action("fire").Mouse(0).Button(GamepadButton.X);
_controls.Axis("move").Keys(Key.A, Key.D).Keys(Key.Left, Key.Right).Stick(GamepadAxis.LeftX);

if (_controls["jump"].WasPressed) Jump();
float x = _controls.GetAxis("move");     // -1..1, keyboard and stick combined, deadzone applied
```
Raw access: `Input.IsKeyDown/WasKeyPressed`, `Input.IsButtonDown(GamepadButton)`, `Input.Axis(GamepadAxis)`, `Input.Axis()` (WASD/arrows/d-pad/left stick as a vector), `Input.MousePosition`. `Input.GamepadConnected`. Rebind at runtime with `Action("jump").Clear().Key(newKey)`.

## Time scale and pause
`game.TimeScale = 0f` pauses physics, `Update`, tweens, coroutines and particles; rendering, the GUI and input still run (components' `Update` still gets called with `dt = 0`, so pause menus can listen for input). `0.2f` gives slow motion; `Time.UnscaledDeltaTime` gives real time. Reach the game from a module via `ctx.Game`.

## Pools
```csharp
var bullets = new EntityPool(scene, s => MakeBullet(s), prewarm: 32);
var b = bullets.Get(muzzlePosition);  ...  bullets.Release(b);   // deactivates instead of destroying
var lists = new ObjectPool<List<int>>(() => new List<int>(), onRelease: l => l.Clear());
```

## Random
```csharp
var rng = new Rng(seed: 1234);            // same seed => same sequence (replays, procedural levels, tests)
rng.Range(0f, 5f); rng.Range(1, 7) /* 1..6 */; rng.Chance(0.25f); rng.Pick(list); rng.Shuffle(list);
rng.InUnitCircle(); rng.OnUnitSphere();
```

## State machine
```csharp
enum Mode { Idle, Run, Jump }
var sm = new StateMachine<Mode>()
    .On(Mode.Idle, enter: () => anim.Play("idle"), update: dt => { if (moving) sm.Change(Mode.Run); })
    .On(Mode.Run,  enter: () => anim.Play("run"));
sm.Change(Mode.Idle);   // then call sm.Update(dt) every frame; sm.TimeInState, sm.Previous
```

## Prefabs (in code)
```csharp
readonly PrefabLibrary _prefabs = new();
_prefabs.Add("coin", (scene, pos) => { var e = scene.CreateEntity("Coin", pos); e.AddComponent<SpriteRenderer>(); return e; });
_prefabs.Spawn(scene, "coin", new Vector3(3, 1, 0));
```

## Window
`new GameConfig { Fullscreen = true, Resizable = false }`; F11 toggles fullscreen at runtime (`AllowFullscreenToggle = false` to disable). `camera.ScreenToWorld(Input.MousePosition, viewportSize)` / `WorldToScreen` for orthographic mouse picking (`viewportSize` = `ctx.Game.Renderer.ViewportSize`).

## Hot-reload note
Keep game-specific state in instance fields, not `static` fields: statics holding your lambdas or components would keep the previous (unloaded) game assembly alive. `PrefabLibrary` and `InputMap` are deliberately instance classes for this reason.
