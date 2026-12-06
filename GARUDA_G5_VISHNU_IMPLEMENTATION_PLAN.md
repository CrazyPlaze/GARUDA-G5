# GARUDA G5 VISHNU Implementation Plan

## Repository Audit

### Existing architecture
- Mission Planner remains the host application. The solution targets Windows Forms and .NET Framework 4.7.2.
- `MissionPlanner-master/Controls/GarudaVtolControl.cs` provides the existing GARUDA G5 tab.
- `MissionPlanner-master/GCSViews/FlightData.cs` adds the GARUDA tab to the Flight Data action panel.
- MAVLink transport and parameter APIs are reused through `MainV2.comPort` and `MAVLinkInterface`.
- Servo output display already exists in `GCSViews/ConfigurationView/ConfigRadioOutput.cs`.
- ArduPlane SITL support exists in `GCSViews/SITL.cs`.
- Mission upload/download support exists in `FlightPlanner.cs` and `MAVLinkInterface.cs`.
- The test project is `MissionPlannerTests/MissionPlannerTests.csproj` with MSTest.

### Existing GARUDA features
- A GARUDA G5 tab is present in Flight Data.
- It has destination, altitude and speed inputs.
- It can build and upload a basic mission.
- It can request flight modes and arm/disarm actions.
- It reports selected MAVLink telemetry and a small electronics diagnostics list.
- It uses the existing Mission Planner connection instead of opening a second connection.

### Incomplete or unsafe features
- The original implementation combined arming and mode selection.
- Live actions were not opt-in or operator-confirmed.
- Mission upload could use an invalid fallback home position.
- Coordinate and range validation was incomplete.
- Vehicle firmware, parameter availability and hardware output assignments were not audited.
- Tilt and flap servos had no dedicated monitored diagnostic model.
- Sensor checks were hard-coded and did not provide timestamps or freshness.
- Pre-arm and preflight checks were absent.
- Mission upload did not perform readback comparison.
- Mode and arm changes were not confirmed from fresh telemetry.
- Emergency controls could not verify that a requested mode was actually selected.
- The diagnostic list included unverified assumptions where they should have been marked unknown.

The first implementation phase has corrected the live-action opt-in, confirmation, coordinate validation and invalid-home blocking. It also replaced misleading electronics assumptions with conservative verification requirements.

## Verified document facts
- The supplied technical overview defines an ArduPlane/QuadPlane VTOL flight profile for GARUDA G5.
- The combined datasheet states 12S nominal/50.4 V full-charge series battery intent, subject to actual wiring and component limits.
- Hardware ratings, output assignments, servo travels, sensor buses, regulator capacity and connector ratings remain partially or wholly unverified.
- The official-flight sequence requires staged transition, fixed-wing cruise and VTOL descent/landing.

## Required implementation phases

1. Repository audit and safe baseline.
2. Firmware and parameter compatibility model.
3. Dedicated GARUDA VTOL configuration dashboard.
4. Motor and servo diagnostics without automatic servo movement.
5. GPS, TF02, SF45 and ASPD telemetry diagnostics.
6. Structured preflight engine with PASS/WARNING/FAIL/UNKNOWN results.
7. Mission validation plus upload/readback comparison.
8. Start Mission state machine with acknowledgments and fresh telemetry confirmation.
9. Emergency control and failsafe monitoring.
10. SITL-only deterministic tests for the 15 required scenarios.
11. Documentation, export, backup and build verification.

## Implementation rules
- No real arming, motor or servo command will be executed by automated tests.
- Parameter and output assignment writes require preview and explicit confirmation.
- No hardware values will be guessed.
- Missing values will be reported as UNKNOWN.
- Real long-running work will use background tasks and cancellation.
- MAVLink telemetry will have freshness timestamps.
- Mission and parameter operations will use the existing `MAVLinkInterface`.
- Emergency controls remain available independently of mission state.

## Modified files
- `MissionPlanner-master/Controls/GarudaVtolControl.cs`
- `MissionPlanner-master/MissionPlannerTests/Controls/GarudaVtolControlTests.cs`
- `MissionPlanner-master/Controls/GarudaG5Models.cs`
- `MissionPlanner-master/Controls/GarudaG5Preflight.cs`
- `MissionPlanner-master/Controls/GarudaG5ParameterAudit.cs`
- `MissionPlanner-master/Controls/GarudaG5StartWorkflow.cs`
- `GARUDA_G5_VISHNU_IMPLEMENTATION_PLAN.md`
- `GARUDA_G5_HARDWARE_VALIDATION.md`
- `GARUDA_G5_PARAMETER_AUDIT.md`
- `GARUDA_G5_SITL_TEST_REPORT.md`
- `GARUDA_G5_OPERATOR_GUIDE.md`

## Implemented safe portions
- Live-action opt-in and confirmation.
- Mission coordinate, altitude and speed validation.
- Connected-vehicle home-position requirement.
- Timestamped preflight result model and 19-check preflight engine.
- Parameter backup export and parameter availability audit.
- Mission structure validation and uploaded/downloaded mission comparison model.
- Start workflow with connection, telemetry, preflight, mission, upload/readback, arm and mode verification stages.
- GARUDA tab read-only preflight execution and status coloring.
- 19 focused MSTests covering the core control, preflight and workflow scenarios.

## Outstanding issues
- The full solution build is blocked until `ExtLibs/mono` submodules are initialized.
- Hardware output assignments and servo endpoints are unknown.
- Firmware version, QuadPlane parameters and supported mode IDs must be read from the actual aircraft or SITL.
- The 12S wiring and full-charge voltage require physical confirmation.
- SF45, TF02 and ASPD MAVLink data paths require vehicle-specific identification and testing.
