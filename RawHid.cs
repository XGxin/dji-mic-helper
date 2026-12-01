using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

internal static class RawHid
{
    const uint Error = 0xffffffff;
    const uint DeviceName = 0x20000007, Preparsed = 0x20000005;
    const int Success = 0x110000;

    [StructLayout(LayoutKind.Sequential)]
    struct DeviceList { public IntPtr handle; public uint type; }
    [StructLayout(LayoutKind.Sequential)]
    struct Registration { public ushort page, usage; public uint flags; public IntPtr window; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public uint type, size; public IntPtr device, param; }
    [DllImport("user32", SetLastError=true)]
    static extern uint GetRawInputDeviceList([Out] DeviceList[] list, ref uint count, uint size);
    [DllImport("user32", EntryPoint="GetRawInputDeviceInfoW", SetLastError=true)]
    static extern uint Info(IntPtr device, uint command, IntPtr buffer, ref uint size);
    [DllImport("user32", SetLastError=true)]
    static extern bool RegisterRawInputDevices(Registration[] registrations, uint count, uint size);
    [DllImport("user32", SetLastError=true)]
    static extern uint GetRawInputData(IntPtr input, uint command, IntPtr data, ref uint size, uint headerSize);
    [DllImport("hid")]
    static extern int HidP_GetCaps(byte[] preparsed, [Out] byte[] caps);
    [DllImport("hid")]
    static extern int HidP_GetButtonCaps(int type, [Out] byte[] caps, ref ushort count, byte[] preparsed);
    [DllImport("hid")]
    static extern uint HidP_MaxUsageListLength(int type, ushort page, byte[] preparsed);
    [DllImport("hid")]
    static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] usages,
                                     ref uint count, byte[] preparsed, byte[] report, uint length);
    [DllImport("user32")]
    internal static extern int GetMessageTime();

    internal sealed class Device
    {
        internal IntPtr handle;
        internal string path, collection;
        internal ushort page, usage, inputLength;
        internal byte[] preparsed;
        internal List<string> buttons = new List<string>();
        internal uint usageCapacity;
        internal string Decode(byte[] report)
        {
            if (usageCapacity == 0) return null;
            uint n = usageCapacity;
            ushort[] list = new ushort[n];
            int status = HidP_GetUsages(0, page, 0, list, ref n, preparsed, report, (uint)report.Length);
            if (status != Success) return "HidP status 0x" + status.ToString("X8");
            var active = new List<string>();
            for (int i = 0; i < n; i++) active.Add("0x" + list[i].ToString("X4"));
            return String.Join(",", active);
        }
    }
    static uint Size(Type t) { return (uint)Marshal.SizeOf(t); }
    static void Check(uint result) { if (result == Error) throw new Win32Exception(); }
    static byte[] DeviceInfo(IntPtr handle, uint command)
    {
        uint n = 0;
        Check(Info(handle, command, IntPtr.Zero, ref n));
        int scale = command == DeviceName ? 2 : 1;
        IntPtr p = Marshal.AllocHGlobal(checked((int)(n + 1) * scale));
        try
        {
            uint used = Info(handle, command, p, ref n);
            Check(used);
            byte[] data = new byte[checked((int)used * scale)];
            Marshal.Copy(p, data, 0, data.Length);
            return data;
        }
        finally { Marshal.FreeHGlobal(p); }
    }
    internal static List<Device> Enumerate(Action<string> error)
    {
        uint count = 0, size = Size(typeof(DeviceList));
        Check(GetRawInputDeviceList(null, ref count, size));
        var entries = new DeviceList[count + 8];
        count = (uint)entries.Length;
        uint used = GetRawInputDeviceList(entries, ref count, size);
        Check(used);
        var result = new List<Device>();
        for (int i = 0; i < used; i++)
        {
            if (entries[i].type != 2) continue;
            try
            {
                IntPtr h = entries[i].handle;
                string path = Encoding.Unicode.GetString(DeviceInfo(h, DeviceName)).TrimEnd('\0');
                if (path.IndexOf(@"#VID_2CA3&PID_4011&", StringComparison.OrdinalIgnoreCase) < 0) continue;
                byte[] pp = DeviceInfo(h, Preparsed), caps = new byte[64];
                int status = HidP_GetCaps(pp, caps);
                if (status != Success) throw new Exception("HidP_GetCaps " + status.ToString("X8"));
                var device = new Device { handle = h, path = path, preparsed = pp,
                    usage = BitConverter.ToUInt16(caps, 0), page = BitConverter.ToUInt16(caps, 2),
                    inputLength = BitConverter.ToUInt16(caps, 4) };
                int col = path.IndexOf("&COL", StringComparison.OrdinalIgnoreCase);
                device.collection = col < 0 ? path : path.Substring(col + 1, 5).ToUpperInvariant();
                ushort n = BitConverter.ToUInt16(caps, 46);
                if (n > 0)
                {
                    byte[] fields = new byte[n * 72];
                    if (HidP_GetButtonCaps(0, fields, ref n, pp) == Success)
                        for (int j = 0; j < n; j++)
                        {
                            int p = j * 72;
                            string range = BitConverter.ToUInt16(fields, p + 56).ToString("X4");
                            if (fields[p + 12] != 0) range += "-" + BitConverter.ToUInt16(fields, p + 58).ToString("X4");
                            device.buttons.Add(String.Format("id={0:X2} page={1:X4} usage={2}", fields[p+2], BitConverter.ToUInt16(fields,p), range));
                        }
                }
                device.usageCapacity = HidP_MaxUsageListLength(0, device.page, pp);
                result.Add(device);
            }
            catch (Exception ex) { error(ex.Message); }
        }
        return result;
    }
    internal static void Subscribe(IntPtr window, Device device)
    {
        Subscribe(window, device.page, device.usage);
    }
    internal static void Subscribe(IntPtr window, ushort page, ushort usage)
    {
        var registrations = new[] { new Registration { page=page, usage=usage,
            flags=0x100 | 0x2000, window=window } }; // INPUTSINK and DEVNOTIFY
        if (!RegisterRawInputDevices(registrations, 1, Size(typeof(Registration)))) throw new Win32Exception();
    }
    internal static void Receive(IntPtr input, Dictionary<IntPtr,Device> devices, Action<Device,byte[]> deliver,
                                 Action otherHid=null)
    {
        uint hs = Size(typeof(Header)), n = 0;
        Check(GetRawInputData(input, 0x10000003, IntPtr.Zero, ref n, hs));
        if (n < hs + 8) return;
        IntPtr p = Marshal.AllocHGlobal(checked((int)n));
        try
        {
            uint used = GetRawInputData(input, 0x10000003, p, ref n, hs);
            Check(used);
            var hdr = (Header)Marshal.PtrToStructure(p, typeof(Header));
            Device device;
            if (hdr.type != 2) return;
            if (!devices.TryGetValue(hdr.device, out device))
            {
                if (otherHid!=null) otherHid();
                return;
            }
            int width = Marshal.ReadInt32(p, (int)hs), count = Marshal.ReadInt32(p, (int)hs+4);
            if (width <= 0 || count < 1 || (long)width * count > (long)used - hs - 8)
                throw new InvalidOperationException("Invalid RAWHID length");
            for (int i = 0; i < count; i++)
            {
                byte[] report = new byte[width];
                Marshal.Copy(IntPtr.Add(p, (int)hs + 8 + width * i), report, 0, width);
                deliver(device, report);
            }
        }
        finally { Marshal.FreeHGlobal(p); }
    }
}
