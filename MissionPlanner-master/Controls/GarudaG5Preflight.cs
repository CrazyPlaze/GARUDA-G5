#if !LIB
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MissionPlanner.Controls
{
    public sealed class GarudaPreflightEngine
    {
        public IList<GarudaPreflightResult> Run(GarudaVehicleSnapshot snapshot,
            GarudaPreflightRequirements requirements, DateTime nowUtc)
        {
            var results = new List<GarudaPreflightResult>();

            Add(results, "Firmware compatibility",
                SnapshotValue(snapshot.FirmwareName, snapshot.FirmwareVersion),
                "ArduPlane with QuadPlane support",
                snapshot.FirmwareName.IndexOf("ArduPlane", StringComparison.OrdinalIgnoreCase) >= 0
                    && snapshot.QuadPlaneSupported ? GarudaCheckStatus.Pass : GarudaCheckStatus.Unknown,
                snapshot.QuadPlaneSupported
                    ? "The connected vehicle reports ArduPlane and QuadPlane support."
                    : "ArduPlane or QuadPlane support could not be verified.",
                "Read firmware metadata and the connected parameter set before flight.",
                nowUtc);

            Add(results, "MAVLink communication",
                snapshot.Connected ? "Connected" : "Disconnected",
                "Active MAVLink connection",
                snapshot.Connected ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                snapshot.Connected ? "A MAVLink connection is active." : "No MAVLink connection is active.",
                snapshot.Connected ? "Continue with telemetry freshness validation." : "Connect to Cube Orange+ or SITL.",
                nowUtc);

            var telemetryAge = nowUtc - snapshot.TimestampUtc;
            var telemetryFresh = snapshot.Connected && snapshot.TelemetryFresh &&
                                 telemetryAge >= TimeSpan.Zero && telemetryAge <= requirements.MaximumTelemetryAge;
            Add(results, "Telemetry freshness",
                snapshot.TimestampUtc == default
                    ? "No telemetry timestamp"
                    : string.Format(CultureInfo.InvariantCulture, "{0:0.0}s old", telemetryAge.TotalSeconds),
                string.Format(CultureInfo.InvariantCulture, "No older than {0:0.0}s",
                    requirements.MaximumTelemetryAge.TotalSeconds),
                telemetryFresh ? GarudaCheckStatus.Pass : (snapshot.Connected ? GarudaCheckStatus.Fail : GarudaCheckStatus.Unknown),
                telemetryFresh ? "Telemetry timestamp is within the configured freshness limit." :
                    "Telemetry is stale, unavailable, or has an invalid timestamp.",
                "Restore a fresh MAVLink stream and verify the connection.",
                nowUtc);

            Add(results, "GPS fix and satellite availability",
                snapshot.GpsFixType < 0
                    ? "Unavailable"
                    : string.Format(CultureInfo.InvariantCulture, "Fix {0}, satellites {1}, HDOP {2}",
                        snapshot.GpsFixType, snapshot.SatelliteCount,
                        double.IsNaN(snapshot.GpsHdop) ? "unknown" : snapshot.GpsHdop.ToString("0.0", CultureInfo.InvariantCulture)),
                requirements.MinimumGpsSatellites.HasValue
                    ? string.Format(CultureInfo.InvariantCulture, "Fix >= 3, satellites >= {0}",
                        requirements.MinimumGpsSatellites.Value)
                    : "Connected GPS fix and actual satellite/HDOP availability",
                snapshot.GpsFixType < 0 || snapshot.SatelliteCount < 0
                    ? GarudaCheckStatus.Unknown
                    : snapshot.GpsPositionValid && snapshot.GpsFixType >= 3
                        && (!requirements.MinimumGpsSatellites.HasValue || snapshot.SatelliteCount >= requirements.MinimumGpsSatellites.Value)
                        && (!requirements.MaximumGpsHdop.HasValue || (!double.IsNaN(snapshot.GpsHdop) && snapshot.GpsHdop <= requirements.MaximumGpsHdop.Value))
                        ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                snapshot.GpsPositionValid
                    ? "The snapshot reports a valid GPS position."
                    : "GPS position validity was not established.",
                "Wait for a valid GPS solution or troubleshoot Here4/GNSS connectivity.",
                nowUtc);

            Add(results, "Battery voltage and health",
                !snapshot.BatteryHealthAvailable
                    ? "Unavailable"
                    : string.Format(CultureInfo.InvariantCulture, "Voltage {0}, remaining {1}",
                        double.IsNaN(snapshot.BatteryVoltage) ? "unknown" : snapshot.BatteryVoltage.ToString("0.0", CultureInfo.InvariantCulture),
                        double.IsNaN(snapshot.BatteryRemainingPercent) ? "unknown" : snapshot.BatteryRemainingPercent.ToString("0", CultureInfo.InvariantCulture) + "%"),
                BatteryRequirement(snapshot),
                !snapshot.BatteryHealthAvailable
                    ? GarudaCheckStatus.Unknown
                    : BatteryPass(snapshot, requirements),
                snapshot.BatteryHealthAvailable
                    ? "Battery health data is available; all configured limits, if present, were applied."
                    : "Battery health telemetry is unavailable.",
                "Confirm battery monitoring and configured battery parameters.",
                nowUtc);

            Add(results, "Airspeed sensor status",
                snapshot.AirspeedAvailable ? (snapshot.AirspeedCalibrated ? "Available/calibrated" : "Available/not calibrated") : "Unavailable",
                "Available and calibration state known",
                snapshot.AirspeedAvailable ? (snapshot.AirspeedCalibrated ? GarudaCheckStatus.Pass : GarudaCheckStatus.Warning) : GarudaCheckStatus.Unknown,
                snapshot.AirspeedAvailable
                    ? "ASPD-DLVR telemetry or calibration state was reported."
                    : "ASPD-DLVR availability was not established.",
                "Verify the Mateksys ASPD-DLVR sensor, I2C/DroneCAN connection and calibration.",
                nowUtc);

            Add(results, "TF02-Pro proximity sensor",
                snapshot.Tf02Available ? (snapshot.Tf02ReadingValid ? "Available/reading valid" : "Available/reading invalid") : "Unavailable",
                "Detected with fresh valid range reading",
                snapshot.Tf02Available
                    ? (snapshot.Tf02ReadingValid ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail)
                    : GarudaCheckStatus.Unknown,
                snapshot.Tf02Available ? "TF02-Pro availability was reported." : "TF02-Pro availability was not established.",
                "Verify TF02-Pro power, serial/I2C interface, mounting and range reading.",
                nowUtc);

            Add(results, "SF45/B proximity sensor",
                snapshot.Sf45Available ? (snapshot.Sf45ReadingValid ? "Available/reading valid" : "Available/reading invalid") : "Unavailable",
                "Detected with fresh valid scanning reading",
                snapshot.Sf45Available
                    ? (snapshot.Sf45ReadingValid ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail)
                    : GarudaCheckStatus.Unknown,
                snapshot.Sf45Available ? "SF45/B availability was reported." : "SF45/B availability was not established.",
                "Verify SF45/B UART/I2C interface, orientation and obstacle-distance data freshness.",
                nowUtc);

            Add(results, "RC receiver connectivity",
                snapshot.RcStatusAvailable ? (snapshot.RcConnected ? "Connected" : "Disconnected") : "Unavailable",
                "RC connected and failsafe inactive",
                !snapshot.RcStatusAvailable
                    ? GarudaCheckStatus.Unknown
                    : snapshot.RcConnected && !snapshot.RcFailsafe ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                snapshot.RcStatusAvailable ? "RC status was reported by telemetry." : "RC status was not established.",
                "Verify the Boxer/ER8 link and autopilot RC input.",
                nowUtc);

            Add(results, "RC failsafe status",
                !snapshot.RcStatusAvailable ? "Unknown" : (snapshot.RcFailsafe ? "Failsafe active" : "Failsafe inactive"),
                "Failsafe inactive before start",
                !snapshot.RcStatusAvailable
                    ? GarudaCheckStatus.Unknown
                    : snapshot.RcFailsafe ? GarudaCheckStatus.Fail : GarudaCheckStatus.Pass,
                "RC failsafe state is based on current autopilot telemetry.",
                "Clear failsafe or verify RC/link recovery before starting.",
                nowUtc);

            Add(results, "Motor configuration",
                snapshot.MotorsConfigured ? "Assignment model available" : "Assignment model unavailable",
                "All four motor assignments complete",
                snapshot.MotorsConfigured ? GarudaCheckStatus.Warning : GarudaCheckStatus.Unknown,
                snapshot.MotorsConfigured
                    ? "Motor configuration exists but output assignments require aircraft-specific validation."
                    : "Motor assignment completeness was not established.",
                "Confirm frame class and all four motor outputs from the approved bench configuration.",
                nowUtc);

            Add(results, "Tilt servo configuration",
                !snapshot.TiltConfigurationAvailable
                    ? "Unavailable"
                    : snapshot.TiltConfigurationValid ? "Valid" : "Invalid or incomplete",
                "Four identifiable valid tilt outputs",
                !snapshot.TiltConfigurationAvailable
                    ? GarudaCheckStatus.Unknown
                    : snapshot.TiltConfigurationValid ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                "Tilt servo configuration requires independently identified output, direction and travel.",
                "Complete the approved four-servo bench verification; do not move unverified endpoints.",
                nowUtc);

            Add(results, "Flap servo configuration",
                !snapshot.FlapConfigurationAvailable
                    ? "Unavailable"
                    : snapshot.FlapConfigurationValid ? "Valid" : "Invalid or incomplete",
                "Six identifiable control-surface outputs",
                !snapshot.FlapConfigurationAvailable
                    ? GarudaCheckStatus.Unknown
                    : snapshot.FlapConfigurationValid ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                "Flap/control-surface assignment requires the actual aircraft layout.",
                "Identify all six surfaces and verify directions and PWM limits on the bench.",
                nowUtc);

            Add(results, "Mission availability",
                snapshot.MissionAvailable ? "Available" : "Unavailable",
                "Downloaded mission with mission items",
                snapshot.MissionAvailable ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                snapshot.MissionAvailable ? "A mission is present." : "No mission is available.",
                "Create or upload a valid GARUDA G5 mission.",
                nowUtc);

            Add(results, "Mission validity",
                snapshot.MissionValid ? "Structurally valid" : "Invalid or unvalidated",
                "VTOL mission profile and sequence validated",
                snapshot.MissionValid ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                snapshot.MissionValid
                    ? "The mission passed the implemented structural validation."
                    : "The mission has not passed structural and profile validation.",
                "Correct the mission or add the missing approved mission stages.",
                nowUtc);

            Add(results, "Parameter configuration consistency",
                snapshot.ParametersAvailable ? (snapshot.ParameterConfigurationValid ? "Consistent" : "Conflicts detected") : "Unavailable",
                "Connected parameter set consistent with the aircraft revision",
                snapshot.ParametersAvailable
                    ? (snapshot.ParameterConfigurationValid ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail)
                    : GarudaCheckStatus.Unknown,
                "Parameter consistency is not inferred from parameter names alone.",
                "Run parameter audit and resolve missing or conflicting QuadPlane parameters.",
                nowUtc);

            Add(results, "EKF and pre-arm state",
                !snapshot.EkfStatusAvailable ? "Unavailable" : (snapshot.EkfHealthy ? "Healthy" : "Unhealthy"),
                "EKF healthy and all autopilot pre-arm checks pass",
                !snapshot.EkfStatusAvailable
                    ? GarudaCheckStatus.Unknown
                    : snapshot.EkfHealthy ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                "EKF/pre-arm status is reported directly by autopilot telemetry.",
                "Resolve the EKF or pre-arm reason reported by the flight controller.",
                nowUtc);

            Add(results, "Geofence status",
                !snapshot.GeofenceConfigured ? "Not configured or unknown" : (snapshot.GeofenceValid ? "Valid" : "Invalid"),
                "Configured geofence valid or explicitly approved as not required",
                !snapshot.GeofenceConfigured
                    ? GarudaCheckStatus.Unknown
                    : snapshot.GeofenceValid ? GarudaCheckStatus.Pass : GarudaCheckStatus.Fail,
                "Geofence status was not invented.",
                "Configure and verify the approved geofence or document why it is not required.",
                nowUtc);

            Add(results, "Flight mode availability",
                snapshot.FlightModesAvailable ? "Reported" : "Unavailable",
                "AUTO, RTL and required VTOL modes reported by firmware",
                snapshot.FlightModesAvailable ? GarudaCheckStatus.Pass : GarudaCheckStatus.Unknown,
                snapshot.FlightModesAvailable
                    ? "The application has a firmware mode report."
                    : "Supported modes could not be verified.",
                "Read the connected firmware mode table before requesting a mode.",
                nowUtc);

            Add(results, "Vehicle armed state",
                snapshot.Armed ? "ARMED" : "DISARMED",
                "DISARMED before start sequence",
                snapshot.Armed ? GarudaCheckStatus.Fail : GarudaCheckStatus.Pass,
                "This check prevents a start sequence from proceeding while the vehicle is armed.",
                "Disarm through the autopilot/manual controller before starting.",
                nowUtc);

            return results;
        }

        private static void Add(ICollection<GarudaPreflightResult> results, string name, string actual,
            string expected, GarudaCheckStatus status, string explanation, string action, DateTime timestamp)
        {
            results.Add(new GarudaPreflightResult
            {
                CheckName = name,
                Status = status,
                ActualValue = actual,
                ExpectedRequirement = expected,
                TimestampUtc = timestamp,
                Explanation = explanation,
                SuggestedAction = action
            });
        }

        private static string SnapshotValue(string firmware, string version)
        {
            if (string.IsNullOrWhiteSpace(firmware) && string.IsNullOrWhiteSpace(version))
                return "Unavailable";
            return ((firmware ?? "Unknown") + " " + (version ?? "Unknown")).Trim();
        }

        private static string BatteryRequirement(GarudaVehicleSnapshot snapshot)
        {
            if (!snapshot.BatteryHealthAvailable)
                return "Actual battery voltage and health availability";
            return "Battery limits configured from the approved aircraft data";
        }

        private static GarudaCheckStatus BatteryPass(GarudaVehicleSnapshot snapshot,
            GarudaPreflightRequirements requirements)
        {
            if (requirements.MinimumBatteryVoltage.HasValue &&
                (double.IsNaN(snapshot.BatteryVoltage) || snapshot.BatteryVoltage < requirements.MinimumBatteryVoltage.Value))
                return GarudaCheckStatus.Fail;
            if (requirements.MinimumBatteryRemainingPercent.HasValue &&
                (double.IsNaN(snapshot.BatteryRemainingPercent) ||
                 snapshot.BatteryRemainingPercent < requirements.MinimumBatteryRemainingPercent.Value))
                return GarudaCheckStatus.Warning;
            if (double.IsNaN(snapshot.BatteryVoltage) &&
                double.IsNaN(snapshot.BatteryRemainingPercent))
                return GarudaCheckStatus.Unknown;
            return GarudaCheckStatus.Pass;
        }
    }

    public sealed class GarudaMissionValidation
    {
        public bool Validate(IList<GarudaMissionItem> items, out string reason)
        {
            reason = null;
            if (items == null || items.Count == 0)
            {
                reason = "Mission contains no items.";
                return false;
            }

            var commands = items.Select(i => (MAVLink.MAV_CMD)i.Command).ToList();
            if (!commands.Contains(MAVLink.MAV_CMD.VTOL_TAKEOFF))
            {
                reason = "Mission does not contain a VTOL takeoff command.";
                return false;
            }
            if (!commands.Contains(MAVLink.MAV_CMD.VTOL_LAND))
            {
                reason = "Mission does not contain a VTOL landing command.";
                return false;
            }
            if (!items.Any(i => i.Command == (ushort)MAVLink.MAV_CMD.WAYPOINT ||
                                i.Command == (ushort)MAVLink.MAV_CMD.LOITER_TIME ||
                                i.Command == (ushort)MAVLink.MAV_CMD.LOITER_TURNS ||
                                i.Command == (ushort)MAVLink.MAV_CMD.LOITER_UNLIM))
            {
                reason = "Mission does not contain an approved waypoint or loiter/survey stage.";
                return false;
            }

            var takeoffIndex = items.ToList().FindIndex(i => i.Command == (ushort)MAVLink.MAV_CMD.VTOL_TAKEOFF);
            var landIndex = items.ToList().FindIndex(i => i.Command == (ushort)MAVLink.MAV_CMD.VTOL_LAND);
            if (landIndex <= takeoffIndex)
            {
                reason = "VTOL landing occurs before VTOL takeoff.";
                return false;
            }

            foreach (var item in items)
            {
                if (item.Latitude < -90 || item.Latitude > 90 ||
                    item.Longitude < -180 || item.Longitude > 180)
                {
                    reason = "Mission contains an invalid latitude or longitude.";
                    return false;
                }
            }

            reason = "Mission structure is valid; aircraft-specific transition and altitude validation remains required.";
            return true;
        }

        public bool Compare(IList<GarudaMissionItem> uploaded, IList<GarudaMissionItem> downloaded, out string reason)
        {
            reason = null;
            if (uploaded == null || downloaded == null)
            {
                reason = "Mission upload or download data is unavailable.";
                return false;
            }
            if (uploaded.Count != downloaded.Count)
            {
                reason = string.Format(CultureInfo.InvariantCulture,
                    "Mission item count mismatch: uploaded {0}, downloaded {1}.",
                    uploaded.Count, downloaded.Count);
                return false;
            }

            for (var i = 0; i < uploaded.Count; i++)
            {
                var a = uploaded[i];
                var b = downloaded[i];
                if (a.Sequence != b.Sequence || a.Command != b.Command || a.Frame != b.Frame ||
                    a.Param1 != b.Param1 || a.Param2 != b.Param2 || a.Param3 != b.Param3 || a.Param4 != b.Param4 ||
                    Math.Abs(a.Latitude - b.Latitude) > 0.0000001 ||
                    Math.Abs(a.Longitude - b.Longitude) > 0.0000001 ||
                    Math.Abs(a.Altitude - b.Altitude) > 0.01)
                {
                    reason = "Mission item mismatch at sequence " + i + ".";
                    return false;
                }
            }

            reason = "Uploaded and downloaded mission items match.";
            return true;
        }
    }
}
#endif
