using System;
using Snes;

namespace Conformance;

// Language conformance: Run() is executed on .NET and on the emulated console, and both must produce the same numbers.
// Every check stays within what the SNES subset promises: 16-bit int results, 32 bits with long.

enum Color3 : byte { Red, Green = 5, Blue }
enum Wide : ushort { Low = 1, High = 0x8000 }

struct Point {
    public short X, Y;
    public Point(short x, short y) { X = x; Y = y; }
    public int Sum() => X + Y;
    public void Add(in Point other) { X += other.X; Y += other.Y; }
    public int Twice => X * 2;
    public short Height { get => Y; set => Y = (short)(value + 1); }
    public byte Auto { get; set; }
}

// Small properties are written in place of their call in Release builds.
struct Box {
    public short X;
    public byte Small;
    public Point At;
    public short Whole => (short)(X >> 4);
    public int FromCamera => Whole - Camera;     // uses another property and a static field
    public byte Cut => (byte)(X + 1);            // loses the upper half
    public ushort Unsigned => Small;             // decides how the result is compared and shifted
    public bool Far => Whole > 100 || X < 0;
    public int Nested => At.Twice + At.Height;
    public sbyte Side => X < 0 ? (sbyte)-1 : (sbyte)1;
    public long Big => X * 1000L;
    public int Self() => Whole + FromCamera;
    public static short Camera;
    public static int Doubled => Camera * 2;
}

struct Actor {
    public byte Kind;
    public Point At;
    public sbyte Direction;
    public bool Alive;
    public Action Think;
    public byte[] Data;
}

static class Program {
    public static ushort[] results = new ushort[700];
    public static ushort count;
    public static ushort done;

    static readonly byte[] Rom = { 1, 2, 3, 250, 255 };
    static readonly sbyte[] Signed = [-5, 0, 127, -128];
    static readonly short[] Shorts = { -300, 300, 0x1234 };
    static readonly ushort[] Words = { 40000, 65535, 1 };
    static readonly byte[,] Grid = { { 1, 2, 3 }, { 4, 5, 6 } };
    static readonly byte[] Small = { 9, 8 };
    static readonly byte[][] Tables = { Rom, Small };
    static readonly Point[] Points = { new Point { X = 3, Y = -4 }, new Point { Y = 7 } };
    static byte[] ram = new byte[10];
    static byte[] filled = { 7, 6, 5 };
    static short[,] board = new short[3, 4];
    static Actor[] actors = new Actor[4];
    static Point point = new Point(11, 22);
    static byte[] current;
    static int initialized = -77;
    static int computed = Square(9);
    static Action action;
    static Func<int, int> function;
    static int calls;
    static byte u8 = 200;
    static sbyte s8 = -100;
    static short s16 = -1000;
    static ushort u16 = 50000;
    static long wide = 100000;
    const int Constant = 12 * 3;

    static void Main() {
        Run();
        done = 0xC0DE;
        while (true) Video.WaitVBlank();
    }

    static void Put(int value) { results[count] = (ushort)value; count++; }
    static void Put(bool value) { results[count] = (ushort)(value ? 1 : 0); count++; }
    static void Put(long value) { results[count] = (ushort)value; results[count + 1] = (ushort)(value >> 16); count += 2; }
    static void Mark(ushort section) { results[count] = (ushort)(0xAA00 + section); count++; }

    static int Square(int x) => x * x;

    static short speed = 9;
    static byte level = 250;
    static Countdown timer;

    static void Helpers() {
        Mark(77);
        for (byte i = 0; i < 4; i++) { speed.MoveTowards(-3, 5); Put(speed); }
        short local = -7;
        local.MoveTowards(0, 2); Put(local);
        Put(level.Change(10, 0, 255)); Put(level);
        Put(level.Change(1, 0, 255)); Put(level);
        Put(level.Change(-300, 3, 255)); Put(level);
        Put(level.Rotate(-4, 5)); Put(level);
        Put(level.Rotate(1, 5)); Put(level);
        Put(level.Rotate(0, 5)); Put(level);
        timer.Start(2);
        Put(timer.Tick()); Put(timer.Seconds); Put(timer.Tick()); Put(timer.Tick()); Put(timer.Running);
        Body body = new Body();
        body.Place(-20, 30, 12, 16);
        body.SpeedX = -25; body.SpeedY = 7;
        for (int i = 0; ; i++) { // no condition
            if (i == 9) break;
            body.Move(); Put(body.X); Put(body.Y);
        }
        Put(body.CenterX); Put(body.CenterY); Put(body.Right); Put(body.Bottom);
        body.Contacts = Contact.Floor | Contact.Left; Put(body.OnGround); Put(body.HitWall); Put(body.HitCeiling);
        local = 100; local.Limit(-5, 20); Put(local); local.Limit(30, 40); Put(local);
        for (int i = 0; i < 12; i++) { local.Approach(-9, 2); Put(local); }
        for (int i = 0; i < 12; i++) { local.Approach(9, 1); Put(local); }
    }

    public static void Run() {
        Arithmetic();
        Comparisons();
        Conversions();
        Arrays();
        Structs();
        Flow();
        Functions();
        Mark(10); Put(LeavesOut());
        LongMath();
        Helpers();
        Properties();
        Library();
    }

    static void Arithmetic() {
        Mark(1);
        byte a = u8; sbyte b = s8; short c = s16; ushort d = u16;
        Put(a + a); Put(a - 201); Put(a * a); Put(a / 7); Put(a % 7);
        Put(b + 1); Put(b * 3); Put(b / 7); Put(b % 7); Put(-b); Put(~b);
        Put(c / 7); Put(c % 7); Put(c / -3); Put(c >> 2); Put(c << 2); Put(c * -3);
        Put(d / 7); Put(d % 7); Put(d >> 3); Put(d & 0xFF0); Put(d | 1); Put(d ^ 0x5555);
        Put((a * a) >> 8); Put((a * 100) / 3); Put((a - 210) / 3); Put((a - 210) >> 1);
        a += 100; Put(a); a -= 50; Put(a); a++; Put(a); --a; Put(a); a <<= 1; Put(a); a >>= 2; Put(a);
        b -= 100; Put(b); b++; Put(b); b >>= 1; Put(b);
        c /= 3; Put(c); c %= 50; Put(c); c *= 3; Put(c);
        d += 20000; Put(d); d /= 3; Put(d);
        int i = 5; Put(i++ + i); Put(++i * 2); Put(i--); Put(i);
        Put(Constant); Put(-32768); Put(1 << 14);
        int shift = 3; Put(1 << shift); Put(0x7FFF >> shift); Put(u16 >> shift); Put(s16 >> shift);
    }

    static void Comparisons() {
        Mark(2);
        byte a = u8; sbyte b = s8; short c = s16; ushort d = u16;
        Put(a > b); Put(a < 201); Put(b < 0); Put(b >= -100); Put(c < a); Put(c > b); Put(d > 49999); Put(d > 50000); Put(d >= 50000);
        Put(c < 0); Put(c == -1000); Put(c != -1000); Put(a == 200); Put(b == -100); Put(d == 50000);
        ushort small = 10; short negative = -5;
        Put(negative < small); Put(small > negative); Put(small - 20 < 0); Put(small - a < 5); Put(a - 201 < 0);
        ushort x = 3, y = 5; Put(x - y < 0); Put(y - x > 0); Put(x - y >= 2);
        bool t = a > 10, f = a > 250;
        Put(t && f); Put(t || f); Put(!t); Put(t ^ f); Put(t & f); Put(t | f); Put(t == f); Put(t != f);
        Put(a is 1 or 200); Put(a is > 100 and < 201); Put(b is < 0); Put(a is not 5);
        int m = 0; if (Touch(ref m, false) && Touch(ref m, true)) m += 100; Put(m);
        m = 0; if (Touch(ref m, true) || Touch(ref m, true)) m += 100; Put(m);
        Put(Color3.Blue > Color3.Green); Put((Wide.High | Wide.Low) == (Wide)0x8001);
    }

    static bool Touch(ref int n, bool value) { n++; return value; }

    static void Conversions() {
        Mark(3);
        int i = 0x1FF; Put((byte)i); Put((sbyte)i); Put((short)u16); Put((ushort)s16); Put((sbyte)u8); Put((byte)s8);
        Put((byte)(i >> 4)); Put((byte)(u8 + 100)); Put((sbyte)(u8 + 100)); Put((char)('A' + 1)); Put((int)Color3.Blue); Put((ushort)Wide.High);
        i = s8; Put(i); i = u8; Put(i); short s = s8; Put(s); ushort w = u8; Put(w);
        Put((byte)u16 + 1); Put((sbyte)(i + 100) < 0);
        Put(((byte)(s8 - 100)) >> 1);
    }

    static void Arrays() {
        Mark(4);
        foreach (var r in Rom) Put(r);
        foreach (var s in Signed) Put(s);
        foreach (var s in Shorts) Put(s);
        foreach (var w in Words) Put(w);
        for (var i = 0; i < ram.Length; i++) { Put(ram[i]); ram[i] = (byte)(i * 30); }
        ram[3]++; ram[4] += 5; ram[9] = ram[3]; Put(ram[3]); Put(ram[4]); Put(ram[9]); Put(ram[8]);
        for (int r = 0; r < Grid.GetLength(0); r++) for (int c = 0; c < Grid.GetLength(1); c++) Put(Grid[r, c]);
        board[2, 3] = -9; board[1, 0] = 4; Put(board[2, 3] + board[1, 0]); Put(board[0, 3]); Put(board.Length);
        Put(Tables[0][3]); Put(Tables[1][0]); Put(Tables.Length);
        current = Rom; Put(current[4]); current = ram; Put(current[1]); current[1] = 77; Put(ram[1]);
        byte[] local = Small; Put(local[1]); Put(Total(Rom, Rom.Length)); Put(Total(filled, 3));
        filled[0] = 1; Put(filled[0] + filled[1]);
        Put(Points[0].X); Put(Points[0].Y); Put(Points[1].X); Put(Points[1].Y);
        byte index = 2; Put(Rom[index]); Put(Rom[index + 1]); ushort far = 1; Put(Words[far]); Put(Signed[3] >> 2);
        int n = 0; ram[n++] = 50; ram[n++] = 51; Put(ram[0]); Put(ram[1]); Put(n);
    }

    static int Total(byte[] data, int length) { int sum = 0; for (int i = 0; i < length; i++) sum += data[i]; return sum; }

    static void Structs() {
        Mark(5);
        Put(point.X); Put(point.Y); Put(initialized); Put(computed);
        Point p = new Point(3, 4); Put(p.Sum()); Put(p.Twice); p.Add(point); Put(p.X); Put(p.Y);
        Point q = p; q.X = 100; Put(p.X); Put(q.X); p = q; Put(p.X);
        p = new Point { X = p.Y, Y = p.X }; Put(p.X); Put(p.Y);
        p = new Point { X = 5 }; Put(p.X); Put(p.Y);
        p = default; Put(p.X); p.Height = 9; Put(p.Height); p.Height += 2; Put(p.Y); p.Auto = 250; p.Auto += 10; Put(p.Auto);
        for (byte i = 0; i < 4; i++) {
            actors[i].Kind = i; actors[i].At = new Point(i, (short)(i * 10)); actors[i].Direction = (sbyte)-i; actors[i].Alive = i != 2;
        }
        int sum = 0; foreach (var a in actors) if (a.Alive) sum += a.At.Y + a.Direction; Put(sum);
        ref Actor third = ref actors[2]; third.At.X = 55; third.Alive = true; Put(actors[2].At.X); Put(actors[2].Alive);
        Move(ref actors[1], 7); Put(actors[1].At.X); Put(actors[1].At.Y); Put(actors[0].At.X); Put(actors[2].At.Y);
        actors[3] = actors[1]; Put(actors[3].At.X); Put(actors[3].Kind); Put(actors[3].Direction);
        actors[0].Data = Rom; Put(actors[0].Data[3]); actors[0].Think = Count; calls = 0; actors[0].Think(); actors[0].Think?.Invoke(); actors[1].Think?.Invoke(); Put(calls);
        Make(out Point made, 8); Put(made.Sum()); Make(out point, 1); Put(point.Y);
        actors[1] = new Actor { Kind = 9, At = new Point { X = 1, Y = 2 } }; Put(actors[1].Kind); Put(actors[1].At.Y); Put(actors[1].Alive);
        Put(Larger(actors[2], actors[1]));
    }

    static Box box;
    static Box[] boxes = new Box[3];
    static int Reads() { calls++; return 1; }
    static ref Box Pick() { calls++; return ref boxes[1]; }

    static void Properties() {
        Mark(78);
        Box.Camera = 7;
        box.At = new Point(5, -6);
        for (short x = -700; x < 5000; x += 1111) {
            box.X = x; box.Small = (byte)x; boxes[1] = box;
            Put(box.Whole); Put(box.FromCamera); Put(box.Cut); Put(box.Far); Put(!box.Far); Put(box.Nested); Put(box.Side); Put(box.Big); Put(box.Self());
            Put(box.Unsigned - 300 < 0); Put(box.Whole * 3 - box.Whole / 2); Put(-box.Whole >> 1); Put(box.Unsigned << 4 >> 2);
            ref Box r = ref boxes[1]; Put(r.Whole); Put(r.FromCamera);
            Box copy = boxes[1]; copy.X++; Put(copy.Whole); Put(boxes[1].Far ? 1 : 2);
            Put(Through(in box));
        }
        Put(Box.Doubled);
        calls = 0; Put(boxes[Reads()].FromCamera); Put(Pick().Whole); Put(calls);
    }
    static int Through(in Box b) => b.Whole + b.Cut;

    static void Move(ref Actor actor, short by) { actor.At.X += by; actor.At.Y -= by; }
    static void Make(out Point p, short n) { p = new Point(n, (short)(n * 2)); }
    static int Larger(in Actor a, in Actor b) => a.At.X > b.At.X ? a.At.X : b.At.X;
    static void Count() => calls++;

    static void Flow() {
        Mark(6);
        int n = 0;
        for (int i = 0; i < 10; i++) { if (i == 3) continue; if (i == 8) break; n += i; } Put(n);
        n = 0; while (n < 50) n += 7; Put(n);
        do { n--; } while (n > 40); Put(n);
        for (int i = 0, j = 10; i < j; i++, j--) n += j - i; Put(n);
        for (byte i = 250; i != 2; i++) n++; Put(n);
        for (sbyte i = 3; i >= -3; i--) n += i * 2 + 1; Put(n);
        for (ushort i = 65530; i > 65520; i--) n++; Put(n);
        for (int i = 0; i < 6; i++) Put(Choose(i));
        Put(Name(Color3.Red)); Put(Name(Color3.Blue)); Put(Name((Color3)9));
        Put(u8 switch { < 10 => 1, >= 10 and < 200 => 2, 200 => 3, _ => 4 }); Put(s8 switch { < 0 => -1, 0 => 0, _ => 1 });
        Put(n > 5 ? n > 1000 ? 1 : 2 : 3); Put(u8 > 100 ? s8 : s16);
        switch (u16) { case 50000: Put(1); break; case 1: Put(2); break; default: Put(3); break; }
        switch (s16) { case -1000: Put(1); break; default: Put(3); break; }
        { int inner = 4; Put(inner); } { byte inner = 5; Put(inner); }
    }

    static int Choose(int i) {
        switch (i) {
            case 0: return 10;
            case 1:
            case 2: i += 5; break;
            case 4: for (int k = 0; k < 3; k++) { if (k == 1) break; i++; } break;
            default: i = -i; break;
        }
        return i;
    }

    const bool Off = false, On = true;

    static int LeavesOut() { // code that the translator removes must not take anything else with it
        Put(On ? s16 : u16); Put(Off ? 1 : s8); Put((Off ? s16 : u16) / 7 > 100); Put(On && s16 < 0); Put(Off || u8 > 300); Put(!(Off && Square(3) > 1) ? 4 : 5);
        if (Off && Square(2) > 1) Put(1); else Put(2);
        if (On || Square(2) > 1) { int inner = s16; Put(inner); }
        if (Off) return 1;
        while (Off) Put(3);
        do Put(4); while (Off);
        for (int i = 0; Off; i++) Put(5);
        calls = 0; int unread = CountCalls(); unread = CountCalls(); unread += CountCalls(); unread++; Put(calls);
        int sum = 0; for (int i = 0, steps = 0; i < 5; i++, steps++) { if (i == 3) continue; sum += i; } Put(sum);
        if (Off && Parse(out var parsed)) Put(6); parsed = 8; Put(parsed);
        while (On) { if (++sum > 20) break; } Put(sum);
        switch (u8) { case 1: return 1; default: sum++; break; }
        while (true) { sum++; if (sum > 30) return Later(); }
        int Later() => sumOfLater + 1;
    }

    static int sumOfLater = 41;
    static int CountCalls() => ++calls;
    static bool Parse(out int value) { value = 1; return true; }

    static int Name(Color3 c) => c switch { Color3.Red => 100, Color3.Green => 200, Color3.Blue => 300, _ => 0 };

    static void Functions() {
        Mark(7);
        Put(Fibonacci(10)); calls = 0; action = Count; action(); action(); Put(calls); action = null; Put(action == null); action?.Invoke(); Put(calls);
        function = Square; Put(function(12)); function = x => x + 1000; Put(function(1)); action = () => calls = 99; action(); Put(calls); Put(action != null);
        int a = 1, b = 2; Swap(ref a, ref b); Put(a); Put(b); Divide(47, 5, out var q, out int r); Put(q); Put(r); Divide(9, 2, out _, out r); Put(r);
        Put(Defaults(1)); Put(Defaults(1, b: 7)); Put(Defaults(c: 3, a: 2)); Put(ManyArguments(1, 2, 3, 4, 5, 6)); Put(ReturnsByte(300)); Put(ReturnsSByte(200));
        Element(2) = 123; Put(ram[2]);
    }

    static int Fibonacci(int n) => n < 2 ? n : Fibonacci(n - 1) + Fibonacci(n - 2);
    static void Swap(ref int a, ref int b) { int t = a; a = b; b = t; }
    static void Divide(int a, int b, out int quotient, out int rest) { quotient = a / b; rest = a % b; }
    static int Defaults(int a, int b = 10, byte c = 100) => a + b + c;
    static int ManyArguments(byte a, short b, sbyte c, ushort d, int e, byte f) => a + b * 2 + c * 4 + d * 8 + e * 16 + f * 32;
    static byte ReturnsByte(int v) => (byte)v;
    static sbyte ReturnsSByte(int v) => (sbyte)v;
    static ref byte Element(int i) => ref ram[i];

    // A reference that is used again after nested calls. The optimizer of PVSnesLib lost a half of its address, see RomBuilder.SeparateStackAddresses.
    static Body[] areas = new Body[2];
    static Body moving;
    static byte area;
    static long leftover;
    static void NestedCalls() {
        areas[1].Place(300, 0, 200, 16);
        moving.Place(290, 7, 16, 16);
        area = 1;
        for (int i = 0; i < 3; i++) { leftover = FillStack(i); MoveInside(); }
        Put(moving.X); Put(moving.Y); Put(leftover);
    }
    static void MoveInside() {
        ref Body next = ref areas[area];
        ref Body body = ref moving;
        body.X.MoveTowards((short)Math.Clamp(body.X, next.X + 20, next.X + 180 - body.Width), 5);
    }
    // Leaves values on the stack that are no addresses
    static long FillStack(int n) {
        long a = 0x55555555, b = a + n, c = b + n, d = c + n, e = d + n;
        return a + b - c + d - e;
    }

    static void LongMath() {
        Mark(8);
        long a = wide, b = -3; Put(a); Put(a + 1); Put(a * 3); Put(a / 7); Put(a % 7); Put(b); Put(a * b); Put(a - 200000); Put(a >> 4); Put(a << 2);
        Put(a > 99999); Put(a < b); Put(b < 0); Put(b < a); Put(a == 100000); long c = s16; Put(c); c = u16; Put(c); c = u8; Put(c); Put((int)(a >> 8)); Put((byte)a);
        Put((long)s16 * u16 / 1000); c = 0; for (int i = 0; i < 20; i++) c += 5000; Put(c); Put(c / 1000 == 100); ulong u = 3000000000; Put((long)(u / 1000)); Put((long)(u >> 16)); Put(-b); wide += 70000; Put(wide); wide++; Put(wide); Put(b / 2); Put((b * 1000) >> 3);
    }

    static void Library() {
        Mark(9);
        NestedCalls();
        Put(Math.Min(s16, u8)); Put(Math.Max(s16, s8)); Put(Math.Abs(s16)); Put(Math.Clamp(300, 0, 255)); Put(Math.Min(u16, (ushort)40000)); Put(Math.Max(u8, (byte)3));
        for (int a = 0; a < 256; a += 37) { Put(Fixed.Sin((byte)a)); Put(Fixed.Cos((byte)a)); Put(Fixed.CircleX(200, (byte)a)); }
        Put(Fixed.ToPixels(-17)); Put(Fixed.FromPixels(-3)); Put(Sprites.Frame16(9)); Put(Sprites.Frame32(5));
        Animation walk = default; walk.Play(4, 3, 2); for (int i = 0; i < 8; i++) Put(walk.Tick());
        Body one = new Body { X = 10, Y = 10, Width = 16, Height = 16 }, two = new Body { X = 18, Y = 12, Width = 8, Height = 8 };
        Put(one.Overlaps(two)); two.X = 26; Put(one.Overlaps(two)); two.X = 25; Put(two.Overlaps(one)); two.Y = -200; Put(one.Overlaps(two)); two.X = -3; two.Y = 2; Put(one.Overlaps(two));
        two.Width = 255; Put(two.Overlaps(-20, 0, 18, 30)); Put(two.Overlaps(-20, 0, 17, 30)); Put(two.Overlaps(200, 0, 300, 30));
    }
}
