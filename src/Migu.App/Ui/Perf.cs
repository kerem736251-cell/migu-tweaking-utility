using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace Migu.App.Ui;

/// <summary>
/// Live CPU, GPU and memory load through Windows performance counters (PDH), sampled once a second on a background
/// thread while someone listens. Keeps the last 60 samples for sparklines.
/// </summary>
public static class Perf
{
    public const int History = 60;
    public static readonly Queue<double> Cpu = new(), Gpu = new(), Ram = new();
    public static double RamUsedGb { get; private set; }
    public static double RamTotalGb { get; private set; }
    public static bool GpuAvailable { get; private set; } = true;

    static event Action? _sampled;
    static Timer? _timer;
    static IntPtr _q, _cpu, _gpu;
    static int _ticks;
    static readonly object Lock = new();

    /// <summary>Raised on the UI thread after each sample. Sampling runs only while there are subscribers.</summary>
    public static event Action Sampled
    {
        add { lock (Lock) { _sampled += value; if (_timer == null) { _timer = new Timer(_ => Tick(), null, 0, 1000); } } }
        remove { lock (Lock) { _sampled -= value; if (_sampled == null) { _timer?.Dispose(); _timer = null; Close(); } } }
    }

    static void Open()
    {
        Close();
        if (PdhOpenQuery(null, IntPtr.Zero, out _q) != 0) { _q = IntPtr.Zero; return; }
        if (PdhAddEnglishCounter(_q, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out _cpu) != 0)
            PdhAddEnglishCounter(_q, @"\Processor(_Total)\% Processor Time", IntPtr.Zero, out _cpu);
        // GPU instances are per process, so the wildcard is re-expanded every 10 s when the query is reopened.
        GpuAvailable = PdhAddEnglishCounter(_q, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _gpu) == 0;
        PdhCollectQueryData(_q);
    }

    static void Close()
    {
        if (_q != IntPtr.Zero) PdhCloseQuery(_q);
        _q = _cpu = _gpu = IntPtr.Zero;
    }

    static void Tick()
    {
        try
        {
            lock (Lock)
            {
                if (_q == IntPtr.Zero || _ticks++ % 10 == 0) { Open(); Thread.Sleep(250); }
                if (_q == IntPtr.Zero || PdhCollectQueryData(_q) != 0) return;
                Push(Cpu, Math.Clamp(Value(_cpu), 0, 100));
                if (GpuAvailable) Push(Gpu, Math.Clamp(Sum(_gpu), 0, 100));
                var m = new MemStatus { Length = (uint)Marshal.SizeOf<MemStatus>() };
                if (GlobalMemoryStatusEx(ref m))
                {
                    RamTotalGb = m.TotalPhys / 1073741824.0;
                    RamUsedGb = (m.TotalPhys - m.AvailPhys) / 1073741824.0;
                    Push(Ram, m.MemoryLoad);
                }
            }
            Application.Current?.Dispatcher.BeginInvoke(() => _sampled?.Invoke());
        }
        catch { }
    }

    static void Push(Queue<double> q, double v) { q.Enqueue(v); while (q.Count > History) q.Dequeue(); }

    public static double Last(Queue<double> q) => q.Count == 0 ? 0 : q.Last();

    static double Value(IntPtr c)
    {
        if (c == IntPtr.Zero) return 0;
        return PdhGetFormattedCounterValue(c, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, out _, out var v) == 0 ? v.Value : 0;
    }

    static double Sum(IntPtr c)
    {
        if (c == IntPtr.Zero) return 0;
        uint size = 0;
        if (PdhGetFormattedCounterArray(c, PDH_FMT_DOUBLE, ref size, out _, IntPtr.Zero) != PDH_MORE_DATA || size == 0) return 0;
        var buf = Marshal.AllocHGlobal((int)size);
        try
        {
            if (PdhGetFormattedCounterArray(c, PDH_FMT_DOUBLE, ref size, out var count, buf) != 0) return 0;
            var item = Marshal.SizeOf<CounterItem>();
            double sum = 0;
            for (var i = 0; i < count; i++)
            {
                var it = Marshal.PtrToStructure<CounterItem>(buf + i * item);
                if (it.Status == 0) sum += it.Value;
            }
            return sum;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    const uint PDH_FMT_DOUBLE = 0x200, PDH_FMT_NOCAP100 = 0x8000;
    const uint PDH_MORE_DATA = 0x800007D2;

    [StructLayout(LayoutKind.Explicit)]
    struct CounterValue { [FieldOffset(0)] public uint Status; [FieldOffset(8)] public double Value; }

    [StructLayout(LayoutKind.Explicit)]
    struct CounterItem { [FieldOffset(0)] public IntPtr Name; [FieldOffset(8)] public uint Status; [FieldOffset(16)] public double Value; }

    [StructLayout(LayoutKind.Sequential)]
    struct MemStatus { public uint Length, MemoryLoad; public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual; }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out CounterValue value);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus m);
}

/// <summary>Line chart of the last samples (0..100), thin white line with a faint fill.</summary>
public sealed class Sparkline : FrameworkElement
{
    double[] _values = Array.Empty<double>();
    static readonly Pen LinePen = Frozen(new Pen(Brushes.White, 1.8) { LineJoin = PenLineJoin.Round });
    static readonly Brush Fill = FrozenBrush();
    static readonly Pen GridPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)), 1));

    static Pen Frozen(Pen p) { p.Freeze(); return p; }
    static Brush FrozenBrush()
    {
        var b = new LinearGradientBrush(Color.FromArgb(0x3A, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 90);
        b.Freeze();
        return b;
    }

    public Sparkline() { Effect = Fx.Glow(10, 0.55); }

    public void Set(IEnumerable<double> values) { _values = values.ToArray(); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        dc.DrawLine(GridPen, new Point(0, h - 0.5), new Point(w, h - 0.5));
        if (_values.Length < 2) return;
        var step = w / (Perf.History - 1);
        var x0 = w - (_values.Length - 1) * step;
        Point P(int i) => new(x0 + i * step, h - 1 - Math.Clamp(_values[i], 0, 100) / 100 * (h - 3));
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(P(0), false, false);
            for (var i = 1; i < _values.Length; i++) c.LineTo(P(i), true, true);
        }
        line.Freeze();
        var area = new StreamGeometry();
        using (var c = area.Open())
        {
            c.BeginFigure(new Point(x0, h), true, true);
            for (var i = 0; i < _values.Length; i++) c.LineTo(P(i), false, true);
            c.LineTo(new Point(w, h), false, true);
        }
        area.Freeze();
        dc.DrawGeometry(Fill, null, area);
        dc.DrawGeometry(null, LinePen, line);
        var last = P(_values.Length - 1);
        dc.DrawEllipse(Brushes.White, null, last, 2.6, 2.6);
    }
}
