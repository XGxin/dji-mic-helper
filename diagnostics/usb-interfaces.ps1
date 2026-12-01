param([string]$SaveDescriptor)
$ErrorActionPreference = 'Stop'
# Query the composite device's parent hub. MI_06's WinUSB descriptor is scoped to that function.
if (-not ('DjiHubQuery' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
public static class DjiHubQuery {
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern uint CM_Get_Device_Interface_List_SizeW(out uint n, ref Guid g, string node, uint flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
    static extern uint CM_Get_Device_Interface_ListW(ref Guid g, string node, [Out] char[] list, uint size, uint flags);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr sa,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool DeviceIoControl(SafeFileHandle handle,uint code,byte[] input,int inSize,[Out] byte[] output,int outSize,out int used,IntPtr async);
    static byte[] Descriptor(SafeFileHandle hub,int port,int type,int size) {
        byte[] req=new byte[12+size], answer=new byte[req.Length];
        Array.Copy(BitConverter.GetBytes(port),req,4);
        req[4]=0x80; req[5]=6; req[7]=(byte)type;
        Array.Copy(BitConverter.GetBytes((ushort)size),0,req,10,2);
        int used;
        if(!DeviceIoControl(hub,0x220410,req,req.Length,answer,answer.Length,out used,IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if(used!=answer.Length || answer[13]!=type) throw new InvalidOperationException("Incomplete USB descriptor");
        byte[] data=new byte[size]; Array.Copy(answer,12,data,0,size); return data;
    }
    public static byte[] Read(string parent,int port) {
        Guid g=new Guid("f18a0e88-c30c-11d0-8815-00a0c906bed8"); uint n;
        if(CM_Get_Device_Interface_List_SizeW(out n,ref g,parent,0)!=0 || n<2) throw new Exception("Parent hub unavailable");
        char[] list=new char[n];
        if(CM_Get_Device_Interface_ListW(ref g,parent,list,n,0)!=0) throw new Exception("Cannot enumerate hub path");
        string path=new string(list,0,Array.IndexOf(list,'\0'));
        using(var hub=CreateFile(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)) {
            if(hub.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            byte[] device=Descriptor(hub,port,1,18);
            if(BitConverter.ToUInt16(device,8)!=0x2ca3 || BitConverter.ToUInt16(device,10)!=0x4011)
                throw new Exception("Port no longer contains the expected DJI receiver");
            byte[] config=Descriptor(hub,port,2,9);
            return Descriptor(hub,port,2,BitConverter.ToUInt16(config,2));
        }
    }
}
'@
}
$devices = @(Get-PnpDevice -PresentOnly | Where-Object InstanceId -like 'USB\VID_2CA3&PID_4011\*')
if ($devices.Count -ne 1) { throw 'Expected one DJI USB composite receiver' }
$id = $devices[0].InstanceId
$parent = (Get-PnpDeviceProperty -InstanceId $id -KeyName 'DEVPKEY_Device_Parent').Data
$port = (Get-PnpDeviceProperty -InstanceId $id -KeyName 'DEVPKEY_Device_Address').Data
$data = [DjiHubQuery]::Read($parent,$port)
if ($SaveDescriptor) { [IO.File]::WriteAllBytes($SaveDescriptor,$data) }
$iface = $null
for ($p=0; $p -lt $data.Length; $p += $n) {
    $n = $data[$p]
    if ($n -lt 2 -or $p+$n -gt $data.Length) { throw 'Invalid USB descriptor length' }
    switch ($data[$p+1]) {
        4 {
            if ($iface) { $iface }
            $iface = [pscustomobject]@{Interface=$data[$p+2]; Alternate=$data[$p+3];
                USBClass=('{0:X2}/{1:X2}/{2:X2}' -f $data[$p+5],$data[$p+6],$data[$p+7]); Endpoints=@()}
        }
        5 {
            if ($iface) { $iface.Endpoints += ('0x{0:X2} {1}' -f $data[$p+2],@('Control','Iso','Bulk','Interrupt')[($data[$p+3] -band 3)]) }
        }
    }
}
if ($iface) { $iface }
