using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

// Sozlash oynasining asosiy dastur bilan aloqasi
public class Host
{
    public Config Config;
    public Action Save, PickKey;
    public Action<Action<Ev, List<PointF>>> Capture;     // null: oddiy rejim
}

static class Ui
{
    public static readonly Color Ink = Color.FromArgb(16, 30, 48), Muted = Color.FromArgb(92, 108, 126), Blue = Color.FromArgb(0, 120, 215),
        Back = Color.FromArgb(243, 245, 248), Line = Color.FromArgb(214, 220, 228), Pale = Color.FromArgb(229, 241, 252);
    public static readonly float K = Dpi();
    static float Dpi() { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f; }
    public static int S(int px) { return (int)Math.Round(px * K); }
    public static Font Font(float px, bool bold = false) { return new Font("Segoe UI", px * K, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }

    public static Icon AppIcon(Size size)
    { using (var s = typeof(Ui).Assembly.GetManifestResourceStream("verspad.ico")) return s == null ? SystemIcons.Application : new Icon(s, size); }

    public static void Setup(Form f, int w, int h, string title)
    {
        f.AutoScaleMode = AutoScaleMode.None; f.Text = title; f.ClientSize = new Size(S(w), S(h)); f.BackColor = Back; f.ForeColor = Ink;
        f.Icon = AppIcon(SystemInformation.IconSize); f.Font = Font(14); f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.StartPosition = FormStartPosition.CenterScreen;
    }
    public static T Put<T>(Control p, T c, int x, int y, int w, int h) where T : Control
    { c.SetBounds(S(x), S(y), S(w), S(h)); p.Controls.Add(c); return c; }
    public static Label Text(Control p, string t, int x, int y, int w, int h, float size = 14, bool bold = false, Color? c = null)
    { return Put(p, new Label { Text = t, Font = Font(size, bold), ForeColor = c ?? Ink, UseMnemonic = false }, x, y, w, h); }
    public static Button Btn(Control p, string t, int x, int y, int w, bool main, Action click)
    {
        var b = Put(p, new Button { Text = t, FlatStyle = FlatStyle.Flat, BackColor = main ? Blue : Color.White, ForeColor = main ? Color.White : Ink, UseVisualStyleBackColor = false }, x, y, w, 36);
        b.FlatAppearance.BorderColor = main ? Blue : Line;
        b.Click += delegate { click(); };
        return b;
    }
    // Harakat rasmi: nuqta boshlanish joyi
    public static void Shape(Graphics g, PointF[] p, RectangleF r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float minX = p.Min(a => a.X), maxX = p.Max(a => a.X), minY = p.Min(a => a.Y), maxY = p.Max(a => a.Y);
        float s = Math.Min(r.Width, r.Height), ox = r.X + r.Width / 2 - (minX + maxX) / 2 * s, oy = r.Y + r.Height / 2 - (minY + maxY) / 2 * s;
        var q = p.Select(a => new PointF(ox + a.X * s, oy + a.Y * s)).ToArray();
        using (var pen = new Pen(Blue, Math.Max(2.5f, s / 14)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) g.DrawLines(pen, q);
        float d = Math.Max(4, s / 9);
        using (var b = new SolidBrush(Color.FromArgb(255, 170, 0))) g.FillEllipse(b, q[0].X - d, q[0].Y - d, 2 * d, 2 * d);
    }
    public static readonly string[] Arrows = { "edgeR", "\u2195", "edgeL", "\u2195", "right", "\u2192", "left", "\u2190", "up", "\u2191", "down", "\u2193", "tap2", "2\u00D7" };
}

public class SettingsForm : Form
{
    readonly Host host;
    readonly ListBox list = new ListBox();
    readonly Button del;

    public SettingsForm(Host host)
    {
        this.host = host;
        Ui.Setup(this, 720, 610, "Verspad");
        Ui.Text(this, "Harakatlar", 24, 18, 300, 36, 24, true);
        Ui.Text(this, "Maxsus tugmani bosib turib, touchpad'ga chizing", 24, 56, 440, 24, 14, false, Ui.Muted);
        Ui.Btn(this, "+ Yangi harakat", 526, 26, 170, true, () => Edit(null));
        list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = Ui.S(54); list.IntegralHeight = false; list.BorderStyle = BorderStyle.FixedSingle;
        list.BackColor = Color.White; list.DrawItem += DrawRow;
        list.DoubleClick += delegate { if (list.SelectedItem != null) Edit((Item)list.SelectedItem); };
        list.SelectedIndexChanged += delegate { UpdateButtons(); };
        Ui.Put(this, list, 24, 94, 672, 446);
        Ui.Btn(this, "O'zgartirish", 24, 556, 130, false, () => { if (list.SelectedItem != null) Edit((Item)list.SelectedItem); });
        del = Ui.Btn(this, "O'chirish", 164, 556, 120, false, Delete);
        Ui.Btn(this, "Maxsus tugmani almashtirish", 456, 556, 240, false, () => host.PickKey());
        Fill(null);
    }
    void UpdateButtons() { var i = list.SelectedItem as Item; del.Enabled = i != null && !i.Fixed; }
    void Fill(Item select)
    {
        list.BeginUpdate(); list.Items.Clear();
        foreach (var i in host.Config.Items.Where(a => !a.Fixed)) list.Items.Add(i);
        foreach (var i in host.Config.Items.Where(a => a.Fixed)) list.Items.Add(i);
        list.EndUpdate();
        list.SelectedItem = select ?? list.Items[0];
        UpdateButtons();
    }
    void Edit(Item item)
    {
        using (var f = new EditForm(host, item))
            if (f.ShowDialog(this) == DialogResult.OK)
            {
                if (item == null) host.Config.Items.Add(f.Result);
                else host.Config.Items[host.Config.Items.IndexOf(item)] = f.Result;
                host.Save(); Fill(f.Result);
            }
    }
    void Delete()
    {
        var i = list.SelectedItem as Item;
        if (i == null || i.Fixed) return;
        if (MessageBox.Show(this, "\"" + i.Name + "\" harakati o'chirilsinmi?", "Verspad", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        host.Config.Items.Remove(i); host.Save(); Fill(null);
    }
    void DrawRow(object s, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var i = (Item)list.Items[e.Index]; var g = e.Graphics; var r = e.Bounds;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using (var b = new SolidBrush(sel ? Ui.Pale : Color.White)) g.FillRectangle(b, r);
        using (var p = new Pen(Color.FromArgb(234, 238, 243))) g.DrawLine(p, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
        var box = new Rectangle(r.X + Ui.S(14), r.Y + Ui.S(8), Ui.S(44), Ui.S(38));
        if (i.Fixed)
            using (var f = Ui.Font(20, true))
                TextRenderer.DrawText(g, Ui.Arrows[Array.IndexOf(Ui.Arrows, i.Id) + 1], f, box, Ui.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        else if (i.Shapes.Length > 0) Ui.Shape(g, i.Shapes[0], RectangleF.Inflate(box, -Ui.S(6), -Ui.S(5)));
        var fl = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        using (var f = Ui.Font(15, true)) TextRenderer.DrawText(g, i.Name, f, new Rectangle(r.X + Ui.S(76), r.Y, Ui.S(190), r.Height), Ui.Ink, fl);
        using (var f = Ui.Font(14)) TextRenderer.DrawText(g, i.Kind == Kind.None ? "O'chirilgan" : i.Label, f, new Rectangle(r.X + Ui.S(276), r.Y, Ui.S(370), r.Height), i.Kind == Kind.None ? Ui.Muted : Ui.Ink, fl);
    }
}

public class Choice
{
    public string Text, Value;
    public Choice(string text, string value) { Text = text; Value = value; }
    public override string ToString() { return Text; }

    // Kompyuterdagi barcha ilovalar (Boshlash menyusidagi ro'yxat)
    static List<Choice> apps;
    public static void Apps(Action<List<Choice>> ready)
    {
        if (apps != null) { ready(apps); return; }
        var t = new Thread(() =>
        {
            var l = new List<Choice>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items())
                    l.Add(new Choice((string)i.Name, (string)i.Path));
            }
            catch (Exception) { }
            l = l.OrderBy(a => a.Text, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (l.Count > 0) apps = l;
            ready(l);
        });
        t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start();
    }

    public static readonly Choice[] Windows = {
        new Choice("Sozlamalar", "ms-settings:"), new Choice("Wi-Fi", "ms-settings:network-wifi"), new Choice("Bluetooth", "ms-settings:bluetooth"),
        new Choice("Ekran", "ms-settings:display"), new Choice("Ovoz", "ms-settings:sound"), new Choice("Touchpad", "ms-settings:devices-touchpad"),
        new Choice("Batareya", "ms-settings:batterysaver"), new Choice("O'rnatilgan ilovalar", "ms-settings:appsfeatures"),
        new Choice("Fon va ranglar", "ms-settings:personalization"), new Choice("Sana va vaqt", "ms-settings:dateandtime"),
        new Choice("Windows yangilanishi", "ms-settings:windowsupdate"), new Choice("Vazifalar dispetcheri", "taskmgr.exe"), new Choice("Boshqaruv paneli", "control.exe") };
    public static readonly Choice[] Own = {
        new Choice("Pauza / davom", "PlayPause"), new Choice("Keyingi qo'shiq", "Next"), new Choice("Oldingi qo'shiq", "Prev"),
        new Choice("Ovozni o'chirish", "Mute"), new Choice("Skrinshot", "Screenshot") };
    public static readonly Choice[] Edge = { new Choice("Ovoz balandligi", "Volume"), new Choice("Ekran yorug'ligi", "Brightness") };
}

// Tugmalar birikmasini ushlaydigan maydon. Value: "win,ctrl,shift,alt,vk"
class KeysBox : TextBox
{
    public Keys Combo;
    public KeysBox() { ReadOnly = true; BackColor = Color.White; }
    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        var c = k & Keys.KeyCode;
        if (c != Keys.ControlKey && c != Keys.ShiftKey && c != Keys.Menu && c != Keys.LWin && c != Keys.RWin && c != Keys.None) { Combo = k; Text = Show(k); }
        return true;
    }
    static string Show(Keys k)
    {
        var c = k & Keys.KeyCode; string n = c.ToString();
        if (c >= Keys.D0 && c <= Keys.D9) n = n.Substring(1);
        else if (c == Keys.Next) n = "PageDown"; else if (c == Keys.Return) n = "Enter"; else if (c == Keys.Back) n = "Backspace";
        return ((k & Keys.Control) != 0 ? "Ctrl+" : "") + ((k & Keys.Shift) != 0 ? "Shift+" : "") + ((k & Keys.Alt) != 0 ? "Alt+" : "") + n;
    }
    public string Value(bool win)
    {
        return string.Join(",", new[] { win ? 1 : 0, (Combo & Keys.Control) != 0 ? 1 : 0, (Combo & Keys.Shift) != 0 ? 1 : 0, (Combo & Keys.Alt) != 0 ? 1 : 0, (int)(Combo & Keys.KeyCode) });
    }
    public bool Read(string v)       // true: Win ham bor
    {
        var p = v.Split(',').Select(int.Parse).ToArray();
        Combo = (Keys)p[4] | (p[1] == 1 ? Keys.Control : 0) | (p[2] == 1 ? Keys.Shift : 0) | (p[3] == 1 ? Keys.Alt : 0);
        Text = Show(Combo); return p[0] == 1;
    }
}

class SampleView : Control
{
    public readonly List<PointF[]> Samples = new List<PointF[]>();
    public SampleView() { DoubleBuffered = true; }
    protected override void OnPaint(PaintEventArgs e)
    {
        int gap = Ui.S(12), w = (Width - 2 * gap) / 3;
        for (int i = 0; i < 3; i++)
        {
            var r = new Rectangle(i * (w + gap), 0, w - 1, Height - 1);
            e.Graphics.FillRectangle(Brushes.White, r);
            using (var p = new Pen(i == Samples.Count ? Ui.Blue : Ui.Line, i == Samples.Count ? 2 : 1)) e.Graphics.DrawRectangle(p, r);
            if (i < Samples.Count) Ui.Shape(e.Graphics, Samples[i], RectangleF.Inflate(r, -Ui.S(26), -Ui.S(20)));
            else using (var f = Ui.Font(28, true))
                TextRenderer.DrawText(e.Graphics, (i + 1).ToString(), f, r, i == Samples.Count ? Ui.Blue : Ui.Line, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

public class EditForm : Form
{
    public Item Result { get; private set; }
    readonly Host host;
    readonly Item old;
    readonly bool edge, isFixed;
    readonly SampleView view = new SampleView();
    readonly Label status, hint;
    readonly TextBox name = new TextBox(), path = new TextBox(), url = new TextBox();
    readonly ComboBox kind = Combo(), app = Combo(), win = Combo(), own = Combo();
    readonly KeysBox keys = new KeysBox();
    readonly CheckBox winKey = new CheckBox { Text = "Win tugmasi bilan" };
    readonly Dictionary<Kind, Panel> panels = new Dictionary<Kind, Panel>();

    static ComboBox Combo() { return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, MaxDropDownItems = 14 }; }

    public EditForm(Host host, Item item)
    {
        this.host = host; old = item; isFixed = item != null && item.Fixed; edge = item != null && item.IsEdge;
        int y = isFixed ? 76 : 262;
        Ui.Setup(this, 560, y + 266, item == null ? "Yangi harakat" : "Harakatni o'zgartirish");
        StartPosition = FormStartPosition.CenterParent; MinimizeBox = false; ShowInTaskbar = false;
        status = Ui.Text(this, "", 24, 18, 512, 26, 16, true);
        if (isFixed) status.Text = item.Name;
        else
        {
            Ui.Text(this, "Barmoqni uzmasdan, touchpad'ning o'rtasidan boshlab chizing.", 24, 46, 512, 22, 13, false, Ui.Muted);
            if (item != null) view.Samples.AddRange(item.Shapes);
            Ui.Put(this, view, 24, 76, 512, 124);
            Ui.Btn(this, "Qayta chizish", 24, 210, 140, false, () => { view.Samples.Clear(); Status(null); });
            Status(null);
        }
        if (!isFixed)
        {
            Ui.Text(this, "Nomi", 24, y + 4, 110, 24);
            Ui.Put(this, name, 140, y, 396, 28); name.MaxLength = 40;
            if (item != null) name.Text = item.Name;
        }
        else y -= 46;
        Ui.Text(this, "Nima qilsin", 24, y + 50, 110, 24);
        Ui.Put(this, kind, 140, y + 46, 396, 28);
        if (!edge)
            kind.Items.AddRange(new object[] { new Choice("Ilova ochish", "App"), new Choice("Fayl yoki papka ochish", "File"), new Choice("Sayt ochish", "Url"),
                new Choice("Windows bo'limini ochish", "Win"), new Choice("Tugmalar birikmasini bosish", "Keys") });
        kind.Items.Add(new Choice(edge ? "Surib boshqarish" : "Musiqa, ovoz, skrinshot", "Own"));
        if (isFixed) kind.Items.Add(new Choice("Hech narsa (o'chirilgan)", "None"));

        var pa = Panel(Kind.App, y); app.DropDownStyle = ComboBoxStyle.DropDown; app.AutoCompleteMode = AutoCompleteMode.SuggestAppend; app.AutoCompleteSource = AutoCompleteSource.ListItems;
        Ui.Put(pa, app, 0, 0, 280, 28);
        Ui.Btn(pa, "Fayldan...", 290, 0, 106, false, PickExe).Height = Ui.S(30);
        var pf = Panel(Kind.File, y); path.ReadOnly = true; path.BackColor = Color.White;
        Ui.Put(pf, path, 0, 0, 396, 28);
        Ui.Btn(pf, "Fayl tanlash", 0, 38, 130, false, PickFile); Ui.Btn(pf, "Papka tanlash", 140, 38, 130, false, PickFolder);
        Ui.Put(Panel(Kind.Url, y), url, 0, 0, 396, 28);
        win.Items.AddRange(Choice.Windows); Ui.Put(Panel(Kind.Win, y), win, 0, 0, 396, 28); win.SelectedIndex = 0;
        var pk = Panel(Kind.Keys, y); Ui.Put(pk, keys, 0, 0, 230, 28); Ui.Put(pk, winKey, 244, 0, 152, 28);
        Ui.Text(pk, "Maydonni bosing va birikmani tering, masalan Ctrl+C", 0, 36, 396, 22, 13, false, Ui.Muted);
        own.Items.AddRange(edge ? Choice.Edge : Choice.Own); Ui.Put(Panel(Kind.Own, y), own, 0, 0, 396, 28); own.SelectedIndex = 0;
        Panel(Kind.None, y);

        kind.SelectedIndexChanged += delegate { foreach (var p in panels) p.Value.Visible = p.Key == Current; hint.Text = ""; };
        hint = Ui.Text(this, "", 24, y + 178, 512, 22, 13, false, Color.FromArgb(190, 40, 40));
        Ui.Btn(this, "Saqlash", 416, y + 210, 120, true, Save);
        Ui.Btn(this, "Bekor qilish", 286, y + 210, 120, false, () => { DialogResult = DialogResult.Cancel; });
        if (isFixed) ClientSize = new Size(ClientSize.Width, Ui.S(y + 266));
        LoadItem(item);
        if (!isFixed) host.Capture(OnStroke);
        Choice.Apps(l => { try { BeginInvoke((Action)(() => FillApps(l))); } catch (InvalidOperationException) { pendingApps = l; } });
    }
    List<Choice> pendingApps;
    protected override void OnShown(EventArgs e) { base.OnShown(e); if (pendingApps != null) FillApps(pendingApps); }
    protected override void OnFormClosed(FormClosedEventArgs e) { if (!isFixed) host.Capture(null); base.OnFormClosed(e); }

    Kind Current { get { return kind.SelectedItem == null ? Kind.None : (Kind)Enum.Parse(typeof(Kind), ((Choice)kind.SelectedItem).Value); } }
    Panel Panel(Kind k, int y) { return panels[k] = Ui.Put(this, new Panel { Visible = false }, 140, y + 92, 396, 82); }

    void FillApps(List<Choice> l)
    {
        pendingApps = null;
        string t = app.Text; var sel = app.SelectedItem as Choice;
        app.BeginUpdate(); app.Items.Clear(); app.Items.AddRange(l.ToArray());
        if (sel != null)
        {
            var same = l.FirstOrDefault(a => a.Value == sel.Value);
            if (same == null) app.Items.Insert(0, same = sel);
            app.SelectedItem = same;
        }
        else app.Text = t;
        app.EndUpdate();
    }
    void AddApp(string text, string value) { var c = new Choice(text, value); app.Items.Insert(0, c); app.SelectedItem = c; }

    void LoadItem(Item i)
    {
        Kind k = i == null ? Kind.App : i.Kind;
        foreach (Choice c in kind.Items) if (c.Value == k.ToString()) kind.SelectedItem = c;
        if (i == null) return;
        if (k == Kind.App) AddApp(i.Label, i.Target);
        if (k == Kind.File) path.Text = i.Target;
        if (k == Kind.Url) url.Text = i.Target;
        if (k == Kind.Keys) winKey.Checked = keys.Read(i.Target);
        foreach (var box in new[] { win, own })
            foreach (Choice c in box.Items) if (c.Value == i.Target) { box.SelectedItem = c; break; }
    }

    void PickExe()
    {
        using (var d = new OpenFileDialog { Filter = "Dasturlar|*.exe;*.lnk;*.bat|Hamma fayllar|*.*", DereferenceLinks = false })
            if (d.ShowDialog(this) == DialogResult.OK) AddApp(System.IO.Path.GetFileNameWithoutExtension(d.FileName), d.FileName);
    }
    void PickFile() { using (var d = new OpenFileDialog()) if (d.ShowDialog(this) == DialogResult.OK) path.Text = d.FileName; }
    void PickFolder() { using (var d = new FolderBrowserDialog()) if (d.ShowDialog(this) == DialogResult.OK) path.Text = d.SelectedPath; }

    void Status(string problem)
    {
        int n = view.Samples.Count;
        status.Text = problem ?? (n >= 3 ? "Harakat tayyor" : "Maxsus tugmani bosib turib chizing (" + (n + 1) + "/3)");
        status.ForeColor = problem != null ? Color.FromArgb(190, 40, 40) : n >= 3 ? Color.FromArgb(20, 130, 70) : Ui.Ink;
        view.Invalidate();
    }

    public void OnStroke(Ev e, List<PointF> stroke)
    {
        if (view.Samples.Count >= 3) return;
        if (e == Ev.DoubleTap) return;
        if (e == Ev.LeftUp || e == Ev.LeftDown || e == Ev.RightUp || e == Ev.RightDown) { Status("Chetdan emas, o'rtadan boshlang"); return; }
        if (e != Ev.Shape) { Status("To'g'ri chiziq band. Harf yoki shakl chizing"); return; }
        var p = Shape.Normalize(stroke);
        if (view.Samples.Any(s => Shape.Distance(s, p) > Shape.SampleMax)) { Status("Oldingisiga o'xshamadi, yana chizing"); return; }
        view.Samples.Add(p);
        Status(null);
        if (view.Samples.Count < 3) return;
        var twin = host.Config.Similar(view.Samples, old);
        if (twin != null) Status("Diqqat: \"" + twin.Name + "\" harakatiga juda o'xshaydi");
    }

    void Save()
    {
        var r = new Item { Kind = Current };
        string bad = null;
        if (isFixed) { r.Id = old.Id; r.Name = old.Name; }
        else
        {
            r.Name = name.Text.Trim(); r.Samples = view.Samples.Select(Shape.Save).ToList();
            if (view.Samples.Count < 3) bad = "Avval harakatni 3 marta chizing.";
            else if (r.Name == "") bad = "Harakatga nom yozing, masalan: T";
        }
        if (bad == null)
            switch (r.Kind)
            {
                case Kind.App:
                    var a = app.SelectedItem as Choice ?? app.Items.Cast<Choice>().FirstOrDefault(c => c.Text.Equals(app.Text.Trim(), StringComparison.CurrentCultureIgnoreCase));
                    if (a == null) bad = "Ro'yxatdan ilovani tanlang yoki \"Fayldan...\" tugmasini bosing.";
                    else { r.Target = a.Value; r.Label = a.Text; }
                    break;
                case Kind.File:
                    if (path.Text == "") bad = "Fayl yoki papkani tanlang.";
                    else { r.Target = path.Text; r.Label = System.IO.Path.GetFileName(path.Text.TrimEnd('\\')); if (r.Label == "") r.Label = path.Text; }
                    break;
                case Kind.Url:
                    string u = url.Text.Trim(); Uri parsed;
                    if (!u.Contains("://")) u = "https://" + u;
                    if (!Uri.TryCreate(u, UriKind.Absolute, out parsed) || parsed.Scheme != "http" && parsed.Scheme != "https" || !parsed.Host.Contains(".")) bad = "Sayt manzilini yozing, masalan: youtube.com";
                    else { r.Target = parsed.AbsoluteUri; r.Label = parsed.Host.StartsWith("www.") ? parsed.Host.Substring(4) : parsed.Host; }
                    break;
                case Kind.Keys:
                    if (keys.Combo == Keys.None) bad = "Tugmalar birikmasini tering.";
                    else { r.Target = keys.Value(winKey.Checked); r.Label = (winKey.Checked ? "Win+" : "") + keys.Text; }
                    break;
                case Kind.Win: case Kind.Own:
                    var s = (Choice)(r.Kind == Kind.Win ? win : own).SelectedItem; r.Target = s.Value; r.Label = s.Text;
                    break;
            }
        if (bad != null) { hint.Text = bad; return; }
        Result = r; DialogResult = DialogResult.OK;
    }
}
