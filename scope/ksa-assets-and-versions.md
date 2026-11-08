# Scope — KSA Assets & Versions

> The concrete KSA artifacts gatOS depends on (reference DLLs, decompiled sources, Content XML), the
> exact asset files that seed the runtime values gatOS reads, the version pins, and the mechanical
> procedure for diffing one game build against another. This is the "where do I look" companion to the
> playbook in [`FULL_SCOPE.md`](FULL_SCOPE.md#0-how-to-use-this-folder-when-a-game-update-lands-the-break-check-playbook).

---

## The game-assemblies checkout layout

gatOS builds against, and is break-checked against, **game-assemblies checkouts** that sit next to the
repo. Each checkout's `copy-ksa.ts` copies a specific game build out of the install dir
(`C:\Program Files\Kitten Space Agency`) into a self-contained, versioned snapshot:

```
<checkout>/
  copy-ksa.ts                 the extractor (Brutal*.dll, KSA.dll, Planet*.dll + Content/)
  current/
    version.json              build id + date + FULL per-revision commit log (the changelog)
    dll/                      reference assemblies gatOS compiles against (KSAFolder → here)
    decomp/                   decompiled C# sources (human-readable; what [KsaAnchor].SourceFile names)
    Content/                  game data XML (part templates that seed the values gatOS reads)
```

The current checkout and archived audited drops provide the comparison trees:

| Checkout dir | Build | Date | Revisions | Role |
|---|---|---|---|---|
| `…/ksa-game-assemblies` (git `4de698e`) | **2026.11.10.5801** | 2026-11-07 (artifact metadata) | 5707 → 5801; 93 logged revisions, 5708–5800 | Current statically audited target; [5801 pass](#5801-pass), 2026-11-08. Live flight validation pending. |
| `…/ksa-game-assemblies_prev` (git `4b3e9e2`) | **2026.10.25.5707** | 2026-10-29 (artifact metadata) | 5638 → 5707; 65 logged entries through 5703 | Supplied PREVIOUS; [5707 pass](#5707-pass) recovered with its compatibility changes. |
| (git `edda844`) | **2026.10.19.5638** | 2026-10-20 | 5554 → 5638; 5555–5602 unlogged | Historical [5638 pass](#5638-pass), recovered with its compatibility changes. |
| (git `935a32b`) | **2026.10.10.5554** | 2026-10-07 (artifact metadata) | 5482 → 5541 → 5554; 70 logged revisions across two drops | Audited baseline for 5638; [5554 record](#5554-pass). |
| (git archive `a2f724f`) | **2026.9.22.5482** | 2026-09-24 (artifact date) | 5438 → 5482; 43 logged revisions | Previous audited baseline for 5554; [5482 record](#5482-pass). Reconstructed with DLLs, decomp, Content and version metadata from git, since the `_prev` checkout is older. |
| (git `93eb864`) | **2026.9.10.5438** | 2026-09-15 (artifact date) | 5402 → 5438; 35 logged revisions, 5403–5437 (commit `93eb864`) | historical audited baseline — upgrade pass 2026-09-14 ([`#5438-pass`](#5438-pass)): eight compile errors plus the compiler-invisible paint/IVA `AddInstance` overload and sticker colour-only resolve breaks, all fixed. CURRENT's `fromRevision` is 5438, so the two trees **chained with no gap** |
| (git `57e6040`) | 2026.9.7.5402 | 2026-09-02 | 5348 → 5402 (**changelog gapped**: `version.json` logs only rev 5401, `fromRevision` 5400) | prior audited baseline — full playbook pass 2026-09-02 (see [`#5402-pass`](#5402-pass)): **three compile breaks** (the `Viewport` class rework, `DebugTrailColor` removed, `Cursor.InputRay` removed) fixed, one `/sim` node retired, two new High-risk reflection accessors, binary surface diff 907/907 member refs resolved. PREVIOUS for that diff was **`git worktree add <tmp> c465abb`** (the 5348 drop) |
| (git `c465abb`) | 2026.8.22.5348 | 2026-08-23 | 5261 → 5348 (85 commits, revs 5262–5348) | prior baseline — full playbook pass 2026-08-23 (see [`#5348-pass`](#5348-pass)): **zero compile breaks — the first pass in the project's history with none** (5261 had ten, 5168 had four); three real breaks the compiler could not see found and fixed, plus one long-standing **pre-existing** bug diagnosed and fixed. Build source at the time was commit `c465abb`. The checkout is a **git repo whose history holds every prior drop** (`1401af7` = 5261, `13595c1` = 5056, `3106557` = 5018, `cdb7391` = 4980, `7cf5c0a` = 4892, …) — diff drops with `git diff <old>..<new>` inside it |
| (git `1401af7`) | 2026.8.19.5261 | 2026-08-11 | 5168 → 5261 | prior side-by-side checkout — itself a **fully audited baseline** (the 5261 pass closed its own findings, [`#5261-pass`](#5261-pass)), and that pass's CURRENT `fromRevision` was 5261, so the two trees **chained with no gap** and the 5348 pass diffed them directly (no git-history fallback needed) |

gatOS was originally built against the 4680-era sources (most `[KsaAnchor]` `Verified` dates span
2026-06-12…2026-06-23). The **4680 → 4750** diff was run through the playbook on 2026-06-27; the touched
anchors carry `GameVersion="2026.6.9.4750"` (see
[`../plans/FIX_CURRENT_GAPS_PLAN.md`](../plans/FIX_CURRENT_GAPS_PLAN.md)).

## 5707 → 5801 upgrade pass (2026-11-08) {#5801-pass}

CURRENT is `2026.11.10.5801`, artifact date 2026-11-07, assemblies commit `4de698e`.
PREVIOUS is `2026.10.25.5707`, commit `4b3e9e2`. Both supplied trees contain matching version,
DLL, decomp and Content artifacts. CURRENT logs 93 revisions, **5708–5800**, with `fromRevision=5707`;
the full supplied-tree diff also covers the unlogged artifact endpoint 5801.

The working gatOS branch actually started at **5482**, not 5707. Compatibility-only source and
matching documentation were recovered from the existing 5554 (`31b3dee`), 5638 (`c036a3d`) and
5707 (`4003c49`) passes on `origin/feature/new-packaging`. Packaging changes from that branch were
excluded. Historical results below retain their original dates/provenance; this pass builds and
validates the combined implementation against 5801. The 5482 source/DLL/Content baseline was also
available from assemblies git `a2f724f` for targeted checks. This does **not** assert a gapless
5482→5801 changelog; the earlier reports describe their missing revision windows.

### Relevant changelog and confirmed fixes

| Revisions / class | Evidence, impact and implemented correction |
|---|---|
| **5708, 5712, 5756 — references / component data** | Cross-references now use resolved `DataReference<T>.Value`; subparts/ecotypes use keys and module data moves under component templates. The post-port build exposed **25 errors** in terrain height, plume lookup, particle mesh references, atmosphere, clutter materials/textures, EVA materials and IVA meshes. Readers/writers now traverse the resolved references, terrain uses `HeightReference.Value`, plumes search their shared exhaust registry, and particle meshes are resolved before acquiring the pooled emitter. No new `/sim` paths. |
| **5708 — reflection miss** | PREVIOUS `KSA/VolumetricExhaustTemplate.cs:56` has static `References`; CURRENT removes it and exposes internal `ModLibrary.AllExhaustTemplates` (`KSA/ModLibrary.cs:143`). `FxReflect.PlumeTemplates` now reflects that registry. Otherwise unused plume templates silently vanished and `fx.plume_templates` degraded while live-nozzle fallback masked the gap. |
| **5800 — atmosphere API / semantic drift** | PREVIOUS `PhysicalAtmosphereReference.cs:9–90` supplied an exponential profile; CURRENT `PhysicalAtmosphereReference.cs:10–65` is authored mixture/temperature data and `PhysicalAtmosphere.cs:39–166` builds runtime layers. `BodyReader` reads `GetPhysicalAtmosphere().Height` and `ComputeConditionsAtAltitude(0)`. The retained `scale_height` field is now the local sea-level pressure scale **P₀/(ρ₀g₀)**, not a global exponential constant. `VesselReader` uses `Vehicle.ComputeDynamicPressure()` (`Vehicle.cs:3159`), still Pa. Earth's authored profile (`Content/Core/Astronomicals.xml:1608–1640`) extends the physical atmosphere to about 173 km. |
| **5725 — render bit collision** | PREVIOUS `PartTreeRenderData.StateBit` stops at 1024; CURRENT adds yellow=2048 and purple=4096 (`PartTreeRenderData.cs:223,225`; both mesh fragment shaders consume bits 11/12). The old gatOS bits 11..31 overlap stock habitat highlighting. Paint now uses **6:6:6 sRGB in bits 13..30**, with matching CPU/GLSL encoding, black sentinel and preserved stock bits. Existing inputs/formats stay unchanged; channel quantization changes from 127 to 63 steps. |
| **5779 — render format** | `Program.ColorFormat` (`Program.cs:227`) changes RGBA16F to `B10G11R11UfloatPack32`. The GPU blit already probes live format; the CPU fallback incorrectly allocated 8 bytes/pixel and read `Half` RGBA. Capture now uses format-aware allocation/decoding so the 4-byte packed scene does not silently corrupt the stream. |
| **scaled-window camera — ray coordinates** | PREVIOUS `Camera.ScreenToNdc` divides by `FramebufferSize`; CURRENT divides by logical `ScreenSize` (`Camera.cs:419–427`). `StickerPicker` passes `ScreenSize/2` for camera-center spray. Cursor picking remains `Cursor.GetEgoRay`, which already uses logical coordinates. |
| **5770, 5775 — native ownership** | Native collection finalizers were removed; `VertexInput` owns two native lists and `ShaderStages` owns its native stage list. Current `RenderTechnique.CreateShaderStages` returns a non-module-owning wrapper. Both quad/sticker pipeline `VertexInput`s and the quad's stage wrapper are explicitly disposed after synchronous pipeline creation; shared shader modules remain engine-owned. |

### Inherited behavior, documented without a new adapter policy

- **5722–5728:** habitats implement `ISubstanceStore`; `mass/propellant` includes food and CO₂
  canisters, including EVA cargo, in addition to tank contents and SRB grains. The old tank/SRB
  reconstruction identity no longer holds. `debug/refill_fuel` refills habitat supplies except EVA
  carry stores (`Habitat.RefillAll`); Air/Water tanks appear as ordinary tank rows.
- **5728:** `Vehicle.IsControllable` can become false when every seated kitten is incapacitated and
  no probe core supplies control (`Vehicle.cs:667–693`). gatOS preserves its direct-write and native
  lockout policy; there is no new command gate or errno. Re-check `controllable` during a program.
- **5769:** `navball/twr` uses the magnitude of actual net nozzle thrust (`ComputeLiveThrust`,
  `Vehicle.cs:7155–7165`) rather than active maximum thrust times manual throttle. Opposing engines,
  solids and throttled liquids therefore report differently; Δv remains the active sequence value.
- **5778:** manual G limiting can lower `_manualControlInputs.EngineThrottle` during worker prepare
  (`Vehicle.cs:2629–2633`); `ctl/throttle` readback can fall below the last write.
- **Life support / radiation:** warnings, condition changes and near-lethal dose can stop auto-warp,
  force requested warp to 1 and shorten a step. The earlier 1-Sv sickness event no longer forces that
  stop; the near-lethal event is around 3 Sv. Death can remove an EVA vessel. Universe rules can
  disable these native systems; gatOS does not duplicate them.
- **Part variants / references:** runtime part IDs can fall back to template IDs, while subpart IDs
  now use placement keys (`Part.cs:1561–1583`). Removed variants/new parts shift ordinals; live
  `InstanceId` remains the weld/sticker identity. Electrical J/W units and docking pushoff Ns remain.

### Compiler-blind and full-surface review

The source audit covered every `FULL_SCOPE.md` census family: readers, actuators, sampler/catalog,
solver/menu/camera hooks, manual-input/light reflection, weld/IVA/scale transforms, render overrides,
FX editors, paint/EVA/clutter/stickers, display and thug_life. Recovered earlier fixes include the
optimized-JIT inline guard, per-viewport shader descriptors and compute terrain range/pristine restore.

Current `Universe.ExecuteNextVehicleSolvers(double,SimStep)` (`Universe.cs:2141`) still queues after
worker preparation; the prefix runs before state capture. Weld/IVA joins remain valid. Menu hook
`Program.DrawProgramMenusHook()` remains at `Program.cs:4324`; camera protected setters and
`GameViewport.OnFrame(double)` retain their order. Numerics/frame transforms have no convention drift.

The private paint cache writers, nested `int[] StateBitFlags`, public invalidation and deferred
renderer rebuild remain valid. `RenderMainPass(IViewport,CommandBuffer)` remains a unique hook;
quad target setup follows the current format/MSAA. Sticker full-depth resolve precedes GridPass
(`Program.cs:5292–5295`), with target/viewport/editor filtering unchanged. The display injection still
precedes final `End()` (`Program.cs:5324`); its UI-culling getter remains present and single-caller.
FX private handles retain types except the fixed exhaust registry. EVA reflection/material clone and
conditional restore remain intact; current habitat tint layering requires a visual check.

### Validation and remaining work

- Full solution build against explicit CURRENT DLLs and a throwaway deploy: **0 warnings / 0 errors**.
- Full suite: **1652 passed / 12 skipped / 0 failed**, across ten test projects. Skips retain the
  existing VM-integration prerequisites; `GATOS_IT` was not enabled.
- New regressions cover paint/highlight separation, matching six-bit CPU/GLSL encoding and duplicate
  injection, packed/half-float CPU scene conversion, HDR clamp/NaN handling and image bounds.
  The recovered multi-star MCP presenter regression is included.
- Shipping-DLL metadata survey (SRM, exact signatures with inherited-member lookup): **479/479 game
  TypeRefs and 1101/1101 MemberRefs resolve**. **113/479 referenced type surfaces changed** between
  supplied PREVIOUS and CURRENT. This is a resolution/shape survey, not execution of native code.
- Compiler-blind metadata probes confirm all **8** inline-guard targets, exact private paint-writer
  signatures/nested `int[] StateBitFlags`, manual-input fields, protected camera setters, FX handles,
  EVA/avatar chains and material-index arrays. The exhaust registry is the confirmed moved binding
  and targets `ModLibrary.AllExhaustTemplates` in the current source.
- JIT/IL check: KSA and Planet.Render.Core are optimized (`DebuggableAttribute=0x2`) in both supplied
  builds, with no ReadyToRun header (`ManagedNativeHeaderDirectory.Size=0`). CURRENT has one
  `Program.RenderGame` overload; its shipped IL ends `ldloc.1; call VkDeviceExtensions.End<CommandBuffer>;
  ret`, preserving the transpiler's final-End injection pattern. This checks the IL/metadata;
  it does not claim Harmony patches or Vulkan draws were executed in a live game.
- Public docs: `pnpm build` produces **123 pages**. The pinned lockfile was preserved. Changed
  reference links resolve to built routes. `git diff --check` passes.
- The local decomp helper's Brutal assembly inventory was migrated (including `Brutal.ShaderC`);
  all **31** listed DLLs exist in CURRENT. It was not run against the Windows game install.

These checks cannot certify native GPU output, in-flight behavior or live reflection objects. Run the
[5801 live checklist](../docs/VALIDATION.md#ksa-5801-upgrade), including outstanding earlier cards,
before calling this upgrade flight-validated. New unexposed gameplay families and residual work are
listed in [KSA_5801_FOLLOWUPS.md](../plans/KSA_5801_FOLLOWUPS.md).

## 5638 → 5707 upgrade pass (2026-10-29) {#5707-pass}

CURRENT is `2026.10.25.5707`, assemblies commit `4b3e9e2` (also remote `main`; `git fetch` showed no
newer or intermediate drop). PREVIOUS is audited `2026.10.19.5638`, commit `edda844`, which is also the
sibling `_prev` checkout. CURRENT's `fromRevision` is 5638, so the drops chain with no gap. Its
`version.json` logs **revs 5639–5703** (65 entries); **5704–5707 have no changelog**, so the complete
`git diff edda844 4b3e9e2 -- current/decomp current/Content` was the evidence for that tail (318 decomp
files changed: 62 added, 2 deleted, 2 renamed; 59 Content files). The DLL *set* is unchanged (35 files
rebuilt, none renamed), so `tools/check-dist-tests.py` and `thirdparty/index.ts` need nothing.

### Confirmed changes and resolutions

| Finding | Evidence / effect | Resolution |
|---|---|---|
| **`SimpleVkTexture.Image/ImageView` → `VkImage/VkImageView` (rev 5652, "Update to latest Brutal packages")** — the only compile break (3 errors) | `RenderCore/SimpleVkTexture.cs:75-77`: same values, renamed so the type implements `IImageSubresourceRange.VkImage`/`IImageView.VkImageView`, which moved from `RenderCore` into `Brutal.VulkanApi.Abstractions` along with `IDescriptorSetWrapper`/`IDescriptorSetLayoutWrapper` (the latter lost `DescriptorDynamicOffset` for a `DynamicOffsets` span; gatOS uses neither). | `ClutterTextureBridge.Apply`, `StickerTextureBinder.Bind` and `ThugLifeTextureFactory.ImageView` bind `VkImageView`. `KSA.Rendering.RenderImage.ImageView` and `TextureReference.ImageView` keep their names. |
| **Compute tessellation range (revs 5654–5656, 5680)** — compiler-invisible | New `KSA.Rendering.Planet.PlanetTessellation` with `UseCompute = true` (`:61`) is the default path whenever the tessellation setting is on (default on). `PerformTessellation` (`:289`) and `PlanetFrustumCulling` (`:233`) take the range from the renderer-wide `PlanetRenderer.TessellationRange` → private `_tessellationRange` (`:326`, default 50 m), **not** the per-body `PlanetUbo.TessellationRangeMeters`. The stock editor now edits `_tessellationRange` and mirrors it into the nearby body's UBO (`:2644-2646`); at 5638 it edited the UBO field (`:2431`). Only the hardware `.tese` shaders still read the UBO field. Effect: `debug/terrain/bodies/<id>/tessellation/range_m` read back the written value but changed nothing on screen. | `TerrainActuator` writes the UBO **and** `_tessellationRange` through the new reflection handle `FxReflect.SetTessellationRange` (latch `fx.terrain_tess_range`; a miss still lands the UBO write and returns EOPNOTSUPP). Reads return `TessellationRange` while `ComputeTessellationEnabled` (both public getters), else the UBO. The shared range has its own pristine capture under the global entity; resetting a body that changed it restores it. **Under compute tessellation the range is renderer-wide: a write to any body applies to all.** New anchor (182 total). |
| **`Part.SubtreeModules` field → property (rev 5643)** — binary-only | `Part.cs:1187` `SubtreeModules => _subtreeModules ?? Modules` (lazy, `:672`); `Connections` is now a property over a shared empty list and `Connectors` an array. Same contents as before. Source still compiles; a **5638-built** gatOS throws `MissingFieldException` in `AnimationLinks` (and `MissingMethodException` on `SimpleVkTexture.get_ImageView`) on 5707 — rebuild required. | Anchor notes only. Subparts are still created eagerly in the constructor (`CreateTemplateSubPart`, `:1537`) with `InstanceId`s, so welds, IVA, paint, stickers and `parts/` are unaffected. |

### Inherited behavior, no adapter change required

- **Gas tanks (5701, 5703):** `Tank.CanHold` admits a gas only when `RatedPressure > 0` (wall material
  strength × thickness) and the gas is the mix's only reactant; the gas `Mole` gets
  `ContainerPressure = RatedPressure` and `GetStoredMass`/`GetStoredVolume` branch on `IsGas`
  (`Mole.IsStorable` removed). `tanks/<n>/capacity` becomes the mass at rated pressure, `fraction` stays
  mass/capacity. Stock reactions are all liquid or solid. `debug/refill_fuel` fills a gas to rated
  pressure through the unchanged `Mole.Refill`.
- **Fuel-line tanks (5651):** a tank fed only by a fuel line now auto-fills with the donor's propellant —
  new `tanks/<n>` rows and shifted ordinals on such vessels.
- **Radiation shielding (5666):** the stock capsule gains a 500 kg polyethylene `RadiationShield`
  (an `IInertMass`), shifting `mass/dry`, `mass/total`, TWR, Δv, CoM and MoI.
- **Bodies (5644/5647/5648/5649):** Io, Ganymede, Triton and Pluto load from the shared library as
  `AtmosphericBody` (`bodies/<id>/class` changes; Triton was `MinorBody`) and gain `atmosphere/`. Io and
  Ganymede are thinner than the flight cutoff, so `atmosphere/height` clamps to 0
  (`PhysicalAtmosphereReference.cs:51`) and flight treats them as vacuum; Triton ≈170 km and Pluto
  ≈517 km produce non-zero `environment/*` nearby. Pluto now rotates (`LockRotationTo` Charon,
  `rotation_rate` ≈1.14e-5 rad/s, 112.8° tilt), which also moves its moons' ecliptic state. Ids, order
  and parents are unchanged in both Sol systems.
- **Forced warp and step clamp (5669/5688/5697):** the game itself calls `AutoWarpStop` +
  `SetSimulationSpeed(1)` when a crew member reaches 1 Sv acute dose (`Vehicle.cs:3166`) or a major
  space-weather alert fires (`SpaceWeatherAlerts.cs:190`), so `time/warp` can drop to 1 and
  `time/auto_warp_active` to 0 without a command. `Universe.LimitNextStep` (`:2648`) clips a step so it
  lands just past a dose threshold — a third reason `time/sim_dt` < warp × dt. The 5694 step shortening
  was reverted in 5700.
- **Radiation deaths (5669):** `Vehicle.KillLethallyDosedCrew` destroys an EVA kitten at 4 Sv
  (`Universe.DestroyVehicle(…, Kill)`), so its `vessels/<id>/` disappears (the existing despawn prunes
  cover it); a crewed vessel only loses the seat.
- **Solar (5674):** panels and trackers follow `Universe.BrightestStar` and scale by
  `StellarBody.ComputeSunlight` (L/d²) instead of the nearest star at 1/d². No change in the default Sol
  system (one star, luminosity 1); multi-star systems change `solar/<n>/*` and `power/produced`.
- **Clouds (5663, multi-viewport):** `CloudRenderer` moved its targets and pipelines into per-viewport
  `ViewportResources`; `_renderer`/`_cloudShadowsRenderer`/`_worleyNoise3dTarget` keep names and types,
  `UpdateStaticData` still writes the single shared static layer buffer, and the stock editor block is
  byte-identical (moved to `:2015-2223`).
- **Clutter in the depth-normal pre-pass (5676–5678, 5689):** the main viewport's opaque pre-pass now
  draws terrain and ground clutter, and the main passes depth-test `Equal` against it, so the resolved
  scene depth stickers test still contains both. Clutter material bindless handles are also sampled by
  the pre-pass alpha test, so a clutter-texture override now shapes clutter depth/AO too.
- **HDR (5645, experimental, `GameSettings.Hdr` off by default):** `RenderHdrSceneComposite` precedes
  `RenderFinalComposite`, which is skipped while HDR is active; the main viewport's composite target is
  now `Program.HdrPresent`. The capture still reads the linear `R16G16B16A16SFloat` offscreen colour.
- **Misc:** `PartModel{,Dynamic,Glass}.Get` index by template id hash (same shared-per-template model);
  `PartTreeRenderData` caches full-part matrices but `WriteState`/`WriteDynamicState` bodies are
  byte-identical; `KittenRenderable` lean sign fix (5671); `ViewportOptionFlags.RenderClouds`;
  `Watts`/`Joules.Equals(object)` fixed (5667).
- **New, not exposed (coverage gaps):** per-kitten radiation (`KittenRosterEntryData.{AcuteDose,
  LifetimeDose,DoseRate,Retired}`, thresholds in `Radiation.cs:63-69`), environment and orbit dose rates
  (`Radiation.ComputeDoseRates`, `TryComputeOrbitDoseRates`), part shielding
  (`RadiationShield.GetTransmission`), star space weather and alerts (`SpaceWeather`,
  `SpaceWeatherAlerts`, `ParticleEvents`), gas tank pressure (`Mole.ContainerPressure`,
  `Tank.RatedPressure`), the HDR settings.

### Compiler-blind and render verification

- **Metadata survey** (System.Reflection.Metadata, exact signature comparison incl. base-type walk) of the
  rebuilt mod against the shipped 5707 DLLs: **480/480 TypeRefs and 1104/1104 MemberRefs** (+2: the
  public `PlanetRenderer.{TessellationRange,ComputeTessellationEnabled}` getters, new at 5707). The same
  survey of an unmodified 5638 build reports exactly two misses: `SimpleVkTexture.get_ImageView` and the
  `Part.SubtreeModules` field. A declared-member surface diff found 43 of 480 referenced types changed
  shape; each was reviewed above or is additive.
- **Reflection/Harmony checklist** (39 lookups): every name, type and signature is identical in 5638 and
  5707. Changed IL sizes only: `Program.RenderGame` 4104 → 4036 B, `PartModel..ctor(Template)` 77 → 100 B
  (adds the template-id registry; `always_render_iva`'s postfix only flips `Template.Internal`),
  `CloudRenderer.RecreateLayerPipelines` 1720 → 164 B (gatOS never calls it).
  `VolumetricTrailRenderer` gained `OnCloudTargetsRecreated()`; `RebuildTrail` resolves the
  zero-argument overload by `Type.EmptyTypes`, so it stays unambiguous.
- **JIT state:** `DebuggableAttribute` is still `0x002` on every game assembly and none is ReadyToRun; no
  new lazily patched target, so `InlineGuard.Targets()` is unchanged.
- **Display transpiler** re-verified on the shipped IL: tail still `ldloc.1; call
  VkDeviceExtensions::End<CommandBuffer>(!!0); ret`, the body's only 1-arg `End` in `Brutal.VulkanApi`.
- **Shaders:** `Content/Core/Shaders/Mesh/` (paint's `MeshIndirect*.frag`, thug_life's `UnlitMesh.*`)
  and `Common/{Camera,TextureSet,Global}.glsl` (sticker includes) are byte-identical; `GridPass.cs`,
  `GlobalShaderBindings.cs`, `KSA.Rendering/{RenderTarget,BarrierBatch,ImageBarrierInfo}.cs` too.
  `ColorFormat` (R16G16B16A16SFloat) and `MaxFramesInFlight` (2) are unchanged.
- **Terrain UBO:** `PlanetUbo`/`MeshUbo` field sets unchanged; the per-frame refresh moved into
  `UpdateRenderUbo` and still touches only camera/texture/ocean/ring fields.
- **Ecosystem note (not fixed here):** `../purrtty/purrTTY.Display/Ghostty/ImageTextureCache.cs:168`
  binds the same removed `SimpleVkTexture.ImageView`; purrTTY must be rebuilt for 5707 before any
  in-game check (kitty graphics, `/sim/display` viewing).

### Validation and remaining work

Full solution build: **0 warnings / 0 errors**. Full suite: **1648 passed / 12 VM-gated skips /
0 failures**; `tools/check_runtime_bootstrap.py` passes. The audit scripts (metadata survey, shape diff,
reflection checklist, IL dumps) lived in the session scratchpad and are not shipped. Use
[the 5707 live checklist](../docs/VALIDATION.md#ksa-5707-upgrade) before declaring flight/render
behavior validated.

## 5554 → 5638 upgrade pass (2026-10-23) {#5638-pass}

CURRENT is `2026.10.19.5638`, assemblies commit `edda844` (also remote `main`; `git fetch` showed no
newer or intermediate drop). PREVIOUS is audited `2026.10.10.5554`, commit `935a32b`, which is also
the sibling `_prev` checkout. CURRENT's `version.json` logs only **revs 5603–5637**
(`fromRevision` 5602): the 48 revisions **5555–5602 have no changelog anywhere**, so for that window
the complete `git diff 935a32b edda844 -- current/decomp current/Content` was the only evidence
(1249 decomp files changed; 292 added, 8 deleted, 13 renamed).

### Confirmed changes and resolutions

| Finding | Evidence / effect | Resolution |
|---|---|---|
| **Brutal assembly rename (rev 5618, "Update to latest Brutal packages")** — the only compile break | `Brutal.Core.Common.dll` → `Brutal.Core.dll`; `Brutal.Core.{Collections,Logging,Maths,Memory,Numerics,Strings}.dll` → `Brutal.{…}.dll`; `Brutal.Core.Package.dll` folded in. Namespaces are unchanged and the decompiled `Brutal.Numerics` tree has **zero diff**, so double3/doubleQuat/float4x4 conventions are untouched. Without the rename every `Brutal.Numerics`/`Brutal.Logging` type is unresolved. | `gatOS.GameMod.csproj` references renamed (`Brutal.Core`, `Brutal.Logging`, `Brutal.Numerics`, `Brutal.Strings`, `Brutal.Memory`); `tools/check-dist-tests.py` fixture and `thirdparty/index.ts` DLL list follow. `check-dist.py` derives its forbidden set from the csproj, so it tracks automatically. |
| **KSA now ships JIT-optimised (rev 5630)** — compiler-invisible | `KSA.dll` and `Planet.Render.Core.dll` `DebuggableAttribute` went `0x107` (DisableOptimizations\|EnableEditAndContinue\|…) → `0x002`. Neither is ReadyToRun. The JIT now **inlines** KSA methods. Harmony 2.4's MonoMod marks a target non-inlinable when it patches it, but cannot reach callers already compiled with an inlined copy, so a patch installed after its hot callers tier up can silently miss them. The load-time hooks (solver, menu, camera, display, `UiPixelCulling`) install in `OnFullyLoaded` before callers warm up. The **lazy** ones (`always_render` 116/110 B, `always_render_iva` ctor 77 B, `thug_life` 112 B, stickers 336 B, paint 215/249/440 B) install mid-session, and `RenderMainPass`/`ResolveAttachments` are also called from the display transpiler's `RenderGame` replacement, compiled at load. | New `Game/Ksa/InlineGuard.cs`: one empty prefix per lazily patched target under `Harmony("gatos.inline_guard")`, installed first in `OnFullyLoaded` (before `InstallDisplayHook`) and removed at unload. Every feature keeps its own lazy install/remove; every unpatch in gatOS is already id- or patch-scoped, so the guard survives them. |
| **Trail self-shadow specialization (5555–5602 window)** | `CreateFrameResources` now writes specialization constant 6 = `SelfShadowStepCount > 0` (`VolumetricTrailRenderer.cs:874`) and `RaymarchVolumetricTrail.comp:68` zeroes `lightStepCount` when it is 0; the stock editor rebuilds on a zero crossing (`:1260-1262`, `RebuildFrameResources()` at `:558`). Without a rebuild, a write of N > 0 after the pipeline was built at 0 — including `reset` — reads back N but draws no self-shadowing. | `TrailActuator` calls the new reflection handle `FxReflect.RebuildTrail` (private `RebuildFrameResources()`, latch `fx.trail_rebuild`) only when the value crosses zero, on both the write and the pristine-restore paths. It does `Device.WaitIdle()`, so it costs a one-frame hitch. A missing method latches degraded; the field write still lands. |

### Inherited behavior, no adapter change required

- **TNM control frame (flight computer):** while thrusting (`Tvcs.ThrustCurrent > 0`, or an auto burn
  / ±Δv track with thrust available) `Ctrl2Asmb` is now `Tnm2Asmb` — the helm frame rotated so +X lies
  along the trimmed net thrust (`FlightComputer.cs:528-530,1433-1516`). Attitude tracks,
  `attitude_target`, `ctl/rotate` axes and burns aim the net-thrust axis; coasting is unchanged;
  navball/attitude readback stays in the helm frame. Per-gimbal TVC moved to `TvcAllocation.Solve`.
- **Auto-burn and a dry stage:** when the active stage runs dry and a later stage exists, the burn is
  left pending (`AutoBurnStageRanDry`, BurnMode → Manual, warp → 1×) instead of `EndAutoBurn()`;
  the exhaustion stop is skipped on the first control step after load (`:615-619,676-682`).
  `IgnitionTime` honours the new `BurnTarget.PlannedIgnition`, which gatOS leaves null.
- **Sim-step growth cap:** `ApplyVehicleSolvers` sets `_maxStepSimSeconds` (2× the last step,
  solver-cost limited) and `GetJobSimStep` clamps to it (`Universe.cs:1914-1944,2612-2628`). After a
  large warp jump `time/warp` (requested) and `time/sim_dt` (achieved) diverge for ~15–20 frames;
  the camera `time` channel lags on steep ramps. The weld driver's second `GetJobSimStep` call is
  idempotent.
- **Save loading (5632/5633):** vehicles with removed/changed parts are skipped (absent from
  `vessels/`), their crew returned; `Camera.DeserializeSave` then follows the first vehicle or the
  home body and may change `Program.ControlledVehicle`.
- **Staging (5604):** inserted sequences are pre-activated, so `navball/deltav` is the active stage's
  Δv after a load (it pointed at the next sequence before). **Tanks (5631):** auto-assigned tanks of
  a launched saved vessel start full.
- **Solar tracking (5611):** `SolarTrackingExtension.CurrentAngle` is wrapped to one turn, so
  keyframe tracking panels finish retracting through `animations/<n>`. The separate `SolarTracker`
  module behind `solar/<n>/tracker_angle` is not wrapped and still accumulates.
- **Interior render gate:** `viewport.Mode == CameraMode.IVA` became `viewport.RendersInterior()`
  (IVA or `ViewportStateFlags.InsideVehicle`, `ViewportEx.cs:88-95`). `always_render_iva` still works.
- **Bodies (5621):** Neptune now loads from the shared body library with identical parameters; ids,
  order and parents in both Sol systems are unchanged. The non-default dense system gained
  interstellar stars/barycenters. Default-Sol anchor count is still 179.
- **Ground clutter multi-viewport (5629):** instance data compacted and per-viewport, block renamed
  `GroundClutterMaterialBuffer`; materials still bake `TextureReference.BindlessHandle` and shaders
  still sample `globalTextures[...]`, so the clutter-texture bridge is unaffected; clutter still
  writes the scene depth stickers test against. A new `RadiationBeltPass` runs after `GridPass`
  (after the sticker postfix).
- **Misc:** kitten boarding goes through `Universe.DestroyVehicle(…, Boarded)` (5607); a departing
  vehicle's particle emitters are handed to the parent body (`Vehicle.HandOffEmitters`), so a FaceFx
  burst can outlive its kitten; `ExplosionVolumeSystem.cs` deleted (now `ExplosionVolumeManager`,
  no gatOS field touches it).
- **New, not exposed (coverage gaps):** radiation (5623 — `Radiation.ComputeDoseRate`, magnetospheres
  on six planets, star `SpaceWeather`, `CelestialSystem.CosmicRays`; display-only, no stored dose),
  the active control frame (`ActiveControlFrame`/`Tnm2Asmb`), finite-burn planner state,
  `VolumetricTrailRenderer.TrailEmissionIntensity`.

### Compiler-blind and render verification

- **Metadata survey** (System.Reflection.Metadata, exact signature comparison incl. base-type walk)
  of the rebuilt mod against the shipped 5638 DLLs: **480/480 external game TypeRefs and 1102/1102
  MemberRefs** resolve across 18 game assemblies.
- **Reflection/Harmony checklist** via `MetadataLoadContext`: all 31 lookups (manual input fields,
  FX handles, cloud/terrain private fields, EVA `_renderable → _characterAvatar → Core.Scale`,
  `GpuMaterialSystem.AssetMap`, camera protected setters, paint batch fields, every patch target)
  resolve with **identical** types/signatures in 5554 and 5638.
- **Display transpiler** re-verified on the shipped (optimised) IL, not the decomp: the tail is still
  `ldloc.1; call VkDeviceExtensions::End<CommandBuffer>(!!0); ret`, preceded by
  `GpuProfiler::EndFrame` and `OnRenderGameSwapchainGrab`; `RenderGame` is 4104 B with 11 EH regions.
- **Paint transform** run (real `PaintShaderTransform.TryInject`) on 5554 and 5638
  `MeshIndirect.frag`/`MeshIndirectRaytraced.frag` in all three blend modes; all 16 outputs compile
  with `glslc --target-env=vulkan1.3` against each tree's headers. 5638 adds only `SpecularAA.glsl`
  and a roughness line after the `sampledColor` anchor; `inStateFlags` still location 4.
- **Sticker GLSL** extracted from `StickerDecalRenderer.cs` compiles against 5638 headers (the
  `Global.glsl` struct growth is absorbed by runtime compilation). `SceneDepthTest.glsl` is
  GridPass's old `HiddenByScene` moved to a shared include, same semantics.
- `thug_life`: `UnlitMesh.{vert,frag}` and shared includes have no diff; `SuperMeshRenderSystem`
  edits are fluent vertex-input rewrites. Terrain UBO rings, cloud specialization constants (15),
  `MaxFramesInFlight` (2) and `ColorFormat` (R16G16B16A16SFloat) unchanged.
- **Ecosystem note (not fixed here):** the vendored `vendor/purrTTY/*.dll` and every `../purrtty`
  project still reference `Brutal.Core.Logging`; purrTTY must be rebuilt for 5638 on its own.

### Validation and remaining work

Full solution build: **0 warnings / 0 errors**. Full suite: **1648 passed / 12 VM-gated skips /
0 failures**; `python3 tools/check-dist-tests.py` passes. The audit scripts (metadata survey,
reflection checklist, IL dumps, paint/sticker shader runs) lived in the session scratchpad and are not
shipped. Use [the 5638 live checklist](../docs/VALIDATION.md#ksa-5638-upgrade) before declaring
flight/render behavior validated.


## 5482 → 5554 upgrade pass (2026-10-11) {#5554-pass}

CURRENT is `2026.10.10.5554`, assemblies commit `935a32b` (also remote `main`/HEAD,
verified with `git ls-remote`). PREVIOUS is audited `2026.9.22.5482`, commit `a2f724f`,
extracted with `git archive` into a temporary complete comparison tree. The sibling `_prev`
checkout contains 5438 and was **not** used as the baseline. Both comparison trees have
`version.json`, DLLs, decompiled sources and Content. The CURRENT artifact reports a date of
2026-10-07 despite its 2026.10.10 build identifier; this report preserves both as supplied.

The intermediate `47703f3` drop (`2026.10.7.5541`, `fromRevision=5482`) and current drop
(`fromRevision=5541`) chain without a missing drop: **70 logged revisions**, 5483–5540 and
5542–5553. Revisions 5541/5554 are build endpoints, not omitted gameplay entries. Discovery used
both logs and the complete `git diff a2f724f 935a32b -- current/decomp current/Content`:
**440 changed files: 282 decomp and 158 Content**. No game-free subsystem was widened into a
KSA dependency. New celestial rows use the existing snapshot schema and all transport projections.

### Confirmed changes and resolutions

| Finding | Evidence / effect | Resolution |
|---|---|---|
| Terrain roughness field and representation | `PlanetRenderer.PlanetUbo.TanMeanSlopeRoughnessRadians` was removed. Current `TanMeanSlopeRoughness` stores tan(angle); the stock editor now reads `atan` and writes `tan` (`PlanetRenderer.cs:2272–2275`). The old editor treated the initialized tangent as radians. | `TerrainActuator` binds the new field, uses tan/atan around the published degree value, and mirrors that field across frames. All four old field references are gone; a rename alone would have kept incorrect units. |
| Sticker global descriptors (rev 5530) | `GlobalShaderBindings.DescriptorSet`/`DynamicOffset(int)` disappeared. The new `DescriptorSet(int)` selects an ordinary UBO set for viewport **and current resource frame**; constants moved into binding 1. | Bind `DescriptorSet(MainViewport.ShaderSlot)` with **zero dynamic offsets**, matching current `GridPass`. Shader sampler comes from `globalConstants.clampSamplerHandle`, not assumed slot 0. Set order remains global=0, depth=1, bindless=2. |
| Bindless texture binary signatures | `AddTexture(VkImageView)` and `SetTexture(int,VkImageView)` gained an optional `VkImageLayout`. Old already-built mod MemberRefs no longer bind even though a source rebuild can fill the default. | Clutter override/restore and sticker uploads now explicitly pass `ShaderReadOnlyOptimal`, as KSA does for color textures. Rebuild is required; no new upload surface or bindless slot ownership change. |
| Multiple stars / barycenters (revs 5493/5515) | `CelestialSystem.All` now includes `FixedStar`, `OrbitingStar` and `Barycenter`. The old reader retained only `Celestial` plus one `Universe.WorldSun`, losing the other stars and the Alpha Centauri root. `Universe.WorldSun` now selects the nearest camera star. | `BodyReader` enumerates every body type, retains orbit/parent links for orbiting stars, adds barycenter snapshots, filters runtime vessels out of cached children, and caches stable `CelestialSystem.GetWorldSun()` for the existing primary-star-named system summary. New anchor: `FromBarycenter`. |
| Camera body resolution | `CameraTargets` accepted only `Celestial`, so stars/barycenters in the catalog could not be follow/aim/Cartesian targets; the fallback up axis was the vessel's −Z. | Accept `IParentBody` astronomicals and report `body:<id>` on read-back; body north is +Z. Keep Celestial-only geo/ENU/LVLH helpers; `camera.geo` explicitly returns EOPNOTSUPP for stars/barycenters before changing the pose. |
| Plume-trail meaning (rev 5509) | `ExpansionTimeSeconds` and the stock `expansionTime` control survive, but `PlumeTimingProfile` now derives radius from exhaust entrainment; that setting delays lifetime fading for group-owned segments. | Preserve path/range and binding, correct `FxCatalog` help, anchor, SPEC and public reference. |

### Inherited behavior, no adapter change required

- **Manual throttle (5497):** requested `ctl/throttle` remains the manual input; the FC caps the
  applied engine command using `SolveGLoadThrottleCap` (90% of `MaxGLoad`). Read engine throttle
  for application, not proof from command acceptance. Auto burns already had this cap.
- **Burns and control (5484, 5506, 5532, 5536, 5540, 5548–5552):** corrected post-periapsis timing,
  persistence and warp-to-ignition margins; active-engine fuel exhaustion ends an auto burn;
  completion/exhaustion returns warp to 1× and advances the plan. TVC becomes LQI with adaptive
  intervals. The impulsive UT + CCI Δv input and Solver phase remain valid.
- **Star systems (5493–5515, 5531):** lighting/solar tracking follow the nearest star, encounters and
  flight plans can cross stellar systems, companion orbits use authored central/two-body masses,
  and on-rails SoI transfer was fixed. Existing ECL/CCI/CCE conventions remain unchanged.
- **High warp (5538/5539):** the final ladder includes 1/5/10/50/100 years per second and long-step
  DOP853 integration. The intermediate special interstellar warp/RCS toggle was removed at 5516;
  do not document that transient behavior as current. The sampler discovers the final ladder.
- **New modules/content (5488, 5523/5524, 5537, 5542/5544):** ThermalCore, AntimatterRamCore and
  MagneticScoop arrive with interstellar parts; existing EngineController/Tank telemetry still
  reports ordinary engine/tank state. Scoop-specific collection telemetry and magnetic-trap capability are not exposed. Ordinary
  tanks now reject substances requiring magnetic containment (`Tank.CanHold`); the trap tank accepts
  them. Staging's resource fold widened from Combustor to PlumbedCore for thermal cores. New
  collider models and the propellant-usage thruster-cache fix are inherited. No unit rename in
  the existing module rows was found.
- **Terrain multiview (5534):** camera-dependent anchors moved out of `MeshUbo` to
  `PlanetViewportData.MeshViewportUbo`. The two reflected per-body mapped rings and public strides
  still index correctly; field-wise mirroring remains valid and leaves view-local state alone.
- **Trail rendering (5505/5509/5521/5553):** cache/entrainment/lighting changes affect appearance;
  the exposed renderer fields remain valid. `GameAudio.cs` is unchanged. Brutal concurrency gained
  profiling; the decompiled `Brutal.Numerics` tree is unchanged (the DLL was rebuilt), so no
  implementation drift in the existing vector/quaternion conventions was found.

### Compiler-blind and render verification

The metadata survey compares exact field types and method return/parameter types against the
shipping DLLs, rather than trusting decomp names. A saved baseline mod exposes five incompatible
MemberRefs in 5554 (the terrain field, two global-descriptor members, two bindless methods). The
rebuilt mod resolves **479/479 external game TypeRefs and 1102/1102 MemberRefs** (1047 direct
TypeRef owners plus 55 generic TypeSpec owners), across 18 referenced game assemblies including
Bepu and ImGui. Thirty-seven referenced type shapes changed; both Bepu DLLs are byte-identical.
The explicit reflection/Harmony checklist resolves **37/37** signatures in both builds, including
the manual input struct, light-template access, FX handles, camera protected setters, EVA scale,
paint batch fields and permanent/dynamic patch targets. This is metadata verification, not proof
that live objects exist or Harmony installation ran.

- `PartTreeRenderData` and its cached paint writers, `PartModel`/dynamic module types, material data,
  EVA/avatar chain, `RenderTarget`, `BarrierBatch` and `ImageBarrierInfo` are unchanged. Paint shader
  transform markers still exist in both raster and raytraced sources.
- `RenderMainPass(IViewport,CommandBuffer)` is still unique (`SuperMeshRenderSystem.cs:388`) and
  called inside the game's render scope. UnlitMesh shader sources/keys and reverse-Z setup hold.
- Stickers still hook full main resolve (`Program.cs:4932`); color-only resolve (`:4904`) is skipped.
  `/sim/display` still sees `ColorImage` in `SampledReadVfc` (`:4945`) before the final command-buffer
  `End()` (`:4954`). UI-mask suppression still reaches its one consumer.
- `Vehicle.GetWorldMatrix`/`UpdateRenderData` override semantics and the IVA render gate remain
  unchanged. Solver drain and `VehicleSolver.Wait()` still bracket the required mutable state.
- The **actual embedded sticker GLSL** was extracted, compiled by `glslc` against 5554's shipped
  headers and validated with `spirv-val`, both stages passing. Disassembly confirms global UBO
  set 0/binding 0, constants set 0/binding 1, depth set 1/binding 0, textures/samplers set 2.

### Validation and remaining work

Full solution build: **0 warnings / 0 errors**. Full suite: **1648 passed / 12 VM-gated skips /
0 failures**. Test execution requires localhost socket access outside the filesystem sandbox.
The terrain seam harness passed **22/22 assertions** by invoking the real internal
`TerrainActuator.Write`/`Read` with allocated mapped-memory rings and uninitialized engine objects:
0°, 30°, 45°, 89°, 90° tangent storage/read-back, frame-1 mirroring and untouched unrelated field
sentinels. This arm64 host cannot load the original x64-marked KSA assembly directly, so the harness
used a **temporary copy with only the COFF Machine field changed to ARM64** (the same method as the
5482 pass); IL and dependencies were unchanged, and no shipping DLL was edited. This exercises the
adapter and memory layout, not a live renderer or game initialization. Shader compilation and metadata
checks are GPU-free, not an in-game rendering pass. `pnpm --dir site build` passed (123 pages).

A second isolated real-IL harness exercised `BodyReader.Sample` and
`CameraTargets.TryResolve`/`Describe` with fixed Sol, an independent Alpha Centauri barycenter and
an orbiting companion, while `Universe.WorldSun` named the companion and the barycenter's children
included a vehicle. It verified complete body output, parent/orbit links, vessel filtering, stable
primary-star summary, and canonical star/barycenter camera refs. It also called the real
`CameraActuator.Execute(camera.geo)` for fixed star, orbiting star and barycenter: all returned
Unsupported without mutating pose overrides. **10 scenario checks passed.** The committed MCP presenter test
also verifies the existing summary/detail schemas carry this hierarchy without filtering new classes.
Temporary audit artifacts are under `/private/tmp/gatos-upgrade-5554/` (`binary-audit`,
`terrain-seam`, `body-harness`); they are test fixtures, not shipped game payloads.

Use [the 5554 live checklist](../docs/VALIDATION.md#ksa-5554-upgrade) before declaring flight/render
validation complete. [Follow-ups](../plans/KSA_5554_FOLLOWUPS.md) distinguish those live checks from
optional new-module telemetry and interstellar camera precision work. No game or sibling mod was
launched, no release was published, and the developer build deployed only into a temporary folder.

---

## 5438 → 5482 upgrade pass (2026-09-25) {#5482-pass}

CURRENT is `2026.9.22.5482` (`version.json` artifact date 2026-09-24; `../ksa-game-assemblies`, commit
`a2f724f`); PREVIOUS is `2026.9.10.5438` (`../ksa-game-assemblies_prev`, commit `93eb864`). Both are
complete side-by-side trees (DLLs, decomp, Content). `fromRevision=5438` matches the audited baseline, so
all 43 logged revisions 5439–5481 were reviewed with no gap. Discovery was the changelog plus the full
tree diff inside the assemblies repo (`git diff 93eb864 a2f724f -- current/decomp current/Content`):
**227 files, +12 841/−4 351**. Every `Brutal*`/`Planet*` DLL was rebuilt but their decomp is
**unchanged** (only `KSA.dll` sources moved, `RenderCore.*` namespaces included), and `BepuPhysics`/
`BepuUtilities` are byte-identical. 35 of the 112 decomp files named by `[KsaAnchor].SourceFile` changed.
The date here is the local audit date. Changes remain uncommitted.

### Confirmed incompatibilities and fixes

| Finding / revisions | PREVIOUS evidence | CURRENT evidence | gatOS resolution |
|---|---|---|---|
| **Part paint seam (5456)** — compile break **and** a compiler-invisible break behind it | `PartTree.UpdateRenderData` (`PartTree.cs:942,948`) called `PartModelModule.UpdateRenderData` (`PartModelModule.cs:88`) / `PartModelDynamicModule.UpdateRenderData` (`PartModelDynamicModule.cs:56`), which built each instance and called `PartModel{,Dynamic}.AddInstance` (`:158,164` / `:130,136`) | Both module methods **deleted**. `PartTree.UpdateRenderData` (`PartTree.cs:1158-1171`) → `PartTreeRenderData.EnsureBuilt`/`Compose`/`ComposeDynamic`/`ComposeGlass`. State bits are **cached** per pooled batch slot, written only by private `WriteState` (`PartTreeRenderData.cs:1210-1256`) / `WriteDynamicState` (`:1088-1136`) on membership/transform/state invalidation. The rasterized static `Compose` branch writes `ViewportData.InstanceList` directly (`:1298-1316`) — `AddInstance` is reached only on the raytraced-IVA branch | `PartPaintPatches` postfixes both private writers and ORs the paint bits into `Batch`/`DynamicBatch.StateBitFlags[slot]` (`FieldRef`, private nested types bound as `object`). `PaintManager.SyncPartStates` calls the public `vehicle.Parts.RenderData.InvalidateStates()` on every loaded tree when the published rule snapshot reference or the Part→vessel index hash changes; arm/disarm invalidate too; `FaultRender` disarms on a postfix throw (unpatch deferred to the next tick). The scoped-Part prefixes, finalizers and `AddInstance` prefixes are deleted. **Rebinding the old seam alone would have armed paint that painted nothing.** |
| **IVA editor fallback (5456)**, compiler-invisible | Editor-only postfix on private `PartModel.AddInstance(PerInstanceData,PerInstanceDent,IViewport,int)` (`PartModel.cs:470`) | Same private method, but unreachable on the rasterized path; the gate `(!Template.Internal \|\| viewport.Mode == CameraMode.IVA)` is re-read per batch per frame in `Compose` (`PartTreeRenderData.cs:1300`); `RebuildAll` (`:708-753`) batches every `PartModelModule`, internals included | Postfix removed. The template flip + ctor postfix alone cover flight and editor trees (both go through `PartTree.UpdateRenderData`). |
| **`orbit/apoapsis` on escape trajectories** — pre-existing, surfaced by rev 5439 | State-vector build stores `apoapsis = a·(1+e)` (`Orbit.cs:1633`): finite and large-negative for `a < 0`; the Universe Manifest printed it (`UniverseManifest.cs:418`) | Same formula (`Orbit.cs:1637`); rev 5439 gates the manifest on `Orbit.IsBound()` (`UniverseManifest.cs:468`) and adds `ApoapsisAltitude`/`PeriapsisAltitude` (`:1182-1184`, plain `radius − MeanRadius`) | New game-free `Sanitize.ApoapsisToAltitude(radius, meanRadius, isBound)` (+ `SanitizeTests`); `VesselReader.CoreOrbit`/`FullOrbit` and `BodyReader` pass `o.IsBound()`. `orbit/apoapsis` and `bodies/<id>/orbit/apoapsis` now read **0** when unbound, matching `time_to_ap`. SPEC updated. |
| **`engine.min_throttle` staleness** — pre-existing; rev 5464 made the fix a public call | `PartTree.EngineThrottleMin` was a plain field recomputed only by the eager derived-data pass (`PartTree.cs:81,786-793`) | Lazy getter `EnsureDerived(DerivedData.RocketControls)` (`PartTree.cs:176-183`) over `RecomputeRocketControls` (`:993-1017`); `Vehicle.GetMinThrottle()` (`Vehicle.cs:1264`) feeds the manual-throttle clamp in `PrepareWorker` (`:2411`); public `MarkDerivedDirty` (`:480`) | `EngineActuator.SetMinThrottle` now calls `vehicle.Parts.MarkDerivedDirty(DerivedData.RocketControls)`; KSA flushes it in `PrepareFrame` (`Program.cs:2209`) before the next solve. |

The initial single-project build reported **four** `CS0117` errors, all `PartPaintPatches.cs:24-30`
(`nameof` on the deleted module methods). They are method-body errors, so no declaration-phase error
was masking others; the list was complete. The runtime half of the paint break is invisible to the
compiler and was found by reading `PartTreeRenderData`.

### Automated validation

- Full `gatos.slnx` build against the CURRENT DLL directory: **0 warnings, 0 errors** (the game-free
  projects built clean before the fix too — no KSA type leaks across the seam). Deploy redirected to a
  scratch `GATOS_DIST_DIR`, leaving the installed game untouched.
- Full suite: **1647 passed, 12 skipped, 0 failed** across all ten test projects (one new
  `SanitizeTests.ApoapsisToAltitude_ZeroesUnboundOrbits`). `GATOS_IT` was not enabled; VM-dependent
  integration tests keep their normal skips.
- Binary member-surface survey (`MetadataLoadContext`, a 5438-built `gatOS.GameMod.dll` against both DLL
  sets): **482/482 game TypeRefs and 1081/1081 MemberRefs resolve in both builds; 37 referenced types
  changed shape** (bucket-system/pass-handle churn on `SuperMeshRenderSystem` and the renderables, the
  `PartTree` lazy-derived surface, `PartModel{,Dynamic}Module.UpdateRenderData` removed, `Orbit` apsis
  altitudes, `JobSystems.ConcurrentWorkers` → `NearestOrbitAndPerformanceWorker`, `GameSettings`
  bindings/explosions/frame queue, `PhysicsEnvironment` signatures, `Generator`/`SolarPanel`/
  `PowerConsumer.PowerManager` field → property). The deleted methods were reached only via `nameof`, so
  they appear as compile errors rather than MemberRef misses.
- **Runtime seam test (new technique).** The shipped `KSA.dll` is IL-only (no ReadyToRun header) but
  x64-flagged, and this host is ARM64 with no x64 runtime. An IL-identical scratch copy with only the COFF
  `Machine` field set to ARM64 was loaded under .NET 10 (macOS ARM64) with Harmony 2.4.2; gatOS's own
  `PartPaintPatches.Resolve` and `PaintManager.ApplyPatches`/`SyncPartStates`/`RemovePatches` were driven
  against KSA's **real** `WriteState`/`WriteDynamicState` on uninitialized `Part`/module objects:
  **18/18 checks passed** — all three targets resolve; the `object`-typed private-nested-type parameters
  bind; paint bits land in the cached slot with stock bits (`Selected`) preserved; the dynamic writer
  paints; an unindexed part stays stock; change detection is idle without a change and re-syncs after a
  rule publish; unpatch restores stock output; re-arm works; a throwing lookup is swallowed, disarms
  paint (`Degraded`) and defers the unpatch. `WriteState`/`WriteDynamicState` are 255/304 bytes of IL with
  no `AggressiveInlining`, far over the JIT inline budget, so the postfix cannot be bypassed by a
  pre-inlined caller.
- **Patch-install smoke test (same harness).** Every Harmony site gatOS installs was patched onto the
  **real** 5482 target with gatOS's **real** patch method through its own install/remove entry points, then
  unpatched: **12/12 PASS** — thug_life `RenderMainPass(IViewport,CommandBuffer)` (by-name `commandBuffer`
  binding), the `/sim/display` `RenderGame(AcquiredFrame,double)` transpiler + `UiPixelCulling` prefix,
  the sticker `RenderTarget.ResolveAttachments(CommandBuffer,bool)` postfix, both `VesselForceRender`
  prefixes, the IVA `PartModel(Template)` ctor postfix (also via `SetEnabled`), the camera
  `GameViewport.OnFrame(double)` prefix/postfix, the `Universe.ExecuteNextVehicleSolvers(double,SimStep)`
  solver-drain prefix (`Priority.First`), the `Program.DrawProgramMenusHook` menu postfix, and the paint
  trio. A negative control (a postfix with an unbound parameter name) was rejected at patch time, so
  "installed" proves every named parameter binds. The display transpiler ran over the real `RenderGame`
  IL (1448 instructions): its filter matched exactly one `Brutal.VulkanApi` `End(1)` (index 1445, after
  `GpuProfiler.EndFrame`, followed only by `nop; ret`), inserted 3 instructions and logged no warning.
  Every name-based reflection lookup (FxReflect's 11, `_manualControlInputs`/`EngineThrottle`/
  `ThrusterCommandFlags`, the `ViewportSeam` protected setters, the EVA `_renderable → _characterAvatar →
  Core.Scale` chain, the five paint `MaterialIndices` slots, `GpuMaterialSystem.AssetMap`, and both
  `StateBitFlags` fields) resolved with the expected member type. The seam test re-ran 18/18 against the
  final build. This proves resolution and patch construction against the shipped IL — not live draw
  correctness, which stays in `docs/VALIDATION.md`.
- Brutal/Planet decomp unchanged, so no numerics probe was re-run; the 5438 probe stands.

### Full coupling audit

- **Read surface:** no binding relocated. Encounter sampling interval changed (population drift);
  lazy derived data can leave `engines/<n>/{thrust_vac,isp}` / `srb/<n>/stack_valid` one frame stale after
  a structural change; environment uses closest-parent-relative positions (rev 5451) and a 0.25 m terrain
  radius cache (rev 5460); module/state access, `NavBallData`, `FlightComputer`, `Encounter`,
  `PatchedConic`, `Celestial`, `StellarBody`, atmosphere/ocean references and every module state struct
  are byte-identical. [Read findings](ksa-read-surface.md#5482-findings).
- **Write surface / solver:** `Universe.ExecuteNextVehicleSolvers(double, SimStep)` unchanged (`:2034`);
  `PartTree.FlushDirtyDerived`/`FlushDirtyResourceManagers` now run immediately before it
  (`Program.cs:2209-2211`) and bubble eviction moved to the worker (rev 5476); the prefix still precedes
  `PrepareVehicleWorkers` → `FlightComputer.CopyFrom`, so no action changes phase. Bubble islands
  (rev 5452) are solved inside the one `VehicleSolver` job, so the weld/IVA `Wait()` still joins all work.
  `Vehicle.Teleport`, `ClearHeldPlayerInput`, `SetEnum`, `_manualControlInputs`, staging
  (`ActivateNextSequence`) and docking are unchanged; `debug/refill_fuel` inherits rev 5478's
  `OnContentsReplaced` fix. [Write findings](ksa-write-surface.md#5482-findings).
- **Rendering:** rev 5474 rebuilt the super-mesh buckets (`MeshPassBucketSystem`, `PassId`, `ViewHandle`;
  `MeshBucketSystem`/`ShadowBucketSystem` deleted). `thug_life`'s target became
  `RenderMainPass(IViewport, CommandBuffer)` (`:364`) — still one overload, and the postfix binds
  `commandBuffer` by name, so no code change. `RenderTarget.cs`, `UnlitMesh.*`, `Common/{Shared,Camera,
  TextureSet,Global}.glsl`, `GridPass`, `GlobalShaderBindings`, `BindlessTextureLibrary`, `BarrierBatch`,
  `GameViewport`/`ViewportBase`/`ViewportRegistry` are unchanged. The display transpiler's tail and
  `UiPixelCulling` hold; rev 5443 present-wait pacing keeps `MaxFramesInFlight = 2`.
  `Vehicle.UpdateRenderData` now calls `IsLargeEnoughToRender(Camera)`, which the `always_render` prefix
  bypasses. [Render refs](#render-refs), [runtime findings](ksa-runtime-coupling.md#5482-findings).
- **Paint:** `MeshIndirect.frag` unchanged; `MeshIndirectRaytraced.frag` changed only its BRDF lookup
  (rev 5472, also `ModelPbr`/`Fur`/`Lighting.glsl`); both transform anchors (`inStateFlags`,
  `vec3 sampledColor`) are present (`:30,114` / `:20,156`), and stock still uses only bits 0–10
  (`PartTreeRenderData.StateBit`). EVA material-clone chains are unchanged. Painted specular may shift
  slightly with the BRDF fix.
- **Reflection:** all 11 `FxReflect` names, `_manualControlInputs` + struct fields, the `KittenEva` scale
  and EVA paint chains and the `ViewportSeam` protected setters resolve. Four new compiler-blind bindings
  (the two private writers + two nested `StateBitFlags` fields); the IVA `AddInstance` postfix is retired.
  [Reflection accessors](ksa-runtime-coupling.md#reflection-accessors).
- **Clutter/clouds/terrain:** displaced clutter (rev 5447) reuses the same pipelines and material bindless
  handles, so the slot re-point still covers it; the cloud renderer is now built when clouds, trails **or**
  explosions are on (rev 5446); distant spheres copy terrain height min/max at construction (rev 5457).

### Inherited behavior and documentation corrections

- **Content (rev 5475, `Content/Core/CoreFairingAGameData.xml`):** `NoseconeC/E/F/G/H` and the two
  interstage bridges gained `<Tank>` (some the new `ConicalTank` template); `InterstageBridge2W1WB`/
  `3W2WB` **lost `<Decoupler>`** (joints → `BulkFluid`, `Part.IsHollow` false). `tanks/<n>` and
  `decouplers/<n>` ordinals shift on craft using them, `ctl/stage` no longer separates at those adapters,
  and `debug/refill_fuel` fills the new tanks. `ExplosionAssets.xml` retunes fireball/smoke lifetimes
  (rev 5454, `MAX_VOLUMES` 64 → 2048); ground-clutter XML adds displacement data but no texture path,
  ecotype name or material slot moved. No body, orbit, atmosphere or electrical (`W=`/`J=`) XML changed.
- **Physics:** revs 5455/5479 let more lone vessels go on rails; simulated loose clutter
  (`AnyLooseClutterBodies`, rev 5447) forces full physics, which can slow warp/teleport/welds nearby;
  rev 5471 wakes vessels resting on a recovered/destroyed one and hands the camera to the heaviest bubble
  neighbour (an owned gatOS camera follows its own anchor and is not moved).
- **FX:** `/sim/debug/clouds` writes with clouds off but trails/explosions on no longer latch
  `fx.cloud_renderer` degraded; plume-trail global knobs reach explosions and airless bodies; terrain
  `min_height`/`max_height` edits reach distant spheres only on rebuild.
- **Stickers:** a geodetic sticker on a rock that is later displaced stays put; `Part.RayCastEgo` gained a
  bounding-sphere early-out (`Part.cs:2541-2549`) that `spray` picking now relies on.

Live render, paint, IVA-editor, refuel, decoupler and warp checks remain pending in
[`docs/VALIDATION.md`](../docs/VALIDATION.md#ksa-5482-upgrade). This pass does not claim a live flight.

## 5402 → 5438 upgrade pass (2026-09-14) {#5438-pass}

CURRENT is `2026.9.10.5438` (`version.json` artifact date 2026-09-15); PREVIOUS is
`2026.9.7.5402`. Both complete side-by-side trees include DLLs, decomp and Content.
`fromRevision=5402` matches the audited baseline: all 35 logged revisions 5403–5437 were reviewed.
The date here is the local audit date, not the upstream artifact date. Changes remain uncommitted.

### Confirmed incompatibilities and fixes

| Finding / revisions | PREVIOUS evidence | CURRENT evidence | gatOS resolution |
|---|---|---|---|
| Particle gravity model (5407) | `KSA.Rendering.Particles/ParticleEmitterReference.cs:100,208`: `GravityStrength` | `ParticleEmitterReference.cs:103,106,228`; `ParticleEmitter.cs:474–481`: `Density`, `Drag`, buoyancy recomputed from atmosphere | `FaceFxManager`: four density profiles calibrated at 1.225 kg/m³, zero authored drag. Below 100 Pa particles receive full local gravity. SPEC and public docs describe the changed motion. |
| Exhaust propagation (5421/5436) | `VolumetricExhaustInstance.UpdateModifiers`; `RocketNozzle.RecomputeGasVisibilityDensity` | `KSA/RocketNozzle.cs:190–205` and editor `VolumetricExhaustRenderer.cs:2697–2721`: `OnSettingsChanged` + `RecomputeVolumetricExhaustLimits` | `PlumeActuator` follows the new editor loop. Delete obsolete `FxReflect.PlumeModifierArgs` and its private-field caches; `_debugThrottle` was removed. No exposed plume leaf retired. |
| Vulkan index enum (5419) | `Brutal.VulkanApi/VkIndexType.cs`: `Uint16 = 0` | `UInt16 = 0` | Rebind thug-life and sticker index draws; ushort index buffers unchanged. |
| Paint and IVA hooks (5404/5406), **compiler-invisible** | One `PartModel.AddInstance` (`:408`) and `PartModelDynamic.AddInstance` (`:412`) | Three overloads each (`:459,465,470` / `:463,469,474`); dented module draws call new public overload | Exact private shared `(PerInstanceData, PerInstanceDent, IViewport, int)` hooks handle both public paths once. IVA appends the supplied dent descriptor alongside the instance and checks the actual viewport's mode. |
| Sticker resolve (5407/5408 render changes), **compiler-invisible** | `RenderTarget.ResolveAttachments(CommandBuffer)` at `:315`; one main resolve | `(CommandBuffer, bool inResolveDepth=true)`; `Program.cs:4737` color-only resolve, `:4765` full resolve | Bind exact signature; skip `false` so stickers draw once with current scene depth. Keep editor/main-viewport exclusions. |

The initial single-process GameMod build reported **eight errors**: four removed gravity fields,
two exhaust members, and two enum uses. The two hook families above require source/binary review;
a green compiler alone would not catch them. Final automated results are recorded below.

### Automated validation

- Full `gatos.slnx` build against the explicit CURRENT DLL directory: **0 warnings, 0 errors**.
  Build output deployed to `/tmp/gatos-5438-upgrade-dist/gatOS`, leaving the installed game untouched.
- Full suite: **1646 passed, 12 skipped, 0 failed**, all ten test projects. `GATOS_IT` was not enabled;
  VM-dependent integration tests retain their normal skips. VSTest/transport sockets needed a run
  outside the filesystem/network sandbox. No test was skipped to hide a failure.
- Public documentation site: **123 pages built** with `pnpm build`; changed existing routes verified.
- Shipping-DLL metadata survey of the rebuilt `gatOS.GameMod.dll`: **482/482 referenced game
  types resolve in CURRENT**; 481 exist in PREVIOUS, with `KSA.Deformation.PerInstanceDent` the
  expected new type. **69 shared types changed member shape**; 412 were unchanged. No metadata
  catalog-load error occurred. The source inventory resolves 32 explicit game reflection/target
  lookups with no missing or ambiguous match; 10 other lookups target gatOS's own callbacks, and
  18 runtime-typed reflection sites require the separately audited object chains. Exact shipping
  signatures confirm both private dent-aware overloads, the bool resolve flag, protected camera
  setters, solver/menu targets and the new exhaust refresh call. This is a type/member-shape
  survey, not a full IL linker or a claim that live reflection objects were exercised.
- Temporary old/current `Brutal.Core.Numerics` runtime probe: **62 assertions and 64 observations
  per assembly, all passed; 64 cross-version comparisons, zero meaningful differences** at double
  tolerance 1e-12 and float tolerance 1e-5. Tested axis/non-axis rotations, noncommuting concatenation,
  matrix/quaternion agreement, normalization, pack/unpack and scalar-field layouts. Runtime was
  .NET 10.0.0 on macOS ARM64; this does not execute Windows/Linux x64 SIMD paths.
- `git diff --check`: clean. No commit created.

### Full coupling audit

- Read/write: all readers, control/debug actuators, sampler/catalog, body assets, welds, IVA forcing,
  solver drain and menu target checked. No command phase or authority-gate change is needed.
- Rendering: `SuperMeshRenderSystem` unchanged; thug-life's three call sites remain within valid
  passes. `RenderTarget.SetupGraphicsPipeline`, reverse-Z and live MSAA configuration remain valid.
  Both `UnlitMesh` shaders and `Common/Shared.glsl` are identical. The display transpiler still lands
  before final `CommandBuffer.End` after `SampledReadVfc` (`Program.cs:4778,4787`), and UI pixel-culling
  suppression remains valid.
- Paint: both fragment shaders are identical. Vertex deformation adds separate dent descriptors;
  the 80-byte instance stride and reserved state bits 11–31 are intact. EVA material clone objects
  and reflection chains are unchanged. Sticker depth projection follows dented rendered geometry;
  CPU picking still uses the undeformed mesh.
- Reflection: manual input fields, EVA scale/material chain, camera protected setters, FX handles,
  template registry and terrain UBO pointers checked. Only the now-unused plume modifier lookup was
  removed. `GameViewport`/`ViewportBase` are identical; same-frame camera timing remains valid.
- Clutter/clouds/terrain: bindless ownership, decode/upload API, UBO layouts and field-wise mirrors
  remain compatible. FMOD gained generated-handle changes but gatOS's typed sound/channel calls
  remain compatible; actual playback still needs the shipped native runtime.
- Numerics: rev 5419 changes generic math and SIMD substantially. Audited finite-value algebra
  preserves CCI/CCE/CCF conventions, quaternion concatenation order and matrix signs. Do not call
  these files byte-identical or promise bitwise equality across architectures.

### Inherited behavior and documentation corrections

Revs 5414/5432 correct SRB geometry/profile and active-sequence remaining Δv; 5433 fixes multi-level
reactant availability and drain sharing; 5416 gives flight plans owned orbit-line buffers; 5426/5427
correct closest-approach derivatives. gatOS copies telemetry values and owns none of those caches.
Revs 5420/5428 improve mid-frame bubble merges and CCF fictitious forces; all child work still joins
inside `VehicleSolver`, so the existing weld/IVA wait and Solver-phase debug writes remain correct.
Revs 5409–5411 change destruction tolerances and add authored mass to twelve electrical/landing/
structural parts (electrical W/J ratings and celestial XML unchanged); 5423/5424 improve debris
recovery, save/load and split identity. See [read findings](ksa-read-surface.md#5438-findings).

**Scale contract correction:** `Part.GetReferenceWithChildren` already saved full-part scale in
5402 (`Part.cs:2018–2032`; CURRENT `:2058–2072`). Rev 5434 adds `RefreshScale` on every non-root
loaded part (`:2331–2338`), extending physical reapplication beyond the root. The live `/sim` write
remains transform-only, but saving/reloading can change physics. The old blanket reset-on-rebuild
promise was false; SPEC, anchors and public guidance now distinguish write from reload.

Plume templates now blend into merged exhausts (5421/5436); global plume-trail raymarch controls
also govern explosion volumes (5425), while `clear` clears trails only. Particle buoyancy and
scale persistence are documented on every relevant shared API view; no path/action/phase was added.

Live render, reflection-chain and flight checks remain pending in
[`docs/VALIDATION.md`](../docs/VALIDATION.md#ksa-5438-upgrade). This pass does not claim a live flight.

**The 5348 → 5402 pass (2026-09-02) — three compile breaks fixed (one viewport-class rework, two
removed members), one `/sim` node retired, two new High-risk reflection accessors, no silent breaks
found.** {#5402-pass}
PREVIOUS (`2026.8.22.5348`, commit `c465abb`, materialised with `git worktree`) was a fully audited
baseline. CURRENT's `version.json` is **gapped**: `fromRevision` 5400, `toRevision` 5402, one logged
commit (rev 5401, "Fixed crash for incorrect data stride for thumbnail rendering") — revs 5349–5399
carry no messages anywhere, so the **full tree diff was the discovery mechanism** (`git diff c465abb
57e6040`: 350 files, 294 decomp files +16 221/−3 942; `KSA.dll` 4 564 056 → 4 798 552 bytes,
`Planet.Render.Core.dll` +512 bytes, every `Brutal.*.dll` rebuilt with identical sizes). Rev numbers
are therefore not cited for this window.

**The alarm rang — and hid half of itself.** The first build reported **10** errors, all `CS0246
'Viewport' could not be found` at declaration sites (`CameraDirector`, `CameraPoseController`,
`CameraFollowable`, `CameraViewportPatch`, `CameraReader`, `IvaForceRender`, `VesselForceRender`); with
those fixed the body phase surfaced **6** more (five `VolumetricTrailRenderer.DebugTrailColor`, one
`Cursor.InputRay`). Three distinct breaks, 16 errors, two iterations to green — the step-2 "iterate to
green" warning, again. Clean `-t:Rebuild` of the whole solution against the 5402 DLLs: **0 warnings, 0
errors**; `dotnet test gatos.slnx` **1646 passed / 12 skipped / 0 failed** (three trail-colour tests
re-pointed, none dropped).

> **Binary-level member-surface diff, second run** (the 5348 technique; tool and raw dumps kept out of
> the repo). Of the built `gatOS.GameMod.dll`'s 850 TypeRefs, **482** point into game assemblies (KSA
> 260, Brutal.Vulkan 80, BepuPhysics 34, …): **482/482 resolve in 5402** (474/482 in 5348 — the eight
> missing there are the viewport types gatOS now binds), **907/907 MemberRefs** resolve with identical
> name/parameters/return type, **0 type-level breaks**, **52 of 474** shared referenced types changed
> declared shape — every one in `KSA.dll`, 42 of them only by `Viewport → IViewport/IGameViewport` —
> and **all 222 referenced `Brutal.*`/`Planet.*`/Bepu/CommunityToolkit types are byte-identical** in
> declared surface despite the rebuilt DLLs. All 25 reflection strings resolve on the same declaring
> type with the same visibility (the one "not found" is the never-taken `GetProperty("Scale")`
> fallback; `CharacterCore.Scale` is a public float field in both builds). All 15 Harmony targets are
> present, each with **exactly one overload** (`GameViewport.OnFrame(double)` public virtual;
> `Program.RenderGame(AcquiredFrame,double)` private; `PartModel..ctor(PartModelModule+Template)`
> protected; …). The two protected setters `ViewportSeam` now reaches — `GameViewport.FixedController`
> and `ViewportBase.Mode`, both `get:public set:protected` — exist. Struct layouts gatOS mirrors are
> identical (`PlanetUbo` 31 fields, `MeshUbo` 19 incl. the four `DirAnchor*` split-doubles,
> `ManualControlInputs`, `VolumetricTrailPushConstants`); `VolumetricTrailData` lost `TrailColor` and
> `PlumeTrailSettings` swapped `SegmentLifetimeSeconds` for `PropertyCommitDelta` — both already in
> the retired-node finding below.

**The three breaks, all fixed:**

| # | Break | Fix |
|---|---|---|
| C1 | **Viewport rework.** `KSA.Viewport` deleted; `IViewport`/`IGameViewport` interfaces, `ViewportBase`/`GameViewport`/`PartThumbnailViewport`, static `ViewportRegistry` (8 slots: 1 main, 1 part-thumbnail, 4 secondary, 2 crew-portrait; `Index` → `ShaderSlot`). `Program.MainViewport` is an `IGameViewport`, `RenderedViewport` an `IViewport`; `Controller.OnFrame`, `IOrientation.DrawAxes`, `Vehicle.UpdateRenderData`, `PartTree.UpdateRenderData`, `PartModel.AddInstance` all take `IViewport`; **`Mode` and `FixedController` became protected-set properties**, `MenuBarInUse` read-only (writer = explicit `IGameViewportLifecycle.SetMenuBarInUse`). | Nine files retyped; `GameViewport.OnFrame` is the camera hook target; **new `Game/Ksa/Camera/ViewportSeam.cs`** reaches the two protected setters by reflection (2 anchors, Risk High, degrade to `EOPNOTSUPP` / `SetCameraMode`); `IvaForceRender` mirrors `AddInstance`'s new `RenderPartModels` gate; `StickerDecalRenderer` binds `ShaderSlot`; `ThugLifeManager` classifies passes by `ViewportType` (a part-thumbnail pass gets no bit). |
| C2 | **`VolumetricTrailRenderer.DebugTrailColor` removed** (with its debug-window row and UBO slot); colour/density/lifetime are per-`PlumeTrailTemplate` asset now (`Color`/`DensityMultiplier`/`Lifetime`, `PlumeTrailAssets.xml` gained `LiquidEnginePlumeTrail`). | `/sim/debug/plumetrail/render/trail_color` **retired** (nothing global left to bind; the debug window no longer exposes it): `FxCatalog`, help text, `TrailActuator`, 3 tests, SPEC/matrix/scope/VALIDATION. Follow-up candidate: a per-template subtree. |
| C3 | **`Cursor.InputRay` removed**; `Cursor` rewritten on `float2` desktop coordinates with `GetEgoRay(IViewport)`. | `StickerPicker` aims with `Cursor.GetEgoRay(Program.MainViewport)` — the ray is now computed live rather than cached from the previous frame. |

**No compiler-invisible break was found this time.** The candidates were checked one by one: the
`RenderMainPass` postfix (still one overload, three call sites `:4395/:4656/:4856`; the body gained
two-sided skinned techniques inside their own GPU tag), `ResolveAttachments` (`:4430/:4737/:4864`,
`RenderTarget.cs` unchanged), the `RenderGame` transpiler anchor, `UiPixelCulling()`, the terrain UBO
mirror (`MeshUbo`/`PlanetUbo` identical), the plume/cloud/trail reflection handles, the throttle/RCS
struct fields, the EVA scale chain, the solver-drain window (a new cloth-solver lane runs alongside but
touches nothing gatOS writes), and the threading phases (`SolverActions` unchanged).

**Semantic drift and new engine behaviour, documented, no code change** (detail on
[read](ksa-read-surface.md#5402-findings) / [write](ksa-write-surface.md#5402-findings)): a
**structural-failure/debris system** (parts carry crash tolerances; a crash splits a vessel into
`<id>_N` fragments plus debris that are ordinary vehicles — so `vessels/` lists them, their orbit
events are frozen, and control/camera can move to a fragment with no command); **parachutes** (a new
module family gatOS does not report; `ctl/stage` now arms/cuts them; chute bays drive their own door
animation); `Part.DisplayName` is now the **authored** template name (not unique);
`Camera.ClampCamera` is camera-local and terrain-aware; `MapController` only juggles control for the
main viewport; `Program.ControlledVehicle`'s setter clears held input.

**Render internals held completely.** `KSA.Rendering/RenderTarget.cs` is **byte-identical**, so both
GPU seams that hang off it — the sticker `ResolveAttachments` postfix and the thug_life
`SetupGraphicsPipeline` stamp — are unchanged; so are `GameSettings.cs`/`UiCoverageMaskSystem.cs`
(the `/sim/display` mask prefix), `BindlessTextureLibrary.cs` (clutter + sticker texture binding),
`GlobalShaderBindings` (`DescriptorSetLayout`/`DescriptorSet`/`DynamicOffset(int)`, slot count now a
constant 8), `ShaderModuleUtils`, `RenderTechnique`, `Presets`/`RenderingPresets`, `Core/Renderer.cs`,
`TextureLoader`/`TextureAsset`/`SimpleVkTexture`/`VkUtils`, and every shader gatOS touches or includes
(`MeshIndirect(.Raytraced).frag`, `UnlitMesh.{vert,frag}`, `Grid.{vert,frag}`,
`Common/{Global,Camera,TextureSet,Extensions,Shared}.glsl`). Only asset-line and `Program.cs` member
lines moved (`GridFrag` `:373 → :374` behind the new `StaticObjectPrePassIndirectFrag` at `:62`;
`OffscreenTarget :457`, `PointClampedSampler :469`, `MainViewport :485`, `ResourceFrameIndex :218`,
`ColorFormat :222`, `GetRenderer :558`, `GetRenderCamera :642`, `SetViewport :4293`, the `RenderGame`
final `End()` `:4595 → :4764`). `GridPass` did change — per-`ShaderSlot` `SceneDepthDescriptorSets[8]`
with `Rebuild(IViewport)` from `Program.RebuildViewport :4909` — but gatOS binds no `GridPass` member;
it ports the pattern and writes its own descriptor against `Program.OffscreenTarget.DepthImage`, still
the main viewport's shared target.

**Render-area coverage gaps opened at 5402** (candidates, nothing broken): per-`PlumeTrailTemplate`
colour/density/lifetime (the C2 follow-up); the volumetric-exhaust **plume bend/fold** deformation
(`ExhaustPlumeDeformation.cs`, `ExhaustPlumeGasDynamics.cs`, `PlumeBend.glsl`, spec constants 22–24,
permutation count 32) — air-velocity driven with no template knobs, so `/sim/debug/engineplume` still
covers everything author-visible; **first-person head hiding** (`CharacterCore.HeadMeshIndices`,
`AnimatedRenderable.MaskedMeshIndices`, `KittenRenderable.HideHead`, `IVASeat.IsCameraInThisSeat`),
which hides an EVA-paint subject's own `body`/`fur` slots in the seat's own viewport only;
**attached-internal parts** (`Part.IsAttachedInternal`, `AttachedInternal.{InstanceOf,PositionParentAsmb,
Asmb2ParentAsmb}`), a third transform holder the IVA driver — which adopts only `SubParts` — does not
know about; **clutter physics** (`BubbleClutterStatics.GatherNearestInstances`,
`ClutterEcotypePhysicalData.ComputeBoundingRadius`, per-cell collider draw); and the
`ViewportOptionFlags` presets themselves.

**Lockstep:** 47 anchors re-stamped + 2 new (**177** total); `#5402-findings` on both scope surfaces;
this record; FULL_SCOPE §0; the matrix header + camera/trail/IVA/always-render rows; the
runtime-coupling hook table, camera-driver section and reflection-accessor table; SPEC §3.4 (`vessels/`
debris note, `display_name`, `ctl/stage`), §3.7 (trail row), §3.11 (camera hook); `docs/VALIDATION.md`
(a 5402 card + item 5 of the FX card); `plans/FX_EDITORS_PLAN.md`; the `gatos` skill's version notes;
and the `ksa`/`harmony` skills' viewport, menu-bar, quad and vehicle-API passages (the KSA API they
document changed). **Live re-checks queued in [`../docs/VALIDATION.md`](../docs/VALIDATION.md).**
**5402 is now the verified baseline.**

**The 5261 → 5348 pass (2026-08-23) — ZERO compile breaks (a first), three compiler-invisible breaks
found and fixed, one pre-existing bug diagnosed and fixed.** {#5348-pass}
PREVIOUS (`2026.8.19.5261`) was itself a fully audited baseline and that pass's CURRENT `fromRevision` was 5261,
so the two trees chain with no gap and were diffed directly (revs 5262–5348, 85 commits).

**The build said nothing.** A clean `-t:Rebuild` of the whole solution against the 5348 DLLs produced
**0 warnings and 0 errors** — the first pass in the project's history where the compile-as-alarm step
did not fire at all (5261 had ten breaks, 5168 four, 5117 two, 5018/4980 one each). The suite is green:
**1646 passed / 12 skipped / 0 failed**. That makes this the pass that proves the playbook's own
premise: *the alarm is necessary, never sufficient.* Everything below was found by reading diffs.

> **New technique — a binary-level member-surface diff.** Beyond the skill's decomp-diff procedure,
> all 481 external TypeRefs were extracted from the compiled `gatOS.GameMod.dll`, every referenced
> type's full member surface (public + non-public, declared-only) was dumped from **both** DLL sets via
> `MetadataLoadContext`, and the two dumps diffed. **63 of 470 referenced types changed shape.** This
> checks the *shipping binaries* rather than the decomp, which can lag them (the warning at the foot of
> the artifact table has always said so; this is the first pass that acted on it). Every one of gatOS's
> ~15 reflection accessors and every Harmony target was confirmed present with a compatible shape in
> the real 5348 assemblies — not merely in the decomp. See
> [runtime](ksa-runtime-coupling.md#reflection-accessors).

**Three real breaks the compiler could not see — all fixed:**

| # | Break | Why the compiler was blind | Fix |
|---|---|---|---|
| C1 | Rev **5283**'s new `UiCoverageMaskSystem` stamps the reverse-Z **near plane** into the pre-pass depth wherever fully-opaque ImGui UI covers the screen (`UiCoverageMask.RecordDepthStamp`, first thing inside `PrePassRenderer.Render`); `CopyDepthImageToSrc` carries it into `_offscreenTarget`, whose scene pass loads that depth — so every later `GreaterOrEqual` test under the UI fails via early-Z. `FrameCapture` reads the offscreen colour **before** the UI composite, so `/sim/display` streamed the local player's window chrome as unshaded black. Invisible locally; only a remote reader sees it. | pure new engine subsystem; no gatOS symbol moved | a Harmony **prefix on `GameSettings.UiPixelCulling()`** returning `false` while the stream is live — the getter has exactly **one** game-side caller, which re-reads it per frame and zero-clears the tile masks, suppressing the stamp *and* every consumer early-out. Not the field: `GameSettings.Current.Graphics.UiPixelCulling` is the player's persisted `[TomlField]` setting. **A brand-new KSA coupling born at 5348** — new `[KsaAnchor]`, Risk High |
| C2 | Revs **5331/5339** moved physics-bubble ownership entirely into `VehicleUpdateTask.Run()` — `TrimBubbles()`/`IntakeOrphans()`/`MergeBubbles()`/`SplitBubbles()` now mutate the bubble list **and object pool** on the solver thread; `Universe.{MergeVehicleTasks,TrimPhysicsBubbles,AddVehiclesToTasks}` and `Universe._physicsBubbles` are all **deleted**. `debug.teleport`/`debug.impulse` reach `PhysicsBubble.RemoveVehicle` through `Vehicle.Teleport`, and they were Frame-phase | the deleted methods were ones gatOS never called; the surviving path is signature-identical | both actions moved into `SimCommand.SolverActions`. Timing proof and the engine's own invariant: [runtime](ksa-runtime-coupling.md#threading-phases) |
| C3 | Revs **5319–5325** (terrain precision rework) gave `PlanetRenderer.MeshUbo` four new split-double anchor fields (`DirAnchor{Hi,Lo}`, `DirAnchorUv{Hi,Lo}`) that `GenerateMeshData` writes **per frame index, every frame**, from the live camera. `TerrainActuator.Mirror` whole-struct-copied frame 0 into every other frame-in-flight, so every `/sim/debug/terrain` write stamped frame 0's terrain anchor over the other frames' live values | additive fields on a struct gatOS copies wholesale — nothing to bind, nothing to break | `Mirror` is now **field-wise**: only the eight `PlanetUbo` and three `MeshUbo` fields gatOS actually writes. Also immune to the next such field addition on either struct |

**Plus one pre-existing bug, diagnosed and fixed (C4).** `ClutterTextureBridge` keyed its catalog on
`TextureReference.GetRealId()`, which returns `Id` only when `SerializedId.IsReferenceable` — set
**only** when the asset XML carries an `Id=` *attribute*. **No clutter texture element has one.** Every
slot fell through to `walk.Anonymous++`, the catalog published **empty**, and every `bind` returned
ENOENT: the feature was completely inert, identically on 5261 and 5348. This is the bug commit
`1e97269` was hunting. The catalog is now keyed on `TextureReference.LocalPath` — and the asset layout
this document previously described **never existed**; see
[clutter texture assets](#clutter-assets) below for the correction.

Two smaller code changes rode along: the clutter walk gained the new `PbrMaterialReference.AlphaMap`
slot (`[XmlElement("Alpha")]`, added in 5348 — no stock clutter material authors one yet, so this is
forward-coverage), and `FaceFxManager.KittenFaceAsmb` tracked rev **5270**'s
`CrewPortraitPanel.FACE_HEIGHT_OFFSET_EVA` `0.85 → 0.70`, which had `/sim/debug/fx` face bursts landing
~0.15 m too high.

**Silent semantic drift — `/sim` meaning moved with no code change** (nine items, detailed on
[read](ksa-read-surface.md#5348-findings) / [write](ksa-write-surface.md#5348-findings)): rev **5329**
made `ctl/stage` walk `GetSubtreeSequencedModules()` and activate only `ISequenced` modules whose own
`Sequence` matches, so **staging no longer flips `rcs/<n>/active`** (`ThrusterController` is `IActivate`
but not `ISequenced`) and a part with modules in two sequences now needs two presses; rev **5317**
inverted the FC's min-throttle fold (`Min`→`Max`, seed `1f`→`0f`), so on a multi-engine stack the
*effective* floor is now set by the most restrictive engine; rev **5318** corrected `navball/deltav`
and `navball/twr` on vehicles with a part in sequence 0 (the values were **wrong before**); rev
**5317** retuned burn timing, the TVC gain matrix and the auto-burn abandonment latch; rev **5268**'s
MMU material reorder swapped the EVA paint slot ordinals (D5, below); `Part.ScaleTotal` composition
went additive → multiplicative and rev **5329**'s new `IRescale` made the game's own editor scaling
*physical* and clamped 0.5×–2×, which gatOS's `/sim` scale deliberately is not; and the terrain
cube-face **seam** sampler changed (D8 — sub-metre, round-trip property preserved,
[runtime](ksa-runtime-coupling.md#frames-and-numerics)).

**Asset-level changes this pass:**
- `Astronomicals.xml`: **`TreeType13/14/15` commented out** (rev 5263 — no colliders yet). Their sole
  materials `Tree12Cards`/`Tree13Cards`/`Tree14Cards` (15 texture slots) leave the clutter catalog
  walk. A persisted binding to one surfaces as `Failed` ("stock texture 'x' is gone") — graceful.
- Grass ecotype (revs 5306/5345): `ObjectSeparation` **1.3 → 1.45 m**, `GenerationRange`
  **170 → 80 m**. An overridden grass texture now disappears at 80 m.
- `CharacterAssets.xml` `CharacterMMUAttachment` (rev 5268 era): source mesh
  `Characters/KittenMMU/KSA_Cat_MMU.gltf` → `SK_KSA_MMU.glb` (now **skinned** — `MmuMesh` retyped
  `StaticMeshRenderable` → `AnimatedRenderable`, plus an `AnimationScrubSampler ArmScrub` and a new
  `<Transform>` block), and the two `<Materials>` blocks were **reordered** to follow the glb
  ("body first, labels second"): `KSA_MMU_Color` is now index **0** (was 1), `KSA_MMU_Texts` index
  **1** (was 0). gatOS names EVA paint slots by array ordinal, so a saved rule targeting `mmu` now
  repaints the MMU **body** instead of the label decals. The `.glb` is not in the repo, so the
  `MaterialIndices` **length** could also differ — live check queued.
- **New** `Content/Core/GroundClutter/_GameData.xml` and `_Materials.xml`: purely additive
  `ClutterObjectGameData` substance/volume entries and `Rock.*` substance definitions
  (density/temperature) for clutter collisions. They **replace nothing, rename nothing, and move no
  texture key** — the three `*Assets.xml` files remain the only clutter *texture* source.
- `PlanetUbo.TessellationRangeMeters` default **220 → 50** and the shader's displacement falloff moved
  from `range*0.1 … range*0.95` to `range*0.75 … range*0.975`. Field name/type/offset unchanged and
  gatOS's `1..20000` clamp still admits the new default — but the documented example values for
  `/sim/debug/terrain tessellation/range_m` are now misleading.

**Verified clean, stated plainly:** the whole `Brutal.Numerics` tree is **byte-identical** and rev
5280's new `CelestialFrameMath` is a **pure refactor with bit-identical results**, so
[`../docs/KSA_CELESTIAL_COORDINATE_FRAMES.md`](../docs/KSA_CELESTIAL_COORDINATE_FRAMES.md) needs no
correction; `Orbit.CreateFromStateCci` and the whole orbits set are byte-identical; the solver hook is
unchanged in every respect that matters; `KSA.Rendering/RenderTarget.cs`, `UnlitMesh.{vert,frag}`,
`Common/Shared.glsl` and `Grid.{vert,frag}` are **untouched**; the Vulkan 1.3 → 1.4 bump (rev 5315) is
a no-op for gatOS because `ShaderModuleUtils` still maps to SPIR-V `_1_6`; the rev-5301 lighting-UBO
reshape cannot reach gatOS's shaders by construction; the bindless override mechanism is zero-diff and
gatOS remains the **sole** caller of `BindlessTextureLibrary.SetTexture` in the process; and the
rev-5288 clutter GPU repack does not reach the bridge. Full detail:
[read](ksa-read-surface.md#5348-findings) / [write](ksa-write-surface.md#5348-findings) /
[render refs](#render-refs) / [runtime](ksa-runtime-coupling.md).
Build + full suite green against 5348 (0 warnings, 1646 passed / 12 skipped). **5348 is now the
verified baseline.** **Still pending: the live in-game pass** — 15 items queued in
[`../docs/VALIDATION.md`](../docs/VALIDATION.md).

**The 5168 → 5261 pass (2026-08-11) — ten compile breaks fixed (one type migration), one silent
semantic break found and closed.** {#5261-pass}
PREVIOUS (`2026.8.5.5168`) was itself a fully audited baseline and CURRENT's `fromRevision` is 5168,
so the two trees chain with no gap and were diffed directly (revs 5169–5258, 90 commits).

Rev **5211** replaced `SimTime` (a `double` of seconds) with **`UniverseTime`** (`Int128` nanoseconds,
a prelude to 64-bit-ns `BubbleTime` and multiplayer physics), and revs **5208–5216** rebuilt the
vehicle-update threading model (`JobSystems.VehicleSolvers` → `VehicleSolver` + a new
`DynamicWorkerPool VehicleWorkerPool`; `VehicleUpdateTask` orchestrating `PhysicsBubble` islands).
Together those produced **ten compile errors** across `VesselReader`, `FlightComputerActuator`,
`WeldEngine`, `WeldManager`, `IvaPhysicsManager`, `DebugActuator`, `AudioActuator`, `FxReflect`,
`KsaCatalog`, `Mod.Game` and `TelemetrySampler` — all mechanical once the replacements were identified
(`GetElapsedSimTime()` → `GetElapsedSeconds()`/`GetElapsedTime()`, `VehicleSolvers` → `VehicleSolver`,
`SimTime` → `UniverseTime`).

> **⚠️ Playbook correction — "every compile error *is* the work list" is only true after the build goes
> green.** Roslyn does not bind method bodies while any **declaration-phase** error is outstanding, so
> the first build reported **exactly one** error (a `SimTime` *parameter* on `VesselReader.TimeUntil`)
> and silently hid the other nine, which were all inside method bodies. Treating that first list as the
> work list would have understated the break by 9×. **Fix and rebuild iteratively until green.**

The one break the compiler could *not* have caught is documented in full at
[read](ksa-read-surface.md#5261-findings): `UniverseTime.EndOfTime` (`Int128.MaxValue` ns) replaced
`SimTime.PositiveInfinity` as the "no such event" sentinel, and its `.Seconds()` is a **finite**
~1.7014e29 — so gatOS's `Sanitize.Finite` scrub silently stopped working for `orbit/time_to_ap`,
`orbit/time_to_pe` and `orbit/next_patch`. Closed with `IsSaturated()` guards that preserve the
existing `0` = "no such event" contract. A second, smaller trap in the same migration:
`UniverseTime`'s constructor **throws on NaN** where `SimTime` stored it silently, so `ctl/burn` now
validates its `ut` up front rather than latching the accessor degraded — see
[write](ksa-write-surface.md#5261-findings).

Everything else verified unchanged: **all ten Harmony hook targets** are signature-identical (including
through the threading rework), the **entire `Brutal.Numerics` tree is byte-identical** (frames/numerics
intact), every **reflection accessor** resolves structurally (`ManualControlInputs` gained only
`GrabHeld`; the `KittenEva._renderable → _characterAvatar → Core → Scale` chain is untouched), and the
**`thug_life` render set** holds — `SuperMeshRenderSystem.cs` changed for the first time since 5018 but
neither change (rev 5241's `Program.SetViewport` at the head of `RenderMainPass`, rev 5236's
`DescriptorDynamicOffset` → `null`) reaches the postfix; gatOS already called `Program.SetViewport(cmd)`
itself. Content XML: rev 5227's battery capacities are **×10 in value, identical in unit** (`J=`), so
the reads stay truthful while absolute thresholds in guest flight programs shift.
Build + full suite green against 5261 (0 warnings, 1317 passed / 11 skipped). 5261 is now the verified
baseline. **Still pending: the live in-game pass** — see [`../docs/VALIDATION.md`](../docs/VALIDATION.md).

**The 5117 → 5168 pass (2026-08-05) — four compile breaks fixed (one render refactor), three silent
semantic breaks found and closed.** {#5168-pass}
PREVIOUS (`2026.8.3.5117`) was itself a fully audited baseline and CURRENT's `fromRevision` is 5117,
so the two trees chain with no gap and were diffed directly (revs 5118–5168, 49 commits).

**Compile breaks — all four trace to rev 5154**, which moved offscreen rendering off
`VkRenderPass`/framebuffers onto **Vulkan dynamic rendering** and deleted `KSA.OffscreenTarget`,
`KSA.RenderTarget`, `KSA.Framebuffer`, `Core.RenderPassState` and `Core.DynamicRenderState`:

| Site | Break | Resolution |
|---|---|---|
| `Fx/FxReflect.cs:77,270` | `CloudRenderer._worleyNoise3dTarget` retyped `RenderTarget` → `RenderImage` (and `CloudShadowsRenderer.PopulatePlanets`'s parameter with it) | re-typed + re-anchored |
| `ThugLife/ThugLifeQuadRenderer.cs:131,137` | `Program.OffScreenPass` **deleted** | migrated to `Program.OffscreenTarget.SetupGraphicsPipeline(ref info)` — KSA's own pattern; the quad now tracks the engine sample count instead of hard-binding one |
| `FrameCapture.cs:145,162` | `RenderTarget.ColorImage` is now nullable (`RenderImage?`) | null-guarded (a depth-only target has no colour to capture) |

> **Name-collision trap:** the **new** `KSA.Rendering.RenderTarget` is an *unrelated* class that
> reuses the deleted `KSA.RenderTarget` name. Do not re-bind by name alone — the anchors say so.

**Render preconditions re-verified rather than assumed** (the compiler cannot see these):
`Program.MainViewport.OffscreenTarget` is still literally `Program._offscreenTarget`
(`Program.cs:1385`); the offscreen colour image still ends the frame in `SampledReadVfc`
(`:4312`) before the final composite and `commandBuffer2.End()`, so the `DisplayRenderPatch`
transpiler's injection point and `FrameCapture`'s layout assumption both still hold; and the new
**CMAA2** anti-aliasing path (rev 5156) renders into *its own* `_sceneLdrTarget` and only *samples*
the offscreen image, so it does not disturb that layout in either AA mode.
`SuperMeshRenderSystem.{RenderMainPass,RenderTranslucencyPass}` signatures are unchanged, and
`RenderMainPass` is still called inside the offscreen target's `BeginRendering`/`EndRendering` scope.

**Three silent semantic breaks — all "a gatOS write now does nothing, with no read to explain it":**
1. **rev 5143 — `FlightComputer.RCSMode` now gates MANUAL RCS.** `ComputeRcsControl` zeroes
   `ThrusterCommandFlags` outright when RCS is off (`FlightComputer.cs:471`), so `ctl/translate` and
   `ctl/rotate` become no-ops. **This falsified an explicit claim in `ksa-write-surface.md`** (that
   manual flags were *not* gated by `RCSMode`) and inverted a `docs/VALIDATION.md` checklist item.
   Closed by exposing `ctl/rcs_mode` (read + Solver-phase write).
2. **rev 5128 — the game now clears the latched thruster flags** via the new
   `Vehicle.ClearHeldPlayerInput()`, including *every update* while ImGui holds keyboard focus or
   time warp exceeds 30×. gatOS's "latches until rewritten" contract no longer holds unilaterally.
   Documented (no code change); throttle/ignite are unaffected.
3. **rev 5132 — a decoupler can be disabled** (`Decoupler` gained `IEnable`; `SetIsActive` is gated on
   `IsEnabled`), so `decoupler.fire` was a silent no-op **reported as success**. Closed: `Fire`
   returns **EOPNOTSUPP** and `decouplers/<n>/enabled` is now readable.

**Inherited drift, no code change:** encounter *population* widened again (rev 5141 — near-coplanar
SOI encounters such as a Hohmann transfer to Luna are now predicted; the API is identical), RCS thrust
reduced overall with small thrusters weakened (rev 5119), size-D/E SRB nozzle grain sizes corrected
(rev 5124), and part mass/moment-of-inertia computation fixed plus a new tangent-ogive mass type
(rev 5166) — all of which move `/sim` *values* without moving the surface.

Clean bill for every other binding: all 13 reflection accessors and all 7 Harmony targets resolve
against 5168 (including the `KittenEva._renderable → _characterAvatar → Core → Scale` chain, despite
heavy kitten-locomotion churn in revs 5128–5144). Full detail:
[read](ksa-read-surface.md#5168-findings) / [write](ksa-write-surface.md#5168-findings).
Build + suite green against 5168 (0 warnings, 772 passed / 11 skipped); the sibling **purrTTY** mod
needed the same rev-5154 migration and was fixed alongside (see `ksa-runtime-coupling.md`).
5168 is now the verified baseline.

---

**The 5018 → 5117 pass (2026-08-01) — one compile break fixed, one High-risk binding re-routed, two
silent semantic drifts documented.** {#5117-pass}
The drop supplied as PREVIOUS was `2026.7.10.5056`, but 5056 had only ever been build-checked — the
changelog/decomp/Content diff was never run — so **5018 was the last fully-audited baseline** and a
5056→5117 diff would have silently skipped 37 revisions. The pass instead diffed
**`git diff 3106557 HEAD`** inside the main checkout (5018 → 5117, revs 5019–5116, 97 commits), which
both closes the 5056 gap and validates 5117 in one sweep. *Method note for next time: prefer the main
checkout's git history over the `_prev` sibling whenever `_prev` is not itself an audited baseline.*

Build-as-alarm caught one break: **rev 5114 renamed `NavBallData.DeltaVInVacuum` → `DeltaV`**
(`VesselReader.SampleNavball`, the single call site). The same revision silently changed **both**
navball performance values — `DeltaV` is now the active staging sequence's propellant-aware Δv
(`Parts.PerformanceSequences.FindActiveSequenceDeltaV()`) rather than the whole-stack vacuum rocket
equation, and `ThrustWeightRatio`'s numerator became `ComputeActiveThrust(AtmosphericPressure)`, making
it atmosphere-corrected; the latter compiles clean and would otherwise have gone unnoticed. Per the
maintainer's call this pass applied the **binding fix only** (no `SimSnapshot` field rename, no SPEC
rewording), so `NavballSnapshot.DeltaVVacuumMs` and SPEC §3.4.3's "vacuum Δv" wording now overstate the
value's provenance.

The second fix was **revs 5059/5097**, which split the volumetric-trail subsystem apart and moved
`VolumetricTrailRenderer.ExpansionTimeSeconds` onto the new `PlumeTrailSettings`. Because the game's own
Plume Trails debug window still exposes that field (its "Profile" section now delegates to
`PlumeTrailSegmentsManager.OnDrawProfileUi`), the node was **re-bound rather than dropped**, via the new
two-hop `FxReflect.TrailSettings` accessor with its own `fx.trail_settings` health latch — no `/sim` or
SPEC change. Beyond that: two **semantic drifts with no code change** (substance phase names, rev 5095;
encounter population, revs 5106/5110), one docking-identity behaviour change (rev 5076), and a clean
bill for every Harmony hook, every reflection accessor, the `thug_life` render pipeline
(`SuperMeshRenderSystem.cs` byte-identical), the terrain UBO writes and the audio actuator.
Full detail: [read](ksa-read-surface.md#5117-findings) / [write](ksa-write-surface.md#5117-findings).
Build + suite green against 5117 (0 warnings, 769 passed / 11 skipped). 5117 is now the verified baseline.

---

**The 4980 → 5018 pass (2026-07-24) — one compile break, fixed; one coverage gap opened.** {#5018-pass}
The 5018 drop's `version.json` is gapless (`fromRevision` 4980 = the prior baseline; revs 4981–5018
logged). Build-as-alarm caught the one break: **rev 4992 (solid rocket motors) renamed
`Mole.GetLiquidMass` → `Mole.GetStoredMass`** as part of generalizing propellant storage from
liquid-only to a new `ISubstanceStore` (`Liquid | Solid`) abstraction — `GetLiquidVolume` →
`GetStoredVolume`, `ConsumeLiquid`/`ProduceLiquid` → `ConsumeStored`/`ProduceStored`, `ContainsLiquid`
deleted, `Mole` gained `IsSolid`/`Solid`/`IsStorable`. `VesselReader.SampleTanks` was the single call
site; after the one-word fix the full solution compiles 0-warning against the 5018 DLLs and the whole
suite passes (681 passed / 11 skipped / 0 failed). **Values are unchanged** — `Tank` moles are liquids.

**The coverage gap it opened — closed in the same work item.** Solid propellant lives on the **new
`SolidGrainSegment` module**, which implements `ISubstanceStore` but is **not a `Tank`**, so it is
absent from `/sim`'s `tanks/`; meanwhile `Vehicle.PropellantMass` is now recomputed from
`Parts.SubstanceStores` (`VehicleProperties.RecomputeMassProperties` retyped `ReadOnlySpan<Tank>` →
`ReadOnlySpan<ISubstanceStore>`) and **does** include grain mass — so on an SRB vessel
`mass/propellant` > Σ `tanks/<r>/amount`. gatOS gained a dedicated **`srb/<n>/`** read surface
(`VesselReader.SampleSrbs`, SPEC §3.4.8) binding `Parts.RocketCores.{Modules,GetState}` filtered to
`SolidMotor` plus the `SolidGrainSegment` geometry/mass members: grain mass, usable mass (net of the
unburnable sliver), fraction, burn time, mass flow, chamber + exit conditions, burning area, nozzle
area ratio, stack validity, and a per-segment `segments/<m>/` breakdown. **Read-only** — KSA forces a
solid's throttle to 0 or 1 (`SolidMotor.UpdateState`), so ignition stays on the engine surface and
`srb/<n>/engine` cross-links to the `engines/<n>` entry that lights the motor.

Everything else verified unchanged: `Universe.cs`, `FlightComputer.cs`, `DockingPort.cs`, `Decoupler.cs`,
`LightModule.cs`, `ThrusterController.cs`, `InputEvents.cs`, `Battery.cs`, `Camera.cs`, `Orbit.cs`,
`NavBallData.cs`, `Encounter.cs`, `RocketControllerData.cs`, `EngineControllerState.cs`,
`ManualControlInputs.cs`, `PartModel*.cs`, `SuperMeshRenderSystem.cs` are **byte-identical**;
`Vehicle._manualControlInputs` still `:232`; **`Program.RenderGame`'s body is byte-identical**, so the
display transpiler's final-`End()` site is untouched; the two Harmony hook targets only moved lines
(`DrawProgramMenusHook` `:3690`, `MainViewport` `:439`, `ModLibrary.Find` `:175` — all resolved by name).
No `Brutal.*` decomp namespace changed except `RenderCore/SimpleVkTexture.cs` (a `[Conditional("DEBUG")]`
logging helper removed) — **no frames/numerics drift**. **Semantic drift inherited, no API change**:
encounter candidacy widened (rev 4991 — the flat SOI ≤ 10⁶·⁷ m cutoff became an orbital-geometry +
approximate-MOID test, so small moons like Phobos/Deimos now produce `encounters/<n>/` rows that 4980
skipped); `Module.List` now stores same-concrete-type modules in contiguous segments (rev 4990 —
`IModuleTypeList.GetUsing<T>()` → `GetSegmentUsing<T>(int, out bool)`, but `ModuleList.Get<T>()`/
`HasAny<T>()`/`GetState`/`TryGetFrom` are signature- and semantics-identical, so gatOS's positional
`/sim` indices are unaffected). Behavior notes: `/sim/debug/refuel` now refills SRB grains for free
(`ResourceManager.RefillAllTanks` walks `ISubstanceStore`); SRBs *are* `EngineController`s
(`SolidMotor : RocketCore`) so `engines/<n>` covers them, though throttle commands are physically inert
on a solid; `ModuleBase.OnPartCreated` → `OnFullPartCreated` is a rename of a virtual gatOS never
overrides (the `Part.cs` call site is unchanged, so `AnimationLinks`' solar-panel link still forms);
`Part.Connector` gained `Capabilities`/`EndpointCapabilities` and rev 5007 swapped `_decouplerConnections`
for a `DecouplerJoint` flag — both additive, `Decoupler.cs` byte-identical. Content: `Astronomicals.xml`
changed **only** in Earth ground-clutter/tree authoring — **no body mass/radius/SOI/orbital-element
edits**, so `/sim/bodies/*` is untouched; `UnlitMeshVert`/`UnlitMeshFrag` and `Shaders/Mesh/UnlitMesh.*`
(the thug_life quad) are unchanged, and rev 4988's MilkyWay split shrank `GlobalShaderBindings`
(11 → 10 layout bindings) which the quad does not use. Findings detail:
[read](ksa-read-surface.md#5018-findings) / [write](ksa-write-surface.md#5018-findings) 5018 sections.
Live re-check items: `docs/VALIDATION.md`. 5018 is now the verified baseline.

**The 4939 → 4980 pass (2026-07-22) — one compile break, fixed; otherwise clean.** The 4980 drop's
`version.json` is gapless (`fromRevision` 4939 = the prior baseline; revs 4940–4980 logged, last logged
commit 4978). Build-as-alarm caught the one break: **rev 4943 removed
`InputEvents.VehicleDockingInputData.OldMeanRadius`** (docking/decouple camera zoom-jump fix — the
camera follow no longer needs the stashed radius); `DockingActuator.Undock` dropped the field
(the game's own UnDock enqueue is now `{Vehicle, DockingPort, Undock}`, `DockingPort.cs:145-150`;
`DockingPort.Undock` → `Vehicle.Split(Connector, PushoffImpulse)` byte-identical). After the one-line
fix the full solution compiles 0-warning against the 4980 DLLs and all tests pass. Everything else
verified unchanged: `Tank.cs`/`Mole.cs`/`EngineControllerState.cs`/`ManualControlInputs.cs`/
`ThrusterController.cs`/`BurnTarget.cs` byte-identical; `Vehicle._manualControlInputs` still `:232`;
both Harmony hook targets and the display transpiler's final-`End()` site intact (rev 4942's
`ScreenshotCapture` inserts *before* it, additively); `RenderMainPass` untouched (the shadow rework is
cascade-path only); `Orbit.cs` churn is map-hover picking (unbound). **Semantic drift inherited, no API
change**: `FlightComputer.RCSMode` (revs 4946/4949/4975 — RCS toggle gates auto attitude holds; RCS-only
vessels silently stop actuating when toggled off; `CopyFrom` copies it, Solver discipline intact) and
the `RollMode` default flip `Up`→`Decoupled` (rev 4978 — fresh FCs no longer hold `attitude_target`
roll). Behavior notes: control-module name stamps survive splits (4950), density fallback mass (4955),
fuel-flow default furthest-to-nearest-by-stage + persisted per-engine `FlowRule` (4957/4958/4965 —
drain order only), the verlet/CCI-drag fix changes high-warp physics values (4977). Content: the only
schema-adjacent change is texture `Category="Terrain"`→`"TerrainHeight"` (rev 4947) — celestial texture
elements only, orbital/body schema untouched (the `apollo11-system` generator emits no texture
`Category`). Findings detail: [read](ksa-read-surface.md#4980-findings) /
[write](ksa-write-surface.md#4980-findings) 4980 sections. No `plans/` gap plan needed. Live re-check
items: `docs/VALIDATION.md`. 4980 is now the verified baseline.

**The 4892 → 4939 pass (2026-07-16) — clean, no code changes.** The 4939 drop's `version.json` is
**gapless** for the first time (`fromRevision` 4892 = the prior verified baseline; revs 4893–4939 all
logged), so playbook step 1 worked as designed; the decomp/Content diff (`git diff 7cf5c0a..2423a02`
inside the checkout) confirmed it. Result: full solution compiles 0-warning against the 4939 DLLs
(forced non-incremental), all tests green, and **no bound member changed name, signature, type, unit,
frame, or gating** — `EngineController.cs`, `FlightComputer.cs`, `DockingPort.cs`, `Decoupler.cs`,
`ThrusterController.cs`, `LightModule.cs`, `Battery.cs`, `SolarPanel.cs`, `Orbit.cs`, `Camera.cs`,
`SuperMeshRenderSystem.cs`, `GameAudio.cs`, `Mole.cs`, `ManualControlInputs.cs` and every `Brutal*`
numerics file are entirely untouched. The headline upstream changes are all additive or UI-layer: the
**fuel-line / tank-transfer / propellant-use system** (revs 4903–4938 — `Tank` gains
`PropellantUseEnabled`/`TransferMode`/transfer statics; `Tank.Moles` and the whole moles read path
untouched; tank game data moved `PartGameData.xml` → `CoreFuelTankAGameData.xml` with the identical
`<Tank>` schema; volume *display* switched to liters — `VolumeReference`/`Constants` formatters only);
the **rev 4914 control-module lockout** (staging key / engine Active checkboxes / Decouple menu now
`ControlsLockout`-gated) lands **only in UI/input paths** — the module methods gatOS binds carry no new
gate; the in-flight **Sequence UI rework** (+1137 lines in `SequenceList.cs`, all window drawing —
`ActivateNextSequence` intact); **animating parts now update colliders and force off-rails** (rev 4930);
and heavy render churn (screenspace particles, volumetric plume trails, ground-clutter culling) that
never reaches a gatOS binding (`RenderGame`'s tail — the display transpiler's injection site — is
byte-identical; `UnlitMesh` keys/assets unchanged). Rev 4915 removes the old service-module parts —
**save-breaking upstream** (the second, after 4884). Findings detail:
[read](ksa-read-surface.md#4939-findings) / [write](ksa-write-surface.md#4939-findings) 4939 sections.
No `plans/` gap plan was needed. Live re-check items: `docs/VALIDATION.md`. 4939 is now the verified
baseline.

**The 4826 → 4892 pass (2026-07-14) — clean, no code changes.** ⚠️ **Changelog gap:** the 4892 drop's
`version.json` covers only revs 4860→4892 and the 4826 drop's only 4824→4826 — **revs 4827–4859 have no
changelog anywhere**, so the pass was driven by `git diff 1265373..7cf5c0a` (4826 → 4892) over
`current/decomp` + `current/Content` inside the assemblies checkout. Result: full solution compiles
0-warning against the 4892 DLLs (forced non-incremental), all tests green, and **no bound member changed
name, signature, type, unit, frame, or gating**. The headline upstream change — rev 4884's save-breaking
**combustion→Reactions / tank-affinity refactor** (`ModLibrary` now registers `ReactionTemplate`; `Tank`
gains `RoleAffinity`/`AssignedMix`/`Assign`; `PartTemplate.Tank` removed; substances
Nepetalactone/Actinidine removed, methalox/hydrazine/APCP added) — is **additive to every gatOS binding**
(`Tank.Moles`, `Mole`/`MoleState`, `FilledFraction`, `PartTree.RefillConsumables` all untouched; gatOS
never referenced `PartTemplate.Tank` or the combustion templates). Other churn checked and cleared:
`Staging.cs` deleted (the staging *window* became `ResourceGroups` — gatOS binds
`SequenceList.ActivateNextSequence`, intact, now with batched `RemoveSpentSequences`); the 4873/4880/4890
decoupling perf refactor (incl. a module id-lookup fix that *improves* post-split `Modules.Get<T>`
correctness); `FlightComputer.CommandEngineThrottles` zeroing (see the write page); additive
`EngineController.SeaLevelData`, `PhysicsEnvironment.AtmosphereRadius`, `Camera` orthographic mode,
`SimplePipelineCreator.AlphaToCoverageEnable`, `ReverseDepthBufferUtils.CreateOrthographicReverseZ`;
particle-emitter Handle refactor (`Celestial`/`Decoupler`/`Tank` emitter plumbing gatOS never touches).
Findings detail: [read](ksa-read-surface.md#4892-findings) / [write](ksa-write-surface.md) 4892 sections.
No `plans/` gap plan was needed. Live re-check items: `docs/VALIDATION.md`. 4892 is now the verified
baseline.

**The 4750 → 4826 pass (2026-07-03) — clean, no code changes.** ⚠️ **Changelog gap:** the 4826
checkout's `version.json` is an *incremental* log covering only revs 4824→4826 (the terrain-sampling
perf work) — **revs 4751–4823 have no changelog in either checkout**, so the pass was driven by a full
`git diff --no-index` of the two `decomp/` + `Content/` trees instead of the commit log (playbook step 1
is blind for this jump). Result: `gatOS.GameMod` + the full solution compile 0-warning against the 4826
DLLs, all tests green, and **no bound member changed name, signature, type, unit, frame, or gating** —
13 bound decomp files are byte-identical to 4750, and the heavy churn (staging editor rework, `Part.cs`
symmetry infrastructure, terrain-impact prediction, ice/wetness FX) misses the gatOS surface. Findings
(all game-behavior notes, no drift): post-decouple control-state inheritance
([read 4826 findings](ksa-read-surface.md#4826-findings)), the `Decoupler.Decouple` deactivation-cascade
removal, a near-SoI gravitation-refactor nuance, and the solar-cell stock value 50→100 W (below). No
`plans/` gap plan was needed. Live re-check items: `docs/VALIDATION.md`. 4826 is now the verified baseline.

> The ksa skill (`.agents/skills/ksa/`) also points at decompiled sources under `decomp/ksa/` (and a
> working copy lives at `…/unscience/decomp/ksa`). Any of these decomp trees is readable; for
> break-checking use the one **versioned with the DLLs you're building against** (the game-assemblies
> checkout) so source and binary match. (`[KsaAnchor].SourceFile`'s docstring says "under
> `thirdparty/ksa`" — that pointer is stale; the values are relative paths like `KSA/Vehicle.cs` that
> resolve under any decomp checkout's `current/decomp/`.)

### How gatOS consumes each artifact

| Artifact | Consumed by | Mechanism |
|---|---|---|
| `current/dll/KSA.dll`, `Brutal*.dll`, `Planet*.dll` | `gatOS.GameMod` compile | `KSAFolder` in `Directory.Build.props`; `<Reference Private=false Condition=Exists(...)>` (guarded, so game-free projects build without them) |
| `current/dll/Bepu{Physics,Utilities}.dll` | `gatOS.GameMod` compile (IVA cabin physics only) | same mechanism. **KSA's own embedded rigid-body engine (BepuPhysics 2.5.0-beta.29), already loaded in-process** — gatOS creates its *own* `Simulation` against the exact same assembly rather than vendoring a physics engine. The sibling `ksa-game-assemblies` `copy-ksa.ts` glob list gained `Bepu*.dll` for this; a `KSAFolder` that has `KSA.dll` but not `BepuPhysics.dll` is *stale*, and the `VerifyBepuReference` MSBuild target fails the build with that fix rather than emitting 200 type errors. If a future KSA build drops or renames these, the fallback is the hand-rolled solver behind the `CabinSim` seam (plans/IVA_MOVEMENTS.md §3 Option C) |
| `current/decomp/KSA/*.cs` | humans (break-check) | the file each `[KsaAnchor].SourceFile` names; diff old vs new here for semantic drift |
| `current/decomp/Brutal*/`, `Planet*/` | humans (numerics/terrain) | Brutal numerics live here (rev 4729 bump); see [`ksa-runtime-coupling.md`](ksa-runtime-coupling.md#frames-and-numerics) |
| `current/Content/**.xml` | humans (units/values) + KSA at runtime | part templates the KSA modules deserialize; they define the **field names, units and stock magnitudes** the gatOS reads return |
| `current/version.json` | humans (changelog) | the per-revision commit log — playbook step 1 |

> **Decomp may lag the shipping binary.** Field names in decomp can differ from the runtime DLL. When a
> read returns null / a count is `-1` / reflection misses, use KSA's runtime reflection-dump strategy
> (ksa skill `debug.md`) to discover the real structure. The DLLs in `current/dll/` are authoritative;
> the decomp is the readable approximation.

---

## Asset XML that backs gatOS integration points

gatOS does not read Content XML directly, but these files **define** the runtime values its sensors
report and the field names the KSA modules expect. They are the ground truth for units and stock values —
and the fastest way to confirm a rename actually landed. Concrete files (current/4826):

| gatOS integration point | Asset file (`current/Content/…`) | Relevant XML | Confirms |
|---|---|---|---|
| Docking pushoff / latching | `Core/CoreCouplingAGameData.xml` | `<DockingPort><LatchingKineticEnergy J="50"/><PushoffImpulse Ns="7000"/></DockingPort>` | rev 4683 rename + units: pushoff is **N·s** (impulse), latching is **J** (kinetic energy). Stock value numerically 7000 but now N·s. |
| Battery capacity | `Core/CoreElectricalAGameData.xml` | `<Battery HasStatusLight="true"><MaximumCapacity J="1000"/></Battery>` (also 3000/100/500) | capacity is **Joules** — `battery/capacity` unit unchanged. |
| Solar / generator production | `Core/CoreElectricalAGameData.xml` | `<SolarPanel><Produced W="200"/></SolarPanel>` (cells `W="100"` — 4826 doubled the stock `SolarPanelB_CellA` value from `W="50"`, same unit) | rev 4681: production authored in **Watts** — confirms `power/produced`, `solar/<n>/produced` are instantaneous W. |
| Control authority (`IsControllable`) | `Core/CoreCommandAGameData.xml` | `CoreCommandA_Prefab_MediumCapsuleVariantA` has `<Control />` | rev 4699: the new Control Module is on the capsule in XML; vehicles without `<Control />` are not controllable. |
| Engines / tanks / lights / RCS / decouplers / animations | `Core/Core*GameData.xml` (Propulsion, Electrical, Coupling, …) | `<EngineController>`, `<Tank>`/`<Mole>`, `<LightModule>`, `<ThrusterController>`, `<Decoupler>`, `<KeyframeAnimation>` | the module element names the readers/actuators bind to; no 4750 changes; 4826 adds only `<ConnectorRef>`/`<Aligned>` (the new symmetry connectors) + `<CombustionProcess>` entries; 4892 (rev 4884) migrates `<Combustion Id="…"/>` → `<Reaction Id="…">` and adds `<RoleAffinity>` on tanks (`PartGameData.xml`); 4939 (rev 4934) moves all `<Tank>` game data out of `PartGameData.xml` into `CoreFuelTankAGameData.xml` (identical element schema) and adds the `<FuelPort>` module — template *configuration* churn only, no module element gatOS binds changed. |
| **Substance / propellant display names** (`tanks/<n>/substance`, `srb/<n>/substance`) | `Core/Volatiles.xml`, `Core/SolidPropellants.xml` | `<Substance Id="Kerosene" DefaultPhase="Liquid">`, `<Substance Id="He" DefaultPhase="Gas">`, `<Substance Id="APCP" DefaultPhase="Solid">`, plus the new `<Color>` element | **rev 5095 changed the published strings.** The new `DefaultPhase` attribute drives `SubstanceTemplate.BuildPhaseName`: the default phase renders **bare** and non-default phases take a qualifier (`Gas` → `"X Vapor"`, `Liquid` → `"Liquid X"`, `Solid` → `"X Ice"`), replacing the old unconditional `"Solid "`/`"Liquid "`/`"Gaseous "` prefixes. Net: `"Liquid Kerosene"` → `"Kerosene"`, `"Solid APCP"` → `"APCP"`; gas-default substances keep `"Liquid O2"`/`"Liquid H2"`/`"Liquid CH4"`. gatOS passes the string through verbatim — no code change, but string-matching guest programs break. |
| Part template ids (dynamic add) | `Core/Core*GameData.xml` `PartGameData Id="…"` | e.g. `CoreCouplingA_Prefab_DockingPort1WA` | the string ids `ModLibrary.Get<PartTemplate>(id)` resolves (not used by `/sim` reads; reference). |
| **`thug_life` quad shaders** | `Core/Shaders/Mesh/UnlitMesh.{vert,frag}` | the `"UnlitMeshVert"`/`"UnlitMeshFrag"` `ShaderReference` keys `ThugLifeQuadRenderer.BuildPipeline` resolves via `ModLibrary.Get<ShaderReference>(...)` | the world-space quad reuses KSA's stock unlit-mesh shaders; if these keys/assets are renamed/removed the pipeline build fails (caught, feature self-disables). |
| **Sticker decal shader includes** | `Core/DefaultAssets.xml:367` (`<Shader Id="GridFrag" Path="Shaders/Grid.frag" />`); `Core/Shaders/Common/{Camera,Global,TextureSet,Extensions}.glsl` | `StickerDecalRenderer.ShaderIncludeDirectory()` resolves `ModLibrary.Get<ShaderReference>("GridFrag").ModPath` and takes only its **directory** — the shaders themselves are gatOS C# string constants, compiled by `ShaderModuleUtils.FromString` | gatOS writes its own GLSL but **includes KSA's**: `#include "Common/Camera.glsl"` (which includes `Global.glsl`) and `#include "Common/TextureSet.glsl"`. `shaderc` resolves an `#include` relative to the **directory of the debug name**, so the debug name must be a real path next to `Grid.frag`; the `GridFrag` asset is used purely to **discover that directory from the install** rather than hard-coding it. Renaming/removing the asset fails the pipeline build (caught, `renderer=degraded`); moving the `Common/` headers or changing their contents is a **silent** compile failure at the same point. |

---

## Render-internals references — `thug_life` (the deepest, highest-churn coupling) {#render-refs}

The `thug_life` cheat (`Game/Ksa/ThugLife/`, ported from `unscience`) is gatOS's **first custom GPU
rendering** and its **deepest coupling into KSA's render-pipeline internals** — render internals churn far
faster than the gameplay APIs the rest of the surface binds, so this set is **High churn** and the one most
worth re-verifying on any game update. It pulled in **new reference DLLs** and a project-level flag:

| Added to `gatOS.GameMod.csproj` | Why | Notes |
|---|---|---|
| `Brutal.Vulkan`, `Brutal.Vulkan.Abstractions`, `Brutal.Vulkan.Vma` | the Vulkan pipeline/descriptor/buffer/staging surface (`SimpleVkTexture`, `VkUtils.{UploadBufferToImage,StageAndUploadToBuffer}`, `DeviceEx.CreateSampler`, allocator/VMA staging pools) | `<Private>false</Private>`, condition-guarded on `$(KSAFolder)` like the other KSA refs |
| `Planet.Render.Core` | `Renderer` (Device/Allocator/DynamicStateInfo/ViewportState/Graphics), `RenderTechnique.CreateShaderStages`, `Presets`/`RenderingPresets`, `Program.{GetRenderer,OffscreenTarget,SetViewport}` (was `OffScreenPass` before 5168/rev 5154) | `<Private>false</Private>`, guarded |
| `Brutal.Memory` (was `Brutal.Core.Memory` before 5638/rev 5618) | unmanaged buffer/staging helpers for the GPU upload path | `<Private>false</Private>`, guarded |
| `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>` | `ThugLifeQuadRenderer` is `unsafe` (raw pointer work for the Vulkan buffer uploads / descriptor writes) | first use of `unsafe` in gatOS |

**Pipeline assumptions baked into `ThugLifeQuadRenderer.BuildPipeline`** (any of these moving silently
breaks the draw — re-verify live):
- Reuses KSA's stock unlit-mesh shaders via the `"UnlitMeshVert"`/`"UnlitMeshFrag"` `ShaderReference` keys
  (assets `Content/Core/Shaders/Mesh/UnlitMesh.{vert,frag}` — see the asset table above).
- Texture format `R8G8B8A8UNorm` (the sunglasses texture, built from a static 26×5 char grid in
  `ThugLifeTexturePattern` → `ThugLifeTextureFactory`).
- **Reverse-Z** depth convention and — **since 5168 (rev 5154)** — the
  **`Program.OffscreenTarget.SetupGraphicsPipeline(ref VkGraphicsPipelineCreateInfo)`** call that
  stamps the pipeline's attachment formats and MSAA sample count (the quad must be depth-tested and
  MSAA-resolved consistently with the scene).
  > **5168 BREAKING (rev 5154):** offscreen rendering moved off `VkRenderPass`/framebuffers onto
  > **Vulkan dynamic rendering**, and `Program.OffScreenPass` — together with the whole
  > `Core.RenderPassState`, `Core.DynamicRenderState`, `KSA.OffscreenTarget`, `KSA.RenderTarget` and
  > `KSA.Framebuffer` set — was **deleted**. `BuildPipeline` no longer sets `RenderPass`/`Subpass` or
  > builds its own `VkPipelineMultisampleStateCreateInfo`; it calls
  > `Program.OffscreenTarget.SetupGraphicsPipeline(ref info)` last, exactly as KSA's own
  > `GenericMeshRenderer`/`PartModelRenderer`/`PartModelGlass` do. That helper supplies
  > `VkPipelineRenderingCreateInfo` (colour/depth/stencil formats), forces `RenderPass = NullHandle`
  > and sets `RasterizationSamples` from the target — so the quad now **tracks** the engine's sample
  > count (including the new CMAA2 option, rev 5156) instead of hard-binding one. Beware the name
  > collision: the **new** `KSA.Rendering.RenderTarget` is an unrelated class that reuses the deleted
  > one's name. Verified `RenderMainPass` is still called inside `_offscreenTarget.BeginRendering(…)`
  > … `EndRendering(…)` (`KSA/Program.cs:4185/4226/4233`), so the postfix still draws into the scene
  > target.
  **5117 note (revs 5057/5058):** the alpha-to-coverage attachment became conditional
  (`OffscreenTarget.HasAlphaToCoverageAttachment` — MSAA-only — and its format was pinned to a new
  `OffscreenTarget.AlphaToCoverageFormat = R8UNorm`). This does **not** affect the quad: A2C is a
  transient attachment that is *not* a member of the offscreen render pass, whose
  `OffscreenTarget.CreateRenderPass` is still the same four attachments (resolve colour/depth + MSAA
  colour/depth), so the pipeline's single colour-blend attachment stays compatible. The rev 5058
  `SimplePipelineCreator` A2C stale-state fix is likewise out of reach — `BuildPipeline` supplies its own
  `VkPipelineMultisampleStateCreateInfo` instead of going through that creator.
- Draw injected via a Harmony postfix on `SuperMeshRenderSystem.RenderMainPass(IViewport, CommandBuffer)`
  (`KSA/SuperMeshRenderSystem.cs:364` since 5482; `RenderMainPass(CommandBuffer)` `:329`–`:347` before) —
  the runtime coupling, see
  [`ksa-runtime-coupling.md#thug-life-patch`](ksa-runtime-coupling.md#thug-life-patch).

Full anchor list: [`ksa-read-surface.md#thug-life`](ksa-read-surface.md#thug-life) (anchor math),
[`ksa-write-surface.md#thug-life`](ksa-write-surface.md#thug-life) (the seven actions),
[`../docs/KSA_INTEGRATION_MATRIX.md`](../docs/KSA_INTEGRATION_MATRIX.md) (render set).
**Re-verified (static) 2026-09-25 against `2026.9.22.5482`** (revs 5439–5481) — a heavy render window
(bucket rework, part render-data cache, present-wait, volumetric compositing) with **no re-bind of the
`thug_life` set**, but one compiler-invisible break next door in part paint:

- **`SuperMeshRenderSystem` buckets rebuilt around render passes + views (rev 5474).**
  `RenderCore.Systems.{MeshBucketSystem,ShadowBucketSystem,MeshBucketHandle,ShadowBucketHandle,
  IMeshBucketSystem}` are **deleted**; `MeshPassBucketSystem`, `MeshPassRenderer`, `PassId`, `ViewHandle`,
  `GlobalMeshBucketHandle` and `ArrayFreeListIndexPool` are new, and renderables now `Draw(ViewHandle)`.
  The quad's target became **`RenderMainPass(IViewport viewport, CommandBuffer commandBuffer)`** (`:364`),
  whose body delegates to `RenderPass(ViewHandle, PassId, …)`. Still exactly one overload (name-only
  lookup stays unambiguous); the postfix's `commandBuffer` parameter binds **by name** to argument 1.
  Three call sites, now passing `RenderedViewport` (`Program.cs:4496/4756/4964`). The new
  `drawCommandCount == 0` early return is inside `RenderPass`. `UseShadows`/`UseLightPrePass` became
  private per-view arrays; gatOS only named them in a comment.
- **Part render data moved into a per-tree cache (rev 5456)** — `PartTreeRenderData` (new, 1 529 lines)
  batches every part model per tree, caches matrices/state bits/wetness/dents and re-emits them per
  viewport in `Compose`/`ComposeDynamic`/`ComposeGlass`. This is what broke part paint and retired the
  IVA editor postfix ([`#5482-pass`](#5482-pass)); it does **not** touch the quad, which builds its own
  buffers and reads `Part.{PositionEgo,Asmb2Ego,MatrixAsmb2Ego}` / `Vehicle.GetMatrixAsmb2Ego`
  (signatures unchanged, lines moved). Part pose/scale setters now also raise
  `PartTreeRenderData.InvalidateTransforms()` (`Part.cs:1243`).
- **Unchanged:** `KSA.Rendering/RenderTarget.cs` (`ResolveAttachments(CommandBuffer,bool)` `:315`,
  `SetupGraphicsPipeline` `:356`), `UnlitMesh.{vert,frag}`, `Common/{Shared,Camera,TextureSet,Global}.glsl`,
  `DefaultAssets.xml`, `GameViewport`/`ViewportBase`/`IViewport`/`ViewportRegistry`, depth format
  `D32SFloat` (`Program.cs:795`), and every Brutal Vulkan binding (no Brutal decomp diff). `Lighting.glsl`
  changed (rev 5472 BRDF roughness) but neither `UnlitMesh` nor the sticker shaders include it.
- **Display / stickers:** `RenderGame` tail unchanged through the final `End()` (`:4871`); sticker resolve
  call sites moved to `:4531/:4821/:4849/:4972`. Rev 5443 added `VK_KHR_present_wait`/`present_id` frame
  pacing (`Renderer.WaitForPreviousPresent`, default `FrameQueueLimit.OneFrame`); `MaxFramesInFlight`
  stays 2. Rev 5458 deep-composites volumetric exhausts with clouds/trails/explosions, and rev 5446 lets
  trails/explosions render on airless bodies and with clouds off — separate compute/composite passes that
  the quad and decal do not share.

Prior stamp — **Re-verified (static) 2026-08-23 against `2026.8.22.5348`** (revs 5262–5348, 85 commits) — the
render set survived a heavy render-internals window with **no compile break and no re-bind**:

- **`KSA.Rendering/RenderTarget.cs` is untouched.** `ResolveAttachments(CommandBuffer)` and
  `SetupGraphicsPipeline` are identical, so both the `gatos.stickers` postfix target and the quad's
  pipeline-format handshake hold. `KSA/RenderingPresets.cs` and
  `Brutal.VulkanApi.Abstractions/Presets.cs` (reverse-Z depth, blend, rasterization presets) are
  likewise untouched.
- **`Content/Core/Shaders/Mesh/UnlitMesh.{vert,frag}` and `Common/Shared.glsl` are untouched** —
  push-constant layout, vertex inputs and the single combined-image-sampler binding all still match
  the `thug_life` pipeline. `Shared.glsl` does **not** include `Global.glsl`, so the lighting-UBO
  rework below cannot reach the quad at all. `Grid.{vert,frag}` untouched (the sticker include
  directory's discovery asset).
- **`SuperMeshRenderSystem.RenderMainPass(CommandBuffer)` is still exactly one overload**, so both
  gatOS lookups (Apply and Remove) stay unambiguous. Its body is now wrapped in
  `using (commandBuffer.TagRegion(Profiler.GpuTag.MeshRendererV2))`; a Harmony postfix runs *after*
  the `finally`, so the quad draws are attributed **outside** that GPU tag. **Profiler attribution
  only — no mis-draw, and the patch still installs.**
- **The `Program.RenderGame` transpiler still lands.** The new tail is
  `_screenshotCapture.OnRenderGameSwapchainGrab(…); Profiler.Gpu.EndFrame(commandBuffer2);
  commandBuffer2.End();` — `EndFrame` is not named `End` and `Profiler` is in namespace `KSA`, so both
  transpiler filters reject it; the new `TagRegion` `using` blocks emit `GpuRegion.Dispose()`, never an
  inlined `End`. `codes[callIdx-1]` is still the `ldloc` of `commandBuffer2`, and
  `VkDeviceExtensions.End<T>` is zero-diff.
- **Vulkan 1.3 → 1.4 (rev 5315) is a no-op for gatOS.** It declares no API version, no extensions and
  no features, and reuses `Program.GetRenderer().Device`; `ShaderModuleUtils` maps 1.4 to SPIR-V
  **`_1_6` — the SPIR-V target is unchanged**, so the runtime-compiled sticker GLSL and the
  `UnlitMesh*` shaders produce the same SPIR-V, and every Vulkan struct gatOS fills is unchanged.
  *Environment note only:* the mod now inherits a Vulkan 1.4 device requirement.
- **The lighting-UBO reshape (rev 5301) is safe by construction.** `UboLightingData` swapped four
  portrait-light arrays for 16-entry forward-light arrays and `Global.glsl` matched, growing the UBO
  stride. gatOS compiles its GLSL **at runtime against the shipped headers** and takes the dynamic
  offset from `GlobalShaderBindings.DynamicOffset(…)`; the fields its shader reads
  (`global.camera.*`, `global.lighting.{sunPosition,planetColor,sunColor}`) are the struct's leading
  members and are untouched. Re-verify live only because a **stale SPIR-V cache** would be fatal.
  Per-viewport light modes (`Viewport.LightMode : EViewportLightMode`, +4 lines) evaluate to exactly
  the previous hardcoded `UseShadows`/`UseLightPrePass` constants.
- **NEW coupling — `UiCoverageMaskSystem` (rev 5283).** Not a render-*set* break, but the one render
  change this pass that reached a gatOS feature: it stamps the reverse-Z near plane into the pre-pass
  depth under opaque ImGui UI, which `/sim/display` was capturing as black chrome. Closed by a Harmony
  prefix on `GameSettings.UiPixelCulling()` — see [`#5348-pass`](#5348-pass) C1 and
  [`ksa-runtime-coupling.md#threading-phases`](ksa-runtime-coupling.md#threading-phases).
- Also cleared: `PartModel.AddInstance` gained a `viewport == Program.MainViewport` guard (rev 5308) —
  same signature, still one overload, so the positional `__0`/`__1` args bind and the narrowing is
  *helpful*; `Utils.{Begin,End}GpuDebugLabel` were **deleted** (rev 5300, replaced by `TagRegion`) and
  gatOS never called them; the rev-5288 clutter GPU repack and the revs-5287/5289 exclusion-mask
  descriptor growth do not reach `ClutterTextureBridge` (it only swaps a bindless descriptor) or
  `StickerDecalRenderer` (it reconstructs the surface from the resolved depth buffer); and the
  multi-viewport leak audit found **no gatOS injection leaks** — `RenderMainPass` call count is still
  3 and `ResolveAttachments` still 3. ⚠️ One claim in the `thug_life` anchors **became false**: crew
  portrait viewports are no longer always `Visible` (revs 5276/5295 gate them on
  `GameSettings.ShowCrewPortraitCameras()` and occupancy), so the `Cameras & Crew` pass bit simply goes
  unused; `Program.GetCrewPortraitViewport(0|1)` and `_crewPortraitViewportStart = 4` are unchanged, so
  `ThugLifeManager.CurrentPassBit()` still classifies correctly.

Prior stamp — **Re-verified (static) 2026-08-01 against `2026.8.3.5117`**: `SuperMeshRenderSystem.cs` is
**byte-identical** across the whole 5018→5117 window (so `RenderMainPass` and the postfix target are
untouched); `Program.OffScreenPass` and `OffscreenTarget.CreateRenderPass` unchanged; the
`UnlitMeshVert`/`UnlitMeshFrag` keys still resolve (`NavBallRenderer` uses the same pair) and
`RenderingPresets.ReverseZDepthStencil.DepthTestWrite` is intact — see the A2C note above for the one
render-side change that *looked* relevant and is not. Prior stamp — **Re-verified
(static) 2026-07-22 against `2026.7.8.4980`**: `RenderMainPass(CommandBuffer)` and its body
**identical** — the whole `SuperMeshRenderSystem.cs` diff is the cascaded-shadow rework
(`RenderShadowPass` gained an `int cascadeIndex` param, depth pipelines an int push-constant, PBR
pipelines a CSM-filter fragment specialization constant, ID 10) and none of it touches the main color
pass; `Program.OffScreenPass` (`:403`), `ColorFormat=R16G16B16A16SFloat`,
`SampleCount=GameSettings.GetSampleCount()`, reverse-Z and `CreateRenderPass(Clear, Load)` all
unchanged; `UboVesselData`'s new navball-marker float4s and `MeshDrawContext`/`MeshRenderTechnique`'s
cascade-index plumbing never reach the quad's own pipeline/descriptors; `Part` ego members
(`PositionEgo`, `Asmb2Ego`, `Asmb2VehicleAsmb`) untouched. ⚠ New (rev 4942): the scaled-screenshot
path (`GameSettings.SampleCountOverride` + `RebuildRenderer`) can transiently rebuild the renderer at
1 sample while the quad pipeline (built once, no rebuild listener) still assumes the old
`OffScreenPass.SampleCount` — see
[`ksa-runtime-coupling.md#thug-life-patch`](ksa-runtime-coupling.md#thug-life-patch). **Re-verified
(static) 2026-07-16 against `2026.7.6.4939`**: `SuperMeshRenderSystem.cs` entirely untouched by the
4892→4939 diff (`RenderMainPass(CommandBuffer)` at `:329`), the `UnlitMesh.{vert,frag}` assets + the
`"UnlitMeshVert"`/`"UnlitMeshFrag"` `DefaultAssets.xml` keys unchanged (the DefaultAssets churn is
particle/volumetric-trail/ground-clutter shader keys), `Program.OffScreenPass`/`SampleCount` unchanged,
and the new screenspace-particle + volumetric-plume-trail renderers (revs 4894–4932) are mid-frame
compute/composite passes that do not alter the main render pass the quad draws in.
`RenderCore.Mesh/SimpleVkMeshAtlas`'s bounding-sphere-radius fix affects game-mesh culling only (the
quad builds its own vertex buffers). **Re-verified
(static) 2026-07-14 against `2026.7.5.4892`**: `SuperMeshRenderSystem.cs` untouched by the 4826→4892
diff (`RenderMainPass(CommandBuffer)` intact), `UnlitMesh.{vert,frag}` assets + the
`"UnlitMeshVert"`/`"UnlitMeshFrag"` `DefaultAssets.xml` keys unchanged (the DefaultAssets churn is
particle-updater shader renames), `Program.OffScreenPass`/`SampleCount` unchanged, reverse-Z
*perspective* path unchanged (`CreateOrthographicReverseZ` is a new additive helper for the editor's
new ortho camera), and `SimplePipelineCreator.AlphaToCoverageEnable` (new, default `false`) matches the
prior multisample behavior — gatOS builds its pipeline without SPC anyway. The 4861–4864/4886–4889
ground-clutter multi-material overhaul does not touch the quad's pipeline. **Verified
`2026-06-28` against `2026.6.9.4750`; re-verified (static) 2026-07-03 against `2026.7.3.4826`**:
`RenderMainPass(CommandBuffer)` byte-identical (the `SuperMeshRenderSystem.cs` diff only swaps
`AddMacroDefinition` overloads in `Setup*Renderers`), the `UnlitMesh.{vert,frag}` assets and
`"UnlitMeshVert"`/`"UnlitMeshFrag"` keys unchanged, `Program.OffScreenPass`/`RenderPassState` unchanged,
and the `Part` ego members untouched by the `Part.cs` symmetry churn. The 4826 shader-compiler churn
(`Brutal.ShaderCApi` delegates, `GlobalShaderBindings` "Frost" global binding, the new
`NormalTextureForSampling` pre-pass G-buffer) does not reach the quad's own descriptor set/pipeline.
Vulkan render-pass *compatibility* at draw time is only provable live — render
internals are not as reliably changelog-covered as the gameplay APIs, so this set leans on the
build-as-alarm + live re-verification (`docs/VALIDATION.md`).

---

## Subsystem → decomp/asset quick map

When a changelog line mentions a subsystem, open these. (Decomp paths relative to `current/decomp/`.)

| Subsystem | Decomp source(s) | Content XML | gatOS scope page |
|---|---|---|---|
| Vehicle core / control / throttle / situation / teleport | `KSA/Vehicle.cs` | (vehicle-wide) | reads, writes, runtime |
| Orbits / patches / encounters | `KSA/Orbit.cs`, `KSA/PatchedConic.cs`, `KSA/Encounter.cs` | — | reads |
| Celestials / system / atmosphere / ocean | `KSA/Celestial.cs`, `KSA/StellarBody.cs`, `KSA/CelestialSystem.cs`, `KSA/IParentBody.cs`, `KSA/AtmosphereReference.cs`, `KSA/OceanReference.cs` | `Planets/…` | reads |
| Time / warp / universe / solver hook | `KSA/Universe.cs` | — | reads, runtime |
| Engines | `KSA/EngineController.cs`, `KSA/EngineControllerState.cs` | `Core/CorePropulsion*GameData.xml` | reads, writes |
| Tanks / resources | `KSA/Tank.cs`, `KSA/Mole.cs` (gas branch + `ContainerPressure` since 5707), `KSA/TankGeometry.cs` (`RatedPressure`), `KSA/PartTree.cs` (`GetCandidateMixes`, fuel-line donors) | `Core/…`, `Core/Materials.xml` (wall strength → rated pressure) | reads |
| **Electrical (power/battery/solar/gen)** | `KSA/Battery.cs`, `KSA/SolarPanel*.cs`, `KSA/Generator*.cs`, `KSA/PowerConsumerState.cs`, **`KSA/Joules.cs`, `KSA/Watts.cs`, `KSA/EnergyReference.cs`, `KSA/PowerReference.cs`** | `Core/CoreElectricalAGameData.xml` | reads ✅ (G2: now W) |
| **Docking** | `KSA/DockingPort.cs`, `KSA/InputEvents.cs` | `Core/CoreCouplingAGameData.xml` | reads ✅, writes ✅ (G1 fixed) |
| Flight computer / attitude / burn | `KSA/FlightComputer.cs`, `KSA/BurnTarget.cs`, `KSA/NavBallData.cs` | — | writes |
| Staging / sequences | `KSA/SequenceList.cs` | `Core/…` | writes |
| Lights | `KSA/LightModule.cs`, `KSA/Light.cs`, `KSA/FloatReference.cs`, `KSA/ColorRgbReference.cs` | `Core/CoreElectricalAGameData.xml` | reads, writes |
| RCS / thrusters | `KSA/ThrusterController.cs` | `Core/…` | reads, writes |
| Decouplers | `KSA/Decoupler.cs` | `Core/CoreCouplingAGameData.xml` | reads, writes |
| Animations / solar deploy | `KSA/KeyframeAnimationModule.cs`, `KSA/SolarTracker.cs` | `Core/…` | reads, writes |
| Camera / menu hooks | `KSA/Program.cs`, `KSA/Camera.cs` | — | writes, runtime |
| **Audio (FMOD playback — `/sim/audio`)** | `KSA/GameAudio.cs` (`System`, `GetChannelGroup`, the in-memory `CreateFmodSound` recipe), `KSA/ChannelGroupType.cs`; `Brutal.FmodApi/{Fmod,Mode,TimeUnit,CreateSoundExInfo,Sound,Channel,ChannelGroup}.cs` — **new `Brutal.Fmod.dll` reference** (`<Private>false</Private>`, condition-guarded like the rest) | — | writes ([`ksa-write-surface.md#audio`](ksa-write-surface.md#audio)); Low churn (FMOD Core P/Invoke mirrors upstream FMOD 5) |
| **Render internals (`thug_life` quad)** | `KSA/SuperMeshRenderSystem.cs`, `KSA/Program.cs` (`GetRenderer`/`OffScreenPass`/`SetViewport`), `KSA/Camera.cs`, `KSA/Part.cs` (ego transforms); **Planet.Render.Core**, **Brutal.Vulkan(.Abstractions/.Vma)**, **Brutal.Core.Memory** | `Core/Shaders/Mesh/UnlitMesh.{vert,frag}` | reads (anchor math), writes (actions), runtime (render postfix) — **deepest / highest-churn coupling**; see [render refs](#render-refs) |
| **Render internals (sticker decals — `/sim/paint/stickers`)** | `KSA.Rendering/RenderTarget.cs` (`ResolveAttachments`, `DepthImage`, `ColorImage`, `Extent`), `KSA/GridPass.cs` (the pass this is a port of), `KSA/Program.cs` (`OffscreenTarget`/`RenderedViewport`/`MainViewport`/`SetViewport`/`ResourceFrameIndex`/`PointClampedSampler`/`ColorFormat`/`GetRenderer`), `KSA/GlobalShaderBindings.cs`, `KSA.Rendering/{BarrierBatch,ImageBarrierInfo}.cs`, `RenderCore.Systems/BindlessTextureLibrary.cs`, `RenderCore/{ShaderModuleUtils,VkUtils}.cs`, `KSA/{Celestial,Vehicle,Part,Camera,Cursor,Ray}.cs` (anchors + picking) | `Core/DefaultAssets.xml` (`GridFrag`, for the include directory only), `Core/Shaders/Common/{Camera,Global,TextureSet}.glsl` | reads ([`ksa-read-surface.md`](ksa-read-surface.md)), writes ([`ksa-write-surface.md#stickers`](ksa-write-surface.md#stickers)), runtime ([`ksa-runtime-coupling.md#stickers-patch`](ksa-runtime-coupling.md#stickers-patch)) — gatOS's **second** render-thread draw injection; see [sticker assets](#sticker-assets) |
| **IVA cabin physics (`/sim/debug/iva`)** | `KSA/Part.cs` (SubPart transforms + `MatrixAsmb2VehicleAsmb`), `KSA/PartModelModule.cs` + `KSA/PartModel.cs` (the `Internal` interior classifier), `KSA/MeshReference.cs` (`PositionCompare` triangle soup), `KSA/Vehicle.cs` (accelerometer/rates/CoM), `KSA/IVASeat.cs`, `KSA/Viewport.cs`; **BepuPhysics + BepuUtilities** (gatOS's own `Simulation`, never `ConstraintSim`). Context for *why* not the game's solver: `KSA/ConstraintSim.cs`, `KSA/NarrowPhaseCallbacks.cs`, `KSA/VehicleUpdateTask.cs` | `Core/CoreIVASpaceAGameData.xml`, `Core/CoreIVAPropAAssets.xml`, `Core/CoreCommandAGameData.xml` (the collider blob that rules out the game's sim), `Core/defaultvehicles/Gemini7/vehicle.xml` (the shipped prop set) | reads ([`ksa-read-surface.md#iva-physics`](ksa-read-surface.md#iva-physics)), writes ([`ksa-write-surface.md#iva-physics`](ksa-write-surface.md#iva-physics)), runtime ([`ksa-runtime-coupling.md#iva-cabin-sim`](ksa-runtime-coupling.md#iva-cabin-sim)) — **no Harmony patch, no game-solver mutation** |
| **FX editors — terrain / clouds (`/sim/debug/{terrain,clouds}`)** | `KSA/PlanetRenderer.cs` (`PlanetUbo`/`MeshUbo`, `_renderUboMap`/`_meshUboMap`, `_tessellationRange`, the Terrain Editor UI), `KSA.Rendering.Planet/PlanetTessellation.cs` (compute tessellation, new at 5707), `KSA/PlanetFrustumCulling.cs`; `KSA.Atmosphere.Rendering/{CloudRenderer,CloudLayerRenderData,CloudShadowsRenderer}.cs` | `Core/Shaders/Planet/{ComputeTessellation.comp,PlanetTessEvaluation.tese}`, `Core/Shaders/Common/Planet.glsl` | writes, runtime |
| Numerics | `Brutal.Numerics/` (decomp), `Brutal.Numerics.dll` (was `Brutal.Core.Numerics.dll` before 5638) | — | runtime |

---

## Version-diff method (concrete)

1. **Changelog scan** — the commit log lives at `…/ksa-game-assemblies/current/version.json` (`commits[]`,
   each with `rev`, `date`, `author`, `lines[]`). Read it; flag any line matching a subsystem above.
   ⚠️ **Check `fromRevision` first**: the log can be *incremental* (the 4826 checkout only covers
   4824→4826, leaving 4751–4823 unlogged). If `fromRevision` > the previous baseline's `toRevision`,
   the changelog is gapped — fall back to a full tree diff
   (`git diff --no-index <prev>/current/decomp <new>/current/decomp`) as the discovery mechanism.
2. **Decomp diff** — for each flagged subsystem, compare the file in both trees:
   ```
   …/ksa-game-assemblies/current/decomp/KSA/<File>.cs            (new)
   …/ksa-game-assemblies_<old>/current/decomp/KSA/<File>.cs      (old)
   ```
   Look for renamed members, changed field **types** (e.g. `Joules`→`Watts`), changed method
   **signatures**, and new gating (e.g. `IsControllable`).
3. **Asset diff** — for value/unit questions, compare the Content XML (field names + unit attributes like
   `Ns=`/`J=`/`W=` make unit changes obvious).
4. **Build** — `dotnet build gatOS.GameMod` against the new `dll/` to get the compile-break work list.
   Iterate to green: Roslyn hides body-phase errors behind any outstanding declaration-phase error.
5. **Binary-level member-surface diff** (added 2026-08-23, `#5348-pass`) — the build is an alarm, not
   a survey, and the decomp can lag the shipping DLLs. Extract every external TypeRef from the built
   `gatOS.GameMod.dll`, then dump each referenced type's full member surface (public + non-public,
   declared-only) from **both** `dll/` sets via `MetadataLoadContext` and diff the two dumps. This is
   what proves the reflection accessors and Harmony targets resolve against the **real** assemblies
   rather than the decomp's approximation of them. At 5348: 481 TypeRefs, 470 resolvable,
   **63 changed shape** — with zero compile breaks.
6. **Runtime seam test** (added 2026-09-25, `#5482-pass`) — for a new or moved compiler-blind binding
   (private Harmony target, nested-type parameter bound as `object`, `FieldRef`), *execute* it against
   the shipping IL instead of only resolving it. `KSA.dll` ships IL-only (check that
   `CorHeader.ManagedNativeHeaderDirectory.Size == 0`, i.e. no ReadyToRun) but x64-flagged; on a
   non-x64 host, copy the DLL set to a scratch dir and rewrite only the 2-byte COFF `Machine` field to
   the host architecture (e.g. ARM64 `0xAA64`) — the IL is untouched. Load gatOS.GameMod.dll + that copy
   in a throwaway console app sharing Harmony 2.4.2, call gatOS's own resolve/apply/remove entry points
   via reflection, and invoke the patched KSA method on `RuntimeHelpers.GetUninitializedObject` instances
   when its body only reads plain fields. Scratch only — never ship or build against the patched copy.
7. **Record** — update the `[KsaAnchor]`s, this `scope/` folder, the matrix, the SPEC, and re-run
   `docs/VALIDATION.md`.

The applied 4680→4750 result: [`../plans/FIX_CURRENT_GAPS_PLAN.md`](../plans/FIX_CURRENT_GAPS_PLAN.md).
The applied 4750→4826 result: clean pass, no code changes — recorded in the checkout table above, the
[read](ksa-read-surface.md#4826-findings) / [write](ksa-write-surface.md) 4826 findings sections, and
the matrix header; live re-check items in [`../docs/VALIDATION.md`](../docs/VALIDATION.md).
The applied 4826→4892 result: clean pass, no code changes — recorded in the pass paragraph above, the
[read](ksa-read-surface.md#4892-findings) / [write](ksa-write-surface.md#4892-findings) 4892 findings
sections, and the matrix header; live re-check items in [`../docs/VALIDATION.md`](../docs/VALIDATION.md).
The applied 4892→4939 result: clean pass, no code changes — recorded in the pass paragraph above, the
[read](ksa-read-surface.md#4939-findings) / [write](ksa-write-surface.md#4939-findings) 4939 findings
sections, and the matrix header; live re-check items in [`../docs/VALIDATION.md`](../docs/VALIDATION.md).
Since the assemblies checkout is a git repo holding every drop, prefer `git diff <oldCommit>..<newCommit>`
inside it over the two-checkout `--no-index` diff.
# Paint assets at 2026.8.19.5261

Required shader reference/path: `MeshIndirectFrag` / `MeshIndirect.frag`. Optional raytraced:
`MeshIndirectRaytracedFrag` / `MeshIndirectRaytraced.frag`. Both must contain the `vec3 sampledColor`
anchor, `inStateFlags`, and `gammaToLinear`. EVA clones reconstruct standard `PbrMaterialReference`
assets and KSA's generated `*_FurMaterial` recipe. These are high-churn assets; re-audit the complete
checklist in `plans/PAINT_ASBUILT.md` on every KSA revision.

# Clutter texture assets at 2026.8.22.5348 {#clutter-assets}

Decoding rides KSA's own texture stack, not a gatOS decoder: `Brutal.TextureApi.TextureLoader`
dispatches `LoadFromMemory(bytes, FormatType, settings)` to one of three loaders by the extension its
`FormatType` maps to — `Brutal.TextureApi.Stb` (png/jpg/bmp/hdr/tga), `Brutal.TextureApi.Ktx`
(ktx/ktx2), `Brutal.TextureApi.Gli` (dds/kmg). That is exactly the container set gatOS sniffs at
commit, and it is why cleanup is a three-way type switch: `ITexture` is neither `IDisposable` nor
finalized, and only the concrete `StbTexture`/`KtxTexture`/`GliTexture` expose `Destroy()`. Settings
come from `RenderCore.TextureAsset.LoadOptions(VkFormat.R8G8B8A8UNorm, KtxTranscodeFmt.Rgba32)`,
which returns the **two-element pair** the loaders pick from — an stb `LoadSettings` whose
`ForceChannels` is derived from the VkFormat (4, so a 3-channel PNG cannot decode to the widely
unsupported `R8G8B8_UNorm`) and a ktx `LoadSettings` carrying `SuperCompressionTranscodeFormat`. That is the exact
pair `TextureReference.DoLoad` falls back to for the game's own assets when no `TextureManifest`
overrides `Format`/`SuperCompressionBlockFormatFamily`.

> **⚠️ Correction (2026-08-23, C4). The content layout this section previously described does not
> exist — in *either* build.** It claimed the override targets were an inline
> `<Material Id="EarthGrassClutterMaterial"><Diffuse Id="EarthGrassClutterDiffuse" …/>` chain under
> `<GroundClutter><Ecotype Name="Grass">` in `Content/Core/Astronomicals.xml`, and that those
> `Id` attributes were the `TextureReference.GetRealId()` strings a `bind` names. **That block is
> present in the XML but is never deserialized**: `ClutterEcotypeReference.MaterialReferences` is
> `[XmlIgnore]` and is repopulated wholesale from `ClutterObjects → Lods → MaterialReferences` by
> `PopulateMaterialReferences()`. No `EarthGrassClutterDiffuse`-style id ever reaches the runtime.
> This was not a 5348 regression; the description was wrong on 5261 too, and acting on it is what made
> the feature inert (see [`#5348-pass`](#5348-pass) C4).

**The real override targets** are the `GroundClutterMaterial` assets in
`Content/Core/GroundClutter/{Grass,GenericRock,EarthTrees}Assets.xml` — autogenerated from the source
`.glb`s and reached at runtime through the `ClutterObject` → `LODs` → `<Material Id="…"/>` chain. The
*material* element carries an `Id` (e.g. `<GroundClutterMaterial Id="Grass">`); its **texture child
elements do not**:

```xml
<GroundClutterMaterial Id="Grass">
  <Diffuse       Path="Textures/Planets/Earth/GroundClutter/Grass_Diffuse.ktx2"   Category="Terrain" />
  <Normal        Path="Textures/Planets/Earth/GroundClutter/Grass_Normal.ktx2"    Category="Terrain" />
  <AoRoughMetal  Path="Textures/Planets/Earth/GroundClutter/Grass_Pbr.ktx2"       Category="Terrain" />
  <Opacity       Path="Textures/Planets/Earth/GroundClutter/Grass_Opacity.ktx2"   Category="Terrain" />
  <Thickness     Path="Textures/Planets/Earth/GroundClutter/Grass_Thickness.ktx2" Category="Terrain" />
  …
</GroundClutterMaterial>
```

`Path=`-only, every one of them, in all three files
(`grep -cE '<(Diffuse|Normal|Opacity|Thickness|AoRoughMetal|Alpha)[^>]*Id=' *Assets.xml` → **0**).

**So the catalog is keyed on `TextureReference.LocalPath`, not `Id`.** `LocalPath` *is* that XML
`Path` attribute — e.g. `Textures/Planets/Earth/GroundClutter/Grass_Diffuse.ktx2`. It is
install-independent, unique per asset, and space-free, which the space-separated `clutter` listing and
`bind` line require. One `KeyOf(TextureReference)` helper
(`Game/Ksa/Paint/ClutterTextureBridge.cs`) is used by **both** the discovery walk and
`Match`/`ResolveStock`, so the two cannot diverge.

**Why not `Id`.** `TextureReference.GetRealId()` returns `Id` only when `SerializedId.IsReferenceable`,
and `SerializedId.OnDataLoad` sets that flag **only** if the XML supplied an `Id=` attribute —
`IsReferenceable = !string.IsNullOrEmpty(Id)`. For a `Path=`-only element it is false, and
`FileReference.OnDataLoad` then assigns `Id = ModPath`, an **absolute machine path**. Keying on `Id`
would therefore differ per install *and* leak the user's filesystem into `/sim`.

The slot set the walk covers is `{Diffuse, Normal, PBRMap, OpacityMap, ThicknessMap, AlphaMap}`;
`AlphaMap` (`[XmlElement("Alpha")]` on `PbrMaterialReference`) is **new at 5348** and no stock clutter
material authors one yet, so it is normally absent from the listing. One material shared across
ecotypes is exactly what `used_by` warns about. These paths are **content, not API**: a rename or a
removal (rev 5263 commented out `TreeType13/14/15`, taking `Tree12Cards`/`Tree13Cards`/`Tree14Cards`
and their 15 slots out of the walk) breaks saved bindings as a `Failed` row or an ENOENT at bind time,
never a crash — and bindings are session-only, so there is nothing to migrate. Re-audit with the
checklist in
[`plans/GATOS_CUSTOM_CLUTTER_TEXTURES_PLAN.md`](../plans/GATOS_CUSTOM_CLUTTER_TEXTURES_PLAN.md).

> **Trap recorded, not acted on:** `GroundClutterMaterialReference.PopulateShaderMacrosFromFlags`
> **gained a second overload** in 5348. gatOS calls neither, but a future `AccessTools.Method` on it by
> name alone would now throw `AmbiguousMatchException`.

# Sticker assets at 2026.8.19.5261 {#sticker-assets}

Sticker decals ship **no asset of their own**: both shaders are C# string constants in
`StickerDecalRenderer` (`VertexShader`, `FragmentShader`), compiled at pipeline build by
`ShaderModuleUtils.FromString(device, utf8, stage, null, debugName)`. A null `CompileOptions` uses
`ShaderModuleUtils`' own defaults, which already carry the device's Vulkan/SPIR-V target **and the
default include callbacks** (`RenderCore/ShaderModuleUtils.cs:16-22`). What they depend on is
therefore KSA's *shipped GLSL headers and descriptor-set layout*, not KSA's shipped shader programs.

**The `GridFrag` trick.** `shaderc` resolves an `#include` relative to the **directory of the
requesting source's debug name** (`Brutal.ShaderCApi/ShaderC.cs:253`,
`Utf8.Path.Combine(GetDirectoryName(requestingSource), source)`), and gatOS's shaders are strings
with no file on disk. `StickerDecalRenderer.ShaderIncludeDirectory()` therefore resolves
`ModLibrary.Get<ShaderReference>("GridFrag")` (declared at
`Content/Core/DefaultAssets.xml:367` — `<Shader Id="GridFrag" Path="Shaders/Grid.frag" />`) and takes
**only `Path.GetDirectoryName(reference.ModPath)`**, i.e. the install's real `…/Shaders/` directory.
The debug names passed to the compiler are then `…/Shaders/gatos_sticker.vert` and `.frag` — files
that do not exist, but whose *directory* does. The asset's content is never read. The name must also
be **NUL-terminated**, because the include resolver reads it as a C string (the same requirement
`Game/Ksa/Paint/PartPaintPatches.cs:56-59` documents). If the `GridFrag` id is renamed or dropped,
the pipeline build throws at install and the feature reports `renderer=degraded` — it does not crash.

**GLSL headers included from KSA** (a content change here is a *silent* compile failure at the same
point, so re-read them on any shader-asset churn):

| Header (`Content/Core/Shaders/Common/`) | What the sticker shaders take from it | Break impact |
|---|---|---|
| `Camera.glsl` (→ `#include "Global.glsl"`) | `global.camera.{viewProjection,inverseProjection,inverseView}` for the vertex transform and the reverse-Z scene-position reconstruction; `global.lighting.{sunPosition,sunColor,planetColor}` for the shading term | a member rename/reorder inside the `Camera`/`GlobalLighting` UBO structs breaks the compile (caught) or, worse, silently reinterprets a field |
| `Global.glsl:144` | the `layout(set = SET_GLOBAL, binding = 0) uniform Global { Camera camera; GlobalLighting lighting; Celestial celestial; Vessel vessel; } global;` block — **set 0 with a dynamic offset per viewport** | the pipeline layout's set 0 is `GlobalShaderBindings.DescriptorSetLayout` and the draw binds it with `GlobalShaderBindings.DynamicOffset(Program.MainViewport.Index)`; a layout change desynchronises both |
| `TextureSet.glsl` | `SAMPLE_TEXTURE(texID, samplerID, uv)` over `globalTextures[]`/`samplers[]`. gatOS `#define SET_TEXTURE 2` **before** the include (the header defaults it to 1), so the bindless table is set 2 | the macro/array names and the `SET_TEXTURE` override are load-bearing; sampler slot **0** is assumed to be the library's linear-clamped, full-mip sampler (`BindlessTextureLibrary.cs:127-130`) |
| `Extensions.glsl` (via `TextureSet.glsl`) | the non-uniform-indexing extension pragmas the bindless table needs | transitive; breaks the compile if removed |

> **5348 note (rev 5301).** `GlobalLighting` *did* reshape — four portrait-light arrays became
> 16-entry forward-light arrays and `Global.glsl` matched, growing the UBO stride. The sticker shaders
> are unaffected **by construction**, not by luck: they are compiled at runtime against the shipped
> headers, they bind set 0 with `GlobalShaderBindings.DynamicOffset(...)` rather than a computed
> stride, and the members they read (`global.camera.*`,
> `global.lighting.{sunPosition,sunColor,planetColor}`) are the leading members and are untouched. The
> residual risk is a **stale SPIR-V cache**, which is a live check, not a static one.

**Descriptor-set order is baked into the GLSL** — set 0 = KSA's global UBO block (`SET_GLOBAL`
defaults to 0), set 1 = our scene-depth `sampler2D`, set 2 = KSA's bindless table (`SET_TEXTURE` is
`#define`d to 2) — so `BuildPipelineLayout`'s three-element `setLayouts` span must stay in exactly
that order. The bindless table is declared `UpdateAfterBind | PartiallyBound`
(`RenderCore.Systems/BindlessTextureLibrary.cs:95-99`), which is what makes it legal for our shader
to index a slot the game never touches, and for the binder to write a slot while command buffers
referencing other slots are in flight.

**Other build-time assumptions** (all in `BuildPipeline`, any of them moving silently breaks the
draw — re-verify live): `Program.Instance.ColorFormat` is the format the main offscreen target is
constructed with (`KSA/Program.cs:1427`), i.e. **`R16G16B16A16_SFLOAT`**, and the pass declares it
itself rather than calling `SetupGraphicsPipeline` — it draws *after* the resolve, into the
single-sample output image, with **no depth attachment at all**;
`Presets.{InputAssembly.TriangleList,Rasterization.Fill.CullFront}` (front faces culled so the box
still covers its footprint when the camera is **inside** it — the same reason KSA draws the planet
with `CullFront`, `KSA/PlanetRenderer.cs:1528`); `RenderingPresets.{ReverseZDepthStencil.NoDepthTest,
BlendState.BlendColorAlphaOver}`; `Renderer.{Device,DynamicStateInfo,ViewportState}`. The push block
is fixed at **112 bytes** and asserted against `sizeof(StickerPush)` at build time, inside the 128-byte
Vulkan minimum. Modules gatOS compiles are **gatOS's** to destroy (unlike `ModLibrary`'s), which
happens as soon as the pipeline holds the code.

**No new reference DLL and no csproj change at all.** Stickers reuse the
`Brutal.Vulkan(.Abstractions/.Vma)`, `Planet.Render.Core`, `Brutal.Memory` (ex-`Brutal.Core.Memory`) and
`<AllowUnsafeBlocks>` set the `thug_life` quad already pulled in ([render refs](#render-refs)), the
`Brutal.ShaderC` reference vehicle paint already needed (namespace `Brutal.ShaderCApi`, for
`ShaderException`), and the `Brutal.Texture`/`Brutal.Ktx` decode set the clutter overrides added.
Re-audit with the checklist in [`plans/STICKERS_PLAN.md`](../plans/STICKERS_PLAN.md) and the shared
paint audit in [`plans/PAINT_ASBUILT.md`](../plans/PAINT_ASBUILT.md).
