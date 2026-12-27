using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Verspad")]
[assembly: System.Reflection.AssemblyProduct("Verspad")]
[assembly: System.Reflection.AssemblyCompany("Verscoder.uz")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RID { public ushort Page, Usage; public uint Flags; public IntPtr Hwnd; }
    [StructLayout(LayoutKind.Sequential)]
    public struct RIDL { public IntPtr Device; public uint Type; }
    public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterRawInputDevices(RID[] d, uint n, uint size);
    [DllImport("user32.dll")] public static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint header);
    [DllImport("user32.dll")] public static extern uint GetRawInputDeviceList([Out] RIDL[] list, ref uint n, uint size);
    [DllImport("user32.dll")] public static extern uint GetRawInputDeviceInfoW(IntPtr dev, uint cmd, byte[] data, ref uint size);
    [DllImport("hid.dll")] public static extern int HidP_GetCaps(byte[] prep, byte[] caps);
    [DllImport("hid.dll")] public static extern int HidP_GetValueCaps(int type, byte[] caps, ref ushort n, byte[] prep);
    [DllImport("hid.dll")] public static extern int HidP_GetUsageValue(int type, ushort page, ushort link, ushort usage, out uint val, byte[] prep, byte[] rep, uint len);
    [DllImport("hid.dll")] public static extern int HidP_GetUsages(int type, ushort page, ushort link, [Out] ushort[] list, ref uint n, byte[] prep, byte[] rep, uint len);
    [DllImport("user32.dll")] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int c, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageW(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    public const int OK = 0x00110000;
}

// Bitta touchpad'ning HID tavsifi
class Pad
{
    class Slot { public ushort Link; public int MinX, MaxX, MinY, MaxY; public bool X, Y; }
    readonly byte[] prep;
    readonly List<Slot> slots = new List<Slot>();
    readonly Dictionary<uint, PointF> down = new Dictionary<uint, PointF>();
    int remaining;

    public int Fingers { get { return down.Count; } }
    public PointF First { get { foreach (var p in down.Values) return p; return PointF.Empty; } }
    public bool Valid { get { return slots.Count > 0; } }

    public Pad(IntPtr dev)
    {
        uint size = 0;
        Native.GetRawInputDeviceInfoW(dev, 0x20000005, null, ref size);
        prep = new byte[size];
        if (size == 0) return;
        Native.GetRawInputDeviceInfoW(dev, 0x20000005, prep, ref size);
        var caps = new byte[64];
        if (Native.HidP_GetCaps(prep, caps) != Native.OK) return;
        ushort n = BitConverter.ToUInt16(caps, 48);     // NumberInputValueCaps
        if (n == 0) return;
        const int S = 72;                                // sizeof(HIDP_VALUE_CAPS)
        var v = new byte[n * S];
        if (Native.HidP_GetValueCaps(0, v, ref n, prep) != Native.OK) return;
        var map = new SortedDictionary<ushort, Slot>();
        for (int i = 0; i < n; i++)
        {
            int o = i * S;
            ushort usage = BitConverter.ToUInt16(v, o + 56);
            if (BitConverter.ToUInt16(v, o) != 1 || (usage != 0x30 && usage != 0x31)) continue;
            ushort link = BitConverter.ToUInt16(v, o + 6);
            int min = BitConverter.ToInt32(v, o + 40), max = BitConverter.ToInt32(v, o + 44);
            if (max <= min) continue;
            Slot s;
            if (!map.TryGetValue(link, out s)) map[link] = s = new Slot { Link = link };
            if (usage == 0x30) { s.X = true; s.MinX = min; s.MaxX = max; }
            else { s.Y = true; s.MinY = min; s.MaxY = max; }
        }
        foreach (var s in map.Values) if (s.X && s.Y) slots.Add(s);
    }

    uint Val(ushort page, ushort link, ushort usage, byte[] r)
    {
        uint v;
        return Native.HidP_GetUsageValue(0, page, link, usage, out v, prep, r, (uint)r.Length) == Native.OK ? v : 0;
    }

    public void Report(byte[] r)
    {
        uint count;
        if (Native.HidP_GetUsageValue(0, 0x0D, 0, 0x54, out count, prep, r, (uint)r.Length) != Native.OK) return;
        if (count > 0) remaining = (int)count;           // 0 bo'lsa: oldingi kadrning davomi
        for (int i = 0; i < slots.Count && remaining > 0; i++, remaining--)
        {
            var s = slots[i];
            uint id = Val(0x0D, s.Link, 0x51, r);
            var list = new ushort[16]; uint n = 16; bool tip = false;
            if (Native.HidP_GetUsages(0, 0x0D, s.Link, list, ref n, prep, r, (uint)r.Length) == Native.OK)
                for (int k = 0; k < n; k++) if (list[k] == 0x42) tip = true;
            if (!tip) { down.Remove(id); continue; }
            down[id] = new PointF(
                ((int)Val(1, s.Link, 0x30, r) - s.MinX) / (float)(s.MaxX - s.MinX),
                ((int)Val(1, s.Link, 0x31, r) - s.MinY) / (float)(s.MaxY - s.MinY));
        }
    }
    public void Clear() { down.Clear(); remaining = 0; }
}

// Yorug'lik WMI orqali, alohida oqimda (WMI sekin)
class Brightness
{
    readonly object gate = new object();
    readonly AutoResetEvent wake = new AutoResetEvent(false);
    readonly Action<int> changed;                        // -1: qo'llab-quvvatlanmaydi
    int delta;

    public Brightness(Action<int> changed)
    {
        this.changed = changed;
        new Thread(Loop) { IsBackground = true }.Start();
    }
    public void Add(int d) { lock (gate) delta += d; wake.Set(); }

    void Loop()
    {
        while (true)
        {
            wake.WaitOne();
            int d; lock (gate) { d = delta; delta = 0; }
            if (d == 0) continue;
            int result = -1;
            try
            {
                using (var q = new ManagementObjectSearcher("root\\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))
                    foreach (ManagementObject o in q.Get())
                    { result = Math.Max(0, Math.Min(100, Convert.ToInt32(o["CurrentBrightness"]) + d)); break; }
                if (result >= 0)
                    using (var q = new ManagementObjectSearcher("root\\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
                        foreach (ManagementObject o in q.Get())
                        { o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)result }); break; }
            }
            catch (Exception) { result = -1; }
            changed(result);
        }
    }
}

class MainForm : Form
{
    static readonly string File = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Verspad", "harakatlar.xml");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", AppKey = @"Software\Verspad";
    static readonly uint Header = (uint)(8 + 2 * IntPtr.Size);

    readonly Dictionary<IntPtr, Pad> pads = new Dictionary<IntPtr, Pad>();
    readonly Gesture gesture;
    readonly Brightness bright;
    readonly Overlay osd = new Overlay();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Native.HookProc hookProc;
    readonly Label info = new Label { Dock = DockStyle.Fill, Font = new Font("Consolas", 11f), Padding = new Padding(12) };
    IntPtr hook;
    bool enabled = true, exiting, swallow;
    int lastReport, reports;
    bool found;
    IntPtr keyHook;
    Native.HookProc keyProc;
    readonly Trigger trigger = new Trigger();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 100 };
    string lastAct = "-";
    readonly Host host = new Host();
    SettingsForm settings;
    Action<Ev, List<PointF>> capture;                    // yangi harakat o'rgatilyapti

    public MainForm(bool quiet)
    {
        Text = "Verspad - sinov oynasi"; ClientSize = new Size(Font.Height * 40, Font.Height * 17);
        MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedSingle; StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(info);
        gesture = new Gesture(Do);
        IntPtr h = Handle;                               // oyna ko'rinmasa ham kerak
        osd.CreateControl();
        IntPtr oh = osd.Handle;
        bright = new Brightness(v => BeginInvoke((Action)(() =>
            osd.Say(v < 0 ? "Yorug'lik boshqarilmaydi" : "Yorug'lik  " + v + "%"))));

        FirstRun();
        string loadError = null;
        try { host.Config = Config.Load(File); }
        catch (Exception)
        {   // buzilgan fayl yo'qolmasin
            try { System.IO.File.Copy(File, File + ".buzilgan", true); } catch (IOException) { }
            host.Config = Config.Load("");
            loadError = "Harakatlar fayli o'qilmadi, tayyor ishoralar tiklandi.\nEski fayl nusxasi: " + File + ".buzilgan";
        }
        host.Save = () =>
        {
            ApplyIcons();
            try { host.Config.Save(File); }
            catch (Exception e) { MessageBox.Show("Saqlab bo'lmadi: " + e.Message, "Verspad"); }
        };
        host.PickKey = StartLearn;
        host.Capture = c => { capture = c; gesture.Reset(); };
        ApplyIcons();
        var on = new ToolStripMenuItem("Yoqilgan") { Checked = true, CheckOnClick = true };
        on.CheckedChanged += delegate
        {
            enabled = on.Checked;
            trigger.Release();
            gesture.Reset();
            tray.Text = enabled ? "Verspad: yoqilgan" : "Verspad: o'chirilgan";
        };
        var auto = new ToolStripMenuItem("Kompyuter bilan birga ishga tushsin") { Checked = AutoStart, CheckOnClick = true };
        auto.CheckedChanged += delegate { AutoStart = auto.Checked; };
        var menu = new ContextMenuStrip();
        menu.Items.Add("Harakatlar", null, delegate { ShowSettings(); });
        menu.Items.Add(on); menu.Items.Add(auto);
        menu.Items.Add("Maxsus tugmani tanlash", null, delegate { StartLearn(); });
        menu.Items.Add("Sinov oynasi", null, delegate { ShowTest(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Chiqish", null, delegate { exiting = true; Close(); Application.Exit(); });
        tray.Icon = Ui.AppIcon(SystemInformation.SmallIconSize); Icon = Ui.AppIcon(SystemInformation.IconSize); tray.Text = "Verspad: yoqilgan"; tray.ContextMenuStrip = menu; tray.Visible = true;
        tray.DoubleClick += delegate { ShowSettings(); };

        var d = new[] { new Native.RID { Page = 0x0D, Usage = 0x05, Flags = 0x100, Hwnd = h } };
        bool ok = Native.RegisterRawInputDevices(d, 1, (uint)Marshal.SizeOf(typeof(Native.RID)));
        hookProc = Hook;
        hook = Native.SetWindowsHookEx(14, hookProc, Native.GetModuleHandle(null), 0);
        keyProc = KeyHook;
        keyHook = Native.SetWindowsHookEx(13, keyProc, Native.GetModuleHandle(null), 0);
        found = ok && HasTouchpad();
        using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
            trigger.Load((int)k.GetValue("Key", 0), (int)k.GetValue("Hold", 1) == 1);
        tick.Tick += delegate
        {
            bool was = trigger.Learning;
            trigger.Tick(Environment.TickCount);
            if (was && !trigger.Learning) Learned();
            Sync();
            if (Visible) ShowInfo();
        };
        tick.Start();
        if (loadError != null) MessageBox.Show(loadError, "Verspad");
        if (trigger.Code == 0 && !quiet) StartLearn();
        else if (!found && !quiet) ShowTest();
        else if (!quiet) ShowSettings();
    }

    protected override void SetVisibleCore(bool v) { base.SetVisibleCore(v && showing); }
    bool showing;
    void ShowTest() { showing = true; Show(); Activate(); }

    static bool HasTouchpad()
    {
        uint n = 0, s = (uint)Marshal.SizeOf(typeof(Native.RIDL));
        Native.GetRawInputDeviceList(null, ref n, s);
        var list = new Native.RIDL[n];
        uint got = Native.GetRawInputDeviceList(list, ref n, s);
        if (got == uint.MaxValue) return false;
        for (int i = 0; i < got; i++)
        {
            if (list[i].Type != 2) continue;
            var b = new byte[32]; b[0] = 32; uint z = 32;
            if (Native.GetRawInputDeviceInfoW(list[i].Device, 0x2000000b, b, ref z) == uint.MaxValue) continue;
            if (BitConverter.ToUInt16(b, 20) == 0x0D && BitConverter.ToUInt16(b, 22) == 0x05) return true;
        }
        return false;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF) Raw(m.LParam);
        base.WndProc(ref m);
    }

    void Sync() { osd.Held(enabled && Mods); }

    void ApplyIcons() { osd.View.Left = host.Config.Get("edgeL").Target; osd.View.Right = host.Config.Get("edgeR").Target; }
    void ShowSettings()
    {
        if (settings == null || settings.IsDisposed) settings = new SettingsForm(host);
        settings.Show(); settings.WindowState = FormWindowState.Normal; settings.Activate();
    }

    void StartLearn() { trigger.Learn(); ShowInfo(); ShowTest(); }

    // Boshqa oynaga o'tilsa, u yerda yozilgan harf tanlanib qolmasin
    protected override void OnDeactivate(EventArgs e) { trigger.Cancel(); base.OnDeactivate(e); }

    void Learned()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
        { k.SetValue("Key", trigger.Code); k.SetValue("Hold", trigger.Hold ? 1 : 0); }
        lastAct = "-";
    }

    void ShowInfo()
    {
        string t;
        if (trigger.Learning)
            t = "MAXSUS TUGMANI TANLANG\n\nO'zingizga kerak bo'lmagan tugmani\n1 soniya bosib turing, keyin qo'yib yuboring.\n(masalan: \uD55C/\uC601, o'ng Ctrl, F8)\n\nHarf va raqamlar olinmaydi.\nEsc: bekor qilish";
        else
        {
            Pad pad = null;
            foreach (var q in pads.Values) if (q.Fingers > 0) pad = q;
            var p = pad == null ? PointF.Empty : pad.First;
            string use = trigger.Code == 0 ? "Ctrl+Shift" : trigger.Hold ? "bosib turiladi" : "bir marta bosiladi (3 soniya)";
            t = string.Format("Touchpad:      {0}\nSignallar:     {1}\nBarmoqlar:     {2}\nO'rni:         x={3:0.00}  y={4:0.00}\n" +
                "Maxsus tugma:  {5}\nHolati:        {6}\nOxirgi ishora: {7}\nKod:           {8:X}",
                found ? "topildi" : "TOPILMADI", reports, pad == null ? 0 : pad.Fingers, p.X, p.Y, use,
                Mods ? "BOSILGAN" : "bosilmagan", lastAct, trigger.Code);
        }
        if (info.Text != t) info.Text = t;
    }

    IntPtr KeyHook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0)
        {
            int vk = Marshal.ReadInt32(l), scan = Marshal.ReadInt32(l, 4), flags = Marshal.ReadInt32(l, 8);
            bool press = (int)w == 0x100 || (int)w == 0x104;
            if ((flags & 0x10) == 0)                     // sun'iy bosishlar hisobga olinmaydi
            {
                if (trigger.Learning && vk == 0x1B) { if (press) trigger.Cancel(); return (IntPtr)1; }
                // yozishga kerak tugmalar band qilinmasin
                if (trigger.Learning && (vk >= 0x30 && vk <= 0x5A || vk == 0x20 || vk == 0x0D || vk == 0x08 || vk == 0x09 || vk >= 0x60 && vk <= 0x69)) return (IntPtr)1;
                // skan-kod klaviatura tiliga bog'liq emas
                int id = scan != 0 ? scan | (flags & 1) << 16 : vk | 1 << 20;
                bool was = trigger.Learning, eat = (enabled || was) && trigger.Key(id, press, Environment.TickCount);
                if (was && !trigger.Learning) BeginInvoke((Action)Learned);
                if (eat) { BeginInvoke((Action)Sync); return (IntPtr)1; }
            }
        }
        return Native.CallNextHookEx(keyHook, code, w, l);
    }

    bool Mods { get { return trigger.Code != 0 || trigger.Learning ? trigger.On(Environment.TickCount) : CtrlShift; } }
    static bool CtrlShift { get { return Native.GetAsyncKeyState(0x11) < 0 && Native.GetAsyncKeyState(0x10) < 0; } }

    void Raw(IntPtr l)
    {
        uint size = 0;
        Native.GetRawInputData(l, 0x10000003, null, ref size, Header);
        if (size <= Header + 8) return;
        var b = new byte[size];
        if (Native.GetRawInputData(l, 0x10000003, b, ref size, Header) == uint.MaxValue) return;
        if (BitConverter.ToUInt32(b, 0) != 2) return;
        IntPtr dev = IntPtr.Size == 8 ? new IntPtr(BitConverter.ToInt64(b, 8)) : new IntPtr(BitConverter.ToInt32(b, 8));
        Pad pad;
        if (!pads.TryGetValue(dev, out pad)) pads[dev] = pad = new Pad(dev);
        if (!pad.Valid) return;

        int now = Environment.TickCount;
        if (now - lastReport > 500) pad.Clear();         // yo'qolib qolgan "barmoq"ni tozalash
        lastReport = now; reports++;
        int len = BitConverter.ToInt32(b, (int)Header), cnt = BitConverter.ToInt32(b, (int)Header + 4);
        for (int i = 0; i < cnt; i++)
        {
            var r = new byte[len];
            Buffer.BlockCopy(b, (int)Header + 8 + i * len, r, 0, len);
            pad.Report(r);
        }
        var p = pad.First; bool mods = Mods, was = gesture.Active;
        int tapBefore = gesture.LastTap;
        if (enabled && mods)
        {
            Sync();
            if (pad.Fingers == 1) osd.View.Touch(p.X, p.Y, now); else osd.View.Lift();
            osd.Invalidate();
        }
        gesture.Update(enabled && mods, pad.Fingers, p.X, p.Y, now);
        if (gesture.LastTap != tapBefore) osd.View.Tap(now);
        if (pad.Fingers > 0) trigger.Touching(now);
        if (gesture.Active && !was && trigger.Code == 0)
        {   // bo'sh tugma: Ctrl+Shift klaviatura tilini almashtirib yubormasin
            Native.keybd_event(0xE8, 0, 0, UIntPtr.Zero);
            Native.keybd_event(0xE8, 0, 2, UIntPtr.Zero);
        }
    }

    // Ishora paytida kursor joyida turadi
    IntPtr Hook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && (int)w == 0x200 && gesture.Active && Mods && Environment.TickCount - lastReport < 200)
            return (IntPtr)1;
        // Ishora tugmasi bilan tegish ostidagi oynada "click" bo'lib ketmasin
        if (code >= 0 && (int)w == 0x201)
        {
            int now = Environment.TickCount;
            swallow = Mods && gesture.MaybeTap(now) || gesture.Tapped && now - gesture.LastTap < 500;
            if (swallow) return (IntPtr)1;
        }
        if (code >= 0 && (int)w == 0x202 && swallow) { swallow = false; return (IntPtr)1; }
        return Native.CallNextHookEx(hook, code, w, l);
    }

    void Command(int c) { Native.SendMessageW(Handle, 0x319, Handle, (IntPtr)(c << 16)); }

    void Do(Ev e)
    {
        lastAct = e.ToString();
        if (capture != null) { osd.Say("Yangi harakat"); capture(e, gesture.Stroke); return; }
        switch (e)
        {
            case Ev.RightUp: case Ev.RightDown: Slide(host.Config.Get("edgeR"), e == Ev.RightUp); return;
            case Ev.LeftUp: case Ev.LeftDown: Slide(host.Config.Get("edgeL"), e == Ev.LeftUp); return;
            case Ev.DoubleTap: Run(host.Config.Get("tap2")); return;
            case Ev.Shape:
                var i = host.Config.Find(gesture.Stroke);
                if (i != null) Run(i);
                else if (gesture.NearSwipe != null) Swipe(gesture.NearSwipe.Value);
                else osd.Say("Tanilmadi");
                return;
            default: Swipe(e); return;
        }
    }
    void Swipe(Ev e)
    {
        Run(host.Config.Get(e == Ev.SwipeRight ? "right" : e == Ev.SwipeLeft ? "left" : e == Ev.SwipeUp ? "up" : "down"));
    }
    void Slide(Item i, bool up)
    {
        if (i.Kind == Kind.None) return;
        if (i.Target == "Volume") { Command(up ? 10 : 9); osd.Say(up ? "Ovoz baland" : "Ovoz past"); }
        else bright.Add(up ? 2 : -2);
    }

    void Run(Item i)
    {
        if (i.Kind == Kind.None) return;
        lastAct = i.Name + " > " + i.Label;
        osd.Say(i.Fixed ? i.Label : i.Name + " \u2192 " + i.Label);
        switch (i.Kind)
        {
            case Kind.Own:
                if (i.Target == "Screenshot") BeginInvoke((Action)Shot);
                else Command(i.Target == "Mute" ? 8 : i.Target == "Next" ? 11 : i.Target == "Prev" ? 12 : 14);
                break;
            case Kind.Keys: Press(i.Target.Split(',').Select(int.Parse).ToArray()); break;
            default:
                string target = i.Target; var kind = i.Kind;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        bool file = System.IO.File.Exists(target);
                        var p = kind == Kind.App && !file ? new ProcessStartInfo("explorer.exe", "\"shell:AppsFolder\\" + target + "\"") : new ProcessStartInfo(target);
                        p.UseShellExecute = true;
                        if (file) p.WorkingDirectory = Path.GetDirectoryName(target);
                        using (Process.Start(p)) { }
                    }
                    catch (Exception)
                    { try { BeginInvoke((Action)(() => osd.Say("Ochilmadi: " + i.Label))); } catch (InvalidOperationException) { } }
                });
                break;
        }
    }

    static void Press(int[] k)                           // win, ctrl, shift, alt, tugma
    {
        // Ctrl+Shift rejimida bosib turilgan tugmalar birikmaga aralashmasin
        if (CtrlShift) { Send(0x10, false); Send(0x11, false); }
        var mods = new[] { 0x5B, 0x11, 0x10, 0x12 }.Where((m, n) => k[n] == 1).ToArray();
        foreach (int m in mods) Send(m, true);
        Send(k[4], true); Send(k[4], false);
        foreach (int m in mods.Reverse()) Send(m, false);
    }
    static void Send(int vk, bool down)
    {
        bool ext = vk >= 0x21 && vk <= 0x28 || vk == 0x2C || vk == 0x2D || vk == 0x2E || vk == 0x5B || vk == 0x5C || vk == 0x6F || vk >= 0xA6 && vk <= 0xB7;
        Native.keybd_event((byte)vk, 0, (down ? 0u : 2u) | (ext ? 1u : 0u), UIntPtr.Zero);
    }

    // Butun ekran (hamma monitorlar): buferga va Rasmlar\Screenshots papkasiga
    void Shot()
    {
        try
        {
            osd.Hide(); Thread.Sleep(50);                // mini-touchpad rasmga tushmasin
            var r = SystemInformation.VirtualScreen;
            var bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            try { Clipboard.SetImage(bmp); } catch (ExternalException) { }   // bufer band bo'lsa, fayl baribir saqlanadi
            osd.Say("Skrinshot olindi");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg = "Skrinshot saqlandi";
                try
                {
                    string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Screenshots");
                    Directory.CreateDirectory(dir);
                    bmp.Save(Path.Combine(dir, "Verspad " + DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff") + ".png"), ImageFormat.Png);
                }
                catch (Exception) { msg = "Skrinshot saqlanmadi"; }
                bmp.Dispose();
                try { BeginInvoke((Action)(() => osd.Say(msg))); } catch (InvalidOperationException) { }
            });
        }
        catch (Exception) { osd.Say("Skrinshot olinmadi"); }
    }

    static bool AutoStart
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("Verspad") != null; }
        set
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (value) k.SetValue("Verspad", "\"" + Application.ExecutablePath + "\" --auto");
                else k.DeleteValue("Verspad", false);
        }
    }
    static void FirstRun()                               // birinchi marta: avtomatik ishga tushishni yoqish
    {
        using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
        {
            if (k.GetValue("Ready") == null) { AutoStart = true; k.SetValue("Ready", 1); }
            else if (AutoStart) AutoStart = true;        // exe ko'chirilgan bo'lsa yo'lni yangilash
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; showing = false; trigger.Cancel(); Hide(); return; }
        tray.Visible = false;
        if (keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(keyHook);
        if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
        base.OnFormClosing(e);
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Native.SetProcessDPIAware();                     // skrinshot va oynalar aniq o'lchamda bo'lsin
        bool quiet = args.Contains("--auto");
        Application.EnableVisualStyles();
        var mutex = new Mutex(false, "Verspad_touchpad_gestures");
        if (!Take(mutex))
        {
            if (quiet || MessageBox.Show("Verspad allaqachon ishlab turibdi.\nUni yopib, shu versiyani ochaymi?", "Verspad", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            var me = Process.GetCurrentProcess();
            foreach (var p in Process.GetProcesses().Where(p => p.ProcessName.StartsWith("Verspad") && p.Id != me.Id && p.SessionId == me.SessionId))
                try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
            if (!Take(mutex)) { MessageBox.Show("Eski Verspad yopilmadi. Uni soat yonidagi belgidan yoping.", "Verspad"); return; }
        }
        Application.Run(new MainForm(quiet));
        GC.KeepAlive(mutex);
    }
    static bool Take(Mutex m) { try { return m.WaitOne(0); } catch (AbandonedMutexException) { return true; } }
}
