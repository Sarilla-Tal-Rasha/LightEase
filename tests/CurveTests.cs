using System;
using System.Linq;
using System.Reflection;
class Review{
 static void Main(string[] args){
 var asm=Assembly.LoadFile(System.IO.Path.GetFullPath(args[0]));
 var curve=asm.GetType("CurveWindow").GetMethod("Bounded");
 var f=(Func<double,int,int,int,int,int,int,double>)Delegate.CreateDelegate(typeof(Func<double,int,int,int,int,int,int,double>),curve);
 int n=0;double prev=-1;
 for(int i=0;i<=10000;i++){double y=f(i/100.0,30,37,0,100,0,100);if(y<prev-1e-10||y<0||y>100)n++;prev=y;}
 Console.WriteLine("current curve errors "+n);if(n!=0)Environment.ExitCode=1;
 var rnd=new Random(123);n=0;
 for(int i=0;i<10000;i++){
 int l=rnd.Next(99),r=rnd.Next(l+2,101),a=rnd.Next(100),b=rnd.Next(a+1,101),p=rnd.Next(l+1,r),q=rnd.Next(a,b+1);
 prev=-1;
 for(int j=0;j<=200;j++){var y=f(j*.5,p,q,a,b,l,r);if(y<prev-1e-8||y<a||y>b||j==p*2&&Math.Abs(y-q)>1e-6)n++;prev=y;}}
 Console.WriteLine("10000 curves errors "+n);if(n!=0)Environment.ExitCode=1;
 var analyze=asm.GetType("Shot").GetMethod("Analyze");
 var fuse=asm.GetType("Cam").GetMethod("Fuse");
 var idx=asm.GetType("Reading").GetField("index");
 Func<double,object> shot=y=>{int[] h=new int[256];int k=(int)y;h[k]=10000-(int)((y-k)*10000);if(k<255)h[k+1]=10000-h[k];return analyze.Invoke(null,new object[]{h});};
 Func<double[],double> value=ys=>(double)idx.GetValue(fuse.Invoke(null,ys.Select(shot).ToArray()));
 foreach(var a in new[]{new[]{16.07,16.21,16.52},new[]{16.62,22.85,43.93},new[]{33.0,122.0,181.0},new[]{90.0,220.0,235.0}}){
 double y=value(a);Console.WriteLine(string.Join("/",a)+" index "+y+" set "+f(y,30,37,0,100,0,100));}
 foreach(double gamma in new[]{1.0,1.6,1.9,2.2}){
 double drop=0,high=-1;string rec="",top="";
 for(int i=0;i<=1800;i++){
 double x=Math.Pow(2,i/100.0-3);
 var y=new[]{64,4,1}.Select(k=>Math.Min(235,16+Math.Round(32*Math.Pow(x/32/k,1/gamma)))).ToArray();
 if(y[0]>=234)break;
 try{double z=value(y);if(z>high){high=z;top=string.Join("/",y);}if(high-z>drop){rec=top+" -> "+string.Join("/",y)+" "+high+" -> "+z;drop=high-z;}}catch{}
 }Console.WriteLine("gamma "+gamma+" worst drop "+drop+" "+rec);if(drop>1e-8)Environment.ExitCode=1;}
 var lux=asm.GetType("Meter").GetMethod("Lux");prev=-1;n=0;
 for(int i=0;i<=100000;i+=10){double z=(double)idx.GetValue(lux.Invoke(null,new object[]{(double)i}));if(z<prev||z<0||z>100)n++;prev=z;}
 Console.WriteLine("lux errors "+n);if(n!=0)Environment.ExitCode=1;
 }}
