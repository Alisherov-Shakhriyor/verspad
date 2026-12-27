using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Mini-touchpad rasmi (oynadan alohida, shunda sinash oson)
public class PadView
{
    public struct P { public float X, Y; public int T; public bool Start; }
    public const int W = 240, H = 196, TrailMs = 600, RippleMs = 400;
    static readonly Color Blue = Color.FromArgb(40, 150, 255);
    public readonly List<P> Trail = new List<P>();
    public bool Down;
    public float X, Y;
    public string Text = "", Left = "Brightness", Right = "Volume";
    float startX;
    int rippleAt; bool ripple;

    public void Touch(float x, float y, int now)
    {
        if (!Down) { Trail.Clear(); startX = x; }
        Trail.Add(new P { X = x, Y = y, T = now, Start = !Down });
        X = x; Y = y; Down = true;
    }
    bool Drawing { get { return Down && startX > 0.2f && startX < 0.8f; } }
    public void Lift()
    {   // o'rtadagi chizma barmoq ko'tarilguncha to'liq turadi, keyin so'nadi
        if (Drawing) for (int i = 0; i < Trail.Count; i++) { var p = Trail[i]; p.T = Environment.TickCount; Trail[i] = p; }
        Down = false;
    }
    public void Tap(int now) { ripple = true; rippleAt = now; }

    static GraphicsPath Round(RectangleF r, float d)
    {
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static void Dot(Graphics g, Color c, float x, float y, float r)
    { using (var b = new SolidBrush(c)) g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r); }

    public void Draw(Graphics g, float k, Font font, int now)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.FromArgb(24, 28, 34));
        g.ScaleTransform(k, k);
        var pad = new RectangleF(12, 12, 216, 144);
        float edge = pad.Width * 0.2f;
        int zone = !Down ? -1 : startX <= 0.2f ? 0 : startX >= 0.8f ? 2 : 1;
        using (var path = Round(pad, 20))
        {
            using (var b = new SolidBrush(Color.FromArgb(44, 50, 59))) g.FillPath(b, path);
            var st = g.Save(); g.SetClip(path);
            using (var b = new SolidBrush(Color.FromArgb(54, 61, 71)))
            { g.FillRectangle(b, pad.X, pad.Y, edge, pad.Height); g.FillRectangle(b, pad.Right - edge, pad.Y, edge, pad.Height); }
            if (zone >= 0)
                using (var b = new SolidBrush(Color.FromArgb(70, Blue)))
                    g.FillRectangle(b, zone == 0 ? pad.X : zone == 1 ? pad.X + edge : pad.Right - edge, pad.Y,
                        zone == 1 ? pad.Width - 2 * edge : edge, pad.Height);
            Icons(g, pad, edge);
            for (int i = 1; i < Trail.Count; i++)
            {
                if (Trail[i].Start) continue;
                float a = Drawing ? 1 : 1 - (now - Trail[i].T) / (float)TrailMs;
                if (a <= 0) continue;
                using (var pen = new Pen(Color.FromArgb((int)(230 * a), Blue), 3 + 7 * a) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLine(pen, At(pad, Trail[i - 1]), At(pad, Trail[i]));
            }
            float fx = pad.X + X * pad.Width, fy = pad.Y + Y * pad.Height;
            if (ripple)
            {
                float q = (now - rippleAt) / (float)RippleMs;
                if (q >= 1) ripple = false;
                else using (var pen = new Pen(Color.FromArgb((int)(255 * (1 - q)), Blue), 3))
                { float r = 8 + 26 * q; g.DrawEllipse(pen, fx - r, fy - r, 2 * r, 2 * r); }
            }
            if (Down) { Dot(g, Color.FromArgb(90, Blue), fx, fy, 15); Dot(g, Color.White, fx, fy, 8); Dot(g, Blue, fx, fy, 6); }
            g.Restore(st);
            using (var pen = new Pen(Color.FromArgb(92, 102, 116), 1.5f)) g.DrawPath(pen, path);
        }
        using (var f = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap, Trimming = StringTrimming.EllipsisCharacter })
            g.DrawString(Text, font, Brushes.White, new RectangleF(8, 158, W - 16, 34), f);
        if (!Drawing) Trail.RemoveAll(p => now - p.T > TrailMs);
    }
    static PointF At(RectangleF r, P p) { return new PointF(r.X + p.X * r.Width, r.Y + p.Y * r.Height); }

    void Icons(Graphics g, RectangleF r, float edge)
    {
        var c = Color.FromArgb(150, 162, 176); float y = r.Y + r.Height / 2;
        using (var b = new SolidBrush(c)) using (var pen = new Pen(c, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            Side(g, Left, r.X + edge / 2, y, c, b, pen);
            Side(g, Right, r.Right - edge / 2, y, c, b, pen);
            float x = r.X + r.Width / 2;                 // o'rta: erkin chizma
            g.DrawLine(pen, x - 9, y + 9, x + 5, y - 5); g.DrawLine(pen, x - 9, y + 9, x - 10, y + 13); g.DrawLine(pen, x + 5, y - 5, x + 8, y - 8);
            g.DrawLine(pen, x - 2, y + 13, x + 10, y + 13);
        }
    }
    static void Side(Graphics g, string what, float x, float y, Color c, Brush b, Pen pen)
    {
        if (what == "Brightness")
        {
            Dot(g, c, x, y, 4.5f);
            for (int i = 0; i < 8; i++)
            { double a = i * Math.PI / 4; float s = (float)Math.Sin(a), o = (float)Math.Cos(a); g.DrawLine(pen, x + 8 * o, y + 8 * s, x + 11 * o, y + 11 * s); }
        }
        if (what == "Volume")
        {
            x -= 2;
            g.FillPolygon(b, new[] { new PointF(x - 9, y - 3.5f), new PointF(x - 4, y - 3.5f), new PointF(x + 2, y - 9), new PointF(x + 2, y + 9), new PointF(x - 4, y + 3.5f), new PointF(x - 9, y + 3.5f) });
            g.DrawArc(pen, x - 3, y - 6, 12, 12, -45, 90);
        }
    }
}

// Ekran burchagidagi kichik oyna: sichqonchaga ham, fokusga ham xalaqit bermaydi
class Overlay : Form
{
    const int LingerMs = 1300;
    public readonly PadView View = new PadView();
    readonly Timer frame = new Timer { Interval = 15 };
    readonly float k;
    bool held; int until;

    public Overlay()
    {
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        Size = new Size((int)(PadView.W * k), (int)(PadView.H * k));
        DoubleBuffered = true; Opacity = 0.93;
        Font = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);
        using (var p = new System.Drawing.Drawing2D.GraphicsPath())
        {
            int d = (int)(32 * k);
            p.AddArc(0, 0, d, d, 180, 90); p.AddArc(Width - d, 0, d, d, 270, 90);
            p.AddArc(Width - d, Height - d, d, d, 0, 90); p.AddArc(0, Height - d, d, d, 90, 90); p.CloseFigure();
            Region = new Region(p);
        }
        frame.Tick += delegate
        {
            if (!held && Environment.TickCount - until >= 0) { frame.Stop(); Hide(); View.Text = ""; View.Trail.Clear(); View.Lift(); }
            else Invalidate();
        };
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {   // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT | TOPMOST
        get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80000 | 0x80 | 0x20 | 0x8; return p; }
    }
    protected override void OnPaint(PaintEventArgs e) { View.Draw(e.Graphics, k, Font, Environment.TickCount); }

    void Open()
    {
        if (Visible) return;
        var a = Screen.FromPoint(Cursor.Position).WorkingArea;
        int m = (int)(16 * k);
        Location = new Point(a.Right - Width - m, a.Bottom - Height - m);
        Show(); frame.Start();
    }
    // Maxsus tugma bosilgan / qo'yib yuborilgan
    public void Held(bool on)
    {
        if (on == held) return;
        held = on;
        if (on) { View.Text = "Tayyor"; Open(); }
        else { View.Lift(); int t = Environment.TickCount + (View.Text == "Tayyor" ? 150 : LingerMs); if (t - until > 0 || !frame.Enabled) until = t; }
    }
    public void Say(string t)
    {
        View.Text = t; until = Environment.TickCount + LingerMs;
        Open(); Invalidate();
    }
}
