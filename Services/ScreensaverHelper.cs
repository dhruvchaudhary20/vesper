using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using Microsoft.Win32;

namespace Vesper.Services
{
    public static class ScreensaverHelper
    {
        public static string GetInstalledScrPath()
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            string dir = Path.GetDirectoryName(exe);
            string scrBeside = Path.Combine(dir, "Vesper.scr");
            if (File.Exists(scrBeside)) return scrBeside;
            return Path.ChangeExtension(exe, ".scr");
        }

        public static string GetCurrentWindowsScreensaver()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", false))
                {
                    if (key != null)
                    {
                        object v = key.GetValue("SCRNSAVE.EXE");
                        return v != null ? v.ToString() : "";
                    }
                }
            }
            catch { }
            return "";
        }

        public static bool SetAsWindowsScreensaver(int timeoutSeconds, out string message)
        {
            try
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                string scrPath = Path.Combine(Path.GetDirectoryName(exe), "Vesper.scr");
                if (!string.Equals(exe, scrPath, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(exe, scrPath, true);
                }

                // Store an AppData copy too so it stays stable even if moved
                string appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vesper");
                if (!Directory.Exists(appDataDir)) Directory.CreateDirectory(appDataDir);
                string stableScr = Path.Combine(appDataDir, "Vesper.scr");
                try { File.Copy(exe, stableScr, true); } catch { stableScr = scrPath; }

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
                {
                    if (key == null)
                    {
                        message = "Could not access HKCU\\Control Panel\\Desktop.";
                        return false;
                    }
                    key.SetValue("SCRNSAVE.EXE", stableScr, RegistryValueKind.String);
                    key.SetValue("ScreenSaveActive", "1", RegistryValueKind.String);
                    if (timeoutSeconds >= 60)
                        key.SetValue("ScreenSaveTimeOut", timeoutSeconds.ToString(), RegistryValueKind.String);
                }

                message = "Installed Vesper as your Windows screensaver (" + stableScr + ").";
                return true;
            }
            catch (Exception ex)
            {
                message = "Failed to register screensaver: " + ex.Message;
                return false;
            }
        }

        public static void OpenWindowsScreensaverDialog()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("rundll32.exe", "shell32.dll,Control_RunDLL desk.cpl,,1");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch { }
        }
    }
}
