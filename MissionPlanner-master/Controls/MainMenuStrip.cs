using System;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Drawing2D;
using MissionPlanner.Utilities;
using System.Windows.Forms;

namespace MissionPlanner.Controls
{
    /// <summary>
    /// MenuStrip for the main menu bar, whose items are buttons rather than drop down menus.
    /// </summary>
    public class MainMenuStrip : MenuStrip
    {
        public MainMenuStrip()
        {
            Renderer = new ModernMenuRenderer();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            using (var background = new SolidBrush(BackColor))
            {
                e.Graphics.FillRectangle(background, ClientRectangle);
            }
        }

        private sealed class ModernMenuRenderer : ToolStripProfessionalRenderer
        {
            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (var background = new SolidBrush(ThemeManager.BGColor))
                {
                    e.Graphics.FillRectangle(background, e.AffectedBounds);
                }
            }

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                var button = e.Item as ToolStripButton;
                if (button == null || (!button.Selected && !button.Pressed && button.BackColor.A == 0))
                    return;

                var color = button.BackColor.A > 0
                    ? button.BackColor
                    : button.Pressed ? ThemeManager.BannerColor2 : ThemeManager.ControlBGColor;
                var bounds = button.Bounds;
                bounds.Inflate(-2, -2);
                if (bounds.Width <= 0 || bounds.Height <= 0)
                    return;

                using (var path = new GraphicsPath())
                using (var background = new SolidBrush(color))
                {
                    var diameter = Math.Min(8, Math.Min(bounds.Width, bounds.Height));
                    path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
                    path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
                    path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
                    path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
                    path.CloseFigure();
                    var state = e.Graphics.Save();
                    try
                    {
                        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                        e.Graphics.FillPath(background, path);
                    }
                    finally
                    {
                        e.Graphics.Restore(state);
                    }
                }
            }
        }

        protected override void OnMouseDown(MouseEventArgs mea)
        {
            // Mono's ToolStrip.OnMouseDown releases the mouse capture of a MenuStrip on every press.
            // Under XWayland a touchscreen tap is an emulated pointer, and ungrabbing in the middle of
            // it ends the emulation, so the release never arrives and the button never clicks.
            // A plain button needs no menu tracking, so keep the capture and let OnMouseUp click it.
            if (Program.MONO && RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && mea.Button == MouseButtons.Left)
            {
                var item = GetItemAt(mea.Location);
                if (item != null && !(item is ToolStripDropDownItem) && !(item is ToolStripControlHost))
                    return;
            }

            base.OnMouseDown(mea);
        }
    }
}
