using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Snes.Tests;

/// <summary>The debugger, used as an editor uses it.</summary>
public class DebugTests {
    private const string Program = """
        static class Program {
            enum State : byte { Idle, Walking, Flying = 7 }
            [Flags] enum Doors : ushort { None = 0, Left = 1, Right = 2, Back = 0x100 }

            struct Point { public short X; public sbyte Y; }

            struct Enemy {
                public byte Life;
                public Point Position;
                public State State;
                public long Score;

                public void Hurt(byte damage, int push) {
                    Life -= damage; // in Hurt
                    Position.X += (short)push;
                }
            }

            const int Limit = 1000;
            static Enemy[] enemies = new Enemy[3];
            static byte[,] map = new byte[2, 3];
            [Ram(RamArea.Large)] static ushort[] big = new ushort[500];
            static readonly byte[] table = { 5, 6, 7 };
            static Doors doors = Doors.Left | Doors.Back;
            static string title = "Hello";
            static bool ready;
            static char letter = 'x';
            static ushort frames;
            static Action? callback;

            static void Main() => Game.Run(Start, Update);

            static void Start() {
                Screen.Start(Layers.Bg3); // first line
                for (byte i = 0; i < 3; i++) {
                    enemies[i].Life = (byte)(10 * i + 10);
                    enemies[i].Position.X = (short)(-100 * i);
                }
                enemies[1].State = State.Flying;
                enemies[1].Score = -100000;
                map[1, 2] = 9;
                big[321] = 54321;
                callback = Notify;
                ready = true; // end of Start
            }

            static void Update() {
                frames++;
                int sum = Sum(4); // recursion
                ref Enemy enemy = ref enemies[1];
                enemy.Hurt(3, sum); // a method of a struct
                callback!();
                foreach (byte entry in table) {
                    sum += entry; // in foreach
                }
                if (frames > Limit || doors == Doors.None) Never();
                Text.ClearRow(1); // code of the SDK
                int local = Twice(21);
                frames += (ushort)(local - 42); // after the local function
                int Twice(int number) {
                    return number * 2; // local function
                }
            } // end of Update

            static void Never() { ready = !ready; Text.Draw(1, 1, title); }

            static void Notify() {
                letter++; // in Notify
            }

            static int Sum(int n) {
                if (n == 0) return 0; // bottom
                int rest = Sum(n - 1);
                return rest + n; // on the way up
            }

            static void NotUsed() {
                ready = false; // nobody calls this
            }
        }
        """;

    private static void Debug(Action<DebugClient> test, string program = Program) => PackageTests.InNewProject(program, [], game => {
        Cli.Dotnet(game, "build");
        using var client = new DebugClient(game, Path.Combine(game, "Program.cs"));
        test(client);
    });

    private static (string, JsonObject) At(string text, string? name = null, string? value = null) => (text, name == null ? [] : new JsonObject { [name] = value });

    [Test]
    public void StepsThroughTheCode() => Debug(c => {
        var set = c.Start(true, At("first line"), At("nobody calls this"));
        Assert.That(set.AsArray().Select(b => (bool)b!["verified"]!), Is.EqualTo(new[] { true, false }));
        Assert.That(c.Stop(), Is.EqualTo("Program.Start: Screen.Start(Layers.Bg3); // first line"));
        // Into code of the SDK is over it, if only the own code is of interest.
        Assert.That(c.Go("stepIn"), Does.StartWith("Program.Start: for (byte i = 0"));

        c.SetBreakpoints(At("frames++"));
        Assert.That(c.Go("continue"), Is.EqualTo("Program.Update: frames++;"));
        Assert.That(c.Go("next"), Does.Contain("// recursion"));
        Assert.That(c.Go("next"), Does.Contain("ref Enemy enemy"));
        Assert.That(c.Go("next"), Does.Contain("enemy.Hurt"));
        Assert.That(c.Go("stepIn"), Is.EqualTo("Enemy.Hurt: Life -= damage; // in Hurt"));
        Assert.That(c.Go("stepOut"), Is.EqualTo("Program.Update: callback!();"));
        Assert.That(c.Go("stepIn"), Is.EqualTo("Program.Notify: letter++; // in Notify"));
        Assert.That(c.Frames().Select(f => (string)f!["name"]!).Take(3), Is.EqualTo(new[] { "Program.Notify", "Program.Update", "Game.Load" }));
        Assert.That(c.Go("next"), Is.EqualTo("Program.Notify: }"));
        Assert.That(c.Go("next"), Does.StartWith("Program.Update: foreach"));
        Assert.That(c.Go("next"), Does.Contain("// in foreach"));

        // The SDK calls Update, so leaving it ends at the next own statement: Update again, one frame later.
        c.SetBreakpoints();
        Assert.That(c.Go("stepOut"), Is.EqualTo("Program.Update: frames++;"));
        Assert.That(c.Evaluate("frames"), Is.EqualTo("1"));
    });

    [Test]
    public void StepsIntoTheSdk() => Debug(c => {
        c.Start(false, At("code of the SDK"));
        c.Stop();
        Assert.That(c.Go("stepIn"), Does.StartWith("Text.ClearRow: "));
        Assert.That(c.Go("stepOut"), Does.StartWith("Program.Update: int local"));
        Assert.That(c.Go("stepIn"), Does.StartWith("Program.Twice: "));
        Assert.That(c.Evaluate("number"), Is.EqualTo("21"));
        Assert.That(c.Go("next"), Does.StartWith("Program.Update: frames += "));
    });

    [Test]
    public void ShowsVariables() => Debug(c => {
        c.Start(true, At("in Hurt"));
        c.Stop();
        Assert.That(c.Variables(c.Scope(0)), Is.EqualTo(new Dictionary<string, string> { ["this"] = "{Enemy}", ["damage"] = "3", ["push"] = "10" }));
        Assert.That(c.Evaluate("Life"), Is.EqualTo("20"));
        Assert.That(c.Evaluate("this.Position.X"), Is.EqualTo("-100"));
        Assert.That(c.Evaluate("Score"), Is.EqualTo("-100000"));

        // The caller
        Assert.That(c.Variables(c.Scope(0, frame: 2)), Is.EqualTo(new Dictionary<string, string> { ["sum"] = "10", ["enemy"] = "{Enemy}", ["local"] = c.Evaluate("local", 2) }));
        Assert.That(c.Evaluate("enemy.State", 2), Is.EqualTo("Flying"));
        var fields = c.Variables(c.Scope(1, frame: 2));
        Assert.That(fields["doors"], Is.EqualTo("Left | Back"));
        Assert.That(fields["title"], Is.EqualTo("\"Hello\""));
        Assert.That(fields["ready"], Is.EqualTo("true"));
        Assert.That(fields["letter"], Is.EqualTo("120 'x'"));
        Assert.That(fields["callback"], Is.EqualTo("{Program.Notify}"));
        Assert.That(fields["enemies"], Is.EqualTo("{Enemy[3]}"));

        foreach (var (expression, value) in new[] {
            ("enemies[2].Life + 1", "31"), ("enemies[sum - 9].Life", "20"), ("map[1, 2]", "9"), ("big[321]", "54321"), ("table[2]", "7"), ("table.Length", "3"),
            ("sum > 5 && enemies[0].Life == 10", "true"), ("sum > 5 || enemies[9].Life == 1", "true"), ("frames < Limit ? 1 : 2", "1"), ("State.Walking", "Walking"),
            ("enemy.State == State.Flying", "true"), ("-sum * (2 + 0x10) % 7", "-5"), ("~sum & 0xFF", "245"), ("!ready", "false"), ("Game.Frame >= 0", "true"),
            ("enemies[2].Position.X", "-200"),
        }) Assert.That(c.Evaluate(expression, 2), Is.EqualTo(value), expression);
        Assert.That(c.Evaluate("nothing", 2), Does.StartWith("error: there is no variable 'nothing'"));
        Assert.That(c.Evaluate("enemies[3]", 2), Does.StartWith("error: the index 3 is outside"));
        Assert.That(c.Evaluate("Sum(3)", 2), Does.StartWith("error: "));
        Assert.That(c.Evaluate("sum +", 2), Does.StartWith("error: the expression is not complete"));

        // Changes reach the game.
        Assert.That((string)c.Request("setVariable", new() { ["variablesReference"] = c.Scope(0), ["name"] = "damage", ["value"] = "2 * 4" })["value"]!, Is.EqualTo("8"));
        Assert.That(c.Evaluate("Score = 70000"), Is.EqualTo("70000"));
        Assert.That(c.Evaluate("table[0] = 1", 2), Does.StartWith("error: this value is in the ROM"));
        c.Go("next");
        Assert.That(c.Evaluate("Life"), Is.EqualTo("12"));
    });

    [Test]
    public void StopsInRecursion() => Debug(c => {
        c.Start(true, At("// bottom", "condition", "n == 0"));
        c.Stop();
        Assert.That(c.Frames().Take(6).Select(f => (string)f!["name"]!), Is.EqualTo(Enumerable.Repeat("Program.Sum", 5).Append("Program.Update")));
        Assert.That(Enumerable.Range(1, 5).Select(i => c.Evaluate("n", i)), Is.EqualTo(new[] { "0", "1", "2", "3", "4" }));
        Assert.That(c.Go("stepOut"), Does.Contain("// on the way up"));
        Assert.That(c.Evaluate("n * 10 + rest"), Is.EqualTo("10"));
        // "Over" stays in this call, although the function runs again in the next frame.
        c.SetBreakpoints();
        Assert.That(c.Go("next"), Does.Contain("// on the way up"));
        Assert.That(c.Evaluate("n * 10 + rest"), Is.EqualTo("21"));
    });

    [Test]
    public void TopLevelStatementsAndLambdas() => Debug(c => {
        c.Start(true, At("Action twice"), At("number * 2"));
        Assert.That(c.Stop(), Is.EqualTo("Program.Main: Action twice = () => total += total; // on one line"));
        // The place inside of the line, as the editor sends it for a breakpoint at the lambda.
        c.Request("setBreakpoints", new() {
            ["source"] = new JsonObject { ["path"] = c.Source },
            ["breakpoints"] = new JsonArray(new JsonObject { ["line"] = c.Line("Action twice"), ["column"] = 22 }, new JsonObject { ["line"] = c.Line("number * 2") }),
        });
        c.Go("continue");
        Assert.That((string)c.Frames()[0]!["name"]!, Is.EqualTo("Program.Double"));
        Assert.That(c.Evaluate("number"), Is.EqualTo("21"));
        c.Go("continue");
        Assert.That(c.Frames().Take(2).Select(f => (string)f!["name"]!), Is.EqualTo(new[] { "Program.(lambda)", "Program.Update" }));
        Assert.That(c.Evaluate("total"), Is.EqualTo("42"));
        Assert.That(c.Go("next"), Does.Contain("if (x > 5)"));
        Assert.That(c.Evaluate("total"), Is.EqualTo("84"));
    }, """
        short x = 0;
        short total = 0;
        Action twice = () => total += total; // on one line
        Game.Run(Start, Update);

        void Start() => total = (short)Double(21);

        void Update() {
            twice();
            if (x > 5) x = 0;
            x++;
        }

        static int Double(int number) => number * 2;
        """);

    [Test]
    public void ConditionsMessagesAndPause() => Debug(c => {
        c.Start(true, At("in Notify", "logMessage", "letter {letter} in frame {frames}"), At("frames++", "hitCondition", "4"));
        Assert.That(c.Stop(), Does.Contain("frames++"));
        Assert.That(c.Evaluate("frames"), Is.EqualTo("3"));
        Assert.That(c.Output, Does.Contain("letter 120 'x' in frame 1\n").And.Contain("letter 122 'z' in frame 3\n").And.Not.Contain("in frame 4"));

        c.SetBreakpoints();
        c.Request("continue", new() { ["threadId"] = 1 });
        Assert.That(c.Evaluate("frames"), Does.StartWith("error: the game is running"));
        Thread.Sleep(300);
        Assert.That(c.Go("pause"), Does.StartWith("Program."));
        Assert.That(int.Parse(c.Evaluate("frames")), Is.GreaterThan(10));

        // Breakpoints can be set while the game runs.
        c.Request("continue", new() { ["threadId"] = 1 });
        c.SetBreakpoints(At("in foreach", "condition", "entry == 6"));
        c.Stop();
        Assert.That(c.Evaluate("entry"), Is.EqualTo("6"));
        // A long pause does not stop the script in the emulator.
        Thread.Sleep(3000);
        for (var i = 0; i < 300; i++) Assert.That(c.Evaluate("big[321]"), Is.EqualTo("54321"), $"after {i} reads");
        Assert.That(c.Go("next"), Does.StartWith("Program.Update: foreach"));
    });
}
