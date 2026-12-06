#if !LIB
using System;
using System.Collections.Generic;

namespace MissionPlanner.Controls
{
    public enum GarudaCheckStatus
    {
        Unknown,
        Pass,
        Warning,
        Fail
    }

    public sealed class GarudaPreflightResult
    {
        public string CheckName { get; set; }
        public GarudaCheckStatus Status { get; set; }
        public string ActualValue { get; set; }
        public string ExpectedRequirement { get; set; }
        public DateTime TimestampUtc { get; set; }
        public string Explanation { get; set; }
        public string SuggestedAction { get; set; }
    }

    public sealed class GarudaPreflightRequirements
    {
        public TimeSpan MaximumTelemetryAge { get; set; } = TimeSpan.FromSeconds(3);
        public int? MinimumGpsSatellites { get; set; }
        public double? MinimumBatteryVoltage { get; set; }
        public double? MinimumBatteryRemainingPercent { get; set; }
        public double? MaximumGpsHdop { get; set; }
    }

    public sealed class GarudaVehicleSnapshot
    {
        public DateTime TimestampUtc { get; set; }
        public bool Connected { get; set; }
        public string FirmwareName { get; set; }
        public string FirmwareVersion { get; set; }
        public string VehicleType { get; set; }
        public bool Armed { get; set; }
        public string FlightMode { get; set; }
        public bool QuadPlaneSupported { get; set; }
        public bool ParametersAvailable { get; set; }
        public bool TelemetryFresh { get; set; }
        public int SatelliteCount { get; set; } = -1;
        public double GpsHdop { get; set; } = double.NaN;
        public int GpsFixType { get; set; } = -1;
        public bool GpsPositionValid { get; set; }
        public double BatteryVoltage { get; set; } = double.NaN;
        public double BatteryRemainingPercent { get; set; } = double.NaN;
        public bool BatteryHealthAvailable { get; set; }
        public bool AirspeedAvailable { get; set; }
        public bool AirspeedCalibrated { get; set; }
        public bool Tf02Available { get; set; }
        public bool Tf02ReadingValid { get; set; }
        public bool Sf45Available { get; set; }
        public bool Sf45ReadingValid { get; set; }
        public bool RcConnected { get; set; }
        public bool RcStatusAvailable { get; set; }
        public bool RcFailsafe { get; set; }
        public bool MotorsConfigured { get; set; }
        public bool TiltConfigurationAvailable { get; set; }
        public bool TiltConfigurationValid { get; set; }
        public bool FlapConfigurationAvailable { get; set; }
        public bool FlapConfigurationValid { get; set; }
        public bool MissionAvailable { get; set; }
        public bool MissionValid { get; set; }
        public bool ParameterConfigurationValid { get; set; }
        public bool EkfHealthy { get; set; }
        public bool EkfStatusAvailable { get; set; }
        public bool GeofenceConfigured { get; set; }
        public bool GeofenceValid { get; set; }
        public bool FlightModesAvailable { get; set; }
        public IDictionary<string, double> Parameters { get; set; } = new Dictionary<string, double>();
    }

    public sealed class GarudaMissionItem
    {
        public ushort Sequence { get; set; }
        public ushort Command { get; set; }
        public byte Frame { get; set; }
        public float Param1 { get; set; }
        public float Param2 { get; set; }
        public float Param3 { get; set; }
        public float Param4 { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }
        public float Altitude { get; set; }
    }

    public sealed class GarudaCommandResult
    {
        public bool Success { get; set; }
        public string Message { get; set; }
    }

    public interface IGarudaVehicleAccess
    {
        GarudaVehicleSnapshot ReadSnapshot();
    }

    public interface IGarudaMissionOperations
    {
        System.Threading.Tasks.Task<GarudaCommandResult> UploadMissionAsync(
            IList<GarudaMissionItem> mission,
            System.Threading.CancellationToken cancellationToken);

        System.Threading.Tasks.Task<IList<GarudaMissionItem>> DownloadMissionAsync(
            System.Threading.CancellationToken cancellationToken);

        System.Threading.Tasks.Task<GarudaCommandResult> ArmAsync(
            bool arm,
            System.Threading.CancellationToken cancellationToken);

        System.Threading.Tasks.Task<GarudaCommandResult> SetModeAsync(
            string mode,
            System.Threading.CancellationToken cancellationToken);
    }
}
#endif
