#if !LIB
using MissionPlanner.Utilities;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace MissionPlanner.Controls
{
    /// <summary>
    /// GARUDA G5 Autonomous VTOL control, sensor monitor, and electronics compatibility diagnostics.
    /// </summary>
    public class GarudaVtolControl : UserControl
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

        public GarudaVtolControl()
        {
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

            AddActionButton(btnFlow, "Upload Auto VTOL Mission", UploadAutoMission_Click);
            AddActionButton(btnFlow, "Arm & Start AUTO", ArmAndAuto_Click);
            AddActionButton(btnFlow, "Motors Up / Hover (QLOITER)", EmergencyMotorsUp_Click);
            AddActionButton(btnFlow, "RTL Failsafe (QRTL)", Rtl_Click);
            AddActionButton(btnFlow, "Safe Land (QLAND)", SafeLand_Click);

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
                new[] { "Hobbywing X8 + 2x 6S 30Ah", "WARN: X8 needs 12S for full thrust", "Wire 2x 6S in SERIES (12S) & verify MK2 PDB >= 52V rating" },
                new[] { "6x MG995 Flap Servos", "ISSUE: Analog 4.8-7.2V, gear slop", "Use external 20A 6V UBEC; upgrade to digital metal-gear HV servos" },
                new[] { "Cube Orange+ 14 PWM", "WARN: 4 ESC + 4 Tilt + 6 Flap = 14/14", "Separate ESC (DShot) & analog servo timer groups; Y-cable flaps if spare needed" },
                new[] { "ER8 (2.4G) + SIYI HM30", "WARN: 2.4GHz RF interference risk", "Lock HM30 to 5.8GHz; wire ER8 via CRSF UART to RCIN (not PWM)" },
                new[] { "Jetson Orin Nano 4GB", "CHECK: Needs 12V-19V DC-DC (>=4A)", "Do NOT power from 5V rail; connect UART TELEM2 @ 921600 baud" },
                new[] { "Skydroid C20 + HM30", "WARN: Both default 192.168.144.x", "Set static IPs: HM30 Air .11, Ground .12, C20 .108" },
                new[] { "Here4 + ASPD + TF02 + SF45", "BUS: CAN1 / I2C1 / SERIAL4 / Jetson", "Here4->CAN1, ASPD-DLVR->I2C1, TF02->SERIAL4, SF45/B->Jetson/SERIAL3" }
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

        private void UploadAutoMission_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;

            if (!double.TryParse(destLatInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var dLat) ||
                !double.TryParse(destLngInput.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var dLng))
            {
                MessageBox.Show(this, "Invalid destination coordinates.", "Input Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                float alt = (float)altInput.Value;
                float spd = (float)speedInput.Value;
                var cs = MainV2.comPort.MAV.cs;
                double homeLat = Math.Abs(cs.lat) > 0.001 ? cs.lat : 13.03297;
                double homeLng = Math.Abs(cs.lng) > 0.001 ? cs.lng : 77.59218;

                var cmds = new List<Locationwp>
                {
                    new Locationwp { id = (ushort)MAVLink.MAV_CMD.DO_CHANGE_SPEED, p1 = 0, p2 = spd, p3 = -1 },
                    new Locationwp { id = (ushort)MAVLink.MAV_CMD.VTOL_TAKEOFF, lat = homeLat, lng = homeLng, alt = alt },
                    new Locationwp { id = (ushort)MAVLink.MAV_CMD.WAYPOINT, lat = dLat, lng = dLng, alt = alt },
                    new Locationwp { id = (ushort)MAVLink.MAV_CMD.VTOL_LAND, lat = dLat, lng = dLng, alt = 0 }
                };

                var total = (ushort)(cmds.Count + 1);
                MainV2.comPort.setWPTotal(total);
                MainV2.comPort.setWP(new Locationwp { id = (ushort)MAVLink.MAV_CMD.WAYPOINT, lat = homeLat, lng = homeLng, alt = 0 },
                    0, MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, 0);

                for (int i = 0; i < cmds.Count; i++)
                {
                    MainV2.comPort.setWP(cmds[i], (ushort)(i + 1), MAVLink.MAV_FRAME.GLOBAL_RELATIVE_ALT, 0);
                }

                stateLabel.Text = $"State: Uploaded VTOL mission to ({dLat:0.00000}, {dLng:0.00000}) @ {alt}m";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"Mission upload failed: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ArmAndAuto_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
                return;
            try
            {
                MainV2.comPort.setMode("AUTO");
                MainV2.comPort.doARM(true);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Arm / AUTO Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void EmergencyMotorsUp_Click(object sender, EventArgs e)
        {
            if (!EnsureConnected())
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
