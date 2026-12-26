using System.IO;
using System.Runtime.InteropServices;

namespace IRLMMO.Desktop;

internal enum CueBus { Ui, Combat, World }

// Low-latency polyphonic mixer. All short Android cues are imported as stereo PCM at 44.1 kHz.
internal sealed class CueMixer : IDisposable
{
    const int Frames=441;
    [StructLayout(LayoutKind.Sequential,Pack=2)] struct Format {public ushort Tag,Channels;public uint Rate,Bytes;public ushort Align,Bits,Extra;}
    [StructLayout(LayoutKind.Sequential)] struct Header {public IntPtr Data;public uint Size,Recorded;public IntPtr User;public uint Flags,Loops;public IntPtr Next,Reserved;}
    [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr handle,uint device,ref Format format,IntPtr cb,IntPtr instance,uint flags);
    [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr handle,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr handle,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr handle,IntPtr header,int size);
    [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr handle);
    internal static short[] Read(string path)
    {
        if(path is "night_crickets" or "day_birds"){
            bool night=path=="night_crickets";
            var pcm=new short[2*Rate];
            for(int i=0;i<Rate;i++){
                double t=i/(double)Rate,x=night?t%.47%.095:t%.32,duration=night?.046:.16;
                double wave=night?4230:2900+250*Math.Sin(t*19)-2250*x;
                if(x>=duration||night&&t%.47>.28)continue;
                pcm[2*i]=pcm[2*i+1]=(short)(Math.Sin(2*Math.PI*wave*x)*Math.Pow(Math.Sin(Math.PI*x/duration),2)*Math.Sin(Math.PI*t)*(night?1150:1750));
            }
            return pcm;
        }
        using var reader=new BinaryReader(MediaArchive.Open("audio/"+path));
        if(reader.ReadUInt32()!=0x46464952)throw new InvalidDataException(path);
        reader.BaseStream.Position=8;
        if(reader.ReadUInt32()!=0x45564157)throw new InvalidDataException(path);
        bool valid=false;
        while(reader.BaseStream.Position+8<=reader.BaseStream.Length){
            uint tag=reader.ReadUInt32();int size=reader.ReadInt32();
            if(size<0||size>reader.BaseStream.Length-reader.BaseStream.Position)throw new InvalidDataException(path);
            if(tag==0x20746d66&&size>=16){
                long start=reader.BaseStream.Position;
                valid=reader.ReadUInt16()==1&&reader.ReadUInt16()==2&&reader.ReadInt32()==Rate&&
                    reader.ReadInt32()==4*Rate&&reader.ReadUInt16()==4&&reader.ReadUInt16()==16;
                reader.BaseStream.Position=start;
            }
            if(tag==0x61746164&&valid&&size>0&&size%4==0){var data=reader.ReadBytes(size);var pcm=new short[size/2];Buffer.BlockCopy(data,0,pcm,0,pcm.Length*2);return pcm;}
            reader.BaseStream.Position+=size+(size&1);
        }
        throw new InvalidDataException(path);
    }
    const int Rate=44100,BlockCount=6,FadeIn=44,FadeOut=176;
    const uint CallbackEvent=0x50000;
    const int InQueue=0x10;
    internal const int Ceiling=24000;
    sealed class Voice(short[] samples,double gain,double pitch,int priority,CueBus bus,int delay,double volume)
    {
        internal readonly short[] Data=samples;
        internal readonly double Gain=gain,Pitch=pitch;
        internal double Volume=volume;
        internal int Ramp;
        internal readonly int Priority=priority;
        internal readonly CueBus Bus=bus;
        internal int Wait=(int)Math.Round(delay*Rate/1000d),Release=-1;
        internal double Position;
    }
    readonly Dictionary<string,short[]> samples=[];
    readonly Dictionary<string,long> last=[];
    readonly List<Voice> voices=new(24);
    readonly object gate=new();
    readonly AutoResetEvent wake=new(false);
    double[] sum=new double[Frames*2];
    double limiter=1;
    volatile bool stopped;
    Thread? thread;
    internal volatile int Submitted,Starvations;
    readonly double[] volumes=[1,1,1];
    internal void SetVolume(CueBus bus,double value){
        lock(gate){
            if(volumes[(int)bus]==value)return;
            volumes[(int)bus]=value;
            for(int i=voices.Count-1;i>=0;i--){
                var v=voices[i];
                if(v.Bus!=bus||v.Release>=0)continue;
                if(value<=0){
                    if(v.Position==0)voices.RemoveAt(i);
                    else {v.Ramp=0;v.Release=FadeOut;}
                }else if(v.Position==0)v.Volume=value;
                else v.Ramp=Frames;
            }
        }
    }
    internal void Play(string key,double gain,CueBus bus,int priority=1,double pitch=1,int delay=0,bool output=true)
    {
        if(gain<=0||stopped||volumes[(int)bus]<=0)return;
        // Loading a new sound must never stall the device refill thread.
        if(!samples.TryGetValue(key,out var data)){
            try{samples[key]=data=Read(key);}
            catch(Exception ex)when(ex is IOException or InvalidDataException or UnauthorizedAccessException){return;}
        }
        lock(gate){
            if(stopped)return;
            long start=Environment.TickCount64+delay;
            if(last.TryGetValue(key,out long before)&&start-before<45)return;
            int count=0;
            Voice? first=null;
            foreach(var v in voices){
                if(v.Bus!=bus||v.Release>=0)continue;
                count++;
                if(first==null||first.Priority>v.Priority)first=v;
            }
            if(count>=(bus==CueBus.Ui?4:10)&&first!=null){
                if(first.Priority>priority)return;
                if(first.Position==0)voices.Remove(first);
                else first.Release=FadeOut;
            }
            last[key]=start;
            voices.Add(new(data,gain,pitch,priority,bus,Math.Max(delay,0),volumes[(int)bus]));
            if(output)Wake();
        }
    }
    internal Func<short[],bool>? StreamSource;
    internal void Wake(){
        lock(gate){
            if(stopped)return;
            if(thread==null){
                thread=new Thread(Pump){IsBackground=true,Name="IRLMMO game sounds",Priority=ThreadPriority.AboveNormal};
                thread.Start();
            }
            wake.Set();
        }
    }
    internal void Clear(){
        lock(gate){
            last.Clear();
            for(int i=voices.Count-1;i>=0;i--){
                var v=voices[i];
                if(thread==null||v.Position==0)voices.RemoveAt(i);
                else if(v.Release<0)v.Release=FadeOut;
            }
            if(voices.Count==0)limiter=1;
        }
    }
    // Delay, pitch and ramps use the sample clock, independent of buffer size
    // and how many blocks Windows asks us to submit in a single wakeup.
    internal bool Mix(short[] buffer)
    {
        lock(gate){
            if(voices.Count==0){Array.Clear(buffer);limiter=1;return false;}
            if(sum.Length<buffer.Length)sum=new double[buffer.Length];
            Array.Clear(sum,0,buffer.Length);
            for(int v=voices.Count-1;v>=0;v--){
                var voice=voices[v];
                var data=voice.Data;
                int skip=Math.Min(voice.Wait,buffer.Length/2);
                voice.Wait-=skip;
                for(int i=skip*2;i<buffer.Length;i+=2){
                    int frame=(int)voice.Position,index=frame*2;
                    if(index>=data.Length||voice.Release==0){voices.RemoveAt(v);break;}
                    double fraction=voice.Position-frame;
                    int next=Math.Min(index+2,data.Length-2);
                    double ramp=Math.Min(1,Math.Min(voice.Position/FadeIn,(data.Length/2-voice.Position)/FadeOut));
                    if(voice.Release>0)ramp=Math.Min(ramp,voice.Release--/(double)FadeOut);
                    if(voice.Ramp>0)voice.Volume+=(volumes[(int)voice.Bus]-voice.Volume)/voice.Ramp--;
                    double level=voice.Gain*voice.Volume*ramp;
                    for(int c=0;c<2;c++){
                        double sample=data[index+c]+(data[next+c]-data[index+c])*fraction;
                        sum[i+c]+=sample*level;
                    }
                    voice.Position+=voice.Pitch;
                }
            }
            // Limit the complete stereo mix together. Instant peak protection,
            // 100 ms release, with a single rounding step at the device boundary.
            for(int i=0;i<buffer.Length;i+=2){
                double peak=Math.Max(Math.Abs(sum[i]),Math.Abs(sum[i+1]));
                limiter+=(1-limiter)/4410;
                if(peak*limiter>Ceiling)limiter=Ceiling/peak;
                buffer[i]=(short)Math.Round(sum[i]*limiter);
                buffer[i+1]=(short)Math.Round(sum[i+1]*limiter);
            }
            if(voices.Count==0)limiter=1;
            return true;
        }
    }

    void Pump()
    {
        var format=new Format{Tag=1,Channels=2,Rate=Rate,Bytes=Rate*4,Align=4,Bits=16};
        var blocks=new List<(IntPtr Header,IntPtr Data)>(BlockCount);
        int size=Marshal.SizeOf<Header>(),flags=Marshal.OffsetOf<Header>(nameof(Header.Flags)).ToInt32();
        var pcm=new short[Frames*2];
        IntPtr handle=IntPtr.Zero;
        try{
            if(waveOutOpen(out handle,uint.MaxValue,ref format,wake.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,CallbackEvent)!=0)return;
            for(int i=0;i<BlockCount;i++){
                var memory=Marshal.AllocHGlobal(Frames*4);
                var header=Marshal.AllocHGlobal(size);
                Marshal.StructureToPtr(new Header{Data=memory,Size=Frames*4},header,false);
                blocks.Add((header,memory));
                if(waveOutPrepareHeader(handle,header,size)!=0)return;
            }
            int next=0;
            bool full=false;
            while(!stopped){
                var b=blocks[next];
                // Windows signals the same event on completion that Play uses
                // to wake the idle device. Refill all free blocks on each wake.
                if((Marshal.ReadInt32(b.Header,flags)&InQueue)!=0){
                    full=true;wake.WaitOne();continue;
                }
                bool drained=full&&(Marshal.ReadInt32(blocks[(next+BlockCount-1)%BlockCount].Header,flags)&InQueue)==0;
                full=false;
                if(!(StreamSource?.Invoke(pcm) ?? Mix(pcm))){wake.WaitOne();continue;}
                if(drained)Starvations++;
                Marshal.Copy(pcm,0,b.Data,pcm.Length);
                if(waveOutWrite(handle,b.Header,size)!=0)break;
                Submitted++;next=(next+1)%BlockCount;
            }
        }finally{
            if(handle!=IntPtr.Zero){
                waveOutReset(handle);
                foreach(var b in blocks){
                    waveOutUnprepareHeader(handle,b.Header,size);
                    Marshal.FreeHGlobal(b.Header);Marshal.FreeHGlobal(b.Data);
                }
                waveOutClose(handle);
            }
            lock(gate)thread=null;
        }
    }
    public void Dispose(){
        Thread? worker;
        lock(gate){if(stopped)return;stopped=true;worker=thread;wake.Set();}
        if(worker==null||worker.Join(1000))wake.Dispose();
    }
}
