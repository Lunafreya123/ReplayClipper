// CaptureMenu.cs —— 用手柄保存：按下设置里选的那个键（或按先后按下的组合键），稍停一下，屏幕底部淡入一条横栏，列出"完整视频"
// 和各个保存时长；左右选择（按住连续移动，胶囊滑过去），✕ 确定，○ 返回。很快又按一下（连按两下）：直接保存最短的那一档。样式和操作照的是 PS5 的"保存最近的游戏游玩过程"。
//
// 几件不那么显然的事：
//   - 片段结束在按下按键的那一刻，而不是在菜单里按确定的那一刻：按下后请录制组件把缓存"定格"（RecSnapshot），
//     选好时长后从定格里取。屏幕上的画面要过半秒多才进到缓存里（编码、封装都要时间；在这台开发机上量得 0.5 到 0.7 秒），
//     所以定格放在按下之后 0.8 秒：这样按下前的最后一刻一定在片段里，结尾至多多出零点几秒。
//   - 菜单出现在正在录制的那台显示器上（游戏就在那里），不管当时焦点在哪个窗口。
//   - 菜单和它身后那层盖住整块屏幕的透明窗口拿着焦点，鼠标、键盘因此到不了游戏。手柄不归窗口管：游戏是直接向设备
//     要数据的，在不在前台都读得到。不借助游戏之外的东西（Steam 输入、驱动、注入），唯一的办法是在菜单开着的时候
//     把游戏进程整个暂停。它的画面因此定住；恢复后游戏会按真实时间往前跳。这一项可以在设置里关掉（联机游戏应当关掉）。
//   - 菜单和右上角的提示都标了"不参与截取"，不会被录进片段。
//
// 这些都在后台线程上（和托盘、快捷键、提示同一个线程）。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ReplayClipper
{
    static partial class Program
    {
        // ------------------------------------------------------------------ 系统接口

        static class MenuNative
        {
            [StructLayout(LayoutKind.Sequential)]
            public struct RECT { public int Left, Top, Right, Bottom; }
            [StructLayout(LayoutKind.Sequential)]
            public struct POINT { public int X, Y; }
            [StructLayout(LayoutKind.Sequential)]
            public struct SIZE { public int cx, cy; }
            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
            [StructLayout(LayoutKind.Sequential)]
            public struct MONITORINFO { public int cbSize; public RECT Monitor, Work; public uint Flags; }
            [StructLayout(LayoutKind.Sequential)]
            public struct INPUT { public uint Type; public InputUnion U; }
            [StructLayout(LayoutKind.Explicit)]
            public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT Mouse; [FieldOffset(0)] public KEYBDINPUT Key; }
            [StructLayout(LayoutKind.Sequential)]
            public struct MOUSEINPUT { public int Dx, Dy; public uint Data, Flags, Time; public IntPtr Extra; }
            [StructLayout(LayoutKind.Sequential)]
            public struct KEYBDINPUT { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }
            [StructLayout(LayoutKind.Sequential)]
            public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
            public delegate bool WindowProc(IntPtr h, IntPtr l);

            [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
            [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
            [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
            [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
            [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
            [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
            [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
            [DllImport("user32.dll")] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
            [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG m, IntPtr h, uint min, uint max, uint remove);
            [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
            [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
            [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
            [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
            [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
            [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
            [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);
            [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int cy, uint flags);
            [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int max);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
            [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
            [DllImport("user32.dll")] public static extern bool EnumWindows(WindowProc callback, IntPtr l);
            [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
            [DllImport("user32.dll", SetLastError = true)]
            public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dcTo, ref POINT to, ref SIZE size, IntPtr dcFrom, ref POINT from, int key, ref BLENDFUNCTION blend, int flags);
            [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
            public static extern bool UpdateLayeredWindowAlpha(IntPtr h, IntPtr dcTo, IntPtr to, IntPtr size, IntPtr dcFrom, IntPtr from, int key, ref BLENDFUNCTION blend, int flags);
            // 只交出变了的那一块（prcDirty）：指针字段指向非托管内存里的 POINT、SIZE、BLENDFUNCTION、RECT
            [StructLayout(LayoutKind.Sequential)]
            public struct UPDATELAYEREDWINDOWINFO { public int cbSize; public IntPtr hdcDst, pptDst, psize, hdcSrc, pptSrc; public int crKey; public IntPtr pblend; public int dwFlags; public IntPtr prcDirty; }
            [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindowIndirect(IntPtr h, ref UPDATELAYEREDWINDOWINFO info);
            [DllImport("dwmapi.dll")] public static extern int DwmFlush();
            [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
            [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int x1, int y1, uint rop);
            [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
            [StructLayout(LayoutKind.Sequential)]
            public struct BITMAPINFOHEADER
            {
                public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount;
                public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant;
            }
            [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER info, uint usage, out IntPtr bits, IntPtr section, uint offset);
            [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")] public static extern void CopyMemory(IntPtr to, IntPtr from, UIntPtr count);
            [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
            [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
            [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
            [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
            [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
            [DllImport("user32.dll")] public static extern bool ClipCursor(IntPtr rect);
            [DllImport("user32.dll")] public static extern bool GetClipCursor(out RECT rect);
            [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
            [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
            [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
            [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
            [DllImport("ntdll.dll")] public static extern int NtSuspendProcess(IntPtr process);
            [DllImport("ntdll.dll")] public static extern int NtResumeProcess(IntPtr process);

            public static string ProcessName(uint pid)
            {
                try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch { return "?"; }
            }

            // 日志里怎么称呼一个窗口：进程名、标题、窗口类
            public static string Describe(IntPtr h)
            {
                if (h == IntPtr.Zero) return "(nothing)";
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                var cls = new StringBuilder(256);
                var title = new StringBuilder(256);
                GetClassName(h, cls, 256);
                GetWindowText(h, title, 256);
                return ProcessName(pid) + ".exe \"" + title + "\" (" + cls + ")";
            }

            static bool SameRect(RECT a, RECT b)
            {
                return a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;
            }

            // 是不是一个真正全屏的程序（游戏，无边框的也算），而不是桌面或别人的悬浮层
            static bool IsFullScreenApp(IntPtr h, uint ownPid, out RECT monitor)
            {
                monitor = new RECT();
                if (h == IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h)) return false;
                int cloaked = 0;
                DwmGetWindowAttribute(h, 14, out cloaked, 4);
                if (cloaked != 0) return false;
                long ex = GetWindowLongPtr(h, -20).ToInt64();
                if ((ex & (0x00000020 | 0x00000080 | 0x08000000)) != 0) return false;      // 点击穿透、工具窗口、从不激活：悬浮层
                RECT r;
                if (!GetWindowRect(h, out r)) return false;
                var mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfoW(MonitorFromWindow(h, 2), ref mi)) return false;
                monitor = mi.Monitor;
                if (r.Left > monitor.Left || r.Top > monitor.Top || r.Right < monitor.Right || r.Bottom < monitor.Bottom) return false;
                var cls = new StringBuilder(256);
                GetClassName(h, cls, 256);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Windows.UI.Core.CoreWindow") return false;
                uint pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid == ownPid) return false;
                string name = ProcessName(pid).ToLowerInvariant();
                // 不是桌面，也不是 Steam 自己的全屏界面（大屏幕模式）：那不是游戏
                return name != "explorer" && name != "dwm" && name != "steamwebhelper" && name != "steam" && name != "?";
            }

            // 指定的那台显示器（正在录制的那台）上全屏的程序：前台窗口是的话就是它，否则从窗口堆叠的最上面往下找。
            // 不知道是哪台显示器时：前台窗口在它自己那台上全屏的话，就是它。
            public static IntPtr FindFullScreenApp(IntPtr foreground, bool haveDisplay, RECT display)
            {
                uint own = (uint)Process.GetCurrentProcess().Id;
                RECT m;
                if (IsFullScreenApp(foreground, own, out m) && (!haveDisplay || SameRect(m, display))) return foreground;
                if (!haveDisplay) return IntPtr.Zero;
                IntPtr found = IntPtr.Zero;
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    RECT mm;
                    if (!IsFullScreenApp(h, own, out mm) || !SameRect(mm, display)) return true;
                    found = h;
                    return false;
                }, IntPtr.Zero);
                return found;
            }

            // 仅测试用：指定名字的进程的任意一个可见窗口，充当"游戏"
            public static IntPtr FindWindowOfProcess(string name)
            {
                IntPtr found = IntPtr.Zero;
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (!IsWindowVisible(h) || !string.Equals(ProcessName(pid), name, StringComparison.OrdinalIgnoreCase)) return true;
                    found = h;
                    return false;
                }, IntPtr.Zero);
                return found;
            }

            static bool WaitForeground(IntPtr target, int ms)
            {
                var sw = Stopwatch.StartNew();
                do
                {
                    if (GetForegroundWindow() == target) return true;
                    Thread.Sleep(1);
                } while (sw.ElapsedMilliseconds < ms);
                return GetForegroundWindow() == target;
            }

            // 后台程序不能想拿焦点就拿：除非"刚收到过输入"之类的条件成立，系统会拒绝 SetForegroundWindow。
            // 四种办法，从最不打扰的到最打扰的；返回哪一种成了，都不成返回 null。
            // hotkeyOwner：本线程上专门用来收那一个热键消息的窗口。
            public static string TakeFocus(IntPtr target, IntPtr hotkeyOwner)
            {
                if (GetForegroundWindow() == target) return "already";

                // （被拒绝是立刻知道的；成了才需要等它生效）
                if (SetForegroundWindow(target) && WaitForeground(target, 15)) return "plain";

                // 自己造一个输入事件：鼠标移动 0 个像素
                var move = new INPUT[1];
                move[0].Type = 0;
                move[0].U.Mouse.Flags = 0x0001;
                SendInput(1, move, Marshal.SizeOf(typeof(INPUT)));
                SetForegroundWindow(target);
                if (WaitForeground(target, 25)) return "empty input";

                // 自己登记一个热键、自己按下它：收到 WM_HOTKEY 的一方可以拿焦点
                uint vk = 0;
                for (uint k = 0x87; k >= 0x7C && vk == 0; k--)                    // F24 往下到 F13
                    if (RegisterHotKey(hotkeyOwner, 0x7001, 0x4000, k)) vk = k;   // MOD_NOREPEAT
                if (vk != 0)
                {
                    try
                    {
                        var key = new INPUT[2];
                        key[0].Type = 1; key[0].U.Key.Vk = (ushort)vk;
                        key[1].Type = 1; key[1].U.Key.Vk = (ushort)vk; key[1].U.Key.Flags = 2;
                        SendInput(2, key, Marshal.SizeOf(typeof(INPUT)));
                        var sw = Stopwatch.StartNew();
                        MSG m;
                        bool got = false;
                        while (!got && sw.ElapsedMilliseconds < 120)
                        {
                            got = PeekMessage(out m, hotkeyOwner, 0x0312, 0x0312, 1);
                            if (!got) Thread.Sleep(1);
                        }
                        if (got)
                        {
                            SetForegroundWindow(target);
                            if (WaitForeground(target, 25)) return "own hotkey";
                        }
                    }
                    finally { UnregisterHotKey(hotkeyOwner, 0x7001); }
                }

                // 接到正拿着焦点的那个线程的输入队列上
                uint pid, other = GetWindowThreadProcessId(GetForegroundWindow(), out pid), me = GetCurrentThreadId();
                if (other != 0 && other != me && AttachThreadInput(me, other, true))
                {
                    try
                    {
                        BringWindowToTop(target);
                        SetForegroundWindow(target);
                    }
                    finally { AttachThreadInput(me, other, false); }
                    if (WaitForeground(target, 25)) return "attached input queue";
                }
                return null;
            }

            // WDA_EXCLUDEFROMCAPTURE（Windows 10 2004 起）：这个窗口不参与截取，录不进片段
            public static void ExcludeFromCapture(IntPtr handle)
            {
                if (MenuDebugRecorded) return;
                try { SetWindowDisplayAffinity(handle, 0x11); } catch { }
            }
        }

        // ------------------------------------------------------------------ 暂停游戏

        // 菜单开着的时候把游戏进程暂停（挂起），这样它读不到用来操作菜单的那些键。不往游戏里注入任何东西。
        // 万一本程序在游戏暂停期间意外退出，由"看护"把游戏叫醒：它是本程序的另一份（--resume-guard），
        // 暂停时启动，等到游戏被恢复（记录文件没了）或者本程序没了为止。
        static class GamePause
        {
            static IntPtr handle = IntPtr.Zero;
            public static uint Pid;
            public static bool Paused { get { return handle != IntPtr.Zero; } }

            static string PidFile { get { return Path.Combine(DataDir, "paused.pid"); } }

            // 返回 null = 暂停了；否则是没暂停成的原因
            public static string Pause(uint pid)
            {
                if (Paused) return "another process is still paused";
                IntPtr h = MenuNative.OpenProcess(0x0800, false, pid);        // PROCESS_SUSPEND_RESUME
                if (h == IntPtr.Zero) return "OpenProcess failed, error " + Marshal.GetLastWin32Error();
                try
                {
                    File.WriteAllText(PidFile, pid.ToString());
                    var guard = new ProcessStartInfo(Assembly_Location(), "--resume-guard " + Process.GetCurrentProcess().Id + " \"" + PidFile + "\"");
                    guard.UseShellExecute = false;
                    Process.Start(guard).Dispose();
                }
                catch (Exception ex) { Log("pad: the guard could not be started: " + ex.Message); }
                int status = MenuNative.NtSuspendProcess(h);
                if (status != 0)
                {
                    MenuNative.CloseHandle(h);
                    try { File.Delete(PidFile); } catch { }
                    return "NtSuspendProcess failed, status 0x" + status.ToString("X8");
                }
                handle = h;
                Pid = pid;
                return null;
            }

            public static void Resume()
            {
                if (!Paused) return;
                MenuNative.NtResumeProcess(handle);
                MenuNative.CloseHandle(handle);
                handle = IntPtr.Zero;
                try { File.Delete(PidFile); } catch { }
            }

            static string Assembly_Location()
            {
                return System.Reflection.Assembly.GetExecutingAssembly().Location;
            }

            // 看护进程做的事（Main 里一开头就转到这里，不加载别的）
            public static int Guard(string[] args)
            {
                try
                {
                    int parent = int.Parse(args[1]);
                    string file = args[2];
                    using (Process p = Process.GetProcessById(parent))
                        while (!p.WaitForExit(200))
                            if (!File.Exists(file)) return 0;        // 游戏已经被恢复了：没有要看护的了
                    if (!File.Exists(file)) return 0;
                    uint pid = uint.Parse(File.ReadAllText(file).Trim());
                    IntPtr h = MenuNative.OpenProcess(0x0800, false, pid);
                    if (h != IntPtr.Zero)
                    {
                        MenuNative.NtResumeProcess(h);
                        MenuNative.CloseHandle(h);
                    }
                    File.Delete(file);
                }
                catch { }
                return 0;
            }
        }

        // ------------------------------------------------------------------ 窗口

        // 盖住整块屏幕、几乎看不见的一层。菜单开着时，点在游戏画面上的鼠标都落在它身上（或者菜单上），到不了游戏。
        class MenuBackdrop : Form
        {
            public Action<MouseButtons> Pressed;

            public MenuBackdrop()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                BackColor = Color.Black;
                Opacity = 0.01;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008;      // 从不激活；不进任务栏；保持在最上面
                    return cp;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                MenuNative.ExcludeFromCapture(Handle);
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (Pressed != null) Pressed(e.Button);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0021)                 // WM_MOUSEACTIVATE：点击照收，焦点留在菜单上
                {
                    m.Result = new IntPtr(3);        // MA_NOACTIVATE
                    return;
                }
                base.WndProc(ref m);
            }

            public void Cover(Rectangle area)
            {
                Bounds = area;
                if (!Visible) Show();
                MenuNative.SetWindowPos(Handle, new IntPtr(-1), area.X, area.Y, area.Width, area.Height, 0x0010);
            }
        }

        // 只为拿焦点时那一个临时热键存在的窗口（见 MenuNative.TakeFocus），免得和保存用的全局快捷键的消息混在一起
        class FocusHelperWindow : NativeWindow
        {
            public FocusHelperWindow()
            {
                var cp = new CreateParams();
                cp.Style = unchecked((int)0x80000000);      // WS_POPUP，从不显示
                cp.ExStyle = 0x00000080;
                CreateHandle(cp);
            }
        }

        // 菜单本身。照的是 PS5 上"保存最近的游戏游玩过程"那一屏：屏幕底部一条深色横栏；左上角是标题和
        // "已经录了多久 / 最多留多久"；下面一排是各个选择（完整视频，然后是各个时长），选中的那个在一枚浅色胶囊里；
        // 比已经录下的还长的选择是灰的，选中它时上方的白色气泡会说明。
        // 跟着屏幕刷新走的节拍：一条后台线程等每一次画面合成（DwmFlush 返回），记下这一刻，给窗口发一条消息；
        // 窗口在自己的线程上按这一刻算动画、画下一帧。所以帧和帧之间的间隔和屏幕刷新一样均匀（60、144 Hz 都是），
        // 不像普通定时器那样 15、16 毫秒一跳、和刷新对不上拍。窗口来不及处理时不会堆消息，处理时用的是最新的那一刻。
        sealed class VsyncTicker
        {
            public const int Tick = 0x8000 + 0x51;                    // WM_APP + 0x51
            static readonly Stopwatch Watch = Stopwatch.StartNew();
            public static double Now { get { return Watch.Elapsed.TotalMilliseconds; } }

            readonly ManualResetEvent running = new ManualResetEvent(false);
            Thread thread;
            IntPtr target;
            int posted;
            long stampBits;

            public double Stamp { get { return BitConverter.Int64BitsToDouble(Interlocked.Read(ref stampBits)); } }

            public void Start(IntPtr window)
            {
                target = window;
                if (thread == null)
                {
                    thread = new Thread(Loop) { IsBackground = true, Name = "menu frames" };
                    thread.Start();
                }
                bool was = running.WaitOne(0);
                running.Set();
                // 从停着开始：屏幕上没有东西在变时合成器是闲着的，DwmFlush 要等到别处有变化才返回。
                // 所以第一帧不等它，马上画；画面一变，合成器就按刷新的节拍走起来了
                if (!was) Post();
            }

            void Post()
            {
                Interlocked.Exchange(ref stampBits, BitConverter.DoubleToInt64Bits(Now));
                if (Interlocked.CompareExchange(ref posted, 1, 0) == 0) MenuNative.PostMessage(target, Tick, IntPtr.Zero, IntPtr.Zero);
            }

            public void Stop() { running.Reset(); }

            public void Taken() { Interlocked.Exchange(ref posted, 0); }

            void Loop()
            {
                while (true)
                {
                    running.WaitOne();
                    double before = Now;
                    bool ok = MenuNative.DwmFlush() == 0;
                    // 合成器正闲着时会立刻返回：再等一次；还是立刻返回（或者合成器不可用）就按约 4 毫秒一拍
                    if (ok && Now - before < 1) { before = Now; ok = MenuNative.DwmFlush() == 0; }
                    if (!ok || Now - before < 1) Thread.Sleep(4);
                    if (!running.WaitOne(0)) continue;
                    Post();
                }
            }
        }

        // 每个像素都有自己的透明度的窗口（UpdateLayeredWindow），和显示器一样宽。尺寸按 1080 行的屏幕为单位。
        class CaptureMenuWindow : Form
        {
            readonly MenuBackdrop backdrop = new MenuBackdrop();
            public Action<string> ClickedOutside;                     // 点在横栏上方，或者按了右键："返回"
            public readonly List<int> Lengths = new List<int>();      // 各个保存时长（秒），从短到长
            public string SaveNote;                                   // 现在存不了时，代替那一排选择显示的话
            public int BufferedSeconds = -1, MaxSeconds;              // 已经录了多久（-1 = 还不知道），最多留多久
            public bool IsOpen, GamePaused;
            public Action<int> Chosen;                                // 秒数；0 = 完整视频
            public Action Deactivated;
            public Action<Keys> KeySeen;

            // 左边的"最近创建"：最新那个片段的封面，选中按 ✕ 打开"最近创建"卡片（和 PS5 控制中心左边的那张图一样）
            public bool HasCover;                                     // 有片段才放；位置在打开前就定下，封面图晚到也不挪动
            public Bitmap Cover;                                      // 还没取到时画一块深色
            public Action OpenRecent;

            int selected = 1;                                         // -1 是封面，0 是"完整视频"，1 起是各个时长
            float unit = 1f, titleX;
            Rectangle area, place, cover;
            Rectangle[] slots = new Rectangle[0];
            bool everActive, blank;
            Point lastMouse = new Point(int.MinValue, 0);

            public CaptureMenuWindow()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                KeyPreview = true;
                backdrop.Pressed = delegate(MouseButtons b)
                {
                    if (IsOpen && ClickedOutside != null) ClickedOutside(b == MouseButtons.Right ? "right click" : "click outside the menu");
                };
            }

            // 节拍器送来的一拍：按它记下的时刻画下一帧
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == VsyncTicker.Tick)
                {
                    ticker.Taken();
                    if (moving || fadeStart >= 0) Animate(ticker.Stamp);
                    else ticker.Stop();
                    return;
                }
                base.WndProc(ref m);
            }

            protected override void Dispose(bool disposing)
            {
                if (ulwMem != IntPtr.Zero) { Marshal.FreeHGlobal(ulwMem); ulwMem = IntPtr.Zero; }
                base.Dispose(disposing);
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x00080000 | 0x00000080 | 0x00000008;      // 分层窗口；不进任务栏和 Alt+Tab；保持在最上面
                    return cp;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                MenuNative.ExcludeFromCapture(Handle);
            }

            protected override void OnPaintBackground(PaintEventArgs e) { }
            protected override void OnPaint(PaintEventArgs e) { }

            int U(float v) { return (int)Math.Round(v * unit); }

            int Count { get { return 1 + Lengths.Count; } }

            int SecondsOf(int i) { return i <= 0 || i > Lengths.Count ? 0 : Lengths[i - 1]; }

            // 已经录下这么长了吗
            bool Available(int i)
            {
                if (BufferedSeconds < 0) return true;
                return i == 0 ? BufferedSeconds > 0 : SecondsOf(i) <= BufferedSeconds + 1;
            }

            static string LabelOf(int seconds)
            {
                if (seconds <= 0) return Tr("完整视频", "Full Video");
                int n;
                string zh, en;
                if (seconds >= 3600 && seconds % 3600 == 0) { n = seconds / 3600; zh = n + "小时"; en = n + (n == 1 ? " Hour" : " Hours"); }
                else if (seconds >= 60 && seconds % 60 == 0) { n = seconds / 60; zh = n + "分钟"; en = n + (n == 1 ? " Minute" : " Minutes"); }
                else if (seconds > 60) { zh = seconds / 60 + "分" + seconds % 60 + "秒"; en = seconds / 60 + " Min " + seconds % 60 + " Sec"; }
                else { zh = seconds + "秒"; en = seconds + (seconds == 1 ? " Second" : " Seconds"); }
                return Tr("最后" + zh, "Last " + en);
            }

            static string Clock(int seconds)
            {
                return seconds >= 3600 ? string.Format("{0}:{1:00}:{2:00}", seconds / 3600, seconds / 60 % 60, seconds % 60)
                                       : string.Format("{0}:{1:00}", seconds / 60, seconds % 60);
            }

            public Rectangle Place { get { return place; } }

            // keepSelection：从"最近创建"卡片回来，停在原来选的那一项上
            public void Open(IntPtr monitor, bool keepSelection = false)
            {
                var mi = new MenuNative.MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MenuNative.MONITORINFO));
                area = Screen.PrimaryScreen.Bounds;
                if (MenuNative.GetMonitorInfoW(monitor, ref mi)) area = Rectangle.FromLTRB(mi.Monitor.Left, mi.Monitor.Top, mi.Monitor.Right, mi.Monitor.Bottom);
                if (!keepSelection || selected >= Count || selected < Lowest) selected = SaveNote != null && HasCover ? -1 : Math.Min(1, Count - 1);
                everActive = false;
                blank = false;
                lastMouse = new Point(int.MinValue, 0);
                IsOpen = true;
                backdrop.Cover(area);                                                 // 先放它，菜单才会在它上面
                alpha = 0;                                                            // 从全透明淡入
                Rebuild(false);
                Show();
                MenuNative.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);  // 最上面；不移动、不改大小、不激活
                Fade(255, FadeInMs);
            }

            public void MarkClosed() { IsOpen = false; }

            // 只撤掉身后那层挡鼠标的透明窗口（换成"最近创建"卡片时：卡片自己盖住整块屏幕）
            public void HideBackdrop() { backdrop.Hide(); }

            // 菜单和那层透明窗口都从屏幕上撤掉
            public void Dismiss()
            {
                ticker.Stop();
                moving = false;
                fadeStart = -1;
                backdrop.Hide();
                Hide();
                FreeBuffers();
            }

            // 看不见了，但还在：焦点留在它身上，等手上的键松开（淡出：只改整个窗口的透明度，不重画）
            public void Blank()
            {
                blank = true;
                if (!IsHandleCreated) return;
                Fade(0, FadeOutMs);
            }

            public void Redraw()
            {
                if (IsOpen && !blank) Rebuild(moving);
            }

            public int Selected { get { return selected; } }      // 仅测试用

            int Lowest { get { return HasCover ? -1 : 0; } }

            public void Step(int by)
            {
                int hi = SaveNote != null ? Lowest : Count - 1;      // 存不了时只剩封面可选
                int to = Math.Max(Lowest, Math.Min(hi, selected + by));
                if (to == selected) return;
                selected = to;
                SetPill(true);
            }

            // ---- 画面。两块和横栏一样大的位图：背景那块（横栏、标题、各个选择的字）内容变了才重画；另一块是交给窗口的。
            // 胶囊动的时候，每一帧只把上一帧画了胶囊（和气泡、封面的框）的那一块从背景恢复，画上新的，再只把变了的那一块交给窗口。
            // 帧的节拍跟着屏幕刷新走（VsyncTicker）；胶囊的位置用临界阻尼的弹簧算：按住摇杆一格一格走时，速度接得上，不会一格一顿。
            const int FadeInMs = 180, FadeOutMs = 120;
            const float SpringW = 40f;                                  // 弹簧的快慢：约 0.1 秒走完九成，0.15 秒停稳
            IntPtr frameDC, frameOld, frameDib, frameBits, backDib, backBits, ulwMem;
            Bitmap frameImg, backImg;
            Size bufSize;
            Font optionFont, tipFont;
            float[] labelW = new float[0];
            float pillX, pillW, toX, toW, vX, vW;                       // 胶囊现在的位置、宽度和它们的速度；要去的位置和宽度
            float ringA, ringTo, vRing;                                 // 封面上的选中框：1 = 选中（胶囊同时淡出）
            bool moving, needFull = true;
            Rectangle lastDrawn = Rectangle.Empty;                      // 上一帧画了东西的那一块（下一帧先恢复成背景）
            double fadeStart = -1, lastTick;
            int alpha = 255, fadeFrom, fadeTo, fadeMs;
            readonly VsyncTicker ticker = new VsyncTicker();

            // 内容变了（打开、录了多久变了、暂停与否变了）：重排、重画背景，胶囊放到选中的那个上
            void Rebuild(bool slide)
            {
                if (!IsHandleCreated) return;
                long t0 = Stopwatch.GetTimestamp();
                Arrange();
                EnsureBuffers();
                PaintBackground();
                needFull = true;                                        // 背景变了：下一帧整块交出去
                SetPill(slide);
                if (!slide) ComposeFrame();
                LastDrawMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            }

            public double LastDrawMs;             // 上一次整个重画用了多少毫秒（写进日志）

            RectangleF PillRect(int i)
            {
                Rectangle slot = slots[i];
                float lw = i < labelW.Length ? labelW[i] : 0;
                float pw = Math.Min(slot.Width - U(6), Math.Max(lw + U(64), U(176)));
                return new RectangleF(slot.X + (slot.Width - pw) / 2f, slot.Y, pw, slot.Height);
            }

            // 胶囊挪到选中的那个上：滑过去，或者直接放过去
            void SetPill(bool slide)
            {
                if (selected >= slots.Length) return;
                ringTo = selected < 0 ? 1f : 0f;
                int at = Math.Max(0, selected);                         // 选封面时胶囊留在第一个上淡出
                if (at < slots.Length) { RectangleF r = PillRect(at); toX = r.X; toW = r.Width; }
                if (!slide || frameImg == null)
                {
                    pillX = toX; pillW = toW; ringA = ringTo;
                    vX = vW = vRing = 0;
                    moving = false;
                    return;
                }
                // 滑过去：弹簧接着现在的位置和速度走向新的目标
                if (!moving && fadeStart < 0) lastTick = VsyncTicker.Now;
                moving = true;
                ticker.Start(Handle);
            }

            void Fade(int to, int ms)
            {
                fadeFrom = alpha; fadeTo = to; fadeMs = ms;
                fadeStart = VsyncTicker.Now;
                if (!moving) lastTick = fadeStart;
                ticker.Start(Handle);
            }

            // 临界阻尼的弹簧走 dt 秒（用精确解，dt 大小都稳，不会过冲）；停稳了返回 true
            static bool Spring(ref float x, ref float v, float target, float dt, float eps)
            {
                float d = x - target, a = v + SpringW * d, e = (float)Math.Exp(-SpringW * dt);
                x = target + (d + a * dt) * e;
                v = (v - SpringW * a * dt) * e;
                if (Math.Abs(x - target) >= eps || Math.Abs(v) >= eps * 10) return false;
                x = target;
                v = 0;
                return true;
            }

            // 动画的一帧，now 是这一拍的时刻（屏幕刷新的节拍）
            void Animate(double now)
            {
                float dt = (float)Math.Max(0, Math.Min(0.05, (now - lastTick) / 1000.0));
                lastTick = now;
                bool moved = false, faded = false;
                if (moving)
                {
                    bool a = Spring(ref pillX, ref vX, toX, dt, 0.25f);
                    bool b = Spring(ref pillW, ref vW, toW, dt, 0.25f);
                    bool c = Spring(ref ringA, ref vRing, ringTo, dt, 0.004f);
                    moving = !(a && b && c);
                    moved = true;
                }
                if (fadeStart >= 0)
                {
                    float p = (float)Math.Min(1, (now - fadeStart) / fadeMs), e = 1 - (1 - p) * (1 - p);
                    alpha = (int)Math.Round(fadeFrom + (fadeTo - fadeFrom) * e);
                    if (p >= 1) fadeStart = -1;
                    faded = true;
                }
                if (moved) ComposeFrame();
                else if (faded) PresentAlpha();
                if (!moving && fadeStart < 0) ticker.Stop();
            }

            void EnsureBuffers()
            {
                if (frameImg != null && bufSize == place.Size) return;
                FreeBuffers();
                needFull = true;
                lastDrawn = Rectangle.Empty;
                if (place.Width <= 0 || place.Height <= 0) return;
                bufSize = place.Size;
                IntPtr screen = MenuNative.GetDC(IntPtr.Zero);
                try
                {
                    frameDib = MakeDib(screen, out frameBits);
                    backDib = MakeDib(screen, out backBits);
                    frameDC = MenuNative.CreateCompatibleDC(screen);
                    frameOld = MenuNative.SelectObject(frameDC, frameDib);
                }
                finally { MenuNative.ReleaseDC(IntPtr.Zero, screen); }
                // 预乘透明度的 32 位格式，正是分层窗口要的
                frameImg = new Bitmap(bufSize.Width, bufSize.Height, bufSize.Width * 4, PixelFormat.Format32bppPArgb, frameBits);
                backImg = new Bitmap(bufSize.Width, bufSize.Height, bufSize.Width * 4, PixelFormat.Format32bppPArgb, backBits);
            }

            IntPtr MakeDib(IntPtr dc, out IntPtr bits)
            {
                var bi = new MenuNative.BITMAPINFOHEADER { biSize = 40, biWidth = bufSize.Width, biHeight = -bufSize.Height, biPlanes = 1, biBitCount = 32 };
                IntPtr dib = MenuNative.CreateDIBSection(dc, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                return dib;
            }

            void FreeBuffers()
            {
                if (frameImg != null) { frameImg.Dispose(); frameImg = null; }
                if (backImg != null) { backImg.Dispose(); backImg = null; }
                if (frameDC != IntPtr.Zero) { MenuNative.SelectObject(frameDC, frameOld); MenuNative.DeleteDC(frameDC); frameDC = IntPtr.Zero; }
                if (frameDib != IntPtr.Zero) { MenuNative.DeleteObject(frameDib); frameDib = IntPtr.Zero; }
                if (backDib != IntPtr.Zero) { MenuNative.DeleteObject(backDib); backDib = IntPtr.Zero; }
                bufSize = Size.Empty;
            }

            void PaintBackground()
            {
                if (backImg == null) return;
                using (Graphics g = Graphics.FromImage(backImg))
                {
                    g.Clear(Color.Transparent);
                    Draw(g);
                }
            }

            public int Frames;                    // 仅测试用：画了多少帧、最慢的一帧多少毫秒
            public double MaxFrameMs;
            public int Alpha { get { return alpha; } }
            // 仅测试用：最近 240 帧的时刻（毫秒）、胶囊左边的位置、这一帧画了多少毫秒
            readonly double[] logT = new double[240];
            readonly float[] logX = new float[240], logMs = new float[240];
            int logN;
            public List<object> FrameLog()
            {
                var list = new List<object>();
                for (int i = Math.Max(0, logN - 240); i < logN; i++)
                    list.Add(new object[] { Math.Round(logT[i % 240], 2), Math.Round(logX[i % 240], 1), Math.Round(logMs[i % 240], 2) });
                return list;
            }

            void ComposeFrame()
            {
                if (frameImg == null) return;
                long t0 = Stopwatch.GetTimestamp();
                bool full = needFull;
                if (full) MenuNative.CopyMemory(frameBits, backBits, new UIntPtr((ulong)bufSize.Width * (ulong)bufSize.Height * 4));
                else Restore(lastDrawn);                                // 其余地方本来就是背景
                RectangleF drawn;
                using (Graphics g = Graphics.FromImage(frameImg)) drawn = DrawPill(g);
                Rectangle now = Outer(drawn);
                Present(full ? new Rectangle(Point.Empty, bufSize) : Union(lastDrawn, now));
                needFull = false;
                lastDrawn = now;
                Frames++;
                double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                MaxFrameMs = Math.Max(MaxFrameMs, ms);
                logT[logN % 240] = lastTick; logX[logN % 240] = pillX; logMs[logN % 240] = (float)ms; logN++;
            }

            // 画出来的东西占的那块，往外取整、留两个像素（抗锯齿的边），不超出位图
            Rectangle Outer(RectangleF r)
            {
                if (r.Width <= 0 || r.Height <= 0) return Rectangle.Empty;
                var o = Rectangle.FromLTRB((int)Math.Floor(r.Left) - 2, (int)Math.Floor(r.Top) - 2, (int)Math.Ceiling(r.Right) + 2, (int)Math.Ceiling(r.Bottom) + 2);
                o.Intersect(new Rectangle(Point.Empty, bufSize));
                return o;
            }

            static Rectangle Union(Rectangle a, Rectangle b)
            {
                if (a.IsEmpty) return b;
                if (b.IsEmpty) return a;
                return Rectangle.Union(a, b);
            }

            static void Add(ref RectangleF to, RectangleF r)
            {
                to = to.Width <= 0 ? r : RectangleF.Union(to, r);
            }

            // 把位图上这一块恢复成背景（一行一行拷）
            void Restore(Rectangle r)
            {
                if (r.IsEmpty) return;
                long stride = bufSize.Width * 4L;
                var count = new UIntPtr((ulong)r.Width * 4);
                for (int y = r.Top; y < r.Bottom; y++)
                {
                    long off = y * stride + r.Left * 4L;
                    MenuNative.CopyMemory(new IntPtr(frameBits.ToInt64() + off), new IntPtr(backBits.ToInt64() + off), count);
                }
            }

            // 交给窗口。dirty 不是整块时只交这一块（系统合成时也只更新这一块）
            void Present(Rectangle dirty)
            {
                if (!IsHandleCreated || frameDC == IntPtr.Zero || dirty.IsEmpty) return;
                IntPtr screen = MenuNative.GetDC(IntPtr.Zero);
                try
                {
                    if (dirty.Size != bufSize && PresentPart(screen, dirty)) return;
                    var to = new MenuNative.POINT { X = place.X, Y = place.Y };
                    var size = new MenuNative.SIZE { cx = bufSize.Width, cy = bufSize.Height };
                    var from = new MenuNative.POINT();
                    var blend = new MenuNative.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)alpha, AlphaFormat = 1 };
                    MenuNative.UpdateLayeredWindow(Handle, screen, ref to, ref size, frameDC, ref from, 0, ref blend, 2);
                }
                finally { MenuNative.ReleaseDC(IntPtr.Zero, screen); }
            }

            bool PresentPart(IntPtr screen, Rectangle dirty)
            {
                // 非托管内存里依次放：目标位置 POINT、大小 SIZE、源位置 POINT、BLENDFUNCTION、变了的那块 RECT
                if (ulwMem == IntPtr.Zero) ulwMem = Marshal.AllocHGlobal(48);
                Marshal.WriteInt32(ulwMem, 0, place.X); Marshal.WriteInt32(ulwMem, 4, place.Y);
                Marshal.WriteInt32(ulwMem, 8, bufSize.Width); Marshal.WriteInt32(ulwMem, 12, bufSize.Height);
                Marshal.WriteInt32(ulwMem, 16, 0); Marshal.WriteInt32(ulwMem, 20, 0);
                Marshal.WriteInt32(ulwMem, 24, (alpha & 0xFF) << 16 | 1 << 24);      // BlendOp 0、BlendFlags 0、透明度、AC_SRC_ALPHA
                Marshal.WriteInt32(ulwMem, 32, dirty.Left); Marshal.WriteInt32(ulwMem, 36, dirty.Top);
                Marshal.WriteInt32(ulwMem, 40, dirty.Right); Marshal.WriteInt32(ulwMem, 44, dirty.Bottom);
                var info = new MenuNative.UPDATELAYEREDWINDOWINFO
                {
                    cbSize = Marshal.SizeOf(typeof(MenuNative.UPDATELAYEREDWINDOWINFO)),
                    hdcDst = screen, pptDst = ulwMem, psize = IntPtr.Add(ulwMem, 8), hdcSrc = frameDC, pptSrc = IntPtr.Add(ulwMem, 16),
                    crKey = 0, pblend = IntPtr.Add(ulwMem, 24), dwFlags = 2, prcDirty = IntPtr.Add(ulwMem, 32),
                };
                return MenuNative.UpdateLayeredWindowIndirect(Handle, ref info);
            }

            void PresentAlpha()
            {
                if (!IsHandleCreated) return;
                var blend = new MenuNative.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = (byte)alpha, AlphaFormat = 1 };
                MenuNative.UpdateLayeredWindowAlpha(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, 2);
            }

            public void Confirm()
            {
                if (selected < 0) { if (HasCover && OpenRecent != null) OpenRecent(); return; }
                if (SaveNote == null && !Available(selected)) return;      // 还没录这么长：和 PS5 一样，什么也不发生
                if (Chosen != null) Chosen(SecondsOf(selected));
            }

            protected override void OnActivated(EventArgs e)
            {
                base.OnActivated(e);
                everActive = true;
            }

            protected override void OnDeactivate(EventArgs e)
            {
                base.OnDeactivate(e);
                if (IsOpen && everActive && Deactivated != null) Deactivated();
            }

            protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
            {
                if (IsOpen && KeySeen != null) KeySeen(keyData);
                return true;
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (e.Location == lastMouse) return;
                bool moved = lastMouse.X != int.MinValue;               // 第一次只是告诉我们鼠标本来就在哪儿
                lastMouse = e.Location;
                if (!moved || !IsOpen || blank) return;
                if (HasCover && cover.Contains(e.Location) && selected != -1) { selected = -1; SetPill(true); }
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].Contains(e.Location) && i != selected)
                    {
                        selected = i;
                        SetPill(true);
                    }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (!IsOpen || blank) return;
                if (e.Button == MouseButtons.Right)
                {
                    if (ClickedOutside != null) ClickedOutside("right click");
                    return;
                }
                if (e.Button != MouseButtons.Left) return;
                if (HasCover && cover.Contains(e.Location))
                {
                    if (selected != -1) { selected = -1; SetPill(false); ComposeFrame(); }
                    Confirm();
                    return;
                }
                for (int i = 0; i < slots.Length; i++)
                    if (slots[i].Contains(e.Location))
                    {
                        if (i != selected) { selected = i; SetPill(false); ComposeFrame(); }
                        Confirm();
                        return;
                    }
            }

            // ---- 排版（窗口坐标，实际像素）和绘制。比例是在 PS5 那一屏的照片上量的：
            // 横栏占屏幕下方 23%；标题离左边 6.3%，在横栏高度的 37% 处；各个选择各占屏幕宽度的 11%，中心在横栏高度的 64% 处。

            void Arrange()
            {
                unit = area.Height / 1080f;
                int h = U(248);
                place = new Rectangle(area.Left, area.Bottom - h, area.Width, h);
                int pill = U(76), centre = (int)(h * 0.64f);
                float x0 = place.Width * 0.057f;
                titleX = place.Width * 0.063f;
                cover = Rectangle.Empty;
                if (HasCover)
                {
                    // 封面：照 PS5 控制中心左边那张图，扁长（约 2:1）、直角；竖直方向居中在标题那一行的上边和胶囊的下边之间。
                    // 标题和各个选择从它右边 36 处开始。尺寸是用户在布局原型里选的（方案 E：离左边 50、宽 206）
                    int top = (int)(h * 0.37f) - U(20), bottom = centre + pill / 2;
                    int cw = U(206), ch = U(206 / 2.05f);
                    cover = new Rectangle(U(50), (top + bottom - ch) / 2, cw, ch);
                    titleX = cover.Right + U(36);
                    x0 = titleX - place.Width * 0.006f;
                }
                int n = SaveNote != null ? 0 : Count;
                float slot = n == 0 ? 0 : Math.Min(place.Width * 0.11f, (place.Width * 0.943f - x0) / n);
                slots = new Rectangle[n];
                for (int i = 0; i < n; i++) slots[i] = new Rectangle((int)(x0 + i * slot), centre - pill / 2, (int)slot, pill);
            }

            static GraphicsPath Round(RectangleF r, float radius)
            {
                float d = radius * 2;
                var p = new GraphicsPath();
                p.AddArc(r.X, r.Y, d, d, 180, 90);
                p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                p.CloseFigure();
                return p;
            }

            // 细一号的字（主机上的字偏细）：系统里有同一族的细体就用它
            static string LightFont()
            {
                string name = UiFontName();
                foreach (string candidate in Lang == "en" ? new[] { "Segoe UI Variable Text Light", "Segoe UI Light" } : new[] { "Microsoft YaHei UI Light" })
                {
                    try { using (var f = new FontFamily(candidate)) return f.Name; } catch { }
                }
                return name;
            }

            static StringFormat Centred()
            {
                var f = new StringFormat(StringFormat.GenericTypographic);
                f.LineAlignment = StringAlignment.Center;
                f.Alignment = StringAlignment.Center;
                f.FormatFlags |= StringFormatFlags.NoWrap;
                return f;
            }

            static readonly Color PillInk = Color.FromArgb(255, 22, 25, 36), PillInkGrey = Color.FromArgb(255, 122, 128, 148);

            // 每一帧：胶囊、胶囊盖住的字（深色）、封面的选中框、选中的还没录够时上方的气泡。返回画到的范围（下一帧先把它恢复成背景）
            RectangleF DrawPill(Graphics g)
            {
                var drawn = RectangleF.Empty;
                if (optionFont == null) return drawn;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                var pill = slots.Length > 0 ? new RectangleF(pillX, slots[0].Y, pillW, slots[0].Height) : RectangleF.Empty;
                float ra = Math.Max(0f, Math.Min(1f, ringA)), pa = 1f - ra;      // 选到封面上时胶囊淡出、封面的框淡入
                using (StringFormat centred = Centred())
                {
                    if (slots.Length > 0 && pa > 0.01f)
                        using (GraphicsPath p = Round(pill, pill.Height / 2f - 0.5f))
                        {
                            Add(ref drawn, RectangleF.Inflate(pill, 2.6f * unit, 2.6f * unit));
                            using (var fill = new SolidBrush(Color.FromArgb((int)(238 * pa), 205, 209, 228))) g.FillPath(fill, p);
                            // 胶囊底下的字换成深色：只画胶囊盖住的那一部分，滑动时字的颜色正好跟着胶囊的边变
                            g.SetClip(p);
                            for (int i = 0; i < slots.Length; i++)
                            {
                                if (slots[i].Right < pill.Left || slots[i].Left > pill.Right) continue;
                                using (var b = new SolidBrush(Color.FromArgb((int)(255 * pa), Available(i) ? PillInk : PillInkGrey))) g.DrawString(LabelOf(SecondsOf(i)), optionFont, b, slots[i], centred);
                            }
                            g.ResetClip();
                            using (var rim = new Pen(Color.FromArgb((int)(252 * pa), 255, 255, 255), 2.6f * unit)) g.DrawPath(rim, p);
                        }
                    // 封面选中：外面隔一道缝的一圈细的浅色框（和"最近创建"卡片里视频框的选中样子一样）
                    if (HasCover && ra > 0.01f)
                    {
                        float gap = 2.5f * unit, pw = 2.5f * unit;
                        RectangleF ring = RectangleF.Inflate(cover, gap + pw / 2f, gap + pw / 2f);      // 封面是直角，框也是
                        Add(ref drawn, RectangleF.Inflate(ring, pw * 2f + 2, pw * 2f + 2));
                        using (var glow = new Pen(Color.FromArgb((int)(22 * ra), 211, 217, 225), pw * 2.2f) { LineJoin = LineJoin.Miter })
                            g.DrawRectangle(glow, ring.X, ring.Y, ring.Width, ring.Height);
                        using (var pen = new Pen(Color.FromArgb((int)(250 * ra), 214, 220, 230), pw) { LineJoin = LineJoin.Miter })
                            g.DrawRectangle(pen, ring.X, ring.Y, ring.Width, ring.Height);
                    }
                    // 比已经录下的还长：停稳以后，胶囊上方的白色气泡说明
                    if (moving || selected < 0 || selected >= slots.Length || Available(selected)) return drawn;
                    string tip = Tr("您尚未游玩这么长时间。", "You haven't played this long yet.");
                    float tipW = g.MeasureString(tip, tipFont, 4000, centred).Width + U(52), tipH = U(62);
                    float cx = pill.X + pill.Width / 2f;
                    float left = Math.Max(U(8), Math.Min(place.Width - tipW - U(8), cx - tipW / 2f));
                    var bubble = new RectangleF(left, pill.Y - U(14) - tipH, tipW, tipH);
                    Add(ref drawn, new RectangleF(bubble.X, bubble.Y, bubble.Width, bubble.Height + U(10)));
                    using (GraphicsPath p = Round(bubble, U(6)))
                    using (var paper = new SolidBrush(Color.FromArgb(255, 244, 244, 247)))
                    {
                        g.FillPath(paper, p);
                        g.FillPolygon(paper, new[] { new PointF(cx - U(9), bubble.Bottom - 1), new PointF(cx + U(9), bubble.Bottom - 1), new PointF(cx, bubble.Bottom + U(9)) });
                    }
                    using (var b = new SolidBrush(Color.FromArgb(255, 30, 30, 34))) g.DrawString(tip, tipFont, b, bubble, centred);
                }
                return drawn;
            }

            // 封面：直角，铺满（多出来的裁掉），下面一行小字"最近创建"
            void DrawCover(Graphics g, Font caption)
            {
                RectangleF r = cover;
                if (Cover != null)
                {
                    g.SetClip(r);
                    float s = Math.Max(r.Width / Cover.Width, r.Height / Cover.Height), iw = Cover.Width * s, ih = Cover.Height * s;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(Cover, r.X + (r.Width - iw) / 2f, r.Y + (r.Height - ih) / 2f, iw, ih);
                    g.ResetClip();
                }
                else using (var b = new SolidBrush(Color.FromArgb(255, 38, 42, 54))) g.FillRectangle(b, r);
                using (StringFormat centred = Centred())
                using (var b = new SolidBrush(Color.FromArgb(170, 255, 255, 255)))
                    g.DrawString(Tr("最近创建", "Recently Created"), caption, b, new RectangleF(r.X - U(40), r.Bottom + U(12), r.Width + U(80), U(28)), centred);
            }

            // 背景：横栏、标题、各个选择的字（都是没选中时的样子）。内容变了才画
            void Draw(Graphics g)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                int w = place.Width, h = place.Height;
                // 每一帧画胶囊时要用的字体，跟着这里一起换（屏幕大小可能变了）
                if (optionFont != null) optionFont.Dispose();
                if (tipFont != null) tipFont.Dispose();
                optionFont = new Font(UiFontName(), 25f * unit, FontStyle.Bold, GraphicsUnit.Pixel);
                tipFont = new Font(UiFontName(), 19f * unit, FontStyle.Regular, GraphicsUnit.Pixel);

                // 横栏：深蓝灰色，上面浅一点，上边缘是虚的
                Color top = MenuDebugColor ? Color.Magenta : Color.FromArgb(247, 27, 32, 45), bottom = MenuDebugColor ? Color.Magenta : Color.FromArgb(252, 12, 14, 21);
                int fade = U(14);
                using (var edge = new LinearGradientBrush(new Rectangle(0, -1, w, fade + 2), Color.FromArgb(0, top), top, LinearGradientMode.Vertical))
                    g.FillRectangle(edge, 0, 0, w, fade);
                using (var body = new LinearGradientBrush(new Rectangle(0, fade - 1, w, h - fade + 2), top, bottom, LinearGradientMode.Vertical))
                    g.FillRectangle(body, 0, fade, w, h - fade);

                Color white = Color.FromArgb(248, 255, 255, 255), grey = Color.FromArgb(255, 138, 144, 160), dim = Color.FromArgb(150, 255, 255, 255);
                string family = UiFontName(), light = LightFont();
                using (var titleFont = new Font(family, 19f * unit, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var timeFont = new Font(light, 22f * unit, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var smallFont = new Font(family, 16f * unit, FontStyle.Regular, GraphicsUnit.Pixel))
                using (var middle = new StringFormat(StringFormat.GenericTypographic))
                using (var centred = new StringFormat(StringFormat.GenericTypographic))
                {
                    middle.LineAlignment = StringAlignment.Center;
                    middle.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                    centred.LineAlignment = StringAlignment.Center;
                    centred.Alignment = StringAlignment.Center;
                    centred.FormatFlags |= StringFormatFlags.NoWrap;

                    if (HasCover) DrawCover(g, smallFont);

                    // 标题、一道细竖线、"已经录了多久 / 最多留多久"
                    float x = titleX, ty = h * 0.37f, lineH = U(40);
                    string title = Tr("保存最近的游戏游玩过程", "Save Recent Gameplay");
                    float tw = g.MeasureString(title, titleFont, 4000, middle).Width;
                    using (var b = new SolidBrush(white)) g.DrawString(title, titleFont, b, new RectangleF(x, ty - lineH / 2f, tw + U(8), lineH), middle);
                    if (MaxSeconds > 0)
                    {
                        float dx = x + tw + U(12);
                        using (var pen = new Pen(Color.FromArgb(200, 255, 255, 255), Math.Max(1f, 1.4f * unit)))
                            g.DrawLine(pen, dx, ty - U(11), dx, ty + U(11));
                        string time = (BufferedSeconds >= 0 ? Clock(Math.Min(BufferedSeconds, MaxSeconds)) : "–:––") + "/" + Clock(MaxSeconds);
                        using (var b = new SolidBrush(white)) g.DrawString(time, timeFont, b, new RectangleF(dx + U(12), ty - lineH / 2f, U(400), lineH), middle);
                    }

                    // 标题那一行的右端：游戏被暂停了的话说一声（画面定住不是出了故障）
                    if (GamePaused)
                    {
                        string status = Tr("游戏画面已暂停", "Game paused");
                        float sw = g.MeasureString(status, smallFont, 4000, middle).Width;
                        using (var b = new SolidBrush(dim)) g.DrawString(status, smallFont, b, new RectangleF(w * 0.937f - sw, ty - lineH / 2f, sw + U(8), lineH), middle);
                    }

                    if (slots.Length == 0)
                        using (var b = new SolidBrush(grey))
                            g.DrawString(SaveNote ?? "", optionFont, b, new RectangleF(x, h * 0.64f - U(38), w * 0.8f, U(76)), middle);

                    // 各个选择（没选中时的样子）；记下字的宽度，胶囊按它定宽
                    labelW = new float[slots.Length];
                    for (int i = 0; i < slots.Length; i++)
                    {
                        string label = LabelOf(SecondsOf(i));
                        labelW[i] = g.MeasureString(label, optionFont, 4000, centred).Width;
                        using (var b = new SolidBrush(Available(i) ? white : grey)) g.DrawString(label, optionFont, b, slots[i], centred);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ 设置（settings.json 里的 pad）

        static bool SettingPadOn = true;                        // 用手柄打开保存菜单
        // 每种手柄各自用哪个键打开菜单："类型:按键"。没设置过的用那种手柄的默认键
        static readonly Dictionary<string, string> SettingPadButtons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static bool SettingPadPause = true;                     // 菜单开着的时候暂停游戏
        static int SettingPadLight = -1;                        // DualSense 灯条颜色 0xRRGGBB；-1 = 不管（默认）
        static int SettingPadQuick;                             // 双击快速保存存多长（秒，是设好的时长里的一个）；0 = 最短的那一档（默认）

        // 双击快速保存实际存多长：选的那个时长还在就用它，不在了（时长改过）就用最短的那一档
        static int QuickSeconds()
        {
            lock (SlotLock)
            {
                if (SettingPadQuick > 0 && Slots.Exists(s => s.Seconds == SettingPadQuick)) return SettingPadQuick;
                return Slots.Count > 0 ? Slots[0].Seconds : 30;
            }
        }

        static string LightText(int rgb) { return rgb < 0 ? "" : "#" + rgb.ToString("X6"); }

        static string BindingFor(PadFamily f)
        {
            string text;
            lock (SettingPadButtons) if (SettingPadButtons.TryGetValue(f.Id, out text)) return text;
            return f.Id + ":" + f.DefaultBinding;
        }

        static PadFamily PadLastFamily;      // 最近动过的那种手柄（卡片上的 L1/R1 画成 LB/RB 之类）

        // 仅测试用：REPLAYCLIP_FAKE_PAD=1 时可以用 POST /api/fakepad 送来编出来的手柄报文；
        // REPLAYCLIP_PAD_GAME=进程名 时只把这个进程当作"游戏"来暂停；REPLAYCLIP_MENU_DEBUG=1 时横栏画成洋红色（检查它有没有被录进去）
        static readonly bool FakePad = Environment.GetEnvironmentVariable("REPLAYCLIP_FAKE_PAD") == "1";
        static readonly string PadTestGame = Environment.GetEnvironmentVariable("REPLAYCLIP_PAD_GAME");
        static readonly bool MenuDebugColor = Environment.GetEnvironmentVariable("REPLAYCLIP_MENU_DEBUG") == "1" || Environment.GetEnvironmentVariable("REPLAYCLIP_MENU_DEBUG") == "2";
        // REPLAYCLIP_MENU_DEBUG=2：洋红色，并且不做"不参与截取"的标记（对照用：这时横栏应当被录进去）；
        // =3：颜色照常，只是可以截图（看画得对不对）
        static readonly bool MenuDebugRecorded = Environment.GetEnvironmentVariable("REPLAYCLIP_MENU_DEBUG") == "2" || Environment.GetEnvironmentVariable("REPLAYCLIP_MENU_DEBUG") == "3";

        static Dictionary<string, object> PadSettingsJson()
        {
            var d = new Dictionary<string, object>();
            d["on"] = SettingPadOn;
            d["button"] = BindingFor(PadFamilies.ById("dualsense"));      // 只认得 DualSense 时的写法，旧版本读得懂
            var all = new Dictionary<string, object>();
            foreach (PadFamily f in PadFamilies.All) all[f.Id] = BindingFor(f);
            d["buttons"] = all;
            d["pause"] = SettingPadPause;
            d["light"] = LightText(SettingPadLight);                     // "" 或 "#RRGGBB"
            d["quick"] = SettingPadQuick;                                // 0 = 最短的那一档
            return d;
        }

        static void PadSettingsFrom(Dictionary<string, object> d)
        {
            object o;
            if (d.TryGetValue("on", out o) && o is bool) SettingPadOn = (bool)o;
            if (d.TryGetValue("pause", out o) && o is bool) SettingPadPause = (bool)o;
            if (d.TryGetValue("quick", out o) && o != null)
            {
                int q;
                if (int.TryParse(Convert.ToString(o, System.Globalization.CultureInfo.InvariantCulture), out q) && q >= 0) SettingPadQuick = q;
            }
            if (d.TryGetValue("light", out o) && o is string)
            {
                string s = ((string)o).Trim().TrimStart('#');
                int rgb;
                if (s == "") SettingPadLight = -1;
                else if (s.Length == 6 && int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out rgb)) SettingPadLight = rgb;
            }
            // "button"：改了一种手柄的键（页面上"更改…"的结果）；"buttons"：每种的（设置文件）
            var texts = new List<string>();
            if (d.TryGetValue("buttons", out o) && o is Dictionary<string, object>)
                foreach (object v in ((Dictionary<string, object>)o).Values) texts.Add(v as string);
            if (d.TryGetValue("button", out o)) texts.Add(o as string);
            foreach (string text in texts)
            {
                PadFamily f;
                List<PadButton> order;
                if (ParsePadBinding(text, out f, out order)) lock (SettingPadButtons) SettingPadButtons[f.Id] = BindingText(f, order);
            }
        }

        const int MaxComboButtons = 3;      // 组合键最多几个键一起按

        // 设置里的写法："类型:键"，组合键按按下的先后写成 "类型:先按的+后按的"，如 "dualsense:Create"、"dualsense:L1+R1"、
        // "xbox:LB+RB"（键名用那种手柄自己的）。组合键要按这个先后按：先按住前面的，最后按下最后一个时才算（反过来按不算，免得误触）。
        static string BindingText(PadFamily f, List<PadButton> order)
        {
            return f.Id + ":" + string.Join("+", order.ConvertAll(f.NameOf).ToArray());
        }

        // 反过来：哪种手柄、哪些键（按先后）。菜单里要用的键（方向、✕、○）和摇杆不能用，一个键也不能出现两次。
        static bool ParsePadBinding(string text, out PadFamily family, out List<PadButton> order)
        {
            family = null;
            order = new List<PadButton>();
            if (string.IsNullOrEmpty(text)) return false;
            int colon = text.IndexOf(':');
            if (colon <= 0) return false;
            family = PadFamilies.ById(text.Substring(0, colon));
            if (family == null) return false;
            string[] parts = text.Substring(colon + 1).Split('+');
            if (parts.Length > MaxComboButtons) return false;
            foreach (string part in parts)
            {
                string name = part.Trim();
                PadButton one = PadButton.None;
                foreach (KeyValuePair<PadButton, string> n in family.Names)
                    if (string.Equals(n.Value, name, StringComparison.OrdinalIgnoreCase)) one = n.Key;
                if (one == PadButton.None && (name.IndexOf(',') >= 0 || !Enum.TryParse(name, true, out one))) return false;
                if (!CanOpenMenu(one) || order.Contains(one)) return false;
                order.Add(one);
            }
            return order.Count > 0;
        }

        static PadButton KeysOf(List<PadButton> order)
        {
            PadButton keys = PadButton.None;
            foreach (PadButton m in order) keys |= m;
            return keys;
        }

        // 给人看的：单个键 "创建键"；组合键按先后 "L1 + R1"（Xbox 手柄："视图键"、"LB + RB"）
        static string ComboName(PadFamily f, List<PadButton> order)
        {
            if (order.Count == 1) return PadButtonName(f, order[0]);
            return string.Join(" + ", order.ConvertAll(b => ShortButtonName(f, b)).ToArray());
        }

        static bool IsXbox(PadFamily f) { return f != null && f.Id == "xbox"; }

        static string ShortButtonName(PadFamily f, PadButton b)
        {
            if (IsXbox(f))
                switch (b)
                {
                    case PadButton.Create: return Tr("视图", "View");
                    case PadButton.Options: return Tr("菜单", "Menu");
                    default: return f.NameOf(b);      // A、LB、Xbox……
                }
            switch (b)
            {
                case PadButton.Create: return Tr("创建", "Create");
                case PadButton.Options: return Tr("选项", "Options");
                case PadButton.Touchpad: return Tr("触摸板", "Touch pad");
                case PadButton.Mute: return Tr("静音", "Mute");
                case PadButton.Square: return "□";
                case PadButton.Triangle: return "△";
                default: return b.ToString();      // PS、L1 …… R3
            }
        }

        static bool CanOpenMenu(PadButton b)
        {
            switch (b)
            {
                case PadButton.Create: case PadButton.Options: case PadButton.PS: case PadButton.Touchpad: case PadButton.Mute:
                case PadButton.L1: case PadButton.R1: case PadButton.L2: case PadButton.R2: case PadButton.L3: case PadButton.R3:
                case PadButton.Square: case PadButton.Triangle:
                    return true;
                default:
                    return false;
            }
        }

        static string PadButtonName(PadFamily f, PadButton b)
        {
            if (IsXbox(f))
                switch (b)
                {
                    case PadButton.Create: return Tr("视图键", "View button");
                    case PadButton.Options: return Tr("菜单键", "Menu button");
                    case PadButton.PS: return Tr("Xbox 键", "Xbox button");
                    case PadButton.Up: case PadButton.Down: case PadButton.Left: case PadButton.Right: return Tr("方向键", "D-pad");
                    case PadButton.StickUp: case PadButton.StickDown: case PadButton.StickLeft: case PadButton.StickRight: return Tr("左摇杆", "Left stick");
                    default: return f.NameOf(b) + Tr(" 键", " button");
                }
            switch (b)
            {
                case PadButton.Create: return Tr("创建键", "Create button");
                case PadButton.Options: return Tr("选项键", "Options button");
                case PadButton.PS: return Tr("PS 键", "PS button");
                case PadButton.Touchpad: return Tr("触摸板键", "Touch pad button");
                case PadButton.Mute: return Tr("静音键", "Mute button");
                case PadButton.Square: return Tr("□ 键", "Square button");
                case PadButton.Triangle: return Tr("△ 键", "Triangle button");
                case PadButton.Cross: return Tr("✕ 键", "Cross button");
                case PadButton.Circle: return Tr("○ 键", "Circle button");
                case PadButton.Up: case PadButton.Down: case PadButton.Left: case PadButton.Right: return Tr("方向键", "D-pad");
                case PadButton.StickUp: case PadButton.StickDown: case PadButton.StickLeft: case PadButton.StickRight: return Tr("左摇杆", "Left stick");
                default: return b + Tr(" 键", " button");
            }
        }

        // 给页面的：现在的设置，以及绑定的键怎么称呼（每次刷新状态都带着，所以不去问接着哪些手柄）
        // bindings：每种手柄 { keys: [PadButton 名，按先后], name: "视图键" }；family：最近用过的那种（页面先显示它）
        static Dictionary<string, object> PadSummaryJson()
        {
            Dictionary<string, object> d = PadSettingsJson();
            var bindings = new Dictionary<string, object>();
            foreach (PadFamily x in PadFamilies.All)
            {
                PadFamily f;
                List<PadButton> order;
                var one = new Dictionary<string, object>();
                bool ok = ParsePadBinding(BindingFor(x), out f, out order);
                one["keys"] = ok ? order.ConvertAll(b => b.ToString()) : new List<string>();
                one["name"] = ok ? ComboName(f, order) : "";
                one["familyName"] = x.Name;
                bindings[x.Id] = one;
            }
            d["bindings"] = bindings;
            PadFamily last = PadLastFamily;
            d["family"] = last != null ? last.Id : "dualsense";
            d["quickSeconds"] = QuickSeconds();                          // 双击实际存多长（选的时长不在了就是最短的）
            return d;
        }

        // 打开设置对话框时再问一次：外加现在接着哪些手柄、认得哪些手柄
        static Dictionary<string, object> PadInfoJson()
        {
            Dictionary<string, object> d = PadSummaryJson();
            var names = new List<string>();
            BgSend(delegate { if (Pad != null) names = Pad.ConnectedNames(); });
            d["connected"] = names;
            var unsupported = new List<string>();
            BgSend(delegate { if (Pad != null) unsupported = Pad.UnsupportedIds(); });
            d["unsupported"] = unsupported;
            var all = new List<string>();
            foreach (PadFamily x in PadFamilies.All) all.AddRange(x.Models.Length > 0 ? x.Models : new[] { x.Name });
            d["supported"] = all;
            d["ok"] = true;
            return d;
        }

        // ------------------------------------------------------------------ "手柄"页：实时显示手柄此刻的样子
        // 后台线程上每收到一份变了样的报文就记下来；页面开着一条事件流（GET /api/pad/live），最多每 16 毫秒送一次最新的。

        static readonly object PadLiveLock = new object();
        static PadState PadLiveNow;
        static string PadLiveName = "";        // 最近动过的那只手柄
        static string PadLiveFamily = "";      // 它是哪种（类型的 Id）
        static bool PadLiveConnected;
        static long PadLiveSeq;
        static int PadLiveViewers;             // 开着"手柄"页的有几个

        static void OnPadState(PadFamily family, PadState s)
        {
            PadLastFamily = family;
            if (OvlActive) ForwardPad(s);      // "最近创建"卡片开着：手柄交给页面
            lock (PadLiveLock)
            {
                PadLiveNow = s;
                PadLiveName = family.Name;
                PadLiveFamily = family.Id;
                PadLiveConnected = true;
                PadLiveSeq++;
            }
        }

        // 拔掉（或关掉）了一只：图上先回到什么都没按的样子，等还接着的那只动了再显示它
        static void OnPadDevices()
        {
            List<string> names = Pad.ConnectedNames();
            lock (PadLiveLock)
            {
                PadLiveConnected = names.Count > 0;
                PadLiveNow = new PadState();
                PadLiveName = names.Count > 0 ? names[0] : "";
                foreach (PadFamily f in PadFamilies.All) if (f.Name == PadLiveName) PadLiveFamily = f.Id;
                PadLiveSeq++;
            }
        }

        static async Task ServePadLive(System.Net.HttpListenerContext ctx)
        {
            System.Net.HttpListenerResponse r = ctx.Response;
            r.StatusCode = 200;
            r.ContentType = "text/event-stream; charset=utf-8";
            r.AddHeader("Cache-Control", "no-store");
            r.SendChunked = true;
            Stream o = r.OutputStream;
            Interlocked.Increment(ref PadLiveViewers);
            try
            {
                await SseWrite(o, "retry: 1000\n\n");
                long sent = -1;
                var quiet = Stopwatch.StartNew();
                while (Listener != null && Listener.IsListening)
                {
                    long seq;
                    PadState s;
                    string name, fid;
                    bool connected;
                    lock (PadLiveLock) { seq = PadLiveSeq; s = PadLiveNow; name = PadLiveName; fid = PadLiveFamily; connected = PadLiveConnected; }
                    if (seq != sent)
                    {
                        sent = seq;
                        await SseWrite(o, "data: " + PadLiveJson(connected, name, fid, s) + "\n\n");
                        quiet.Restart();
                    }
                    else if (quiet.ElapsedMilliseconds >= 1000)
                    {
                        // 隔一秒发一个空行：页面关了的话这里写不进去，马上就知道没人看了
                        await SseWrite(o, ":\n\n");
                        quiet.Restart();
                    }
                    await Task.Delay(16);
                }
            }
            catch (System.Net.HttpListenerException) { }
            catch (IOException) { }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
            finally { Interlocked.Decrement(ref PadLiveViewers); }
        }

        static async Task SseWrite(Stream o, string text)
        {
            byte[] data = Encoding.UTF8.GetBytes(text);
            await o.WriteAsync(data, 0, data.Length);
            await o.FlushAsync();
        }

        // { c: 接着没有, f: 哪种手柄（名字）, fid: 它的 Id, b: 按着的键（PadButton 的位）, lx ly rx ry: 摇杆, l2 r2: 扳机,
        //   t: [[x, y], …] 触摸板上的手指, bat: 电量 1–100（0 = 不知道）, chg: 0 用电池 / 1 充电中 / 2 充满了,
        //   bst: Xbox 手柄的电量档 1 极低 / 2 低 / 3 中等 / 4 充足（0 = 不知道、接着线或不报） }
        static string PadLiveJson(bool connected, string name, string fid, PadState s)
        {
            Func<float, string> n = x => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            var sb = new StringBuilder(160);
            sb.Append("{\"c\":").Append(connected ? "true" : "false");
            sb.Append(",\"f\":\"").Append(name.Replace("\\", "").Replace("\"", "")).Append('"');
            sb.Append(",\"fid\":\"").Append((fid ?? "").Replace("\\", "").Replace("\"", "")).Append('"');
            sb.Append(",\"b\":").Append((uint)s.Buttons);
            sb.Append(",\"lx\":").Append(n(s.LX)).Append(",\"ly\":").Append(n(s.LY));
            sb.Append(",\"rx\":").Append(n(s.RX)).Append(",\"ry\":").Append(n(s.RY));
            sb.Append(",\"l2\":").Append(n(s.L2)).Append(",\"r2\":").Append(n(s.R2));
            sb.Append(",\"t\":[");
            if (s.Touch1) sb.Append('[').Append(n(s.T1X)).Append(',').Append(n(s.T1Y)).Append(']');
            if (s.Touch2) sb.Append(s.Touch1 ? "," : "").Append('[').Append(n(s.T2X)).Append(',').Append(n(s.T2Y)).Append(']');
            sb.Append("],\"bat\":").Append(s.Battery).Append(",\"chg\":").Append(s.Charging).Append(",\"bst\":").Append(s.BatteryStep).Append('}');
            return sb.ToString();
        }

        static Dictionary<string, object> PadApply(Dictionary<string, object> body)
        {
            int light = SettingPadLight;
            PadSettingsFrom(body);
            SaveSettings();
            bool lightChanged = light != SettingPadLight;
            int now = SettingPadLight;
            BgPost(delegate
            {
                PadComboDown = false;
                PadOpenDueAt = -1;
                if (!SettingPadOn && CapMenu != null && CapMenu.IsOpen) CloseCaptureMenu("turned off in the settings", true);
                if (lightChanged && Pad != null) Pad.SetLight(now);
            });
            var all = new List<string>();
            foreach (PadFamily f in PadFamilies.All) all.Add(BindingFor(f));
            Log("pad: " + (SettingPadOn ? "on, " + string.Join(", ", all.ToArray()) + ", pause the game: " + (SettingPadPause ? "yes" : "no") + ", double press saves " + QuickSeconds() + " s" : "off")
                + ", light bar: " + (SettingPadLight < 0 ? "left alone" : LightText(SettingPadLight)));
            return PadInfoJson();
        }

        // 设置界面的"按一下要用的键"：等下一个按下的键（最多 20 秒）。结果：
        // { button, buttonName, family }；按的是菜单里要用的键时 { refused: true, buttonName }；{ timeout: true }；{ cancelled: true }
        static TaskCompletionSource<Dictionary<string, object>> PadCapture;

        static async Task<Dictionary<string, object>> PadCaptureNext(Dictionary<string, object> body)
        {
            object o;
            TaskCompletionSource<Dictionary<string, object>> old = PadCapture;
            if (body.TryGetValue("cancel", out o) && o is bool && (bool)o)
            {
                PadCapture = null;
                if (old != null) old.TrySetResult(PadCaptureResult("cancelled"));
                return Ok();
            }
            if (old != null) old.TrySetResult(PadCaptureResult("cancelled"));
            var tcs = new TaskCompletionSource<Dictionary<string, object>>();
            PadCapture = tcs;
            if (await Task.WhenAny(tcs.Task, Task.Delay(20000)) != tcs.Task)
            {
                if (PadCapture == tcs) PadCapture = null;
                tcs.TrySetResult(PadCaptureResult("timeout"));
            }
            return await tcs.Task;
        }

        static Dictionary<string, object> PadCaptureResult(string what)
        {
            Dictionary<string, object> d = Ok();
            d[what] = true;
            return d;
        }

        // ------------------------------------------------------------------ 手柄 → 菜单

        static PadReader Pad;
        static CaptureMenuWindow CapMenu;
        static FocusHelperWindow CapFocus;
        static System.Windows.Forms.Timer PadTimer;
        static readonly Stopwatch PadClock = Stopwatch.StartNew();
        static PadButton PadHeld, PadLastNav, PadLastKeyAs;
        static long PadLastUpAt, PadLastNavAt = -100000, PadLastKeyAt = -100000, PadSnapAt = -100000, CapOpenedAt, CapCloseSince, CapLastKeep;
        static IntPtr CapPrevWindow;
        static bool CapClosePending, CapCloseHandBack;
        static string CapCloseReason;
        static RecSnapshot CapSnap;         // 按下按键那一刻的定格；菜单关掉时没用上就还回去
        static int CapSnapGen;
        static long CapSnapDueAt = -1;      // 什么时候去定格（按下之后 SnapshotDelayMs）；-1 = 没有要定的
        static bool CapSnapAsking;          // 正在问录制组件
        static bool CapWantSave;            // 定格还没到手就已经要保存了：到手后立刻存
        static int CapWantSeconds;
        // 屏幕上的画面进到缓存里要多久，按这个推后定格。仅测试用的环境变量可以改它。
        static readonly int SnapshotDelayMs = EnvInt("REPLAYCLIP_PAD_LAG", 800);

        static int EnvInt(string name, int fallback)
        {
            int v;
            return int.TryParse(Environment.GetEnvironmentVariable(name), out v) && v >= 0 ? v : fallback;
        }

        // 在后台线程上：窗口、Raw Input 的登记、定时器
        static void StartGamepad()
        {
            try
            {
                Pad = new PadReader();
                Pad.Log = delegate(string line) { Log("pad: " + line); };
                Pad.Button = OnPadButton;
                Pad.Changed = OnPadState;
                Pad.DevicesChanged = OnPadDevices;
                CapMenu = new CaptureMenuWindow();
                CapMenu.Chosen = OnMenuChosen;
                CapMenu.OpenRecent = delegate { if (CapMenu.IsOpen && !CapClosePending) ShowRecentPanel(true, true); };
                CapMenu.KeySeen = OnMenuKey;
                CapMenu.ClickedOutside = delegate(string what)
                {
                    if (CapMenu.IsOpen && !CapClosePending) CloseCaptureMenu(what, true);
                };
                CapMenu.Deactivated = delegate
                {
                    // 焦点到了谁手里，要等切换完了才知道
                    BgPost(delegate { if (CapMenu.IsOpen && !CapClosePending) CloseCaptureMenu("the focus went to " + MenuNative.Describe(MenuNative.GetForegroundWindow()), false); });
                };
                IntPtr created = CapMenu.Handle;      // 现在就建好、藏着，到时候一显示就有
                CapFocus = new FocusHelperWindow();
                if (!Pad.Register(ControlWnd.Handle)) Log("pad: RegisterRawInputDevices failed, error " + Marshal.GetLastWin32Error());
                Pad.SetLight(SettingPadLight);
                PadTimer = new System.Windows.Forms.Timer();
                PadTimer.Interval = 15;
                PadTimer.Tick += delegate { OnPadTick(); };
                PadTimer.Start();
            }
            catch (Exception ex) { Log("pad: could not start: " + ex); }
        }

        static void StopGamepad()
        {
            try
            {
                GamePause.Resume();
                DropSnapshot();
            }
            catch { }
        }

        // 绑定的键（组合键就是其中每一个，并且是按先后按下的）此刻是不是全按着；这一下是不是让它变了（变成全按着 = "按下"）
        static bool PadComboDown;
        static readonly Dictionary<PadButton, long> PadDownTime = new Dictionary<PadButton, long>();      // 每个键最近一次按下的时刻

        static bool TriggerEdge(PadFamily family, PadButton b, out bool down)
        {
            down = false;
            PadFamily f;
            List<PadButton> order;
            if (!ParsePadBinding(BindingFor(family), out f, out order) || f != family || (KeysOf(order) & b) == 0) return false;
            PadButton want = KeysOf(order);
            bool now = (PadHeld & want) == want;
            for (int i = 1; now && i < order.Count; i++)
            {
                long a, c;
                if (!PadDownTime.TryGetValue(order[i - 1], out a) || !PadDownTime.TryGetValue(order[i], out c) || a > c) now = false;      // 先后不对
            }
            if (now == PadComboDown) return false;
            PadComboDown = now;
            down = now;
            return true;
        }

        // 按下后稍停一下再出菜单（立刻弹出显得突兀）；从按下算起这么久之内又按了一下，算"双击"：直接保存设好的那一档（默认最短的）
        const int OpenDelayMs = 150, DoublePressMs = 400;
        static long PadFirstPressAt = -100000, PadOpenDueAt = -1;

        static void SaveQuickFromPad()
        {
            SaveFromPad(QuickSeconds());
        }

        // "按一下要用的键"：按下的键按先后记着（同时按住的就是组合键），全部松开时交出去
        static object PadCaptureSeen;
        static readonly List<PadButton> PadCaptureOrder = new List<PadButton>();
        static PadFamily PadCaptureFamily;

        static void OnPadButton(PadFamily family, PadButton b, bool down)
        {
            PadLastFamily = family;
            long t = PadClock.ElapsedMilliseconds;
            if (down) { PadHeld |= b; PadDownTime[b] = t; }
            else
            {
                PadHeld &= ~b;
                PadLastUpAt = t;
            }

            // 设置界面正等着"按一下要用的键"：这几下归它
            TaskCompletionSource<Dictionary<string, object>> capture = PadCapture;
            if (capture != null)
            {
                if (capture != PadCaptureSeen) { PadCaptureSeen = capture; PadCaptureOrder.Clear(); PadCaptureFamily = null; }
                if (down)
                {
                    if ((PadCaptureFamily == null || PadCaptureFamily == family) && !PadCaptureOrder.Contains(b)) { PadCaptureFamily = family; PadCaptureOrder.Add(b); }
                    return;
                }
                if (PadCaptureOrder.Count == 0 || (PadHeld & KeysOf(PadCaptureOrder)) != 0) return;      // 还有键按着
                var members = new List<PadButton>(PadCaptureOrder);
                PadFamily cf = PadCaptureFamily ?? family;
                Dictionary<string, object> d = Ok();
                d["family"] = cf.Name;
                d["familyId"] = cf.Id;
                PadButton bad = members.Find(m => !CanOpenMenu(m));
                if (bad != PadButton.None)
                {
                    d["refused"] = true;                   // 菜单里要用的键：页面会说明，并请用户换一个
                    d["buttonName"] = PadButtonName(cf, bad);
                    d["pressed"] = bad.ToString();         // 页面用它找图标
                }
                else if (members.Count > MaxComboButtons) d["tooMany"] = true;
                else
                {
                    d["button"] = BindingText(cf, members);
                    d["buttonName"] = ComboName(cf, members);
                }
                PadCapture = null;
                PadCaptureOrder.Clear();
                PadComboDown = false;
                capture.TrySetResult(d);
                return;
            }
            if (!SettingPadOn) return;

            bool trigDown;
            bool trigger = TriggerEdge(family, b, out trigDown);
            if (trigger && trigDown) Log("pad: " + BindingFor(family) + " pressed" + (OvlActive ? " while the recent captures are shown" : CapMenu.IsOpen ? " while the menu is open" : PadOpenDueAt >= 0 ? " again before the menu appeared" : ""));

            // "最近创建"卡片在屏幕上：手柄交给页面（见 OnPadState），这里只管打开菜单的那个键：收起一切
            if (OvlActive)
            {
                if (trigger && trigDown && !CapClosePending) EndPadSession("trigger pressed", true);
                return;
            }

            if (CapMenu.IsOpen)
            {
                if (trigger)
                {
                    if (!trigDown || CapClosePending) return;
                    if (t - PadFirstPressAt <= DoublePressMs)
                    {
                        // 连按两下：存最短的那一档（定格是第一下按下时开始的），菜单换成"最近创建"卡片（○ 回游戏）
                        SaveQuickFromPad();
                        ShowRecentPanel(false);
                    }
                    else CloseCaptureMenu("trigger pressed again", true);
                    return;
                }
                if (!down || CapClosePending) return;
                PadButton meaning = MenuMeaning(b);
                if (meaning == PadButton.None) return;
                // 同一个动作刚从键盘来过（有程序把手柄翻译成了按键，比如 Steam 的桌面布局）：只算一次
                if (PadLastKeyAs == meaning && t - PadLastKeyAt < 250) return;
                PadLastNav = meaning;
                PadLastNavAt = t;
                MenuAct(meaning);
                if (meaning == PadButton.Left || meaning == PadButton.Right) PadRepeatAt = t + RepeatDelayMs;      // 按住不放：一会儿之后接着走
                return;
            }
            if (!trigger || !trigDown) return;
            if (PadOpenDueAt >= 0)
            {
                // 菜单还没出来就按了第二下：连按两下，菜单不出了，直接存、出"最近创建"卡片
                PadOpenDueAt = -1;
                SaveQuickFromPad();
                Log("pad: pressed twice: saving the shortest length");
                ShowRecentPanel(false);
                return;
            }
            // 稍停一下再出菜单（见 OnPadTick），然后淡入
            PadTriggerDownAt = PadFirstPressAt = t;
            BeginSnapshot(t);
            PadOpenDueAt = t + OpenDelayMs;
            RefreshLatestCover(); // 菜单左边的封面：换了最新的片段才去取，趁菜单出来前的这一下
            EnsureOverlay();      // 卡片要用的浏览器组件：第一次建要一秒多，趁现在
        }

        // 方向键和左摇杆是一回事；各个选择排成一行，所以只有左右
        static PadButton MenuMeaning(PadButton b)
        {
            switch (b)
            {
                case PadButton.Left: case PadButton.StickLeft: return PadButton.Left;
                case PadButton.Right: case PadButton.StickRight: return PadButton.Right;
                case PadButton.Cross: return PadButton.Cross;
                case PadButton.Circle: return PadButton.Circle;
                default: return PadButton.None;
            }
        }

        static void MenuAct(PadButton meaning)
        {
            switch (meaning)
            {
                case PadButton.Left: CapMenu.Step(-1); break;
                case PadButton.Right: CapMenu.Step(1); break;
                case PadButton.Cross: CapMenu.Confirm(); break;
                case PadButton.Circle: CloseCaptureMenu("closed with Circle / Esc", true); break;
            }
        }

        // 菜单拿着焦点时，键盘也能操作它：左右、回车、Esc
        static void OnMenuKey(Keys key)
        {
            if (CapClosePending) return;
            long t = PadClock.ElapsedMilliseconds;
            PadButton meaning = PadButton.None;
            switch (key & Keys.KeyCode)
            {
                case Keys.Left: meaning = PadButton.Left; break;
                case Keys.Right: meaning = PadButton.Right; break;
                case Keys.Enter: meaning = PadButton.Cross; break;
                case Keys.Escape: meaning = PadButton.Circle; break;
            }
            if (meaning == PadButton.None) return;
            if (PadLastNav == meaning && t - PadLastNavAt < 250) return;      // 手柄刚送来过同一个动作：只算一次
            PadLastKeyAs = meaning;
            PadLastKeyAt = t;
            MenuAct(meaning);
        }

        // 方向键或左摇杆按住不放：先停 RepeatDelayMs，然后每 RepeatEveryMs 走一格，松开就停（和 PS5 一样）
        const int RepeatDelayMs = 400, RepeatEveryMs = 110;
        static long PadRepeatAt = long.MaxValue;

        static PadButton HeldDirection()
        {
            bool left = (PadHeld & (PadButton.Left | PadButton.StickLeft)) != 0, right = (PadHeld & (PadButton.Right | PadButton.StickRight)) != 0;
            return left == right ? PadButton.None : left ? PadButton.Left : PadButton.Right;
        }

        static void RepeatNav(long t)
        {
            if (CapMenu == null || !CapMenu.IsOpen || CapClosePending || !SettingPadOn) { PadRepeatAt = long.MaxValue; return; }
            PadButton dir = HeldDirection();
            if (dir == PadButton.None || dir != PadLastNav) { PadRepeatAt = long.MaxValue; return; }
            if (t < PadRepeatAt) return;
            PadRepeatAt = t + RepeatEveryMs;
            if (PadLastKeyAs == dir && t - PadLastKeyAt < 250) return;      // 键盘那边也在走（有程序把手柄翻译成了按键）：让它走
            PadLastNavAt = t;
            MenuAct(dir);
        }

        // 手柄接着时每秒送来好几百份报文：每收到一份也走一次 OnPadTick。窗口都藏着的时候 Windows 可能把定时器
        // 拖得很慢，菜单就要等它；有报文推着，按下之后该出菜单的那一刻就不会被耽误。
        static long PadLastTickAt = -100000, PadTriggerDownAt = -1;

        static void OnPadInputTick()
        {
            if (CapMenu != null && PadClock.ElapsedMilliseconds - PadLastTickAt >= 8) OnPadTick();
        }

        static void OnPadTick()
        {
            long t = PadClock.ElapsedMilliseconds;
            PadLastTickAt = t;
            if (Pad != null) Pad.Tick(t);      // Xbox 手柄：XInput 只能问（按键变化会经 OnPadButton、OnPadState 回到这里）；DualSense 的灯条
            if (PadOpenDueAt >= 0 && t >= PadOpenDueAt)
            {
                PadOpenDueAt = -1;
                if (SettingPadOn) OpenCaptureMenu();
            }
            RepeatNav(t);
            if (CapSnapDueAt >= 0 && t >= CapSnapDueAt)
            {
                CapSnapDueAt = -1;
                AskSnapshot();
            }
            if (CapClosePending)
            {
                // 等操作菜单的那些键松开了，才把焦点还回去、把游戏叫醒：拿回手柄（或者鼠标、键盘）的一方看到的是那一刻的
                // 状态，✕ 还按着的话，在游戏里就是跳一下。
                const PadButton sticks = PadButton.StickUp | PadButton.StickRight | PadButton.StickDown | PadButton.StickLeft;
                foreach (int key in new[] { 0x01, 0x02, 0x0D, 0x1B })       // 鼠标左右键、回车、Esc
                    if ((MenuNative.GetAsyncKeyState(key) & 0x8000) != 0) PadLastUpAt = t;
                bool released = (PadHeld & ~sticks) == PadButton.None && t - PadLastUpAt >= 80;
                if (released || t - CapCloseSince > 1500) FinishCloseMenu();
            }
            OverlayTick(t);
            // 菜单或卡片开得久：定格住的画面每两分钟续一次（不续的话五分钟后就不保留了）
            if (CapMenu != null && (CapMenu.IsOpen || OvlActive) && CapSnap != null && t - CapLastKeep > 120000)
            {
                CapLastKeep = t;
                RecSnapshot snap = CapSnap;
                Task.Run(() => { try { EnsureEngine().KeepSnapshot(snap); } catch { } });
            }
        }

        // ---- 定格

        // 按下按键：记下过一会儿（SnapshotDelayMs）去定格。一秒之内的第二下（连按两下）不重新来。
        static void BeginSnapshot(long t)
        {
            if (t - PadSnapAt < 1000) return;
            DropSnapshot();
            PadSnapAt = t;
            if (RecState() == "recording") CapSnapDueAt = t + SnapshotDelayMs;
        }

        // 请录制组件把缓存定格（在别的线程上问，问到了再回到这个线程）
        static void AskSnapshot()
        {
            int gen = ++CapSnapGen;
            CapSnapAsking = true;
            Task.Run(delegate
            {
                RecSnapshot snap = null;
                try { snap = EnsureEngine().Snapshot(); }
                catch (Exception ex) { Log("pad: no snapshot: " + ex.Message); }
                BgPost(delegate
                {
                    if (gen != CapSnapGen)
                    {
                        // 已经不要了（比如又按了一次）：还回去
                        if (snap != null) Task.Run(() => { try { EnsureEngine().ReleaseSnapshot(snap); } catch { } });
                        return;
                    }
                    CapSnapAsking = false;
                    CapSnap = snap;
                    if (CapWantSave)
                    {
                        // 保存已经在等它了
                        CapWantSave = false;
                        int seconds = CapWantSeconds;
                        if (OverlayUsable && snap != null) RunPadSave(seconds, snap);
                        else
                        {
                            RecSnapshot from = TakeSnapshotForSave();
                            Task.Run(() => SaveFromBackground(seconds, "pad", from));
                        }
                    }
                    else if (snap != null && CapMenu.IsOpen && !CapClosePending)
                    {
                        CapMenu.BufferedSeconds = (int)snap.Seconds;
                        CapMenu.Redraw();
                    }
                });
            });
        }

        // 不要这一次的定格了：还没去定的不去了，已经到手的还回去
        static void DropSnapshot()
        {
            RecSnapshot snap = CapSnap;
            CapSnap = null;
            CapSnapGen++;
            CapSnapDueAt = -1;
            CapSnapAsking = false;
            CapWantSave = false;
            PadSnapAt = -100000;
            if (snap == null) return;
            if (PadSavesRunning > 0) { PadSnapsToRelease.Add(snap); return; }      // 还有保存在用它：存完再还（见 RunPadSave）
            Task.Run(() => { try { EnsureEngine().ReleaseSnapshot(snap); } catch { } });
        }

        // 把定格交给保存（之后它归保存管，不用再还）
        static RecSnapshot TakeSnapshotForSave()
        {
            RecSnapshot snap = CapSnap;
            CapSnap = null;
            CapSnapGen++;
            PadSnapAt = -100000;
            return snap;
        }

        // 用手柄保存（菜单里选了一项，或者连按两下）。seconds = 0：完整视频。
        // 定格已经到手就用它；还在路上就等它（先把"正在保存"显示出来）；压根没有（没在录制）就照常保存，由那边报错。
        // 结果交给"最近创建"卡片（见 Overlay.cs）；定格留着，这次过程里回到菜单再选一项时还从它存，过程结束时还。
        // 浏览器组件用不了时照旧：定格用掉，结果在屏幕角上提示。
        static void SaveFromPad(int seconds)
        {
            if (!OverlayUsable)
            {
                if (CapSnap != null)
                {
                    RecSnapshot from = TakeSnapshotForSave();
                    Task.Run(() => SaveFromBackground(seconds, "pad", from));
                }
                else if (CapSnapDueAt >= 0 || CapSnapAsking)
                {
                    CapWantSave = true;
                    CapWantSeconds = seconds;
                    if (Interlocked.Read(ref SaveStartedTicks) == 0)
                        ShowToast(seconds <= 0 ? Tr("正在保存完整视频…", "Saving the full video…")
                            : Tr("正在保存最近 " + SpanText(Math.Min(seconds, ReplaySeconds())) + "…", "Saving the last " + SpanText(Math.Min(seconds, ReplaySeconds())) + "…"), null, 0);
                }
                else Task.Run(() => SaveFromBackground(seconds, "pad"));
                return;
            }
            if (CapSnap != null) RunPadSave(seconds, CapSnap);
            else if (CapSnapDueAt >= 0 || CapSnapAsking)
            {
                CapWantSave = true;
                CapWantSeconds = seconds;
                PadSaveRequested(seconds);      // 卡片先显示"正在保存"
            }
            else RunPadSave(seconds, null);
        }

        // ---- 菜单

        // 正在录制的那台显示器：菜单出现在那里，要暂停的游戏也到那里找
        static bool RecordedDisplay(out MenuNative.RECT r)
        {
            r = new MenuNative.RECT();
            try
            {
                RecSettings s = SettingRec;
                MonitorInfo pick = null;
                foreach (MonitorInfo m in ConnectedMonitors())
                {
                    if (s != null && string.Equals(m.Id, s.MonitorId, StringComparison.OrdinalIgnoreCase)) { pick = m; break; }
                    if (m.Primary && pick == null) pick = m;
                }
                if (pick == null) return false;
                r.Left = pick.X; r.Top = pick.Y; r.Right = pick.X + pick.W; r.Bottom = pick.Y + pick.H;
                return true;
            }
            catch { return false; }
        }

        static void OpenCaptureMenu()
        {
            if (CapClosePending) FinishCloseMenu();
            if (CapMenu.IsOpen) return;
            var sw = Stopwatch.StartNew();
            CapPrevWindow = MenuNative.GetForegroundWindow();
            MenuNative.RECT display;
            bool haveDisplay = RecordedDisplay(out display);

            // 要暂停的游戏（见文件开头）
            IntPtr game = IntPtr.Zero;
            uint pid = 0;
            if (SettingPadPause && !GamePause.Paused)
            {
                game = !string.IsNullOrEmpty(PadTestGame) ? MenuNative.FindWindowOfProcess(PadTestGame) : MenuNative.FindFullScreenApp(CapPrevWindow, haveDisplay, display);
                if (game != IntPtr.Zero) MenuNative.GetWindowThreadProcessId(game, out pid);
            }

            // 游戏可能把鼠标关在窗口中间的一小块里；菜单要用鼠标，先放开。游戏回到前台后会自己再关上。
            MenuNative.RECT clip;
            if (MenuNative.GetClipCursor(out clip) && clip.Right - clip.Left < MenuNative.GetSystemMetrics(78)) MenuNative.ClipCursor(IntPtr.Zero);

            CapMenu.Lengths.Clear();
            lock (SlotLock) foreach (Slot s in Slots) CapMenu.Lengths.Add(s.Seconds);
            CapMenu.MaxSeconds = ReplaySeconds();
            string state = RecState();
            // 已经录了多久：定格到手之前先用录制组件平时报的数，到手后换成定格里的
            CapMenu.BufferedSeconds = -1;
            if (CapSnap != null) CapMenu.BufferedSeconds = (int)CapSnap.Seconds;
            else if (state == "recording") { try { CapMenu.BufferedSeconds = (int)EnsureEngine().Status.BufferedSeconds; } catch { } }
            CapMenu.SaveNote = state == "recording" ? null
                : state == "off" || state == "unconfigured" ? Tr("后台录制未开启", "Background recording is off")
                : state == "starting" || state == "restoring" ? Tr("录制尚未就绪", "Recording isn't ready yet")
                : RecStatusLine(state);
            CapMenu.GamePaused = game != IntPtr.Zero;
            SetMenuCover();
            IntPtr monitor = haveDisplay
                ? MenuNative.MonitorFromPoint(new MenuNative.POINT { X = (display.Left + display.Right) / 2, Y = (display.Top + display.Bottom) / 2 }, 2)
                : MenuNative.MonitorFromWindow(CapPrevWindow, 1);
            CapMenu.Open(monitor);

            // 先拿焦点（这时游戏还活着，能应答焦点的变化），再暂停它。焦点在这边，暂停中的游戏也就不会攒下一堆
            // 鼠标移动和按键、醒来时一口气处理掉。
            string how = MenuNative.TakeFocus(CapMenu.Handle, CapFocus.Handle);
            if (how != null) CapMenu.Activate();
            string paused = "";
            if (game != IntPtr.Zero)
            {
                string why = GamePause.Pause(pid);
                paused = why == null ? "; paused " + MenuNative.Describe(game) : "; could NOT pause " + MenuNative.Describe(game) + ": " + why;
                if (why != null)
                {
                    CapMenu.GamePaused = false;
                    CapMenu.Redraw();
                }
            }
            long sincePress = PadTriggerDownAt >= 0 ? PadClock.ElapsedMilliseconds - PadTriggerDownAt : -1;
            PadTriggerDownAt = -1;
            Log("pad: menu opened in " + sw.ElapsedMilliseconds + " ms" + (sincePress >= 0 ? " (" + sincePress + " ms after the button went down)" : "")
                + " (drawn in " + Math.Round(CapMenu.LastDrawMs) + " ms" + (CapMenu.HasCover ? (CapMenu.Cover != null ? ", with the cover" : ", cover not ready") : "") + ")"
                + " over " + MenuNative.Describe(CapPrevWindow) + "; focus: " + (how ?? "NOT obtained") + paused);
            CapOpenedAt = CapLastKeep = PadClock.ElapsedMilliseconds;
        }

        // 第一步：菜单立刻从屏幕上消失，但焦点还在它身上
        static void CloseCaptureMenu(string reason, bool handFocusBack)
        {
            if (!CapMenu.IsOpen || CapClosePending) return;
            CapClosePending = true;
            CapCloseSince = PadClock.ElapsedMilliseconds;
            CapCloseHandBack = handFocusBack;
            CapCloseReason = reason;
            CapMenu.Blank();
            if (!handFocusBack) FinishCloseMenu();      // 焦点已经在别处了：没有什么要等的
        }

        // 第二步，手上的键松开以后：把游戏叫醒，焦点还给原来的窗口
        static void FinishCloseMenu()
        {
            if (!CapClosePending) return;
            CapClosePending = false;
            long open = CapCloseSince - CapOpenedAt, waited = PadClock.ElapsedMilliseconds - CapCloseSince;
            CapMenu.MarkClosed();
            // 先把游戏叫醒：它得活着才能接回焦点
            bool resumed = GamePause.Paused;
            GamePause.Resume();
            IntPtr prev = CapPrevWindow;
            uint frontPid;
            MenuNative.GetWindowThreadProcessId(MenuNative.GetForegroundWindow(), out frontPid);
            if (CapShowLibraryAfter)
            {
                // "前往媒体相册"：焦点给程序的主窗口（片段列表），不还给游戏
                CapShowLibraryAfter = false;
                ShowMainWindow();
                NotifyPage("library");
            }
            else if (CapCloseHandBack && prev != IntPtr.Zero && MenuNative.IsWindow(prev) && frontPid == (uint)Process.GetCurrentProcess().Id)      // 菜单或它身后那一层在前台
            {
                if (MenuNative.IsIconic(prev)) MenuNative.ShowWindow(prev, 9);
                MenuNative.SetForegroundWindow(prev);
            }
            CapMenu.Dismiss();
            if (!CapWantSave) DropSnapshot();      // 没用上的定格还回去（选了保存的话，它已经交出去了，或者保存正等着它）
            Log("pad: menu closed (" + CapCloseReason + ") after " + open + " ms, " + waited + " ms more until the buttons were let go" + (resumed ? "; game resumed" : ""));
        }

        static void OnMenuChosen(int seconds)
        {
            SaveFromPad(seconds);
            ShowRecentPanel(true);      // 菜单换成"最近创建"卡片（○ 回到菜单）
        }

        // ------------------------------------------------------------------ 测试

        // 编出来的手柄报文，走的是和真手柄一样的解析。script 里用空格隔开的步骤：
        //   down:<键> up:<键> tap:<键> wait:<毫秒> key:<键盘键>      （键名同 PadButton）
        //   axis:<lx|ly|rx|ry|l2|r2>=<数>（摇杆 -1 到 1，扳机 0 到 1）  touch:<x>,<y>（0 到 1）  touch:off
        //   pad:<dualsense|xbox>（之后的当作哪种手柄发出；Xbox 走和 XInput 轮询一样的路。键名照样用 PadButton 的：cross = A）
        //   power:off / power:on（DualSense 接在无线接收器上：关掉后接收器只发体感全是 0 的空报文）
        //   battery:<两位十六进制>（报文里的电量字节，如 08 = 第 8 格、用电池，13 = 第 3 格、充电中，2A = 充满了）
        static readonly Queue<string> PadSimSteps = new Queue<string>();
        static string PadSimFamily = "dualsense";
        static PadButton PadSimHeld;
        static bool PadSimOff;
        static byte PadSimBattery = 0x08;
        static readonly byte[] PadSimAxes = { 0x80, 0x80, 0x80, 0x80, 0, 0 };
        static int PadSimTouchX = -1, PadSimTouchY;
        static bool PadSimRunning, PadSimStarted;

        static Dictionary<string, object> FakePadControl(Dictionary<string, object> body)
        {
            if (!FakePad) throw new ApiError(404, "not found");
            string script = BodyStr(body, "script") ?? "";
            BgPost(delegate
            {
                foreach (string s in script.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (s.StartsWith("tap:"))
                    {
                        PadSimSteps.Enqueue("down:" + s.Substring(4));
                        PadSimSteps.Enqueue("wait:60");
                        PadSimSteps.Enqueue("up:" + s.Substring(4));
                    }
                    else PadSimSteps.Enqueue(s);
                }
                if (!PadSimStarted) { PadSimStarted = true; PadSimSend(); }      // 第一份报文只是立个基准
                if (!PadSimRunning) PadSimNext();
            });
            return Ok();
        }

        static void PadSimNext()
        {
            PadSimRunning = true;
            while (PadSimSteps.Count > 0)
            {
                string s = PadSimSteps.Dequeue();
                int colon = s.IndexOf(':');
                string verb = colon < 0 ? s : s.Substring(0, colon), arg = colon < 0 ? "" : s.Substring(colon + 1);
                if (verb == "wait")
                {
                    var timer = new System.Windows.Forms.Timer();
                    timer.Interval = Math.Max(1, int.Parse(arg));
                    timer.Tick += delegate { timer.Stop(); timer.Dispose(); PadSimNext(); };
                    timer.Start();
                    return;
                }
                if (verb == "key")
                {
                    Keys k;
                    if (Enum.TryParse(arg, true, out k) && CapMenu.IsOpen) OnMenuKey(k);
                    continue;
                }
                if (verb == "pad")
                {
                    if (PadFamilies.ById(arg) != null && arg != PadSimFamily)
                    {
                        // 换一只手柄：先把这只上按着的都松开，新的那只从什么都没按开始
                        PadSimHeld = PadButton.None;
                        PadSimSend();
                        PadSimFamily = arg.ToLowerInvariant();
                        PadSimSend();
                    }
                    continue;
                }
                if (verb == "power")
                {
                    PadSimOff = arg == "off";
                    PadSimSend();
                    continue;
                }
                if (verb == "battery")
                {
                    byte v;
                    if (byte.TryParse(arg, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) PadSimBattery = v;
                    PadSimSend();
                    continue;
                }
                if (verb == "xbattery")                    // 编出来的 Xbox 手柄的电量档：0 不报，1 极低 … 4 充足
                {
                    int v;
                    if (int.TryParse(arg, out v) && Pad != null) Pad.SimXboxBattery = Math.Max(0, Math.Min(4, v));
                    PadSimSend();
                    continue;
                }
                if (verb == "axis")
                {
                    string[] kv = arg.Split('=');
                    int i = Array.IndexOf(new[] { "lx", "ly", "rx", "ry", "l2", "r2" }, kv[0].ToLowerInvariant());
                    double x;
                    if (kv.Length == 2 && i >= 0 && double.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x))
                        PadSimAxes[i] = (byte)Math.Max(0, Math.Min(255, Math.Round(i < 4 ? 128 + x * 127 : x * 255)));
                    PadSimSend();
                    continue;
                }
                if (verb == "touch")
                {
                    string[] xy = arg.Split(',');
                    double x, y;
                    if (xy.Length == 2 && double.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x)
                        && double.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y))
                    {
                        PadSimTouchX = (int)Math.Round(Math.Max(0, Math.Min(1, x)) * 1919);
                        PadSimTouchY = (int)Math.Round(Math.Max(0, Math.Min(1, y)) * 1079);
                    }
                    else PadSimTouchX = -1;
                    PadSimSend();
                    continue;
                }
                PadButton b;
                if (!Enum.TryParse(arg, true, out b)) continue;
                if (verb == "down") PadSimHeld |= b; else PadSimHeld &= ~b;
                PadSimSend();
            }
            PadSimRunning = false;
        }

        static void PadSimSend()
        {
            var r = new byte[64];
            r[0] = 0x01;
            r[33] = r[37] = 0x80;                  // 两根手指都没碰着
            if (PadSimOff)                         // 接收器在手柄关着时发的：摇杆居中，别的全是 0
            {
                r[1] = r[2] = r[3] = r[4] = 0x7F;
                r[8] = 0x08;
                Pad.FeedSimulated(PadSimFamily, r, r.Length);
                return;
            }
            Array.Copy(PadSimAxes, 0, r, 1, 6);
            r[24] = 0xD2; r[25] = 0x1E;            // 加速度计：平放着，感到重力
            r[53] = PadSimBattery;
            if (PadSimTouchX >= 0)
            {
                r[33] = 0x01;
                r[34] = (byte)(PadSimTouchX & 0xFF);
                r[35] = (byte)(((PadSimTouchX >> 8) & 0x0F) | ((PadSimTouchY & 0x0F) << 4));
                r[36] = (byte)(PadSimTouchY >> 4);
            }
            PadButton held = PadSimHeld;
            bool up = (held & PadButton.Up) != 0, right = (held & PadButton.Right) != 0, down = (held & PadButton.Down) != 0, left = (held & PadButton.Left) != 0;
            int hat = up && right ? 1 : right && down ? 3 : down && left ? 5 : left && up ? 7 : up ? 0 : right ? 2 : down ? 4 : left ? 6 : 8;
            r[8] = (byte)((uint)hat | (((uint)held & 0x0F) << 4));
            r[9] = (byte)(((uint)held >> 4) & 0xFF);
            r[10] = (byte)(((uint)held >> 12) & 0x07);
            Pad.FeedSimulated(PadSimFamily, r, r.Length);
        }

        // 测试时问菜单现在的情况：开着没有、在屏幕上的位置、暂停着哪个进程
        static Dictionary<string, object> FakePadState()
        {
            if (!FakePad) throw new ApiError(404, "not found");
            Dictionary<string, object> d = Ok();
            BgSend(delegate
            {
                d["open"] = CapMenu != null && CapMenu.IsOpen && !CapClosePending;
                Rectangle p = CapMenu != null ? CapMenu.Place : Rectangle.Empty;
                d["x"] = p.X; d["y"] = p.Y; d["w"] = p.Width; d["h"] = p.Height;
                d["paused"] = GamePause.Paused ? (int)GamePause.Pid : 0;
                d["snapshot"] = CapSnap != null ? CapSnap.Seconds : -1;
                d["buffered"] = CapMenu != null ? CapMenu.BufferedSeconds : -1;
                d["selected"] = CapMenu != null ? CapMenu.Selected : -1;
                if (CapMenu != null)
                {
                    d["frames"] = CapMenu.Frames; d["maxFrameMs"] = Math.Round(CapMenu.MaxFrameMs, 1); d["alpha"] = CapMenu.Alpha;
                    d["frameLog"] = CapMenu.FrameLog();
                    d["barW"] = CapMenu.Place.Width; d["barH"] = CapMenu.Place.Height;
                }
                d["padPages"] = Interlocked.CompareExchange(ref PadLiveViewers, 0, 0);
                d["overlay"] = OvlActive;
                d["overlayVisible"] = Ovl != null && Ovl.Visible;
                d["overlayReady"] = Ovl != null && Ovl.Ready;
                d["paused"] = GamePause.Paused ? (int)GamePause.Pid : 0;
            });
            return d;
        }
    }
}
