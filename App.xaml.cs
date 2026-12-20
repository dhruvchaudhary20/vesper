using System;
using System.Windows;
using Vesper.Models;
using Vesper.Services;
using Vesper.Views;

namespace Vesper
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            string[] args = e.Args ?? new string[0];
            string first = args.Length > 0 ? (args[0] ?? "").Trim().ToLowerInvariant() : "";
            string second = args.Length > 1 ? (args[1] ?? "").Trim() : "";

            // Handle /p:12345 or /p 12345 (Windows Screen Saver Settings mini preview)
            if (first.StartsWith("/p") || first.StartsWith("-p"))
            {
                string hwndStr = "";
                if (first.Length > 2 && (first[2] == ':' || first[2] == '='))
                    hwndStr = first.Substring(3).Trim();
                else if (!string.IsNullOrEmpty(second))
                    hwndStr = second;

                long hwndVal;
                if (long.TryParse(hwndStr, out hwndVal) && hwndVal != 0)
                {
                    PreviewHost preview = new PreviewHost(new IntPtr(hwndVal));
                    preview.Show();
                    System.Windows.Forms.Application.Run(preview);
                }
                Shutdown();
                return;
            }

            // Handle /c or --settings (Configure dialog)
            if (first.StartsWith("/c") || first.StartsWith("-c") || first == "--settings")
            {
                AppSettings settings = SettingsStore.Load();
                SettingsWindow sw = new SettingsWindow(settings, null);
                sw.Closed += delegate { Shutdown(); };
                sw.Show();
                return;
            }

            // Handle /s (screensaver mode) or normal launch (manual mode — same exact StandBy UI)
            bool isScreensaver = (first == "/s" || first == "-s");
            AppSettings appSettings = SettingsStore.Load();
            MainWindow main = new MainWindow(appSettings, isScreensaver);
            main.Closed += delegate { Shutdown(); };
            main.Show();
        }
    }
}
