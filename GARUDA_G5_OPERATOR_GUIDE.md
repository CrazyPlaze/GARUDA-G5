# GARUDA G5 Operator Guide

## Connection and startup
1. Use the existing Mission Planner connection controls.
2. Prefer SITL for software validation.
3. Open the GARUDA G5 tab.
4. Confirm vehicle connection, firmware, telemetry age and preflight status.
5. Do not treat UNKNOWN as PASS.

## Mission creation
1. Enter only coordinates approved for the operation.
2. Enter mission altitude and cruise speed only after qualified configuration approval.
3. Validate VTOL takeoff, waypoint/loiter/survey and VTOL landing structure.
4. Upload only after the operator reviews the mission.
5. Download and compare the returned mission before arming.

## Start sequence
1. Connection check.
2. Fresh telemetry check.
3. Preflight check.
4. Mission validation.
5. Mission upload.
6. Mission readback and comparison.
7. Explicit operator confirmation.
8. Arming request.
9. Fresh armed-state verification.
10. Explicit AUTO request.
11. Fresh AUTO-state verification.

No step assumes a MAVLink transmission succeeded; the application also requires confirmation from telemetry or command feedback.

## Emergency controls
- Return to launch/RTL.
- VTOL return mode where supported.
- Safe vertical landing where supported.
- Manual RC pilot takeover remains available and is not disabled.
- Verify every requested mode through fresh telemetry.

## If a check fails
1. Stop the start sequence.
2. Read the exact failed check and measured value.
3. Apply the suggested corrective action.
4. Re-run preflight.
5. Never bypass an autopilot pre-arm check.

## Backup and recovery
- Export parameter backups before approved write operations.
- Export backups under a timestamped directory.
- Never overwrite an existing parameter backup.
- Keep the prior MAVLink mission and a printed/archived operator checklist.
- On telemetry loss, stop the start workflow and retain manual pilot authority.
