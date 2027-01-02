using System;
using System.Linq;
using System.IO;
class MatrixTests {
    static void Check(bool ok,string what){if(!ok)throw new Exception(what);}
    static Shot Scene(double q,int f,bool srgb,bool full,int spots,bool nv){
        int size=nv?1:4;
        byte[] data=new byte[48*36*size];
        for(int i=0;i<48*36;i++){
            int zone=(i/48/12)*4+i%48/12;
            double x=Math.Min(1,q*(zone<spots?6:1)/(219*f));
            double y=srgb?(x<=.0031308?12.92*x:1.055*Math.Pow(x,1/2.4)-.055):x;
            byte v=(byte)Math.Round(full?255*y:16+219*y);
            data[i*size]=v;
            if(!nv)data[i*size+1]=data[i*size+2]=v;
        }
        return MatrixMeter.Frame(data,48,36,nv);
    }
    static Reading Measure(double q,bool gamma,bool full,int spots,string path,bool nv=true,int sr=64,int mr=4){
        return MatrixMeter.Evaluate(Scene(q,sr,gamma,full,spots,nv),Scene(q,mr,gamma,full,spots,nv),
            Scene(q,1,gamma,full,spots,nv),sr,mr,full,false,true,path);
    }
    static int Main(){
        CameraChoice.Folder=Path.GetFullPath("build/matrix");
        Directory.CreateDirectory(CameraChoice.Folder);
        try{
            int drops=0,n=0,skipped=0;
            foreach(bool full in new[]{false,true})foreach(bool gamma in new[]{false,true}){
                string path=MatrixMeter.FileName("sim",full+"-"+gamma);
                string cold=MatrixMeter.FileName("cold",full+"-"+gamma);
                double before=0,worst=0;int at=0;
                for(int q=1;q<500;q++){
                    Reading r;
                    try{r=Measure(q,gamma,full,0,cold);}catch{continue;}
                    if(before-r.index>worst){worst=before-r.index;at=q;}
                    before=r.index;
                }
                Console.WriteLine("cold worst "+worst+" at "+at);
                Check(worst<1e-7,"cold drop");
                var baseline=Measure(80,gamma,full,0,path);
                Check(baseline.full==full&&baseline.gamma==gamma,"model "+full+" "+gamma+" "+baseline.encoding);
                var basic=Measure(27,gamma,full,0,path);
                foreach(int count in new[]{2,4,5}){
                    Check(Math.Abs(Measure(27,gamma,full,count,path,false).index-basic.index)<1e-8,"window");
                }
                double[] w;var twice=Measure(54,gamma,full,0,path);
                double ratio=Cam.Signal(twice.shots[0],twice.shots[1],twice.shots[2],out w)/Cam.Signal(basic.shots[0],basic.shots[1],basic.shots[2],out w);
                Console.WriteLine("full="+full+" gamma="+gamma+" ratio="+ratio+" index="+basic.index);
                Check(Math.Abs(ratio-2)<.12,"ratio");
                foreach(int sr in new[]{64,16,4}){
                    double prior=-1;
                    int mr=sr==4?2:4;
                    for(int i=0;i<=1100;i++){
                        double q=Math.Pow(2,i/100.0);
                        if(q>sr*190)break;
                        Reading r;
                        try{r=Measure(q,gamma,full,0,path,true,sr,mr);}
                        catch(Exception ex){
                            if(q>=10&&q<sr*150)throw new Exception("q="+q+" sr="+sr+" "+ex.Message);
                            skipped++;continue;
                        }
                        if(prior-r.index>1e-7)drops++;
                        prior=r.index;n++;
                    }
                }
            }
            Console.WriteLine("Matrix valid "+n+" skipped "+skipped+" drops "+drops);
            Check(drops==0,"monotonic");
            var a=Scene(27,64,false,false,0,true);var b=Scene(27,4,false,false,0,true);var c=Scene(27,1,false,false,0,true);
            Check(MatrixMeter.RangeEvidence(a,b,c,64,4)==16,"pedestal");
            var fix=MatrixMeter.Evaluate(a,b,c,64,4,true,false,true,MatrixMeter.FileName("sim","conflict"));
            Check(!fix.full,"range override");
            string path2=MatrixMeter.FileName("sim","restart");
            var dark=Measure(1,true,false,0,path2);
            var same=Measure(80,true,false,0,path2);
            Check(!dark.gamma&&!same.gamma,"do not auto-switch");
            MatrixMeter.Forget("sim");
            Check(Measure(80,true,false,0,path2).gamma,"explicit relearn");
            Check(MatrixMeter.RangeEvidence(a,a,a,64,4)<0,"freeze");
            MatrixMeter.Forget("sim");
            Check(MatrixMeter.Load(MatrixMeter.FileName("sim","conflict"))[0]<0,"reset");
            Console.WriteLine("Matrix tests passed.");return 0;
        }catch(Exception ex){Console.WriteLine(ex.Message);return 1;}
    }
}
