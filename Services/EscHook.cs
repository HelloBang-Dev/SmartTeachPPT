using System;
using System.Runtime.InteropServices;

namespace SmartTeachPPT.Services;

/// <summary>全局键盘钩子，只认 Esc：批注时按一下就把批注层收起来（不拦别键，Office 快捷键照常）。</summary>
internal sealed class EscHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int VK_ESCAPE = 0x1B;

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    private readonly Action _onEscape;
    private readonly HookProc _proc;
    private IntPtr _hook = IntPtr.Zero;

    public EscHook(Action onEscape)
    {
        _onEscape = onEscape;
        _proc = Callback;   // 存字段，别让委托被 GC
    }

    public void Install()
    {
        try
        {
            if (_hook != IntPtr.Zero) return;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, IntPtr.Zero, 0);
        }
        catch { }
    }

    private IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                var vk = Marshal.ReadInt32(lParam);
                if (vk == VK_ESCAPE) _onEscape();
            }
        }
        catch { }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        try
        {
            if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
        }
        catch { }
        _hook = IntPtr.Zero;
    }
}
