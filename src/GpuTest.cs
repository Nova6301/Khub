using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Khub
{
    /// Minimal Direct3D 11 compute access through the COM method tables.
    internal class D3D : IDisposable
    {
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, uint flags, IntPtr levels, uint n, uint sdk, out IntPtr dev, out int level, out IntPtr ctx);
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1([MarshalAs(UnmanagedType.LPStruct)] Guid iid, out IntPtr f);
        [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, IntPtr len, IntPtr name, IntPtr defs, IntPtr inc, [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string target, uint f1, uint f2, out IntPtr code, out IntPtr err);
        [StructLayout(LayoutKind.Sequential)] struct BufDesc { public uint size, usage, bind, cpu, misc, stride; }
        [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr p; public uint row, depth; }
        delegate int DEnum(IntPtr t, uint i, out IntPtr a); delegate int DDesc(IntPtr t, IntPtr d); delegate IntPtr DPtr(IntPtr t); delegate int DReason(IntPtr t);
        delegate int DBuf(IntPtr t, ref BufDesc d, IntPtr init, out IntPtr b); delegate int DUav(IntPtr t, IntPtr res, IntPtr desc, out IntPtr v); delegate int DCs(IntPtr t, IntPtr code, IntPtr len, IntPtr link, out IntPtr s);
        delegate void DDispatch(IntPtr t, uint x, uint y, uint z); delegate void DCopy(IntPtr t, IntPtr dst, IntPtr src); delegate void DUpdate(IntPtr t, IntPtr dst, uint sub, IntPtr box, uint[] data, uint row, uint depth);
        delegate void DSetUav(IntPtr t, uint slot, uint n, IntPtr[] v, IntPtr counts); delegate void DSetCs(IntPtr t, IntPtr s, IntPtr inst, uint n); delegate void DSetCb(IntPtr t, uint slot, uint n, IntPtr[] b);
        delegate int DMap(IntPtr t, IntPtr res, uint sub, uint type, uint flags, out Mapped m); delegate void DUnmap(IntPtr t, IntPtr res, uint sub); delegate void DFlush(IntPtr t);
        public static T F<T>(IntPtr o, int slot) where T : class { return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), slot * 8), typeof(T)); }

        public IntPtr Factory; public IntPtr Device { get { return dev; } } public IntPtr Context { get { return ctx; } }
        public static bool AllowSoftware; // build servers only have the software renderer
        IntPtr dev, ctx; readonly List<IntPtr> owned = new List<IntPtr>(); public string Name; public long Vram;
        DDispatch dispatch; DCopy copy; DUpdate update; DSetUav setUav; DSetCs setCs; DSetCb setCb; DMap map; DUnmap unmap; DFlush flush;

        public D3D()
        {
            IntPtr fac, best = IntPtr.Zero; Check(CreateDXGIFactory1(new Guid("770aae78-f26f-4dba-a829-253c83d1b387"), out fac)); IntPtr d = Marshal.AllocHGlobal(312);
            try
            {
                IntPtr a; for (uint i = 0; F<DEnum>(fac, 12)(fac, i, out a) == 0; i++)
                {
                    F<DDesc>(a, 10)(a, d); long v = Marshal.ReadInt64(d, 272); bool soft = (Marshal.ReadInt32(d, 304) & 2) != 0 && !AllowSoftware;
                    if (!soft && (best == IntPtr.Zero || v > Vram)) { if (best != IntPtr.Zero) Marshal.Release(best); best = a; Vram = v; Name = Marshal.PtrToStringUni(d); } else Marshal.Release(a);
                }
            }
            finally { Marshal.FreeHGlobal(d); } Factory = Own(fac);
            if (best == IntPtr.Zero) throw new NotSupportedException(L.T("st_nogpu")); int lv;
            try { Check(D3D11CreateDevice(best, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, 7, out dev, out lv, out ctx)); } finally { Marshal.Release(best); }
            if (lv < 0xB000) throw new NotSupportedException(L.T("st_nogpu"));
            dispatch = F<DDispatch>(ctx, 41); copy = F<DCopy>(ctx, 47); update = F<DUpdate>(ctx, 48); setUav = F<DSetUav>(ctx, 68); setCs = F<DSetCs>(ctx, 69); setCb = F<DSetCb>(ctx, 71); map = F<DMap>(ctx, 14); unmap = F<DUnmap>(ctx, 15); flush = F<DFlush>(ctx, 111);
        }
        /// The desktop and Khub's own window go first on the graphics card, so that the values on screen keep moving
        public void Behind()
        {
            Guid id = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); IntPtr x; if (Marshal.QueryInterface(dev, ref id, out x) != 0) return; try { F<DPrio>(x, 10)(x, -7); } finally { Marshal.Release(x); }
        }
        delegate int DPrio(IntPtr t, int priority);
        public static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        IntPtr Own(IntPtr p) { owned.Add(p); return p; }
        IntPtr Buf(uint size, uint usage, uint bind, uint cpu, uint misc, uint stride) { BufDesc d = new BufDesc { size = size, usage = usage, bind = bind, cpu = cpu, misc = misc, stride = stride }; IntPtr b; Check(F<DBuf>(dev, 3)(dev, ref d, IntPtr.Zero, out b)); return Own(b); }
        public IntPtr Storage(uint size, uint stride) { return Buf(size, 0, 0x80, 0, 0x40, stride); }
        public IntPtr Readback(uint size) { return Buf(size, 3, 0, 0x20000, 0, 0); }
        public IntPtr Constants() { return Buf(16, 0, 4, 0, 0, 0); }
        public IntPtr View(IntPtr b) { IntPtr v; Check(F<DUav>(dev, 8)(dev, b, IntPtr.Zero, out v)); return Own(v); }
        public void Update(IntPtr cb, uint[] c) { update(ctx, cb, 0, IntPtr.Zero, c, 0, 0); }
        public void Compile(string src, string entry, string target, out IntPtr code, out IntPtr ptr, out IntPtr len)
        {
            byte[] s = Encoding.ASCII.GetBytes(src); IntPtr err; int hr = D3DCompile(s, new IntPtr(s.Length), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, entry, target, 1 << 15, 0, out code, out err);
            if (hr < 0) throw new InvalidOperationException(err == IntPtr.Zero ? "HLSL" : Marshal.PtrToStringAnsi(F<DPtr>(err, 3)(err))); ptr = F<DPtr>(code, 3)(code); len = F<DPtr>(code, 4)(code);
        }
        public IntPtr Shader(string src)
        {
            byte[] s = Encoding.ASCII.GetBytes(src); IntPtr code, err; int hr = D3DCompile(s, new IntPtr(s.Length), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, "main", "cs_5_0", 1 << 15, 0, out code, out err);
            if (hr < 0) { string m = err == IntPtr.Zero ? "HLSL" : Marshal.PtrToStringAnsi(F<DPtr>(err, 3)(err)); throw new InvalidOperationException(m); }
            IntPtr cs; try { Check(F<DCs>(dev, 18)(dev, F<DPtr>(code, 3)(code), F<DPtr>(code, 4)(code), IntPtr.Zero, out cs)); } finally { Marshal.Release(code); } return Own(cs);
        }
        public void Run(IntPtr shader, IntPtr cb, uint[] c, IntPtr[] views, uint x, uint y) { update(ctx, cb, 0, IntPtr.Zero, c, 0, 0); setCs(ctx, shader, IntPtr.Zero, 0); setCb(ctx, 0, 1, new IntPtr[] { cb }); setUav(ctx, 0, (uint)views.Length, views, IntPtr.Zero); dispatch(ctx, x, y, 1); }
        public void Copy(IntPtr dst, IntPtr src) { copy(ctx, dst, src); }
        public void Flush() { flush(ctx); }
        public void Read(IntPtr staging, int[] into) { Mapped m; Check(map(ctx, staging, 0, 1, 0, out m)); Marshal.Copy(m.p, into, 0, into.Length); unmap(ctx, staging, 0); }
        public IntPtr Map(IntPtr res, out int row) { Mapped m; Check(map(ctx, res, 0, 1, 0, out m)); row = (int)m.row; return m.p; }
        public void Unmap(IntPtr res) { unmap(ctx, res, 0); }
        public void Dispose() { for (int i = owned.Count - 1; i >= 0; i--) Marshal.Release(owned[i]); owned.Clear(); if (ctx != IntPtr.Zero) Marshal.Release(ctx); if (dev != IntPtr.Zero) Marshal.Release(dev); ctx = dev = IntPtr.Zero; }
    }

    /// Full compute load; every result is compared with the first one.
    internal class GpuStress : StressTest
    {
        public bool Light; // pauses between the batches
        const string Src = @"cbuffer C:register(b0){uint seed;uint iters;uint bad;uint pad;} RWStructuredBuffer<uint> o:register(u0);
[numthreads(256,1,1)] void main(uint3 id:SV_DispatchThreadID){ uint n=id.x; float4 v=float4(n&1023,(n>>10)&255,seed&255,7)*0.001+0.1; uint4 h=uint4(n,seed,n^seed,n*7+1);
[loop] for(uint i=0;i<iters;i++){ v=mad(v.yzwx,float4(0.97,0.93,0.99,0.95),sin(v)*0.31+0.05); v=sqrt(abs(v))+frac(v*1.7); h=h*1664525u+1013904223u; h^=h.yzwx>>13; }
o[n]=asuint(v.x)^asuint(v.y)^asuint(v.z)^asuint(v.w)^h.x^h.y; }";
        protected override void Run()
        {
            const int N = 262144; using (D3D g = new D3D())
            {
                g.Behind();
                IntPtr cs = g.Shader(Src), cb = g.Constants(), o = g.Storage(N * 4, 4), v = g.View(o); IntPtr[] back = { g.Readback(N * 4), g.Readback(N * 4), g.Readback(N * 4) }, views = { v }; int[] data = new int[N], reference = new int[N]; uint iters = 64; Stopwatch t = new Stopwatch();
                // Short batches keep the desktop responsive and avoid a driver timeout
                for (int k = 0; k < 14; k++) { t.Restart(); g.Run(cs, cb, new uint[] { 1, iters, 0, 0 }, views, N / 256, 1); g.Copy(back[0], o); g.Read(back[0], reference); double ms = t.Elapsed.TotalMilliseconds; if (ms > 9 || iters > 200000) break; iters = (uint)(iters * Math.Max(1.2, Math.Min(4, 11 / Math.Max(ms, 0.5)))); }
                g.Run(cs, cb, new uint[] { 1, iters, 0, 0 }, views, N / 256, 1); g.Copy(back[0], o); g.Read(back[0], reference); if (Inject) reference[5] ^= 1;
                long done = 0; Stopwatch all = Stopwatch.StartNew(); for (int i = 0; i < 3; i++) { g.Run(cs, cb, new uint[] { 1, iters, 0, 0 }, views, N / 256, 1); g.Copy(back[i], o); } g.Flush();
                for (int i = 0; !Stopping; i = (i + 1) % 3)
                {
                    g.Read(back[i], data); if (Light && done % 8 == 7) System.Threading.Thread.Sleep(90); long bad = 0; for (int k = 0; k < N; k++) if (data[k] != reference[k]) bad++; if (bad > 0) Error(bad, null);
                    g.Run(cs, cb, new uint[] { 1, iters, 0, 0 }, views, N / 256, 1); g.Copy(back[i], o); g.Flush(); done++;
                    if (done % 8 == 0) Info = string.Format(L.T("st_gpu_info"), g.Name, (done / all.Elapsed.TotalSeconds).ToString("0"));
                }
                foreach (IntPtr b in back) g.Read(b, data);
            }
        }
    }

    /// Writes patterns over free video memory and verifies them on the GPU.
    /// One bad spot in video memory
    public class VramFault { public long Offset; public uint Bits, Lanes; public string Code = "", Text = ""; }

    internal class VramTest : StressTest
    {
        public double Share = 0.8; public long MaxBytes = long.MaxValue; const uint Block = 256u << 20;
        const string Head = @"cbuffer C:register(b0){uint seed;uint bad;uint p1;uint p2;} RWStructuredBuffer<uint4> m:register(u0); RWStructuredBuffer<uint> e:register(u1);
uint4 pat(uint i){ uint x=(i*2654435761u)^seed; x^=x>>15; x*=2246822519u; x^=x>>13; return uint4(x,~x,x^0xAAAAAAAAu,i^seed); } [numthreads(256,1,1)] void main(uint3 id:SV_DispatchThreadID){ uint i=id.y*65536+id.x; ";
        protected override void Run()
        {
            using (D3D g = new D3D())
            {
                g.Behind(); double used = 0; foreach (string x in Names()) used = Math.Max(used, Used(x)); long want = Math.Min(MaxBytes, (long)((g.Vram - used) * Share)); int n = (int)(want / Block); if (n < 1) throw new OutOfMemoryException();
                IntPtr wr = g.Shader(Head + "uint4 v=pat(i); if(i==bad) v.x^=1u; m[i]=v; }"), ck = g.Shader(Head + "uint4 d=m[i]^pat(i); if(any(d!=0)){ InterlockedAdd(e[0],1u); InterlockedMax(e[1],p1*16777216u+i); InterlockedOr(e[2],d.x|d.y|d.z|d.w); InterlockedOr(e[3],(d.x!=0?1u:0u)|(d.y!=0?2u:0u)|(d.z!=0?4u:0u)|(d.w!=0?8u:0u)); } }"), cb = g.Constants(), err = g.Storage(16, 4), errV = g.View(err), back = g.Readback(16); List<IntPtr> v = new List<IntPtr>();
                for (int i = 0; i < n; i++) try { v.Add(g.View(g.Storage(Block, 16))); } catch (Exception) { if (i == 0) throw; break; }
                int[] e = new int[4]; long last = 0, done = 0; Stopwatch t = Stopwatch.StartNew();
                for (uint pass = 1; !Stopping; pass++)
                {
                    uint seed = pass * 0x6C8E9CF5u;
                    for (int s = 0; s < 2; s++) for (int i = 0; i < v.Count && !Stopping; i++)
                    {
                        g.Run(s == 0 ? wr : ck, cb, new uint[] { seed + (uint)i, Inject && i == 0 ? 4321u : 0xFFFFFFFF, (uint)i, 0 }, new IntPtr[] { v[i], errV }, 256, 256); g.Copy(back, err); g.Read(back, e);
                        long c = (uint)e[0]; if (c > last) { Bad = Describe((uint)e[1], (uint)e[2], (uint)e[3]); Error(c - last, Bad.Text); last = c; } done += Block; Progress = 50.0 * s + 50.0 * (i + 1) / v.Count;
                        Info = string.Format(L.T("st_vram_info"), Util.Size((long)v.Count * Block), Util.Size((long)(done / t.Elapsed.TotalSeconds)), pass - 1);
                    }
                }
            }
        }
        public VramFault Bad;
        /// Where the newest bad value sits and which bits were wrong, as a hex code like 0xD0
        internal static VramFault Describe(uint at, uint bits, uint lanes)
        {
            VramFault f = new VramFault { Offset = (long)(at >> 24) * Block + (long)(at & 0xFFFFFF) * 16, Bits = bits, Lanes = lanes };
            List<int> b = Enumerable.Range(0, 32).Where(k => (bits >> k & 1) != 0).ToList(); int bytePart = b.Count == 0 ? 0 : b[0] / 8;
            f.Code = "0x" + (bits >> (bytePart * 8) & 0xFF).ToString("X2"); f.Text = string.Format(L.T("vr_fault"), f.Code, string.Join(", ", b.Take(8)) + (b.Count > 8 ? "…" : ""), Util.Size(f.Offset)); return f;
        }
        static string[] Names() { try { return new PerformanceCounterCategory("GPU Adapter Memory").GetInstanceNames(); } catch { return new string[0]; } }
        static double Used(string i) { try { using (PerformanceCounter c = new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", i, true)) return c.NextValue(); } catch { return 1.5e9; } }
    }
}
