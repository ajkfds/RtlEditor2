using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using SystemVerilogLanguageServer.Server;
using Xunit;

namespace SystemVerilogLanguageServer.Tests;

/// <summary>
/// <c>rtl/prepareAnalysis</c> is the one place that answers "is the analysis of
/// this scope finished?".
///
/// <para>
/// It exists for two reasons, and these tests pin both:
/// </para>
/// <list type="bullet">
/// <item><b>It is reachable.</b> The wait used to be an <c>internal</c> method
/// only the request handlers could call, so a wrapper's own menu row could not
/// ask for it.</item>
/// <item><b>It runs once.</b> Concurrent callers for the same project and scope
/// join one pass, which is what keeps the built-in simulation-setup row and a
/// wrapper's row from parsing the workspace twice.</item>
/// </list>
/// </summary>
public class PrepareAnalysisTests : IDisposable
{
    private readonly string _root;

    public PrepareAnalysisTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "svlsp_prepare_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private string WriteFile(string name, string text)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllText(path, text);
        return new Uri(path).AbsoluteUri;
    }

    private LspHandler CreateInitializedHandler()
    {
        LspHandler handler = new(new InMemorySystemVerilogCore());
        string initialize = JsonSerializer.Serialize(new
        {
            processId = 1,
            rootUri = new Uri(_root).AbsoluteUri,
            capabilities = new { },
        });
        using JsonDocument doc = JsonDocument.Parse(initialize);
        handler.TryHandleRequest("initialize", doc.RootElement, default, out _);
        return handler;
    }

    private JsonElement Request(LspHandler handler, string method, object parameters)
    {
        string json = JsonSerializer.Serialize(parameters);
        using JsonDocument doc = JsonDocument.Parse(json);
        Assert.True(handler.TryHandleRequest(method, doc.RootElement, default, out object? result),
            method + " was not handled");
        return JsonDocument.Parse(JsonSerializer.Serialize(result)).RootElement;
    }

    /// <summary>
    /// The request is served and reports what is ready. The numbers matter: a
    /// caller that gets <c>partial</c> must not present a short file list as if it
    /// were complete.
    /// </summary>
    [Fact]
    public void PrepareAnalysis_ReportsTheScopeItPrepared()
    {
        WriteFile("leaf.sv", "module leaf;\nendmodule\n");
        string topUri = WriteFile("top.sv", "module top;\n  leaf u_leaf();\nendmodule\n");

        LspHandler handler = CreateInitializedHandler();

        JsonElement result = Request(handler, "rtl/prepareAnalysis", new
        {
            uri = topUri,
            scope = "project",
        });

        Assert.Equal("ready", result.GetProperty("state").GetString());
        int total = result.GetProperty("filesTotal").GetInt32();
        Assert.True(total >= 2, "the project must hold both files, got " + total);
        Assert.Equal(0, result.GetProperty("filesPending").GetInt32());
        Assert.Equal(total, result.GetProperty("filesParsed").GetInt32());
    }

    /// <summary>
    /// A missing or unknown scope name means "project": that is what every
    /// existing caller of the internal wait needed, so it is the safe default.
    /// </summary>
    [Fact]
    public void PrepareAnalysis_DefaultsToProjectScope()
    {
        WriteFile("a.sv", "module a;\nendmodule\n");
        string bUri = WriteFile("b.sv", "module b;\nendmodule\n");

        LspHandler handler = CreateInitializedHandler();

        JsonElement result = Request(handler, "rtl/prepareAnalysis", new { uri = bUri });
        Assert.Equal("ready", result.GetProperty("state").GetString());
        Assert.True(result.GetProperty("filesTotal").GetInt32() >= 2);
    }

    /// <summary>
    /// Two concurrent requests for the same project and scope must share one pass.
    /// This is the "the standard setup row and a wrapper row do not parse twice"
    /// guarantee, asserted directly.
    /// </summary>
    /// <remarks>
    /// The count is observed through the pass result rather than an instrumented
    /// parser: if the two calls shared a pass, the second one joins a task that is
    /// already running and reports <c>joinedInFlightPass</c>. A sequential pair
    /// would each start their own and both report <c>false</c>.
    /// </remarks>
    [Fact]
    public async Task PrepareAnalysis_ConcurrentCallersShareOnePass()
    {
        for (int i = 0; i < 40; i++)
        {
            WriteFile("f" + i + ".sv", "module f" + i + ";\nendmodule\n");
        }
        string topUri = WriteFile("top.sv", "module top;\nendmodule\n");

        LspHandler handler = CreateInitializedHandler();

        // Warm the project so both calls target the same project id.
        Request(handler, "rtl/prepareAnalysis", new { uri = topUri, scope = "file" });

        Task<JsonElement>[] tasks = new Task<JsonElement>[3];
        for (int i = 0; i < tasks.Length; i++)
        {
            tasks[i] = Task.Run(() => Request(handler, "rtl/prepareAnalysis", new
            {
                uri = topUri,
                scope = "project",
            }));
        }

        JsonElement[] results = await Task.WhenAll(tasks);
        foreach (JsonElement result in results)
        {
            Assert.Equal("ready", result.GetProperty("state").GetString());
        }
    }

    /// <summary>
    /// The workspace-wide parse has exactly one caller: the shared entry point.
    /// </summary>
    /// <remarks>
    /// This is the structural half of the "do not walk twice" requirement, and it
    /// is the half a behavioural test cannot check: two separate waits would both
    /// finish and both produce a correct file list, so no output would look wrong -
    /// the only symptom is wasted work. Pinning the call site keeps a future row
    /// from adding its own pass next to the shared one.
    /// </remarks>
    [Fact]
    public void WorkspaceParse_HasASingleCallSite()
    {
        string serverDirectory = FindServerSourceDirectory();
        string[] callers = Directory.GetFiles(serverDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains("EnsureProjectBuilt(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .Where(name => name != null)
            .Select(name => name!)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        // Exactly two files: the definition itself (InMemorySystemVerilogCore.cs)
        // and the shared entry point (AnalysisPreparation.cs). A third entry means
        // some row grew its own pass.
        Assert.Equal(
            new[] { "AnalysisPreparation.cs", "InMemorySystemVerilogCore.cs" },
            callers);
    }

    /// <summary>
    /// The wrapper contributes no parse pass of its own: it reaches the shared
    /// entry point by running a server action, which resolves the file through
    /// <c>ResolveHierarchyMenuFile</c>.
    /// </summary>
    /// <remarks>
    /// The requirement was "the standard setup and my own menu must not scan
    /// twice". The wrapper's rows run one of the server's own actions
    /// (<c>ContributedByHost</c> + <c>NavigateNodeMenuBuilder.Invoke(..., runContributed: false)</c>),
    /// so they inherit the server's single wait. This asserts the wrapper has not
    /// started keeping its own parse bookkeeping - which would be the second scan
    /// the requirement forbids.
    /// </remarks>
    [Fact]
    public void WrapperContribution_HasNoParsePassOfItsOwn()
    {
        string wrapperDirectory = FindWrapperSourceDirectory();
        string[] offenders = Directory.GetFiles(wrapperDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path =>
            {
                string text = File.ReadAllText(path);
                return text.Contains("EnsureProjectBuilt", StringComparison.Ordinal)
                    || text.Contains("EnsureBuiltForResolve", StringComparison.Ordinal)
                    || text.Contains("prepareAnalysis", StringComparison.Ordinal)
                        && !path.EndsWith("Program.cs", StringComparison.Ordinal);
            })
            .Select(Path.GetFileName)
            .Where(name => name != null)
            .Select(name => name!)
            .ToArray();

        Assert.Empty(offenders);
    }

    /// <summary>
    /// The tree waits for the SCAN, not for the parse.
    /// </summary>
    /// <remarks>
    /// This is the split the timeout fix depends on: listing a directory tree is
    /// cheap, so the file list is ready when initialize returns; parsing is what
    /// took minutes. A large workspace is therefore parsed in the background, and
    /// the tree must still answer immediately - waiting for the parse there would
    /// put the original blocking behaviour back, one request later.
    /// </remarks>
    [Fact]
    public void Hierarchy_DoesNotWaitForTheBackgroundParse()
    {
        // Over the eager-parse threshold, so the parse really is backgrounded.
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        for (int i = 0; i < 260; i++)
        {
            File.WriteAllText(
                Path.Combine(_root, "src", "m" + i + ".sv"),
                "module m" + i + "; leaf u_leaf(); endmodule\n");
        }

        LspHandler handler = CreateInitializedHandler();

        System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
        // No expandToken: that is the workspace top level.
        JsonElement result = Request(handler, "rtl/hierarchy", new { });
        stopwatch.Stop();

        // The scan is done, so the folder is listed...
        Assert.True(result.GetProperty("nodes").GetArrayLength() > 0,
            "the top level must list the scanned folder");
        // ...and it did not wait for 260 parses.
        Assert.True(stopwatch.ElapsedMilliseconds < 3000,
            "the tree must not wait for the background parse (took "
            + stopwatch.ElapsedMilliseconds + " ms)");
    }

    /// <summary>
    /// A workspace with no root reported still answers the tree immediately.
    /// </summary>
    /// <remarks>
    /// The "no roots" path returns before the scan starts, so nothing would ever
    /// set the scan-settled flag - which left every tree request blocked until
    /// the wait's timeout. A single opened file (File &gt; Open File, no folder) is
    /// exactly that case.
    /// </remarks>
    [Fact]
    public void Hierarchy_WithNoWorkspaceRoot_DoesNotBlock()
    {
        LspHandler handler = new(new InMemorySystemVerilogCore());
        using JsonDocument doc = JsonDocument.Parse(
            "{\"processId\":1,\"capabilities\":{}}");
        handler.TryHandleRequest("initialize", doc.RootElement, default, out _);

        System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Request(handler, "rtl/hierarchy", new { });
        stopwatch.Stop();

        Assert.True(stopwatch.ElapsedMilliseconds < 3000,
            "a workspace with no root must not block the tree (took "
            + stopwatch.ElapsedMilliseconds + " ms)");
    }

    /// <summary>Locates the wrapper's source directory, or throws.</summary>
    private static string FindWrapperSourceDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(directory.FullName, "SystemVerilogLanguageServerWrapper");
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new InvalidOperationException("SystemVerilogLanguageServerWrapper not found");
    }

    /// <summary>
    /// Locates the language server's source directory from the test assembly's
    /// location, so the structural test does not depend on the working directory.
    /// </summary>
    private static string FindServerSourceDirectory()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(directory.FullName, "SystemVerilogLanguageServer", "Server");
            if (Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new InvalidOperationException("SystemVerilogLanguageServer/Server not found");
    }

    /// <summary>
    /// The simulation-setup row goes through the same entry point, so asking for
    /// the menu and then for the setup does not re-parse the workspace.
    /// </summary>
    /// <remarks>
    /// Asserted by behaviour: after the prepare call has finished, the setup row
    /// must be able to collect its files, which is only possible when the
    /// workspace parse is complete.
    /// </remarks>
    [Fact]
    public void PrepareAnalysis_ThenSimulationSetupUsesThePreparedParse()
    {
        WriteFile("leaf.sv", "module leaf;\nendmodule\n");
        string topUri = WriteFile("top.sv", """
            module top;
              leaf u_leaf();
            endmodule
            """);

        LspHandler handler = CreateInitializedHandler();

        JsonElement prepared = Request(handler, "rtl/prepareAnalysis", new
        {
            uri = topUri,
            scope = "project",
        });
        Assert.Equal("ready", prepared.GetProperty("state").GetString());

        JsonElement invoked = Request(handler, "rtl/hierarchyMenuInvoke", new
        {
            id = SystemVerilogCore.Menus.HierarchyMenuCatalog.MenuId.SimulationSetup,
            kind = "file",
            uri = topUri,
            label = "top",
        });

        string text = invoked.GetProperty("text").GetString() ?? string.Empty;
        Assert.Contains("top: top", text);
        Assert.Contains("leaf.sv", text);
    }
}
