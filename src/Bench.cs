using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Khub
{
    public class BenchResult
    {
        public DateTime When; public double Single, Multi, Fps, Low; string gpu = ""; public string Gpu { get { return gpu; } set { gpu = value; } }
        public int CpuScore { get { return (int)Math.Round(Single * 4 + Multi * 2); } }
        public int GpuScore { get { return (int)Math.Round(Fps * 50); } }
        public string WhenText { get { return When.ToString("dd.MM.yyyy HH:mm"); } }
        public string CpuText { get { return Multi > 0 ? CpuScore.ToString("N0") : "—"; } }
        public string GpuText { get { return Fps > 0 ? GpuScore.ToString("N0") : "—"; } }
        public string FpsText { get { return Fps > 0 ? Fps.ToString("0") + " / " + Low.ToString("0") : "—"; } }
        static string File_ { get { return Path.Combine(Settings.Dir, "bench.txt"); } }
        public static List<BenchResult> All()
        {
            List<BenchResult> r = new List<BenchResult>(); CultureInfo c = CultureInfo.InvariantCulture;
            try { if (File.Exists(File_)) foreach (string l in File.ReadAllLines(File_)) { string[] p = l.Split('\t'); DateTime d; double a, b, f, w; if (p.Length == 6 && DateTime.TryParseExact(p[0], "s", c, DateTimeStyles.None, out d) && double.TryParse(p[1], NumberStyles.Float, c, out a) && double.TryParse(p[2], NumberStyles.Float, c, out b) && double.TryParse(p[3], NumberStyles.Float, c, out f) && double.TryParse(p[4], NumberStyles.Float, c, out w)) r.Add(new BenchResult { When = d, Single = a, Multi = b, Fps = f, Low = w, Gpu = p[5] }); } } catch (IOException) { }
            r.Reverse(); return r;
        }
        public void Save() { CultureInfo c = CultureInfo.InvariantCulture; Directory.CreateDirectory(Settings.Dir); File.AppendAllText(File_, string.Join("\t", When.ToString("s"), Single.ToString("0.###", c), Multi.ToString("0.###", c), Fps.ToString("0.###", c), Low.ToString("0.###", c), Gpu.Replace('\t', ' ')) + "\r\n"); }
    }

    internal static class Bench
    {
        /// Calculations per second with the same work as the CPU stress test
        public static double Cpu(int threads, int ms, ManualResetEvent stop)
        {
            long n = 0; Stopwatch sw = new Stopwatch(); using (Barrier go = new Barrier(threads, b => sw.Start()))
            {
                Thread[] t = Enumerable.Range(0, threads).Select(i => new Thread(delegate() { CpuStress.Work(); go.SignalAndWait(); while (sw.ElapsedMilliseconds < ms && !stop.WaitOne(0)) { CpuStress.Work(); Interlocked.Increment(ref n); } }) { IsBackground = true }).ToArray();
                foreach (Thread x in t) x.Start(); foreach (Thread x in t) x.Join();
            }
            return n / sw.Elapsed.TotalSeconds;
        }
    }

    /// Renders a fixed 1920 x 1080 scene without a frame limit and records every frame time.
    internal class GpuBench
    {
        public double Fps, Low; public string Gpu, Error; public bool Cancelled, Tearing; public int Frames; public bool Light; public string Snapshot; // tests: Light draws a plain picture at about 60 FPS, Snapshot: saves one frame as PNG
        const string Hlsl = @"cbuffer C:register(b0){float t;float3 pad;}
float4 vs(uint i:SV_VertexID):SV_Position{ return float4(i==2?3:-1,i==1?3:-1,0,1); }
float2x2 rot(float a){ float s=sin(a),c=cos(a); return float2x2(c,-s,s,c); }
float map(float3 p){ float3 q=p; q.xy=mul(rot(q.z*0.12),q.xy); float g=abs(dot(sin(q*1.7),cos(q.yzx*1.7)))*0.55-0.12; float w=2.6-length(q.xy); float3 c=frac(q*0.5)*2-1; float s=length(c)-0.32-0.08*sin(q.z*3+t*2); return min(min(max(g,-w+0.2),w),s)*0.7; }
float3 nor(float3 p){ float2 e=float2(0.0015,0); return normalize(float3(map(p+e.xyy)-map(p-e.xyy),map(p+e.yxy)-map(p-e.yxy),map(p+e.yyx)-map(p-e.yyx))); }
float march(float3 o,float3 d,int n){ float k=0.02; [loop] for(int i=0;i<n;i++){ float h=map(o+d*k); if(h<0.0012*k||k>26) break; k+=h; } return k; }
float3 shade(float3 p,float3 n,float3 d,float3 l){ float df=max(dot(n,l),0); float sh=march(p+n*0.02,l,34)>3?1:0.35; float sp=pow(max(dot(reflect(d,n),l),0),40); float ao=0; [loop] for(int i=1;i<6;i++) ao+=(i*0.06-map(p+n*i*0.06))/i; float3 b=0.5+0.5*cos(float3(0.3,1.6,2.9)+p.z*0.25+n.y); return (b*(0.18+df*sh)+sp*sh)*saturate(1-ao*1.6); }
float4 ps(float4 f:SV_Position):SV_Target{ float2 u=(f.xy-float2(960,540))/540; float3 o=float3(sin(t*0.5)*0.5,cos(t*0.4)*0.4,t*1.6), d=normalize(float3(u,1.35)); d.xy=mul(rot(t*0.15),d.xy); float3 l=normalize(float3(0.4,0.7,-0.5)),c=0; float a=1;
[loop] for(int b=0;b<3;b++){ float k=march(o,d,110); float3 p=o+d*k,n=nor(p); float3 s=k>25?float3(0.05,0.04,0.12):shade(p,n,d,l)*exp(-k*0.09); c+=a*s*(b<2?0.7:1); if(k>25) break; a*=0.32; o=p+n*0.02; d=reflect(d,n); } return float4(pow(saturate(c),0.45),1); }";

        delegate int DSwap(IntPtr t, IntPtr dev, byte[] desc, out IntPtr sc); delegate int DGet(IntPtr t, uint i, ref Guid iid, out IntPtr o); delegate int DPresent(IntPtr t, uint sync, uint flags); delegate int DView(IntPtr t, IntPtr r, IntPtr d, out IntPtr v); delegate int DShader(IntPtr t, IntPtr code, IntPtr len, IntPtr link, out IntPtr s);
        delegate int DTex(IntPtr t, uint[] d, IntPtr init, out IntPtr tex); delegate void DSet(IntPtr t, IntPtr s, IntPtr i, uint n); delegate void DCb(IntPtr t, uint slot, uint n, IntPtr[] b); delegate void DDraw(IntPtr t, uint n, uint first); delegate void DTopo(IntPtr t, uint v); delegate void DTarget(IntPtr t, uint n, IntPtr[] v, IntPtr depth); delegate void DView2(IntPtr t, uint n, float[] v);

        /// Runs on its own thread with its own window. Esc cancels.
        public void Run(System.Drawing.Rectangle screen, double seconds, bool activate, Action<double> progress)
        {
            Thread th = new Thread(delegate() { try { Body(screen, seconds, activate, progress); } catch (Exception e) { Error = e.Message; } }); th.SetApartmentState(ApartmentState.STA); th.IsBackground = true; th.Start(); th.Join();
        }
        void Save(D3D g, IntPtr tex, List<IntPtr> own)
        {
            IntPtr st; D3D.Check(D3D.F<DTex>(g.Device, 5)(g.Device, new uint[] { 1920, 1080, 1, 1, 28, 1, 0, 3, 0, 0x20000, 0 }, IntPtr.Zero, out st)); own.Add(st); g.Copy(st, tex); int row; IntPtr p = g.Map(st, out row);
            byte[] b = new byte[row * 1080]; Marshal.Copy(p, b, 0, b.Length); g.Unmap(st); using (System.Drawing.Bitmap m = new System.Drawing.Bitmap(960, 540)) { for (int y = 0; y < 540; y++) for (int x = 0; x < 960; x++) { int i = y * 2 * row + x * 8; m.SetPixel(x, y, System.Drawing.Color.FromArgb(b[i], b[i + 1], b[i + 2])); } m.Save(Snapshot); }
        }
        class Quiet : System.Windows.Forms.Form { public bool Act; protected override bool ShowWithoutActivation { get { return !Act; } } }
        void Body(System.Drawing.Rectangle screen, double seconds, bool activate, Action<double> progress)
        {
            List<IntPtr> own = new List<IntPtr>(); using (Quiet f = new Quiet { Act = activate, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None, StartPosition = System.Windows.Forms.FormStartPosition.Manual, Bounds = screen, ShowInTaskbar = false, TopMost = activate, KeyPreview = true, Text = "Khub", BackColor = System.Drawing.Color.Black }) using (D3D g = new D3D())
            {
                f.KeyDown += (s, e) => { if (e.KeyCode == System.Windows.Forms.Keys.Escape) Cancelled = true; }; bool ending = false; f.FormClosed += delegate { if (!ending) Cancelled = true; }; /* only when someone else closes it, not when the test is done */ f.Show(); f.Bounds = screen; if (activate) { f.Activate(); System.Windows.Forms.Cursor.Hide(); } Gpu = g.Name;
                try
                {
                    // DXGI_SWAP_CHAIN_DESC: 1920x1080, RGBA8, three buffers, flip model, stretched to the window
                    byte[] d = new byte[72]; Action<int, int> w = (at, v) => BitConverter.GetBytes(v).CopyTo(d, at); w(0, 1920); w(4, 1080); w(16, 28); w(28, 1); w(36, 0x20); w(40, 3); BitConverter.GetBytes(f.Handle.ToInt64()).CopyTo(d, 48); w(56, 1); w(60, 4);
                    IntPtr sc, tex, rtv, vs, ps; w(64, 0x800); bool tear = D3D.F<DSwap>(g.Factory, 10)(g.Factory, g.Device, d, out sc) >= 0; /* allow tearing: full screen, Windows would otherwise hold every frame to the refresh rate of the screen */ if (!tear) { w(64, 0); D3D.Check(D3D.F<DSwap>(g.Factory, 10)(g.Factory, g.Device, d, out sc)); } Tearing = tear; own.Add(sc); Guid iid = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); D3D.Check(D3D.F<DGet>(sc, 9)(sc, 0, ref iid, out tex)); own.Add(tex); D3D.Check(D3D.F<DView>(g.Device, 9)(g.Device, tex, IntPtr.Zero, out rtv)); own.Add(rtv);
                    IntPtr c, p, n; g.Compile(Hlsl, "vs", "vs_5_0", out c, out p, out n); int hr = D3D.F<DShader>(g.Device, 12)(g.Device, p, n, IntPtr.Zero, out vs); Marshal.Release(c); D3D.Check(hr); own.Add(vs); g.Compile(Light ? "float4 ps(float4 f:SV_Position):SV_Target{ return float4(f.xy/2000,0.5,1); }" : Hlsl, "ps", "ps_5_0", out c, out p, out n); hr = D3D.F<DShader>(g.Device, 15)(g.Device, p, n, IntPtr.Zero, out ps); Marshal.Release(c); D3D.Check(hr); own.Add(ps);
                    IntPtr cb = g.Constants(), x = g.Context; DPresent present = D3D.F<DPresent>(sc, 8); DDraw draw = D3D.F<DDraw>(x, 13); DTarget target = D3D.F<DTarget>(x, 33); D3D.F<DSet>(x, 11)(x, vs, IntPtr.Zero, 0); D3D.F<DSet>(x, 9)(x, ps, IntPtr.Zero, 0); D3D.F<DCb>(x, 16)(x, 0, 1, new IntPtr[] { cb }); D3D.F<DTopo>(x, 24)(x, 4); D3D.F<DView2>(x, 44)(x, 1, new float[] { 0, 0, 1920, 1080, 0, 1 }); IntPtr[] rt = { rtv };
                    List<double> times = new List<double>(); double warm = Math.Min(2, seconds / 4); Stopwatch sw = Stopwatch.StartNew(); double last = 0, pump = 0, start = -1;
                    while (!Cancelled && sw.Elapsed.TotalSeconds < seconds + warm)
                    {
                        double now = sw.Elapsed.TotalSeconds; float t = (float)Math.Max(0, now - warm); g.Update(cb, new uint[] { BitConverter.ToUInt32(BitConverter.GetBytes(t), 0), 0, 0, 0 }); target(x, 1, rt, IntPtr.Zero); draw(x, 3, 0); if (Snapshot != null && now > warm + 0.5) { Save(g, tex, own); Snapshot = null; } hr = present(sc, 0, tear ? 0x200u : 0); if (hr < 0) D3D.Check(hr); if (Light) Thread.Sleep(15);
                        double end = sw.Elapsed.TotalSeconds; if (end > warm) { if (start < 0) start = end; else times.Add(end - last); } last = end;
                        if (end - pump > 0.05) { pump = end; System.Windows.Forms.Application.DoEvents(); if (progress != null) progress(Math.Min(100, 100 * end / (seconds + warm))); }
                    }
                    Frames = times.Count; if (times.Count > 10) { Fps = times.Count / times.Sum(); Low = FrameStats.Low(times); }
                }
                finally { ending = true; if (activate) System.Windows.Forms.Cursor.Show(); for (int i = own.Count - 1; i >= 0; i--) Marshal.Release(own[i]); f.Close(); }
            }
        }
    }
}
