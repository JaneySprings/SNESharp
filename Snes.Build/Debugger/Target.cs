using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Snes.Build.Debugger;

/// <summary>The game in the emulator: Mesen runs debugger.lua, which connects to this class.</summary>
internal sealed class Target : IDisposable {
    private readonly BlockingCollection<string> answers = [];
    private readonly string folder = Directory.CreateTempSubdirectory("snesc").FullName;
    private readonly Process process;
    private readonly StreamWriter writer;

    /// <summary>Reason, address of the statement, stack pointer.</summary>
    public event Action<string, int, int>? Stopped;
    public event Action? Exited;

    public Target(string emulator, string rom, DebugInfo info, Func<DebugInfo.Function, bool> isUser, bool headless) {
        if (!Path.GetFileName(emulator).StartsWith("Mesen", StringComparison.OrdinalIgnoreCase)) throw new BuildError("debugging needs the Mesen emulator", emulator);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        var statements = info.Functions.SelectMany(f => f.Statements.Select(s => (s.Address, User: isUser(f)))).OrderBy(s => s.Address).ToList();
        using var resource = new StreamReader(typeof(Target).Assembly.GetManifestResourceStream("debugger.lua")!);
        var script = Path.Combine(folder, "debugger.lua");
        File.WriteAllText(script, resource.ReadToEnd().Replace("PORT, LINES, FIRST, LAST, RESET", string.Create(CultureInfo.InvariantCulture,
            $"{((IPEndPoint)listener.LocalEndpoint).Port}, {{{string.Join(",", statements.DistinctBy(s => s.Address).Select(s => $"[{s.Address}]={(s.User ? 1 : 2)}"))}}}, {statements[0].Address}, {statements[^1].Address}, {(headless ? "false" : "true")}")));

        // The settings hold for this run only.
        string[] settings = ["--doNotSaveSettings", "--debug.scriptWindow.allowIoOsAccess=true", "--debug.scriptWindow.allowNetworkAccess=true"];
        var start = Emulator.Command(emulator, headless ? ["--testrunner", .. settings, "--timeout=600", script, rom] : [.. settings, rom, script]);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        process = Process.Start(start)!;
        process.OutputDataReceived += (_, _) => { };
        process.ErrorDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var accept = listener.AcceptTcpClientAsync();
        for (var i = 0; !accept.Wait(100); i++) {
            if (process.HasExited) { Clean(); throw new BuildError($"the emulator stopped (code {process.ExitCode}) before the game began"); }
            if (i == 300) { Dispose(); throw new BuildError("the emulator does not answer"); }
        }
        var client = accept.Result;
        client.NoDelay = true;
        writer = new StreamWriter(client.GetStream(), new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        var reader = new StreamReader(client.GetStream(), Encoding.UTF8);
        new System.Threading.Thread(() => Listen(reader)) { IsBackground = true }.Start();
        Answer(); // hello
    }

    private void Listen(StreamReader reader) {
        try {
            while (reader.ReadLine() is { } line) {
                var p = line.Split(' ');
                if (p[0] == "stopped") Stopped?.Invoke(p[1], int.Parse(p[2], CultureInfo.InvariantCulture), int.Parse(p[3], CultureInfo.InvariantCulture));
                else answers.Add(line);
            }
        } catch (IOException) { }
        answers.CompleteAdding();
        Exited?.Invoke();
    }

    private string Answer() {
        try {
            if (answers.TryTake(out var answer, 10_000)) return answer;
        } catch (InvalidOperationException) { }
        throw new BuildError("the emulator does not answer");
    }

    public void Send(string command) {
        try {
            lock (writer) writer.WriteLine(command);
        } catch (Exception e) when (e is IOException or ObjectDisposedException) { } // the emulator was closed; Listen tells it
    }

    public byte[] Read(int address, int count) {
        Send($"read {address} {count}");
        return Convert.FromHexString(Answer());
    }

    public void Write(int address, byte[] bytes) {
        for (var i = 0; i < bytes.Length; i++) Send($"write {address + i} {bytes[i]}");
    }

    public void Dispose() {
        try {
            if (!process.HasExited) process.Kill();
            process.WaitForExit(5000);
        } catch (InvalidOperationException) { }
        Clean();
    }

    private void Clean() {
        try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
    }
}
