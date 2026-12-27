using System;
using System.Collections.Generic;
using System.Drawing;

public enum Ev { RightUp, RightDown, LeftUp, LeftDown, SwipeRight, SwipeLeft, SwipeUp, SwipeDown, DoubleTap, Shape }

// Barmoq harakatini ishoraga aylantiradi. x va y: 0..1 (y pastga qarab o'sadi).
// Chetlar darhol ishlaydi, o'rtadagi chizma esa barmoq ko'tarilganda aniqlanadi.
public class Gesture
{
    public const double Edge = 0.20;     // chap/o'ng chet kengligi
    const double Step = 0.025;           // chetda bitta qadam uchun yo'l
    const double MinLength = 0.20;       // o'rtadagi chizma uchun eng kam yo'l
    const double TapMove = 0.05;         // tegishda ruxsat etilgan siljish
    const int TapMs = 250, DoubleMs = 500;

    readonly Action<Ev> fire;
    int zone, downAt;                    // zone: -1 chap, 0 o'rta, 1 o'ng
    double startX, startY, lastY, travel;
    bool done, acted, waiting;

    public bool Active { get; private set; }
    public int LastTap { get; private set; }
    public bool Tapped { get; private set; }
    public List<PointF> Stroke { get; private set; }     // oxirgi o'rtadagi chizma
    public Ev? NearSwipe { get; private set; }           // Shape tanilmasa: deyarli to'g'ri chiziqmi

    public Gesture(Action<Ev> fire) { this.fire = fire; Stroke = new List<PointF>(); }

    public bool MaybeTap(int now) { return Active && !acted && travel < TapMove && now - downAt <= TapMs; }
    public void Reset() { Active = done = waiting = false; }

    public void Update(bool mods, int fingers, double x, double y, int now)
    {
        if (!mods || fingers == 0)
        {
            bool was = Active, tap = mods && MaybeTap(now);
            Active = done = false;       // fire ichidan qayta chaqirilsa ham xavfsiz
            if (tap) Tap(now);
            else
            {
                if (was || !mods) waiting = false;
                if (was && zone == 0) Finish();
            }
            return;
        }
        if (fingers > 1) { Active = false; done = true; waiting = false; return; }
        if (done) return;
        if (!Active)
        {
            Active = true;
            startX = x; startY = lastY = y;
            downAt = now; travel = 0; acted = false;
            zone = x >= 1 - Edge ? 1 : x <= Edge ? -1 : 0;
            Stroke = new List<PointF>();
        }
        travel = Math.Max(travel, Math.Max(Math.Abs(x - startX), Math.Abs(y - startY)));
        if (zone == 0) { Stroke.Add(new PointF((float)x, (float)y)); return; }
        while (lastY - y >= Step) { lastY -= Step; acted = true; fire(zone > 0 ? Ev.RightUp : Ev.LeftUp); }
        while (y - lastY >= Step) { lastY += Step; acted = true; fire(zone > 0 ? Ev.RightDown : Ev.LeftDown); }
    }

    void Finish()
    {
        double len, straight = Shape.Straightness(Stroke, out len);
        if (len < MinLength) return;
        PointF a = Stroke[0], b = Stroke[Stroke.Count - 1];
        double dx = (b.X - a.X) * Shape.Aspect, dy = b.Y - a.Y;
        Ev swipe = Math.Abs(dx) > Math.Abs(dy) ? (dx > 0 ? Ev.SwipeRight : Ev.SwipeLeft) : (dy < 0 ? Ev.SwipeUp : Ev.SwipeDown);
        NearSwipe = straight >= 0.80 ? swipe : (Ev?)null;
        fire(straight >= 0.92 ? swipe : Ev.Shape);
    }

    void Tap(int now)
    {
        bool second = waiting && now - LastTap <= DoubleMs;
        LastTap = now; Tapped = true;
        waiting = !second;
        if (second) fire(Ev.DoubleTap);
    }
}

// Ishora tugmasi: bosib turiladi. Ayrim klaviaturalarda koreyscha tugmalar "qo'yib yuborildi"
// signalini bermaydi; unda bir marta bosish ishoralarni 3 soniyaga yoqadi.
public class Trigger
{
    public int Code { get; private set; }        // 0: tanlanmagan
    public bool Hold { get; private set; }
    public bool Learning { get; private set; }
    int learnCode, learnAt, until;
    bool down, repeated, latched;

    public void Load(int code, bool hold) { Code = code; Hold = hold; }
    public void Learn() { Learning = true; learnCode = 0; down = latched = false; }
    public void Release() { down = latched = false; }
    public void Cancel() { Learning = false; learnCode = 0; }

    public bool On(int now)
    {
        if (Learning || Code == 0) return false;
        if (Hold) return down;
        if (latched && until - now < 0) latched = false;
        return latched;
    }
    // Barmoq turgan paytda: ishora tugagach ko'p kutmasdan o'chadi
    public void Touching(int now) { if (latched) until = now + 600; }

    // true: tugma tizimga o'tkazilmasin
    public bool Key(int code, bool press, int now)
    {
        if (Learning)
        {
            if (press)
            {
                if (learnCode == 0) { learnCode = code; learnAt = now; repeated = false; }
                else if (code == learnCode) repeated = true;
                return code == learnCode;
            }
            if (learnCode == 0 || code != learnCode) return false;
            Finish(now - learnAt >= 30, false);
            return true;
        }
        if (Code == 0 || code != Code) return false;
        down = press;
        if (press && !Hold) { latched = true; until = now + 3000; }
        return true;
    }
    // Vaqti-vaqti bilan chaqiriladi: signal 2,5 soniyada kelmasa
    public void Tick(int now)
    {
        if (Learning && learnCode != 0 && now - learnAt > 2500) Finish(repeated, repeated);
    }
    void Finish(bool hold, bool stillDown)
    {
        Code = learnCode; Hold = hold; Learning = false; learnCode = 0; down = stillDown; latched = false;
    }
}
