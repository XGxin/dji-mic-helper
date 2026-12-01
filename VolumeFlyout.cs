using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The Win11 shell reuses a small bottom-centred window for its hardware
// indicator. Clip that window while it presents a DJI press, then return it
// to Explorer. The guard process also removes our clip if the tray app dies.
internal sealed class VolumeFlyout : IDisposable
{
    const string HostClass="XamlExplorerHostIslandWindow";
    const string Bridge="Windows.UI.Composition.DesktopWindowContentBridge";
    const string Marker="DjiMicVoice.FlyoutClip.Owner";
    readonly int pid=Process.GetCurrentProcess().Id;
    readonly Timer timer=new Timer {Interval=20};
    readonly Action<string> log;
    readonly Func<int,bool> otherVolumeChange;
    Process guard;
    IntPtr clipped;
    int pressed;
    bool seenVisible;

    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string cls,string title);
    [DllImport("user32")] static extern IntPtr GetShellWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
    [DllImport("user32")] static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr hwnd,[Out] int[] rect);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32")] static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern bool SetProp(IntPtr hwnd,string key,IntPtr value);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr GetProp(IntPtr hwnd,string key);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr hwnd,string key);
    [DllImport("gdi32")] static extern IntPtr CreateRectRgn(int left,int top,int right,int bottom);
    [DllImport("gdi32")] static extern bool SetRectRgn(IntPtr region,int left,int top,int right,int bottom);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32")] static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
    [DllImport("user32")] static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);

    internal VolumeFlyout(Action<string> logger,Func<int,bool> otherChange)
    {
        log=logger; otherVolumeChange=otherChange; timer.Tick+=delegate { Poll(); };
    }
    static bool InShell(IntPtr hwnd)
    {
        uint shell,window;
        GetWindowThreadProcessId(GetShellWindow(),out shell);
        GetWindowThreadProcessId(hwnd,out window);
        return shell!=0 && shell==window;
    }
    static IntPtr FindIndicator()
    {
        IntPtr found=IntPtr.Zero, candidate=IntPtr.Zero;
        while((candidate=FindWindowEx(IntPtr.Zero,candidate,HostClass,null))!=IntPtr.Zero)
        {
            const int required=0x08000088; // NOACTIVATE | TOOLWINDOW | TOPMOST
            if((GetWindowLongW(candidate,-20)&required)!=required || !InShell(candidate) ||
               FindWindowEx(candidate,IntPtr.Zero,Bridge,null)==IntPtr.Zero) continue;
            int[] r=new int[4];
            if(!GetWindowRect(candidate,r)) continue;
            Rectangle screen=Screen.FromHandle(candidate).Bounds;
            int w=r[2]-r[0], h=r[3]-r[1], margin=screen.Bottom-r[3];
            if(h<20 || h>screen.Height/8 || w<2*h || w>6*h ||
               Math.Abs((long)r[0]+r[2]-2L*screen.Left-screen.Width)>h ||
               margin<0 || margin>3*h) continue;
            if(found!=IntPtr.Zero) return IntPtr.Zero;
            found=candidate;
        }
        return found;
    }
    static bool Restore(IntPtr h,int owner)
    {
        if(GetProp(h,Marker)!=new IntPtr(owner)) return true;
        IntPtr probe=CreateRectRgn(0,0,0,0);
        if(probe==IntPtr.Zero) return false;
        try
        {
            // Only replace our own empty region. Respect later Shell changes.
            if(GetWindowRgn(h,probe)==1 && SetWindowRgn(h,IntPtr.Zero,true)==0) return false;
            RemoveProp(h,Marker); return true;
        }
        finally { DeleteObject(probe); }
    }
    static void Recover(int owner)
    {
        IntPtr h=IntPtr.Zero;
        while((h=FindWindowEx(IntPtr.Zero,h,HostClass,null))!=IntPtr.Zero)
        {
            IntPtr marker=GetProp(h,Marker);
            if(marker!=IntPtr.Zero && (owner==0 || marker==new IntPtr(owner)) && InShell(h))
                Restore(h,marker.ToInt32());
        }
    }
    internal static void GuardParent(int parent)
    {
        try { using(var p=Process.GetProcessById(parent)) p.WaitForExit(); }
        catch(ArgumentException) { /* The parent already exited. */ }
        Recover(parent);
    }
    internal void Prepare()
    {
        if(guard!=null && !guard.HasExited) return;
        Recover(0); // Single-instance mutex is already held.
        if(guard!=null) guard.Dispose();
        try
        {
            guard=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--flyout-guard "+pid) {
                UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden });
        }
        catch(System.ComponentModel.Win32Exception ex) { guard=null; log("flyout guard: "+ex.Message); }
    }
    internal void Press(int tick)
    {
        if(guard==null || guard.HasExited || unchecked(Environment.TickCount-tick)>200) return;
        pressed=tick;
        if(!timer.Enabled) seenVisible=false;
        timer.Start(); Poll();
    }
    void Poll()
    {
        int age=unchecked(Environment.TickCount-pressed);
        if(clipped==IntPtr.Zero)
        {
            if(age>250) { timer.Stop(); log("flyout: no matching window"); return; }
            IntPtr h=FindIndicator();
            if(h==IntPtr.Zero || IsHungAppWindow(h)) return;
            if(GetProp(h,Marker)!=IntPtr.Zero) return;
            IntPtr region=CreateRectRgn(0,0,0,0);
            if(region==IntPtr.Zero) return;
            try
            {
                if(GetWindowRgn(h,region)!=0) return; // Existing custom shape belongs to another client.
                if(!SetRectRgn(region,0,0,0,0)) return;
                if(!SetProp(h,Marker,new IntPtr(pid))) return;
                if(SetWindowRgn(h,region,true)==0) { RemoveProp(h,Marker); return; }
                clipped=h; region=IntPtr.Zero; // User32 owns the region on success.
            }
            finally { if(region!=IntPtr.Zero) DeleteObject(region); }
            log("flyout clipped hwnd="+h.ToString("X")+" after="+age+"ms");
        }
        if(GetProp(clipped,Marker)!=new IntPtr(pid) || otherVolumeChange(pressed)) { Stop(); return; }
        bool visible=IsWindowVisible(clipped);
        if(visible) seenVisible=true;
        if((!visible && age>(seenVisible ? 150 : 500)) || age>5000) Stop();
    }
    internal void OtherConsumer(int tick)
    {
        if(timer.Enabled && unchecked(tick-pressed)>=0) Stop();
    }
    internal void Stop()
    {
        if(clipped!=IntPtr.Zero)
        {
            if(!Restore(clipped,pid)) return; // Retry on the next timer tick.
            log("flyout released; shell showed="+seenVisible);
        }
        clipped=IntPtr.Zero; timer.Stop(); seenVisible=false;
    }
    public void Dispose()
    {
        Stop(); timer.Dispose();
        if(guard!=null) guard.Dispose(); // Guard exits with its parent, even on abnormal termination.
    }
}
