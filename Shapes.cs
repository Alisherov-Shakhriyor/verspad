using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Serialization;

// Chizma taqqoslash. Yo'nalish muhim: N va Z, M va W aralashmaydi.
public static class Shape
{
    public const double Aspect = 1.5;    // touchpad eni / bo'yi
    public const int N = 48;
    public const double Max = 0.13;      // shundan uzoq bo'lsa "tanilmadi"
    public const double SampleMax = 0.17; // o'rgatishda uch chizma orasidagi eng katta farq
    public const double Margin = 0.025;  // ikkinchi nomzoddan farqi

    static double Dist(PointF a, PointF b) { double x = a.X - b.X, y = a.Y - b.Y; return Math.Sqrt(x * x + y * y); }

    public static double Straightness(List<PointF> p, out double len)
    {
        len = 0;
        if (p.Count < 2) return 0;
        // silliqlangan yo'l: barmoq titrashi uzunlikni oshirmasin
        var q = Resample(p.Select(a => new PointF((float)(a.X * Aspect), a.Y)).ToList(), 16);
        for (int i = 1; i < q.Length; i++) len += Dist(q[i - 1], q[i]);
        return len == 0 ? 0 : Dist(q[0], q[q.Length - 1]) / len;
    }

    static PointF[] Resample(List<PointF> p, int n)
    {
        var acc = new double[p.Count];
        for (int i = 1; i < p.Count; i++) acc[i] = acc[i - 1] + Dist(p[i - 1], p[i]);
        double total = acc[p.Count - 1];
        var r = new PointF[n]; int j = 1;
        for (int i = 0; i < n; i++)
        {
            double t = total * i / (n - 1);
            while (j < p.Count - 1 && acc[j] < t) j++;
            double seg = acc[j] - acc[j - 1], f = seg <= 0 ? 0 : Math.Max(0, Math.Min(1, (t - acc[j - 1]) / seg));
            r[i] = new PointF((float)(p[j - 1].X + (p[j].X - p[j - 1].X) * f), (float)(p[j - 1].Y + (p[j].Y - p[j - 1].Y) * f));
        }
        return r;
    }

    // Joyi va kattaligidan qat'i nazar bir xil ko'rinish: markazi 0, katta tomoni 1
    public static PointF[] Normalize(List<PointF> raw)
    {
        var r = Resample(raw.Select(a => new PointF((float)(a.X * Aspect), a.Y)).ToList(), N);
        float cx = r.Average(a => a.X), cy = r.Average(a => a.Y);
        float s = Math.Max(r.Max(a => a.X) - r.Min(a => a.X), r.Max(a => a.Y) - r.Min(a => a.Y));
        if (s <= 0) s = 1;
        return r.Select(a => new PointF((a.X - cx) / s, (a.Y - cy) / s)).ToArray();
    }

    public static double Distance(PointF[] a, PointF[] b)
    {
        double best = double.MaxValue;
        for (int deg = -16; deg <= 16; deg += 4)     // biroz qiyshiq chizilsa ham bo'ladi
        {
            double c = Math.Cos(deg * Math.PI / 180), s = Math.Sin(deg * Math.PI / 180), d = 0;
            for (int i = 0; i < N; i++)
            {
                double x = a[i].X * c - a[i].Y * s - b[i].X, y = a[i].X * s + a[i].Y * c - b[i].Y;
                d += Math.Sqrt(x * x + y * y);
            }
            best = Math.Min(best, d / N);
        }
        return best;
    }

    public static string Save(PointF[] p)
    {
        return string.Join(" ", p.Select(a => a.X.ToString("0.###", CultureInfo.InvariantCulture) + "," + a.Y.ToString("0.###", CultureInfo.InvariantCulture)));
    }
    public static PointF[] Load(string s)
    {
        var p = s.Split(' ').Select(t => t.Split(',')).Select(t => new PointF(
            float.Parse(t[0], CultureInfo.InvariantCulture), float.Parse(t[1], CultureInfo.InvariantCulture))).ToArray();
        if (p.Length != N) throw new FormatException();
        return p;
    }
}

public enum Kind { None, App, File, Url, Win, Keys, Own }

public class Item
{
    [XmlAttribute] public string Id = "";        // bo'sh: foydalanuvchi chizgan harakat
    [XmlAttribute] public string Name = "";
    [XmlAttribute] public Kind Kind;
    [XmlAttribute] public string Target = "";
    [XmlAttribute] public string Label = "";     // ko'rsatiladigan nom
    [XmlElement("Sample")] public List<string> Samples = new List<string>();
    PointF[][] shapes;
    [XmlIgnore] public PointF[][] Shapes { get { return shapes ?? (shapes = Samples.Select(Shape.Load).ToArray()); } }
    [XmlIgnore] public bool Fixed { get { return Id != ""; } }
    [XmlIgnore] public bool IsEdge { get { return Id == "edgeR" || Id == "edgeL"; } }
}

public class Config
{
    public List<Item> Items = new List<Item>();

    static Item F(string id, string name, string target, string label)
    { return new Item { Id = id, Name = name, Kind = Kind.Own, Target = target, Label = label }; }
    static readonly Func<Item[]> Defaults = () => new[] {
        F("edgeR", "O'ng chet", "Volume", "Ovoz balandligi"), F("edgeL", "Chap chet", "Brightness", "Ekran yorug'ligi"),
        F("right", "O'ngga surish", "Next", "Keyingi qo'shiq"), F("left", "Chapga surish", "Prev", "Oldingi qo'shiq"),
        F("up", "Tepaga surish", "PlayPause", "Pauza / davom"), F("down", "Pastga surish", "Mute", "Ovozni o'chirish"),
        F("tap2", "Ikki marta tegish", "Screenshot", "Skrinshot") };

    public Item Get(string id) { return Items.First(i => i.Id == id); }

    public static Config Load(string file)
    {
        var c = new Config();
        if (System.IO.File.Exists(file))
            using (var f = System.IO.File.OpenRead(file)) c = (Config)new XmlSerializer(typeof(Config)).Deserialize(f);
        foreach (var i in c.Items) { var check = i.Shapes; }      // buzilgan fayl shu yerda bilinsin
        int at = 0;
        foreach (var d in Defaults()) { if (!c.Items.Any(i => i.Id == d.Id)) c.Items.Insert(at, d); at++; }
        return c;
    }
    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp = file + ".tmp";
        using (var f = System.IO.File.Create(tmp)) new XmlSerializer(typeof(Config)).Serialize(f, this);
        if (System.IO.File.Exists(file)) System.IO.File.Replace(tmp, file, null); else System.IO.File.Move(tmp, file);
    }

    static double Best(Item i, PointF[] p) { return i.Shapes.Min(s => Shape.Distance(p, s)); }

    // Chizmaga mos harakat; ishonch bo'lmasa null
    public Item Find(List<PointF> stroke)
    {
        var p = Shape.Normalize(stroke);
        var r = Items.Where(i => !i.Fixed && i.Shapes.Length > 0).Select(i => new { i, d = Best(i, p) }).OrderBy(a => a.d).ToList();
        if (r.Count == 0 || r[0].d > Shape.Max) return null;
        if (r.Count > 1 && r[1].d - r[0].d < Shape.Margin) return null;
        return r[0].i;
    }
    // Yangi chizma mavjudlaridan biriga juda o'xshasa, o'shani qaytaradi
    public Item Similar(IEnumerable<PointF[]> samples, Item except)
    {
        return Items.Where(i => !i.Fixed && i != except && i.Shapes.Length > 0)
            .FirstOrDefault(i => samples.Min(p => Best(i, p)) < 0.11);
    }
}
