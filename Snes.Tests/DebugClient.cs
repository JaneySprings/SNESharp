using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using NUnit.Framework;

namespace Snes.Tests;

/// <summary>Plays the part of the editor: starts a game with --debug and speaks the Debug Adapter Protocol with it.</summary>
internal sealed class DebugClient : IDisposable {
    private readonly Process process;
    private readonly TcpClient connection;
    private readonly Stream stream;
    private readonly List<JsonObject> events = [];
    private int sequence;

    public string Source { get; }
    public string Output { get; private set; } = "";

    public DebugClient(string folder, string source) {
        Source = source;
        var info = new ProcessStartInfo("dotnet", ["run", "--no-build", "--", "--debug", "0"]) { WorkingDirectory = folder, RedirectStandardOutput = true };
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList()) info.Environment.Remove(name);
        info.Environment["SNES_EMULATOR"] = Path.Combine(Cli.Root, "tools/mesen/Mesen.app");
        info.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        process = Process.Start(info)!;
        var line = "";
        while (line != null && !line.Contains("on port ")) line = process.StandardOutput.ReadLine();
        Assert.That(line, Is.Not.Null, "the debug server did not start");
        connection = new TcpClient("127.0.0.1", int.Parse(line!.Split(' ')[^1]));
        connection.ReceiveTimeout = 12_000;
        stream = connection.GetStream();
    }

    /// <summary>The line (from 1) that contains a text, so that tests do not depend on line numbers.</summary>
    public int Line(string text) {
        var index = Array.FindIndex(File.ReadAllLines(Source), l => l.Contains(text));
        Assert.That(index, Is.GreaterThanOrEqualTo(0), $"no line with '{text}'");
        return index + 1;
    }

    /// <summary>Starts the game with breakpoints; each is the text of a line and a condition, hit count or message.</summary>
    public JsonNode Start(bool justMyCode, params (string Text, JsonObject More)[] breakpoints) {
        Request("initialize", new() { ["adapterID"] = "coreclr" });
        Request("launch", new() { ["headless"] = true, ["justMyCode"] = justMyCode });
        WaitFor("initialized");
        var result = SetBreakpoints(breakpoints);
        Request("configurationDone", []);
        return result;
    }

    public JsonNode SetBreakpoints(params (string Text, JsonObject More)[] breakpoints) => Request("setBreakpoints", new() {
        ["source"] = new JsonObject { ["path"] = Source },
        ["breakpoints"] = new JsonArray(breakpoints.Select(b => { b.More["line"] = Line(b.Text); return (JsonNode)b.More; }).ToArray()),
    })["breakpoints"]!;

    public JsonNode Request(string command, JsonObject arguments) {
        var response = Try(command, arguments);
        Assert.That((bool)response["success"]!, Is.True, $"{command}: {response["message"]}");
        return response["body"] ?? new JsonObject();
    }

    public JsonObject Try(string command, JsonObject arguments) {
        var number = ++sequence;
        var bytes = Encoding.UTF8.GetBytes(new JsonObject { ["seq"] = number, ["type"] = "request", ["command"] = command, ["arguments"] = arguments }.ToJsonString());
        stream.Write(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"));
        stream.Write(bytes);
        while (true) {
            var message = Receive();
            if ((string)message["type"]! == "response" && (int)message["request_seq"]! == number) return message;
            events.Add(message);
        }
    }

    public JsonObject WaitFor(string name) {
        while (true) {
            if (events.Find(e => (string?)e["event"] == name) is { } found) { events.Remove(found); return found; }
            events.Add(Receive());
        }
    }

    private JsonObject Receive() {
        var header = new StringBuilder();
        while (!header.ToString().EndsWith("\r\n\r\n")) header.Append((char)Math.Max(0, stream.ReadByte()));
        var content = new byte[int.Parse(header.ToString().Split(':')[1])];
        stream.ReadExactly(content);
        var message = (JsonObject)JsonNode.Parse(content)!;
        if ((string?)message["event"] == "output") Output += message["body"]!["output"];
        return message;
    }

    /// <summary>Runs on ("continue", "next", "stepIn", "stepOut") until the next stop, and returns the place as "Function: text of the line".</summary>
    public string Go(string command) {
        Request(command, new() { ["threadId"] = 1 });
        return Stop();
    }

    public string Stop() {
        WaitFor("stopped");
        var frames = Frames();
        Assert.That(frames, Is.Not.Empty, Output);
        return Place(frames[0]!);
    }

    public JsonArray Frames() => (JsonArray)Request("stackTrace", new() { ["threadId"] = 1 })["stackFrames"]!;

    public static string Place(JsonNode frame) => $"{frame["name"]}: {File.ReadAllLines((string)frame["source"]!["path"]!)[(int)frame["line"]! - 1].Trim()}";

    public string Evaluate(string expression, int frame = 1) {
        var response = Try("evaluate", new() { ["expression"] = expression, ["frameId"] = frame });
        return (bool)response["success"]! ? (string)response["body"]!["result"]! : "error: " + response["message"];
    }

    public Dictionary<string, string> Variables(int reference) => ((JsonArray)Request("variables", new() { ["variablesReference"] = reference })["variables"]!)
        .ToDictionary(v => (string)v!["name"]!, v => (string)v!["value"]!);

    public int Scope(int index, int frame = 1) => (int)Request("scopes", new() { ["frameId"] = frame })["scopes"]![index]!["variablesReference"]!;

    public void Dispose() {
        try { Try("disconnect", []); } catch (Exception e) when (e is IOException or EndOfStreamException) { }
        connection.Dispose();
        if (!process.WaitForExit(10_000)) process.Kill(entireProcessTree: true);
        process.Dispose();
    }
}
