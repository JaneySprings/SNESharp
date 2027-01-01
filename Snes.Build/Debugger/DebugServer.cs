using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using DotNet.Debugging.Protocol;
using DotNet.Debugging.Protocol.Models;

namespace Snes.Build.Debugger;

/// <summary>
/// "snesc run --debug": lets an editor debug the C# code of a game. It speaks the Debug Adapter Protocol on a port, where
/// Visual Studio Code finds it with "debugServer" in launch.json.
/// </summary>
internal sealed partial class DebugServer {
    private const int DefaultPort = 4711;
    private const int ThreadId = 1; // the console has one processor

    private readonly string rom;
    private readonly string emulator;
    private readonly DebugInfo info;
    private readonly ProtocolEndpoint protocol;
    private readonly object gate = new();
    private readonly Dictionary<string, List<Stop>> breakpoints = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Func<IEnumerable<(string Name, Value Value)>>> handles = [];
    private Target? target;
    private Values? values;
    private List<Frame>? stack; // null while the game runs
    private bool justMyCode = true;
    private bool stopAtEntry;
    private int lastId;

    private sealed class Stop {
        public int Id;
        public int Address;
        public string? Condition, HitCondition, Message;
        public int Hits;
    }

    public static int Run(Options options, string rom, string emulator) {
        var info = DebugInfo.Read(rom);
        var port = int.TryParse(options.Get("debug"), out var p) ? p : DefaultPort;
        using var listener = new TcpListener(IPAddress.Loopback, port);
        try { listener.Start(); } catch (SocketException) { throw new BuildError($"port {port} is in use. Is another game being debugged?"); }
        // The editor waits for this text, see .vscode/tasks.json.
        Console.WriteLine($"  Waiting for the editor on port {((IPEndPoint)listener.LocalEndpoint).Port}");
        var accept = listener.AcceptTcpClientAsync();
        if (!accept.Wait(TimeSpan.FromMinutes(1))) throw new BuildError("no editor has connected");
        listener.Stop();
        using var client = accept.Result;
        client.NoDelay = true;
        var server = new DebugServer(client.GetStream(), info, rom, emulator);
        server.protocol.RunAsync().GetAwaiter().GetResult();
        server.target?.Dispose();
        return 0;
    }

    private DebugServer(Stream stream, DebugInfo info, string rom, string emulator) {
        (this.info, this.rom, this.emulator) = (info, rom, emulator);
        protocol = new ProtocolEndpoint(stream, stream);
        Handle<InitializeArguments, InitializeResponse>(_ => new() {
            SupportsConfigurationDoneRequest = true, SupportsConditionalBreakpoints = true, SupportsHitConditionalBreakpoints = true,
            SupportsLogPoints = true, SupportsEvaluateForHovers = true, SupportsSetVariable = true, SupportsTerminateRequest = true,
        });
        Handle<LaunchArguments, LaunchResponse>(Launch);
        Handle<AttachArguments, AttachResponse>(_ => throw new BuildError("a running game cannot be attached to. Use \"request\": \"launch\"."));
        Handle<SetBreakpointsArguments, SetBreakpointsResponse>(SetBreakpoints);
        Handle<SetFunctionBreakpointsArguments, SetFunctionBreakpointsResponse>(_ => new());
        Handle<SetExceptionBreakpointsArguments, SetExceptionBreakpointsResponse>(_ => new());
        Handle<ConfigurationDoneArguments, ConfigurationDoneResponse>(_ => {
            foreach (var stop in breakpoints.Values.SelectMany(b => b)) target!.Send($"break {stop.Address}");
            target!.Send(stopAtEntry ? "step in 0 0 0 0 1" : "go");
            return new();
        });
        Handle<ContinueArguments, ContinueResponse>(_ => { Resume("go"); return new() { AllThreadsContinued = true }; });
        Handle<PauseArguments, PauseResponse>(_ => {
            // The game can only be looked at between two statements, so this stops at the next one.
            if (stack == null) target?.Send($"step in 0 0 0 0 {(justMyCode ? 1 : 0)}");
            return new();
        });
        Handle<NextArguments, NextResponse>(_ => { Step("over"); return new(); });
        Handle<StepInArguments, StepInResponse>(_ => { Step("in"); return new(); });
        Handle<StepOutArguments, StepOutResponse>(_ => { Step("out"); return new(); });
        Handle<ThreadsArguments, ThreadsResponse>(_ => new() { Threads = [new() { Id = ThreadId, Name = "65816" }] });
        Handle<StackTraceArguments, StackTraceResponse>(StackTrace);
        Handle<ScopesArguments, ScopesResponse>(Scopes);
        Handle<VariablesArguments, VariablesResponse>(a => new() { Variables = Handles(a.VariablesReference).Select(v => Describe(v.Name, v.Value)).ToList() });
        Handle<SetVariableArguments, SetVariableResponse>(SetVariable);
        Handle<EvaluateArguments, EvaluateResponse>(a => {
            var result = Running().Evaluate(a.Expression, FrameOf(a.FrameId));
            return new() { Result = values!.Format(result), Type = values.TypeName(result.Type), VariablesReference = Reference(result) };
        });
        Handle<TerminateArguments, TerminateResponse>(_ => { target?.Dispose(); return new(); });
        Handle<DisconnectArguments, DisconnectResponse>(_ => { target?.Dispose(); return new(); });
    }

    /// <summary>Requests come one at a time; the emulator's messages wait for them.</summary>
    private void Handle<TArguments, TResponse>(Func<TArguments, TResponse> handler) where TArguments : RequestArguments, new() where TResponse : class =>
        protocol.AddRequestHandler<TArguments, TResponse>(a => {
            try { lock (gate) return handler(a); } catch (BuildError e) { throw new ProtocolException(e.Message); }
        });

    // ------------------------------------------------------------------ the game

    private LaunchResponse Launch(LaunchArguments arguments) {
        bool Setting(string name, bool fallback) => arguments.ConfigurationProperties.TryGetValue(name, out var v) ? v.ToString().Equals("true", StringComparison.OrdinalIgnoreCase) : fallback;
        justMyCode = Setting("justMyCode", true);
        stopAtEntry = Setting("stopAtEntry", false);
        target = new Target(emulator, rom, info, IsUser, Setting("headless", false));
        values = new Values(info, target);
        // Not on the thread that raises the event: it is the one that receives the memory which OnStopped asks for.
        target.Stopped += (reason, address, pointer) => Task.Run(() => { lock (gate) OnStopped(reason, address, pointer); });
        target.Exited += () => {
            protocol.SendEvent(new ExitedEvent());
            protocol.SendEvent(new TerminatedEvent());
        };
        protocol.SendEvent(new ThreadEvent { Reason = ThreadEventReason.Started, ThreadId = ThreadId });
        Output($"Playing {Path.GetFileName(rom)}");
        protocol.SendEvent(new InitializedEvent());
        return new();
    }

    private void Output(string text) => protocol.SendEvent(new OutputEvent { Category = OutputCategory.Console, Output = text + "\n" });

    /// <summary>The engine is compiled into each game from the folder of the package.</summary>
    private bool IsUser(DebugInfo.Function function) => !info.Files[function.File].Contains("/snes.sdk/", StringComparison.OrdinalIgnoreCase);

    private void OnStopped(string reason, int address, int pointer) {
        List<Frame> frames;
        try { frames = values!.Stack(address, pointer); } catch (BuildError) { return; } // closed in the meantime
        var here = breakpoints.Values.SelectMany(b => b).Where(b => b.Address == address).ToList();
        var hit = here.Where(b => IsHit(b, frames[0])).ToList();
        if (reason == "breakpoint" && hit.Count == 0) { target!.Send("go"); return; }
        stack = frames;
        handles.Clear();
        protocol.SendEvent(new StoppedEvent {
            Reason = hit.Count > 0 ? StoppedReason.Breakpoint : StoppedReason.Step, ThreadId = ThreadId, AllThreadsStopped = true,
            HitBreakpointIds = hit.Count > 0 ? hit.Select(b => b.Id).ToList() : null,
        });
    }

    private bool IsHit(Stop stop, Frame frame) {
        try {
            if (!string.IsNullOrWhiteSpace(stop.Condition) && values!.Number(values.Evaluate(stop.Condition, frame)) == 0) return false;
        } catch (BuildError e) {
            Output($"The condition '{stop.Condition}' cannot be evaluated: {e.Message}");
            return true;
        }
        stop.Hits++;
        if (!string.IsNullOrWhiteSpace(stop.HitCondition)) {
            var m = HitCount().Match(stop.HitCondition);
            var n = m.Success ? int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
            if (!(m.Groups[1].Value switch { ">" => stop.Hits > n, ">=" => stop.Hits >= n, "<" => stop.Hits < n, "<=" => stop.Hits <= n, "%" => n > 0 && stop.Hits % n == 0, _ => stop.Hits == n })) return false;
        }
        if (string.IsNullOrEmpty(stop.Message)) return true;
        Output(Placeholder().Replace(stop.Message, m => {
            try { return values!.Format(values.Evaluate(m.Groups[1].Value, frame)); } catch (BuildError e) { return $"<{e.Message}>"; }
        }));
        return false;
    }

    private void Resume(string command) {
        if (stack == null) return;
        stack = null;
        target!.Send(command);
    }

    private void Step(string mode) {
        if (stack is not { Count: > 0 } frames) return;
        var (top, user) = (frames[0], justMyCode ? 1 : 0);
        // Only functions on the stack can be the end of "over" and "out", so the emulator looks at nothing else. The
        // exception: the SDK called this function. Then the next own statement may be anywhere.
        var everywhere = mode == "in" || justMyCode && (frames.Count == 1 || !IsUser(frames[1].Function));
        var ranges = everywhere ? "" : " " + string.Join(",", frames.Select(f => f.Function).Distinct().Select(f => $"{f.Address}-{f.End - 1}"));
        Resume($"step {mode} {top.Stack} {top.CallerStack} {top.Function.Address} {top.Function.End} {user}{ranges}");
    }

    // ------------------------------------------------------------------ breakpoints

    private SetBreakpointsResponse SetBreakpoints(SetBreakpointsArguments a) {
        var path = RealPath(a.Source.Path ?? "");
        var old = breakpoints.GetValueOrDefault(path) ?? [];
        var stops = breakpoints[path] = [];
        var response = new SetBreakpointsResponse();
        foreach (var wanted in a.Breakpoints ?? []) {
            var id = ++lastId;
            if (FindStatement(path, wanted.Line, wanted.Column) is not { } s) {
                response.Breakpoints.Add(new() { Id = id, Line = wanted.Line, Message = "There is no code for this line in the ROM. Code that nothing calls is left out." });
                continue;
            }
            stops.Add(new Stop { Id = id, Address = s.Address, Condition = wanted.Condition, HitCondition = wanted.HitCondition, Message = wanted.LogMessage });
            response.Breakpoints.Add(new() { Id = id, Verified = true, Line = s.Line, Column = s.Column, EndLine = s.EndLine, EndColumn = s.EndColumn, Source = a.Source });
        }
        if (target != null) {
            var active = breakpoints.Values.SelectMany(b => b).Select(b => b.Address).ToHashSet();
            foreach (var gone in old.Where(o => !active.Contains(o.Address))) target.Send($"clear {gone.Address}");
            foreach (var stop in stops) target.Send($"break {stop.Address}");
        }
        return response;
    }

    /// <summary>The editor and the compiler may name the same file through different symbolic links.</summary>
    private static string RealPath(string path) {
        path = Path.GetFullPath(path);
        if (Path.GetDirectoryName(path) is not { } folder) return path;
        path = Path.Combine(RealPath(folder), Path.GetFileName(path));
        try { return new FileInfo(path).ResolveLinkTarget(returnFinalTarget: true)?.FullName is { } real ? RealPath(real) : path; } catch (IOException) { return path; }
    }

    private DebugInfo.Statement? FindStatement(string path, int line, int? column) {
        var file = info.Files.FindIndex(f => RealPath(f).Equals(path, StringComparison.OrdinalIgnoreCase));
        var functions = info.Functions.Where(f => f.File == file && f.FromLine <= line && line <= f.ToLine).ToList();
        // A line can hold a statement and a lambda in it. The statement is meant, unless the editor names a column.
        var here = functions.SelectMany(f => f.Statements).Where(s => s.Line == line).OrderBy(s => s.Column).ToList();
        if (here.Count > 0) return here.LastOrDefault(s => s.Column <= column && (column < s.EndColumn || s.EndLine > line)) ?? here.Find(s => s.Column > column) ?? here[0];
        // Otherwise the statement that goes on here, or the next one. Local functions are inside of others: take the shortest.
        var rest = functions.MinBy(f => f.ToLine - f.FromLine)?.Statements.Where(s => s.EndLine >= line).ToList() ?? [];
        return rest.Where(s => s.Line < line).MaxBy(s => s.Line) ?? rest.MinBy(s => (s.Line, s.Column));
    }

    // ------------------------------------------------------------------ looking at the game

    private Values Running() => stack != null ? values! : throw new BuildError("the game is running");

    private Frame? FrameOf(int? id) => stack == null || stack.Count == 0 ? null : stack[Math.Clamp((id ?? 1) - 1, 0, stack.Count - 1)];

    private StackTraceResponse StackTrace(StackTraceArguments a) {
        var frames = stack ?? [];
        return new() {
            TotalFrames = frames.Count,
            StackFrames = frames.Select((f, i) => new StackFrame {
                Id = i + 1, Name = f.Function.FullName, Line = f.Statement.Line, Column = f.Statement.Column, EndLine = f.Statement.EndLine, EndColumn = f.Statement.EndColumn,
                Source = new() { Name = Path.GetFileName(info.Files[f.Function.File]), Path = info.Files[f.Function.File] },
                PresentationHint = IsUser(f.Function) ? StackFramePresentationHint.Normal : StackFramePresentationHint.Subtle,
            }).Skip(a.StartFrame ?? 0).Take(a.Levels is > 0 and var n ? n : int.MaxValue).ToList(),
        };
    }

    private ScopesResponse Scopes(ScopesArguments a) {
        var v = Running();
        var frame = FrameOf(a.FrameId)!;
        var owner = frame.Function.Owner;
        var response = new ScopesResponse();
        response.Scopes.Add(new() { Name = "Locals", PresentationHint = ScopePresentationHint.Locals, VariablesReference = Add(() => v.Locals(frame)) });
        if (v.Statics(owner).Any()) response.Scopes.Add(new() { Name = $"Fields of {owner}", VariablesReference = Add(() => v.Statics(owner)) });
        // One entry for each other class, which opens to its fields.
        var others = Add(() => v.Owners.Where(o => o != owner).Select(o => (o, new Value("class", 0, 0))));
        response.Scopes.Add(new() { Name = "Other static fields", VariablesReference = others, Expensive = true });
        return response;
    }

    private int Add(Func<IEnumerable<(string, Value)>> content) {
        handles.Add(content);
        return handles.Count;
    }

    private IEnumerable<(string Name, Value Value)> Handles(int reference) {
        Running();
        return reference > 0 && reference <= handles.Count ? handles[reference - 1]() : [];
    }

    private int Reference(Value value) => values!.HasChildren(value) ? Add(() => values.Children(value)) : 0;

    private Variable Describe(string name, Value value) => value.Type == "class"
        ? new() { Name = name, VariablesReference = Add(() => values!.Statics(name)) }
        : new() { Name = name, Value = values!.Format(value), Type = values.TypeName(value.Type), VariablesReference = Reference(value) };

    private SetVariableResponse SetVariable(SetVariableArguments a) {
        var v = Running();
        if (Handles(a.VariablesReference).LastOrDefault(x => x.Name == a.Name) is not { Value: { } place }) throw new BuildError($"there is no variable '{a.Name}'");
        v.Assign(place, v.Number(v.Evaluate(a.Value, FrameOf(1))));
        return new() { Value = v.Format(place), Type = v.TypeName(place.Type) };
    }

    [GeneratedRegex(@"^\s*(>=|<=|==|=|>|<|%)?\s*(\d+)\s*$")] private static partial Regex HitCount();
    [GeneratedRegex(@"\{([^{}]+)\}")] private static partial Regex Placeholder();
}
