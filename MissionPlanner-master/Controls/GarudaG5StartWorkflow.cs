#if !LIB
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MissionPlanner.Controls
{
    public sealed class GarudaStartWorkflow
    {
        private readonly IGarudaVehicleAccess _vehicle;
        private readonly IGarudaMissionOperations _operations;
        private readonly GarudaPreflightEngine _preflight = new GarudaPreflightEngine();
        private readonly GarudaMissionValidation _missionValidation = new GarudaMissionValidation();

        public GarudaStartWorkflow(IGarudaVehicleAccess vehicle, IGarudaMissionOperations operations)
        {
            _vehicle = vehicle ?? throw new ArgumentNullException(nameof(vehicle));
            _operations = operations ?? throw new ArgumentNullException(nameof(operations));
        }

        public async Task<GarudaCommandResult> StartAsync(
            IList<GarudaMissionItem> mission,
            GarudaPreflightRequirements requirements,
            bool explicitOperatorConfirmation,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var snapshot = _vehicle.ReadSnapshot();
            if (!snapshot.Connected)
                return Failure("Aircraft connection is unavailable.");
            if (!snapshot.TelemetryFresh)
                return Failure("Telemetry is stale or unavailable.");

            if (!_missionValidation.Validate(mission, out var missionReason))
                return Failure("Mission validation failed: " + missionReason);
            snapshot.MissionAvailable = true;
            snapshot.MissionValid = true;

            var now = DateTime.UtcNow;
            var preflight = _preflight.Run(snapshot, requirements, now);
            var blocking = preflight.Where(r =>
                r.Status == GarudaCheckStatus.Fail ||
                r.Status == GarudaCheckStatus.Unknown).ToList();
            if (blocking.Count > 0)
            {
                var first = blocking.First();
                return Failure("Preflight check blocked: " + first.CheckName + " - " +
                               first.Explanation + " " + first.SuggestedAction);
            }

            if (!explicitOperatorConfirmation)
                return Failure("Explicit operator confirmation is required before arming.");

            var upload = await _operations.UploadMissionAsync(mission, cancellationToken).ConfigureAwait(false);
            if (!upload.Success)
                return Failure("Mission upload failed: " + upload.Message);

            var downloaded = await _operations.DownloadMissionAsync(cancellationToken).ConfigureAwait(false);
            if (!_missionValidation.Compare(mission, downloaded, out var compareReason))
                return Failure("Mission readback verification failed: " + compareReason);

            snapshot = _vehicle.ReadSnapshot();
            if (!snapshot.Connected)
                return Failure("Telemetry disconnected after mission upload.");
            if (!snapshot.TelemetryFresh)
                return Failure("Telemetry became stale after mission upload.");

            var arm = await _operations.ArmAsync(true, cancellationToken).ConfigureAwait(false);
            if (!arm.Success)
                return Failure("Arming request failed: " + arm.Message);

            var armedSnapshot = _vehicle.ReadSnapshot();
            if (!armedSnapshot.Armed)
                return Failure("The arming request was not confirmed by fresh telemetry.");

            var mode = await _operations.SetModeAsync("AUTO", cancellationToken).ConfigureAwait(false);
            if (!mode.Success)
                return Failure("AUTO mode request failed: " + mode.Message);

            var modeSnapshot = _vehicle.ReadSnapshot();
            if (!string.Equals(modeSnapshot.FlightMode, "AUTO", StringComparison.OrdinalIgnoreCase))
                return Failure("AUTO mode was not confirmed by fresh telemetry.");

            return new GarudaCommandResult
            {
                Success = true,
                Message = "Mission uploaded and verified. Vehicle armed and confirmed in AUTO."
            };
        }

        private static GarudaCommandResult Failure(string message)
        {
            return new GarudaCommandResult
            {
                Success = false,
                Message = message
            };
        }
    }
}
#endif
