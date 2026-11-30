// Overlay.cs —— 用手柄保存以后：屏幕左边的"最近创建"卡片，自动播放刚存下的片段；选中视频按 ✕，放大成看片的大窗口。
// 样子和操作照的是 PS5（见 ui/overlay.html）。
//
// 做法：一个盖住整块屏幕的窗口，里面是浏览器组件，页面背景透明；窗口自己的底图是出现前截下的这块屏幕。
// 这时游戏是暂停的，画面本来就不动，所以看上去卡片就浮在游戏上，动画全交给页面（流畅，也方便放视频）。
// 和保存菜单一样标了"不参与截取"，不会被录进片段（截图里也没有它）。
//
// 一次"手柄保存"的过程：菜单（CaptureMenu.cs）和卡片轮流出现，游戏一直暂停、焦点一直在我们的窗口上，
// 直到全部收起（FinishCloseMenu）才恢复游戏、把焦点还回去。
//   - 在菜单里选了时长：菜单淡出，卡片出现；卡片上按 ○ 回到菜单。
//   - 快速保存（连按两下）：直接出卡片；按 ○ 回游戏。
// 手柄的按键这时都交给页面（PostPad），页面自己判断方向、连发、摇杆拖动进度；只有打开菜单的那个键在这里处理：收起一切。

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ReplayClipper
{
    static partial class Program
    {
        class OverlayWindow : Form
        {
            readonly WebView2 web = new WebView2();
            public bool Ready, Failed;                                 // 页面载入好了；浏览器组件起不来
            public Action WhenReady;                                   // 第一次要用时还没准备好：好了再叫
            public Action<Dictionary<string, object>> Received;        // 页面发来的话
            public Action Deactivated;
            ScreenShot frame;                                          // 底图：出现前截下的那块屏幕

            public OverlayWindow()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                AutoScaleMode = AutoScaleMode.None;
                BackColor = Color.Black;
                web.Dock = DockStyle.Fill;
                web.DefaultBackgroundColor = Color.Transparent;      // 页面没画的地方透出底图
                Controls.Add(web);
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x00000080 | 0x00000008;            // 不进任务栏和 Alt+Tab；保持在最上面
                    return cp;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                MenuNative.ExcludeFromCapture(Handle);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                if (frame == null) { e.Graphics.Clear(Color.Black); return; }
                // 截图和屏幕同一种格式，直接整块拷上去（4K 上几毫秒；用 GDI+ 画要一百多毫秒，那段时间菜单的淡出也会停住）
                IntPtr dc = e.Graphics.GetHdc();
                try { MenuNative.BitBlt(dc, 0, 0, frame.Size.Width, frame.Size.Height, frame.Dc, 0, 0, 0x00CC0020); }
                finally { e.Graphics.ReleaseHdc(dc); }
            }

            protected override void OnDeactivate(EventArgs e)
            {
                base.OnDeactivate(e);
                if (Visible && Deactivated != null) Deactivated();
            }

            // 建好浏览器组件、载入页面（窗口先不显示）
            public async void Start(string url)
            {
                try
                {
                    IntPtr form = Handle, child = web.Handle;      // 先把窗口建出来（不显示）
                    CoreWebView2Environment env = await CreateWebViewEnvironment();
                    await web.EnsureCoreWebView2Async(env);
                    CoreWebView2Settings st = web.CoreWebView2.Settings;
                    st.AreDefaultContextMenusEnabled = false;
                    st.IsStatusBarEnabled = false;
                    st.IsZoomControlEnabled = false;
                    st.AreBrowserAcceleratorKeysEnabled = false;
                    st.AreDevToolsEnabled = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("REPLAYCLIP_DEBUG_PORT"));
                    st.IsPasswordAutosaveEnabled = false;
                    st.IsGeneralAutofillEnabled = false;
                    st.IsSwipeNavigationEnabled = false;
                    web.CoreWebView2.NewWindowRequested += delegate(object s, CoreWebView2NewWindowRequestedEventArgs a) { a.Handled = true; };
                    web.CoreWebView2.WebMessageReceived += OnMessage;
                    web.CoreWebView2.ProcessFailed += delegate(object s, CoreWebView2ProcessFailedEventArgs a)
                    {
                        Log("overlay: browser process failed (" + a.ProcessFailedKind + "), reloading");
                        Ready = false;
                        try { web.CoreWebView2.Reload(); } catch { }
                    };
                    web.CoreWebView2.Navigate(url);
                }
                catch (Exception ex)
                {
                    Failed = true;
                    Log("overlay: could not start: " + ex.Message);
                    Action w = WhenReady;      // 正等着它的（比如菜单里已经选了时长）改走老路
                    WhenReady = null;
                    if (w != null) w();
                }
            }

            void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs a)
            {
                Dictionary<string, object> d;
                try { d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(a.WebMessageAsJson); }
                catch { return; }
                if (d == null) return;
                if (BodyStr(d, "a") == "ready")
                {
                    Ready = true;
                    Action w = WhenReady;
                    WhenReady = null;
                    if (w != null) w();
                    return;
                }
                if (Received != null) Received(d);
            }

            public void Post(object message)
            {
                try { if (web.CoreWebView2 != null) web.CoreWebView2.PostWebMessageAsJson(new JavaScriptSerializer().Serialize(message)); }
                catch (Exception ex) { Log("overlay: post failed: " + ex.Message); }
            }

            // 盖到这块屏幕上，底图换成刚截下的画面（先画好底图再显示，出现的那一刻和屏幕上一模一样）
            public void Present(Rectangle area, ScreenShot shot)
            {
                if (frame != null) frame.Dispose();
                frame = shot;
                Bounds = area;
                if (!Visible) Show();
                Invalidate();
                Update();
                MenuNative.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);      // 最上面；不移动、不改大小、不激活
            }

            public void FocusPage()
            {
                try { web.Focus(); } catch { }
            }

            public void Conceal()
            {
                Hide();
                if (frame != null) { frame.Dispose(); frame = null; }
            }
        }

        static OverlayWindow Ovl;
        static bool OvlActive;            // 卡片或大窗口在屏幕上
        static bool OvlFromMenu;          // 从菜单里选了时长来的（○ 回菜单），还是快速保存（○ 回游戏）
        static long OvlHideBy = -1;       // 页面收起的动画最晚到这时候，然后把窗口拿掉
        static bool CapShowLibraryAfter;  // 全部收起后不把焦点还给游戏，而是打开主窗口的片段列表（"前往媒体相册"）
        static int MenuDismissGen;

        // 卡片要用的东西提前准备：第一次按下打开菜单的键时就开始建（建一次要一秒多，之后一直留着）
        static void EnsureOverlay()
        {
            if (Ovl != null) return;
            try
            {
                Ovl = new OverlayWindow();
                Ovl.Received = OnOverlayMessage;
                Ovl.Deactivated = delegate { BgPost(OnOverlayDeactivated); };
                Ovl.Start("http://127.0.0.1:" + Port + "/overlay?k=" + Token);
            }
            catch (Exception ex)
            {
                Log("overlay: " + ex.Message);
                Ovl = null;
            }
        }

        static bool OverlayUsable { get { return Ovl != null && !Ovl.Failed; } }

        static ScreenShot CaptureArea(Rectangle area)
        {
            return ScreenShot.Take(area);
        }

        // 一块屏幕的截图，存成和屏幕同一种格式的位图（画回窗口时整块拷贝，不用转换）
        sealed class ScreenShot : IDisposable
        {
            public IntPtr Dc, Bmp, Old;
            public Size Size;

            public static ScreenShot Take(Rectangle area)
            {
                var s = new ScreenShot { Size = area.Size };
                IntPtr screen = MenuNative.GetDC(IntPtr.Zero);
                try
                {
                    s.Dc = MenuNative.CreateCompatibleDC(screen);
                    s.Bmp = MenuNative.CreateCompatibleBitmap(screen, area.Width, area.Height);
                    s.Old = MenuNative.SelectObject(s.Dc, s.Bmp);
                    if (!MenuNative.BitBlt(s.Dc, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020)) Log("overlay: screenshot failed");
                }
                finally { MenuNative.ReleaseDC(IntPtr.Zero, screen); }
                return s;
            }

            public void Dispose()
            {
                if (Dc == IntPtr.Zero) return;
                MenuNative.SelectObject(Dc, Old);
                MenuNative.DeleteObject(Bmp);
                MenuNative.DeleteDC(Dc);
                Dc = IntPtr.Zero;
            }
        }

        // 卡片出现在哪块屏幕上：正在录制的那块（菜单也在那里）
        static Rectangle OverlayArea()
        {
            MenuNative.RECT d;
            if (RecordedDisplay(out d)) return Rectangle.FromLTRB(d.Left, d.Top, d.Right, d.Bottom);
            return Screen.FromHandle(CapPrevWindow).Bounds;
        }

        // 保存已经开始了：出卡片。fromMenu：在菜单里选的时长（菜单正开着）；否则是快速保存。
        // browse：在菜单左边的封面上按了 ✕，没有存东西，只是去看最近的片段
        static void ShowRecentPanel(bool fromMenu, bool browse = false)
        {
            EnsureOverlay();
            if (!OverlayUsable)
            {
                // 浏览器组件用不了：照旧，收起菜单，保存的结果在屏幕角上提示
                if (CapMenu.IsOpen) CloseCaptureMenu("save chosen", true);
                return;
            }
            if (!Ovl.Ready)
            {
                // 第一次用，页面还在载入（一秒多）：好了再出来
                Ovl.WhenReady = delegate { BgPost(delegate { if (!browse || CapMenu.IsOpen) ShowRecentPanel(fromMenu && CapMenu.IsOpen, browse); }); };
                return;
            }
            if (OvlActive) return;
            if (CapClosePending) FinishCloseMenu();
            var sw = Stopwatch.StartNew();
            OvlFromMenu = fromMenu;
            string how, paused = "", stepMs = "";
            if (CapMenu.IsOpen)
            {
                // 从菜单过来：游戏已经暂停、焦点在菜单上。菜单淡出（这一次的过程还没完，游戏继续暂停），卡片在它下面出来
                Rectangle area = OverlayArea();
                ScreenShot shot = CaptureArea(area);      // 菜单不参与截取，截到的就是暂停着的游戏
                stepMs += " capture " + sw.ElapsedMilliseconds;
                CapMenu.MarkClosed();
                // 先让卡片的窗口盖住整块屏幕，再撤菜单身后那一层：中间不能有空档，不然任务栏会露出来闪一下
                Ovl.Present(area, shot);
                stepMs += ", window " + sw.ElapsedMilliseconds;
                MenuNative.SetWindowPos(CapMenu.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013);      // 菜单留在上面淡出
                CapMenu.HideBackdrop();
                CapMenu.Blank();
                int gen = ++MenuDismissGen;
                var later = new System.Windows.Forms.Timer { Interval = 200 };
                later.Tick += delegate { later.Stop(); later.Dispose(); if (gen == MenuDismissGen && !CapMenu.IsOpen) CapMenu.Dismiss(); };
                later.Start();
                how = MenuNative.TakeFocus(Ovl.Handle, CapFocus.Handle);
                stepMs += ", focus " + sw.ElapsedMilliseconds;
            }
            else
            {
                // 快速保存：和打开菜单时一样，先拿焦点（游戏还活着），再暂停游戏
                CapPrevWindow = MenuNative.GetForegroundWindow();
                MenuNative.RECT display;
                bool haveDisplay = RecordedDisplay(out display);
                IntPtr game = IntPtr.Zero;
                uint pid = 0;
                if (SettingPadPause && !GamePause.Paused)
                {
                    game = !string.IsNullOrEmpty(PadTestGame) ? MenuNative.FindWindowOfProcess(PadTestGame) : MenuNative.FindFullScreenApp(CapPrevWindow, haveDisplay, display);
                    if (game != IntPtr.Zero) MenuNative.GetWindowThreadProcessId(game, out pid);
                }
                MenuNative.RECT clip;
                if (MenuNative.GetClipCursor(out clip) && clip.Right - clip.Left < MenuNative.GetSystemMetrics(78)) MenuNative.ClipCursor(IntPtr.Zero);
                Rectangle area = OverlayArea();
                ScreenShot shot = CaptureArea(area);
                stepMs += " capture " + sw.ElapsedMilliseconds;
                Ovl.Present(area, shot);
                stepMs += ", window " + sw.ElapsedMilliseconds;
                how = MenuNative.TakeFocus(Ovl.Handle, CapFocus.Handle);
                stepMs += ", focus " + sw.ElapsedMilliseconds;
                if (game != IntPtr.Zero)
                {
                    string why = GamePause.Pause(pid);
                    paused = why == null ? "; paused " + MenuNative.Describe(game) : "; could NOT pause " + MenuNative.Describe(game) + ": " + why;
                }
                CapOpenedAt = CapLastKeep = PadClock.ElapsedMilliseconds;
            }
            if (how != null) Ovl.Activate();
            Ovl.FocusPage();
            OvlActive = true;
            OvlHideBy = -1;
            var show = new Dictionary<string, object>();
            show["t"] = "show";
            show["from"] = fromMenu ? "menu" : "quick";
            show["b"] = (uint)PadHeld;            // 正按着的键（比如选时长的 ✕）不算新按下
            show["pad"] = PadLastFamily != null ? PadLastFamily.Id : "dualsense";      // 卡片上 L1/R1 还是 LB/RB
            show["save"] = browse && !PadSaveRunning ? null : PadSaveJson();      // 只是来看的：从最新的那个开始
            Ovl.Post(show);
            Log("pad: recent captures shown in " + sw.ElapsedMilliseconds + " ms (" + (browse ? "from the cover in the menu" : fromMenu ? "from the menu" : "quick save")
                + (stepMs.Length > 0 ? ";" + stepMs : "") + "); focus: " + (how ?? "NOT obtained") + paused);
        }

        // 卡片上按 ○（从菜单来的）：回到菜单
        static void OverlayBackToMenu()
        {
            OvlActive = false;
            OvlHideBy = PadClock.ElapsedMilliseconds + 400;
            Ovl.Post(new Dictionary<string, object> { { "t", "hide" } });
            ++MenuDismissGen;
            MenuNative.RECT display;
            IntPtr monitor = RecordedDisplay(out display)
                ? MenuNative.MonitorFromPoint(new MenuNative.POINT { X = (display.Left + display.Right) / 2, Y = (display.Top + display.Bottom) / 2 }, 2)
                : MenuNative.MonitorFromWindow(CapPrevWindow, 1);
            RefreshLatestCover();      // 可能刚存了、删了片段
            SetMenuCover();
            CapMenu.Open(monitor, true);
            string how = MenuNative.TakeFocus(CapMenu.Handle, CapFocus.Handle);
            if (how != null) CapMenu.Activate();
            Log("pad: back to the menu");
        }

        // ---- 菜单左边的"最近创建"：最新那个片段的封面，和主窗口片段列表里的是同一张（片段正中那一帧）
        static string LatestKey;          // 封面是哪个文件的（正在取的也算）
        static Bitmap LatestCover;
        static bool LatestExists;

        static void RefreshLatestCover()
        {
            FileInfo newest = null;
            try
            {
                var di = new DirectoryInfo(Folder);
                if (di.Exists)
                    foreach (FileInfo fi in di.GetFiles().Where(f => IsVideo(f.Name)).OrderByDescending(f => f.LastWriteTimeUtc))
                        if (fi.Length > 0 && !IsBeingWritten(fi)) { newest = fi; break; }
            }
            catch (Exception ex) { Log("pad: cover: " + ex.Message); }
            if (newest == null)
            {
                LatestExists = false;
                LatestKey = null;
                SetMenuCover();
                return;
            }
            LatestExists = true;
            string key = FileKey(newest), full = newest.FullName;
            if (key == LatestKey) return;
            LatestKey = key;
            Task.Run(async delegate
            {
                Bitmap bmp = null;
                double seconds = -1;
                try
                {
                    ProbeInfo p = await ProbeNow(full);
                    if (p != null && p.Ok && p.Duration > 0) seconds = p.Duration;
                    byte[] jpg = Ffmpeg == null ? null : await ThumbJpeg(full, seconds > 0 ? Math.Round(seconds / 2, 1) : 0, 288, false);
                    if (jpg != null && jpg.Length > 0)
                        using (var ms = new MemoryStream(jpg))
                        using (Image img = Image.FromStream(ms)) bmp = new Bitmap(img);
                }
                catch (Exception ex) { Log("pad: cover: " + ex.Message); }
                BgPost(delegate
                {
                    if (LatestKey != key) { if (bmp != null) bmp.Dispose(); return; }
                    if (bmp == null) { LatestKey = null; return; }      // 下次再试
                    Bitmap old = LatestCover;
                    LatestCover = bmp;
                    SetMenuCover();
                    if (old != null) old.Dispose();
                });
            });
        }

        // 菜单要画的封面换成现在的（菜单开着的话重画）
        static void SetMenuCover()
        {
            if (CapMenu == null) return;
            bool layout = CapMenu.HasCover != LatestExists;
            CapMenu.HasCover = LatestExists;
            CapMenu.Cover = LatestExists ? LatestCover : null;
            if (CapMenu.IsOpen && (layout || LatestExists)) CapMenu.Redraw();
        }

        // 收起一切、回到游戏（卡片上按 ○、按打开菜单的键、焦点跑到了别的程序）。和菜单一样，等手上的键松开再恢复游戏
        static void EndPadSession(string reason, bool handBack)
        {
            if (CapClosePending) return;
            CapClosePending = true;
            CapCloseSince = PadClock.ElapsedMilliseconds;
            CapCloseHandBack = handBack;
            CapCloseReason = reason;
            if (OvlActive)
            {
                OvlActive = false;
                OvlHideBy = PadClock.ElapsedMilliseconds + 400;
                Ovl.Post(new Dictionary<string, object> { { "t", "hide" } });
            }
            if (CapMenu.IsOpen) CapMenu.Blank();
            if (!handBack) FinishCloseMenu();
        }

        static void OnOverlayMessage(Dictionary<string, object> d)
        {
            switch (BodyStr(d, "a"))
            {
                case "back":
                    if (!OvlActive || CapClosePending) return;
                    if (OvlFromMenu) OverlayBackToMenu();
                    else EndPadSession("closed with Circle / Esc", true);
                    break;
                case "gallery":
                    // "前往媒体相册"：收起一切，游戏恢复，然后打开程序的主窗口（片段列表）
                    if (!OvlActive || CapClosePending) return;
                    CapShowLibraryAfter = true;
                    EndPadSession("go to the media gallery", true);
                    break;
                case "hidden":
                    // 页面收起的动画放完了
                    if (!OvlActive && Ovl.Visible) Ovl.Conceal();
                    break;
            }
        }

        static void OnOverlayDeactivated()
        {
            if (!OvlActive || CapClosePending) return;
            uint pid;
            MenuNative.GetWindowThreadProcessId(MenuNative.GetForegroundWindow(), out pid);
            if (pid == (uint)Process.GetCurrentProcess().Id) return;      // 换到了我们自己的菜单
            EndPadSession("the focus went to " + MenuNative.Describe(MenuNative.GetForegroundWindow()), false);
        }

        // OnPadTick 里：页面没说收好了，到时候也把窗口拿掉；手柄的最新状态补发一次
        static void OverlayTick(long t)
        {
            if (Ovl == null) return;
            if (!OvlActive && OvlHideBy >= 0 && t >= OvlHideBy)
            {
                OvlHideBy = -1;
                if (Ovl.Visible) Ovl.Conceal();
            }
            if (OvlActive) FlushPad(t);
        }

        // ---- 手柄 → 页面：按着哪些键、左摇杆在哪（最多每 8 毫秒一次）
        static PadState OvlPad;
        static bool OvlPadDirty;
        static long OvlPadSentAt = -100000;

        static void ForwardPad(PadState s)
        {
            OvlPad = s;
            OvlPadDirty = true;
            FlushPad(PadClock.ElapsedMilliseconds);
        }

        static void FlushPad(long t)
        {
            if (!OvlPadDirty || t - OvlPadSentAt < 8) return;
            OvlPadDirty = false;
            OvlPadSentAt = t;
            var m = new Dictionary<string, object>();
            m["t"] = "pad";
            m["b"] = (uint)OvlPad.Buttons;
            m["lx"] = Math.Round(OvlPad.LX, 3);
            m["ly"] = Math.Round(OvlPad.LY, 3);
            Ovl.Post(m);
        }

        // ---- 手柄的保存：结果交给卡片（卡片不在时在屏幕角上提示）
        static string PadSaveLabel, PadSaveError;
        static string PadSaveName;
        static bool PadSaveRunning;
        static double PadSaveProgress = -1;
        static int PadSavesRunning;                  // 正在从定格里存的
        static readonly List<RecSnapshot> PadSnapsToRelease = new List<RecSnapshot>();      // 过程结束时还有保存在用：等存完再还

        static Dictionary<string, object> PadSaveJson()
        {
            var d = new Dictionary<string, object>();
            d["label"] = PadSaveLabel;
            d["running"] = PadSaveRunning;
            d["progress"] = PadSaveProgress;
            d["name"] = PadSaveName;
            d["error"] = PadSaveError;
            return d;
        }

        static void PostSave()
        {
            if (OvlActive) Ovl.Post(new Dictionary<string, object> { { "t", "save" }, { "save", PadSaveJson() } });
        }

        static void PadSaveRequested(int seconds)
        {
            int shown = seconds <= 0 ? ReplaySeconds() : Math.Min(seconds, ReplaySeconds());
            PadSaveLabel = seconds <= 0 ? Tr("正在保存完整视频…", "Saving the full video…") : Tr("正在保存最近 " + SpanText(shown) + "…", "Saving the last " + SpanText(shown) + "…");
            PadSaveRunning = true;
            PadSaveName = null;
            PadSaveError = null;
            PadSaveProgress = -1;
            PostSave();
        }

        // 在后台线程上开始保存；snap 不为 null 时从这次的定格里存，定格留着（这次过程里可能还要再存一次，过程结束时还）
        static void RunPadSave(int seconds, RecSnapshot snap)
        {
            PadSaveRequested(seconds);
            if (snap != null) PadSavesRunning++;
            Task.Run(async delegate
            {
                Dictionary<string, object> r = null;
                string error = null;
                try
                {
                    r = await SaveRecent(seconds, "pad", delegate(double p) { BgPost(delegate { PadSaveProgress = p; PostSave(); }); }, snap, snap != null);
                }
                catch (Exception ex)
                {
                    if (!(ex is ApiError)) Log("save (pad): " + ex);
                    error = ex.Message;
                }
                BgPost(delegate
                {
                    if (snap != null && --PadSavesRunning == 0 && PadSnapsToRelease.Count > 0)
                    {
                        var old = new List<RecSnapshot>(PadSnapsToRelease);
                        PadSnapsToRelease.Clear();
                        Task.Run(() => { foreach (RecSnapshot s in old) { try { EnsureEngine().ReleaseSnapshot(s); } catch { } } });
                    }
                    PadSaveRunning = false;
                    PadSaveError = error;
                    PadSaveName = r != null ? r["name"] as string : null;
                    if (error == null) RefreshLatestCover();      // 菜单上的封面换成刚存下的（回到菜单时就是它）
                    if (OvlActive) PostSave();
                    else if (error != null) { ShowToast(Tr("保存失败", "Couldn't save"), error, 4000); MessageBeep(0x10); }
                    else
                    {
                        int got = (int)Math.Round(ToD(r["duration"]));
                        ShowToast(Tr("已保存最近 " + SpanText(got), "Saved the last " + SpanText(got)), null, 2500);
                        MessageBeep(0x40);
                    }
                    // 过程已经结束、定格没人要了
                    if (snap != null && CapSnap == snap && !CapMenu.IsOpen && !OvlActive && !CapClosePending) DropSnapshot();
                });
            });
        }

        // ---- 收藏（卡片和大窗口上的心形）：记在 data\favorites.json，片段的文件名
        static HashSet<string> Favorites;
        static readonly object FavLock = new object();

        static HashSet<string> LoadFavorites()
        {
            if (Favorites != null) return Favorites;
            Favorites = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                string path = Path.Combine(DataDir, "favorites.json");
                if (File.Exists(path))
                {
                    object[] list = new JavaScriptSerializer().Deserialize<object[]>(File.ReadAllText(path));
                    if (list != null) foreach (object o in list) if (o is string) Favorites.Add((string)o);
                }
            }
            catch (Exception ex) { Log("favorites: " + ex.Message); }
            return Favorites;
        }

        static bool IsFavorite(string name)
        {
            lock (FavLock) return LoadFavorites().Contains(name);
        }

        static void SetFavorite(string name, bool on)
        {
            lock (FavLock)
            {
                HashSet<string> set = LoadFavorites();
                if (on ? !set.Add(name) : !set.Remove(name)) return;
                try
                {
                    string path = Path.Combine(DataDir, "favorites.json");
                    File.WriteAllText(path, new JavaScriptSerializer().Serialize(set.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray()));
                }
                catch (Exception ex) { Log("favorites: " + ex.Message); }
            }
        }
    }
}
