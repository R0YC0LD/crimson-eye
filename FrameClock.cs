using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace CrimsonEye {
// Gizli pencerelerde WM_TIMER seyrekleştirildiği için yüksek çözünürlüklü beklenebilir zamanlayıcı kullanılır.
sealed class FrameClock : IDisposable {
    readonly Control owner;
    readonly Action tick;
    readonly Action deliver;
    Thread worker;
    IntPtr timer;
    volatile bool stopped = true;
    volatile int fps = 30;
    int pending;

    public FrameClock(Control owner, Action tick) {
        this.owner = owner;
        this.tick = tick;
        deliver = Deliver;
    }

    public int FramesPerSecond {
        get { return fps; }
        set {
            int rate = Math.Max(1, Math.Min(60, value));
            if (rate == fps) return;
            fps = rate;
            Wake();
        }
    }

    public void Wake() {
        if (timer == IntPtr.Zero) return;
        long due = -1;
        SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false);
    }

    public void Start() {
        if (!stopped) return;
        timer = CreateWaitableTimerEx(IntPtr.Zero, null, 2, 0x1F0003);
        if (timer == IntPtr.Zero) timer = CreateWaitableTimerEx(IntPtr.Zero, null, 0, 0x1F0003);
        if (timer == IntPtr.Zero) throw new InvalidOperationException("Kare zamanlayıcısı oluşturulamadı");
        stopped = false;
        worker = new Thread(Run, 256 * 1024) { IsBackground = true, Name = "Kare zamanlayıcısı" };
        worker.Start();
    }

    void Deliver() {
        Interlocked.Exchange(ref pending, 0);
        if (!stopped && !owner.IsDisposed) tick();
    }

    void Run() {
        double next = Stopwatch.GetTimestamp();
        int previous = 0;
        while (!stopped) {
            int rate = fps;
            double now = Stopwatch.GetTimestamp();
            if (rate != previous || now - next > Stopwatch.Frequency * 0.15) { next = now; previous = rate; }
            next += Stopwatch.Frequency / (double)rate;
            long due = -(long)Math.Max(1, (next - now) * 10000000.0 / Stopwatch.Frequency);
            if (!SetWaitableTimer(timer, ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) break;
            WaitForSingleObject(timer, 2000);
            if (stopped) break;
            if (!owner.IsHandleCreated || Interlocked.CompareExchange(ref pending, 1, 0) != 0) continue;
            try { owner.BeginInvoke(deliver); } catch (InvalidOperationException) { Interlocked.Exchange(ref pending, 0); }
        }
    }

    public void Dispose() {
        stopped = true;
        Wake();
        if (worker != null) worker.Join(1500);
        if (timer != IntPtr.Zero) { CloseHandle(timer); timer = IntPtr.Zero; }
        worker = null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWaitableTimerEx(IntPtr attributes, string name, uint flags, uint access);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr callback, IntPtr arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
}
}
