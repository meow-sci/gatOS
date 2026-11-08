using Brutal.Numerics;
using gatOS.GameMod.Game.Ksa.Actuators;
using gatOS.GameMod.Game.Ksa.Render;
using gatOS.Logging;
using gatOS.SimFs.Snapshots;
using gatOS.SimFs.Telemetry;
using KSA;

namespace gatOS.GameMod.Game.Ksa.Readers;

/// <summary>
///     The vessel telemetry reader (KSA_GAME_INTEGRATION_PLAN §3.2): the only code that turns a
///     KSA <see cref="Vehicle"/> into an immutable <see cref="VesselSnapshot"/>. Every KSA member
///     it touches carries a <see cref="KsaAnchorAttribute"/> so a decomp drop that moves an API
///     surfaces as a build break here, not a mod crash (the churn playbook §3.4). Pure functions,
///     game-thread only; every double is scrubbed through <see cref="Sanitize"/>.
/// </summary>
/// <remarks>
///     <para><see cref="Sample"/> runs one of two single-pass builders: <see cref="BuildFull"/>
///     (core + the G3 read-surface extensions, constructing the snapshot <b>once</b>) when detail
///     is on, else <see cref="BuildCore"/>. The full build runs inside a guard: if any extension
///     API has drifted, the vessel falls back to its core telemetry and the extension dirs simply
///     don't appear — graceful degradation rather than a blanked vessel. The fault is logged once.</para>
///     <para><b>Single-pass discipline (GREENFIELD_PERFORMANCE_IMPROVEMENT_PLANS.md GP3).</b> This
///     runs per vessel per sample tick on the game thread, so every module span and state list is
///     fetched once, the battery is walked once (fraction + capacity together), power production is
///     accumulated inside the solar/generator passes instead of a second state read, structural
///     animation links come from the per-vehicle <see cref="AnimationLinks"/> cache, and stable
///     enum values stringify through <see cref="EnumText"/> — the steady state allocates only the
///     snapshot records themselves.</para>
/// </remarks>
internal static class VesselReader
{
    private const double StandardGravity = 9.80665;
    private const double RadToDeg = 180.0 / Math.PI;
    private static bool _enrichErrorLogged;

    [KsaAnchor("Vehicle core state (Id/Situation/GetPositionCci/OrbitalSpeed/masses/attitude)",
        SourceFile = "KSA/Vehicle.cs / KSA/PartTree.cs / KSA/Habitat.cs", Verified = "2026-11-08", GameVersion = "2026.11.10.5801", Risk = ChurnRisk.Low,
        Notes = "Verified at M9; Name = Id (KSA has no separate display name). 5402: Vehicle gained IsDebris (Class => IsDebris ? \"Debris\" : \"Vehicle\") — KSA's new part-failure system spawns fragment vehicles ('<id>_N' via GenerateSplitId, from Vehicle.Split per severed connection) and single-part debris (SpawnSubPartDebris) as ordinary Vehicles in CurrentSystem.All, so vessels/ lists them (controllable=false, one part) and they are NOT distinguishable from real vessels on this surface yet (VesselSnapshot carries neither Class nor IsDebris — follow-up candidate). PartFailureEvent.Apply also hands Program.ControlledVehicle to the largest IsControllable fragment, so status/controlled_vessel can flip to '<id>_N' after a crash with no command; the Program.ControlledVehicle setter now ClearHeldPlayerInput()s the previous vehicle on change. GetSurfaceSpeed() is now GetSurfaceVelocityCci().Length() (same value). 5801: habitat food and CO2 canisters are substance stores, counted in total and propellant mass, including carried EVA supplies; tanks and SRBs alone do not account for all propellant mass.")]
    internal static VesselSnapshot Sample(Vehicle vehicle, string? activeVesselId, double utSeconds, bool detail)
    {
        // detail off (config telemetry_vessel_detail): skip the whole G3 extension surface. It is
        // the most expensive per-vessel work, so a player who only needs core flight telemetry
        // pays none of it.
        if (detail)
            try
            {
                return BuildFull(vehicle, activeVesselId, utSeconds);
            }
            catch (Exception ex)
            {
                if (!_enrichErrorLogged)
                {
                    _enrichErrorLogged = true;
                    ModLog.Log.Warn($"telemetry: vessel read extensions degraded (logged once): {ex.Message}");
                }
            }

        return BuildCore(vehicle, activeVesselId, utSeconds);
    }

    /// <summary>The always-on core reads, gathered once and shared by both builders.</summary>
    private struct Basics
    {
        public IParentBody? Parent;
        public double3Snap PositionCci;
        public double LatitudeDeg, LongitudeDeg;
        public QuatSnap Attitude;
        public double3Snap BodyRates;
        public double OrbitalSpeed, SurfaceSpeed, InertialSpeed;
        public double BarometricAltitude, RadarAltitude;
        public double MassTotal, MassDry, MassPropellant;
        public string Situation;
        public double? BatteryFraction, BatteryCapacity;
        public bool Controlled, Controllable, EngineOn, LightsMasterOn;
        public double Scale;
        public bool AlwaysRender;
        public bool IsKitten;
    }

    private static Basics ReadBasics(Vehicle vehicle, string? activeVesselId)
    {
        var parent = vehicle.Parent; // IParentBody (=> Orbit.Parent)
        var positionCci = vehicle.GetPositionCci();

        // Lat/lon via the body's own frame math: CCI → CCF, then IParentBody.GetLlaFromCcf.
        double latitudeDeg = 0, longitudeDeg = 0;
        if (parent is not null)
        {
            // The static Transform avoids the extension-method overload set (which would drag
            // BepuUtilities into overload resolution — CS0012 without that reference).
            var positionCcf = double3.Transform(positionCci, parent.GetCci2Ccf());
            var lla = parent.GetLlaFromCcf(positionCcf);
            latitudeDeg = Sanitize.Finite(lla.X);
            longitudeDeg = Sanitize.Finite(lla.Y);
        }

        var attitude = vehicle.GetBody2Cci();
        var (batteryFraction, batteryCapacity) = SampleBattery(vehicle);

        return new Basics
        {
            Parent = parent,
            PositionCci = Vec(positionCci),
            LatitudeDeg = latitudeDeg,
            LongitudeDeg = longitudeDeg,
            Attitude = new QuatSnap(
                Sanitize.Finite(attitude.X), Sanitize.Finite(attitude.Y),
                Sanitize.Finite(attitude.Z), Sanitize.Finite(attitude.W)),
            BodyRates = Vec(vehicle.BodyRates),
            OrbitalSpeed = Sanitize.Finite(vehicle.OrbitalSpeed),
            SurfaceSpeed = Sanitize.Finite(vehicle.GetSurfaceSpeed()),
            InertialSpeed = Sanitize.Finite(vehicle.GetInertialSpeed()),
            BarometricAltitude = Sanitize.Finite(vehicle.GetBarometricAltitude()),
            RadarAltitude = Sanitize.Finite(vehicle.GetRadarAltitude()),
            MassTotal = Sanitize.Finite(vehicle.TotalMass),
            MassDry = Sanitize.Finite(vehicle.InertMass),
            MassPropellant = Sanitize.Finite(vehicle.PropellantMass),
            Situation = EnumText.Of(vehicle.Situation),
            BatteryFraction = batteryFraction,
            BatteryCapacity = batteryCapacity,
            Controlled = activeVesselId is not null && vehicle.Id == activeVesselId,
            Controllable = ReadControllable(vehicle),
            // KittenEva : Vehicle — the type test IS the contract (there is no flag on Vehicle).
            IsKitten = vehicle is KittenEva,
            EngineOn = ReadEngineOn(vehicle),
            LightsMasterOn = vehicle.LightsOn,
            // Rides the always-sampled core (not the gated detail pass): one cheap Part.Scale.X
            // read, and the scale node stays truthful with telemetry_vessel_detail off.
            Scale = ScaleActuator.Read(vehicle),
            // gatOS-owned registry lookup (no KSA read) — the always_render read-back.
            AlwaysRender = VesselForceRender.IsMarked(vehicle.Id),
        };
    }

    private static VesselSnapshot BuildCore(Vehicle vehicle, string? activeVesselId, double utSeconds)
    {
        var b = ReadBasics(vehicle, activeVesselId);
        var links = AnimationLinks.Get(vehicle, utSeconds);
        return new VesselSnapshot(
            Id: vehicle.Id,
            Name: vehicle.Id, // KSA has no separate display name: Vehicle.SetName assigns Id
            Situation: b.Situation,
            PositionCci: b.PositionCci,
            LatitudeDeg: b.LatitudeDeg,
            LongitudeDeg: b.LongitudeDeg,
            OrbitalSpeed: b.OrbitalSpeed,
            SurfaceSpeed: b.SurfaceSpeed,
            InertialSpeed: b.InertialSpeed,
            AttitudeBody2Cci: b.Attitude,
            BodyRatesRadS: b.BodyRates,
            BarometricAltitude: b.BarometricAltitude,
            RadarAltitude: b.RadarAltitude,
            MassTotal: b.MassTotal,
            MassDry: b.MassDry,
            MassPropellant: b.MassPropellant,
            Orbit: CoreOrbit(vehicle, b.Parent),
            Engines: SampleEngines(vehicle, detail: false),
            Tanks: SampleTanks(vehicle),
            BatteryChargeFraction: b.BatteryFraction,
            ParentBodyName: b.Parent?.Id,
            LightsMasterOn: b.LightsMasterOn,
            Animations: SampleAnimations(vehicle, links))
        {
            Controlled = b.Controlled,
            Controllable = b.Controllable,
            IsKitten = b.IsKitten,
            EngineOn = b.EngineOn,
            Scale = b.Scale,
            AlwaysRender = b.AlwaysRender,
        };
    }

    [KsaAnchor("Vehicle.{GetPositionEcl,GetVelocityCci,CenterOfMassAsmb,GetManualThrottle}",
        SourceFile = "KSA/Vehicle.cs", Verified = "2026-11-08", GameVersion = "2026.11.10.5801", Risk = ChurnRisk.Low,
        Notes = "The G3 extension vectors + the writable-setpoint throttle read-back. Without the "
            + "read-backs the snapshot reported record defaults (0/false/\"\") for the ctl files. "
            + "5801: worker preparation can lower the stored manual throttle under the G-load limit, so its read-back can fall after a write.")]
    private static VesselSnapshot BuildFull(Vehicle vehicle, string? activeVesselId, double utSeconds)
    {
        var b = ReadBasics(vehicle, activeVesselId);
        var links = AnimationLinks.Get(vehicle, utSeconds);

        // Power production is accumulated inside the solar/generator passes — the states are read
        // once, not re-fetched by a separate power pass (GP3).
        var (solar, solarProducedW) = SampleSolar(vehicle, links);
        var (generators, generatorProducedW) = SampleGenerators(vehicle);

        var rcs = SampleRcs(vehicle);
        // The vessel-level RCS master flag is "any thruster controller active" (RcsActuator.SetMaster
        // toggles them all); derive it from the per-controller states we just sampled.
        var rcsOn = false;
        for (var i = 0; i < rcs.Count; i++)
            if (rcs[i].Active)
            {
                rcsOn = true;
                break;
            }

        var (attitudeMode, attitudeFrame) = SampleFlightComputer(vehicle);

        return new VesselSnapshot(
            Id: vehicle.Id,
            Name: vehicle.Id,
            Situation: b.Situation,
            PositionCci: b.PositionCci,
            LatitudeDeg: b.LatitudeDeg,
            LongitudeDeg: b.LongitudeDeg,
            OrbitalSpeed: b.OrbitalSpeed,
            SurfaceSpeed: b.SurfaceSpeed,
            InertialSpeed: b.InertialSpeed,
            AttitudeBody2Cci: b.Attitude,
            BodyRatesRadS: b.BodyRates,
            BarometricAltitude: b.BarometricAltitude,
            RadarAltitude: b.RadarAltitude,
            MassTotal: b.MassTotal,
            MassDry: b.MassDry,
            MassPropellant: b.MassPropellant,
            Orbit: FullOrbit(vehicle, b.Parent, utSeconds),
            Engines: SampleEngines(vehicle, detail: true),
            Tanks: SampleTanks(vehicle),
            BatteryChargeFraction: b.BatteryFraction,
            ParentBodyName: b.Parent?.Id,
            LightsMasterOn: b.LightsMasterOn,
            Animations: SampleAnimations(vehicle, links))
        {
            Controlled = b.Controlled,
            Controllable = b.Controllable,
            IsKitten = b.IsKitten,
            EngineOn = b.EngineOn,
            Scale = b.Scale,
            AlwaysRender = b.AlwaysRender,
            PositionEcl = Vec(vehicle.GetPositionEcl()),
            VelocityCci = Vec(vehicle.GetVelocityCci()),
            CenterOfMass = Vec(vehicle.CenterOfMassAsmb),
            Navball = SampleNavball(vehicle),
            Environment = SampleEnvironment(vehicle),
            BatteryCapacityJoules = b.BatteryCapacity,
            PowerProducedW = Sanitize.Finite(solarProducedW + generatorProducedW),
            PowerConsumedW = SamplePowerConsumed(vehicle),
            // The writable-setpoint read-backs the control files surface (ctl/throttle, ctl/rcs,
            // ctl/translate, ctl/rotate, ctl/attitude_mode, ctl/attitude_frame, ctl/rcs_mode).
            ThrottleCmd = Sanitize.Finite(vehicle.GetManualThrottle()),
            TranslateCmd = SampleTranslate(vehicle),
            RotateCmd = SampleRotate(vehicle),
            RcsOn = rcsOn,
            AttitudeMode = attitudeMode,
            AttitudeFrame = attitudeFrame,
            RcsMode = FlightComputerActuator.ReadRcsMode(vehicle),
            Rcs = rcs,
            Solar = solar,
            Generators = generators,
            Lights = SampleLights(vehicle, links),
            Docking = SampleDocking(vehicle),
            Decouplers = SampleDecouplers(vehicle),
            Srb = SampleSrbs(vehicle),
            Encounters = SampleEncounters(vehicle),
        };
    }

    [KsaAnchor("Vehicle.IsSet(VehicleEngine.MainIgnite, false) => _manualControlInputs.EngineOn",
        SourceFile = "KSA/Vehicle.cs", Verified = "2026-07-03", GameVersion = "2026.7.3.4826", Risk = ChurnRisk.Medium,
        Notes = "The live ignition master ctl/ignite (MainIgnite) and ctl/shutdown (MainShutdown) toggle; "
            + "the same state the game's ignite button reads. NOT per-engine IsActive (allowed-to-fire). "
            + "4826: Vehicle.Split now copies _manualControlInputs to the separated vehicle, so a freshly "
            + "decoupled/undocked stage inherits the parent's engine-on state (was: reset to off).")]
    private static bool ReadEngineOn(Vehicle vehicle) => vehicle.IsSet(VehicleEngine.MainIgnite, false);

    [KsaAnchor("Vehicle.IsControllable; Vehicle.HasControlModule; incapacitated crew and probe-core state",
        SourceFile = "KSA/Vehicle.cs", Verified = "2026-11-08", GameVersion = "2026.11.10.5801", Risk = ChurnRisk.Medium,
        Notes = "4750/rev 4699: a vessel with no Control Module (Parts.Controls.NumModules==0) cannot be "
            + "controlled by the player or the flight computer (control + FC paths gate via ControlsLockout). "
            + "Reported as vessels/<id>/controllable so guests/autopilots can pre-check; gatOS itself does not "
            + "gate direct adapter writes. 5402: PartFailureEvent.Apply picks the largest IsControllable fragment after a structural failure and makes it Program.ControlledVehicle. "
            + "5801: a control module alone no longer suffices when all live seated crew are incapacitated; an override or probe core preserves control.")]
    private static bool ReadControllable(Vehicle vehicle) => vehicle.IsControllable;

    [KsaAnchor("Vehicle.GetManualThrottle(); FlightComputer.{AttitudeMode,AttitudeTrackTarget,AttitudeFrame}",
        SourceFile = "KSA/Vehicle.cs / KSA/FlightComputer.cs", Verified = "2026-11-08", GameVersion = "2026.11.10.5801", Risk = ChurnRisk.Medium,
        Notes = "Read-back of the writable setpoints. Manual attitude reports \"manual\"; auto reports the "
                + "track-target name (Prograde/…). Frame is the VehicleReferenceFrame name. 4826: a freshly "
                + "split (decoupled/undocked) vehicle inherits the parent's manual throttle (Vehicle.Split "
                + "copies _manualControlInputs), so the post-split ctl/throttle read-back is no longer 0. "
                + "5801: worker preparation may reduce stored manual throttle while G-load limiting is active.")]
    private static (string Mode, string Frame) SampleFlightComputer(Vehicle vehicle)
    {
        var fc = vehicle.FlightComputer;
        var mode = fc.AttitudeMode == FlightComputerAttitudeMode.Manual
            ? "manual"
            : EnumText.Of(fc.AttitudeTrackTarget);
        return (mode, EnumText.Of(fc.AttitudeFrame));
    }

    /// <summary>The <c>ctl/translate</c> read-back: live flags decoded to body-axis signs.</summary>
    private static double3Snap SampleTranslate(Vehicle vehicle)
    {
        var (x, y, z) = TranslateActuator.Read(vehicle);
        return new double3Snap(x, y, z);
    }

    /// <summary>The <c>ctl/rotate</c> read-back: live rotation flags decoded to body-axis signs.</summary>
    private static double3Snap SampleRotate(Vehicle vehicle)
    {
        var (x, y, z) = RotateActuator.Read(vehicle);
        return new double3Snap(x, y, z);
    }

    // ---- orbit ------------------------------------------------------------------------------

    private static OrbitSnapshot? CoreOrbit(Vehicle vehicle, IParentBody? parent)
    {
        if (vehicle.Orbit is not { } o || parent is null)
            return null;
        return new OrbitSnapshot(
            // KSA apsides are radii from the body center; the /sim contract is altitudes.
            Sanitize.ApoapsisToAltitude(o.Apoapsis, parent.MeanRadius, o.IsBound()),
            Sanitize.RadiusToAltitude(o.Periapsis, parent.MeanRadius),
            Sanitize.Finite(o.Eccentricity),
            Sanitize.Finite(o.Inclination * RadToDeg), // stored in radians
            Sanitize.Finite(o.SemiMajorAxis),
            Sanitize.Finite(o.Period));
    }

    [KsaAnchor("Orbit.StateVectors.TrueAnomaly.Degrees; LongitudeOfAscendingNode/ArgumentOfPeriapsis (rad); "
               + "Orbit.{Apoapsis,Periapsis,IsBound()}; "
               + "Vehicle.NextApoapsisTime/NextPeriapsisTime/NextPatchEventTime (UniverseTime)",
        SourceFile = "KSA/Orbit.cs:1180,1819 / KSA/Vehicle.cs / KSA/UniverseTime.cs", Verified = "2026-09-25",
        GameVersion = "2026.9.22.5482", Risk = ChurnRisk.Low,
        Notes = "SEMANTIC DRIFT at rev 5211 — KSA replaced SimTime (double seconds) with UniverseTime "
            + "(Int128 nanoseconds). The 'no such event' sentinel changed from SimTime.PositiveInfinity "
            + "to UniverseTime.EndOfTime (Int128.MaxValue ns), whose .Seconds() is a FINITE ~1.7e29 and "
            + "so passes Sanitize.Finite unchanged instead of scrubbing to 0. Every apsis/patch time is "
            + "therefore routed through UtOrZero/TimeUntil, which test IsSaturated() first to preserve "
            + "the established 0 = 'no such event' /sim contract."
            + "5402 NEW GATING (debris only): PhysicsBubble.RunVehiclePostWorkInner skips RecalculateFlightPlan and the burn-plan refresh when vehicleState.IsDebris, so on a debris/fragment vessel next_apoapsis_ut / next_periapsis_ut / next_patch_event_ut are FROZEN at their spawn values while position/velocity keep integrating. Real vessels are unaffected; the members themselves are unchanged."
            + " 5482 (fixes a pre-existing leak surfaced by rev 5439): the state-vector orbit build stores "
            + "apoapsis = a*(1+e) for hyperbolic orbits (Orbit.cs:1637, identical at 5438) — FINITE and large "
            + "negative, so Sanitize.RadiusToAltitude passed it through. Both CoreOrbit and FullOrbit now gate "
            + "it on Orbit.IsBound() (0 when unbound, matching time_to_ap), the gate KSA's Universe Manifest "
            + "adopted at 5439. Orbit.ApoapsisAltitude/PeriapsisAltitude (new at 5439) are plain "
            + "radius-minus-MeanRadius and are not used.")]
    private static OrbitSnapshot? FullOrbit(Vehicle vehicle, IParentBody? parent, double utSeconds)
    {
        if (vehicle.Orbit is not { } o || parent is null)
            return null;
        return new OrbitSnapshot(
            Sanitize.ApoapsisToAltitude(o.Apoapsis, parent.MeanRadius, o.IsBound()),
            Sanitize.RadiusToAltitude(o.Periapsis, parent.MeanRadius),
            Sanitize.Finite(o.Eccentricity),
            Sanitize.Finite(o.Inclination * RadToDeg),
            Sanitize.Finite(o.SemiMajorAxis),
            Sanitize.Finite(o.Period))
        {
            LanDeg = Sanitize.Finite(o.LongitudeOfAscendingNode * RadToDeg),
            ArgPeDeg = Sanitize.Finite(o.ArgumentOfPeriapsis * RadToDeg),
            TrueAnomalyDeg = Sanitize.Finite(o.StateVectors.TrueAnomaly.Degrees),
            TimeToApoapsis = TimeUntil(vehicle.NextApoapsisTime, utSeconds),
            TimeToPeriapsis = TimeUntil(vehicle.NextPeriapsisTime, utSeconds),
            NextPatchEventUt = UtOrZero(vehicle.NextPatchEventTime),
        };
    }

    /// <summary>
    ///     A <see cref="UniverseTime"/> as absolute UT seconds, or 0 when it carries the
    ///     "no such event" sentinel. KSA saturates missing times to
    ///     <c>UniverseTime.EndOfTime</c>/<c>BeginningOfTime</c> (Int128 Max/Min nanoseconds); unlike
    ///     the old <c>SimTime.PositiveInfinity</c> those convert to a finite ~1.7e29 seconds, which
    ///     <see cref="Sanitize.Finite"/> would happily pass through as a real timestamp.
    /// </summary>
    private static double UtOrZero(UniverseTime target)
        => target.IsSaturated() ? 0 : Sanitize.Finite(target.Seconds());

    private static double TimeUntil(UniverseTime target, double utSeconds)
    {
        if (target.IsSaturated())
            return 0; // no such event on this orbit (KSA's EndOfTime sentinel)
        var dt = Sanitize.Finite(target.Seconds()) - utSeconds;
        return dt > 0 ? dt : 0;
    }

    [KsaAnchor("Vehicle.NavBallData{AttitudeAngles(int3,deg),ThrustWeightRatio,DeltaV,Frame,Speed}",
        SourceFile = "KSA/NavBallData.cs / KSA/Vehicle.cs", Verified = "2026-11-08", GameVersion = "2026.11.10.5801",
        Risk = ChurnRisk.Medium,
        Notes = "AttitudeAngles X/Y/Z = pitch/yaw/roll in whole degrees. SEMANTIC DRIFT at rev 5114 — "
            + "BOTH navball performance values changed meaning while keeping their names: DeltaVInVacuum "
            + "was renamed to DeltaV and is now Parts.PerformanceSequences.FindActiveSequenceDeltaV() "
            + "(the ACTIVE staging sequence's propellant-aware dV) rather than the whole-stack vacuum "
            + "rocket equation; ThrustWeightRatio's numerator moved from TotalEngineVacuumThrust to "
            + "ComputeActiveThrust(AtmosphericPressure), so it is now atmosphere-corrected and excludes "
            + "engines that cannot produce thrust. Both flow to /sim navball/deltav + navball/twr. "
            + "5348 (rev 5318): NavBallData and Vehicle.UpdateNavballData are unchanged, but the "
            + "sequence-to-parts grouping beneath them is not — SequencePerformanceList now iterates "
            + "part.GetSubtreeSequencedModules() and matches each MODULE's own Sequence instead of "
            + "testing part.Sequenceable + the part's Sequence, and decoupler jettison-mass attribution "
            + "changed the same way. That is the 'a part assigned to sequence 0 silently zeroed the "
            + "vehicle's delta-v and TWR' fix, so these two reads will differ (correctly) from the 5261 "
            + "baseline on affected vehicles. 5801: TWR uses the magnitude of the vector sum of live nozzle thrust, divided by mass and parent surface gravity; delta-v remains the active sequence value.")]
    private static NavballSnapshot SampleNavball(Vehicle vehicle)
    {
        ref readonly var nb = ref vehicle.NavBallData;
        return new NavballSnapshot(
            nb.AttitudeAngles.X, nb.AttitudeAngles.Y, nb.AttitudeAngles.Z,
            Sanitize.Finite(nb.ThrustWeightRatio), Sanitize.Finite(nb.DeltaV),
            EnumText.Of(nb.Frame), Sanitize.Finite(nb.Speed));
    }

    [KsaAnchor("Vehicle.PhysicsEnvironment{AtmosphericPressure,AtmosphericDensity,OceanDensity,TerrainRadius}; "
               + "Vehicle.ComputeDynamicPressure(); AccelerationBody/AngularAccelerationBody",
        SourceFile = "KSA/PhysicsEnvironment.cs:83,109 / KSA/TerrainRadiusCache.cs / KSA/Vehicle.cs", Verified = "2026-11-08",
        GameVersion = "2026.11.10.5801", Risk = ChurnRisk.Low,
        Notes = "5482: the members read are unchanged. Two inherited value drifts: rev 5451 — "
            + "RecomputePositionalValues now takes a closest-parent-relative position (it used to add an "
            + "origin-parent offset, which could feed gravity/atmosphere from the WRONG body in a multi-body "
            + "bubble); rev 5460 — TerrainRadius comes from TerrainRadiusCache.ComputeRadiusCcf(..., 0.25), "
            + "re-sampled only after ~0.25 m of lateral motion. Revs 5455/5479 let more lone vessels go on "
            + "rails, which can change environment/acceleration and body-rate readings for those vessels." + " 5801: dynamic pressure uses the new layered PhysicalAtmosphere.")]
    private static EnvironmentSnapshot SampleEnvironment(Vehicle vehicle)
    {
        ref readonly var env = ref vehicle.PhysicsEnvironment;
        var accel = vehicle.AccelerationBody;
        var gForce = Sanitize.Finite(accel.Length() / StandardGravity);
        return new EnvironmentSnapshot(
            Sanitize.Finite(env.AtmosphericPressure),
            Sanitize.Finite(env.AtmosphericDensity),
            Sanitize.Finite(vehicle.ComputeDynamicPressure()),
            Sanitize.Finite(env.OceanDensity),
            Sanitize.Finite(env.TerrainRadius),
            Vec(accel),
            Vec(vehicle.AngularAccelerationBody),
            gForce);
    }

    // ---- engines (M9 core + G3 throttle/propellant, one pass) --------------------------------

    [KsaAnchor("vehicle.Parts.Modules.Get<EngineController>(); .IsActive, .VacuumData{ThrustMax,MassFlowRateMax}",
        SourceFile = "KSA/EngineController.cs", Verified = "2026-08-23", GameVersion = "2026.8.22.5348", Risk = ChurnRisk.Medium,
        Notes = "Isp computed thrust/(massflow·g0). Index is the vessel-level ordinal the control addresses. "
            + "4826: Decoupler.Decouple no longer force-deactivates the separated stage's IActivate modules, "
            + "so engines/<n>/active on a just-decoupled vehicle retains its pre-split state (was: false). "
            + "5348: the ThrusterController constructor dropped its part.ActivateInStage(null) broadcast, "
            + "so engines/<n>/active on a part that co-hosts RCS now reads an honest spawn default "
            + "instead of a spurious true. 5482 (rev 5464): VacuumData is still a plain field, now written by "
            + "the lazily-flushed PartTree.RecomputeRocketControls (PartTree.cs:541, flushed in PrepareFrame, "
            + "Program.cs:2209), so after a structural change thrust_vac/isp can lag one frame. "
            + "RocketControllerData.ComputeFromCores lost its (unused) CoM argument; ThrustMax/MassFlowRateMax "
            + "are unchanged.")]
    [KsaAnchor("EngineControllerState{CommandThrottle,IsPropellantAvailable} via ModuleStateful.TryGetFrom",
        SourceFile = "KSA/EngineControllerState.cs", Verified = "2026-07-14", GameVersion = "2026.7.5.4892", Risk = ChurnRisk.Medium,
        Notes = "Read in the same pass as the module walk (GP3); detail-off skips the state fetch and "
            + "leaves ThrottleCmd/PropellantAvailable at the record defaults, exactly as before. "
            + "4892: FlightComputer.CommandEngineThrottles now zeroes CommandThrottle/CommandBurnTime "
            + "when no burn is commanded, so engines/<n>/throttle reads an honest 0 after burn end "
            + "instead of the last commanded value (members unchanged).")]
    private static List<EngineSnapshot> SampleEngines(Vehicle vehicle, bool detail)
    {
        var modules = vehicle.Parts.Modules.Get<EngineController>();
        var engines = new List<EngineSnapshot>(modules.Length);
        if (detail && modules.Length > 0
            && TryStates<EngineController, EngineControllerState, EngineControllerGlobalState, EmptyStruct>(
                vehicle, out var states))
        {
            for (var i = 0; i < modules.Length; i++)
            {
                var engine = modules[i];
                ref readonly var st = ref states.GetState(engine);
                engines.Add(BuildEngine(engine, i,
                    Sanitize.Finite(st.CommandThrottle), st.IsPropellantAvailable));
            }
        }
        else
        {
            // detail off (or no state list): ThrottleCmd/PropellantAvailable keep the record
            // defaults, exactly like the pre-GP3 core pass.
            for (var i = 0; i < modules.Length; i++)
                engines.Add(BuildEngine(modules[i], i, throttleCmd: 0, propellantAvailable: false));
        }

        return engines;
    }

    private static EngineSnapshot BuildEngine(EngineController engine, int index,
        double throttleCmd, bool propellantAvailable)
    {
        double vacThrust = engine.VacuumData.ThrustMax.Length();
        double massFlow = engine.VacuumData.MassFlowRateMax;
        var isp = massFlow > 0 ? vacThrust / (massFlow * StandardGravity) : 0;
        return new EngineSnapshot(index, engine.IsActive,
            Sanitize.Finite(vacThrust), Sanitize.Finite(isp))
        {
            MinThrottle = Sanitize.Finite(engine.MinimumThrottle),
            ThrottleCmd = throttleCmd,
            PropellantAvailable = propellantAvailable,
        };
    }

    // ---- tanks -------------------------------------------------------------------------------

    [KsaAnchor("vehicle.Parts.Modules.Get<Tank>().Moles; vehicle.Parts.Moles.GetState(mole).Mass; "
            + "Mole.FilledFraction; Mole.GetStoredMass(ContainerVolume) (capacity; 5018/rev 4992: renamed from GetLiquidMass)",
        SourceFile = "KSA/Tank.cs / KSA/Mole.cs / Content/Core/CoreFairingAGameData.xml", Verified = "2026-10-29", GameVersion = "2026.10.25.5707", Risk = ChurnRisk.Low,
        Notes = "A Tank holds one Mole per substance; amounts live in the SoA Moles state list. "
            + "4892: the rev-4884 combustion->Reactions refactor is additive here (Tank gains "
            + "RoleAffinity/AssignedMix; Moles/MoleState/FilledFraction untouched) - tanks now "
            + "auto-assign a propellant mix by affinity and the substance catalog changed, so tank "
            + "resource names on new vehicles differ from the 4826 era. "
            + "5018/rev 4992 (solid rocket motors): Mole.GetLiquidMass -> GetStoredMass (and "
            + "GetLiquidVolume -> GetStoredVolume) - a rename that generalizes Liquid to "
            + "Liquid|Solid. Tank moles were liquids then, so the value was unchanged. Solid "
            + "propellant lives on the NEW SolidGrainSegment module (ISubstanceStore, not a Tank) "
            + "and is therefore NOT listed in tanks/ - but it IS counted in Vehicle.PropellantMass, "
            + "so on SRB vehicles mass/propellant > sum(tanks). Solid propellant is surfaced "
            + "separately by SampleSrbs (srb/<n>/), not here. "
            + "5482 CONTENT DRIFT (rev 5475): seven nosecone/adapter parts (NoseconeC/E/F/G/H, "
            + "InterstageBridge2W1WB/3W2WB) gained a <Tank> (Cylindrical or the new ConicalTank template), so "
            + "vessels carrying them gain tanks/<n> rows and later tank ordinals shift. Cylindrical capacity math "
            + "now delegates to the conical path with equal radii — analytically unchanged. "
            + "5707 GAS STORAGE (rev 5701): a tank may now hold a gas. Tank.CanHold admits one only when the "
            + "tank's RatedPressure (from wall material strength + thickness) is > 0 and the gas is the mix's "
            + "only reactant; the gas Mole gets ContainerPressure = RatedPressure, and GetStoredMass/"
            + "GetStoredVolume branch on IsGas (Mole.IsStorable was removed). So capacity is the gas mass "
            + "at rated pressure and fraction = mass/capacity — both still correct. Stock content has no gas "
            + "reactants. Rev 5651: a tank fed only by a fuel line now auto-fills with the donor's propellant, "
            + "so such vessels gain tanks/<n> rows. Pressure itself is not exposed (coverage gap).")]
    private static List<TankSnapshot> SampleTanks(Vehicle vehicle)
    {
        var tanks = new List<TankSnapshot>();
        var moleStates = vehicle.Parts.Moles;
        foreach (var tank in vehicle.Parts.Modules.Get<Tank>())
        {
            foreach (var mole in tank.Moles)
            {
                ref readonly var state = ref moleStates.GetState(mole);
                double amount = state.Mass;
                double capacity = mole.GetStoredMass(mole.ContainerVolume);
                tanks.Add(new TankSnapshot(mole.SubstancePhase.Name,
                    Sanitize.Finite(amount), Sanitize.Finite(capacity))
                {
                    Fraction = Math.Clamp(Sanitize.Finite(mole.FilledFraction(in state)), 0, 1),
                });
            }
        }

        return tanks;
    }

    // ---- solid rocket motors (SRBs) -------------------------------------------------------------

    [KsaAnchor("vehicle.Parts.RocketCores.{Modules,GetState} filtered to SolidMotor; "
        + "SolidMotor.{Stack,Propellant,DefaultGeometry,UnburnableGrainMass,AreaRatio,ComputeBurningArea}; "
        + "SolidGrainSegment.{Grain,Propellant,InitialGrainMass,UnburnableGrainMass,CasingInnerRadius,"
        + "Length,GrainVolume,ComputeGrainDepth}; RocketCoreState.{Throttle,IsPropellantAvailable,"
        + "MassFlowRate,ThrustTimeRemaining,Conditions.{Core,Exit}.{Pressure,Temperature}}",
        SourceFile = "KSA/SolidMotor.cs / KSA/SolidGrainSegment.cs / KSA/RocketCoreState.cs / KSA/PartTree.cs:537,621",
        Verified = "2026-09-25", GameVersion = "2026.9.22.5482", Risk = ChurnRisk.Medium,
        Notes = "5018/rev 4992 added solid rocket motors. A SolidMotor is a RocketCore (so it lives in "
            + "the shared Parts.RocketCores SoA list alongside Combustor) driven by an ordinary "
            + "EngineController - which is why SRBs already appear in engines/<n>. Its propellant is "
            + "NOT a Tank: it lives in SolidGrainSegment.Grain (a solid Mole), invisible to "
            + "Modules.Get<Tank>() and therefore to tanks/. This reader is the only place solid "
            + "propellant state is readable. Read-only by design: a lit solid cannot be throttled or "
            + "shut down (SolidMotor.UpdateState forces Throttle to 0 or 1), so ignition stays on the "
            + "engine surface. Filtering Parts.RocketCores.Modules by type deliberately avoids the "
            + "brand-new rev-4990 StateList.GetUsing<TSub>() segment enumerator - Modules/GetState are "
            + "the long-stable APIs the rest of this reader uses. 5482 (rev 5464): SolidMotor.Stack is still a "
            + "plain field, now rebuilt by the lazily-flushed PartTree.RecomputeSolidMotorStacks, so "
            + "srb/<n>/stack_valid can lag one frame after staging/decouple; members unchanged.")]
    private static IReadOnlyList<SrbSnapshot> SampleSrbs(Vehicle vehicle)
    {
        var cores = vehicle.Parts.RocketCores;
        var coreModules = cores.Modules;
        if (coreModules.Length == 0)
            return [];

        // GP3/GP1: most vessels carry no SRB — allocate nothing until the first one is found.
        List<SrbSnapshot>? srbs = null;
        var moleStates = vehicle.Parts.Moles.States;
        var engines = vehicle.Parts.Modules.Get<EngineController>();
        var index = 0;

        for (var i = 0; i < coreModules.Length; i++)
        {
            if (coreModules[i] is not SolidMotor motor)
                continue;

            ref readonly var st = ref cores.GetState(motor);
            var stack = motor.Stack;
            var segments = stack.Segments;

            double mass = 0, massInitial = 0;
            List<SrbSegmentSnapshot>? segSnaps = null;
            for (var s = 0; s < segments.Length; s++)
            {
                var seg = segments[s];
                var grain = seg.Grain;
                double segMass = grain is not null ? moleStates[grain.StatesIdx].Mass : 0;
                double segInitial = seg.InitialGrainMass;
                double segUnburnable = seg.UnburnableGrainMass;
                mass += segMass;
                massInitial += segInitial;

                (segSnaps ??= new List<SrbSegmentSnapshot>(segments.Length)).Add(
                    new SrbSegmentSnapshot(s, Sanitize.Finite(segMass), Sanitize.Finite(segInitial))
                    {
                        PartInstanceId = seg.FullPart.InstanceId,
                        Substance = seg.Propellant?.Name ?? "",
                        Grain = seg.Geometry.Id,
                        MassUnburnableKg = Sanitize.Finite(segUnburnable),
                        Fraction = UsableFraction(segMass, segInitial, segUnburnable),
                        RadiusM = Sanitize.Finite(seg.CasingInnerRadius),
                        LengthM = Sanitize.Finite(seg.Length),
                        VolumeM3 = Sanitize.Finite(seg.GrainVolume),
                        // ComputeGrainDepth returns depth normalized by the casing radius (the LUT's
                        // own unit); scale it back to meters so the published value has a real unit.
                        BurnDepthM = Sanitize.Finite(seg.ComputeGrainDepth((float)segMass)
                                                     * seg.CasingInnerRadius),
                    });
            }

            double unburnable = motor.UnburnableGrainMass;
            srbs ??= new List<SrbSnapshot>();
            srbs.Add(new SrbSnapshot(index, st.Throttle > 0,
                Sanitize.Finite(mass), Sanitize.Finite(massInitial))
            {
                EngineIndex = EngineIndexOf(engines, motor.Controller),
                PartInstanceId = motor.Parent.FullPart.InstanceId,
                Substance = motor.Propellant.Name,
                Grain = motor.DefaultGeometry.Id,
                GrainShape = motor.DefaultGeometry.Shape,
                StackValid = stack.IsValid,
                StackError = stack.ErrorMessage ?? "",
                PropellantAvailable = st.IsPropellantAvailable,
                MassUnburnableKg = Sanitize.Finite(unburnable),
                MassBurnableKg = Sanitize.Finite(Math.Max(mass - unburnable, 0)),
                Fraction = UsableFraction(mass, massInitial, unburnable),
                MassFlowKgS = Sanitize.Finite(st.MassFlowRate),
                BurnTimeRemainingS = Sanitize.Finite(st.ThrustTimeRemaining),
                ChamberPressurePa = Sanitize.Finite(st.Conditions.Core.Pressure),
                ChamberTemperatureK = Sanitize.Finite(st.Conditions.Core.Temperature),
                ExitPressurePa = Sanitize.Finite(st.Conditions.Exit.Pressure),
                ExitTemperatureK = Sanitize.Finite(st.Conditions.Exit.Temperature),
                BurningAreaM2 = Sanitize.Finite(motor.ComputeBurningArea(moleStates)),
                AreaRatio = Sanitize.Finite(motor.AreaRatio),
                Segments = (IReadOnlyList<SrbSegmentSnapshot>?)segSnaps ?? [],
            });
            index++;
        }

        return (IReadOnlyList<SrbSnapshot>?)srbs ?? [];
    }

    /// <summary>Usable grain remaining as a fraction 0..1 of the usable grain when new.</summary>
    private static double UsableFraction(double mass, double initial, double unburnable)
    {
        var usableNew = initial - unburnable;
        if (!(usableNew > 0))
            return 0;
        return Math.Clamp(Sanitize.Finite((mass - unburnable) / usableNew), 0, 1);
    }

    /// <summary>
    ///     The <c>engines/&lt;n&gt;</c> ordinal of the controller that ignites a solid motor, or
    ///     <c>-1</c>. Matches <see cref="SampleEngines"/>'s indexing (position in the same span).
    /// </summary>
    private static int EngineIndexOf(ReadOnlySpan<EngineController> engines, IActivate? controller)
    {
        if (controller is not EngineController owner)
            return -1;
        for (var i = 0; i < engines.Length; i++)
            if (ReferenceEquals(engines[i], owner))
                return i;
        return -1;
    }

    // ---- battery / power ----------------------------------------------------------------------

    [KsaAnchor("vehicle.Parts.Batteries.GetState(b).Charge, b.MaximumCapacity",
        SourceFile = "KSA/Battery.cs", Verified = "2026-06-27", GameVersion = "2026.6.9.4750", Risk = ChurnRisk.Low,
        Notes = "Charge fraction + capacity (Joules) summed across all batteries; null when none. Walked "
            + "once per sample (GP3 — the fraction and capacity come from the same pass). 4750/rev 4681: "
            + "Charge/MaximumCapacity are now the Joules struct (.Value() float, magnitude unchanged).")]
    private static (double? Fraction, double? CapacityJoules) SampleBattery(Vehicle vehicle)
    {
        var batteries = vehicle.Parts.Batteries;
        double charge = 0, capacity = 0;
        foreach (var battery in batteries.Modules)
        {
            charge += batteries.GetState(battery).Charge.Value();
            capacity += battery.MaximumCapacity.Value();
        }

        return capacity > 0
            ? (Math.Clamp(Sanitize.Finite(charge / capacity), 0, 1), Sanitize.Finite(capacity))
            : (null, null);
    }

    [KsaAnchor("vehicle.Parts.PowerConsumers.GetState(c).Consumed (Watts; .Value() float)",
        SourceFile = "KSA/PowerConsumerState.cs", Verified = "2026-06-27", GameVersion = "2026.6.9.4750", Risk = ChurnRisk.Medium, Notes = "Instantaneous watts (W); 4750/rev 4681 Joules→Watts.")]
    private static double SamplePowerConsumed(Vehicle vehicle)
    {
        double total = 0;
        var consumers = vehicle.Parts.PowerConsumers;
        foreach (var consumer in consumers.Modules)
            total += consumers.GetState(consumer).Consumed.Value();
        return Sanitize.Finite(total);
    }

    // ---- RCS / solar / generators / lights / docking / decouplers -----------------------------

    [KsaAnchor("vehicle.Parts.Modules.Get<ThrusterController>(); .IsActive; ThrusterControllerState{ControlMap,IsPropellantAvailable}",
        SourceFile = "KSA/ThrusterController.cs", Verified = "2026-07-03", GameVersion = "2026.7.3.4826", Risk = ChurnRisk.Medium,
        Notes = "4826: Decoupler.Decouple no longer force-deactivates the separated stage's IActivate modules, "
            + "so rcs/<n>/active on a just-decoupled vehicle retains its pre-split state (was: false).")]
    private static IReadOnlyList<RcsSnapshot> SampleRcs(Vehicle vehicle)
    {
        var modules = vehicle.Parts.Modules.Get<ThrusterController>();
        if (modules.Length == 0)
            return [];
        var hasStates =
            TryStates<ThrusterController, ThrusterControllerState, ThrusterControllerGlobalState, EmptyStruct>(
                vehicle, out var states);
        var result = new List<RcsSnapshot>(modules.Length);
        for (var i = 0; i < modules.Length; i++)
        {
            var thruster = modules[i];
            var map = "None";
            var propellant = false;
            if (hasStates)
            {
                ref readonly var st = ref states.GetState(thruster);
                map = EnumText.Of(st.ControlMap);
                propellant = st.IsPropellantAvailable;
            }

            result.Add(new RcsSnapshot(i, thruster.IsActive, propellant, map));
        }

        return result;
    }

    [KsaAnchor("vehicle.Parts.Modules.Get<SolarPanel>(); SolarPanelState{Produced,IsOccluded,SunAoA,SunEfficiency}; "
               + "SolarTrackerState.CurrentAngle",
        SourceFile = "KSA/SolarPanel.cs / KSA/SolarTracker.cs", Verified = "2026-06-27", GameVersion = "2026.6.9.4750", Risk = ChurnRisk.Medium,
        Notes = "Produced is instantaneous watts (W) (4750/rev 4681 Joules→Watts), and the per-panel values "
                + "are accumulated into the vessel PowerProducedW sum in this same pass (GP3 — no separate "
                + "power-state read). AnimationIndex comes from the AnimationLinks cache; tracker 1:1 by "
                + "index when counts match.")]
    private static (IReadOnlyList<SolarSnapshot> Panels, double ProducedW) SampleSolar(
        Vehicle vehicle, AnimationLinks.Entry links)
    {
        var panels = vehicle.Parts.Modules.Get<SolarPanel>();
        if (panels.Length == 0)
            return ([], 0);

        var hasStates = TryStates<SolarPanel, SolarPanelState, EmptyStruct, EmptyStruct>(vehicle, out var states);

        // Trackers are separate modules; correlate 1:1 by index only when the counts match, and
        // extract their angles up front so the StateList ref struct stays inside its guard.
        var trackers = vehicle.Parts.Modules.Get<SolarTracker>();
        double[]? trackerAngles = null;
        if (trackers.Length == panels.Length
            && TryStates<SolarTracker, SolarTrackerState, EmptyStruct, EmptyStruct>(vehicle, out var trackerStates))
        {
            trackerAngles = new double[trackers.Length];
            for (var i = 0; i < trackers.Length; i++)
                trackerAngles[i] = trackerStates.GetState(trackers[i]).CurrentAngle * RadToDeg;
        }

        double producedTotal = 0;
        var result = new List<SolarSnapshot>(panels.Length);
        for (var i = 0; i < panels.Length; i++)
        {
            var panel = panels[i];
            double produced = 0, sunAoa = 0, efficiency = 0;
            var occluded = false;
            if (hasStates)
            {
                ref readonly var st = ref states.GetState(panel);
                produced = st.Produced.Value();
                occluded = st.IsOccluded;
                sunAoa = st.SunAoA * RadToDeg;
                efficiency = st.SunEfficiency;
            }

            producedTotal += produced;
            result.Add(new SolarSnapshot(i, Sanitize.Finite(produced), occluded,
                Sanitize.Finite(sunAoa), Sanitize.Finite(efficiency),
                trackerAngles is not null, Sanitize.Finite(trackerAngles?[i] ?? 0),
                AnimationIndex: links.SolarAnimationIndex[i]));
        }

        return (result, producedTotal);
    }

    [KsaAnchor("vehicle.Parts.Modules.Get<Generator>(); GeneratorState{Active,Produced (Watts)}",
        SourceFile = "KSA/Generator.cs", Verified = "2026-06-27", GameVersion = "2026.6.9.4750", Risk = ChurnRisk.Medium,
        Notes = "Produced is instantaneous watts (W); 4750/rev 4681 Joules→Watts. Per-generator values are "
            + "accumulated into the vessel PowerProducedW sum in this same pass (GP3).")]
    private static (IReadOnlyList<GeneratorSnapshot> Generators, double ProducedW) SampleGenerators(Vehicle vehicle)
    {
        var modules = vehicle.Parts.Modules.Get<Generator>();
        if (modules.Length == 0
            || !TryStates<Generator, GeneratorState, EmptyStruct, EmptyStruct>(vehicle, out var states))
            return ([], 0);
        double producedTotal = 0;
        var result = new List<GeneratorSnapshot>(modules.Length);
        for (var i = 0; i < modules.Length; i++)
        {
            ref readonly var st = ref states.GetState(modules[i]);
            var produced = st.Produced.Value();
            producedTotal += produced;
            result.Add(new GeneratorSnapshot(i, st.Active, Sanitize.Finite(produced)));
        }

        return (result, producedTotal);
    }

    [KsaAnchor("vehicle.Parts.Modules.Get<LightModule>(); .Template.Intensity.Value/.ColorRgb/.OuterAngle.Value/.InnerAngle.Value; "
               + "Parent.FullPart.LightSwitch.LightIsActive",
        SourceFile = "KSA/LightModule.cs", Verified = "2026-06-23", Risk = ChurnRisk.High,
        Notes = "Template internals are High-churn; on-state reads the part's LightSwitch PowerConsumer. "
                + "OuterAngle/InnerAngle are the spotlight cone half-angles (radians); exposed as "
                + "outer_angle/inner_angle (degrees) — read per tick, NOT cached, because the light "
                + "controls write them live. AnimationIndex comes from the AnimationLinks cache (GP3), "
                + "so lights/<n>/goal co-locates the deploy control alongside on/brightness/color/angles.")]
    private static IReadOnlyList<LightSnapshot> SampleLights(Vehicle vehicle, AnimationLinks.Entry links)
    {
        var modules = vehicle.Parts.Modules.Get<LightModule>();
        if (modules.Length == 0)
            return [];
        var result = new List<LightSnapshot>(modules.Length);
        for (var i = 0; i < modules.Length; i++)
        {
            var light = modules[i];
            var on = light.Parent.FullPart.LightSwitch?.LightIsActive ?? false;
            double intensity = light.Template.Intensity.Value;
            var rgb = light.Template.ColorRgb;
            result.Add(new LightSnapshot(i, on, Sanitize.Finite(intensity),
                new double3Snap(Sanitize.Finite(rgb.R), Sanitize.Finite(rgb.G), Sanitize.Finite(rgb.B)),
                AnimationIndex: links.LightAnimationIndex[i])
            {
                OuterAngleDeg = Sanitize.Finite(light.Template.OuterAngle.Value * RadToDeg),
                InnerAngleDeg = Sanitize.Finite(light.Template.InnerAngle.Value * RadToDeg),
            });
        }

        return result;
    }

    [KsaAnchor("vehicle.Parts.Modules.Get<DockingPort>(); .Docked, .DockedToPart.Id, .PushoffImpulse",
        SourceFile = "KSA/DockingPort.cs", Verified = "2026-06-27", GameVersion = "2026.6.9.4750",
        Risk = ChurnRisk.Medium,
        Notes = "PushoffImpulse is a public required float (newton-seconds, N·s) seeded from "
            + "DockingPortTemplate.PushoffImpulse (stock 7000 N·s); the undock separation impulse "
            + "Vehicle.Split(Connector, splitImpulse) applies. Read here so the debug control reads it "
            + "back. 4750 (rev 4683) renamed PushoffForce→PushoffImpulse, force (N)→impulse (N·s).")]
    private static IReadOnlyList<DockingSnapshot> SampleDocking(Vehicle vehicle)
    {
        var modules = vehicle.Parts.Modules.Get<DockingPort>();
        if (modules.Length == 0)
            return [];
        var result = new List<DockingSnapshot>(modules.Length);
        for (var i = 0; i < modules.Length; i++)
        {
            var port = modules[i];
            result.Add(new DockingSnapshot(i, port.Docked, port.DockedToPart?.Id)
            {
                PushoffImpulseNs = Sanitize.Finite(port.PushoffImpulse),
            });
        }

        return result;
    }

    [KsaAnchor("vehicle.Parts.Modules.Get<Decoupler>(); .IsActive (fired, irreversible); .IsEnabled",
        SourceFile = "KSA/Decoupler.cs:71,73 / Content/Core/CoreFairingAGameData.xml", Verified = "2026-09-25",
        GameVersion = "2026.9.22.5482", Risk = ChurnRisk.Medium,
        Notes = "4826: Decoupler.Decouple dropped its fire-time cascade that walked the separated vehicle "
            + "deactivating every IActivate module — module active/fired state on the separated stage now "
            + "persists as-is. IsActive itself (fired, irreversible) is unchanged. 5168 (rev 5132): "
            + "Decoupler gained IEnable + IsEnabled/SetIsEnabled (players can disable a part's decoupler "
            + "module, e.g. to turn an adapter into a static fairing) and SetIsActive is now gated on it, "
            + "so a disabled decoupler silently ignores a fire — surfaced as decouplers/<n>/enabled and "
            + "enforced with EOPNOTSUPP in DecouplerActuator. 5348: Decoupler is now a multi-instance "
            + "component module (PartTemplate.Decoupler deleted; instances come from "
            + "template.Components), so the one-decoupler-per-part assumption behind these ordinals is "
            + "no longer structural — stock content still satisfies it. IsActive/IsEnabled unchanged; "
            + "the cited line numbers moved. 5482 CONTENT DRIFT (rev 5475): Decoupler.cs is unchanged, but "
            + "CoreFairingA_Prefab_InterstageBridge2W1WB/3W2WB LOST their <Decoupler> (they became fuel tanks), "
            + "so decouplers/<n> loses rows on vessels using them, later ordinals shift, and ctl/stage no longer "
            + "separates at those adapters.")]
    private static IReadOnlyList<DecouplerSnapshot> SampleDecouplers(Vehicle vehicle)
    {
        var modules = vehicle.Parts.Modules.Get<Decoupler>();
        if (modules.Length == 0)
            return [];
        var result = new List<DecouplerSnapshot>(modules.Length);
        for (var i = 0; i < modules.Length; i++)
            result.Add(new DecouplerSnapshot(i, modules[i].IsActive, modules[i].IsEnabled));
        return result;
    }

    [KsaAnchor("vehicle.Patch.Encounters; Encounter{Body.Id,GameTime,ClosestDistance}",
        SourceFile = "KSA/PatchedConic.cs / KSA/Encounter.cs / KSA/ConjunctionAssessment.cs",
        Verified = "2026-10-11", GameVersion = "2026.10.10.5554", Risk = ChurnRisk.Medium,
        Notes = "5348: Vehicle.Patch.Encounters and Encounter{Body,GameTime,ClosestDistance} are "
            + "unchanged. Rev 5266's target-gauge rework (FlightPlan.TryFindNextClosestApproach, "
            + "earliest-in-time on the current trajectory, replacing a global-minimum scan) writes "
            + "PatchedConic._closestApproaches — a DIFFERENT list — and Vehicle.FindFinalFlightPlan was "
            + "deleted. These are SOI encounters and are unaffected; they have never reflected planned "
            + "burns."
            + "5402: members unchanged (PatchedConic/Encounter diff is viewport-typed UI signatures). Same debris gating as the apsis times: flight-plan recalculation is skipped for IsDebris vehicles, so encounters/ on a debris row is frozen at spawn."
            + " 5482 POPULATION DRIFT: PatchedConic/Encounter are byte-identical, but the candidate search "
            + "(ConjunctionAssessment.CatchViaClosestApproach) now samples at the new ComputeUnimodalIntervalSeconds "
            + "= 0.5/(1/P1+1/P2), floored at tMax/512 (was 0.5*min(P1,P2), or tMax/4 for non-finite periods), "
            + "so rows and closest_distance/ut can differ from 5438."
            + " 5554 POPULATION DRIFT: revs 5494/5510 add interstellar patch crossings and search "
            + "for encounters on departing/arriving star trajectories. The same Encounters record "
            + "now reports newly reachable planetary and companion-star flybys; body ids still "
            + "resolve through Astronomical.Id.")]
    private static IReadOnlyList<EncounterSnapshot> SampleEncounters(Vehicle vehicle)
    {
        var patch = vehicle.Patch;
        var encounters = patch.Encounters;
        if (encounters.Length == 0)
            return [];
        var result = new List<EncounterSnapshot>(encounters.Length);
        foreach (var e in encounters)
        {
            var body = (e.Body as Astronomical)?.Id ?? "?";
            result.Add(new EncounterSnapshot(body, Sanitize.Finite(e.GameTime.Seconds()),
                Sanitize.Finite(e.ClosestDistance)));
        }

        return result;
    }

    // ---- animations (M9) ----------------------------------------------------------------------

    [KsaAnchor("vehicle.Parts.Modules.Get<KeyframeAnimationModule>(); .TimeGoal, .Shared.Duration, State.{TimeCurrent,DeploymentState}",
        SourceFile = "KSA/KeyframeAnimationModule.cs", Verified = "2026-06-12", Risk = ChurnRisk.Medium,
        Notes = "Deploy fraction = time/Duration. The IsSolar flag comes from the AnimationLinks cache "
                + "(GP3 — the per-tick SubtreeModules.HasAny scan moved there). State read via "
                + "ModuleStateful.TryGetFrom(vehicle.Parts.States, …); falls back to goal-derived.")]
    private static List<AnimationSnapshot> SampleAnimations(Vehicle vehicle, AnimationLinks.Entry links)
    {
        var modules = vehicle.Parts.Modules.Get<KeyframeAnimationModule>();
        var result = new List<AnimationSnapshot>(modules.Length);
        if (modules.Length == 0)
            return result;

        var haveStates = TryStates<KeyframeAnimationModule, KeyframeAnimationModule.State, EmptyStruct, EmptyStruct>(
            vehicle, out var states);

        for (var i = 0; i < modules.Length; i++)
        {
            var module = modules[i];
            double duration = module.Shared.Duration;
            double goalFraction = duration > 0 ? Math.Clamp(module.TimeGoal / duration, 0, 1) : 0;
            double currentFraction = goalFraction;
            string deploymentState;
            if (haveStates)
            {
                ref readonly var state = ref states.GetState(module);
                currentFraction = duration > 0 ? Math.Clamp(state.TimeCurrent / duration, 0, 1) : 0;
                deploymentState = EnumText.Of(state.DeploymentState);
            }
            else
            {
                deploymentState = EnumText.Of(KeyframeAnimationModule
                    .DeriveDeploymentState(module.TimeGoal, module.TimeGoal));
            }

            result.Add(new AnimationSnapshot(i, Sanitize.Finite(goalFraction),
                Sanitize.Finite(currentFraction), deploymentState, links.AnimationIsSolar[i]));
        }

        return result;
    }

    /// <summary>The struct-of-arrays state list for a module type, or false when none on this vehicle.</summary>
    private static bool TryStates<TModule, TState, TGlobal, TFx>(
        Vehicle vehicle, out ModuleStateful<TModule, TState, TGlobal, TFx>.StateList states)
        where TModule : ModuleStateful<TModule, TState, TGlobal, TFx>, IDisposable
        where TState : unmanaged
        where TGlobal : unmanaged
        where TFx : struct
        => ModuleStateful<TModule, TState, TGlobal, TFx>.TryGetFrom(vehicle.Parts.States, out states);

    private static double3Snap Vec(double3 v)
        => new(Sanitize.Finite(v.X), Sanitize.Finite(v.Y), Sanitize.Finite(v.Z));
}
