using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace CrimsonEye {
public struct AudioFrame {
    public float Level,Bass,Mid,High,Beat;
    public long BeatSerial,Timestamp;
    public AudioFrame Faded(double age){if(age<=.12)return this;float f=(float)Math.Exp(-Math.Max(0,age-.12)*8);Level*=f;Bass*=f;Mid*=f;High*=f;Beat*=f;if(age>2)Level=Bass=Mid=High=Beat=0;return this;}
}

// 2048-point stereo FFT, Hann window, spectral-flux onset detection and AGC.
// Two real channels are packed into one complex FFT, avoiding phase cancellation.
public sealed class MusicAnalyzer {
    public const int Size=2048,Hop=768;
    readonly float[] left=new float[Size],right=new float[Size];
    readonly double[] re=new double[Size],im=new double[Size],hann=new double[Size],cos=new double[Size/2],sin=new double[Size/2],previous=new double[Size/2];
    readonly int[] reverse=new int[Size];
    readonly int sampleRate;readonly object gate=new object();
    readonly int[] spectrumIndex=new int[Size/2];readonly double[] spectrumPower=new double[24];readonly float[] spectrumOutput=new float[24];
    int position,samples,hop;double slowRms=.025,fluxMean=.001,lastBass,lastBeat=-10;
    long totalSamples,beatSerial;AudioFrame output;
    public long Analyses{get;private set;}
    public long Transforms{get;private set;}
    public MusicAnalyzer(int rate){if(rate<8000||rate>384000)throw new ArgumentOutOfRangeException("rate");sampleRate=rate;for(int i=0;i<Size;i++){hann[i]=.5-.5*Math.Cos(2*Math.PI*i/(Size-1));int b=i,r=0;for(int bit=0;bit<11;bit++){r=(r<<1)|(b&1);b>>=1;}reverse[i]=r;}for(int i=0;i<Size/2;i++){cos[i]=Math.Cos(2*Math.PI*i/Size);sin[i]=-Math.Sin(2*Math.PI*i/Size);double hz=i*rate/(double)Size;spectrumIndex[i]=hz>=35&&hz<=12000?Math.Max(0,Math.Min(23,(int)(Math.Log(hz/35)/Math.Log(12000.0/35)*24))):-1;}}
    static float Clean(float x){return float.IsNaN(x)||float.IsInfinity(x)?0:Math.Max(-1,Math.Min(1,x));}
    static float Limit(double x){return (float)Math.Max(0,Math.Min(1,x));}
    public void Push(float l,float r){left[position]=Clean(l);right[position]=Clean(r);position=(position+1)&(Size-1);totalSamples++;samples=Math.Min(Size,samples+1);if(++hop>=Hop&&samples==Size){hop=0;Analyze();}}
    public void Discontinuity(){Array.Clear(left,0,Size);Array.Clear(right,0,Size);Array.Clear(previous,0,previous.Length);samples=hop=position=0;lastBass=0;lastBeat=-10;fluxMean=.001;}
    void Analyze(){
        double sum=0;for(int i=0;i<Size;i++){int at=(position+i)&(Size-1),index=reverse[i];double l=left[at],r=right[at];sum+=l*l+r*r;re[index]=l*hann[i];im[index]=r*hann[i];}
        if(sum<Size*2*.00000064){lastBass=0;slowRms*=Math.Exp(-Hop/(double)sampleRate/1.6);fluxMean*=.95;Array.Clear(previous,0,previous.Length);lock(gate){output=new AudioFrame{BeatSerial=beatSerial,Timestamp=Stopwatch.GetTimestamp()};Array.Clear(spectrumOutput,0,24);}Analyses++;return;}
        Transforms++;
        Array.Clear(spectrumPower,0,24);
        for(int length=2;length<=Size;length<<=1){int half=length>>1,step=Size/length;for(int start=0;start<Size;start+=length)for(int k=0;k<half;k++){int a=start+k,b=a+half,t=k*step;double tr=re[b]*cos[t]-im[b]*sin[t],ti=re[b]*sin[t]+im[b]*cos[t];re[b]=re[a]-tr;im[b]=im[a]-ti;re[a]+=tr;im[a]+=ti;}}
        double bass=0,mid=0,high=0,flux=0;
        for(int k=1;k<Size/2;k++){double hz=k*sampleRate/(double)Size;int mirror=Size-k;double power=(re[k]*re[k]+im[k]*im[k]+re[mirror]*re[mirror]+im[mirror]*im[mirror])*.25;double magnitude=Math.Sqrt(Math.Max(0,power))/Size;
            if(spectrumIndex[k]>=0)spectrumPower[spectrumIndex[k]]+=power;
            if(hz>=25&&hz<180)bass+=power;else if(hz>=180&&hz<2500)mid+=power;else if(hz>=2500&&hz<=12000)high+=power;
            if(hz>=30&&hz<=5000)flux+=Math.Max(0,magnitude-previous[k])*(hz<180?1.65:hz>2500?.45:1);previous[k]=magnitude;
        }
        double rms=Math.Sqrt(sum/(Size*2)),norm=2.0/(Size*Size*.375);bass=Math.Sqrt(bass*norm);mid=Math.Sqrt(mid*norm);high=Math.Sqrt(high*norm);
        double time=totalSamples/(double)sampleRate,dt=Hop/(double)sampleRate;
        slowRms+=(rms-slowRms)*(1-Math.Exp(-dt/1.6));
        bool audible=rms>.0008;
        bool onset=audible&&rms>.002&&time-lastBeat>.22&&(flux>fluxMean*1.7+.0005||(bass-lastBass>Math.Max(.003,slowRms*.2)&&bass>rms*.32));
        if(onset){lastBeat=time;beatSerial++;}
        fluxMean+=(flux-fluxMean)*(1-Math.Exp(-dt/1.0));lastBass=bass;
        double gain=1.0/Math.Max(.018,slowRms*2.3),gateAmount=audible?Math.Min(1,(rms-.0006)/.002):0;
        var frame=new AudioFrame{Level=Limit(Math.Sqrt(rms*gain)*gateAmount),Bass=Limit(bass*gain*1.65*gateAmount),Mid=Limit(mid*gain*1.5*gateAmount),High=Limit(high*gain*2.1*gateAmount),Beat=audible?Limit(Math.Exp(-(time-lastBeat)*7.5)):0,BeatSerial=beatSerial,Timestamp=Stopwatch.GetTimestamp()};
        lock(gate){output=frame;for(int i=0;i<24;i++)spectrumOutput[i]=Limit(Math.Sqrt(spectrumPower[i]*norm)*gain*2.3*gateAmount);}Analyses++;
    }
    public AudioFrame Read(float[] spectrum=null){AudioFrame f;lock(gate){f=output;if(spectrum!=null)Array.Copy(spectrumOutput,spectrum,Math.Min(24,spectrum.Length));}double age=f.Timestamp==0?10:(Stopwatch.GetTimestamp()-f.Timestamp)/(double)Stopwatch.Frequency;if(spectrum!=null&&age>.12){float fade=age>2?0:(float)Math.Exp(-(age-.12)*8);for(int i=0;i<spectrum.Length;i++)spectrum[i]*=fade;}return f.Timestamp==0?new AudioFrame():f.Faded(age);}
}

// Event-driven WASAPI loopback: captures the default output mix, never a microphone.
// Buffers are reused and only normalized band levels leave the audio worker.
public sealed class SystemAudio:IDisposable {
    readonly AutoResetEvent control=new AutoResetEvent(false),ready=new AutoResetEvent(false);
    readonly Thread worker;volatile bool active,stopping,restart;volatile MusicAnalyzer analyzer;
    volatile string status="Sistem sesi bekleniyor",deviceName="Varsayılan ses çıkışı";
    long packets,frames;int rate,channels;bool disposed;
    public string Status{get{return status;}}
    public string DeviceName{get{return deviceName;}}
    public long Packets{get{return Interlocked.Read(ref packets);}}
    public long Frames{get{return Interlocked.Read(ref frames);}}
    public int SampleRate{get{return rate;}}
    public int Channels{get{return channels;}}
    public SystemAudio(){worker=new Thread(Run){Name="Sistem sesi",IsBackground=true};worker.SetApartmentState(ApartmentState.MTA);worker.Start();}
    public void SetActive(bool value){if(disposed||active==value)return;active=value;control.Set();}
    public AudioFrame Read(float[] spectrum=null){var a=analyzer;if(active&&a!=null)return a.Read(spectrum);if(spectrum!=null)Array.Clear(spectrum,0,spectrum.Length);return new AudioFrame();}
    void Changed(){restart=true;try{if(!stopping)control.Set();}catch(ObjectDisposedException){}}
    void Run(){
        IMMDeviceEnumerator devices=null;EndpointNotifications notifications=null;IMMDevice endpoint=null;IAudioClient client=null;IAudioCaptureClient capture=null;bool started=false;
        WaitHandle[] waits={control,ready};
        try{
            devices=(IMMDeviceEnumerator)new MMDeviceEnumerator();notifications=new EndpointNotifications(Changed);Check(devices.RegisterEndpointNotificationCallback(notifications));
            while(!stopping){
                if(!active||restart){if(client!=null){CloseStream(ref client,ref capture,ref endpoint,ref started);analyzer=null;}restart=false;}
                if(!active){status="Müzik analizi duraklatıldı";control.WaitOne();continue;}
                try{
                    if(client==null){
                        Check(devices.GetDefaultAudioEndpoint(0,1,out endpoint));deviceName=FriendlyName(endpoint);
                        Guid iid=typeof(IAudioClient).GUID;object obj;Check(endpoint.Activate(ref iid,23,IntPtr.Zero,out obj));client=(IAudioClient)obj;
                        IntPtr format;Check(client.GetMixFormat(out format));SampleDecoder decoder;
                        try{decoder=new SampleDecoder(format);Check(client.Initialize(0,0x00020000|0x00040000,1000000,0,format,IntPtr.Zero));}finally{Marshal.FreeCoTaskMem(format);}
                        rate=decoder.SampleRate;channels=decoder.Channels;uint buffer;Check(client.GetBufferSize(out buffer));decoder.Reserve((int)buffer);analyzer=new MusicAnalyzer(rate);
                        Check(client.SetEventHandle(ready.SafeWaitHandle.DangerousGetHandle()));iid=typeof(IAudioCaptureClient).GUID;Check(client.GetService(ref iid,out obj));capture=(IAudioCaptureClient)obj;Check(client.Start());started=true;
                        status="Sistem sesi hazır";Program.Log("Ses dinleniyor: "+rate+" Hz, "+channels+" kanal");
                        while(active&&!stopping&&!restart){
                            int wake=WaitHandle.WaitAny(waits,500);if(wake==0)continue;
                            uint count;Check(capture.GetNextPacketSize(out count));while(count>0){IntPtr data;uint size,flags;ulong devicePosition,qpc;Check(capture.GetBuffer(out data,out size,out flags,out devicePosition,out qpc));try{var a=analyzer;if(a!=null){if((flags&1)!=0&&Packets>0)a.Discontinuity();decoder.Process(data,(int)size,(flags&2)!=0,a);}Interlocked.Increment(ref packets);Interlocked.Add(ref frames,size);}finally{Check(capture.ReleaseBuffer(size));}Check(capture.GetNextPacketSize(out count));}
                        }
                    }
                }catch(Exception e){CloseStream(ref client,ref capture,ref endpoint,ref started);analyzer=null;status="Ses çıkışı bekleniyor";Program.Log("Ses bağlantısı: "+e.GetType().Name+" "+e.Message);control.WaitOne(5000);}
            }
        }catch(Exception e){status="Sistem sesi kullanılamıyor";Program.Log("Ses kullanılamıyor: "+e.Message);}
        finally{CloseStream(ref client,ref capture,ref endpoint,ref started);if(devices!=null&&notifications!=null)try{devices.UnregisterEndpointNotificationCallback(notifications);}catch{}Release(devices);analyzer=null;}
    }
    static void CloseStream(ref IAudioClient client,ref IAudioCaptureClient capture,ref IMMDevice endpoint,ref bool started){if(started&&client!=null)try{client.Stop();}catch{}started=false;Release(capture);capture=null;Release(client);client=null;Release(endpoint);endpoint=null;}
    static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))try{Marshal.FinalReleaseComObject(obj);}catch{}}
    static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    static string FriendlyName(IMMDevice device){IPropertyStore store=null;try{Check(device.OpenPropertyStore(0,out store));var key=new PropertyKey{Id=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Index=14};PropVariant value;Check(store.GetValue(ref key,out value));try{return value.Type==31?Marshal.PtrToStringUni(value.Pointer):"Varsayılan ses çıkışı";}finally{PropVariantClear(ref value);}}catch{return "Varsayılan ses çıkışı";}finally{Release(store);}}
    public void Dispose(){if(disposed)return;disposed=true;stopping=true;active=false;control.Set();if(worker.Join(3000)){control.Dispose();ready.Dispose();}}
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref PropVariant value);

    public sealed class SampleDecoder {
        public readonly int SampleRate,Channels;readonly int bits,align;readonly bool floating;float[] floats;byte[] bytes;
        public SampleDecoder(IntPtr format){int tag=(ushort)Marshal.ReadInt16(format);Channels=(ushort)Marshal.ReadInt16(format,2);SampleRate=Marshal.ReadInt32(format,4);align=(ushort)Marshal.ReadInt16(format,12);bits=(ushort)Marshal.ReadInt16(format,14);if(tag==0xfffe){Guid sub=(Guid)Marshal.PtrToStructure(IntPtr.Add(format,24),typeof(Guid));tag=sub==new Guid("00000003-0000-0010-8000-00AA00389B71")?3:sub==new Guid("00000001-0000-0010-8000-00AA00389B71")?1:0;}floating=tag==3;if(Channels<1||Channels>32||SampleRate<8000||align!=Channels*(bits/8)||(floating?bits!=32&&bits!=64:tag!=1||bits!=8&&bits!=16&&bits!=24&&bits!=32))throw new NotSupportedException("Desteklenmeyen sistem ses biçimi");}
        public void Reserve(int frames){int count=Math.Max(4096,frames)*Channels;if(floating&&bits==32)floats=new float[count];else bytes=new byte[count*(bits/8)];}
        public void Process(IntPtr data,int frames,bool silent,MusicAnalyzer target){if(silent||data==IntPtr.Zero){for(int i=0;i<frames;i++)target.Push(0,0);return;}int count=frames*Channels;if(floating&&bits==32){if(floats==null||floats.Length<count)floats=new float[count];Marshal.Copy(data,floats,0,count);}else{int size=frames*align;if(bytes==null||bytes.Length<size)bytes=new byte[size];Marshal.Copy(data,bytes,0,size);}for(int f=0;f<frames;f++){int at=f*Channels;float l=Sample(at),r=Channels>1?Sample(at+1):l;if(Channels>2){float center=Sample(at+2)*.45f,lfe=Channels>3?Sample(at+3)*.3f:0;l=l*.8f+center+lfe;r=r*.8f+center+lfe;for(int c=4;c<Channels;c++){if((c&1)==0)l+=Sample(at+c)*.25f;else r+=Sample(at+c)*.25f;}}target.Push(l,r);}}
        float Sample(int index){if(floating&&bits==32)return floats[index];int at=index*(bits/8);if(floating)return (float)BitConverter.ToDouble(bytes,at);if(bits==8)return (bytes[at]-128)/128f;if(bits==16)return (short)(bytes[at]|bytes[at+1]<<8)/32768f;if(bits==24){int v=bytes[at]|bytes[at+1]<<8|bytes[at+2]<<16;if((v&0x800000)!=0)v|=unchecked((int)0xff000000);return v/8388608f;}return (bytes[at]|bytes[at+1]<<8|bytes[at+2]<<16|bytes[at+3]<<24)/2147483648f;}
    }

    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class MMDeviceEnumerator{}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IMMDeviceEnumerator {
        [PreserveSig]int EnumAudioEndpoints(int flow,uint mask,out IntPtr collection);[PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out IMMDevice device);[PreserveSig]int GetDevice([MarshalAs(UnmanagedType.LPWStr)]string id,out IMMDevice device);[PreserveSig]int RegisterEndpointNotificationCallback(IMMNotificationClient callback);[PreserveSig]int UnregisterEndpointNotificationCallback(IMMNotificationClient callback);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IMMDevice {
        [PreserveSig]int Activate(ref Guid iid,uint context,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object instance);[PreserveSig]int OpenPropertyStore(uint access,out IPropertyStore store);[PreserveSig]int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);[PreserveSig]int GetState(out uint state);
    }
    [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IAudioClient {
        [PreserveSig]int Initialize(int share,uint flags,long duration,long period,IntPtr format,IntPtr session);[PreserveSig]int GetBufferSize(out uint frames);[PreserveSig]int GetStreamLatency(out long latency);[PreserveSig]int GetCurrentPadding(out uint padding);[PreserveSig]int IsFormatSupported(int share,IntPtr format,out IntPtr closest);[PreserveSig]int GetMixFormat(out IntPtr format);[PreserveSig]int GetDevicePeriod(out long normal,out long minimum);[PreserveSig]int Start();[PreserveSig]int Stop();[PreserveSig]int Reset();[PreserveSig]int SetEventHandle(IntPtr handle);[PreserveSig]int GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object service);
    }
    [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IAudioCaptureClient {
        [PreserveSig]int GetBuffer(out IntPtr data,out uint frames,out uint flags,out ulong devicePosition,out ulong qpc);[PreserveSig]int ReleaseBuffer(uint frames);[PreserveSig]int GetNextPacketSize(out uint frames);
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]interface IPropertyStore {
        [PreserveSig]int GetCount(out uint count);[PreserveSig]int GetAt(uint index,out PropertyKey key);[PreserveSig]int GetValue(ref PropertyKey key,out PropVariant value);[PreserveSig]int SetValue(ref PropertyKey key,ref PropVariant value);[PreserveSig]int Commit();
    }
    [StructLayout(LayoutKind.Sequential)]public struct PropertyKey{public Guid Id;public uint Index;}
    [StructLayout(LayoutKind.Explicit,Size=24)]struct PropVariant{[FieldOffset(0)]public ushort Type;[FieldOffset(8)]public IntPtr Pointer;}
    [ComVisible(true),Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]public interface IMMNotificationClient {
        [PreserveSig]int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)]string id,uint state);[PreserveSig]int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)]string id);[PreserveSig]int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)]string id);[PreserveSig]int OnDefaultDeviceChanged(int flow,int role,[MarshalAs(UnmanagedType.LPWStr)]string id);[PreserveSig]int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)]string id,PropertyKey key);
    }
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]public sealed class EndpointNotifications:IMMNotificationClient {
        readonly Action changed;public EndpointNotifications(Action changed){this.changed=changed;}public int OnDeviceStateChanged(string id,uint state){changed();return 0;}public int OnDeviceAdded(string id){changed();return 0;}public int OnDeviceRemoved(string id){changed();return 0;}public int OnDefaultDeviceChanged(int flow,int role,string id){if(flow==0&&role==1)changed();return 0;}public int OnPropertyValueChanged(string id,PropertyKey key){return 0;}
    }
}
}
