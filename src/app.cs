using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System;
using System.Linq;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using System.Threading;
using System.Drawing;
using System.Windows.Forms;
using System.Management;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
[ComImport,Guid("29840822-5B84-11D0-BD3B-00A0C911CE86"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Devices{[PreserveSig]int Create(ref Guid id,out IEnumMoniker list,int flags);}
[ComImport,Guid("C6E13360-30AC-11D0-A18C-00A0C9118956"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Proc{[PreserveSig]int Range(int p,out int min,out int max,out int step,out int def,out int flags);[PreserveSig]int Set(int p,int value,int flags);[PreserveSig]int Get(int p,out int v,out int flags);}
[ComImport,Guid("C6E13370-30AC-11D0-A18C-00A0C9118956"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Ctrl{[PreserveSig]int Range(int p,out int min,out int max,out int step,out int def,out int flags);[PreserveSig]int Set(int p,int value,int flags);[PreserveSig]int Get(int p,out int v,out int flags);}
class ControlFailure:Exception{}
class RestoreError:Exception{} class GainReader:IDisposable{
 int origE,origG,modeE,modeG;
 bool changed;
 int exposure,level; const int manual=2;
 public int[] stops;
 public bool fixedGain;
 bool haveGain;
 public static int[] Plan(int min,int max,int step){
 if(min< -64||max>64||step<1||step>16||max<=min)return null;
 // Keep the longest exposure within a usable frame period. Limit the span
 // so the luminance ranges of adjacent exposures overlap.
 var v=Enumerable.Range(0,(max-min)/step+1).Select(i=>min+i*step).Where(i=>i>=-13&&i<=-3).ToArray();
 if(v.Length<3)return null;
 int end=v.Skip(2).OrderBy(i=>Math.Abs(i+4)).First();
 var usable=v.Where(i=>i<=end&&i>=end-6).ToArray();
 if(usable.Length<3)return null;
 int a=usable.First(),b=usable.Last();
 if(b-a>6)return null;
 return new[]{a,usable.Where(i=>i>a&&i<b).OrderBy(i=>Math.Abs(b-i-2)).First(),b};
 }
 void Get(out int e,out int a,out int g,out int b){
 g=b=0;
 if(filter==null||((Ctrl)filter).Get(4,out e,out a)!=0||
 (haveGain&&((Proc)filter).Get(9,out g,out b)!=0))throw new ControlFailure();
 }
 string path;
 bool touched;
 public void Snapshot(string source){
 path=source;Connect(source);
 int min,max,step,def,flags;
 if(filter==null||((Ctrl)filter).Range(4,out min,out max,out step,out def,out flags)!=0||
 (flags&manual)==0||(stops=Plan(min,max,step))==null)throw new ControlFailure();
 int exposureFlags=flags;
 var proc=filter as Proc;
 if(proc!=null&&proc.Get(9,out origG,out modeG)==0){
 haveGain=true;
 if(modeG!=1&&modeG!=manual)throw new ControlFailure();
 if(proc.Range(9,out min,out max,out step,out def,out flags)==0&&step>0&&max>=min&&(flags&manual)!=0&&(flags&modeG)!=0){
 fixedGain=true;level=min;
 }
 }
 Get(out origE,out modeE,out origG,out modeG);
 if((modeE!=1&&modeE!=manual)||(modeE&exposureFlags)==0)throw new ControlFailure();
 }
 public void CheckAfterClose(){
 Dispose();if(!touched)return;
 try{
 for(int i=0;i<3;i++){
 Thread.Sleep(175);Connect(path);
 try{
 int e,a,g,b;Get(out e,out a,out g,out b);
 if(a==modeE&&(a==1||e==origE)&&(!haveGain||(b==modeG&&(b==1||g==origG))))return;
 changed=true;Restore();
 }catch{}finally{Dispose();}
 }
 throw new RestoreError();
 }finally{Dispose();}
 }
 public void Fix(int value){
 touched=true;changed=true;exposure=value;
 if(((Ctrl)filter).Set(4,exposure,manual)!=0||(fixedGain&&((Proc)filter).Set(9,level,manual)!=0))
 throw new ControlFailure();
 Verify();
 }
 int? observedGain;
 public void Verify(){
 int e,a,g,b;Get(out e,out a,out g,out b);
 if(haveGain&&!fixedGain){
 if(observedGain.HasValue&&observedGain.Value!=g)throw new ControlFailure();
 observedGain=g;
 }
 if(e!=exposure||a!=manual||(fixedGain&&(g!=level||b!=manual)))throw new ControlFailure();
 }
 public void Restore(){
 if(!changed)return;
 for(int i=0;i<3;i++){
 try{if(fixedGain)((Proc)filter).Set(9,origG,modeG);}catch{}
 try{((Ctrl)filter).Set(4,origE,modeE);}catch{}
 Thread.Sleep(75);
 try{
 int e,a,g,b;Get(out e,out a,out g,out b);
 if(a==modeE&&(a==1||e==origE)&&(!haveGain||(b==modeG&&(b==1||g==origG)))){changed=false;return;}
 }catch{}
 }
 throw new RestoreError();
 }
 object filter;
 static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
 public void Dispose(){Release(filter);filter=null;}
 public void Connect(string source){
 Devices dev=null;IEnumMoniker list=null;
 try{
 dev=(Devices)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("62BE5D10-60EB-11D0-BD3B-00A0C911CE86")));
 var id=new Guid("860BB310-5D01-11D0-BD3B-00A0C911CE86");
 if(dev.Create(ref id,out list,0)!=0)return;
 var m=new IMoniker[1];
 while(list.Next(1,m,IntPtr.Zero)==0){
 try{
 string name;m[0].GetDisplayName(null,null,out name);
 var parts=source.Split('#');
 int pos=Array.FindIndex(parts,x=>x.StartsWith("vid_",StringComparison.OrdinalIgnoreCase));
 // Integrated non-USB cameras may expose the same PnP instance via both APIs.
 // Only accept an exact hardware and instance pair, never a friendly name.
 if(pos<0){
    int end=Array.FindIndex(parts,x=>x.StartsWith("{")&&x.Contains("}"));
    if(end>=3)pos=end-2;
 }
 if(pos<0||pos+1>=parts.Length)continue;
 string key="#"+parts[pos]+"#"+parts[pos+1]+"#";
 if(key.Length<12||name.IndexOf(key,StringComparison.OrdinalIgnoreCase)<0)continue;
 id=new Guid("56A86895-0AD4-11CE-B03A-0020AF0BA770");
 m[0].BindToObject(null,null,ref id,out filter);return;
 }finally{Release(m[0]);}}
 }catch{}finally{Release(list);Release(dev);}
 }
}
class CameraWait:Exception{
 public bool shutter;
 public CameraWait(string text,bool blocked=false):base(text){shutter=blocked;}
}
class CameraChoice{
 public string id,name;public bool front;public MediaFrameSourceGroup group;
 public static string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LightEase");
 static string Pref{get{return Path.Combine(Folder,"camera104.txt");}}
 public static string saved="",title="";
 public static bool confirm;
 public static void Load(){
 if(!File.Exists(Pref))return;
 try{var lines=File.ReadAllLines(Pref);if(lines.Length<3)throw new IOException();saved=lines[0];title=lines[1];confirm=lines[2]=="1";}
 catch{confirm=true;}
 }
 public static void Save(string id,string name,bool manual){
 Directory.CreateDirectory(Folder);
 File.WriteAllLines(Pref,new[]{id,name,manual?"1":"0"});
 saved=id;title=name;confirm=manual;
 }
 public static CameraChoice[] List(){
 var op=MediaFrameSourceGroup.FindAllAsync();
 for(int i=0;(int)op.Status==0;i++){if(i>200){op.Cancel();throw new CameraWait("等待系统识别摄像头");}Thread.Sleep(20);}
 var result=new List<CameraChoice>();
 foreach(var g in op.GetResults())foreach(var info in g.SourceInfos){
 if(info.SourceKind!=MediaFrameSourceKind.Color)continue;
 var d=info.DeviceInformation;if(d==null||!d.IsEnabled)continue;
 string name=d.Name??g.DisplayName;
 if(name.IndexOf("virtual",StringComparison.OrdinalIgnoreCase)>=0||name.Contains("虚拟"))continue;
 var location=d.EnclosureLocation;
 result.Add(new CameraChoice{id=d.Id,name=name,front=location!=null&&location.Panel.ToString()=="Front",group=g});
 }
 return result.OrderByDescending(c=>c.front).ThenByDescending(c=>c.group.DisplayName==c.name).GroupBy(c=>c.id,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToArray();
 }
 public static CameraChoice Pick(CameraChoice[] all){
 if(saved.Length>0)return all.FirstOrDefault(x=>string.Equals(x.id,saved,StringComparison.OrdinalIgnoreCase));
 if(all.Length==1)return all[0];
 return all.Count(x=>x.front)==1?all.First(x=>x.front):null;
 }
 public static CameraChoice Resolve(){
 var all=List();var pick=Pick(all);
 if(pick==null)throw new CameraWait(saved.Length==0&&all.Length>1?"检测到多个相机，请在相机设置中选择":"等待摄像头连接或启用");
 if(saved.Length==0)Save(pick.id,pick.name,confirm);
 return pick;
 }
}

static class Profile{
 public static string Key(string id){
 using(var hash=System.Security.Cryptography.SHA256.Create())
 return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(id))).Replace("-","");
 }
 public static string FileFor(string key){return Path.Combine(CameraChoice.Folder,"curve108-"+key+".txt");}
 public static bool Limited(string id){
 return File.Exists(Path.Combine(CameraChoice.Folder,"limited-"+Key(id)+".txt"));
 }
 public static void Write(string path,string[] lines){
 string tmp=path+".tmp";
 File.WriteAllLines(tmp,lines);
 if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
 }
}
class Shot{ public int[] matrix;public double[] blocks;
 public double y,dark,bright;public double chromaU,chromaV;public int[] bins;
 public static Shot Analyze(int[] h){
 int n=h.Sum();if(n==0)throw new Exception("没有有效像素");
 int trim=n*8/100,start=0;double sum=0,d=0,b=0;
 for(int i=0;i<256;i++){
 int end=start+h[i];sum+=i*Math.Max(0,Math.Min(end,n-trim)-Math.Max(start,trim));start=end;

 if(i<=18)d+=h[i];if(i>=232)b+=h[i];
 }
 double y=sum/(n-2*trim);
 return new Shot{bins=h,y=y,dark=d/n,bright=b/n};
 }
}
static class Meter{ public static volatile bool cameraPath;
 static Windows.Devices.Sensors.LightSensor sensor;
 static readonly Dictionary<string,DateTimeOffset> last=new Dictionary<string,DateTimeOffset>();
 public static bool Fresh(DateTimeOffset stamp,DateTimeOffset now,DateTimeOffset prev){
 return stamp>prev&&stamp<=now.AddSeconds(1)&&stamp>=now.AddSeconds(-10);
 }
 public static bool Present(){
 if(sensor!=null)return true;
 sensor=Windows.Devices.Sensors.LightSensor.GetDefault();
 if(sensor!=null)return true;
 try{
 var ids=Await(Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Sensors.LightSensor.GetDeviceSelector()));
 foreach(var d in ids)if(d.IsEnabled){
 sensor=Await(Windows.Devices.Sensors.LightSensor.FromIdAsync(d.Id));
 if(sensor!=null)return true;
 }
 }catch(MissingMethodException){}
 return false;
 }
 static T Await<T>(IAsyncOperation<T> op){
 for(int i=0;(int)op.Status==0;i++){if(i>120){op.Cancel();throw new TimeoutException("传感器查询超时");}Thread.Sleep(20);}
 return op.GetResults();
 }
 public static double RobustMean(IEnumerable<double> values){
 var a=values.OrderBy(x=>x).ToArray();
 return a.Length<3?a.Average():a.Skip(1).Take(a.Length-2).Average();
 }
 public static Reading Lux(double value){
 if(double.IsNaN(value)||double.IsInfinity(value)||value<0)throw new Exception("光线传感器读数无效");
 return new Reading{lux=value,index=Math.Min(100,Math.Log10(1+value)*20)};
 }
 public static Reading Read(CancellationToken token,bool cameraBlocked){
 token.ThrowIfCancellationRequested();
 try{
 if(Present()){cameraPath=false;
 string id="ALS-"+sensor.DeviceId;
 DateTimeOffset prev;last.TryGetValue(id,out prev);
 var samples=new SortedDictionary<DateTimeOffset,double>();
 for(int i=0;i<6;i++){
 token.ThrowIfCancellationRequested();
 var reading=sensor.GetCurrentReading();
 if(reading!=null){
 double v=reading.IlluminanceInLux;
 if(v>=0&&!double.IsInfinity(v)&&Fresh(reading.Timestamp,DateTimeOffset.UtcNow,prev))samples[reading.Timestamp]=v;
 }
 if(i<5&&token.WaitHandle.WaitOne(100))token.ThrowIfCancellationRequested();
 }
 if(samples.Count>0){last[id]=samples.Keys.Last();var result=Lux(RobustMean(samples.Values));result.source=id;return result;}
 throw new Exception("光线传感器暂时无读数，已保留亮度");
 }
 }catch{sensor=null;throw;}
 token.ThrowIfCancellationRequested();
 cameraPath=true;if(cameraBlocked)throw new CameraWait("相机已暂停，点击左下角恢复测光",true);
 return Cam.Measure(token);
 }
}

class Reading{ public bool gamma,full;public string encoding; public string source,mode; public double? lux;
 public double index;
 public Shot[] shots;
 public double[] weights;
 public string Summary(){if(lux.HasValue)return "环境光传感器   ·   "+lux.Value.ToString("0.##")+" lx";if(shots.Length==1)return mode+"   ·   12 区亮度 "+Math.Round(shots[0].y)+" / 255";
 var pct=weights.Select(w=>(int)Math.Floor(100*w)).ToArray();
 foreach(int i in Enumerable.Range(0,3).OrderByDescending(j=>100*weights[j]-pct[j]).Take(100-pct.Sum()))pct[i]++;
 return (mode!=null&&mode.StartsWith("仅锁曝光")?"估算  ":"")+string.Format("短 {0:0}（{1}%）    中 {2:0}（{3}%）    长 {4:0}（{5}%）",shots[0].y,pct[0],shots[1].y,pct[1],shots[2].y,pct[2]);
 }
 public string Breakdown(){if(lux.HasValue)return "当前使用 Windows 环境光传感器，未开启摄像头。";if(shots.Length==1)return "使用相机当前曝光设置，12 区只读估算环境明暗。";
 return mode+" · 12 区测光 · "+encoding+"\n亮度范围 0–255，括号内为各档对明暗变化的相对灵敏度\n"+string.Join("\n",Enumerable.Range(0,3).Select(i=>string.Format("{0}档  暗像素 {1:P1}   亮像素 {2:P1}","短中长"[i],shots[i].dark,shots[i].bright)))+"\n暗像素 ≤ 18，亮像素 ≥ 232。已恢复相机设置。";
 }
}

class Cam:IDisposable{
 GainReader gain=new GainReader();
 MediaCapture cap;
 MediaFrameReader reader;
 static void Ready(IAsyncInfo op){for(int i=0;(int)op.Status==0;i++){if(i>500){op.Cancel();throw new TimeoutException();}Thread.Sleep(20);}if(op.ErrorCode!=null)throw op.ErrorCode;}
 static T Wait<T>(IAsyncOperation<T> op){Ready(op);return op.GetResults();}
 bool manualExposure,nv,full,fixedLimited;string meterPath;
 int frameMs=33;
 static readonly Guid NominalRange=new Guid("c21b8ee5-b956-4071-8daf-325edf5cab11");
 public void Open(CameraChoice camera,CancellationToken token,bool readOnly=false){
 var g=camera.group;token.ThrowIfCancellationRequested();
 var info=g.SourceInfos.First(s=>s.SourceKind==MediaFrameSourceKind.Color&&s.DeviceInformation!=null&&s.DeviceInformation.Id==camera.id);
 if(!readOnly)try{gain.Snapshot(info.Id);manualExposure=true;}catch{gain.Dispose();}
 token.ThrowIfCancellationRequested();
 cap=new MediaCapture();
 var a=cap.InitializeAsync(new MediaCaptureInitializationSettings{SourceGroup=g,SharingMode=manualExposure?MediaCaptureSharingMode.ExclusiveControl:MediaCaptureSharingMode.SharedReadOnly,StreamingCaptureMode=StreamingCaptureMode.Video,MemoryPreference=MediaCaptureMemoryPreference.Cpu});Ready(a);a.GetResults();
 token.ThrowIfCancellationRequested();
 CheckCover();
 var src=cap.FrameSources.Values.First(x=>x.Info.Id==info.Id);
 var format=src.CurrentFormat;
 if(format.FrameRate.Numerator>0)frameMs=(int)Math.Max(8,Math.Min(250,Math.Ceiling(1000.0*format.FrameRate.Denominator/format.FrameRate.Numerator)));
 object range;
 int declared=format.Properties.TryGetValue(NominalRange,out range)?Convert.ToInt32(range):0;
 nv=string.Equals(format.Subtype,"NV12",StringComparison.OrdinalIgnoreCase);
 if(nv)try{reader=Wait(cap.CreateFrameReaderAsync(src,"NV12"));}catch{nv=false;}
 if(!nv){
 var fmt=format.VideoFormat;uint height=(uint)Math.Round(80.0*fmt.Height/fmt.Width)*2;
 reader=Wait(cap.CreateFrameReaderAsync(src,"BGRA8",new BitmapSize{Width=160,Height=height}));
 }
 full=!nv||declared==1;
 fixedLimited=nv&&Profile.Limited(camera.id);
 meterPath=MatrixMeter.FileName(camera.id,format.Subtype+"-"+format.VideoFormat.Width+"x"+format.VideoFormat.Height+"-"+declared+"-"+nv);
 if(fixedLimited)full=false;
 else if(!manualExposure){
 int black=MatrixMeter.Load(meterPath)[0];
 if(black>=0)full=black==0;
 }
 token.ThrowIfCancellationRequested();
 var status=Wait(reader.StartAsync());if((int)status!=0){if(manualExposure)throw new ControlFailure();throw new Exception(status.ToString());}
 }
 void CheckCover(){
 try{var info=cap.VideoDeviceController.CameraOcclusionInfo;
 if(info!=null&&info.GetState().IsOccluded)throw new CameraWait("系统报告相机被遮挡，请打开后确认",true);
 }catch(CameraWait){throw;}catch(NotImplementedException){}catch(NotSupportedException){}catch(COMException){}catch(MissingMethodException){}
 }
 static double IndexFor(double signal,double ratio){
 double span=Math.Log((1+219*ratio)/2);
 return Math.Min(100,100*Math.Log(Math.Max(1,(1+signal)/2))/span);
 }
 public static double Estimate(double y,double? ev,double min,double max){
 double v=Math.Max(0,Math.Min(1,(y-16)/219));
 if(!ev.HasValue||!(max>min)||double.IsNaN(ev.Value)||double.IsInfinity(ev.Value))return 100*v;
 // Exposure normalisation only within the driver's own supported span.
 double span=Math.Min(12,max-min);
 double stops=Math.Max(-12,Math.Min(12,max-ev.Value));
 return IndexFor(219*v*Math.Pow(2,stops),Math.Pow(2,span));
 }
 Reading Compatible(CancellationToken token){
 Windows.Media.Devices.MediaDeviceControl ctrl=null;
 double before=0,after=0,min=0,max=0;bool have=false;
 try{ctrl=cap.VideoDeviceController.Exposure;min=ctrl.Capabilities.Min;max=ctrl.Capabilities.Max;have=max>min&&min>=-64&&max<=64&&ctrl.TryGetValue(out before)&&before>=min&&before<=max;}catch{}
 var r=Capture(0,token);CheckCover();
 if(have&&(!ctrl.TryGetValue(out after)||after!=before)){
 before=after;r=Capture(0,token);CheckCover();
 if(!ctrl.TryGetValue(out after)||after!=before)throw new Exception("自动曝光正在变化，请稍后重试");
 }
 if(r.y<=17||r.y>=234)throw new Exception("画面过暗或过曝，请检查镜头");
 if(have){
 int[] plan=GainReader.Plan((int)min,(int)max,(int)ctrl.Capabilities.Step);
 if(plan!=null){min=plan[0];max=plan[2];}
 }
 return new Reading{mode=have?"曝光估算":"画面估算",shots=new[]{r},index=Estimate(r.y,have?(double?)after:null,min,max)};
 }
 public static Shot Luma(byte[] data){
 int[] h=new int[256];
 for(int i=0;i<data.Length;i+=4)h[(29*data[i]+150*data[i+1]+77*data[i+2]+128)>>8]++;
 return Shot.Analyze(h);
 }
 // Work in log2(1 + long-exposure equivalent signal). Integrate complementary
 // sensitivity windows instead of reweighting disagreeing absolute readings.
 // For equal estimates all three terms telescope to exactly the common input.
 static double LogSignal(double x){return Math.Log(1+x,2);}
 public static double Equivalent(double y,double factor){
 double v=Math.Max(0,y-16);
 // Scale only after black subtraction. Never change the response exponent
 // between two shutters measuring the same scene.
 return factor*v;
 }
 static double Ramp(double x,double a,double b){
 if(x<=a)return 0;
 if(x>=b)return x-(a+b)/2;
 return (x-a)*(x-a)/(2*(b-a));
 }
 static double Slope(double x,double a,double b){
 return Math.Max(0,Math.Min(1,(x-a)/(b-a)));
 }
 public static double Signal(Shot s,Shot m,Shot l,out double[] weights){
 return Combine(s,m,l,64,4,out weights);
 }
 static double Combine(Shot s,Shot m,Shot l,double shortRatio,double midRatio,out double[] weights){
 double u=LogSignal(Equivalent(s.y,shortRatio)),v=LogSignal(Equivalent(m.y,midRatio)),w=LogSignal(Equivalent(l.y,1));
 // Blend only where both exposures have useful headroom. All windows are
 // derived from the video span and actual shutter ratios.
 double b=LogSignal(219*.75),a=b-2;
 double d=LogSignal(219*.75*midRatio),c=Math.Max(b,d-2);
 double x=(w-Ramp(w,a,b))+(Ramp(v,a,b)-Ramp(v,c,d))+Ramp(u,c,d);
 double ws=Slope(u,c,d),wm=Slope(v,a,b)-Slope(v,c,d),wl=1-Slope(w,a,b);
 double total=ws+wm+wl;
 if(total<1e-8)throw new Exception("曝光档位读数不一致，请重新测光");
 weights=new[]{ws/total,wm/total,wl/total};
 return Math.Pow(2,x)-1;
 }
 public static Shot NormalizeRange(Shot frame){
 int[] h=new int[256];
 for(int i=0;i<256;i++)h[16+(i*219+127)/255]+=frame.bins[i];
 var normalized=Shot.Analyze(h);
 normalized.y=16+frame.y*219/255;
 return normalized;
 }
 public static Reading Fuse(Shot s,Shot m,Shot l){
 return Bracket(s,m,l,64,4);
 }
 public static Reading Bracket(Shot s,Shot m,Shot l,double sr,double mr){
 // Test response above the common pedestal. Both adjacent pairs must
 // respond unless one lies in the noise floor or near saturation.
 if(s.y>=234||s.y<13||l.y<16||m.y+1<s.y||l.y+1<m.y)
 throw new Exception("曝光顺序异常或画面饱和，本轮保留亮度");
 double delta=l.y-s.y;
 if(delta<.25 || (l.bright<.08&&delta<(l.y-16)*.12)|| (l.y<=18&&m.y-s.y<=.05))
 throw new Exception("曝光响应不足，请检查镜头或稍后重试");
 CheckPair(s,m,sr/mr);CheckPair(m,l,mr);
 double[] w;
 double signal=Combine(s,m,l,sr,mr,out w);
 // Use shutter differences for validation only. Subtracting a noisy
 // short exposure here can invert adjacent low-light readings.
 double x=IndexFor(signal,sr);
 return new Reading{index=Math.Min(100,x),shots=new[]{s,m,l},weights=w};
 }
 static void CheckPair(Shot a,Shot b,double ratio){
 double x=a.y-16,y=b.y-16;
 if(x<3||b.bright>=.08)return;
 if(y+1<x*Math.Pow(ratio,.25)||y>ratio*(x+1)*2)
 throw new Exception("相邻曝光响应不一致，本轮保留亮度");
 }
 byte[] pixelBytes;Windows.Storage.Streams.Buffer pixelBuffer;
 long lastTick=long.MinValue;
 Shot Capture(int ev,CancellationToken token){

 token.ThrowIfCancellationRequested();CheckCover();if(manualExposure)gain.Fix(ev);
 int interval=Math.Max(frameMs,manualExposure?(int)Math.Ceiling(1000*Math.Pow(2,ev)):frameMs);
 if(token.WaitHandle.WaitOne(Math.Max(150,interval*4)))token.ThrowIfCancellationRequested();
 using(var stale=reader.TryAcquireLatestFrame()){}
 var values=new List<Shot>();
 var watch=System.Diagnostics.Stopwatch.StartNew();
 while(watch.ElapsedMilliseconds<Math.Max(1500,interval*10)){
 if(token.WaitHandle.WaitOne(Math.Max(10,interval/2)))token.ThrowIfCancellationRequested();
 using(var f=reader.TryAcquireLatestFrame()){
 if(f==null)continue;
 if(f.SystemRelativeTime.HasValue){
 long tick=f.SystemRelativeTime.Value.Ticks;if(tick<=lastTick)continue;lastTick=tick;
 }
 var b=f.VideoMediaFrame.SoftwareBitmap;
 if(b==null)continue;
 int count=checked(b.PixelWidth*b.PixelHeight);
 int length=nv?checked(count+count/2):checked(count*4);
 if(pixelBytes==null||pixelBytes.Length!=length){
     pixelBytes=new byte[length];pixelBuffer=new Windows.Storage.Streams.Buffer((uint)length);
 }
 var buf=pixelBuffer;
 b.CopyToBuffer(buf);if(buf.Length<length)continue;
 byte[] data=pixelBytes;
 using(var r=DataReader.FromBuffer(buf))r.ReadBytes(data);
 CheckCover();if(manualExposure)gain.Verify();
 if(nv&&b.BitmapPixelFormat!=BitmapPixelFormat.Nv12)throw new Exception("亮度格式不匹配");
 var shot=MatrixMeter.Frame(data,b.PixelWidth,b.PixelHeight,nv);
 if(!manualExposure)shot=MatrixMeter.ConvertFrame(shot,full,false);
 // Check white balance stability without forcing a particular colour temperature.
 double u=0,v=0;int samples=0;
 for(int j=nv?count:0;j+2<data.Length;j+=nv?32:64){
 u+=nv?data[j]:data[j]-data[j+1];
 v+=nv?data[j+1]:data[j+2]-data[j+1];samples++;
 }
 if(samples>0){shot.chromaU=u/samples;shot.chromaV=v/samples;}
 values.Add(shot);
 if(values.Count<4)continue;
 values.RemoveAt(0);
 var sorted=values.OrderBy(x=>x.y).ToArray();
 double tolerance=Math.Max(.5,(sorted[1].y-16)*.05);
 if(sorted[2].y-sorted[0].y<=tolerance&&
 sorted.Max(z=>z.chromaU)-sorted.Min(z=>z.chromaU)<=4&&
 sorted.Max(z=>z.chromaV)-sorted.Min(z=>z.chromaV)<=4)return sorted[1];
 }}
 throw new Exception("画面未稳定，本轮保留亮度");
 }
 public void Dispose(){
 try{
 if(pixelBytes!=null)Array.Clear(pixelBytes,0,pixelBytes.Length);pixelBuffer=null;
 try{gain.Restore();}catch(RestoreError){}
 }finally{
 try{try{if(reader!=null)reader.Dispose();}finally{if(cap!=null)cap.Dispose();}}
 finally{gain.CheckAfterClose();}
 }}
 public static void RetryControl(string id){readOnlyDevices.Remove(id);}
 static readonly HashSet<string> readOnlyDevices=new HashSet<string>();
 public static Reading Measure(CancellationToken token){
 var camera=CameraChoice.Resolve();
 bool safe=readOnlyDevices.Contains(camera.id);
 try{return ReadDevice(camera,token,safe);}
 catch(ControlFailure){
 // The using block verified restoration before a second capture is allowed.
 token.ThrowIfCancellationRequested();readOnlyDevices.Add(camera.id);
 return ReadDevice(camera,token,true);
 }
 }
 static Reading ReadDevice(CameraChoice camera,CancellationToken token,bool safe){
 using(var c=new Cam()){
 token.ThrowIfCancellationRequested();
 try{c.Open(camera,token,safe);}
 catch(COMException){if(c.manualExposure)throw new ControlFailure();throw;}
 c.CheckCover();
 Reading result;
 if(!c.manualExposure)result=c.Compatible(token);
 else{
 var e=c.gain.stops;
 Shot s=c.Capture(e[0],token),m=c.Capture(e[1],token),l=c.Capture(e[2],token);
 c.CheckCover();
 result=MatrixMeter.Evaluate(s,m,l,Math.Pow(2,e[2]-e[0]),Math.Pow(2,e[2]-e[1]),c.full,c.fixedLimited,c.gain.fixedGain,c.meterPath);
 c.full=result.full;
 result.mode=(c.gain.fixedGain?"锁定增益":"仅锁曝光")+"  "+string.Join(" / ",e);
 }
 result.source="Cam-"+camera.id+"-"+result.mode+"-"+(c.nv?"Y":"RGB")+(c.full?"F":"L")+(result.gamma?"-sRGB":"");
 return result;
 }}
}
static class PanelLight{
 public static int Read(){
 using(var q=new ManagementObjectSearcher(@"root\WMI","SELECT * FROM WmiMonitorBrightness WHERE Active=True"))
 using(var results=q.Get())foreach(ManagementObject m in results)using(m)return Convert.ToInt32(m["CurrentBrightness"]);
 throw new Exception("未检测到内屏");
 }
 public static void Set(int value){
 using(var q=new ManagementObjectSearcher(@"root\WMI","SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=True"))
 using(var results=q.Get())foreach(ManagementObject m in results)using(m){
 object r=m.InvokeMethod("WmiSetBrightness",new object[]{(uint)0,(byte)value});
 if(Convert.ToInt32(r)!=0)throw new Exception("内屏拒绝调整亮度");return;}
 throw new Exception("内屏亮度控制不可用");
 }
}
class CrispForm:Form{
 [DllImport("user32.dll")]static extern uint GetDpiForSystem();
 public static float D=GetDpiForSystem()/96f;
 protected float z=1;
 static int I(double v){return (int)Math.Round(v);}
 public CrispForm(){AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;}
 public static GraphicsPath Box(float x,float y,float w,float h,float r){
 var p=new GraphicsPath();float a=2*r;p.AddArc(x,y,a,a,180,90);p.AddArc(x+w-a,y,a,a,270,90);p.AddArc(x+w-a,y+h-a,a,a,0,90);p.AddArc(x,y+h-a,a,a,90,90);p.CloseFigure();return p;}
 public static Color C(string hex){return ColorTranslator.FromHtml("#"+hex);}
 bool fitted;
 protected override void OnLoad(EventArgs e){
 if(!fitted){
 fitted=true;
 var area=Screen.FromControl(this).WorkingArea;
 var old=ClientSize;
 z=Math.Min(D,Math.Min((area.Height-66f)/old.Height,(area.Width-28f)/old.Width));
 z=Math.Max(.75f,z);
 SuspendLayout();
 var items=Controls.Cast<Control>().Select(c=>new{c,b=c.Bounds,f=c.Font}).ToArray();
 ClientSize=new System.Drawing.Size(I(old.Width*z),I(old.Height*z));
 Font=new Font(Font.FontFamily,Font.Size*z,Font.Style,GraphicsUnit.Pixel);
 foreach(var a in items){
 var c=a.c;
 c.Font=new Font(a.f.FontFamily,a.f.Size*z,a.f.Style,GraphicsUnit.Pixel);
 c.SetBounds(I(a.b.X*z),I(a.b.Y*z),I(a.b.Width*z),I(a.b.Height*z));
 if(c is ListView)foreach(ColumnHeader col in ((ListView)c).Columns)col.Width=I(col.Width*z);if(c is Label)c.BackColor=Color.Transparent;
 if(c is NumericUpDown)((NumericUpDown)c).TextAlign=HorizontalAlignment.Center;
 if(c is SoftButton)((SoftButton)c).scale=z;
 if(c is Switcher)((Switcher)c).scale=z;
 }
 ResumeLayout(true);
 if(Owner!=null)CenterToParent();else CenterToScreen();
 }
 base.OnLoad(e);
 }
}
class SoftButton:Button{
 public float scale=1;
 bool hover,down;
 public SoftButton(){DoubleBuffered=true;UseVisualStyleBackColor=false;}
 protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
 protected override void OnMouseLeave(EventArgs e){hover=down=false;Invalidate();base.OnMouseLeave(e);}
 protected override void OnMouseDown(MouseEventArgs e){down=true;Invalidate();base.OnMouseDown(e);}
 protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
 g.Clear(Parent is LightEase&&Top>220*scale&&Top<690*scale?Color.White:Parent.BackColor);
 bool primary=ForeColor.ToArgb()==Color.White.ToArgb();
 var bg=CrispForm.C(primary?(down?"064D4E":hover?"08746E":"09625F"):(down?"C5E3DF":hover?"DBF0EC":"ECF5F3"));
 using(var p=CrispForm.Box(.5f,.5f,Width-1,Height-1,8*scale))
 using(var b=new SolidBrush(Enabled?bg:CrispForm.C("E9EEEF"))){g.FillPath(b,p);if(Focused&&ShowFocusCues)g.DrawPath(Pens.CadetBlue,p);}
 TextRenderer.DrawText(g,Text,Font,ClientRectangle,Enabled?ForeColor:Color.Gray,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
 }
}
class Switcher:CheckBox{
 public float scale=1;
 public Switcher(){DoubleBuffered=true;Cursor=Cursors.Hand;}
 protected override void OnPaint(PaintEventArgs e){
 var g=e.Graphics;g.Clear(Color.White);g.SmoothingMode=SmoothingMode.AntiAlias;
 float s=scale,x=Width-38*s,y=(Height-20*s)/2;
 using(var p=CrispForm.Box(x,y,37*s,20*s,10*s))using(var b=new SolidBrush(CrispForm.C(Checked?"0D8076":"BCCACD")))g.FillPath(b,p);
 g.FillEllipse(Brushes.White,x+(Checked?20:3)*s,y+3*s,14*s,14*s);
 TextRenderer.DrawText(g,Text,Font,ClientRectangle,ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
 if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
 }
}

partial class LightEase:CrispForm{
 ToolTip exposureTip=new ToolTip{AutoPopDelay=12000}; Label details,status,light,panel,goal,info;
 Button start,check,cal,adjustNow;
 NumericUpDown low,high;
 NotifyIcon tray;
 Icon sunTray;
 [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
 static bool LightBar(){
 if(SystemInformation.HighContrast)return SystemColors.Window.GetBrightness()>.5;
 try{return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","SystemUsesLightTheme",1))!=0;}catch{return true;}
 }
 static Icon SunSymbol(int n,bool light){
 Color ink=SystemInformation.HighContrast?SystemColors.WindowText:(light?Color.FromArgb(24,24,24):Color.FromArgb(250,250,250));
 using(var bmp=new Bitmap(n,n,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
 double pen=Math.Max(1.25,n/15.0),radius=n*.228;
 for(int j=0;j<n;j++)for(int i=0;i<n;i++){
 int hits=0;
 for(int v=0;v<12;v++)for(int u=0;u<12;u++){
 double x=i+(u+.5)/12-n*.5,y=j+(v+.5)/12-n*.5;
 double r=Math.Sqrt(x*x+y*y);
 if(Math.Abs(r-radius)<=pen/2){hits++;continue;}
 double a=Math.Atan2(y,x);double angle=a-Math.Round(a*4/Math.PI)*Math.PI/4;
 double along=r*Math.Cos(angle),side=r*Math.Sin(angle);
 double gap=along-Math.Max(.355*n,Math.Min(.401*n,along));
 if(gap*gap+side*side<=pen*pen*.25)hits++;
 }
 if(hits>0)bmp.SetPixel(i,j,Color.FromArgb((hits*255+72)/144,ink));
 }
 var h=bmp.GetHicon();
 try{using(var borrowed=Icon.FromHandle(h))return (Icon)borrowed.Clone();}finally{DestroyIcon(h);}
 }}
 void RefreshSun(){
 if(closing||IsDisposed||tray==null)return;
 var prior=sunTray;sunTray=SunSymbol(Math.Max(16,SystemInformation.SmallIconSize.Width),LightBar());
 tray.Icon=sunTray;if(prior!=null)prior.Dispose();
 }
 void ThemeChanged(object sender,UserPreferenceChangedEventArgs e){
 if(!closing&&IsHandleCreated)try{BeginInvoke(new Action(RefreshSun));}catch(InvalidOperationException){}
 }

 bool running,busy,locked,closing;
 int last=-1;
  System.Collections.Generic.SortedDictionary<int,int> curve=new System.Collections.Generic.SortedDictionary<int,int>();
 void Defaults(){
 curve.Clear();curve[0]=0;curve[30]=30;
 }
 bool editing;
 Button manage;
 ToolStripItem manageItem;
 double? latest;
 bool single=true;
 int cx=30,cy=30,leftX=0,rightX=100;bool applying;
 void Learn(double x,int y){
 int k=(int)Math.Round(x);
 y=Math.Max((int)low.Value,Math.Min((int)high.Value,y-offset));
 if(style!=0){CopyPreset();}
 if(single){if(k<=leftX){low.Value=Math.Min((int)high.Value-1,y);}else if(k>=rightX){high.Value=Math.Max((int)low.Value+1,y);}else{cx=k;cy=y;}}
 else{
 if(curve.Any(p=>p.Key<k&&p.Value>y||p.Key>k&&p.Value<y))throw new Exception("与已有校准点冲突，请先调整曲线");
 curve[k]=y;
 }Save();}
 public int Map(double x){return (int)Math.Round(Plot(x),MidpointRounding.AwayFromZero);}
 double Plot(double x){return Math.Max((int)low.Value,Math.Min((int)high.Value,BaseMap(x)+offset));}
 double BaseMap(double x){
 int a=(int)low.Value,b=(int)high.Value;
 if(style!=0)return PointEditor.Exact(presets108[style],x,a,b);
 if(!single)return PointEditor.Exact(curve,x,a,b);
 return CurveWindow.Bounded(x,cx,cy,a,b,leftX,rightX);}

 void Manage(){
 if(editing||busy||closing)return;
 editing=true;tray.ContextMenuStrip.Enabled=false;
 try{
 int brightness;if(!int.TryParse(panel.Text.TrimEnd('%'),out brightness))brightness=Map(30);
 using(var editor=new CurveWindow(style==0?curve:presets108[style],(int)low.Value,(int)high.Value,(int)Math.Round(latest??30),brightness,single&&style==0,cx,cy,leftX,rightX)){
 editor.Icon=Icon;
 if(editor.ShowDialog(this)!=DialogResult.OK)return;
 style=0;curve=editor.points;single=editor.single;if(single){cx=editor.straight?0:editor.px;cy=editor.py;leftX=editor.leftX;rightX=editor.rightX;applying=true;low.Value=editor.lo;high.Value=editor.hi;applying=false;}
 if(latest.HasValue)goal.Text=Map(latest.Value)+"%";
 status.Text=running?"已保存校准点，将在下一轮测光时应用":"已保存校准点   ·   自动调节已暂停";
 Save();
 }
 }finally{editing=false;tray.ContextMenuStrip.Enabled=true;}
 }
 void Describe(){
 if(graph108!=null){SyncControls();graph108.Invalidate();if(latest.HasValue)goal.Text=Map(latest.Value)+"%";}
 if(style!=0){info.Text=styles[style]+"曲线   ·   拖动调整，右键删点";return;}
 if(single){info.Text=cx==0?"直线映射":"单点曲线   ·   明暗 "+cx+"  →  "+Map(cx)+"%";exposureTip.SetToolTip(info,"点击亮度曲线，拖动橙色控制点");return;}info.Text=curve.Count+" 个校准点    "+string.Join("    ",curve.Take(1).Select(k=>k.Key+" → "+k.Value+"%"))+(curve.Count>1?"  …":"");
 exposureTip.SetToolTip(info,"明暗指数 → 屏幕亮度\n"+string.Join("\n",curve.Take(12).Select(k=>k.Key+" → "+k.Value+"%")));
 }
 DateTime began,restUntil;
 NumericUpDown seconds;
 CheckBox unlock,idle;
 Label duration;
 ToolStripMenuItem toggleItem,once;
 bool pending;
 uint previous;
 [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
 struct Input{public uint size,time;}
 [System.Runtime.InteropServices.DllImport("user32.dll")]
 static extern bool GetLastInputInfo(ref Input input);
 static uint InputTime(){var input=new Input{size=8};return GetLastInputInfo(ref input)?input.time:0;}
 static bool Active(uint now,uint input,uint before){return input!=before&&unchecked(now-input)<30000;}
 void Poll(){
 if(editing||moving108||!running||locked||busy||closing)return;
 if(asking)return;if(Meter.cameraPath&&!usingSensor&&!manualHold&&!(CameraChoice.confirm&&needsConfirm)&&(waitingDevice||needsConfirm||CameraChoice.saved.Length>0))CheckDevices();if(pending){pending=false;Sample(false,true);return;}
 if(DateTime.UtcNow<restUntil||Meter.cameraPath&&(waitingDevice||manualHold||needsConfirm))return;
 if((DateTime.UtcNow-began).TotalSeconds<(double)seconds.Value)return;
 if(idle.Checked&&!Active(unchecked((uint)Environment.TickCount),InputTime(),previous)){
 status.Text="等待键鼠操作   ·   已跳过本次测光";tray.Text="随光 · 等待键鼠操作";return;}
 Sample(false);
 }
 void UpdatePeriod(){
 int n=(int)seconds.Value;
 duration.Text="每 "+(n==3600?"1 小时":n<60?n+" 秒":(n/60)+" 分钟"+(n%60==0?"":(n%60)+" 秒"))+" 测光一次";
 }
 
 CancellationTokenSource stop;
 string file=Path.Combine(CameraChoice.Folder,"settings108.txt");
 string active="";
 void SelectProfile(string source){
 string key=Profile.Key(source);
 if(key==active)return;
 var path=Profile.FileFor(key);
 if(!File.Exists(path))path=Path.Combine(CameraChoice.Folder,"curve107-"+key+".txt");
 if(File.Exists(path)){
 int[] p;
 try{p=File.ReadAllLines(path).Select(int.Parse).ToArray();}
 catch(FormatException){BackupBad(path);throw new Exception("校准文件已损坏，保留当前亮度");}
 catch(OverflowException){BackupBad(path);throw new Exception("校准数值越界，保留当前亮度");}
 if(p.Length<8||p.Length%2!=0||p.Any(x=>x<0||x>201)||p[0]>=p[1]||p[1]>100||p[4]+2>p[5]||p[5]>100||p[3]>100||p.Skip(6).Any(x=>x>100))
 {BackupBad(path);throw new Exception("校准配置无效，已保留亮度");}
 applying=true;try{low.Value=p[0];high.Value=p[1];}finally{applying=false;}
 single=p[2]<101;cx=p[2]%101;cy=p[3];leftX=p[4];rightX=p[5];curve.Clear();
 for(int j=6;j<p.Length;j+=2)curve[p[j]]=p[j+1];
 PointEditor.FixOrder(curve);
 }else if(active!=""){
 Defaults();single=true;leftX=cx=0;rightX=100;cy=30;
 }
 bool first=active=="";
 active=key;latest=null;if(!first||File.Exists(OptionsPath()))LoadOptions();Save();
 }

 Color teal=Color.FromArgb(0,108,99),ink=Color.FromArgb(23,48,52),muted=Color.FromArgb(71,96,101);
 Label L(string t,int x,int y,int w,int h,float size,Color color,bool bold=false){
 var a=new Label{Text=t,Location=new System.Drawing.Point(x,y),Size=new System.Drawing.Size(w,h),Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel),ForeColor=color,TextAlign=ContentAlignment.MiddleLeft};
 Controls.Add(a);return a;}
 Button B(string t,int x,int y,int w,bool primary,Action act){
 var b=new SoftButton{Text=t,Location=new System.Drawing.Point(x,y),Size=new System.Drawing.Size(w,44),FlatStyle=FlatStyle.Flat,BackColor=primary?teal:Color.FromArgb(226,241,238),ForeColor=primary?Color.White:teal,Cursor=Cursors.Hand};
 b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>act();Controls.Add(b);return b;}
 NumericUpDown N(int x,int min,int max,int val){
 var n=new NumericUpDown{Location=new System.Drawing.Point(x,271),Width=82,Minimum=min,Maximum=max,Value=val,Font=new Font("Microsoft YaHei UI",17,GraphicsUnit.Pixel)};
 Controls.Add(n);return n;}
 void Save(){
 Describe();try{Directory.CreateDirectory(Path.GetDirectoryName(file));
 if(active!="")Profile.Write(Profile.FileFor(active),new[]{(int)low.Value,(int)high.Value,cx+(single?0:101),cy,leftX,rightX}.Concat(curve.SelectMany(p=>new[]{p.Key,p.Value})).Select(v=>v.ToString()).ToArray());
 Profile.Write(file,new[]{low.Value.ToString(),high.Value.ToString(),(cx+(single?0:101)).ToString(),cy.ToString(),seconds.Value.ToString(),unlock.Checked?"1":"0",idle.Checked?"1":"0"}.Concat(curve.SelectMany(p=>new[]{p.Key.ToString(),p.Value.ToString()})).Concat(new[]{leftX.ToString(),rightX.ToString()}).ToArray());
 SaveOptions();
 if(active!="")Profile.Write(Path.Combine(CameraChoice.Folder,"last108.txt"),new[]{active});}
 catch{status.Text="设置仅本次有效，无法写入配置";}}
 ComboBox closeChoice;
 bool explicitExit,asking;
 const string StartKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 const string StartName="LightEase";
 static string StartCommand{get{return "\""+Application.ExecutablePath+"\" --startup";}}
 Switcher autoStart;
 bool syncingStart;
 bool waitingDevice,needsConfirm,checking,manualHold,usingSensor;
 DateTime nextCheck;
 ToolStripMenuItem shutterItem;
 Button cameraOptions;
 void RefreshCamera(){
 if(cameraOptions==null)return;
 bool blocked=needsConfirm||manualHold;
 cameraOptions.Text=blocked?"恢复相机测光":"相机设置  ▾";
 shutterItem.Text=blocked?"相机已弹出，恢复测光":"相机已收起，暂停测光";
 }
 void ShutterToggle(){
 if(needsConfirm||manualHold){
 needsConfirm=manualHold=false;waitingDevice=false;
 status.Text="相机已就绪";pending=running;
 }else{
 manualHold=true;pending=false;if(stop!=null)stop.Cancel();
 status.Text="相机已暂停，点击左下角恢复测光";
 }
 RefreshCamera();Poll();
 }
 async void CheckDevices(){
 if(checking||DateTime.UtcNow<nextCheck)return;
 checking=true;nextCheck=DateTime.UtcNow.AddSeconds(3);
 try{
 var choices=await Task.Run(()=>CameraChoice.List());if(closing||locked||!running||manualHold)return;
 bool found=CameraChoice.Pick(choices)!=null;
 if(!found){waitingDevice=true;if(CameraChoice.confirm){needsConfirm=true;RefreshCamera();}return;}
 if(waitingDevice&&!CameraChoice.confirm&&!needsConfirm){waitingDevice=false;needsConfirm=false;pending=true;RefreshCamera();}
 }catch{}finally{checking=false;}
 }
 void CameraMenu(){
 if(asking||editing||closing)return;
 var m=new ContextMenuStrip{Font=new Font(Font.FontFamily,14*D,GraphicsUnit.Pixel)};
 var hold=m.Items.Add(needsConfirm||manualHold?"相机已弹出，恢复测光":"相机已收起，暂停测光",null,(o,e)=>ShutterToggle());
 hold.Enabled=!busy||(!needsConfirm&&!manualHold);
 var strict=(ToolStripMenuItem)m.Items.Add("弹出后手动确认（每次启动时）");
 strict.Checked=CameraChoice.confirm;strict.Enabled=!busy;
 var reset=m.Items.Add("重新检测曝光与灰度范围");
 reset.Enabled=!busy&&CameraChoice.saved.Length>0;
 reset.Click+=(o,e)=>{
 if(busy)return;
 try{MatrixMeter.Forget(CameraChoice.saved);Cam.RetryControl(CameraChoice.saved);
 status.Text="已清除学习值，下次测光时检测";}catch{status.Text="无法清除测光缓存";}
 };
 strict.Click+=(o,e)=>ChangeCamera(CameraChoice.saved,CameraChoice.title,!CameraChoice.confirm);
 m.Items.Add(new ToolStripSeparator());
 m.Items.Add("选择摄像头").Enabled=false;
 var pendingItem=m.Items.Add("正在读取设备列表…");pendingItem.Enabled=false;
 m.Closed+=(o,e)=>{if(IsHandleCreated&&!closing)BeginInvoke(new Action(()=>{if(!m.IsDisposed&&!m.Visible)m.Dispose();}));};
 m.Show(cameraOptions,0,cameraOptions.Height);
 FillCameraMenu(m,pendingItem);
 }
 async void FillCameraMenu(ContextMenuStrip m,ToolStripItem item){
 try{
 var devices=await Task.Run(()=>CameraChoice.List());if(m.IsDisposed||m.Disposing||!m.Visible||closing)return;
 if(devices.Length==0){item.Text="未发现可用彩色摄像头";return;}
 m.Items.Remove(item);item.Dispose();
 var selected=CameraChoice.Pick(devices);if(selected==null&&CameraChoice.saved.Length>0)m.Items.Add("已选设备离线："+CameraChoice.title).Enabled=false;
 foreach(var device in devices){
 var opt=(ToolStripMenuItem)m.Items.Add(device.name+(device.front?"（前置）":""));
 opt.Checked=device==selected;opt.Enabled=!busy;
 opt.Click+=(o,e)=>ChangeCamera(device.id,device.name,CameraChoice.confirm);
 }
 }catch{if(!closing&&!m.IsDisposed&&!m.Disposing&&m.Visible&&!item.IsDisposed)item.Text="设备列表暂时不可用";}
 }
 void ChangeCamera(string id,string name,bool confirm){
 if(busy)return;
 try{CameraChoice.Save(id,name,confirm);}
 catch{status.Text="未能保存摄像头设置";return;}
 needsConfirm=confirm;manualHold=false;waitingDevice=false;pending=running&&!confirm;
 status.Text=confirm?"已暂停相机，点击左下角恢复测光":"已更新相机设置";
 RefreshCamera();
 }

 void AddAutoStart(){
 autoStart=new Switcher{Text="开机自启动",Left=411,Top=479,Width=310,Height=32};
 Controls.Add(autoStart);
 L("登录后在托盘运行，自动开启亮度调节。",410,511,322,24,12,muted);
 try{using(var key=Registry.CurrentUser.OpenSubKey(StartKey)){
 autoStart.Checked=key!=null&&string.Equals(key.GetValue(StartName) as string,StartCommand,StringComparison.OrdinalIgnoreCase);
 }}catch{autoStart.Enabled=false;autoStart.Text="无法读取开机启动设置";}
 autoStart.CheckedChanged+=(o,e)=>{
 if(syncingStart)return;
 bool enable=autoStart.Checked;
 try{
 using(var key=Registry.CurrentUser.CreateSubKey(StartKey)){
 if(enable)key.SetValue(StartName,StartCommand,RegistryValueKind.String);
 else if(string.Equals(key.GetValue(StartName) as string,StartCommand,StringComparison.OrdinalIgnoreCase))key.DeleteValue(StartName,false);
 if((string.Equals(key.GetValue(StartName) as string,StartCommand,StringComparison.OrdinalIgnoreCase))!=enable)throw new Exception("启动设置未能保存");
 }
 }catch(Exception ex){
 syncingStart=true;autoStart.Checked=!enable;syncingStart=false;
 MessageBox.Show(this,"无法更改开机自启动设置。\n"+ex.Message,"随光",MessageBoxButtons.OK,MessageBoxIcon.Warning);
 }
 };
 }
 void StartInTray(){
 // Create the message target without showing or minimizing a window.
 var handle=Handle;
 BeginInvoke(new Action(()=>{if(!closing&&!running)Toggle();}));
 }

 void AddCloseChoice(){
 L("关闭主窗口时",410,545,112,36,15,ink);
 closeChoice=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Left=537,Top=549,Width=185,FlatStyle=FlatStyle.Standard};
 closeChoice.Items.AddRange(new object[]{"每次询问","最小化到托盘","直接退出程序"});
 Controls.Add(closeChoice);
 string pref=Path.Combine(Path.GetDirectoryName(file),"close-mode.txt");
 int mode=0;
 try{if(File.Exists(pref))int.TryParse(File.ReadAllText(pref),out mode);}catch{}
 closeChoice.SelectedIndex=mode==1||mode==2?mode:0;
 closeChoice.SelectedIndexChanged+=(o,e)=>{
 try{Directory.CreateDirectory(Path.GetDirectoryName(pref));File.WriteAllText(pref,closeChoice.SelectedIndex.ToString());}
 catch{MessageBox.Show(this,"无法保存关闭方式，本次选择仅在当前运行期间有效。","随光",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
 };
 }
 bool ShouldExit(FormClosingEventArgs args){
 if(closing||explicitExit||args.CloseReason!=CloseReason.UserClosing)return true;
 if(asking)return false;
 int action=closeChoice.SelectedIndex;
 if(action==0){
 asking=true;tray.ContextMenuStrip.Enabled=false;
 try{
 using(var ask=new CloseChoice(Icon)){
 var result=ask.ShowDialog(this);
 if(result!=DialogResult.Yes&&result!=DialogResult.No)return false;
 action=result==DialogResult.Yes?1:2;
 if(ask.remember.Checked)closeChoice.SelectedIndex=action;
 }
 }finally{asking=false;if(!closing)tray.ContextMenuStrip.Enabled=true;}
 }
 if(action==1){Hide();return false;}
 return true;
 }

 protected override void OnPaintBackground(PaintEventArgs e){
 var g=e.Graphics;g.Clear(C("F2F6F7"));var state=g.Save();g.ScaleTransform(z,z);g.SmoothingMode=SmoothingMode.AntiAlias;
 foreach(int x in new[]{24,390}){
 using(var box=Box(x,250,354,434,16))using(var outline=new Pen(C("DFE8EA"))){g.FillPath(Brushes.White,box);g.DrawPath(outline,box);}
 using(var pen=new Pen(C("E9EFEF")))g.DrawLine(pen,x+20,304,x+334,304);
 }
 using(var box=Box(24,78,720,154,18)){
 var clip=g.Save();g.SetClip(box);
 using(var sky=new LinearGradientBrush(new Rectangle(24,78,720,154),C("123D46"),C("348888"),5f))g.FillPath(sky,box);
 for(int i=5;i>0;i--)using(var b=new SolidBrush(Color.FromArgb(14,246,226,165)))g.FillEllipse(b,637-i*17,151-i*17,i*34,i*34);
 using(var b=new SolidBrush(C("FFE3A0")))g.FillEllipse(b,603,117,68,68);
 for(int j=0;j<3;j++){
 var pts=new System.Drawing.PointF[263];for(int i=0;i<=260;i++){
 double v=i/260.0;
 pts[i]=new PointF(476+i*1.05f,(float)(210+j*17-52*v+15*Math.Sin(7*v+j*1.7)+6*Math.Sin(12*v+j*1.7)));}
 pts[261]=new PointF(750,243);pts[262]=new PointF(476,243);
 using(var b=new SolidBrush(C(new[]{"68ADA3","368D87","195F64"}[j])))g.FillPolygon(b,pts);
 }
 using(var fade=new LinearGradientBrush(new Rectangle(470,78,105,155),C("286F72"),Color.FromArgb(0,40,111,114),0f))g.FillRectangle(fade,470,78,105,155);
 using(var pen=new Pen(Color.FromArgb(52,255,255,255))){g.DrawLine(pen,181,106,181,171);g.DrawLine(pen,339,106,339,171);}
 g.Restore(clip);}
 using(var p=new Pen(C("0B726B"),2.3f)){
 p.StartCap=p.EndCap=LineCap.Round;
 for(int a=0;a<8;a++){double t=a*Math.PI/4;g.DrawLine(p,44+(float)Math.Cos(t)*12,39+(float)Math.Sin(t)*12,44+(float)Math.Cos(t)*16,39+(float)Math.Sin(t)*16);}
 g.DrawEllipse(p,36,31,16,16);}
 using(var b=new SolidBrush(C("F2B650")))g.FillPie(b,37,32,14,14,-70,180);
 g.Restore(state);
 }

 public LightEase(){
 Text="随光 10.8  ·  内屏自动亮度";Font=new Font("Microsoft YaHei UI",15,GraphicsUnit.Pixel);
 ClientSize=new System.Drawing.Size(768,746);BackColor=C("F2F6F7");ForeColor=ink;
 FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
 Icon=new Icon(typeof(LightEase).Assembly.GetManifestResourceStream("sun.ico"),32,32);
 L("随光",72,14,76,48,26,ink,true);
 status=L("已暂停   ·   点击测光查看当前环境",151,15,276,48,14,muted);
 adjustNow=B("立即调节",438,18,132,true,()=>Sample(false,true));
 exposureTip.SetToolTip(adjustNow,"立即测光并调整一次亮度，不改变自动调节状态。");
 start=B("开启自动调节",582,18,162,false,Toggle);
 var soft=C("C7E6E2");
 L("环境明暗",49,98,126,24,14,soft);L("屏幕亮度",207,98,126,24,14,soft);L("目标亮度",365,98,126,24,14,soft);
 light=L("—",46,123,132,56,36,Color.White,true);panel=L("—",204,123,136,56,36,Color.White,true);goal=L("—",362,123,139,56,36,C("FFE4A7"),true);
 details=L("测光后显示传感器或相机读数",49,185,465,30,13,soft);
 L("亮度调节",44,261,165,34,17,ink,true);
 L("内置显示屏",244,263,113,30,13,muted).TextAlign=ContentAlignment.MiddleRight;
 L("自动化与偏好",410,261,250,34,17,ink,true);
 L("最低亮度 %",44,312,97,27,13,muted);low=N(44,0,99,0);low.Top=342;low.Width=90;
 L("最高亮度 %",151,312,97,27,13,muted);high=N(151,1,100,90);high.Top=342;high.Width=90;
 L("测光间隔",410,313,84,34,15,ink);
 seconds=N(503,2,3600,20);seconds.Top=316;seconds.Width=72;
 L("秒",582,313,32,34,14,muted);
 duration=L("",411,350,309,24,13,muted);
 var presets=new ContextMenuStrip{Font=new Font(Font.FontFamily,14*D,GraphicsUnit.Pixel)};
 foreach(int v in new[]{2,5,10,20,30,60,120,300,600,900,1800,3600}){
 int val=v;presets.Items.Add(v<60?v+" 秒":v==3600?"1 小时":v/60+" 分钟",null,(o,e)=>seconds.Value=val);}
 Button quick=null;quick=B("常用  ▾",621,312,101,false,()=>presets.Show(quick,0,quick.Height));quick.Height=35;
 unlock=new Switcher{Text="解锁后立即调节",Checked=true,Left=411,Top=377,Width=310,Height=32};
 idle=new Switcher{Text="键鼠空闲时跳过测光",Checked=true,Left=411,Top=418,Width=310,Height=32};
 Controls.Add(unlock);Controls.Add(idle);
 L("空闲 30 秒或本轮无操作时跳过，恢复后补测。",410,450,322,24,12,muted);

 Defaults();LoadSettings();
 UpdatePeriod();seconds.ValueChanged+=(o,e)=>{UpdatePeriod();Save();};
 unlock.CheckedChanged+=(o,e)=>Save();idle.CheckedChanged+=(o,e)=>Save();
 low.ValueChanged+=(o,e)=>{if(applying)return;if(low.Value>=high.Value)high.Value=low.Value+1;Save();};
 high.ValueChanged+=(o,e)=>{if(applying)return;if(high.Value<=low.Value)low.Value=high.Value-1;Save();};
 SetupCurve();
 Describe();
 check=B("测光",44,620,99,false,()=>Sample(false));
 cal=B("按当前亮度校准",154,620,202,true,()=>Sample(true));
 AddCloseChoice();AddAutoStart();
 CameraChoice.Load();needsConfirm=CameraChoice.confirm;cameraOptions=B("相机设置  ▾",26,692,155,false,()=>{if(needsConfirm||manualHold)ShutterToggle();else CameraMenu();});cameraOptions.Height=36;L("优先使用光线传感器。仅相机测光时亮灯，画面不保存。",199,692,455,36,13,muted);
 L("v10.8",670,692,70,36,13,muted).TextAlign=ContentAlignment.MiddleRight;

 tray=new NotifyIcon{Text="随光 · 已暂停 · 左键调节一次"};RefreshSun();tray.Visible=true;SystemEvents.UserPreferenceChanged+=ThemeChanged;
 var menu=new ContextMenuStrip{ShowImageMargin=false,Font=new Font(Font.FontFamily,14*D,GraphicsUnit.Pixel),Padding=new Padding(5)};
 once=(ToolStripMenuItem)menu.Items.Add("立即调节一次",null,(o,e)=>Sample(false,true));
 toggleItem=(ToolStripMenuItem)menu.Items.Add("开启自动调节",null,(o,e)=>Toggle());
 shutterItem=(ToolStripMenuItem)menu.Items.Add("暂停相机",null,(o,e)=>ShutterToggle());RefreshCamera();menu.Items.Add(new ToolStripSeparator());
 manageItem=menu.Items.Add("亮度曲线",null,(o,e)=>{if(!editing){Restore();Manage();}});menu.Items.Add("打开设置",null,(o,e)=>Restore());menu.Items.Add("退出随光",null,(o,e)=>{explicitExit=true;Close();});
 foreach(ToolStripItem item in menu.Items)if(item is ToolStripMenuItem)item.Padding=new Padding(8,6,12,6);
 menu.Opening+=(o,e)=>{manageItem.Enabled=!busy&&!editing;once.Enabled=!busy&&!locked;toggleItem.Enabled=running||!busy;toggleItem.Text=start.Text;};
 tray.ContextMenuStrip=menu;
 tray.MouseClick+=(o,e)=>{if(e.Button==MouseButtons.Left)Sample(false,true);};
 Resize+=(o,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
 Shown+=(o,e)=>{try{last=PanelLight.Read();panel.Text=last+"%";}catch(Exception ex){status.Text=ex.Message;}};
 SystemEvents.SessionSwitch+=Switch;
 var timer=new System.Windows.Forms.Timer{Interval=200};timer.Tick+=(o,e)=>Poll();timer.Start();
 FormClosing+=(o,e)=>{if(!ShouldExit(e)){e.Cancel=true;return;}closing=true;running=false;timer.Stop();if(stop!=null)stop.Cancel();if(busy){e.Cancel=true;status.Text="正在释放相机，请稍候";return;}SystemEvents.UserPreferenceChanged-=ThemeChanged;tray.Visible=false;tray.Dispose();if(sunTray!=null)sunTray.Dispose();SystemEvents.SessionSwitch-=Switch;};
 }
 void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
 void Switch(object sender,SessionSwitchEventArgs e){
 if(closing)return;
 if(InvokeRequired){BeginInvoke(new Action(()=>Switch(sender,e)));return;}
 if(e.Reason==SessionSwitchReason.SessionLock){locked=true;pending=false;if(stop!=null)stop.Cancel();}
 if(e.Reason==SessionSwitchReason.SessionUnlock){locked=false;pending=running&&unlock.Checked;Poll();}
 }
 void Toggle(){
 if(editing||closing||(!running&&busy))return;
 pending=false;running=!running;start.Text=running?"暂停自动调节":"开启自动调节";
 tray.Text=running?"随光 · 自动调节中":"随光 · 已暂停";
 if(running){last=-1;Sample(false);}
 else{if(stop!=null)stop.Cancel();status.Text="已暂停   ·   保留当前屏幕亮度";}
 }
 async void Sample(bool calibrate,bool immediate=false){
 if(asking||editing||busy||locked||closing||moving108)return;
 bool cameraBlocked=needsConfirm||manualHold;began=DateTime.UtcNow;previous=InputTime();
 tray.Text="随光 · 正在测光";
 busy=true;graph108.Enabled=false;adjustNow.Enabled=false;manage.Enabled=false;cal.Enabled=check.Enabled=false;start.Enabled=running;
 stop=new CancellationTokenSource();var token=stop.Token;
 status.Text="正在测光   ·   优先使用光线传感器";
 try{
 var reading=await Task.Run(()=>Meter.Read(token,cameraBlocked));if(token.IsCancellationRequested||closing||locked)return;SelectProfile(reading.source);usingSensor=reading.lux.HasValue;waitingDevice=false;double s=reading.index;latest=s;diagnosis=reading.Breakdown();
 details.Text=reading.Summary();exposureTip.SetToolTip(details,reading.Breakdown());
 light.Text=Math.Round(s).ToString();int current=PanelLight.Read();panel.Text=current+"%";
 bool manual=!immediate&&running&&last>=0&&Math.Abs(current-last)>1;
 if(calibrate){Learn(s,current);}
 
 int target=Map(s);
 goal.Text=target+"%";graph108.Invalidate();
 if((running||immediate)&&!calibrate&&!manual&&target!=current){
 PanelLight.Set(target);
 last=target;panel.Text=target+"%";
 // The write is immediate. Only retry the readback if the panel is still updating.
 for(int i=0;i<5;i++){
 await Task.Delay(90);if(closing||token.IsCancellationRequested)return;
 current=PanelLight.Read();if(current==target)break;
 }
 panel.Text=current+"%";
 if(Math.Abs(current-target)>1)throw new Exception("内屏未响应，请检查系统亮度设置");
 }
 last=current;
 status.Text=(running?"自动调节中":"已暂停")+"   ·   "+(calibrate?"已记录当前光线与亮度":manual?"已保留本轮手动亮度，点校准可记住":"最近测光  "+DateTime.Now.ToString("HH:mm:ss"));
 }catch(CameraWait ex){latest=null;graph108.Invalidate();Report("设备等待",ex);if(!closing&&!token.IsCancellationRequested){usingSensor=false;if(!cameraBlocked){waitingDevice=!ex.shutter;needsConfirm=ex.shutter;}status.Text=ex.Message;details.Text="未调整亮度，等待摄像头可用";light.Text=goal.Text="—";RefreshCamera();}}catch(RestoreError ex){Report("相机恢复",ex);running=false;pending=false;start.Text="开启自动调节";details.Text="无法确认相机设置已恢复";status.Text="已暂停，请检查摄像头设置";MessageBox.Show("未能确认原曝光和增益已恢复。已暂停调节，请在相机设置中检查曝光和增益。","随光",MessageBoxButtons.OK,MessageBoxIcon.Warning);}catch(Exception ex){if(!closing&&!token.IsCancellationRequested){latest=null;graph108.Invalidate();Report("测光或背光",ex);status.Text=(running?"稍后重试":"测光失败")+"   ·   "+(ex is UnauthorizedAccessException?"请允许桌面应用访问摄像头":ex.Message);light.Text="—";goal.Text="—";details.Text="本次未取得稳定读数";exposureTip.SetToolTip(details,null);}}
 finally{if(Meter.cameraPath)restUntil=DateTime.UtcNow.AddSeconds(2);busy=false;if(!closing)graph108.Enabled=true;stop.Dispose();stop=null;if(closing){BeginInvoke(new Action(Close));}else{adjustNow.Enabled=manage.Enabled=cal.Enabled=check.Enabled=start.Enabled=true;tray.Text="随光 · "+(running?"自动调节中":"已暂停")+" · "+(light.Text=="—"?"请打开设置查看":"亮度 "+panel.Text);}}
 }
 [STAThread] public static void Main(string[] args){bool startup=args.Any(x=>string.Equals(x,"--startup",StringComparison.OrdinalIgnoreCase));
 bool first;using(var mutex=new Mutex(true,"Local\\LightEaseLG16Z",out first)){
 if(!first){if(startup)return;MessageBox.Show("随光已运行。右键托盘图标可打开设置。如需切换版本，请先选择“退出随光”。");return;}
 Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);using(var app=new LightEase()){if(startup){using(var context=new ApplicationContext()){app.FormClosed+=(o,e)=>context.ExitThread();app.StartInTray();Application.Run(context);}}else Application.Run(app);}}}
}

















class PointEditor:CrispForm{
 public SortedDictionary<int,int> points;
 readonly int lo,hi;
 ListView rows;
 NumericUpDown x,y,probe;
 Label preview,note;
 Panel graph;
 Button edit,remove,save;
 int? selected;
 bool refreshing,dirty;
 Color teal=Color.FromArgb(0,108,99),ink=Color.FromArgb(23,48,52);
 public static void FixOrder(SortedDictionary<int,int> pts){
 int last=0;
 foreach(int i in pts.Keys.ToArray())pts[i]=last=Math.Max(last,pts[i]);
 }
 static double Tangent(double[] h,double[] d,int i){
 if(i==0)return d[0];
 if(i==d.Length)return d.Last();
 if(d[i-1]*d[i]<=0)return 0;
 double a=2*h[i]+h[i-1],b=h[i]+2*h[i-1];
 return (a+b)/(a/d[i-1]+b/d[i]);
 }
 public static int Evaluate(SortedDictionary<int,int> pts,double input,int min,int max){
 return (int)Math.Round(Exact(pts,input,min,max),MidpointRounding.AwayFromZero);
 }
 public static double Exact(SortedDictionary<int,int> pts,double input,int min,int max){
 var k=pts.Keys.ToArray();
 double v;
 if(input<=k[0])v=pts[k[0]]+.4*(input-k[0]);
 else if(input>=k.Last())v=pts[k.Last()]+input-k.Last();
 else{
 int i=Array.FindIndex(k,z=>z>=input)-1;
 double[] h=new double[k.Length-1],d=new double[h.Length];
 for(int j=0;j<h.Length;j++){h[j]=k[j+1]-k[j];d[j]=(pts[k[j+1]]-pts[k[j]])/h[j];}
 double t=(input-k[i])/h[i];
 v=pts[k[i]]+(pts[k[i+1]]-pts[k[i]])*t*t*(3-2*t)+h[i]*t*(1-t)*((1-t)*Tangent(h,d,i)-t*Tangent(h,d,i+1));
 }
 return Math.Max(min,Math.Min(max,v));
 }
 T Put<T>(T c,int left,int top,int w,int h) where T:Control{
 c.SetBounds(left,top,w,h);Controls.Add(c);return c;
 }
 Label Caption(string s,int a,int b,int w){
 return Put(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft},a,b,w,32);}
 Button Btn(string s,int a,int b,int w,Action click,bool primary=false){
 var c=Put(new SoftButton{Text=s,FlatStyle=FlatStyle.Flat,BackColor=primary?teal:Color.FromArgb(224,240,237),ForeColor=primary?Color.White:teal,Cursor=Cursors.Hand},a,b,w,36);
 c.FlatAppearance.BorderSize=0;c.Click+=(o,e)=>click();return c;
 }
 NumericUpDown Num(int a,int b){return Put(new NumericUpDown{Minimum=0,Maximum=100},a,b,86,30);}
 public PointEditor(SortedDictionary<int,int> data,int min,int max,int current,int brightness){
 points=new SortedDictionary<int,int>(data);lo=min;hi=max;
 Font=new Font("Microsoft YaHei UI",15,GraphicsUnit.Pixel);ForeColor=ink;BackColor=Color.FromArgb(248,251,250);
 Text="随光  ·  校准点管理";FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
 ClientSize=new System.Drawing.Size(736,522);
 Caption("校准点管理",24,18,230).Font=new Font(Font.FontFamily,22,FontStyle.Bold,GraphicsUnit.Pixel);
 Caption("点击左侧校准点进行编辑，或直接填写数值添加新点。",24,54,690);
 rows=Put(new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,BorderStyle=BorderStyle.FixedSingle},24,98,235,197);
 rows.Columns.Add("环境明暗",103);rows.Columns.Add("屏幕亮度",105);
 rows.SelectedIndexChanged+=(o,e)=>{
 if(refreshing)return;
 selected=rows.SelectedItems.Count==0?(int?)null:(int)rows.SelectedItems[0].Tag;
 edit.Enabled=remove.Enabled=selected.HasValue;
 if(selected.HasValue){x.Value=selected.Value;y.Value=points[selected.Value];probe.Value=x.Value;dirty=false;note.Text="修改只在点击“保存并应用”后生效。";}
 };
 graph=Put(new Panel{BackColor=Color.White},278,98,434,197);graph.Paint+=Draw;
 graph.MouseDown+=(o,e)=>probe.Value=Math.Max(0,Math.Min(100,(int)Math.Round((e.X/z-48)/3.64)));
 Caption("预览明暗",278,306,75);probe=Num(356,309);probe.Value=current;
 preview=Caption("",460,306,252);preview.ForeColor=teal;preview.Font=new Font(Font,FontStyle.Bold);
 probe.ValueChanged+=(o,e)=>UpdatePreview();
 Caption("环境明暗",24,304,95);Caption("亮度 %",145,304,100);
 x=Num(24,339);y=Num(145,339);x.Value=current;y.Value=brightness;
 Btn("添加",24,380,68,()=>Apply(false),true);
 edit=Btn("修改",98,380,68,()=>Apply(true));
 remove=Btn("删除",172,380,68,()=>{if(selected.HasValue){points.Remove(selected.Value);Reload(null);}});
 Caption("两点间按单调曲线计算，灰色虚线为区间外推算。",278,344,440);
 Caption("实际亮度受主窗口限制，当前范围 "+lo+"% – "+hi+"%。",278,378,440);
 note=Caption("",24,421,690);note.ForeColor=Color.FromArgb(158,74,20);
 Btn("恢复房间默认值",24,464,152,()=>{points.Clear();points[0]=0;points[30]=30;Reload(null);});
 var cancel=Btn("取消",494,464,94,()=>{DialogResult=DialogResult.Cancel;});
 CancelButton=cancel;
 save=Btn("保存并应用",598,464,114,()=>{if(dirty){note.Text="数值尚未写入列表，请先点“添加”或“修改”。";return;}DialogResult=DialogResult.OK;},true);
 x.ValueChanged+=(o,e)=>dirty=true;y.ValueChanged+=(o,e)=>dirty=true;
 Reload(null);
 }
 void Apply(bool moving){
 int key=(int)x.Value;
 if(moving&&!selected.HasValue)return;
 if(points.ContainsKey(key)&&(!moving||key!=selected.Value)){note.Text="该明暗值已有校准点。请选择对应行，再点“修改”。";return;}
 if(points.Any(p=>(!moving||p.Key!=selected.Value)&&(p.Key<key&&p.Value>y.Value||p.Key>key&&p.Value<y.Value))){
 note.Text="亮度应随环境明暗递增或持平，请调整数值。";return;}
 if(moving)points.Remove(selected.Value);
 points[key]=(int)y.Value;Reload(key);
 }
 void Reload(int? key){
 dirty=false;refreshing=true;rows.Items.Clear();selected=key;
 foreach(var kv in points){
 var row=rows.Items.Add(kv.Key.ToString());row.Tag=kv.Key;row.SubItems.Add(kv.Value+"%");
 if(kv.Key==key){row.Selected=true;row.EnsureVisible();}
 }
 refreshing=false;edit.Enabled=remove.Enabled=key.HasValue;
 save.Enabled=points.Count>0;
 note.Text=points.Count==0?"请至少添加一个点后再保存。":"修改只在点击“保存并应用”后生效。";
 if(key.HasValue)probe.Value=key.Value;
 UpdatePreview();
 }
 void UpdatePreview(){
 preview.Text=points.Count==0?"请先添加校准点":"目标亮度  "+Evaluate(points,(int)probe.Value,lo,hi)+"%";
 graph.Invalidate();
 }
 void Draw(object sender,PaintEventArgs e){
 var g=e.Graphics;g.ScaleTransform(z,z);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 Func<int,float> X=v=>48+3.64f*v,Y=v=>164-1.46f*v;
 using(var grid=new Pen(Color.FromArgb(221,232,231)))
 using(var line=new Pen(teal,2.5f))
 using(var ext=new Pen(Color.Gray,1.5f))
 using(var brush=new SolidBrush(teal))
 using(var small=new Font(Font.FontFamily,12,GraphicsUnit.Pixel)){
 ext.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
 for(int i=0;i<=100;i+=25){
 g.DrawLine(grid,X(i),18,X(i),164);g.DrawLine(grid,48,Y(i),412,Y(i));
 g.DrawString(i+"%",small,Brushes.DimGray,5,Y(i)-8);g.DrawString(i.ToString(),small,Brushes.DimGray,X(i)-9,168);
 }
 if(points.Count==0)return;
 int left=points.First().Key,right=points.Last().Key;
 var path=Enumerable.Range(0,101).Select(i=>new PointF(X(i),Y(Evaluate(points,i,lo,hi)))).ToArray();
 if(left>0)g.DrawLines(ext,path.Take(left+1).ToArray());
 if(right>left)g.DrawLines(line,path.Skip(left).Take(right-left+1).ToArray());
 if(right<100)g.DrawLines(ext,path.Skip(right).ToArray());
 foreach(int k in points.Keys)g.FillEllipse(brush,X(k)-4,Y(Evaluate(points,k,lo,hi))-4,8,8);
 int q=(int)probe.Value;g.FillEllipse(Brushes.DarkOrange,X(q)-5,Y(Evaluate(points,q,lo,hi))-5,10,10);
 }}
}



class CurveCanvas:Panel{
 public CurveCanvas(){DoubleBuffered=true;ResizeRedraw=true;TabStop=true;SetStyle(ControlStyles.Selectable,true);}
 protected override bool IsInputKey(Keys key){return true;}
}
class CurveWindow:CrispForm{
 public bool single;
 public int px,py;
 public SortedDictionary<int,int> points;
 public int lo,hi;int current,brightness;
 CurveCanvas canvas;
 NumericUpDown nx,ny;
 Label readout,mode;
 Button apply;
 bool syncing,drag;
 Color teal=Color.FromArgb(0,108,99),ink=Color.FromArgb(23,48,52);
 // Monotone cubic Hermite spline through the two bounds and the user's knot.
 static double Segment(double t,double a,double b,double h,double m,double n){
 return a+(b-a)*t*t*(3-2*t)+h*t*(1-t)*((1-t)*m-t*n);
 }
 public static double Value(double x,double p,int q,int min,int max){
 x=Math.Max(0,Math.Min(100,x));p=Math.Max(1,Math.Min(99,p));q=Math.Max(min,Math.Min(max,q));
 double h=p,k=100-p,u=(q-min)/h,v=(max-q)/k;
 double center=u*v==0?0:300/((2*k+h)/u+(k+2*h)/v);
 double a=Math.Max(0,Math.Min(3*u,((2*h+k)*u-h*v)/100));
 double b=Math.Max(0,Math.Min(3*v,((2*k+h)*v-k*u)/100));
 return Math.Min(max,Math.Max(min,x<=p?Segment(x/h,min,q,h,a,center):Segment((x-p)/k,q,max,k,center,b)));
 }
 public static int Output(double x,int p,int q,int min,int max){
 return (int)Math.Round(Value(x,p,q,min,max),MidpointRounding.AwayFromZero);}
 T Put<T>(T c,int x,int y,int w,int h)where T:Control{c.SetBounds(x,y,w,h);Controls.Add(c);return c;}
 Label L(string t,int x,int y,int w,int h=28){return Put(new Label{Text=t,TextAlign=ContentAlignment.MiddleLeft},x,y,w,h);}
 Button B(string t,int x,int y,int w,Action act,bool main=false){
 var b=Put(new SoftButton{Text=t,Cursor=Cursors.Hand,FlatStyle=FlatStyle.Flat,BackColor=main?teal:Color.FromArgb(224,240,237),ForeColor=main?Color.White:teal},x,y,w,38);
 b.FlatAppearance.BorderSize=0;b.Click+=(o,e)=>act();return b;}
 public CurveWindow(SortedDictionary<int,int> data,int min,int max,int input,int screen,bool enabled,int cx,int cy,int l,int r){leftX=l;rightX=r;
 points=new SortedDictionary<int,int>(data);lo=min;hi=max;current=input;brightness=screen;single=enabled;
 Font=new Font("Microsoft YaHei UI",15,GraphicsUnit.Pixel);BackColor=Color.FromArgb(248,251,250);ForeColor=ink;
 ClientSize=new System.Drawing.Size(712,548);Text="随光  ·  亮度曲线";FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=MinimizeBox=false;ShowInTaskbar=false;StartPosition=FormStartPosition.CenterParent;
 L("亮度曲线",24,14,200,40).Font=new Font(Font.FontFamily,23,FontStyle.Bold,GraphicsUnit.Pixel);
 mode=L("",330,20,365);mode.ForeColor=teal;mode.TextAlign=ContentAlignment.MiddleRight;
 canvas=Put(new CurveCanvas{Cursor=Cursors.Cross,BackColor=Color.White},22,70,447,405);
 canvas.Paint+=Draw;
 canvas.MouseDown+=(o,e)=>{if(e.Button!=MouseButtons.Left)return;canvas.Focus();if(e.Clicks>=2){ResetPoint();return;}int hit=Hit(e.X/z,e.Y/z);chosen=hit<0?1:hit;drag=true;canvas.Capture=true;if(hit<0)MoveTo((int)Math.Round(e.X/z),(int)Math.Round(e.Y/z));else Sync();};
 canvas.MouseMove+=(o,e)=>{if(drag)MoveTo((int)Math.Round(e.X/z),(int)Math.Round(e.Y/z));else canvas.Cursor=Hit(e.X/z,e.Y/z)>=0?Cursors.Hand:Cursors.Cross;};
 canvas.MouseUp+=(o,e)=>{drag=false;canvas.Capture=false;};
 canvas.MouseCaptureChanged+=(o,e)=>{if(!canvas.Capture)drag=false;};
 canvas.KeyDown+=(o,e)=>{
 int d=e.Shift?5:1;
 switch(e.KeyCode){case Keys.Left:SetPoint(nodeX-d,nodeY);break;case Keys.Right:SetPoint(nodeX+d,nodeY);break;case Keys.Up:SetPoint(nodeX,nodeY+d);break;case Keys.Down:SetPoint(nodeX,nodeY-d);break;case Keys.Delete:ResetPoint();break;default:return;}
 e.Handled=true;e.SuppressKeyPress=true;};
 selector=Put(new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList},493,72,185,32);selector.Items.AddRange(new object[]{"左端点  ·  暗部","中间控制点","右端点  ·  亮部"});selector.SelectedIndexChanged+=(o,e)=>{if(!syncing){chosen=selector.SelectedIndex;Sync();}};
 L("输入  ·  环境明暗",493,110,205);
 nx=Put(new NumericUpDown{Minimum=1,Maximum=99},493,141,185,30);
 L("输出  ·  屏幕亮度 %",493,181,205);
 ny=Put(new NumericUpDown{Minimum=lo,Maximum=hi},493,212,185,30);
 nx.ValueChanged+=(o,e)=>{if(!syncing)SetPoint((int)nx.Value,nodeY);};
 ny.ValueChanged+=(o,e)=>{if(!syncing)SetPoint(nodeX,(int)ny.Value);};
 readout=L("",493,251,210,54);readout.ForeColor=teal;
 L("拖动两端方块设定边界，\n橙色圆点调节弯曲度。\n方向键可微调。",493,312,208,80);
 B("重置为直线",493,398,185,ResetPoint);
 B("多点校准…",22,489,125,()=>{
 using(var editor=new PointEditor(points,lo,hi,current,brightness)){
 editor.Icon=Icon;if(editor.ShowDialog(this)!=DialogResult.OK)return;
 points=editor.points;single=false;DialogResult=DialogResult.OK;}});
 B("恢复房间曲线",159,489,134,()=>{chosen=1;leftX=0;rightX=100;SetPoint(30,30);});
 CancelButton=B("取消",457,489,90,()=>DialogResult=DialogResult.Cancel);
 apply=B("应用曲线",558,489,136,()=>{single=true;DialogResult=DialogResult.OK;},true);
 if(cx==0)ResetPoint();else SetPoint(cx,cy);
 mode.Text=enabled?"拖动端点和控制点    /    双击重置为直线":"当前使用多点校准，应用后切换为单点曲线";
 }
 public int leftX,rightX;
 ComboBox selector;
 int chosen=1;
 int nodeX{get{return chosen==0?leftX:chosen==2?rightX:px;}}
 int nodeY{get{return chosen==0?lo:chosen==2?hi:py;}}
 int Hit(float x,float y){
 if(Math.Abs(x-X(leftX))<11&&Math.Abs(y-Y(lo))<11)return 0;
 if(Math.Abs(x-X(rightX))<11&&Math.Abs(y-Y(hi))<11)return 2;
 if(Math.Abs(x-X(px))<11&&Math.Abs(y-Y(At(px)))<11)return 1;
 return -1;
 }
 void ResetPoint(){chosen=1;straight=true;px=(leftX+rightX)/2;py=(int)Math.Round(At(px),MidpointRounding.AwayFromZero);Sync();}
 public bool straight;
 void SetPoint(int a,int b){
 if(chosen==0){leftX=Math.Max(0,Math.Min(rightX-2,a));lo=Math.Max(0,Math.Min(hi-1,b));}
 else if(chosen==2){rightX=Math.Max(leftX+2,Math.Min(100,a));hi=Math.Max(lo+1,Math.Min(100,b));}
 else{straight=false;px=a;py=b;}
 if(straight){px=(leftX+rightX)/2;py=(int)Math.Round(At(px),MidpointRounding.AwayFromZero);}
 px=Math.Max(leftX+1,Math.Min(rightX-1,px));py=Math.Max(lo,Math.Min(hi,py));Sync();
 }
 void Sync(){
 syncing=true;selector.SelectedIndex=chosen;
 nx.Minimum=0;nx.Maximum=100;ny.Minimum=0;ny.Maximum=100;
 nx.Minimum=chosen==0?0:leftX+chosen;
 nx.Maximum=chosen==2?100:rightX-2+chosen;
 ny.Minimum=chosen==0?0:chosen==1?lo:lo+1;
 ny.Maximum=chosen==2?100:chosen==1?hi:hi-1;
 nx.Value=nodeX;ny.Value=nodeY;syncing=false;
 readout.Text="明暗 "+leftX+" – "+rightX+"\n亮度 "+lo+"% – "+hi+"%";
 canvas.Invalidate();
 }
 public static double Bounded(double t,int p,int q,int min,int max,int l,int r){
 if(t<=l)return min;if(t>=r)return max;
 double u=100*(t-l)/(r-l);
 if(p==0)return min+(max-min)*u/100;
 return Value(u,100.0*(p-l)/(r-l),q,min,max);
 }
 double At(double t){return Bounded(t,straight?0:px,py,lo,hi,leftX,rightX);}

 static float X(double t){return (float)(54+3.6*t);}
 static float Y(double t){return (float)(362-3.36*t);}
 void MoveTo(int x,int y){SetPoint((int)Math.Round((x-54)/3.6),(int)Math.Round((362-y)/3.36));}
 void Draw(object o,PaintEventArgs e){
 var g=e.Graphics;g.ScaleTransform(z,z);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
 using(var grid=new Pen(Color.FromArgb(222,231,231)))
 using(var diagonal=new Pen(Color.FromArgb(148,164,166),1.4f))
 using(var line=new Pen(teal,2.7f))
 using(var guide=new Pen(Color.FromArgb(213,118,39),1.2f))
 using(var tiny=new Font(Font.FontFamily,12,GraphicsUnit.Pixel))
 using(var dot=new SolidBrush(teal))
 using(var ramp=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(54,367,360,7),Color.Black,Color.White,0f)){
 for(int i=0;i<=100;i+=10){
 g.DrawLine(grid,X(i),Y(0),X(i),Y(100));g.DrawLine(grid,X(0),Y(i),X(100),Y(i));
 if(i%20==0){g.DrawString(i.ToString(),tiny,Brushes.DimGray,X(i)-8,377);g.DrawString(i+"%",tiny,Brushes.DimGray,9,Y(i)-8);}
 }
 g.FillRectangle(ramp,54,367,360,7);
 diagonal.DashStyle=guide.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;
 g.DrawLine(diagonal,X(leftX),Y(lo),X(rightX),Y(hi));
 float dx=X(nodeX),dy=Y(At(nodeX));g.DrawLine(guide,X(0),dy,dx,dy);g.DrawLine(guide,dx,dy,dx,Y(0));
 g.DrawLines(line,Enumerable.Range(0,401).Select(i=>new PointF(X(i/4.0),Y(At(i/4.0)))).ToArray());
 g.FillRectangle(dot,X(leftX)-6,Y(lo)-6,12,12);g.FillRectangle(dot,X(rightX)-6,Y(hi)-6,12,12);if(chosen!=1)g.DrawRectangle(Pens.DarkOrange,dx-8,dy-8,16,16);dx=X(px);dy=Y(At(px));
 g.FillEllipse(Brushes.White,dx-10,dy-10,20,20);g.FillEllipse(Brushes.DarkOrange,dx-7,dy-7,14,14);
 }}
}


class CloseChoice:CrispForm{
 public CheckBox remember;
 public CloseChoice(Icon icon){
 Icon=icon;Text="随光";ClientSize=new System.Drawing.Size(444,218);
 Font=new Font("Microsoft YaHei UI",15,GraphicsUnit.Pixel);ForeColor=Color.FromArgb(23,48,52);
 BackColor=Color.FromArgb(248,251,250);FormBorderStyle=FormBorderStyle.FixedDialog;
 ShowInTaskbar=false;MaximizeBox=MinimizeBox=false;StartPosition=FormStartPosition.CenterParent;
 Controls.Add(new Label{Left=23,Top=18,Width=403,Height=36,Text="关闭窗口后，如何处理随光？",Font=new Font(Font.FontFamily,20,FontStyle.Bold,GraphicsUnit.Pixel)});
 Controls.Add(new Label{Left=24,Top=62,Width=407,Height=28,Text="最小化后继续在托盘运行，退出后停止自动调节。",ForeColor=Color.FromArgb(71,96,101)});
 remember=new CheckBox{Left=26,Top=99,Width=392,Height=32,Text="记住我的选择，下次不再询问"};
 Controls.Add(remember);
 var hide=Option("最小化到托盘",24,true,DialogResult.Yes);
 Option("退出程序",228,false,DialogResult.No);
 AcceptButton=hide;KeyPreview=true;
 KeyDown+=(o,e)=>{if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;DialogResult=DialogResult.Cancel;}};
 }
 Button Option(string name,int x,bool primary,DialogResult result){
 var teal=Color.FromArgb(0,108,99);
 var b=new SoftButton{Left=x,Top=151,Width=192,Height=43,Text=name,DialogResult=result,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,ForeColor=primary?Color.White:teal,BackColor=primary?teal:Color.FromArgb(226,241,238)};
 b.FlatAppearance.BorderSize=0;Controls.Add(b);return b;
 }
}













