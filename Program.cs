using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace CrimsonEye {
static class Program {
    const long LogLimit = 256 * 1024;
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrimsonEye");
    static readonly string LogPath = Path.Combine(DataDir, "diagnostics.log");
    static readonly object logGate = new object();
    static string lastLine;

    [STAThread]
    static void Main(string[] args) {
        HostCommand command = args.Length == 0 ? HostCommand.ShowSettings : ParseCommand(args[0]);
        bool first;
        using (new Mutex(true, "Local\\CrimsonEye.Desktop.v1", out first)) {
            if (!first) {
                Native.PostMessage((IntPtr)Native.HWND_BROADCAST, Native.ControlMessage, new IntPtr((int)command), IntPtr.Zero);
                return;
            }
            if (command == HostCommand.Quit) return;
            Directory.CreateDirectory(DataDir);
            TrimLog();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Log("Beklenmeyen hata: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("Kapanmaya neden olan hata: " + e.ExceptionObject);
            try {
                using (var host = new WallpaperHost()) {
                    host.Start();
                    if (command == HostCommand.ShowSettings) host.ShowSettings();
                    Application.Run();
                }
            } catch (Exception e) {
                Log("Başlatılamadı: " + e);
                MessageBox.Show("Crimson Eye başlatılamadı.\n\n" + e.Message + "\n\nAyrıntı: " + LogPath, "Crimson Eye", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    static HostCommand ParseCommand(string arg) {
        switch (arg) {
            case "--pause": return HostCommand.Pause;
            case "--resume": return HostCommand.Resume;
            case "--state": return HostCommand.WriteState;
            case "--saver": return HostCommand.Saver;
            case "--quit": return HostCommand.Quit;
            case "--background": return HostCommand.None;
            default: return HostCommand.ShowSettings;
        }
    }

    // Aynı satır art arda gelirse yazılmaz; ses aygıtı yokken günlük dolmasın.
    public static void Log(string message) {
        lock (logGate) {
            if (message == lastLine) return;
            lastLine = message;
            try { File.AppendAllText(LogPath, DateTime.Now.ToString("s") + " " + message + Environment.NewLine); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    static void TrimLog() {
        try {
            var file = new FileInfo(LogPath);
            if (!file.Exists || file.Length < LogLimit) return;
            string[] lines = File.ReadAllLines(LogPath);
            int keep = Math.Min(lines.Length, 400);
            var tail = new string[keep];
            Array.Copy(lines, lines.Length - keep, tail, 0, keep);
            File.WriteAllLines(LogPath, tail);
        } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

enum HostCommand { ShowSettings = 0, Pause = 1, Resume = 2, WriteState = 4, Quit = 5, None = 6, Saver = 7 }

static class Startup {
    const string Key = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

    public static bool Enabled {
        get { using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key)) return key != null && key.GetValue("CrimsonEye") != null; }
    }

    public static void Set(bool enabled) {
        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key)) {
            if (!enabled) { key.DeleteValue("CrimsonEye", false); return; }
            // Masaüstündeki dosya taşınsa da açılışta çalışsın diye kurulu kopya kullanılır.
            string installed = Path.Combine(Program.DataDir, "CrimsonEye.exe");
            if (!File.Exists(installed)) File.Copy(Application.ExecutablePath, installed);
            key.SetValue("CrimsonEye", "\"" + installed + "\" --background");
        }
    }
}
}
