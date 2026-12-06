# GARUDA G5 Parameter Audit

## Audit scope
The implementation audits the following QuadPlane parameter names when present:
- `Q_ENABLE`
- `Q_TILT_ENABLE`
- `Q_TILT_MASK`
- `Q_TILT_RATE_UP`
- `Q_TILT_RATE_DN`
- `Q_TRANS_DECEL`
- `Q_TRANS_ACCEL`
- `Q_TRANS_PIT_MAX`
- `Q_FRAME_CLASS`
- `Q_FRAME_TYPE`

## Rules
- A missing parameter is reported as UNKNOWN/BLOCKED, not PASS.
- A current value is read only from the connected firmware parameter set.
- Proposed writes are compared with current values.
- Real parameter writes require a visible preview and explicit operator confirmation.
- No output, direction, PWM endpoint or transition value is invented.
- Parameter backups are exported as timestamped CSV files and are never overwritten.

## Configuration export
Use `GarudaParameterAudit.ExportBackup(parameters, directory)`.

The export format is:

```text
Parameter,Value
```

Files use `GARUDA_G5_parameters_yyyyMMddTHHmmssZ.csv` and add a finer timestamp if necessary.

## Required source data
- Connected firmware parameter set.
- Parameter metadata supported by the installed firmware.
- Approved aircraft-specific output map.
- Approved transition and servo limits.

## Pending hardware audit
- Q_ENABLE and Q_TILT_ENABLE availability.
- Exact tilt-mask assignment.
- Servo output channels and functions.
- Frame class/type.
- Firmware-specific parameter availability and deprecation.
