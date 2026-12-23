// Renders the pictures of the mouse for the input test (assets/mouse-*.png). Distances in millimetres; +z is the front, +x the thumb side.
// csc /optimize+ /platform:x64 tools\MouseRender.cs ; then "MouseRender 1000 25 base", "MouseRender 1000 16 lit" and "MouseRender 1000 16 wheel"
using System;using System.Drawing;using System.Drawing.Imaging;using System.Runtime.InteropServices;using System.Threading;using System.Threading.Tasks;
struct V{public double x,y,z;public V(double a,double b,double c){x=a;y=b;z=c;}
 public static V operator+(V a,V b){return new V(a.x+b.x,a.y+b.y,a.z+b.z);}public static V operator-(V a,V b){return new V(a.x-b.x,a.y-b.y,a.z-b.z);}public static V operator*(V a,double k){return new V(a.x*k,a.y*k,a.z*k);}
 public static double Dot(V a,V b){return a.x*b.x+a.y*b.y+a.z*b.z;}public static V Cross(V a,V b){return new V(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);}public V Unit(){double l=Math.Sqrt(Dot(this,this));return this*(1/l);}}
static class R{
 static bool lit,slotOnly;static double spin;static double[] wheelCov;
 static double Sm(double a,double b,double t){t=(t-a)/(b-a);t=t<0?0:t>1?1:t;return t*t*(3-2*t);}
 static double Cl(double v,double a,double b){return v<a?a:v>b?b:v;}
 static double Close(double z){if(z<-14){double t=(-14-z)/49;return t>=1?0:Math.Pow(1-Math.Pow(t,2.3),1/2.3);}return 1;}
 static double Wid(double z){return 29.6+5.4*Math.Exp(-Math.Pow((z+30)/25,2))+1.6*Sm(14,50,z);}
 static double Top(double z){double t=(z+16)/80;double front=40-26*Math.Pow(Math.Max(0,t),1.55);double back=40-4*Math.Pow(Math.Max(0,-t),2);return z>-16?front:back;}
 static double CloseH(double z){return Math.Pow(Close(z),0.9);}
 static double Smax(double a,double b,double k){double u=Cl(0.5+0.5*(a-b)/k,0,1);return b*(1-u)+a*u+k*u*(1-u);}
 static double RoundIn(double a,double b,double r){double qx=r-a,qy=r-b;double mx=Math.Max(qx,0),my=Math.Max(qy,0);return Math.Min(Math.Max(qx,qy),0)+Math.Sqrt(mx*mx+my*my)-r;}
 static double Box(double x,double y,double hx,double hy,double r){double qx=Math.Abs(x)-hx+r,qy=Math.Abs(y)-hy+r;double mx=Math.Max(qx,0),my=Math.Max(qy,0);return Math.Min(Math.Max(qx,qy),0)+Math.Sqrt(mx*mx+my*my)-r;}
 static double Seg(double px,double py,double ax,double ay,double bx,double by){double dx=bx-ax,dy=by-ay,t=Cl(((px-ax)*dx+(py-ay)*dy)/(dx*dx+dy*dy),0,1);double x=px-ax-dx*t,y=py-ay-dy*t;return Math.Sqrt(x*x+y*y);}
 const double WZ=31,WR=11.6,LIP=9.2;const int RIBS=48;static double WY{get{return Top(WZ)-6.4;}}
 // material: 0 shell, 1 left button, 2 right button, 3 wheel, 4 rear side button, 5 front side button, 6 dark gap, 7 logo, 8 wheel rim
 static double Base(double x,double y,double z,out double h){double zz=Cl(z,-62.6,70);double cl=Math.Max(Close(zz),0.02);h=Top(zz)*Math.Max(CloseH(zz),0.02);double yy=Math.Max(y,0),q=yy/h,w=Wid(zz)*cl;
  w*=1-(x>0?0.150:0.11)*Math.Exp(-Math.Pow((q-0.24)/0.27,2))*Sm(-44,-14,zz)*(1-0.55*Sm(34,60,zz)); // hollow sides
  const double N=2.55;return Math.Pow(Math.Pow(Math.Abs(x)/w,N)+Math.Pow(q,N),1/N)-1;}
 static double Map(V p,out int m){
  m=0;double z=p.z,h,hh;double f=Base(p.x,p.y,z,out h);double q0=Math.Max(Math.Abs(p.x)-34,Math.Max(p.y-41,Math.Abs(z)-63.5));if(q0>9)return q0-5;
  const double E=0.05;double fx=(Base(p.x+E,p.y,z,out hh)-f)/E,fy=(Base(p.x,p.y+E,z,out hh)-f)/E,fz=(Base(p.x,p.y,z+(z>0?-E:E),out hh)-f)/E;double d=f/Math.Max(Math.Sqrt(fx*fx+fy*fy+fz*fz),0.018);
  if(z<-62.6)return (-62.6-z)*0.8+0.03;if(z>63)return (z-63)*0.8+0.03;d=Math.Max(d,1.2-p.y);if(d>13)return d*0.6;double plain=d;
  double ax=Math.Abs(p.x);double nose=(z-(62.5-0.0075*p.x*p.x-0.0000105*p.x*p.x*p.x*p.x)+3.4*(1-Sm(LIP-1.6,LIP+0.3,p.y))+0.10*Math.Max(0,p.y-LIP))*0.93;d=Smax(d,nose,z>30?1.7+3.6*Sm(19,28,ax):1.2);
  double zs=7-0.0035*p.x*p.x,edge=0.815*Wid(z);double reg=Math.Max(RoundIn(z-zs,edge-ax,4),Math.Max(LIP,0.34*Top(z))-p.y);double gap=Math.Abs(reg);if(reg<0)gap=Math.Min(gap,ax);double g=0;
  double gw=0.36;g=Math.Max(g,1.1*(1-Sm(gw*0.5,gw*1.7,gap)));if(gap<gw*0.85)m=6;else if(reg<0){m=p.x>0?1:2;if(lit)g=Math.Max(g,1.3*Cl((z-zs)/55,0,1)+0.12);}
  // comfort grooves: buttons are slightly hollow
  if(reg<0)g+=0.55*Math.Exp(-Math.Pow((ax-15)/8,2))*Sm(16,50,z);
  if(p.x>0){ // thumb side
   double c=0.475*Top(z)-0.0010*(z+8)*(z+8);double b1=Box(z-(8.2),p.y-c,10.4,3.2+0.02*(z-8),2.9),b2=Box(z+(15.6),p.y-c,10.2,3.4,3.1);double b=Math.Min(b1,b2);
   if(b<2.2){double up=1.25*(1-Sm(-2.2,0.1,b));if(lit)up*=0.45;double gg=b>-0.05?1.1*(1-Sm(0.22,0.75,Math.Abs(b-0.32))):0;g=Math.Max(g,gg);g-=up;if(b<0)m=b1<b2?5:4;else if(b<0.55)m=6;}
   // (smooth side)
   double gy=p.y/h;if(false){double k=(z+0.6*p.y)/5.4;double q=Math.Abs(k-Math.Round(k))*5.4;double e=Sm(0.09,0.15,gy)*(1-Sm(0.21,0.26,gy))*Sm(-34,-26,z)*(1-Sm(16,24,z));g=Math.Max(g,0.5*(1-Sm(0.2,1.5,q))*e);}
  }
  if(false){double lx=-p.x,lz=z+27; // logo
   double k=Math.Min(Seg(lx,lz,-3.4,-5,-3.4,5),Math.Min(Seg(lx,lz,-2.6,0,3.8,5),Seg(lx,lz,-0.9,1.2,3.8,-5)));if(k<0.95){g=Math.Max(g,0.28*(1-Sm(0.7,0.95,k)));m=7;}}
  d+=g;
  double slot=Box(p.x,z-WZ,4.9,14.6,4.8);double hole=Math.Max(slot,(WY-9)-p.y);
  {double k=0.7,a=d,b=-hole;double u=Cl(0.5-0.5*(b-a)/k,0,1);double s=b*(1-u)+a*u+k*u*(1-u);if(b>a-0.05&&b>-0.6)m=6;d=s;}
  double dy=p.y-WY,dz=z-WZ,rr=Math.Sqrt(dy*dy+dz*dz);if(rr<WR+8&&ax<12){double th=Math.Atan2(dz,dy)+spin;double cr=WR-0.045*p.x*p.x;double tt=th*RIBS/(2*Math.PI);double rib=Math.Abs(tt-Math.Round(tt))*2;if(ax<3.0)cr-=0.42*Sm(0.45,0.85,rib);double press=lit?0.9:0;
   double e1=Math.Sqrt((dy+press)*(dy+press)+dz*dz)-cr,e2=ax-3.5;double wd=Math.Min(Math.Max(e1,e2),0)+Math.Sqrt(Math.Pow(Math.Max(e1+0.8,0),2)+Math.Pow(Math.Max(e2+0.8,0),2))-0.8;wd=Math.Max(Math.Max(e1,e2),wd);
   if(wd<d){d=wd;m=3;}}
  return plain>2.6?Math.Min(d,d)*0.62:d*0.3;}
 static bool March(V o,V r,double tmax,out double t,out int m){t=0;m=0; // bounding sphere
  V c=o-new V(0,18,0);double b=V.Dot(c,r),q=V.Dot(c,c)-70*70;double disc=b*b-q;if(disc<0)return false;double s=Math.Sqrt(disc);if(-b+s<0)return false;t=Math.Max(0,-b-s);double end=Math.Min(tmax,-b+s);
  for(int i=0;i<420;i++){double d=Map(o+r*t,out m);if(d<0.004+t*0.00001)return true;t+=Math.Max(d,0.006);if(t>end)return false;}return false;}
 static V Normal(V p){const double e=0.03;int m;double a=Map(p+new V(e,-e,-e),out m),b=Map(p+new V(-e,-e,e),out m),c=Map(p+new V(-e,e,-e),out m),d=Map(p+new V(e,e,e),out m);return new V(a-b-c+d,-a-b+c+d,-a+b-c+d).Unit();}
 static readonly V L1=new V(-0.55,0.72,-0.42).Unit(),L2=new V(0.86,0.50,-0.10).Unit(),L3=new V(-0.90,0.40,0.18).Unit(),L4=new V(0.45,0.5,0.75).Unit();
 static double Lobe(V d,V l,double c0,double c1){return Sm(c0,c1,V.Dot(d,l));}
 // a dark studio with a large lamp above, a strip at the back and two weak fillers
 static double Sky(V d){if(d.y<-0.02)return 0.035;double v=0.03+0.05*Math.Max(0,d.y);v+=3.4*Lobe(d,L1,0.80,0.97);v+=2.6*Lobe(d,L2,0.90,0.985);v+=3.4*Lobe(d,L3,0.84,0.97);v+=0.42*Lobe(d,L4,0.6,0.95);return v;}
 static void Basis(V n,out V a,out V b){a=Math.Abs(n.y)<0.9?V.Cross(n,new V(0,1,0)).Unit():V.Cross(n,new V(1,0,0)).Unit();b=V.Cross(n,a);}
 static V Cos(V n,double u,double v){V a,b;Basis(n,out a,out b);double r=Math.Sqrt(u),f=2*Math.PI*v;return (a*(r*Math.Cos(f))+b*(r*Math.Sin(f))+n*Math.Sqrt(1-u)).Unit();}
 static double Shade(V p,V v,int m,Random rnd,bool white,out V n){n=Normal(p);double alb,rough,f0=0.045;switch(m){case 3:alb=0.016;rough=0.50;break;case 6:alb=0.006;rough=0.7;break;case 7:alb=0.13;rough=0.35;break;case 8:alb=0.10;rough=0.25;f0=0.25;break;case 1:case 2:alb=0.036;rough=0.50;break;case 4:case 5:alb=0.020;rough=0.42;break;default:alb=0.036;rough=0.52;break;}
  if(white&&(m==1||m==2||m==3||m==4||m==5||m==8)){alb=0.62;rough=0.42;}
  double tt;int mm;V o=p+n*0.03;V l=Cos(n,rnd.NextDouble(),rnd.NextDouble());double dif=March(o,l,200,out tt,out mm)?0.03:Sky(l);double sum=alb*dif;
  double u=rnd.NextDouble(),w=rnd.NextDouble(),a2=rough*rough*rough*rough;double ct=Math.Sqrt((1-u)/(1+(a2-1)*u)),st=Math.Sqrt(1-ct*ct);V a,b;Basis(n,out a,out b);V hv=(a*(st*Math.Cos(2*Math.PI*w))+b*(st*Math.Sin(2*Math.PI*w))+n*ct).Unit();double vh=V.Dot(v,hv);V rl=hv*(2*vh)-v;double nl=V.Dot(n,rl),nv=Math.Max(0.02,V.Dot(n,v));
  if(nl>0&&vh>0){double fr=f0+(1-f0)*Math.Pow(1-vh,5);double k=rough*rough/2;double G=nl/(nl*(1-k)+k)*nv/(nv*(1-k)+k);double wt=fr*G*vh/(nv*Math.Max(ct,0.02));double sp=March(o,rl,200,out tt,out mm)?0.03:Sky(rl);sum+=Math.Min(wt,1.5)*sp;}
  return sum;}
 static double Tone(double v){v*=1.2;v=v*(2.51*v+0.03)/(v*(2.43*v+0.59)+0.14);return Math.Pow(Cl(v,0,1),1/2.2);}
 // out: base picture with the shadow, and for the lit version: brightness, part, coverage
 static Bitmap Render(int W,int H,Rectangle c,int spp,bool white,bool floor){byte[] o=new byte[c.Width*c.Height*4];int CW=c.Width,CH=c.Height;wheelCov=new double[CW*CH];double[] rad=new double[CW*CH],alp=new double[CW*CH],shd=new double[CW*CH];V[] nor=new V[CW*CH];int[] ids=new int[CW*CH];double[] cv=new double[CW*CH];
  double el=39*Math.PI/180;V dir=new V(0.735*Math.Cos(el),Math.Sin(el),0.678*Math.Cos(el)).Unit();V tgt=new V(3,13,4),cam=tgt+dir*330;V fw=dir*-1,ri=V.Cross(fw,new V(0,1,0)).Unit(),up=V.Cross(ri,fw);double span=134.0;
  Parallel.For(0,c.Height,new ParallelOptions{MaxDegreeOfParallelism=Math.Max(2,Environment.ProcessorCount/4)},yy=>{Random rnd=new Random(yy*7919+(white?5:1));int side=(int)Math.Sqrt(spp);for(int xx=0;xx<c.Width;xx++){double sum=0,al=0,sha=0;double[] cov=new double[9];V ns=new V(0,0,0);double part=0;
   for(int s=0;s<side*side;s++){double px=(c.X+xx+(s%side+rnd.NextDouble())/side)/W-0.5,py=(c.Y+yy+(s/side+rnd.NextDouble())/side)/H-0.5;V q=tgt+ri*(px*span)+up*(-py*span*H/W);V r=(q-cam).Unit();double t;int m;
    if(March(cam,r,2000,out t,out m)){if(slotOnly&&m!=3&&m!=6){al++;cov[m]++;continue;}V p=cam+r*t;V nn;double v=Shade(p,r*-1,m,rnd,white,out nn);ns=ns+nn;sum+=Math.Min(v,3);al++;int id=m==8?3:m;cov[id]++;if(id>=1&&id<=5)part+=Math.Min(v,3);}
    else if(floor){double ft=(0-cam.y)/r.y;V p=cam+r*ft;double away=Math.Sqrt(p.x*p.x/1.0+p.z*p.z*0.45);if(away<75){V l=Cos(new V(0,1,0),rnd.NextDouble(),rnd.NextDouble());double tt;int mm;if(March(p+new V(0,0.05,0),l,200,out tt,out mm))sha+=1;}}}
   int n=side*side,k0=yy*CW+xx;alp[k0]=al/n;shd[k0]=sha/n;nor[k0]=al>0?ns*(1/al):new V(0,0,0);int best=0;double bc=0,tot=0;for(int k=0;k<9;k++){if(k>=1&&k<=5)tot+=cov[k];if(cov[k]>bc){bc=cov[k];best=k;}}
   if(slotOnly){double c3=(cov[3]+cov[8]+cov[6])/n;wheelCov[k0]=c3;}if(!white){rad[k0]=al>0?sum/al:0;ids[k0]=best;cv[k0]=al>0?1:0;}else{double b2=0;int id2=0;for(int k=1;k<=5;k++)if(cov[k]>b2){b2=cov[k];id2=k;}rad[k0]=tot>0?part/tot:0;ids[k0]=id2;cv[k0]=b2/n;}
  }});
  for(int pass=0;pass<3;pass++){int st=1<<pass;double[] nr=new double[CW*CH],nsx=new double[CW*CH];Parallel.For(0,CH,y=>{for(int x=0;x<CW;x++){int k0=y*CW+x;double wsum=0,v=0,ss=0,sw2=0;for(int dy=-2;dy<=2;dy++)for(int dx=-2;dx<=2;dx++){int xx=x+dx*st,yy2=y+dy*st;if(xx<0||yy2<0||xx>=CW||yy2>=CH)continue;int k=yy2*CW+xx;double g=Math.Exp(-(dx*dx+dy*dy)/3.0);double w=g*(1-alp[k]+0.02);ss+=shd[k]*g;sw2+=g;if(cv[k0]<=0||cv[k]<=0||ids[k]!=ids[k0])continue;V dn=nor[k]-nor[k0];double wn=Math.Exp(-V.Dot(dn,dn)/0.0035);v+=rad[k]*g*wn;wsum+=g*wn;}nr[k0]=wsum>0?v/wsum:rad[k0];nsx[k0]=alp[k0]>0?shd[k0]:ss/sw2;}});rad=nr;shd=nsx;}
  Parallel.For(0,CH,y=>{for(int x=0;x<CW;x++){int k0=y*CW+x,i=k0*4;
   if(!white){double a=alp[k0],sh=0.78*Math.Pow(shd[k0],0.9);double at=Cl(a+sh*1.0*(a>0.999?0:1),0,1);double pm=at>0?Tone(rad[k0])*a/at:0;double g=255*pm;o[i]=(byte)Math.Min(255,Math.Round(g*1.01));o[i+1]=(byte)Math.Round(g);o[i+2]=(byte)Math.Round(g*0.995);o[i+3]=(byte)Math.Round(255*at);}
   else{o[i+2]=(byte)Math.Round(255*(cv[k0]>0?Tone(rad[k0]*0.30):0));o[i+1]=(byte)(ids[k0]*40);o[i]=(byte)Math.Round(255*cv[k0]);o[i+3]=255;}
  }});if(slotOnly)for(int k=0;k<CW*CH;k++){int i=k*4;if(white){byte l=o[i+2];double a=cv[k]>0&&ids[k]==3?cv[k]:0;o[i]=o[i+1]=o[i+2]=l;o[i+3]=(byte)Math.Round(255*a);}else o[i+3]=(byte)Math.Round(255*wheelCov[k]);}
  Bitmap b=new Bitmap(c.Width,c.Height,PixelFormat.Format32bppArgb);BitmapData d=b.LockBits(new Rectangle(0,0,c.Width,c.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);Marshal.Copy(o,0,d.Scan0,o.Length);b.UnlockBits(d);return b;}
 static void Main(string[] a){Thread.CurrentThread.Priority=ThreadPriority.BelowNormal;System.Diagnostics.Process.GetCurrentProcess().PriorityClass=System.Diagnostics.ProcessPriorityClass.BelowNormal;int W=int.Parse(a[0]),spp=int.Parse(a[1]);string what=a.Length>2?a[2]:"base";int H=W*3/4;Rectangle full=new Rectangle(0,0,W,H);var sw=System.Diagnostics.Stopwatch.StartNew();
  if(what=="base")using(Bitmap b=Render(W,H,full,spp,false,true)){b.Save("base.png");using(Bitmap p=new Bitmap(W,H))using(Graphics g=Graphics.FromImage(p)){g.Clear(Color.FromArgb(17,17,17));g.DrawImage(b,0,0,W,H);p.Save("preview.png");}}
  else if(what=="lit"){lit=true;Render(W,H,full,spp,true,false).Save("lit.png");}
  else{slotOnly=true;Rectangle wc=new Rectangle(W*215/1000,W*285/1000,W*210/1000,W*200/1000);const int F=10;using(Bitmap st=new Bitmap(wc.Width*F,wc.Height*2,PixelFormat.Format32bppArgb))using(Graphics g=Graphics.FromImage(st)){g.CompositingMode=System.Drawing.Drawing2D.CompositingMode.SourceCopy;for(int i=0;i<F;i++){spin=2*Math.PI/RIBS*i/F;lit=false;using(Bitmap q=Render(W,H,wc,spp,false,false))g.DrawImageUnscaled(q,wc.Width*i,0);lit=true;using(Bitmap q=Render(W,H,wc,spp,true,false))g.DrawImageUnscaled(q,wc.Width*i,wc.Height);}st.Save("wheel.png");}}
  Console.WriteLine(what+" "+sw.Elapsed.TotalSeconds.ToString("0")+" s");}
}
