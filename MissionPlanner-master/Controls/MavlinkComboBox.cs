using MissionPlanner.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

namespace MissionPlanner.Controls
{
    public class MavlinkComboBox : ComboBox
    {
        public new event EventHandler SelectedIndexChanged;

        [System.ComponentModel.Browsable(true)]
        public string ParamName { get; set; }


        Control _control;
        Type _source;
        List<KeyValuePair<int, string>> _source2;
        string paramname2 = "";

        public Control SubControl
        {
            get { return _control; }
            set { _control = value; }
        }

        [System.ComponentModel.Browsable(true)]
        public event EventHandler ValueUpdated;

        public MavlinkComboBox()
        {
            this.Enabled = false;
            this.DropDownStyle = ComboBoxStyle.DropDownList;
        }

        public void setup(string[] paramnames, MAVLink.MAVLinkParamList paramlist)
        {
            base.SelectedIndexChanged -= MavlinkComboBox_SelectedIndexChanged;

            var paramname = paramnames.FirstOrDefault(a => paramlist.ContainsKey(a));

            if (paramname != null)
            {
                var source = ParameterMetaDataRepository.GetParameterOptionsInt(paramname, MainV2.comPort.MAV.cs.firmware.ToString());

                _source2 = source;

                this.DisplayMember = "Value";
                this.ValueMember = "Key";
                this.DataSource = source;

                this.ParamName = paramname;
                this.Name = paramname;

                this.Enabled = true;
                this.Visible = true;

                enableControl(true);

                var item = paramlist[paramname];

                this.SelectedValue = (int)paramlist[paramname].Value;
            }
            else
            {

            }

            base.SelectedIndexChanged += new EventHandler(MavlinkComboBox_SelectedIndexChanged);
        }

        public void setup(List<KeyValuePair<int, string>> source, string paramname, MAVLink.MAVLinkParamList paramlist)
        {
            base.SelectedIndexChanged -= MavlinkComboBox_SelectedIndexChanged;

            _source2 = source;

            this.DisplayMember = "Value";
            this.ValueMember = "Key";
            this.DataSource = source;

            this.ParamName = paramname;
            this.Name = paramname;

            if (paramlist.ContainsKey(paramname))
            {
                this.Enabled = true;
                this.Visible = true;

                enableControl(true);

                var item = paramlist[paramname];

                this.SelectedValue = (int)paramlist[paramname].Value;
            }

            base.SelectedIndexChanged += new EventHandler(MavlinkComboBox_SelectedIndexChanged);
        }


        public void setup(Type source, string paramname, MAVLink.MAVLinkParamList paramlist)
        //, string paramname2 = "", Control enabledisable = null)
        {
            base.SelectedIndexChanged -= MavlinkComboBox_SelectedIndexChanged;

            _source = source;

            this.DataSource = Enum.GetNames(source);

            this.ParamName = paramname;
            this.Name = paramname;

            if (paramlist.ContainsKey(paramname))
            {
                this.Enabled = true;
                this.Visible = true;

                enableControl(true);

                this.Text = Enum.GetName(source, (Int32)paramlist[paramname].Value);
            }

            base.SelectedIndexChanged += new EventHandler(MavlinkComboBox_SelectedIndexChanged);
        }

        void enableControl(bool enable)
        {
            if (_control != null)
                _control.Enabled = enable;
        }

        async void MavlinkComboBox_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (this.SelectedIndexChanged != null)
                this.SelectedIndexChanged(sender, e);

            if (ValueUpdated != null)
            {
                if (_source != null)
                {
                    ValueUpdated(this,
                        new MAVLinkParamChanged(ParamName, (float)(Int32)Enum.Parse(_source, this.Text)));
                }
                else if (_source2 != null)
                {
                    ValueUpdated(this,
                        new MAVLinkParamChanged(ParamName, (float)(int)((MavlinkComboBox)sender).SelectedValue));
                }

                return;
            }

            bool wasEnabled = Enabled;
            Enabled = false;
            try
            {
                if (_source != null)
                {
                    try
                    {
                        double value = (Int32)Enum.Parse(_source, this.Text);

                        if (!await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                                (byte)MainV2.comPort.compidcurrent, ParamName, value))
                        {
                            CustomMessageBox.Show(String.Format(Strings.ErrorSetValueFailed, ParamName), Strings.ERROR);
                        }

                        if (paramname2 != "" && !await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                                (byte)MainV2.comPort.compidcurrent, paramname2, value > 0 ? 1 : 0))
                        {
                            CustomMessageBox.Show(String.Format(Strings.ErrorSetValueFailed, paramname2), Strings.ERROR);
                        }
                    }
                    catch (Exception ex)
                    {
                        CustomMessageBox.Show(String.Format(Strings.ErrorSetValueFailed, ParamName) + "\n" + ex.Message,
                            Strings.ERROR);
                    }
                }
                else if (_source2 != null)
                {
                    try
                    {
                        double value = (int)((MavlinkComboBox)sender).SelectedValue;

                        if (!await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                                (byte)MainV2.comPort.compidcurrent, ParamName, value))
                        {
                            CustomMessageBox.Show("Set " + ParamName + " Failed!", Strings.ERROR);
                        }

                        if (paramname2 != "" && !await MainV2.comPort.setParamAsync(MainV2.comPort.sysidcurrent,
                                (byte)MainV2.comPort.compidcurrent, paramname2, value > 0 ? 1 : 0))
                        {
                            CustomMessageBox.Show("Set " + paramname2 + " Failed!", Strings.ERROR);
                        }
                    }
                    catch (Exception ex)
                    {
                        CustomMessageBox.Show("Set " + ParamName + " Failed!\n" + ex.Message, Strings.ERROR);
                    }
                }
            }
            finally
            {
                if (!IsDisposed && !Disposing)
                    Enabled = wasEnabled;
            }
        }
    }
}