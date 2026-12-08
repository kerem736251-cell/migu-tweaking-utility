using System;
using System.Diagnostics;
using System.Drawing;

namespace MiguShell;

/// <summary>
/// Low-level keyboard and mouse hooks that route the Win key and clicks on the Start button to the Migu menu.
///
/// Win key: we never swallow the Win key itself, so every shortcut (Win+E, Win+R, Win+Shift+S ...) keeps working.
/// When the Win key is released without any other key in between, we tap an unassigned virtual key just before the
/// release reaches Windows. Windows then treats it as a shortcut and does not open its own Start, and we open ours.
/// Shift+Win (alone) still opens the original Windows Start.
/// </summary>
internal sealed class InputHooks : IDisposable
{
    private readonly Native.LowLevelProc _kbProc, _msProc; // kept as fields so the GC never collects them
    private IntPtr _kbHook, _msHook;
    private bool _winDown, _winCombo, _swallowNextUp;

    public Func<Rectangle?> StartButtonBounds { get; set; } = () => null;
    public Func<bool> WinKeyEnabled { get; set; } = () => true;
    public Func<bool> ClickEnabled { get; set; } = () => true;
    public Func<bool> MenuVisible { get; set; } = () => false;
    public event Action? StartRequested;

    public InputHooks()
    {
        _kbProc = KeyboardProc;
        _msProc = MouseProc;
    }

    public void Install()
    {
        var mod = Native.GetModuleHandle(Process.GetCurrentProcess().MainModule?.ModuleName);
        _kbHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _kbProc, mod, 0);
        _msHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _msProc, mod, 0);
        Log.Write($"Hooks installed kb={_kbHook != IntPtr.Zero} mouse={_msHook != IntPtr.Zero}");
    }

    private IntPtr KeyboardProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
            bool injected = (k.flags & Native.LLKHF_INJECTED) != 0;
            int msg = wParam.ToInt32();
            bool down = msg == Native.WM_KEYDOWN || msg == Native.WM_SYSKEYDOWN;
            bool up = msg == Native.WM_KEYUP || msg == Native.WM_SYSKEYUP;
            bool isWin = k.vkCode == Native.VK_LWIN || k.vkCode == Native.VK_RWIN;

            if (!injected && WinKeyEnabled())
            {
                if (isWin && down)
                {
                    if (!_winDown) { _winDown = true; _winCombo = false; }
                }
                else if (isWin && up)
                {
                    bool alone = _winDown && !_winCombo;
                    _winDown = false;
                    bool shift = (Native.GetAsyncKeyState(Native.VK_SHIFT) & 0x8000) != 0;
                    if (alone && !shift)
                    {
                        Native.TapKey(Native.VK_MASK); // makes Windows ignore this Win press
                        StartRequested?.Invoke();
                    }
                }
                else if (_winDown && down)
                {
                    _winCombo = true; // Win+<something>: leave it to Windows
                }
                else if (down && k.vkCode == Native.VK_ESCAPE && IsCtrlDown())
                {
                    StartRequested?.Invoke(); // Ctrl+Esc
                    return (IntPtr)1;
                }
            }
        }
        return Native.CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private static bool IsCtrlDown() => (Native.GetAsyncKeyState(Native.VK_CONTROL) & 0x8000) != 0;

    private IntPtr MouseProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && ClickEnabled())
        {
            int msg = wParam.ToInt32();
            if (msg == Native.WM_LBUTTONDOWN || msg == Native.WM_LBUTTONUP)
            {
                var m = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(lParam);
                if (msg == Native.WM_LBUTTONUP && _swallowNextUp)
                {
                    _swallowNextUp = false;
                    return (IntPtr)1;
                }
                if (msg == Native.WM_LBUTTONDOWN)
                {
                    var r = StartButtonBounds();
                    if (r.HasValue && r.Value.Contains(m.pt.X, m.pt.Y))
                    {
                        _swallowNextUp = true;
                        StartRequested?.Invoke();
                        return (IntPtr)1;
                    }
                }
            }
        }
        return Native.CallNextHookEx(_msHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_kbHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_kbHook);
        if (_msHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_msHook);
        _kbHook = _msHook = IntPtr.Zero;
    }
}
