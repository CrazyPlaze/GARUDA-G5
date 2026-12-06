#if !LIB
using MissionPlanner.ArduPilot;
using MissionPlanner.Utilities;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace MissionPlanner.Controls
{
    /// <summary>
    /// GARUDA G5 Autonomous VTOL control, sensor monitor, and electronics compatibility diagnostics.
    /// </summary>
    public class GarudaVtolControl : UserControl, IGarudaVehicleAccess, IGarudaMissionOperations
    {
        private readonly TextBox destLatInput = new TextBox { Text = "13.03550" };
        private readonly TextBox destLngInput = new TextBox { Text = "77.59500" };
        private readonly NumericUpDown altInput = new NumericUpDown { Minimum = 5, Maximum = 500, Value = 30 };
        private readonly NumericUpDown speedInput = new NumericUpDown { Minimum = 5, Maximum = 35, Value = 18 };
        private readonly NumericUpDown obsDistInput = new NumericUpDown { Minimum = 2, Maximum = 50, Value = 8 };

        private readonly Label stateLabel = new Label { AutoSize = true, Text = "State: STANDBY (13.03297° N, 77.59218° E)" };
        private readonly Label sensorLabel = new Label { AutoSize = true, Text = "Sensors: Waiting for MAVLink telemetry..." };
        private readonly Label safetyLabel = new Label { AutoSize = true, Text = "Safety: Q_ASSIST + RTL + Obstacle Avoidance Ready" };
        private readonly ListView diagnosticsList = new ListView();
        private readonly Timer telemetryTimer = new Timer();
        private readonly CheckBox liveActionsCheck = new CheckBox
        {
            Text = "Enable live vehicle actions",
            AutoSize = true,
            Checked = false
        };
        private readonly Button armAndAutoButton = new Button();
        private readonly Button motorsUpButton = new Button();
        private readonly Button rtlButton = new Button();
        private readonly Button safeLandButton = new Button();
        private readonly GarudaStartWorkflow startWorkflow;

        public GarudaVtolControl()
        {
            startWorkflow = new GarudaStartWorkflow(this, this);
            BuildLayout();
            PopulateDiagnostics();
            ApplyActiveTheme();

            telemetryTimer.Interval = 500;
            telemetryTimer.Tick += TelemetryTimer_Tick;
            telemetryTimer.Start();
        }

        private void BuildLayout()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(6)
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // 1. Mission Target & Parameters
            var paramGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 4
            };
            paramGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            paramGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            paramGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            paramGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            destLatInput.Dock = DockStyle.Fill;
            destLngInput.Dock = DockStyle.Fill;
            altInput.Dock = DockStyle.Fill;
            speedInput.Dock = DockStyle.Fill;
            obsDistInput.Dock = DockStyle.Fill;

            paramGrid.Controls.Add(new Label { Text = "Dest Lat:", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
            paramGrid.Controls.Add(destLatInput, 1, 0);
            paramGrid.Controls.Add(new Label { Text = "Dest Lng:", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 0);
            paramGrid.Controls.Add(destLngInput, 3, 0);

            paramGrid.Controls.Add(new Label { Text = "Cruise Alt (m):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
            paramGrid.Controls.Add(altInput, 1, 1);
            paramGrid.Controls.Add(new Label { Text = "Cruise Spd (m/s):", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 1);
            paramGrid.Controls.Add(speedInput, 3, 1);

            paramGrid.Controls.Add(new Label { Text = "Obstacle Min (m):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
            paramGrid.Controls.Add(obsDistInput, 1, 2);

            // 2. Action Buttons
            var btnFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                Padding = new Padding(0, 4, 0, 4)
            };

            liveActionsCheck.CheckedChanged += LiveActionsCheck_CheckedChanged;
            btnFlow.Controls.Add(liveActionsCheck);
            btnFlow.SetFlowBreak(liveActionsCheck, true);

            AddActionButton(btnFlow, "Run Preflight", RunPreflight_Click);
            AddActionButton(btnFlow, "Audit Parameters", RunParameterAudit_Click);
            AddActionButton(btnFlow, "Export Parameter Backup", ExportParameterBackup_Click);
            AddActionButton(btnFlow, "Upload VTOL Mission", UploadAutoMission_Click);
            armAndAutoButton.Text = "Arm & Start AUTO (LIVE)";
            armAndAutoButton.AutoSize = true;
            armAndAutoButton.MinimumSize = new Size(110, 28);
            armAndAutoButton.Margin = new Padding(3);
            armAndAutoButton.Enabled = false;
            armAndAutoButton.Click += ArmAndAuto_Click;
            btnFlow.Controls.Add(armAndAutoButton);

            motorsUpButton.Text = "Motors Up / Hover (QLOITER)";
            motorsUpButton.AutoSize = true;
            motorsUpButton.MinimumSize = new Size(110, 28);
            motorsUpButton.Margin = new Padding(3);
            motorsUpButton.Enabled = false;
            motorsUpButton.Click += EmergencyMotorsUp_Click;
            btnFlow.Controls.Add(motorsUpButton);

            rtlButton.Text = "RTL Failsafe (QRTL)";
            rtlButton.AutoSize = true;
            rtlButton.MinimumSize = new Size(110, 28);
            rtlButton.Margin = new Padding(3);
            rtlButton.Enabled = false;
            rtlButton.Click += Rtl_Click;
            btnFlow.Controls.Add(rtlButton);

            safeLandButton.Text = "Safe Land (QLAND)";
            safeLandButton.AutoSize = true;
            safeLandButton.MinimumSize = new Size(110, 28);
            safeLandButton.Margin = new Padding(3);
            safeLandButton.Enabled = false;
            safeLandButton.Click += SafeLand_Click;
            btnFlow.Controls.Add(safeLandButton);

            // 3. Live Status
            var statusPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                Padding = new Padding(2, 4, 2, 4)
            };
            statusPanel.Controls.Add(stateLabel);
            statusPanel.Controls.Add(sensorLabel);
            statusPanel.Controls.Add(safetyLabel);

            // 4. Electronics & Sensor Diagnostics List
            diagnosticsList.Dock = DockStyle.Fill;
            diagnosticsList.View = View.Details;
            diagnosticsList.FullRowSelect = true;
            diagnosticsList.GridLines = true;
            diagnosticsList.Columns.Add("Component", 160);
            diagnosticsList.Columns.Add("Status / Issue", 200);
            diagnosticsList.Columns.Add("Recommended Fix / Alteration", 360);

            root.Controls.Add(paramGrid, 0, 0);
            root.Controls.Add(btnFlow, 0, 1);
            root.Controls.Add(statusPanel, 0, 2);
            root.Controls.Add(diagnosticsList, 0, 3);

            Controls.Add(root);
        }

        private void AddActionButton(FlowLayoutPanel parent, string text, EventHandler onClick)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(110, 28),
                Margin = new Padding(3)
            };
            btn.Click += onClick;
            parent.Controls.Add(btn);
        }

        public void ApplyActiveTheme()
        {
            BackColor = ThemeManager.BGColor;
            ForeColor = ThemeManager.TextColor;
            ThemeManager.ApplyThemeTo(this);
        }

        private void PopulateDiagnostics()
        {
            diagnosticsList.Items.Clear();
            var rows = new List<string[]>
            {
                new[] { "Hobbywing X8 + 2x 6S 30Ah", "CHECK: 12S nominal 45.6V; full-charge target 50.4V", "Verify exact 6S labels/chemistry, charger, PDB, ESC, wiring and connector ratings for 50.4V" },
                new[] { "4x DS5160 Tilt Servos", "CHECK: 6-8.4V; supplier stall current 4.1-6.5A each", "Verify actual travel, mechanical stops, servo supply capacity and synchronized failsafe before flight" },
                new[] { "6x MG995 Flap Servos", "CHECK: reference 4.8-7.2V; actual travel/current unverified", "Confirm aircraft control-surface layout and supply capacity; verify servo models and limits" },
                new[] { "Cube Orange+ carrier PWM", "CHECK: exact carrier output allocation is hardware-dependent", "Verify ESC, tilt and control-surface assignments, directions and failsafe values on the bench" },
                new[] { "ER8 (2.4G) + SIYI HM30", "CHECK: separate radio links; frequency separation and failsafe", "Confirm exact antennas and firmware; use receiver protocol/interface supported by the flight controller" },
                new[] { "Jetson Orin Nano 4GB", "CHECK: carrier-board supply and isolation are unverified", "Do not connect by assumption; confirm regulated carrier input, current and UART TELEM connection" },
                new[] { "Skydroid C20 + HM30", "CHECK: network revisions and IP plans are not confirmed", "Record actual addresses and set non-conflicting static LAN addresses" },
                new[] { "Here4 + ASPD + TF02 + SF45", "CHECK: exact carrier ports and revisions", "Confirm CAN/I2C/UART pinouts, logic levels, baud rates and mounts before integration" }
            };

            foreach (var r in rows)
            {
                var item = new ListViewItem(r[0]);
                item.SubItems.Add(r[1]);
                item.SubItems.Add(r[2]);
                diagnosticsList.Items.Add(item);
            }
        }

        private void TelemetryTimer_Tick(object sender, EventArgs e)
        {
            var cs = MainV2.comPort?.MAV?.cs;
            if (MainV2.comPort == null || MainV2.comPort.BaseStream == null || !MainV2.comPort.BaseStream.IsOpen || cs == null)
            {
                stateLabel.Text = "State: DISCONNECTED (Ready for SITL or Cube Orange+ link)";
                return;
            }

            stateLabel.Text = string.Format(CultureInfo.InvariantCulture,
                "State: {0} | {1} | Alt: {2:0.0}m | Climb: {3:0.0}m/s",
                cs.mode, cs.armed ? "ARMED" : "DISARMED", cs.alt, cs.climbrate);

            sensorLabel.Text = string.Format(CultureInfo.InvariantCulture,
                "Here4 GPS: {0} sats | ASPD-DLVR: {1:0.0}m/s | TF02 LiDAR: {2:0.0}m | Bat: {3:0.0}V ({4}%)",
                cs.satcount, cs.airspeed, cs.sonarrange, cs.battery_voltage, cs.battery_remaining);

            if (cs.climbrate < -4.5f && cs.alt > 2.0f && cs.alt < 25.0f)
                safetyLabel.Text = "ALERT: Rapid descent detected! Engage Motors Up (QLOITER) / Q_ASSIST!";
            else if (cs.battery_remaining > 0 && cs.battery_remaining < 25)
                safetyLabel.Text = "ALERT: Low battery! Recommend immediate QRTL!";
            else
                safetyLabel.Text = "Safety: Nominal | Q_ASSIST + BendyRuler Obstacle Avoidance Active";
        }

        private bool EnsureConnected()
        {
            if (MainV2.comPort != null && MainV2.comPort.BaseStream != null && MainV2.comPort.BaseStream.IsOpen)
                return true;

            MessageBox.Show(this, "Connect to Cube Orange+ or SITL first.", "GARUDA G5 Not Connected",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        private void LiveActionsCheck_CheckedChanged(object sender, EventArgs e)
        {
            armAndAutoButton.Enabled = liveActionsCheck.Checked;
            motorsUpButton.Enabled = liveActionsCheck.Checked;
            rtlButton.Enabled = liveActionsCheck.Checked;
            safeLandButton.Enabled = liveActionsCheck.Checked;

            safetyLabel.Text = liveActionsCheck.Checked
                ? "Safety: LIVE ACTIONS ENABLED - arm/mode commands require confirmation"
                : "Safety: Live actions disabled";
        }

        private bool ConfirmLiveAction(string action)
        {
            if (!liveActionsCheck.Checked)
            {
                MessageBox.Show(this, "Enable live vehicle actions before using flight or motor commands.", "Live Actions Disabled",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            return MessageBox.Show(this,
                $"Execute '{action}' on the currently connected vehicle?\n\nVerify the aircraft is secured and the approved operation area is clear.",
                "Confirm Live GARUDA G5 Action",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        public static bool TryValidateMissionInputs(string latitudeText, string longitudeText, decimal altitude,
            decimal cruiseSpeed, out string validationMessage)
        {
            validationMessage = null;

            if (!double.TryParse(latitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude) ||
                !IsValidLatitude(latitude))
            {
                validationMessage = "Latitude must be a finite coordinate from -90 to 90.";
                return false;
            }

            if (!double.TryParse(longitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude) ||
                !IsValidLongitude(longitude))
            {
                validationMessage = "Longitude must be a finite coordinate from -180 to 180.";
                return false;
            }

            if (altitude < 5 || altitude > 500)
            {
                validationMessage = "Cruise altitude must be between 5 and 500 metres.";
                return false;
            }

            if (cruiseSpeed < 5 || cruiseSpeed > 35)
            {
                validationMessage = "Cruise speed must be between 5 and 35 metres per second.";
                return false;
            }

            return true;
        }

        public static bool IsValidLatitude(double latitude)
        {
            return !double.IsNaN(latitude) && !double.IsInfinity(latitude) && latitude >= -90 && latitude <= 90;
        }

        public static bool IsValidLongitude(double longitude)
        {
            return !double.IsNaN(longitude) && !double.IsInfinity(longitude) && longitude >= -180 && longitude <= 180;
        }

        private void RunPreflight_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;

            var snapshot = ReadVehicleSnapshot();
            var engine = new GarudaPreflightEngine();
            var results = engine.Run(snapshot, new GarudaPreflightRequirements(), DateTime.UtcNow);

            diagnosticsList.Items.Clear();
            foreach (var result in results)
            {
                var item = new ListViewItem(result.CheckName);
                item.SubItems.Add(result.Status + ": " + result.ActualValue);
                item.SubItems.Add(result.ExpectedRequirement + " | " + result.Explanation + " | " +
                                   result.SuggestedAction);

                switch (result.Status)
                {
                    case GarudaCheckStatus.Pass:
                        item.BackColor = Color.FromArgb(210, 255, 210);
                        break;
                    case GarudaCheckStatus.Fail:
                        item.BackColor = Color.FromArgb(255, 210, 210);
                        break;
                    case GarudaCheckStatus.Warning:
                        item.BackColor = Color.FromArgb(255, 235, 180);
                        break;
                    default:
                        item.BackColor = Color.FromArgb(235, 235, 235);
                        break;
                }

                diagnosticsList.Items.Add(item);
            }
        }

        private void RunParameterAudit_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;

            var snapshot = ReadVehicleSnapshot();
            var audit = new GarudaParameterAudit().Audit(snapshot.Parameters, null);
            diagnosticsList.Items.Clear();

            foreach (var result in audit)
            {
                var currentValue = result.CurrentValue.HasValue
                    ? result.CurrentValue.Value.ToString("R", CultureInfo.InvariantCulture)
                    : "Unavailable";
                var item = new ListViewItem(result.Name);
                item.SubItems.Add(result.Status + ": " + currentValue);
                item.SubItems.Add(result.Message);

                if (!result.Available)
                    item.BackColor = Color.FromArgb(235, 235, 235);

                diagnosticsList.Items.Add(item);
            }
        }

        private void ExportParameterBackup_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;

            var parameters = new Dictionary<string, double>();
            foreach (var key in MainV2.comPort.MAV.param.Keys)
            {
                parameters[key] = (double)MainV2.comPort.MAV.param[key].Value;
            }

            try
            {
                var directory = System.IO.Path.Combine(
                    Settings.GetUserDataDirectory(),
                    "GARUDA_G5",
                    "ParameterBackups");
                var path = GarudaParameterAudit.ExportBackup(parameters, directory);
                MessageBox.Show(this, "Parameter backup saved to:\n" + path,
                    "GARUDA G5 Parameter Backup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Parameter backup failed: " + ex.Message,
                    "GARUDA G5 Parameter Backup",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private GarudaVehicleSnapshot ReadVehicleSnapshot()
        {
            var mav = MainV2.comPort?.MAV;
            var cs = mav?.cs;
            var now = DateTime.UtcNow;
            var snapshot = new GarudaVehicleSnapshot
            {
                TimestampUtc = mav != null && mav.lastvalidpacket != DateTime.MinValue
                    ? mav.lastvalidpacket
                    : DateTime.MinValue,
                Connected = MainV2.comPort != null &&
                            MainV2.comPort.BaseStream != null &&
                            MainV2.comPort.BaseStream.IsOpen &&
                            mav != null &&
                            cs != null,
                FirmwareName = cs != null ? cs.firmware.ToString() : "Unknown",
                VehicleType = mav != null ? mav.aptype.ToString() : "Unknown",
                ParametersAvailable = mav != null && mav.param != null && mav.param.Count > 0
            };

            if (snapshot.Connected)
            {
                snapshot.TelemetryFresh = snapshot.TimestampUtc != DateTime.MinValue &&
                                          now - snapshot.TimestampUtc <= TimeSpan.FromSeconds(3);
                snapshot.Armed = cs.armed;
                snapshot.FlightMode = cs.mode;
                snapshot.QuadPlaneSupported = cs.firmware == Firmwares.ArduPlane;
                snapshot.SatelliteCount = cs.satcount > 0 ? (int)cs.satcount : -1;
                snapshot.GpsHdop = cs.gpshdop;
                snapshot.GpsFixType = (int)cs.gpsstatus;
                snapshot.GpsPositionValid = cs.gpsstatus >= 3 && Math.Abs(cs.lat) > 0.00001 &&
                                            Math.Abs(cs.lng) > 0.00001;
                snapshot.BatteryVoltage = cs.battery_voltage;
                snapshot.BatteryRemainingPercent = cs.battery_remaining;
                snapshot.BatteryHealthAvailable = cs.battery_voltage > 0 ||
                                                  cs.battery_remaining >= 0;
                snapshot.AirspeedAvailable = !double.IsNaN(cs.airspeed);
                snapshot.AirspeedCalibrated = mav.param.ContainsKey("ARSPD_TYPE") &&
                                              mav.param["ARSPD_TYPE"].Value > 0;
                snapshot.RcConnected = !double.IsNaN(cs.rssi) && cs.rssi >= 0;
                snapshot.RcStatusAvailable = mav.param.ContainsKey("FS_THR_ENABLE");
                snapshot.RcFailsafe = cs.failsafe;
                snapshot.Tf02Available = false;
                snapshot.Tf02ReadingValid = false;
                snapshot.Sf45Available = false;
                snapshot.Sf45ReadingValid = false;
                snapshot.MissionAvailable = mav.wps.Count > 0;
                snapshot.MissionValid = false;
                snapshot.EkfStatusAvailable = cs.ekfstatus > 0;
                snapshot.EkfHealthy = cs.ekfstatus == 1;
                snapshot.FlightModesAvailable = true;
                snapshot.ParameterConfigurationValid = mav.param.ContainsKey("Q_ENABLE");

                snapshot.MotorsConfigured = false;
                snapshot.TiltConfigurationAvailable = false;
                snapshot.TiltConfigurationValid = false;
                snapshot.FlapConfigurationAvailable = false;
                snapshot.FlapConfigurationValid = false;

                foreach (var key in mav.param.Keys)
                {
                    snapshot.Parameters[key] = (double)mav.param[key].Value;
                }
            }

            return snapshot;
        }

        private async void UploadAutoMission_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;
            if (!ConfirmLiveAction("upload the VTOL mission"))
                return;

            if (!TryCreateMission(out var mission, out var validationMessage))
            {
                MessageBox.Show(this, validationMessage, "Mission Input Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var result = await ((IGarudaMissionOperations)this)
                    .UploadMissionAsync(mission, CancellationToken.None);
                stateLabel.Text = result.Message;
                if (!result.Success)
                    MessageBox.Show(this, result.Message, "Mission Upload Failed",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Mission upload failed: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void ArmAndAuto_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;
            if (!ConfirmLiveAction("upload the VTOL mission, ARM and switch to AUTO"))
                return;

            if (!TryCreateMission(out var mission, out var validationMessage))
            {
                MessageBox.Show(this, validationMessage, "Mission Input Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                var result = await startWorkflow.StartAsync(mission,
                    new GarudaPreflightRequirements(), true, CancellationToken.None);
                stateLabel.Text = "State: " + result.Message;
                if (!result.Success)
                    MessageBox.Show(this, result.Message, "GARUDA G5 Start Blocked",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Arm / AUTO Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool TryCreateMission(out IList<GarudaMissionItem> mission, out string validationMessage)
        {
            mission = null;
            if (!TryValidateMissionInputs(destLatInput.Text, destLngInput.Text, altInput.Value,
                    speedInput.Value, out validationMessage))
                return false;

            var mav = MainV2.comPort?.MAV;
            var cs = mav?.cs;
            if (cs == null || !IsValidLatitude(cs.lat) || !IsValidLongitude(cs.lng) ||
                Math.Abs(cs.lat) < 0.00001 || Math.Abs(cs.lng) < 0.00001)
            {
                validationMessage = "A valid connected-vehicle home position is not available.";
                return false;
            }

            double.TryParse(destLatInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var destinationLatitude);
            double.TryParse(destLngInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var destinationLongitude);
            var altitude = (float)altInput.Value;
            var speed = (float)speedInput.Value;
            var frame = (byte)MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT;

            mission = new List<GarudaMissionItem>
            {
                new GarudaMissionItem
                {
                    Sequence = 0,
                    Command = (ushort)MAVLink.MAV_CMD.WAYPOINT,
                    Frame = frame,
                    Latitude = cs.lat,
                    Longitude = cs.lng
                },
                new GarudaMissionItem
                {
                    Sequence = 1,
                    Command = (ushort)MAVLink.MAV_CMD.DO_CHANGE_SPEED,
                    Frame = frame,
                    Param2 = speed,
                    Param3 = -1
                },
                new GarudaMissionItem
                {
                    Sequence = 2,
                    Command = (ushort)MAVLink.MAV_CMD.VTOL_TAKEOFF,
                    Frame = frame,
                    Latitude = cs.lat,
                    Longitude = cs.lng,
                    Altitude = altitude
                },
                new GarudaMissionItem
                {
                    Sequence = 3,
                    Command = (ushort)MAVLink.MAV_CMD.WAYPOINT,
                    Frame = frame,
                    Latitude = destinationLatitude,
                    Longitude = destinationLongitude,
                    Altitude = altitude
                },
                new GarudaMissionItem
                {
                    Sequence = 4,
                    Command = (ushort)MAVLink.MAV_CMD.VTOL_LAND,
                    Frame = frame,
                    Latitude = destinationLatitude,
                    Longitude = destinationLongitude
                }
            };

            validationMessage = null;
            return true;
        }

        GarudaVehicleSnapshot IGarudaVehicleAccess.ReadSnapshot()
        {
            return ReadVehicleSnapshot();
        }

        async Task<GarudaCommandResult> IGarudaMissionOperations.UploadMissionAsync(
            IList<GarudaMissionItem> mission, CancellationToken cancellationToken)
        {
            if (mission == null)
                throw new ArgumentNullException(nameof(mission));
            if (mission.Count == 0 || mission.Count > ushort.MaxValue)
                return CommandFailure("Mission item count is invalid.");

            var link = GetConnectedMavlink();
            var sysid = link.MAV.sysid;
            var compid = link.MAV.compid;
            var useInt = (link.MAV.cs.capabilities &
                          (uint)MAVLink.MAV_PROTOCOL_CAPABILITY.MISSION_INT) != 0;

            cancellationToken.ThrowIfCancellationRequested();
            await link.setWPTotalAsync(sysid, compid, (ushort)mission.Count).ConfigureAwait(false);

            foreach (var item in mission)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var location = new Locationwp
                {
                    id = item.Command,
                    p1 = item.Param1,
                    p2 = item.Param2,
                    p3 = item.Param3,
                    p4 = item.Param4,
                    lat = item.Latitude,
                    lng = item.Longitude,
                    alt = item.Altitude
                };
                var result = await link.setWPAsync(sysid, compid, location, item.Sequence,
                    (MAVLink.MAV_FRAME)item.Frame, 0, 1, useInt).ConfigureAwait(false);
                if (result != MAVLink.MAV_MISSION_RESULT.MAV_MISSION_ACCEPTED)
                    return CommandFailure("Vehicle rejected mission item " + item.Sequence + ": " + result + ".");
            }

            return CommandSuccess("Mission uploaded.");
        }

        async Task<IList<GarudaMissionItem>> IGarudaMissionOperations.DownloadMissionAsync(
            CancellationToken cancellationToken)
        {
            var link = GetConnectedMavlink();
            var sysid = link.MAV.sysid;
            var compid = link.MAV.compid;
            cancellationToken.ThrowIfCancellationRequested();
            var count = await link.getWPCountAsync(sysid, compid).ConfigureAwait(false);
            var mission = new List<GarudaMissionItem>(count);

            for (ushort sequence = 0; sequence < count; sequence++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var location = await link.getWPAsync(sysid, compid, sequence).ConfigureAwait(false);
                mission.Add(new GarudaMissionItem
                {
                    Sequence = sequence,
                    Command = location.id,
                    Frame = location.frame,
                    Param1 = location.p1,
                    Param2 = location.p2,
                    Param3 = location.p3,
                    Param4 = location.p4,
                    Latitude = location.lat,
                    Longitude = location.lng,
                    Altitude = location.alt
                });
            }

            return mission;
        }

        async Task<GarudaCommandResult> IGarudaMissionOperations.ArmAsync(
            bool arm, CancellationToken cancellationToken)
        {
            var link = GetConnectedMavlink();
            cancellationToken.ThrowIfCancellationRequested();
            var accepted = await link.doARMAsync(link.MAV.sysid, link.MAV.compid, arm)
                .ConfigureAwait(false);
            if (!accepted)
                return CommandFailure(arm ? "Vehicle rejected the arming request." : "Vehicle rejected the disarming request.");

            var confirmed = await WaitForVehicleStateAsync(
                snapshot => snapshot.Armed == arm, cancellationToken).ConfigureAwait(false);
            return confirmed
                ? CommandSuccess(arm ? "Arming confirmed." : "Disarming confirmed.")
                : CommandFailure(arm ? "Vehicle did not confirm arming." : "Vehicle did not confirm disarming.");
        }

        async Task<GarudaCommandResult> IGarudaMissionOperations.SetModeAsync(
            string mode, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(mode))
                throw new ArgumentException("Flight mode is required.", nameof(mode));

            var link = GetConnectedMavlink();
            cancellationToken.ThrowIfCancellationRequested();
            link.setMode(mode);

            var confirmed = await WaitForVehicleStateAsync(
                snapshot => string.Equals(snapshot.FlightMode, mode, StringComparison.OrdinalIgnoreCase),
                cancellationToken).ConfigureAwait(false);
            return confirmed
                ? CommandSuccess(mode + " mode confirmed.")
                : CommandFailure("Vehicle did not confirm " + mode + " mode.");
        }

        private async Task<bool> WaitForVehicleStateAsync(
            Func<GarudaVehicleSnapshot, bool> condition, CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var snapshot = ReadVehicleSnapshot();
                if (snapshot.Connected && snapshot.TelemetryFresh && condition(snapshot))
                    return true;

                await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
            }

            return false;
        }

        private static MAVLinkInterface GetConnectedMavlink()
        {
            var link = MainV2.comPort;
            if (link == null || link.BaseStream == null || !link.BaseStream.IsOpen || link.MAV == null)
                throw new InvalidOperationException("Aircraft connection is unavailable.");
            return link;
        }

        private static GarudaCommandResult CommandSuccess(string message)
        {
            return new GarudaCommandResult { Success = true, Message = message };
        }

        private static GarudaCommandResult CommandFailure(string message)
        {
            return new GarudaCommandResult { Success = false, Message = message };
        }

        private void EmergencyMotorsUp_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;
            if (!ConfirmLiveAction("switch to QLOITER"))
                return;
            try
            {
                MainV2.comPort.setMode("QLOITER");
                stateLabel.Text = "State: EMERGENCY MOTORS UP (QLOITER Hover)";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "QLOITER Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Rtl_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;
            if (!ConfirmLiveAction("switch to QRTL"))
                return;
            try
            {
                MainV2.comPort.setMode("QRTL");
                stateLabel.Text = "State: QRTL Failsafe Active";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "QRTL Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SafeLand_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;
            if (!ConfirmLiveAction("switch to QLAND"))
                return;
            try
            {
                MainV2.comPort.setMode("QLAND");
                stateLabel.Text = "State: QLAND Safe Vertical Landing";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "QLAND Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                telemetryTimer.Stop();
                telemetryTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
#endif
