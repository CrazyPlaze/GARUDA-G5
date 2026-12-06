#if !LIB
extern alias Drawing;
using MPBitmap = Drawing::System.Drawing.Bitmap;
using MissionPlanner.Controls;
using MissionPlanner.Properties;
using MissionPlanner.Utilities;
using SkiaSharp;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Windows.Forms;

namespace MissionPlanner.Controls
{
    /// <summary>
    /// Reusable themed camera viewer with gimbal controls, snapshot/recording, and live telemetry overlay.
    /// </summary>
    public class CameraModuleControl : UserControl
    {
        private readonly ComboBox cameraSelector = new ComboBox();
        private readonly TextBox pipelineInput = new TextBox();
        private readonly Button connectButton = new Button();
        private readonly Button stopButton = new Button();
        private readonly CheckBox overlayCheckBox = new CheckBox();
        private readonly Label cameraDetailsLabel = new Label();
        private readonly Label statusLabel = new Label();
        private readonly PictureBox videoSurface = new PictureBox();
        private readonly Panel gimbalPanel = new Panel();
        private readonly GStreamer stream = new GStreamer();
        private readonly Timer overlayTimer = new Timer();

        private bool loadingProfile;
        private bool isRecording;
        private double gimbalPitchDeg = 0;
        private double gimbalYawDeg = 0;
        private double zoomLevel = 1.0;

        public CameraModuleControl()
        {
            BuildLayout();
            ApplyActiveTheme();
            stream.OnNewImage += Stream_OnNewImage;
            cameraSelector.SelectedIndex = 1; // Default to Skydroid C20 (in GARUDA G5 BOM)
            LoadSelectedProfile();

            overlayTimer.Interval = 150;
            overlayTimer.Tick += (s, e) =>
            {
                if (overlayCheckBox.Checked && Visible)
                    videoSurface.Invalidate();
            };
            overlayTimer.Start();
        }

        private void BuildLayout()
        {
            Dock = DockStyle.Fill;

            var toolbar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 5,
                Padding = new Padding(6)
            };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 75));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));

            var cameraLabel = new Label
            {
                Text = "Camera",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(3, 7, 3, 3)
            };

            cameraSelector.Dock = DockStyle.Fill;
            cameraSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            cameraSelector.Items.AddRange(new object[]
            {
                "Skydroid C12 (Thermal + 2K HD)",
                "Skydroid C20 (22x Zoom 3-Axis)",
                "SIYI R1M / HM30 Air Unit"
            });
            cameraSelector.SelectedIndexChanged += CameraSelector_SelectedIndexChanged;

            connectButton.Text = "Connect";
            connectButton.Dock = DockStyle.Fill;
            connectButton.Click += ConnectButton_Click;

            stopButton.Text = "Stop";
            stopButton.Dock = DockStyle.Fill;
            stopButton.Enabled = false;
            stopButton.Click += StopButton_Click;

            overlayCheckBox.Text = "HUD Overlay";
            overlayCheckBox.Checked = true;
            overlayCheckBox.AutoSize = true;
            overlayCheckBox.Anchor = AnchorStyles.Left;
            overlayCheckBox.CheckedChanged += (s, e) => videoSurface.Invalidate();

            toolbar.Controls.Add(cameraLabel, 0, 0);
            toolbar.Controls.Add(cameraSelector, 1, 0);
            toolbar.Controls.Add(connectButton, 2, 0);
            toolbar.Controls.Add(stopButton, 3, 0);
            toolbar.Controls.Add(overlayCheckBox, 4, 0);

            cameraDetailsLabel.Dock = DockStyle.Top;
            cameraDetailsLabel.AutoSize = true;
            cameraDetailsLabel.Padding = new Padding(8, 2, 8, 2);

            var pipelineLabel = new Label
            {
                Text = "RTSP URI or GStreamer pipeline (must include appsink name=outsink):",
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(8, 2, 8, 2)
            };

            pipelineInput.Dock = DockStyle.Top;
            pipelineInput.Multiline = true;
            pipelineInput.ScrollBars = ScrollBars.Horizontal;
            pipelineInput.Height = 42;
            pipelineInput.Margin = new Padding(8, 0, 8, 4);
            pipelineInput.TextChanged += PipelineInput_TextChanged;

            BuildGimbalPanel();

            statusLabel.Text = "Ready. Select camera & click Connect (GStreamer required for RTSP).";
            statusLabel.Dock = DockStyle.Bottom;
            statusLabel.AutoSize = true;
            statusLabel.Padding = new Padding(8, 4, 8, 4);

            videoSurface.Dock = DockStyle.Fill;
            videoSurface.BackColor = Color.Black;
            videoSurface.SizeMode = PictureBoxSizeMode.Zoom;
            videoSurface.Image = Resources.no_video;
            videoSurface.Paint += VideoSurface_Paint;

            Controls.Add(videoSurface);
            Controls.Add(gimbalPanel);
            Controls.Add(statusLabel);
            Controls.Add(pipelineInput);
            Controls.Add(pipelineLabel);
            Controls.Add(cameraDetailsLabel);
            Controls.Add(toolbar);
        }

        private void BuildGimbalPanel()
        {
            gimbalPanel.Dock = DockStyle.Bottom;
            gimbalPanel.Height = 42;
            gimbalPanel.Padding = new Padding(6, 4, 6, 4);

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoSize = false
            };

            AddGimbalButton(flow, "Tilt +", () => AdjustGimbal(10, 0));
            AddGimbalButton(flow, "Tilt -", () => AdjustGimbal(-10, 0));
            AddGimbalButton(flow, "Pan -", () => AdjustGimbal(0, -15));
            AddGimbalButton(flow, "Pan +", () => AdjustGimbal(0, 15));
            AddGimbalButton(flow, "Center", () => SetGimbal(0, 0));
            AddGimbalButton(flow, "Down -90°", () => SetGimbal(-90, 0));
            AddGimbalButton(flow, "Zoom +", () => AdjustZoom(1.0));
            AddGimbalButton(flow, "Zoom -", () => AdjustZoom(-1.0));
            AddGimbalButton(flow, "Snapshot", TakeSnapshot);
            var recBtn = AddGimbalButton(flow, "Rec", null);
            recBtn.Click += (s, e) => ToggleRecord(recBtn);

            gimbalPanel.Controls.Add(flow);
        }

        private Button AddGimbalButton(FlowLayoutPanel parent, string text, Action onClick)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(56, 28),
                Margin = new Padding(2)
            };
            if (onClick != null)
                btn.Click += (s, e) => onClick();
            parent.Controls.Add(btn);
            return btn;
        }

        public void ApplyActiveTheme()
        {
            BackColor = ThemeManager.BGColor;
            ForeColor = ThemeManager.TextColor;
            ThemeManager.ApplyThemeTo(this);
            videoSurface.BackColor = Color.Black;
        }

        private void AdjustGimbal(double dPitch, double dYaw)
        {
            SetGimbal(
                Math.Max(-90, Math.Min(30, gimbalPitchDeg + dPitch)),
                Math.Max(-180, Math.Min(180, gimbalYawDeg + dYaw))
            );
        }

        private void SetGimbal(double pitchDeg, double yawDeg)
        {
            gimbalPitchDeg = pitchDeg;
            gimbalYawDeg = yawDeg;

            try
            {
                if (MainV2.comPort != null && MainV2.comPort.BaseStream != null && MainV2.comPort.BaseStream.IsOpen)
                {
                    MainV2.comPort.doCommand(
                        (byte)MainV2.comPort.MAV.sysid,
                        (byte)MainV2.comPort.MAV.compid,
                        MAVLink.MAV_CMD.DO_MOUNT_CONTROL,
                        (float)gimbalPitchDeg,
                        0f,
                        (float)gimbalYawDeg,
                        0f, 0f, 0f,
                        (float)MAVLink.MAV_MOUNT_MODE.MAVLINK_TARGETING,
                        false);
                }
            }
            catch
            {
            }

            SendDirectGimbalPacket();
            statusLabel.Text = $"Gimbal -> Pitch: {gimbalPitchDeg:0}° | Yaw: {gimbalYawDeg:0}°";
            videoSurface.Invalidate();
        }

        private void AdjustZoom(double delta)
        {
            zoomLevel = Math.Max(1.0, Math.Min(22.0, zoomLevel + delta));
            try
            {
                if (MainV2.comPort != null && MainV2.comPort.BaseStream != null && MainV2.comPort.BaseStream.IsOpen)
                {
                    MainV2.comPort.doCommand(
                        (byte)MainV2.comPort.MAV.sysid,
                        (byte)MainV2.comPort.MAV.compid,
                        MAVLink.MAV_CMD.SET_CAMERA_ZOOM,
                        0f,
                        (float)zoomLevel,
                        0f, 0f, 0f, 0f, 0f, false);
                }
            }
            catch
            {
            }
            statusLabel.Text = $"Camera Zoom -> {zoomLevel:0.0}x";
            videoSurface.Invalidate();
        }

        private void SendDirectGimbalPacket()
        {
            // Best-effort UDP command for SIYI R1M/HM30 (port 37260) or Skydroid C20/C12 (port 5000)
            try
            {
                if (cameraSelector.SelectedIndex == 2)
                {
                    // SIYI SDK center / attitude packet placeholder over UDP 192.168.144.25:37260
                    using (var udp = new UdpClient())
                    {
                        byte[] siyiCenter = { 0x55, 0x66, 0x01, 0x01, 0x00, 0x00, 0x00, 0x08, 0x01, 0xD1, 0x12 };
                        if (Math.Abs(gimbalPitchDeg) < 0.1 && Math.Abs(gimbalYawDeg) < 0.1)
                            udp.Send(siyiCenter, siyiCenter.Length, "192.168.144.25", 37260);
                    }
                }
            }
            catch
            {
            }
        }

        private void TakeSnapshot()
        {
            try
            {
                if (videoSurface.Image == null)
                    return;
                var dir = Path.Combine(Settings.GetUserDataDirectory(), "snapshots");
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, $"garuda_cam_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                videoSurface.Image.Save(file, ImageFormat.Png);
                statusLabel.Text = $"Snapshot saved: {file}";
            }
            catch (Exception ex)
            {
                statusLabel.Text = $"Snapshot failed: {ex.Message}";
            }
        }

        private void ToggleRecord(Button recBtn)
        {
            isRecording = !isRecording;
            recBtn.Text = isRecording ? "Rec [ON]" : "Rec";
            try
            {
                if (MainV2.comPort != null && MainV2.comPort.BaseStream != null && MainV2.comPort.BaseStream.IsOpen)
                {
                    MainV2.comPort.doCommand(
                        (byte)MainV2.comPort.MAV.sysid,
                        (byte)MainV2.comPort.MAV.compid,
                        isRecording ? MAVLink.MAV_CMD.VIDEO_START_CAPTURE : MAVLink.MAV_CMD.VIDEO_STOP_CAPTURE,
                        0f, 0f, 0f, 0f, 0f, 0f, 0f, false);
                }
            }
            catch
            {
            }
            statusLabel.Text = isRecording ? "Camera recording started." : "Camera recording stopped.";
        }

        private void VideoSurface_Paint(object sender, PaintEventArgs e)
        {
            if (!overlayCheckBox.Checked)
                return;

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var w = videoSurface.ClientSize.Width;
            var h = videoSurface.ClientSize.Height;
            if (w < 80 || h < 80)
                return;

            var cs = MainV2.comPort?.MAV?.cs;
            var mode = cs?.mode ?? "DISCONNECTED";
            var armed = (cs != null && cs.armed) ? "ARMED" : "DISARMED";
            var alt = cs?.alt ?? 0f;
            var aspd = cs?.airspeed ?? 0f;
            var gspd = cs?.groundspeed ?? 0f;
            var hdg = cs?.yaw ?? 0f;
            var batV = cs?.battery_voltage ?? 0f;
            var batPct = cs?.battery_remaining ?? 0;
            var sats = cs?.satcount ?? 0;
            var lidar = cs?.sonarrange ?? 0f;
            var lat = cs?.lat ?? 13.03297;
            var lng = cs?.lng ?? 77.59218;

            using (var bgBrush = new SolidBrush(Color.FromArgb(145, 10, 14, 20)))
            using (var textBrush = new SolidBrush(Color.FromArgb(240, 110, 255, 160)))
            using (var warnBrush = new SolidBrush(Color.FromArgb(240, 255, 195, 60)))
            using (var crossPen = new Pen(Color.FromArgb(170, 110, 255, 160), 1.5f))
            using (var font = new Font("Consolas", 9f, FontStyle.Bold))
            {
                // Top banner
                g.FillRectangle(bgBrush, 6, 6, w - 12, 24);
                g.DrawString($"GARUDA G5 | {mode} | {armed}", font, textBrush, 12, 10);
                var topRight = $"BAT {batV:0.0}V ({batPct}%) | SAT {sats} | ZOOM {zoomLevel:0.0}x";
                var trSize = g.MeasureString(topRight, font);
                g.DrawString(topRight, font, batPct > 0 && batPct < 25 ? warnBrush : textBrush, w - trSize.Width - 12, 10);

                // Bottom banner
                g.FillRectangle(bgBrush, 6, h - 42, w - 12, 36);
                g.DrawString(
                    string.Format(CultureInfo.InvariantCulture,
                        "ALT {0:0.0}m | ASPD {1:0.0}m/s | GSPD {2:0.0}m/s | HDG {3:000}°",
                        alt, aspd, gspd, hdg),
                    font, textBrush, 12, h - 39);
                g.DrawString(
                    string.Format(CultureInfo.InvariantCulture,
                        "TF02 {0:0.0}m | GIMBAL P:{1:0}° Y:{2:0}° | {3:0.00000}, {4:0.00000}",
                        lidar, gimbalPitchDeg, gimbalYawDeg, lat, lng),
                    font, textBrush, 12, h - 22);

                // Center crosshair
                int cx = w / 2;
                int cy = h / 2;
                g.DrawLine(crossPen, cx - 14, cy, cx - 4, cy);
                g.DrawLine(crossPen, cx + 4, cy, cx + 14, cy);
                g.DrawLine(crossPen, cx, cy - 14, cx, cy - 4);
                g.DrawLine(crossPen, cx, cy + 4, cx, cy + 14);
            }
        }

        private void CameraSelector_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (loadingProfile)
                return;

            SaveSelectedProfile();
            StopStream();
            LoadSelectedProfile();
        }

        private void PipelineInput_TextChanged(object sender, EventArgs e)
        {
            if (!loadingProfile)
                SaveSelectedProfile();
        }

        private void LoadSelectedProfile()
        {
            loadingProfile = true;
            var saved = Settings.Instance[GetSettingsKey(), ""];
            if (string.IsNullOrWhiteSpace(saved))
                saved = GetDefaultUri();
            pipelineInput.Text = saved;
            loadingProfile = false;

            switch (cameraSelector.SelectedIndex)
            {
                case 0:
                    cameraDetailsLabel.Text = "Skydroid C12: Thermal + 2K HD 3-axis gimbal (LAN RTSP).";
                    break;
                case 1:
                    cameraDetailsLabel.Text = "Skydroid C20: 22x optical zoom 3-axis gimbal (GARUDA G5 primary payload).";
                    break;
                default:
                    cameraDetailsLabel.Text = "SIYI R1M / HM30: Ethernet 1080p/30 stream via SIYI HM30 air unit.";
                    break;
            }
        }

        private string GetDefaultUri()
        {
            switch (cameraSelector.SelectedIndex)
            {
                case 0:
                    return "rtsp://192.168.144.108:554/main";
                case 1:
                    return "rtsp://192.168.144.108:554/stream=0";
                default:
                    return "rtsp://192.168.144.25:8554/main.264";
            }
        }

        private void SaveSelectedProfile()
        {
            if (cameraSelector.SelectedIndex >= 0)
                Settings.Instance[GetSettingsKey()] = pipelineInput.Text;
        }

        private string GetSettingsKey()
        {
            switch (cameraSelector.SelectedIndex)
            {
                case 0:
                    return "camera_pipeline_skydroid_c12";
                case 1:
                    return "camera_pipeline_skydroid_c20";
                default:
                    return "camera_pipeline_siyi_r1m";
            }
        }

        private void ConnectButton_Click(object sender, EventArgs e)
        {
            var pipeline = BuildPipeline(pipelineInput.Text.Trim());
            if (string.IsNullOrWhiteSpace(pipeline))
            {
                MessageBox.Show(this,
                    "Enter an RTSP URI or a GStreamer pipeline containing appsink name=outsink.",
                    "Camera stream required", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            GStreamer.GstLaunch = GStreamer.LookForGstreamer();
            if (!GStreamer.GstLaunchExists)
            {
                GStreamerUI.DownloadGStreamer();
                if (!GStreamer.GstLaunchExists)
                {
                    statusLabel.Text = "GStreamer is unavailable. Install it to view live RTSP streams.";
                    return;
                }
            }

            StopStream();
            SaveSelectedProfile();
            statusLabel.Text = "Connecting...";
            connectButton.Enabled = false;
            stopButton.Enabled = true;
            stream.Start(pipeline);
        }

        private static string BuildPipeline(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return null;

            if (source.IndexOf("appsink", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return source.IndexOf("name=outsink", StringComparison.OrdinalIgnoreCase) >= 0
                    ? source
                    : null;
            }

            if (Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
                (uri.Scheme == "rtsp" || uri.Scheme == "rtsps"))
            {
                var escapedUri = source.Replace("\\", "\\\\").Replace("\"", "\\\"");
                return "rtspsrc location=\"" + escapedUri +
                       "\" latency=100 protocols=tcp ! decodebin ! videoconvert ! " +
                       "video/x-raw,format=BGRx ! appsink name=outsink";
            }

            return null;
        }

        private void Stream_OnNewImage(object sender, MPBitmap image)
        {
            Bitmap frame = null;
            if (image != null)
            {
                using (var source = new Bitmap(image.Width, image.Height, 4 * image.Width,
                           PixelFormat.Format32bppPArgb,
                           image.LockBits(Rectangle.Empty, null, SKColorType.Bgra8888).Scan0))
                {
                    frame = new Bitmap(source);
                }
            }
            if (IsDisposed || !IsHandleCreated)
            {
                frame?.Dispose();
                return;
            }

            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed)
                    {
                        frame?.Dispose();
                        return;
                    }

                    var previousImage = videoSurface.Image;
                    videoSurface.Image = frame ?? Resources.no_video;
                    if (previousImage != null && !ReferenceEquals(previousImage, Resources.no_video))
                        previousImage.Dispose();

                    statusLabel.Text = frame == null ? "Stream stopped." : "Video connected.";
                    if (frame == null)
                    {
                        connectButton.Enabled = true;
                        stopButton.Enabled = false;
                    }
                });
            }
            catch (InvalidOperationException)
            {
                frame?.Dispose();
            }
        }

        private void StopButton_Click(object sender, EventArgs e)
        {
            StopStream();
        }

        public void StopStream()
        {
            stream.Stop();
            connectButton.Enabled = true;
            stopButton.Enabled = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                overlayTimer.Stop();
                overlayTimer.Dispose();
                stream.OnNewImage -= Stream_OnNewImage;
                stream.Stop();
                if (videoSurface.Image != null && !ReferenceEquals(videoSurface.Image, Resources.no_video))
                    videoSurface.Image.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
#endif
