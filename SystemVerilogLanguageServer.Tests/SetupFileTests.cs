using System;
using System.IO;
using System.Text.Json;
using SystemVerilogLanguageServer.Server;
using Xunit;

namespace SystemVerilogLanguageServer.Tests;

/// <summary>
/// The workspace settings file (<c>.setup.yaml</c>).
///
/// <para>
/// A workspace root may carry a <c>.setup.yaml</c> describing the project's
/// Verilog settings. The language server has no project file, so this is the
/// only way a VS Code workspace can configure the parser. The file is read once
/// the root is known (<c>initialize</c>, or a root inferred from an opened
/// file), and its values must reach the settings the parser reads.
/// </para>
/// </summary>
public class SetupFileTests : IDisposable
{
    private readonly string _root;

    public SetupFileTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "svlsp_setup_" + Guid.NewGuid().ToString("N"));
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

    private SystemVerilogCore.Verilog.VerilogProjectSettings SettingsOf(InMemoryProject project) =>
        (SystemVerilogCore.Verilog.VerilogProjectSettings)
        ((SystemVerilogCore.Projects.IVerilogProject)project).Settings!;

    [Fact]
    public void SetupFile_IsReadIntoTheProjectSettings()
    {
        File.WriteAllText(Path.Combine(_root, ".setup.yaml"),
            "compileOption: \"-g2012 -Wall\"\n");

        InMemorySystemVerilogCore core = new();
        CreateHandler(core);

        InMemoryProject project = core.GetOrCreateProject("default");
        Assert.Equal("-g2012 -Wall", SettingsOf(project).CompileOption);
    }

    /// <summary>
    /// Without the file the settings keep their defaults: a workspace that has
    /// never been configured must parse exactly as before.
    /// </summary>
    [Fact]
    public void WithoutSetupFile_SettingsKeepTheirDefaults()
    {
        InMemorySystemVerilogCore core = new();
        CreateHandler(core);

        InMemoryProject project = core.GetOrCreateProject("default");
        Assert.Equal("", SettingsOf(project).CompileOption);
    }

    /// <summary>
    /// A malformed file must not be fatal and must not half-apply: guessing at
    /// part of a broken file is worse than using the defaults.
    /// </summary>
    [Fact]
    public void MalformedSetupFile_LeavesTheDefaults()
    {
        File.WriteAllText(Path.Combine(_root, ".setup.yaml"),
            "compileOption: [unclosed\n");

        InMemorySystemVerilogCore core = new();
        CreateHandler(core);

        InMemoryProject project = core.GetOrCreateProject("default");
        Assert.Equal("", SettingsOf(project).CompileOption);
    }

    /// <summary>
    /// The file is YAML with camelCase keys, and the round trip is lossless, so a
    /// host can write the file it reads.
    /// </summary>
    [Fact]
    public void SetupYaml_RoundTrips()
    {
        SystemVerilogCore.Verilog.VerilogProjectSettings original = new()
        {
            CompileOption = "-g2012",
        };
        string yaml = original.ToSetupYaml();

        SystemVerilogCore.Verilog.VerilogProjectSettingsSetup? parsed =
            SystemVerilogCore.Verilog.VerilogProjectSettings.ParseSetupYaml(yaml, out string? error);

        Assert.Null(error);
        Assert.NotNull(parsed);
        Assert.Equal("-g2012", parsed!.CompileOption);
    }

    /// <summary>
    /// An unknown key is ignored rather than rejecting the file: a settings file
    /// written by a newer build must still configure what this build understands.
    /// </summary>
    [Fact]
    public void UnknownKeys_AreIgnored()
    {
        SystemVerilogCore.Verilog.VerilogProjectSettingsSetup? parsed =
            SystemVerilogCore.Verilog.VerilogProjectSettings.ParseSetupYaml(
                "compileOption: \"-g2012\"\nfutureOption: 1\n", out string? error);

        Assert.Null(error);
        Assert.Equal("-g2012", parsed!.CompileOption);
    }
}
