using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Exists only during an explicit recording in the foreground settings window.
internal sealed class ShortcutRecorder : IDisposable
{
    delegate IntPtr KeyboardProc(int code, IntPtr message, IntPtr data);
    [DllImport("user32", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr SetWindowsHookEx(int type, KeyboardProc callback, IntPtr module, uint thread);
    [DllImport("user32")]
    static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32")]
    static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("kernel32", CharSet=CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string module);
    [DllImport("user32")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32")]
    static extern short GetAsyncKeyState(int key);

    readonly Form owner;
    readonly IntPtr settingsWindow;
    readonly Action<Shortcut,bool> notify;
    readonly HashSet<ushort> held = new HashSet<ushort>();
    readonly HashSet<ushort> alreadyDown = new HashSet<ushort>();
    readonly List<ushort> chord = new List<ushort>();
    readonly KeyboardProc callback;
    IntPtr hook;
    bool releasing, finished, disposed;

    internal ShortcutRecorder(Form form, IntPtr foregroundWindow, Action<Shortcut,bool> changed)
    {
        owner=form; settingsWindow=foregroundWindow; notify=changed; callback=OnKey;
        if (settingsWindow==IntPtr.Zero || GetForegroundWindow()!=settingsWindow)
            throw new InvalidOperationException(UiLanguage.Get("ActivateSettings"));
        for (ushort key=8; key<255; key++)
            if (GetAsyncKeyState(key)<0) alreadyDown.Add(key);
        hook=SetWindowsHookEx(13,callback,GetModuleHandle(null),0);
        if (hook==IntPtr.Zero) throw new Win32Exception();
    }
    IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code!=0 || disposed || finished || GetForegroundWindow()!=settingsWindow)
            return CallNextHookEx(hook,code,message,data);
        int msg=message.ToInt32();
        if (msg!=0x100 && msg!=0x101 && msg!=0x104 && msg!=0x105)
            return CallNextHookEx(hook,code,message,data);
        ushort vk=(ushort)Marshal.ReadInt32(data);
        int scan=Marshal.ReadInt32(data,4);
        bool extended=(Marshal.ReadInt32(data,8)&1)!=0;
        if (vk==0x10) vk=(ushort)(scan==0x36 ? 0xA1 : 0xA0);
        if (vk==0x11) vk=(ushort)(extended ? 0xA3 : 0xA2);
        if (vk==0x12) vk=(ushort)(extended ? 0xA5 : 0xA4);
        bool up=msg==0x101 || msg==0x105;
        if (vk<8 || vk>254 || alreadyDown.Contains(vk))
        {
            if (up) alreadyDown.Remove(vk);
            return CallNextHookEx(hook,code,message,data);
        }
        if (up)
        {
            if (!held.Remove(vk)) return CallNextHookEx(hook,code,message,data);
            releasing=true; // Freeze the simultaneously held chord on its first release.
            if (held.Count==0)
            {
                finished=true;
                PostUpdate(true);
            }
        }
        else if (held.Add(vk) && !releasing)
        {
            chord.Add(vk);
            PostUpdate(false);
        }
        return new IntPtr(1);
    }
    void PostUpdate(bool complete)
    {
        // Keep UI, registry and disk operations outside the low-level callback.
        var snapshot=chord.ToArray();
        owner.BeginInvoke(new Action(delegate {
            if (!disposed) notify(Shortcut.FromRecorded(snapshot),complete);
        }));
    }
    public void Dispose()
    {
        disposed=true;
        if (hook!=IntPtr.Zero) { UnhookWindowsHookEx(hook); hook=IntPtr.Zero; }
    }
}
