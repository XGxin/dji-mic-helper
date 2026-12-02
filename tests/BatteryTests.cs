using System;
using MicBattery;

internal static class BatteryTests
{
    static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }

    // Construct only the status envelope and fields under test. No hardware captures are embedded.
    static byte[] Status(int connected,params byte[] unitsAndFlags)
    {
        int records=unitsAndFlags.Length/2;
        byte[] frame=new byte[54+32*records];
        frame[0]=0x55; frame[1]=(byte)frame.Length; frame[2]=4;
        frame[4]=0x5a; frame[5]=2; frame[9]=0x5b; frame[10]=3; frame[11]=3;
        frame[12]=(byte)(frame.Length-16); frame[14]=3; frame[44]=(byte)connected;
        for(int i=0;i<records;i++)
        {
            int pos=52+32*i;
            frame[pos]=2; frame[pos+1]=unitsAndFlags[i*2]; frame[pos+5]=26;
            frame[pos+7]=unitsAndFlags[i*2+1];
        }
        frame[3]=(byte)Crc(frame,3,0x77,0x8c);
        int tail=Crc(frame,frame.Length-2,0x3692,0x8408);
        frame[frame.Length-2]=(byte)tail; frame[frame.Length-1]=(byte)(tail>>8);
        return frame;
    }
    static int Crc(byte[] data,int size,int crc,int poly)
    {
        for(int i=0;i<size;i++)
        {
            crc^=data[i];
            for(int n=0;n<8;n++) crc=(crc>>1)^((crc&1)==0 ? 0 : poly);
        }
        return crc;
    }
    static void Main()
    {
        UiLanguage.Select("zh-CN");
        int?[] expected={null,100,90,75,60,35,15,5};
        for(int i=0;i<8;i++) for(int charging=0;charging<2;charging++)
        {
            var parser=new DjiMicProtocol();
            var one=Status(2,2,(byte)(i*4+charging*2));
            parser.Feed(one,one.Length);
            Check(parser.Slots[0]==null && parser.Slots[1].EstimatedPercent==expected[i],"TX2 gauge");
            Check(parser.Slots[1].Charging==(charging==1),"charging");
        }
        var both=Status(3,2,24,1,18);
        for(int split=0;split<=both.Length;split++)
        {
            var parser=new DjiMicProtocol(); parser.Feed(both,split);
            var rest=new byte[both.Length-split];Array.Copy(both,split,rest,0,rest.Length);
            parser.Feed(rest,rest.Length);
            var reading=new BatteryReading();
            reading.AddTransmitters(parser.Slots,"");
            Check(reading.Lowest==15 && reading.Detail=="TX1 约 60% · 充电中"+Environment.NewLine+"TX2 约 15%","Chinese dual TX");
            UiLanguage.Select("en");
            Check(reading.Lowest==15 && reading.Detail=="TX1 ≈ 60% · charging"+Environment.NewLine+"TX2 ≈ 15%","live English battery switch");
            UiLanguage.Select("zh-CN");
            var empty=Status(0); parser.Feed(empty,empty.Length);
            Check(parser.Slots[0]==null && parser.Slots[1]==null,"clear disconnected slots");
        }
        both[59]^=4; var corrupt=new DjiMicProtocol();corrupt.Feed(both,both.Length);
        Check(corrupt.Slots==null,"reject corrupt checksum");
        var unknown=Status(1,1,0);corrupt.Feed(unknown,unknown.Length);
        var readingUnknown=new BatteryReading();
        readingUnknown.AddTransmitters(corrupt.Slots,"");
        Check(readingUnknown.Lowest==null && readingUnknown.Detail.Contains("未知"),"unknown is not zero");

        // Verify v2 command builder CRC-8, CRC-16 residue, and signed gain encoding
        byte[] rxGainCmd=DjiMicProtocol.BuildV2Command(0x1234, DjiMicProtocol.TargetRx, DjiMicProtocol.CmdRxGain, unchecked((byte)(sbyte)-6));
        Check(rxGainCmd.Length==22 && rxGainCmd[0]==0x55 && rxGainCmd[3]==0xFC, "v2 cmd header");
        Check(Crc(rxGainCmd, rxGainCmd.Length, 0x3692, 0x8408)==0, "v2 cmd crc16 residue");
        Check(rxGainCmd[12]==0x00 && rxGainCmd[13]==0x00 && rxGainCmd[16]==0x39 && rxGainCmd[19]==0xFA, "rx gain -6dB bytes");

        // Verify ACK accepted (0x00) and rejected (0xFF)
        var proto=new DjiMicProtocol();
        ushort lastSeq=0; byte lastAck=0xAA;
        proto.AckReceived+=delegate(ushort s, byte st) { lastSeq=s; lastAck=st; };
        byte[] ackOk=new byte[]{0x55,14,4,0,0x5a,2,0x34,0x12,0x80,0x5b,1,0x00,0,0};
        ackOk[3]=(byte)Crc(ackOk,3,0x77,0x8c);
        int ackCrc=Crc(ackOk,12,0x3692,0x8408); ackOk[12]=(byte)ackCrc; ackOk[13]=(byte)(ackCrc>>8);
        proto.Feed(ackOk, ackOk.Length);
        Check(lastSeq==0x1234 && lastAck==0x00, "ack accepted");

        byte[] ackRej=new byte[]{0x55,14,4,0,0x5a,2,0x35,0x12,0x80,0x5b,1,0xFF,0,0};
        ackRej[3]=(byte)Crc(ackRej,3,0x77,0x8c);
        ackCrc=Crc(ackRej,12,0x3692,0x8408); ackRej[12]=(byte)ackCrc; ackRej[13]=(byte)(ackCrc>>8);
        proto.Feed(ackRej, ackRej.Length);
        Check(lastSeq==0x1235 && lastAck==0xFF, "ack rejected");

        // Verify full status fields (gain, monitor gain, NC, low-cut, voice tone, clip, stereo, LEDs)
        byte[] full=Status(1, 1, 0x25); // battery=1, NC=1
        full[20]=0x28; // RX NC on + strong
        full[21]=0x05; // RX auto-off + stereo
        full[22]=unchecked((byte)(sbyte)-6); // RX gain -6 dB
        full[27]=4; // Monitor gain +4 dB
        full[48]=0x12; // plug-free + clip limiter
        full[52+6]=0x32; // strong NC + TX auto-off + LEDs OFF (0x02)
        full[52+8]=0x04; // clip
        full[52+9]=0x61; // low-cut (0x20) + Rich tone (0x40)
        int fullCrc=Crc(full, full.Length-2, 0x3692, 0x8408);
        full[full.Length-2]=(byte)fullCrc; full[full.Length-1]=(byte)(fullCrc>>8);
        proto.Feed(full, full.Length);
        Check(proto.Latest!=null && proto.Latest.RxGainDb==-6 && proto.Latest.MonitorGainDb==4, "signed gain decode");
        Check(proto.Latest.NoiseCancelEnabled && proto.Latest.StrongNoiseCancel, "nc decode");
        Check(proto.Latest.Stereo && proto.Latest.ClipLimiter && proto.Latest.PlugFreeSpeaker, "rx flags decode");
        Check(proto.Latest.LowCut==true && proto.Latest.MicLedsOn==false && proto.Slots[0].VoiceTone==1, "tx flags & tone decode");

        // Verify live audio level (tag 0x05) decode
        byte[] lvl=new byte[]{0x55,23,4,0,0x5a,2,0,0,0,0x5b,3,3,7,0,5,1,0,0,0,1,42,0,0};
        lvl[3]=(byte)Crc(lvl,3,0x77,0x8c);
        int lvlCrc=Crc(lvl,21,0x3692,0x8408); lvl[21]=(byte)lvlCrc; lvl[22]=(byte)(lvlCrc>>8);
        proto.Feed(lvl, lvl.Length);
        Check(proto.AudioLevels[0]==42, "vu level decode");

        Console.WriteLine("Battery tests passed.");
    }
}
