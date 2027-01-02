using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

partial class LightEase {
    readonly string[] styles={"自定义","柔和","标准","明亮"};
    static SortedDictionary<int,int> Knots(params int[] values){
        var c=new SortedDictionary<int,int>();
        for(int i=0;i<values.Length;i++)c[i*25]=values[i];
        return c;
    }
    readonly SortedDictionary<int,int>[] presets108={
        null,Knots(0,18,34,56,85),Knots(0,25,47,70,100),Knots(0,32,60,83,100)
    };
    int offset,style;
    ComboBox styleBox;
    NumericUpDown bias;
    CurveCanvas graph108;
    bool syncing108,moving108;
    int held,from,to;
    string diagnosis="完成一次测光后可在这里查看来源和曝光信息。";
    void BackupBad(string path){
        try{
            if(File.Exists(path)&&!File.Exists(path+".bad"))File.Copy(path,path+".bad");
        }catch{}
    }
    void LoadSettings(){
        string[] names={"settings108.txt","settings107.txt","settings10.txt","settings9.txt","settings7.txt","settings.txt"};
        for(int i=0;i<names.Length;i++){
            var path=Path.Combine(CameraChoice.Folder,names[i]);
            if(!File.Exists(path))continue;
            try{
                var p=File.ReadAllLines(path).Select(int.Parse).ToArray();
                if(p.Length<4||p[0]<0||p[1]>100||p[0]>=p[1])throw new FormatException();
                int l=0,r=100;
                if(i<=2&&p.Length>=11){
                    l=p[p.Length-2];r=p.Last();
                    if(l<0||r>100||r-l<2)throw new FormatException();
                    p=p.Take(p.Length-2).ToArray();
                }
                if(i<2&&(p.Length<9||p.Length%2!=1||p[2]<0||p[2]>201||p[3]<0||p[3]>100||
                    p.Skip(7).Any(v=>v<0||v>100)))throw new FormatException();
                low.Value=i<5?p[0]:0;high.Value=p[1];leftX=l;rightX=r;
                if(i<=3){single=p[2]<101;cx=p[2]%101;cy=p[3];}
                if(i<5&&p.Length>=9&&p.Length%2==1&&p.Skip(7).All(v=>v>=0&&v<=100)){
                    curve.Clear();for(int j=7;j<p.Length;j+=2)curve[p[j]]=p[j+1];
                    PointEditor.FixOrder(curve);
                    if(i==4&&!(curve.Count==2&&curve.ContainsKey(0)&&curve[0]==0&&curve.ContainsKey(30)&&curve[30]==30))single=false;
                }
                if(p.Length>=7){seconds.Value=Math.Min(3600,Math.Max(2,p[4]));unlock.Checked=p[5]!=0;idle.Checked=p[6]!=0;}
                if(i<=1){
                    var lastFile=Path.Combine(CameraChoice.Folder,i==0?"last108.txt":"last107.txt");
                    if(File.Exists(lastFile))active=File.ReadAllLines(lastFile).FirstOrDefault(x=>x.Length==64&&x.All(Uri.IsHexDigit))??"";
                }
                return;
            }catch(Exception ex){
                BackupBad(path);Report("配置读取",ex);
                status.Text="设置读取失败，尝试旧版或默认值";
            }
        }
    }
    string OptionsPath(){
        return Path.Combine(CameraChoice.Folder,"options108-"+(active==""?"default":active)+".txt");
    }
    void SaveOptions(){
        Profile.Write(OptionsPath(),new[]{style.ToString(),offset.ToString()});
    }
    void LoadOptions(){
        style=offset=0;
        try{
            if(File.Exists(OptionsPath())){
                int[] p=File.ReadAllLines(OptionsPath()).Select(int.Parse).ToArray();
                if(p.Length==2&&p[0]>=0&&p[0]<styles.Length&&p[1]>=-30&&p[1]<=30){
                    style=p[0];offset=p[1];
                }
            }
        }catch{}
        SyncControls();
    }
    void SyncControls(){
        syncing108=true;
        try{styleBox.SelectedIndex=style;bias.Value=offset;}
        finally{syncing108=false;}
    }
    void CopyPreset(){
        curve=new SortedDictionary<int,int>(presets108[style]);
        style=0;single=false;
    }
    void SetupCurve(){
        L("微调 ± %",258,312,100,27,13,muted);
        bias=N(258,-30,30,0);bias.Top=342;bias.Width=98;
        exposureTip.SetToolTip(bias,"整体增减目标亮度，仍受最低和最高亮度限制。");
        styleBox=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Left=44,Top=388,Width=156};
        styleBox.Items.AddRange(styles);Controls.Add(styleBox);
        manage=B("编辑曲线",212,381,144,false,Manage);manage.Height=36;
        graph108=new CurveCanvas{Left=44,Top=428,Width=312,Height=140,BackColor=Color.White,Cursor=Cursors.Cross};
        Controls.Add(graph108);
        graph108.Paint+=DrawGraph;
        graph108.MouseDown+=BeginKnot;
        graph108.MouseMove+=(o,e)=>{if(moving108)MoveKnot(e.Location);};
        graph108.MouseUp+=(o,e)=>FinishKnot();
        graph108.MouseCaptureChanged+=(o,e)=>{if(!graph108.Capture)FinishKnot();};
        exposureTip.SetToolTip(graph108,"横轴为环境明暗，纵轴为目标亮度。拖动修改，右键删除多点曲线中的点。");
        info=L("",44,572,312,36,13,ink);
        var diagnostics=B("测光详情与诊断",410,608,312,false,ShowInfo);
        diagnostics.Height=46;
        LoadOptions();
        styleBox.SelectedIndexChanged+=(o,e)=>{
            if(syncing108||styleBox.SelectedIndex<0)return;
            style=styleBox.SelectedIndex;Save();
        };
        bias.ValueChanged+=(o,e)=>{if(!syncing108){offset=(int)bias.Value;Save();}};
    }
    int[] Keys(){
        if(style==0&&single)return cx==0?new int[0]:new[]{cx};
        return (style==0?curve:presets108[style]).Keys.ToArray();
    }
    void DrawGraph(object o,PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(graph108.Width/312f,graph108.Height/140f);
        Func<int,float> X=k=>29+2.72f*k,Y=k=>116-1.06f*(float)Plot(k);
        using(var grid=new Pen(C("DFEBEA")))
        using(var line=new Pen(teal,2.4f))
        using(var fill=new LinearGradientBrush(new Rectangle(0,0,312,122),C("BDE6DE"),C("F5FBFA"),90f))
        using(var font=new Font("Microsoft YaHei UI",10,GraphicsUnit.Pixel))
        using(var mark=new SolidBrush(teal))
        using(var text=new SolidBrush(muted)){
            var path=Enumerable.Range(0,101).Select(i=>new PointF(X(i),Y(i))).ToArray();
            g.FillPolygon(fill,path.Concat(new[]{new PointF(301,116),new PointF(29,116)}).ToArray());
            for(int i=0;i<=100;i+=25){
                g.DrawLine(grid,X(i),10,X(i),116);
                g.DrawLine(grid,29,116-i*1.06f,301,116-i*1.06f);
            }
            g.DrawString("100",font,text,0,3);g.DrawString("50",font,text,6,56);g.DrawString("0",font,text,12,108);
            g.DrawString("暗",font,text,23,121);g.DrawString("环境明暗",font,text,142,121);g.DrawString("亮",font,text,295,121);
            g.DrawLines(line,path);
            foreach(int i in Keys()){
                g.FillEllipse(mark,X(i)-4,Y(i)-4,8,8);
                g.FillEllipse(Brushes.White,X(i)-2,Y(i)-2,4,4);
            }
            if(latest.HasValue){
                int k=(int)Math.Round(latest.Value);
                g.FillEllipse(Brushes.DarkOrange,X(k)-4,Y(k)-4,8,8);
            }
        }
    }
    int InputX(Point p){return Math.Max(0,Math.Min(100,(int)Math.Round((312.0*p.X/graph108.Width-29)/2.72)));}
    void BeginKnot(object o,MouseEventArgs e){
        if(busy||editing||moving108)return;
        int x=InputX(e.Location);
        if(e.Y>graph108.Height*.88)return;
        int near=Keys().OrderBy(i=>Math.Abs(x-i)).DefaultIfEmpty(-100).First();
        if(e.Button==MouseButtons.Right){
            if(Math.Abs(x-near)<=3&&(!single||style!=0)){
                if(style!=0)CopyPreset();
                if(curve.Count>1){curve.Remove(near);Save();}
            }
            return;
        }
        if(e.Button!=MouseButtons.Left)return;
        if(style!=0)CopyPreset();
        held=Math.Abs(x-near)<=3?near:x;
        from=single?leftX+1:curve.Keys.Where(k=>k<held).DefaultIfEmpty(-1).Max()+1;
        to=single?rightX-1:curve.Keys.Where(k=>k>held).DefaultIfEmpty(101).Min()-1;
        moving108=true;graph108.Capture=true;MoveKnot(e.Location);
    }
    void MoveKnot(Point p){
        int x=Math.Max(from,Math.Min(to,InputX(p)));
        int y=(int)Math.Round((116-140.0*p.Y/graph108.Height)/1.06)-offset;
        int a=(int)low.Value,b=(int)high.Value;
        if(single){cx=x;cy=Math.Max(a,Math.Min(b,y));}
        else{
            if(curve.ContainsKey(held))curve.Remove(held);
            a=Math.Max(a,curve.Where(k=>k.Key<x).Select(k=>k.Value).DefaultIfEmpty(0).Max());
            b=Math.Min(b,curve.Where(k=>k.Key>x).Select(k=>k.Value).DefaultIfEmpty(100).Min());
            curve[x]=Math.Max(a,Math.Min(b,y));held=x;
            PointEditor.FixOrder(curve);
        }
        info.Text="明暗 "+x+"   →   亮度 "+Map(x)+"%";
        graph108.Invalidate();
    }
    void FinishKnot(){
        if(!moving108)return;
        moving108=false;graph108.Capture=false;Save();
    }
    string Journal(){return Path.Combine(CameraChoice.Folder,"status108.log");}
    void Report(string kind,Exception ex){
        // No camera names, IDs, paths, images, stack traces or free-form messages.
        diagnosis=DateTime.Now.ToString("MM-dd HH:mm:ss")+"   "+kind+"   "+ex.GetType().Name+"  "+ex.HResult.ToString("X8");
        try{
            Directory.CreateDirectory(CameraChoice.Folder);
            string file=Journal();
            var prior=File.Exists(file)&&new FileInfo(file).Length<16384?File.ReadAllLines(file):new string[0];
            if(prior.LastOrDefault()==diagnosis)return;
            Profile.Write(file,prior.Skip(Math.Max(0,prior.Length-39)).Concat(new[]{diagnosis}).ToArray());
        }catch{}
    }
    void ShowInfo(){
        string recent="";
        try{
            if(File.Exists(Journal()))recent=string.Join("\n",File.ReadAllLines(Journal()).Reverse().Take(5));
        }catch{}
        MessageBox.Show(this,diagnosis+"\n\n当前曲线   "+styles[style]+"     微调 "+offset+"%\n"+
            "相机仅估算相对明暗。若读数异常，可从相机设置重新检测。\n\n最近异常（仅保存在本机）\n"+
            (recent.Length==0?"暂无记录":recent),"随光 · 测光详情与诊断",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
}
