using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Font = System.Drawing.Font;

namespace AzerothPocket;

static class Native
{
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool Process32First(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool Process32Next(IntPtr snap, ref PROCESSENTRY32 e);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, UIntPtr size, out UIntPtr got);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, UIntPtr size, out UIntPtr got);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern UIntPtr VirtualQueryEx(IntPtr h, IntPtr addr, out MEMORY_BASIC_INFORMATION mbi, UIntPtr len);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID, th32DefaultHeapID, th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase, dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress, AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public IntPtr RegionSize;
        public uint State, Protect, Type;
    }
}

static class Game
{
    const string ProcName = "AzerothSurvivors.exe";
    const uint TH32CS_SNAPPROCESS = 0x2, PROCESS_VM_READ = 0x10, PROCESS_VM_WRITE = 0x20, PROCESS_VM_OPERATION = 0x8, PROCESS_QUERY_INFO = 0x400;
    const uint MEM_COMMIT = 0x1000;
    static readonly HashSet<byte> Readable = new() { 0x02, 0x04, 0x08, 0x10, 0x20, 0x40, 0x80 };

    public static int FindPid()
    {
        // 用 .NET 自带进程枚举，避免手写 PROCESSENTRY32 在 x64 下的结构体对齐坑
        // （th32DefaultHeapID 是 ULONG_PTR=8 字节，写成 uint 会导致整个结构体偏移错位）
        try
        {
            var procs = Process.GetProcessesByName("AzerothSurvivors");
            return procs.Length > 0 ? procs[0].Id : 0;
        }
        catch { return 0; }
    }

    public static IntPtr Open(int pid, bool write)
    {
        uint access = PROCESS_VM_READ | PROCESS_QUERY_INFO;
        if (write) access |= PROCESS_VM_WRITE | PROCESS_VM_OPERATION;
        return Native.OpenProcess(access, false, pid);
    }

    public static byte[]? Read(IntPtr h, long addr, int size)
    {
        var buf = new byte[size];
        var got = UIntPtr.Zero;
        if (!Native.ReadProcessMemory(h, new IntPtr(addr), buf, (UIntPtr)size, out got) || got.ToUInt64() != (ulong)size) return null;
        return buf;
    }

    public static bool Write(IntPtr h, long addr, byte[] data)
    {
        var got = UIntPtr.Zero;
        return Native.WriteProcessMemory(h, new IntPtr(addr), data, (UIntPtr)data.Length, out got);
    }

    static IEnumerable<(long addr, byte[] data)> Regions(IntPtr h)
    {
        long addr = 0;
        int len = Marshal.SizeOf(typeof(Native.MEMORY_BASIC_INFORMATION));
        while (addr < 0x7FFFFFFFFFFFL)
        {
            var mbi = new Native.MEMORY_BASIC_INFORMATION();
            var r = Native.VirtualQueryEx(h, new IntPtr(addr), out mbi, (UIntPtr)len);
            if (r == UIntPtr.Zero) break;
            uint prot = mbi.Protect & 0xFF;
            bool readable = mbi.State == MEM_COMMIT && (prot == 0x01 ? false : Readable.Contains((byte)prot));
            if (readable && mbi.RegionSize.ToInt64() > 0)
            {
                long start = mbi.BaseAddress.ToInt64(), size = mbi.RegionSize.ToInt64();
                if (size <= int.MaxValue)
                {
                    var data = Read(h, start, (int)size);
                    if (data != null) yield return (start, data);
                }
            }
            long next = mbi.BaseAddress.ToInt64() + mbi.RegionSize.ToInt64();
            if (next <= addr) break;
            addr = next;
        }
    }

    // 字段偏移
    // 放逐真字段 0x14F4：实测写入8→点击变7 确认。0xBE0 只是"画面值+1"的派生显示字段，写它无效。
    public const int OFF_GOLD = 0x4F0, OFF_REROLL = 0x5A4, OFF_BANISH = 0x14F4;
    public const int OFF_LEVEL = 0x4D8, OFF_XP = 0x4DC, OFF_HP = 0x4E0, OFF_MAXHP = 0x540, OFF_DMG = 0x544;
    // V1.1 持续写入字段（float，实测）：伤害累积 0x544 / 每秒回血 0x568 / 幸运 0x570
    public const int OFF_REGEN = 0x568, OFF_LUCK = 0x570;
    public const int OFF_CDR = 0x548; // 全局技能冷却系数（float）：CD秒 ≈ 0x548 × 84，由装备汇总派生，需持续写覆盖
    public const int ANCH_48C = 0x48C, ANCH_494 = 0x494, ANCH_4C0 = 0x4C0;

    // AOB: 1.0, 0.0, 1.0, 1.0, [36 bytes], -1.0  (pattern 起点 = base + 0x48C)
    static readonly byte[] PatHead = { 0x00,0x00,0x80,0x3F, 0,0,0,0, 0x00,0x00,0x80,0x3F, 0x00,0x00,0x80,0x3F };
    static readonly byte[] PatTail = { 0x00,0x00,0x80,0xBF };

    static int I32(IntPtr h, long addr)
    {
        var b = Read(h, addr, 4);
        return b == null ? int.MinValue : BitConverter.ToInt32(b, 0);
    }
    static float F32(IntPtr h, long addr)
    {
        var b = Read(h, addr, 4);
        return b == null ? float.NaN : BitConverter.ToSingle(b, 0);
    }
    static bool Good(int n, int lo, int hi) => n >= lo && n <= hi;
    static bool Good(float n, float lo, float hi) => !float.IsNaN(n) && n >= lo && n <= hi;

    struct Candidate
    {
        public long Base;
        public int Level, Xp, Gold;
    }

    // 扫描所有候选，挑出真正在用的活跃角色。
    // 关键：内存里可能有多个通过校验的结构（含废弃残留，如 lv=1/gold=旧测试值）。
    // 不能像旧版那样找到第一个就返回——必须挑等级/经验最高的那个才是当前角色。
    public static long Locate(IntPtr h, Action<string>? log = null)
    {
        var cands = new List<Candidate>();
        foreach (var (start, data) in Regions(h))
        {
            int n = data.Length, limit = n - 56;
            for (int i = 0; i <= limit; i++)
            {
                bool ok = true;
                for (int j = 0; j < 16; j++) if (data[i + j] != PatHead[j]) { ok = false; break; }
                if (!ok) continue;
                for (int j = 0; j < 4; j++) if (data[i + 52 + j] != PatTail[j]) { ok = false; break; }
                if (!ok) continue;
                long patternAddr = start + i;
                long baseAddr = patternAddr - ANCH_48C;
                if (baseAddr < 0x10000) continue;
                // 校验：只用不受持续写入影响的结构字段。
                // HP/金币/伤害都是用户可写字段，写完会超出"自然范围"，不能当定位判据，
                // 否则一次自动回血(写1000万)就会让活跃角色被过滤 → 找不到角色。
                int lv = I32(h, baseAddr + OFF_LEVEL);
                int xp = I32(h, baseAddr + OFF_XP);
                int gold = I32(h, baseAddr + OFF_GOLD);   // 仅用于日志/排序，不参与校验
                float mh = F32(h, baseAddr + OFF_MAXHP);
                // MaxHP 不设 1e8 上限：V1.1.A 固定写 10 亿生命，低上限会判活跃角色失效→反复全内存重定位。
                // 锚点 + AOB 已足够唯一，这里只排除明显损坏的值（NaN / 非正数）。
                if (!(Good(lv,1,200) && Good(xp,0,1_000_000_000) && Good(mh,1,1e20f))) continue;
                float a = F32(h, baseAddr + ANCH_48C), bb = F32(h, baseAddr + ANCH_494), c = F32(h, baseAddr + ANCH_4C0);
                if (!(Math.Abs(a-1f)<0.001f && Math.Abs(bb-1f)<0.001f && Math.Abs(c+1f)<0.001f)) continue;
                log?.Invoke($"候选 base=0x{baseAddr:X} lv={lv} xp={xp} gold={gold}");
                cands.Add(new Candidate { Base = baseAddr, Level = lv, Xp = xp, Gold = gold });
            }
        }
        if (cands.Count == 0) return 0;
        // 挑活跃角色：不能用"等级最高"——新局等级重置后，上局残留的高等级结构会胜出（如 0x31F9F78A8 lv16）。
        // 实测规律：真角色对象在游戏主堆高地址区（如 0x1A9D7AAFD90 >4GB），废弃/临时结构都在低地址（0x31F9Fxxxxx <0.3GB）。
        // 因此优先取地址最高者，地址接近时再比等级/经验。
        var best = cands[0];
        foreach (var c in cands)
            if (c.Base > best.Base || (c.Base == best.Base && (c.Level > best.Level || (c.Level == best.Level && c.Xp > best.Xp)))) best = c;
        log?.Invoke($"选中 base=0x{best.Base:X} lv={best.Level} xp={best.Xp}（共 {cands.Count} 个候选，按最高地址）");
        return best.Base;
    }

    public static int ReadI32(IntPtr h, long baseAddr, int off) => I32(h, baseAddr + off);
    public static float ReadF32(IntPtr h, long baseAddr, int off) => F32(h, baseAddr + off);

    // 快速校验已定位的角色地址是否仍有效（换局后失效）
    public static bool Validate(IntPtr h, long b)
    {
        if (b < 0x10000) return false;
        int lv = I32(h, b + OFF_LEVEL), xp = I32(h, b + OFF_XP);
        float mh = F32(h, b + OFF_MAXHP);
        // 只校验不受写入影响的结构字段；HP/金币/伤害会被工具改写，不参与有效性判断。
        // 否则自动回血写入 10 亿后，Validate 判失效 → 反复全内存重定位 → 卡顿 + "找不到角色"。
        if (!(Good(lv,1,200) && Good(xp,0,1_000_000_000) && Good(mh,1,1e20f))) return false;
        float a = F32(h, b + ANCH_48C), bb = F32(h, b + ANCH_494), c = F32(h, b + ANCH_4C0);
        return Math.Abs(a-1f)<0.001f && Math.Abs(bb-1f)<0.001f && Math.Abs(c+1f)<0.001f;
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest")
        {
            SelfTest();
            return;
        }
        if (args.Length > 1 && args[0] == "--icon")
        {
            try
            {
                var ico = System.Drawing.Icon.ExtractAssociatedIcon(args[1]);
                using var fs = System.IO.File.Create(args[2]);
                ico.Save(fs);
                Console.Error.WriteLine($"ICON_SAVED {ico.Width}x{ico.Height}");
            }
            catch (Exception ex) { Console.Error.WriteLine("ICON_ERROR " + ex.Message); }
            return;
        }
        if (args.Length > 2 && args[0] == "--makeicon")
        {
            try { MakeIcon(args[1], args[2]); }
            catch (Exception ex) { Console.Error.WriteLine("MAKEICON_ERROR " + ex.Message); }
            return;
        }
        if (args.Length > 0 && args[0] == "--testwrite")
        {
            TestWrite();
            return;
        }
        if (args.Length > 0 && args[0] == "--flowtest")
        {
            FlowTest();
            return;
        }
        if (args.Length > 0 && args[0] == "--layoutcheck")
        {
            I18n.SuppressSave = true;
            LayoutCheck();
            return;
        }
        if (args.Length > 0 && args[0] == "--netcheck")
        {
            Console.WriteLine(CheckNet48(out string d) ? "NET48_OK " + d : "NET48_MISSING " + d);
            return;
        }
        // 首次启动（无 lang.txt）按系统语言/区域决定默认语言并记住；之后以用户手动选择为准
        string langFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lang.txt");
        if (!System.IO.File.Exists(langFile)) I18n.Save(AppDomain.CurrentDomain.BaseDirectory, I18n.DetectBySystem());

        // 启动前检测 .NET Framework 4.8（Release >= 528040），缺失/损坏时提示安装或修复
        if (!CheckNet48(out string detail)) { ShowNet48Dialog(detail); return; }
        try
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
        catch (Exception ex)
        {
            ShowNet48Dialog("启动异常：" + ex.GetType().Name + " - " + ex.Message);
        }
    }

    static bool CheckNet48(out string detail)
    {
        const int RELEASE_48 = 528040; // .NET Framework 4.8 (Win10 1903+ / Win11)
        try
        {
            const string sub = @"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full";
            using var base64 = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
            using var base32 = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32);
            using var key = base64.OpenSubKey(sub) ?? base32.OpenSubKey(sub);
            int release = key != null ? Convert.ToInt32(key.GetValue("Release", 0)) : 0;
            int install = key != null ? Convert.ToInt32(key.GetValue("Install", 0)) : 0;
            detail = $"Release={release}, Install={install}";
            return install == 1 && release >= RELEASE_48;
        }
        catch (Exception ex)
        {
            detail = ex.Message;
            return false;
        }
    }

    static void ShowNet48Dialog(string detail)
    {
        string msg =
            "助手需要 Microsoft .NET Framework 4.8 才能运行，当前环境未检测到或版本过低。\r\n" +
            "请安装或修复 .NET Framework 4.8 后重新打开助手。\r\n\r\n" +
            "This tool requires Microsoft .NET Framework 4.8.\r\n" +
            "Please install or repair it, then run the tool again.\r\n\r\n" +
            "检测信息 / Details: " + detail;
        try
        {
            System.IO.File.WriteAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "startup.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + msg + "\r\n");
        }
        catch { }
        var res = MessageBox.Show(msg + "\r\n\r\n是否打开 .NET Framework 4.8 官方下载页？",
            "缺少 .NET Framework 4.8", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (res == DialogResult.Yes)
        {
            try { Process.Start(new ProcessStartInfo("https://dotnet.microsoft.com/zh-cn/download/dotnet-framework/net48") { UseShellExecute = true }); }
            catch { }
        }
    }

    // 写入链路闭环验证：定位 -> 写三项测试值 -> 回读
    static void TestWrite()
    {
        var log = new List<string>();
        void L(string s) { log.Add(s); }
        try
        {
            L("=== 写入验证 ===");
            int pid = Game.FindPid();
            if (pid == 0) { L("游戏未运行"); return; }
            IntPtr rh = Game.Open(pid, false);
            if (rh == IntPtr.Zero) { L("读取句柄失败"); return; }
            long b;
            try { b = Game.Locate(rh); }
            finally { Native.CloseHandle(rh); }
            if (b == 0) { L("定位失败"); return; }
            L($"BASE=0x{b:X}");
            IntPtr h = Game.Open(pid, true);
            if (h == IntPtr.Zero) { L("写入句柄失败"); return; }
            try
            {
                int[] vals = { 77, 66, 55 };
                int[] offs = { Game.OFF_GOLD, Game.OFF_REROLL, Game.OFF_BANISH };
                string[] names = { "gold", "reroll", "banish" };
                for (int i = 0; i < 3; i++)
                {
                    bool ok = Game.Write(h, b + offs[i], BitConverter.GetBytes(vals[i]));
                    int back = Game.ReadI32(h, b, offs[i]);
                    L($"{names[i]}: write={ok} set={vals[i]} readback={back} {(back == vals[i] ? "OK" : "MISMATCH")}");
                }
            }
            finally { Native.CloseHandle(h); }
        }
        catch (Exception ex) { L("EXCEPTION " + ex.Message); }
        finally
        {
            try { System.IO.File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"testwrite.txt"), log); } catch { }
        }
    }

    // 流程自测：模拟「界面持有过期 pid/基址」→ 检测到失效 → 重新定位 → 写入回读。
    // 覆盖游戏重开(pid 变化) 和 换角色/换局(同 pid 但基址失效) 两种场景。
    static void FlowTest()
    {
        var log = new List<string>();
        void L(string s) { log.Add(s); }
        try
        {
            L("=== 流程自测 ===");
            int realPid = Game.FindPid();
            if (realPid == 0) { L("游戏未运行"); return; }
            L($"真实PID={realPid}");

            // 场景1：模拟游戏重开——界面记的是过期 pid 和过期基址
            int stalePid = realPid + 99999;
            long staleBase = 0x12345678;
            bool needLocate = (realPid != stalePid || staleBase == 0);
            L($"场景1 游戏重开: pid变化={realPid != stalePid} → 需重定位={needLocate}");

            // 真实定位
            IntPtr h = Game.Open(realPid, false);
            if (h == IntPtr.Zero) { L("打开进程失败"); return; }
            long found = 0;
            try { found = Game.Locate(h); }
            finally { Native.CloseHandle(h); }
            L($"重新定位: base=0x{found:X}");
            if (found == 0) { L("定位失败"); return; }

            // 场景2：换角色/换局——同 pid 但旧基址失效，Validate 应判 false
            IntPtr h2 = Game.Open(realPid, false);
            bool staleValid = h2 != IntPtr.Zero && Game.Validate(h2, staleBase);
            if (h2 != IntPtr.Zero) Native.CloseHandle(h2);
            L($"场景2 换角色/旧基址失效: Validate(旧基址)={staleValid} → 需重定位={!staleValid}");
            IntPtr h3 = Game.Open(realPid, false);
            bool freshValid = h3 != IntPtr.Zero && Game.Validate(h3, found);
            if (h3 != IntPtr.Zero) Native.CloseHandle(h3);
            L($"场景2 新基址有效: Validate(新基址)={freshValid}");

            // 用新基址写入回读
            IntPtr hw = Game.Open(realPid, true);
            if (hw == IntPtr.Zero) { L("写句柄失败"); return; }
            try
            {
                int[] vals = { 1234, 12, 34 }, offs = { Game.OFF_GOLD, Game.OFF_REROLL, Game.OFF_BANISH };
                string[] names = { "gold", "reroll", "banish" };
                bool all = true;
                for (int i = 0; i < 3; i++)
                {
                    Game.Write(hw, found + offs[i], BitConverter.GetBytes(vals[i]));
                    int back = Game.ReadI32(hw, found, offs[i]);
                    bool ok = back == vals[i]; all &= ok;
                    L($"{names[i]}: set={vals[i]} readback={back} {(ok ? "OK" : "FAIL")}");
                }
                L(all ? "结果: 全流程 PASS" : "结果: 写入 FAIL");
            }
            finally { Native.CloseHandle(hw); }
        }
        catch (Exception ex) { L("EXCEPTION " + ex.Message); }
        finally
        {
            try { System.IO.File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"flowtest.txt"), log); } catch { }
        }
    }

    // 布局自检：遍历全部语言，检查控件是否越界、文本是否超出宽度、同行控件是否重叠
    static void LayoutCheck()
    {
        var lines = new System.Collections.Generic.List<string>();
        try
        {
            var f = new MainForm();
            var fld = typeof(MainForm).GetField("curLang", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var apply = typeof(MainForm).GetMethod("ApplyLanguage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            using (var bmp = new System.Drawing.Bitmap(1, 1))
            using (var g = System.Drawing.Graphics.FromImage(bmp))
            {
                for (int i = 0; i < I18n.Codes.Length; i++)
                {
                    fld!.SetValue(f, i);
                    apply!.Invoke(f, null);
                    int W = f.ClientSize.Width, H = f.ClientSize.Height;
                    var issues = new System.Collections.Generic.List<string>();
                    foreach (Control c in f.Controls)
                    {
                        if (c.Left < 0 || c.Top < 0 || c.Right > W || c.Bottom > H)
                            issues.Add($"越界 {c.GetType().Name} '{c.Text}' ({c.Left},{c.Top},{c.Right},{c.Bottom}) 窗体 {W}x{H}");
                        if (c is Label || c is Button || c is CheckBox)
                        {
                            string t = c.Text ?? "";
                            if (t.Contains("\r\n") || c.Name == "lblInfo")
                            {
                                // 多行说明标签：按实际宽度测量换行后的高度
                                float th = g.MeasureString(t, c.Font, c.Width).Height;
                                if (th > c.Height + 1)
                                    issues.Add($"高度不足 {c.GetType().Name} 需要 {th:F0}px 实有 {c.Height}px");
                            }
                            else
                            {
                                float tw = g.MeasureString(t, c.Font).Width;
                                if (tw > c.Width + 1)
                                    issues.Add($"截断 {c.GetType().Name} '{t}' 需要 {tw:F0}px 实有 {c.Width}px");
                            }
                        }
                    }
                    // 同行水平重叠检测
                    var cs = new System.Collections.Generic.List<Control>();
                    foreach (Control c in f.Controls) cs.Add(c);
                    for (int a = 0; a < cs.Count; a++)
                        for (int b = a + 1; b < cs.Count; b++)
                        {
                            var x = cs[a]; var y = cs[b];
                            bool vOverlap = x.Top < y.Bottom && y.Top < x.Bottom;
                            bool hOverlap = x.Left < y.Right && y.Left < x.Right;
                            if (vOverlap && hOverlap)
                                issues.Add($"重叠 '{x.Text}' 与 '{y.Text}'");
                        }
                    lines.Add($"{I18n.Codes[i]} ({I18n.Names[i]}): 窗体 {W}x{H}, 问题 {issues.Count}");
                    foreach (var s in issues) lines.Add("  " + s);
                }
            }
            f.Dispose();
        }
        catch (Exception ex) { lines.Add("EXCEPTION " + ex); }
        try { System.IO.File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layoutcheck.txt"), lines); } catch { }
        foreach (var l in lines) Console.WriteLine(l);
    }

    // 把 PNG 转成多尺寸 ICO（16/32/48/64/128/256），并覆盖右下角 AI 水印
    static void MakeIcon(string pngPath, string icoPath)
    {
        using var src = new System.Drawing.Bitmap(pngPath);
        // 用左下角背景色覆盖右下角水印区域（约底部 12%、右侧 30%）
        using var g = System.Drawing.Graphics.FromImage(src);
        var bg = src.GetPixel(8, src.Height - 8);
        g.FillRectangle(new System.Drawing.SolidBrush(bg),
            src.Width * 68 / 100, src.Height * 88 / 100, src.Width * 32 / 100, src.Height * 12 / 100);
        g.Dispose();

        int[] sizes = { 16, 24, 32, 48, 64, 128, 256 };
        var images = new List<byte[]>();
        foreach (int s in sizes)
        {
            using var bmp = new System.Drawing.Bitmap(src, s, s);
            using var ms = new System.IO.MemoryStream();
            // Vista+ 的 ICO 允许内嵌 PNG，压缩率高且清晰
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            images.Add(ms.ToArray());
        }
        using var fs = System.IO.File.Create(icoPath);
        using var w = new System.IO.BinaryWriter(fs);
        w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length); // ICONDIR: reserved, type=icon, count
        int offset = 6 + 16 * sizes.Length;
        for (int k = 0; k < sizes.Length; k++)
        {
            int s = sizes[k];
            w.Write((byte)(s >= 256 ? 0 : s)); // width (0 = 256)
            w.Write((byte)(s >= 256 ? 0 : s)); // height
            w.Write((byte)0); w.Write((byte)0); // colors, reserved
            w.Write((ushort)1); w.Write((ushort)32); // planes, bpp
            w.Write((uint)images[k].Length); w.Write((uint)offset);
            offset += images[k].Length;
        }
        foreach (var img in images) w.Write(img);
        Console.Error.WriteLine($"ICON_MADE {icoPath} sizes={string.Join(",", sizes)}");
    }

    static void SelfTest()
    {
        var log = new List<string>();
        void L(string s) { log.Add(s); }
        int exit = 0;
        try
        {
            L("=== AzerothPocket 自检 ===");
            int pid = Game.FindPid();
            if (pid == 0) { L("游戏未运行"); return; }
            L($"PID={pid}");
            IntPtr h = Game.Open(pid, false);
            if (h == IntPtr.Zero) { L("打开进程失败"); return; }
            try
            {
                long b = Game.Locate(h, L);
                L($"BASE=0x{b:X}");
                if (b != 0)
                {
                    L($"gold={Game.ReadI32(h, b, Game.OFF_GOLD)}");
                    L($"reroll={Game.ReadI32(h, b, Game.OFF_REROLL)}");
                    L($"banish={Game.ReadI32(h, b, Game.OFF_BANISH)}");
                }
                else exit = 1;
            }
            finally { Native.CloseHandle(h); }
        }
        catch (Exception ex) { L("EXCEPTION: " + ex); exit = 2; }
        finally
        {
            try { System.IO.File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"selftest.txt"), log); } catch { }
            Environment.Exit(exit);
        }
    }
}

sealed class MainForm : Form
{
    int pid;
    long baseAddr;
    int curLang;

    readonly Label lblTitle, lblStatus, lblTip, lblBase, lblInfo, lblSec, lblWState, lblMs;
    readonly Label lblInfGold, lblInfReroll, lblInfBanish, lblHp, lblLuck, lblDmg, lblCdr, lblInterval;
    readonly TextBox tbInterval;
    readonly ComboBox cmbLuck, cmbDmg, cmbCdr;
    readonly Button btnRelocate, btnLang;
    readonly CheckBox cbTop, cbInfGold, cbInfReroll, cbInfBanish, cbHp, cbLuck, cbDmg, cbCdr;
    readonly ContextMenuStrip langMenu = new ContextMenuStrip();
    readonly System.Windows.Forms.Timer timer;      // 状态检测（1s）
    readonly System.Windows.Forms.Timer writeTimer; // 持续写入（间隔可调）
    bool busy;

    // 当前状态用 key 保存，切换语言时统一重译
    string statusKey = "s_detecting";
    object[] statusArgs = new object[0];
    System.Drawing.Color statusColor = System.Drawing.Color.Gray;

    // 固定/预设目标值（由 UI 线程更新，写入 timer 读取）
    static readonly byte[] FIXED_GOLD = BitConverter.GetBytes(4_000_000_000u); // 40 亿（uint32 四字节）
    const int FIXED_REROLL = 99, FIXED_BANISH = 99;
    const float FIXED_HP = 1_000_000_000f;                       // 10 亿生命（HP 与 MaxHP 同步）
    static readonly float[] LUCK_PRESETS = { 1f, 10f, 100f };    // 100% / 1000% / 10000%
    static readonly float[] DMG_PRESCALE = { 100f, 1e4f, 1e8f, 1e12f }; // 百倍 / 万倍 / 亿倍 / 万亿倍（相对启用瞬间自然基准）
    // 冷却档位：-20% / -40% / -60% / -80% / MAX(-100%)，即 CD 缩到自然值的 80% / 60% / 40% / 20% / 0
    // 0x548 与 CD 秒数成正比（CD秒 ≈ 0x548 × 84），故写 自然基准 × 保留系数 即等比缩减 CD；MAX 写 0 触发游戏 0.2s 硬下限
    static readonly float[] CDR_RETAIN = { 0.8f, 0.6f, 0.4f, 0.2f, 0f };

    volatile float valLuck = 1f, valDmg = 100f, valCdr = CDR_RETAIN[0];
    // 默认全部关闭，助手启动后不写入任何内存
    volatile bool onInfGold = false, onInfReroll = false, onInfBanish = false;
    volatile bool onHp = false, onLuck = false, onDmg = false, onCdr = false;
    float dmgBase = 0f; // 启用伤害开关瞬间记录的自然伤害基准，换局/重定位时清空重抓
    float cdrBase = 0f; // 启用冷却开关瞬间记录的自然冷却系数，换局/重定位时清空重抓
    int validateTick = 0;

    // 持续写入缓存：复用写句柄，避免 every tick 都枚举进程+Open/Close（全内存扫描时会很卡）
    IntPtr writeHandle = IntPtr.Zero;
    int writeHandlePid = 0;
    void EnsureWriteHandle()
    {
        if (writeHandle != IntPtr.Zero && writeHandlePid == pid) return;
        if (writeHandle != IntPtr.Zero) { Native.CloseHandle(writeHandle); writeHandle = IntPtr.Zero; }
        writeHandle = Game.Open(pid, true);
        writeHandlePid = pid;
    }

    static TextBox NewBox(string text)
    {
        return new TextBox { Text = text, BackColor = System.Drawing.Color.White };
    }
    static Label NewHint()
    {
        return new Label { Text = "↵", ForeColor = System.Drawing.Color.DimGray };
    }
    static ComboBox NewCombo()
    {
        return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, BackColor = System.Drawing.Color.White };
    }
    static void FillCombo(ComboBox cb, string[] items, int keep)
    {
        cb.Items.Clear();
        foreach (var s in items) cb.Items.Add(s);
        cb.SelectedIndex = keep >= 0 && keep < items.Length ? keep : 0;
    }

    public MainForm()
    {
        curLang = I18n.Detect(AppDomain.CurrentDomain.BaseDirectory);
        Width = 416;              // 一行一个功能，窄窗体即可容纳最长语言标签
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9F);

        lblTitle = new Label { Font = new Font("Microsoft YaHei UI", 9.5F, System.Drawing.FontStyle.Bold) };
        lblStatus = new Label { ForeColor = System.Drawing.Color.Gray };
        lblTip = new Label { Name = "lblTip", Font = new Font("Microsoft YaHei UI", 8F), ForeColor = System.Drawing.Color.DimGray };
        lblBase = new Label { ForeColor = System.Drawing.Color.Gray };
        lblSec = new Label { ForeColor = System.Drawing.Color.DimGray };
        lblWState = new Label { ForeColor = System.Drawing.Color.Gray };
        lblInfo = new Label { Name = "lblInfo", ForeColor = System.Drawing.Color.DimGray };
        lblMs = new Label { Text = "ms", ForeColor = System.Drawing.Color.DimGray };

        lblInfGold = new Label(); lblInfReroll = new Label(); lblInfBanish = new Label();
        lblHp = new Label(); lblLuck = new Label(); lblDmg = new Label();
        lblCdr = new Label(); lblInterval = new Label();

        tbInterval = NewBox("20");

        cmbLuck = NewCombo(); cmbDmg = NewCombo(); cmbCdr = NewCombo();

        cbInfGold = new CheckBox(); cbInfReroll = new CheckBox(); cbInfBanish = new CheckBox();
        cbHp = new CheckBox(); cbLuck = new CheckBox(); cbDmg = new CheckBox(); cbCdr = new CheckBox();
        cbTop = new CheckBox();
        btnRelocate = new Button();
        btnLang = new Button(); // 右上角语言切换

        foreach (Control c in new Control[] {
            lblTitle, lblStatus, lblTip, lblBase, lblSec, lblWState, lblInfo, lblMs,
            lblInfGold, lblInfReroll, lblInfBanish, lblHp, lblLuck, lblDmg, lblCdr, lblInterval,
            tbInterval, cmbLuck, cmbDmg, cmbCdr,
            cbInfGold, cbInfReroll, cbInfBanish, cbHp, cbLuck, cbDmg, cbCdr, cbTop,
            btnRelocate, btnLang }) Controls.Add(c);

        // 语言菜单：用各自语言的名称展示；仅用户手动切换时写入 lang.txt
        for (int i = 0; i < I18n.Codes.Length; i++)
        {
            int idx = i;
            var item = new ToolStripMenuItem(I18n.Names[i]);
            item.Click += (_, _) => { curLang = idx; ApplyLanguage(); I18n.Save(AppDomain.CurrentDomain.BaseDirectory, curLang); };
            langMenu.Items.Add(item);
        }
        btnLang.Click += (_, _) => langMenu.Show(btnLang, new System.Drawing.Point(btnLang.Width, btnLang.Height), ToolStripDropDownDirection.BelowLeft);

        timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += Timer_Tick;
        writeTimer = new System.Windows.Forms.Timer { Interval = 20 };
        writeTimer.Tick += WriteTimer_Tick;

        btnRelocate.Click += (_, _) => RelocateAsync();
        cbTop.CheckedChanged += (_, _) => TopMost = cbTop.Checked;

        // 打开开关即持续写入对应值，关闭停止；下拉框在开启时锁定变灰
        cbInfGold.CheckedChanged += (_, _) => { onInfGold = cbInfGold.Checked; UpdateWriteState(); };
        cbInfReroll.CheckedChanged += (_, _) => { onInfReroll = cbInfReroll.Checked; UpdateWriteState(); };
        cbInfBanish.CheckedChanged += (_, _) => { onInfBanish = cbInfBanish.Checked; UpdateWriteState(); };
        cbHp.CheckedChanged += (_, _) => { onHp = cbHp.Checked; UpdateWriteState(); };
        cbLuck.CheckedChanged += (_, _) => { onLuck = cbLuck.Checked; cmbLuck.Enabled = !onLuck; SyncLuck(); UpdateWriteState(); };
        cbDmg.CheckedChanged += (_, _) => { onDmg = cbDmg.Checked; cmbDmg.Enabled = !onDmg; if (onDmg) dmgBase = 0; cdrBase = 0; SyncDmg(); UpdateWriteState(); };
        cbCdr.CheckedChanged += (_, _) => { onCdr = cbCdr.Checked; cmbCdr.Enabled = !onCdr; if (onCdr) cdrBase = 0; SyncCdr(); UpdateWriteState(); };
        cmbLuck.SelectedIndexChanged += (_, _) => SyncLuck();
        cmbDmg.SelectedIndexChanged += (_, _) => SyncDmg();
        cmbCdr.SelectedIndexChanged += (_, _) => SyncCdr();

        Load += (_, _) => { timer.Start(); RelocateAsync(); };
        FormClosing += (_, _) => { timer.Stop(); writeTimer.Stop(); if (writeHandle != IntPtr.Zero) { Native.CloseHandle(writeHandle); writeHandle = IntPtr.Zero; } };

        ApplyLanguage();
    }

    // ===== i18n 与动态布局 =====
    void ApplyLanguage()
    {
        I18n.Current = curLang;
        Text = I18n.S("title");
        lblTitle.Text = I18n.S("title");
        btnLang.Text = I18n.Short[curLang] + " ▾";

        for (int i = 0; i < langMenu.Items.Count; i++)
            ((ToolStripMenuItem)langMenu.Items[i]).Checked = (i == curLang);

        lblInfGold.Text = I18n.S("lbl_inf_gold");
        lblInfReroll.Text = I18n.S("lbl_inf_reroll");
        lblInfBanish.Text = I18n.S("lbl_inf_banish");
        btnRelocate.Text = I18n.S("btn_relocate");

        lblSec.Text = I18n.S("sec_cont");
        lblHp.Text = I18n.S("lbl_hp");
        lblLuck.Text = I18n.S("lbl_luck");
        lblDmg.Text = I18n.S("lbl_dmg");
        lblCdr.Text = I18n.S("lbl_cdr");
        lblInterval.Text = I18n.S("lbl_interval");
        cbInfGold.Text = I18n.S("cb_cont");
        cbInfReroll.Text = I18n.S("cb_cont");
        cbInfBanish.Text = I18n.S("cb_cont");
        cbHp.Text = I18n.S("cb_cont");
        cbLuck.Text = I18n.S("cb_cont");
        cbDmg.Text = I18n.S("cb_cont");
        cbCdr.Text = I18n.S("cb_cont");
        cbTop.Text = I18n.S("cb_top");
        lblInfo.Text = I18n.S("info");

        FillCombo(cmbLuck, new[] { I18n.S("luck_0"), I18n.S("luck_1"), I18n.S("luck_2") }, cmbLuck.SelectedIndex);
        FillCombo(cmbDmg, new[] { I18n.S("dmg_0"), I18n.S("dmg_1"), I18n.S("dmg_2"), I18n.S("dmg_3") }, cmbDmg.SelectedIndex);
        FillCombo(cmbCdr, new[] { I18n.S("cdr_0"), I18n.S("cdr_1"), I18n.S("cdr_2"), I18n.S("cdr_3"), I18n.S("cdr_4") }, cmbCdr.SelectedIndex);
        SyncLuck(); SyncDmg(); SyncCdr();

        lblStatus.Text = I18n.S("status_prefix") + I18n.S(statusKey, statusArgs);
        lblStatus.ForeColor = statusColor;
        lblTip.Text = I18n.S("tip");
        UpdateWriteState();
        Relayout();
    }

    // 按文本实际测量宽度统一所有列，语言切换后不重叠、不截断
    void Relayout()
    {
        int W = ClientSize.Width;
        int M = 14, gap = 8, innerW = W - M * 2, rowH = 28;
        using (var bmp = new System.Drawing.Bitmap(1, 1))
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            Font f = Font;
            int Measure(string s) => (int)Math.Ceiling(g.MeasureString(s, f).Width);

            int labelW = 0, cbW = 0;
            foreach (var l in new[] { lblInfGold, lblInfReroll, lblInfBanish, lblHp, lblLuck, lblDmg, lblCdr, lblInterval })
                labelW = Math.Max(labelW, Measure(l.Text));
            foreach (var c in new[] { cbInfGold, cbInfReroll, cbInfBanish, cbHp, cbLuck, cbDmg, cbCdr })
                cbW = Math.Max(cbW, Measure(c.Text));
            labelW = Math.Max(labelW, 64) + 8;
            cbW = Math.Max(cbW + 24, 64);
            int tbW = 100;

            // 顶行：标题 + 右上角语言按钮
            btnLang.Width = 68; btnLang.Height = 26;
            btnLang.Left = W - M - btnLang.Width;
            btnLang.Top = M;
            lblTitle.Left = M; lblTitle.Top = M + 4;
            lblTitle.Width = Math.Max(60, btnLang.Left - M - gap);
            lblTitle.Height = 22;

            int y = M + 32;
            lblStatus.Left = M; lblStatus.Top = y; lblStatus.Width = innerW; lblStatus.Height = 20; y += 21;
            lblTip.Left = M; lblTip.Top = y; lblTip.Width = innerW; lblTip.Height = 18; y += 20;
            lblBase.Left = M; lblBase.Top = y; lblBase.Width = innerW; lblBase.Height = 18; y += 24;

            lblSec.Left = M; lblSec.Top = y; lblSec.Width = innerW; lblSec.Height = 20; y += 24;

            // 一行一个功能：固定值项 = 标签 + 开关；预设项 = 标签 + 下拉 + 开关
            PutToggle(lblInfGold, cbInfGold, y, M, labelW, cbW, rowH); y += rowH;
            PutToggle(lblInfReroll, cbInfReroll, y, M, labelW, cbW, rowH); y += rowH;
            PutToggle(lblInfBanish, cbInfBanish, y, M, labelW, cbW, rowH); y += rowH;
            PutToggle(lblHp, cbHp, y, M, labelW, cbW, rowH); y += rowH;

            PutRow(lblLuck, cmbLuck, cbLuck, y, M, labelW, tbW, cbW, rowH); y += rowH;
            PutRow(lblDmg, cmbDmg, cbDmg, y, M, labelW, tbW, cbW, rowH); y += rowH;
            PutRow(lblCdr, cmbCdr, cbCdr, y, M, labelW, tbW, cbW, rowH); y += rowH;
            PutRow(lblInterval, tbInterval, lblMs, y, M, labelW, 70, 40, rowH); y += rowH;

            // 重新定位移到功能列表下方，独占一行
            btnRelocate.Left = M; btnRelocate.Top = y; btnRelocate.Width = innerW; btnRelocate.Height = 28;
            y += 28 + 10;

            lblWState.Left = M; lblWState.Top = y; lblWState.Width = innerW; lblWState.Height = 20; y += 24;
            cbTop.Left = M; cbTop.Top = y; cbTop.Width = innerW; cbTop.Height = 22; y += 28;

            lblInfo.Left = M; lblInfo.Top = y; lblInfo.Width = innerW;
            int infoH = (int)Math.Ceiling(g.MeasureString(lblInfo.Text, f, innerW).Height) + 6;
            lblInfo.Height = Math.Max(infoH, 40);
            y += lblInfo.Height;

            ClientSize = new System.Drawing.Size(W, y + M);
        }
    }

    static void PutToggle(Label lab, CheckBox cb, int y, int m, int labelW, int cbW, int rowH)
    {
        lab.Left = m; lab.Top = y + (rowH - 20) / 2; lab.Width = labelW; lab.Height = 20;
        cb.Left = m + labelW + 8; cb.Top = y + (rowH - 20) / 2; cb.Width = cbW; cb.Height = 20;
    }

    static void PutRow(Label lab, Control tb, Control? right, int y, int m, int labelW, int tbW, int rightW, int rowH)
    {
        lab.Left = m; lab.Top = y + (rowH - 20) / 2; lab.Width = labelW; lab.Height = 20;
        tb.Left = m + labelW + 8; tb.Top = y + (rowH - 23) / 2; tb.Width = tbW; tb.Height = 23;
        if (right != null)
        {
            right.Left = tb.Left + tbW + 8;
            right.Top = y + (rowH - 20) / 2;
            right.Width = rightW;
            right.Height = 20;
        }
    }

    // ===== 功能逻辑 =====
    void SyncLuck()
    {
        int i = cmbLuck.SelectedIndex;
        if (i >= 0 && i < LUCK_PRESETS.Length) valLuck = LUCK_PRESETS[i];
    }
    void SyncDmg()
    {
        int i = cmbDmg.SelectedIndex;
        if (i >= 0 && i < DMG_PRESCALE.Length) valDmg = DMG_PRESCALE[i];
    }
    void SyncCdr()
    {
        int i = cmbCdr.SelectedIndex;
        if (i >= 0 && i < CDR_RETAIN.Length) valCdr = CDR_RETAIN[i];
    }

    void UpdateWriteState()
    {
        var parts = new System.Collections.Generic.List<string>();
        if (onInfGold) parts.Add(I18n.S("p_gold"));
        if (onInfReroll) parts.Add(I18n.S("p_reroll"));
        if (onInfBanish) parts.Add(I18n.S("p_banish"));
        if (onHp) parts.Add(I18n.S("p_hp"));
        if (onLuck) parts.Add(I18n.S("p_luck"));
        if (onDmg) parts.Add(I18n.S("p_dmg"));
        if (onCdr) parts.Add(I18n.S("p_cdr"));
        lblWState.Text = parts.Count == 0 ? I18n.S("wstate_off") : I18n.S("wstate_on") + string.Join(" + ", parts);
        lblWState.ForeColor = parts.Count == 0 ? System.Drawing.Color.Gray : System.Drawing.Color.ForestGreen;
        if (parts.Count > 0) writeTimer.Start(); else writeTimer.Stop();
    }

    void WriteTimer_Tick(object? sender, EventArgs e)
    {
        if (!onInfGold && !onInfReroll && !onInfBanish && !onHp && !onLuck && !onDmg && !onCdr) return;
        int iv;
        if (!int.TryParse(tbInterval.Text.Trim(), out iv)) return;
        if (iv < 20) iv = 20; if (iv > 1000) iv = 1000;
        if (writeTimer.Interval != iv) writeTimer.Interval = iv;

        // 用状态检测线程已确认的 pid/基址；writing 时若失效则本轮跳过，绝不在持续写路径里触发全内存重定位
        if (pid == 0 || baseAddr == 0) return;
        EnsureWriteHandle();
        if (writeHandle == IntPtr.Zero) return;
        try
        {
            // 每秒做一次轻量校验，换局/重开后自动后台重定位（不在写路径上直接扫描内存）
            if (++validateTick >= 1000 / Math.Max(iv, 20))
            {
                validateTick = 0;
                if (!Game.Validate(writeHandle, baseAddr)) { RelocateAsync(); return; }
            }
            if (onInfGold)   Game.Write(writeHandle, baseAddr + Game.OFF_GOLD,   FIXED_GOLD);
            if (onInfReroll) Game.Write(writeHandle, baseAddr + Game.OFF_REROLL, BitConverter.GetBytes(FIXED_REROLL));
            if (onInfBanish) Game.Write(writeHandle, baseAddr + Game.OFF_BANISH, BitConverter.GetBytes(FIXED_BANISH));
            if (onHp)
            {
                // 固定 10 亿：HP 每帧会被夹回 MaxHP，故两者同步写；42E 实测不崩，UI 显示上限约 4295m
                Game.Write(writeHandle, baseAddr + Game.OFF_HP, BitConverter.GetBytes(FIXED_HP));
                Game.Write(writeHandle, baseAddr + Game.OFF_MAXHP, BitConverter.GetBytes(FIXED_HP));
            }
            if (onLuck) Game.Write(writeHandle, baseAddr + Game.OFF_LUCK, BitConverter.GetBytes(valLuck));
            if (onDmg)
            {
                // 首次启用/换局时抓一次自然伤害基准（尚未写入前的值），后续按固定倍率写
                if (dmgBase <= 0f)
                {
                    float nat = Game.ReadF32(writeHandle, baseAddr, Game.OFF_DMG);
                    dmgBase = (!float.IsNaN(nat) && nat > 0f && nat < 1e6f) ? nat : 1f;
                }
                Game.Write(writeHandle, baseAddr + Game.OFF_DMG, BitConverter.GetBytes(dmgBase * valDmg));
            }
            if (onCdr)
            {
                // 首次启用/换局时抓自然冷却系数（0.45~0.75，未写入前），再按档位等比缩减
                if (cdrBase <= 0f)
                {
                    float nat = Game.ReadF32(writeHandle, baseAddr, Game.OFF_CDR);
                    cdrBase = (!float.IsNaN(nat) && nat > 0.001f && nat < 2f) ? nat : 1f / 1.337f;
                }
                Game.Write(writeHandle, baseAddr + Game.OFF_CDR, BitConverter.GetBytes(cdrBase * valCdr));
            }
        }
        catch { }
    }

    void SetStatus(string key, System.Drawing.Color color, params object[] args)
    {
        statusKey = key; statusArgs = args; statusColor = color;
        lblStatus.Text = I18n.S("status_prefix") + I18n.S(key, args);
        lblStatus.ForeColor = color;
    }

    void Log(string msg)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"gui.log"),
            DateTime.Now.ToString("HH:mm:ss") + " " + msg + "\r\n"); } catch { }
    }

    void RelocateAsync()
    {
        if (busy) return;
        int p = Game.FindPid();
        if (p == 0)
        {
            baseAddr = 0;
            SetStatus("s_no_game", System.Drawing.Color.OrangeRed);
            lblBase.Text = "";
            return;
        }
        busy = true;
        SetStatus("s_locating", System.Drawing.Color.DodgerBlue);
        System.Threading.Tasks.Task.Run(() =>
        {
            long found = 0; int openFail = 0;
            IntPtr h = Game.Open(p, false);
            if (h == IntPtr.Zero) openFail = 1;
            else { try { found = Game.Locate(h, null); } finally { Native.CloseHandle(h); } }
            long f = found; int of = openFail; int proc = p;
            BeginInvoke(new Action(() =>
            {
                busy = false;
                if (Game.FindPid() == 0) { baseAddr=0; SetStatus("s_game_closed", System.Drawing.Color.OrangeRed); lblBase.Text=""; return; }
                pid = proc;
                if (of == 1) { SetStatus("s_open_fail", System.Drawing.Color.OrangeRed); return; }
                if (f == 0)
                {
                    baseAddr = 0; dmgBase = 0; cdrBase = 0;
                    SetStatus("s_not_found", System.Drawing.Color.OrangeRed);
                    lblBase.Text = "";
                }
                else
                {
                    baseAddr = f; dmgBase = 0; cdrBase = 0;
                    SetStatus("s_ready", System.Drawing.Color.ForestGreen);
                    lblBase.Text = $"PID={pid}  角色基址 0x{baseAddr:X}";
                }
            }));
        });
    }

    void CheckState()
    {
        int p = Game.FindPid();
        if (p == 0)
        {
            if (pid != 0 || baseAddr != 0)
            {
                pid = 0; baseAddr = 0; dmgBase = 0; cdrBase = 0;
                SetStatus("s_no_game_wait", System.Drawing.Color.OrangeRed);
                lblBase.Text = "";
            }
        }
        else if (p != pid && baseAddr != 0)
        {
            Log($"checkstate: pid {pid}->{p}, clear stale base 0x{baseAddr:X}");
            pid = p; baseAddr = 0; dmgBase = 0; cdrBase = 0;
            lblBase.Text = "";
            SetStatus("s_restart", System.Drawing.Color.DodgerBlue);
            RelocateAsync();
        }
        else pid = p;
    }

    void Timer_Tick(object? sender, EventArgs e)
    {
        if (busy) return;
        CheckState();
    }
}
