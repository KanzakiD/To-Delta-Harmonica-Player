using System.Runtime.InteropServices;
using DeltaHarmonica.UI;

namespace DeltaHarmonica;

internal static class Program
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length >= 2 && args[0] == "--shot")
        {
            RunScreenshot(args[1], realScreen: false);
            return;
        }

        // 真实屏幕截图：走 GDI 抓屏，能反映原生控件的实际绘制与遮挡。
        // --shot 走 DrawToBitmap，按控件顺序重绘，看不出原生控件之间的覆盖问题。
        if (args.Length >= 2 && args[0] == "--shot-real")
        {
            RunScreenshot(args[1], realScreen: true);
            return;
        }

        // 验证曲库搜索：设置搜索词后抓真实屏幕
        if (args.Length >= 3 && args[0] == "--shot-search")
        {
            RunScreenshot(args[2], realScreen: true, search: args[1]);
            return;
        }

        Application.Run(new MainForm());
    }

    /// <summary>开发期核对界面布局：把主窗体存成 PNG 后退出。</summary>
    private static void RunScreenshot(string path, bool realScreen, string? search = null)
    {
        var form = new MainForm();
        form.Shown += (_, _) =>
        {
            if (realScreen)
            {
                SetForegroundWindow(form.Handle);
            }
            if (!string.IsNullOrEmpty(search))
            {
                form.SetSearchText(search);
            }

            var timer = new System.Windows.Forms.Timer { Interval = realScreen ? 1400 : 1200 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    if (realScreen) form.CaptureScreen(path);
                    else form.CaptureTo(path);
                }
                finally
                {
                    form.Close();
                }
            };
            timer.Start();
        };
        Application.Run(form);
    }
}
