using System;
using System.Runtime.InteropServices;

// Windows Core Audio: only the default playback endpoint for the Console role.
[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPlaybackEnumerator
{
    void EnumAudioEndpoints(int flow, uint state, out IntPtr collection);
    void GetDefaultAudioEndpoint(int flow, int role, out IPlaybackDevice device);
}
[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPlaybackDevice
{
    void Activate(ref Guid iid, uint context, IntPtr parameters, [MarshalAs(UnmanagedType.Interface)] out IPlaybackVolume volume);
    void OpenPropertyStore(uint access, out IntPtr store);
    void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
}
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPlaybackVolume
{
    void RegisterControlChangeNotify(IVolumeNotice callback);
    void UnregisterControlChangeNotify(IVolumeNotice callback);
    void GetChannelCount(out uint count);
    void SetMasterVolumeLevel(float db, ref Guid context);
    void SetMasterVolumeLevelScalar(float value, ref Guid context);
    void GetMasterVolumeLevel(out float db);
    void GetMasterVolumeLevelScalar(out float value);
    void SetChannelVolumeLevel(uint channel,float db,ref Guid context);
    void SetChannelVolumeLevelScalar(uint channel,float value,ref Guid context);
    void GetChannelVolumeLevel(uint channel,out float db);
    void GetChannelVolumeLevelScalar(uint channel,out float value);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool muted,ref Guid context);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
}
[ComVisible(true), Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IVolumeNotice
{
    [PreserveSig] int OnNotify(IntPtr data);
}

internal struct VolumeLevel
{
    internal float scalar;
    internal bool muted;
    internal bool Same(VolumeLevel other) { return muted==other.muted && Math.Abs(scalar-other.scalar)<0.00005f; }
}
[ComVisible(true), ClassInterface(ClassInterfaceType.None)]
public sealed class VolumeNotice : IVolumeNotice
{
    [StructLayout(LayoutKind.Sequential)]
    struct Notice { public Guid source; public int mute; public float master; }
    readonly Action<int,Guid,VolumeLevel> deliver;
    internal VolumeNotice(Action<int,Guid,VolumeLevel> listener) { deliver=listener; }
    public int OnNotify(IntPtr data)
    {
        if (data==IntPtr.Zero) return 0;
        int tick=Environment.TickCount;
        var n=(Notice)Marshal.PtrToStructure(data,typeof(Notice));
        deliver(tick,n.source,new VolumeLevel { scalar=n.master, muted=n.mute!=0 });
        return 0;
    }
}
internal sealed class AudioEndpoint : IDisposable
{
    IPlaybackVolume volume;
    VolumeNotice listener;
    internal readonly string id;
    internal static IPlaybackEnumerator Enumerator()
    {
        var clsid=new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        return (IPlaybackEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid));
    }
    internal static string DefaultId(IPlaybackEnumerator enumerator)
    {
        IPlaybackDevice device;
        enumerator.GetDefaultAudioEndpoint(0,0,out device);
        try { string id; device.GetId(out id); return id; }
        finally { Marshal.ReleaseComObject(device); }
    }
    internal AudioEndpoint(IPlaybackEnumerator enumerator, Action<int,Guid,VolumeLevel> notices)
    {
        IPlaybackDevice device;
        enumerator.GetDefaultAudioEndpoint(0,0,out device);
        try
        {
            device.GetId(out id);
            Guid iid=typeof(IPlaybackVolume).GUID;
            device.Activate(ref iid,23,IntPtr.Zero,out volume);
            var cb=new VolumeNotice(notices);
            volume.RegisterControlChangeNotify(cb);
            listener=cb;
        }
        catch { Dispose(); throw; }
        finally { Marshal.ReleaseComObject(device); }
    }
    internal VolumeLevel Read()
    {
        var level=new VolumeLevel();
        volume.GetMasterVolumeLevelScalar(out level.scalar);
        volume.GetMute(out level.muted);
        return level;
    }
    internal void SetScalar(float value, Guid context) { volume.SetMasterVolumeLevelScalar(value,ref context); }
    internal void SetMuted(bool muted, Guid context) { volume.SetMute(muted,ref context); }
    public void Dispose()
    {
        if(volume==null) return;
        try { if(listener!=null) volume.UnregisterControlChangeNotify(listener); }
        catch(COMException) { /* An invalidated endpoint has already lost its listeners. */ }
        finally { Marshal.ReleaseComObject(volume); volume=null; listener=null; }
    }
}
