using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using System.Security.Cryptography;

public static class Nvml
{
    [StructLayout(LayoutKind.Sequential)]
    public struct NvmlFanSpeedInfo
    {
        public uint Version;
        public uint Fan;
        public uint Speed;
    }

    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlInit_v2();
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetNumFans(IntPtr device, out uint fans);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetFanSpeed_v2(IntPtr device, uint fan, out uint speed);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceSetFanSpeed_v2(IntPtr device, uint fan, uint speed);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceSetDefaultFanSpeed_v2(IntPtr device, uint fan);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetTemperature(IntPtr device, int sensor, out uint temp);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetMinMaxFanSpeed(IntPtr device, out uint min, out uint max);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetTargetFanSpeed(IntPtr device, uint fan, out uint speed);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetFanControlPolicy_v2(IntPtr device, uint fan, out uint policy);
    [DllImport("nvml.dll", CallingConvention = CallingConvention.StdCall)] public static extern int nvmlDeviceGetFanSpeedRPM(IntPtr device, ref NvmlFanSpeedInfo fanSpeed);
}

public static class Cuda
{
    [DllImport("nvcuda.dll")] public static extern int cuInit(uint flags);
    [DllImport("nvcuda.dll")] public static extern int cuDeviceGet(out int dev, int ordinal);
    [DllImport("nvcuda.dll")] public static extern int cuCtxCreate_v2(out IntPtr ctx, uint flags, int dev);
    [DllImport("nvcuda.dll")] public static extern int cuModuleLoadDataEx(out IntPtr mod, byte[] image, uint numOptions, IntPtr options, IntPtr values);
    [DllImport("nvcuda.dll", CharSet = CharSet.Ansi)] public static extern int cuModuleGetFunction(out IntPtr fn, IntPtr mod, string name);
    [DllImport("nvcuda.dll")] public static extern int cuMemAlloc_v2(out IntPtr dptr, UIntPtr size);
    [DllImport("nvcuda.dll")] public static extern int cuLaunchKernel(IntPtr fn, uint gx, uint gy, uint gz, uint bx, uint by, uint bz, uint shared, IntPtr stream, IntPtr kernelParams, IntPtr extra);
    [DllImport("nvcuda.dll")] public static extern int cuCtxSynchronize();
    [DllImport("nvcuda.dll")] public static extern int cuStreamCreate(out IntPtr stream, uint flags);
    [DllImport("nvcuda.dll")] public static extern int cuStreamSynchronize(IntPtr stream);
    [DllImport("nvcuda.dll")] public static extern int cuCtxDestroy_v2(IntPtr ctx);
}

public class Burner
{
    const string PtxText = @"
.version 7.0
.target sm_75
.address_size 64

.visible .entry burn(
    .param .u64 p0
)
{
    .reg .u64 %rd<6>;
    .reg .u32 %r<8>;
    .reg .f32 %f<17>;
    .reg .pred %p1;

    ld.param.u64 %rd0, [p0];
    mov.u32 %r1, %tid.x;
    mov.u32 %r2, %ctaid.x;
    shl.b32 %r3, %r2, 8;
    add.u32 %r3, %r3, %r1;

    mov.f32 %f9, 0f3F800001;
    mov.f32 %f10, 0f3DCCCCCD;

    mov.u32 %r4, 0;
L1:
    mul.lo.u32 %r5, %r4, 1048576;
    add.u32 %r5, %r5, %r3;
    shl.b32 %r5, %r5, 4;
    and.b32 %r5, %r5, 0x1FFFFFF0;
    cvt.u64.u32 %rd3, %r5;
    add.u64 %rd3, %rd0, %rd3;

    add.u32 %r6, %r5, 0x20000000;
    and.b32 %r6, %r6, 0x1FFFFFF0;
    cvt.u64.u32 %rd4, %r6;
    add.u64 %rd4, %rd0, %rd4;

    ld.global.v4.f32 {%f1, %f2, %f3, %f4}, [%rd3];
    ld.global.v4.f32 {%f5, %f6, %f7, %f8}, [%rd4];

    fma.rn.f32 %f1, %f1, %f9, %f10;
    fma.rn.f32 %f2, %f2, %f9, %f10;
    fma.rn.f32 %f3, %f3, %f9, %f10;
    fma.rn.f32 %f4, %f4, %f9, %f10;
    fma.rn.f32 %f5, %f5, %f9, %f10;
    fma.rn.f32 %f6, %f6, %f9, %f10;
    fma.rn.f32 %f7, %f7, %f9, %f10;
    fma.rn.f32 %f8, %f8, %f9, %f10;

    st.global.v4.f32 [%rd3], {%f1, %f2, %f3, %f4};
    st.global.v4.f32 [%rd4], {%f5, %f6, %f7, %f8};

    add.u32 %r4, %r4, 1;
    setp.lt.u32 %p1, %r4, 4000;
    @%p1 bra L1;

    ret;
}
";
    Thread thread;
    volatile bool running;
    public bool IsRunning { get { return running; } }
    public event Action<string> Message;

    public void Start()
    {
        if (running) return;
        running = true;
        thread = new Thread(Loop) { IsBackground = true, Name = "40hx-burn" };
        thread.Start();
    }

    public void Stop()
    {
        running = false;
        if (thread != null) thread.Join(5000);
    }

    void Emit(string s) { var h = Message; if (h != null) h(s); }

    void Loop()
    {
        IntPtr ctx = IntPtr.Zero, mod = IntPtr.Zero, fn = IntPtr.Zero, dptr = IntPtr.Zero;
        IntPtr argBox = IntPtr.Zero, kparams = IntPtr.Zero;
        try
        {
            Emit("CUDA 初始化...");
            if (Cuda.cuInit(0) != 0) { Emit("CUDA 初始化失败"); return; }
            int dev;
            Cuda.cuDeviceGet(out dev, 0);
            if (Cuda.cuCtxCreate_v2(out ctx, 0, dev) != 0) { Emit("创建 CUDA 上下文失败"); return; }
            var ptx = Encoding.ASCII.GetBytes(PtxText + "\0");
            if (Cuda.cuModuleLoadDataEx(out mod, ptx, 0, IntPtr.Zero, IntPtr.Zero) != 0) { Emit("PTX 内核加载失败"); return; }
            if (Cuda.cuModuleGetFunction(out fn, mod, "burn") != 0) { Emit("获取内核失败"); return; }
            if (Cuda.cuMemAlloc_v2(out dptr, (UIntPtr)(512 * 1024 * 1024)) != 0) { Emit("分配设备内存失败"); return; }
            argBox = Marshal.AllocHGlobal(8);
            Marshal.WriteInt64(argBox, dptr.ToInt64());
            kparams = Marshal.AllocHGlobal(IntPtr.Size);
            Marshal.WriteIntPtr(kparams, argBox);
            Emit("满载运行中（GPU 100% 负载）...");
            int n = 0;
            while (running)
            {
                int r = Cuda.cuLaunchKernel(fn, 4096, 1, 1, 256, 1, 1, 0, IntPtr.Zero, kparams, IntPtr.Zero);
                if (r != 0) { Emit("内核启动失败，错误码 " + r); break; }
                Cuda.cuCtxSynchronize();
                n++;
            }
            Emit("已执行 " + n + " 轮满载内核");
        }
        catch (Exception ex) { Emit("满载错误: " + ex.Message); }
        finally
        {
            if (argBox != IntPtr.Zero) Marshal.FreeHGlobal(argBox);
            if (kparams != IntPtr.Zero) Marshal.FreeHGlobal(kparams);
            if (ctx != IntPtr.Zero) Cuda.cuCtxDestroy_v2(ctx);
            running = false;
        }
    }
}

public class FanFloorKeeper
{
    volatile bool running;
    volatile bool fixedMode;
    volatile int floor = -1;
    Thread thread;
    ManualResetEvent stopEvent;
    public event Action<string> Message;

    void Emit(string s)
    {
        var h = Message;
        if (h != null) { try { h(s); } catch { } }
    }

    public bool IsRunning { get { return running; } }
    public bool IsFixed { get { return running && fixedMode; } }

    public void Start(int pct)
    {
        Start(pct, false);
    }

    public void Start(int pct, bool fixedSpeed)
    {
        if (pct < 0 || pct > 100) throw new Exception("风扇转速必须在 0-100 之间");
        floor = pct;
        fixedMode = fixedSpeed;
        if (running) return;
        running = true;
        stopEvent = new ManualResetEvent(false);
        thread = new Thread(Loop) { IsBackground = true, Name = "40hx-fan-floor" };
        thread.Start();
    }

    public void Stop()
    {
        running = false;
        var ev = stopEvent;
        if (ev != null) { try { ev.Set(); } catch { } }
        var t = thread;
        if (t != null && t.IsAlive) { try { t.Join(3000); } catch { } }
        thread = null;
        stopEvent = null;
        try { Core.FanAuto(); } catch { }
    }

    void Loop()
    {
        string last = null;
        while (running)
        {
            try
            {
                string state = fixedMode ? Core.FanLockStep(floor) : Core.FanFloorStep(floor);
                if (state != last) { Emit((fixedMode ? "风扇固定 " : "风扇下限 ") + floor + "%: " + state); last = state; }
            }
            catch (Exception ex)
            {
                string e = "风扇错误: " + ex.Message;
                if (e != last) { Emit(e); last = e; }
            }
            var ev = stopEvent;
            if (ev != null && ev.WaitOne(2000)) break;
        }
    }
}

public static class Core
{
    static readonly object NvmlLock = new object();

    public static bool IsAdmin()
    {
        try
        {
            var id = WindowsIdentity.GetCurrent();
            var p = new WindowsPrincipal(id);
            return p.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    public static IntPtr Device()
    {
        int r = Nvml.nvmlInit_v2();
        if (r != 0) throw new Exception("NVML 初始化失败，错误码 " + r);
        IntPtr h;
        r = Nvml.nvmlDeviceGetHandleByIndex_v2(0, out h);
        if (r != 0) throw new Exception("打开 GPU 失败，错误码 " + r);
        return h;
    }

    static string SmiEx(out int exitCode, params string[] args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"));
        psi.Arguments = string.Join(" ", args);
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        using (var p = Process.Start(psi))
        {
            string o = p.StandardOutput.ReadToEnd();
            string e = p.StandardError.ReadToEnd();
            p.WaitForExit();
            exitCode = p.ExitCode;
            return (o + e).Trim();
        }
    }

    public static string[] StatusFields()
    {
        int code;
        string raw = SmiEx(out code, "-i", "0",
            "--query-gpu=name,driver_version,power.limit,power.min_limit,power.max_limit,power.default_limit,power.draw,temperature.gpu,fan.speed,clocks.current.graphics,clocks.current.memory,memory.used,memory.total,utilization.gpu,clocks.max.graphics,clocks.max.memory",
            "--format=csv,noheader,nounits");
        if (code != 0) throw new Exception("nvidia-smi 查询失败: " + raw);
        return raw.Split(new[] { ',' }, StringSplitOptions.None).Select(x => x.Trim()).ToArray();
    }

    public static void SetPower(int watts)
    {
        int code;
        string outp = SmiEx(out code, "-i", "0", "-pl", watts.ToString());
        if (code != 0) throw new Exception("设置功耗墙失败: " + outp);
    }

    public static void LockGpuClock(int mhz)
    {
        int code;
        string outp = SmiEx(out code, "-i", "0", "-lgc", mhz + "," + mhz);
        if (code != 0) throw new Exception("锁定核心频率失败: " + outp);
    }

    public static int MaxGraphicsClock()
    {
        int code;
        string raw = SmiEx(out code, "-i", "0", "--query-gpu=clocks.max.graphics", "--format=csv,noheader,nounits");
        if (code != 0) throw new Exception("查询最大核心频率失败: " + raw);
        double v;
        if (!double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
            throw new Exception("无法解析最大核心频率: " + raw);
        return (int)Math.Round(v);
    }

    public static void SetGpuClockFloor(int minMhz, int maxMhz)
    {
        if (maxMhz < minMhz) throw new Exception("核心频率上限不能低于下限");
        int code;
        string outp = SmiEx(out code, "-i", "0", "-lgc", minMhz + "," + maxMhz);
        if (code != 0) throw new Exception("设置核心频率下限失败: " + outp);
    }

    public static void ResetGpuClock()
    {
        int code;
        string outp = SmiEx(out code, "-i", "0", "-rgc");
        if (code != 0) throw new Exception("恢复核心频率失败: " + outp);
    }

    public static void SetFan(int pct)
    {
        if (pct < 0 || pct > 100) throw new Exception("风扇转速必须在 0-100 之间");
        lock (NvmlLock)
        {
            IntPtr h = Device();
            uint n;
            int r = Nvml.nvmlDeviceGetNumFans(h, out n);
            if (r != 0) throw new Exception("读取风扇数量失败，错误码 " + r);
            for (uint i = 0; i < n; i++)
            {
                r = Nvml.nvmlDeviceSetFanSpeed_v2(h, i, (uint)pct);
                if (r != 0) throw new Exception("设置风扇失败，错误码 " + r);
            }
        }
    }

    public static void FanAuto()
    {
        lock (NvmlLock)
        {
            IntPtr h = Device();
            uint n;
            int r = Nvml.nvmlDeviceGetNumFans(h, out n);
            if (r != 0) throw new Exception("读取风扇数量失败，错误码 " + r);
            for (uint i = 0; i < n; i++)
            {
                r = Nvml.nvmlDeviceSetDefaultFanSpeed_v2(h, i);
                if (r != 0) throw new Exception("恢复自动失败，错误码 " + r);
            }
        }
    }

    public static void FanRange(out int min, out int max)
    {
        min = 0; max = 100;
        lock (NvmlLock)
        {
            try
            {
                IntPtr h = Device();
                uint a, b;
                if (Nvml.nvmlDeviceGetMinMaxFanSpeed(h, out a, out b) == 0)
                {
                    if (a <= 100 && b <= 100 && b >= a) { min = (int)a; max = (int)b; }
                }
            }
            catch { }
        }
    }

    public static string FanFloorStep(int floorPct)
    {
        if (floorPct < 0 || floorPct > 100) throw new Exception("风扇下限必须在 0-100 之间");
        lock (NvmlLock)
        {
            IntPtr h = Device();
            uint n;
            int r = Nvml.nvmlDeviceGetNumFans(h, out n);
            if (r != 0 || n == 0) return "读取风扇数量失败 " + r;
            for (uint i = 0; i < n; i++) Nvml.nvmlDeviceSetDefaultFanSpeed_v2(h, i);
            Thread.Sleep(300);
            uint target;
            int tr = Nvml.nvmlDeviceGetTargetFanSpeed(h, 0, out target);
            if (tr != 0) tr = Nvml.nvmlDeviceGetFanSpeed_v2(h, 0, out target);
            if (tr != 0) return "读取自动目标失败 " + tr;
            if (target < floorPct)
            {
                for (uint i = 0; i < n; i++)
                {
                    int sr = Nvml.nvmlDeviceSetFanSpeed_v2(h, i, (uint)floorPct);
                    if (sr != 0) return "设置失败 " + sr;
                }
                return "保持 " + floorPct + "%（自动目标 " + target + "%）";
            }
            return "自动 " + target + "%";
        }
    }

    public static string FanLockStep(int pct)
    {
        if (pct < 0 || pct > 100) throw new Exception("风扇转速必须在 0-100 之间");
        lock (NvmlLock)
        {
            IntPtr h = Device();
            uint n;
            int r = Nvml.nvmlDeviceGetNumFans(h, out n);
            if (r != 0 || n == 0) return "读取风扇数量失败 " + r;
            for (uint i = 0; i < n; i++)
            {
                int sr = Nvml.nvmlDeviceSetFanSpeed_v2(h, i, (uint)pct);
                if (sr != 0) return "设置失败 " + sr;
            }
            uint s;
            if (Nvml.nvmlDeviceGetFanSpeed_v2(h, 0, out s) == 0) return "固定 " + pct + "%（当前 " + s + "%）";
            return "固定 " + pct + "%";
        }
    }

    public static int FanSpeed()
    {
        lock (NvmlLock)
        {
            IntPtr h = Device();
            uint n;
            if (Nvml.nvmlDeviceGetNumFans(h, out n) != 0 || n == 0) return -1;
            uint s;
            if (Nvml.nvmlDeviceGetFanSpeed_v2(h, 0, out s) != 0) return -1;
            return (int)s;
        }
    }

    public static int FanRpm()
    {
        lock (NvmlLock)
        {
            try
            {
                IntPtr h = Device();
                uint n;
                if (Nvml.nvmlDeviceGetNumFans(h, out n) != 0 || n == 0) return -1;
                var info = new Nvml.NvmlFanSpeedInfo();
                info.Version = 0x0100000C;
                info.Fan = 0;
                int r = Nvml.nvmlDeviceGetFanSpeedRPM(h, ref info);
                if (r != 0) return -1;
                return (int)info.Speed;
            }
            catch { return -1; }
        }
    }

    public static int Temperature()
    {
        lock (NvmlLock)
        {
            IntPtr h = Device();
            uint t;
            if (Nvml.nvmlDeviceGetTemperature(h, 0, out t) != 0) return -1;
            return (int)t;
        }
    }

    const string DisplayClassRoot = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}";
    const int V19Len = 327168;
    const int V19Ps0Off = 0x2BB70;
    const int V19Ps3Off = 0x2BC33;
    const int V19SumOff = 0x4E1FF;
    const string V19OrigUser = "b295b4acd7bfca82d3da5f86e55f896d4733e609009b1d0aa371d856c5355aec";
    const string V19PatchedUser = "99d303d850c02b06044e66581c0b1a1829ded682d25b71fdce4df52629379ac0";
    const string V19OrigSbaoor = "dfe7ed94af32ba160c79ca43cbbfd66d9cb77dbb5741d1772b27299b0f838e84";
    const string V19PatchedSbaoor = "3f9435842bc75e8aaa243b75a7258d61c7b392f77d865c9c9bddd2842aa83a7a";
    static readonly byte[] V19Ps0Orig = new byte[] { 0x95, 0x01, 0x95, 0x41, 0x65, 0x00 };
    static readonly byte[] V19Ps3Orig = new byte[] { 0x89, 0x13, 0x89, 0x53, 0xE2, 0x04 };
    static readonly byte[] V19Fast = new byte[] { 0x59, 0x1B, 0x59, 0x5B, 0xD6, 0x06 };

    static string V19Hash(byte[] data)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }

    static bool V19BytesEqual(byte[] data, int off, byte[] want)
    {
        if (data == null || off + want.Length > data.Length) return false;
        for (int i = 0; i < want.Length; i++) if (data[off + i] != want[i]) return false;
        return true;
    }

    public static int V19Kind(byte[] data)
    {
        if (data == null || data.Length != V19Len) return 0;
        bool orig = V19BytesEqual(data, V19Ps0Off, V19Ps0Orig) && V19BytesEqual(data, V19Ps3Off, V19Ps3Orig);
        bool fast = V19BytesEqual(data, V19Ps0Off, V19Fast) && V19BytesEqual(data, V19Ps3Off, V19Fast);
        if (!orig && !fast) return 0;
        string h = V19Hash(data);
        if (orig && (h == V19OrigUser || h == V19OrigSbaoor)) return 1;
        if (fast && (h == V19PatchedUser || h == V19PatchedSbaoor)) return 2;
        return 0;
    }

    static void RecomputeV19Sum(byte[] data)
    {
        int s = 0;
        for (int i = 0x2BA00; i < V19SumOff; i++) s += data[i];
        data[V19SumOff] = (byte)((256 - (s & 0xFF)) & 0xFF);
        int check = 0;
        for (int i = 0x2BA00; i <= V19SumOff; i++) check += data[i];
        if ((check & 0xFF) != 0) throw new Exception("V19 ROM[3] 校验和复核失败");
    }

    static byte[] PatchV19Bytes(byte[] data)
    {
        int kind = V19Kind(data);
        if (kind == 2) return (byte[])data.Clone();
        if (kind != 1) throw new Exception("不是已知的原版 V19，拒绝应用显存恒频补丁");
        var b = (byte[])data.Clone();
        Array.Copy(V19Fast, 0, b, V19Ps0Off, V19Fast.Length);
        Array.Copy(V19Fast, 0, b, V19Ps3Off, V19Fast.Length);
        RecomputeV19Sum(b);
        string h = V19Hash(b);
        if (h != V19PatchedUser && h != V19PatchedSbaoor) throw new Exception("V19 补丁结果哈希异常: " + h);
        return b;
    }

    static byte[] UndoV19Bytes(byte[] data)
    {
        int kind = V19Kind(data);
        if (kind == 1) return (byte[])data.Clone();
        if (kind != 2) throw new Exception("当前 V19 不是已知的恒频补丁版，拒绝还原");
        var b = (byte[])data.Clone();
        Array.Copy(V19Ps0Orig, 0, b, V19Ps0Off, V19Ps0Orig.Length);
        Array.Copy(V19Ps3Orig, 0, b, V19Ps3Off, V19Ps3Orig.Length);
        RecomputeV19Sum(b);
        string h = V19Hash(b);
        if (h != V19OrigUser && h != V19OrigSbaoor) throw new Exception("V19 还原结果哈希异常: " + h);
        return b;
    }

    static string[] DisplayClassIndices()
    {
        try
        {
            using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var root = baseKey.OpenSubKey(DisplayClassRoot, false))
            {
                if (root == null) return new string[0];
                return root.GetSubKeyNames();
            }
        }
        catch { return new string[0]; }
    }

    static byte[] ReadVbios(string index)
    {
        try
        {
            using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (var k = baseKey.OpenSubKey(DisplayClassRoot + "\\" + index, false))
            {
                if (k == null) return null;
                return k.GetValue("vbios", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as byte[];
            }
        }
        catch { return null; }
    }

    static void WriteVbios(string index, byte[] data)
    {
        using (var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        using (var k = baseKey.OpenSubKey(DisplayClassRoot + "\\" + index, true))
        {
            if (k == null) throw new Exception("无法打开显示类键 " + index);
            k.SetValue("vbios", data, RegistryValueKind.Binary);
        }
    }

    public static string StripeStatus()
    {
        int present = 0, orig = 0, patched = 0, other = 0;
        foreach (string idx in DisplayClassIndices())
        {
            var data = ReadVbios(idx);
            if (data == null) continue;
            present++;
            int kind = V19Kind(data);
            if (kind == 1) orig++;
            else if (kind == 2) patched++;
            else other++;
        }
        if (patched > 0 && orig == 0 && other == 0) return "V19 显存恒频：已打补丁（重启驱动/冷启动后生效）";
        if (patched > 0) return "V19 显示键混合：已打补丁 " + patched + " / 原版 " + orig + " / 未知 " + other + "（请检查）";
        if (orig > 0 && other == 0) return "V19 原版：未打显存恒频补丁";
        if (orig > 0) return "V19 原版 + 未知显示键（原版 " + orig + " / 未知 " + other + "）";
        if (present == 0) return "未找到 V19 vbios（先启用官方显示配置）";
        return "vbios 不是已知 V19（哈希不匹配），不改";
    }

    public static string ApplyStripeFix()
    {
        bool changed;
        return ApplyStripeFix(out changed);
    }

    public static string ApplyStripeFix(out bool changed)
    {
        changed = false;
        if (!IsAdmin()) throw new Exception("需要管理员权限");
        int present = 0, written = 0, already = 0, other = 0;
        foreach (string idx in DisplayClassIndices())
        {
            var data = ReadVbios(idx);
            if (data == null) continue;
            present++;
            int kind = V19Kind(data);
            if (kind == 1)
            {
                var patchedData = PatchV19Bytes(data);
                WriteVbios(idx, patchedData);
                var back = ReadVbios(idx);
                if (V19Kind(back) != 2) throw new Exception("显示键 " + idx + " 写入后回读校验失败");
                written++;
                changed = true;
            }
            else if (kind == 2) already++;
            else other++;
        }
        if (present == 0) throw new Exception("未找到 V19 vbios，无法应用");
        if (written == 0 && already > 0) return "已是显存恒频修复版，无需重复写入" + (other > 0 ? "（另有 " + other + " 个未知 vbios 未改动）" : "");
        if (written == 0) throw new Exception("vbios 不是已知的 V19 版本，拒绝写入");
        return "已对 " + written + " 个显示键写入 V19 显存恒频补丁；需重启驱动/冷启动后生效" + (other > 0 ? "（另有 " + other + " 个未知 vbios 未改动）" : "");
    }

    public static string UndoStripeFix()
    {
        bool changed;
        return UndoStripeFix(out changed);
    }

    public static string UndoStripeFix(out bool changed)
    {
        changed = false;
        if (!IsAdmin()) throw new Exception("需要管理员权限");
        int present = 0, restored = 0, other = 0;
        foreach (string idx in DisplayClassIndices())
        {
            var data = ReadVbios(idx);
            if (data == null) continue;
            present++;
            int kind = V19Kind(data);
            if (kind == 2)
            {
                var origData = UndoV19Bytes(data);
                WriteVbios(idx, origData);
                var back = ReadVbios(idx);
                if (V19Kind(back) != 1) throw new Exception("显示键 " + idx + " 还原后回读校验失败");
                restored++;
                changed = true;
            }
            else if (kind != 1) other++;
        }
        if (present == 0) throw new Exception("未找到 V19 vbios，无法撤销");
        if (restored == 0) return "当前没有需要撤销的显存恒频补丁";
        return "已还原 " + restored + " 个显示键的 V19 原版；需重启驱动/冷启动后生效";
    }

    public static void V19FileSelfTest(string path)
    {
        var sb = new StringBuilder();
        try
        {
            byte[] d = File.ReadAllBytes(path);
            sb.AppendLine("len=" + d.Length);
            sb.AppendLine("sha=" + V19Hash(d));
            sb.AppendLine("kind=" + V19Kind(d));
            byte[] p = PatchV19Bytes(d);
            sb.AppendLine("patched_sha=" + V19Hash(p));
            byte[] u = UndoV19Bytes(p);
            sb.AppendLine("undo_sha=" + V19Hash(u));
            sb.AppendLine("roundtrip=" + (V19Hash(u) == V19Hash(d)));
            File.WriteAllBytes(path + ".patched.bin", p);
        }
        catch (Exception ex) { sb.AppendLine("ERROR: " + ex.Message); }
        File.WriteAllText(path + ".test.txt", sb.ToString(), Encoding.UTF8);
    }

    public static void FanFloorSelfTest(int pct, string path)
    {
        var sb = new StringBuilder();
        var events = new StringBuilder();
        try
        {
            sb.AppendLine("fan_before=" + FanSpeed());
            var keeper = new FanFloorKeeper();
            keeper.Message += (m) => { lock (events) events.AppendLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + m); };
            keeper.Start(pct);
            for (int i = 0; i < 8; i++)
            {
                Thread.Sleep(1000);
                sb.AppendLine("sec" + (i + 1) + " fan=" + FanSpeed());
            }
            keeper.Stop();
            Thread.Sleep(1000);
            sb.AppendLine("fan_after=" + FanSpeed());
        }
        catch (Exception ex) { sb.AppendLine("ERROR: " + ex.Message); }
        sb.AppendLine("events:");
        sb.AppendLine(events.ToString());
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }


    public static void SelfTest(string path)
    {
        var sb = new StringBuilder();
        int origPl = -1;
        try
        {
            sb.AppendLine("admin=" + IsAdmin());
            sb.AppendLine("temp=" + Temperature());
            int code;
            string before = SmiEx(out code, "-i", "0", "--query-gpu=power.limit", "--format=csv,noheader,nounits");
            sb.AppendLine("pl_before=" + before);
            double plv;
            if (double.TryParse(before, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out plv))
                origPl = (int)Math.Round(plv);
            SetPower(128);
            string after = SmiEx(out code, "-i", "0", "--query-gpu=power.limit", "--format=csv,noheader,nounits");
            sb.AppendLine("pl_after_128=" + after);
            SetFan(60);
            Thread.Sleep(1200);
            sb.AppendLine("fan_after_60=" + FanSpeed());
            FanAuto();
            Thread.Sleep(1200);
            sb.AppendLine("fan_auto=" + FanSpeed());
            SetPower(130);
            SetFan(65);
            Thread.Sleep(1200);
            sb.AppendLine("before_restore=" + Temperature() + "C " + FanSpeed() + "%");
        }
        catch (Exception ex)
        {
            sb.AppendLine("ERROR: " + ex.Message);
        }
        finally
        {
            try { FanAuto(); } catch (Exception ex) { sb.AppendLine("restore_fan_error=" + ex.Message); }
            if (origPl > 0)
            {
                try { SetPower(origPl); sb.AppendLine("pl_restored=" + origPl); }
                catch (Exception ex) { sb.AppendLine("restore_pl_error=" + ex.Message); }
            }
            try
            {
                Thread.Sleep(800);
                sb.AppendLine("final=" + Temperature() + "C " + FanSpeed() + "%");
            }
            catch { }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }
    }
}

public class PanelConfig
{
    public bool Keep;
    public int PowerLimit = -1;
    public int CoreValue = 900;
    public bool CoreEnabled;
    public bool CoreFixed;
    public int FanFloor = -1;
    public bool FanFixed;
    public bool PcieGen2Only;

    public static string FilePath
    {
        get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "40hx-panel.ini"); }
    }

    public static PanelConfig Load()
    {
        var c = new PanelConfig();
        try
        {
            if (!File.Exists(FilePath)) return c;
            foreach (string raw in File.ReadAllLines(FilePath))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                int n;
                bool b;
                switch (k)
                {
                    case "keep": c.Keep = v == "1" || (bool.TryParse(v, out b) && b); break;
                    case "power": if (int.TryParse(v, out n)) c.PowerLimit = n; break;
                    case "core": if (int.TryParse(v, out n)) c.CoreValue = n; break;
                    case "coreEnabled": c.CoreEnabled = v == "1" || (bool.TryParse(v, out b) && b); break;
                    case "coreFixed": c.CoreFixed = v == "1" || (bool.TryParse(v, out b) && b); break;
                    case "fanFloor": if (int.TryParse(v, out n)) c.FanFloor = n; break;
                    case "fanFixed": c.FanFixed = v == "1" || (bool.TryParse(v, out b) && b); break;
                    case "pcieGen2Only": c.PcieGen2Only = v == "1" || (bool.TryParse(v, out b) && b); break;
                }
            }
        }
        catch { }
        return c;
    }

    public void Save()
    {
        var lines = new[]
        {
            "keep=" + (Keep ? "1" : "0"),
            "power=" + PowerLimit,
            "core=" + CoreValue,
            "coreEnabled=" + (CoreEnabled ? "1" : "0"),
            "coreFixed=" + (CoreFixed ? "1" : "0"),
            "fanFloor=" + FanFloor,
            "fanFixed=" + (FanFixed ? "1" : "0"),
            "pcieGen2Only=" + (PcieGen2Only ? "1" : "0")
        };
        File.WriteAllLines(FilePath, lines, Encoding.UTF8);
    }
}

public static class KeepTask
{
    public const string TaskName = "40HX Control Panel Keep";

    static string Run(string args)
    {
        int exitCode;
        return Run(args, out exitCode);
    }

    static string Run(string args, out int exitCode)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"));
        psi.Arguments = args;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        using (var p = Process.Start(psi))
        {
            string o = p.StandardOutput.ReadToEnd();
            string e = p.StandardError.ReadToEnd();
            p.WaitForExit();
            exitCode = p.ExitCode;
            return (o + e).Trim();
        }
    }

    public static bool Exists()
    {
        try
        {
            string o = Run("/Query /TN \"" + TaskName + "\"");
            return o.IndexOf("40HX Control Panel Keep", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch { return false; }
    }

    public static void Create(string exePath, bool resident)
    {
        string user = System.Security.SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string exe = System.Security.SecurityElement.Escape(exePath);
        string dir = System.Security.SecurityElement.Escape(Path.GetDirectoryName(exePath));
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
            "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
            "  <RegistrationInfo><Description>40HX Control Panel keep settings</Description></RegistrationInfo>\r\n" +
            "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId></LogonTrigger></Triggers>\r\n" +
            "  <Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
            "  <Settings>\r\n" +
            "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
            "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
            "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
            "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
            "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
            "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
            "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
            "    <Enabled>true</Enabled>\r\n" +
            "    <Hidden>false</Hidden>\r\n" +
            "    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n" +
            "    <WakeToRun>false</WakeToRun>\r\n" +
            "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
            "    <Priority>7</Priority>\r\n" +
            "  </Settings>\r\n" +
            "  <Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><Arguments>" + (resident ? "--background" : "--apply-saved") + "</Arguments><WorkingDirectory>" + dir + "</WorkingDirectory></Exec></Actions>\r\n" +
            "</Task>";
        string tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, xml, new UnicodeEncoding(false, true));
            int code;
            string outp = Run("/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F", out code);
            if (code != 0 || !Exists()) throw new Exception("创建登录任务失败: " + outp);
            string check = Run("/Query /TN \"" + TaskName + "\" /XML", out code);
            string expectedArg = resident ? "--background" : "--apply-saved";
            if (code != 0 ||
                check.IndexOf("<Arguments>" + expectedArg + "</Arguments>", StringComparison.Ordinal) < 0 ||
                check.IndexOf("<Command>" + exe + "</Command>", StringComparison.Ordinal) < 0 ||
                check.IndexOf("<WorkingDirectory>" + dir + "</WorkingDirectory>", StringComparison.Ordinal) < 0)
                throw new Exception("登录任务写入后回读校验失败（动作/路径不匹配）");
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }

    public static void Delete()
    {
        Run("/Delete /TN \"" + TaskName + "\" /F");
    }
}

public static class DisplayDiag
{
    public const string Notes =
        "· 看表顺序：解锁/输出/连接 → 协议/显示器/EDID → 分辨率/刷新率/像素时钟/色彩/扫描 → DP 链路/AUX/握手。EDID=显示器身份信息；SCDC=HDMI 加扰；DPCD=DP 链路训练；AUX=DP 辅助通道。\r\n" +
        "· J5 物理是 DVI 座，但解锁后实际输出 HDMI 信号；纯 DVI 显示器请用 HDMI 转接，或改接 J1（DP，主动转换）。\r\n" +
        "· “握手”行显示 SCDC 或 DPCD 状态；AUX 辅助通道行显示正常/超时/失败/不可用；异常时握手行会显示“未接 DP/接口不可用/AUX超时或失败/训练未完成”；EDID 行才显示“未读”；Windows 是否识别见“连接”行。\r\n" +
        "· “连接”行以 Windows 识别/活动输出为准；底部“原始位”的 allOut（全部输出位）/conn（连接位）/active（活动输出位）仅作参考，HDMI 正常出图时 conn 也可能为 0。\r\n" +
        "· 纯色/无图：先看“输出”和“扫描”行；若“扫描”正常，说明显卡在输出，重点查线材、转接头、输入源和“色彩”。";

    [StructLayout(LayoutKind.Sequential)]
    struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Rational
    {
        public uint Numerator;
        public uint Denominator;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PathSourceInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PathTargetInfo
    {
        public Luid AdapterId;
        public uint Id;
        public uint ModeInfoIdx;
        public uint OutputTechnology;
        public uint Rotation;
        public uint Scaling;
        public Rational RefreshRate;
        public uint ScanLineOrdering;
        public int TargetAvailable;
        public uint StatusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PathInfo
    {
        public PathSourceInfo SourceInfo;
        public PathTargetInfo TargetInfo;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct ModeInfo
    {
        public uint InfoType;
        public uint Id;
        public Luid AdapterId;
        public uint U0, U1, U2, U3, U4, U5, U6, U7, U8, U9, U10, U11;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DeviceInfoHeader
    {
        public uint Type;
        public uint Size;
        public Luid AdapterId;
        public uint Id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct TargetDeviceName
    {
        public DeviceInfoHeader Header;
        public uint Flags;
        public uint OutputTechnology;
        public ushort EdidManufactureId;
        public ushort EdidProductCodeId;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string MonitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string MonitorDevicePath;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct AdvancedColorInfo
    {
        public DeviceInfoHeader Header;
        public uint Value;
        public uint ColorEncoding;
        public uint BitsPerColorComponent;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct NvI2cInfo
    {
        public uint Version;
        public uint DisplayMask;
        public byte IsDdcPort;
        public byte I2cDevAddress;
        public IntPtr I2cRegAddress;
        public uint RegAddrSize;
        public IntPtr Data;
        public uint CbSize;
        public uint I2cSpeed;
        public uint I2cSpeedKhz;
        public byte PortId;
        public uint IsPortIdSet;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NvGpuDisplayIds
    {
        public uint Version;
        public uint ConnectorType;
        public uint DisplayId;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct OpenAdapter
    {
        public Luid AdapterLuid;
        public uint Adapter;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct GetScanLine
    {
        public uint Adapter;
        public uint VidPnSourceId;
        public uint InVerticalBlank;
        public uint ScanLine;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct CloseAdapter
    {
        public uint Adapter;
    }

    [DllImport("user32.dll")]
    static extern int GetDisplayConfigBufferSizes(uint flags, out uint pathCount, out uint modeCount);

    [DllImport("user32.dll")]
    static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [In, Out] PathInfo[] paths,
        ref uint modeCount, [In, Out] ModeInfo[] modes, IntPtr currentTopologyId);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    static extern int DisplayConfigGetDeviceInfoName(ref TargetDeviceName info);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    static extern int DisplayConfigGetDeviceInfoColor(ref AdvancedColorInfo info);

    [DllImport("gdi32.dll")]
    static extern int D3DKMTOpenAdapterFromLuid(ref OpenAdapter adapter);

    [DllImport("gdi32.dll")]
    static extern int D3DKMTGetScanLine(ref GetScanLine scanLine);

    [DllImport("gdi32.dll")]
    static extern int D3DKMTCloseAdapter(ref CloseAdapter adapter);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    static extern IntPtr LoadLibrary(string fileName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    static extern IntPtr GetProcAddress(IntPtr module, string procName);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate IntPtr QueryInterfaceFn(uint id);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvInitFn();

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvEnumPhysicalGpusFn(IntPtr gpuHandles, out uint count);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvGetOutputsFn(IntPtr gpu, out uint mask);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvGetLogicalGpuFn(IntPtr physical, out IntPtr logical);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvGetLogicalGpuInfoFn(IntPtr logical, IntPtr data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvEnumDisplayHandleFn(uint index, out IntPtr handle);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvGetAssociatedOutputIdFn(IntPtr handle, out uint outputId);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvGetDisplayPortInfoFn(IntPtr display, uint outputId, IntPtr info);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvI2cReadFn(IntPtr gpu, ref NvI2cInfo info);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvGetDisplayIdsFn(IntPtr gpu, IntPtr displayIds, ref uint count, uint flags);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvDpAuxChannelControlFn(uint displayId, IntPtr request, uint requestSize);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvGetPcieInfoFn(IntPtr gpu, IntPtr data);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvSetPcieSpeedFn(IntPtr gpu, uint speed);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int NvSetPstateClientLimitsFn(IntPtr gpu, uint client, uint limit);

    internal static class Nv
    {
        static readonly object Gate = new object();
        static bool loaded;
        static string loadError = "";
        static NvInitFn init;
        static NvEnumPhysicalGpusFn enumPhysical;
        static NvGetOutputsFn getAll;
        static NvGetOutputsFn getConnected;
        static NvGetOutputsFn getActive;
        static NvGetLogicalGpuFn getLogical;
        static NvGetLogicalGpuInfoFn getLogicalInfo;
        static NvEnumDisplayHandleFn enumDisplay;
        static NvGetAssociatedOutputIdFn getAssociatedOutput;
        static NvGetDisplayPortInfoFn getDpInfo;
        static NvI2cReadFn i2cRead;
        static NvGetDisplayIdsFn getDisplayIds;
        static NvDpAuxChannelControlFn dpAuxControl;
        static NvGetPcieInfoFn getPcieInfo;
        static NvSetPcieSpeedFn setPcieSpeed;
        static NvSetPstateClientLimitsFn setPstateClientLimits;

        static Delegate Resolve(QueryInterfaceFn qi, uint id, Type type)
        {
            IntPtr ptr = qi(id);
            if (ptr == IntPtr.Zero) return null;
            return Marshal.GetDelegateForFunctionPointer(ptr, type);
        }

        public static bool Ensure(out string error)
        {
            lock (Gate)
            {
                if (!loaded)
                {
                    string dll = IntPtr.Size == 8 ? "nvapi64.dll" : "nvapi.dll";
                    IntPtr module = LoadLibrary(dll);
                    if (module == IntPtr.Zero)
                    {
                        loadError = "无法加载 " + dll;
                        error = loadError;
                        return false;
                    }
                    IntPtr qiPtr = GetProcAddress(module, "nvapi_QueryInterface");
                    if (qiPtr == IntPtr.Zero)
                    {
                        loadError = "找不到 nvapi_QueryInterface";
                        error = loadError;
                        return false;
                    }
                    QueryInterfaceFn qi = (QueryInterfaceFn)Marshal.GetDelegateForFunctionPointer(qiPtr, typeof(QueryInterfaceFn));
                    init = (NvInitFn)Resolve(qi, 0x0150E828, typeof(NvInitFn));
                    enumPhysical = (NvEnumPhysicalGpusFn)Resolve(qi, 0xE5AC921F, typeof(NvEnumPhysicalGpusFn));
                    getAll = (NvGetOutputsFn)Resolve(qi, 0x7D554F8E, typeof(NvGetOutputsFn));
                    getConnected = (NvGetOutputsFn)Resolve(qi, 0x1730BFC9, typeof(NvGetOutputsFn));
                    getActive = (NvGetOutputsFn)Resolve(qi, 0xE3E89B6F, typeof(NvGetOutputsFn));
                    getLogical = (NvGetLogicalGpuFn)Resolve(qi, 0xADD604D1, typeof(NvGetLogicalGpuFn));
                    getLogicalInfo = (NvGetLogicalGpuInfoFn)Resolve(qi, 0x842B066E, typeof(NvGetLogicalGpuInfoFn));
                    enumDisplay = (NvEnumDisplayHandleFn)Resolve(qi, 0x9ABDD40D, typeof(NvEnumDisplayHandleFn));
                    getAssociatedOutput = (NvGetAssociatedOutputIdFn)Resolve(qi, 0xD995937E, typeof(NvGetAssociatedOutputIdFn));
                    getDpInfo = (NvGetDisplayPortInfoFn)Resolve(qi, 0xC64FF367, typeof(NvGetDisplayPortInfoFn));
                    i2cRead = (NvI2cReadFn)Resolve(qi, 0x2FDE12C5, typeof(NvI2cReadFn));
                    getDisplayIds = (NvGetDisplayIdsFn)Resolve(qi, 0x0078DBA2, typeof(NvGetDisplayIdsFn));
                    dpAuxControl = (NvDpAuxChannelControlFn)Resolve(qi, 0x8EB56969, typeof(NvDpAuxChannelControlFn));
                    getPcieInfo = (NvGetPcieInfoFn)Resolve(qi, 0xE3795199, typeof(NvGetPcieInfoFn));
                    setPcieSpeed = (NvSetPcieSpeedFn)Resolve(qi, 0x3BD32008, typeof(NvSetPcieSpeedFn));
                    setPstateClientLimits = (NvSetPstateClientLimitsFn)Resolve(qi, 0xFDFC7D49, typeof(NvSetPstateClientLimitsFn));
                    if (init == null || enumPhysical == null || getAll == null || getConnected == null || getActive == null)
                    {
                        loadError = "当前驱动缺少必要的显卡接口";
                        error = loadError;
                        return false;
                    }
                    loaded = true;
                    loadError = "";
                }
                error = loadError;
                return loaded;
            }
        }

        public static int Init()
        {
            return init == null ? -1 : init();
        }

        public static int EnumPhysical(IntPtr gpuHandles, out uint count)
        {
            count = 0;
            return enumPhysical == null ? -1 : enumPhysical(gpuHandles, out count);
        }

        public static int GetAll(IntPtr gpu, out uint mask)
        {
            mask = 0;
            return getAll == null ? -1 : getAll(gpu, out mask);
        }

        public static int GetConnected(IntPtr gpu, out uint mask)
        {
            mask = 0;
            return getConnected == null ? -1 : getConnected(gpu, out mask);
        }

        public static int GetActive(IntPtr gpu, out uint mask)
        {
            mask = 0;
            return getActive == null ? -1 : getActive(gpu, out mask);
        }

        public static bool HasLuid
        {
            get { return getLogical != null && getLogicalInfo != null; }
        }

        public static int GetLogical(IntPtr physical, out IntPtr logical)
        {
            logical = IntPtr.Zero;
            return getLogical == null ? -1 : getLogical(physical, out logical);
        }

        public static int GetLogicalInfo(IntPtr logical, IntPtr data)
        {
            return getLogicalInfo == null ? -1 : getLogicalInfo(logical, data);
        }

        public static bool HasDisplayHandles
        {
            get { return enumDisplay != null && getAssociatedOutput != null; }
        }

        public static int EnumDisplay(uint index, out IntPtr handle)
        {
            handle = IntPtr.Zero;
            return enumDisplay == null ? -1 : enumDisplay(index, out handle);
        }

        public static int GetAssociatedOutput(IntPtr handle, out uint outputId)
        {
            outputId = 0;
            return getAssociatedOutput == null ? -1 : getAssociatedOutput(handle, out outputId);
        }

        public static bool HasDpInfo
        {
            get { return getDpInfo != null; }
        }

        public static int GetDpInfo(IntPtr display, uint outputId, IntPtr info)
        {
            return getDpInfo == null ? -1 : getDpInfo(display, outputId, info);
        }

        public static bool HasI2c
        {
            get { return i2cRead != null; }
        }

        public static int I2cRead(IntPtr gpu, ref NvI2cInfo info)
        {
            return i2cRead == null ? -1 : i2cRead(gpu, ref info);
        }

        public static bool HasDpAux
        {
            get { return getDisplayIds != null && dpAuxControl != null; }
        }

        public static int GetConnectedDisplayIds(IntPtr gpu, IntPtr displayIds, ref uint count, uint flags)
        {
            return getDisplayIds == null ? -1 : getDisplayIds(gpu, displayIds, ref count, flags);
        }

        public static int DpAuxChannelControl(uint displayId, IntPtr request, uint requestSize)
        {
            return dpAuxControl == null ? -1 : dpAuxControl(displayId, request, requestSize);
        }

        public static bool HasPcieControl
        {
            get { return getPcieInfo != null && setPcieSpeed != null && setPstateClientLimits != null; }
        }

        public static int GetPcieInfo(IntPtr gpu, IntPtr data)
        {
            return getPcieInfo == null ? -1 : getPcieInfo(gpu, data);
        }

        public static int SetPcieSpeed(IntPtr gpu, uint speed)
        {
            return setPcieSpeed == null ? -1 : setPcieSpeed(gpu, speed);
        }

        public static int SetPstateClientLimits(IntPtr gpu, uint client, uint limit)
        {
            return setPstateClientLimits == null ? -1 : setPstateClientLimits(gpu, client, limit);
        }
    }

    sealed class PathView
    {
        public string Monitor = "";
        public string Protocol = "";
        public string Color = "";
        public string ScanText = "";
        public bool ScanOk;
        public bool ScanKnown;
        public bool HasMode;
        public bool EdidValid;
        public uint Tech;
        public int Width;
        public int Height;
        public double RefreshHz;
        public double PixelClockMHz;
        public Luid AdapterId;
    }

    public sealed class Snapshot
    {
        public bool NvOk;
        public string NvError = "";
        public bool J1Unlocked, J5Unlocked, J1Active, J5Active, J1Connected, J5Connected;
        public string J1Status = "", J5Status = "";
        public string J1Detail = "", J5Detail = "";
        public string J1ConnText = "", J5ConnText = "";
        public string J1Protocol = "—", J5Protocol = "—";
        public string J1Monitor = "—", J5Monitor = "—";
        public string J1Edid = "—", J5Edid = "—";
        public string J1DpLink = "—", J5DpLink = "—";
        public string J1Aux = "—", J5Aux = "—";
        public string J1Handshake = "—", J5Handshake = "—";
        public string J1PathResolution = "—", J5PathResolution = "—";
        public string J1PathRefresh = "—", J5PathRefresh = "—";
        public string J1PathPixelClock = "—", J5PathPixelClock = "—";
        public string J1PathColor = "—", J5PathColor = "—";
        public string J1PathScan = "—", J5PathScan = "—";
        public string RawLine = "";
        public string PathsText = "";
        public string Verdict = "";
        public string ReportText = "";
        public string ScdcRaw = "";
        public string DpRaw = "";
        public string DpcdRaw = "";
        public int Severity;
    }

    static string Hex(uint v)
    {
        return "0x" + v.ToString("x");
    }

    static string HexBytes(byte[] data)
    {
        if (data == null) return "";
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < data.Length; i++)
        {
            if (i > 0) b.Append(' ');
            b.Append(data[i].ToString("x2"));
        }
        return b.ToString();
    }

    static string YesNo(bool v)
    {
        return v ? "是" : "否";
    }

    static bool SameLuid(Luid a, Luid b)
    {
        return a.LowPart == b.LowPart && a.HighPart == b.HighPart;
    }

    static string Inv(double v, string format)
    {
        return v.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
    }

    static string TechName(uint tech)
    {
        switch (tech)
        {
            case 0: return "VGA";
            case 1: return "S-Video";
            case 2: return "Composite";
            case 3: return "Component";
            case 4: return "DVI";
            case 5: return "HDMI";
            case 6: return "LVDS";
            case 8: return "D_JPN";
            case 9: return "SDI";
            case 10: return "DisplayPort";
            case 11: return "DisplayPort(内嵌)";
            case 12: return "UDI";
            case 14: return "SDTV";
            case 15: return "Miracast";
            case 16: return "Indirect Wired";
            case 0x80000000: return "Internal";
            default: return "Unknown(" + tech + ")";
        }
    }

    static bool IsDpTech(uint tech)
    {
        return tech == 10 || tech == 11;
    }

    static string ColorEncodingName(uint value)
    {
        switch (value)
        {
            case 0: return "RGB";
            case 1: return "YCbCr 4:4:4";
            case 2: return "YCbCr 4:2:2";
            case 3: return "YCbCr 4:2:0";
            default: return "色彩格式 " + value;
        }
    }

    static string LinkRateName(int value)
    {
        switch (value)
        {
            case 6: return "1.62 Gbps";
            case 10: return "2.70 Gbps";
            case 20: return "5.40 Gbps";
            case 30: return "8.10 Gbps";
            default: return value + "(" + value.ToString("x") + ")";
        }
    }

    static string DpColorFormatName(uint value)
    {
        switch (value)
        {
            case 0: return "RGB";
            case 1: return "YCbCr 4:2:2";
            case 2: return "YCbCr 4:4:4";
            case 3: return "YCbCr 4:2:0";
            default: return "色彩格式 " + value;
        }
    }

    static string DpBpcText(int value)
    {
        switch (value)
        {
            case 1: return "6bit";
            case 2: return "8bit";
            case 3: return "10bit";
            case 4: return "12bit";
            case 5: return "16bit";
            default: return "bpc=" + value;
        }
    }

    static int QueryPaths(uint flags, out PathInfo[] paths, out ModeInfo[] modes)
    {
        paths = null;
        modes = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            uint pathCount = 0;
            uint modeCount = 0;
            int rc = GetDisplayConfigBufferSizes(flags, out pathCount, out modeCount);
            if (rc != 0) return rc;
            PathInfo[] p = new PathInfo[Math.Max((int)pathCount, 1)];
            ModeInfo[] m = new ModeInfo[Math.Max((int)modeCount, 1)];
            rc = QueryDisplayConfig(flags, ref pathCount, p, ref modeCount, m, IntPtr.Zero);
            if (rc == 0)
            {
                paths = new PathInfo[(int)pathCount];
                modes = new ModeInfo[(int)modeCount];
                if (pathCount > 0) Array.Copy(p, paths, (int)pathCount);
                if (modeCount > 0) Array.Copy(m, modes, (int)modeCount);
                return 0;
            }
            if (rc != 122) return rc;
        }
        return 122;
    }

    static void ReadScanLine(PathInfo p, PathView v)
    {
        OpenAdapter oa = new OpenAdapter();
        oa.AdapterLuid = p.SourceInfo.AdapterId;
        int rc = D3DKMTOpenAdapterFromLuid(ref oa);
        if (rc != 0)
        {
            v.ScanText = "读取失败";
            v.ScanKnown = false;
            v.ScanOk = false;
            return;
        }
        try
        {
            HashSet<uint> lines = new HashSet<uint>();
            bool vblank = false;
            bool any = false;
            for (int i = 0; i < 8; i++)
            {
                GetScanLine gs = new GetScanLine();
                gs.Adapter = oa.Adapter;
                gs.VidPnSourceId = p.SourceInfo.Id;
                int r = D3DKMTGetScanLine(ref gs);
                if (r == 0)
                {
                    any = true;
                    if (gs.InVerticalBlank != 0) vblank = true;
                    else lines.Add(gs.ScanLine);
                }
                if (i < 7) Thread.Sleep(10);
            }
            if (!any)
            {
                v.ScanText = "读取失败";
                v.ScanKnown = false;
                v.ScanOk = false;
            }
            else if (vblank || lines.Count >= 2)
            {
                v.ScanText = "正常";
                v.ScanKnown = true;
                v.ScanOk = true;
            }
            else
            {
                v.ScanText = "未变化";
                v.ScanKnown = true;
                v.ScanOk = false;
            }
        }
        finally
        {
            CloseAdapter ca = new CloseAdapter();
            ca.Adapter = oa.Adapter;
            D3DKMTCloseAdapter(ref ca);
        }
    }

    static PathView ReadPath(PathInfo p, ModeInfo[] modes)
    {
        PathView v = new PathView();
        v.AdapterId = p.SourceInfo.AdapterId;
        v.Tech = p.TargetInfo.OutputTechnology;
        v.Protocol = TechName(v.Tech);

        TargetDeviceName tn = new TargetDeviceName();
        tn.Header.Type = 2;
        tn.Header.Size = (uint)Marshal.SizeOf(typeof(TargetDeviceName));
        tn.Header.AdapterId = p.TargetInfo.AdapterId;
        tn.Header.Id = p.TargetInfo.Id;
        if (DisplayConfigGetDeviceInfoName(ref tn) == 0)
        {
            if (tn.MonitorFriendlyDeviceName != null) v.Monitor = tn.MonitorFriendlyDeviceName;
            v.EdidValid = (tn.Flags & 4) != 0;
        }

        if (modes != null && p.TargetInfo.ModeInfoIdx < modes.Length)
        {
            ModeInfo m = modes[p.TargetInfo.ModeInfoIdx];
            if (m.InfoType == 2)
            {
                ulong pixelRate = ((ulong)m.U1 << 32) | m.U0;
                v.PixelClockMHz = pixelRate / 1000000.0;
                v.RefreshHz = m.U5 > 0 ? (double)m.U4 / m.U5 : 0;
                v.Width = (int)m.U6;
                v.Height = (int)m.U7;
                v.HasMode = true;
            }
        }

        AdvancedColorInfo ac = new AdvancedColorInfo();
        ac.Header.Type = 9;
        ac.Header.Size = (uint)Marshal.SizeOf(typeof(AdvancedColorInfo));
        ac.Header.AdapterId = p.TargetInfo.AdapterId;
        ac.Header.Id = p.TargetInfo.Id;
        if (DisplayConfigGetDeviceInfoColor(ref ac) == 0)
            v.Color = ColorEncodingName(ac.ColorEncoding) + " " + ac.BitsPerColorComponent + "bit";
        else
            v.Color = "颜色信息读取失败";

        ReadScanLine(p, v);
        return v;
    }

    static PathView FirstByTech(List<PathView> views, uint tech, PathView skip)
    {
        for (int i = 0; i < views.Count; i++)
        {
            if (views[i] == skip) continue;
            if (views[i].Tech == tech) return views[i];
        }
        return null;
    }

    static PathView FirstAny(List<PathView> views, PathView skip)
    {
        for (int i = 0; i < views.Count; i++)
        {
            if (views[i] != skip) return views[i];
        }
        return null;
    }

    static string ShortProtocol(PathView v)
    {
        if (v.Tech == 5) return "HDMI";
        if (IsDpTech(v.Tech)) return "DP";
        return v.Protocol;
    }

    static string PortShortLabel(PathView v, PathView j1Path, PathView j5Path)
    {
        string port = v == j1Path ? "J1" : (v == j5Path ? "J5" : "其他");
        return port + "（" + ShortProtocol(v) + "）";
    }

    static List<PathView> OrderedPaths(List<PathView> views, PathView j1Path, PathView j5Path)
    {
        List<PathView> ordered = new List<PathView>();
        if (j1Path != null) ordered.Add(j1Path);
        if (j5Path != null && j5Path != j1Path) ordered.Add(j5Path);
        for (int i = 0; i < views.Count; i++)
            if (!ordered.Contains(views[i])) ordered.Add(views[i]);
        return ordered;
    }

    static string PathResolutionText(PathView v)
    {
        return v != null && v.HasMode ? v.Width + "×" + v.Height : "—";
    }

    static string PathRefreshText(PathView v)
    {
        return v != null && v.HasMode ? Inv(v.RefreshHz, "0.00") + " Hz" : "—";
    }

    static string PathPixelClockText(PathView v)
    {
        return v != null && v.HasMode ? Inv(v.PixelClockMHz, "0.0") + " MHz" : "—";
    }

    static string PathColorText(PathView v)
    {
        return v != null && v.Color.Length > 0 ? v.Color : "—";
    }

    static string PathScanText(PathView v)
    {
        return v != null && v.ScanText.Length > 0 ? v.ScanText : "—";
    }

    static string FormatPath(PathView v)
    {
        StringBuilder b = new StringBuilder();
        b.Append(v.Monitor.Length > 0 ? v.Monitor : "(未命名显示器)");
        if (v.HasMode)
            b.Append(" · ").Append(v.Width).Append("×").Append(v.Height)
                .Append(" @ ").Append(Inv(v.RefreshHz, "0.00")).Append(" Hz")
                .Append(" · ").Append(Inv(v.PixelClockMHz, "0.0")).Append(" MHz");
        if (v.Color.Length > 0) b.Append(" · ").Append(v.Color);
        b.Append(" · 扫描").Append(v.ScanText);
        return b.ToString();
    }

    static bool TryReadTargetEdid(Luid adapterId, uint targetId, out bool edidValid)
    {
        edidValid = false;
        TargetDeviceName tn = new TargetDeviceName();
        tn.Header.Type = 2;
        tn.Header.Size = (uint)Marshal.SizeOf(typeof(TargetDeviceName));
        tn.Header.AdapterId = adapterId;
        tn.Header.Id = targetId;
        if (DisplayConfigGetDeviceInfoName(ref tn) != 0) return false;
        edidValid = (tn.Flags & 4) != 0;
        return true;
    }

    static bool TryFindDpDisplayId(IntPtr gpu, out uint displayId, out bool apiAvailable)
    {
        displayId = 0;
        apiAvailable = Nv.HasDpAux;
        if (!apiAvailable) return false;
        uint count = 0;
        int rc = Nv.GetConnectedDisplayIds(gpu, IntPtr.Zero, ref count, 0);
        if (rc != 0 || count == 0 || count > 64) return false;
        int size = Marshal.SizeOf(typeof(NvGpuDisplayIds));
        IntPtr arr = Marshal.AllocHGlobal(size * (int)count);
        try
        {
            for (int i = 0; i < size * (int)count; i++) Marshal.WriteByte(arr, i, 0);
            for (int i = 0; i < (int)count; i++) Marshal.WriteInt32(arr, i * size, 0x00010010);
            uint actual = count;
            rc = Nv.GetConnectedDisplayIds(gpu, arr, ref actual, 0);
            if (rc != 0) return false;
            for (int i = 0; i < (int)actual; i++)
            {
                int off = i * size;
                uint type = (uint)Marshal.ReadInt32(arr, off + 4);
                uint id = (uint)Marshal.ReadInt32(arr, off + 8);
                uint flags = (uint)Marshal.ReadInt32(arr, off + 12);
                if (type != 7) continue;
                if ((flags & (1u << 6)) == 0 && (flags & (1u << 17)) == 0) continue;
                displayId = id;
                return true;
            }
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(arr);
        }
    }

    static int ReadDpcdBlock(uint displayId, uint address, int length, out byte[] data, out int result)
    {
        data = new byte[length];
        result = 0;
        if (!Nv.HasDpAux || length <= 0 || length > 16) return -1;
        IntPtr req = Marshal.AllocHGlobal(0x68);
        try
        {
            int lastRc = -1;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                for (int i = 0; i < 0x68; i++) Marshal.WriteByte(req, i, 0);
                Marshal.WriteInt32(req, 0, 0x00010028);
                Marshal.WriteInt32(req, 4, unchecked((int)displayId));
                Marshal.WriteInt32(req, 8, 1);
                Marshal.WriteInt32(req, 12, unchecked((int)address));
                Marshal.WriteInt32(req, 0x20, length - 1);
                int rc = Nv.DpAuxChannelControl(displayId, req, 0x68);
                lastRc = rc;
                result = Marshal.ReadInt32(req, 0x24);
                if (rc == 0 && result == 0)
                {
                    for (int i = 0; i < length; i++) data[i] = Marshal.ReadByte(req, 0x10 + i);
                    return 0;
                }
                if (rc != 0) return rc;
                Thread.Sleep(10);
            }
            return lastRc;
        }
        finally
        {
            Marshal.FreeHGlobal(req);
        }
    }

    static string DpcdErrorText(string stage, int rc, int result)
    {
        if (rc != 0) return stage + ": AUX 调用失败（rc=" + rc + "）";
        if (result == 255) return stage + ": AUX 超时（握手失败）";
        return stage + ": AUX 失败（result=0x" + result.ToString("x") + "）";
    }

    static string DescribeDpcd(byte[] cap, byte[] cfg, byte[] st, out bool trained, out bool training)
    {
        trained = false;
        training = false;
        if (cap == null || cfg == null || st == null || cap.Length < 3 || cfg.Length < 4 || st.Length < 8)
            return "数据不完整";
        int rev = cap[0];
        int rate = cfg[0];
        int lanes = cfg[1] & 0x1F;
        int pattern = cfg[2] & 0x03;
        int lane01 = st[2];
        int lane23 = st[3];
        bool ok = lanes > 0 && (lane01 & 0x07) == 0x07;
        if (lanes > 1) ok = ok && (lane01 & 0x70) == 0x70;
        if (lanes > 2) ok = ok && (lane23 & 0x07) == 0x07;
        if (lanes > 3) ok = ok && (lane23 & 0x70) == 0x70;
        string link = "DPCD " + (rev >> 4) + "." + (rev & 0x0F) + " " + LinkRateName(rate) + " × " + lanes + " 通道";
        if (pattern != 0)
        {
            training = true;
            return "训练中（pattern " + pattern + "，" + link + "）";
        }
        if (ok)
        {
            trained = true;
            return "已训练（" + link + "）";
        }
        return "训练未完成（" + link + "，lane=" + Hex((uint)lane01) + "/" + Hex((uint)lane23) + "）";
    }

    static int ReadI2c(IntPtr gpu, uint mask, byte address, byte register, out byte value)
    {
        value = 0;
        if (!Nv.HasI2c) return -1;
        IntPtr regBuf = Marshal.AllocHGlobal(1);
        IntPtr dataBuf = Marshal.AllocHGlobal(1);
        try
        {
            Marshal.WriteByte(regBuf, register);
            Marshal.WriteByte(dataBuf, 0);
            NvI2cInfo info = new NvI2cInfo();
            info.Version = (3u << 16) | (uint)Marshal.SizeOf(typeof(NvI2cInfo));
            info.DisplayMask = mask;
            info.IsDdcPort = 1;
            info.I2cDevAddress = address;
            info.I2cRegAddress = regBuf;
            info.RegAddrSize = 1;
            info.Data = dataBuf;
            info.CbSize = 1;
            info.I2cSpeed = 0xFFFF;
            int rc = Nv.I2cRead(gpu, ref info);
            if (rc == 0) value = Marshal.ReadByte(dataBuf);
            return rc;
        }
        finally
        {
            Marshal.FreeHGlobal(regBuf);
            Marshal.FreeHGlobal(dataBuf);
        }
    }

    static string ReadScdc(IntPtr gpu, uint mask, out bool ok, out bool enabled, out bool locked, out string raw)
    {
        ok = false;
        enabled = false;
        locked = false;
        raw = "";
        byte b20;
        byte b21;
        int r20 = ReadI2c(gpu, mask, 0xA8, 0x20, out b20);
        int r21 = ReadI2c(gpu, mask, 0xA8, 0x21, out b21);
        raw = "0x20=0x" + b20.ToString("x2") + " 0x21=0x" + b21.ToString("x2") + " (rc " + r20 + "/" + r21 + ")";
        if (r20 != 0 || r21 != 0) return "读不到";
        ok = true;
        enabled = (b20 & 2) != 0;
        locked = (b21 & 1) != 0;
        return (enabled ? "开" : "关") + " / " + (locked ? "已锁定" : "未锁定");
    }

    static string ReadDpLink(IntPtr gpu, uint mask, out string raw)
    {
        raw = "";
        if (!Nv.HasDpInfo || !Nv.HasDisplayHandles) return "接口不可用";
        for (int i = 0; i < 16; i++)
        {
            IntPtr handle;
            int rc = Nv.EnumDisplay((uint)i, out handle);
            if (rc != 0) break;
            uint outputId;
            if (Nv.GetAssociatedOutput(handle, out outputId) != 0) continue;
            if (outputId != mask) continue;
            IntPtr buf = Marshal.AllocHGlobal(44);
            try
            {
                for (int k = 0; k < 44; k++) Marshal.WriteByte(buf, k, 0);
                Marshal.WriteInt32(buf, 0, 0x1002C);
                int r = Nv.GetDpInfo(handle, outputId, buf);
                if (r != 0)
                {
                    raw = "GetDisplayPortInfo rc=" + r;
                    return "读取失败（" + r + "）";
                }
                uint flags = (uint)Marshal.ReadInt32(buf, 40);
                raw = "dpcd=" + Hex((uint)Marshal.ReadInt32(buf, 4)) + " maxRate=" + Marshal.ReadInt32(buf, 8) +
                      " maxLanes=" + Marshal.ReadInt32(buf, 12) + " curRate=" + Marshal.ReadInt32(buf, 16) +
                      " curLanes=" + Marshal.ReadInt32(buf, 20) + " fmt=" + Marshal.ReadInt32(buf, 24) +
                      " bpc=" + Marshal.ReadInt32(buf, 36) + " flags=" + Hex(flags);
                if ((flags & 1) == 0) return "未启用";
                int rate = Marshal.ReadInt32(buf, 16);
                int lanes = Marshal.ReadInt32(buf, 20);
                int fmt = Marshal.ReadInt32(buf, 24);
                int bpc = Marshal.ReadInt32(buf, 36);
                return LinkRateName(rate) + " × " + lanes + " 通道 / " + DpColorFormatName((uint)fmt) + " " + DpBpcText(bpc);
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
        return "未找到显示器句柄";
    }

    static string JoinActivePaths(List<PathView> views, PathView j1Path, PathView j5Path, bool multiline)
    {
        if (views.Count == 0) return "（Windows 未返回活动路径）";
        List<PathView> ordered = OrderedPaths(views, j1Path, j5Path);
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < ordered.Count; i++)
        {
            if (i > 0) b.Append(multiline ? "\r\n" : "；");
            PathView v = ordered[i];
            b.Append(PortShortLabel(v, j1Path, j5Path)).Append("：");
            b.Append(v.Monitor.Length > 0 ? v.Monitor : "未命名显示器");
            if (v.HasMode)
                b.Append("（").Append(v.Width).Append("×").Append(v.Height)
                    .Append("@").Append(Inv(v.RefreshHz, "0.00")).Append("Hz）");
        }
        return b.ToString();
    }

    public static Snapshot Collect()
    {
        Snapshot s = new Snapshot();
        string time = DateTime.Now.ToString("HH:mm:ss");
        bool nvOk = false;
        string nvErr = "";
        uint allOut = 0, conn = 0, active = 0;
        IntPtr gpu = IntPtr.Zero;
        bool nvLuidValid = false;
        Luid nvLuid = new Luid();

        try
        {
            if (!Nv.Ensure(out nvErr))
            {
                // nvErr set by Ensure
            }
            else
            {
                int rc = Nv.Init();
                if (rc != 0) nvErr = "NvAPI_Initialize 失败（" + rc + "）";
                else
                {
                    IntPtr arr = Marshal.AllocHGlobal(IntPtr.Size * 64);
                    try
                    {
                        uint count;
                        rc = Nv.EnumPhysical(arr, out count);
                        if (rc == 0 && count > 0) gpu = Marshal.ReadIntPtr(arr, 0);
                        else nvErr = "找不到 NVIDIA 物理显卡（rc=" + rc + "）";
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(arr);
                    }
                    if (gpu != IntPtr.Zero)
                    {
                        int r1 = Nv.GetAll(gpu, out allOut);
                        int r2 = Nv.GetConnected(gpu, out conn);
                        int r3 = Nv.GetActive(gpu, out active);
                        if (r1 == 0 && r2 == 0 && r3 == 0) nvOk = true;
                        else nvErr = "显卡输出状态读取失败（" + r1 + "/" + r2 + "/" + r3 + "）";
                    }
                }
            }
        }
        catch (Exception ex)
        {
            nvErr = ex.Message;
        }

        if (gpu != IntPtr.Zero && Nv.HasLuid)
        {
            try
            {
                IntPtr logical;
                if (Nv.GetLogical(gpu, out logical) == 0 && logical != IntPtr.Zero)
                {
                    int size = IntPtr.Size == 8 ? 568 : 300;
                    int offset = IntPtr.Size == 8 ? 8 : 4;
                    IntPtr luidBuf = Marshal.AllocHGlobal(8);
                    IntPtr data = Marshal.AllocHGlobal(size);
                    try
                    {
                        for (int i = 0; i < 8; i++) Marshal.WriteByte(luidBuf, i, 0);
                        for (int i = 0; i < size; i++) Marshal.WriteByte(data, i, 0);
                        Marshal.WriteInt32(data, 0, (1 << 16) | size);
                        Marshal.WriteIntPtr(data, offset, luidBuf);
                        if (Nv.GetLogicalInfo(logical, data) == 0)
                        {
                            nvLuid.LowPart = (uint)Marshal.ReadInt32(luidBuf, 0);
                            nvLuid.HighPart = Marshal.ReadInt32(luidBuf, 4);
                            nvLuidValid = true;
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(data);
                        Marshal.FreeHGlobal(luidBuf);
                    }
                }
            }
            catch { }
        }

        s.NvOk = nvOk;
        s.NvError = nvErr;
        s.J1Unlocked = nvOk && (allOut & 0x400) != 0;
        s.J5Unlocked = nvOk && (allOut & 0x100) != 0;
        s.J1Active = nvOk && (active & 0x400) != 0;
        s.J5Active = nvOk && (active & 0x100) != 0;

        List<PathView> views = new List<PathView>();
        PathInfo[] activePaths;
        ModeInfo[] activeModes;
        int qdcRc = QueryPaths(2, out activePaths, out activeModes);
        PathInfo[] allPaths = null;
        ModeInfo[] allModes;
        if (qdcRc == 0)
        {
            for (int i = 0; i < activePaths.Length; i++)
            {
                if ((activePaths[i].Flags & 1) == 0) continue;
                if (nvLuidValid && !SameLuid(activePaths[i].SourceInfo.AdapterId, nvLuid)) continue;
                views.Add(ReadPath(activePaths[i], activeModes));
            }
            int allRc = QueryPaths(1, out allPaths, out allModes);
            if (allRc != 0) allPaths = null;
        }

        PathView j5Path = null;
        PathView j1Path = null;
        if (nvOk)
        {
            if (s.J5Active)
            {
                j5Path = FirstByTech(views, 5, null);
                if (j5Path == null) j5Path = FirstAny(views, null);
            }
            if (s.J1Active)
            {
                j1Path = FirstByTech(views, 10, j5Path);
                if (j1Path == null) j1Path = FirstByTech(views, 11, j5Path);
                if (j1Path == null) j1Path = FirstAny(views, j5Path);
            }
            if (s.J5Active && j5Path == null) j5Path = FirstAny(views, j1Path);
        }

        if (qdcRc != 0)
            s.PathsText = "Windows 显示路径读取失败（错误号 " + qdcRc + "）";
        else if (views.Count == 0)
            s.PathsText = nvLuidValid ? "本卡当前没有活动显示输出。" : "无法确认本卡输出归属，系统当前没有活动显示路径。";
        else
        {
            StringBuilder pb = new StringBuilder();
            if (!nvLuidValid) pb.Append("（无法确认本卡输出归属，以下为系统全部活动路径）\r\n");
            List<PathView> ordered = nvLuidValid ? OrderedPaths(views, j1Path, j5Path) : views;
            for (int i = 0; i < ordered.Count; i++)
            {
                if (i > 0) pb.Append("\r\n");
                PathView pv = ordered[i];
                PathView lj1 = nvLuidValid ? j1Path : null;
                PathView lj5 = nvLuidValid ? j5Path : null;
                pb.Append(PortShortLabel(pv, lj1, lj5)).Append("：").Append(FormatPath(pv));
            }
            s.PathsText = pb.ToString();
        }

        bool availKnown = false;
        bool hdmiAvailable = false;
        bool dpAvailable = false;
        bool j1TargetSeen = false;
        bool j5TargetSeen = false;
        bool j1EdidValid = false;
        bool j5EdidValid = false;
        if (nvLuidValid && allPaths != null)
        {
            availKnown = true;
            for (int i = 0; i < allPaths.Length; i++)
            {
                PathInfo p = allPaths[i];
                if (!SameLuid(p.SourceInfo.AdapterId, nvLuid)) continue;
                if (p.TargetInfo.TargetAvailable == 0) continue;
                uint tech = p.TargetInfo.OutputTechnology;
                if (tech != 5 && !IsDpTech(tech)) continue;
                bool edid;
                bool edidRc = TryReadTargetEdid(p.TargetInfo.AdapterId, p.TargetInfo.Id, out edid);
                if (tech == 5)
                {
                    hdmiAvailable = true;
                    j5TargetSeen = true;
                    if (edidRc && edid) j5EdidValid = true;
                }
                else
                {
                    dpAvailable = true;
                    j1TargetSeen = true;
                    if (edidRc && edid) j1EdidValid = true;
                }
            }
        }

        if (nvOk)
        {
            s.J1Connected = s.J1Active || (availKnown && dpAvailable) || (conn & 0x400) != 0;
            s.J5Connected = s.J5Active || (availKnown && hdmiAvailable) || (conn & 0x100) != 0;
        }
        else
        {
            s.J1Connected = availKnown && dpAvailable;
            s.J5Connected = availKnown && hdmiAvailable;
        }

        string j1Conn = s.J1Connected ? "是" : (availKnown ? "否" : "未知");
        string j5Conn = s.J5Connected ? "是" : (availKnown ? "否" : "未知");
        string j1EdidStatus = j1TargetSeen ? (j1EdidValid ? "已读" : "未读") : "—";
        string j5EdidStatus = j5TargetSeen ? (j5EdidValid ? "已读" : "未读") : "—";

        if (j1EdidStatus == "—" && j1Path != null) j1EdidStatus = j1Path.EdidValid ? "已读" : "未读";
        if (j5EdidStatus == "—" && j5Path != null) j5EdidStatus = j5Path.EdidValid ? "已读" : "未读";

        string j5ScdcText = "—";
        string j1ScdcText = "—";
        string j1DpText = "—";
        bool scdcWarn = false;
        bool j1HdmiMode = s.J1Active && j1Path != null && j1Path.Tech == 5;
        bool dpPresent = false;
        bool dpTrained = false;
        bool dpTraining = false;
        bool dpAuxTimeout = false;
        bool dpAuxError = false;
        string dpcdText = "—";
        StringBuilder scdcRaw = new StringBuilder();
        StringBuilder dpRaw = new StringBuilder();
        StringBuilder dpcdRaw = new StringBuilder();

        if (nvOk && gpu != IntPtr.Zero)
        {
            bool j5TryScdc = s.J5Active && (j5Path == null || j5Path.Tech == 5);
            if (j5TryScdc)
            {
                bool ok, enabled, locked;
                string raw;
                string st = ReadScdc(gpu, 0x100, out ok, out enabled, out locked, out raw);
                j5ScdcText = st;
                if (scdcRaw.Length > 0) scdcRaw.Append("\r\n");
                scdcRaw.Append("J5 HDMI: ").Append(raw);
                if (j5Path != null && j5Path.PixelClockMHz > 340 && (!ok || !enabled || !locked)) scdcWarn = true;
            }

            if (j1HdmiMode)
            {
                bool ok, enabled, locked;
                string raw;
                string st = ReadScdc(gpu, 0x400, out ok, out enabled, out locked, out raw);
                j1ScdcText = st;
                if (scdcRaw.Length > 0) scdcRaw.Append("\r\n");
                scdcRaw.Append("J1 HDMI: ").Append(raw);
                if (j1Path.PixelClockMHz > 340 && (!ok || !enabled || !locked)) scdcWarn = true;
            }
            else if (s.J1Active)
            {
                string raw;
                j1DpText = ReadDpLink(gpu, 0x400, out raw);
                if (raw.Length > 0) dpRaw.Append("J1 DP: ").Append(raw);
            }

            if (!j1HdmiMode && (s.J1Active || s.J1Connected))
            {
                uint dpDisplayId;
                bool apiAvailable;
                bool found = TryFindDpDisplayId(gpu, out dpDisplayId, out apiAvailable);
                if (!apiAvailable)
                {
                    dpcdText = "接口不可用";
                }
                else if (!found)
                {
                    dpcdText = "未检测到 DP 显示器";
                }
                else
                {
                    dpPresent = true;
                    byte[] cap;
                    byte[] cfg;
                    byte[] st;
                    int res;
                    int rc = ReadDpcdBlock(dpDisplayId, 0x000, 16, out cap, out res);
                    if (rc != 0 || res != 0)
                    {
                        dpcdText = DpcdErrorText("DPCD 能力", rc, res);
                        dpAuxTimeout = rc == 0 && res == 255;
                        dpAuxError = !dpAuxTimeout;
                        dpcdRaw.Append("id=").Append(Hex(dpDisplayId));
                    }
                    else
                    {
                        dpcdRaw.Append("id=").Append(Hex(dpDisplayId)).Append(" cap=").Append(HexBytes(cap));
                        int rc2 = ReadDpcdBlock(dpDisplayId, 0x100, 8, out cfg, out res);
                        if (rc2 != 0 || res != 0)
                        {
                            dpcdText = DpcdErrorText("DPCD 链路配置", rc2, res);
                            dpAuxTimeout = rc2 == 0 && res == 255;
                            dpAuxError = !dpAuxTimeout;
                        }
                        else
                        {
                            dpcdRaw.Append(" cfg=").Append(HexBytes(cfg));
                            int rc3 = ReadDpcdBlock(dpDisplayId, 0x200, 8, out st, out res);
                            if (rc3 != 0 || res != 0)
                            {
                                dpcdText = DpcdErrorText("DPCD 链路状态", rc3, res);
                                dpAuxTimeout = rc3 == 0 && res == 255;
                                dpAuxError = !dpAuxTimeout;
                            }
                            else
                            {
                                dpcdRaw.Append(" status=").Append(HexBytes(st));
                                bool trained;
                                bool training;
                                dpcdText = DescribeDpcd(cap, cfg, st, out trained, out training);
                                dpTrained = trained;
                                dpTraining = training;
                            }
                        }
                    }
                }
            }
            else if (!j1HdmiMode)
            {
                dpcdText = "未检测到 DP 显示器";
            }
        }

        if (nvOk)
        {
            s.J1Status = "解锁: " + YesNo(s.J1Unlocked) + "   输出: " + YesNo(s.J1Active);
            s.J5Status = "解锁: " + YesNo(s.J5Unlocked) + "   输出: " + YesNo(s.J5Active);
        }
        else
        {
            s.J1Status = "解锁: 读不到   输出: 读不到";
            s.J5Status = "解锁: 读不到   输出: 读不到";
        }

        string j1Proto = (j1Path != null) ? j1Path.Protocol : "—";
        string j5Proto = (j5Path != null) ? j5Path.Protocol : "—";
        string j1Monitor = (j1Path != null && j1Path.Monitor.Length > 0) ? j1Path.Monitor : "—";
        string j5Monitor = (j5Path != null && j5Path.Monitor.Length > 0) ? j5Path.Monitor : "—";
        string j1LinkLine = j1HdmiMode ? "HDMI 加扰: " + j1ScdcText : "DP 链路: " + j1DpText + " ｜ DPCD: " + dpcdText;
        string j5LinkLine = "HDMI 加扰: " + j5ScdcText;
        s.J1Detail = "连接: " + j1Conn + " ｜ 协议: " + j1Proto + " ｜ 显示器: " + j1Monitor + " ｜ EDID: " + j1EdidStatus + "\r\n" + j1LinkLine;
        s.J5Detail = "连接: " + j5Conn + " ｜ 协议: " + j5Proto + " ｜ 显示器: " + j5Monitor + " ｜ EDID: " + j5EdidStatus + "\r\n" + j5LinkLine;
        s.ScdcRaw = scdcRaw.ToString();
        s.DpRaw = dpRaw.ToString();
        s.DpcdRaw = dpcdRaw.ToString();
        s.J1ConnText = j1Conn;
        s.J5ConnText = j5Conn;
        s.J1Protocol = j1Proto;
        s.J5Protocol = j5Proto;
        s.J1Monitor = j1Monitor;
        s.J5Monitor = j5Monitor;
        s.J1Edid = j1EdidStatus;
        s.J5Edid = j5EdidStatus;
        s.J1PathResolution = PathResolutionText(j1Path);
        s.J5PathResolution = PathResolutionText(j5Path);
        s.J1PathRefresh = PathRefreshText(j1Path);
        s.J5PathRefresh = PathRefreshText(j5Path);
        s.J1PathPixelClock = PathPixelClockText(j1Path);
        s.J5PathPixelClock = PathPixelClockText(j5Path);
        s.J1PathColor = PathColorText(j1Path);
        s.J5PathColor = PathColorText(j5Path);
        s.J1PathScan = PathScanText(j1Path);
        s.J5PathScan = PathScanText(j5Path);
        s.J1DpLink = j1HdmiMode ? "—" : j1DpText;
        int slash = s.J1DpLink.IndexOf(" / ");
        if (slash > 0) s.J1DpLink = s.J1DpLink.Substring(0, slash);
        s.J5DpLink = "—";
        if (!nvOk)
        {
            s.J1Handshake = "—";
            s.J5Handshake = "—";
        }
        else
        {
            string dpcdShort;
            if (dpAuxTimeout) dpcdShort = "AUX超时";
            else if (dpAuxError) dpcdShort = "AUX失败";
            else if (dpPresent && dpTraining) dpcdShort = "训练中";
            else if (dpPresent && dpTrained) dpcdShort = "已训练";
            else if (dpPresent) dpcdShort = "训练未完成";
            else if (dpcdText == "接口不可用") dpcdShort = "接口不可用";
            else if (dpcdText == "未检测到 DP 显示器") dpcdShort = "未接 DP";
            else dpcdShort = "—";
            s.J1Handshake = j1HdmiMode ? ("SCDC " + j1ScdcText) : ("DPCD " + dpcdShort);
            s.J5Handshake = s.J5Active ? ("SCDC " + j5ScdcText) : "—";
            if (j1HdmiMode) s.J1Aux = "—";
            else if (dpAuxTimeout) s.J1Aux = "超时";
            else if (dpAuxError) s.J1Aux = "失败";
            else if (dpcdText == "接口不可用") s.J1Aux = "不可用";
            else if (dpPresent) s.J1Aux = "正常";
            else s.J1Aux = "—";
        }

        if (nvOk)
            s.RawLine = "原始位: allOut=" + Hex(allOut) + " conn=" + Hex(conn) + " active=" + Hex(active) + "   更新 " + time;
        else
            s.RawLine = "显卡接口: " + nvErr + "   更新 " + time;

        bool scanUnchanged = false;
        bool scanKnownAny = false;
        for (int i = 0; i < views.Count; i++)
        {
            if (views[i].ScanKnown)
            {
                scanKnownAny = true;
                if (!views[i].ScanOk) scanUnchanged = true;
            }
        }

        StringBuilder v = new StringBuilder();
        s.Severity = 0;
        if (!nvOk)
        {
            v.Append("显卡接口读取失败：").Append(nvErr).Append("。无法判断解锁位/活动位，请确认 NVIDIA 驱动正常后点“刷新”。");
            s.Severity = 2;
        }
        else if (!s.J1Unlocked && !s.J5Unlocked)
        {
            v.Append("显示输出未解锁：全部输出位（allOut）没有包含 0x100（J5）或 0x400（J1）。请确认显示解锁配置（V19）已生效后重启。");
            s.Severity = 2;
        }
        else if (!s.J1Active && !s.J5Active)
        {
            if (s.J1Connected || s.J5Connected)
            {
                v.Append("显示引擎已解锁，且检测到显示器，但 Windows 没有活动输出。检查显示器输入源/线材，或在 Windows 显示设置中启用该显示器。");
                s.Severity = 1;
            }
            else if (!availKnown)
            {
                v.Append("显示引擎已解锁，但无法确认是否连接显示器（Windows 显示路径读取失败或无法确认本卡输出归属）；请确认 NVIDIA 驱动正常后点“刷新”。");
                s.Severity = 1;
            }
            else
            {
                v.Append("显示引擎已解锁，但当前没有活动输出，也没检测到显示器。检查线材/转接头/显示器输入源；J5 实际输出 HDMI，纯 DVI 显示器需用 J1 DP。");
                s.Severity = 1;
            }
        }
        else
        {
            if (!nvLuidValid)
            {
                v.Append("驱动报告本卡活动输出位已置位，但无法确认该输出对应哪条 Windows 活动路径；请检查显示器/驱动后点“刷新”。");
                s.Severity = 1;
            }
            else if (scanUnchanged)
            {
                v.Append("Windows 报告有活动输出，但显卡扫描行没有变化，输出可能未真正工作（驱动/链路异常）。");
                s.Severity = 2;
            }
            else
            {
                v.Append("显卡正在输出：\r\n");
                v.Append(JoinActivePaths(views, j1Path, j5Path, true));
                v.Append("\r\n若屏幕仍无图或纯色，问题更可能在信号链（线材、转接头、显示器输入源）或色彩/协议匹配，而不是显卡没有输出。");
                s.Severity = 0;
            }
            if (nvLuidValid && !scanKnownAny && views.Count > 0)
            {
                v.Append(" 扫描行读取失败，未能验证硬件是否在扫描。");
                if (s.Severity == 0) s.Severity = 1;
            }
        }
        if (scdcWarn)
        {
            v.Append(" 注意：HDMI 高带宽下 SCDC 加扰未开启/未锁定或读不到。");
            if (s.Severity == 0) s.Severity = 1;
        }
        if (nvOk && s.J5Connected && j5EdidStatus == "未读")
        {
            v.Append(" J5 EDID 未读到（DDC/EDID 握手异常）。");
            if (s.Severity == 0) s.Severity = 1;
        }
        if (nvOk && s.J1Connected && j1EdidStatus == "未读")
        {
            v.Append(" J1 EDID 未读到（DDC/EDID 握手异常）。");
            if (s.Severity == 0) s.Severity = 1;
        }
        if (nvOk && !j1HdmiMode && (dpAuxTimeout || dpAuxError) && (s.J1Active || s.J1Connected))
        {
            v.Append(" DPCD 握手异常：").Append(dpcdText).Append("。");
            if (s.Severity == 0) s.Severity = 1;
        }
        else if (nvOk && !j1HdmiMode && s.J1Active && dpPresent && dpTraining)
        {
            v.Append(" DPCD 显示仍在链路训练中。");
            if (s.Severity < 2) s.Severity = 2;
        }
        else if (nvOk && !j1HdmiMode && s.J1Active && dpPresent && !dpTrained)
        {
            v.Append(" DPCD 链路训练未完成/失败。");
            if (s.Severity < 2) s.Severity = 2;
        }
        else if (nvOk && !j1HdmiMode && s.J1Active && !dpPresent && Nv.HasDpAux)
        {
            v.Append(" 未找到 DP 显示器 ID，无法确认 DPCD 握手。");
            if (s.Severity == 0) s.Severity = 1;
        }
        if (nvOk && !s.J1Unlocked && s.J5Unlocked)
        {
            v.Append(" J1 解锁位缺失（allOut 无 0x400）。");
            if (s.Severity == 0) s.Severity = 1;
        }
        if (nvOk && !s.J5Unlocked && s.J1Unlocked)
        {
            v.Append(" J5 解锁位缺失（allOut 无 0x100）。");
            if (s.Severity == 0) s.Severity = 1;
        }
        s.Verdict = v.ToString();

        StringBuilder r = new StringBuilder();
        r.AppendLine("40HX Control Panel 显示接口诊断");
        r.AppendLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        r.AppendLine("适配器: " + (nvLuidValid ? ("标识 " + nvLuid.LowPart.ToString("x8") + ":" + nvLuid.HighPart.ToString()) : "未知"));
        r.AppendLine(s.RawLine);
        r.AppendLine("J1: " + s.J1Status + " | 连接=" + j1Conn);
        r.AppendLine("  " + s.J1Detail.Replace("\r\n", " | "));
        r.AppendLine("J5: " + s.J5Status + " | 连接=" + j5Conn);
        r.AppendLine("  " + s.J5Detail.Replace("\r\n", " | "));
        r.AppendLine("握手: J1 EDID=" + j1EdidStatus + " " + s.J1Handshake + " | J5 EDID=" + j5EdidStatus + " " + s.J5Handshake);
        r.AppendLine("AUX: J1=" + s.J1Aux + " | J5=" + s.J5Aux);
        if (s.ScdcRaw.Length > 0) r.AppendLine("SCDC: " + s.ScdcRaw.Replace("\r\n", " | "));
        if (s.DpRaw.Length > 0) r.AppendLine("DP: " + s.DpRaw.Replace("\r\n", " | "));
        if (s.DpcdRaw.Length > 0) r.AppendLine("DPCD: " + s.DpcdRaw);
        r.AppendLine("Windows 活动路径:");
        r.AppendLine(s.PathsText);
        r.AppendLine("诊断: " + s.Verdict);
        r.AppendLine("提示:");
        r.AppendLine(Notes);
        s.ReportText = r.ToString();
        return s;
    }
}

public static class PcieTrain
{
    const string PauseKeyPath = "SOFTWARE\\CMP40HX\\PCIePaused";
    const uint PstateClient = 1;
    const uint PstateLimitP8 = 8;
    static readonly uint[] SpeedByGen = { 0, 2500, 5000, 8000 };

    public sealed class LinkState
    {
        public bool Ok;
        public string Error = "";
        public int Gen;
        public int Rate;
        public int Lanes;
        public int MaxGen;
        public string PState = "";
    }

    static string RunSmi(string args, out int exitCode)
    {
        exitCode = -1;
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe"));
            psi.Arguments = args;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            using (var p = Process.Start(psi))
            {
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(10000))
                {
                    try { p.Kill(); } catch { }
                    exitCode = 124;
                    return "";
                }
                exitCode = p.ExitCode;
                return (outTask.Result + errTask.Result).Trim();
            }
        }
        catch (Exception ex) { return ex.Message; }
    }

    static string FirstLine(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        foreach (string l in raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            return l.Trim();
        return "";
    }

    static IntPtr GetGpu(out string error)
    {
        error = "";
        string nvErr;
        if (!DisplayDiag.Nv.Ensure(out nvErr)) { error = nvErr; return IntPtr.Zero; }
        if (!DisplayDiag.Nv.HasPcieControl) { error = "当前驱动缺少 PCIe 控制接口"; return IntPtr.Zero; }
        int rc = DisplayDiag.Nv.Init();
        if (rc != 0) { error = "NvAPI_Initialize 失败（" + rc + "）"; return IntPtr.Zero; }
        IntPtr arr = Marshal.AllocHGlobal(IntPtr.Size * 64);
        try
        {
            uint count;
            rc = DisplayDiag.Nv.EnumPhysical(arr, out count);
            if (rc != 0 || count == 0) { error = "找不到 NVIDIA 物理显卡（" + rc + "）"; return IntPtr.Zero; }
            return Marshal.ReadIntPtr(arr, 0);
        }
        finally { Marshal.FreeHGlobal(arr); }
    }

    static bool ReadLink(IntPtr gpu, out int gen, out int rate, out int lanes, out string error)
    {
        gen = 0; rate = 0; lanes = 0; error = "";
        IntPtr buf = Marshal.AllocHGlobal(256);
        try
        {
            byte[] zero = new byte[256];
            Marshal.Copy(zero, 0, buf, 256);
            Marshal.WriteInt32(buf, 0, 0x000200A4);
            int rc = DisplayDiag.Nv.GetPcieInfo(gpu, buf);
            if (rc != 0) { error = "读取 PCIe 链路失败（NVAPI " + rc + "）"; return false; }
            // state[1] 随训练状态变化（Gen3=8000，降到 Gen1=2500）；state[0] 恒为 8000，无法检测掉回 Gen1。
            rate = Marshal.ReadInt32(buf, 4 + 16);
            lanes = Marshal.ReadInt32(buf, 4 + 16 + 8);
            // 本工具面向最高 Gen3 的 40HX：8000 以上都归入 Gen3，Gen4/Gen5 不在此工具范围。
            gen = rate >= 8000 ? 3 : rate >= 5000 ? 2 : rate >= 2500 ? 1 : 0;
            return true;
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    static string ReadPState()
    {
        int code;
        string raw = RunSmi("--query-gpu=pstate --format=csv,noheader", out code);
        return code == 0 ? FirstLine(raw) : "";
    }

    static int ReadMaxGen()
    {
        int code;
        string raw = RunSmi("--query-gpu=pcie.link.gen.max --format=csv,noheader,nounits", out code);
        int v;
        if (code != 0 || !int.TryParse(FirstLine(raw), out v)) return 0;
        return v;
    }

    static void ReadPStateAndMax(out string pstate, out int maxGen)
    {
        pstate = ""; maxGen = 0;
        int code;
        string raw = RunSmi("--query-gpu=pstate,pcie.link.gen.max --format=csv,noheader,nounits", out code);
        if (code != 0) return;
        string[] parts = FirstLine(raw).Split(',');
        if (parts.Length < 2) return;
        pstate = parts[0].Trim();
        int v;
        if (int.TryParse(parts[1].Trim(), out v)) maxGen = v;
    }

    public static int TargetFor(int maxGen, bool gen2Only)
    {
        if (maxGen < 2) return 0;
        if (gen2Only) return 2;
        return maxGen >= 3 ? 3 : 2;
    }

    static string ReadBdf()
    {
        int code;
        string raw = RunSmi("--query-gpu=pci.bus_id --format=csv,noheader", out code);
        if (code != 0) return "";
        string line = FirstLine(raw);
        int colon = line.IndexOf(':');
        if (colon < 4) return "";
        string bdf = line.Substring(colon - 4, 4) + line.Substring(colon);
        return bdf.ToLowerInvariant();
    }

    static bool IsBdf(string s)
    {
        if (s == null || s.Length != 12) return false;
        if (s[4] != ':' || s[7] != ':' || s[10] != '.' || s[11] != '0') return false;
        if (s[8] != '0' && s[8] != '1') return false;
        for (int i = 0; i < 12; i++)
        {
            if (i == 4 || i == 7 || i == 10 || i == 11) continue;
            char c = s[i];
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        }
        return true;
    }

    public static string PauseText()
    {
        try
        {
            using (var key = Registry.LocalMachine.OpenSubKey(PauseKeyPath, false))
            {
                if (key == null) return "";
                foreach (string name in key.GetValueNames())
                {
                    if (!IsBdf(name)) continue;
                    string v = key.GetValue(name) as string;
                    if (!string.IsNullOrEmpty(v)) return name + "  " + v;
                }
            }
        }
        catch (Exception ex) { return "读取暂停标记失败：" + ex.Message; }
        return "";
    }

    public static void ClearPauses()
    {
        using (var key = Registry.LocalMachine.OpenSubKey(PauseKeyPath, true))
        {
            if (key == null) return;
            foreach (string name in key.GetValueNames())
            {
                if (!IsBdf(name)) continue;
                key.DeleteValue(name, false);
            }
        }
    }

    static void SavePause(string bdf, string reason)
    {
        using (var key = Registry.LocalMachine.CreateSubKey(PauseKeyPath))
        {
            if (key == null) throw new Exception("无法写入 PCIe 暂停标记");
            if (reason == null) key.DeleteValue(bdf, false);
            else
            {
                key.SetValue(bdf, DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") + " " + reason, RegistryValueKind.String);
                try { key.Flush(); } catch { }
            }
        }
    }

    public static LinkState Collect()
    {
        LinkState s = new LinkState();
        try
        {
            string err;
            IntPtr gpu = GetGpu(out err);
            if (gpu == IntPtr.Zero) { s.Error = err; return s; }
            int gen, rate, lanes;
            string linkErr;
            if (!ReadLink(gpu, out gen, out rate, out lanes, out linkErr)) { s.Error = linkErr; return s; }
            s.Gen = gen; s.Rate = rate; s.Lanes = lanes;
            string ps;
            int maxGen;
            ReadPStateAndMax(out ps, out maxGen);
            s.PState = ps;
            s.MaxGen = maxGen;
            s.Ok = true;
        }
        catch (Exception ex) { s.Error = ex.Message; }
        return s;
    }

    public static string LoadLastResult()
    {
        try
        {
            if (!File.Exists(GuiApp.LogPath)) return "";
            string last = "";
            foreach (string line in File.ReadLines(GuiApp.LogPath))
            {
                int i = line.LastIndexOf("PCIe 结果：", StringComparison.Ordinal);
                if (i >= 0) last = line.Substring(i + "PCIe 结果：".Length).Trim();
            }
            return last;
        }
        catch { return ""; }
    }

    public static string Train(Action<string> log, bool gen2Only)
    {
        if (log == null) log = delegate { };
        if (!Core.IsAdmin()) { log("需要管理员权限"); return "失败：需要管理员权限"; }
        string err;
        IntPtr gpu = GetGpu(out err);
        if (gpu == IntPtr.Zero) { log(err); return "失败：" + err; }
        string paused = PauseText();
        if (paused != "")
        {
            log("请求已暂停：" + paused);
            return "失败：PCIe 请求已暂停，请彻底断电后解除暂停";
        }
        Mutex mtx = null;
        bool held = false;
        try
        {
            mtx = new Mutex(false, "Global\\40HXPcieTrain");
            try { held = mtx.WaitOne(0); }
            catch (AbandonedMutexException) { held = true; }
            if (!held) { log("已有 PCIe 训练在运行"); return "失败：已有 PCIe 训练在运行"; }

            int curGen, curRate, curLanes;
            string linkErr;
            if (!ReadLink(gpu, out curGen, out curRate, out curLanes, out linkErr))
            {
                log(linkErr);
                return "失败：" + linkErr;
            }
            log("当前链路：Gen" + curGen + " x" + curLanes + "（" + curRate + " MT/s）");
            if (curGen < 1) { log("链路配置读取异常，未训练"); return "失败：链路配置读取异常"; }
            int maxGen = ReadMaxGen();
            int targetGen = TargetFor(maxGen, gen2Only);
            if (maxGen < 1) { log("读不到本机最高 PCIe 代数（nvidia-smi）"); return "失败：读不到最高 PCIe 代数"; }
            log("本机最高 Gen" + maxGen + "，目标 " + (targetGen == 0 ? "无（最高只到 Gen" + maxGen + "）" : "Gen" + targetGen + (gen2Only ? "（只到 Gen2）" : "")));
            if (targetGen == 0) { log("本机最高只到 Gen" + maxGen + "，无法训练 Gen2/Gen3"); return "失败：本机最高只到 Gen" + maxGen; }
            if (curGen >= targetGen) { log("已是 Gen" + curGen + "（目标 Gen" + targetGen + "），无需训练"); return "已是 Gen" + curGen + "，无需训练"; }
            string bdf = ReadBdf();
            if (!IsBdf(bdf)) { log("读不到 PCI 位置：nvidia-smi pci.bus_id=" + (bdf == "" ? "空" : bdf)); return "失败：读不到 PCI 位置"; }

            bool p8 = false;
            try
            {
                int rc = DisplayDiag.Nv.SetPstateClientLimits(gpu, PstateClient, PstateLimitP8);
                if (rc != 0) { log("限制到 P8 失败（NVAPI " + rc + "）"); return "失败：无法限制到 P8（NVAPI " + rc + "）"; }
                var sw = Stopwatch.StartNew();
                string ps = "";
                while (sw.ElapsedMilliseconds < 12000)
                {
                    Thread.Sleep(300);
                    ps = ReadPState();
                    if (ps == "P8") { p8 = true; break; }
                }
                if (!p8) { log("12 秒内未进入 P8（当前 " + (ps == "" ? "读不到" : ps) + "）"); return "失败：未进入 P8"; }
                log("已进入 P8，开始训练");

                for (int gen = curGen; gen <= targetGen; gen++)
                {
                    uint speed = SpeedByGen[gen];
                    SavePause(bdf, "SET_PCIE_SPEED(" + gen + ") interrupted before verified completion");
                    int src = DisplayDiag.Nv.SetPcieSpeed(gpu, speed);
                    if (src != 0)
                    {
                        log("请求 Gen" + gen + "（" + speed + " MT/s）失败：NVAPI " + src);
                        return "失败：请求 Gen" + gen + " 返回错误（NVAPI " + src + "）";
                    }
                    Thread.Sleep(800);
                    int ng, nr, nl;
                    string ne;
                    if (!ReadLink(gpu, out ng, out nr, out nl, out ne))
                    {
                        log("训练后读取失败：" + ne);
                        return "失败：训练后无法读取链路";
                    }
                    log("请求 Gen" + gen + "（" + speed + " MT/s）→ 当前链路 Gen" + ng + " x" + nl + "（" + nr + " MT/s）");
                    if (ng < gen)
                    {
                        SavePause(bdf, "SET_PCIE_SPEED(" + gen + ") did not reach Gen" + gen + " (readback Gen" + ng + ")");
                        return "失败：请求 Gen" + gen + " 后链路仍为 Gen" + ng;
                    }
                    SavePause(bdf, null);
                }

                int fg, fr, fl;
                string fe;
                if (!ReadLink(gpu, out fg, out fr, out fl, out fe) || fg < targetGen)
                {
                    SavePause(bdf, "PCIe Gen" + targetGen + " readback failed after training");
                    log("训练后回读未达到 Gen" + targetGen + "：" + (fe == "" ? "当前 Gen" + fg : fe));
                    return "失败：训练后回读未达到 Gen" + targetGen;
                }
                log("训练成功：当前链路 Gen" + fg + " x" + fl + "（" + fr + " MT/s）");
                return "成功：PCIe Gen" + fg + " x" + fl;
            }
            finally
            {
                int rrc = DisplayDiag.Nv.SetPstateClientLimits(gpu, PstateClient, 0);
                log("恢复 P0：" + (rrc == 0 ? "已恢复" : "失败（NVAPI " + rrc + "）"));
            }
        }
        catch (Exception ex)
        {
            log("异常：" + ex.Message);
            return "失败：" + ex.Message;
        }
        finally
        {
            if (held)
            {
                try { mtx.ReleaseMutex(); } catch { }
            }
            if (mtx != null) { try { mtx.Dispose(); } catch { } }
        }
    }
}

public static class PcieTrainTask
{
    public const string TaskName = "40HX Control Panel PCIe AutoTrain";

    static string Run(string args)
    {
        int code;
        return Run(args, out code);
    }

    static string Run(string args, out int exitCode)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"));
        psi.Arguments = args;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        using (var p = Process.Start(psi))
        {
            string o = p.StandardOutput.ReadToEnd();
            string e = p.StandardError.ReadToEnd();
            p.WaitForExit();
            exitCode = p.ExitCode;
            return (o + e).Trim();
        }
    }

    public static bool Exists()
    {
        try
        {
            int code;
            string o = Run("/Query /TN \"" + TaskName + "\"", out code);
            return code == 0 && o.IndexOf(TaskName, StringComparison.OrdinalIgnoreCase) >= 0;
        }
        catch { return false; }
    }

    public static void Create(string exePath)
    {
        string user = System.Security.SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string exe = System.Security.SecurityElement.Escape(exePath);
        string dir = System.Security.SecurityElement.Escape(Path.GetDirectoryName(exePath));
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
            "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
            "  <RegistrationInfo><Description>40HX Control Panel PCIe auto train</Description></RegistrationInfo>\r\n" +
            "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + user + "</UserId><Delay>PT40S</Delay></LogonTrigger></Triggers>\r\n" +
            "  <Principals><Principal id=\"Author\"><UserId>" + user + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
            "  <Settings>\r\n" +
            "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
            "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
            "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
            "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
            "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
            "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
            "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
            "    <Enabled>true</Enabled>\r\n" +
            "    <Hidden>false</Hidden>\r\n" +
            "    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n" +
            "    <WakeToRun>false</WakeToRun>\r\n" +
            "    <ExecutionTimeLimit>PT3M</ExecutionTimeLimit>\r\n" +
            "    <Priority>7</Priority>\r\n" +
            "  </Settings>\r\n" +
            "  <Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><Arguments>--pcie-autotrain</Arguments><WorkingDirectory>" + dir + "</WorkingDirectory></Exec></Actions>\r\n" +
            "</Task>";
        string tmp = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmp, xml, new UnicodeEncoding(false, true));
            int code;
            string outp = Run("/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F", out code);
            if (code != 0 || !Exists()) throw new Exception("创建登录训练任务失败: " + outp);
            string check = Run("/Query /TN \"" + TaskName + "\" /XML", out code);
            if (code != 0 ||
                check.IndexOf("<Arguments>--pcie-autotrain</Arguments>", StringComparison.Ordinal) < 0 ||
                check.IndexOf("<Command>" + exe + "</Command>", StringComparison.Ordinal) < 0 ||
                check.IndexOf("<WorkingDirectory>" + dir + "</WorkingDirectory>", StringComparison.Ordinal) < 0 ||
                check.IndexOf("<Delay>PT40S</Delay>", StringComparison.Ordinal) < 0 ||
                check.IndexOf("<LogonTrigger>", StringComparison.Ordinal) < 0 ||
                check.IndexOf("<RunLevel>HighestAvailable</RunLevel>", StringComparison.Ordinal) < 0)
                throw new Exception("登录训练任务写入后回读校验失败（动作/路径/延迟不匹配）");
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }
    }

    public static void Delete()
    {
        int code;
        string outp = Run("/Delete /TN \"" + TaskName + "\" /F", out code);
        if (Exists()) throw new Exception("删除登录训练任务失败: " + outp);
    }
}

public class MainForm : Form
{
    readonly float dpiScale;
    public int S(int v) { return (int)Math.Round(v * dpiScale); }
    public Rectangle R(int x, int y, int w, int h) { return new Rectangle(S(x), S(y), S(w), S(h)); }

    Label lblName, lblPower, lblTemp, lblFan, lblClock, lblMem, lblMemClk, lblUtil, lblDraw, lblStripe;
    TrackBar trkPower, trkFan, trkGfx;
    NumericUpDown numPower, numFan, numGfx;
    TextBox txtLog;
    Button btnBurn, btnFan;
    CheckBox chkGfxFixed, chkFanFixed, chkKeep;
    Burner burner = new Burner();
    FanFloorKeeper fanKeeper = new FanFloorKeeper();
    System.Windows.Forms.Timer timer;
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    PanelConfig config = new PanelConfig();
    int plMin = 125, plMax = 220;
    int fanMin = 0, fanMax = 100;
    int maxGfx = 2100;
    bool loading = true;
    bool initialized = false;
    bool allowExit = false;
    bool startHidden = false;
    volatile bool showRequested;
    System.Windows.Forms.Timer showTimer;
    TabControl tabs;
    TabPage pageMain, pageDisplay, pageLog, pagePcie;
    ListView lvDisplay;
    Label lblDisplayRaw, lblVerdict;
    Button btnDisplayRefresh, btnDisplayCopy;
    Label lblDisplayHint;
    TextBox txtDisplayLog;
    Button btnLogCopy, btnLogClear;
    System.Windows.Forms.Timer displayTimer;
    System.Windows.Forms.Timer displayEventTimer;
    DisplayDiag.Snapshot lastDisplayReport;
    DisplayDiag.Snapshot lastDisplaySnapshot;
    volatile bool displayBusy;
    StringBuilder displayLogBuilder = new StringBuilder();
    string displayLogPath;
    string lastDisplayEventKey = "";
    const string DisplayHintText = "每 2 秒 + 显示事件刷新；仅本卡（NVIDIA）";
    const int WM_DISPLAYCHANGE = 0x007E;
    const int WM_DEVICECHANGE = 0x0219;
    const int DBT_DEVNODES_CHANGED = 0x0007;
    Button btnPcieTrain, btnPcieRefresh, btnPcieResume;
    CheckBox chkPcieAuto;
    CheckBox chkPcieGen2Only;
    Label lblPcieLink, lblPciePstate, lblPcieResult;
    TextBox txtPcieLog;
    volatile bool pcieBusy;
    bool pcieInit;

    public MainForm(bool startHidden)
    {
        this.startHidden = startHidden;
        using (var screenDc = Graphics.FromHwnd(IntPtr.Zero))
        {
            dpiScale = screenDc.DpiX / 96f;
        }
        GuiApp.LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "40hx.log");
        displayLogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "40hx-display.log");
        Text = "40HX Control Panel";
        Icon = GuiApp.LoadAppIcon(SystemInformation.IconSize.Width, SystemInformation.IconSize.Height);
        ClientSize = new Size(S(560), S(850));
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        Font = new Font("Microsoft YaHei UI", 9F);

        tabs = new TabControl { Bounds = R(0, 0, 560, 850), Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold), SizeMode = TabSizeMode.Fixed };
        tabs.ItemSize = new Size(S(130), S(34));
        pageMain = new TabPage("主面板") { Font = this.Font };
        pageMain.UseVisualStyleBackColor = true;
        pageDisplay = new TabPage("显示接口") { Font = this.Font };
        pageDisplay.UseVisualStyleBackColor = true;
        pageLog = new TabPage("连接日志") { Font = this.Font };
        pageLog.UseVisualStyleBackColor = true;
        pagePcie = new TabPage("PCIe 训练") { Font = this.Font };
        pagePcie.UseVisualStyleBackColor = true;
        tabs.TabPages.Add(pageMain);
        tabs.TabPages.Add(pageDisplay);
        tabs.TabPages.Add(pageLog);
        tabs.TabPages.Add(pagePcie);
        Controls.Add(tabs);

        var gbStatus = new GroupBox { Text = "状态", Bounds = R(12, 10, 536, 178) };
        lblName = AddLabel(gbStatus, 14, 24, 500);
        lblPower = AddLabel(gbStatus, 14, 52, 250);
        lblDraw = AddLabel(gbStatus, 280, 52, 250);
        lblFan = AddLabel(gbStatus, 14, 79, 250);
        lblTemp = AddLabel(gbStatus, 280, 79, 250);
        lblClock = AddLabel(gbStatus, 14, 106, 250);
        lblMemClk = AddLabel(gbStatus, 280, 106, 250);
        lblMem = AddLabel(gbStatus, 14, 133, 250);
        lblUtil = AddLabel(gbStatus, 280, 133, 250);
        pageMain.Controls.Add(gbStatus);

        var gbPower = new GroupBox { Text = "功耗墙", Bounds = R(12, 196, 536, 84) };
        trkPower = new TrackBar { Bounds = R(14, 30, 340, 45), TickFrequency = 5, LargeChange = 5, SmallChange = 1 };
        trkPower.ValueChanged += (s, e) => { if (!loading) numPower.Value = trkPower.Value; };
        numPower = new NumericUpDown { Bounds = R(366, 30, 70, 26), Minimum = 125, Maximum = 220, Increment = 1 };
        numPower.ValueChanged += (s, e) => { if (!loading) trkPower.Value = (int)numPower.Value; };
        var btnPower = new Button { Text = "应用", Bounds = R(448, 28, 76, 30) };
        btnPower.Click += (s, e) => Run(() =>
        {
            Core.SetPower((int)numPower.Value);
            config.PowerLimit = (int)numPower.Value;
            SaveIfKeep();
            Log("功耗墙设为 " + numPower.Value + " W");
        });
        gbPower.Controls.AddRange(new Control[] { trkPower, numPower, btnPower });
        pageMain.Controls.Add(gbPower);

        var gbFan = new GroupBox { Text = "风扇转速（自动温控 / 下限 / 固定）", Bounds = R(12, 288, 536, 104) };
        trkFan = new TrackBar { Bounds = R(14, 30, 230, 45), TickFrequency = 5, LargeChange = 5, SmallChange = 1, Minimum = 0, Maximum = 100 };
        trkFan.ValueChanged += (s, e) => { if (!loading) numFan.Value = trkFan.Value; };
        numFan = new NumericUpDown { Bounds = R(256, 30, 60, 26), Minimum = 0, Maximum = 100, Increment = 1 };
        numFan.ValueChanged += (s, e) => { if (!loading) trkFan.Value = (int)numFan.Value; };
        btnFan = new Button { Text = "应用下限", Bounds = R(324, 28, 88, 30) };
        btnFan.Click += (s, e) => Run(() =>
        {
            int pct = (int)numFan.Value;
            bool fixedMode = chkFanFixed.Checked;
            if (fixedMode && !ConfirmFanFixed(pct)) return;
            fanKeeper.Start(pct, fixedMode);
            config.FanFloor = pct;
            config.FanFixed = fixedMode;
            SaveIfKeep();
            Log(fixedMode ? "风扇固定为 " + pct + "%（高风险：不随温度自动升速）" : "风扇下限设为 " + pct + "%（自动温控可超过该值）");
            UpdateKeepTask();
        });
        var btnAuto = new Button { Text = "自动温控", Bounds = R(420, 28, 104, 30) };
        btnAuto.Click += (s, e) => Run(() =>
        {
            fanKeeper.Stop();
            Core.FanAuto();
            config.FanFloor = -1;
            config.FanFixed = false;
            chkFanFixed.Checked = false;
            SaveIfKeep();
            Log("风扇自动温控已恢复");
            UpdateKeepTask();
        });
        chkFanFixed = new CheckBox { Text = "锁定固定转速", Bounds = R(14, 72, 120, 24) };
        var lblFanWarn = new Label { Text = "高风险：固定转速不随温度自动升速，可能过热", Bounds = R(140, 74, 382, 18), ForeColor = Color.DarkRed, AutoSize = false };
        chkFanFixed.CheckedChanged += (s, e) =>
        {
            btnFan.Text = chkFanFixed.Checked ? "应用固定" : "应用下限";
        };
        gbFan.Controls.AddRange(new Control[] { trkFan, numFan, btnFan, btnAuto, chkFanFixed, lblFanWarn });
        pageMain.Controls.Add(gbFan);

        var gbClock = new GroupBox { Text = "核心频率（下限 / 固定）(MHz)", Bounds = R(12, 400, 536, 104) };
        trkGfx = new TrackBar { Bounds = R(14, 30, 230, 45), Minimum = 300, Maximum = 2100, TickFrequency = 100, LargeChange = 50, SmallChange = 10 };
        trkGfx.ValueChanged += (s, e) => { if (!loading) numGfx.Value = trkGfx.Value; };
        numGfx = new NumericUpDown { Bounds = R(256, 30, 60, 26), Minimum = 300, Maximum = 2100, Increment = 10 };
        numGfx.ValueChanged += (s, e) => { if (!loading) trkGfx.Value = (int)numGfx.Value; };
        var btnGfx = new Button { Text = "应用下限", Bounds = R(324, 28, 76, 30) };
        btnGfx.Click += (s, e) => Run(() =>
        {
            int v = (int)numGfx.Value;
            if (chkGfxFixed.Checked)
            {
                Core.LockGpuClock(v);
                Log("核心频率固定为 " + v + " MHz");
            }
            else
            {
                Core.SetGpuClockFloor(v, maxGfx);
                Log("核心频率下限设为 " + v + " MHz（上限 " + maxGfx + " MHz）");
            }
            config.CoreValue = v;
            config.CoreFixed = chkGfxFixed.Checked;
            config.CoreEnabled = true;
            SaveIfKeep();
        });
        var btnGfxReset = new Button { Text = "恢复默认", Bounds = R(408, 28, 116, 30) };
        btnGfxReset.Click += (s, e) => Run(() =>
        {
            Core.ResetGpuClock();
            config.CoreEnabled = false;
            config.CoreFixed = false;
            loading = true;
            chkGfxFixed.Checked = false;
            loading = false;
            SaveIfKeep();
            Log("核心频率已恢复默认（-rgc）");
        });
        chkGfxFixed = new CheckBox { Text = "锁定为固定频率", Bounds = R(14, 72, 140, 24) };
        chkGfxFixed.CheckedChanged += (s, e) => { btnGfx.Text = chkGfxFixed.Checked ? "应用固定" : "应用下限"; };
        var lblGfxHint = new Label { Text = "作用：缓解低功耗档位切换造成的闪屏/顿挫；建议 900", Bounds = R(160, 74, 364, 18), ForeColor = SystemColors.GrayText, AutoSize = false };
        gbClock.Controls.AddRange(new Control[] { trkGfx, numGfx, btnGfx, btnGfxReset, chkGfxFixed, lblGfxHint });
        pageMain.Controls.Add(gbClock);

        var gbStripe = new GroupBox { Text = "显存恒频 7001 MHz（V19 补丁）", Bounds = R(12, 512, 536, 102) };
        lblStripe = AddLabel(gbStripe, 14, 22, 500);
        var btnStripeApply = new Button { Text = "应用 7001 MHz", Bounds = R(14, 48, 140, 28) };
        btnStripeApply.Click += (s, e) => Run(() =>
        {
            if (MessageBox.Show("切换 DEVID、运行一键解锁或升级驱动前，必须先点『撤销补丁』并重启。\r\n\r\n确定现在应用 V19 显存恒频补丁？", "确认应用 V19", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            bool changed;
            string msg = Core.ApplyStripeFix(out changed);
            Log(msg);
            RefreshStripeStatus();
            if (changed) MessageBox.Show("已写入注册表 vbios。\r\n需重启驱动/冷启动后显存频率才会变为 7001。\r\n切换 DEVID/一键解锁/升级驱动前请先撤销。", "显存恒频", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else MessageBox.Show(msg, "显存恒频", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
        var btnStripeUndo = new Button { Text = "撤销补丁", Bounds = R(164, 48, 110, 28) };
        btnStripeUndo.Click += (s, e) => Run(() =>
        {
            bool changed;
            string msg = Core.UndoStripeFix(out changed);
            Log(msg);
            RefreshStripeStatus();
            if (changed) MessageBox.Show("已还原注册表 vbios。\r\n需重启驱动/冷启动后生效。", "显存恒频", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else MessageBox.Show(msg, "显存恒频", MessageBoxButtons.OK, MessageBoxIcon.Information);
        });
        var lblStripeHint = new Label { Text = "作用：高刷显存跳频白条纹，需重启", Bounds = R(294, 50, 230, 20), ForeColor = SystemColors.GrayText, AutoSize = false };
        var lblStripeWarn = new Label { Text = "切换 DEVID / 一键解锁 / 升级驱动前，请先点『撤销补丁』并重启", Bounds = R(14, 80, 500, 18), ForeColor = Color.DarkRed, AutoSize = false };
        gbStripe.Controls.AddRange(new Control[] { lblStripe, btnStripeApply, btnStripeUndo, lblStripeHint, lblStripeWarn });
        pageMain.Controls.Add(gbStripe);

        btnBurn = new Button { Text = "满载测试", Bounds = R(12, 622, 150, 30) };
        btnBurn.Click += (s, e) => ToggleBurn();
        var btnRefresh = new Button { Text = "刷新", Bounds = R(448, 622, 76, 30) };
        btnRefresh.Click += (s, e) => RefreshStatus();
        chkKeep = new CheckBox { Text = "开机保持（风扇下限/固定才需后台）", Bounds = R(170, 624, 260, 24) };
        chkKeep.CheckedChanged += (s, e) => { if (!loading) { if (chkKeep.Checked) EnableKeep(); else DisableKeep(); } };
        pageMain.Controls.AddRange(new Control[] { btnBurn, btnRefresh, chkKeep });

        var gbLog = new GroupBox { Text = "日志", Bounds = R(12, 660, 536, 120) };
        txtLog = new TextBox { Bounds = R(14, 20, 506, 88), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
        gbLog.Controls.Add(txtLog);
        pageMain.Controls.Add(gbLog);

        BuildDisplayPage();
        BuildPciePage();
        Load += (s, e) => Init();
        timer = new System.Windows.Forms.Timer { Interval = 2000 };
        timer.Tick += (s, e) =>
        {
            if (!Visible) return;
            if (tabs.SelectedTab == pageMain) RefreshStatus();
            else if (tabs.SelectedTab == pagePcie) RefreshPcieStatus();
        };
        timer.Start();
        displayTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        displayTimer.Tick += (s, e) => { if (Visible) RefreshDisplayAsync(); };
        displayTimer.Start();
        displayEventTimer = new System.Windows.Forms.Timer { Interval = 700 };
        displayEventTimer.Tick += (s, e) =>
        {
            if (!Visible) { displayEventTimer.Stop(); return; }
            if (displayBusy) return;
            displayEventTimer.Stop();
            RefreshDisplayAsync();
        };
        tabs.SelectedIndexChanged += (s, e) =>
        {
            if (tabs.SelectedTab == pageMain) RefreshStatus();
            else if (tabs.SelectedTab == pagePcie) RefreshPcieStatus();
            else RefreshDisplayAsync();
        };
        showTimer = new System.Windows.Forms.Timer { Interval = 300 };
        showTimer.Tick += (s, e) => { if (showRequested) { showRequested = false; ShowPanel(); } };
        showTimer.Start();
        VisibleChanged += (s, e) =>
        {
            if (Visible)
            {
                if (!timer.Enabled) timer.Start();
                if (!displayTimer.Enabled) displayTimer.Start();
                if (tabs.SelectedTab == pageMain) RefreshStatus();
                else if (tabs.SelectedTab == pagePcie) RefreshPcieStatus();
                RefreshDisplayAsync();
            }
            else
            {
                timer.Stop();
                displayTimer.Stop();
                if (displayEventTimer != null) displayEventTimer.Stop();
            }
        };
        burner.Message += (m) => { try { if (IsHandleCreated) BeginInvoke(new Action(() => Log(m))); } catch { } };
        fanKeeper.Message += (m) => { try { if (IsHandleCreated) BeginInvoke(new Action(() => Log(m))); } catch { } };
        FormClosing += (s, e) =>
        {
            if (pcieBusy && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing && e.CloseReason != CloseReason.ApplicationExitCall)
            {
                e.Cancel = true;
                try { MessageBox.Show(this, "PCIe 训练进行中，请等待完成后再退出。", "40HX Control Panel", MessageBoxButtons.OK, MessageBoxIcon.Information); } catch { }
                return;
            }
            if (!allowExit && chkKeep.Checked && fanKeeper.IsRunning && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing && e.CloseReason != CloseReason.ApplicationExitCall)
            {
                e.Cancel = true;
                Hide();
                if (tray != null) { try { tray.ShowBalloonTip(2000, "40HX Control Panel", "已最小化到托盘，风扇设置仍生效", ToolTipIcon.Info); } catch { } }
                return;
            }
            burner.Stop();
            displayTimer.Stop();
            if (displayEventTimer != null) displayEventTimer.Stop();
            try { fanKeeper.Stop(); } catch { }
            if (tray != null) { try { tray.Visible = false; tray.Dispose(); } catch { } tray = null; }
            if (trayMenu != null) { try { trayMenu.Dispose(); } catch { } trayMenu = null; }
        };
    }

    bool ConfirmFanFixed(int pct)
    {
        return MessageBox.Show("高风险：固定转速不会随温度自动升速，温度升高时可能过热。\r\n\r\n确定将风扇固定为 " + pct + "% 吗？", "高风险：固定风扇转速", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
    }

    void ToggleBurn()
    {
        if (burner.IsRunning)
        {
            burner.Stop();
            btnBurn.Text = "满载测试";
            Log("已停止满载测试");
        }
        else
        {
            burner.Start();
            btnBurn.Text = "停止满载";
            Log("开始满载测试：GPU 将跑满，观察温度和功耗");
        }
    }

    void BuildDisplayPage()
    {
        var gbTable = new GroupBox { Text = "接口状态与 Windows 显示路径（实时）", Bounds = R(12, 8, 536, 332) };
        lvDisplay = new ListView
        {
            Bounds = R(14, 22, 506, 280),
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            MultiSelect = false,
            HideSelection = true,
            TabStop = false
        };
        lvDisplay.Columns.Add("项目", S(100));
        lvDisplay.Columns.Add("J1（DP，0x400）", S(193));
        lvDisplay.Columns.Add("J5（DVI/HDMI，0x100）", S(193));
        AddDisplayRow("解锁");
        AddDisplayRow("输出");
        AddDisplayRow("连接");
        AddDisplayRow("协议");
        AddDisplayRow("显示器");
        AddDisplayRow("EDID");
        AddDisplayRow("分辨率");
        AddDisplayRow("刷新率");
        AddDisplayRow("像素时钟");
        AddDisplayRow("色彩");
        AddDisplayRow("扫描");
        AddDisplayRow("DP 链路");
        AddDisplayRow("AUX 辅助通道");
        AddDisplayRow("握手");
        gbTable.Controls.Add(lvDisplay);
        lblDisplayRaw = new Label { Bounds = R(14, 308, 506, 20), AutoSize = false, Text = "..." };
        gbTable.Controls.Add(lblDisplayRaw);
        pageDisplay.Controls.Add(gbTable);

        var gbVerdict = new GroupBox { Text = "诊断提示", Bounds = R(12, 348, 536, 142) };
        lblVerdict = new Label { Bounds = R(14, 22, 506, 110), AutoSize = false, Text = "读取中..." };
        gbVerdict.Controls.Add(lblVerdict);
        pageDisplay.Controls.Add(gbVerdict);

        btnDisplayRefresh = new Button { Text = "刷新", Bounds = R(12, 498, 100, 30) };
        btnDisplayRefresh.Click += (s, e) => RefreshDisplayAsync();
        btnDisplayCopy = new Button { Text = "复制诊断+日志", Bounds = R(118, 498, 130, 30) };
        btnDisplayCopy.Click += (s, e) => CopyDisplayReport();
        lblDisplayHint = new Label { Bounds = R(256, 504, 292, 20), AutoSize = false, ForeColor = SystemColors.GrayText, Text = DisplayHintText };
        pageDisplay.Controls.AddRange(new Control[] { btnDisplayRefresh, btnDisplayCopy, lblDisplayHint });

        var gbNotes = new GroupBox { Text = "怎么看这张表 / 提示", Bounds = R(12, 536, 536, 250) };
        var lblNotes = new Label { Bounds = R(14, 22, 506, 218), AutoSize = false, Text = DisplayDiag.Notes };
        gbNotes.Controls.Add(lblNotes);
        pageDisplay.Controls.Add(gbNotes);

        pageLog.Padding = new Padding(S(10), S(8), S(10), S(8));
        txtDisplayLog = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White, Dock = DockStyle.Fill };
        var logBottom = new Panel { Dock = DockStyle.Bottom, Height = S(40) };
        btnLogCopy = new Button { Text = "复制日志", Bounds = R(0, 4, 110, 30) };
        btnLogCopy.Click += (s, e) => CopyDisplayLog();
        btnLogClear = new Button { Text = "清空日志", Bounds = R(118, 4, 110, 30) };
        btnLogClear.Click += (s, e) => ClearDisplayLog();
        var lblLogHint = new Label { Text = "事件 + 每 2 秒；只追加变化", Bounds = R(238, 10, 292, 20), AutoSize = false, ForeColor = SystemColors.GrayText };
        logBottom.Controls.AddRange(new Control[] { btnLogCopy, btnLogClear, lblLogHint });
        pageLog.Controls.Add(txtDisplayLog);
        pageLog.Controls.Add(logBottom);
    }

    void BuildPciePage()
    {
        var gbPurpose = new GroupBox { Text = "作用（解决什么问题）", Bounds = R(12, 8, 536, 100) };
        var lblPurpose = new Label { Bounds = R(14, 22, 506, 70), AutoSize = false, Text = "重启、登录或睡眠唤醒后，40HX 的 PCIe 链路可能掉回 Gen1，导致显卡与主板间传输变慢。\r\n这里把链路重新训练到本机最高 Gen3 或 Gen2，再恢复 P0；不改驱动、VBIOS、EFI。\r\n登录后可自动训练；睡眠唤醒后如掉速，点一次『立即训练』即可。" };
        gbPurpose.Controls.Add(lblPurpose);
        pagePcie.Controls.Add(gbPurpose);

        var gbLink = new GroupBox { Text = "PCIe 链路", Bounds = R(12, 114, 536, 132) };
        lblPcieLink = new Label { Bounds = R(14, 24, 506, 22), AutoSize = false, Text = "链路状态：读取中…" };
        lblPciePstate = new Label { Bounds = R(14, 50, 506, 22), AutoSize = false, Text = "P-State：—" };
        var lblLinkHint = new Label { Bounds = R(14, 78, 506, 44), AutoSize = false, ForeColor = SystemColors.GrayText, Text = "说明：空闲时 nvidia-smi 可能显示 Gen1（省电降速），属正常；这里显示训练后的链路状态。" };
        gbLink.Controls.AddRange(new Control[] { lblPcieLink, lblPciePstate, lblLinkHint });
        pagePcie.Controls.Add(gbLink);

        var gbTrain = new GroupBox { Text = "PCIe 训练（P8 法）", Bounds = R(12, 252, 536, 184) };
        btnPcieTrain = new Button { Text = "立即训练", Bounds = R(14, 28, 130, 32) };
        btnPcieTrain.Click += (s, e) => TrainPcie();
        btnPcieRefresh = new Button { Text = "刷新", Bounds = R(152, 28, 76, 32) };
        btnPcieRefresh.Click += (s, e) => RefreshPcieStatus();
        btnPcieResume = new Button { Text = "解除暂停", Bounds = R(236, 28, 90, 32) };
        btnPcieResume.Click += (s, e) => ClearPciePause();
        lblPcieResult = new Label { Bounds = R(14, 68, 506, 22), AutoSize = false, AutoEllipsis = true, Text = "上次结果：—" };
        chkPcieAuto = new CheckBox { Text = "登录后自动训练 PCIe 链路", Bounds = R(14, 98, 230, 24) };
        chkPcieAuto.CheckedChanged += (s, e) => PcieAutoChanged();
        chkPcieGen2Only = new CheckBox { Text = "只训练到 Gen2（Gen3 不稳时勾选）", Bounds = R(250, 98, 270, 24) };
        chkPcieGen2Only.CheckedChanged += (s, e) => PcieGen2Changed();
        var lblTrainHint = new Label { Bounds = R(14, 126, 506, 44), AutoSize = false, ForeColor = SystemColors.GrayText, Text = "训练约 3~5 秒，期间短暂降频、桌面可能卡一下；结束自动恢复 P0。请求失败会写暂停标记，彻底断电后点『解除暂停』。" };
        gbTrain.Controls.AddRange(new Control[] { btnPcieTrain, btnPcieRefresh, btnPcieResume, lblPcieResult, chkPcieAuto, chkPcieGen2Only, lblTrainHint });
        pagePcie.Controls.Add(gbTrain);

        var gbPcieLog = new GroupBox { Text = "训练日志", Bounds = R(12, 444, 536, 336) };
        txtPcieLog = new TextBox { Bounds = R(14, 22, 506, 300), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
        gbPcieLog.Controls.Add(txtPcieLog);
        pagePcie.Controls.Add(gbPcieLog);
    }

    void RefreshPcieStatus()
    {
        if (pcieBusy) return;
        try
        {
            var s = PcieTrain.Collect();
            if (!s.Ok)
            {
                lblPcieLink.Text = "链路状态：读取失败（" + s.Error + "）";
                lblPciePstate.Text = "P-State：读不到";
            }
            else
            {
                lblPcieLink.Text = "链路状态：Gen" + s.Gen + " x" + s.Lanes + "（" + s.Rate + " MT/s）" + (s.MaxGen > 0 ? "；最高 Gen" + s.MaxGen : "；最高读不到");
                lblPciePstate.Text = "P-State：" + (string.IsNullOrEmpty(s.PState) ? "读不到" : s.PState);
            }
            int target = PcieTrain.TargetFor(s.MaxGen, chkPcieGen2Only.Checked);
            btnPcieTrain.Text = target > 0 ? "立即训练 Gen" + target : "立即训练";
        }
        catch (Exception ex) { lblPcieLink.Text = "链路状态：读取失败（" + ex.Message + "）"; }
        string last = PcieTrain.LoadLastResult();
        lblPcieResult.Text = "上次结果：" + (string.IsNullOrEmpty(last) ? "—" : last);
    }

    void TrainPcie()
    {
        if (pcieBusy) return;
        if (!Core.IsAdmin())
        {
            MessageBox.Show(this, "需要管理员权限才能训练 PCIe 链路。", "PCIe 训练", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        string paused = PcieTrain.PauseText();
        if (paused != "")
        {
            MessageBox.Show(this, "PCIe 请求已暂停：\r\n" + paused + "\r\n\r\n请先彻底断开显卡电源；确认恢复后点『解除暂停』再训练。", "PCIe 训练", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (MessageBox.Show(this,
            "即将把显卡临时压到 P8，并按当前目标训练 PCIe 链路（本机最高 Gen3 时到 Gen3；最高 Gen2 或勾选『只训练到 Gen2』时只到 Gen2），结束后恢复 P0。\r\n\r\n训练约 3~5 秒，期间显卡降频、桌面可能短暂卡顿。部分平台可能掉卡或蓝屏（有先例）。\r\n\r\n请确认当前没有满载测试、游戏或挖矿在运行。\r\n\r\n继续？",
            "训练 PCIe 链路", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        bool gen2Only = chkPcieGen2Only.Checked;
        pcieBusy = true;
        btnPcieTrain.Enabled = false;
        btnPcieRefresh.Enabled = false;
        btnPcieResume.Enabled = false;
        chkPcieAuto.Enabled = false;
        chkPcieGen2Only.Enabled = false;
        lblPcieResult.Text = "上次结果：训练中…";
        txtPcieLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  开始训练\r\n");
        var worker = new Thread(() =>
        {
            string result;
            try { result = PcieTrain.Train(OnPcieLog, gen2Only); }
            catch (Exception ex) { result = "失败：" + ex.Message; }
            try { OnPcieLog("结果：" + result); } catch { }
            try
            {
                BeginInvoke(new Action(() =>
                {
                    pcieBusy = false;
                    btnPcieTrain.Enabled = true;
                    btnPcieRefresh.Enabled = true;
                    btnPcieResume.Enabled = true;
                    chkPcieAuto.Enabled = true;
                    chkPcieGen2Only.Enabled = true;
                    lblPcieResult.Text = "上次结果：" + result;
                    RefreshPcieStatus();
                }));
            }
            catch { pcieBusy = false; }
        });
        worker.IsBackground = false;
        worker.Start();
    }

    void OnPcieLog(string s)
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<string>(OnPcieLog), s); } catch { }
            return;
        }
        if (txtPcieLog != null) txtPcieLog.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + s + "\r\n");
        try { File.AppendAllText(GuiApp.LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  PCIe " + s + "\r\n", Encoding.UTF8); } catch { }
    }

    void PcieAutoChanged()
    {
        if (pcieInit || loading) return;
        try
        {
            if (chkPcieAuto.Checked)
            {
                PcieTrainTask.Create(Application.ExecutablePath);
                Log("已启用登录后自动训练 PCIe 链路（登录后 40 秒）");
            }
            else
            {
                PcieTrainTask.Delete();
                Log("已取消登录后自动训练 PCIe 链路");
            }
        }
        catch (Exception ex)
        {
            Log("设置登录后自动训练失败: " + ex.Message);
            pcieInit = true;
            chkPcieAuto.Checked = !chkPcieAuto.Checked;
            pcieInit = false;
            MessageBox.Show(this, "设置登录后自动训练失败：" + ex.Message, "PCIe 自动训练", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void PcieGen2Changed()
    {
        if (pcieInit || loading) return;
        bool want = chkPcieGen2Only.Checked;
        bool old = config.PcieGen2Only;
        config.PcieGen2Only = want;
        try
        {
            config.Save();
            Log(config.PcieGen2Only ? "PCIe 训练目标：只到 Gen2" : "PCIe 训练目标：自动（按最高能力）");
        }
        catch (Exception ex)
        {
            Log("保存 PCIe 训练目标失败: " + ex.Message);
            config.PcieGen2Only = old;
            pcieInit = true;
            chkPcieGen2Only.Checked = old;
            pcieInit = false;
            MessageBox.Show(this, "保存 PCIe 训练目标失败：" + ex.Message, "PCIe 训练", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        RefreshPcieStatus();
    }

    void ClearPciePause()
    {
        if (pcieBusy) return;
        string paused = PcieTrain.PauseText();
        if (paused == "")
        {
            MessageBox.Show(this, "当前没有 PCIe 暂停标记。", "PCIe 训练", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show(this,
            "检测到暂停记录：\r\n" + paused + "\r\n\r\n只有在已彻底断开显卡电源（关机断电/冷启动）后才能解除；否则再次请求可能掉卡或蓝屏。\r\n\r\n确定解除暂停标记吗？",
            "解除 PCIe 暂停", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        try
        {
            PcieTrain.ClearPauses();
            Log("已解除 PCIe 暂停标记");
            RefreshPcieStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "解除暂停失败：" + ex.Message, "解除 PCIe 暂停", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void AddDisplayRow(string name)
    {
        var item = new ListViewItem(name);
        item.SubItems.Add("—");
        item.SubItems.Add("—");
        item.UseItemStyleForSubItems = false;
        lvDisplay.Items.Add(item);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_DISPLAYCHANGE || (m.Msg == WM_DEVICECHANGE && m.WParam.ToInt64() == DBT_DEVNODES_CHANGED))
            DisplayEnvironmentChanged();
    }

    void DisplayEnvironmentChanged()
    {
        if (!IsHandleCreated || !Visible || displayEventTimer == null) return;
        RefreshDisplayAsync();
        displayEventTimer.Stop();
        displayEventTimer.Start();
    }

    void RefreshDisplayAsync()
    {
        if (displayBusy || !IsHandleCreated) return;
        displayBusy = true;
        ThreadPool.QueueUserWorkItem(delegate(object state)
        {
            DisplayDiag.Snapshot snap = null;
            string err = null;
            try { snap = DisplayDiag.Collect(); }
            catch (Exception ex) { err = ex.Message; }
            try
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(new Action(delegate
                    {
                        displayBusy = false;
                        if (err != null)
                        {
                            lblVerdict.Text = "诊断读取失败：" + err;
                            lblVerdict.ForeColor = Color.DarkRed;
                            if (lblDisplayHint != null) lblDisplayHint.Text = DisplayHintText;
                            Log("显示诊断失败: " + err);
                            return;
                        }
                        lastDisplayReport = snap;
                        try { ApplyDisplayReport(snap); }
                        catch (Exception ex)
                        {
                            lblVerdict.Text = "诊断显示失败：" + ex.Message;
                            lblVerdict.ForeColor = Color.DarkRed;
                            if (lblDisplayHint != null) lblDisplayHint.Text = DisplayHintText;
                            Log("显示诊断应用失败: " + ex.Message);
                        }
                    }));
                }
                else
                {
                    displayBusy = false;
                }
            }
            catch
            {
                displayBusy = false;
            }
        });
    }

    void ApplyDisplayReport(DisplayDiag.Snapshot s)
    {
        if (!Visible) return;
        string rawBits = StripRawTime(s.RawLine);
        string key = (s.NvOk ? "1" : "0") + "|" + (s.NvOk ? "" : s.NvError) + "|" +
                     s.J1Unlocked + "|" + s.J1Active + "|" + s.J1ConnText + "|" + s.J1Protocol + "|" +
                     s.J1Monitor + "|" + s.J1Edid + "|" + s.J1PathResolution + "|" + s.J1PathRefresh + "|" +
                     s.J1PathPixelClock + "|" + s.J1PathColor + "|" + s.J1PathScan + "|" +
                     s.J1DpLink + "|" + s.J1Aux + "|" + s.J1Handshake + "|" +
                     s.J5Unlocked + "|" + s.J5Active + "|" + s.J5ConnText + "|" + s.J5Protocol + "|" +
                     s.J5Monitor + "|" + s.J5Edid + "|" + s.J5PathResolution + "|" + s.J5PathRefresh + "|" +
                     s.J5PathPixelClock + "|" + s.J5PathColor + "|" + s.J5PathScan + "|" +
                     s.J5DpLink + "|" + s.J5Aux + "|" + s.J5Handshake + "|" +
                     LogPathsText(s.PathsText) + "|" + s.Verdict + "|" + s.Severity + "|" + rawBits;
        bool changed = key != lastDisplayEventKey;
        if (!changed)
        {
            if (lblDisplayHint.Text != DisplayHintText) lblDisplayHint.Text = DisplayHintText;
            return;
        }

        lvDisplay.BeginUpdate();
        try
        {
            if (lblDisplayRaw.Text != rawBits) lblDisplayRaw.Text = rawBits;
            lblVerdict.Text = s.Verdict;
            lblVerdict.ForeColor = s.Severity >= 2 ? Color.DarkRed : (s.Severity == 1 ? Color.DarkOrange : SystemColors.ControlText);
            if (s.NvOk)
            {
                SetDisplayCell(0, 1, s.J1Unlocked ? "是" : "否");
                SetDisplayCell(0, 2, s.J5Unlocked ? "是" : "否");
                SetDisplayCellColor(0, 1, s.J1Unlocked ? Color.FromArgb(0, 176, 0) : Color.DarkRed);
                SetDisplayCellColor(0, 2, s.J5Unlocked ? Color.FromArgb(0, 176, 0) : Color.DarkRed);
                SetDisplayCell(1, 1, s.J1Active ? "是" : "否");
                SetDisplayCell(1, 2, s.J5Active ? "是" : "否");
                SetDisplayCellColor(1, 1, s.J1Active ? Color.FromArgb(0, 176, 0) : SystemColors.ControlText);
                SetDisplayCellColor(1, 2, s.J5Active ? Color.FromArgb(0, 176, 0) : SystemColors.ControlText);
            }
            else
            {
                SetDisplayCell(0, 1, "读不到");
                SetDisplayCell(0, 2, "读不到");
                SetDisplayCellColor(0, 1, Color.DarkOrange);
                SetDisplayCellColor(0, 2, Color.DarkOrange);
                SetDisplayCell(1, 1, "读不到");
                SetDisplayCell(1, 2, "读不到");
                SetDisplayCellColor(1, 1, Color.DarkOrange);
                SetDisplayCellColor(1, 2, Color.DarkOrange);
            }

            SetConnectionCell(2, 1, s.J1ConnText);
            SetConnectionCell(2, 2, s.J5ConnText);
            SetDisplayCell(3, 1, s.J1Protocol);
            SetDisplayCell(3, 2, s.J5Protocol);
            SetDisplayCell(4, 1, s.J1Monitor);
            SetDisplayCell(4, 2, s.J5Monitor);
            SetEdidCell(5, 1, s.J1Edid);
            SetEdidCell(5, 2, s.J5Edid);
            SetDisplayCell(6, 1, s.J1PathResolution);
            SetDisplayCell(6, 2, s.J5PathResolution);
            SetDisplayCell(7, 1, s.J1PathRefresh);
            SetDisplayCell(7, 2, s.J5PathRefresh);
            SetDisplayCell(8, 1, s.J1PathPixelClock);
            SetDisplayCell(8, 2, s.J5PathPixelClock);
            SetDisplayCell(9, 1, s.J1PathColor);
            SetDisplayCell(9, 2, s.J5PathColor);
            SetDisplayCell(10, 1, s.J1PathScan);
            SetDisplayCell(10, 2, s.J5PathScan);
            SetDisplayCell(11, 1, s.J1DpLink);
            SetDisplayCell(11, 2, s.J5DpLink);
            SetDisplayCell(12, 1, s.J1Aux);
            SetDisplayCell(12, 2, s.J5Aux);
            SetDisplayCellColor(12, 1, AuxColor(s.J1Aux));
            SetDisplayCellColor(12, 2, AuxColor(s.J5Aux));
            SetDisplayCell(13, 1, s.J1Handshake);
            SetDisplayCell(13, 2, s.J5Handshake);
            SetDisplayCellColor(13, 1, HandshakeColor(s.J1Handshake));
            SetDisplayCellColor(13, 2, HandshakeColor(s.J5Handshake));
            lblDisplayHint.Text = DisplayHintText;
        }
        finally
        {
            lvDisplay.EndUpdate();
        }

        DisplayDiag.Snapshot previous = lastDisplaySnapshot;
        bool initial = previous == null;
        string title = initial ? "开始监测（初始状态）" : "状态变化（仅变化项）";
        StringBuilder entry = new StringBuilder();
        if (displayLogBuilder.Length > 0)
        {
            string existing = displayLogBuilder.ToString();
            if (!existing.EndsWith("\r\n\r\n")) entry.Append("\r\n");
        }
        entry.Append("■ ").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append("  ").Append(title).Append("\r\n\r\n");

        if (initial)
        {
            AppendLogPortFull(entry, "J1（DP，位 0x400）",
                LogBool(s.NvOk, s.J1Unlocked), LogBool(s.NvOk, s.J1Active),
                s.J1ConnText, s.J1Protocol, s.J1Monitor, s.J1Edid,
                "DP 链路", s.J1DpLink, s.J1Aux, s.J1Handshake);
            AppendLogPortFull(entry, "J5（DVI/HDMI，位 0x100）",
                LogBool(s.NvOk, s.J5Unlocked), LogBool(s.NvOk, s.J5Active),
                s.J5ConnText, s.J5Protocol, s.J5Monitor, s.J5Edid,
                "", s.J5DpLink, s.J5Aux, s.J5Handshake);
            AppendLogPathsFull(entry, s.PathsText);
            entry.Append(rawBits).Append("\r\n\r\n");
            if (s.Severity > 0) AppendLogVerdict(entry, s.Verdict);
        }
        else
        {
            int bodyStart = entry.Length;
            AppendLogPortDelta(entry, "J1（DP，位 0x400）", previous, s, true);
            AppendLogPortDelta(entry, "J5（DVI/HDMI，位 0x100）", previous, s, false);
            AppendLogPathChanges(entry, previous.PathsText, s.PathsText);
            if (StripRawTime(previous.RawLine) != rawBits)
                entry.Append(rawBits).Append("\r\n\r\n");
            if (entry.Length == bodyStart)
            {
                if (s.Verdict != previous.Verdict)
                    AppendLogVerdict(entry, s.Verdict);
                else if (s.Severity != previous.Severity)
                    entry.Append("提示等级: ").Append(SeverityText(previous.Severity)).Append(" → ").Append(SeverityText(s.Severity)).Append("\r\n\r\n");
                else
                    entry.Append("状态文本已更新。\r\n\r\n");
            }
        }

        AppendDisplayLog(entry.ToString());
        lastDisplayEventKey = key;
        lastDisplaySnapshot = s;
    }

    static string StripRawTime(string rawLine)
    {
        if (string.IsNullOrEmpty(rawLine)) return "";
        int updateAt = rawLine.IndexOf("   更新 ");
        return updateAt > 0 ? rawLine.Substring(0, updateAt) : rawLine;
    }

    static string LogBool(bool nvOk, bool value)
    {
        return nvOk ? (value ? "是" : "否") : "读不到";
    }

    static string SeverityText(int severity)
    {
        if (severity >= 2) return "警告";
        if (severity == 1) return "注意";
        return "正常";
    }

    static void AppendLogChange(StringBuilder b, string label, string before, string after)
    {
        if (before == after) return;
        b.Append("  ").Append(label).Append(": ").Append(before).Append(" → ").Append(after).Append("\r\n");
    }

    static void AppendLogPortFull(StringBuilder entry, string title, string unlock, string output,
        string conn, string protocol, string monitor, string edid, string linkLabel, string link, string aux, string handshake)
    {
        entry.Append(title).Append("\r\n");
        entry.Append("  解锁: ").Append(unlock).Append("\r\n");
        entry.Append("  输出: ").Append(output).Append("\r\n");
        entry.Append("  连接: ").Append(conn).Append("\r\n");
        if (protocol != "—") entry.Append("  协议: ").Append(protocol).Append("\r\n");
        if (monitor != "—") entry.Append("  显示器: ").Append(monitor).Append("\r\n");
        if (edid != "—") entry.Append("  EDID: ").Append(edid).Append("\r\n");
        if (!string.IsNullOrEmpty(linkLabel) && link != "—")
            entry.Append("  ").Append(linkLabel).Append(": ").Append(link).Append("\r\n");
        if (aux != "—") entry.Append("  AUX: ").Append(aux).Append("\r\n");
        if (handshake != "—") entry.Append("  握手: ").Append(handshake).Append("\r\n");
        entry.Append("\r\n");
    }

    static void AppendLogPortDelta(StringBuilder entry, string title, DisplayDiag.Snapshot before, DisplayDiag.Snapshot after, bool j1)
    {
        StringBuilder b = new StringBuilder();
        AppendLogChange(b, "解锁", LogBool(before.NvOk, j1 ? before.J1Unlocked : before.J5Unlocked), LogBool(after.NvOk, j1 ? after.J1Unlocked : after.J5Unlocked));
        AppendLogChange(b, "输出", LogBool(before.NvOk, j1 ? before.J1Active : before.J5Active), LogBool(after.NvOk, j1 ? after.J1Active : after.J5Active));
        AppendLogChange(b, "连接", j1 ? before.J1ConnText : before.J5ConnText, j1 ? after.J1ConnText : after.J5ConnText);
        AppendLogChange(b, "协议", j1 ? before.J1Protocol : before.J5Protocol, j1 ? after.J1Protocol : after.J5Protocol);
        AppendLogChange(b, "显示器", j1 ? before.J1Monitor : before.J5Monitor, j1 ? after.J1Monitor : after.J5Monitor);
        AppendLogChange(b, "EDID", j1 ? before.J1Edid : before.J5Edid, j1 ? after.J1Edid : after.J5Edid);
        AppendLogChange(b, "DP 链路", j1 ? before.J1DpLink : before.J5DpLink, j1 ? after.J1DpLink : after.J5DpLink);
        AppendLogChange(b, "AUX", j1 ? before.J1Aux : before.J5Aux, j1 ? after.J1Aux : after.J5Aux);
        AppendLogChange(b, "握手", j1 ? before.J1Handshake : before.J5Handshake, j1 ? after.J1Handshake : after.J5Handshake);
        if (b.Length > 0)
            entry.Append(title).Append("\r\n").Append(b).Append("\r\n");
    }

    static string[] SplitLogLines(string text)
    {
        if (string.IsNullOrEmpty(text)) return new string[0];
        return text.Replace("\r\n", "\n").Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }

    static string LogPathsText(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string[] lines = SplitLogLines(text);
        bool hasPort = false;
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("J1（") || lines[i].StartsWith("J5（")) { hasPort = true; break; }
        }
        if (!hasPort) return text;
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].StartsWith("其他（")) continue;
            if (b.Length > 0) b.Append("\r\n");
            b.Append(lines[i]);
        }
        return b.Length > 0 ? b.ToString() : text;
    }

    static void AppendLogPathsFull(StringBuilder entry, string text)
    {
        string[] lines = SplitLogLines(LogPathsText(text));
        entry.Append("路径\r\n");
        if (lines.Length == 0)
        {
            entry.Append("  —\r\n\r\n");
            return;
        }
        for (int i = 0; i < lines.Length; i++)
            entry.Append("  ").Append(lines[i]).Append("\r\n");
        entry.Append("\r\n");
    }

    static void AppendLogPathChanges(StringBuilder entry, string beforeText, string afterText)
    {
        string before = LogPathsText(beforeText);
        string after = LogPathsText(afterText);
        if (before == after) return;
        string[] oldLines = SplitLogLines(before);
        string[] newLines = SplitLogLines(after);
        HashSet<string> oldSet = new HashSet<string>(oldLines);
        HashSet<string> newSet = new HashSet<string>(newLines);
        StringBuilder b = new StringBuilder();
        for (int i = 0; i < newLines.Length; i++)
            if (!oldSet.Contains(newLines[i])) b.Append("  ").Append(newLines[i]).Append("\r\n");
        for (int i = 0; i < oldLines.Length; i++)
            if (!newSet.Contains(oldLines[i])) b.Append("  已消失: ").Append(oldLines[i]).Append("\r\n");
        if (b.Length > 0)
            entry.Append("路径\r\n").Append(b).Append("\r\n");
    }

    static void AppendLogVerdict(StringBuilder entry, string verdict)
    {
        entry.Append("诊断提示:\r\n  ").Append((verdict ?? "").Replace("\r\n", "\r\n  ")).Append("\r\n\r\n");
    }

    void SetDisplayCell(int row, int col, string text)
    {
        var item = lvDisplay.Items[row].SubItems[col];
        if (item.Text != text) item.Text = text;
    }

    void SetDisplayCellColor(int row, int col, Color color)
    {
        var item = lvDisplay.Items[row].SubItems[col];
        if (item.ForeColor != color) item.ForeColor = color;
    }

    void SetConnectionCell(int row, int col, string text)
    {
        SetDisplayCell(row, col, text);
        Color color = text == "是" ? Color.FromArgb(0, 176, 0) : (text == "未知" ? Color.DarkOrange : SystemColors.ControlText);
        SetDisplayCellColor(row, col, color);
    }

    void SetEdidCell(int row, int col, string text)
    {
        SetDisplayCell(row, col, text);
        Color color = text == "已读" ? Color.FromArgb(0, 176, 0) : (text == "未读" ? Color.DarkOrange : SystemColors.ControlText);
        SetDisplayCellColor(row, col, color);
    }

    Color AuxColor(string text)
    {
        if (text == "正常") return Color.FromArgb(0, 176, 0);
        if (text == "超时" || text == "失败") return Color.DarkRed;
        if (text == "不可用") return Color.DarkOrange;
        return SystemColors.ControlText;
    }

    Color HandshakeColor(string text)
    {
        if (text == null) return SystemColors.ControlText;
        if (text.IndexOf("失败") >= 0 || text.IndexOf("超时") >= 0 || text.IndexOf("未完成") >= 0 ||
            text.IndexOf("读不到") >= 0 || text.IndexOf("未锁") >= 0 || text.IndexOf("训练中") >= 0)
            return Color.DarkRed;
        if (text.IndexOf("已训练") >= 0 || text.IndexOf("已锁定") >= 0) return Color.FromArgb(0, 176, 0);
        if (text.IndexOf("不可用") >= 0) return Color.DarkOrange;
        return SystemColors.ControlText;
    }

    void CopyDisplayReport()
    {
        if (lastDisplayReport == null) return;
        try
        {
            string text = lastDisplayReport.ReportText;
            if (displayLogBuilder.Length > 0)
                text += "\r\n连接日志:\r\n" + displayLogBuilder.ToString();
            Clipboard.SetText(text);
            lblDisplayHint.Text = "已复制诊断+连接日志到剪贴板";
        }
        catch (Exception ex)
        {
            Log("复制诊断失败: " + ex.Message);
        }
    }

    void LoadDisplayLog()
    {
        try
        {
            if (!File.Exists(displayLogPath)) return;
            string text = File.ReadAllText(displayLogPath, Encoding.UTF8);
            if (text.Length > 16000) text = text.Substring(text.Length - 16000);
            displayLogBuilder.Length = 0;
            displayLogBuilder.Append(text);
            if (txtDisplayLog != null)
            {
                txtDisplayLog.Text = displayLogBuilder.ToString();
                txtDisplayLog.SelectionStart = txtDisplayLog.TextLength;
                txtDisplayLog.ScrollToCaret();
            }
        }
        catch (Exception ex)
        {
            Log("读取连接日志失败: " + ex.Message);
        }
    }

    void AppendDisplayLog(string text)
    {
        displayLogBuilder.Append(text);
        bool trimmed = false;
        if (displayLogBuilder.Length > 24000)
        {
            displayLogBuilder.Remove(0, displayLogBuilder.Length - 16000);
            trimmed = true;
        }
        if (txtDisplayLog != null)
        {
            if (trimmed) txtDisplayLog.Text = displayLogBuilder.ToString();
            else txtDisplayLog.AppendText(text);
            txtDisplayLog.SelectionStart = txtDisplayLog.TextLength;
            txtDisplayLog.ScrollToCaret();
        }
        try
        {
            if (!string.IsNullOrEmpty(displayLogPath))
            {
                FileInfo fi = new FileInfo(displayLogPath);
                if (fi.Exists && fi.Length > 512 * 1024)
                {
                    string old = File.ReadAllText(displayLogPath, Encoding.UTF8);
                    string keep = old.Length > 200000 ? old.Substring(old.Length - 200000) : old;
                    File.WriteAllText(displayLogPath, keep, Encoding.UTF8);
                }
                File.AppendAllText(displayLogPath, text, Encoding.UTF8);
            }
        }
        catch (IOException)
        {
            // 日志落盘失败不影响界面显示和复制。
        }
        catch (UnauthorizedAccessException)
        {
            // 安装目录不可写时只在界面保留日志。
        }
    }

    void CopyDisplayLog()
    {
        if (displayLogBuilder.Length == 0) return;
        try
        {
            Clipboard.SetText(displayLogBuilder.ToString());
        }
        catch (Exception ex)
        {
            Log("复制连接日志失败: " + ex.Message);
        }
    }

    void ClearDisplayLog()
    {
        if (MessageBox.Show("清空连接日志（包括 40hx-display.log）？", "清空日志", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        displayLogBuilder.Length = 0;
        lastDisplayEventKey = "";
        lastDisplaySnapshot = null;
        if (txtDisplayLog != null) txtDisplayLog.Text = "";
        try
        {
            if (!string.IsNullOrEmpty(displayLogPath)) File.WriteAllText(displayLogPath, "", Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Log("清空连接日志失败: " + ex.Message);
        }
    }

    Label AddLabel(Control parent, int x, int y, int w)
    {
        var l = new Label { Bounds = R(x, y, w, 22), Text = "..." };
        parent.Controls.Add(l);
        return l;
    }

    void Init()
    {
        if (initialized) return;
        initialized = true;
        try
        {
            LoadDisplayLog();
            config = PanelConfig.Load();
            try
            {
                pcieInit = true;
                chkPcieAuto.Checked = PcieTrainTask.Exists();
                chkPcieGen2Only.Checked = config.PcieGen2Only;
            }
            catch { }
            finally { pcieInit = false; }
            try { int a, b; Core.FanRange(out a, out b); fanMin = a; fanMax = b; } catch { }
            if (fanMin < 0) fanMin = 0;
            if (fanMax > 100) fanMax = 100;
            if (fanMax < fanMin) { fanMin = 0; fanMax = 100; }
            trkFan.Minimum = fanMin; trkFan.Maximum = fanMax;
            numFan.Minimum = fanMin; numFan.Maximum = fanMax;

            RefreshStatus(resetSliders: true);

            if (!config.Keep)
            {
                int d = 900;
                d = Math.Max(300, Math.Min(maxGfx, d));
                numGfx.Value = d; trkGfx.Value = d;
            }

            loading = true;
            if (config.Keep)
            {
                if (config.PowerLimit > 0)
                {
                    int p = Math.Max(plMin, Math.Min(plMax, config.PowerLimit));
                    numPower.Value = p; trkPower.Value = p;
                }
                int cv = config.CoreValue > 0 ? config.CoreValue : 900;
                cv = Math.Max(300, Math.Min(maxGfx, cv));
                numGfx.Value = cv; trkGfx.Value = cv;
                chkGfxFixed.Checked = config.CoreFixed;
                if (config.FanFloor >= 0)
                {
                    int fv = Math.Max(fanMin, Math.Min(fanMax, config.FanFloor));
                    numFan.Value = fv; trkFan.Value = fv;
                    chkFanFixed.Checked = config.FanFixed;
                }
                else chkFanFixed.Checked = false;
                chkKeep.Checked = true;
            }
            else
            {
                chkGfxFixed.Checked = false;
                chkFanFixed.Checked = false;
                chkKeep.Checked = false;
            }
            loading = false;

            if (config.Keep)
            {
                ApplyConfig();
                if (config.FanFloor >= 0) EnsureTray();
                RefreshStatus();
            }
            if (startHidden) EnsureTray();

            RefreshStripeStatus();
            RefreshPcieStatus();
            Log("程序已启动" + (startHidden ? "（后台）" : "") + "（管理员：" + Core.IsAdmin() + "）");
            Log("提示：修改后立即生效；重启电脑后会恢复 BIOS 默认值；勾选“开机保持”可在登录后重放。");
            if (Visible) RefreshDisplayAsync();
        }
        catch (Exception ex) { Log("初始化失败: " + ex.Message); }
        finally { loading = false; }
    }

    void ApplyConfig()
    {
        if (config.PowerLimit > 0)
        {
            try
            {
                Core.SetPower(config.PowerLimit);
                Log("开机保持：功耗墙 " + config.PowerLimit + " W");
            }
            catch (Exception ex) { Log("开机保持功耗失败: " + ex.Message); }
        }
        if (config.CoreEnabled)
        {
            try
            {
                if (config.CoreFixed)
                {
                    Core.LockGpuClock(config.CoreValue);
                    Log("开机保持：核心固定 " + config.CoreValue + " MHz");
                }
                else
                {
                    Core.SetGpuClockFloor(config.CoreValue, maxGfx);
                    Log("开机保持：核心下限 " + config.CoreValue + " MHz（上限 " + maxGfx + " MHz）");
                }
            }
            catch (Exception ex) { Log("开机保持核心失败: " + ex.Message); }
        }
        if (config.FanFloor >= 0)
        {
            try
            {
                fanKeeper.Start(config.FanFloor, config.FanFixed);
                Log("开机保持：风扇" + (config.FanFixed ? "固定 " : "下限 ") + config.FanFloor + "%");
            }
            catch (Exception ex) { Log("开机保持风扇失败: " + ex.Message); }
        }
        else
        {
            try { Core.FanAuto(); } catch { }
        }
    }

    void SaveIfKeep()
    {
        if (!config.Keep) return;
        try { config.Save(); } catch (Exception ex) { Log("保存配置失败: " + ex.Message); }
    }

    void UpdateKeepTask()
    {
        if (!config.Keep) return;
        bool resident = fanKeeper.IsRunning;
        try { KeepTask.Create(Application.ExecutablePath, resident); }
        catch (Exception ex)
        {
            Log("更新登录任务失败: " + ex.Message);
            MessageBox.Show("更新登录任务失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        if (resident) EnsureTray();
        else if (tray != null) { try { tray.Visible = false; } catch { } }
    }

    void EnableKeep()
    {
        try
        {
            loading = true;
            int p = (int)numPower.Value;
            int c = (int)numGfx.Value;
            int f = (int)numFan.Value;
            bool fanFixed = chkFanFixed.Checked;
            bool fanOn = fanKeeper.IsRunning || fanFixed;
            if (fanFixed && !ConfirmFanFixed(f))
            {
                loading = false;
                loading = true;
                chkKeep.Checked = false;
                loading = false;
                return;
            }
            Core.SetPower(p);
            if (chkGfxFixed.Checked) Core.LockGpuClock(c); else Core.SetGpuClockFloor(c, maxGfx);
            if (fanOn) fanKeeper.Start(f, fanFixed);
            else Core.FanAuto();
            config.Keep = true;
            config.PowerLimit = p;
            config.CoreValue = c;
            config.CoreFixed = chkGfxFixed.Checked;
            config.CoreEnabled = true;
            config.FanFloor = fanOn ? f : -1;
            config.FanFixed = fanOn && fanFixed;
            config.Save();
            KeepTask.Create(Application.ExecutablePath, fanOn);
            if (fanOn) EnsureTray();
            else if (tray != null) { try { tray.Visible = false; } catch { } }
            loading = false;
            Log("开机保持已启用：功耗墙 " + p + " W，核心" + (config.CoreFixed ? "固定 " : "下限 ") + c + " MHz，" + (fanOn ? "风扇" + (fanFixed ? "固定 " : "下限 ") + f + "%（后台常驻）" : "风扇自动温控（登录时一次性应用，不常驻）"));
            RefreshStatus();
        }
        catch (Exception ex)
        {
            loading = false;
            try { KeepTask.Delete(); } catch { }
            try { config.Keep = false; config.Save(); } catch { }
            loading = true; chkKeep.Checked = false; loading = false;
            Log("开机保持启用失败: " + ex.Message);
            MessageBox.Show(ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    void DisableKeep()
    {
        try { KeepTask.Delete(); } catch (Exception ex) { Log("删除登录任务失败: " + ex.Message); }
        config.Keep = false;
        try { config.Save(); } catch (Exception ex) { Log("保存配置失败: " + ex.Message); }
        if (tray != null) { try { tray.Visible = false; } catch { } }
        Log("开机保持已关闭（当前设置保留到程序退出/重启）");
    }

    void RefreshStripeStatus()
    {
        try { lblStripe.Text = Core.StripeStatus(); }
        catch (Exception ex) { lblStripe.Text = "V19 状态读取失败: " + ex.Message; }
    }

    void EnsureTray()
    {
        if (tray == null)
        {
            tray = new NotifyIcon();
            tray.Icon = GuiApp.LoadAppIcon(SystemInformation.SmallIconSize.Width, SystemInformation.SmallIconSize.Height);
            if (tray.Icon == null) tray.Icon = SystemIcons.Application;
            tray.Text = "40HX Control Panel";
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("打开控制面板", null, (s, e) => ShowPanel());
            trayMenu.Items.Add("退出", null, (s, e) => { allowExit = true; Close(); });
            tray.ContextMenuStrip = trayMenu;
            tray.DoubleClick += (s, e) => ShowPanel();
        }
        tray.Visible = true;
    }

    public void ShowPanel()
    {
        try
        {
            ShowInTaskbar = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }
        catch { }
    }

    public void RequestShow()
    {
        showRequested = true;
    }

    void RefreshStatus(bool resetSliders = false)
    {
        try
        {
            var f = Core.StatusFields();
            lblName.Text = f[0] + "  |  驱动 " + f[1];
            lblPower.Text = "功耗墙: " + f[2] + " W";
            lblTemp.Text = "温度: " + f[7] + " °C";
            int rpm = Core.FanRpm();
            lblFan.Text = "风扇: " + f[8] + " %" + (rpm > 0 ? " / " + rpm + " RPM" : "");
            lblClock.Text = "核心频率: " + f[9] + " MHz";
            lblMemClk.Text = "显存频率: " + f[10] + " MHz";
            lblMem.Text = "显存: " + f[11] + " / " + f[12] + " MiB";
            lblUtil.Text = "GPU 利用率: " + f[13] + " %";
            lblDraw.Text = "当前功耗: " + f[6] + " W";

            double mg;
            if (double.TryParse(f[14], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out mg))
            {
                int v = (int)Math.Round(mg);
                if (v >= 300 && v <= 4000) maxGfx = v;
            }
            if (maxGfx < 300) maxGfx = 2100;

            if (resetSliders)
            {
                plMin = (int)Math.Floor(double.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture));
                plMax = (int)Math.Ceiling(double.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture));
                trkPower.Minimum = plMin; trkPower.Maximum = plMax;
                numPower.Minimum = plMin; numPower.Maximum = plMax;
                int cur = (int)Math.Round(double.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture));
                cur = Math.Max(plMin, Math.Min(plMax, cur));
                trkPower.Value = cur; numPower.Value = cur;

                trkFan.Minimum = fanMin; trkFan.Maximum = fanMax;
                numFan.Minimum = fanMin; numFan.Maximum = fanMax;
                int fan = fanMin;
                if (!int.TryParse(f[8], out fan)) fan = fanMin;
                fan = Math.Max(fanMin, Math.Min(fanMax, fan));
                trkFan.Value = fan; numFan.Value = fan;

                trkGfx.Minimum = 300; trkGfx.Maximum = maxGfx;
                numGfx.Minimum = 300; numGfx.Maximum = maxGfx;
                int gfx = 900;
                gfx = Math.Max(300, Math.Min(maxGfx, gfx));
                numGfx.Value = gfx; trkGfx.Value = gfx;
            }
        }
        catch (Exception ex) { Log("刷新失败: " + ex.Message); }
    }

    void Run(Action a)
    {
        try { a(); RefreshStatus(); }
        catch (Exception ex) { Log("错误: " + ex.Message); MessageBox.Show(ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    void Log(string s)
    {
        string line = DateTime.Now.ToString("HH:mm:ss") + "  " + s;
        txtLog.AppendText(line + "\r\n");
        try { File.AppendAllText(GuiApp.LogPath, DateTime.Now.ToString("yyyy-MM-dd ") + line + "\r\n", Encoding.UTF8); } catch { }
    }
}

public static class GuiApp
{
    public static string LogPath = "40hx.log";
    static Mutex appMutex;
    static EventWaitHandle showEvent;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr LoadImage(IntPtr hinst, IntPtr name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandle(string moduleName);

    public static Icon LoadAppIcon(int width, int height)
    {
        if (width > 0 && height > 0)
        {
            try
            {
                IntPtr handle = LoadImage(GetModuleHandle(null), new IntPtr(32512), 1, width, height, 0);
                if (handle != IntPtr.Zero)
                {
                    try
                    {
                        using (var icon = Icon.FromHandle(handle)) return (Icon)icon.Clone();
                    }
                    finally { DestroyIcon(handle); }
                }
            }
            catch (Exception) { }
        }
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { return null; }
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest")
        {
            Core.SelfTest(args.Length > 1 ? args[1] : "selftest.txt");
            return;
        }
        if (args.Length > 0 && args[0] == "--selftest-v19")
        {
            Core.V19FileSelfTest(args.Length > 1 ? args[1] : "v19.bin");
            return;
        }
        if (args.Length > 0 && args[0] == "--fanfloor-selftest")
        {
            int pct = 50;
            if (args.Length > 1) int.TryParse(args[1], out pct);
            Core.FanFloorSelfTest(pct, args.Length > 2 ? args[2] : "fanfloor-selftest.txt");
            return;
        }
        if (args.Length > 0 && args[0] == "--apply-saved")
        {
            ApplySaved();
            return;
        }
        if (args.Length > 0 && args[0] == "--pcie-autotrain")
        {
            var pcieCfg = PanelConfig.Load();
            string result = PcieTrain.Train(delegate(string line) { AppendLog("PCIe " + line); }, pcieCfg.PcieGen2Only);
            AppendLog("PCIe 结果：" + result);
            Environment.ExitCode = (result.StartsWith("成功", StringComparison.Ordinal) || result.StartsWith("已是", StringComparison.Ordinal)) ? 0 : 1;
            return;
        }
        bool startHidden = args.Length > 0 && args[0] == "--background";
        if (startHidden)
        {
            var cfg = PanelConfig.Load();
            if (!cfg.Keep || cfg.FanFloor < 0) return;
        }

        bool createdNew;
        appMutex = new Mutex(true, "Local\\40HXControlPanel", out createdNew);
        if (!createdNew)
        {
            try
            {
                for (int i = 0; i < 20; i++)
                {
                    try { using (var ev = EventWaitHandle.OpenExisting("Local\\40HXControlPanelShow")) { ev.Set(); break; } }
                    catch { Thread.Sleep(50); }
                }
            }
            catch { }
            return;
        }

        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\40HXControlPanelShow");
        var form = new MainForm(startHidden);
        var waiter = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    if (showEvent.WaitOne(500))
                    {
                        try { form.RequestShow(); } catch { }
                    }
                }
                catch { }
            }
        }) { IsBackground = true };
        waiter.Start();

        if (startHidden)
        {
            form.ShowInTaskbar = false;
            form.Opacity = 0;
            form.Show();
            form.Hide();
            form.Opacity = 1;
            Application.Run(new ApplicationContext(form));
        }
        else
        {
            Application.Run(form);
        }
    }

    static void AppendLog(string s)
    {
        try
        {
            File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "40hx.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + "\r\n", Encoding.UTF8);
        }
        catch { }
    }

    static void ApplySaved()
    {
        var cfg = PanelConfig.Load();
        if (!cfg.Keep) return;
        try
        {
            if (cfg.PowerLimit > 0) Core.SetPower(cfg.PowerLimit);
            if (cfg.CoreEnabled)
            {
                if (cfg.CoreFixed) Core.LockGpuClock(cfg.CoreValue);
                else Core.SetGpuClockFloor(cfg.CoreValue, Core.MaxGraphicsClock());
            }
            Core.FanAuto();
            AppendLog("开机保持（一次性）：已应用功耗墙 " + cfg.PowerLimit + " W，核心" +
                (cfg.CoreFixed ? "固定 " : "下限 ") + cfg.CoreValue + " MHz，风扇自动；无常驻进程" +
                (cfg.FanFloor >= 0 ? "（警告：配置含风扇下限，一次性模式不管理风扇）" : ""));
        }
        catch (Exception ex)
        {
            AppendLog("开机保持（一次性）失败: " + ex.Message);
            Environment.ExitCode = 1;
        }
    }
}
