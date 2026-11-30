// Gamepad.cs —— 读手柄。
//
// DualSense 用 Raw Input 读，不装驱动；游戏在前台时照样收得到（RIDEV_INPUTSINK）。只有用户在"手柄"页选了灯条颜色时，
// 才向手柄写东西（DualSenseOut：只改灯条，别的不碰）。
// Xbox 手柄用 XInput（Windows 自带，只能轮询）。每种手柄的数据各自解析，对外统一成 PadState（按键是其中的 PadButton）。
// PadButton 用的是 PlayStation 的键名；别的手柄按"位置和用途"对上去（Xbox 的 A = Cross、LB = L1、视图键 = Create……），
// 所以菜单、卡片里"✕ 确认、○ 返回、L1/R1 换片段"这些对所有手柄都一样。给人看、写进设置的键名各用各的（PadFamily.Names）。
// 同时接着好几只手柄时只有一只能操控（规则见 PadReader.FeedState）。
//
// 按键绑定每种手柄各一个，在设置里记成 "类型:按键"，例如 "dualsense:Create"、"xbox:View"、"xbox:LB+RB"。

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ReplayClipper
{
    [Flags]
    enum PadButton : uint
    {
        None = 0,
        Square = 0x1, Cross = 0x2, Circle = 0x4, Triangle = 0x8,
        L1 = 0x10, R1 = 0x20, L2 = 0x40, R2 = 0x80,
        Create = 0x100, Options = 0x200, L3 = 0x400, R3 = 0x800,
        PS = 0x1000, Touchpad = 0x2000, Mute = 0x4000,
        Up = 0x10000, Right = 0x20000, Down = 0x40000, Left = 0x80000,
        StickUp = 0x100000, StickRight = 0x200000, StickDown = 0x400000, StickLeft = 0x800000
    }

    // 手柄此刻的样子：按着的键；摇杆 -1 到 1（向右、向下为正）；扳机 0 到 1；触摸板上的手指 0 到 1（左上角为 0）。
    // 保存菜单只看 Buttons，其余的给"手柄"页上的实时显示用。
    struct PadState
    {
        public PadButton Buttons;
        public float LX, LY, RX, RY, L2, R2;
        public bool Touch1, Touch2;
        public float T1X, T1Y, T2X, T2Y;
        public int Battery;          // 电量 1–100（DualSense 每 10% 报一次，取中间值）；0 = 不知道
        public int Charging;         // 0 = 没在充电，1 = 充电中，2 = 充满了
        public int BatteryStep;      // Xbox 手柄只报四档：1 极低，2 低，3 中等，4 充足；0 = 不知道、接着线或不报

        public bool SameAs(PadState o)
        {
            return Buttons == o.Buttons && LX == o.LX && LY == o.LY && RX == o.RX && RY == o.RY && L2 == o.L2 && R2 == o.R2
                && Touch1 == o.Touch1 && Touch2 == o.Touch2 && T1X == o.T1X && T1Y == o.T1Y && T2X == o.T2X && T2Y == o.T2Y
                && Battery == o.Battery && Charging == o.Charging && BatteryStep == o.BatteryStep;
        }
    }

    // 一种手柄：怎么认出它，怎么把它的报文变成 PadState
    class PadFamily
    {
        public string Id = "";                              // 设置里用的名字，如 "dualsense"
        public string Name = "";                            // 给人看的名字
        public string[] Models = new string[0];             // 包括哪些型号（"目前支持"里列出来）
        public Func<int, int, bool> Matches;                // Raw Input 的厂商号、产品号 → 是不是这种手柄
        public PadParser Parse;
        public bool ViaXInput;                              // 不走 Raw Input，用 XInput 轮询
        public string DefaultBinding = "";                  // 没设置过时，打开菜单用哪个键（这种手柄的键名）
        public Dictionary<PadButton, string> Names = new Dictionary<PadButton, string>();      // 这种手柄上的键名；没列出的用 PadButton 的名字

        public string NameOf(PadButton b)
        {
            string n;
            return Names.TryGetValue(b, out n) ? n : b.ToString();
        }
    }

    delegate bool PadParser(byte[] report, int length, out PadState state);

    static class PadFamilies
    {
        public static readonly List<PadFamily> All = new List<PadFamily>
        {
            new PadFamily
            {
                Id = "dualsense", Name = "DualSense", Models = new[] { "DualSense", "DualSense Edge" },
                Matches = (vendor, product) => vendor == 0x054C && (product == 0x0CE6 || product == 0x0DF2),      // DualSense、DualSense Edge
                Parse = DualSenseReport.Parse,
                DefaultBinding = "Create"
            },
            new PadFamily
            {
                // XInput 认得的手柄都算（Xbox Series X|S、Xbox One、Xbox 360，以及兼容的）。分享键 XInput 读不到。
                Id = "xbox", Name = "Xbox", Models = new[] { "Xbox Series X|S", "Xbox One", "Xbox 360" },
                Matches = (vendor, product) => false,
                ViaXInput = true,
                DefaultBinding = "View",
                Names = new Dictionary<PadButton, string>
                {
                    { PadButton.Cross, "A" }, { PadButton.Circle, "B" }, { PadButton.Square, "X" }, { PadButton.Triangle, "Y" },
                    { PadButton.L1, "LB" }, { PadButton.R1, "RB" }, { PadButton.L2, "LT" }, { PadButton.R2, "RT" },
                    { PadButton.L3, "LS" }, { PadButton.R3, "RS" }, { PadButton.Create, "View" }, { PadButton.Options, "Menu" },
                    { PadButton.PS, "Xbox" }
                }
            }
        };

        public static PadFamily Find(int vendor, int product)
        {
            foreach (PadFamily f in All) if (f.Matches(vendor, product)) return f;
            return null;
        }

        public static PadFamily ById(string id)
        {
            foreach (PadFamily f in All) if (string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase)) return f;
            return null;
        }
    }

    static class DualSenseReport
    {
        // DualSense 发的三种报文。认不出来返回 null。
        public static string Layout(byte[] r, int len)
        {
            if (len >= 64 && r[0] == 0x01) return "usb";               // 有线，以及无线适配器
            if (len >= 78 && r[0] == 0x31) return "bluetooth";         // 蓝牙，完整报文
            if (len >= 10 && len < 64 && r[0] == 0x01) return "bluetooth-simple";
            return null;
        }

        // 各种报文里：摇杆（左 X、Y，右 X、Y）、扳机（L2、R2）、按键（3 个字节）、触摸板（两根手指各 4 个字节）、电量从第几个字节开始。
        // 简化的蓝牙报文里没有触摸板和电量。
        public static bool Parse(byte[] r, int len, out PadState s)
        {
            s = new PadState();
            int stick, trigger, b, touch, power;
            switch (Layout(r, len))
            {
                case "usb": stick = 1; trigger = 5; b = 8; touch = 33; power = 53; break;
                case "bluetooth": stick = 2; trigger = 6; b = 9; touch = 34; power = 54; break;
                case "bluetooth-simple": stick = 1; trigger = 8; b = 5; touch = -1; power = -1; break;
                default: return false;
            }
            PadButton v = PadButton.None;
            switch (r[b] & 0x0F)                                       // 方向键：0 = 上，顺时针数，8 = 没按
            {
                case 0: v |= PadButton.Up; break;
                case 1: v |= PadButton.Up | PadButton.Right; break;
                case 2: v |= PadButton.Right; break;
                case 3: v |= PadButton.Right | PadButton.Down; break;
                case 4: v |= PadButton.Down; break;
                case 5: v |= PadButton.Down | PadButton.Left; break;
                case 6: v |= PadButton.Left; break;
                case 7: v |= PadButton.Left | PadButton.Up; break;
            }
            if ((r[b] & 0x10) != 0) v |= PadButton.Square;
            if ((r[b] & 0x20) != 0) v |= PadButton.Cross;
            if ((r[b] & 0x40) != 0) v |= PadButton.Circle;
            if ((r[b] & 0x80) != 0) v |= PadButton.Triangle;
            v |= (PadButton)((uint)r[b + 1] << 4);                     // L1 R1 L2 R2 Create Options L3 R3
            if ((r[b + 2] & 0x01) != 0) v |= PadButton.PS;
            if ((r[b + 2] & 0x02) != 0) v |= PadButton.Touchpad;
            if ((r[b + 2] & 0x04) != 0) v |= PadButton.Mute;
            // 左摇杆当第二个方向键用；阈值离中心很远，摇杆有点漂移也不会误触
            if (r[stick] < 48) v |= PadButton.StickLeft; else if (r[stick] > 208) v |= PadButton.StickRight;
            if (r[stick + 1] < 48) v |= PadButton.StickUp; else if (r[stick + 1] > 208) v |= PadButton.StickDown;
            s.Buttons = v;
            s.LX = Axis(r[stick]); s.LY = Axis(r[stick + 1]);
            s.RX = Axis(r[stick + 2]); s.RY = Axis(r[stick + 3]);
            s.L2 = r[trigger] / 255f; s.R2 = r[trigger + 1] / 255f;
            if (touch > 0)
            {
                Finger(r, touch, out s.Touch1, out s.T1X, out s.T1Y);
                Finger(r, touch + 4, out s.Touch2, out s.T2X, out s.T2Y);
            }
            if (power > 0)
            {
                // 低 4 位：电量 0–10（每格 10%）；高 4 位：0 = 用电池，1 = 充电中，2 = 充满了，别的是出错
                int level = r[power] & 0x0F, state = r[power] >> 4;
                s.Charging = state == 1 ? 1 : state == 2 ? 2 : 0;
                s.Battery = state == 2 ? 100 : Math.Min(100, level * 10 + 5);
            }
            return true;
        }

        // 体感数据（陀螺仪 3 个轴、加速度计 3 个轴，共 12 个字节）：有就返回 1，全是 0 返回 0，这种报文里没有返回 -1。
        // 无线接收器插着、手柄关着时，接收器照样发报文，只是体感全是 0；真手柄的加速度计总能感到重力，不会全是 0。
        public static int Motion(byte[] r, int len)
        {
            string layout = Layout(r, len);
            int at = layout == "usb" ? 16 : layout == "bluetooth" ? 17 : -1;
            if (at < 0) return -1;
            for (int i = at; i < at + 12; i++) if (r[i] != 0) return 1;
            return 0;
        }

        static float Axis(byte v) { return v < 128 ? (v - 128) / 128f : (v - 128) / 127f; }

        // 一根手指：第 1 个字节最高位是 1 表示没碰着；接着 12 位 X（0–1919）、12 位 Y（0–1079）
        static void Finger(byte[] r, int i, out bool on, out float x, out float y)
        {
            on = (r[i] & 0x80) == 0;
            x = Math.Min(1f, (r[i + 1] | ((r[i + 2] & 0x0F) << 8)) / 1919f);
            y = Math.Min(1f, ((r[i + 2] >> 4) | (r[i + 3] << 4)) / 1079f);
        }
    }

    // 往 DualSense 写：只改灯条颜色。和 Linux 的 hid-playstation 一样，先让手柄放开开机时它自己的灯光（"淡出"），再设颜色。
    // 有线（以及无线接收器）用 0x02 号报文；蓝牙用 0x31 号，末尾带 CRC32。会等手柄回应，所以别在后台线程上直接调。
    static class DualSenseOut
    {
        static readonly object Gate = new object();

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sa, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(Microsoft.Win32.SafeHandles.SafeFileHandle h, byte[] data, int count, out int done, IntPtr overlapped);
        [DllImport("hid.dll")]
        static extern bool HidD_GetPreparsedData(Microsoft.Win32.SafeHandles.SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")]
        static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")]
        static extern int HidP_GetCaps(IntPtr data, byte[] caps);

        // 出错时返回原因，成功返回 null
        public static string Light(string path, bool bluetooth, int seq, int rgb)
        {
            lock (Gate)
            using (var h = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))      // 读写、共享读写、打开已有的
            {
                if (h.IsInvalid) return "could not open it, error " + Marshal.GetLastWin32Error();
                // WriteFile 要的长度是这个设备最长的输出报文（蓝牙下比 0x31 号长），短的报文后面补 0
                int size = 0;
                IntPtr pre;
                if (HidD_GetPreparsedData(h, out pre))
                {
                    var caps = new byte[64];
                    if (HidP_GetCaps(pre, caps) == 0x110000) size = BitConverter.ToUInt16(caps, 6);      // HIDP_STATUS_SUCCESS；OutputReportByteLength
                    HidD_FreePreparsedData(pre);
                }
                if (size < (bluetooth ? 78 : 48)) return "unexpected output report size " + size;
                return Write(h, Report(bluetooth, seq, size, -1)) ?? Write(h, Report(bluetooth, seq + 1, size, rgb));
            }
        }

        // rgb = -1：淡出手柄自己的灯光；否则设成这个颜色（0xRRGGBB）
        static byte[] Report(bool bluetooth, int seq, int size, int rgb)
        {
            var b = new byte[size];
            int c;                                   // 各种报文共用的那一段从第几个字节开始
            if (bluetooth) { b[0] = 0x31; b[1] = (byte)((seq & 0x0F) << 4); b[2] = 0x10; c = 3; }
            else { b[0] = 0x02; c = 1; }
            if (rgb < 0) { b[c + 38] = 0x02; b[c + 41] = 0x02; }      // 允许设置灯条的启动方式；方式：淡出
            else
            {
                b[c + 1] = 0x04;                                       // 允许设置灯条颜色
                b[c + 44] = (byte)(rgb >> 16); b[c + 45] = (byte)(rgb >> 8); b[c + 46] = (byte)rgb;
            }
            if (bluetooth)
            {
                // 校验：0xA2 加上前 74 个字节的 CRC32，小端写在第 74–77 个字节
                uint crc = Crc(Crc(0xFFFFFFFF, new byte[] { 0xA2 }, 1), b, 74) ^ 0xFFFFFFFF;
                b[74] = (byte)crc; b[75] = (byte)(crc >> 8); b[76] = (byte)(crc >> 16); b[77] = (byte)(crc >> 24);
            }
            return b;
        }

        static string Write(Microsoft.Win32.SafeHandles.SafeFileHandle h, byte[] b)
        {
            int done;
            return WriteFile(h, b, b.Length, out done, IntPtr.Zero) ? null : "write failed, error " + Marshal.GetLastWin32Error();
        }

        static uint Crc(uint crc, byte[] data, int count)
        {
            for (int i = 0; i < count; i++)
            {
                crc ^= data[i];
                for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
            return crc;
        }
    }

    // Xbox 手柄（以及别的 XInput 手柄）。XInput 只能轮询。用 xinput1_4.dll（Windows 10 起自带）：它的第 100 号导出
    // （XInputGetStateEx：没写进文档，但 Chrome、SDL 都在用）比公开的 XInputGetState 多报一个 Xbox 键；没有它就用公开的那个。
    // 第 108 号导出（XInputGetCapabilitiesEx）报厂商号、产品号，用来认出 Steam 之类软件模拟出来的手柄。
    // XInputGetBatteryInformation 报电量，只有四档（空、低、中、满），不报是否在充电；接着线时报"有线"，不少第三方手柄报"不知道"。
    static class XInput
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct State { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
        [StructLayout(LayoutKind.Sequential)]
        struct BatteryInfo { public byte Type, Level; }
        [StructLayout(LayoutKind.Sequential)]
        public struct CapsEx
        {
            public byte Type, SubType; public ushort Flags;
            public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY;
            public ushort LeftMotor, RightMotor;
            public ushort Vendor, Product, Version, Unknown1; public uint Unknown2;
        }
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate uint GetStateFn(uint user, out State s);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate uint GetCapsExFn(uint one, uint user, uint flags, out CapsEx c);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate uint GetBatteryFn(uint user, byte devType, out BatteryInfo b);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string name);
        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress")] static extern IntPtr ProcByOrdinal(IntPtr module, IntPtr ordinal);
        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = CharSet.Ansi)] static extern IntPtr ProcByName(IntPtr module, string name);

        static GetStateFn getState;
        static GetCapsExFn getCaps;
        static GetBatteryFn getBattery;
        static bool tried;
        public static bool WithXboxButton;
        public static string Library = "";

        public static bool Load()
        {
            if (tried) return getState != null;
            tried = true;
            foreach (string dll in new[] { "xinput1_4.dll", "xinput9_1_0.dll" })
            {
                IntPtr m = LoadLibrary(dll);
                if (m == IntPtr.Zero) continue;
                IntPtr ex = ProcByOrdinal(m, new IntPtr(100)), plain = ProcByName(m, "XInputGetState"), caps = ProcByOrdinal(m, new IntPtr(108));
                IntPtr use = ex != IntPtr.Zero ? ex : plain;
                if (use == IntPtr.Zero) continue;
                getState = (GetStateFn)Marshal.GetDelegateForFunctionPointer(use, typeof(GetStateFn));
                if (caps != IntPtr.Zero) getCaps = (GetCapsExFn)Marshal.GetDelegateForFunctionPointer(caps, typeof(GetCapsExFn));
                IntPtr bat = ProcByName(m, "XInputGetBatteryInformation");
                if (bat != IntPtr.Zero) getBattery = (GetBatteryFn)Marshal.GetDelegateForFunctionPointer(bat, typeof(GetBatteryFn));
                WithXboxButton = ex != IntPtr.Zero;
                Library = dll;
                return true;
            }
            return false;
        }

        // 0 = 接着，1167（ERROR_DEVICE_NOT_CONNECTED）= 这个位置没有手柄
        public static uint Get(int user, out State s)
        {
            s = new State();
            try { return getState((uint)user, out s); }
            catch { return 1167; }
        }

        public static bool Ids(int user, out int vendor, out int product)
        {
            vendor = product = -1;
            if (getCaps == null) return false;
            try
            {
                CapsEx c;
                if (getCaps(1, (uint)user, 0, out c) != 0) return false;
                vendor = c.Vendor;
                product = c.Product;
                return true;
            }
            catch { return false; }
        }

        // 手柄本身的电量（不是耳机的）：1 极低，2 低，3 中等，4 充足；接着线（BATTERY_TYPE_WIRED）、不知道（0xFF）、读不到时 0
        public static int BatteryStep(int user)
        {
            if (getBattery == null) return 0;
            try
            {
                BatteryInfo b;
                if (getBattery((uint)user, 0, out b) != 0) return 0;
                if (b.Type != 2 && b.Type != 3) return 0;          // 2 = 干电池，3 = 镍氢充电电池；0 = 没接，1 = 有线，0xFF = 不知道
                return Math.Min(3, (int)b.Level) + 1;
            }
            catch { return 0; }
        }

        // XInput 的按键位 → PadButton（按位置和用途对上：A = Cross、B = Circle、X = Square、Y = Triangle、视图键 = Create……）
        public static PadState ToState(State x)
        {
            var s = new PadState();
            PadButton v = PadButton.None;
            ushort b = x.Buttons;
            if ((b & 0x0001) != 0) v |= PadButton.Up;
            if ((b & 0x0002) != 0) v |= PadButton.Down;
            if ((b & 0x0004) != 0) v |= PadButton.Left;
            if ((b & 0x0008) != 0) v |= PadButton.Right;
            if ((b & 0x0010) != 0) v |= PadButton.Options;      // 菜单键（Start）
            if ((b & 0x0020) != 0) v |= PadButton.Create;       // 视图键（Back）
            if ((b & 0x0040) != 0) v |= PadButton.L3;
            if ((b & 0x0080) != 0) v |= PadButton.R3;
            if ((b & 0x0100) != 0) v |= PadButton.L1;
            if ((b & 0x0200) != 0) v |= PadButton.R1;
            if ((b & 0x0400) != 0) v |= PadButton.PS;           // Xbox 键（只有 XInputGetStateEx 报）
            if ((b & 0x1000) != 0) v |= PadButton.Cross;
            if ((b & 0x2000) != 0) v |= PadButton.Circle;
            if ((b & 0x4000) != 0) v |= PadButton.Square;
            if ((b & 0x8000) != 0) v |= PadButton.Triangle;
            s.L2 = x.LT / 255f;
            s.R2 = x.RT / 255f;
            if (x.LT > 30) v |= PadButton.L2;
            if (x.RT > 30) v |= PadButton.R2;
            // XInput 的 Y 轴向上为正，PadState 向下为正
            s.LX = Axis(x.LX); s.LY = -Axis(x.LY);
            s.RX = Axis(x.RX); s.RY = -Axis(x.RY);
            // 左摇杆当第二个方向键用，阈值和 DualSense 一样离中心很远
            if (s.LX < -0.62f) v |= PadButton.StickLeft; else if (s.LX > 0.62f) v |= PadButton.StickRight;
            if (s.LY < -0.62f) v |= PadButton.StickUp; else if (s.LY > 0.62f) v |= PadButton.StickDown;
            s.Buttons = v;
            return s;
        }

        static float Axis(short v) { return v < 0 ? v / 32768f : v / 32767f; }
    }

    // 收 WM_INPUT，按设备分开记着各自按下的键，变化时告诉外面：哪种手柄、哪个键、按下还是松开。XInput 手柄在 PollXInput 里问。
    class PadReader
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint n, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr h, uint cmd, IntPtr data, ref uint size, uint header);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetRawInputDeviceInfo(IntPtr dev, uint cmd, StringBuilder data, ref uint size);
        [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW")]
        static extern uint GetRawInputDeviceInfoRaw(IntPtr dev, uint cmd, IntPtr data, ref uint size);

        class Device
        {
            public string Path = "";
            public PadFamily Family;         // null = 不认得的手柄，不理它
            public int Vendor = -1, Product = -1;
            public bool Seen;                // 手柄此刻在：发过数据，而且不是接收器在手柄关着时发的空报文
            public bool Motion;              // 发过带体感的数据（没有陀螺仪的手柄从来不发，它停着不动时也不算关掉了）
            public bool XInputHid;          // Xbox 手柄在 Raw Input 里的那个接口：不用它（走 XInput），也不算"不支持的手柄"
            public bool Mirror;              // XInput 里看起来是软件模拟出来的手柄（Steam 等）
            public bool MirrorLogged;
            public bool Bluetooth;           // DualSense 是蓝牙直连的（写灯条时用 0x31 号报文）
            public int OutSeq;               // 蓝牙报文的序号
            public long LightDue = -1;       // 什么时候（再）设一次灯条颜色；-1 = 不用
            public int LightTries;
            public long ActiveAt = -100000;  // 最近一次真被按了、推了的时刻
            public int XBattery;             // XInput 手柄的电量档（见 XInput.BatteryStep）
            public long BatteryDue;          // 什么时候再问一次电量（电量变得慢，几秒问一次就够）
            public PadButton Last;
            public PadState State;
        }

        readonly Dictionary<IntPtr, Device> devices = new Dictionary<IntPtr, Device>();
        IntPtr buffer = Marshal.AllocHGlobal(1024);
        int bufferSize = 1024;
        byte[] report = new byte[128];

        public Action<PadFamily, PadButton, bool> Button;      // 正在操控的那只手柄：哪种、哪个键、按下（true）还是松开
        public Action<PadFamily, PadState> Changed;            // 正在操控的那只手柄的样子变了（包括第一次收到它的数据）
        Device live;                                           // 正在操控的那只（见 FeedState）
        public Action DevicesChanged;                          // 拔掉（或在接收器那头关掉）了一只手柄
        public Action<string> Log;

        public bool Register(IntPtr hwnd)
        {
            // 用途页 1（通用桌面设备）里的 5（游戏手柄）和 4（摇杆）；
            // 0x100 = RIDEV_INPUTSINK（不在前台也送来），0x2000 = RIDEV_DEVNOTIFY（插上、拔掉时说一声）
            var reg = new[]
            {
                new RAWINPUTDEVICE { UsagePage = 1, Usage = 5, Flags = 0x2100, Target = hwnd },
                new RAWINPUTDEVICE { UsagePage = 1, Usage = 4, Flags = 0x2100, Target = hwnd }
            };
            return RegisterRawInputDevices(reg, 2, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
        }

        // 现在接着的、认得的手柄（给设置界面看）。只有在发数据的才算：无线接收器插着但手柄没开时不算。
        public List<string> ConnectedNames()
        {
            var names = new List<string>();
            foreach (Device d in devices.Values)
                if (d.Family != null && d.Seen && !names.Contains(d.Family.Name)) names.Add(d.Family.Name);
            return names;
        }

        // 接着、但还不认得的手柄，写成"厂商号:产品号"（以后要支持它时用得上）
        public List<string> UnsupportedIds()
        {
            var ids = new List<string>();
            foreach (Device d in devices.Values)
            {
                if (d.Family != null || d.Vendor < 0 || d.XInputHid) continue;
                string id = string.Format("{0:X4}:{1:X4}", d.Vendor, d.Product);
                if (!ids.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        Device Lookup(IntPtr handle)
        {
            Device d;
            if (devices.TryGetValue(handle, out d)) return d;
            d = new Device();
            try
            {
                uint n = 0;
                GetRawInputDeviceInfo(handle, 0x20000007, null, ref n);                 // RIDI_DEVICENAME
                var sb = new StringBuilder((int)n + 1);
                GetRawInputDeviceInfo(handle, 0x20000007, sb, ref n);
                d.Path = sb.ToString();
                uint size = 32;                                                          // RID_DEVICE_INFO
                IntPtr p = Marshal.AllocHGlobal(32);
                try
                {
                    Marshal.WriteInt32(p, 0, 32);
                    if (GetRawInputDeviceInfoRaw(handle, 0x2000000b, p, ref size) != unchecked((uint)-1) && Marshal.ReadInt32(p, 4) == 2)
                    {
                        int vendor = Marshal.ReadInt32(p, 8), product = Marshal.ReadInt32(p, 12);
                        d.Vendor = vendor & 0xFFFF;
                        d.Product = product & 0xFFFF;
                        d.Family = PadFamilies.Find(vendor, product);
                        d.XInputHid = d.Family == null && d.Path.IndexOf("IG_", StringComparison.OrdinalIgnoreCase) >= 0;      // XInput 手柄的路径里带 IG_
                        if (Log != null)
                            Log(string.Format("gamepad {0:X4}:{1:X4} {2}", vendor, product,
                                d.Family != null ? d.Family.Name : d.XInputHid ? "(an XInput controller: read through XInput)" : "(not supported, ignored)"));
                    }
                }
                finally { Marshal.FreeHGlobal(p); }
            }
            catch (Exception ex) { if (Log != null) Log("gamepad lookup failed: " + ex.Message); }
            devices[handle] = d;
            return d;
        }

        // WM_INPUT_DEVICE_CHANGE：wParam 1 = 插上，2 = 拔掉
        public void OnDeviceChange(IntPtr wParam, IntPtr handle)
        {
            if (wParam.ToInt64() == 2)
            {
                Device d;
                if (!devices.TryGetValue(handle, out d)) return;
                if (d.Family != null && Log != null) Log("gamepad removed: " + d.Family.Name);
                Release(d);
                devices.Remove(handle);
                if (live == d) live = null;
                if (DevicesChanged != null) DevicesChanged();
            }
            else Lookup(handle);
        }

        // 手柄拔掉时还按着的键，当作松开了报出去，免得有键一直"按着"
        void Release(Device d)
        {
            PadButton was = d.Last;
            d.Last = PadButton.None;
            if (was == PadButton.None || Button == null || d.Family == null) return;
            for (uint bit = 1; bit != 0 && bit <= (uint)PadButton.StickLeft; bit <<= 1)
                if (((uint)was & bit) != 0) Button(d.Family, (PadButton)bit, false);
        }

        // WM_INPUT
        public void OnInput(IntPtr lParam)
        {
            uint size = 0, header = (uint)(IntPtr.Size == 8 ? 24 : 16);
            GetRawInputData(lParam, 0x10000003, IntPtr.Zero, ref size, header);
            if (size == 0) return;
            if (size > bufferSize)
            {
                Marshal.FreeHGlobal(buffer);
                bufferSize = (int)size * 2;
                buffer = Marshal.AllocHGlobal(bufferSize);
            }
            if (GetRawInputData(lParam, 0x10000003, buffer, ref size, header) != size) return;
            if (Marshal.ReadInt32(buffer, 0) != 2) return;                               // RIM_TYPEHID
            Device d = Lookup(Marshal.ReadIntPtr(buffer, 8));
            if (d.Family == null) return;
            int each = Marshal.ReadInt32(buffer, (int)header), count = Marshal.ReadInt32(buffer, (int)header + 4);
            if (each <= 0 || count <= 0 || header + 8 + (long)each * count > size) return;
            if (report.Length < each) report = new byte[each];
            for (int i = 0; i < count; i++)
            {
                Marshal.Copy(IntPtr.Add(buffer, (int)header + 8 + i * each), report, 0, each);
                Feed(d, report, each);
            }
        }

        static bool Active(PadState s)
        {
            return s.Buttons != PadButton.None || s.L2 > 0.05f || s.R2 > 0.05f || s.Touch1 || s.Touch2
                || Math.Abs(s.LX) > 0.3f || Math.Abs(s.LY) > 0.3f || Math.Abs(s.RX) > 0.3f || Math.Abs(s.RY) > 0.3f;
        }

        public int SimXboxBattery;      // 仅测试用：编出来的 Xbox 手柄报的电量档

        // 仅测试用：编出来的报文（DualSense 的格式）从这里进，走的是和真手柄一样的解析。
        // familyId 是 "xbox" 时，解析出来的样子当作一只 XInput 手柄送进去（和轮询到的走同一条路）
        public void FeedSimulated(string familyId, byte[] r, int len)
        {
            PadFamily f = PadFamilies.ById(familyId);
            if (f == null) return;
            IntPtr key = new IntPtr(f.ViaXInput ? -2 : -1);
            Device d;
            if (!devices.TryGetValue(key, out d))
            {
                d = new Device { Path = "(simulated)", Family = f };
                devices[key] = d;
            }
            if (!f.ViaXInput) { Feed(d, r, len); return; }
            PadState s;
            if (!DualSenseReport.Parse(r, len, out s)) return;
            s.Battery = s.Charging = 0;                  // Xbox 手柄没有百分比电量，只有四档
            s.BatteryStep = SimXboxBattery;
            FeedState(d, s, "simulated");
        }

        void Feed(Device d, byte[] r, int len)
        {
            PadState state;
            if (!d.Family.Parse(r, len, out state)) return;
            // 无线接收器后面的手柄关掉了（或者还没开）：接收器还在发报文，但体感全是 0、什么都没按
            int motion = DualSenseReport.Motion(r, len);
            if (motion > 0) d.Motion = true;
            d.Bluetooth = DualSenseReport.Layout(r, len) != "usb";
            bool empty = motion == 0 && state.Buttons == PadButton.None && state.L2 == 0 && state.R2 == 0;
            if (empty && (!d.Seen || d.Motion))
            {
                if (!d.Seen) return;
                if (Log != null) Log("gamepad off: " + d.Family.Name + " (the receiver is still plugged in)");
                d.Seen = false;
                d.LightDue = -1;
                Release(d);
                if (live == d) live = null;
                if (DevicesChanged != null) DevicesChanged();
                return;
            }
            FeedState(d, state, "report 0x" + r[0].ToString("X2") + ", " + len + " bytes");
        }

        // ---- XInput：接着的位置每次都问；空着的位置隔 1.5 秒才问一次（问一个没接手柄的位置要花不少时间）
        readonly Device[] xpads = new Device[4];
        readonly long[] xNextProbe = new long[4];
        long xLastPoll = -100000;
        bool xLoadLogged;

        // 每 15 毫秒左右一次（后台线程的定时器）：问 XInput 手柄，到时候了就设灯条
        public void Tick(long now)
        {
            clock = now;
            PollXInput(now);
            if (lightColor < 0) return;
            foreach (Device d in devices.Values)
                if (d.LightDue >= 0 && now >= d.LightDue)
                {
                    d.LightDue = --d.LightTries > 0 ? now + 1200 : -1;
                    SendLight(d, lightColor);
                }
        }

        // ---- DualSense 的灯条。没选颜色（-1）时一个字节也不写，由接收器、系统或别的软件去管
        int lightColor = -1;
        long clock;

        // 灯条颜色 0xRRGGBB；-1 = 不管它。从有颜色改成不管时先设回白色（无线接收器连好时就是白的），之后不再写
        public void SetLight(int rgb)
        {
            int was = lightColor;
            lightColor = rgb;
            if (rgb < 0 && was < 0) return;
            foreach (Device d in devices.Values)
            {
                d.LightDue = -1;
                if (d.Seen && d.Family != null && !d.Family.ViaXInput) SendLight(d, rgb >= 0 ? rgb : 0xFFFFFF);
            }
        }

        void SendLight(Device d, int rgb)
        {
            if (!d.Path.StartsWith(@"\\?\")) return;                // 测试时编出来的手柄
            string path = d.Path, name = d.Family.Name;
            bool bluetooth = d.Bluetooth;
            int seq = d.OutSeq;
            d.OutSeq += 2;
            Action<string> log = Log;
            // 写的时候要等手柄回应：放到线程池里，不耽误菜单
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string error;
                try { error = DualSenseOut.Light(path, bluetooth, seq, rgb); }
                catch (Exception ex) { error = ex.Message; }
                if (error != null && log != null) log("light bar not set on " + name + ": " + error);
            });
        }

        void PollXInput(long now)
        {
            if (now - xLastPoll < 4) return;
            xLastPoll = now;
            if (!XInput.Load())
            {
                if (!xLoadLogged && Log != null) Log("xinput: not available, Xbox controllers can't be read");
                xLoadLogged = true;
                return;
            }
            if (!xLoadLogged && Log != null) Log("xinput: " + XInput.Library + (XInput.WithXboxButton ? ", Xbox button readable" : ", without the Xbox button"));
            xLoadLogged = true;
            PadFamily family = PadFamilies.ById("xbox");
            for (int i = 0; i < 4; i++)
            {
                Device d = xpads[i];
                if (d == null && now < xNextProbe[i]) continue;
                XInput.State x;
                if (XInput.Get(i, out x) != 0)
                {
                    if (d != null) RemoveXInput(i);
                    xNextProbe[i] = now + 1500;
                    continue;
                }
                if (d == null)
                {
                    d = new Device { Path = "xinput#" + (i + 1), Family = family };
                    int v, p;
                    if (XInput.Ids(i, out v, out p)) { d.Vendor = v; d.Product = p; }
                    // Steam（28DE）、DS4Windows 之类模拟的 Xbox 360 手柄（045E:028E），往往是把 DualSense 又报了一遍
                    d.Mirror = d.Vendor == 0x28DE || (d.Vendor == 0x045E && d.Product == 0x028E);
                    xpads[i] = d;
                    devices[new IntPtr(-100 - i)] = d;
                    if (Log != null) Log(string.Format("gamepad XInput #{0}{1}", i + 1, d.Vendor >= 0 ? string.Format(" {0:X4}:{1:X4}", d.Vendor, d.Product) : ""));
                }
                // 同时接着 DualSense 时，模拟出来的那只多半就是它的影子：不理，免得一按触发两次
                if (d.Mirror && DualSenseConnected())
                {
                    if (!d.MirrorLogged && Log != null) Log("gamepad XInput #" + (i + 1) + " looks emulated while a DualSense is connected: ignored");
                    d.MirrorLogged = true;
                    continue;
                }
                if (now >= d.BatteryDue)
                {
                    d.XBattery = XInput.BatteryStep(i);
                    d.BatteryDue = now + 5000;
                }
                PadState st = XInput.ToState(x);
                st.BatteryStep = d.XBattery;
                FeedState(d, st, "XInput #" + (i + 1));
            }
        }

        bool DualSenseConnected()
        {
            foreach (Device d in devices.Values) if (d.Family != null && !d.Family.ViaXInput && d.Seen) return true;
            return false;
        }

        void RemoveXInput(int i)
        {
            Device d = xpads[i];
            xpads[i] = null;
            devices.Remove(new IntPtr(-100 - i));
            if (d.Seen && Log != null) Log("gamepad removed: " + d.Family.Name + " (XInput #" + (i + 1) + ")");
            Release(d);
            if (live == d) live = null;
            if (d.Seen && DevicesChanged != null) DevicesChanged();
        }

        // 同时接着好几只时（两只 DualSense 也一样），只有一只能操控：先连上的那只。别的手柄按了也不理，直到那只
        // 关掉、拔掉，或者放着 HandOverMs 没动——这时别的手柄一按就接过来，接过来的这一下也算数。
        const int HandOverMs = 5000;

        void FeedState(Device d, PadState state, string source)
        {
            PadButton now = state.Buttons;
            bool active = Active(state);
            if (active) d.ActiveAt = clock;
            if (!d.Seen)
            {
                // 第一份数据里已经按着的键不算"刚按下"
                d.Seen = true;
                d.Last = now;
                d.State = state;
                if (Log != null) Log("gamepad is sending: " + d.Family.Name + ", " + source);
                // 选了灯条颜色：连上后设一次，过一会儿再设一次（无线接收器连好后会自己把灯条设成白色）
                if (lightColor >= 0 && !d.Family.ViaXInput) { d.LightDue = clock + 300; d.LightTries = 2; }
                if (live == null) live = d;
                if (Changed != null && live == d) Changed(d.Family, state);
                return;
            }
            if (!state.SameAs(d.State))
            {
                d.State = state;
                // 摇杆放着不动也会有一点点抖：只有真被按了、推了才算"一按"
                if (live != d && (live == null || (active && !Active(live.State) && clock - live.ActiveAt >= HandOverMs)))
                {
                    live = d;
                    if (Log != null) Log("gamepad in control: " + d.Family.Name + (d.Family.ViaXInput ? ", " + d.Path : ""));
                }
                if (Changed != null && live == d) Changed(d.Family, state);
            }
            if (now == d.Last) return;
            uint changed = (uint)(now ^ d.Last);
            d.Last = now;
            if (Button == null || live != d) return;      // 不是正在操控的那只：只记着它按着什么
            for (uint bit = 1; bit != 0 && bit <= (uint)PadButton.StickLeft; bit <<= 1)
                if ((changed & bit) != 0) Button(d.Family, (PadButton)bit, ((uint)now & bit) != 0);
        }
    }
}
