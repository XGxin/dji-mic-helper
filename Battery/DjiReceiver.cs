// Adapted from the Voltide DJI receiver implementation. See THIRD-PARTY-NOTICES.md.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;


namespace MicBattery
{
    internal sealed class DjiReceiver
    {
        private const string InstancePrefix = @"USB\VID_2CA3&PID_4011&MI_06";
        private const byte StatusPipe = 0x86;
        private const byte CommandPipe = 0x06;
        private const uint PipeTransferTimeout = 3;
        public readonly string Id;
        public readonly string Path;

        private DjiReceiver(string id, string path) { Id = id; Path = path; }

        public static List<DjiReceiver> Present()
        {
            List<DjiReceiver> found = new List<DjiReceiver>();
            using (RegistryKey root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + InstancePrefix))
            {
                if (root == null) return found;
                foreach (string instance in root.GetSubKeyNames())
                {
                    string id = InstancePrefix + @"\" + instance;
                    uint node;
                    if (CM_Locate_DevNodeW(out node, id, 0) != 0) continue;
                    string path = null;
                    using (RegistryKey parameters = root.OpenSubKey(instance + @"\Device Parameters"))
                    {
                        if (parameters != null)
                        {
                            object value = parameters.GetValue("DeviceInterfaceGUIDs") ?? parameters.GetValue("DeviceInterfaceGUID");
                            string[] guids = value as string[] ?? new string[] { value as string };
                            foreach (string text in guids)
                            {
                                Guid guid;
                                if (!Guid.TryParse(text, out guid)) continue;
                                path = PublishedPath(id, guid);
                                if (path != null) break;
                            }
                        }
                    }
                    found.Add(new DjiReceiver(id, path));
                }
            }
            return found;
        }

        private static string PublishedPath(string id, Guid guid)
        {
            uint size;
            if (CM_Get_Device_Interface_List_SizeW(out size, ref guid, id, 0) != 0 || size < 2) return null;
            char[] list = new char[size];
            if (CM_Get_Device_Interface_ListW(ref guid, id, list, size, 0) != 0) return null;
            int end = Array.IndexOf(list, '\0');
            return end > 0 ? new string(list, 0, end) : null;
        }

        public DjiMicProtocol ReadStatus()
        {
            var decoder = new DjiMicProtocol();
            Stopwatch watch = Stopwatch.StartNew();
            ReadPackets(() => watch.ElapsedMilliseconds < 1600 && decoder.Slots == null, decoder.Feed, null);
            return decoder;
        }

        // The callback receives a borrowed buffer valid only until it returns.
        internal void ReadPackets(Func<bool> keepReading, Action<byte[],int> receive, Action<byte[]> configuration)
        {
            IntPtr file = CreateFile(Path, 0xC0000000u,
                FileShare.ReadWrite, IntPtr.Zero, FileMode.Open,
                FileOptions.Asynchronous, IntPtr.Zero);
            if (file == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                IntPtr usb;
                if (!WinUsb_Initialize(file, out usb)) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    uint timeout = 200;
                    if (!WinUsb_SetPipePolicy(usb, StatusPipe, PipeTransferTimeout, 4, ref timeout))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    if (configuration != null)
                    {
                        byte[] descriptor = new byte[9];
                        uint size;
                        if (!WinUsb_GetDescriptor(usb, 2, 0, 0, descriptor, (uint)descriptor.Length, out size))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        if (size != 9 || descriptor[1] != 2) throw new IOException("Invalid USB configuration header");
                        descriptor = new byte[BitConverter.ToUInt16(descriptor, 2)];
                        if (!WinUsb_GetDescriptor(usb, 2, 0, 0, descriptor, (uint)descriptor.Length, out size))
                            throw new Win32Exception(Marshal.GetLastWin32Error());
                        if (size < 9 || size != descriptor.Length) throw new IOException("Incomplete USB configuration");
                        configuration(descriptor);
                    }
                    byte[] data = new byte[1024];
                    while (keepReading())
                    {
                        uint received;
                        if (!WinUsb_ReadPipe(usb, StatusPipe, data, (uint)data.Length, out received, IntPtr.Zero))
                        {
                            int error = Marshal.GetLastWin32Error();
                            if (error == 121 || error == 1460) continue;
                            throw new Win32Exception(error);
                        }
                        if (received != 0) receive(data, (int)received);
                    }
                }
                finally { WinUsb_Free(usb); }
            }
            finally { CloseHandle(file); }
        }

        // Bidirectional session on a single WinUSB handle: drains outgoing commands on 0x06 and reads 0x86 continuously.
        internal void RunSession(Func<bool> keepRunning, Func<byte[]> dequeueOutgoing, Action<byte[], int> receive,
                                 Action<string> onWriteError)
        {
            IntPtr file = CreateFile(Path, 0xC0000000u,
                FileShare.ReadWrite, IntPtr.Zero, FileMode.Open,
                FileOptions.Asynchronous, IntPtr.Zero);
            if (file == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                IntPtr usb;
                if (!WinUsb_Initialize(file, out usb)) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    uint readTimeout = 90;
                    uint writeTimeout = 500;
                    if (!WinUsb_SetPipePolicy(usb, StatusPipe, PipeTransferTimeout, 4, ref readTimeout))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    if (!WinUsb_SetPipePolicy(usb, CommandPipe, PipeTransferTimeout, 4, ref writeTimeout))
                        throw new Win32Exception(Marshal.GetLastWin32Error());

                    byte[] data = new byte[1024];
                    while (keepRunning())
                    {
                        byte[] outgoing;
                        while (keepRunning() && (outgoing = dequeueOutgoing()) != null)
                        {
                            uint written;
                            if (!WinUsb_WritePipe(usb, CommandPipe, outgoing, (uint)outgoing.Length, out written, IntPtr.Zero)
                                || written != outgoing.Length)
                            {
                                int werr = Marshal.GetLastWin32Error();
                                if (onWriteError != null) onWriteError("WinUSB write error " + werr);
                            }
                        }

                        uint received;
                        if (!WinUsb_ReadPipe(usb, StatusPipe, data, (uint)data.Length, out received, IntPtr.Zero))
                        {
                            int error = Marshal.GetLastWin32Error();
                            if (error == 121 || error == 1460) continue;
                            throw new Win32Exception(error);
                        }
                        if (received != 0) receive(data, (int)received);
                    }
                }
                finally { WinUsb_Free(usb); }
            }
            finally { CloseHandle(file); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(string path, uint access, FileShare share, IntPtr security, FileMode mode, FileOptions options, IntPtr template);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Locate_DevNodeW(out uint node, string instance, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid guid, string instance, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_Interface_ListW(ref Guid guid, string instance, [Out] char[] list, uint length, uint flags);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_Initialize(IntPtr file, out IntPtr usb);
        [DllImport("winusb.dll")]
        private static extern bool WinUsb_Free(IntPtr usb);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_SetPipePolicy(IntPtr usb, byte pipe, uint policy, uint length, ref uint value);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_GetDescriptor(IntPtr usb, byte type, byte index, ushort language,
            [Out] byte[] buffer, uint length, out uint received);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_ReadPipe(IntPtr usb, byte pipe, [Out] byte[] data, uint length, out uint received, IntPtr overlapped);
        [DllImport("winusb.dll", SetLastError = true)]
        private static extern bool WinUsb_WritePipe(IntPtr usb, byte pipe, byte[] data, uint length, out uint written, IntPtr overlapped);
    }
}
