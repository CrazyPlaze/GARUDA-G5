#if !LIB
using MissionPlanner.Controls;
using System.Windows.Forms;

namespace MissionPlanner.GCSViews
{
    public class CameraView : MyUserControl, IActivate, IDeactivate
    {
        private readonly CameraModuleControl cameraControl = new CameraModuleControl();

        public CameraView()
        {
            cameraControl.Dock = DockStyle.Fill;
            Controls.Add(cameraControl);
            cameraControl.ApplyActiveTheme();
        }

        public void Activate()
        {
            cameraControl.ApplyActiveTheme();
        }

        public void Deactivate()
        {
            cameraControl.StopStream();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                cameraControl.Dispose();

            base.Dispose(disposing);
        }
    }
}
#endif
