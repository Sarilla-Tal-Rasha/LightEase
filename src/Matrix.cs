using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// 12 independent histograms. Only summary statistics survive a frame.
static class MatrixMeter {
    const int Zones=12;
    // Keep the first validated conversion stable until explicit re-detection.
    // 0 = not evaluated, 1 = linear evidence, -1 = sRGB, 2 = provisional linear.
    static readonly double[] FullLut=Enumerable.Range(0,256).Select(i=>Linear(i/255.0)).ToArray();
    static readonly double[] LimitedLut=Enumerable.Range(0,256).Select(i=>Linear(Math.Min(1,Math.Max(0,(i-16)/219.0)))).ToArray();
    public static double Linear(double v){
        return v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
    }
    static double Median(double[] v){
        Array.Sort(v);
        return (v[5]+v[6])*.5;
    }
    public static Shot Frame(byte[] bytes,int width,int height,bool nv){
        int[] hist=new int[256*Zones];
        // Bound work on high-resolution streams. Equal geometric areas get equal votes.
        int step=Math.Max(1,Math.Min(width/320,height/240));
        for(int y=0;y<height;y+=step){
            int row=y*width, band=(3*y/height)*4;
            for(int x=0;x<width;x+=step){
                int p=row+x, j=4*p;
                int v=nv?bytes[p]:(29*bytes[j]+150*bytes[j+1]+77*bytes[j+2]+128)>>8;
                hist[((band+4*x/width)<<8)+v]++;
            }
        }
        var h=new int[256];
        var blocks=new double[Zones];
        for(int k=0;k<Zones;k++){
            int n=0; double sum=0;
            for(int i=0;i<256;i++){
                int count=hist[k*256+i]; h[i]+=count; n+=count; sum+=count*i;
            }
            if(n==0)throw new Exception("画面尺寸过小");
            blocks[k]=sum/n;
        }
        var shot=Shot.Analyze(h);
        shot.blocks=blocks;
        shot.matrix=hist;
        shot.y=Median((double[])blocks.Clone());
        return shot;
    }
    // Convert per pixel before averaging. Keep code-space clipping statistics.
    public static Shot ConvertFrame(Shot raw,bool full,bool srgb){
        Shot result=full?Cam.NormalizeRange(raw):Shot.Analyze(raw.bins);
        double[] means=new double[Zones];
        for(int k=0;k<Zones;k++){
            double sum=0; int n=0;
            for(int i=0;i<256;i++){
                int count=raw.matrix[256*k+i]; if(count==0)continue;
                double value=full?i/255.0:Math.Max(0,Math.Min(1,(i-16)/219.0));
                sum+=count*(srgb?(full?FullLut[i]:LimitedLut[i]):value); n+=count;
            }
            means[k]=sum/n;
        }
        result.y=16+219*Median(means);
        return result;
    }
    // A single dark percentile may contain real light. Require agreement with
    // a second exposure and a consistent intercept in most of the frame.
    public static int RangeEvidence(Shot s,Shot m,Shot l,double sr,double mr){
        int low=0,limited=0;
        for(int k=0;k<Zones;k++){
            double a=s.blocks[k],b=m.blocks[k],c=l.blocks[k];
            if(b<a-.5||c<=b||c-a<1||c>=225)continue;
            if(a<5&&c-a>=3)low++;
            double black=(sr*a-c)/(sr-1);
            double prediction=black+(c-black)/mr;
            if(a>=14&&a<=20&&Math.Abs(black-16)<=1.4&&
               Math.Abs(b-prediction)<=Math.Max(.8,(c-a)*.05))limited++;
        }
        return limited>=9?16:low>=9?0:-1;
    }
    // Vote only if competing response models give measurably different results.
    static int Vote(double a,double b,double ratio,bool full){
        double black=full?0:16,span=full?255:219;
        a=(a-black)/span;b=(b-black)/span;
        if(a<.035||b<.12||b>=.9||b<=a)return 0;
        double x=Math.Abs(Math.Log(b/a/ratio,2));
        double y=Math.Abs(Math.Log(Linear(b)/Linear(a)/ratio,2));
        if(Math.Min(x,y)>.25||Math.Abs(x-y)<.45)return 0;
        return x<y?1:-1;
    }
    public static int Response(Shot s,Shot m,Shot l,double sr,double mr,bool full){
        int total=0;
        for(int k=0;k<Zones;k++){
            int vote=Vote(m.blocks[k],l.blocks[k],mr,full);
            int second=Vote(s.blocks[k],m.blocks[k],sr/mr,full);
            total+=Math.Sign(vote+second);
        }
        return total>=9?1:total<=-9?-1:0;
    }
    public static string FileName(string id,string format){
        return Path.Combine(CameraChoice.Folder,"meter108-"+Profile.Key(id)+"-"+Profile.Key(format).Substring(0,16)+".txt");
    }
    public static int[] Load(string path){
        try{
            if(File.Exists(path)){
                var a=File.ReadAllLines(path).Select(int.Parse).ToArray();
                if(a.Length==2&&(a[0]==-1||a[0]==0||a[0]==16)&&a[1]>=-1&&a[1]<=2)return a;
            }
        }catch{}
        return new[]{-1,0};
    }
    public static void Forget(string id){
        if(string.IsNullOrEmpty(id)||!Directory.Exists(CameraChoice.Folder))return;
        foreach(string path in Directory.GetFiles(CameraChoice.Folder,"meter108-"+Profile.Key(id)+"-*.txt"))
            Profile.Write(path,new[]{"-1","0"});
    }
    public static Reading Evaluate(Shot s,Shot m,Shot l,double sr,double mr,bool declaredFull,
        bool fixedLimited,bool canLearn,string path){
        int[] state=Load(path);
        int black=fixedLimited?16:state[0], response=state[1];
        if(canLearn&&black<0&&response==0)black=RangeEvidence(s,m,l,sr,mr);
        bool full=black<0?declaredFull:black==0;
        if(canLearn&&response==0)response=Response(s,m,l,sr,mr,full);
        if(canLearn&&response==0)response=2;
        if(canLearn&&black<0)black=full?0:16;
        bool gamma=response<0;
        var a=ConvertFrame(s,full,gamma);
        var b=ConvertFrame(m,full,gamma);
        var c=ConvertFrame(l,full,gamma);
        var reading=Cam.Bracket(a,b,c,sr,mr);
        reading.encoding=(full?"全范围":"有限范围")+" · "+(gamma?"sRGB":response==1?"线性":"暂按线性（可在正常光线下重新检测）");
        reading.full=full;reading.gamma=gamma;
        if(canLearn&&(black!=state[0]||response!=state[1])){
            try{
                Directory.CreateDirectory(CameraChoice.Folder);
                Profile.Write(path,new[]{black.ToString(),response.ToString()});
            }catch{reading.encoding+="（未缓存）";}
        }
        return reading;
    }
}

