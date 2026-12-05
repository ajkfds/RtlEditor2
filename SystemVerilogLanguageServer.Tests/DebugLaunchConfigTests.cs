using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace SystemVerilogLanguageServer.Tests;

/// <summary>
/// The "run the extension and debug the C# server at the same time" setup.
///
/// <para>
/// It is spread over four files that nothing links together: the two launch
/// configurations, the compound that joins them, the build task, and the
/// extension's connect budget. Every one of them can drift on its own, and each
/// failure mode is silent:
/// </para>
///
/// <list type="bullet">
/// <item>a launch config that points at the bare server runs code the extension
/// never uses, so a breakpoint in the wrapper is never hit;</item>
/// <item>a compound whose <c>stopAll</c> is true kills the extension host when
/// the C# session fails, which shows up as "the extension will not start" with
/// exit code 134 and no logs at all;</item>
/// <item>a build task that builds the wrong project leaves the debugger running
/// a stale assembly, so breakpoints do not match the source;</item>
/// <item>a connect budget shorter than a cold debug start makes the extension
/// silently fall back to spawning the bundled server - the session works, but
/// C# breakpoints never bind.</item>
/// </list>
///
/// <para>
/// These tests read the committed JSON/JS and check those properties, so a
/// future edit that breaks the pairing fails here instead of in a debug session.
/// </para>
/// </summary>
public sealed class DebugLaunchConfigTests
{
    /// <summary>The repository root, found by walking up from the test assembly.</summary>
    private static string RepoRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(directory))
        {
            if (File.Exists(Path.Combine(directory, "RtlEditor2.sln"))) return directory;
            directory = Path.GetDirectoryName(directory);
        }
        throw new InvalidOperationException("RtlEditor2.sln not found above " + AppContext.BaseDirectory);
    }

    private static string ExtensionDir() => Path.Combine(RepoRoot(), "RtlEditorVscodeExtension");

    /// <summary>Every launch file that defines the compound setup.</summary>
    public static IEnumerable<object[]> LaunchFiles()
    {
        yield return new object[] { Path.Combine(RepoRoot(), ".vscode", "launch.json"), false };
        yield return new object[] { Path.Combine(ExtensionDir(), ".vscode", "launch.json"), false };
        yield return new object[] { Path.Combine(RepoRoot(), "RtlEditor2.code-workspace"), true };
    }

    /// <summary>
    /// Parses the launch section of <paramref name="path"/>.
    /// </summary>
    /// <remarks>
    /// The caller owns the returned document: a JsonElement is only valid while
    /// its JsonDocument is alive, so disposing it here (the obvious-looking
    /// version) made every access throw ObjectDisposedException.
    /// </remarks>
    private static JsonDocument OpenLaunch(string path, bool isWorkspace, out JsonElement launch)
    {
        // Both files may carry comments, so strip them before parsing.
        string text = StripLineComments(File.ReadAllText(path));
        JsonDocument document = JsonDocument.Parse(text);
        launch = isWorkspace
            ? document.RootElement.GetProperty("launch")
            : document.RootElement;
        return document;
    }

    private static string StripLineComments(string text)
    {
        System.Text.StringBuilder sb = new();
        bool inString = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (inString)
            {
                sb.Append(c);
                if (c == '\\' && i + 1 < text.Length) { sb.Append(text[++i]); continue; }
                if (c == '"') inString = false;
                continue;
            }
            if (c == '"') { inString = true; sb.Append(c); continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                if (i < text.Length) sb.Append('\n');
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    /// <summary>
    /// Finds a configuration by name prefix.
    /// </summary>
    /// <remarks>
    /// The connect half is named "... [compound only]" in some files and without
    /// the suffix in others (VS Code truncates nothing, so the suffix is just a
    /// hint in the dropdown). Matching on the prefix keeps the tests about the
    /// pairing rather than about that cosmetic suffix.
    /// </remarks>
    private static JsonElement FindConfiguration(JsonElement launch, string name)
    {
        foreach (JsonElement configuration in launch.GetProperty("configurations").EnumerateArray())
        {
            if (!configuration.TryGetProperty("name", out JsonElement n)) continue;
            string actual = n.GetString() ?? string.Empty;
            if (actual == name || actual.StartsWith(name, StringComparison.Ordinal))
            {
                return configuration;
            }
        }
        throw new InvalidOperationException("launch configuration not found: " + name);
    }

    private const string ServerConfig = "Launch: SystemVerilog Language Server (C#)";
    private const string ConnectConfig = "Run Extension (connect to C# debug server)";

    /// <summary>
    /// The C# session must launch the <b>wrapper</b>, because that is the binary
    /// the extension spawns. Launching the bare server debugs a different code
    /// path than the one under test.
    /// </summary>
    [Theory]
    [MemberData(nameof(LaunchFiles))]
    public void ServerConfig_LaunchesTheWrapper(string path, bool isWorkspace)
    {
        using JsonDocument document = OpenLaunch(path, isWorkspace, out JsonElement launch);
        JsonElement config = FindConfiguration(launch, ServerConfig);

        string program = config.GetProperty("program").GetString() ?? string.Empty;
        Assert.Contains("SystemVerilogLanguageServerWrapper", program);
        Assert.EndsWith(".dll", program);
    }

    /// <summary>
    /// The C# session must listen on a port, and the extension must be told the
    /// same port. A mismatch means the extension never finds the server and
    /// quietly spawns its own copy.
    /// </summary>
    [Theory]
    [MemberData(nameof(LaunchFiles))]
    public void TheServerPortMatchesWhatTheExtensionConnectsTo(string path, bool isWorkspace)
    {
        using JsonDocument document = OpenLaunch(path, isWorkspace, out JsonElement launch);
        JsonElement server = FindConfiguration(launch, ServerConfig);
        JsonElement connect = FindConfiguration(launch, ConnectConfig);

        List<string> args = server.GetProperty("args").EnumerateArray()
            .Select(a => a.GetString() ?? string.Empty).ToList();
        int portIndex = args.IndexOf("--port");
        Assert.True(portIndex >= 0, "the server config must pass --port");
        string port = args[portIndex + 1];

        string extensionPort = connect.GetProperty("env").GetProperty("SVLSP_SERVER_PORT").GetString()
            ?? string.Empty;
        Assert.Equal(port, extensionPort);
    }

    /// <summary>
    /// <c>stopAll</c> must stay false. With true, a failure of the C# session
    /// (a port already in use, a detached debugger) also kills the extension
    /// host, which then exits with code 134 <b>before any extension code runs</b>
    /// - no exthost folder, nothing in the logs, and it looks like the extension
    /// is broken.
    /// </summary>
    [Theory]
    [MemberData(nameof(LaunchFiles))]
    public void TheCompoundDoesNotStopTheExtensionHostWhenTheServerFails(string path, bool isWorkspace)
    {
        using JsonDocument document = OpenLaunch(path, isWorkspace, out JsonElement launch);

        JsonElement compound = launch.GetProperty("compounds").EnumerateArray()
            .First(c => c.GetProperty("name").GetString() == "Extension + Language Server");

        bool stopAll = compound.TryGetProperty("stopAll", out JsonElement value) && value.GetBoolean();
        Assert.False(stopAll, "stopAll must be false or a failing C# session kills the extension host");

        // and it must actually pair the two halves
        List<string> members = compound.GetProperty("configurations").EnumerateArray()
            .Select(c => c.GetString() ?? string.Empty).ToList();
        Assert.Contains(ServerConfig, members);
        Assert.Contains(members, m => m.StartsWith(ConnectConfig, StringComparison.Ordinal));
    }

    /// <summary>
    /// The connect half must not be offered as a standalone default: on its own
    /// it waits, then spawns the bundled server, so C# breakpoints never bind.
    /// </summary>
    [Theory]
    [MemberData(nameof(LaunchFiles))]
    public void TheConnectHalfIsMarkedAsCompoundOnly(string path, bool isWorkspace)
    {
        using JsonDocument document = OpenLaunch(path, isWorkspace, out JsonElement launch);

        JsonElement connect = launch.GetProperty("configurations").EnumerateArray()
            .First(c => (c.GetProperty("name").GetString() ?? string.Empty).StartsWith(ConnectConfig));

        // The name or its comment must warn; the name is the part that is
        // visible in the dropdown.
        string name = connect.GetProperty("name").GetString() ?? string.Empty;
        Assert.Contains("compound", name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The build task must build the wrapper (which builds the server it
    /// references). Building only the server leaves the debugger running a stale
    /// wrapper, so breakpoints do not match the source.
    /// </summary>
    [Theory]
    [InlineData("tasks.json")]
    [InlineData("ext-tasks.json")]
    public void BuildServerTask_BuildsTheWrapper(string which)
    {
        string path = which == "tasks.json"
            ? Path.Combine(RepoRoot(), ".vscode", "tasks.json")
            : Path.Combine(ExtensionDir(), ".vscode", "tasks.json");

        string text = StripLineComments(File.ReadAllText(path));
        using JsonDocument document = JsonDocument.Parse(text);

        JsonElement task = document.RootElement.GetProperty("tasks").EnumerateArray()
            .First(t => t.GetProperty("label").GetString() == "build-server");

        List<string> args = task.GetProperty("args").EnumerateArray()
            .Select(a => a.GetString() ?? string.Empty).ToList();
        string project = string.Join(" ", args);

        Assert.Contains("SystemVerilogLanguageServerWrapper", project);
        Assert.DoesNotContain("SystemVerilogLanguageServer/SystemVerilogLanguageServer.csproj", project);
    }

    // ------------------------------------------------------------------
    // Visual Studio as the C# host
    // ------------------------------------------------------------------

    private static string WrapperDir() => Path.Combine(RepoRoot(), "SystemVerilogLanguageServerWrapper");

    /// <summary>
    /// Visual Studio needs a launch profile that starts the wrapper with the
    /// debug port, otherwise F5 there runs the stdio transport and the VS Code
    /// extension can never connect to it.
    /// </summary>
    [Fact]
    public void VisualStudio_HasAProfileThatOpensTheDebugPort()
    {
        string path = Path.Combine(WrapperDir(), "Properties", "launchSettings.json");
        Assert.True(File.Exists(path),
            "missing " + path + ": Visual Studio cannot start the wrapper on the debug port without it");

        using JsonDocument document = JsonDocument.Parse(StripLineComments(File.ReadAllText(path)));
        JsonElement profiles = document.RootElement.GetProperty("profiles");

        JsonElement? debugProfile = null;
        foreach (JsonProperty profile in profiles.EnumerateObject())
        {
            if (!profile.Value.TryGetProperty("commandLineArgs", out JsonElement args)) continue;
            if ((args.GetString() ?? string.Empty).Contains("--port", StringComparison.Ordinal))
            {
                debugProfile = profile.Value;
                break;
            }
        }

        Assert.True(debugProfile.HasValue,
            "no launch profile passes --port, so F5 in Visual Studio would use stdio and the " +
            "VS Code extension could not connect to it");

        // and the port it uses must be the one the extension connects to
        int expected = ExtensionDebugPort();
        string commandLine = debugProfile!.Value.GetProperty("commandLineArgs").GetString() ?? string.Empty;
        Assert.Contains(expected.ToString(), commandLine);
    }

    /// <summary>
    /// A launch profile without <c>commandLineArgs</c> must still exist: it is
    /// the only way to hit a breakpoint in code that runs before the first LSP
    /// request (argument parsing, settings loading).
    /// </summary>
    [Fact]
    public void VisualStudio_HasAStdioProfileToo()
    {
        string path = Path.Combine(WrapperDir(), "Properties", "launchSettings.json");
        using JsonDocument document = JsonDocument.Parse(StripLineComments(File.ReadAllText(path)));
        JsonElement profiles = document.RootElement.GetProperty("profiles");

        bool found = false;
        foreach (JsonProperty profile in profiles.EnumerateObject())
        {
            bool hasArgs = profile.Value.TryGetProperty("commandLineArgs", out JsonElement args)
                && !string.IsNullOrWhiteSpace(args.GetString());
            if (!hasArgs) { found = true; break; }
        }
        Assert.True(found, "no stdio profile: code that runs before the first request would be " +
            "reachable only by attaching");
    }

    /// <summary>
    /// The Visual Studio workflow needs its own entry in the VS Code dropdown:
    /// with the C# side started from Visual Studio the compound must NOT be
    /// used, because it would launch a second server and the two would compete
    /// for the port.
    /// </summary>
    [Fact]
    public void VisualStudio_HasAMatchingVsCodeConfiguration()
    {
        string path = Path.Combine(ExtensionDir(), ".vscode", "launch.json");
        using JsonDocument document = OpenLaunch(path, isWorkspace: false, out JsonElement launch);

        int expected = ExtensionDebugPort();
        bool found = false;
        foreach (JsonElement configuration in launch.GetProperty("configurations").EnumerateArray())
        {
            string name = configuration.TryGetProperty("name", out JsonElement n)
                ? n.GetString() ?? string.Empty
                : string.Empty;
            if (!name.Contains("Visual Studio", StringComparison.Ordinal)) continue;

            // It must connect (not spawn) and use the same port.
            Assert.Equal("extensionHost", configuration.GetProperty("type").GetString());
            string port = configuration.GetProperty("env").GetProperty("SVLSP_SERVER_PORT").GetString()
                ?? string.Empty;
            Assert.Equal(expected.ToString(), port);
            found = true;
        }
        Assert.True(found,
            "no VS Code configuration named for the Visual Studio workflow; the dropdown gives " +
            "no hint that the compound must not be used when Visual Studio hosts the C# side");
    }

    /// <summary>
    /// The port the extension connects to (<c>SVLSP_SERVER_PORT</c> in the
    /// extension's launch file).
    /// </summary>
    private static int ExtensionDebugPort()
    {
        string path = Path.Combine(ExtensionDir(), ".vscode", "launch.json");
        using JsonDocument document = OpenLaunch(path, isWorkspace: false, out JsonElement launch);
        JsonElement connect = FindConfiguration(launch, ConnectConfig);
        string port = connect.GetProperty("env").GetProperty("SVLSP_SERVER_PORT").GetString() ?? string.Empty;
        return int.Parse(port);
    }

    /// <summary>
    /// The extension's connect budget must be long enough for a cold start under
    /// the debugger. Too short and it falls back to spawning the bundled server,
    /// which works but binds no C# breakpoint - the exact symptom this setup
    /// exists to prevent.
    /// </summary>
    [Fact]
    public void ConnectBudget_CoversAColdDebugStart()
    {
        string extensionJs = File.ReadAllText(Path.Combine(ExtensionDir(), "extension.js"));

        // The budget is "20000" by default, or SVLSP_SERVER_CONNECT_TIMEOUT_MS.
        int defaultBudget = ReadDefaultConnectBudget(extensionJs);
        Assert.True(defaultBudget >= 10000,
            "the debug connect budget is " + defaultBudget + " ms; a cold start under the " +
            "C# debugger takes longer than that, so the extension would fall back to " +
            "spawning the bundled server and no C# breakpoint would bind");

        // The override must be honoured, so a slow machine can raise it.
        Assert.Contains("SVLSP_SERVER_CONNECT_TIMEOUT_MS", extensionJs);
    }

    /// <summary>
    /// Reads the numeric default out of <c>connectToDebugServer</c> without
    /// executing the JS: the line is <c>configured &gt; 0 ? configured : 20000</c>.
    /// </summary>
    private static int ReadDefaultConnectBudget(string source)
    {
        int marker = source.IndexOf("SVLSP_SERVER_CONNECT_TIMEOUT_MS", StringComparison.Ordinal);
        Assert.True(marker >= 0, "connectToDebugServer must read SVLSP_SERVER_CONNECT_TIMEOUT_MS");
        int end = source.IndexOf("const deadline", marker, StringComparison.Ordinal);
        Assert.True(end > marker, "could not find the deadline assignment");

        string region = source.Substring(marker, end - marker);
        // the fallback literal is the last number in the region
        int best = -1;
        for (int i = 0; i < region.Length; i++)
        {
            if (!char.IsDigit(region[i])) continue;
            int start = i;
            while (i < region.Length && char.IsDigit(region[i])) i++;
            string digits = region.Substring(start, i - start);
            if (int.TryParse(digits, out int value) && value >= 1000) best = value;
        }
        Assert.True(best > 0, "could not read the default connect budget: " + region);
        return best;
    }
}
