#if !LIB
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MissionPlanner.Controls
{
    public sealed class GarudaParameterAuditItem
    {
        public string Name { get; set; }
        public bool Available { get; set; }
        public double? CurrentValue { get; set; }
        public double? ProposedValue { get; set; }
        public string Status { get; set; }
        public string Message { get; set; }
    }

    public sealed class GarudaParameterAudit
    {
        private static readonly string[] QuadPlaneParameters =
        {
            "Q_ENABLE",
            "Q_TILT_ENABLE",
            "Q_TILT_MASK",
            "Q_TILT_RATE_UP",
            "Q_TILT_RATE_DN",
            "Q_TRANS_DECEL",
            "Q_TRANS_ACCEL",
            "Q_TRANS_PIT_MAX",
            "Q_FRAME_CLASS",
            "Q_FRAME_TYPE"
        };

        public IReadOnlyList<GarudaParameterAuditItem> Audit(
            IDictionary<string, double> parameters,
            IDictionary<string, double> proposedValues)
        {
            var result = new List<GarudaParameterAuditItem>();
            foreach (var name in QuadPlaneParameters)
            {
                var available = parameters != null && parameters.ContainsKey(name);
                var current = 0d;
                if (available)
                    parameters.TryGetValue(name, out current);
                var proposedAvailable = proposedValues != null && proposedValues.ContainsKey(name);
                double? proposed = proposedAvailable ? proposedValues[name] : (double?)null;

                var status = available ? "AVAILABLE" : "UNKNOWN";
                var message = available
                    ? "Parameter is present in the connected firmware parameter set."
                    : "Parameter is missing or unsupported by the connected firmware.";

                if (proposedAvailable)
                {
                    status = !available
                        ? "BLOCKED"
                        : current == proposed.Value ? "UNCHANGED" : "CHANGE";
                    message = !available
                        ? "A proposed write is blocked because the parameter is not available."
                        : "The proposed value requires operator preview and confirmation.";
                }

                result.Add(new GarudaParameterAuditItem
                {
                    Name = name,
                    Available = available,
                    CurrentValue = available ? current : (double?)null,
                    ProposedValue = proposed,
                    Status = status,
                    Message = message
                });
            }
            return result;
        }

        public static string ExportBackup(IDictionary<string, double> parameters, string directory)
        {
            if (parameters == null)
                throw new ArgumentNullException(nameof(parameters));
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("Backup directory is required.", nameof(directory));

            Directory.CreateDirectory(directory);
            var timestamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
            var path = Path.Combine(directory, "GARUDA_G5_parameters_" + timestamp + ".csv");
            if (File.Exists(path))
            {
                timestamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmssffff'Z'", CultureInfo.InvariantCulture);
                path = Path.Combine(directory, "GARUDA_G5_parameters_" + timestamp + ".csv");
            }

            var lines = new List<string>
            {
                "Parameter,Value"
            };
            foreach (var pair in parameters.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            {
                lines.Add(pair.Key + "," + pair.Value.ToString("R", CultureInfo.InvariantCulture));
            }
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
            return path;
        }
    }
}
#endif
