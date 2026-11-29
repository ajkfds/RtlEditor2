using System;
using System.IO;
using System.Text.Json;
using SystemVerilogLanguageServer.Server;
using Xunit;

namespace SystemVerilogLanguageServer.Tests;

/// <summary>
/// <c>.fileClassify</c> overrides in the LSP host.
///
/// <para>
/// The override decides which file TYPE a path is, which is what makes an
/// <c>include</c> target resolve (the parser asks the project for the file type
/// before it accepts a header). It used to be checked by looking at the type of
/// the host's plugin item; the item tree is SystemVerilogCore's now, so the
/// assertion is on the decision itself - the same answer the parser reads.
/// </para>
/// </summary>
public class FileClassifyTests : IDisposable
{
    private readonly string _root;

    public FileClassifyTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "svlsp_classify_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private LspHandler CreateHandler(InMemorySystemVerilogCore core)
    {
        LspHandler handler = new(core);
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

    private void DidOpen(LspHandler handler, string absolutePath, string languageId)
    {
        string uri = new Uri(absolutePath).AbsoluteUri;
        string text = File.ReadAllText(absolutePath);
        string parameters = JsonSerializer.Serialize(new
        {
            textDocument = new { uri, languageId, version = 1, text },
        });
        using JsonDocument doc = JsonDocument.Parse(parameters);
        handler.TryHandleNotification("textDocument/didOpen", doc.RootElement, default);
    }

    /// <summary>
    /// A path the override names is reported as that type, so an include of it
    /// resolves as a header instead of failing as "file not found".
    /// </summary>
    [Fact]
    public void FileClassify_OverridesTheFileTypeInTheLspHost()
    {
        File.WriteAllText(Path.Combine(_root, ".fileClassify"),
            "+ VerilogHeaderFile\n*.inc\n");

        string incPath = Path.Combine(_root, "defs.inc");
        File.WriteAllText(incPath, "`define WIDTH 8\n");

        InMemorySystemVerilogCore core = new();
        LspHandler handler = CreateHandler(core);
        DidOpen(handler, incPath, "verilog");

        InMemoryProject project = core.GetOrCreateProject("default");

        // the override is loaded (it was empty before the RootPath fix)
        Assert.True(project.PluginProject.FileClassify.HasDefinition());
        Assert.Equal(
            pluginVerilog.FileTypes.VerilogHeaderFile.TypeID,
            project.PluginProject.GetFileType("defs.inc")?.ID);
    }

    /// <summary>
    /// A path the override does not mention keeps its extension-based type, so
    /// adding a <c>.fileClassify</c> cannot change unrelated files.
    /// </summary>
    [Fact]
    public void FileClassify_LeavesUnmentionedPathsAlone()
    {
        File.WriteAllText(Path.Combine(_root, ".fileClassify"),
            "+ VerilogHeaderFile\n*.inc\n");

        string svPath = Path.Combine(_root, "top.sv");
        File.WriteAllText(svPath, "module top; endmodule\n");

        InMemorySystemVerilogCore core = new();
        LspHandler handler = CreateHandler(core);
        DidOpen(handler, svPath, "systemverilog");

        InMemoryProject project = core.GetOrCreateProject("default");

        // Not named by the override: the extension decides, which for .sv is the
        // SystemVerilog file type.
        Assert.Equal(
            pluginVerilog.FileTypes.SystemVerilogFile.TypeID,
            project.PluginProject.GetFileType("top.sv")?.ID);
    }

    /// <summary>
    /// No <c>.fileClassify</c> in the workspace: nothing is overridden and the
    /// extension decides, exactly as before.
    /// </summary>
    [Fact]
    public void WithoutFileClassify_TheExtensionDecides()
    {
        string incPath = Path.Combine(_root, "defs.inc");
        File.WriteAllText(incPath, "`define WIDTH 8\n");

        InMemorySystemVerilogCore core = new();
        LspHandler handler = CreateHandler(core);
        DidOpen(handler, incPath, "verilog");

        InMemoryProject project = core.GetOrCreateProject("default");

        Assert.False(project.PluginProject.FileClassify.HasDefinition());
        Assert.Null(project.PluginProject.GetFileType("defs.inc"));
    }
}
