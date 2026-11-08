using System.Reflection;
using Brutal.VulkanApi.Abstractions;
using Core;
using gatOS.SimFs.Commands;
using KSA;
using KSA.Atmosphere.Rendering;
using KSA.Rendering;

namespace gatOS.GameMod.Game.Ksa.Fx;

/// <summary>
///     The shared, lazily-resolved reflection accessors behind the four FX editors
///     (plans/FX_EDITORS_PLAN.md §§2–5). Everything KSA exposes publicly is reached directly — only
///     the handful of members the game keeps private are resolved here, once, and cached. Every
///     accessor is <b>null-tolerant</b>: a member that moved or vanished yields <c>null</c> plus a
///     human-readable reason, which the calling actuator turns into a health latch
///     (EOPNOTSUPP for that capability only) instead of an exception.
/// </summary>
/// <remarks>
///     Game-thread only by contract (the command drain and the sampler tick). The caches are plain
///     statics with no locking; <see cref="FieldInfo"/> resolution is idempotent, so a torn read
///     could at worst re-resolve.
/// </remarks>
internal static class FxReflect
{
    /// <summary>Health-latch key: the global volumetric-trail renderer instance.</summary>
    internal const string TrailAccessor = "fx.trail_renderer";

    /// <summary>Health-latch key: the trail renderer's private plume-trail settings object.</summary>
    internal const string TrailSettingsAccessor = "fx.trail_settings";

    /// <summary>Health-latch key: the trail renderer's private pipeline rebuild (self-shadow on/off).</summary>
    internal const string TrailRebuildAccessor = "fx.trail_rebuild";

    /// <summary>Health-latch key: the volumetric-exhaust template registry.</summary>
    internal const string PlumeTemplatesAccessor = "fx.plume_templates";

    /// <summary>Health-latch key: the cloud renderer instance.</summary>
    internal const string CloudRendererAccessor = "fx.cloud_renderer";

    /// <summary>Health-latch key: the cloud renderer's private apply handles.</summary>
    internal const string CloudApplyAccessor = "fx.cloud_apply";

    /// <summary>Health-latch key: the planet (terrain) renderer instance.</summary>
    internal const string TerrainRendererAccessor = "fx.terrain_renderer";

    /// <summary>Health-latch key: the terrain UBO mapped-memory handles (the live-apply half).</summary>
    internal const string TerrainUboAccessor = "fx.terrain_ubo";

    /// <summary>Health-latch key: the planet renderer's private, renderer-wide tessellation range.</summary>
    internal const string TerrainTessRangeAccessor = "fx.terrain_tess_range";

    private const BindingFlags AnyInstance =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private const BindingFlags AnyStatic =
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static FieldInfo? _trailField;
    private static FieldInfo? _trailManagerField;
    private static FieldInfo? _trailSettingsField;
    private static FieldInfo? _transparenciesField;
    private static FieldInfo? _templateReferencesField;
    private static FieldInfo? _cloudRendererField;
    private static FieldInfo? _cloudShadowsField;
    private static FieldInfo? _worleyField;
    private static FieldInfo? _renderUboMapField;
    private static FieldInfo? _meshUboMapField;
    private static FieldInfo? _tessellationRangeField;
    private static MethodInfo? _trailRebuildMethod;
    private static bool _trailResolved;
    private static bool _trailSettingsResolved;
    private static bool _trailRebuildResolved;
    private static bool _transparenciesResolved;
    private static bool _templateReferencesResolved;
    private static bool _cloudApplyResolved;
    private static bool _terrainUboResolved;
    private static bool _tessellationRangeResolved;

    /// <summary>The cloud renderer's private handles the layer-apply path needs.</summary>
    /// <param name="Renderer">The engine renderer <c>UpdateStaticData</c> takes.</param>
    /// <param name="Shadows">The cloud-shadow renderer that re-populates the shadow atlas.</param>
    /// <param name="WorleyNoise">The shared 3-D worley-noise target <c>PopulatePlanets</c> takes.</param>
    internal readonly record struct CloudApplyHandles(
        Renderer Renderer, CloudShadowsRenderer Shadows, RenderImage WorleyNoise);

    /// <summary>The terrain UBO mapped-memory handles (both host-visible, coherent).</summary>
    /// <param name="RenderUbo">The per-celestial <c>PlanetUbo</c> ring.</param>
    /// <param name="MeshUbo">The per-celestial <c>MeshUbo</c> ring.</param>
    internal readonly record struct TerrainUboMaps(MappedMemory RenderUbo, MappedMemory MeshUbo);

    /// <summary>
    ///     The global volumetric-trail renderer, or null with a reason. Its editable settings are
    ///     public instance fields the renderer re-reads every frame, so no apply call exists.
    /// </summary>
    [KsaAnchor("Program.Instance._volumetricTrailRenderer (private instance field)",
        SourceFile = "KSA/Program.cs:185", Verified = "2026-09-25", GameVersion = "2026.9.22.5482",
        Risk = ChurnRisk.High,
        Notes = "Reflection: the only handle on the one VolumetricTrailRenderer. The renderer type and "
            + "every field gatOS writes are public; only the Program field is private. Null while the "
            + "renderer has not been constructed (pre-Program.Instance), which is a transient degrade. "
            + "5482: line move only (:184 -> :185); same name and type.")]
    internal static VolumetricTrailRenderer? Trail(out string error)
    {
        error = "";
        if (Program.Instance is not { } program)
        {
            error = "the game program is not running yet";
            return null;
        }

        if (!_trailResolved)
        {
            _trailResolved = true;
            _trailField = typeof(Program).GetField("_volumetricTrailRenderer", AnyInstance);
        }

        if (_trailField?.GetValue(program) is VolumetricTrailRenderer trail)
            return trail;
        error = "Program._volumetricTrailRenderer is missing in this build";
        return null;
    }

    /// <summary>
    ///     The trail renderer's plume-trail settings object, or null with a reason. This is the
    ///     <b>same object the game's own "Plume Trails" debug window edits</b> — its "Profile"
    ///     section delegates to <c>PlumeTrailSegmentsManager.OnDrawProfileUi()</c>, which draws
    ///     <c>_settings.ExpansionTimeSeconds</c> — so gatOS exposes exactly what that window exposes.
    /// </summary>
    /// <remarks>
    ///     Two private hops, hence <see cref="ChurnRisk.High"/>: the 2026.8.3.5117 plume refactor
    ///     (revs 5059/5097) split <c>PlumeTrailSegmentsManager</c> apart and moved
    ///     <c>ExpansionTimeSeconds</c> off <see cref="VolumetricTrailRenderer"/> onto this object.
    ///     A future move degrades <c>render/expansion_time</c> alone (EOPNOTSUPP) — the other ten
    ///     trail fields are public on the renderer and unaffected.
    /// </remarks>
    [KsaAnchor("VolumetricTrailRenderer._plumeTrailSegmentsManager (private) → "
            + "PlumeTrailSegmentsManager._settings (private) → PlumeTrailSettings.ExpansionTimeSeconds (public)",
        SourceFile = "KSA/VolumetricTrailRenderer.cs:170 / KSA/PlumeTrailSegmentsManager.cs:19 / "
            + "KSA/PlumeTrailSettings.cs:9", Verified = "2026-09-25", GameVersion = "2026.9.22.5482",
        Risk = ChurnRisk.High,
        Notes = "Was VolumetricTrailRenderer.ExpansionTimeSeconds (a public field) up to 2026.7.10.5056; "
            + "revs 5059/5097 moved it onto the new PlumeTrailSettings. Same default (5f) and meaning. "
            + "Mirrors PlumeTrailSegmentsManager.OnDrawProfileUi, which edits this exact field. "
            + "5482: _plumeTrailSegmentsManager moved :166 -> :170 (same name/type); PlumeTrailSegmentsManager.cs and "
            + "PlumeTrailSettings.cs are byte-identical.")]
    internal static PlumeTrailSettings? TrailSettings(VolumetricTrailRenderer trail, out string error)
    {
        error = "";
        if (!_trailSettingsResolved)
        {
            _trailSettingsResolved = true;
            _trailManagerField = typeof(VolumetricTrailRenderer)
                .GetField("_plumeTrailSegmentsManager", AnyInstance);
            _trailSettingsField = typeof(PlumeTrailSegmentsManager).GetField("_settings", AnyInstance);
        }

        if (_trailManagerField?.GetValue(trail) is PlumeTrailSegmentsManager manager
            && _trailSettingsField?.GetValue(manager) is PlumeTrailSettings settings)
            return settings;

        error = "VolumetricTrailRenderer._plumeTrailSegmentsManager/PlumeTrailSegmentsManager._settings "
                + "are missing in this build";
        return null;
    }

    /// <summary>
    ///     Rebuilds the trail renderer's pipelines and frame targets, exactly as the stock Plume Trails
    ///     editor does when its <c>selfShadowStepCount</c> slider crosses zero. False with a reason
    ///     when the private method is gone or the rebuild threw.
    /// </summary>
    /// <remarks>
    ///     Needed since 2026.10.19.5638: whether self-shadowing runs at all is baked into the raymarch
    ///     pipeline as a specialization constant at creation, so flipping the count between 0 and
    ///     &gt; 0 has no effect until the pipelines are rebuilt. The method waits for the device to go
    ///     idle first, so this is a one-frame hitch, paid only on a zero crossing. Game thread only.
    /// </remarks>
    [KsaAnchor("VolumetricTrailRenderer.RebuildFrameResources() (private instance method)",
        SourceFile = "KSA/VolumetricTrailRenderer.cs:558 / :874 / :1260-1262 / "
            + "Content/Core/Shaders/VolumetricTrail/RaymarchVolumetricTrail.comp:68",
        Verified = "2026-10-23", GameVersion = "2026.10.19.5638", Risk = ChurnRisk.High,
        Notes = "Born at 5638: CreateFrameResources writes specialization constant 6 = "
            + "(SelfShadowStepCount > 0 ? 1 : 0) and the shader zeroes lightStepCount when it is 0. The stock "
            + "editor (OnDrawUi) sets flag |= crossed-zero and then calls RebuildFrameResources() "
            + "(Device.WaitIdle, DestroyPipelinesAndTargets, RefreshExplosionShapeBuffer, "
            + "CreateFrameResources) from the same game-thread UI phase gatOS drains in. Reflection, so "
            + "compiler-blind: a miss latches fx.trail_rebuild degraded; the field write itself still lands.")]
    internal static bool RebuildTrail(VolumetricTrailRenderer trail, out string error)
    {
        error = "";
        if (!_trailRebuildResolved)
        {
            _trailRebuildResolved = true;
            _trailRebuildMethod = typeof(VolumetricTrailRenderer).GetMethod("RebuildFrameResources",
                AnyInstance, Type.EmptyTypes);
        }

        if (_trailRebuildMethod is null)
        {
            error = "VolumetricTrailRenderer.RebuildFrameResources() is missing in this build";
            return false;
        }

        try
        {
            _trailRebuildMethod.Invoke(trail, null);
            return true;
        }
        catch (TargetInvocationException ex)
        {
            error = $"VolumetricTrailRenderer.RebuildFrameResources() failed: {ex.InnerException?.Message ?? ex.Message}";
            return false;
        }
    }

    /// <summary>
    ///     Every loaded volumetric-exhaust template, or null with a reason. The registry field is
    ///     internal; the collection type and its <c>GetList()</c> are public, so one field read is
    ///     the whole binding.
    /// </summary>
    [KsaAnchor("ModLibrary.AllExhaustTemplates (internal static field) .GetList()",
        SourceFile = "KSA/ModLibrary.cs:143 / KSA/SerializedCollection.cs",
        Verified = "2026-11-08", GameVersion = "2026.11.10.5801", Risk = ChurnRisk.High,
        Notes = "The reader falls back to harvesting ids off live nozzles when this fails. "
            + "Writes use this same registry's Find: ModLibrary.TryGet does not support exhaust templates.")]
    internal static List<VolumetricExhaustTemplate>? PlumeTemplates(out string error)
        => PlumeRegistry(out error)?.GetList();

    /// <summary>The shared exhaust registry, used for both enumeration and keyed lookup.</summary>
    internal static SerializedCollection<VolumetricExhaustTemplate>? PlumeRegistry(out string error)
    {
        error = "";
        try
        {
            if (!_templateReferencesResolved)
            {
                _templateReferencesResolved = true;
                _templateReferencesField = typeof(ModLibrary).GetField("AllExhaustTemplates", AnyStatic);
            }

            if (_templateReferencesField?.GetValue(null) is SerializedCollection<VolumetricExhaustTemplate> collection)
                return collection;
            error = "ModLibrary.AllExhaustTemplates is missing in this build";
        }
        catch (Exception ex)
        {
            error = $"ModLibrary.AllExhaustTemplates could not be read: {ex.Message}";
        }
        return null;
    }

    /// <summary>The cloud renderer, or null with a reason.</summary>
    [KsaAnchor("Program.Instance._planetTransparenciesRenderer (private) .GetCloudRenderer() (public)",
        SourceFile = "KSA/Program.cs:177 / KSA/PlanetTransparenciesRenderer.cs:76,129,359",
        Verified = "2026-09-25", GameVersion = "2026.9.22.5482", Risk = ChurnRisk.High,
        Notes = "One private field hop; the renderer accessor itself is public. Needed only for the apply "
            + "path — the cloud DATA hangs off the public AtmosphericBody.BodyTemplate.CloudsReference. "
            + "5482 (rev 5446) SEMANTIC DRIFT: the CloudRenderer used to exist only with clouds on "
            + "(ShowClouds()); it is now constructed when GameSettings.UseCloudUpscaling() — clouds OR plume "
            + "trails OR explosions (GameSettings.cs:3204; PlanetTransparenciesRenderer.cs:129,359). Cloud "
            + "drawing is still gated on ShowClouds(), so with clouds off but trails/explosions on, "
            + "/sim/debug/clouds writes now apply against layers that are not drawn and fx.cloud_renderer "
            + "stays healthy instead of latching degraded (the write result was always Ok).")]
    internal static CloudRenderer? Clouds(out string error)
    {
        error = "";
        if (Program.Instance is not { } program)
        {
            error = "the game program is not running yet";
            return null;
        }

        if (!_transparenciesResolved)
        {
            _transparenciesResolved = true;
            _transparenciesField = typeof(Program).GetField("_planetTransparenciesRenderer", AnyInstance);
        }

        if (_transparenciesField?.GetValue(program) is not PlanetTransparenciesRenderer transparencies)
        {
            error = "Program._planetTransparenciesRenderer is missing in this build";
            return null;
        }

        if (transparencies.GetCloudRenderer() is { } clouds)
            return clouds;
        error = "the cloud renderer is not constructed";
        return null;
    }

    /// <summary>
    ///     The cloud renderer's private apply handles, or null with a reason. A failure degrades the
    ///     <b>apply</b> only: the caller still performs the data write, which the next natural
    ///     repopulate picks up.
    /// </summary>
    [KsaAnchor("CloudRenderer._renderer/_cloudShadowsRenderer/_worleyNoise3dTarget (private fields)",
        SourceFile = "KSA.Atmosphere.Rendering/CloudRenderer.cs:232,264,322",
        Verified = "2026-10-29", GameVersion = "2026.10.25.5707", Risk = ChurnRisk.High,
        Notes = "The three arguments CloudLayerRenderData.UpdateStaticData + CloudShadowsRenderer."
            + "PopulatePlanets need; the render-data map itself (_planetToCloudRenderData) is public. "
            + "_worleyNoise3dTarget was KSA.RenderTarget up to 2026.8.3.5117; rev 5154's dynamic-rendering "
            + "migration retyped it to KSA.Rendering.RenderImage (and PopulatePlanets' parameter with it). "
            + "The old KSA.RenderTarget/KSA.OffscreenTarget classes are gone; the NEW KSA.Rendering."
            + "RenderTarget is an unrelated type, so do not re-bind this to the name alone. "
            + "5482: line moves only (:105/:161/:233 -> :109/:165/:245); names and types unchanged "
            + "(Renderer, RenderImage, CloudShadowsRenderer). 5707 (rev 5663 per-viewport refactor): all three "
            + "keep their names and types (line moves :232/:264/:322); the worley target stays one shared "
            + "image (created once in BuildRenderTargets, :881), not part of the per-viewport ViewportResources.")]
    internal static CloudApplyHandles? CloudApply(CloudRenderer renderer, out string error)
    {
        error = "";
        if (!_cloudApplyResolved)
        {
            _cloudApplyResolved = true;
            var type = typeof(CloudRenderer);
            _cloudRendererField = type.GetField("_renderer", AnyInstance);
            _cloudShadowsField = type.GetField("_cloudShadowsRenderer", AnyInstance);
            _worleyField = type.GetField("_worleyNoise3dTarget", AnyInstance);
        }

        if (_cloudRendererField?.GetValue(renderer) is Renderer engine
            && _cloudShadowsField?.GetValue(renderer) is CloudShadowsRenderer shadows
            && _worleyField?.GetValue(renderer) is RenderImage worley)
            return new CloudApplyHandles(engine, shadows, worley);

        error = "CloudRenderer._renderer/_cloudShadowsRenderer/_worleyNoise3dTarget are missing in this build";
        return null;
    }

    /// <summary>The planet (terrain) renderer, or null with a reason.</summary>
    [KsaAnchor("Program.GetPlanetRenderer() (public static)", SourceFile = "KSA/Program.cs:562",
        Verified = "2026-09-25", GameVersion = "2026.9.22.5482", Risk = ChurnRisk.Medium,
        Notes = "Public accessor; null before the renderer exists. Backs the zero-reflection "
            + "PlanetRenderer.Wireframe toggle and the per-body slot lookups. 5482: line move only (:563 -> :562).")]
    internal static PlanetRenderer? Terrain(out string error)
    {
        error = "";
        if (Program.Instance is null)
        {
            error = "the game program is not running yet";
            return null;
        }

        if (Program.GetPlanetRenderer() is { } renderer)
            return renderer;
        error = "the planet renderer is not constructed";
        return null;
    }

    /// <summary>
    ///     The terrain UBO mapped-memory rings, or null with a reason. A failure degrades the
    ///     terrain <b>live apply</b> only — the reference-object writes still land and take effect on
    ///     the next renderer rebuild.
    /// </summary>
    [KsaAnchor("PlanetRenderer._renderUboMap/_meshUboMap (private readonly MappedMemory fields)",
        SourceFile = "KSA/PlanetRenderer.cs:260,262", Verified = "2026-10-29",
        GameVersion = "2026.10.25.5707", Risk = ChurnRisk.High,
        Notes = "Host-visible coherent UBO rings, indexed (NumCelestials*frame + slot)*Stride with the "
            + "public PlanetUboStride/MeshUboStride/NumCelestials and the public RenderUboSlot/MeshUboSlot "
            + "helpers. gatOS writes frame slot 0 and mirrors into the other MaxFramesInFlight copies, "
            + "exactly as the in-game Terrain Editor does (CopyUiFields, PlanetRenderer.cs:2316-2349, called :2691-2692). "
            + "5707: same names and types (line moves only). The per-frame render-UBO refresh moved into "
            + "UpdateRenderUbo and still rewrites only camera/texture/ocean/ring fields, never the "
            + "editor-tuned ones gatOS writes; the new public GetRenderUbo(celestial, frame) uses the same "
            + "slot arithmetic. The tessellation range additionally lives in a renderer-wide field — see "
            + "SetTessellationRange.")]
    internal static TerrainUboMaps? TerrainUbo(PlanetRenderer renderer, out string error)
    {
        error = "";
        if (!_terrainUboResolved)
        {
            _terrainUboResolved = true;
            var type = typeof(PlanetRenderer);
            _renderUboMapField = type.GetField("_renderUboMap", AnyInstance);
            _meshUboMapField = type.GetField("_meshUboMap", AnyInstance);
        }

        if (_renderUboMapField?.GetValue(renderer) is MappedMemory render
            && _meshUboMapField?.GetValue(renderer) is MappedMemory mesh)
            return new TerrainUboMaps(render, mesh);

        error = "PlanetRenderer._renderUboMap/_meshUboMap are missing in this build";
        return null;
    }

    /// <summary>
    ///     Writes the planet renderer's renderer-wide tessellation range, exactly as the stock Terrain
    ///     Editor's "Range (m)" slider does. False with a reason when the private field is gone.
    /// </summary>
    /// <remarks>
    ///     Needed since 2026.10.25.5707: compute tessellation (the new default) and the planet frustum
    ///     culling read this field through the public <c>TessellationRange</c> getter, not the
    ///     per-body <c>PlanetUbo.TessellationRangeMeters</c>. The field has no setter, hence the
    ///     reflection. Game thread only.
    /// </remarks>
    [KsaAnchor("PlanetRenderer._tessellationRange (private float field; public read-only TessellationRange getter)",
        SourceFile = "KSA/PlanetRenderer.cs:326,376,844,2644-2646 / "
            + "KSA.Rendering.Planet/PlanetTessellation.cs:61,289 / KSA/PlanetFrustumCulling.cs:233",
        Verified = "2026-10-29", GameVersion = "2026.10.25.5707", Risk = ChurnRisk.High,
        Notes = "Born at 5707 (revs 5654-5656, 5680): PlanetTessellation.UseCompute defaults to true, and "
            + "PerformTessellation takes TessellationEdgeLengthPixels/TessellationFactor from the body's "
            + "render UBO but TessellationRange from this renderer-wide field (default 50 m). The stock "
            + "editor now edits _tessellationRange and mirrors it into the nearby body's UBO; before 5707 it "
            + "edited the UBO field directly. The hardware tessellation shaders (PlanetTessEvaluation.tese, "
            + "PlanetDepthTessEvaluation.tese) still read the UBO field. Reflection, so compiler-blind: a miss "
            + "latches fx.terrain_tess_range degraded; the per-body UBO write still lands.")]
    internal static bool SetTessellationRange(PlanetRenderer renderer, float meters, out string error)
    {
        error = "";
        if (!_tessellationRangeResolved)
        {
            _tessellationRangeResolved = true;
            _tessellationRangeField = typeof(PlanetRenderer).GetField("_tessellationRange", AnyInstance);
            if (_tessellationRangeField is { } field && field.FieldType != typeof(float))
                _tessellationRangeField = null;
        }

        if (_tessellationRangeField is null)
        {
            error = "PlanetRenderer._tessellationRange (float) is missing in this build";
            return false;
        }

        _tessellationRangeField.SetValue(renderer, meters);
        return true;
    }

    /// <summary>Latches one FX capability degraded (logged once) and returns the EOPNOTSUPP result.</summary>
    internal static CommandResult Degrade(KsaHealth health, string accessor, string error)
    {
        health.Fault(accessor, SafeUt(), error);
        return new CommandResult(CommandOutcome.Unsupported, $"{accessor}: {error}");
    }

    /// <summary>Clears an FX capability's latch after a successful resolve.</summary>
    internal static void Healthy(KsaHealth health, string accessor) => health.Clear(accessor);

    private static double SafeUt()
    {
        try
        {
            return Universe.GetElapsedSeconds();
        }
        catch
        {
            return 0;
        }
    }
}
