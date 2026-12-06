using Microsoft.VisualStudio.TestTools.UnitTesting;
using MissionPlanner.Controls;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MissionPlanner.Controls.Tests
{
    [TestClass]
    public class GarudaVtolControlTests
    {
        [TestMethod]
        public void TryValidateMissionInputsAcceptsDocumentedRanges()
        {
            Assert.IsTrue(GarudaVtolControl.TryValidateMissionInputs(
                "13.03550", "77.59500", 30, 18, out var message),
                message);
        }

        [TestMethod]
        public void TryValidateMissionInputsRejectsOutOfRangeCoordinates()
        {
            Assert.IsFalse(GarudaVtolControl.TryValidateMissionInputs(
                "91", "77.59500", 30, 18, out var message));
            Assert.AreEqual("Latitude must be a finite coordinate from -90 to 90.", message);

            Assert.IsFalse(GarudaVtolControl.TryValidateMissionInputs(
                "13.03550", "181", 30, 18, out message));
            Assert.AreEqual("Longitude must be a finite coordinate from -180 to 180.", message);
        }

        [TestMethod]
        public void TryValidateMissionInputsRejectsAltitudeAndSpeedOutsideUiBounds()
        {
            Assert.IsFalse(GarudaVtolControl.TryValidateMissionInputs(
                "13.03550", "77.59500", 4, 18, out var altitudeMessage));
            Assert.AreEqual("Cruise altitude must be between 5 and 500 metres.", altitudeMessage);

            Assert.IsFalse(GarudaVtolControl.TryValidateMissionInputs(
                "13.03550", "77.59500", 30, 36, out var speedMessage));
            Assert.AreEqual("Cruise speed must be between 5 and 35 metres per second.", speedMessage);
        }

        [TestMethod]
        public void CoordinateValidatorsRejectNonFiniteValues()
        {
            Assert.IsFalse(GarudaVtolControl.IsValidLatitude(double.NaN));
            Assert.IsFalse(GarudaVtolControl.IsValidLatitude(double.PositiveInfinity));
            Assert.IsFalse(GarudaVtolControl.IsValidLongitude(double.NegativeInfinity));
            Assert.IsTrue(GarudaVtolControl.IsValidLatitude(13.03297));
            Assert.IsTrue(GarudaVtolControl.IsValidLongitude(77.59218));
        }

        [TestMethod]
        public void GarudaTabIsAddedToExistingSavedTabOrderOnlyOnce()
        {
            var tabNames = new List<string> { "tabQuick", "tabActions" };

            MissionPlanner.GCSViews.FlightData.EnsureGarudaTabIncluded(tabNames);
            MissionPlanner.GCSViews.FlightData.EnsureGarudaTabIncluded(tabNames);

            CollectionAssert.AreEqual(
                new[] { "tabQuick", "tabActions", "tabGarudaVtol" },
                tabNames.ToArray());
        }
    }

    [TestClass]
    public class GarudaParameterAuditTests
    {
        [TestMethod]
        public void AuditReportsPresentAndProposedUnsupportedParameters()
        {
            var parameters = new Dictionary<string, double> { ["Q_ENABLE"] = 1 };
            var proposed = new Dictionary<string, double>
            {
                ["Q_ENABLE"] = 1,
                ["Q_TILT_MASK"] = 3
            };

            var audit = new GarudaParameterAudit().Audit(parameters, proposed);
            var enable = audit[0];
            var tiltMask = audit[2];

            Assert.AreEqual("UNCHANGED", enable.Status);
            Assert.AreEqual(1d, enable.CurrentValue.Value);
            Assert.AreEqual("BLOCKED", tiltMask.Status);
            Assert.IsFalse(tiltMask.Available);
        }
    }

    [TestClass]
    public class GarudaStartWorkflowTests
    {
        private static IList<GarudaMissionItem> ValidMission()
        {
            return new List<GarudaMissionItem>
            {
                new GarudaMissionItem { Sequence = 0, Command = (ushort)MAVLink.MAV_CMD.WAYPOINT, Frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, Latitude = 13.03297, Longitude = 77.59218, Altitude = 100 },
                new GarudaMissionItem { Sequence = 1, Command = (ushort)MAVLink.MAV_CMD.VTOL_TAKEOFF, Frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, Latitude = 13.03297, Longitude = 77.59218, Altitude = 100 },
                new GarudaMissionItem { Sequence = 2, Command = (ushort)MAVLink.MAV_CMD.WAYPOINT, Frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, Latitude = 13.03550, Longitude = 77.59500, Altitude = 120 },
                new GarudaMissionItem { Sequence = 3, Command = (ushort)MAVLink.MAV_CMD.VTOL_LAND, Frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, Latitude = 13.03550, Longitude = 77.59500, Altitude = 0 }
            };
        }

        private static GarudaVehicleSnapshot HealthySnapshot()
        {
            return new GarudaVehicleSnapshot
            {
                TimestampUtc = DateTime.UtcNow,
                Connected = true,
                FirmwareName = "ArduPlane",
                FirmwareVersion = "SITL",
                VehicleType = "VTOL",
                QuadPlaneSupported = true,
                ParametersAvailable = true,
                TelemetryFresh = true,
                SatelliteCount = 12,
                GpsHdop = 0.8,
                GpsFixType = 3,
                GpsPositionValid = true,
                BatteryVoltage = 48,
                BatteryRemainingPercent = 80,
                BatteryHealthAvailable = true,
                AirspeedAvailable = true,
                AirspeedCalibrated = true,
                Tf02Available = true,
                Tf02ReadingValid = true,
                Sf45Available = true,
                Sf45ReadingValid = true,
                RcConnected = true,
                RcStatusAvailable = true,
                RcFailsafe = false,
                MotorsConfigured = true,
                TiltConfigurationAvailable = true,
                TiltConfigurationValid = true,
                FlapConfigurationAvailable = true,
                FlapConfigurationValid = true,
                MissionAvailable = true,
                MissionValid = true,
                ParameterConfigurationValid = true,
                EkfHealthy = true,
                EkfStatusAvailable = true,
                GeofenceConfigured = true,
                GeofenceValid = true,
                FlightModesAvailable = true,
                Armed = false,
                FlightMode = "QLAND"
            };
        }

        [TestMethod]
        public async Task NoMavlinkConnectionStopsStart()
        {
            var snapshot = HealthySnapshot();
            snapshot.Connected = false;
            var result = await Run(snapshot, ValidMission());
            StringAssert.Contains(result.Message, "Aircraft connection");
        }

        [TestMethod]
        public async Task StaleTelemetryStopsStart()
        {
            var snapshot = HealthySnapshot();
            snapshot.TelemetryFresh = false;
            var result = await Run(snapshot, ValidMission());
            StringAssert.Contains(result.Message, "Telemetry is stale");
        }

        [TestMethod]
        public async Task GpsFailureStopsStart()
        {
            var snapshot = HealthySnapshot();
            snapshot.GpsFixType = 0;
            snapshot.GpsPositionValid = false;
            var result = await Run(snapshot, ValidMission());
            StringAssert.Contains(result.Message, "Preflight");
        }

        [TestMethod]
        public async Task BatteryWarningAllowsValidatedWorkflowWhenNoBlockingLimit()
        {
            var snapshot = HealthySnapshot();
            snapshot.BatteryRemainingPercent = 20;
            var result = await Run(snapshot, ValidMission(), new MockGarudaMissionOperations
            {
                ArmConfirmed = true,
                ModeConfirmed = true
            });
            Assert.IsTrue(result.Success, result.Message);
        }

        [TestMethod]
        public async Task SensorUnavailableStopsStart()
        {
            var snapshot = HealthySnapshot();
            snapshot.Tf02Available = false;
            var result = await Run(snapshot, ValidMission());
            StringAssert.Contains(result.Message, "TF02-Pro");
        }

        [TestMethod]
        public async Task RcLinkFailureStopsStart()
        {
            var snapshot = HealthySnapshot();
            snapshot.RcConnected = false;
            var result = await Run(snapshot, ValidMission());
            StringAssert.Contains(result.Message, "RC");
        }

        [TestMethod]
        public async Task InvalidMissionStopsBeforeUpload()
        {
            var snapshot = HealthySnapshot();
            var result = await Run(snapshot, new List<GarudaMissionItem>());
            StringAssert.Contains(result.Message, "Mission validation failed");
        }

        [TestMethod]
        public async Task MissionUploadFailureStopsSequence()
        {
            var snapshot = HealthySnapshot();
            var operations = new MockGarudaMissionOperations { UploadResult = new GarudaCommandResult { Success = false, Message = "timeout" } };
            var result = await Run(snapshot, ValidMission(), operations);
            StringAssert.Contains(result.Message, "Mission upload failed");
        }

        [TestMethod]
        public async Task MissionReadbackMismatchStopsSequence()
        {
            var snapshot = HealthySnapshot();
            var operations = new MockGarudaMissionOperations();
            operations.DownloadOverride = new List<GarudaMissionItem>();
            var result = await Run(snapshot, ValidMission(), operations);
            StringAssert.Contains(result.Message, "readback verification failed");
        }

        [TestMethod]
        public async Task ArmingRefusalStopsSequence()
        {
            var snapshot = HealthySnapshot();
            var operations = new MockGarudaMissionOperations
            {
                ArmResult = new GarudaCommandResult { Success = false, Message = "pre-arm failed" }
            };
            var result = await Run(snapshot, ValidMission(), operations);
            StringAssert.Contains(result.Message, "Arming request failed");
        }

        [TestMethod]
        public async Task AutoModeRefusalStopsSequence()
        {
            var snapshot = HealthySnapshot();
            var operations = new MockGarudaMissionOperations
            {
                ArmConfirmed = true,
                ModeResult = new GarudaCommandResult { Success = false, Message = "mode rejected" }
            };
            var result = await Run(snapshot, ValidMission(), operations);
            StringAssert.Contains(result.Message, "AUTO mode request failed");
        }

        [TestMethod]
        public async Task CancellationAbortsMission()
        {
            var snapshot = HealthySnapshot();
            var operations = new MockGarudaMissionOperations();
            operations.UploadStarted = new TaskCompletionSource<bool>();
            operations.CancelUpload = true;
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                await Assert.ThrowsExceptionAsync<OperationCanceledException>(async () =>
                    await Run(snapshot, ValidMission(), operations, cts.Token));
            }
        }

        [TestMethod]
        public async Task TelemetryDisconnectionStopsSequence()
        {
            var snapshot = HealthySnapshot();
            var access = new MockGarudaVehicleAccess(snapshot);
            access.OnSecondRead = () =>
            {
                var copy = HealthySnapshot();
                copy.Connected = false;
                copy.TelemetryFresh = false;
                access.Current = copy;
            };
            var operations = new MockGarudaMissionOperations();
            var workflow = new GarudaStartWorkflow(access, operations);
            var result = await workflow.StartAsync(ValidMission(), new GarudaPreflightRequirements(),
                true, CancellationToken.None);
            Assert.IsFalse(result.Success);
            StringAssert.Contains(result.Message, "Telemetry");
        }

        [TestMethod]
        public async Task SuccessfulSimulatedVtolMissionCompletes()
        {
            var snapshot = HealthySnapshot();
            var operations = new MockGarudaMissionOperations
            {
                ArmConfirmed = true,
                ModeConfirmed = true
            };
            var result = await Run(snapshot, ValidMission(), operations);
            Assert.IsTrue(result.Success, result.Message);
        }

        [TestMethod]
        public async Task ProposedMissionSatisfiesPreflightMissionChecks()
        {
            var snapshot = HealthySnapshot();
            snapshot.MissionAvailable = false;
            snapshot.MissionValid = false;

            var result = await Run(snapshot, ValidMission(), new MockGarudaMissionOperations
            {
                ArmConfirmed = true,
                ModeConfirmed = true
            });

            Assert.IsTrue(result.Success, result.Message);
        }

        [TestMethod]
        public async Task DisconnectionDuringActiveMissionStopsSequence()
        {
            var snapshot = HealthySnapshot();
            var access = new MockGarudaVehicleAccess(snapshot);
            access.OnSecondRead = () =>
            {
                var copy = HealthySnapshot();
                copy.Connected = false;
                copy.TelemetryFresh = false;
                access.Current = copy;
            };
            var operations = new MockGarudaMissionOperations();
            var workflow = new GarudaStartWorkflow(access, operations);
            var result = await workflow.StartAsync(ValidMission(), new GarudaPreflightRequirements(),
                true, CancellationToken.None);
            Assert.IsFalse(result.Success);
            StringAssert.Contains(result.Message, "disconnected");
        }

        private static async Task<GarudaCommandResult> Run(GarudaVehicleSnapshot snapshot,
            IList<GarudaMissionItem> mission,
            MockGarudaMissionOperations operations = null,
            CancellationToken cancellationToken = default)
        {
            var access = new MockGarudaVehicleAccess(snapshot);
            operations = operations ?? new MockGarudaMissionOperations();
            operations.ArmCallback = () => access.Current.Armed = true;
            operations.ModeCallback = () => access.Current.FlightMode = "AUTO";
            var workflow = new GarudaStartWorkflow(access, operations);
            return await workflow.StartAsync(mission, new GarudaPreflightRequirements(),
                true, cancellationToken);
        }

        private sealed class MockGarudaVehicleAccess : IGarudaVehicleAccess
        {
            public GarudaVehicleSnapshot Current;
            public Action OnSecondRead;
            private int _reads;

            public MockGarudaVehicleAccess(GarudaVehicleSnapshot snapshot)
            {
                Current = snapshot;
            }

            public GarudaVehicleSnapshot ReadSnapshot()
            {
                _reads++;
                if (_reads == 2)
                    OnSecondRead?.Invoke();
                return Current;
            }
        }

        private sealed class MockGarudaMissionOperations : IGarudaMissionOperations
        {
            public GarudaCommandResult UploadResult = new GarudaCommandResult { Success = true, Message = "uploaded" };
            public GarudaCommandResult ArmResult = new GarudaCommandResult { Success = true, Message = "armed" };
            public GarudaCommandResult ModeResult = new GarudaCommandResult { Success = true, Message = "AUTO" };
            public IList<GarudaMissionItem> DownloadOverride;
            public bool ArmConfirmed;
            public bool ModeConfirmed;
            public bool CancelUpload;
            public TaskCompletionSource<bool> UploadStarted;
            public Action ArmCallback;
            public Action ModeCallback;
            private IList<GarudaMissionItem> _uploaded;

            public Task<GarudaCommandResult> UploadMissionAsync(IList<GarudaMissionItem> mission,
                CancellationToken cancellationToken)
            {
                if (CancelUpload)
                    cancellationToken.ThrowIfCancellationRequested();
                UploadStarted?.SetResult(true);
                _uploaded = mission;
                return Task.FromResult(UploadResult);
            }

            public Task<IList<GarudaMissionItem>> DownloadMissionAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(DownloadOverride ?? _uploaded);
            }

            public Task<GarudaCommandResult> ArmAsync(bool arm, CancellationToken cancellationToken)
            {
                if (ArmResult.Success && ArmConfirmed)
                    ArmCallback?.Invoke();
                return Task.FromResult(ArmResult);
            }

            public Task<GarudaCommandResult> SetModeAsync(string mode, CancellationToken cancellationToken)
            {
                if (ModeResult.Success && ModeConfirmed)
                    ModeCallback?.Invoke();
                return Task.FromResult(ModeResult);
            }
        }
    }
}
