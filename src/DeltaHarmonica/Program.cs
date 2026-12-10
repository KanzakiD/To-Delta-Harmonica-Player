using DeltaHarmonica.UI;

namespace DeltaHarmonica;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length >= 2 && args[0] == "--shot")
        {
            RunScreenshot(args[1]);
            return;
        }

        Application.Run(new MainForm());
    }

    /// <summary>用于开发期核对界面布局：把主窗体渲染成 PNG 后退出。</summary>
    private static void RunScreenshot(string path)
    {
        var form = new MainForm();
        form.Shown += (_, _) =>
        {
            var timer = new System.Windows.Forms.Timer { Interval = 1200 };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    form.CaptureTo(path);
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
