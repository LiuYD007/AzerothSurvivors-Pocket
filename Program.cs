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
        ApplicationConfiguration.Initialize();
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
            try { System.IO.File.WriteAllLines(@"D:\Workspace\Azeroth\AzerothPocket\testwrite.txt", log); } catch { }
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
            try { System.IO.File.WriteAllLines(@"D:\Workspace\Azeroth\AzerothPocket\flowtest.txt", log); } catch { }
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
            try { System.IO.File.WriteAllLines(@"D:\Workspace\Azeroth\AzerothPocket\selftest.txt", log); } catch { }
            Environment.Exit(exit);
        }
    }
}

sealed class MainForm : Form
{
    int pid;
    long baseAddr;
    readonly Label lblStatus, lblBase, lblInfo;
    readonly TextBox tbGold, tbReroll, tbBanish;
    readonly Button btnApply, btnRelocate;
    readonly CheckBox cbTop;
    readonly System.Windows.Forms.Timer timer;
    bool busy;   // 后台定位或写入中，避免并发操作内存

    public MainForm()
    {
        Text = "艾泽拉斯幸存者 · 局内助手";
        Width = 430; Height = 360;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Microsoft YaHei UI", 9F);
        // 窗口图标使用 ApplicationIcon（game_new.ico），不再从游戏 exe 提取旧图标

        lblStatus = new Label { Left=20, Top=16, Width=380, Height=22, Text="状态：检测中…", ForeColor=System.Drawing.Color.Gray };
        lblBase = new Label { Left=20, Top=40, Width=380, Height=20, Text="", ForeColor=System.Drawing.Color.Gray };
        Controls.Add(lblStatus); Controls.Add(lblBase);

        int y = 78;
        Controls.Add(Row("金币", y, out tbGold, Game.OFF_GOLD));
        Controls.Add(Row("重抽", y+38, out tbReroll, Game.OFF_REROLL));
        Controls.Add(Row("放逐", y+76, out tbBanish, Game.OFF_BANISH));

        btnApply = new Button { Text="写入数值", Left=20, Top=y+120, Width=170, Height=32 };
        btnRelocate = new Button { Text="重新定位", Left=210, Top=y+120, Width=190, Height=32 };
        btnApply.Click += BtnApply_Click;
        btnRelocate.Click += (_, _) => RelocateAsync();
        Controls.Add(btnApply); Controls.Add(btnRelocate);

        cbTop = new CheckBox { Text="窗口置顶（全屏游戏时保持在上层）", Left=20, Top=y+162, Width=380, Height=22 };
        cbTop.CheckedChanged += (_, _) => TopMost = cbTop.Checked;
        Controls.Add(cbTop);

        lblInfo = new Label { Left=20, Top=y+192, Width=385, Height=44, ForeColor=System.Drawing.Color.DimGray,
            Text="数值不再自动刷新：定位后读取一次，改完点「写入数值」直接覆盖内存。\r\n换局后状态栏会提示，点「重新定位」即可。勾选置顶可在全屏游戏上操作。" };
        Controls.Add(lblInfo);

        timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += Timer_Tick;
        Load += (_, _) => { timer.Start(); RelocateAsync(); };
        FormClosing += (_, _) => timer.Stop();
    }

    // 一个输入框 + 提示；输入框始终可编辑，回车写入单项
    Control Row(string name, int y, out TextBox tb, int off)
    {
        var panel = new Panel { Left=20, Top=y, Width=385, Height=34 };
        panel.Controls.Add(new Label { Text=name, Left=0, Top=8, Width=44, Height=20 });
        var box = new TextBox { Left=52, Top=4, Width=110, Height=24, Text="0", BackColor=System.Drawing.Color.White };
        tb = box;
        panel.Controls.Add(box);
        panel.Controls.Add(new Label { Text="← 直接输入，回车写入单项", Left=172, Top=8, Width=210, Height=20, ForeColor=System.Drawing.Color.DimGray });
        box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { WriteOne(box, off); e.SuppressKeyPress=true; } };
        return panel;
    }

    void SetStatus(string text, System.Drawing.Color color)
    {
        lblStatus.Text = "状态：" + text;
        lblStatus.ForeColor = color;
    }

    void Log(string msg)
    {
        try { System.IO.File.AppendAllText(@"D:\Workspace\Azeroth\AzerothPocket\gui.log",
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
            SetStatus("游戏未运行，请先启动并进入一局", System.Drawing.Color.OrangeRed);
            lblBase.Text = "";
            return;
        }
        busy = true;
        SetStatus("定位中…（扫描内存，约几秒，界面仍可操作）", System.Drawing.Color.DodgerBlue);
        System.Threading.Tasks.Task.Run(() =>
        {
            long found = 0; int openFail = 0;
            IntPtr h = Game.Open(p, false);
            if (h == IntPtr.Zero) openFail = 1;
            else
            {
                try { found = Game.Locate(h); }
                finally { Native.CloseHandle(h); }
            }
            long f = found; int of = openFail; int proc = p;
            BeginInvoke(new Action(() =>
            {
                busy = false;
                if (Game.FindPid() == 0) { baseAddr=0; SetStatus("游戏已关闭（等待重开）", System.Drawing.Color.OrangeRed); lblBase.Text=""; return; }
                pid = proc;
                if (of == 1) { SetStatus("打开进程失败（权限不足？）", System.Drawing.Color.OrangeRed); return; }
                if (f == 0)
                {
                    baseAddr = 0;
                    SetStatus("未找到角色，请进入对局后点「重新定位」", System.Drawing.Color.OrangeRed);
                    lblBase.Text = "";
                }
                else
                {
                    baseAddr = f;
                    SetStatus("已定位，可直接改数值并写入", System.Drawing.Color.ForestGreen);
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

    // 轻量状态检测：进程存活 + PID 是否变化。
    // 关键：游戏重开后 PID 变化必须让旧基址作废，否则会一直往旧地址写→「修改不了」。
    void CheckState()
    {
        int p = Game.FindPid();
        if (p == 0)
        {
            if (pid != 0 || baseAddr != 0)
            {
                pid = 0; baseAddr = 0;
                SetStatus("游戏未运行（等待启动）", System.Drawing.Color.OrangeRed);
                lblBase.Text = "";
            }
        }
        else if (p != pid && baseAddr != 0)
        {
            // 游戏重开了：旧地址作废。下次点写入时 DoWrite 会自动重新定位。
            Log($"checkstate: pid {pid}->{p}, clear stale base 0x{baseAddr:X}");
            pid = p; baseAddr = 0;
            lblBase.Text = "";
            SetStatus("检测到游戏重开，点写入时会自动重新定位", System.Drawing.Color.DodgerBlue);
        }
        else pid = p;
    }

    void Timer_Tick(object? sender, EventArgs e)
    {
        if (busy) return;
        CheckState();
    }

    // 统一写入入口：确保「进程在 + 基址新鲜」后执行 write(h, base)。
    // 游戏重开导致 PID 变化、或基址失效时，自动后台重定位，定位成功后重放本次写入。
    void DoWrite(Action<IntPtr, long> write)
    {
        int p = Game.FindPid();
        if (p == 0) { baseAddr=0; pid=0; SetStatus("游戏未运行", System.Drawing.Color.OrangeRed); Log("write: game not running"); return; }

        bool needLocate = (p != pid || baseAddr == 0);
        if (!needLocate)
        {
            IntPtr rh = Game.Open(p, false);
            if (rh == IntPtr.Zero) { SetStatus("无法读取进程（权限不足？）", System.Drawing.Color.OrangeRed); Log("write: open read failed"); return; }
            bool valid = Game.Validate(rh, baseAddr);
            Native.CloseHandle(rh);
            needLocate = !valid;
        }

        if (needLocate)
        {
            Log($"write: need relocate (curPid={p} oldPid={pid} base=0x{baseAddr:X})");
            baseAddr = 0; pid = p;
            pendingReplay = write;   // 定位成功后重放本次写入
            SetStatus("游戏已更换/地址失效，正在重新定位后写入…", System.Drawing.Color.DodgerBlue);
            RelocateThen(p);
            return;   // 等定位回调重放
        }

        // 基址有效，直接写入
        pendingReplay = null;
        ExecWrite(write);
    }

    void ExecWrite(Action<IntPtr, long> write)
    {
        int p = Game.FindPid();
        if (p == 0 || baseAddr == 0) return;
        IntPtr h = Game.Open(p, true);
        if (h == IntPtr.Zero) { SetStatus("无法打开写入句柄（权限不足？）", System.Drawing.Color.OrangeRed); Log("write: open write failed"); return; }
        busy = true;
        try
        {
            Log($"write: execute pid={p} base=0x{baseAddr:X}");
            write(h, baseAddr);
        }
        finally { Native.CloseHandle(h); busy = false; }
    }

    // 后台定位，定位成功后更新 UI 并回调 afterLocate（用于重放写入）
    void RelocateThen(int p)
    {
        if (locating) return;
        locating = true;
        System.Threading.Tasks.Task.Run(() =>
        {
            long found = 0; int fail = 0;
            IntPtr h = Game.Open(p, false);
            if (h == IntPtr.Zero) fail = 1;
            else { try { found = Game.Locate(h); } finally { Native.CloseHandle(h); } }
            long f = found; int ff = fail; int proc = p;
            BeginInvoke(new Action(() =>
            {
                locating = false;
                Log($"relocate: pid={proc} found=0x{f:X} fail={ff}");
                if (f == 0) { SetStatus("定位失败：请先进入对局，再点写入", System.Drawing.Color.OrangeRed); return; }
                pid = proc; baseAddr = f;
                lblBase.Text = $"PID={pid}  角色基址 0x{baseAddr:X}";
                SetStatus("已重新定位，正在写入…", System.Drawing.Color.ForestGreen);
                // 定位成功后重放写入
                if (pendingReplay != null) { var a = pendingReplay; pendingReplay = null; ExecWrite(a); }
            }));
        });
    }
    bool locating;
    Action<IntPtr, long>? pendingReplay;

    void WriteOne(TextBox tb, int off)
    {
        if (!TryParse(tb.Text, out int val)) { SetStatus("请输入有效整数", System.Drawing.Color.OrangeRed); return; }
        DoWrite((h, b) =>
        {
            bool ok = Game.Write(h, b + off, BitConverter.GetBytes(val));
            int back = Game.ReadI32(h, b, off);
            SetStatus(ok && back == val ? $"已写入 {val}" : $"写入未生效（回读={back}），请进对局后重试",
                ok && back == val ? System.Drawing.Color.ForestGreen : System.Drawing.Color.OrangeRed);
        });
    }

    void BtnApply_Click(object? sender, EventArgs e)
    {
        if (!TryParse(tbGold.Text, out int gold) || !TryParse(tbReroll.Text, out int reroll) || !TryParse(tbBanish.Text, out int banish))
        { SetStatus("三个框都需要是有效整数", System.Drawing.Color.OrangeRed); return; }
        DoWrite((h, b) =>
        {
            bool g = Game.Write(h, b + Game.OFF_GOLD, BitConverter.GetBytes(gold));
            bool r = Game.Write(h, b + Game.OFF_REROLL, BitConverter.GetBytes(reroll));
            bool bb2 = Game.Write(h, b + Game.OFF_BANISH, BitConverter.GetBytes(banish));
            int bg = Game.ReadI32(h, b, Game.OFF_GOLD);
            int br = Game.ReadI32(h, b, Game.OFF_REROLL);
            int bx = Game.ReadI32(h, b, Game.OFF_BANISH);
            bool all = g && r && bb2 && bg == gold && br == reroll && bx == banish;
            SetStatus(all ? "已写入三项" : $"写入未生效（回读 {bg}/{br}/{bx}），请进对局后重试",
                all ? System.Drawing.Color.ForestGreen : System.Drawing.Color.OrangeRed);
        });
    }

    static bool TryParse(string? s, out int v) => int.TryParse(s?.Trim(), out v);
}
