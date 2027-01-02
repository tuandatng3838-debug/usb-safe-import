using UsbGuard.Core;
using UsbGuard.UI;

namespace UsbGuard;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(new UsbMonitor()));
    }
}
