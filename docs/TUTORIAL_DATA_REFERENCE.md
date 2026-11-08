# Tutorial data reference — the `/sim` surface tutorials are built from

This is the **data reference for writing gatOS tutorials** (the progressive `guides/` series in the
Astro/Starlight site under [`site/`](../site/)). It is a curated, tutorial-oriented view of the
`/sim` API: the exact reads, writes, frames, and pacing rules a flight-computer program needs, each
shown in **both** ways a tutorial will present it — the in-guest `/sim` filesystem **and** the host
HTTP `/v1` mirror.

It is not the catalog. The catalog is [`SPEC_9P_FILESYSTEM.md`](../SPEC_9P_FILESYSTEM.md) (every path,
format, unit, errno, action key); [`SPEC_MCP.md`](../SPEC_MCP.md) is the companion logical JSON
contract for AI-agent clients. This page pulls out the ~20% of the filesystem surface tutorials use 80% of
the time, adds the file↔HTTP correspondence so "show both approaches" is a copy job, and links back
to the SPEC and the [`gatos` skill](../.agents/skills/gatos/SKILL.md) for depth.

> **Companion:** the **`tutorials` skill** (`.agents/skills/tutorials/`) is the *authoring* guide —
> house style, Starlight/MDX mechanics, the tutorial ladder, and the reusable code-snippet library.
> This doc is the *data*; that skill is *how to write it up*. Read both before authoring a tutorial.

---

## 1. The one idea every tutorial rests on

**In a gatOS guest, the live simulation is a filesystem.** Reading a file returns the latest value;
writing certain files actuates the game and returns a real Linux errno on failure. There is no RPC,
no client library required — `cat` and `echo` are the whole API. The *same* surface is mirrored over
HTTP `/v1` (and MQTT), so the identical program logic runs two places:

| A program runs… | It reads with | It writes with | Use it in a tutorial when |
|---|---|---|---|
| **inside the guest** | `cat /sim/<path>` (a plain `read()`) | `echo v > /sim/<path>` (a plain `write()`) | teaching the filesystem-as-API idea; shell one-liners; Python/Rust/Bun shipped into Alpine |
| **on the host** | `GET $GATOS_HTTP/fs/<path>` or an aggregate `GET /v1/…` | `POST /v1/command` (JSON) or `POST /v1/fs/<path>` (raw) | dev/iteration from the player's workstation; language SDKs; dashboards |

- **Host base URL:** `http://127.0.0.1:4242/v1` (defaults from `http_bind_host` and `http_preferred_port`).
- **Guest base URL:** the env var `$GATOS_HTTP` (≈ `http://10.0.2.2:4242/v1`) — or just read `/sim`.

The dual presentation is a **deliberate tutorial requirement**: every tutorial that actuates the game
should show the `/sim` file way and the HTTP way, so a reader can pick whichever fits their context.
The [`tutorials` skill's `authoring.md`](../.agents/skills/tutorials/authoring.md) documents the
synced-`<Tabs>` component that renders the two side by side.

> **MCP is intentionally a different lesson.** It is not a third spelling for every `/sim` path.
> AI-agent integrations use logical JSON resources/tools (`gatos.get_vessel`, `gatos.vessel_control`,
> `gatos.execute_batch`, and so on) documented in `SPEC_MCP.md`. Keep filesystem/HTTP tutorials focused on
> their dual-transport model; write MCP material against its own contract.

---

## 2. THE dual-transport correspondence (the money table)

Every operation a flight tutorial performs, in all three forms. Copy the row for the operation you're
teaching; you now have both approaches.

| Operation | In-guest (`/sim` shell) | Host (HTTP `/v1`) |
|---|---|---|
| **Read a scalar/vector/quat** | `cat /sim/vessels/active/position/cci` | `GET /v1/fs/vessels/active/position/cci` → raw text |
| **Read the atomic vessel doc** | `cat /sim/vessels/active/telemetry` | `GET /v1/vessels/active/telemetry` → JSON (§4) |
| **Read a body constant** | `cat /sim/bodies/Earth/mu` | `GET /v1/fs/bodies/Earth/mu` (or `GET /v1/bodies/Earth`) |
| **Read current time** | `cat /sim/time/ut` | `GET /v1/time` → `{ut,warp,sim_dt,…}` |
| **Write a control (throttle)** | `echo 0.5 > /sim/vessels/active/ctl/throttle` | `POST /v1/fs/vessels/active/ctl/throttle` body `0.5` |
| **Fire a one-shot (ignite)** | `echo 1 > /sim/vessels/active/ctl/ignite` | `POST /v1/fs/vessels/active/ctl/ignite` body `1` |
| **RCS translation (EVA/docking)** | `echo "1 0 0" > /sim/vessels/active/ctl/translate` (body-axis signs; latches — `0 0 0` stops) | `POST /v1/fs/vessels/active/ctl/translate` body `1 0 0` |
| **RCS rotation (own DAP; manual attitude mode)** | `echo "1 0 0" > /sim/vessels/active/ctl/rotate` (torque signs: +x roll right, +y pitch up, +z yaw right; latches — `0 0 0` stops) | `POST /v1/fs/vessels/active/ctl/rotate` body `1 0 0` |
| **Set a named attitude mode** | `echo Prograde > /sim/vessels/active/ctl/attitude_mode` | `POST /v1/fs/vessels/active/ctl/attitude_mode` body `Prograde` |
| **Set a custom attitude quat** | `echo "$x $y $z $w" > …/ctl/attitude_target` | `POST /v1/fs/vessels/active/ctl/attitude_target` body `x y z w` |
| **Schedule a burn** | `echo "$ut $dvx $dvy $dvz" > …/ctl/burn` | `POST /v1/fs/vessels/active/ctl/burn` body `ut dvx dvy dvz` |
| **Generic structured write** | *(write the file above)* | `POST /v1/command` `{"vessel_id","action","value"/"values"/"token"}` (§5) |
| **Wait until a sim time** | `echo <ut> > /sim/time/alarm` then `cat /sim/time/alarm` (parks) | `GET /v1/time/wait?until=<ut>` (long-poll) |
| **Stream events** | `tail -f /sim/events` | `GET /v1/events` (SSE, `data: {…}` lines) |
| **Stream one field on change** | `tail -f`-style loop on `cat` | `GET /v1/fs/<path>?stream=1` (SSE) |
| **Stream a vessel telemetry log** | `tail -f /sim/vessels/active/stream` | `GET /v1/vessels/active/stream` (SSE) |
| **Teleport (set CCI state)** | `echo "$px $py $pz $vx $vy $vz" > /sim/debug/vessels/Hunter/teleport` | `POST /v1/command` `{"vessel_id":"Hunter","action":"debug.teleport","values":[…6…]}` |
| **One-shot impulse kick** | `echo "$x $y $z [cci\|body] [ns\|dv]" > /sim/debug/vessels/Hunter/impulse` | `POST /v1/command` `{"vessel_id":"Hunter","action":"debug.impulse","values":[x,y,z],"token":"body","aux":"dv"}` |
| **Many writes in one tick** | write `<path> <value>` lines + a `commit` line to `/sim/ctl/batch` | `POST /v1/fs/ctl/batch` body = the same multi-line text |
| **Many writes over a timeline** | write `<offsetMs> <path> <value>` lines + `commit` to `/sim/ctl/timed_batch` | `POST /v1/fs/ctl/timed_batch` body = the same multi-line text |
| **Inspect / drive a schedule** | `cat /sim/ctl/schedules/<id>/state`; `echo 0.5 > …/<id>/rate` | `GET /v1/fs/ctl/schedules/<id>/state`; `POST /v1/fs/ctl/schedules/<id>/rate` body `0.5` |
| **Take / release the camera** | `echo 1 > /sim/camera/enabled` … `echo 0 > /sim/camera/enabled` | `POST /v1/fs/camera/enabled` body `1` / `0` |
| **Place & aim the camera** | `echo "-40 0 -6" > /sim/camera/pose/position`; `echo "vessel:X off 0 0 -1.2" > /sim/camera/pose/aim` | `POST /v1/fs/camera/pose/position` / `…/pose/aim` with the same text |
| **Upload & play a camera track** | `cp shot.json /sim/camera/track/shot`; `echo shot > /sim/camera/play` | `POST /v1/fs/camera/track/shot` body = the JSON; `POST /v1/fs/camera/play` body `shot` |

Notes that keep a tutorial honest:

- **`/v1/fs/<path>` is the file mirror** — the path after `/v1/fs/` is *exactly* the `/sim`-relative
  path. So any file in the tree has an HTTP twin by construction. Reads add a trailing `\n`; writes
  take the raw value as the request body.
- **`POST /v1/command` is the structured twin** of a control write — same effect, JSON shape. Prefer
  it for host SDKs; prefer `/v1/fs/…` when a tutorial is literally mirroring a shell `echo`.
- **A failed write carries the errno both ways:** in the guest it's the `write(2)` errno (so a shell
  `echo` prints e.g. `Permission denied` and Python raises `OSError`); over HTTP it's the mapped
  status (`EINVAL`→400, `EACCES`→403, `ENOENT`→404, `EBUSY`→409, `ETIMEDOUT`→504) plus
  `{"errno","message"}`. Full map: [SPEC §2.4](../SPEC_9P_FILESYSTEM.md).
- Aggregate reads (`GET /v1/vessels/{id}`, `/v1/bodies/{id}`) use the **raw** id; the `/v1/fs/` and
  `/sim` paths use the **sanitized** id. Identical for ids that are already `[A-Za-z0-9._-]` (the
  common case — vessel names like `Hunter`). See [SPEC §2.2](../SPEC_9P_FILESYSTEM.md).

---

## 3. Reading telemetry

### 3.1 One atomic doc vs many scalar files

Two read shapes, both on every transport — pick per tutorial:

- **The atomic doc** `vessels/<id>/telemetry` — one JSON object, one self-consistent snapshot (same
  `seq`/`ut` across every field). **This is the right read for a control loop** (no stitching, no
  torn state). Shape in [SPEC §4](../SPEC_9P_FILESYSTEM.md); the fields a flight program touches most:
  `pos_cci`, `vel_cci`, `mass.t`, `alt.radar`, `att_q`, `orbit.*`, `parent`, `sit`, `warp`, `seq`,
  `ut`, `controllable`.
- **Scalar files** `vessels/<id>/position/cci`, `…/mass/total`, `…/attitude/quat`, … — one value per
  file. Best for **shell one-liners and teaching**, where reading a single named file is the clearest
  possible demonstration. `vessels/active/…` is a live alias of the controlled vessel — use it so a
  tutorial needs no vessel id.

A good progression: early tutorials read individual scalar files (concrete, obvious); once a reader is
running a loop, switch them to the atomic `telemetry` doc and explain *why* (consistency).

### 3.2 The vessel fields tutorials use

| What | Scalar file (`vessels/<id>/…`) | In the atomic doc | Frame / unit |
|---|---|---|---|
| position | `position/cci` | `pos_cci` | **CCI**, m |
| velocity (inertial) | `velocity/cci` | `vel_cci` | **CCI**, m/s |
| speeds | `velocity/{orbital,surface,inertial}` | `vel.{orb,surf,inr}` | m/s |
| attitude | `attitude/quat` | `att_q` | **Body→CCI** quat `x y z w` |
| body rates | `attitude/rates` | — | rad/s |
| altitude | `altitude/{barometric,radar}` | `alt.{baro,radar}` | m (use `radar` for ground clearance) |
| mass | `mass/{total,dry,propellant}` | `mass.{t,d,p}` | **kg** |
| orbit | `orbit/{apoapsis,periapsis,ecc,inc,sma,period,true_anomaly,time_to_ap,time_to_pe}` | `orbit.{ap,pe,ecc,inc,sma,period,ta,t_ap,t_pe}` | m / deg / s |
| parent body | `parent` | `parent` | the id the CCI frame centers on |
| situation | `situation` | `sit` | string (`Prelaunch`/`Landed`/`Freefall`/`Flying`, `[Flags]` → may be composite) |
| can we command it? | `controllable` | `controllable` | `1` iff KSA accepts control (5801: crew incapacitation can remove it without a probe core) — **pre-check this**; a `0` vessel silently ignores throttle/attitude/etc. |

Full per-module surface (engines, tanks, rcs, solar, lights, docking, decouplers, animations, parts,
power/battery, navball, environment) is in [SPEC §3.4](../SPEC_9P_FILESYSTEM.md). Per-module dirs
appear only when the vessel actually has that module.

---

## 4. Flight-computer controls (the heart of the tutorial series)

The `ctl/` files are **onboard setpoints** — the sim integrates them itself, so they stay correct at
any time-warp. Your program is mission control; the flight computer flies. Everything below is on
`vessels/<id>/ctl/…` (or the `vessels/active/…` alias). Full table: [SPEC §3.4.18](../SPEC_9P_FILESYSTEM.md).

### 4.1 Engines & throttle (Frame phase — takes effect immediately)

| File | Write | Meaning |
|---|---|---|
| `ctl/throttle` | `0..1` | Requested manual throttle fraction (read = current setpoint; KSA 5554 may cap applied engine throttle at the vessel g-force limit). |
| `ctl/ignite` | `1` | Light the active engines (one-shot). |
| `ctl/shutdown` | `1` | Cut the active engines (one-shot). |
| `ctl/engine` | `0`/`1` | Ignition **master** you can read back: read = live `EngineOn`, write `1`=ignite/`0`=shutdown. Prefer this for a UI toggle so it mirrors true game state. |
| `ctl/stage` | `1` | Activate the next stage (one-shot). |
| `ctl/lights`, `ctl/rcs` | `0`/`1` | Master lights / master RCS. |

### 4.2 Attitude — two paths (Solver phase — next solver step, ~10 Hz)

The single most important choice in a flight tutorial:

1. **Named mode (no math)** — write a token to `ctl/attitude_mode` and the onboard autopilot steers
   there, tracking as you orbit, warp-correct:
   ```sh
   echo Prograde > /sim/vessels/active/ctl/attitude_mode
   ```
   Modes: `manual`, `Prograde`, `Retrograde`, `Normal`, `AntiNormal`, `RadialOut`, `RadialIn`,
   `Toward`, `Away`, `Antivel`, `Align`, `Forward`, `Backward`, `Up`, `Down`, `Ahead`, `Behind`,
   `Outward`, `Inward`, `PositiveDv`, `NegativeDv`, `Custom`, `None`. Optionally set the frame the mode
   resolves in via `ctl/attitude_frame` (`EclBody`, `EnuBody`, `Lvlh`, `VlfBody`, `BurnBody`, `Dock`).
   **This is the best default** — reach for it whenever the direction has a name.

2. **Custom quaternion** — for a direction the named modes don't cover, compute a **Body→CCI**
   quaternion and write `ctl/attitude_target`:
   ```sh
   echo "0 0 0 1" > /sim/vessels/active/ctl/attitude_target   # x y z w
   ```
   The autopilot points body **+X** (the nose/thrust axis) along `transform(+X, q)` in CCI. (Since KSA
   5638, while thrusting it points the **net-thrust axis** instead — identical on a symmetric stack,
   offset on canted/asymmetric engines.) Building
   `q` correctly is the crux of the intermediate tutorials — see §5 and the verbatim helper in the
   [`tutorials` skill's `snippets.md`](../.agents/skills/tutorials/snippets.md).

### 4.3 Burns (Solver phase)

| File | Write | Meaning |
|---|---|---|
| `ctl/burn` | `ut dvx dvy dvz` | Schedule an impulsive maneuver at sim time `ut` with a **CCI** Δv vector; the autopilot orients and executes it. Great for transfer/circularization without hand-flying. Since KSA 5638 a burn whose stage runs dry (with a later stage left) waits for `ctl/stage` instead of ending. |

### 4.4 The phase gotcha every attitude/burn tutorial must state

`attitude_mode` / `attitude_frame` / `attitude_target` / `burn` are **solver-phase**: they take effect
on the **next solver step (~10 Hz), not the instant the write returns**. (KSA's async solver
snapshots the flight computer each step, so a naive frame-phase write would flash on then revert; gatOS
drains these in the solver prefix so they stick — you just write the file.) Consequences to teach:

- Expect a tick of latency; a closed loop that recomputes a quaternion every tick should run **near
  1× warp**. Named modes and scheduled burns are onboard and stay correct under warp — it's your
  *own* per-tick math that must hold at 1×.
- The other `ctl/` writes (throttle/ignite/stage/lights/rcs) are **frame-phase** — effectively
  immediate.

---

## 5. Reference frames — the facts flight tutorials keep needing

Full treatment: [`gatos/coordinate-frames.md`](../.agents/skills/gatos/coordinate-frames.md) (the
working reference) and [`docs/KSA_CELESTIAL_COORDINATE_FRAMES.md`](KSA_CELESTIAL_COORDINATE_FRAMES.md)
(the KSA model). The distilled facts a tutorial cites:

- **All KSA frames are right-handed and orthonormal.** No other convention exists.
- **CCI is the working frame** (Celestial-Centered Inertial about the vessel's `parent`). Everything
  you read and write in flight is CCI: `position/cci`, `velocity/cci`, `attitude/quat`,
  `debug/teleport`, `ctl/burn` Δv.
  - **origin** = the parent body's center → `position/cci` is literally the arrow *from the body to
    the vessel* (so "toward the body" = `-position/cci`, no trig).
  - **+Z** = the body's north/spin axis; **+X** = the vernal point (a fixed direction in inertial
    space); **Y** = Z×X. The **X–Y plane is the equatorial plane** → an orbit lying in it has
    inclination 0. Position `(r,0,0)` with velocity `(0,v,0)` is an equatorial, prograde, circular
    orbit — the canonical teleport example.
  - CCI is inertial → Newtonian orbital mechanics work directly in it.
- **Body→CCI attitude quaternion** (`attitude/quat`, `ctl/attitude_target`), stored `x y z w`:
  applying it to a body axis gives that axis in CCI. The vessel's **thrust/nose axis is body +X**, so
  `transform(UnitX, q) == desired_direction_cci` by construction. **Use KSA's exact quaternion
  arithmetic** (Shepperd's method, Hamilton product) — a generic library with a different sign/handedness
  convention *looks* close and steers wrong. The verbatim port is in
  [`snippets.md`](../.agents/skills/tutorials/snippets.md) and the worked WIP tutorial
  [`vessel-control-point-at-parent.mdx`](../site/src/content/docs/guides/vessel-control-point-at-parent.mdx).
- **Surface-relative velocity** (for landing, ground speed, drag): `v_surface = v_cci − ω × r`, with
  `ω = [0,0,rotation_rate]` in CCI. The scalar `velocity/surface` is provided; compute the vector
  yourself. Equal to inertial on a non-rotating body.
- **Local ENU** (East-North-Up) at a CCI position, for surface guidance: `Û = r̂`, `Ê = normalize(ẑ×Û)`,
  `N̂ = Û×Ê` (guard the poles). Full recipe in `coordinate-frames.md §3`.

### 5.1 Orbital math cheat-sheet (CCI, SI)

```
μ = bodies/<parent>/mu            (m³/s²; G·M — never assume 9.8)
R = bodies/<parent>/radius        (m, mean radius)
r = R + altitude                  (orbital radius from center)
g(r) = μ / r²                     (local gravity magnitude)
v_circular(r) = sqrt(μ / r)       v_escape(r) = sqrt(2μ / r)
vis-viva: v² = μ(2/r − 1/a)       period: T = 2π sqrt(a³/μ)
Tsiolkovsky: Δv = Isp·g₀·ln(m_wet/m_dry)   (g₀ = 9.80665, only for Isp→exhaust velocity)
TWR = thrust / (mass · g(r))
```

`/sim` orbit `apoapsis`/`periapsis` are **altitudes above the surface** (add `radius` for geocentric
radius). `apoapsis` (like `time_to_ap`) is `0` on an unbound/escape orbit — tutorials test `ecc >= 1`
for escape, never a negative apoapsis (KSA 2026.9.22.5482+). Angles (`inc`, `lan`, `argpe`,
`true_anomaly`, lat/lon, navball) are in **degrees** — convert to radians for trig.

---

## 6. Constants & the body catalog

Read once at startup; they don't change during flight.

| What | File | HTTP |
|---|---|---|
| gravitational parameter μ | `bodies/<id>/mu` | `GET /v1/fs/bodies/<id>/mu` |
| mean radius | `bodies/<id>/radius` | `GET /v1/fs/bodies/<id>/radius` |
| rotation rate ω | `bodies/<id>/rotation_rate` | `GET /v1/fs/bodies/<id>/rotation_rate` |
| SOI radius | `bodies/<id>/soi` | `GET /v1/fs/bodies/<id>/soi` |
| whole body record | — | `GET /v1/bodies/<id>` → `{mu, mean_radius, soi_meters, …}` |
| the star / home ids | `system/{sun,home,name}` | `GET /v1/system` |

Engine constants (`engines/<n>/vac_thrust`, `isp`, `min_throttle`) are read the same way; re-read them
after staging, since the active engine set changes. Aggregate active thrust as `Σ vac_thrust` over
active engines and thrust-weighted Isp as `Σ(thrust·isp)/Σthrust`.

Body catalog + constants require `telemetry_bodies=true` (default on). KSA 5554 catalogs all fixed
and orbiting stars plus barycenters (`class=Barycenter`, zero radius, no surface). Follow parent links;
there may be several independent roots. `system/name` and `system/sun` remain the primary star id,
independent of the camera's nearest lighting star. See [SPEC §3.3](../SPEC_9P_FILESYSTEM.md).

---

## 7. Pacing & gating — the difference between a demo and a program

Two rules that separate a toy from a flight program; teach them the moment a tutorial introduces a loop.

### 7.1 Pace in **sim time**, never wall time

The sim runs at a different rate than your clock (time-warp) and stops when paused. Don't `sleep(dt)`.

| Intent | In-guest | Host |
|---|---|---|
| block until sim time ≥ `ut` | `echo <ut> > /sim/time/alarm` then `cat /sim/time/alarm` (parks, returns reached ut) | `GET /v1/time/wait?until=<ut>` (blocks, returns `{"reached_ut":…}`) |
| "sleep N sim-seconds" | read `time/ut`, wait for `ut+N` via the alarm | read `/v1/time`, wait `ut+N` |
| tight loop Δt | key integration off the **change in `ut`** between ticks (ceiling = `sample_rate_hz`, default 10) | same |

### 7.2 Gate: never fly blind

Hold control (stop writing, keep the last command, show a banner) when any of these is true:

| Condition | Read | Why |
|---|---|---|
| **paused** | `time/sim_dt == 0` | no physics advancing |
| **time-warp** | `time/warp > 1` (or `telemetry.warp`) | closed-loop control is only sound near 1× |
| **stale telemetry** | `telemetry.seq` unchanged since last tick | the host sampler hasn't published a new frame |
| **non-finite / missing** | `!isFinite(x)` or empty | a closed gate / absent module yields `0`/empty — sanitize |

Named modes and scheduled burns survive warp; it's per-tick computed control that must hold at 1×.
Detail: [`gatos/flight-programs.md §4–§5`](../.agents/skills/gatos/flight-programs.md).

---

## 8. Events & streams

- **Discrete events** — one JSON line per event (`situation-change`, `engine-state`, `flameout`,
  `docked`/`undocked`, `decoupled`, `animation-complete`, battery events, vessel appeared/vanished,
  `audio.finished`, the five `schedule.*` types, and `camera.shot`/`camera.finished`). In-guest
  `tail -f /sim/events`; host `GET /v1/events` (SSE). Great for "wait until X happens" without
  polling — e.g. `grep -m1` a completion, or cutting a camera shot on a `schedule.finished`.
- **Per-vessel telemetry log** — a growing NDJSON of `{seq,ut,sit,alt,vel,att,mass}` per sample:
  `tail -f /sim/vessels/active/stream` / `GET /v1/vessels/active/stream`.
- **One field on change** — `GET /v1/fs/<path>?stream=1` (SSE, one `data:` per change).

See [SPEC §3.5 / §7](../SPEC_9P_FILESYSTEM.md).

---

## 9. Directing the camera & timed sequences

Two surfaces that are **not** cheats and **not** per-vessel: the host-side scheduler
(`/sim/ctl/timed_batch` + `/sim/ctl/schedules/`, gated by `[schedule] schedule_enabled`, default on)
and the programmable camera (`/sim/camera/**`, gated by `[camera] camera_enabled`, default on).
Together they are the "make it look like something" half of gatOS, and they are what the
`direct-a-camera-shot` guide teaches.

### 9.1 The scheduler: the control surface, on a clock

`ctl/batch` collapses N writes into one *instant*; `ctl/timed_batch` spreads them over *time*. Same
paths, same values — each line just gains a leading **absolute offset in milliseconds**:

```sh
cat > /sim/ctl/timed_batch <<'EOF'
@id      launch-seq        # optional; auto "#N" otherwise
@clock   render            # render | wall | ut       (default render)
0        vessels/active/ctl/throttle  1
1200     vessels/active/ctl/ignite    1
3400     debug/time/warp              1
commit
EOF
cat /sim/ctl/schedules/launch-seq/state     # pending|running|paused|done|failed
```

Facts a tutorial must state correctly:

- **The host owns the clock**, so timing survives the guest going away and replays identically.
- **Offsets are absolute, never deltas** (fractional allowed) — re-timing one line never shifts the
  rest, and rounding cannot accumulate.
- **Three clock bases and they really differ:** `render` accumulates the game's clamped per-frame
  delta, so it lags after a hitch and never catches up (right for footage, wrong for syncing to a
  host recorder); `wall` is true elapsed time and may need a catch-up burst; `ut` is sim time and
  diverges wildly under warp (right for mission events).
- **Phase mixing is allowed here** (unlike `ctl/batch`) — a schedule spans many ticks, so "same
  tick" never has to hold.
- **Catch-up coalesces state writes, never triggers:** if many entries come due at once, every
  trigger fires in order but state controls collapse to the last write per path (counted at
  `<id>/dropped`). That is why a 20 Hz generated script is cheap.
- **Commit is non-blocking and all-or-nothing.** Bad path ⇒ `ENOENT`, bad value/directive/cap ⇒
  `EINVAL`, and nothing is left half-committed. The player then lives at `ctl/schedules/<id>/`, with
  `pause`/`scrub`/`rate`/`loop`/`stop`/`remove` and `schedule.*` events on `/sim/events`.

### 9.2 The camera: anchor, frame, position, aim

`camera/enabled 1` **takes** the camera (the game's controller is parked, so the player's camera
keys and `camera/mode`/`follow`/`tidal` are inert until you release — always leave a way to run
`echo 1 > /sim/camera/release`). Everything you then write is an *override* over the snapshot taken
at ownership; `camera/enabled 0` blends back, `camera/release` cuts back.

| Concept | File | Values |
|---|---|---|
| what the pose is measured **about** | `camera/pose/anchor` | `vessel:<id>` \| `body:<id>` \| `part:<vessel-id>/<instance-id>` \| `none` |
| which way the axes **point** | `camera/pose/frame` | `ecl` \| `cce` \| `bodyfixed` \| `enu` \| `lvlh` \| `chase` |
| where, in that frame | `camera/pose/position` | `x y z [frame]`, metres |
| …or on a sphere about the anchor | `camera/pose/orbit/{radius,azimuth,elevation}` | m, deg, deg — **a non-zero radius wins** over `position` |
| …or by latitude/longitude | `camera/pose/geo` | `lat lon alt [body:<id>]` — altitude is **above terrain** |
| what to look at | `camera/pose/aim` | `<target> [off x y z] [frame <f>] [up world\|target\|velocity\|free] [roll <deg>]` |
| lens | `camera/pose/{fov,ortho,ortho_height,roll}` | degrees / flag / metres / degrees |
| take the edge off coarse keyframes | `camera/pose/smoothing` | seconds, `0..10`; anchored offsets smooth while live anchor translation and aim tracking remain exact |

- **`bodyfixed` is the aircraft triad tutorials already teach** — `+X` nose, `+Y` right, **`−Z` up**
  — the exact convention `ctl/translate` uses (§4/§5), so `-40 0 -6` reads as "40 m aft, 6 m up".
- **Aim is a target, not a rotation.** The offset is measured *on the subject* (the aim frame
  defaults to `bodyfixed`, not the pose frame) and re-resolved **every rendered frame**, which is
  what keeps `off 0 0 -1.2` glued to a moving hull instead of drifting.
- **The two routes are the same channels.** A `timed_batch` driving `camera/pose/position` and a
  JSON track's `"position"` block reach the same compositor; a track claims **only** the channels
  its active shot declares, so you can pull focus by hand mid-shot and it sticks.
- **A track is a schedule.** `echo shot > /sim/camera/play` registers a player at
  `/sim/ctl/schedules/camera/`, so `camera/play` needs `schedule_enabled` too (`EOPNOTSUPP`
  otherwise, with route A still fully available). A malformed upload is rejected on **close**, which
  carries no errno — read `/sim/camera/last_error`.
- **Three things a tutorial must warn about:** `pose/ortho_height` is the one camera change gatOS
  **cannot undo** (KSA has a setter but no getter); the camera is floored at surface + 0.5 m, so a
  lower `geo` altitude is silently corrected; and while gatOS owns the camera, **an EVA kittenaut
  walks relative to the shot** (KSA feeds the main camera's basis into EVA locomotion).
- **`iva` and `map` are not gatOS ownership contexts** — only `fixed` is, because it is the only
  controller that writes nothing when unfollowed. `camera/mode` still takes all five tokens; it
  drives the *game's* mode while gatOS is idle. `camera/map/scope` (the map's zoom) does ship and is
  not ownership-gated.

Full catalog, errnos and the track JSON schema: [SPEC §3.10 / §3.11](../SPEC_9P_FILESYSTEM.md).

---

## 10. Setting up scenarios (debug/cheats a tutorial uses)

Tutorials often need to *place* a vessel before demonstrating control. `debug/**` (gated by
`debug_namespace=true`, default on; exempt from the authority gate) is how:

- **Teleport** — set a **CCI state vector** about the vessel's **current parent body**:
  ```sh
  echo "6578100 0 0 0 7784 0" > /sim/debug/vessels/Hunter/teleport   # equatorial 120 km circular
  ```
  Host: `POST /v1/command {"vessel_id":"Hunter","action":"debug.teleport","values":[6578100,0,0,0,7784,0]}`.
  **The vessel must already orbit the intended body** — teleport doesn't change which body it orbits.
  A circular orbit needs `r = radius + altitude`, `v = sqrt(μ/r)`, velocity ⟂ position; `[r,0,0,0,v,0]`
  is equatorial. Full semantics: [SPEC §6](../SPEC_9P_FILESYSTEM.md); worked program:
  [`gatos/recipes.md §1`](../.agents/skills/gatos/recipes.md).
- **One-shot impulse** — kick a vessel without propellant or pointing: `x y z [cci|body] [ns|dv]`
  to `/sim/debug/vessels/<id>/impulse`. Defaults: parent-CCI frame, newton-seconds (Δv = J ÷ live
  mass — KSA's own separation-impulse math). `body` reads the vector in the vessel frame (+X = nose);
  `dv` applies it directly as Δv m/s:
  ```sh
  echo "10 0 0 body dv" > /sim/debug/vessels/Hunter/impulse   # +10 m/s straight off the nose
  ```
  Host: `POST /v1/command {"vessel_id":"Hunter","action":"debug.impulse","values":[10,0,0],"token":"body","aux":"dv"}`.
  Full semantics: [SPEC §6](../SPEC_9P_FILESYSTEM.md).
- **Refuel / batteries** — `echo 1 > /sim/debug/vessels/<id>/refill_fuel` (and `refill_battery`). Since KSA
  2026.9.22.5482 a refill also re-lights an engine that had run dry.
- **Set time-warp** — `echo 100 > /sim/debug/time/warp`. Since KSA 2026.10.25.5707 the game itself can drop
  warp back to 1× (crew radiation sickness, space-weather alerts), so a program that warps to an event should
  re-check `time/warp` rather than assume it held.
- **Switch controlled vessel** — `echo Polaris > /sim/debug/control_vessel` (focuses + takes control).

Other `debug/**` surface (welds, thug_life, always_render_iva) is cosmetic/advanced and cataloged in
[SPEC §3.7](../SPEC_9P_FILESYSTEM.md) — reserve it for late/bonus tutorials. So are the four **FX
editors** (the game's built-in render editors as files, one writable leaf per knob — good "light show"
bonus material, animatable at 10–60 Hz, every entity has a `reset`):

- `debug/engineplume/templates/<id>/…` — engine plume look; **per template, shared** by every nozzle using it.
- `debug/plumetrail/render/…` — the exhaust trail renderer; **global** (plus a one-shot `clear`). Since KSA 5438, global raymarch settings also affect explosion volumes; `clear` only removes trails. Since KSA 2026.9.22.5482 trails and explosions also draw on airless bodies and with clouds off. At 5554, `render/expansion_time` delays grouped-segment lifetime fading; exhaust entrainment drives radius growth.
- `debug/clouds/bodies/<body>/layers/<n>/…` — a body's cloud layers and cloud types (with clouds turned off in the game's settings, writes apply but draw nothing).
- `debug/terrain/wireframe` + `debug/terrain/bodies/<body>/…` — terrain height range, tessellation, biome fades (a live height-range edit reaches the distant-planet sphere only when that renderer is rebuilt, KSA 2026.9.22.5482+).

Ranges, units and the per-family caveats are in [SPEC §3.7](../SPEC_9P_FILESYSTEM.md).

---

## 11. Units & the gotchas that silently ruin a tutorial program

| Trap | The rule |
|---|---|
| mass | **kg** (KSA native — no tonnes). |
| gravity | `μ/r²`, never a hardcoded 9.8. |
| ground-referenced velocity | surface-relative `v_cci − ω×r`, not raw `vel_cci`. |
| altitude choice | `radar` for terrain clearance, `barometric` for above-mean-radius. |
| attitude quaternion | KSA's exact Body→CCI arithmetic; never a foreign quaternion lib. |
| attitude/burn latency | solver-phase (a tick late); run closed loops near 1× warp. |
| a vessel's id | its **name** (`Hunter`, `Polaris` are literal ids); path ids are sanitized. |
| non-finite reads | a closed gate/absent module yields `0`/empty — guard before using. |
| `controllable == 0` | KSA silently ignores commands; pre-check it. |
| schedule/playback time | **milliseconds** (`timed_batch` offsets, `schedules/<id>/t`, `camera/playback`) — but a *track's* `t`/`duration` and `camera/play at` are **seconds**. |
| camera "up" | `bodyfixed` is `−Z` up (the aircraft triad), so an "above the hull" offset is negative. |

Full units table: [SPEC §8](../SPEC_9P_FILESYSTEM.md). Full gotcha list:
[`coordinate-frames.md §7`](../.agents/skills/gatos/coordinate-frames.md).

---

## 12. Reference index — for a tutorial about X, read these

| Writing a tutorial about… | Primary sources |
|---|---|
| reading telemetry | this §3; [SPEC §3.4 / §4](../SPEC_9P_FILESYSTEM.md) |
| throttle / ignite / staging | this §4.1; [SPEC §3.4.18 / §5.1](../SPEC_9P_FILESYSTEM.md); example `examples/gogogo-rs` |
| named attitude modes | this §4.2; [SPEC §3.4.19](../SPEC_9P_FILESYSTEM.md); [`coordinate-frames.md §5`](../.agents/skills/gatos/coordinate-frames.md) |
| custom attitude / pointing | this §4.2 + §5; [`coordinate-frames.md §4`](../.agents/skills/gatos/coordinate-frames.md); WIP `vessel-control-point-at-parent.mdx`; [`snippets.md`](../.agents/skills/tutorials/snippets.md) |
| orbital math / burns | this §4.3 + §5.1; [SPEC §6](../SPEC_9P_FILESYSTEM.md); [`recipes.md §4`](../.agents/skills/gatos/recipes.md) |
| reference frames | [`coordinate-frames.md`](../.agents/skills/gatos/coordinate-frames.md); [`KSA_CELESTIAL_COORDINATE_FRAMES.md`](KSA_CELESTIAL_COORDINATE_FRAMES.md) |
| control loops / gating / pacing | this §7; [`flight-programs.md`](../.agents/skills/gatos/flight-programs.md) |
| events & waiting | this §8; [SPEC §3.5 / §7](../SPEC_9P_FILESYSTEM.md) |
| teleport / scenario setup | this §10; [SPEC §6](../SPEC_9P_FILESYSTEM.md); [`recipes.md §1`](../.agents/skills/gatos/recipes.md) |
| timed sequences / schedules | this §9.1; [SPEC §3.10](../SPEC_9P_FILESYSTEM.md); [`recipes.md §12`](../.agents/skills/gatos/recipes.md) |
| camera shots / cinematics | this §9.2; [SPEC §3.11](../SPEC_9P_FILESYSTEM.md); [`recipes.md §13`](../.agents/skills/gatos/recipes.md); [`coordinate-frames.md §8`](../.agents/skills/gatos/coordinate-frames.md); guide `direct-a-camera-shot.mdx` |
| the HTTP API in general | [SPEC §7](../SPEC_9P_FILESYSTEM.md); `examples/sdk-ts` |
| a closed-loop autopilot (advanced) | [`flight-programs.md §8`](../.agents/skills/gatos/flight-programs.md); `examples/land-o-matic` |

Keep this doc in lockstep with the SPEC: when the `/sim` surface changes, the SPEC is updated in the
same change (its constitution) — refresh the affected rows here too so tutorials never teach a stale API.
# Paint correspondence

Paint controls are ordinary `/sim` state/trigger leaves. A filesystem write such as
`echo '0.2 0.6 1' > /sim/vessels/by-id/$id/paint/parts/color` corresponds to
`POST /v1/fs/vessels/by-id/<id>/paint/parts/color` with the same text body and MQTT publish to
`gatos/sim/vessels/by-id/<id>/paint/parts/color/set`. Always enable the relevant root master first.
Painting one part requires `telemetry_vessel_parts=true`; read its stable `instance_id` and write the
adjacent `paint/color` + `paint/enabled`. See `SPEC_9P_FILESYSTEM.md` §Paint for precedence and errors.

# Clutter texture correspondence

`/sim/paint/textures` follows the same correspondence, with one exception. The control leaves are
ordinary text: `echo 'Textures/Planets/Earth/GroundClutter/Grass_Diffuse.ktx2 rock.png' > /sim/paint/textures/bind` corresponds to
`POST /v1/fs/paint/textures/bind` with the same body and an MQTT publish to
`gatos/sim/paint/textures/bind/set`; `unbind` (a texture id, or `all`) and the `clear` trigger work
the same way, as do the `status`/`info`/`bindings`/`applied`/`clutter` reads. **Binary uploads are
the exception**: a tutorial uses `cat rock.png > /sim/paint/textures/file/rock.png` in the guest, or
`PUT /v1/paint/texture/file/<name>[?offset=N&complete=0|1]` over HTTP (chunk it — the server caps a
single request body at 1 MiB and answers **413** above that), or
`gatos.paint_texture(operation:"upload")` over MCP. **MQTT carries no binary upload.**

There is no master switch to enable first — unlike vehicle/EVA paint, the feature is inert until
something is bound. Discover valid targets by reading `clutter` (`texture-id slot w h mips used_by
ecotypes`) rather than guessing ids — as of KSA `2026.8.22.5348` a `texture-id` is the asset's
**content-relative path** (e.g. `Textures/Planets/Earth/GroundClutter/Grass_Diffuse.ktx2`), not a
symbolic name, so a tutorial must show it being copied out of the `clutter` listing rather than typed.
It is install-independent and contains no spaces, so it drops straight into the space-separated
`bind`/`unbind` lines. Check `applied` — not the write's exit status — to learn
whether an image actually reached the GPU. Two things a tutorial must say out loud: binding replaces
a texture *asset*, so every material with `used_by` > 1 changes together, and `bind` takes an
optional third token for the render mode. It defaults to `faithful`, which rewrites the decoded
pixels so an ordinary sRGB PNG renders at its authored colours in every biome — a tutorial does
**not** need to teach colour maths. The alternative, `raw`, uploads the bytes untouched and is where
the shader's own conventions apply (modulation map centred on mid-grey `0.5`; alpha selects
colour-space and terrain-tint reach, not opacity) — the mode for replacing a stock texture
like-for-like. See `SPEC_9P_FILESYSTEM.md` for the grammar and errno list.

# Sticker correspondence

`/sim/paint/stickers` is entirely ordinary text leaves — there is **no** sticker-specific binary
surface, because a sticker's image *is* an entry of `/sim/paint/textures/file/`. A tutorial therefore
teaches the texture upload once (`cat meow.png > /sim/paint/textures/file/meow.png`, or
`PUT /v1/paint/texture/file/<name>`, or `gatos.paint_texture(operation:"upload")`; **MQTT carries no
binary upload**) and everything after that mirrors normally:
`echo '<line>' > /sim/paint/stickers/spray` corresponds to `POST /v1/fs/paint/stickers/spray` and an
MQTT publish to `gatos/sim/paint/stickers/spray/set`, and MCP uses `gatos.paint_sticker`.

The two create grammars, which are also the two things a tutorial must get exactly right:

```
spray: <image> [aim=camera|cursor] [range=] [roll=] [w=] [h=] [d=] [alpha=] [brightness=]
place: <image> vessel <vessel_id> <part_iid> <x> <y> <z> <nx> <ny> <nz> [roll=] [w=] [h=] [d=] [alpha=] [brightness=]
place: <image> body <body_id> <lat> <lon> [heading=] [w=] [h=] [d=] [alpha=] [brightness=]
```

Ranges and defaults, all validated before the write returns: `w`/`h` in `(0, 1000]` metres, default
`1`; `d` (projection-box depth) in `(0, 100]` metres, default **`0.3` on a vessel anchor and `1` on a
body anchor**; `alpha` in `[0, 1]`, default `1`; `brightness` in `(0, 8]`, default `1`; `range` in
`(0, 1e6]` metres, default `2000`; `roll`/`heading` any finite degrees, default `0`. On `spray`,
`roll=` **adds to** the orientation that makes the image read upright from where you are standing,
rather than replacing it. Omitting `d=` on a `spray` is not the same as passing a number — the depth
default is chosen after the ray reports whether it hit a hull or the ground.

Facts a tutorial needs that are not guessable from the grammar:

- **Ids are the smallest free slot** (`0`, `1`, `2`, …) and are **reused** after `remove`/`clear`, so
  they track the live set rather than counting placements. Read `last` (`<id> vessel <target> part
  <iid> hit <dist>m`, or `<id> body <target> <lat> <lon> placed`) instead of assuming.
- **`<id>/spec` is exactly a `place` line.** `cat /sim/paint/stickers/0/spec` round-trips: echo it
  into `place` and you get the same sticker under a new id. This is the entire save/restore story —
  dump every `spec` to the guest's own disk and replay it at boot.
- **A vanished anchor makes a sticker dormant, not deleted.** A despawned vessel, a staged part or a
  deleted image gives `live=0` (and `texture=missing` in `status`); the entry, its `spec` and its
  settings all survive, and it comes back on its own when the anchor or the image returns.
  Re-uploading an image under the same name **hot-swaps** it under every sticker using it.
- **`part_iid` comes from `/sim/vessels/by-id/<id>/parts/<n>/instance_id`** and may be a *sub*-part
  (`parts/<n>/subparts/<m>/instance_id`) — which is what makes a decal on a gimballing engine bell
  follow the gimbal. `telemetry_vessel_parts` must be on to read those.
- **Discover, don't assume, the outcome.** `spray` can miss: `last` reads `no hit within <range>m`
  and the write returns **ENOENT**. Every successful create also emits a `paint.sticker_placed`
  event on `/sim/events` (detail = the same line `last` carries, `vessel_id` set only for a vessel
  anchor), which is the way to learn what a spray hit without polling.
- `echo 1 > /sim/paint/stickers/debug` draws every sticker as a magenta checker of its projection box
  instead of its image — a global development aid, not a per-sticker knob.

See `SPEC_9P_FILESYSTEM.md` §Stickers for the full leaf table, formats and errno list.

## KSA 5438 visual behavior notes

The live `vessels/<id>/scale` write changes transforms without refreshing physics. KSA saves
top-level scales; loading a save can apply physical scaling to colliders, mass, tanks and nozzles
(now every non-root loaded part as well as the root, rev 5434). Do not promise reset on staging,
undocking or reload. Restore the intended scale before saving a cosmetic experiment.

`debug/fx/spawn` keeps its grammar and four profiles. Their particle motion now follows density-based
buoyancy with zero authored drag, calibrated at 1.225 kg/m³; below 100 Pa all receive local gravity.

### KSA 5801 value semantics

`mass/propellant` includes habitat food/CO₂ canisters as well as tanks and SRB grains; habitat stores
have no dedicated rows. `debug/refill_fuel` refills them too, except EVA carry supplies.
`navball/twr` uses actual thrust, so engines off means zero. Atmosphere profiles are layered;
`bodies/<id>/atmosphere/scale_height` is the local sea-level value `P₀/(ρ₀g₀)` rather than a global
exponential constant. Life-support failures can remove controllability or force warp down; keep
checking the reads during a program.
