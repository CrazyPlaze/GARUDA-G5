using MissionPlanner.Controls;
using MissionPlanner.Utilities;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Color = System.Drawing.Color;

namespace MissionPlanner.GCSViews.ConfigurationView
{
    public partial class ConfigHWCompass2 : MyUserControl, IActivate, IDeactivate
    {
        private List<CompassDeviceInfo> list;

        private bool rebootrequired = false;

        private readonly Dictionary<byte, MAVLink.MAVLinkMessage> mprog =
            new Dictionary<byte, MAVLink.MAVLinkMessage>();
        private readonly Dictionary<byte, MAVLink.MAVLinkMessage> mrep =
            new Dictionary<byte, MAVLink.MAVLinkMessage>();

        private int packetsub1;
        private int packetsub2;
        private bool magCalibrationActive;
        private bool viewActive;
        private bool updatingPriority;

        public class CompassDeviceInfo : DeviceInfo
        {
            private string _orient;
            private bool _external;

            public CompassDeviceInfo(int index, string ParamName, uint id) : base(index, ParamName, id)
            {
                //set initial state
                var id1 = MainV2.comPort.MAV.param[new[] { "COMPASS_DEV_ID", "COMPASS1_DEV_ID"}];
                var id2 = MainV2.comPort.MAV.param[new[] { "COMPASS_DEV_ID2", "COMPASS2_DEV_ID"}];
                var id3 = MainV2.comPort.MAV.param[new[] { "COMPASS_DEV_ID3", "COMPASS3_DEV_ID"}];

                var idO1 = MainV2.comPort.MAV.param[new[] { "COMPASS_ORIENT", "COMPASS1_ORIENT"}];
                var idO2 = MainV2.comPort.MAV.param[new[] { "COMPASS_ORIENT2", "COMPASS2_ORIENT"}];
                var idO3 = MainV2.comPort.MAV.param[new[] { "COMPASS_ORIENT3", "COMPASS3_ORIENT"}];

                var idE1 = MainV2.comPort.MAV.param[new[] { "COMPASS_EXTERNAL", "COMPASS1_EXTERN"}];
                var idE2 = MainV2.comPort.MAV.param[new[] { "COMPASS_EXTERN2", "COMPASS2_EXTERN"}];
                var idE3 = MainV2.comPort.MAV.param[new[] { "COMPASS_EXTERN3", "COMPASS3_EXTERN"}];

                if (id1 != null && id1?.Value == id)
                {
                    _orient = idO1?.ToString();
                    _external = idE1?.Value > 0 ? true : false;
                }
                if (id2 != null && id2?.Value == id)
                {
                    _orient = idO2?.ToString();
                    _external = idE2?.Value > 0 ? true : false;
                }
                if (id3 != null && id3?.Value == id)
                {
                    _orient = idO3?.ToString();
                    _external = idE3?.Value > 0 ? true : false;
                }
            }

            public string Orient
            {
                get => _orient;
                set => _orient = value;
            }

            public bool External
            {
                get => _external;
                set => _external = value;
            }

            public bool Missing
            {
                get;
                set;
            }
        }

        public ConfigHWCompass2()
        {
            InitializeComponent();
        }

        public void Activate()
        {
            viewActive = true;
            // COMPASS_DEV_ID get a list of all connected devices
            list = MainV2.comPort.MAV.param.Where(a => a.Name.StartsWith("COMPASS") && a.Name.Contains("DEV_ID") && a.Value != 0)
                .Select((a, b) => new CompassDeviceInfo(b, a.Name, (uint) a.Value))
                .OrderBy((a) => a.ParamName).ToList();

            // COMPASS_PRIO get a list of all prios
            var prio = MainV2.comPort.MAV.param.Where(a => a.Name.StartsWith("COMPASS_PRIO") && a.Value != 0)
                .Select((a, b) => new CompassDeviceInfo(b, a.Name, (uint)a.Value))
                .OrderBy((a) => a.ParamName).ToList();

            var anymissing = false;
            // mark missing
            prio.ForEach(a =>
            {
                if (a.DevID == 0 || list.Any(b => b.DevID == a.DevID))
                    a.Missing = false;
                else
                {
                    a.Missing = true;
                    anymissing = true;
                }
            });

            //filter list removing prio dups from the list
            list = list.Where(a => !prio.Any(b => b.DevID == a.DevID)).ToList();

            // insert prios at the top
            list.InsertRange(0, prio);

            var bs = new BindingSource();
            bs.DataSource = list;
            myDataGridView1.DataSource = bs;

            mavlinkComboBoxfitness.setup(ParameterMetaDataRepository.GetParameterOptionsInt("COMPASS_CAL_FIT",
                MainV2.comPort.MAV.cs.firmware.ToString()), "COMPASS_CAL_FIT", MainV2.comPort.MAV.param);

            mavlinkCheckBoxUseCompass1.setup(1, 0, new[] { "COMPASS_USE", "COMPASS1_USE"}, MainV2.comPort.MAV.param);
            mavlinkCheckBoxUseCompass2.setup(1, 0, new[] { "COMPASS_USE2", "COMPASS2_USE"}, MainV2.comPort.MAV.param);
            mavlinkCheckBoxUseCompass3.setup(1, 0, new[] { "COMPASS_USE3", "COMPASS3_USE"}, MainV2.comPort.MAV.param);

            CHK_compass_learn.setup(1, 0, "COMPASS_LEARN", MainV2.comPort.MAV.param);

            {
                // set the default items
                var orient_param = MainV2.comPort.MAV.param[new[] { "COMPASS_ORIENT", "COMPASS1_ORIENT"}];
                var source = ParameterMetaDataRepository.GetParameterOptionsInt(orient_param.Name,
                        MainV2.comPort.MAV.cs.firmware.ToString())
                    .Select(a => new KeyValuePair<string, string>(a.Key.ToString(), a.Value)).ToList();
                Orientation.DataSource = source;
                Orientation.DisplayMember = "Value";
                Orientation.ValueMember = "Key";
            }

            if (anymissing)
            {
                CustomMessageBox.Show("Your compass configuration has changed, please review the missing compass", Strings.ERROR);
            }
        }

        public void Deactivate()
        {
            viewActive = false;
            StopMagCalibration();

            CheckReboot();
        }

        private bool CheckReboot()
        {
            if (!MainV2.comPort.BaseStream.IsOpen)
                return true;

            if (rebootrequired)
            {
                if (CustomMessageBox.Show("Reboot required, reboot now?", "Reboot",
                        CustomMessageBox.MessageBoxButtons.YesNo) == CustomMessageBox.DialogResult.Yes)
                {
                    try
                    {
                        if (MainV2.comPort.doReboot())
                        {
                            CustomMessageBox.Show("Reboot failed. please manually reboot the hardware.", Strings.ERROR);
                        }
                        rebootrequired = false;
                    }
                    catch
                    {
                        CustomMessageBox.Show(Strings.ErrorCommunicating, Strings.ERROR);
                    }

                    return true;
                }
            }

            return false;
        }

        private async void myDataGridView1_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {
            if (updatingPriority || e.RowIndex < 0)
                return;

            bool wasEnabled = myDataGridView1.Enabled;
            updatingPriority = true;
            myDataGridView1.Enabled = false;
            try
            {
                if (e.ColumnIndex == Up.Index && e.RowIndex != 0)
                {
                    var item = list[e.RowIndex];
                    list.Remove(item);
                    list.Insert(e.RowIndex - 1, item);

                    await UpdateFirst3();
                }

                if (e.ColumnIndex == Down.Index && e.RowIndex < (myDataGridView1.RowCount - 1))
                {
                    var item = list[e.RowIndex];
                    list.Remove(item);
                    list.Insert(e.RowIndex + 1, item);

                    await UpdateFirst3();
                }
            }
            catch (Exception ex)
            {
                this.LogError(ex);
                CustomMessageBox.Show(Strings.ErrorSettingParameter + "\n" + ex.Message, Strings.ERROR);
            }
            finally
            {
                updatingPriority = false;
                if (!IsDisposed && !Disposing)
                    myDataGridView1.Enabled = wasEnabled;
            }
        }

        private async Task UpdateFirst3()
        {
            if (myDataGridView1.Rows.Count >= 1)
            {
                list[0]._index = 0;
                bool p1 = await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent,
                    "COMPASS_PRIO1_ID",
                    int.Parse(myDataGridView1.Rows[0].Cells[devIDDataGridViewTextBoxColumn.Index].Value.ToString()));

                if (!p1)
                    CustomMessageBox.Show(Strings.ErrorSettingParameter, Strings.ERROR);
            }

            if (myDataGridView1.Rows.Count >= 2)
            {
                list[1]._index = 1;
                bool p2 = await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent,
                    "COMPASS_PRIO2_ID",
                    int.Parse(myDataGridView1.Rows[1].Cells[devIDDataGridViewTextBoxColumn.Index].Value.ToString()));

                if (!p2)
                    CustomMessageBox.Show(Strings.ErrorSettingParameter, Strings.ERROR);
            }
            else
            {
                // clear it
                await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent,
                    "COMPASS_PRIO2_ID",
                    0);
            }

            if (myDataGridView1.Rows.Count >= 3)
            {
                list[2]._index = 2;
                bool p3 = await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent,
                    "COMPASS_PRIO3_ID",
                    int.Parse(myDataGridView1.Rows[2].Cells[devIDDataGridViewTextBoxColumn.Index].Value.ToString()));

                if (!p3)
                    CustomMessageBox.Show(Strings.ErrorSettingParameter, Strings.ERROR);
            }
            else
            {
                //clear it
                await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent,
                    "COMPASS_PRIO3_ID",
                    0);
            }

            rebootrequired = true;

            myDataGridView1.Invalidate();
        }

        private async void BUT_OBmagcalstart_Click(object sender, EventArgs e)
        {
            if (rebootrequired && !CheckReboot())
            {
                return;
            }

            StopMagCalibration();
            lock (mprog)
                mprog.Clear();
            lock (mrep)
                mrep.Clear();
            horizontalProgressBar1.Value = 0;
            horizontalProgressBar2.Value = 0;
            horizontalProgressBar3.Value = 0;

            packetsub1 = MainV2.comPort.SubscribeToPacketType(MAVLink.MAVLINK_MSG_ID.MAG_CAL_PROGRESS, ReceviedPacket, MainV2.comPort.sysidcurrent, (byte)MainV2.comPort.compidcurrent);
            packetsub2 = MainV2.comPort.SubscribeToPacketType(MAVLink.MAVLINK_MSG_ID.MAG_CAL_REPORT, ReceviedPacket, MainV2.comPort.sysidcurrent, (byte)MainV2.comPort.compidcurrent);
            magCalibrationActive = true;

            try
            {
                bool started = await MainV2.comPort.doCommandAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent, MAVLink.MAV_CMD.DO_START_MAG_CAL, 0, 1, 1, 0, 0, 0, 0);
                if (!started)
                {
                    StopMagCalibration();
                    CustomMessageBox.Show("Failed to start MAG CAL, check the autopilot is still responding.",
                        Strings.ERROR);
                    return;
                }
            }
            catch (Exception ex)
            {
                StopMagCalibration();
                this.LogError(ex);
                CustomMessageBox.Show("Failed to start MAG CAL, check the autopilot is still responding.\n" + ex.ToString(), Strings.ERROR);
                return;
            }

            if (!viewActive || !magCalibrationActive || IsDisposed || Disposing)
            {
                try
                {
                    bool cancelled = await MainV2.comPort.doCommandAsync(MainV2.comPort.sysidcurrent,
                        (byte)MainV2.comPort.compidcurrent, MAVLink.MAV_CMD.DO_CANCEL_MAG_CAL, 0, 0, 1, 0, 0, 0, 0);
                    if (!cancelled)
                        this.LogError(new InvalidOperationException("Failed to cancel MAG CAL after leaving the compass page."));
                }
                catch (Exception ex)
                {
                    this.LogError(ex);
                }

                StopMagCalibration();
                return;
            }

            BUT_OBmagcalaccept.Enabled = true;
            BUT_OBmagcalcancel.Enabled = true;
            timer1.Start();
        }

        private bool ReceviedPacket(MAVLink.MAVLinkMessage packet)
        {
            if (System.Diagnostics.Debugger.IsAttached)
                MainV2.comPort.DebugPacket(packet, true);

            if (packet.msgid == (byte)MAVLink.MAVLINK_MSG_ID.MAG_CAL_PROGRESS)
            {
                lock (this.mprog)
                {
                    var progress = (MAVLink.mavlink_mag_cal_progress_t)packet.data;
                    this.mprog[progress.compass_id] = packet;
                }

                return true;
            }
            else if (packet.msgid == (byte)MAVLink.MAVLINK_MSG_ID.MAG_CAL_REPORT)
            {
                lock (this.mrep)
                {
                    var report = (MAVLink.mavlink_mag_cal_report_t)packet.data;
                    if (report.compass_id != 0 || report.ofs_x != 0)
                        this.mrep[report.compass_id] = packet;
                }

                return true;
            }

            return true;
        }

        private async void BUT_OBmagcalaccept_Click(object sender, EventArgs e)
        {
            try
            {
                bool accepted = await MainV2.comPort.doCommandAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent, MAVLink.MAV_CMD.DO_ACCEPT_MAG_CAL, 0, 0, 1, 0, 0, 0, 0);
                if (!accepted)
                    CustomMessageBox.Show(Strings.CommandFailed, Strings.ERROR);
            }
            catch (Exception ex)
            {
                CustomMessageBox.Show(ex.ToString(), Strings.ERROR, MessageBoxButtons.OK);
            }

            finally
            {
                StopMagCalibration();
            }
        }

        private async void BUT_OBmagcalcancel_Click(object sender, EventArgs e)
        {
            try
            {
                bool cancelled = await MainV2.comPort.doCommandAsync(MainV2.comPort.sysidcurrent,
                    (byte)MainV2.comPort.compidcurrent, MAVLink.MAV_CMD.DO_CANCEL_MAG_CAL, 0, 0, 1, 0, 0, 0, 0);
                if (!cancelled)
                    CustomMessageBox.Show(Strings.CommandFailed, Strings.ERROR);
            }
            catch (Exception ex)
            {
                CustomMessageBox.Show(ex.ToString(), Strings.ERROR, MessageBoxButtons.OK);
            }

            finally
            {
                StopMagCalibration();
            }
        }

        private void timer1_Tick(object sender, EventArgs e)
        {
            lbl_obmagresult.Clear();
            int compasscount = 0;
            int completecount = 0;
            Dictionary<byte, MAVLink.MAVLinkMessage> progress;
            lock (mprog)
            {
                progress = new Dictionary<byte, MAVLink.MAVLinkMessage>(mprog);
            }

            Dictionary<byte, MAVLink.MAVLinkMessage> reports;
            lock (mrep)
            {
                reports = new Dictionary<byte, MAVLink.MAVLinkMessage>(mrep);
            }

            string message = "";
            foreach (var item in progress)
            {
                var obj = (MAVLink.mavlink_mag_cal_progress_t)item.Value.data;
                if (item.Key == 0)
                    horizontalProgressBar1.Value = obj.completion_pct;
                if (item.Key == 1)
                    horizontalProgressBar2.Value = obj.completion_pct;
                if (item.Key == 2)
                    horizontalProgressBar3.Value = obj.completion_pct;

                message += "id:" + item.Key + " " + obj.completion_pct.ToString() + "% ";
                compasscount++;
            }
            lbl_obmagresult.AppendText(message + "\r\n");

            foreach (var item in reports.Values)
            {
                var obj = (MAVLink.mavlink_mag_cal_report_t)item.data;
                lbl_obmagresult.AppendText("id:" + obj.compass_id + " x:" + obj.ofs_x.ToString("0.0") + " y:" +
                                           obj.ofs_y.ToString("0.0") + " z:" +
                                           obj.ofs_z.ToString("0.0") + " fit:" + obj.fitness.ToString("0.0") + " " +
                                           (MAVLink.MAG_CAL_STATUS)obj.cal_status + "\n");

                if (obj.compass_id == 0)
                {
                    horizontalProgressBar1.Value = 100;
                    pictureBox1.BackColor = Color.Green;
                }
                if (obj.compass_id == 1)
                {
                    horizontalProgressBar2.Value = 100;
                    pictureBox2.BackColor = Color.Green;
                }
                if (obj.compass_id == 2)
                {
                    horizontalProgressBar3.Value = 100;
                    pictureBox3.BackColor = Color.Green;
                }

                if (obj.autosaved == 1)
                {
                    completecount++;
                    timer1.Interval = 1000;
                }
            }

            if (compasscount == completecount && compasscount != 0)
            {
                BUT_OBmagcalcancel.Enabled = false;
                BUT_OBmagcalaccept.Enabled = false;
                StopMagCalibration();
                CustomMessageBox.Show("Please reboot the autopilot");
            }
        }

        private void StopMagCalibration()
        {
            timer1.Stop();
            if (!magCalibrationActive)
                return;

            MainV2.comPort.UnSubscribeToPacketType(packetsub1);
            MainV2.comPort.UnSubscribeToPacketType(packetsub2);
            magCalibrationActive = false;
        }

        private void myDataGridView1_RowPostPaint(object sender, DataGridViewRowPostPaintEventArgs e)
        {
            if (myDataGridView1.Rows[e.RowIndex].Cells[Priority.Index].Value?.ToString() != (e.RowIndex + 1).ToString())
            {
                myDataGridView1.Rows[e.RowIndex].Cells[Priority.Index].Value = (e.RowIndex + 1).ToString();


            }
        }

        private void but_largemagcal_Click(object sender, EventArgs e)
        {
            double value = 0;
            if (InputBox.Show("MagCal Yaw", "Enter current heading in degrees\nNOTE: gps lock is required. Heading is true, not magnetic", ref value) == DialogResult.OK)
            {
                try
                {
                    if (MainV2.comPort.doCommand(MainV2.comPort.MAV.sysid, MainV2.comPort.MAV.compid,
                        MAVLink.MAV_CMD.FIXED_MAG_CAL_YAW, (float) value, 0, 0, 0, 0, 0, 0))
                    {
                        CustomMessageBox.Show(Strings.Completed, Strings.Completed);
                    }
                    else
                    {
                        CustomMessageBox.Show(Strings.CommandFailed, Strings.ERROR);
                    }
                }
                catch (Exception)
                {
                    CustomMessageBox.Show(Strings.CommandFailed, Strings.ERROR);
                }
            }
        }

        private void but_reboot_Click(object sender, EventArgs e)
        {
            if (CustomMessageBox.Show("Reboot?") == CustomMessageBox.DialogResult.OK)
            {
                MainV2.comPort.doReboot(false, true);
                rebootrequired = false;
            }
        }

        private void myDataGridView1_DataError(object sender, DataGridViewDataErrorEventArgs e)
        {
            e.Cancel = true;
        }

        private void compassDeviceInfoBindingSource_CurrentChanged(object sender, EventArgs e)
        {

        }

        private async void but_missing_ClickAsync(object sender, EventArgs e)
        {
            if (updatingPriority)
                return;

            bool wasEnabled = myDataGridView1.Enabled;
            updatingPriority = true;
            myDataGridView1.Enabled = false;
            try
            {
                for (int index = myDataGridView1.Rows.Count - 1; index >= 0; index--)
                {
                    if (Equals(myDataGridView1.Rows[index].Cells[Missing.Index].Value, true))
                        myDataGridView1.Rows.RemoveAt(index);
                }

                await UpdateFirst3();
            }
            catch (Exception ex)
            {
                this.LogError(ex);
                CustomMessageBox.Show(Strings.ErrorSettingParameter + "\n" + ex.Message, Strings.ERROR);
            }
            finally
            {
                updatingPriority = false;
                if (!IsDisposed && !Disposing)
                    myDataGridView1.Enabled = wasEnabled;
            }
        }
    }
}
