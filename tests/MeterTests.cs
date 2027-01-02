using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
class Test107{
static void Assert(bool ok,string name){if(!ok)throw new Exception(name);}
static Shot H(double v){int[] h=new int[256];h[(int)Math.Round(v)]=10000;var z=Shot.Analyze(h);z.y=v;return z;}
static void Bad(double s,double m,double l){try{Cam.Fuse(H(s),H(m),H(l));}catch{return;}throw new Exception("Accepted "+s);}
static double Y(int k,bool full){int[] h=new int[256];h[7]=k;h[8]=10000-k;var a=Shot.Analyze(h);var b=H(25);var c=H(46);return Cam.Fuse(Cam.NormalizeRange(a),Cam.NormalizeRange(b),Cam.NormalizeRange(c)).index;}
static Shot Scene(double x,double r,double gamma,bool full,bool mix){
int[] h=new int[256];foreach(double v in (mix?new[]{.12,.34,.7,1,1.4,2,6}:new[]{1.0})){
double y=Math.Min(219,32*Math.Pow(x*v/32/r,1/gamma));
h[(int)Math.Round(full?y*255/219:16+y)]+=100;}
var z=Shot.Analyze(h);return full?Cam.NormalizeRange(z):z;
}
static void Main(){try{Run();}catch(Exception e){Console.WriteLine(e.Message);Environment.ExitCode=1;}} static void Run(){
Assert(Math.Abs(Y(1999,true)-Y(2001,true))<.001,"threshold");Console.WriteLine("threshold "+Y(1999,true)+" "+Y(2001,true));
foreach(var a in new[]{new[]{8,25,46},new[]{13,24,46},new[]{14,25,47},new[]{8,25,46}})try{Console.WriteLine("full "+Cam.Fuse(Cam.NormalizeRange(H(a[0])),Cam.NormalizeRange(H(a[1])),Cam.NormalizeRange(H(a[2]))).index);}catch(Exception e){Console.WriteLine(e.Message);}
Bad(16,16,16);Bad(16,16,17);Bad(0,0,0);Bad(80,81,82);Bad(100,101,102);Bad(230,230,230);Bad(60,40,20);Bad(235,235,235);
int plans=0;
for(int i=-17;i<=0;i++)for(int j=i;j<=5;j++)for(int k=0;k<=6;k++){
var p=GainReader.Plan(i,j,k);if(p==null)continue;
Assert(p.Distinct().Count()==3&&p.All(v=>v>=i&&v<=j&&(v-i)%k==0)&&p[0]<p[1]&&p[1]<p[2],"plan");plans++;}
Console.WriteLine("valid plans "+plans);
var now=DateTimeOffset.UtcNow;Assert(Meter.Fresh(now,now,now.AddSeconds(-1))&&!Meter.Fresh(now,now,now)&&!Meter.Fresh(now.AddMinutes(-1),now,DateTimeOffset.MinValue),"ALS");
Assert(Meter.RobustMean(new double[]{198,201,203,790,199,200})==200.75,"ALS trim");
for(int j=-12;j<=-3;j++){double prev=-1;for(int i=16;i<=235;i++){double a=Cam.Estimate(i,j,-12,-3);Assert(a>=prev&&a<=100,"compat");prev=a;}}
var random=new Random(473);
for(int i=0;i<1000;i++){
var p=new SortedDictionary<int,int>();for(int j=0;j<12;j++)p[random.Next(101)]=random.Next(101);
PointEditor.FixOrder(p);int prev=-1;
for(int j=0;j<=200;j++){int a=PointEditor.Evaluate(p,j*.5,0,100);Assert(a>=prev&&a<=100,"curve");prev=a;}
foreach(var pair in p)Assert(pair.Value==PointEditor.Evaluate(p,pair.Key,0,100),"knot");}
int n=0,reject=0,drop=0;double err=0;
foreach(var plan in new[]{new[]{64,4},new[]{16,4},new[]{8,2},new[]{4,2},new[]{64,8}}){
double sr=plan[0],mr=plan[1];
for(int i=0;i<=10000;i++){
double q=sr*219*i/10000;
try{var r=Cam.Bracket(H(16+q/sr),H(16+Math.Min(q/mr,219)),H(16+Math.Min(q,219)),sr,mr);
err=Math.Max(err,Math.Abs(r.index-100*Math.Log(Math.Max(1,(1+q)/2))/Math.Log((1+219*sr)/2)));}
catch{if(q>=3&&q<sr*217)throw;}}
foreach(bool full in new[]{true,false})foreach(bool mix in new[]{true,false})for(int j=10;j<=24;j++){
double g=j*.1,prev=-1;
for(int i=0;i<=1800;i++){
double x=Math.Pow(2,i/100.0-3);var a=Scene(x,sr,g,full,mix);if(a.y>=234)break;
var b=Scene(x,mr,g,full,mix);var c=Scene(x,1,g,full,mix);
Reading u;
try{u=Cam.Bracket(a,b,c,sr,mr);}catch{reject++;continue;}
Assert(u.index>=0&&u.index<=100&&Math.Abs(u.weights.Sum()-1)<1e-8,"bounds");
if(u.index+1e-8<prev)drop++;prev=u.index;n++;
}}}
Console.WriteLine("valid "+n+" rejected "+reject+" drops "+drop+" linear error "+err);
Assert(n>450000&&plans>0&&drop==0&&err<1e-8,"fusion");Console.WriteLine("PASS");
}}



