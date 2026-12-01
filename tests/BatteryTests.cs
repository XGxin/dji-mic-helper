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
        Console.WriteLine("Battery tests passed.");
    }
}
