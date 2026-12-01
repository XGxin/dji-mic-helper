using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal sealed class Shortcut
{
    // This project is built x64. INPUT contains an 8-byte header and a 32-byte union.
    [StructLayout(LayoutKind.Explicit, Size=40)]
    internal struct Input
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort vk;
        [FieldOffset(10)] public ushort scan;
        [FieldOffset(12)] public uint flags;
    }
    [DllImport("user32", SetLastError=true)]
    static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32")]
    static extern short GetAsyncKeyState(int key);
    [DllImport("user32")]
    static extern uint MapVirtualKeyEx(uint code, uint mode, IntPtr layout);
    [DllImport("user32")]
    static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32")]
    static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr pid);

    static readonly Dictionary<string,ushort> aliases = new Dictionary<string,ushort>(StringComparer.OrdinalIgnoreCase) {
        {"Ctrl",0xA2},{"LCtrl",0xA2},{"RCtrl",0xA3},{"右Ctrl",0xA3},{"左Ctrl",0xA2},
        {"Shift",0xA0},{"LShift",0xA0},{"RShift",0xA1},{"Alt",0xA4},{"LAlt",0xA4},{"RAlt",0xA5},
        {"Win",0x5B},{"LWin",0x5B},{"RWin",0x5C},{"/",0xBF},{",",0xBC},{".",0xBE},
        {";",0xBA},{"'",0xDE},{"[",0xDB},{"]",0xDD},{"\\",0xDC},{"-",0xBD},{"=",0xBB},{"Backtick",0xC0}
    };
    readonly List<ushort> codes;
    // Only retained if Windows accepts part of the batch and cleanup also fails.
    readonly List<Input> pending = new List<Input>();
    Shortcut(List<ushort> keys) { codes=keys; }
    static bool IsModifier(ushort vk)
    {
        return (vk>=0xA0 && vk<=0xA5) || vk==0x5B || vk==0x5C;
    }
    internal static Shortcut FromRecorded(ushort[] values)
    {
        var keys=new List<ushort>(values);
        var ordered=keys.FindAll(IsModifier);
        ordered.AddRange(keys.FindAll(delegate(ushort vk) { return !IsModifier(vk); }));
        return new Shortcut(ordered);
    }
    static string KeyName(ushort vk)
    {
        switch (vk)
        {
            case 0x0D: return "Enter";
            case 0xA0: return "LShift"; case 0xA1: return "RShift";
            case 0xA2: return "LCtrl"; case 0xA3: return "RCtrl";
            case 0xA4: return "LAlt"; case 0xA5: return "RAlt";
        }
        if (vk>=0x30 && vk<=0x39) return ((char)vk).ToString();
        foreach (var alias in aliases) if (alias.Value==vk && alias.Key!="Win") return alias.Key;
        return Enum.GetName(typeof(Keys),(int)vk) ?? "0x"+vk.ToString("X2");
    }
    internal string Name { get { return String.Join(" + ",codes.ConvertAll(KeyName)); } }
    internal string KeyValues
    {
        get { return String.Join(" + ",codes.ConvertAll(vk=>"0x"+vk.ToString("X2"))); }
    }
    internal static Shortcut Parse(string text)
    {
        var modifiers = new List<ushort>();
        var others = new List<ushort>();
        foreach (string part in (text ?? "").Split('+'))
        {
            string token=part.Trim();
            ushort vk;
            Keys key;
            if (token.Length == 1 && token[0] >= '0' && token[0] <= '9') vk=token[0];
            else if (!aliases.TryGetValue(token, out vk))
            {
                if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                    ushort.TryParse(token.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out vk)) {}
                else if (Enum.TryParse<Keys>(token, true, out key) && Enum.IsDefined(typeof(Keys), key) && (int)key <= 254)
                    vk=(ushort)key;
                else throw new FormatException(UiLanguage.Format("UnknownKey",token));
            }
            if (vk == 0x10) vk=0xA0;
            if (vk == 0x11) vk=0xA2;
            if (vk == 0x12) vk=0xA4;
            if (vk < 8 || vk > 254 || modifiers.Contains(vk) || others.Contains(vk))
                throw new FormatException(UiLanguage.Format("DuplicateKey",token));
            if (IsModifier(vk)) modifiers.Add(vk);
            else others.Add(vk);
        }
        modifiers.AddRange(others);
        return new Shortcut(modifiers);
    }
    internal Input[] Sequence()
    {
        IntPtr layout = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero));
        var events = new Input[codes.Count*2];
        for (int i=0; i<codes.Count; i++)
        {
            ushort vk = codes[i];
            uint scan = MapVirtualKeyEx(vk,4,layout);
            var input = new Input { type=1, vk=vk, scan=(ushort)(scan & 255), flags=(scan >> 8) == 0xE0 ? 1u : 0u };
            events[i]=input;
            input.flags |= 2;
            events[events.Length-1-i]=input;
        }
        return events;
    }
    internal bool Release()
    {
        if (pending.Count == 0) return true;
        uint released=SendInput((uint)pending.Count,pending.ToArray(),40);
        pending.RemoveRange(0,(int)released);
        return pending.Count == 0;
    }
    internal void Tap()
    {
        if (!Release()) throw new InvalidOperationException(UiLanguage.Get("ReleasePending"));
        foreach (int k in new int[]{0x10,0x11,0x12,0x5B,0x5C})
            if (GetAsyncKeyState(k)<0) throw new InvalidOperationException(UiLanguage.Get("ModifierBusy"));
        foreach (ushort k in codes)
            if (GetAsyncKeyState(k)<0) throw new InvalidOperationException(UiLanguage.Get("ShortcutBusy"));
        Input[] events = Sequence();
        uint sent=SendInput((uint)events.Length,events,40);
        if (sent == events.Length) return;
        int error=Marshal.GetLastWin32Error();
        int held=Math.Min((int)sent,events.Length-(int)sent);
        for (int i=events.Length-held; i<events.Length; i++) pending.Add(events[i]);
        Release();
        throw new InvalidOperationException(UiLanguage.Format("SendFailed",sent,events.Length,error));
    }
}

internal sealed class ClickDetector
{
    bool down;
    internal bool Accept(byte[] report)
    {
        if (report.Length != 3 || report[0] != 6) return false;
        bool active = (report[1] & 1) != 0; // Verified 06-01-00: Consumer Volume Increment
        bool click = active && !down;
        down=active;
        return click;
    }
}
