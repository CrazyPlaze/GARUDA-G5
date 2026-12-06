# GARUDA G5 SITL Test Report

## Test scope
The focused GARUDA MSTest suite covers control validation, preflight state handling and deterministic mission workflow behavior.

## Actual result
Latest focused result:
- Total: 19
- Passed: 19
- Failed: 0
- Skipped: 0
- Duration: 534 ms

The suite includes 15 required scenario areas:
1. No MAVLink connection.
2. Stale telemetry.
3. GPS failure.
4. Battery warning.
5. Sensor unavailable.
6. RC link failure.
7. Invalid mission.
8. Mission upload failure.
9. Mission readback mismatch.
10. Arming refusal.
11. AUTO mode change refusal.
12. Abort/cancellation.
13. Telemetry disconnection.
14. Successful simulated VTOL mission.
15. Application disconnection during an active mission.

Additional coverage includes valid coordinate/range checks and non-finite coordinate rejection.

## Build result
- Main `MissionPlanner.csproj` build: successful.
- Full solution build: not available until missing `ExtLibs/mono` submodule projects are initialized.
- Existing repository resource and reference warnings remain outside this change.

## SITL instructions
1. Use the existing Mission Planner SITL screen.
2. Start an ArduPlane/QuadPlane SITL session.
3. Connect only to the SITL local link.
4. Read and backup the SITL parameter set.
5. Use GARUDA mission validation and preflight checks.
6. Keep propellers and real motors absent.
7. Confirm mission upload/readback in SITL only.
8. Do not use a real Cube connection for these automated tests.

## Prohibited actions in automated tests
- Real arming.
- Motor or servo movement.
- Parameter writes.
- Flight mode changes on physical aircraft.
- Payload release.
