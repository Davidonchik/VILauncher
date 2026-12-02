// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace VILauncher
{
    public partial class App : Application
    {
        Mutex single;

        /// <summary>--shot &lt;folder&gt;: renders each screen to PNG and exits (used to check the design).</summary>
        public static string ShotDir { get; private set; }

        /// <summary>--scale &lt;n&gt; with --shot: the pictures at n times the window's size (2 for sharp ones).</summary>
        public static double ShotScale { get; private set; } = 1;

        /// <summary>--demo-tools [nowinget]: shows the build tools' window as if all three were
        /// missing and acts out their install, without downloading or installing anything.</summary>
        public static string DemoTools { get; private set; }

        protected override void OnStartup(StartupEventArgs e)
        {
            for (int i = 0; i < e.Args.Length; i++)
            {
                if (e.Args[i] == "--shot" && i + 1 < e.Args.Length) ShotDir = e.Args[i + 1];
                if (e.Args[i] == "--demo-tools")
                    DemoTools = i + 1 < e.Args.Length && e.Args[i + 1] == "nowinget" ? "nowinget" : "winget";
                if (e.Args[i] == "--scale" && i + 1 < e.Args.Length
                    && double.TryParse(e.Args[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) && s >= 1 && s <= 4)
                    ShotScale = s;
                // --make-icon <file.ico>: writes the icon (build.ps1 puts it into the exe) and exits.
                if (e.Args[i] == "--make-icon" && i + 1 < e.Args.Length)
                {
                    try { Core.Icon.SaveIco(e.Args[i + 1]); Shutdown(0); }
                    catch (Exception ex) { WriteCrash(ex); Shutdown(4); }
                    return;
                }
            }

            // One launcher at a time: a second start brings the first one forward. Started by an
            // update of itself (--updated): the old one is closing, so this one waits for it.
            if (ShotDir == null)
            {
                bool first = false;
                var updated = Array.IndexOf(e.Args, "--updated") >= 0;
                for (var waited = 0; ; waited += 250)
                {
                    single = new Mutex(true, "VI-Launcher.single", out first);
                    if (first || !updated || waited >= 15000) break;
                    single.Dispose();
                    Thread.Sleep(250);
                }
                if (updated) Core.SelfUpdate.CleanUp();
                if (!first)
                {
                    BringOtherToFront();
                    Shutdown();
                    return;
                }
            }

            DispatcherUnhandledException += OnCrash;
            AppDomain.CurrentDomain.UnhandledException += (s, a) => WriteCrash(a.ExceptionObject as Exception);
            base.OnStartup(e);
            try
            {
                var w = new MainWindow();
                MainWindow = w;
                w.Show();
            }
            catch (Exception ex)
            {
                WriteCrash(ex);
                if (ShotDir == null)
                    MessageBox.Show(ex.Message + "\n\n" + Path.Combine(Core.Config.Dir, "crash.log"), "VI-Launcher",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(3);
            }
        }

        static void WriteCrash(Exception ex)
        {
            try
            {
                Directory.CreateDirectory(Core.Config.Dir);
                File.AppendAllText(Path.Combine(Core.Config.Dir, "crash.log"),
                    DateTime.Now.ToString("s") + "  " + ex + Environment.NewLine + Environment.NewLine);
            }
            catch { }
        }

        static void BringOtherToFront()
        {
            try
            {
                var me = System.Diagnostics.Process.GetCurrentProcess();
                foreach (var p in System.Diagnostics.Process.GetProcessesByName(me.ProcessName))
                {
                    if (p.Id == me.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                    ShowWindow(p.MainWindowHandle, 9);  // SW_RESTORE
                    Core.Native.SetForegroundWindow(p.MainWindowHandle);
                }
            }
            catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hwnd, int cmd);

        void OnCrash(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            WriteCrash(e.Exception);
            if (ShotDir != null) { Environment.Exit(3); }
            // Keep running: one failed handler must not take the window down.
            (MainWindow as MainWindow)?.ReportCrash(e.Exception);
            e.Handled = true;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            single?.Dispose();
            base.OnExit(e);
        }
    }
}
