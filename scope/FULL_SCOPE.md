# gatOS — Full Scope & Game-Integration Map

> **What this folder is.** `scope/` is the durable, structured catalog of **every gatOS feature and
> exactly how it touches the Kitten Space Agency (KSA) game** — the document you read *first* when a
> KSA update lands to answer one question: **"will this game update break gatOS, and where?"**
>
> It is deliberately separate from the other docs because it has a different job:
> - [`SPEC_9P_FILESYSTEM.md`](../SPEC_9P_FILESYSTEM.md) is the **API catalog** (every `/sim` path, format, unit) — the user-facing contract.
> - [`docs/KSA_INTEGRATION_MATRIX.md`](../docs/KSA_INTEGRATION_MATRIX.md) is the **at-a-glance anchor mirror** (one row per `[KsaAnchor]`).
> - **`scope/` is the break-impact view**: for each feature, the precise gatOS code site, the KSA
>   member it binds to, the **decompiled-source file and asset/XML path** that backs it, the failure
>   mode if KSA moves it, and how that failure surfaces. The `[KsaAnchor]` attributes in
>   `gatOS.GameMod/Game/Ksa/**` remain the **source of truth**; this folder is the human, cross-referenced,
>   "what depends on what" companion.

**Maintenance is mandatory.** Any change to a gatOS feature or its KSA binding MUST update the relevant
`scope/` page in the same work item — see the *Instruction Maintenance Mandate* in
[`AGENTS.md`](../AGENTS.md). Keeping `scope/` stale defeats its entire purpose.

---

## 0. How to use this folder when a game update lands (the break-check playbook)

This is the operational heart of `scope/`. gatOS only takes a KSA dependency in **one project**
(`gatOS.GameMod`) and that dependency is funneled through `[KsaAnchor]`-marked accessors, so a game
update's blast radius is small and discoverable. The procedure:

1. **Read the changelog first.** Each game-assemblies checkout ships a `current/version.json` with the
   full per-revision commit log of that build. Diff is trivial:
   - New / current build: `…/ksa-game-assemblies/current/version.json`
   - Previous build: `…/ksa-game-assemblies_<old-version>/current/version.json`
   Scan the commit messages for anything touching a subsystem listed in this folder's inventory
   (electrical, docking, flight computer, staging/sequences, parts/modules, numerics/Brutal, Situation,
   Vehicle control, **and render internals** — `SuperMeshRenderSystem`, `Program.OffScreenPass`/the render
   pass, the Vulkan/`Planet.Render.Core` surface, or the `UnlitMesh` shaders, which back the `thug_life`
   quad and are gatOS's **highest-churn** coupling; **plus the sticker seam** —
   `KSA.Rendering.RenderTarget.{ResolveAttachments,DepthImage,ColorImage}`, `GridPass` (the pass
   stickers are a port of), `BarrierBatch`/`ImageBarrierInfo.Presets`, `GlobalShaderBindings`,
   `BindlessTextureLibrary`, `Program.{OffscreenTarget,RenderedViewport,MainViewport,SetViewport,
   ResourceFrameIndex,PointClampedSampler,ColorFormat}` and the `Common/*.glsl` UBO/texture-set
   layouts; render internals churn faster than the gameplay APIs
   and are not as reliably changelog-covered, so re-verify **both** the `thug_life` quad and a live
   sticker in flight on any update — see
   [`ksa-assets-and-versions.md#render-refs`](ksa-assets-and-versions.md#render-refs)). See
   [`ksa-assets-and-versions.md`](ksa-assets-and-versions.md) for how versions and the decomp/dll/Content
   layout are organized.

2. **Build against the new assemblies — this is the alarm system.** gatOS resolves the KSA reference
   DLLs through `KSAFolder` (default: the sibling `../ksa-game-assemblies/current/dll/`), so a plain
   build compiles `Game/Ksa/**` against whatever is checked out:
   ```bash
   dotnet build gatOS.GameMod      # redirect deploy if KSA is running: GATOS_DIST_DIR=<tmp> dotnet build gatOS.GameMod
   ```
   Any **renamed/removed/retyped member gatOS binds to non-reflectively becomes a compile error at the
   exact `[KsaAnchor]` site.** That error list *is* the work list. (Reflection-based accessors —
   throttle field, light-template clone — can't fail at compile time; check them at runtime via
   `/sim/status/accessors`. They are flagged `High` risk and enumerated in
   [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md).)

   > **⚠️ The first error list is NOT the work list — iterate to green.** Roslyn reports
   > **declaration-phase** errors (types in method signatures, field/property types) *before* it binds
   > any method body, and **skips body binding entirely while any declaration error is outstanding**.
   > So a single bad parameter type can mask every other break in the project. The 5261 pass hit this
   > exactly: the first build reported **one** error (a `SimTime` parameter on `VesselReader.TimeUntil`)
   > and hid **nine** more that only appeared after it was fixed. **Fix, rebuild, repeat until the build
   > is green** — only then is the error list complete.

   > **⚠️ A green build is an alarm that did not fire, not a survey — and the 5348 pass is the proof.**
   > That pass produced **zero** compile errors and still found three real breaks plus a long-standing
   > pre-existing bug. It also added a technique worth reusing: a **binary-level member-surface diff.**
   > Extract every external TypeRef from the built `gatOS.GameMod.dll`, dump each referenced type's
   > full member surface (public + non-public, declared-only) from **both** `dll/` sets via
   > `MetadataLoadContext`, and diff the two dumps. This checks the **shipping binaries**, which is
   > what the reflection accessors and Harmony targets actually bind to — the decomp is a readable
   > approximation that can lag. At 5348 it reported **63 of 470 referenced types changed shape** while
   > the compiler reported nothing at all. Mechanics:
   > [`ksa-assets-and-versions.md#5348-pass`](ksa-assets-and-versions.md#5348-pass).

3. **Diff the decompiled source for silent semantic drift.** A member can keep its name and signature
   but change *meaning* (units, frame, what a value represents) — these compile clean and are the
   dangerous ones. For every changelog hit, open the matching decomp file in **both** trees and compare:
   ```
   <new>/current/decomp/KSA/<File>.cs   vs   <old>/current/decomp/KSA/<File>.cs
   ```
   The `[KsaAnchor].SourceFile` of each accessor (e.g. `KSA/DockingPort.cs`) names the file to open.

4. **Fix, re-anchor, re-document.** For each break/drift: relocate the API, fix the accessor, update its
   `[KsaAnchor]` (`Member`, `Verified`, `GameVersion`, `Notes`), then update **all four** human views in
   the same commit: the matching `scope/` page, [`docs/KSA_INTEGRATION_MATRIX.md`](../docs/KSA_INTEGRATION_MATRIX.md),
   [`SPEC_9P_FILESYSTEM.md`](../SPEC_9P_FILESYSTEM.md) (if the `/sim` surface/units/semantics moved), and
   [`docs/VALIDATION.md`](../docs/VALIDATION.md) (re-run the affected checklist in a live flight).

5. **Runtime drift without a compile break is caught by the health latches.** Every accessor runs under
   a try/catch in `KsaCatalog`/`KsaHealth`; a throwing read/write latches that accessor *degraded*
   (`EOPNOTSUPP`), logs once, and shows up in `/sim/status/accessors`. The guest sees a failed sensor,
   not a crashed mod. This is the safety net for the things steps 2–3 miss.

> **Current upgrade: 2026.10.25.5707 → 2026.11.10.5801**, audited 2026-11-08.
> This branch also adopts the compatibility-only 5554/5638/5707 changes because its checkout began at
> 5482. The new pass fixes serialized-reference and layered-atmosphere bindings, the moved exhaust
> registry, paint/highlight bit overlap, packed-color CPU capture, logical-pixel center picking and
> native pipeline temporary ownership. Public value meanings changed for atmosphere scale height,
> habitat resource mass, live-thrust TWR and crew control; formats/phases remain stable. The full
> census and reflection/render set were reviewed. [Evidence and automated results](ksa-assets-and-versions.md#5801-pass);
> [live validation remains pending](../docs/VALIDATION.md#ksa-5801-upgrade).
>
> **Prior upgrade: 2026.10.19.5638 → 2026.10.25.5707**, audited 2026-10-29.
> The drops chain with no gap; the changelog logs 5639–5703 and the unlogged 5704–5707 tail was covered
> by the full decomp diff. One compile break: rev 5652 renamed `SimpleVkTexture.ImageView` →
> `VkImageView` (three call sites). One compiler-invisible break, fixed: compute tessellation (the new
> default, revs 5654–5656) reads a renderer-wide `PlanetRenderer._tessellationRange`, so
> `debug/terrain/bodies/<id>/tessellation/range_m` wrote the per-body UBO and changed nothing on screen —
> it now writes both (new reflection anchor, latch `fx.terrain_tess_range`) and is documented as
> renderer-wide. `Part.SubtreeModules` became a property (binary-only; a 5638-built mod must be rebuilt).
> Inherited drift documented: gas tanks, fuel-line tank auto-fill, capsule shielding mass, four newly
> atmospheric bodies and Pluto's rotation, game-forced 1× warp and dose step clamps, EVA radiation
> deaths, brightest-star solar power, per-viewport clouds, clutter in the depth-normal pre-pass, HDR.
> Build 0 warnings/errors; 1648 passed / 12 skipped; 480/480 TypeRefs and 1104/1104 MemberRefs
> resolve; 182 anchors. [5707 pass](ksa-assets-and-versions.md#5707-pass); live checks in the
> [5707 checklist](../docs/VALIDATION.md#ksa-5707-upgrade).
>
> **Prior upgrade: 2026.10.10.5554 → 2026.10.19.5638**, audited 2026-10-23.
> The changelog logs only 5603–5637; 5555–5602 were reviewed from the full decomp diff. One compile
> break: rev 5618 renamed the `Brutal.Core.*` assemblies to `Brutal.*` (csproj `HintPath`s only).
> Two compiler-invisible breaks, both fixed: KSA now ships **JIT-optimised** (rev 5630), so lazily
> installed Harmony patches could be bypassed by inlined copies — new permanent
> [`InlineGuard`](ksa-runtime-coupling.md#inline-guard); and the trail `self_shadow_steps` zero crossing
> now needs a pipeline rebuild (`FxReflect.RebuildTrail`). Inherited drift documented: the flight
> computer steers the net-thrust axis while thrusting, auto-burns wait for staging after a dry stage,
> a sim-step growth cap, save-load vessel skipping. Build 0 warnings/errors; 1648 passed / 12 skipped;
> 480/480 TypeRefs and 1102/1102 MemberRefs resolve. [5638 pass](ksa-assets-and-versions.md#5638-pass);
> live checks in the [5638 checklist](../docs/VALIDATION.md#ksa-5638-upgrade).
>
> **Prior upgrade: 2026.9.22.5482 → 2026.10.10.5554**, audited 2026-10-11.
> Both logs (5482→5541→5554) and all 440 changed decomp/Content files were inventoried. Fixed terrain
> tangent roughness conversion, sticker viewport/frame descriptor binding, and texture image-layout
> arguments. Closed the compiler-invisible multi-star catalog gap (all stars/barycenters, stable
> primary star, body-only children) and corresponding camera body-target resolution; kept geodetic
> placement planet/moon-only. Documented plume expansion/fade meaning and inherited control/warp
> changes. Full solution builds with zero warnings/errors; 1648 tests passed / 12 VM-gated skips.
> Binary signature checks, shader compilation and targeted adapter checks are recorded in the
> [5554 pass](ksa-assets-and-versions.md#5554-pass). **Live validation is pending** in the
> [5554 checklist](../docs/VALIDATION.md#ksa-5554-upgrade).
>
> **Prior upgrade: 2026.9.10.5438 → 2026.9.22.5482**, audited 2026-09-25.
> The gapless 43-revision review (revs 5439–5481; 227 changed decomp/Content files) found **four
> compile errors, all one break**: rev 5456 deleted `PartModel{,Dynamic}Module.UpdateRenderData` and moved
> part rendering into a per-tree `PartTreeRenderData` cache whose rasterized `Compose` path no longer
> calls `AddInstance` — so the paint seam was also broken **behind** the compile error. Part paint now
> postfixes the two private cached-state writers (`WriteState`/`WriteDynamicState`) and invalidates trees
> on change; the dead IVA editor `AddInstance` postfix was removed. Two pre-existing issues were fixed
> alongside: `orbit/apoapsis` (and the body mirror) now reads `0` on an unbound orbit instead of a finite
> negative `a·(1+e)`, and `engines/<n>/min_throttle` now refreshes the cached tree-wide throttle floor.
> Everything else held with no code change — notably `thug_life`'s postfix, which binds `commandBuffer`
> by name on the re-signatured `RenderMainPass(IViewport, CommandBuffer)`. Binary survey 482/482 types
> and 1081/1081 member refs; the new paint seam was additionally **executed** against the real 5482 IL
> (18/18). Build 0 warnings; **1647 passed / 12 skipped / 0 failed**. Full evidence:
> [5482 pass](ksa-assets-and-versions.md#5482-pass). **Live validation remains pending** in
> [the 5482 checklist](../docs/VALIDATION.md#ksa-5482-upgrade).
>
> **Prior applied result: 2026.9.7.5402 → 2026.9.10.5438**, audited 2026-09-14.
> The gapless 35-revision source/Content review found eight compile errors (particle gravity,
> exhaust propagation, Vulkan enum spelling), plus compiler-invisible paint/IVA overload and sticker
> resolve breaks. Fixes preserve dent descriptors and skip color-only sticker resolves. Scale docs
> now distinguish live transform writes from physical rescaling on save reload. All other control
> phases remain valid. Full evidence and final automated results:
> [5438 pass](ksa-assets-and-versions.md#5438-pass). Live checklist:
> [5438](../docs/VALIDATION.md#ksa-5438-upgrade). **5438 is the previous audited baseline for the 5482
> pass.**
>
> **Prior applied result of this playbook:** the **2026.8.22.5348 → 2026.9.7.5402** update was run
> through it on 2026-09-02 — **three compile breaks fixed, one `/sim` node retired, two new High-risk
> reflection seams, no compiler-invisible break found.** CURRENT's changelog is **gapped** (its
> `version.json` logs only rev 5401; revs 5349–5399 have no messages), so the discovery mechanism was
> the full decomp + Content diff (294 decomp files, +16 221/−3 942) against a `git worktree` of the
> 5348 drop, exactly as the version-diff method prescribes for `fromRevision` > baseline. Build **and**
> full suite green against 5402 (**0 warnings; 1646 passed / 12 skipped / 0 failed**).
>
> **The alarm rang, and hid half of itself:** the first build showed **10** errors — every one a
> `Viewport` declaration site — and only after those were fixed did the body phase report **6** more
> (`DebugTrailColor` ×5, `Cursor.InputRay` ×1). Three distinct breaks: (1) **KSA deleted the `Viewport`
> class** in favour of `IViewport`/`IGameViewport`, `ViewportBase`/`GameViewport` and a static
> `ViewportRegistry` (8 slots; `Index` → `ShaderSlot`), and turned the public `Mode`/`FixedController`
> fields the camera director wrote into **protected-set properties** — nine files were retyped, the
> camera hook now targets `GameViewport.OnFrame(double)`, and a new `Game/Ksa/Camera/ViewportSeam.cs`
> reaches the two protected setters by reflection (**two new High-risk anchors**, degrading to
> `EOPNOTSUPP`/`SetCameraMode` on a miss) so the silent Fixed park still skips `ClearHeldPlayerInput`;
> (2) `VolumetricTrailRenderer.DebugTrailColor` was **removed** (colour/density/lifetime are per
> plume-trail template now), so `/sim/debug/plumetrail/render/trail_color` was **retired** — nothing
> global remains to bind and the debug window no longer shows it; (3) `Cursor.InputRay` was **removed**
> — the sticker cursor aim uses `Cursor.GetEgoRay(Program.MainViewport)`, computed live.
>
> **The binary member-surface diff was run again:** 482/482 game TypeRefs and **907/907 MemberRefs**
> resolve in the shipping 5402 DLLs, 52 of 474 shared referenced types changed shape (all `KSA.dll`,
> 42 only by the viewport rename), all 222 referenced `Brutal`/`Planet`/Bepu types are byte-identical,
> all 25 reflection strings and all 15 Harmony targets (each a single overload) are present.
> **Verified clean, stated plainly:** `Universe.ExecuteNextVehicleSolvers(double, SimStep)` unchanged
> (a new cloth-solver lane now runs beside it but touches nothing gatOS writes — no action changed
> phase); `RenderMainPass` still one overload / three call sites; `ResolveAttachments` and
> `RenderTarget.cs` unchanged; `MeshUbo`/`PlanetUbo` identical; every FX reflection handle intact;
> `Brutal.Numerics` unchanged; `Astronomicals.xml` no diff.
>
> **Semantic drift and new engine behaviour, documented, no code change:** a **structural-failure /
> debris system** (crash tolerances per part; a crash splits a vessel into `<id>_N` fragments plus
> debris that are ordinary vehicles — `vessels/` lists them, their orbit events are frozen at spawn,
> and control/camera can move to a fragment with no command); **parachutes** (a new module family
> gatOS does not report; `ctl/stage` now arms/cuts them; chute bays drive their own door animation, so
> `animations/<n>/goal` on one fights the chute); `parts/<n>/display_name` is now the **authored**
> template name and no longer unique; `Camera.ClampCamera` is camera-local and terrain-aware;
> `MapController` only juggles control for the main viewport.
> ([read 5402 findings](ksa-read-surface.md#5402-findings) /
> [write 5402 findings](ksa-write-surface.md#5402-findings) /
> [pass record](ksa-assets-and-versions.md#5402-pass)). **Live re-checks queued in
> [`../docs/VALIDATION.md`](../docs/VALIDATION.md)** — the reflection camera seam, the sticker cursor
> aim, thug_life across the new viewport types, a provoked crash, and the plumetrail surface without
> `trail_color`. **5402 is the previous audited baseline for the 5438 pass.**
>
> The prior **2026.8.19.5261 → 2026.8.22.5348** update was run
> through it on 2026-08-23 — **zero compile breaks, a first in this project's history; three
> compiler-invisible breaks found and fixed; one pre-existing bug diagnosed and fixed.** PREVIOUS was
> itself a fully audited baseline and CURRENT's `fromRevision` is 5261, so the two side-by-side trees
> chained with no gap (revs 5262–5348, 85 commits) and no git-history fallback was needed. Build **and**
> full suite green against 5348 (**0 warnings; 1646 passed / 12 skipped / 0 failed**).
>
> **The alarm never rang.** 5261 had ten compile breaks, 5168 four, 5117 two — 5348 had none, and
> everything below was found by reading diffs. That is the pass that proves the playbook's own premise:
> the build is *necessary, never sufficient*. It also added a new technique — a **binary-level
> member-surface diff** of the shipping DLLs (see the callout under step 2), which reported **63 of 470
> referenced types changed shape** while the compiler reported nothing.
>
> **Three real breaks the compiler could not see, all fixed:** (1) rev **5283**'s new
> `UiCoverageMaskSystem` stamps the reverse-Z near plane into the pre-pass depth wherever opaque ImGui
> UI covers the screen, and `/sim/display` captures the offscreen colour *before* the UI composite — so
> the streamed frame carried the local player's window chrome punched out as unshaded black (invisible
> locally; only a remote reader sees it). Closed with a Harmony **prefix on
> `GameSettings.UiPixelCulling()`**, whose single game-side caller re-reads it per frame and zero-clears
> the tile masks — **a brand-new KSA coupling born at 5348**, not a re-stamp. (2) revs **5331/5339**
> moved structural `PhysicsBubble` list- **and object-pool** mutation onto the solver thread inside
> `VehicleUpdateTask.Run()`, and the queued job is in flight across the whole GUI phase where the Frame
> lane drains — so `debug.teleport` / `debug.impulse` moved **Frame → Solver phase**. (3) revs
> **5319–5325** gave `PlanetRenderer.MeshUbo` four new per-frame split-double terrain anchors, so
> `TerrainActuator`'s whole-struct frame-mirror was stamping frame 0's anchor over every other
> frame-in-flight; the mirror is now **field-wise**.
>
> **Plus one pre-existing bug, diagnosed and fixed:** the clutter-texture catalog was keyed on
> `TextureReference.GetRealId()`, which is empty unless the asset XML carries an `Id=` **attribute** —
> and **not one** clutter texture element has one. Every slot fell through, the catalog published
> **empty**, and every `bind` returned ENOENT: the feature was completely inert, identically on 5261 and
> 5348. It is now keyed on `TextureReference.LocalPath`. The asset layout previously documented for it
> **never existed in either build** and has been corrected in place.
>
> **Silent semantic drift, no code change** (nine items): `ctl/stage` no longer flips `rcs/<n>/active`
> and is now a per-module subtree walk (rev 5329); `ctl/engines/<n>/min_throttle`'s effective floor
> inverted from least- to most-restrictive engine (rev 5317); `navball/deltav` and `navball/twr` are now
> **correct** on vehicles with a part in sequence 0 — they were wrong before (rev 5318); burn timing and
> the TVC profile were retuned (rev 5317); the MMU material reorder swapped the EVA paint slot ordinals;
> `Part.ScaleTotal` went additive → multiplicative and the game's own editor scaling became *physical*
> and clamped 0.5×–2× via the new `IRescale`, which gatOS's `/sim` scale deliberately is not; the
> terrain cube-face **seam** sampler changed (sub-metre, round-trip property preserved); crew-portrait
> viewports are no longer always visible; and `TessellationRangeMeters`' default moved 220 → 50.
>
> **Verified clean, stated plainly:** `Brutal.Numerics` is **byte-identical** and rev 5280's new
> `CelestialFrameMath` is a pure refactor with **bit-identical** results, so
> [`../docs/KSA_CELESTIAL_COORDINATE_FRAMES.md`](../docs/KSA_CELESTIAL_COORDINATE_FRAMES.md) needs no
> correction; the solver hook is unchanged in signature, overload count, call site, thread and slot (and
> is `nameof`-resolved, so it was never in the silent-failure class); `KSA.Rendering/RenderTarget.cs`,
> `UnlitMesh.{vert,frag}` and `Common/Shared.glsl` are **untouched**; Vulkan 1.3 → 1.4 is a no-op
> because the SPIR-V target is still `_1_6`; and the rev-5301 lighting-UBO reshape cannot reach gatOS's
> shaders by construction.
> ([read 5348 findings](ksa-read-surface.md#5348-findings) /
> [write 5348 findings](ksa-write-surface.md#5348-findings) /
> [pass record](ksa-assets-and-versions.md#5348-pass)). **Live re-checks remain queued in
> [`../docs/VALIDATION.md`](../docs/VALIDATION.md)** — 15 items, including the `/sim/display` capture
> with UI open, the clutter `bind` round-trip, and both Solver-phase debug actions.
> ~~5348 is now the verified baseline.~~ *(superseded by 5402 above)*
>
> The prior **2026.8.5.5168 → 2026.8.19.5261** update was run through it on 2026-08-11 — **ten compile
> breaks fixed, one silent semantic break found and closed.** Rev **5211** replaced `SimTime` (a
> `double` of seconds) with `UniverseTime` (`Int128` nanoseconds) and revs **5208–5216** rebuilt the
> vehicle-update threading model, together producing ten mechanical errors across eleven files. The
> break the compiler could *not* catch: `UniverseTime.EndOfTime` is a **finite** ~1.7e29 s where
> `SimTime.PositiveInfinity` was not, so `Sanitize.Finite` silently stopped scrubbing
> `orbit/time_to_ap`, `orbit/time_to_pe` and `orbit/next_patch` — closed with `IsSaturated()` guards.
> This pass is also where the step-2 "iterate to green" warning above comes from: the first build
> reported **one** error and hid nine. Full detail:
> [pass record](ksa-assets-and-versions.md#5261-pass) /
> [read 5261 findings](ksa-read-surface.md#5261-findings) /
> [write 5261 findings](ksa-write-surface.md#5261-findings).
> ~~5261 is now the verified baseline.~~ *(superseded by 5348 above)*
>
> The prior **2026.8.3.5117 → 2026.8.5.5168** update was run
> through it on 2026-08-05 — **four compile breaks, all fixed; three silent semantic breaks found and
> closed.** PREVIOUS was itself an audited baseline and CURRENT's `fromRevision` is 5117, so the two
> side-by-side trees chained with no gap (revs 5118–5168, 49 commits) and no git-history fallback was
> needed.
>
> **All four compile breaks trace to one revision — rev 5154**, which moved offscreen rendering off
> `VkRenderPass`/framebuffers onto **Vulkan dynamic rendering** and deleted `Program.OffScreenPass`,
> `KSA.OffscreenTarget`, `KSA.RenderTarget`, `KSA.Framebuffer`, `Core.RenderPassState` and
> `Core.DynamicRenderState`. `FxReflect`'s cloud worley-noise handle was retyped
> (`RenderTarget` → `RenderImage`), `FrameCapture` had to null-guard the now-nullable
> `RenderTarget.ColorImage`, and `ThugLifeQuadRenderer.BuildPipeline` was migrated to
> `Program.OffscreenTarget.SetupGraphicsPipeline(ref info)` — the same call KSA's own renderers make,
> which also means the quad now **tracks** the engine's sample count (including the new CMAA2 option,
> rev 5156) rather than hard-binding one. ⚠️ **Name-collision trap:** the *new*
> `KSA.Rendering.RenderTarget` is an unrelated class reusing the deleted one's name — never re-bind by
> name alone. The render **preconditions** were re-verified rather than assumed: the main viewport's
> offscreen target is still literally `Program._offscreenTarget`, the offscreen colour still ends the
> frame in `SampledReadVfc` before the final composite and `End()`, and CMAA2 renders into its own
> target — so the display transpiler and capture both still hold. **The sibling purrTTY mod took the
> same break** (an unpatched purrTTY hard-crashes KSA at the first frame with
> `TypeLoadException: KSA.OffscreenTarget`) and was migrated in the same work item.
>
> **Three silent semantic breaks — each one "a gatOS write now does nothing, with no read to explain
> it":** (1) **rev 5143** made `FlightComputer.RCSMode` a hard cut-off for *manual* RCS, so
> `ctl/translate`/`ctl/rotate` do nothing while RCS is off — **this falsified an explicit claim in
> `ksa-write-surface.md`** and inverted a `VALIDATION.md` checklist item; closed by exposing
> `ctl/rcs_mode` (read + Solver-phase write). (2) **rev 5128** added `Vehicle.ClearHeldPlayerInput()`,
> which clears the latched thruster flags on vessel switch, window focus loss, camera-mode switch and —
> *every update* — while ImGui holds keyboard focus or warp exceeds 30×, so the "latches until
> rewritten" contract is now conditional (documented; throttle/ignite unaffected). (3) **rev 5132** let
> players disable a decoupler module and gated `SetIsActive` on it, making `decoupler.fire` a silent
> no-op **reported as success**; closed with `EOPNOTSUPP` + a new `decouplers/<n>/enabled` read.
>
> **Inherited value drift, no API change:** encounter population widened again (rev 5141 — near-coplanar
> SOI encounters like Hohmann-to-Luna are now predicted), RCS thrust reduced (rev 5119), size-D/E SRB
> grain sizes corrected (rev 5124), part mass/moment-of-inertia computation fixed plus a tangent-ogive
> mass type (rev 5166). **Verified clean:** all 13 reflection accessors and all 7 Harmony targets,
> including the `KittenEva` scale chain despite heavy kitten-locomotion churn. Build + full test suite
> green against 5168 (0 warnings; 772 passed / 11 skipped).
> ([read 5168 findings](ksa-read-surface.md#5168-findings) /
> [write 5168 findings](ksa-write-surface.md#5168-findings) /
> [pass record](ksa-assets-and-versions.md#5168-pass)). Live re-check items are queued in
> `../docs/VALIDATION.md`. ~~5168 is now the verified baseline.~~ *(superseded by 5261/5348 above)*
>
> The prior **2026.7.9.5018 → 2026.8.3.5117** update was run
> through it on 2026-08-01 — **two compile breaks, both fixed; two silent semantic drifts documented;
> nothing else needed.** The pass deliberately spanned the intermediate `2026.7.10.5056` drop (revs
> 5019–5116, 97 commits), because 5056 had only ever been build-checked — its changelog/decomp/Content
> diff was never run, so 5018 was the last fully-audited baseline and a 5056→5117 diff would have
> silently skipped 37 revisions. **Method note:** the `_prev` sibling checkout was *not* the right
> baseline here; the main checkout is a git repo holding every prior drop, so
> `git diff 3106557 HEAD` (5018 → HEAD) gave the true window. Prefer that whenever `_prev` is not
> itself an audited baseline.
>
> **Break 1 — `NavBallData.DeltaVInVacuum` → `DeltaV` (rev 5114)**, `VesselReader.SampleNavball` the
> single call site. The rename was only the visible half: the same revision changed **both** navball
> performance values' *meaning*. `navball/deltav` is now the **active staging sequence's**
> propellant-aware Δv (`Parts.PerformanceSequences.FindActiveSequenceDeltaV()`) instead of the
> whole-stack vacuum rocket equation; `navball/twr`'s numerator moved from `TotalEngineVacuumThrust` to
> `ComputeActiveThrust(AtmosphericPressure)`, making it **atmosphere-corrected** and excluding engines
> that cannot produce thrust. TWR **compiles clean** — a textbook example of why step 3 exists.
> Per maintainer decision the fix was **binding-only**: no `SimSnapshot` field rename and no SPEC
> rewording, so `NavballSnapshot.DeltaVVacuumMs` and SPEC §3.4.3's "vacuum Δv" now overstate provenance.
>
> **Break 2 — `VolumetricTrailRenderer.ExpansionTimeSeconds` removed (revs 5059/5097)**, when the
> volumetric-trail subsystem was split into `PlumeSegmentStore`/`PlumeSegmentMaintenance`/
> `PlumeTimingProfile`/`PlumeTrailSettings`/`PlumeTrailUploadBuilder`/`PlumeTrailEmitterTracker`. The
> field moved onto the new `PlumeTrailSettings` with the **same default (`5f`) and meaning**. Because the
> game's own Plume Trails debug window still exposes it — `VolumetricTrailRenderer.OnDrawUi` now delegates
> its "Profile" section to `PlumeTrailSegmentsManager.OnDrawProfileUi()`, which draws
> `_settings.ExpansionTimeSeconds` — the `/sim` node was **re-bound rather than dropped**, via a new
> two-hop `FxReflect.TrailSettings` accessor carrying its own `fx.trail_settings` health latch (so a
> future move degrades `render/expansion_time` alone). No SPEC change. *Standing rule this applied:
> gatOS exposes what the built-in debug windows expose, reached the way they reach it.*
>
> **Semantic drift, no code change:** substance phase **names** (rev 5095 — a new `DefaultPhase` XML
> attribute makes the default phase render bare, so `tanks/<n>/substance` now reports `"Kerosene"` not
> `"Liquid Kerosene"` and `srb/<n>/substance` `"APCP"` not `"Solid APCP"`, while gas-default substances
> keep `"Liquid O2"`/`"Liquid H2"`; audited — no example, tutorial or SDK code string-matches these);
> **encounter population** (revs 5106/5110 — final-trajectory-only plus an excessive-entry fix; the
> `Encounter` struct is unchanged and gained `TaMainOrbit`); **docking identity** (rev 5076 — larger
> vehicles now absorb smaller ones, so which `/sim/vessels/<id>` survives a dock can differ).
>
> **Verified clean:** all eight Harmony hook targets and every reflection accessor (re-checked
> member-by-member, since neither can fail at compile time); the whole `thug_life` pipeline —
> `SuperMeshRenderSystem.cs` is **byte-identical** across the window, and the alpha-to-coverage rework of
> revs 5057/5058 does not reach it because A2C is a transient attachment that is *not* a member of the
> offscreen render pass; the terrain UBO writes (`PlanetRenderer`'s UBO plumbing unchanged, and gatOS
> derives offsets from the public strides); the audio actuator (`GameAudio.System`/`GetChannelGroup`
> intact through 249 lines of churn); and the new `Part` matrix cache (rev 5112 — safe, because the
> `PositionParentAsmb`/`Asmb2ParentAsmb`/`Scale` setters gatOS writes through all call
> `ResetCachedPosMatrixValues()`). Build + full test suite green against 5117 (0 warnings; 769 passed /
> 11 skipped). ([read 5117 findings](ksa-read-surface.md#5117-findings) /
> [write 5117 findings](ksa-write-surface.md#5117-findings)). Live re-check items are queued in
> `../docs/VALIDATION.md`. ~~5117 is now the verified baseline.~~ *(superseded by 5168 above)*
>
> The prior **2026.7.8.4980 → 2026.7.9.5018** update was run
> through it on 2026-07-24 — **one compile break, fixed; one coverage gap opened; nothing else needed.**
> Rev 4992 (solid rocket motors) generalized propellant storage from liquid-only to a new
> `ISubstanceStore` (`Liquid | Solid`) abstraction, renaming `Mole.GetLiquidMass` → `GetStoredMass`
> (also `GetLiquidVolume` → `GetStoredVolume`, `Consume`/`ProduceLiquid` → `…Stored`, `ContainsLiquid`
> deleted). `VesselReader.SampleTanks` was the one call site — **values unchanged**, since `Tank` moles
> are liquids. Build + full test suite green against 5018 (0 warnings; 681 passed / 11 skipped); every
> other bound member, reflection accessor, and Harmony hook target verified unchanged by a full decomp +
> Content diff of the two side-by-side checkouts (changelog gapless — revs 4981–5018). **The coverage
> gap it opened — closed in the same work item:** SRB solid propellant lives on the new
> **`SolidGrainSegment`** module, an `ISubstanceStore` but **not a `Tank`**, so it is absent from
> `/sim`'s `tanks/` — while `Vehicle.PropellantMass` (now computed from `Parts.SubstanceStores`) *does*
> include it, making `mass/propellant` > Σ `tanks/<r>/amount` on booster vessels. gatOS gained a
> dedicated **`srb/<n>/`** read surface (SPEC §3.4.8, `VesselReader.SampleSrbs`): grain mass, usable
> mass, fraction, burn time, mass flow, chamber/exit conditions, burning area, stack validity and a
> per-segment `segments/<m>/` breakdown — **read-only**, since KSA forces a solid's throttle to 0 or 1,
> so ignition stays on the engine surface (`srb/<n>/engine` cross-links to `engines/<n>`). **Semantic drift inherited, no API change**: encounter candidacy widened (rev 4991 — the flat
> SOI cutoff became an orbital-geometry/MOID test, so small moons like Phobos and Deimos now yield
> `encounters/<n>/` rows that 4980 skipped); `Module.List` segmentation (rev 4990) is API-compatible for
> every call gatOS makes. Behavior notes: `/sim/debug/refuel` now refills SRB grains for free; SRBs are
> ordinary `EngineController`s (`SolidMotor : RocketCore`) so `engines/<n>` covers them, though throttle
> is physically inert on a solid; `Program.RenderGame` and `SuperMeshRenderSystem.cs` are **byte-identical**,
> so the display transpiler and the thug_life postfix are untouched; no `Brutal` numerics drift; no
> celestial body-parameter edits in `Astronomicals.xml`. ([read 5018 findings](ksa-read-surface.md#5018-findings) /
> [write 5018 findings](ksa-write-surface.md#5018-findings)). Live re-check items are queued in
> `docs/VALIDATION.md`.
>
> The prior **2026.7.6.4939 → 2026.7.8.4980** update was run
> through it on 2026-07-22 — **one compile break, fixed same-day; no other change needed.** Rev 4943
> removed `InputEvents.VehicleDockingInputData.OldMeanRadius` (docking camera zoom-jump fix) —
> `DockingActuator.Undock` dropped the field from its enqueue (now `{Vehicle, DockingPort, Undock}`,
> still exactly the stock UnDock menu-item enqueue; `DockingPort.Undock` → `Vehicle.Split(Connector,
> PushoffImpulse)` byte-identical). Build + full test suite green against 4980 (0 warnings); every other
> bound member, reflection accessor, and Harmony hook target verified unchanged by a full decomp +
> Content diff of the two side-by-side checkouts (changelog gapless again — revs 4940–4980). Two
> **semantic drifts gatOS inherits, no API change**: the new `FlightComputer.RCSMode` (revs 4946/4949,
> R keybind) — with RCS toggled off, an **auto attitude hold on an RCS-only vessel silently stops
> actuating** (a new silent-ignore path beside the `IsControllable` gate; `ctl/rotate`/`ctl/translate`
> manual flags are not gated); and the `RollMode` default flip `Up` → `Decoupled` (rev 4978) — a fresh
> FC **no longer holds `attitude_target`'s roll component** (pointing still converges). Behavior notes:
> undocked/decoupled vessels now keep their control-module-stamped name (rev 4950 — friendlier
> `vessels/by-id` keys after a split); massless vehicles get a density-based fallback mass (rev 4955);
> the fuel-flow default flipped to furthest-to-nearest-by-stage with a persisted per-engine rule
> (4957/4958/4965 — drain order only, all reads stay truthful); the verlet fix (4977) changes high-warp
> physics values, not read semantics; rev 4942's screenshot feature is additive to `RenderGame` (the
> display transpiler's final-`End()` anchor holds) but its hi-res path force-rebuilds the renderer at 1
> sample — a niche transient hazard for an active thug_life quad pipeline (self-disabling latch covers
> it). ([read 4980 findings](ksa-read-surface.md#4980-findings) /
> [write 4980 findings](ksa-write-surface.md#4980-findings)). Live re-check items are queued in
> `docs/VALIDATION.md`.
>
> The prior 2026.7.5.4892 → 2026.7.6.4939 pass (2026-07-16) was clean — no code changes; behavior notes
> only (the additive fuel-line / tank-transfer / propellant-use system — reads report the new rules
> truthfully, an active transfer draws 20 W/tank; the rev 4914 control-module lockout is **UI-only** so
> `/sim` writes still actuate control-less vessels; animating parts update colliders and force off-rails
> (rev 4930); rev 4915 removes the old service-module parts, **save-breaking upstream** —
> [read 4939 findings](ksa-read-surface.md#4939-findings) /
> [write 4939 findings](ksa-write-surface.md#4939-findings)).
> The 2026.7.3.4826 → 2026.7.5.4892 pass (2026-07-14) was also clean — behavior notes only (the
> rev 4884 combustion→Reactions / tank-affinity refactor, additive to every read; FC `CommandThrottle`
> zeroing; the `Staging`→`ResourceGroups` window rename; the 4866 on-rails shifts —
> [read 4892 findings](ksa-read-surface.md#4892-findings)).
> The 2026.6.9.4750 → 2026.7.3.4826 pass (2026-07-03) was also clean — behavior notes only
> (post-decouple control-state inheritance, a near-SoI gravitation nuance, solar-cell 50→100 W —
> [read 4826 findings](ksa-read-surface.md#4826-findings)). The 2026.6.8.4680 → 2026.6.9.4750 pass
> found four gaps, all fixed 2026-06-27 (G1 docking `PushoffImpulse` N·s, G2 power `Joules`→`Watts`,
> G3 the `controllable` read, G4 the sampler reads anchored) — see
> [`../plans/FIX_CURRENT_GAPS_PLAN.md`](../plans/FIX_CURRENT_GAPS_PLAN.md).

---

## 1. What gatOS is (the seam in one picture)

gatOS runs a real Alpine Linux in a QEMU microVM and exposes live KSA telemetry to the guest as a 9P
filesystem at `/sim` (mirrored over HTTP `/v1`, MQTT `gatos/`, and a serial bus). Its first-class MCP
transport presents that same snapshot/command seam as logical JSON resources and agent tools. Players open SSH
terminals into the guest through purrTTY. **Only the left-hand "gatOS mod" box below ever touches KSA;**
everything to the right of the `SimSnapshot`/`SimCommand` seam is game-free and headlessly testable.

```
        KSA game process (the ONLY place KSA types appear: gatOS.GameMod)
   ┌──────────────────────────────────────────────────────────────────────┐
   │  StarMap lifecycle hooks  ─┐                                            │
   │  Harmony patches          ─┤                                            │       QEMU subprocess
   │   • solver-drain prefix    │   reads        ┌── SimSnapshot ──┐         │     ┌──────────────────┐
   │   • menu postfix           ├─ Game/Ksa ────►│  (immutable)    │──┐      │     │ Alpine guest     │
   │  TelemetrySampler          │   Readers/     └─────────────────┘  │      │     │  sshd, ash, apk  │
   │   (game thread, OnBeforeUi)│                                      ▼      │slirp│  /sim ◄ 9p tcp   │
   │  CommandQueue drain        │   writes       ┌── SimCommand ───┐  9P/HTTP │◄───►│  /mnt ◄ 9p tcp   │
   │   (Frame + Solver phase)  ─┘─ Game/Ksa ────►│  (immutable)    │ MQTT/MCP │     │  SSH ◄ hostfwd   │
   │                                Actuators/   └─────────────────┘  serial │     └──────────────────┘
   │  SshShellSession (ICustomShell ← purrTTY contract)  VmHost → QEMU        │
   └──────────────────────────────────────────────────────────────────────┘
```

The two immutable record types `SimSnapshot` (reads) and `SimCommand` (writes) are the firewall: KSA
types never cross them. That is why a game update can only break things *inside* `Game/Ksa/**` (plus the
two Harmony hook targets), and why the rest of the system is unaffected by KSA churn by construction.

---

## 2. Feature inventory (entry table)

Every gatOS feature, whether it is KSA-coupled, and where the detail lives. "KSA-coupled?" = does a
KSA game update have any chance of breaking it.

| # | Feature area | KSA-coupled? | Detail page |
|---|---|---|---|
| **Reads (sensors)** | | | |
| R | Vessel telemetry (flight/orbit/mass/engines/tanks/power/RCS/solar/lights/docking/decouplers/navball/environment/encounters) | **Yes** (heavy) | [`ksa-read-surface.md`](ksa-read-surface.md) |
| R | Celestial bodies + system catalog (orbits, atmosphere, ocean, frames) | **Yes** | [`ksa-read-surface.md`](ksa-read-surface.md) |
| R | Time / warp / auto-warp / sim-step | **Yes** (sampler-direct) | [`ksa-read-surface.md`](ksa-read-surface.md#sampler-direct-reads) |
| R | Events (snapshot-diff: engine/flameout/dock/undock/decouple/animation/battery) | Indirect (diff over reads) | [`ksa-read-surface.md`](ksa-read-surface.md#events) |
| R | Vessel parts list (top-level parts + nested `subparts/<m>/`, plus the `parts/json` whole-tree JSON doc — a game-free projection; the welds anchor picker; gated by `telemetry_vessel_parts`) | **Yes** | [`ksa-read-surface.md`](ksa-read-surface.md#parts) |
| R | Camera state read-back (`camera/status`, `target`, `mode`, `tidal`, `map/scope`, every composed `pose/**` value — published per rendered frame by the director, **not** through `SimSnapshot`) | **Yes** (Medium: `Viewport.{Mode,MapController}`, `MapController.Scope`, `Camera.{Following,TidalLocking,GetFieldOfView,Orthographic}`, the `CameraMode` enum, and the `Celestial` geodetic back-projection) | [`ksa-read-surface.md#camera`](ksa-read-surface.md#camera) |
| **Writes (controls)** | | | |
| W | Engine ignite/shutdown, per-engine active/min-throttle, manual throttle | **Yes** | [`ksa-write-surface.md`](ksa-write-surface.md) |
| W | Staging, RCS (master + manual translation `ctl/translate` + manual rotation `ctl/rotate` — W1, AGC_PLAN §7.4), flight-computer attitude/frame/target/burn | **Yes** (Solver phase for FC setpoints; translation/rotation = reflection on `_manualControlInputs.ThrusterCommandFlags`) | [`ksa-write-surface.md`](ksa-write-surface.md) |
| W | Lights (master/on/brightness/colour/cone angles), animations/solar/light deploy | **Yes** (High: template) | [`ksa-write-surface.md`](ksa-write-surface.md) |
| W | Decouplers, docking undock + pushoff | **Yes** (4750: `PushoffImpulse`, N·s — G1 fixed) | [`ksa-write-surface.md`](ksa-write-surface.md#docking) |
| W | Camera focus (vessel + body) | **Yes** (Medium: `Program.MainViewport.{BaseCamera,MapCamera}` + `Camera.SetFollow(…, changeControl:false, alert:false)` — **both** cameras since C1.4) | [`ksa-write-surface.md#camera-focus`](ksa-write-surface.md#camera-focus) |
| W | Programmable camera `/sim/camera/**` (ownership take/release, `mode`/`follow`/`tidal`, six reference frames, aim-with-offset, geodetic placement, orbit placement, FOV/ortho/roll/smoothing, JSON tracks, the interpolated `time` channel, `map/scope`) — vessel-agnostic, authority-exempt, gated by `[camera] camera_enabled` | **Yes** (Medium: the prior anchors plus `Viewport.OnFrame(double)` Harmony prefix/postfix and `Program.MainViewport` identity guard. Same-frame apply occurs before `Camera.OnFrame`; postfix reads final `Camera.{PositionEcl,LocalRotation}`. No private-field injection.) | [`ksa-write-surface.md#camera-director`](ksa-write-surface.md#camera-director) |
| W | `/sim/debug` cheats: teleport, one-shot impulse (N·s or Δv kick, CCI or body frame), refill fuel/battery, warp set, control-vessel, pushoff | **Yes** | [`ksa-write-surface.md`](ksa-write-surface.md#debug) |
| W | `/sim/debug` welds (weld/weld_here/unweld/enable/clear) + `always_render_iva` render cheat (ported from `unscience`) | **Yes** (High: per-frame `Teleport`; dynamic `gatos.iva` Harmony) | [`ksa-write-surface.md`](ksa-write-surface.md#welds) |
| W | `/sim/debug/thug_life` world-space quad cheat (add/clear/per-entry position/rotation/size/visible/remove; ported from `unscience`) — gatOS's **first custom GPU rendering** | **Yes** (⚠️ **highest-churn**: render-pipeline internals + Vulkan; dynamic `gatos.thug_life` Harmony postfix on `SuperMeshRenderSystem.RenderMainPass`) | [`ksa-write-surface.md`](ksa-write-surface.md#thug-life) |
| W | `/sim/paint/stickers` projected PNG decals on vehicles, terrain and ground clutter (`place`/`spray` + per-sticker `size`/`depth`/`rotation`/`alpha`/`brightness`/`visible`/`image`/`remove`, global `clear`/`debug`; images ride the `/sim/paint/textures` store) — gatOS's **second custom GPU rendering** | **Yes** (⚠️ render-pipeline internals + Vulkan + GLSL; dynamic `gatos.stickers` Harmony postfix on `RenderTarget.ResolveAttachments`, installed only while ≥ 1 sticker is live) | [`ksa-write-surface.md#stickers`](ksa-write-surface.md#stickers) |
| W | First-class per-vessel nodes `vessels/by-id/<id>/{scale,always_render}` (model scaling + render-distance override; ported from `unscience` garrys-torch/i-feel-seen) — authority-exempt, outside `/sim/debug` | **Yes** (High: `Part.Scale` + KittenEva reflection; Medium: dynamic `gatos.always_render` Harmony prefixes on `Vehicle.GetWorldMatrix`/`UpdateRenderData`) | [`ksa-write-surface.md`](ksa-write-surface.md#per-vessel-nodes) |
| W | `/sim/debug/iva` free-floating cabin objects with real inertial physics (master `enabled` switch + `adopt`/`adopt_all`/`release`/`clear`/`nudge`; a **gatOS-owned BepuPhysics 2.5 `Simulation`** in the vessel assembly frame, driving shipped IVA prop **SubPart** transforms; plans/IVA_MOVEMENTS.md) — **off by default; off means no simulation exists at all** | **Yes** (Medium: `MeshReference.PositionCompare` triangle soup + `PartModelModule.Template.Internal` classifier for interior geometry; `Part.{PositionParentAsmb,Asmb2ParentAsmb}` per-frame driver; `Vehicle.{AccelerationBody,AngularAccelerationBody,BodyRates,CenterOfMassAsmb}` forcing terms. **No Harmony patch**, no game-solver mutation) + a new **`BepuPhysics`/`BepuUtilities` DLL reference** | [`ksa-write-surface.md`](ksa-write-surface.md#iva-physics) |
| W | `/sim/audio` userland audio playback (`file/` clip uploads + `play`/`set`/`stop` through the game's FMOD mixer; `audio.*` actions, vessel-agnostic, gated by `audio_enabled`) | **Yes** (Low: `GameAudio.System`/`GetChannelGroup` public statics + the FMOD Core `Brutal.FmodApi` P/Invoke surface — new `Brutal.Fmod.dll` reference) | [`ksa-write-surface.md`](ksa-write-surface.md#audio) |
| W | `/sim/debug/{engineplume,plumetrail,clouds,terrain}` FX editors (the game's four built-in imgui render editors as filesystems: per-**template** engine plumes, the **global** trail renderer, per-body/layer/cloud-type clouds, per-body terrain + a global `wireframe`; one writable leaf per knob + `json`/`reset` per entity; live read-back sampled by `FxEditorReader`; gated by `[control] debug_namespace`) | **Yes** (**High**: reflected renderer handles — `Program._volumetricTrailRenderer`, `_planetTransparenciesRenderer`, `ModLibrary.AllExhaustTemplates`, the cloud-apply privates and the terrain `MappedMemory` UBO rings — plus the plume propagation loop, the cloud re-upload and the terrain paired UBO write; per-capability health latches) | [`ksa-write-surface.md`](ksa-write-surface.md#fx-editors) |
| **Runtime coupling** | | | |
| C | StarMap lifecycle, Harmony patches (solver-drain, menu fallback), ModMenu entry, status UI | **Yes** (hook targets) | [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md) |
| C | Threading phases (Frame vs Solver), command-drain timing, churn machinery (`[KsaAnchor]`/`KsaHealth`) | **Yes** | [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md) |
| C | Coordinate frames & numerics (CCI/CCE/CCF/ECL, `double3`/`doubleQuat`, Brutal) | **Yes** (Brutal) | [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md#frames-and-numerics) |
| C | Mod-ecosystem ABIs: purrTTY contract, StarMap loader, ModMenu | No (not KSA game) | [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md#mod-ecosystem-abis) |
| A | KSA assets used: decomp / dll / Content XML; version pins & diffing | **Yes** | [`ksa-assets-and-versions.md`](ksa-assets-and-versions.md) |
| **Game-free surface** | | | |
| G | VM/QEMU lifecycle, disks, ports, guest image, SSH | No | [`non-ksa-surface.md`](non-ksa-surface.md) |
| G | 9P server + VFS, host folder mounts | No | [`non-ksa-surface.md`](non-ksa-surface.md) |
| G | SimFs tree, snapshot/command model, telemetry gating | No | [`non-ksa-surface.md`](non-ksa-surface.md) |
| G | `/sim/ctl/batch` atomic same-tick command groups (SPEC §3.10; reuses the existing drain + per-file parsers, no new KSA binding) | No | [`non-ksa-surface.md`](non-ksa-surface.md) |
| G | Timed command scheduler — `/sim/ctl/timed_batch` + `/sim/ctl/schedules/**`, the 7 `schedule.*` actions, three clock bases (`render`/`wall`/`ut`), shared-clock groups, coalescing catch-up, cap-pressure eviction (gated by `[schedule] schedule_enabled`). Adds **zero** KSA bindings: `KsaCatalog` routes the family straight to the game-free `ScheduleStore.Execute`, and `Mod.TickSchedules` is a driver, not a binding | No | [`non-ksa-surface.md#scheduler`](non-ksa-surface.md#scheduler) |
| G | The game-free half of the programmable camera — `gatOS.SimFs/Camera/**`: the math primitives, `CameraRules`, the three-layer `Track ?? Override ?? Baseline` compositor, `CameraStore` + the writable `track/` dir, the six line grammars, and the JSON track parser/evaluator/player (`kind = camera-track` in the schedules registry) | No | [`non-ksa-surface.md#camera-game-free`](non-ksa-surface.md#camera-game-free) |
| G | HTTP `/v1`, MQTT, MCP Streamable HTTP, serial/bus transports, TypeScript SDK | No | [`non-ksa-surface.md`](non-ksa-surface.md) |

---

## 3. Where KSA actually appears in gatOS (the complete coupling census)

The binding rule (AGENTS.md "THE dependency rule" + its G2 stronger form) is that KSA/Brutal/StarMap
type names live **only** in `gatOS.GameMod`. Within that project, the KSA *game-state* surface is
confined to `Game/Ksa/**`. The full census — the only files a KSA update can touch:

| Location | KSA touch | Guarded by |
|---|---|---|
| `Game/Ksa/Readers/VesselReader.cs` | 22 `[KsaAnchor]` reads (the bulk of telemetry; +`ReadControllable`, G3; +`SampleSrbs`, 5018) | per-accessor try/catch → `KsaHealth`; `BuildFull` whole-pass guard |
| `Game/Ksa/Readers/AnimationLinks.cs` | 1 `[KsaAnchor]` read (structural animation↔module links, cached per vehicle — GP3) | rebuilt on module-count change / 10 s; consumed inside the `BuildFull`/`BuildCore` guards |
| `Game/Ksa/Readers/BodyReader.cs` | 4 `[KsaAnchor]` reads (celestial catalog, including multi-star/barycenter rows since 5554; statics cached per body — GP3) | sampler-level guard |
| `Game/Ksa/Readers/PartsReader.cs` | 1 `[KsaAnchor]` read (parts + nested subparts; welds anchor picker) | per-call try/catch; `VesselParts` sampler gate |
| `Game/Ksa/Actuators/*.cs` (15 anchored files; `IvaActuator.cs` delegates to `Render/IvaForceRender.cs`, no anchor) | 40 `[KsaAnchor]`s (all controls + debug; incl. `ScaleActuator`'s recursive `Part.Scale` write + best-effort read, `AudioActuator`'s 3 FMOD anchors — `GameAudio.System` create/play + the per-frame channel tick — and `CameraActuator.Focus`, **rebound** at C1.4 to set follow on **both** the base and map cameras) | `KsaCatalog` try/catch per command; `AudioActuator.Tick` under the `_audioDead` session latch |
| `Game/Ksa/Render/IvaForceRender.cs` | 1 `[KsaAnchor]` (`always_render_iva` cheat; own dynamic `gatos.iva` Harmony — since 5482 a single `PartModel` ctor postfix; the render gate lives in `PartTreeRenderData.Compose`) | per-postfix try/catch; restored + unpatched on disable/unload |
| `Game/Ksa/Render/VesselForceRender.cs` | 3 `[KsaAnchor]` (per-vessel `always_render` override; own dynamic `gatos.always_render` Harmony prefixes on `Vehicle.GetWorldMatrix`/`UpdateRenderData`, installed only while ≥ 1 vessel is marked) | per-prefix try/catch → stock cull; install throw → `KsaCatalog` degrade latch; unpatched on last unmark/prune/unload |
| `Game/Ksa/Welds/{WeldEngine,WeldManager}.cs` | 4 `[KsaAnchor]` (per-frame `Teleport` driver + registry/liveness) | per-weld try/catch in the driver; `_weldsDead` session latch |
| `Game/Ksa/Iva/*.cs` (`InteriorGeometry`×1, `FloatingObject`×3, `IvaPhysicsManager`×6; `CabinSim`/`CabinCallbacks`/`CabinTuning` touch **Bepu only**, no KSA type) | 10 `[KsaAnchor]` (IVA cabin physics: the interior-mesh walk, the per-frame SubPart transform driver, adopt-time measurement/lookup, the forcing-term reads + park gates) | master switch off by default (nothing constructed); per-vessel try/catch in the driver → that cabin dropped; `_ivaDead` session latch releases everything and disables the feature |
| `Game/Ksa/ThugLife/*.cs` (`ThugLifeTextureFactory`×1, `ThugLifeQuadRenderer`×2, `ThugLifeRenderPatches`×1, `ThugLifeManager`×4; `ThugLifeEntry`/`ThugLifeTexturePattern` have none) | 8 `[KsaAnchor]` render-internals (`thug_life` cheat: Vulkan GPU build, per-frame anchor math, dynamic `gatos.thug_life` Harmony postfix on `SuperMeshRenderSystem.RenderMainPass`) — **deepest / highest-churn coupling** | per-frame try/catch; self-disables (`Active=false`) on any GPU fault; unpatched + GPU freed on disable/unload |
| `Game/Ksa/Paint/{PaintManager,EvaPaintBridge}.cs` | 5 `[KsaAnchor]` (vehicle shader lifecycle, the part state-bit contract, the `PartTreeRenderData.InvalidateStates()` tree sweep, EVA material clones) | dynamic `gatos.paint` Harmony only while `paint/parts/enabled=1`; conditional restore; a postfix throw disarms (`degraded`) |
| `Game/Ksa/Paint/{PartPaintPatches,PaintRuntime}.cs` | 1 `[KsaAnchor]` (High, compiler-blind): `PartPaintPatches` resolves and hosts the three part-paint Harmony methods — the `ShaderModuleUtils.FromFile` prefix and, **since 5482**, postfixes on the private `PartTreeRenderData.WriteState`/`WriteDynamicState` that OR bits into the nested `Batch`/`DynamicBatch.StateBitFlags` slots via `FieldRef` (replacing the deleted `PartModel{,Dynamic}Module.UpdateRenderData` prefix/finalizer pairs and the `AddInstance` prefixes); `PaintRuntime` is the single game-thread owner they call back into (`Part`) | any target/field miss resolves to null and arming refuses (`EOPNOTSUPP`, `degraded`); enable is preflighted and transactional, a foreign compiler prefix is a hard conflict, and disable/unload removes only the stored gatOS methods and invalidates every tree so stock bits return next frame |
| `Game/Ksa/Paint/ClutterTextureBridge.cs` | 2 `[KsaAnchor]` (one High `BindlessTextureLibrary.SetTexture` re-point of an **existing** stock slot, one Medium ground-clutter catalog walk reusing `FxReflect.Terrain`) | revision-gated tick; every slot restored before anything of ours is destroyed |
| `Game/Ksa/Paint/UserTextureGpu.cs` | 1 `[KsaAnchor]` (the shared decode → `SimpleVkTexture` upload idiom + the deferred-destroy `RetireQueue`; **both** the clutter bridge and stickers use it, so there is one implementation and one anchor) | per-upload try/catch → the feature's health latch; images destroyed only after `MaxFramesInFlight + 1` ticks |
| `Game/Ksa/Paint/Stickers/StickerRenderPatches.cs` | 1 `[KsaAnchor]` (dynamic `gatos.stickers` Harmony **postfix** on `RenderTarget.ResolveAttachments`) | `MissingMethodException` at install → feature degrades; per-postfix try/catch logs once; main-viewport identity filters |
| `Game/Ksa/Paint/Stickers/StickerDecalRenderer.cs` | 4 `[KsaAnchor]` render-internals (pipeline layout / set order, pipeline + GLSL compile, unit-cube staging upload, the recorded pass) | `RecordPass` fault → `Active=false` + `renderer=degraded` + `last_error`, one log; pipeline destroyed only after a queue drain |
| `Game/Ksa/Paint/Stickers/StickerTextureBinder.cs` | 2 `[KsaAnchor]` (`BindlessTextureLibrary.AddTexture` **allocates** a slot per `(name, version)`; `FreeTexture` returns it) | failed `(name, version)` pairs latched so a broken image is retried once per version, not per frame; `paint.sticker_texture` health latch |
| `Game/Ksa/Paint/Stickers/StickerAnchors.cs` | 2 `[KsaAnchor]` (per-frame geodetic→ego and part-local→ego decal composition) | returns false → that sticker is dormant for the frame rather than drawing garbage |
| `Game/Ksa/Paint/Stickers/StickerPicker.cs` | 3 `[KsaAnchor]` (the aim ray, KSA's own watertight part raycast sweep, the terrain march+bisect) | no hit → `ENOENT`, nothing placed |
| `Game/Ksa/Paint/Stickers/StickerManager.cs` | 3 `[KsaAnchor]` (per-frame anchor re-resolution, lazy `Program.GetRenderer()` init, the teardown `WaitIdle`) | a despawned target yields null → dormant, never pruned; `paint.sticker_renderer` health latch |
| `Game/Ksa/Fx/*.cs` (`FxReflect`×9 incl. the 5638 `RebuildTrail` method handle and the 5707 `SetTessellationRange` field write, `PlumeActuator`×4, `TrailActuator`×2, `CloudActuator`×4, `TerrainActuator`×3, `FxEditorReader`×4, **`FaceFxManager`×1**; `FxPristine` has none — no KSA types) | 28 `[KsaAnchor]` (the four FX editors: the reflective handles in `FxReflect` incl. the terrain UBO rings and the renderer-wide tessellation range, the per-family read/write/apply pairs, the plume propagation loop, the sampler's rosters) — **plus `FaceFxManager`**, the `/sim/debug/fx` face-burst emitter (`Program.Instance.ParticleSystem.{EmitterPool.Get,InitializeEmitter}`, `ParticleEmitterReference`, `ParticleEmitter.{LocalOffset,Context,Origin,CreateHandle,ForceSpawningComplete}`, `Vehicle.{AddEmitter,BubbleOrigin}`, `GameSettings.Current.Graphics.Particles`), which also **mirrors** `CrewPortraitPanel.FACE_HEIGHT_OFFSET_EVA` — retuned 0.85 → 0.70 at 5348 (rev 5270) | per-command try/catch in `KsaCatalog`; per-capability `KsaHealth` latches (`fx.*` keys) → `EOPNOTSUPP`; sampler-level try/catch (logged once); pristine restore at unload |
| `Game/Ksa/Camera/*.cs` (`CameraDirector`×9, `CameraTargets`×7, `CameraFrames`×3, `CameraReader`×2, `ViewportSeam`×2 **(new at 5402 — reflection on the protected `GameViewport.FixedController` / `ViewportBase.Mode` setters)**, `CameraFollowable`×1, `CameraPoseController`×1, `CameraViewportPatch`×1) | **26** `[KsaAnchor]` — programmable-camera anchors plus `CameraViewportPatch`'s `GameViewport.OnFrame(double)` prefix/postfix, and the mod-side `IFollowable` + `FixedController` subclass the pose controller drives through (offsets only — never an absolute camera transform). Main viewport is selected by identity; the controller's public `Camera`/viewport camera is used, never unscience's obsolete `___Transform` injector | idle director is one branch; hook faults latch once; driver fault restores camera; unresolvable frames hold last good pose |
| `Game/Ksa/{DisplayRenderPatch,FrameCapture}.cs` | 3 `[KsaAnchor]` (the `/sim/display` capture: the `Program.RenderGame` transpiler + the in-band Vulkan blit/readback, **plus the 5348-new `GameSettings.UiPixelCulling()` prefix** that suppresses rev 5283's UI coverage mask while the stream is live) | transpiler degrades to **no injection**; the culling prefix is best-effort (a missing target costs capture fidelity, never the stream); a capture-time fault latches the feature off for the session (`_faulted`) |
| `Game/Ksa/KsaCatalog.cs` | 2 `[KsaAnchor]` (vehicle/astronomical resolution) | self |
| `Game/Ksa/InlineGuard.cs` | 1 `[KsaAnchor]` (**new at 5638**): permanent `gatos.inline_guard` empty prefixes on every lazily patched target (`Vehicle.GetWorldMatrix`/`UpdateRenderData`, `PartModel` ctor, `RenderMainPass`, `ResolveAttachments`, `PartTreeRenderData.WriteState`/`WriteDynamicState`, `ShaderModuleUtils.FromFile`), installed first in `OnFullyLoaded` so the optimised JIT never inlines them | per-target try/catch → logged and skipped; the feature's own install still reports a miss |
| `Game/Ksa/{KsaAnchor,KsaHealth}.cs` | churn machinery (no KSA types in KsaHealth) | — |
| `Game/TelemetrySampler.cs` | 5 `[KsaAnchor]` reads (G4: `Universe.*` time/warp/system + `VersionInfo.Current`) | per-vehicle + per-call try/catch |
| `Game/Mod.Game.cs` | Harmony targets `Universe.ExecuteNextVehicleSolvers`, `Program.DrawProgramMenusHook`; `Program.MainViewport`, `ModLibrary.Find` | `AccessTools` null-check + try/catch → feature disabled, not crash |
| `Game/BrutalModLogger.cs` | `Brutal.Logging` sink | try/catch at install |
| `Mod.cs`, `ModAssets.cs` | StarMap.API attributes, purrTTY contract — **no KSA game types** | n/a (mod-ecosystem ABI, not KSA) |

Detail and per-member break-impact: the four `ksa-*.md` pages. The current 5801 census is **182 anchor attributes**, including the
recovered intermediate upgrades and the shared exhaust-registry lookup. The following count
records the historical 5482 pass. **The census totals 182 `[KsaAnchor]`s**
at 5707 (new: `FxReflect.SetTessellationRange`); 181 at 5638 (new: `InlineGuard.Install` and `FxReflect.RebuildTrail`); 179 at 5554 (one new
`BodyReader.FromBarycenter` anchor); 178
at 5482 (176 before the pass; the one further occurrence in `Game/Ksa/KsaAnchor.cs` is the attribute's own
doc comment, not a binding). The **5482** pass added two, both in part paint — the compiler-blind
`PartTreeRenderData.WriteState`/`WriteDynamicState` + `StateBitFlags` seam on `PartPaintPatches.Resolve`
and the `PartTreeRenderData.InvalidateStates()` sweep on `PaintManager`. The **5348** pass added exactly one — `DisplayRenderPatch.UiPixelCullingPrefix`, the
first anchor in the project whose KSA target did not exist in the previous build (rev 5283's
`UiCoverageMaskSystem`), which is why it needed a new row everywhere anchors are mirrored rather
than a re-stamp. It grew with each ported cheat: the sampler's `Universe`/`VersionInfo` reads were anchored in
the 4750 fix-pass (G4); the `unscience`-ported welds/IVA/parts feature added 6 (PartsReader,
IvaForceRender, WeldEngine×2, WeldManager×2); the `thug_life` render cheat added the 7
`Game/Ksa/ThugLife/` render-internals anchors (`ThugLifeTextureFactory.UploadPixels`,
`ThugLifeQuadRenderer.{BuildPipeline,TryComputeModelEgo}`, `ThugLifeRenderPatches.Apply`,
`ThugLifeManager.{Update,IsLive,EnsureGpu}`); the first-class per-vessel nodes added `ScaleActuator`×2
and `VesselForceRender`×3 (the `gatos.always_render` patch targets + the two reproduced method bodies);
the IVA cabin-physics feature added the 10 `Game/Ksa/Iva/` anchors (`InteriorGeometry.Build`,
`FloatingObject.{ApplyPose,ReadBodyPose,RestoreRestPose}`, `IvaPhysicsManager.{Adopt,Update,TryMeasure,
IsInteriorProp,FindSubPart,IsLive}`); the **FX editors** (2026-08-01) added the `Game/Ksa/Fx/` set (25,
the largest single addition — the reflective handles are catalogued in
[`ksa-runtime-coupling.md#fx-accessors`](ksa-runtime-coupling.md#fx-accessors)); and the **programmable
camera** (2026-08-06) added the `Game/Ksa/Camera/` set (**21**, the third-largest —
`CameraDirector.{Take,Restore,Apply,ApplyTimeScale,RestorePositionEcl,SetMode,SetFollow,SetTidal,
SetMapScope}`, `CameraTargets.{TryResolve,PositionEcl,VelocityEcl,BodyFixed2Ecl,UpEcl,Describe,IsLive}`,
`CameraFrames.{TryFrame2Ecl,GeoToEcl,TryEclToGeo}`, `CameraReader.{Sample,ModeOf}`) while **rebinding**
one existing anchor (`CameraActuator.Focus`, C1.4) rather than adding it. The **generic timed
scheduler** landed in the same window and added **no anchor at all** — it is game-free end to end
([`non-ksa-surface.md#scheduler`](non-ksa-surface.md#scheduler)). The **custom clutter textures**
(2026-08-22, `12dfa43`) added 2 in `ClutterTextureBridge`; **stickers** (2026-08-22) then split the
decode/upload half into the shared `UserTextureGpu` (**+1**) and added the **15**
`Game/Ksa/Paint/Stickers/` anchors — the second-largest single addition, and after `thug_life` the
second set that binds render-pipeline internals rather than gameplay APIs. Both sticker groups fail
the **build**, not a health latch, when a member moves, which is the intended alarm.

So the only remaining un-anchored KSA touch-points are the two `Mod.Game.cs` Harmony hook targets and
the two part-paint plumbing files (`Paint/PartPaintPatches.cs` resolves the seven paint patch targets,
`Paint/PaintRuntime.cs` holds the `Part`-keyed callback owner — both are anchored *at*
`PaintManager`, where the lifecycle lives). The
`gatos.iva`/`gatos.thug_life`/`gatos.always_render`/`gatos.stickers` patch targets (each also pinned
by `gatos.inline_guard` since 5638) and the weld/IVA
drivers' `VehicleSolver.Wait()` are themselves anchored; the camera and schedule drivers install **no**
patch and their KSA members are anchored inside `Game/Ksa/Camera/`.

---

## 4. Risk classes (how `scope/` rates churn)

Mirrors `ChurnRisk` in `Game/Ksa/KsaAnchor.cs`:

| Risk | Meaning | Examples |
|---|---|---|
| **Low** | Core vehicle/orbit/time/body state + the struct-of-arrays (`ModuleStateful`) pattern. | `Vehicle.Id`, `Orbit` elements, `Celestial.Mass`, `Universe.GetElapsedTime`. |
| **Medium** | FlightComputer, InputEvents-mediated ops, NavBall, per-module controllers, docking. | `FlightComputer.*`, `EngineController.SetIsActive`, `DockingPort.*`, `SequenceList`. |
| **High** | Template internals + anything reached by **reflection** (no compile-time guard). | `LightModule.Template.*` (clone), `Vehicle._manualControlInputs.EngineThrottle`. |

High-risk items deserve a runtime check after every update even when the build is green, because the
compiler can't see them. They are listed in [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md#reflection-accessors).

---

## 5. Document map

- [`ksa-read-surface.md`](ksa-read-surface.md) — every sensor/read: `/sim` path → gatOS site → KSA member → decomp file → units → risk → break notes.
- [`ksa-write-surface.md`](ksa-write-surface.md) — every control/debug write: action key → actuator → KSA member → phase → errno → break notes.
- [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md) — lifecycle, Harmony hooks, threading phases, frames/numerics, reflection accessors, mod-ecosystem ABIs, the churn machinery.
- [`ksa-assets-and-versions.md`](ksa-assets-and-versions.md) — the KSA decomp/dll/Content assets gatOS depends on, the exact XML templates that seed runtime values, version pins, and the version-diff method.
- [`non-ksa-surface.md`](non-ksa-surface.md) — the complete game-free feature inventory (VM, SSH, 9P, SimFs, transports, guest, SDK) — included so this catalog is *complete*, each entry marked "KSA coupling: none".

**Cross-references (kept in lockstep with `scope/`):** [`SPEC_9P_FILESYSTEM.md`](../SPEC_9P_FILESYSTEM.md)
(API), [`docs/KSA_INTEGRATION_MATRIX.md`](../docs/KSA_INTEGRATION_MATRIX.md) (anchor mirror),
[`docs/ARCHITECTURE.md`](../docs/ARCHITECTURE.md) (runtime shape),
[`docs/KSA_CELESTIAL_COORDINATE_FRAMES.md`](../docs/KSA_CELESTIAL_COORDINATE_FRAMES.md) (frames),
[`docs/VALIDATION.md`](../docs/VALIDATION.md) (live checklists).
# Paint surface

Paint adds a game-free rule/transform domain (`gatOS.Paint`) and one high-churn KSA adapter
(`Game/Ksa/Paint`). It covers opt-in vehicle shader transformation and reversible shared/individual
EVA coloration across 9P, HTTP, MQTT, and MCP. **Since 5482** the part half writes into KSA's cached
per-tree render data: Harmony postfixes on the private `PartTreeRenderData.WriteState`/`WriteDynamicState`
OR the colour bits into the pooled batch slots, and `PaintManager.SyncPartStates` calls the public
`PartTreeRenderData.InvalidateStates()` on every loaded tree whenever the rule snapshot or the Part→vessel
index changes (and on arm/disarm), at an idle cost of one reference and one integer compare per tick. The
pre-5482 per-submission seam (module `UpdateRenderData` scope + `AddInstance` prefix) no longer exists in
KSA ([5482 pass](ksa-assets-and-versions.md#5482-pass)). Its authoritative maintenance map is
[`plans/PAINT_ASBUILT.md`](../plans/PAINT_ASBUILT.md); every KSA upgrade must run that document's
shader/state-bit/material-clone audit and the paint checklist in `docs/VALIDATION.md`.

# Clutter texture surface

Custom ground-clutter textures add a second, game-free store (`gatOS.SimFs/Paint/TextureStore.cs`,
`TextureDirectory.cs`, `TextureCommands.cs`) and two KSA adapter files
(`Game/Ksa/Paint/ClutterTextureBridge.cs`, **2** `[KsaAnchor]`s — one High bindless-slot bind site,
one Medium catalog walk that reuses `FxReflect.Terrain` and so adds no reflection site; and the
shared `Game/Ksa/Paint/UserTextureGpu.cs`, **1** High `[KsaAnchor]` for the decode/upload idiom plus
the deferred-destroy retire queue, factored out so stickers reuse one implementation). The store owns
the in-memory upload set (`TextureFile`/`TextureFileInfo`, magic-byte container sniffing for
png/jpeg/bmp/hdr/dds/ktx/ktx2), the desired-binding set (`TextureBinding`), the published
`ClutterTextureInfo` catalog, `TextureBindStatus` applied rows, `TextureRuntime`, the file/byte/
binding/dimension caps, and the `Revision` counter that gates the bridge's per-frame reconcile — with
nothing bound the feature costs one integer comparison per frame, which is why it has no runtime
master switch. `/sim/paint/textures/{file/,status,info,help,bindings,applied,clutter,bind,unbind,
clear}` is the whole tree; HTTP adds dedicated binary routes at `/v1/paint/texture/…` (the second
transport-parity exception after audio), MQTT mirrors the scalars, and MCP projects the same store
through `gatos.paint_texture` plus three `gatos.paint_control` operations. Its authoritative
maintenance map is [`plans/GATOS_CUSTOM_CLUTTER_TEXTURES_PLAN.md`](../plans/GATOS_CUSTOM_CLUTTER_TEXTURES_PLAN.md).

# Sticker surface

Projected PNG decals (`/sim/paint/stickers`) are the **second consumer** of the clutter feature's
image store and GPU path, and add **no** second upload surface. The game-free half is
`gatOS.SimFs/Paint/Stickers/{StickerStore,StickerRules,StickerCommands}.cs`: the published
`StickerSnapshot[]` + `StickerRuntime` read model with its bounded `paint.sticker_placed` event
queue, the pure `StickerRules` bounds every transport re-checks (`POST /v1/command`, MQTT
`gatos/command` and MCP author a `SimCommand` directly and never touch the parsers), and the
`place`/`spray` line grammars whose `FormatSpec` output is exactly what `place` accepts — so
`cat <id>/spec` round-trips. The KSA half is **seven** files under
`gatOS.GameMod/Game/Ksa/Paint/Stickers/` carrying **15** `[KsaAnchor]`s (`StickerDecalRenderer`×4,
`StickerManager`×3, `StickerPicker`×3, `StickerAnchors`×2, `StickerTextureBinder`×2,
`StickerRenderPatches`×1; `StickerEntry` has none — it holds no KSA call, only resolved handles).

The authoritative registry lives **game-side**, not in the store, because an anchor can only be
resolved against live game state: a vessel anchor is part-local metres against a `Part.InstanceId`
(sub-parts included) and a body anchor is geodetic lat/lon, both re-resolved every frame so they
survive bubble-frame switches, floating-origin shifts, time warp and planet rotation. A vanished
anchor or an evicted image makes a sticker **dormant, never pruned** — only `remove`/`clear`/unload
delete entries, which is what keeps `<id>/spec` readable and the guest's own save/restore script
working (v1 persists nothing host-side).

**Nothing runs while nothing is placed.** `StickerManager.Tick` — the paint tick's third self-gated
driver, beside part/EVA paint and the clutter bridge — is one retire-drain and one `IsEmpty` branch
in that state: no Harmony patch, no pipeline, no descriptor pool, no texture. The GPU path and the
`gatos.stickers` postfix come up on the `0 → 1` **live** transition and go away on `1 → 0`; dormant
entries keep the registry non-empty but do not keep the patch installed. Config is three flat keys
(`paint_stickers_enabled`, `paint_stickers_max_count`, `paint_stickers_max_view_distance_m`); the
subtree also requires `paint_textures_enabled`, since without the image store the surface would be a
dead end. Gate string `control_enabled + paint stickers`; health latches `paint.sticker_texture` and
`paint.sticker_renderer`. 9P, HTTP and MQTT get the whole surface from the tree as field mirrors,
and MCP projects it through `gatos.paint_sticker` plus a `paint_stickers` runtime feature document.
Its authoritative maintenance map is [`plans/STICKERS_PLAN.md`](../plans/STICKERS_PLAN.md), and the
KSA upgrade audit is shared with [`plans/PAINT_ASBUILT.md`](../plans/PAINT_ASBUILT.md); the live
checklist is the stickers card in `docs/VALIDATION.md`.
