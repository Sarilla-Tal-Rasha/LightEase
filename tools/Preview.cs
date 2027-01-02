using System;
using System.IO;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
class Preview{
[STAThread]static void Main(){
Application.EnableVisualStyles();
var a=Assembly.LoadFile(Path.GetFullPath(@"build\LightEase.exe"));
a.GetType("CameraChoice").GetField("Folder").SetValue(null,Path.GetFullPath("build/demo"));
using(var f=(Form)Activator.CreateInstance(a.GetType("LightEase"))){
var flags=BindingFlags.Instance|BindingFlags.NonPublic;
var h=f.Handle;
f.Opacity=0;f.ShowInTaskbar=false;f.Show();Application.DoEvents();
foreach(var x in new[]{"light=40","panel=40%","goal=40%","details=环境光传感器   ·   99 lx","status=已暂停   ·   测光完成"}){
var v=x.Split('=');((Label)f.GetType().GetField(v[0],flags).GetValue(f)).Text=v[1];}
f.GetType().GetField("latest",flags).SetValue(f,40.0);
((ComboBox)f.GetType().GetField("styleBox",flags).GetValue(f)).SelectedIndex=2;
var value=f.GetType().GetMethod("Map").Invoke(f,new object[]{40.0});
((Label)f.GetType().GetField("goal",flags).GetValue(f)).Text=value+"%";
using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,f.Width,f.Height));bmp.Save("build/preview.png");}
f.GetType().GetField("explicitExit",flags).SetValue(f,true);f.Close();
}}}
