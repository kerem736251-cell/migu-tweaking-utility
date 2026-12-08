using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

namespace MiguShell;

/// <summary>Finds the taskbar, its edge and the Start button, and paints the taskbar background on request.</summary>
internal sealed class Taskbar : IDisposable
{
    private readonly Thread _worker;
    private volatile bool _stop;
    private Rectangle? _startButton;
    private readonly object _gate = new();

    public Taskbar()
    {
        // UI Automation must not be called from inside a hook, so a worker refreshes the Start button bounds.
        _worker = new Thread(Loop) { IsBackground = true, Name = "TaskbarLocator" };
        _worker.SetApartmentState(ApartmentState.MTA);
        _worker.Start();
    }

    public Rectangle? StartButton { get { lock (_gate) return _startButton; } }

    public static IntPtr MainHandle => Native.FindWindow("Shell_TrayWnd", null);

    public static (Rectangle bounds, uint edge) Position()
    {
        var abd = new Native.APPBARDATA { cbSize = Marshal.SizeOf<Native.APPBARDATA>() };
        Native.SHAppBarMessage(Native.ABM_GETTASKBARPOS, ref abd);
        return (abd.rc.ToRectangle(), abd.uEdge);
    }

    private void Loop()
    {
        while (!_stop)
        {
            Rectangle? found = null;
            try
            {
                var tray = MainHandle;
                if (tray != IntPtr.Zero)
                {
                    var root = AutomationElement.FromHandle(tray);
                    var btn = root.FindFirst(TreeScope.Descendants,
                        new PropertyCondition(AutomationElement.AutomationIdProperty, "StartButton"));
                    if (btn != null)
                    {
                        var r = btn.Current.BoundingRectangle;
                        if (!r.IsEmpty && r.Width > 0)
                            found = new Rectangle((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
                    }
                }
            }
            catch (Exception ex) { Log.Write("Start button lookup failed: " + ex.Message); }
            lock (_gate) _startButton = found;
            for (int i = 0; i < 20 && !_stop; i++) Thread.Sleep(100); // every 2 s
        }
    }

    // ------------------------------------------------------------------ taskbar look
    /// <summary>
    /// Applies a colour / transparency to the classic taskbar window. Windows resets it whenever the taskbar redraws,
    /// so the caller re-applies it on a timer. On Windows 11 the XAML layer can cover part of it: marked experimental.
    /// </summary>
    public static void ApplyLook(TaskbarLook look, int rgb, int alpha)
    {
        if (look == TaskbarLook.WindowsDefault) return;
        var state = look switch
        {
            TaskbarLook.Opaque => Native.AccentState.Gradient,
            TaskbarLook.Transparent => Native.AccentState.TransparentGradient,
            TaskbarLook.Blur => Native.AccentState.BlurBehind,
            _ => Native.AccentState.AcrylicBlurBehind,
        };
        // GradientColor is AABBGGRR
        uint r = (uint)(rgb >> 16) & 0xFF, g = (uint)(rgb >> 8) & 0xFF, b = (uint)rgb & 0xFF;
        uint a = look == TaskbarLook.Opaque ? 0xFFu : (uint)Math.Clamp(alpha, 0, 255);
        if (look == TaskbarLook.Transparent) a = 0;
        var policy = new Native.AccentPolicy { AccentState = state, AccentFlags = 2, GradientColor = (a << 24) | (b << 16) | (g << 8) | r };

        int size = Marshal.SizeOf(policy);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, ptr, false);
            var data = new Native.WindowCompositionAttributeData { Attribute = Native.WCA_ACCENT_POLICY, Data = ptr, SizeOfData = size };
            foreach (var hwnd in AllTaskbars())
                Native.SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    public static void ResetLook()
    {
        var policy = new Native.AccentPolicy { AccentState = Native.AccentState.Disabled };
        int size = Marshal.SizeOf(policy);
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, ptr, false);
            var data = new Native.WindowCompositionAttributeData { Attribute = Native.WCA_ACCENT_POLICY, Data = ptr, SizeOfData = size };
            foreach (var hwnd in AllTaskbars()) Native.SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    private static System.Collections.Generic.IEnumerable<IntPtr> AllTaskbars()
    {
        var main = MainHandle;
        if (main != IntPtr.Zero) yield return main;
        IntPtr h = IntPtr.Zero;
        while ((h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
            yield return h;
    }

    public void Dispose() => _stop = true;
}
