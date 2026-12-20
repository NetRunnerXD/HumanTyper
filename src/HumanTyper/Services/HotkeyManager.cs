using System;
using System.Collections.Generic;
using System.Windows.Input;
using System.Windows.Interop;
using HumanTyper.Core;

namespace HumanTyper.Services;

/// <summary>System-wide hotkeys (they work while another app has focus).</summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly IntPtr _hwnd;
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _handlers = new();
    private int _nextId = 0x2000;

    public HotkeyManager(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source.AddHook(WndProc);
    }

    /// <returns>The hotkey id, or null if another app already uses this combination.</returns>
    public int? Register(ModifierKeys modifiers, Key key, Action handler, bool allowRepeat = false)
    {
        uint mods = 0;
        if (modifiers.HasFlag(ModifierKeys.Alt)) mods |= NativeMethods.MOD_ALT;
        if (modifiers.HasFlag(ModifierKeys.Control)) mods |= NativeMethods.MOD_CONTROL;
        if (modifiers.HasFlag(ModifierKeys.Shift)) mods |= NativeMethods.MOD_SHIFT;
        if (modifiers.HasFlag(ModifierKeys.Windows)) mods |= NativeMethods.MOD_WIN;
        if (!allowRepeat) mods |= NativeMethods.MOD_NOREPEAT;

        int id = _nextId++;
        uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
        if (!NativeMethods.RegisterHotKey(_hwnd, id, mods, vk)) return null;
        _handlers[id] = handler;
        return id;
    }

    public void Unregister(int id)
    {
        if (_handlers.Remove(id)) NativeMethods.UnregisterHotKey(_hwnd, id);
    }

    public void Dispose()
    {
        foreach (int id in _handlers.Keys) NativeMethods.UnregisterHotKey(_hwnd, id);
        _handlers.Clear();
        _source.RemoveHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && _handlers.TryGetValue(wParam.ToInt32(), out var handler))
        {
            handled = true;
            handler();
        }
        return IntPtr.Zero;
    }
}
