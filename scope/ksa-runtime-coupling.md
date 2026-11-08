# Scope — KSA Runtime Coupling

> The KSA touchpoints that are **not** `/sim` reads or writes: how gatOS plugs into the game process
> (StarMap lifecycle, Harmony patches), the threading phases that govern when KSA is touched, the
> coordinate frames & numerics it shares, the reflection accessors the compiler can't guard, the churn
> machinery, and the mod-ecosystem ABIs (purrTTY/StarMap/ModMenu — *not* KSA game state, listed for
> completeness). A KSA update can break the Harmony hook targets, the Brutal numerics, and the reflection
> fields; everything else here degrades gracefully or is decoupled.

---

## Lifecycle (StarMap hooks)

`gatOS.GameMod/Mod.cs` is `[StarMapMod]`. These attributes are the **complete** StarMap ABI (a loader
contract, not KSA game state):

| Hook | gatOS method | What runs | KSA touch |
|---|---|---|---|
| `[StarMapImmediateLoad]` | `OnImmediateLoad` | nothing (renderer not live) | none |
| `[StarMapAllModsLoaded]` | `OnFullyLoaded` | asset validation, config, build `/sim` stack + transports, `VmHost`/broker (no boot), register `"gatos"` shell, **install Harmony hooks** | install-time only |
| `[StarMapBeforeGui]` | `OnBeforeUi(dt)` | sets the "ran this frame" latch, then `DrivePerFrame(dt)` = `SampleTelemetry` → `TickSchedules` → `DrainCommands` (**Frame phase**) → `DriveAudio` → `UpdateThugLife` | reads + Frame writes |
| `[StarMapAfterGui]` | `OnAfterUi(dt)` | `DrivePostSolver(dt)` = `DriveWelds(dt)` → `DriveIvaPhysics(dt)` (both **game-thread mutations**, run first and independently of the UI, each self-gated to a no-op when its registry is empty) then `DrawGameUi()` (ImGui status window) | weld `Teleport` + IVA SubPart poses + ImGui |
| `[StarMapAfterOnFrame]` | `OnAfterFrame(t, dtPlayer)` | **the F2 fallback hook (C0.1)** — a postfix on `Program.OnFrame`: when GUI hooks were skipped it completes the per-frame non-camera drivers. The main-viewport prefix has already sampled/ticked/drained when available, so the latch prevents a double step | F2 fallback only; no camera pose write |
| Harmony prefix/postfix: `GameViewport.OnFrame(double)` (`Viewport.OnFrame` through 5348) | `CameraViewportPatch` | Bound strictly by `ReferenceEquals(viewport, Program.MainViewport)`. Prefix samples, advances schedules, drains frame commands and applies the camera after simulation advance; original method runs controller + `Camera.OnFrame`; postfix publishes the final clamped transform | same-render camera ownership + applied read-back |
| `[StarMapUnload]` | `Unload` | `TeardownGameCheats` (dispose `PaintManager` — which restores every clutter-texture slot and drops every sticker, unpatching `gatos.stickers` and freeing its pipeline/mesh/descriptors/bindless slots after a `WaitIdle` — then clear welds, restore/unpatch IVA + thug_life + always_render, FX pristine restore, audio shutdown, `ScheduleStore.Clear()`, `CameraDirector.Shutdown()`), remove hooks, stop serial, dispose broker/servers (bounded) | cheat/camera/schedule teardown + uninstall |

The game-coupled hook bodies live in the partial `Game/Mod.Game.cs` and are `[MethodImpl(NoInlining)]`
partial methods, so a missing KSA assembly fails at the *call site* (caught) rather than JIT of the
caller — the whole solution still builds without the game DLLs (AGENTS.md dependency rule).

### The `DrawUI` / F2 hook change (C0.1) — the third StarMap hook {#f2-hook}

**Both GUI hooks are F2-gated, and that used to stop gatOS dead.** StarMap implements
`[StarMapBeforeGui]` as a prefix on `Program.OnDrawUiFrame` and `[StarMapAfterGui]` as a postfix on
`Program.OnDrawUiViewports`; the **only** call site of each sits inside `Program.OnFrame`'s
`if (DrawUI)` block, and **F2 toggles `DrawUI`**. So with the UI hidden the telemetry sampler, the
command drain, the audio tick, the thug-life anchor updater, the welds driver and the IVA physics
driver all simply stopped running — silently, for as long as the player kept the UI off. That is
unacceptable for a mod whose whole point is a camera and a scriptable sim.

**The fix adds a third StarMap hook and splits the two bodies.** `[StarMapAfterOnFrame]
Mod.OnAfterFrame` is a postfix on `Program.OnFrame` itself — outside the `if (DrawUI)` block, so it
runs unconditionally, exactly once per rendered frame. The GUI hooks' work was factored into
`Mod.DrivePerFrame` (sample → schedules → drain → audio → thug_life) and `Mod.DrivePostSolver`
(welds → IVA physics), and `OnAfterFrame` re-runs **both, in their original order, only when the GUI
hooks did not** — decided by a plain boolean latch that `OnBeforeUi` sets and `OnAfterFrame` clears.
`DrawGameUi()` is deliberately **not** re-run: with `DrawUI` false there is no ImGui frame to draw
into. `DriveCamera` then runs unconditionally, after both (see [#camera-driver](#camera-driver)).

Two implementation notes a future reader will otherwise re-derive: the latch is used **instead of a
frame-number comparison** because this half of the partial class must still compile with no KSA
assemblies present (`Program.FrameNumber` is unreferenceable there) *and* because `FrameNumber` is
incremented before the postfix fires, so an equality test would not suppress the duplicate run anyway.
And with the UI visible `OnAfterFrame` does nothing but clear the latch and drive the camera — the
normal path is unchanged, which is why this carries no measurable cost.

**Break impact.** `[StarMapAfterOnFrame]` is a **StarMap loader ABI**, not KSA game state — a KSA
update cannot move it; a StarMap update that dropped the attribute would fail the build. The hazard is
the *semantic* one: if StarMap ever moved `[StarMapBeforeGui]`/`[StarMapAfterGui]` out of the
`if (DrawUI)` block, the latch would keep everything correct (the drives simply never stand in), so the
change is safe in both directions.

---

## Harmony patches (the four permanent KSA hook targets) {#threading-phases}

gatOS installs **four permanent** Harmony patches, all via `AccessTools.Method(...)` with a null-check
and try/catch (or a degrade-to-no-injection transpiler) so a missing/renamed target **disables that one
feature with a logged warning instead of crashing** (**four** further dynamic instances — `gatos.iva`
for the IVA cheat, `gatos.thug_life` for the world-space quad cheat, `gatos.always_render` for the
per-vessel render-distance override, and `gatos.stickers` for the projected-decal pass — are each
installed only while their feature is active; see below. `gatos.thug_life` and `gatos.stickers` are
gatOS's **two** render-thread draw injections and are deliberately separate Harmony instances on
separate methods, so an unpatch of one cannot disturb the other). Since 5638 a further **permanent**
instance, `gatos.inline_guard`, pins every lazily patched target non-inlinable at load — see
[the inline guard](#inline-guard):

| Patch | KSA target | Decomp file | Purpose | If target moves |
|---|---|---|---|---|
| Solver-drain **prefix** (`Priority.First`) | `Universe.ExecuteNextVehicleSolvers` | `KSA/Universe.cs` | drains `CommandPhase.Solver` commands inside the vehicle-solver step (`Mod.DrainSolverCommands`) | solver-phase commands (attitude/frame/target, burn, refills) never drain; logged once |
| Menu **postfix** | `Program.DrawProgramMenusHook` | `KSA/Program.cs` | draws the fallback top-level "gatOS" menu when the ModMenu mod is absent; also calls `((IGameViewportLifecycle)Program.MainViewport).SetMenuBarInUse(true)` (5402 — the `MenuBarInUse` field became a read-only property whose writer is the explicit `IGameViewportLifecycle` interface, exactly what `Program.DrawMenuBar` itself calls), `ModLibrary.Find("ModMenu")` | gatOS menu only reachable via ModMenu; logged once |
| Screen-stream capture **transpiler** (`DisplayRenderPatch`) | `Program.RenderGame` — inserts a call before the frame's final 1-arg `Brutal.VulkanApi` `End()` | `KSA/Program.cs` | records the `/sim/display` capture into the engine's own frame command buffer (see [the capture section](#display-capture)) | no `End()` site found → **no injection** (stream dark, warning logged); the method is never corrupted |
| UI-coverage-mask **prefix** (`DisplayRenderPatch.UiPixelCullingPrefix`) — **new at 2026.8.22.5348** | `GameSettings.UiPixelCulling()` | `KSA/GameSettings.cs` (+ `KSA/UiCoverageMaskSystem.cs`, `KSA/PrePassRenderer.cs`) | reports UI pixel culling **off while the stream is live**, so `/sim/display` captures complete frames instead of the local player's window chrome punched out as unshaded black (rev 5283, see [the capture section](#display-capture)) | best-effort: `InstallUiCullingSuppression` warns and returns; the stream still runs, it just carries UI-shaped holes |

**Risk: Medium.** Neither target appears in the 4680→4750 changelog and `Game/Mod.Game.cs` compiled
clean against 4750. These are the non-`/sim` KSA members most worth re-checking on any update (a rename
won't fail the build for the *patched method name string* if it's via `nameof` — it is, so a rename
**would** fail the build here; a signature change to `ExecuteNextVehicleSolvers` could silently change
when the prefix fires). Re-verified 2026-07-03 against `2026.7.3.4826`:
`Universe.ExecuteNextVehicleSolvers(double, SimStep)` at `Universe.cs:1660` and
`Program.DrawProgramMenusHook()` at `Program.cs:3379` — signatures **and bodies** unchanged;
`Program.RenderGame`'s two-`End()` structure is identical (shifted ~12 lines, absorbed by the
pattern-matching transpiler); the solver's FlightComputer snapshot/restore window
(`VehicleUpdateState`/`VehicleUpdateTask` prepare/apply) is preserved, so the Solver phase stays valid.
Re-verified 2026-07-14 against `2026.7.5.4892`: `Universe.cs` untouched by the 4826→4892 diff
(`ExecuteNextVehicleSolvers` still `Universe.cs:1660`); `Program.DrawProgramMenusHook()` at
`Program.cs:3417`, same shape (its interior swaps the `Staging` window class for `ResourceGroups` —
irrelevant to the postfix); `Program.RenderGame(AcquiredFrame, double)` at `Program.cs:3965` gained an
interior underwater-render call, but the transpiler anchors on the method's **final** 1-arg
`Brutal.VulkanApi` `End()` — injection site unaffected; the FC snapshot/restore window moved to
`VehicleUpdateData.Prepare` (`NewFlightComputer.CopyFrom(flightComputer)`, `VehicleUpdateData.cs:87`) +
apply at `Vehicle.cs:1991` (`FlightComputer.CopyFrom(updateData.NewFlightComputer)`) — same discipline,
Solver phase stays valid. Re-verified 2026-07-16 against `2026.7.6.4939`: the whole `Universe.cs` diff
is log-line renumbering (`ExecuteNextVehicleSolvers(double, SimStep)` still `Universe.cs:1660`);
`Program.DrawProgramMenusHook()` at `Program.cs:3453`, same shape; `Program.RenderGame` gained interior
volumetric-plume-trail + `GizmosRenderer` calls but its **tail is byte-identical** (final
`commandBuffer2.End()` + preceding transitions), so the final-`End()` injection site and its
image-layout assumption both hold; `FlightComputer.cs`/`VehicleUpdateData.cs` untouched (the
`VehicleUpdateTask.cs` changes are additive off-rails-while-animating + tank transfers) — Solver phase
stays valid. Re-verified 2026-07-22 against `2026.7.8.4980`: `ExecuteNextVehicleSolvers(double, SimStep)`
byte-identical at `Universe.cs:1660`; `Program.DrawProgramMenusHook()` moved to `Program.cs:3635`, same
no-arg instance shape; `Program.MainViewport` (`:433`) and `ModLibrary.Find(string)` (`:173`) unchanged;
`FlightComputer.CopyFrom` gained one line — it now also copies the new `RCSMode` field (`:128`) — so the
snapshot/restore window still captures everything gatOS mutates, Solver phase stays valid.
Re-verified 2026-07-24 against `2026.7.9.5018`: `Universe.cs` is **byte-identical**
(`ExecuteNextVehicleSolvers(double, SimStep)` still `:1660`), as is `FlightComputer.cs`;
`Program.DrawProgramMenusHook()` moved to `Program.cs:3690` (same no-arg instance shape),
`Program.MainViewport` to `:439`, `ModLibrary.Find(string)` to `:175` — all resolve by name via
`AccessTools`, so the line moves are cosmetic. **`Program.RenderGame`'s body is byte-identical**
(`Program.cs:4238`), so the `/sim/display` transpiler's final-`End()` injection site and its
image-layout assumption are untouched. `VehicleUpdateData.cs`/`VehicleUpdateTask.cs` changed only to
carry `ISubstanceStore[] SubstanceStores` alongside tanks (rev 4992, solid motors) — nothing gatOS
binds.

**Re-verified 2026-08-05 against `2026.8.5.5168`** — this is the pass where `Program.RenderGame`
finally *did* change, so the assumptions above were re-derived rather than re-asserted. Rev 5154 moved
offscreen rendering onto Vulkan **dynamic rendering**, rewriting the body (275 → 233 lines: the
`BeginRenderPass`/`EndRenderPass` pair around the scene became
`_offscreenTarget.BeginRendering`/`EndRendering`, and the explicit `TransitionImages2` calls became
`BarrierBatch`). Both transpiler preconditions nevertheless **still hold**:

- **The injection anchor survives.** The transpiler deliberately matches the *last* 1-arg
  `Brutal.VulkanApi` `End()` rather than a fixed offset; `commandBuffer2.End()` is still the final call
  (`Program.cs:4320`), still after `EndRenderPass()` — i.e. outside any render pass.
- **The layout assumption survives.** `commandBuffer2.PipelineBarrier2(_offscreenTarget.ColorImage,
  ImageBarrierInfo.Presets.SampledReadVfc)` (`:4312`) still leaves the offscreen colour image in
  `ShaderReadOnlyOptimal` at that point, and **the new CMAA2 pass (rev 5156) does not disturb it** —
  `Cmaa2Renderer` renders into its own `_sceneLdrTarget` and only *samples* the offscreen image
  (`Cmaa2Renderer.cs:166,319,324`), so the state is identical whether AA is off, MSAA, or CMAA2.
- **The captured image is still the right one.** `Program.MainViewport.OffscreenTarget` is assigned
  directly from `Program._offscreenTarget` (`Program.cs:1385`), so `FrameCapture`'s per-viewport read
  and the global barrier above refer to the same object — as before.

The one required change was nullability: `KSA.Rendering.RenderTarget.ColorImage` is `RenderImage?`
(a depth-only target has no colour), so `FrameCapture` now returns early instead of dereferencing it.
`Universe.ExecuteNextVehicleSolvers`, `Program.DrawProgramMenusHook`, `Program.MainViewport` and
`ModLibrary.Find` are all unchanged in shape and still resolve by name.

**Re-verified 2026-08-11 against `2026.8.19.5261`** (revs 5169–5258, 90 commits). **Every Harmony hook
target is signature-identical**, despite revs 5208–5216 rewriting the whole vehicle-update threading
model: `Universe.ExecuteNextVehicleSolvers(double, SimStep)` (`Universe.cs:1796`),
`Program.DrawProgramMenusHook()` (`Program.cs:3669`), `Program.RenderGame(AcquiredFrame, double)`
(`:4206`), `SuperMeshRenderSystem.RenderMainPass(CommandBuffer)` (`:332`),
`Vehicle.GetWorldMatrix(Camera)` (`:3516`), `Vehicle.UpdateRenderData(Viewport,int)` (`:3529`),
`Viewport.OnFrame(double)` (`:141`), `PartModel.AddInstance(PerInstanceData,Viewport,int)` (`:376`),
`Program.MainViewport` (`:458`), `ModLibrary.Find(string)` (`:177`).

- **Both `/sim/display` transpiler preconditions still hold.** `commandBuffer2.End()` is still the
  final 1-arg `Brutal.VulkanApi` `End()` in `RenderGame`, and
  `PipelineBarrier2(_offscreenTarget.ColorImage, SampledReadVfc)` still sits 8 lines above it — the
  same shape as 5168, so both the injection anchor and the `ShaderReadOnlyOptimal` layout assumption
  are intact. `MainViewport.OffscreenTarget = _offscreenTarget` moved to `Program.cs:1442`, so
  `FrameCapture` still reads the object the barrier refers to.
- **`SuperMeshRenderSystem.cs` changed for the first time since 5018** — but neither change reaches the
  `thug_life` postfix. Rev 5241 added `Program.SetViewport(commandBuffer)` to the head of four render
  methods (including `RenderMainPass`, `:359`) to fix a stale viewport in supersampled screenshots;
  **gatOS already calls `Program.SetViewport(cmd)` itself** before drawing the quad
  (`ThugLifeQuadRenderer.cs:271`), so this is KSA converging on what the quad already did. Rev 5236
  flipped the private `DescriptorDynamicOffset` from `ByteSize.Zero` to `null` (a Vulkan-validation
  fix) — an internal member of the system's own context struct that gatOS does not touch. The
  postfix still runs inside `OffscreenTarget.BeginRendering(…)`/`EndRendering(…)`
  (`Program.cs:4308/4350/4357`), and the `UnlitMeshVert`/`UnlitMeshFrag` keys,
  `RenderingPresets.ReverseZDepthStencil.DepthTestWrite` and
  `RenderTarget.SetupGraphicsPipeline(ref VkGraphicsPipelineCreateInfo)` are all unchanged.
- **The solver-drain rename is mechanical, the lifecycle underneath is not.**
  `JobSystems.VehicleSolvers` (a many-runner `JobScheduler`) became `JobSystems.VehicleSolver` (a
  single orchestrator) plus a new `DynamicWorkerPool VehicleWorkerPool`; `VehicleUpdateTask` is now the
  overall orchestrator with `PhysicsBubble`s as parallel islands (rev 5215). `VehicleSolver.Wait()` is
  still the correct and sufficient drain for `WeldManager.Update`/`IvaPhysicsManager.Update` — the pool
  is joined inside the task by a `using`-scoped `ParallelBatch`, and KSA's own `PrepareFrame` drains
  exactly this way. ⚠️ **Live-only risk:** `Vehicle.Teleport` now detaches via the **object-pooled**
  `PhysicsBubble` (`RemoveFromBubble`; pooling added rev 5220, stale-handle crash fixed rev 5237), so
  the per-frame weld teleport drives a pooled bubble split/merge every tick.
- **`Universe.GetElapsedSimTime()` was removed** (rev 5211) — the schedule tick, audio event stamps,
  `KsaCatalog`, `FxReflect` and the sampler now read `Universe.GetElapsedSeconds()`; `WeldEngine` still
  stamps with `Universe.GetJobSimStep(dt).NextTime`, whose body is unchanged apart from the
  `SimTime`→`UniverseTime` type, so the next-tick rationale holds verbatim.
- **Frames and numerics unchanged**: the whole `Brutal.Numerics` decomp tree is byte-identical across
  the two builds.

**Re-verified 2026-08-23 against `2026.8.22.5348`** (revs 5262–5348, 85 commits). **Zero compile
breaks this pass** — and, for the first time, every Harmony target and reflection accessor was
confirmed against the **shipping 5348 binaries** rather than the decomp, via a `MetadataLoadContext`
member-surface diff of both DLL sets (63 of 470 referenced types changed shape; see
[`ksa-assets-and-versions.md#5348-pass`](ksa-assets-and-versions.md#5348-pass)). All targets resolve,
and all are still single-overload where gatOS relies on that:
`Universe.ExecuteNextVehicleSolvers(double, SimStep)`, `Program.DrawProgramMenusHook()`,
`Program.RenderGame(AcquiredFrame, double)`, `Viewport.OnFrame(double)`,
`SuperMeshRenderSystem.RenderMainPass(CommandBuffer)`, `RenderTarget.ResolveAttachments(CommandBuffer)`,
`PartModel.AddInstance` / `PartModelDynamic.AddInstance`, `PartModelModule.UpdateRenderData` /
`PartModelDynamicModule.UpdateRenderData`, `Vehicle.GetWorldMatrix(Camera)`,
`Vehicle.UpdateRenderData(Viewport,int)`, `ShaderModuleUtils.FromFile`, `ModLibrary.Find` — plus the
**new** `GameSettings.UiPixelCulling()` (row above).

- **The solver hook is unchanged in every respect that matters.**
  `Universe.ExecuteNextVehicleSolvers(double, SimStep)` — same signature, **still the only overload**,
  **still one call site**, still on the main thread, still once per frame in the same slot, and the
  gatOS prefix still runs before `RemoveEligibleVehicles` / `PrepareVehicleWorkers` / `PrepareFrame`.
  The multithreading revs **5331/5339** introduced is **inside the job the method queues**, not in the
  method. Worth recording explicitly: this target is resolved through `nameof(...)` on a real symbol,
  so it is **compile-checked** — it was never in the silent-failure class. (`DisplayRenderPatch`'s
  `"RenderGame"` string literal *is*.)

- ⚠️ **NEW THREADING HAZARD — the most important runtime finding of this pass, and it is fixed.**
  Revs **5331/5339** moved physics-bubble ownership entirely into `VehicleUpdateTask`. Its `Run()` now
  performs `TrimBubbles()` / `IntakeOrphans()` / `MergeBubbles()` / `SplitBubbles()` — structural
  bubble-list **and object-pool** mutation — **on the solver thread**. The main-thread equivalents
  `Universe.{MergeVehicleTasks,TrimPhysicsBubbles,AddVehiclesToTasks}` and the field
  `Universe._physicsBubbles` are all **deleted**.
  `debug.teleport` and `debug.impulse` both reach `Vehicle.Teleport` → `RemoveFromCurrentBubble()` →
  `PhysicsBubble.RemoveVehicle`, which does `_vehicleStates.Remove(...)`, bumps `TopologyVersion` and
  calls `ConstraintSim.RemoveVehicle`. They were **Frame-phase**.
  **Timing proof.** `Program.PrepareFrame` opens with `JobSystems.VehicleSolver.Wait()`
  (`KSA/Program.cs:2010`) and queues the job near its end (`:2047`). The job is therefore **in flight
  from the tail of `PrepareFrame` until the next frame's `Wait()`** — i.e. across the whole GUI phase,
  which is exactly where the Frame lane drains (`OnBeforeUi`). The engine states the invariant itself:
  `VehicleUpdateTask.SyncWindowBubbles` throws `InvalidOperationException` unless the task is idle.
  **Fix:** both actions moved into `SimCommand.SolverActions`. gatOS's solver prefix runs *after* that
  `Wait()` and *before* the job is re-queued — the one provably safe window. Four test fixtures that
  had encoded the old "teleport is Frame-phase" rationale were updated alongside it.
  Welds are unaffected: `WeldManager.Update` already calls `JobSystems.VehicleSolver.Wait()` first.

- ⚠️ **Recorded, NOT fixed — a pre-existing race in the same window.** `StagingActuator.Stage` calls
  `vehicle.UpdateAfterPartTreeModification()` (which mutates `PhysicsStates` and runs
  `UpdateCollisionGeometry()`) from the **Frame** lane. Revs 5331/5339 did not widen it, and its
  severity is lower than the bubble-list mutation above, so it was left alone deliberately rather than
  overlooked. It is the next candidate if staging ever shows non-deterministic physics.

- **`Vehicle.Teleport(Orbit?, doubleQuat?, double3?)` itself is unchanged** — signature and
  null-semantics preserved; the only body delta is the `RemoveFromCurrentBubble()` refactor.
  `Universe.GetJobSimStep` is **zero-diff**, so `WeldEngine`'s `NextTime` rationale holds exactly.

- **Render-side targets:** `RenderMainPass` is now wrapped in
  `using (commandBuffer.TagRegion(Profiler.GpuTag.MeshRendererV2))` — a postfix runs after the
  `finally`, so the `thug_life` quad draws are attributed outside that GPU tag. **Profiler attribution
  only.** The `/sim/display` transpiler's filters still reject the new tail
  (`Profiler.Gpu.EndFrame(commandBuffer2)` is not named `End`, and `Profiler` is in namespace `KSA`).
  Full render treatment: [`ksa-assets-and-versions.md#render-refs`](ksa-assets-and-versions.md#render-refs).

**Re-verified 2026-09-25 against `2026.9.22.5482`** (revs 5439–5481, gapless). The binary survey found
482/482 game TypeRefs and 1081/1081 MemberRefs resolving in the shipping 5482 DLLs (37 referenced types
changed shape); every permanent target is still a single overload:

- **Solver-drain prefix.** `Universe.ExecuteNextVehicleSolvers(double dtPlayer, SimStep simStep)` unchanged
  (`Universe.cs:2034`). Two ordering changes around it, both harmless: `Program` now calls
  `PartTree.FlushDirtyDerived()` + `PartTree.FlushDirtyResourceManagers()` **immediately before** it
  (`Program.cs:2209-2211`, rev 5464 lazy derived data), so the prefix sees freshly flushed trees; and
  `_vehicleUpdateTask.RemoveEligibleVehicles()` left the method start — bubble eviction runs on the worker
  (rev 5476). The prefix still precedes `PrepareVehicleWorkers` → `Vehicle.PrepareWorker` (`:2396`, body
  byte-identical) → `VehicleUpdateData.Prepare` → `NewFlightComputer.CopyFrom` (`VehicleUpdateData.cs:100`),
  and apply (`Vehicle.cs:2530`) is unchanged, so Solver-phase FlightComputer writes are still captured.
  Bubble **islands** (rev 5452) are solved inside the one `VehicleUpdateTask.Run` (`using ParallelBatch`),
  still a single `VehicleSolver` job joined by the next `Wait()`. No Solver action calls `MarkDerivedDirty`.
- **Menu postfix.** `Program.DrawProgramMenusHook()` moved `:3897` → `:3961`, same shape; `OnFrame`'s
  `PrepareFrame → OnFrameViewports → if (DrawUI) {OnDrawUiFrame; OnDrawUiViewports} → render → PostRender`
  order is identical (`App.cs` only adds input-to-display latency bookkeeping).
- **Display transpiler + `UiPixelCulling` prefix.** `RenderGame` still declared once (`:4571`); its tail is
  unchanged through `commandBuffer2.End()` (`:4871`); the backward scan still meets that `End` before the
  pre-existing `_clutterPrePass.End(commandBuffer2)` (`:4706`). `UiPixelCulling()` (`:3293`) still one
  overload, one caller. Rev 5443's present-wait pacing is CPU-side in `PrepareFrame` and leaves
  `MaxFramesInFlight = 2` — see [the capture section](#display-capture).

### Inline guard (`gatos.inline_guard`) — permanent no-op prefixes {#inline-guard}

**Why it exists.** From `2026.10.19.5638` (rev 5630) KSA ships compiled with optimisations:
`KSA.dll`/`Planet.Render.Core.dll` `DebuggableAttribute` went `0x107` (DisableOptimizations) →
`0x002`, and neither is ReadyToRun. The JIT now inlines small KSA methods into their callers.
Harmony 2.4 (MonoMod.Core `TryDisableInlining`) marks a target non-inlinable **when it patches it**,
which protects callers compiled afterwards but not callers that already tiered up with an inlined
copy. Every patch installed at load is safe; every **lazy** patch installed mid-session is not.

**What it does.** `Game/Ksa/InlineGuard.cs` installs one empty prefix on each lazily patched target,
first thing in `Mod.OnFullyLoaded` (right after the menu fallback, **before** `InstallDisplayHook`, whose
transpiler recompiles `Program.RenderGame` — the caller of `RenderMainPass` and `ResolveAttachments` —
at load). Removed at `Unload` after `TeardownGameCheats`. Each feature still installs/removes its own
patch exactly as before (every gatOS unpatch is id- or patch-scoped, so none removes the guard). A
target that fails to resolve is logged and skipped. Cost: one empty call per invocation. Paint's
shader-compiler conflict check (`PaintManager`, which refuses to arm when a foreign prefix sits on
`ShaderModuleUtils.FromFile`) ignores `InlineGuard.HarmonyId`, since the guard's prefix is void and
never skips or alters the original; any future "foreign patch" check must do the same.

| Guarded target (IL at 5638) | Lazy feature | Hot caller |
|---|---|---|
| `Vehicle.GetWorldMatrix(Camera)` (116 B) | `always_render` | `Vehicle`/`KittenEva.UpdateRenderData` |
| `Vehicle.UpdateRenderData(IViewport,int)` (110 B, virtual) | `always_render` | `Program` per-vehicle loops (guarded-devirtualization candidate) |
| `PartModel..ctor(PartModelModule.Template)` (77 B) | `always_render_iva` | `PartModel` factory (`PartModel.cs:430`) |
| `SuperMeshRenderSystem.RenderMainPass(IViewport,CommandBuffer)` (112 B) | `thug_life` | `Program.RenderGame` (transpiled at load), `RenderViewport`, `RenderEditor` |
| `RenderTarget.ResolveAttachments(CommandBuffer,bool)` (336 B) | stickers | `Program.RenderGame` and viewport renders |
| `PartTreeRenderData.WriteState` / `WriteDynamicState` (215 / 249 B) | paint | `PartTreeRenderData` rebuild/rewrite loops |
| `ShaderModuleUtils.FromFile(Device,string,ref VkShaderStageFlags,CompileOptions?)` (440 B) | paint | shader/pipeline builds |

**Rule:** any new lazily installed Harmony target must be added to `InlineGuard.Targets()` with the
same signature its feature resolves, and any new always-on patch must install in `OnFullyLoaded`.
**Live-only:** whether StarMap's `[StarMapAllModsLoaded]` fires before KSA's frame loop has warmed up
cannot be proven statically — [VALIDATION](../docs/VALIDATION.md#ksa-5638-upgrade) checks each lazy
feature after an extended session.

### Dynamic IVA patches (`gatos.iva`) {#iva-patches}

The `debug/always_render_iva` cheat (`Game/Ksa/Render/IvaForceRender.cs`, ported from `unscience`)
installs **one** Harmony patch on its **own** `Harmony("gatos.iva")` instance — a postfix on
`PartModel..ctor(PartModelModule.Template)` — but **only while the toggle is on**. (Through 5438 it also
installed an editor-only postfix on the private shared
`PartModel.AddInstance(PerInstanceData,PerInstanceDent,IViewport,int)`; **removed at 5482** — rev 5456
moved part rendering into the cached `PartTreeRenderData`, whose rasterized `Compose` path writes
`ViewportData.InstanceList` directly and never reaches `AddInstance`, and the render gate
`(!Template.Internal || viewport.Mode == CameraMode.IVA)` is now re-read per batch, per frame in
`Compose` (`PartTreeRenderData.cs:1300`), so the template flip alone covers flight and editor trees.)
Enabling
bulk-flips `PartModelModule.Template.Internal=false` over `PartModel.Instances` (tracking each) and
installs the patches; disabling restores the tracked templates and `UnpatchAll("gatos.iva")`. So the
default-off state carries **zero** IVA patches. The patch targets are `[KsaAnchor]`-documented in
`IvaForceRender` (High since the private 5438 seam; originally Medium, verified `2026-06-28` / `2026.6.9.4750`; re-verified 2026-07-03 against
`2026.7.3.4826` — the render gate at `PartModel.cs:387` and all patched members are unchanged; the only
`PerInstanceData` change is a struct pad → `Wetness` float, passed through opaquely; re-verified
2026-07-14 against `2026.7.5.4892` — `PartModel.cs`/`Viewport.cs` untouched; the
`PartModelModule`/`PartModelDynamicModule` diff only adds selection-highlight flag bits, `Template`
untouched; re-verified 2026-07-16 against `2026.7.6.4939` — `PartModel.cs` again untouched, the
`PartModelModule`/`PartModelDynamicModule` diff is one added fuel-flow highlight bit; re-verified
2026-07-22 against `2026.7.8.4980` — neither `PartModel.cs` nor `PartModelModule.cs` is in the changed
set; re-verified 2026-07-24 against `2026.7.9.5018` — `PartModel.cs`, `PartModelModule.cs`,
`PartModelDynamicModule.cs` and `Viewport.cs` are all byte-identical again); a constructor signature change surfaces at install time (caught, logged). Re-verified 2026-09-25 against
`2026.9.22.5482`: `PartModel.Instances` (`:409`), the protected ctor (`:435`) and
`PartModelModule.Template.{Internal,RayTracing}` (`:31,39`) unchanged; `RebuildAll` batches every
`PartModelModule`, internals included; live VAB re-check queued. (Un)patching runs on the game thread
(the command drain / unload). Torn down by `Mod.TeardownGameCheats`. At 5554,
`PartModel.Instances`, the protected constructor, `Template.Internal` and the
`PartTreeRenderData.Compose` gate are unchanged. The live IVA patch is still constructor-only;
the editor `AddInstance` postfix was retired in the 5482 pass.

### Dynamic vessel force-render patches (`gatos.always_render`) {#always-render-patches}

The per-vessel `vessels/by-id/<id>/always_render` node (`Game/Ksa/Render/VesselForceRender.cs`, ported
from `unscience` i-feel-seen) bypasses KSA's sub-pixel cull — a vehicle whose projected diameter falls
under one pixel (`Camera.GetObjectDiameterPixelsAsDouble < 1.0`) is normally not drawn. It installs
**two more** Harmony patches on its **own** `Harmony("gatos.always_render")` instance — prefixes on
`Vehicle.GetWorldMatrix(Camera)` and `Vehicle.UpdateRenderData(IViewport,int)`, each reproducing the
stock body minus the cull check — but **only while ≥ 1 vessel is marked**: the first mark installs, the
last unmark (write `0`, despawn prune, or unload) removes, so the default-off state carries **zero**
patches. The registry is mutated only on the game thread (Frame drain / sampler prune / unload) and the
prefixes read one volatile immutable id set, safe on the render-prep path at two hash lookups per
vehicle per frame. Marks key on the vessel **id** (survive scene rebuilds); despawned ids are pruned by
`VesselForceRender.Prune`, riding the sampler's vehicle enumeration. The patch targets + reproduced
members are `[KsaAnchor]`-documented in `VesselForceRender` (Risk Medium; verified `2026-07-02` /
`2026.6.9.4750`; re-verified 2026-07-03 against `2026.7.3.4826` — the stock `GetWorldMatrix`/
`UpdateRenderData` bodies are **byte-identical** to gatOS's reproductions, only shifted ~72 lines by
unrelated Vehicle.cs additions; re-verified 2026-07-14 against `2026.7.5.4892` — both stock bodies again
untouched by the diff, only line-shifted, so the reproductions remain byte-accurate; re-verified
2026-07-16 against `2026.7.6.4939` — the `Vehicle.cs` diff (staging-key `ControlsLockout`, plume-trail
emitters, fuel-transfer statics, collider flags) leaves both stock bodies untouched; re-verified
2026-07-22 against `2026.7.8.4980` — the `Vehicle.cs` diff (Control name stamps, fallback mass,
collision-avoidance pairs, navball markers) again leaves `GetWorldMatrix`/`UpdateRenderData` untouched;
re-verified 2026-07-24 against `2026.7.9.5018` — the `Vehicle.cs` diff (`Parts.Tanks` →
`Parts.SubstanceStores` in mass recompute, the `IFlowManagerHost` UI loop, plume-trail LOD and the
`AverageThrottle` → `AverageThrustFraction` FX rename) once more leaves both stock bodies untouched;
re-verified 2026-09-25 against `2026.9.22.5482` — `GetWorldMatrix(Camera)` (`:3694`) byte-identical, and
stock `UpdateRenderData(IViewport, int)` (`:3713`) now calls the new public `IsLargeEnoughToRender(Camera)`
(`:3707`, the same `< 1 px` math, no other caller) plus a debug-only `SubmitClutterTerrainDebugOverlay`;
the prefix still replaces the whole body, so marked vessels bypass the helper, and
`PartTree.UpdateRenderData(ref readonly double4x4, bool, IViewport, int)` (`:1158`) is unchanged);
a missing target
throws at install time (caught by `KsaCatalog` → the
actuator latches degraded, EOPNOTSUPP), and a prefix fault logs once and falls back to the stock cull.
`UpdateRenderData` is **virtual** — the patch binds `Vehicle`'s implementation, so overrides (KittenEva
renders via its own `KittenRenderable`) are **not** force-rendered, same as the unscience original.
Torn down by `Mod.TeardownGameCheats`.

At 5554, the target signatures and reproduced render-cull bodies retain the 5482 behavior:
`Vehicle.GetWorldMatrix` at `Vehicle.cs:3694`, `UpdateRenderData` at `:3713`, and
`PartTree.UpdateRenderData` still take the same matrix/viewport inputs. The prefixes continue to
bypass only the sub-pixel cull for marked vessels. This is a static/source and binary check;
flight-scene rendering remains on the live validation card.

### Welds per-frame driver (no patch) {#welds-driver}

The **welds** cheat (`Game/Ksa/Welds/`, ported from `unscience`) needs **no** Harmony patch.
`WeldManager.Update(dt)` runs from `OnAfterUi` (`Mod.DriveWelds`, `[StarMapAfterGui]`) — the game thread,
after the per-frame vehicle-solver workers; it calls `JobSystems.VehicleSolver.Wait()` first (anchored,
`WeldManager.cs`) to ensure those workers have finished, then teleports each welded source onto its anchor
(`WeldEngine.UpdateWeld` → `Vehicle.Teleport`, stamped with `Universe.GetJobSimStep(…).NextTime`). This is
the **third game-thread mutation site** (beside the Frame-phase drain in `OnBeforeUi` and the Solver-phase
prefix on `Universe.ExecuteNextVehicleSolvers`); it **self-gates to a no-op when no welds exist**
(`WeldManager.IsEmpty`), so it costs nothing when unused and never touches game state unprompted. Each tick
the driver re-resolves the anchor by `InstanceId` over `Vehicle.Parts.Parts` **and** each part's
`Part.SubParts` (`WeldManager.FindPart`; 2026-07-16 — subpart anchors supported, and an animated subpart
anchor tracks because the re-resolved `Part`'s pose properties compose through `PartParent`); a vanished
anchor falls back to body-frame anchoring rather than dropping the weld. A driver
fault disables welds for the session (`_weldsDead` latch, one error log). The weld *control* writes and the
IVA toggle are ordinary Frame-phase commands; see [`ksa-write-surface.md#welds`](ksa-write-surface.md#welds).

### IVA cabin physics per-frame driver (no patch) {#iva-cabin-sim}

The **IVA cabin-physics** feature (`Game/Ksa/Iva/`, plans/IVA_MOVEMENTS.md) also needs **no** Harmony
patch. `IvaPhysicsManager.Update(dt)` runs from `OnAfterUi` (`Mod.DriveIvaPhysics`, `[StarMapAfterGui]`) —
the game thread, after the per-frame vehicle-solver workers; like the welds driver it calls
`JobSystems.VehicleSolver.Wait()` first (anchored) so the accelerometer/rates/CoM readings it feeds into
the forcing field are the settled values for the step, then writes each floating object's pose onto its
driven **SubPart** (`Part.PositionParentAsmb` / `Part.Asmb2ParentAsmb`). This is the **sixth game-thread
work site**. It **self-gates to a single branch** when the master switch is off or nothing is adopted
(`IvaPhysicsManager.IsIdle`), so it costs nothing when unused and never touches game state unprompted.

**gatOS runs its own physics world, and that is a deliberate isolation decision — not an implementation
convenience.** The simulation is a gatOS-owned `BepuPhysics.Simulation` (against KSA's own embedded
BepuPhysics 2.5, already loaded in-process) with its own `BufferPool` and `Shapes` — deliberately **never**
`ConstraintSim.GlobalShapes`, which the game's solver threads share — running in the vessel **assembly
frame**. Three facts in the decompiled sources rule out adding bodies to KSA's `ConstraintSim`:

1. **A cabin body would be ejected *and* would shove the spacecraft.** KSA represents each vehicle as one
   dynamic body whose shape is a `BigCompound` of a few coarse convex primitives approximating the
   *outside* of the whole vehicle (the Gemini-class pod's entire collision representation is a 2 m cylinder
   plus a 0.89 m sphere; the IVA interior part declares **no** `<Collider>` at all). Anything placed where a
   crew member sits is deep inside that collider, so penetration recovery ejects it through the hull — and
   because `NarrowPhaseCallbacks.AllowContactGeneration` permits dynamic↔dynamic pairs unconditionally and
   the vehicle body *is* dynamic, the contact constraint pushes the real spacecraft. Suppressing that pair
   would mean patching a method on a `readonly struct` passed as a generic type argument into Bepu's
   aggressively-inlined hot path — a Harmony patch there is unlikely to take and impossible to rely on.
2. **It is not stepped when we need it.** `VehicleUpdateTask` branches on `ConstraintSim.IsAnyConstrained`;
   a lone vessel in orbit runs `FullPhysicsUnconstrainedStep` and Bepu never ticks — precisely the coasting
   case this feature exists for.
3. **It runs on worker threads.** The solve executes on `JobSystems.VehicleSolver`, so every mutation
   would be a data race against the game's solver, violating threading rule 1.

The gatOS-owned world has none of those problems: it cannot perturb the vessel, cannot corrupt a save,
cannot race the solver, and — because the frame is the assembly frame — the interior is static geometry
that never moves and poses come out in exactly the coordinates `Part.PositionParentAsmb` wants. Coordinates
stay within metres of the origin, so Bepu's float32 solver has precision to spare (unlike the game's own
bubble-relative frame). `Simulation.Timestep` is called with **no `IThreadDispatcher`**, so every Bepu
callback runs single-threaded on the game thread. Coupling is one-way by design (vessel → objects);
plans/IVA_MOVEMENTS.md §7 R4 sketches the opt-in back-reaction path if it is ever wanted.

Break impact is therefore unusually contained: a KSA change to `ConstraintSim`, `NarrowPhaseCallbacks`,
`PoseIntegratorCallbacks`, the collider XML or the bubble/`Phys` frame **cannot** affect this feature.
What *can*: the interior-mesh reads and the `Part` transform driver
([`ksa-read-surface.md#iva-physics`](ksa-read-surface.md#iva-physics),
[`ksa-write-surface.md#iva-physics`](ksa-write-surface.md#iva-physics)), and a KSA build that dropped or
renamed `BepuPhysics.dll`/`BepuUtilities.dll` — guarded by a condition-guarded reference plus an explicit
`VerifyBepuReference` build error, with a hand-rolled sphere/capsule-vs-triangle solver documented as the
fallback behind the `CabinSim` seam (plans/IVA_MOVEMENTS.md §3 Option C). A per-vessel driver fault drops
that cabin; a whole-driver fault releases every object and latches the feature off for the session
(`_ivaDead`).

### Dynamic thug_life render patch (`gatos.thug_life`) — render-thread draw injection {#thug-life-patch}

The `thug_life` cheat (`Game/Ksa/ThugLife/`, ported from `unscience`) is gatOS's **first custom GPU
rendering** and its **highest-churn KSA coupling** (render-pipeline internals churn far faster than the
gameplay APIs). It draws a flat, world-space textured quad (the "thug life" sunglasses meme) anchored to a
part, tracked each frame. `ThugLifeRenderPatches.Apply` installs a **dynamic Harmony postfix on
`SuperMeshRenderSystem.RenderMainPass(CommandBuffer)`** (`KSA/SuperMeshRenderSystem.cs:329`) on its **own**
`Harmony("gatos.thug_life")` instance — the only injection point for a world-space draw. It is installed
**lazily on the first entry** (along with the Vulkan pipeline/texture/buffers — `ThugLifeQuadRenderer` +
`ThugLifeTextureFactory`, via `Program.GetRenderer()`) and **removed with the last entry / at unload**, so
the default-off state carries **zero** patches and **zero** GPU resources. The patch targets + the GPU
build are `[KsaAnchor]`-documented in `ThugLifeRenderPatches`/`ThugLifeQuadRenderer`/`ThugLifeTextureFactory`
(Risk **High**; verified `2026-06-28` / `2026.6.9.4750`; re-verified statically 2026-07-03 against
`2026.7.3.4826` — `RenderMainPass(CommandBuffer)` byte-identical at line 329, `UnlitMeshVert`/`Frag`
shader keys + assets unchanged, `Program.OffScreenPass`/`RenderPassState` unchanged; re-verified
statically 2026-07-14 against `2026.7.5.4892` — `SuperMeshRenderSystem.cs` entirely untouched by the
diff, shaders/keys/`OffScreenPass` unchanged, and the 4861–4889 ground-clutter pipeline overhaul does
not reach the quad's pipeline; re-verified statically 2026-07-16 against `2026.7.6.4939` —
`SuperMeshRenderSystem.cs` again entirely untouched (`RenderMainPass(CommandBuffer)` at `:329`),
`UnlitMesh` keys/assets unchanged (the `DefaultAssets.xml` churn is particle/trail/clutter shader
keys), `OffScreenPass`/`SampleCount` unchanged, and the new screenspace-particle / volumetric-trail /
ground-clutter-culling passes (revs 4894–4932) are mid-frame compute/composite work that does not alter
the main pass the quad draws in (`SimpleVkMeshAtlas`'s bounding-radius fix affects game-mesh culling
only — the quad builds its own buffers); re-verified statically 2026-07-22 against `2026.7.8.4980` —
`RenderMainPass(CommandBuffer)` and its body are **identical** (the `SuperMeshRenderSystem.cs` diff is
shadow-path only: `RenderShadowPass` gained a `cascadeIndex` param, depth pipelines a push-constant, PBR
pipelines a CSM-filter specialization constant — none touch the main color pass), offscreen
`ColorFormat=R16G16B16A16SFloat` / `SampleCount=GameSettings.GetSampleCount()` / reverse-Z / `CreateRenderPass(Clear, Load)`
all unchanged. ⚠ One new transient hazard (rev 4942): the scaled-**screenshot** path
(`GameSettings.SampleCountOverride` + `RebuildRenderer`) forces a 1-sample renderer rebuild for hi-res
captures; the quad pipeline is built once against `OffScreenPass.SampleCount` with **no rebuild
listener**, so a hi-res in-game screenshot taken while quads are active can transiently mismatch the
pipeline's sample count — the GPU-fault latch self-disables the feature rather than crashing; a rebuild
listener is the fix if this coincidence matters. Vulkan render-pass *compatibility* at draw time is only
provable live — check pending in `docs/VALIDATION.md`; re-verified statically 2026-07-24 against
`2026.7.9.5018` — `SuperMeshRenderSystem.cs` is **byte-identical** (`RenderMainPass(CommandBuffer)` at
`:329`), `Program.OffScreenPass` (`:409`) / `OffscreenTarget` (`:415`) / `LinearRepeatSampler` (`:425`)
unchanged, and `UnlitMeshVert`/`UnlitMeshFrag` (`DefaultAssets.xml:66-67` → `Shaders/Mesh/UnlitMesh.{vert,frag}`)
are untouched. The 5018 render churn is elsewhere: the MilkyWay renderer split out of
`InstancedStarTechnique` (rev 4988) **shrank `GlobalShaderBindings`** (descriptor-set layout 11 → 10
bindings, sampler pool 10 → 8) — the quad builds its **own** descriptor-set + pipeline layout, so it is
unaffected; plume-trail LOD (revs 4996–4998, 5013) and ground-clutter shadow work (revs 5008–5016) are
separate passes. The rev-4942 screenshot transient above is unchanged and still open); a
`RenderMainPass`/pipeline signature change surfaces at install time (caught, logged, feature
self-disables). ⚠️ **5482 (rev 5474, verified 2026-09-25):** the super-mesh bucket systems were rebuilt
around render-pass + view handles (`RenderCore.Systems.{MeshPassBucketSystem,PassId,ViewHandle}` added,
`MeshBucketSystem`/`ShadowBucketSystem` deleted — gatOS used neither) and the target is now
**`RenderMainPass(IViewport viewport, CommandBuffer commandBuffer)`** (`:364`), delegating to a new
`RenderPass(ViewHandle, PassId, …)`. It is still the only overload, so the name-only `AccessTools.Method`
is unambiguous, and the postfix declares `CommandBuffer commandBuffer`, which Harmony binds **by name** —
it now receives argument 1 with **no code change**. The three call sites pass `RenderedViewport`
(`Program.cs:4496` RenderViewport, `:4756` RenderGame, `:4964` RenderEditor); the new
`drawCommandCount == 0` early return is inside `RenderPass`, so the postfix still runs, and the quad binds
its own pipeline/buffers regardless.

KSA runs `SuperMeshRenderSystem.RenderMainPass` on the **main thread** (the same thread as the GUI hooks
and the command drain — per the ksa skill `quad.md`), so the render postfix, the command drain, and entry
edits are **all one thread** — no cross-thread game-state access. The manager publishes an immutable
`ThugLifeEntry[]` (swapped on add/remove) that the postfix reads, and **self-disables (`Active=false`) on
any GPU fault**. This is also a **fourth game-thread work site**: `UpdateThugLife()` runs from `OnBeforeUi`
(`[StarMapBeforeGui]`, game thread) to revalidate / re-resolve each entry's anchor part per frame (a staged
anchor part falls back to the vehicle body frame rather than dropping). Dispose order on teardown
(`Mod.TeardownGameCheats`, `_thugLife?.Clear()`): clear `Active` → unpatch → dispose GPU (safe because
same-thread). The per-frame anchor math and GPU surface are **runtime coupling**, not write commands; the
seven `debug.thug_life_*` control writes are ordinary Frame-phase commands — see
[`ksa-write-surface.md#thug-life`](ksa-write-surface.md#thug-life). Welds, IVA, and thug_life are all
**runtime-only** (never persisted).

**5554 re-verification (2026-10-11):** `RenderMainPass(IViewport,CommandBuffer)` remains the only
overload (`SuperMeshRenderSystem.cs:388`), called inside the active offscreen render scope from
`Program.cs:4568`, `:4839` and `:5047`. The `UnlitMesh` vertex/fragment shaders and
`Program.OffscreenTarget.SetupGraphicsPipeline` are unchanged. The postfix still receives the
named `commandBuffer` argument and draws into the current viewport.

### Dynamic stickers render patch (`gatos.stickers`) — second render-thread draw injection {#stickers-patch}

Projected PNG decals (`/sim/paint/stickers`, `Game/Ksa/Paint/Stickers/`) are gatOS's **second — and
only other — custom GPU rendering**, and share **nothing** with `thug_life`: a different method, a
different Harmony instance, a different pass shape, and their own pipeline, mesh, descriptor pool and
texture ring. `StickerRenderPatches.Apply` installs a **dynamic Harmony postfix on
`KSA.Rendering.RenderTarget.ResolveAttachments(CommandBuffer,bool)`** (`KSA.Rendering/RenderTarget.cs:315`)
on its **own** `Harmony("gatos.stickers")` instance, and throws `MissingMethodException` if the seam
moved (caught by `StickerManager.EnsurePatch` → `Degrade`, so the feature reports
`renderer=degraded` + `last_error` instead of crashing).

**Why that seam.** `Program.RenderGame` calls `RenderedViewport.OffscreenTarget.ResolveAttachments(
commandBuffer)` **unconditionally** at `KSA/Program.cs:4765` (and at `:4452` for secondary viewports).
Since 5438 a color-only `ResolveAttachments(commandBuffer,false)` also runs at `:4737`; the postfix
skips it, because its scene depth is not yet resolved. At 5482 (re-verified 2026-09-25) the method is
unchanged and the call sites only moved: `:4531` secondary viewports, `:4821` colour-only (skipped),
`:4849` full resolve (the pass fires here, `GridPass` follows at `:4851`), `:4972` editor (filtered). The
new `else if (UseCloudUpscaling())` depth barrier (`:4828`) runs before the resolve and does not touch
the post-resolve window.
At 5554 (re-verified 2026-10-11), `ResolveAttachments(CommandBuffer,bool)` is unchanged at
`RenderTarget.cs:315`; the calls are `Program.cs:4606` secondary, `:4904` color-only (skipped),
`:4932` full main resolve (sticker pass), and `:5055` editor (filtered). `GridPass` follows the full
resolve at `:4935`, so the same post-resolve depth window remains.

The method *body* is MSAA-gated — it does nothing when neither attachment is multisampled — but a
**postfix fires either way**, which is what makes this reliable at every MSAA setting. Immediately
after it, the resolved single-sample `DepthImage` and `ColorImage` are both current and neither is
bound as an attachment: the one window in the frame where a decal can read full scene depth. It is
also exactly the window KSA's own `GridPass` draws the map grid in, and the pass is a near-verbatim
port of `GridPass.Run` (`KSA/GridPass.cs:445-500` in 5554).

**Five gates before anything is recorded.** The new 5438 `inResolveDepth` flag must be true. (1) the static `StickerManager.Active` volatile — false
whenever the draw path is not live or has faulted, so the postfix is a single branch; (2)
`ReferenceEquals(__instance, Program.OffscreenTarget)` — the target being resolved must be the main
viewport's (the main viewport's *is* literally `Program.OffscreenTarget`, `Program.cs:432`, assigned
to `MainViewport.OffscreenTarget` at `:1442`); (3) `ReferenceEquals(Program.RenderedViewport,
Program.MainViewport)`; (4) `!Program.EditorFlag` (`Program.cs:201`). **All three identity/state
checks are required** — crew-portrait viewports have their own targets *and* their own cameras, the
decal matrices were composed against the main camera this frame, and `Program.RenderEditor`
(`Program.cs:4527`) calls `ResolveAttachments` on the *same* target after setting the rendered
viewport index to the main one (`:4468`), so without (4) a body-anchored sticker would be projected
over the VAB. Stickers are main-viewport, flight-scene-only in v1.

**Installed only while it can draw.** The patch and every GPU object come up on the **`0 → 1` live**
transition (`StickerManager.Tick` → `EnsureGpu()` → `EnsurePatch()`) and go away on **`1 → 0`**, so
with nothing placed there is no patch, no pipeline, no descriptor pool and no texture — the
`thug_life`/welds/IVA "only active while toggled on" discipline. *Live* means anchor resolved **and**
texture resident: dormant entries (vessel despawned, part staged away, image evicted) keep the
registry non-empty but do **not** keep the patch installed. The steady-state idle cost is
`StickerManager.Tick`'s retire-drain plus one `IsEmpty` branch.

**What the pass records** (`StickerDecalRenderer.RecordPass`, one call per frame): rewrite this
frame's depth descriptor; a two-image `BarrierBatch` moving depth to
`ImageBarrierInfo.Presets.DepthSampledReadF` and colour to `ColorAttachmentReadWrite` (the latter
with `inForceBarrier: true`); `BeginRendering` on the **resolved single-sample** `ColorImage` with
`LoadOp.Load`/`StoreOp.Store`, `ResolveMode.None` and **no depth attachment at all**; bind
`Program.SetViewport`, then descriptor sets **0/1/2** = KSA's global Camera/GlobalLighting/Celestial/
Vessel UBO block via `GlobalShaderBindings.DescriptorSet(Program.MainViewport.ShaderSlot)`
(**5554: separate set per viewport/frame, no dynamic offset**) / our scene-depth
combined-image-sampler /
`Program.Instance.BindlessTextures.DescriptorSet`; then one `DrawIndexed(36, …)` of the shared unit
cube per drawable sticker, each preceded by a 112-byte `PushConstants` block
(`VertexBit | FragmentBit`: two 3×4 matrices as six `vec4` columns, plus `texId`, `alpha`,
`brightness`, `normalCutoffCos`); finally `EndRendering` in a `finally`. "Drawable" is
`Visible && Live && TextureHandle >= 0 && DistanceEgo <= paint_stickers_max_view_distance_m`.
Depth is left in `DepthSampledReadF`, exactly as `GridPass` leaves it — the engine's tracked-state
barriers tolerate that for the rest of the frame. Scene depth is **reverse-Z**, so `0` is the far
plane and "nothing was drawn".

**5554 descriptor rebind:** KSA replaced the dynamic global UBO descriptor with a separate set
per viewport and frame (`GlobalShaderBindings.DescriptorSet(int viewportIndex)`, selected with
`Program.MainViewport.ShaderSlot`). The draw binds set 0 **without dynamic offsets**. Set 0 also
contains `GlobalConstants` at binding 1; the sticker fragment shader uses
`globalConstants.clampSamplerHandle` rather than assuming sampler slot 0. Set 1 remains the scene
depth descriptor and set 2 the bindless sampled-image/sampler table. Both sticker shaders compile
with the current shipped headers and validate as SPIR-V; that checks the descriptor declarations,
while a live draw remains the render validation.

**Descriptor ring.** One depth descriptor set per frame in flight, allocated up front from a private
pool, indexed by `Program.Instance.ResourceFrameIndex % ring.Length` and **rewritten every frame**
from the live `DepthImage.ImageView` with `DepthReadOnlyOptimal` + `Program.PointClampedSampler`
(both copied from `GridPass.UpdateDescriptorSet`). Rewriting is safe because the engine has already
waited on that slot's fence before advancing `ResourceFrameIndex` (`Program.cs:2123-2138`) — the same
argument `FrameCapture` makes. This is also what makes a resize, an MSAA change or a CMAA2 toggle a
non-event: the ring picks up whatever `DepthImage` currently is, so there is no `GridPass.Rebuild`
equivalent to miss.

**Threading.** The postfix runs on the **main thread**, inside `Program.RenderGame`'s recording — the
same thread as the Frame command drain and `StickerManager.Tick`. So the registry, the published
`StickerEntry[]` and the render pass are all one thread and nothing here needs a lock (`.agents/
skills/ksa/quad.md`). The entries are mutated **in place** and the published array holds the same
objects, so an edit is visible to the next recorded pass immediately.

**Fault latch.** A throw inside `RecordPass` sets `Active = false` (bailing the postfix on the very
next frame), `_gpuFailed`, `renderer=degraded`, publishes `last_error`, faults the
`paint.sticker_renderer` health latch and logs **once** — never per frame, never a crashed frame. The
postfix itself also has an outer try/catch that logs once. Init failures (`EnsureGpu`,
`EnsurePatch`) go through the same `Degrade`.

**Teardown is two-stage.** `Deactivate()` runs on the `1 → 0` **live** edge (the last sticker went
dormant — vessel despawned, image evicted, or the anchor failed): clear `Active` **first** so an
in-flight postfix bails before any handle goes away → blank `_instance` (only if this manager owns
it) → `StickerRenderPatches.Remove(harmony)`. The pipeline is deliberately **kept**: a bubble switch
or scene load would otherwise pay a device-wide `WaitIdle`, two shaderc compiles and a blocking
staging submit every time a sticker blinked. `FreeGpu()` runs only when the **registry** empties
(`remove` of the last entry, `clear`, unload): `Program.GetRenderer().GraphicsAndCompute.WaitIdle()`
→ dispose the pipeline, layouts, mesh buffers and descriptor pool in reverse creation order,
best-effort. `Teardown()` = `Deactivate()` then `FreeGpu()`. KSA has **no deferred-destroy helper at
all**, so the queue drain is the only way to know no recorded frame can still reference them. The
binder's images are deliberately **left alone** by both — they retire on their own rules and a
re-placement should not have to decode them again. A `RecordPass` fault (`_gpuFailed`) also
unpatches on the next tick, since the postfix cannot remove itself from inside the patched method.
At unload (`PaintManager.Dispose` → `StickerManager.Dispose`, reached from `Mod.TeardownGameCheats`):
drop every entry → `Teardown()` →
`WaitIdle()` again → `binder.DisposeAll()` → publish an empty read model. Bindless slots are always
released with `FreeTexture` *before* their image is destroyed, and `FreeTexture` rewrites the slot to
the library's 1×1 empty texture, so a draw already recorded against a freed slot samples white
instead of a destroyed image; the image itself still rides the shared
`UserTextureGpu.RetireQueue` for `MaxFramesInFlight + 1` ticks.

**Known unvalidated item**, shared with the clutter-texture path: the one-shot unit-cube upload uses a
private `CreateStagingPool` + `Submit().Wait()` out of band — the shape `ThugLifeQuadRenderer.
BuildGeometry` already ships — while `FrameCapture`'s header states that out-of-band GPU work
alongside the engine's in-flight frames corrupts the device. It happens exactly once, when the first
sticker goes live. Reasoning, not evidence; the stickers card in `docs/VALIDATION.md` is the check.

The twelve `paint.sticker_*` control writes are ordinary Frame-phase commands — see
[`ksa-write-surface.md#stickers`](ksa-write-surface.md#stickers). Stickers are **runtime-only**
(never persisted).

**5554 bindless layout contract:** `BindlessTextureLibrary.AddTexture` and `SetTexture` now
require the image's `VkImageLayout`. Sticker uploads, clutter-slot overrides, and stock-view restores
pass `ShaderReadOnlyOptimal`, matching KSA's color texture loader. `FreeTexture(int)` still writes the
empty descriptor before a deferred image destroy. The table's requested 1024 entries are now clamped
to the device descriptor limit; a full table degrades the sticker texture binder instead of changing
the published `/sim` controls.

### Screen-stream capture (`DisplayRenderPatch` + `FrameCapture`) — in-band GPU readback {#display-capture}

The `/sim/display` screen stream (STREAM_PLAN.md; `Game/Ksa/{DisplayRenderPatch,FrameCapture}.cs`, both
`[KsaAnchor]`, Risk **Medium**, verified `2026-07-02`; re-verified statically 2026-07-03 against
`2026.7.3.4826` — `RenderGame` present with the same two-`End()` structure, `GetRenderer`/`MainViewport`/
`OffscreenTarget`/`ResourceFrameIndex` all unchanged; re-verified statically 2026-07-14 against
`2026.7.5.4892` — `RenderGame` gained an interior underwater-render call but the final-`End()` injection
site is unaffected, and all touched members above are unchanged; re-verified statically 2026-07-16
against `2026.7.6.4939` — `RenderGame`'s interior gained volumetric-trail + gizmos calls but its tail
(final `End()` + the preceding `SampledReadVfc` transition and composite pass) is **byte-identical**,
and `GetRenderer`/`MainViewport`/`OffscreenTarget`/`ResourceFrameIndex` are all unchanged; re-verified
statically 2026-07-22 against `2026.7.8.4980` — rev 4942's `ScreenshotCapture` is purely **additive** to
`RenderGame`: `OnRenderGameCapture(...)` at `:4441` and `OnRenderGameSwapchainGrab(...)` at `:4446`
insert immediately before the still-unique final 1-arg `End()` (`:4447`), the
`ColorAttachmentWrite → SampledReadVfc` transition at `:4440` is intact, and the screenshot reads
different images (`OffscreenTarget.ColorImage.ImageView` hi-res / swapchain grab) than gatOS's blit —
the transpiler's final-`End()` anchor and image-layout assumption both hold; re-verified statically
2026-07-24 against `2026.7.9.5018` — **`RenderGame`'s entire body is byte-identical** to 4980
(`Program.cs:4238`), so every injection-site and image-layout assumption carries over verbatim, and
`GetRenderer` (`:486`) / `MainViewport` (`:439`) / `OffscreenTarget` (`:415`) / `SetViewport` (`:4080`)
are unchanged) taps the **public** offscreen scene target and
rides the engine's own frame command buffer — no private queue submit, no `WaitIdle` (an out-of-band
variant corrupted the device). Per throttled frame (default 15 fps, gated on `enabled` **and** ≥1 open
reader — near-zero cost otherwise), `FrameCapture.MaybeRecord` records, in-band:
offscreen `SampledReadVfc→TransferSrc` + per-slot scratch `Undefined→TransferDst` (sync2
`TransitionImages2` + `ImageBarrierInfo.Presets` only — no sync1/sync2 mixing), a `BlitImage`
(LINEAR) of the full `R16G16B16A16_SFLOAT` scene into a small `B8G8R8A8_UNORM` scratch (downscale +
float→byte clamp in one GPU op — PERF_IMPROVEMENT_PLAN.md P1), `CopyImageToBuffer`(scratch→host
staging, preferring `HOST_CACHED`), and the offscreen restored to `SampledReadVfc`. Readback is
deferred one slot revisit (frames-in-flight fence contract — no fence wait) and is a bulk span
hand-off to the game-free `DisplaySurface`. Blit support is format-feature-queried once
(`PhysicalDevice.GetFormatProperties`); a miss falls back to the previous full-res copy + CPU
nearest-neighbour convert. **KSA members touched:** `Program.GetRenderer/MainViewport/ResourceFrameIndex`,
`OffscreenTarget.ColorImage/.Extent`, `Renderer.Allocator/.MaxFramesInFlight/.PhysicalDevice`,
`CommandBufferEx.TransitionImages2`+`ImageBarrierInfo.Presets`+`ImageTransition`, allocator
`CreateBuffer`/`CreateImage`, `CommandBuffer.BlitImage`/`CopyImageToBuffer`, `BufferEx.Map` — full row in
[`docs/KSA_INTEGRATION_MATRIX.md`](../docs/KSA_INTEGRATION_MATRIX.md). Break behavior: the transpiler
degrades to no-injection; a capture-time managed fault latches the feature off for the session
(`DisplayRenderPatch._faulted`, one error log). Re-verified 2026-09-25 against `2026.9.22.5482`:
`RenderGame` (`:4571`) tail unchanged — colour-only resolve `:4821`, full resolve `:4849`,
`SampledReadVfc` barrier `:4862`, `RenderFinalComposite` `:4866`, `OnRenderGameSwapchainGrab` `:4869`,
`Profiler.Gpu.EndFrame` `:4870`, final `commandBuffer2.End()` `:4871`. Rev 5443 added present-wait frame
pacing (`Renderer.WaitForPreviousPresent` → `vkWaitForPresentKHR` in `PrepareFrame`, before `PollEvents`;
default `FrameQueueLimit.OneFrame`); `MaxFramesInFlight` stays 2 and the fence/frame-slot logic is
untouched, so the deferred one-slot-revisit readback still holds.

**5554 display re-verification:** `Program.RenderGame` retains its sole final full resolve at
`Program.cs:4932`, moves the offscreen color to `SampledReadVfc` at `:4945`, composites at `:4949`,
grabs the swapchain for KSA screenshot capture at `:4952`, and ends the command buffer at `:4954`.
The transpiler still injects before that final `End()`, after the offscreen has a sampled layout.
`RenderTarget`, `BarrierBatch`, `ImageBarrierInfo`, `Core.Renderer` frame-slot logic, and
`Program.ColorFormat` are unchanged. `GameSettings.UiPixelCulling()` at `:3308` still has one caller,
`UiCoverageMaskSystem.RecordMaskGeneration` at `:466`; the stream-only prefix still suppresses the
UI depth stamp.

### Camera director same-frame viewport driver {#camera-driver}

The **programmable camera** (`Game/Ksa/Camera/`, plans/CAMERA_ASBUILT.md) installs one Harmony
prefix/postfix pair on public `GameViewport.OnFrame(double)` (`Viewport.OnFrame` through 5348). Both
bind strictly by `ReferenceEquals(__instance, Program.MainViewport)` because KSA owns eight registry
viewports (1 main, 1 part-thumbnail — a `ViewportBase` with its own `OnFrame`, never patched — 4
secondary, 2 crew-portrait). The prefix calls
`Mod.PrepareMainViewportFrame(dt)`: sample telemetry, advance shared schedule clocks, post and drain due
commands, then run `CameraDirector.Update(dt)`. It composes `Track ?? Override ?? Baseline`, resolves
current-frame placement/aim, and writes `Camera.PositionEcl`, `Camera.LocalRotation` and projection.
The original method then runs the parked controller and immediately `Camera.OnFrame`, rebuilding every
matrix from that transform; the postfix publishes the final position/rotation after KSA's clamp. gatOS
never touches a matrix or renderer. The obsolete after-render design was one simulation frame behind a
moving ECL target and was removed after the first live validation exposed it.

**Why the parked controller remains important.** `GameViewport.OnFrame` (`KSA/GameViewport.cs`; was
`KSA/Viewport.cs:139`) is literally `GetActiveController().OnFrame(this, dt); GetCamera().OnFrame(dt);`
(+ audio when `HasAudio`). The prefix must leave no
game controller that overwrites its transform before the matrix build. That is true of exactly one:
`FixedController.OnFrame` (`KSA/FixedController.cs:18-35`) wraps its **entire body** in
`if (following != null)`, and ownership unfollows. Hence `CameraDirector.Take()` parks
`Mode = CameraMode.Fixed` (**by a direct property write** — since 5402 through `ViewportSeam`'s
reflection on `ViewportBase.Mode`'s protected setter, with `SetCameraMode` as the fallback — so
`FixedController.OnSwitchOn`'s `TimedAlert("Fixed Camera")` never draws in the footage) and calls
`Unfollow(changeControl: false)` — the default `true` would null `Program.ControlledVehicle` and drop
the player's vessel. Every frame the driver **re-asserts** both (`Mode != Fixed` or
`Following != null` is undone), because a camera hotkey or another mod could otherwise wake
`FixedController.OnFrame` and leave two writers fighting over one transform. The visible consequence:
**while gatOS owns the camera, the player's camera keys do nothing.**

The driver **self-gates to a single branch** (`CameraDirector.IsIdle`) while gatOS does not own the
camera — the default — and in that state no camera is read, no pose composed and nothing published.
`CameraState` and the director's own fields are **game-thread only, with no locks by design** (adding
one would only hide a rule-1 violation); transport threads enqueue `SimCommand`s and read the volatile
`CameraStore.Status` the director publishes with one swap. Despawn pruning (`CameraDirector.Prune`)
rides the sampler's vehicle enumeration beside `VesselForceRender.Prune`. **Failure mode:** a driver
throw calls `Restore()` first — the player never keeps a camera gatOS stopped driving — and only then
latches `_cameraDead` for the session with one error log; an *unresolvable frame* is not a failure at
all (the director holds the last good pose and logs the reason once, de-duplicated by message, so a
despawned anchor cannot write 60 lines a second), and a non-finite result is treated as unresolvable so
no NaN can reach the view matrix. Teardown rides `Mod.TeardownGameCheats` (`Shutdown()` = `Restore()` +
`CameraStore.Clear()` + the track player's `Clear()`).

⚠️ **Two side effects worth knowing.** `KittenEva.PrepareWorker` feeds
`Program.GetMainCamera().GetForwardEcl()`/`GetRightEcl()`/`GetUpEcl()` into EVA locomotion, so **while
gatOS holds the camera, "forward" for a kittenaut on EVA is wherever the shot is facing** — documented
rather than worked around, because silently taking EVA control away would be the more surprising side
effect. And leaving `CameraMode.Map` is the one transition that goes through `SetCameraMode` (accepting
its three-second alert), because `MapController.OnSwitchOn` also clears
`Program.IsControlledVehicleActive` and stashes `PreviouslyControlledVehicle`, and only `OnSwitchOff`
restores them — bypassing it would strand the player with an **uncontrollable vessel**.

The camera's KSA members are all `[KsaAnchor]`-documented in `Game/Ksa/Camera/` (21 anchors, Risk
Low–Medium, verified `2026-08-06` / `2026.8.5.5168`); the writes are
[`ksa-write-surface.md#camera-director`](ksa-write-surface.md#camera-director), the reads
[`ksa-read-surface.md#camera`](ksa-read-surface.md#camera).

**5554 body targets:** `CameraTargets.TryResolve` accepts any `IParentBody` returned by
`CelestialSystem.Get(id)`, including companion stars and barycenters; `Describe` reports all of them
as `body:<id>`. `aim_up=target` maps body-fixed +Z through `GetBodyFixed2Ecl()` for each body type.
For body anchors, surface/geodetic placement and ENU/LVLH local frames still require a `Celestial`
because stars and barycenters provide no terrain or geodetic latitude/longitude. Vessel ENU/LVLH
remains available. This extends target resolution
without changing the camera driver's Harmony seam or ownership timing.

### IVA and Map as ownership contexts — NOT implementable without a Harmony patch {#camera-mode-contexts}

A **finding**, recorded here because it is a design constraint discovered by implementation, not a
backlog item. Plan §7 C5.1/C5.2 assumed "gatOS writes last, so the IVA seat-pin and the map's own
solution are bypassed". The decomp says otherwise, and the reason is the frame order above: gatOS's
write only survives because the *next* frame's controller writes nothing. Neither of these does:

- **`IVAController.OnFrame`** (`KSA/IVAController.cs:27-118`) — lines 29-38 read
  `if (!(Camera.Following is Vehicle vehicle)) { Program.HoveredViewport.NextCameraMode(); return; }`
  (and the same for a changed vehicle). gatOS's ownership *requires* `Following == null`, so this fires
  **immediately** and cycles the mode straight back out of IVA — on the **hovered** viewport, which need
  not even be the one gatOS bound. Line 41 then assigns `Camera.PositionEcl` from the seat
  **unconditionally**, and line 112 assigns `Camera.LocalRotation` on every frame but the switch frame,
  after the cone clamp (lines 82-108). The seat pin is not something a later writer can win; it is the
  *first* thing written each frame.
- **`MapController.OnFrame`** (`KSA/MapController.cs:124-289`) — lines 126-130:
  `if (Camera.Following == null) { Program.SetCameraMode(CameraMode.Free); return; }`; and lines 281-282
  assign **both** `Camera.PositionEcl` and `Camera.LocalRotation` from its own scope/orbit-view
  solution, unconditionally, at the end of every frame.

So making either an ownership context requires a Harmony patch that suppresses a controller's
`OnFrame` — precisely what this feature's design exists to avoid (and what the `unscience` cautionary
tale warns about: a patch there froze the other viewports outright). **Neither is offered**, and the
reasoning is written into `CameraDirector`'s own type remarks so the next reader does not re-derive it.
What C5.2 *does* ship is `MapController.Scope` as a first-class leaf (`/sim/camera/map/scope`) — the
part with standalone value.

One consequence worth recording: **hazard 10 (`Camera.NoRotation` changing what `PositionCce` and
`LocalPosition` mean) is moot for the owned camera.** `Take` sets `NoRotation = false` on the base
camera and unfollows, and with `_following == null` *and* `Parent == null` both `Camera.PositionEcl`
(`KSA/Camera.cs:106-127`) and `WorldRotation` (`:130-146`) bypass the flag entirely. It still matters on
the **restore** path, where it is already handled (`NoRotation` is written before `LocalPosition`, and
`CameraDirector.RestorePositionEcl` reproduces the `PositionCce` composition).

### Schedule tick (no patch, no KSA binding) {#schedule-tick}

The **timed command scheduler** (`gatOS.SimFs/Commands/`, plans/SCHEDULER_ASBUILT.md) is listed here
only because it adds a game-thread work site — it adds **no** Harmony patch and **no** `[KsaAnchor]`,
because it holds no KSA type at all. `Mod.TickSchedules(dt)` runs inside `DrivePerFrame`
**immediately before** the command drain — the **seventh game-thread work site** — so a command that
falls due on this frame is posted into the queue the very frame it executes, and a schedule's timing is
the frame grid rather than the frame grid plus one. Each tick: `ScheduleStore.Activate(ut)` (drain
transport-thread commits into live players, evicting *finished* players oldest-first **only under cap
pressure**), `AdvanceAll(renderMs, wallMs, utMs)` (each distinct clock advanced exactly once — shared
`@group` clocks included), `Tick(due, ut)`, then `CommandQueue.Post` per due entry.

**The three clock bases are sourced here and only here**, which is the one place a game update could
change *behaviour* without changing a binding: `render` is the frame's `dtPlayer`, which KSA clamps to
`1/MinTargetFrameRate` — so it lags true elapsed time after a hitch and never catches up (correct for
cinematics, and exactly why the other two exist); `wall` is gatOS's own `Stopwatch`, **stopped while
the registry is empty** so an idle gap is never banked into the first tick of the next schedule; `ut`
is the sim-time delta off `Universe.GetElapsedTime()` (through the sampler's already-anchored time
read, wrapped so a pre-first-step throw degrades to `0`), unavoidably discontinuous — a scene load
rewinds it, warp leaps it forward — so a backwards step is **clamped to zero** rather than rewinding a
player's timeline.

It **self-gates to two integer compares** while nothing is live (`_runners.Count == 0`,
`_ids.Count < MaxLive`), and `Scheduler.Tick` allocates nothing on a tick with 0 or 1 entries due.
Transport threads only ever touch a `ConcurrentDictionary`, a `ConcurrentQueue` and one volatile
immutable array (`ReserveId`/`Submit`/`Find`/`Players`/`IsIdLive`/`Count`); `Activate`/`AdvanceAll`/
`Tick`/`Execute`/`Clear` are game-thread only, and `IPostObserver.OnCommandResult` fires **inline on
the game thread** inside `CommandQueue.Drain`. **Failure mode:** a tick throw sets `_schedulesDead` for
the session with one error log — scheduling stops, nothing else does. Teardown rides
`Mod.TeardownGameCheats` (`ScheduleStore.Clear()`). Because scheduled commands go through the ordinary
executor, they inherit every action's own phase, errno, health latch and per-frame command budget
(`max_commands_per_frame`) unchanged — a schedule can therefore be starved by that budget under a
catch-up burst, which is what the coalescing policy and the `<id>/dropped` counter exist to bound.
Full inventory: [`non-ksa-surface.md#scheduler`](non-ksa-surface.md#scheduler).

### Threading phases (binding)
- **Frame phase** — `OnBeforeUi` → `CommandQueue.Drain(CommandPhase.Frame, …)`. Most actions (incl. the
  weld create/remove/enable/clear and `always_render_iva` toggle).
- **Solver phase** — Harmony prefix above → `CommandQueue.Drain(CommandPhase.Solver, …)`. The set is
  `SimCommand.SolverActions = { vessel.attitude_mode, vessel.attitude_frame, vessel.attitude_target,
  vessel.burn, debug.refill_fuel, debug.refill_battery, debug.teleport, debug.impulse }`. Phase is
  **derived from the action key** (`SimCommand.Phase`), the single source of truth — never passed at a
  construction site, so every transport routes identically. Rationale (FlightComputer `CopyFrom`
  snapshot/restore) is in
  [`ksa-write-surface.md`](ksa-write-surface.md#vessel-control-surface-g4).
  **`debug.teleport` / `debug.impulse` moved Frame → Solver at 2026.8.22.5348**: revs 5331/5339 put
  structural `PhysicsBubble` list- and pool-mutation on the solver thread, and the queued job is in
  flight across the entire GUI phase where the Frame lane drains. The proof, the engine's own
  `SyncWindowBubbles` invariant, and the one pre-existing Frame-lane race left unfixed
  (`StagingActuator` → `UpdateAfterPartTreeModification`) are in
  [the Harmony section above](#threading-phases).
- **Weld driver** — *not* a `CommandQueue` phase: a separate per-frame `Vehicle.Teleport` in `OnAfterUi`
  (the third mutation site, [`#welds-driver`](#welds-driver) above).
- **thug_life draw + validation** — *not* a `CommandQueue` phase: a per-frame draw recorded in the
  `gatos.thug_life` render postfix on `SuperMeshRenderSystem.RenderMainPass`, plus a per-frame
  `UpdateThugLife()` anchor-revalidation in `OnBeforeUi` (the fourth game-thread work site,
  [`#thug-life-patch`](#thug-life-patch) above). All on the main thread.
- **Paint driver (`DrivePaint`)** — *not* a `CommandQueue` phase: one game-thread tick in
  `DrivePerFrame`, **after** the Frame drain and **before the scene renders**, running three
  independently self-gated sub-drivers — part/EVA paint bindings, the clutter-texture reconcile, and
  `StickerManager.Tick` (anchor re-resolution + texture reconcile + the GPU/patch live edges). Each
  costs one branch when its registry is empty, so the whole tick is free while nothing is painted,
  bound or placed. The `paint.*` writes themselves are ordinary Frame-phase commands.
- **Sticker draw** — *not* a `CommandQueue` phase: a per-frame projected-decal pass recorded in the
  `gatos.stickers` render postfix on `RenderTarget.ResolveAttachments`, gated to the main viewport and
  installed only while ≥ 1 sticker is live ([`#stickers-patch`](#stickers-patch) above). Its per-frame
  anchor composition happens in `DrivePaint` above, before the scene renders — that ordering is what
  the composition needs. All on the main thread.
- **IVA cabin-physics driver** — *not* a `CommandQueue` phase: a per-frame step of a gatOS-owned physics
  world plus `Part.PositionParentAsmb`/`Asmb2ParentAsmb` writes on driven SubParts, in `OnAfterUi` (the
  sixth game-thread work site, [`#iva-cabin-sim`](#iva-cabin-sim) above). Off by default; the
  `debug.iva_*` registry writes themselves are ordinary Frame-phase commands.
- **always_render prefixes** — *not* a `CommandQueue` phase: read-only prefixes on the render-prep path
  (`Vehicle.GetWorldMatrix`/`UpdateRenderData`) consulting a volatile immutable id set — they mutate no
  game state beyond what the stock methods do ([`#always-render-patches`](#always-render-patches) above);
  the `vessel.always_render` registry write itself is an ordinary Frame-phase command.
- **Schedule tick** — *not* a `CommandQueue` phase, but the thing that *feeds* it: it runs in
  `DrivePerFrame` **immediately before** the Frame drain and `Post`s due commands into the same queue,
  so each one routes to its own phase by action key exactly as if a transport had submitted it (the
  seventh game-thread work site, [`#schedule-tick`](#schedule-tick) above). The seven `schedule.*`
  actions themselves are ordinary Frame-phase commands answered game-free.
- **Camera driver** — *not* a `CommandQueue` phase: a per-frame `Camera.PositionEcl`/`LocalRotation`/
  projection write at the end of `OnAfterFrame`, on **every** rendered frame (the eighth game-thread
  work site, [`#camera-driver`](#camera-driver) above). It self-gates to one branch while unowned; the
  28 `camera.*` writes themselves are ordinary Frame-phase commands, and **no camera action is in
  `SolverActions`** — nothing about the camera is visible to the vehicle solver.

Threading rules 1–5 (AGENTS.md): game state read+mutated **only** on the game thread; 9p/HTTP/MQTT
threads only enqueue `SimCommand` and read the last published snapshot; `VmHost` is one-semaphore async;
nothing blocks the render thread.

---

## Coordinate frames & numerics {#frames-and-numerics}

gatOS reads/writes across KSA's double-precision frames. A frame-math change is the archetypal **silent**
drift (compiles, wrong numbers) — re-verify in a live flight after any update.

| Frame | Meaning | Used by |
|---|---|---|
| **CCI** | Celestial-Centered Inertial | positions/velocities, attitude `Body2Cci`, teleport state vectors |
| **CCE / CCF** | Celestial-Centered (Earth-)Fixed / body-fixed | lat/lon (`GetLlaFromCcf`), `GetCci2Ccf`, FC custom-attitude `GetCce2Cci` |
| **ECL** | Ecliptic | body positions/velocities, vessel `position/ecl` |
| **body** | vehicle local | `Body2Cci` converts to CCI |

Frame conversion members touched: `IParentBody.GetCci2Ccf`/`GetLlaFromCcf`, `Vehicle.GetBody2Cci`,
`Orbit.Parent.GetCce2Cci`, `VehicleReferenceFrameEx.{GetEclBody2Cci,QuaternionToEulerAngles}`. Full
treatment: [`docs/KSA_CELESTIAL_COORDINATE_FRAMES.md`](../docs/KSA_CELESTIAL_COORDINATE_FRAMES.md).

**Numerics (Brutal).** All vector/quat math uses `Brutal.Numerics` (`double3`, `doubleQuat`, `float3`,
`int3`) from `Brutal.Numerics.dll` — a **separate assembly set** from `KSA.dll`. rev 4729
("Update KSA to use the latest Brutal packages") bumped these; gatOS compiled clean against the new
Brutal, so no numerics API moved. Rev 5618 (5638) renamed the whole `Brutal.Core.*` family
(`Brutal.Core.Common` → `Brutal.Core`, `Brutal.Core.{Logging,Numerics,Strings,Memory,Collections,Maths}`
→ `Brutal.{…}`) with **unchanged namespaces and a zero-diff `Brutal.Numerics` decomp** — only the
csproj `HintPath`s had to move. **Risk: Medium** — a Brutal change would break broadly across
`Game/Ksa/**` (numerics are everywhere), so it is worth scanning the Brutal changelog too, not just KSA.
Known gotcha preserved in code: `VesselReader` uses the *static* `double3.Transform(...)` to dodge the
extension-method overload that would drag `BepuUtilities` into resolution (CS0012).

**Verified clean at `2026.8.22.5348` (2026-08-23) — no frames or numerics drift, stated plainly.**
`Brutal.Numerics` `doubleQuat.cs` and `double3.cs`, plus `KSA/QuaternionEx.cs` and `KSA/Double3Ex.cs`,
are **byte-identical**. Handedness, quaternion component order, `Concatenate` argument order and
`CreateFromAxisAngle` conventions are all unchanged. Rev **5280** introduced a new `CelestialFrameMath`
helper, and it is a **pure refactor**: inlining each of its four helpers reproduces the old expression
textually, operand order included, so the results are **bit-identical**. Every other Cci/Cce/Ccf
accessor on `Celestial` is byte-identical, as is `CreateOrb2Cci`; `StellarBody.cs`, `CelestialBody.cs`,
`CelestialObject.cs`, `IParentBody.cs` and `BubbleOrigin.cs` are byte-identical.
**Therefore [`docs/KSA_CELESTIAL_COORDINATE_FRAMES.md`](../docs/KSA_CELESTIAL_COORDINATE_FRAMES.md)
needs no correction.**

> **One real change, and it is sub-metre (D8).** `Celestial.SampleCubeFacePointR`'s out-of-range branch
> replaced a 4-tap bilinear seam fetch with `UnfoldCubeFaceUv` + a single clamped nearest tap; the
> private `FetchTexelSeamlessR` was **deleted**; `GetFaceAndTexelFromDirection`'s texel index changed
> `(int)Math.Floor(u*w - 0.5)` → `(int)(u*w)`; and `DirectionToCubemap` went `private` →
> `internal static`. `GetTerrainHeightFromDirCcf`/`Ccc` themselves are unchanged.
> **What it touches:** `CameraFrames.GeoToEcl` / `TryEclToGeo` geodetic **altitude**, and
> `StickerAnchors`/`StickerPicker` terrain anchoring — in both cases only **near cube-face boundaries**
> and at sub-metre magnitude. The `/sim/camera/pose/geo` **round-trip property still holds**: both
> directions route through the same sampler, so they remain exact inverses of each other. Both
> `CameraFrames` anchors are re-stamped with this note.

---

## Reflection accessors (High risk — no compile guard) {#reflection-accessors}

These bind to KSA via reflection, so a rename/removal **cannot** fail the build — it surfaces only at
runtime as a degraded accessor (`/sim/status/accessors`). **Always re-verify these in a live flight after
an update even when the build is green.**

| Accessor | gatOS site | Reflected member | 5018 status |
|---|---|---|---|
| Manual throttle setter | `ThrottleActuator.cs:17,33` | `Vehicle._manualControlInputs` (private field) → `.EngineThrottle` (public field on the struct) | ✅ present (`Vehicle.cs:232` in 4939, 4980 **and 5018**; `ManualControlInputs.cs` untouched since 4750) |
| Light template clone | `LightActuator.cs:127` (`EnsureUnshared`/`ShallowClone`) | generic field-by-field clone of `LightModule.Template` + `Intensity`/`ColorRgb`/`OuterAngle`/`InnerAngle` (the per-instance "red-alert" unshare) | ✅ (`LightModule.cs` untouched since 4750 — not in the 4980 **or 5018** changed set) |

The throttle field is the single most fragile binding gatOS has (private field, reflection, High). It was
explicitly confirmed present in 4750 and re-confirmed in 4826 (decomp diff, 2026-07-03), 4892
(decomp diff, 2026-07-14), 4939 (decomp diff, 2026-07-16), 4980 (decomp diff, 2026-07-22) and 5018
(decomp diff, 2026-07-24). If a future
update removes it, `ctl/throttle` writes return
`Unsupported` ("manual throttle field not found in this build") and the read-back falls back to
`GetManualThrottle()` (public, still present). A live `/sim/status/accessors` check after each update
remains standard practice (decomp can lag the shipping binary).

**Re-verified 2026-08-23 against `2026.8.22.5348` — in the shipping binaries, not the decomp.** This
is the first pass that closed the gap the artifact table has always warned about ("decomp may lag the
shipping binary"). Every external TypeRef in the built `gatOS.GameMod.dll` was extracted, each
referenced type's full member surface (public + non-public, declared-only) was dumped from **both**
DLL sets via `MetadataLoadContext`, and the dumps diffed — 63 of 470 referenced types changed shape,
and **all ~15 reflection accessors resolve with compatible shapes in the real 5348 assemblies**:

| Accessor chain | 5348 status |
|---|---|
| `Vehicle._manualControlInputs` → `ManualControlInputs.EngineThrottle : float`, `.ThrusterCommandFlags : ThrusterMapFlags` | ✅ both still **public instance fields** on the struct |
| `KittenEva._renderable` → `KittenRenderable._characterAvatar` → `CharacterAvatar.Core : CharacterCore` → `.Scale : float` | ✅ whole chain intact; `0.01f` still means 1:1 (unchanged) |
| `Program._volumetricTrailRenderer`, `Program._planetTransparenciesRenderer` | ✅ |
| `VolumetricTrailRenderer._plumeTrailSegmentsManager` → `PlumeTrailSegmentsManager._settings` | ✅ (the two-hop re-bind the 5117 pass introduced) |
| `VolumetricExhaustTemplate.References` | ✅ |
| `VolumetricExhaustRenderer._currentAtmosphericPressure`, `._debugThrottle` | ✅ |
| `KSA.Atmosphere.Rendering.CloudRenderer._renderer`, `._cloudShadowsRenderer`, `._worleyNoise3dTarget` | ✅ |
| `PlanetRenderer._renderUboMap`, `._meshUboMap` | ✅ — but see the ⚠️ below |

> ⚠️ **The terrain UBO ring needed a code change even though the accessor was fine (C3).** Revs
> **5319–5325** (terrain precision rework) added four split-double anchor fields to
> `PlanetRenderer.MeshUbo` — `DirAnchorHi`, `DirAnchorLo`, `DirAnchorUvHi`, `DirAnchorUvLo` — which
> `GenerateMeshData` writes **per frame index, every frame**, from the live camera
> (`_meshUboMap.Offset(MeshUboStride * (NumCelestials * frameIndex + slot))`). `TerrainActuator.Mirror`
> whole-struct-copied frame 0 into every other frame-in-flight, so each `/sim/debug/terrain` write
> stamped frame 0's terrain anchor over the other frames' live values — one frame of wrong anchor per
> mirrored frame, in the brand-new precision path. Self-healing, but real; before 5348 every per-frame
> `MeshUbo` field was frame-invariant, which is why the copy had been harmless. `Mirror` is now
> **field-wise**, copying only what gatOS writes, and is therefore immune to the next such addition on
> either struct.

**Re-verified 2026-09-02 against `2026.9.7.5402`** — and this pass **added two reflection accessors**,
both born of the viewport rework ([`ksa-assets-and-versions.md#5402-pass`](ksa-assets-and-versions.md#5402-pass)):

| Accessor chain | 5402 status |
|---|---|
| `ViewportSeam.TrySetFixedController` → `GameViewport.FixedController` **protected `set`** (compiler-generated `set_FixedController`) | ➕ **new** — through 5348 `Viewport.FixedController` was a public writable field; the pose controller install (`CameraDirector.EnsureController`) and the stock restore at `Shutdown` now go through the property setter by reflection. A miss ⇒ `camera/enabled 1` answers `EOPNOTSUPP` ("the fixed-camera controller seam could not be installed"), logged once |
| `ViewportSeam.TrySetMode` → `ViewportBase.Mode` **protected `set`** (`set_Mode`) | ➕ **new** — the silent Fixed park / mode restore that used to be a public-field write. A miss falls back to `GameViewport.SetCameraMode`, which parks correctly but runs the controllers' switch hooks and `ClearHeldPlayerInput()` |
| every 5348 chain above (`_manualControlInputs` + struct fields, the `KittenEva` scale chain, the six `FxReflect` handles, `PlanetRenderer._renderUboMap`/`_meshUboMap`, the EVA paint `_renderable`/`_characterAvatar` fields) | see the binary surface diff in the pass record |

**Re-verified 2026-09-25 against `2026.9.22.5482`** — this pass **added four compiler-blind bindings**
(all in the part-paint seam, [`ksa-assets-and-versions.md#5482-pass`](ksa-assets-and-versions.md#5482-pass))
and **retired one** (the IVA `AddInstance` postfix):

| Accessor chain | 5482 status |
|---|---|
| `PartPaintPatches` → private `PartTreeRenderData.WriteState(Batch inBatch, int inSlot, Part inPart)` (Harmony **postfix**, resolved by name + exact parameter types via `GetNestedType("Batch", NonPublic)`) | ➕ **new** — the only writer of cached static-part state bits (IL 255 bytes, not `AggressiveInlining`, far over the JIT inline budget). The postfix takes the private nested batch as `object` |
| `PartPaintPatches` → private `PartTreeRenderData.WriteDynamicState(DynamicBatch inBatch, int inSlot, PartModelDynamicModule inModule)` (postfix) | ➕ **new** — the only writer of cached dynamic-part state bits (IL 304 bytes) |
| nested `PartTreeRenderData+Batch.StateBitFlags` / `+DynamicBatch.StateBitFlags` (`int[]`, public field on a private type) via `AccessTools.FieldRefAccess<int[]>` | ➕ **new** — type-checked at resolve; any miss nulls the target so paint refuses to arm (`EOPNOTSUPP`, `degraded`) instead of arming a no-op |
| `PartTreeRenderData.InvalidateStates()` (public) via `Vehicle.Parts.RenderData` | ➕ new public binding (compile-checked) — the cache invalidation `PaintManager.SyncPartStates` drives |
| `IvaForceRender` → private `PartModel.AddInstance(PerInstanceData, PerInstanceDent, IViewport, int)` postfix | ➖ **retired** — unreachable on the rasterized path since rev 5456 |
| part-paint `PartModel{,Dynamic}Module.UpdateRenderData` prefix/finalizer pairs + the `PartModel{,Dynamic}.AddInstance` prefixes | ➖ **retired** — the targets were deleted (the 4 CS0117 errors) / bypassed |
| every 5402 chain above (`_manualControlInputs` + struct fields, `KittenEva` scale chain, `ViewportSeam` protected setters, all 11 `FxReflect` names, `PlanetRenderer._renderUboMap`/`_meshUboMap`, EVA paint fields) | ✅ resolve with the same types; only FX line numbers moved |

**5554 reflection and paint re-verification:** the private
`PartTreeRenderData.{WriteState,WriteDynamicState}` methods, nested `StateBitFlags` arrays,
`Compose` copy, and `InvalidateStates()` remain present with the same behavior. `PartModel` and
`PartTreeRenderData` render gates are unchanged, so the IVA/always-render overrides retain their
current hooks. The private `Vehicle._manualControlInputs.EngineThrottle`, protected viewport setters,
EVA avatar/material chains, and all `FxReflect` fields still resolve; no new reflection field or
Harmony target was added in this pass. A successful build alone cannot establish those semantics,
so the static source and shipping binary were both checked.

Unlike the earlier passes, the new paint seam was also **executed**, not just resolved: `KSA.dll` is
IL-only (no ReadyToRun) but x64-flagged, so an IL-identical scratch copy with only the COFF `Machine`
field set to ARM64 was loaded under .NET 10 (macOS ARM64) with Harmony 2.4.2, and gatOS's own
`PartPaintPatches.Resolve` + `PaintManager.ApplyPatches`/`RemovePatches` were driven against KSA's real
`WriteState`/`WriteDynamicState` — **18/18 checks passed** (see the pass record).

**This does not retire the live check.** A `MetadataLoadContext` diff proves the members exist with
the right shapes; it cannot prove the *chain* resolves through live objects, that the Harmony installs
took, or that a value still means what it meant. `cat /sim/status/accessors` after a flight exercising
throttle, translate/rotate, staging and an FC setpoint stays on the
[`../docs/VALIDATION.md`](../docs/VALIDATION.md) list.

### FX-editor reflection accessors — `FxReflect` (no patches, no driver) {#fx-accessors}

The four FX editors (`/sim/debug/{engineplume,plumetrail,clouds,terrain}`,
`Game/Ksa/Fx/FxReflect.cs`, plans/FX_EDITORS_PLAN.md) are gatOS's **largest reflection surface** — but
also its most contained one: **no Harmony patch, no per-frame driver, no GPU resources**. All the
reflection does is reach a handful of handles KSA keeps private; everything gatOS then reads or writes
through those handles is public API. The write/read rows are on
[`ksa-write-surface.md#fx-editors`](ksa-write-surface.md#fx-editors) /
[`ksa-read-surface.md#fx-editors`](ksa-read-surface.md#fx-editors).

| Latch key | gatOS site | Reflected member | 5056 status |
|---|---|---|---|
| `fx.trail_renderer` | `FxReflect.Trail` | `Program.Instance._volumetricTrailRenderer` (private instance field) — the only handle on the one `VolumetricTrailRenderer` | ✅ present (`Program.cs:160`) |
| `fx.trail_rebuild` | `FxReflect.RebuildTrail` | `VolumetricTrailRenderer.RebuildFrameResources()` (private instance **method**, invoked only when `render/self_shadow_steps` crosses zero) | ✅ born at 5638 (`VolumetricTrailRenderer.cs:558`); `Device.WaitIdle()` inside → one-frame hitch |
| `fx.plume_templates` | `FxReflect.PlumeTemplates` | `VolumetricExhaustTemplate.References` (internal static `SerializedCollection<…>`) → public `GetList()` | ✅ present (`VolumetricExhaustTemplate.cs:37`); degrade falls back to harvesting ids off live nozzles |
| `fx.cloud_renderer` | `FxReflect.Clouds` | `Program.Instance._planetTransparenciesRenderer` (private) → `GetCloudRenderer()` (public) | ✅ present (`Program.cs:152`, `PlanetTransparenciesRenderer.cs:87`) |
| `fx.cloud_apply` | `FxReflect.CloudApply` | `CloudRenderer._renderer` / `_cloudShadowsRenderer` / `_worleyNoise3dTarget` (private) — the three arguments the layer re-upload needs (`_planetToCloudRenderData` itself is public) | ✅ present (`CloudRenderer.cs:95,151,235`) |
| `fx.terrain_renderer` | `FxReflect.Terrain` | *(none — `Program.GetPlanetRenderer()` is public)*; the latch exists so a missing renderer degrades terrain alone | ✅ present (`Program.cs:491`) |
| `fx.terrain_ubo` | `FxReflect.TerrainUbo` | `PlanetRenderer._renderUboMap` / `_meshUboMap` (private readonly `MappedMemory`, host-visible + coherent); strides/counts from the public `PlanetUboStride`/`MeshUboStride`/`NumCelestials`, frames from `Program.GetRenderer().MaxFramesInFlight` | ✅ present (`PlanetRenderer.cs:250-252`) |
| `fx.terrain_tess_range` | `FxReflect.SetTessellationRange` | `PlanetRenderer._tessellationRange` (private `float`, **write only** — reads use the public `TessellationRange` getter); the range compute tessellation and planet frustum culling use | ✅ born at 5707 (`PlanetRenderer.cs:326`); type-checked as `float` at resolve |

**Lifecycle.** Each `FieldInfo` is resolved **lazily on first use, once, and cached** in a plain static
(resolution is idempotent, so a torn read at worst re-resolves); every accessor is **null-tolerant** —
it returns `null` plus a human-readable reason instead of throwing, and the caller turns that into a
`KsaHealth` latch (`FxReflect.Degrade` → `EOPNOTSUPP` for that capability only) or, for the cloud apply,
into a **silent degrade that still reports `Ok`** because the data write already landed. A later success
clears the latch (`FxReflect.Healthy`). All resolution and use is **game-thread only** — the Frame
command drain and the sampler tick. **Teardown** is `Mod.TeardownGameCheats` → `FxPristine.RestoreAll()`
(replays every captured pristine value through the actuators' own write paths, so a restore runs the same
propagation/apply a set does) then `FxEditorReader.Reset()` (drops the sampler memo). There is nothing
else to unwind: no patch to remove, no GPU object to free.

The terrain UBO write is the one place gatOS writes **GPU-mapped memory** (unsafe `ref` spans over the
reflected `MappedMemory`, frame slot 0 + the frames-in-flight mirror copy) — on the same main thread the
game's own Terrain Editor writes it from, into host-visible + host-coherent memory. Verified
`2026-08-01` against `2026.7.10.5056`; re-verified 2026-09-25 against `2026.9.22.5482` — all 11
reflected names resolve with the same types, only lines moved (`Program._planetTransparenciesRenderer`
`:177`, `_volumetricTrailRenderer` `:185`, `GetPlanetRenderer` `:562`; `CloudRenderer._renderer`/
`_worleyNoise3dTarget`/`_cloudShadowsRenderer` `:109/165/245`; `_plumeTrailSegmentsManager` `:170`;
`VolumetricExhaustTemplate.References` `:56`), and `PlanetRenderer.cs` (UBO structs, strides, slots) is
unchanged. ⚠️ One latch-behaviour drift: since rev 5446 the cloud renderer is constructed whenever
`GameSettings.UseCloudUpscaling()` is true — clouds **or** plume trails **or** explosions — so with clouds
off but trails/explosions on, `fx.cloud_renderer` no longer latches degraded (the data write already
returned `Ok` either way; it now also re-uploads to a renderer that does not draw clouds). Because none
of these can fail the build, they belong on the
"re-verify live after every update" list with the throttle field — live pass pending in
[`../docs/VALIDATION.md`](../docs/VALIDATION.md).

**5554 FX UBO and trail behavior:** `PlanetUbo.TanMeanSlopeRoughness` is now the tangent of the
published roughness angle, so `TerrainActuator` writes `tan(degrees * PI/180)` and reads
`atan(value) * 180/PI`. Rev 5534 moved viewport-dependent mesh anchors into
`PlanetViewportData.MeshViewportUbo`; the reflected `_renderUboMap`/`_meshUboMap`, per-body slot
arithmetic, and field-wise frame mirror still target the correct rings. Rev 5509 changed plume
radius growth to follow exhaust entrainment. `PlumeTrailSettings.ExpansionTimeSeconds` remains an
accessible field but now delays grouped-trail lifetime fading, so this is documented as a value
meaning change rather than a path or binding removal.

**5638 trail self-shadow specialization:** `SelfShadowStepCount > 0` is now also baked into the
trail raymarch pipeline (specialization constant 6, `VolumetricTrailRenderer.cs:874`;
`RaymarchVolumetricTrail.comp:68`), and the stock editor rebuilds frame resources when the slider
crosses zero. `TrailActuator` does the same through `fx.trail_rebuild` on both the write and the
pristine-restore paths, so `0 = off` and every `N > 0` keep working; without it a write of N after a
rebuild at 0 would read back N and draw no self-shadowing.

**5707 compute tessellation range:** with the tessellation setting on, KSA now tessellates terrain in a
compute pass by default (`PlanetTessellation.UseCompute = true`). That pass and the planet frustum
culling read the renderer-wide `PlanetRenderer._tessellationRange`, not the per-body
`PlanetUbo.TessellationRangeMeters`, which only the hardware `.tese` path still reads. The stock editor
edits the field and mirrors it into the nearby body's UBO. `TerrainActuator` now does both through
`fx.terrain_tess_range`, reads the active path's value, and keeps the shared range's pristine value as
its own capture under the global terrain entity, so teardown and per-body resets restore it exactly. All
other reflected FX names resolve with identical types at 5707 (`CloudRenderer` fields now `:232/:264/:322`
after the per-viewport refactor; `_renderUboMap`/`_meshUboMap` `:260/:262`).

---

## Churn machinery (how the coupling defends itself)

| Mechanism | File | Role |
|---|---|---|
| `[KsaAnchor]` attribute | `Game/Ksa/KsaAnchor.cs` | documentary marker on every KSA-touching member (`Member`, `SourceFile`, `Verified`, `GameVersion`, `Risk`, `Notes`). The grep target when a build breaks; the **source of truth** this whole `scope/` folder mirrors. |
| `KsaHealth` | `Game/Ksa/KsaHealth.cs` | per-accessor degrade latches (game-thread-only dict); first fault logs once, publishes to `/sim/status/accessors`, a later success clears it. The runtime safety net. |
| `KsaCatalog` | `Game/Ksa/KsaCatalog.cs` | the only place actuators are reached: dispatch table, authority gate, per-command try/catch → `KsaHealth`. |
| `VesselReader.BuildFull` guard | `Game/Ksa/Readers/VesselReader.cs` (`Sample`) | whole detail-pass try/catch: an extension-API drift falls back to `BuildCore`, keeping core telemetry and dropping the extension dirs. |
| Build against new DLLs | `KSAFolder` resolution | the **compile-time alarm**: non-reflective renames/removals become errors at the anchor sites. |

Two-layer defense: **build = catches structural breaks; health latch = catches runtime drift.** Neither
catches *semantic* drift (units/frames) — that needs the decomp diff (playbook step 3) + live validation.

---

## Mod-ecosystem ABIs (NOT KSA game state) {#mod-ecosystem-abis}

These are couplings to the **mod ecosystem**, separate from KSA-game churn — they change on their own
schedules and a KSA update does not touch them. Listed so the coupling census is complete.

> ⚠️ **Refined at 5168 — "a KSA update does not touch them" is about the *ABI*, not the *companion
> mod*.** The purrTTY **contract** is indeed KSA-independent, but purrTTY the mod has its own
> game-coupled render patches, and rev 5154 broke them: `purrTTY.GameMod`'s
> `RenderTranslucencyPassPatch` and `OffscreenRenderTarget` bound to the deleted `KSA.OffscreenTarget`
> / `KSA.RenderTarget` / `Program.OffScreenPass`, so an unpatched purrTTY **hard-crashes KSA on the
> first rendered frame** with `TypeLoadException: Could not load type 'KSA.OffscreenTarget'` — a
> failure that looks like a gatOS crash (gatOS is loaded and in the log) but is not. **Operational
> rule: when a KSA update breaks gatOS's render bindings, assume purrTTY needs the same migration and
> rebuild both before attempting any in-game validation.** Fixed 2026-08-05: purrTTY's offscreen target
> now owns its attachments/render pass/framebuffer outright (rather than borrowing KSA's deleted
> helpers), its quad pipeline sources formats + sample count from `Program.OffscreenTarget`, and its
> scene barrier uses the tracked-state `PipelineBarrier2(IRenderImage, ImageBarrierInfo)`.

**Unaffected at `2026.8.22.5348`.** Nothing in this section moved: a KSA game update does not move
purrTTY's contract, the StarMap loader, or ModMenu. The 5168 refinement above still stands as the
operational rule — the *contract* is KSA-independent, but purrTTY the mod has its own game-coupled
render patches, so re-check it whenever a KSA update breaks gatOS's render bindings. This pass broke
none: `KSA.Rendering/RenderTarget.cs` is untouched (see
[`ksa-assets-and-versions.md#render-refs`](ksa-assets-and-versions.md#render-refs)).

| ABI | gatOS site | Pin / source | Notes |
|---|---|---|---|
| **purrTTY contract** | `Mod.cs` (`CustomShellRegistry.Instance.RegisterShell`), `gatOS.Ssh/SshShellSession : ICustomShell` | `vendor/purrTTY/` (committed, pinned) | The inter-mod ABI for the terminal. Shared over the StarMap ALC at runtime (D6). A contract change is its own refresh (`vendor/purrTTY/README.md`), independent of KSA. |
| **StarMap loader** | `Mod.cs` `[StarMap*]` attributes; `CustomShellRegistry` resolution | `StarMap.API` (loader-supplied) | Lifecycle attributes only; the loader resolves dependency-mod ALCs. |
| **ModMenu** | `Game/Mod.Game.cs` `[ModMenuEntry("gatOS")]` | `ModMenu.Attributes` (optional companion mod) | Optional — the Harmony menu fallback covers its absence. |
| **ImGui** | `Game/Mod.Game.cs` status window | `Brutal.ImGuiApi` | UI only; render-thread, reads volatile state. |

See [`non-ksa-surface.md`](non-ksa-surface.md) for the rest of the game-free surface, and
[`ksa-assets-and-versions.md`](ksa-assets-and-versions.md) for the KSA assets these couplings resolve
against.
# Paint runtime coupling

Part paint installs a shader-file compiler prefix and exact postfixes on
`PartTreeRenderData.WriteState`/`WriteDynamicState` only while the runtime master is enabled.
Those postfixes OR the paint bits into KSA's cached per-tree state slots; arm/disarm and rule
changes invalidate the loaded trees through `PartTreeRenderData.InvalidateStates()`.
Enable is preflighted and transactional, foreign compiler prefixes are a hard conflict, and a
failure falls back to stock. Disable/unload removes only the stored gatOS methods before KSA's
deferred renderer rebuild. EVA paint uses no Harmony patch; its game-thread tick conditionally
rebinds captured material-index arrays to owned clones. The 5554 cached writers and shader
`MeshIndirect` state-bit/sampled-color hooks are unchanged. See `plans/PAINT_ASBUILT.md` for the
full contract.

# Clutter texture runtime coupling

Custom clutter textures install **no Harmony patch at all** — the whole feature is one game-thread
tick (`ClutterTextureBridge.Tick`, driven by `PaintManager`, the same Frame drain `TerrainActuator`
runs in). That tick is revision-gated: `TextureStore.Revision` bumps only on a real desired-state
change (bind/unbind/clear/delete-of-bound/re-commit-of-bound), and the tick returns before touching
any KSA API when it matches the last reconciled value, so idle cost is one integer comparison and
there is deliberately no runtime master switch. Transport threads only ever mutate the game-free
store. The single real hazard is lifetime, not binding: destroying a `VkImage` still referenced by a
frame in flight corrupts the device, so nothing is ever disposed inline — `Restore` re-points the
slot and queues the image for `MaxFramesInFlight + 1` ticks (`DrainRetired`), and `Dispose` restores
every slot, calls `GraphicsAndCompute.WaitIdle()`, then drains. **Unvalidated risk:** the upload path
takes a discrete `Renderer.Allocator.CreateStagingPool(...)` + `Submit().Wait()` — the same shape
`ThugLifeTextureFactory` already ships — while `FrameCapture`'s header states that GPU work submitted
out-of-band alongside the engine's in-flight frames corrupts the device. The reconciliation is
reasoning, not evidence, and needs a live check. See
[`plans/GATOS_CUSTOM_CLUTTER_TEXTURES_PLAN.md`](../plans/GATOS_CUSTOM_CLUTTER_TEXTURES_PLAN.md).

**5554 clutter descriptor rebind:** `BindlessTextureLibrary.SetTexture` now accepts a third
`VkImageLayout` parameter. Both the override and captured stock-view restore use
`ShaderReadOnlyOptimal`, the layout `GpuTextureSystem` uses for color assets. The stock handle is
still reused, and the deferred retire queue still keeps the custom image alive across in-flight
frames. `GroundClutterRenderer` changed multi-viewport culling internals, while the clutter
catalog fields and stock texture references used here remain stable.

## 5707 runtime findings {#5707-findings}

- **No new hook, patch target or lazy patch.** All 39 reflection/Harmony lookups resolve with identical
  names, types and signatures in 5638 and 5707; `DebuggableAttribute` is still `0x002` with no
  ReadyToRun, so `InlineGuard.Targets()` is unchanged. IL size changes only: `Program.RenderGame`
  4104 → 4036 B, `PartModel..ctor(Template)` 77 → 100 B, `CloudRenderer.RecreateLayerPipelines`
  1720 → 164 B (not called by gatOS).
- **Display transpiler** re-verified on the shipped IL — tail still `ldloc.1; call
  VkDeviceExtensions::End<CommandBuffer>(!!0); ret`. Experimental HDR (rev 5645, `GameSettings.Hdr`, off by
  default) inserts `RenderHdrSceneComposite` before `RenderFinalComposite` (skipped while HDR is active)
  and makes `Program.HdrPresent` the main viewport's composite target; the capture still reads the linear
  `R16G16B16A16SFloat` offscreen colour before any tonemap. The UI coverage stamp now records inside the
  opaque pre-pass, which also draws terrain and ground clutter (revs 5657, 5678) — `UiPixelCulling()`
  (`GameSettings.cs:3588`, one caller) still gates it.
- **Step limit at dose thresholds (rev 5688).** `GetJobSimStep` now also clamps to
  `Universe._stepLimitTime`, set by `LimitNextStep` during crew-dose crediting and reset in
  `ApplyVehicleSolvers`. Nothing changes it between the frame's two `GetJobSimStep` calls, so the weld
  driver's second call stays idempotent.
- **New reflection accessor** `fx.terrain_tess_range` — see [the FX table](#reflection-accessors).
- **Binary break for pre-built mods.** `Part.SubtreeModules` (field → property) and
  `SimpleVkTexture.ImageView` (→ `VkImageView`) make a 5638-built `gatOS.GameMod.dll` throw on 5707; and
  `../purrtty` (`ImageTextureCache.cs:168`) binds the same removed `ImageView`, so rebuild purrTTY too
  before in-game checks.

## 5638 runtime findings {#5638-findings}

- **Optimised KSA build (rev 5630)** — see [the inline guard](#inline-guard). The display transpiler
  was re-verified on the shipped IL (`ldloc.1; call End<CommandBuffer>; ret` tail intact); every
  permanent patch target and reflection accessor resolves with identical signatures/types.
- **Brutal assembly rename (rev 5618)** — `Brutal.Core.*` → `Brutal.*` file names, unchanged
  namespaces; csproj `HintPath`s only. See [frames & numerics](#frames-and-numerics).
- **Sim-step growth cap** — `Universe.ApplyVehicleSolvers` sets `_maxStepSimSeconds` (2× the last
  step, solver-cost limited) and `GetJobSimStep` clamps to it and writes `_achievedSpeedFraction`
  (`Universe.cs:1914-1944,2612-2628`). The frame order (`ApplyVehicleSolvers → GetJobSimStep →
  ExecuteNextVehicleSolvers → OnFrameViewports → if (DrawUI) {OnDrawUiFrame; OnDrawUiViewports} →
  render`) is unchanged, so the solver-drain prefix and the weld driver's second `GetJobSimStep` call
  (idempotent with no intervening `ApplyVehicleSolvers`) still see the queued step. The camera
  director's `SetSimulationSpeed` ramps are now rate-limited by the cap.
- **Hook call sites unchanged** — `DrawProgramMenusHook` (inside `_isMenuBarVisible && DrawUI`),
  `GameViewport.OnFrame(double)`, `Program.GetPlayerDeltaTime`, `UiPixelCulling()` (`GameSettings.cs:3472`,
  one caller). Linux now starts on X11 by default (5622); detached windows are off on native Wayland.

## 5482 runtime findings {#5482-findings}

The compiler-visible break (rev 5456 deleted `PartModel{,Dynamic}Module.UpdateRenderData`) hid a
compiler-invisible one: `PartTreeRenderData.Compose` writes rasterized static instances straight into
`ViewportData.InstanceList` without calling `PartModel.AddInstance`, so the old paint seam would have
installed and painted nothing. Paint now postfixes the two private cached-state writers and invalidates
trees on change; the IVA editor `AddInstance` postfix is retired. See the
[pass record](ksa-assets-and-versions.md#5482-pass) and the [reflection accessors](#reflection-accessors).

Every other Harmony target holds: the solver-drain prefix (now preceded by `PartTree.FlushDirtyDerived`/
`FlushDirtyResourceManagers`, with bubble eviction on the worker and islands solved inside the same
`VehicleSolver` job), the menu postfix, the display transpiler + `UiPixelCulling` prefix, the sticker
resolve postfix, both `gatos.always_render` prefixes, the camera `GameViewport.OnFrame(double)` hook, and
`thug_life`'s postfix on the re-signatured `RenderMainPass(IViewport, CommandBuffer)`, which binds its
`commandBuffer` parameter by name. `VehicleSolver.Wait()` still joins all work before weld and IVA
writes; `JobSystems.ConcurrentWorkers` → `NearestOrbitAndPerformanceWorker` (rev 5480) is unreferenced.
Part pose/scale writes raise `PartTreeRenderData.InvalidateTransforms()` through the setters gatOS
already uses, so IVA floating objects and scaled parts still render at the written pose.
`PartTree`'s new structure lock (`AssertStructureWritable`) is satisfied: gatOS never calls
`Split`/`Merge`/`TransferPartSubtreeTo`, and its structural edits go through `InputEvents` on the main
thread. Brutal/Planet decomp is unchanged (numerics conventions carry over) and Bepu is byte-identical.
Live GPU, reflected live-object chains and paint rendering require the
[5482 live checklist](../docs/VALIDATION.md#ksa-5482-upgrade).

## 5438 runtime findings {#5438-findings}

The compiler-invisible break set is `PartModel`/`PartModelDynamic.AddInstance` overload ambiguity
and the new color-only `RenderTarget.ResolveAttachments(...,false)` call. Paint and IVA use the
private shared overload, IVA pairs dent/instance writes, and stickers skip the early resolve.
See the [pass record](ksa-assets-and-versions.md#5438-pass) for old/new source evidence.

All remaining reflection chains retain their members: manual controls, EVA scale and material
clones, template enumeration, trail/cloud/terrain handles, mapped UBO pointers, and the protected
camera setters. `FxReflect.PlumeModifierArgs` is retired with upstream `UpdateModifiers`; its
`_debugThrottle` lookup would now miss. No missing member is silently accepted as an audit pass.

All other Harmony targets retain compatible signatures; `GameViewport.OnFrame(double)` and the
solver/menu seams preserve their calling order. Numerics rev 5419 is a real SIMD/generic-math
rewrite; source review preserves coordinate algebra but does not prove every hardware branch.
`VehicleSolver.Wait()` still joins all bubble-horizon jobs before weld and IVA writes. Typed FMOD
calls compile, but native audio, reflected live object chains, and GPU correctness require the
[5438 live checklist](../docs/VALIDATION.md#ksa-5438-upgrade).

Full evidence and automated validation: [5438 pass](ksa-assets-and-versions.md#5438-pass).

## 5801 runtime findings {#5801-findings}

The 5707→5801 source review confirms solver/menu/camera target signatures and write timing, the
manual-input/light reflection shapes, cached paint writers/`StateBitFlags`, EVA/avatar material
slots, terrain/cloud/trail reflection handles, render-target resolve window and display tail hook.
The recovered optimized-JIT `InlineGuard` remains required before other hooks are installed.
Frame conventions and double3/doubleQuat operations retain their meaning.

The exhaust registry reflection **moved** from `VolumetricExhaustTemplate.References` to internal
`ModLibrary.AllExhaustTemplates`. The generic `ModLibrary.TryGet` dispatcher omits this family, so
plume edits must search that registry too. Existing health reporting remains capability-local.
Paint's old free-bit assumption was **invalidated** by stock yellow/purple bits 11/12; new CPU and
GLSL packers use 13..30. `FrameCapture` now retains each ring slot's capture mode/source format and
decodes 4-byte B10G11R11 or 8-byte RGBA16 explicitly. Unknown CPU source formats fault before
recording a copy. Render success still requires a GPU/live test.

The camera ray API now expects logical pixels, so center picking follows `ScreenSize`. Native
`VertexInput` and returned `ShaderStages` lists now need deterministic disposal; stage-wrapper
disposal does not destroy the engine-owned shader modules. The quad's and stickers' other barriers,
descriptor bindings, target filtering and teardown ordering retain their audited behavior.

[5801 evidence and automated results](ksa-assets-and-versions.md#5801-pass);
[live reflection/render checklist](../docs/VALIDATION.md#ksa-5801-upgrade).

5801 shipping-DLL probes resolve all eight inline-guard targets and the reflected fields/setters
listed above. KSA and Planet.Render.Core remain optimized (`DebuggableAttribute=0x2`) with no
ReadyToRun native header in both supplied builds. The unique `Program.RenderGame` overload ends
`ldloc.1; call VkDeviceExtensions.End<CommandBuffer>; ret` in the actual IL, preserving the capture
transpiler's final-End pattern. These are metadata/IL checks, not a live patch-install or GPU test.
