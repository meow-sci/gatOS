# KSA 5801 follow-ups

The 2026-11-08 pass upgrades the 5482-based branch through the recovered 5554/5638/5707 fixes and
new `2026.11.10.5801` compatibility repairs. [Evidence](../scope/ksa-assets-and-versions.md#5801-pass).

1. **Required live verification:** run [the 5801 card](../docs/VALIDATION.md#ksa-5801-upgrade) and
   outstanding earlier cards on supported game hardware. Static/binary checks and game-free tests
   do not exercise native GPU output, actual reflection objects, crew behavior or solver races.
2. **Optional telemetry coverage:** life-support conditions, habitat zones/hatches, Air/Water role,
   food/canister stores, atmosphere temperature/sound speed/mixture, G-limit cap, universe rules,
   radiation and aero meshes are new or unexposed families. Compatibility work does not silently
   add a second API. Any expansion needs snapshot/command, transport, SPEC/site/MCP and tests in
   lockstep. Existing `mass/propellant` now includes habitat consumables without itemizing them.
3. **Render ownership and accuracy:** exercise repeated quad/sticker toggles and forced packed-color
   CPU capture. Paint now uses 6:6:6 bits 13..30, preserving stock habitat highlights. Keep auditing
   the free-bit budget and native collection ownership on every future update.
4. **Existing precision limitation:** the earlier [5554 follow-up](KSA_5554_FOLLOWUPS.md) on absolute
   double ECL camera composition at interstellar origins still applies; no new precision claim is
   made by this upgrade.
