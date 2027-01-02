using System;
using System.Reflection;
using System.Linq;
using System.IO;
using System.Windows.Forms;
class Profiles{
static BindingFlags priv=BindingFlags.Instance|BindingFlags.NonPublic;
static object Invoke(object target,string name,params object[] args){return target.GetType().GetMethod(name,priv|BindingFlags.Public).Invoke(target,args);}
static object Field(object app,string name){return app.GetType().GetField(name,priv).GetValue(app);}
static void Require(bool ok,string what){if(!ok)throw new Exception(what);}
static void Verify(object app,int value){int x=(int)Invoke(app,"Map",30.0);Console.WriteLine("curve 30 -> "+x);if(x!=value)throw new Exception("mismatch");}
[STAThread]static int Main(){try{
var a=Assembly.LoadFile(Path.GetFullPath(@"build\LightEase.exe"));
var folder=Path.GetFullPath("build/profile");Directory.CreateDirectory(folder);
a.GetType("CameraChoice").GetField("Folder").SetValue(null,folder);
File.WriteAllLines(Path.Combine(folder,"settings10.txt"),new[]{"0","100","30","35","1800","1","1","0","0","30","30","0","100"});
for(int i=0;i<2;i++){
using(var app=(Form)Activator.CreateInstance(a.GetType("LightEase"))){
var h=app.Handle;
Verify(app,35);
if(i==0){
Invoke(app,"SelectProfile","camera-A");Verify(app,35);
Invoke(app,"SelectProfile","camera-B");Verify(app,30);
Invoke(app,"Learn",30.0,45);Verify(app,45);
Invoke(app,"SelectProfile","sensor-C");Verify(app,30);Invoke(app,"Learn",30.0,52);}
Invoke(app,"SelectProfile","camera-B");Verify(app,45);
Invoke(app,"SelectProfile","sensor-C");Verify(app,52);
Invoke(app,"SelectProfile","camera-A");Verify(app,35);
app.GetType().GetField("explicitExit",priv).SetValue(app,true);
app.Close();}}
var folder2=Path.GetFullPath("build/migrate");
Directory.CreateDirectory(folder2);
a.GetType("CameraChoice").GetField("Folder").SetValue(null,folder2);
string settings=Path.Combine(folder2,"settings107.txt");
var old=new[]{"0","100","31","38","1800","1","1","0","0","30","30","0","100"};
File.WriteAllLines(settings,old);
File.WriteAllText(Path.Combine(folder2,"settings108.txt"),"not valid");
for(int j=0;j<2;j++){
 using(var app=(Form)Activator.CreateInstance(a.GetType("LightEase"))){
 var h=app.Handle;
 var styles=(ComboBox)Field(app,"styleBox");
 var bias=(NumericUpDown)Field(app,"bias");
 if(j==0){
 Require(File.Exists(Path.Combine(folder2,"settings108.txt.bad")),"no backup");
 Require((int)Invoke(app,"Map",31.0)==38,"migration");
 Invoke(app,"SelectProfile","alpha");
 int oldValue=(int)Invoke(app,"Map",31.0);
 for(int style=0;style<=3;style++){
 styles.SelectedIndex=style;
 foreach(int offset in new[]{-30,0,30}){
 bias.Value=offset;int prev=-1;
 for(int k=0;k<=100;k++){int v=(int)Invoke(app,"Map",(double)k);Require(v>=prev&&v>=0&&v<=100,"bias bounds");prev=v;}
 }}
 styles.SelectedIndex=0;bias.Value=0;
 Require((int)Invoke(app,"Map",31.0)==oldValue,"preset overwrote custom");
 styles.SelectedIndex=3;bias.Value=7;
 Invoke(app,"SelectProfile","beta");
 Require(styles.SelectedIndex==0&&bias.Value==0,"profile leak");
 Invoke(app,"SelectProfile","alpha");
 }
 Require(styles.SelectedIndex==3&&bias.Value==7,"lost options");
 var canvas=(Control)Field(app,"graph108");
 Invoke(app,"BeginKnot",canvas,new MouseEventArgs(MouseButtons.Left,1,165,58,0));
 Invoke(app,"FinishKnot");
 Require(styles.SelectedIndex==0,"preset edit");
 if(j==0){styles.SelectedIndex=3;bias.Value=7;}
 Invoke(app,"Report","test",new Exception("PRIVATE_TEST_CONTENT"));
 Require(!File.ReadAllText(Path.Combine(folder2,"status108.log")).Contains("PRIVATE_TEST_CONTENT"),"error privacy");
 app.GetType().GetField("explicitExit",priv).SetValue(app,true);app.Close();
 }}
 Require(File.ReadAllLines(settings).SequenceEqual(old),"modified old settings");
 Console.WriteLine("Migration, profiles, preset editing, offsets and log privacy PASS");return 0;
}catch(Exception e){while(e!=null){Console.WriteLine(e.Message);e=e.InnerException;}return 1;}}
}
