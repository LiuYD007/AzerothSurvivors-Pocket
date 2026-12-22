using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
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
                // 校验
                int lv = I32(h, baseAddr + OFF_LEVEL);
                int xp = I32(h, baseAddr + OFF_XP);
                int gold = I32(h, baseAddr + OFF_GOLD);
                float hp = F32(h, baseAddr + OFF_HP);
                float mh = F32(h, baseAddr + OFF_MAXHP);
                float dmg = F32(h, baseAddr + OFF_DMG);
                if (!(Good(lv,1,200) && Good(xp,0,1_000_000_000) && Good(gold,0,2_000_000_000)
                      && Good(hp,0,5_000_000) && Good(mh,10,5_000_000) && Good(dmg,0,100_000))) continue;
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

    // 快速校验已定位的角色地址是否仍有效（换局后失效）
    public static bool Validate(IntPtr h, long b)
    {
        if (b < 0x10000) return false;
        int lv = I32(h, b + OFF_LEVEL), xp = I32(h, b + OFF_XP), gold = I32(h, b + OFF_GOLD);
        float hp = F32(h, b + OFF_HP), mh = F32(h, b + OFF_MAXHP), dmg = F32(h, b + OFF_DMG);
        if (!(Good(lv,1,200) && Good(xp,0,1_000_000_000) && Good(gold,0,2_000_000_000)
              && Good(hp,0,5_000_000) && Good(mh,10,5_000_000) && Good(dmg,0,100_000))) return false;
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
            LayoutCheck();
            return;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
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

    // 遍历全部语言做布局自检：越界、截断、多行高度、交互控件重叠
    static void LayoutCheck()
    {
        var lines = new List<string>();
        var form = new MainForm();
        using (var bmp = new System.Drawing.Bitmap(1, 1))
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            for (int li = 0; li < I18n.Codes.Length; li++)
            {
                form.SetLanguage(li);
                var issues = new List<string>();
                var interactive = new List<System.Drawing.Rectangle>();
                foreach (Control c in form.Controls)
                {
                    var r = c.Bounds;
                    if (r.Left < 0 || r.Top < 0 || r.Right > form.ClientSize.Width + 1 || r.Bottom > form.ClientSize.Height + 1)
                        issues.Add($"越界 {c.GetType().Name} '{c.Text}' {r}");
                    if (c is Label || c is Button || c is CheckBox)
                    {
                        var parts = (c.Text ?? "").Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
                        float maxW = 0, needH = 0;
                        foreach (var part in parts)
                        {
                            maxW = Math.Max(maxW, g.MeasureString(part, c.Font).Width);
                            needH += g.MeasureString(string.IsNullOrEmpty(part) ? " " : part, c.Font, Math.Max(1, c.Width)).Height;
                        }
                        if (maxW > c.Width + 1 && parts.Length == 1)
                            issues.Add($"截断 {c.GetType().Name} '{c.Text}' 需要 {maxW:F0}px 实有 {c.Width}px");
                        if (needH > c.Height + 3)
                            issues.Add($"高度不足 {c.GetType().Name} '{c.Text}' 需要 {needH:F0}px 实有 {c.Height}px");
                    }
                    if (c is TextBox || c is Button || c is CheckBox)
                        interactive.Add(r);
                }
                for (int a = 0; a < interactive.Count; a++)
                    for (int b = a + 1; b < interactive.Count; b++)
                        if (interactive[a].IntersectsWith(interactive[b]))
                            issues.Add($"交互控件重叠 {interactive[a]} / {interactive[b]}");
                lines.Add($"{I18n.Codes[li]}  client={form.ClientSize.Width}x{form.ClientSize.Height}  issues={issues.Count}");
                lines.AddRange(issues);
            }
        }
        try { System.IO.File.WriteAllLines(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layoutcheck.txt"), lines); } catch { }
        Environment.Exit(0);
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

    readonly Label lblTitle, lblStatus, lblBase, lblInfo;
    readonly Label lblGold, lblReroll, lblBanish, hintGold, hintReroll, hintBanish;
    readonly TextBox tbGold, tbReroll, tbBanish;
    readonly Button btnApply, btnRelocate, btnLang;
    readonly CheckBox cbTop;
    readonly ContextMenuStrip langMenu = new ContextMenuStrip();
    readonly System.Windows.Forms.Timer timer;
    bool busy;
    bool locThreadBusy;

    // 当前状态用 key 保存，切换语言时统一重译
    string statusKey = "s_detecting";
    object[] statusArgs = new object[0];
    System.Drawing.Color statusColor = System.Drawing.Color.Gray;

    public MainForm()
    {
        curLang = I18n.Detect(AppDomain.CurrentDomain.BaseDirectory);
        Width = 430;              // 宽度保持不变
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9F);
        // 窗口图标使用 ApplicationIcon（game_new.ico）

        lblTitle = new Label { Font = new Font("Microsoft YaHei UI", 9.5F, System.Drawing.FontStyle.Bold) };
        lblStatus = new Label { ForeColor = System.Drawing.Color.Gray };
        lblBase = new Label { ForeColor = System.Drawing.Color.Gray };
        lblInfo = new Label { ForeColor = System.Drawing.Color.DimGray };

        lblGold = new Label(); lblReroll = new Label(); lblBanish = new Label();
        hintGold = new Label { ForeColor = System.Drawing.Color.DimGray };
        hintReroll = new Label { ForeColor = System.Drawing.Color.DimGray };
        hintBanish = new Label { ForeColor = System.Drawing.Color.DimGray };
        tbGold = new TextBox { Text = "0", BackColor = System.Drawing.Color.White };
        tbReroll = new TextBox { Text = "0", BackColor = System.Drawing.Color.White };
        tbBanish = new TextBox { Text = "0", BackColor = System.Drawing.Color.White };

        btnApply = new Button(); btnRelocate = new Button();
        btnLang = new Button();   // 右上角语言切换
        cbTop = new CheckBox();

        foreach (Control c in new Control[] {
            lblTitle, lblStatus, lblBase, lblInfo,
            lblGold, lblReroll, lblBanish, hintGold, hintReroll, hintBanish,
            tbGold, tbReroll, tbBanish, btnApply, btnRelocate, btnLang, cbTop }) Controls.Add(c);

        // 语言菜单：各语言以自身名称展示
        for (int i = 0; i < I18n.Codes.Length; i++)
        {
            int idx = i;
            var item = new ToolStripMenuItem(I18n.Names[i]);
            item.Click += (_, _) => { curLang = idx; ApplyLanguage(); };
            langMenu.Items.Add(item);
        }
        btnLang.Click += (_, _) => langMenu.Show(btnLang, new System.Drawing.Point(btnLang.Width, btnLang.Height), ToolStripDropDownDirection.BelowLeft);

        timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += Timer_Tick;

        btnApply.Click += BtnApply_Click;
        btnRelocate.Click += (_, _) => RelocateAsync();
        cbTop.CheckedChanged += (_, _) => TopMost = cbTop.Checked;

        tbGold.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { WriteOne(tbGold, Game.OFF_GOLD, "lbl_gold"); e.SuppressKeyPress = true; } };
        tbReroll.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { WriteOne(tbReroll, Game.OFF_REROLL, "lbl_reroll"); e.SuppressKeyPress = true; } };
        tbBanish.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { WriteOne(tbBanish, Game.OFF_BANISH, "lbl_banish"); e.SuppressKeyPress = true; } };

        Load += (_, _) => { timer.Start(); RelocateAsync(); };
        FormClosing += (_, _) => timer.Stop();

        ApplyLanguage();
    }

    // ===== i18n 与动态布局 =====
    public void SetLanguage(int idx)
    {
        if (idx < 0 || idx >= I18n.Codes.Length) return;
        curLang = idx;
        ApplyLanguage();
    }

    void ApplyLanguage()
    {
        I18n.Current = curLang;
        Text = I18n.S("title");
        lblTitle.Text = I18n.S("title");
        btnLang.Text = I18n.Short[curLang] + " ▾";

        for (int i = 0; i < langMenu.Items.Count; i++)
            ((ToolStripMenuItem)langMenu.Items[i]).Checked = (i == curLang);

        lblGold.Text = I18n.S("lbl_gold");
        lblReroll.Text = I18n.S("lbl_reroll");
        lblBanish.Text = I18n.S("lbl_banish");
        hintGold.Text = I18n.S("hint_row");
        hintReroll.Text = I18n.S("hint_row");
        hintBanish.Text = I18n.S("hint_row");
        btnApply.Text = I18n.S("btn_apply");
        btnRelocate.Text = I18n.S("btn_relocate");
        cbTop.Text = I18n.S("cb_top");
        lblInfo.Text = I18n.S("info");

        lblStatus.Text = I18n.S("status_prefix") + I18n.S(statusKey, statusArgs);
        lblStatus.ForeColor = statusColor;
        Relayout();
        I18n.Save(AppDomain.CurrentDomain.BaseDirectory, curLang);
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

            int labelW = 0, hintW = 0;
            foreach (var l in new[] { lblGold, lblReroll, lblBanish })
                labelW = Math.Max(labelW, Measure(l.Text));
            foreach (var h in new[] { hintGold, hintReroll, hintBanish })
                hintW = Math.Max(hintW, Measure(h.Text));
            labelW = Math.Max(labelW, 56) + 8;
            hintW = Math.Max(hintW, 100);
            int tbW = Math.Min(110, Math.Max(80, innerW - labelW - hintW - 16));

            // 顶行：标题 + 右上角语言按钮
            btnLang.Width = 68; btnLang.Height = 26;
            btnLang.Left = W - M - btnLang.Width;
            btnLang.Top = M;
            lblTitle.Left = M; lblTitle.Top = M + 4;
            lblTitle.Width = Math.Max(60, btnLang.Left - M - gap);
            lblTitle.Height = 22;

            int y = M + 32;
            lblStatus.Left = M; lblStatus.Top = y; lblStatus.Width = innerW; lblStatus.Height = 20; y += 22;
            lblBase.Left = M; lblBase.Top = y; lblBase.Width = innerW; lblBase.Height = 18; y += 24;

            PutRow(lblGold, tbGold, hintGold, y, M, labelW, tbW, hintW, rowH); y += rowH;
            PutRow(lblReroll, tbReroll, hintReroll, y, M, labelW, tbW, hintW, rowH); y += rowH;
            PutRow(lblBanish, tbBanish, hintBanish, y, M, labelW, tbW, hintW, rowH); y += rowH;

            int btnH = 28, btnGap = 10, halfW = (innerW - btnGap) / 2;
            btnApply.Left = M; btnApply.Top = y; btnApply.Width = halfW; btnApply.Height = btnH;
            btnRelocate.Left = M + halfW + btnGap; btnRelocate.Top = y;
            btnRelocate.Width = innerW - halfW - btnGap; btnRelocate.Height = btnH;
            y += btnH + 12;

            cbTop.Left = M; cbTop.Top = y; cbTop.Width = innerW; cbTop.Height = 22; y += 28;

            lblInfo.Left = M; lblInfo.Top = y; lblInfo.Width = innerW;
            int infoH = (int)Math.Ceiling(g.MeasureString(lblInfo.Text, f, innerW).Height) + 6;
            lblInfo.Height = Math.Max(infoH, 40);
            y += lblInfo.Height;

            ClientSize = new System.Drawing.Size(W, y + M);
        }
    }

    static void PutRow(Label lab, TextBox tb, Label right, int y, int m, int labelW, int tbW, int rightW, int rowH)
    {
        lab.Left = m; lab.Top = y + (rowH - 20) / 2; lab.Width = labelW; lab.Height = 20;
        tb.Left = m + labelW + 8; tb.Top = y + (rowH - 23) / 2; tb.Width = tbW; tb.Height = 23;
        right.Left = tb.Left + tbW + 8;
        right.Top = y + (rowH - 20) / 2;
        right.Width = rightW;
        right.Height = 20;
    }

    void SetStatus(string key, System.Drawing.Color color, params object[] args)
    {
        statusKey = key; statusArgs = args; statusColor = color;
        lblStatus.Text = I18n.S("status_prefix") + I18n.S(key, args);
        lblStatus.ForeColor = color;
    }

    void Log(string msg)
    {
        try { System.IO.File.AppendAllText(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "gui.log"),
            DateTime.Now.ToString("HH:mm:ss") + " " + msg + "\r\n"); } catch { }
    }

    // 后台定位：全内存扫描放后台线程，UI 不卡死；定位后只读取一次数值作参考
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
                if (Game.FindPid() == 0) { baseAddr = 0; SetStatus("s_game_closed", System.Drawing.Color.OrangeRed); lblBase.Text = ""; return; }
                pid = proc;
                if (of == 1) { SetStatus("s_open_fail", System.Drawing.Color.OrangeRed); return; }
                if (f == 0)
                {
                    baseAddr = 0;
                    SetStatus("s_not_found", System.Drawing.Color.OrangeRed);
                    lblBase.Text = "";
                }
                else
                {
                    baseAddr = f;
                    SetStatus("s_ready", System.Drawing.Color.ForestGreen);
                    lblBase.Text = $"PID={pid}  角色基址 0x{baseAddr:X}";
                    ReadOnce();   // 只读取一次，之后不再自动刷新
                }
            }));
        });
    }

    // 定位成功后读一次当前值作为参考；之后不再刷新，避免覆盖用户输入
    void ReadOnce()
    {
        IntPtr h = Game.Open(pid, false);
        if (h == IntPtr.Zero) return;
        try
        {
            tbGold.Text = Game.ReadI32(h, baseAddr, Game.OFF_GOLD).ToString();
            tbReroll.Text = Game.ReadI32(h, baseAddr, Game.OFF_REROLL).ToString();
            tbBanish.Text = Game.ReadI32(h, baseAddr, Game.OFF_BANISH).ToString();
        }
        finally { Native.CloseHandle(h); }
    }

    // 轻量状态检测：进程存活 + PID 是否变化
    void CheckState()
    {
        int p = Game.FindPid();
        if (p == 0)
        {
            if (pid != 0 || baseAddr != 0)
            {
                pid = 0; baseAddr = 0;
                SetStatus("s_no_game_wait", System.Drawing.Color.OrangeRed);
                lblBase.Text = "";
            }
        }
        else if (p != pid && baseAddr != 0)
        {
            Log($"checkstate: pid {pid}->{p}, clear stale base 0x{baseAddr:X}");
            pid = p; baseAddr = 0;
            lblBase.Text = "";
            SetStatus("s_restart", System.Drawing.Color.DodgerBlue);
        }
        else pid = p;
    }

    void Timer_Tick(object? sender, EventArgs e)
    {
        if (busy) return;
        CheckState();
    }

    // 统一写入入口：进程在 + 基址新鲜；失效时自动后台重定位并重放写入
    void DoWrite(Action<IntPtr, long> write)
    {
        int p = Game.FindPid();
        if (p == 0) { baseAddr = 0; pid = 0; SetStatus("s_no_game_short", System.Drawing.Color.OrangeRed); Log("write: game not running"); return; }

        bool needLocate = (p != pid || baseAddr == 0);
        if (!needLocate)
        {
            IntPtr rh = Game.Open(p, false);
            if (rh == IntPtr.Zero) { SetStatus("s_read_fail", System.Drawing.Color.OrangeRed); Log("write: open read failed"); return; }
            bool valid = Game.Validate(rh, baseAddr);
            Native.CloseHandle(rh);
            needLocate = !valid;
        }

        if (needLocate)
        {
            Log($"write: need relocate (curPid={p} oldPid={pid} base=0x{baseAddr:X})");
            baseAddr = 0; pid = p;
            pendingReplay = write;
            SetStatus("s_relocating", System.Drawing.Color.DodgerBlue);
            RelocateThen(p);
            return;
        }

        pendingReplay = null;
        ExecWrite(write);
    }

    void ExecWrite(Action<IntPtr, long> write)
    {
        int p = Game.FindPid();
        if (p == 0 || baseAddr == 0) return;
        IntPtr h = Game.Open(p, true);
        if (h == IntPtr.Zero) { SetStatus("s_write_handle_fail", System.Drawing.Color.OrangeRed); Log("write: open write failed"); return; }
        busy = true;
        try { Log($"write: execute pid={p} base=0x{baseAddr:X}"); write(h, baseAddr); }
        finally { Native.CloseHandle(h); busy = false; }
    }

    Action<IntPtr, long>? pendingReplay;

    void RelocateThen(int p)
    {
        if (locThreadBusy) return;
        locThreadBusy = true;
        System.Threading.Tasks.Task.Run(() =>
        {
            long found = 0; int fail = 0;
            IntPtr h = Game.Open(p, false);
            if (h == IntPtr.Zero) fail = 1;
            else { try { found = Game.Locate(h, null); } finally { Native.CloseHandle(h); } }
            long f = found; int ff = fail; int proc = p;
            BeginInvoke(new Action(() =>
            {
                locThreadBusy = false;
                Log($"relocate: pid={proc} found=0x{f:X} fail={ff}");
                if (f == 0) { SetStatus("s_relocate_fail", System.Drawing.Color.OrangeRed); return; }
                pid = proc; baseAddr = f;
                lblBase.Text = $"PID={pid}  角色基址 0x{baseAddr:X}";
                SetStatus("s_relocated_writing", System.Drawing.Color.ForestGreen);
                if (pendingReplay != null) { var a = pendingReplay; pendingReplay = null; ExecWrite(a); }
            }));
        });
    }

    void WriteOne(TextBox tb, int off, string labelKey)
    {
        int val;
        if (!int.TryParse(tb.Text.Trim(), out val))
        { SetStatus("s_invalid_int", System.Drawing.Color.OrangeRed, I18n.S(labelKey)); return; }
        DoWrite((h, b) =>
        {
            bool ok = Game.Write(h, b + off, BitConverter.GetBytes(val));
            int back = Game.ReadI32(h, b, off);
            SetStatus(ok && back == val ? "s_written_one" : "s_written_one_fail",
                ok && back == val ? System.Drawing.Color.ForestGreen : System.Drawing.Color.OrangeRed,
                ok && back == val ? val.ToString() : back.ToString());
        });
    }

    void BtnApply_Click(object? sender, EventArgs e)
    {
        if (!int.TryParse(tbGold.Text.Trim(), out int gold)
            || !int.TryParse(tbReroll.Text.Trim(), out int reroll)
            || !int.TryParse(tbBanish.Text.Trim(), out int banish))
        { SetStatus("s_invalid_all", System.Drawing.Color.OrangeRed); return; }
        DoWrite((h, b) =>
        {
            bool g = Game.Write(h, b + Game.OFF_GOLD, BitConverter.GetBytes(gold));
            bool r = Game.Write(h, b + Game.OFF_REROLL, BitConverter.GetBytes(reroll));
            bool bb2 = Game.Write(h, b + Game.OFF_BANISH, BitConverter.GetBytes(banish));
            int bg = Game.ReadI32(h, b, Game.OFF_GOLD);
            int br = Game.ReadI32(h, b, Game.OFF_REROLL);
            int bx = Game.ReadI32(h, b, Game.OFF_BANISH);
            bool all = g && r && bb2 && bg == gold && br == reroll && bx == banish;
            SetStatus(all ? "s_written_all" : "s_written_all_fail",
                all ? System.Drawing.Color.ForestGreen : System.Drawing.Color.OrangeRed,
                bg, br, bx);
        });
    }
}
