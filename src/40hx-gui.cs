using System;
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
            "fanFixed=" + (FanFixed ? "1" : "0")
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

    public MainForm(bool startHidden)
    {
        this.startHidden = startHidden;
        using (var screenDc = Graphics.FromHwnd(IntPtr.Zero))
        {
            dpiScale = screenDc.DpiX / 96f;
        }
        GuiApp.LogPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "40hx.log");
        Text = "40HX Control Panel";
        ClientSize = new Size(S(560), S(820));
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        Font = new Font("Microsoft YaHei UI", 9F);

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
        Controls.Add(gbStatus);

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
        Controls.Add(gbPower);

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
        Controls.Add(gbFan);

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
        Controls.Add(gbClock);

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
        Controls.Add(gbStripe);

        btnBurn = new Button { Text = "满载测试", Bounds = R(12, 622, 150, 30) };
        btnBurn.Click += (s, e) => ToggleBurn();
        var btnRefresh = new Button { Text = "刷新", Bounds = R(448, 622, 76, 30) };
        btnRefresh.Click += (s, e) => RefreshStatus();
        chkKeep = new CheckBox { Text = "开机保持（风扇下限/固定才需后台）", Bounds = R(170, 624, 260, 24) };
        chkKeep.CheckedChanged += (s, e) => { if (!loading) { if (chkKeep.Checked) EnableKeep(); else DisableKeep(); } };
        Controls.AddRange(new Control[] { btnBurn, btnRefresh, chkKeep });

        var gbLog = new GroupBox { Text = "日志", Bounds = R(12, 660, 536, 146) };
        txtLog = new TextBox { Bounds = R(14, 20, 506, 114), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BackColor = Color.White };
        gbLog.Controls.Add(txtLog);
        Controls.Add(gbLog);

        Load += (s, e) => Init();
        timer = new System.Windows.Forms.Timer { Interval = 2000 };
        timer.Tick += (s, e) => RefreshStatus();
        timer.Start();
        showTimer = new System.Windows.Forms.Timer { Interval = 300 };
        showTimer.Tick += (s, e) => { if (showRequested) { showRequested = false; ShowPanel(); } };
        showTimer.Start();
        VisibleChanged += (s, e) =>
        {
            if (Visible) { if (!timer.Enabled) timer.Start(); RefreshStatus(); }
            else { timer.Stop(); }
        };
        burner.Message += (m) => { try { if (IsHandleCreated) BeginInvoke(new Action(() => Log(m))); } catch { } };
        fanKeeper.Message += (m) => { try { if (IsHandleCreated) BeginInvoke(new Action(() => Log(m))); } catch { } };
        FormClosing += (s, e) =>
        {
            if (!allowExit && chkKeep.Checked && fanKeeper.IsRunning && e.CloseReason != CloseReason.WindowsShutDown && e.CloseReason != CloseReason.TaskManagerClosing && e.CloseReason != CloseReason.ApplicationExitCall)
            {
                e.Cancel = true;
                Hide();
                if (tray != null) { try { tray.ShowBalloonTip(2000, "40HX Control Panel", "已最小化到托盘，风扇设置仍生效", ToolTipIcon.Info); } catch { } }
                return;
            }
            burner.Stop();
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
            config = PanelConfig.Load();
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
            Log("程序已启动" + (startHidden ? "（后台）" : "") + "（管理员：" + Core.IsAdmin() + "）");
            Log("提示：修改后立即生效；重启电脑后会恢复 BIOS 默认值；勾选“开机保持”可在登录后重放。");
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
            try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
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
