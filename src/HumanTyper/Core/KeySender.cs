using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using static HumanTyper.Core.NativeMethods;

namespace HumanTyper.Core;

/// <summary>Turns a <see cref="TypeAction"/> into real keyboard events via SendInput.</summary>
public sealed class KeySender
{
    private static readonly int InputSize = Marshal.SizeOf<INPUT>();

    public InputMode Mode { get; set; } = InputMode.Unicode;

    public NewlineMode Newline { get; set; } = NewlineMode.Enter;

    /// <summary>Builds the key-down and key-up event batches for one action.</summary>
    internal (INPUT[] Down, INPUT[] Up) Build(TypeAction action, IntPtr keyboardLayout)
    {
        return action.Kind switch
        {
            ActionKind.Backspace => WithModifiers(VK_BACK, 0),
            ActionKind.Tab => WithModifiers(VK_TAB, 0),
            ActionKind.Enter => WithModifiers(VK_RETURN, Newline == NewlineMode.ShiftEnter ? 1 : 0),
            _ => BuildText(action.Text, keyboardLayout),
        };
    }

    internal void Send(INPUT[] inputs)
    {
        if (inputs.Length == 0) return;
        uint sent = SendInput((uint)inputs.Length, inputs, InputSize);
        if (sent != inputs.Length)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Windows refused the keystrokes.");
    }

    private (INPUT[] Down, INPUT[] Up) BuildText(string text, IntPtr layout)
    {
        if (Mode == InputMode.VirtualKey && text.Length == 1)
        {
            short r = VkKeyScanEx(text[0], layout);
            if (r != -1)
            {
                ushort vk = (ushort)(r & 0xFF);
                int mods = (r >> 8) & 0xFF;
                if ((mods & ~0x7) == 0) return WithModifiers(vk, mods);
            }
            // Character not on this keyboard layout: fall back to Unicode.
        }

        if (text.Length == 1)
            return (new[] { Unicode(text[0], false) }, new[] { Unicode(text[0], true) });

        // Surrogate pair (emoji): send each half as down+up in one batch.
        var all = new List<INPUT>(text.Length * 2);
        foreach (char c in text)
        {
            all.Add(Unicode(c, false));
            all.Add(Unicode(c, true));
        }
        return (all.ToArray(), Array.Empty<INPUT>());
    }

    /// <summary>mods bits: 1 = Shift, 2 = Ctrl, 4 = Alt (Ctrl+Alt = AltGr).</summary>
    private static (INPUT[] Down, INPUT[] Up) WithModifiers(ushort vk, int mods)
    {
        var down = new List<INPUT>(4);
        var up = new List<INPUT>(4);
        if ((mods & 2) != 0) down.Add(VirtualKey(VK_LCONTROL, false));
        if ((mods & 4) != 0) down.Add(VirtualKey(VK_LMENU, false));
        if ((mods & 1) != 0) down.Add(VirtualKey(VK_LSHIFT, false));
        down.Add(VirtualKey(vk, false));

        up.Add(VirtualKey(vk, true));
        if ((mods & 1) != 0) up.Add(VirtualKey(VK_LSHIFT, true));
        if ((mods & 4) != 0) up.Add(VirtualKey(VK_LMENU, true));
        if ((mods & 2) != 0) up.Add(VirtualKey(VK_LCONTROL, true));
        return (down.ToArray(), up.ToArray());
    }

    private static INPUT VirtualKey(ushort vk, bool keyUp) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                wScan = (ushort)MapVirtualKey(vk, 0),
                dwFlags = keyUp ? KEYEVENTF_KEYUP : 0,
            },
        },
    };

    private static INPUT Unicode(char c, bool keyUp) => new()
    {
        type = INPUT_KEYBOARD,
        U = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = 0,
                wScan = c,
                dwFlags = KEYEVENTF_UNICODE | (keyUp ? KEYEVENTF_KEYUP : 0),
            },
        },
    };
}
