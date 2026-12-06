# GARUDA G5 Hardware Validation

This document identifies hardware facts, unknowns and software validation requirements. It is not an approval for flight or hardware energization.

## Confirmed from supplied documents
- Hybrid VTOL with four tilting propulsion assemblies.
- Cube Orange+ is the primary flight controller.
- ArduPlane with QuadPlane support is the target firmware.
- Two 6S packs are described as series-connected for a nominal 12S/45.6 V system and 50.4 V full-charge target.
- Four DSSERVO DS5160 SSG tilt servos and six MG995/control-surface servos are documented.
- Here4, TF02-Pro, SF45/B and ASPD-DLVR are listed sensors.

## Unverified hardware details
| Area | Required confirmation |
|---|---|
| Battery SKU and chemistry | Exact model, charge limit, discharge rating and installed pack labels |
| Wiring | Confirm actual series connection, polarity protection and power-return path |
| PDB | Exact board revision, continuous current limit, calibration and auxiliary outputs |
| X8 | Exact motor/ESC/propeller revision and connector voltage compatibility |
| Cube carrier | Exact PWM, UART, CAN and I2C pin assignments |
| Tilt servos | Exact 180/270-degree travel, output channels, directions, PWM limits and trim |
| Flap servos | Exact control-surface layout, output channels, directions and PWM limits |
| Jetson | Exact carrier board, input voltage, current limit and isolation |
| TF02 | Installed UART/I2C settings, baud and mounting |
| SF45/B | Installed interface, baud/I2C address, scan field and mounting |
| ASPD-DLVR | Board revision and I2C/DroneCAN identity/address |
| RC | Exact ER8 protocol, firmware, receiver output and failsafe behavior |
| HM30/C20 | Exact IP plan, interfaces and power source |
| Regulators | Actual output settings and measured load rating |
| Wire/connectors | AWG, insulation, temperature and current ratings |

## Required bench validation
1. De-energize the aircraft and remove propellers.
2. Confirm battery, PDB and all subsystem voltage ratings against measured pack labels.
3. Validate the Cube carrier pin map against the approved wiring diagram.
4. Identify each servo output independently.
5. Verify servo directions and travel at low power.
6. Verify all mechanical stops and synchronization.
7. Confirm Here4, TF02, SF45 and ASPD device detection.
8. Verify RC link and failsafe behavior with the qualified pilot.
9. Export and review all parameter backups before changes.
10. Complete propeller-free bench testing and staged supervised validation.

## Software safety behavior
- Live actions are disabled until explicit opt-in.
- Arm/mode actions require an operator confirmation.
- Mission upload requires a valid connected vehicle and valid home position.
- Parameter writes are previewed and blocked for unavailable parameters.
- Servo endpoints are never moved automatically by the GARUDA implementation.
