using System;
using System.IO;
using System.Reflection;
using System.Threading;
class Verify{
 static int Main(){
 try{
 var a=Assembly.LoadFile(Path.GetFullPath(@"build\LightEase.exe"));
 var choice=a.GetType("CameraChoice");
 choice.GetMethod("Load").Invoke(null,null);
 if((bool)choice.GetField("confirm").GetValue(null))return 2;
 if((bool)a.GetType("Meter").GetMethod("Present").Invoke(null,null)){Console.WriteLine("ALS present, skipped camera check.");return 2;}
 var read=a.GetType("Meter").GetMethod("Read");
 var panel=a.GetType("PanelLight").GetMethod("Read");
 Console.WriteLine("Before "+panel.Invoke(null,null));
 using(var source=new CancellationTokenSource()){
 source.CancelAfter(1250);
 try{read.Invoke(null,new object[]{source.Token,false});throw new Exception("no cancel");}
 catch(TargetInvocationException e){if(!(e.InnerException is OperationCanceledException))throw;Console.WriteLine("Canceled successfully");}}
 var r=read.Invoke(null,new object[]{CancellationToken.None,false});
 Console.WriteLine(r.GetType().GetField("mode").GetValue(r));Console.WriteLine(r.GetType().GetMethod("Summary").Invoke(r,null)+" index="+r.GetType().GetField("index").GetValue(r));
 Console.WriteLine(r.GetType().GetField("encoding").GetValue(r)); Console.WriteLine("After "+panel.Invoke(null,null));return 0;
 }catch(Exception ex){while(ex!=null){Console.WriteLine(ex.GetType().Name+" "+ex.Message);ex=ex.InnerException;}return 1;}
 }}

