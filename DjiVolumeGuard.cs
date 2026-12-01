using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Correlate the confirmed receiver edge with endpoint notifications on either
// side of the WM_INPUT timestamp. Never write a cached volume just on a click.
internal sealed class DjiVolumeGuard : IDisposable
{
    internal struct Notice
    {
        internal int tick;
        internal Guid source;
        internal VolumeLevel before, after;
    }
    const int EarlyMs=65, LateMs=130;
    static readonly Guid ownContext=Guid.NewGuid();
    readonly Action<string> log;
    readonly Timer settle=new Timer {Interval=155};
    readonly List<Notice> history=new List<Notice>();
    ConcurrentQueue<Notice> incoming;
    IPlaybackEnumerator enumerator;
    AudioEndpoint endpoint;
    VolumeLevel last;
    int? attached;
    int? click, previousClick, foreign;
    string lastError;

    internal DjiVolumeGuard(Action<string> logger)
    {
        log=logger;
        settle.Tick+=delegate { settle.Stop(); Finish(); };
    }
    static int Age(int now,int then) { return unchecked(now-then); }
    static bool Near(int a,int b,int ms) { int delta=Age(a,b); return delta>=-ms && delta<=ms; }
    internal void Follow(bool connected)
    {
        if (!connected) { Clear(); return; }
        try
        {
            if(enumerator==null) enumerator=AudioEndpoint.Enumerator();
            if(endpoint!=null && endpoint.id==AudioEndpoint.DefaultId(enumerator)) { Drain(); return; }
            Clear();
            var queue=new ConcurrentQueue<Notice>();
            endpoint=new AudioEndpoint(enumerator,delegate(int t,Guid src,VolumeLevel level) {
                queue.Enqueue(new Notice {tick=t,source=src,after=level});
            });
            incoming=queue; last=endpoint.Read(); attached=Environment.TickCount; lastError=null;
            log("volume guard ready, playback="+last.scalar.ToString("P1")+" muted="+last.muted);
        }
        catch(Exception ex) { Fail(ex); }
    }
    void Clear()
    {
        settle.Stop(); click=null; previousClick=null; foreign=null; history.Clear(); incoming=null;
        if(endpoint!=null) { endpoint.Dispose(); endpoint=null; }
    }
    void Fail(Exception ex)
    {
        Clear();
        if(lastError!=ex.Message) { log("volume guard unavailable: "+ex.Message); lastError=ex.Message; }
    }
    void Drain()
    {
        Notice n;
        while(incoming.TryDequeue(out n))
        {
            n.before=last; last=n.after;
            if(!n.before.Same(n.after)) history.Add(n);
        }
        int now=Environment.TickCount;
        history.RemoveAll(nc=>Age(now,nc.tick)>600);
    }
    internal void OtherConsumerInput(int tick) { foreign=tick; }
    internal bool OtherChangeAfter(int pressTick)
    {
        if(incoming==null) return false;
        Drain();
        return history.Exists(n=>n.source!=ownContext && Age(n.tick,pressTick)>LateMs);
    }
    internal void Press(int tick)
    {
        if(endpoint==null) return;
        bool overlapping=previousClick.HasValue && Near(tick,previousClick.Value,EarlyMs+LateMs);
        previousClick=tick; click=null; settle.Stop();
        if(attached.HasValue && Age(tick,attached.Value)<EarlyMs) return;
        attached=null;
        if(overlapping || Age(Environment.TickCount,tick)>LateMs) return;
        click=tick; settle.Start();
    }
    // Multiple notifications may describe the same action (unmute, then
    // increase). Reject reversals, large jumps and mixed client contexts.
    internal static bool Match(List<Notice> history,int tick,int? foreignTick,out VolumeLevel before,out VolumeLevel after)
    {
        before=after=new VolumeLevel();
        if(foreignTick.HasValue && Near(foreignTick.Value,tick,LateMs+20)) return false;
        int count=0, increases=0;
        Guid source=Guid.Empty;
        foreach(var n in history)
        {
            int offset=Age(n.tick,tick);
            if(offset < -EarlyMs) continue;
            if(offset > LateMs || n.source==ownContext) return false;
            if(count==0) { before=n.before; source=n.source; }
            if(++count>2 || source!=n.source || n.after.scalar<n.before.scalar-0.00005f ||
                (!n.before.muted && n.after.muted)) return false;
            if(n.after.scalar>n.before.scalar+0.00005f && ++increases>1) return false;
            after=n.after;
        }
        if(count==0 || before.Same(after)) return false;
        float delta=after.scalar-before.scalar;
        bool smallStep=delta>0.00005f && delta<=0.026f;
        return smallStep || (Math.Abs(delta)<0.00005f && before.muted && !after.muted);
    }
    void Finish()
    {
        if(!click.HasValue || endpoint==null) return;
        int tick=click.Value; click=null;
        if(Age(Environment.TickCount,tick)>350) return;
        try
        {
            // A new default device must never inherit the old device's level.
            if(AudioEndpoint.DefaultId(enumerator)!=endpoint.id) { Follow(true); return; }
            Drain();
            VolumeLevel before,after;
            if(!Match(history,tick,foreign,out before,out after) || !endpoint.Read().Same(after))
            {
                var nearby=history.FindAll(n=>Near(n.tick,tick,300));
                log("volume guard skipped; nearby="+String.Join(", ",nearby.ConvertAll(n=>String.Format(
                    "{0}ms {1:P1}/{2} to {3:P1}/{4} context={5}",Age(n.tick,tick),
                    n.before.scalar,n.before.muted,n.after.scalar,n.after.muted,n.source))));
                return;
            }
            if(before.muted!=after.muted)
            {
                endpoint.SetMuted(before.muted,ownContext);
                after.muted=before.muted;
                if(!endpoint.Read().Same(after)) return;
            }
            if(Math.Abs(before.scalar-after.scalar)>=0.00005f)
                endpoint.SetScalar(before.scalar,ownContext);
            VolumeLevel readback=endpoint.Read();
            log(String.Format("volume guard {0}: {1:P1} -> {2:P1}; muted={3}",
                readback.Same(before) ? "restored" : "readback differs",after.scalar,readback.scalar,readback.muted));
        }
        catch(Exception ex) { Fail(ex); }
    }
    public void Dispose()
    {
        Clear(); settle.Dispose();
        if(enumerator!=null) { Marshal.ReleaseComObject(enumerator); enumerator=null; }
    }
}
