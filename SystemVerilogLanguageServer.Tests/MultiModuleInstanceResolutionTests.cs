using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SystemVerilogCore.Diagnostics;
using SystemVerilogLanguageServer.Server;
using Xunit;

namespace SystemVerilogLanguageServer.Tests;

/// <summary>
/// A file that declares several modules, instantiated from another file, must
/// let each instance resolve to ITS OWN module.
/// </summary>
/// <remarks>
/// <para>
/// This drives the real client path end to end: <c>rtl/hierarchy</c> for the
/// instance nodes, then <c>rtl/reparse</c> with the <c>instancePathSegments</c>
/// and <c>parentUri</c> the SERVER emitted (the client echoes them verbatim and
/// never builds them itself). Building the path by hand in a test - as the older
/// hierarchy tests do - cannot catch a wrong segment or a wrong parent URI,
/// because the test would then be checking its own arithmetic.
/// </para>
/// <para>
/// The reported symptom was that all three instances of <c>abc.sv</c> showed the
/// same highlighting, with module <c>a</c>'s colours on every one. The colours
/// come from the parse result, so "which module was parsed" is the thing to
/// assert: clicking <c>u_b</c> must parse the document AS <c>b</c>.
/// </para>
/// </remarks>
public class MultiModuleInstanceResolutionTests : IDisposable
{
    private readonly string _root;

    public MultiModuleInstanceResolutionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "svlsp_multi_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private LspHandler CreateInitializedHandler(InMemorySystemVerilogCore core)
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

    private static void Send(LspHandler handler, string method, object parameters)
    {
        using JsonDocument doc = JsonDocument.Parse(JsonSerializer.Serialize(parameters));
        handler.TryHandleNotification(method, doc.RootElement, default);
    }

    private static JsonElement Request(LspHandler handler, string method, object parameters)
    {
        using JsonDocument doc = JsonDocument.Parse(JsonSerializer.Serialize(parameters));
        handler.TryHandleRequest(method, doc.RootElement, default, out object? result);
        return JsonDocument.Parse(JsonSerializer.Serialize(result)).RootElement.Clone();
    }

    /// <summary>
    /// Every instance of a multi-module file resolves to its own module, through
    /// the expand token and instance path the server itself issued.
    /// </summary>
    [Fact]
    public void EachInstance_ResolvesToItsOwnModule()
    {
        File.WriteAllText(Path.Combine(_root, "abc.sv"),
            "module a; endmodule\n" +
            "module b; endmodule\n" +
            "module c; endmodule\n");
        File.WriteAllText(Path.Combine(_root, "d.sv"),
            "module d;\n  a u_a();\n  b u_b();\n  c u_c();\nendmodule\n");

        string abcPath = Path.Combine(_root, "abc.sv");
        string abcUri = new Uri(abcPath).AbsoluteUri;
        string dUri = new Uri(Path.Combine(_root, "d.sv")).AbsoluteUri;

        InMemorySystemVerilogCore core = new();
        LspHandler handler = CreateInitializedHandler(core);

        // Both files open, exactly like a user editing d.sv with abc.sv visible.
        Send(handler, "textDocument/didOpen", new
        {
            textDocument = new
            {
                uri = abcUri, languageId = "systemverilog", version = 1,
                text = File.ReadAllText(abcPath),
            },
        });
        Send(handler, "textDocument/didOpen", new
        {
            textDocument = new
            {
                uri = dUri, languageId = "systemverilog", version = 1,
                text = File.ReadAllText(Path.Combine(_root, "d.sv")),
            },
        });

        InMemoryProject project = core.GetOrCreateProject("default");
        InMemoryFile abc = (InMemoryFile)project.FindFile(abcUri)!;

        // The plain parse of abc.sv colours all three modules.
        abc.EnsureBuiltForResolve();
        Assert.Equal(new[] { "a", "b", "c" }, ColouredModuleNames(abc));

        // Expand d.sv through the token the server issued for it.
        JsonElement top = Request(handler, "rtl/hierarchy", new { });
        string dToken = "";
        foreach (JsonElement node in top.GetProperty("nodes").EnumerateArray())
        {
            if (node.GetProperty("label").GetString() == "d.sv")
            {
                dToken = node.GetProperty("expandToken").GetString() ?? "";
            }
        }
        Assert.False(string.IsNullOrEmpty(dToken), "d.sv must be expandable");

        JsonElement instances = Request(handler, "rtl/hierarchy", new { expandToken = dToken });
        JsonElement[] nodes = instances.GetProperty("nodes").EnumerateArray().ToArray();
        Assert.Equal(new[] { "u_a", "u_b", "u_c" },
            nodes.Select(n => n.GetProperty("label").GetString() ?? "")
                 .OrderBy(x => x, StringComparer.Ordinal).ToArray());

        // Click each instance with the parameters the server sent (the client
        // never derives them). Each click must select ITS module.
        foreach (JsonElement node in nodes)
        {
            string label = node.GetProperty("label").GetString() ?? "";
            string expectedBlock = label.Substring("u_".Length);

            string uri = node.GetProperty("uri").GetString() ?? "";
            string parentUri = node.TryGetProperty("parentUri", out JsonElement p)
                && p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : "";
            List<string> segments = node.TryGetProperty("instancePathSegments", out JsonElement s)
                && s.ValueKind == JsonValueKind.Array
                ? s.EnumerateArray().Select(x => x.GetString() ?? "").ToList()
                : new List<string>();

            Assert.Equal(new[] { label }, segments);
            Assert.Equal(dUri, parentUri);
            Assert.Equal(abcUri, uri);

            JsonElement reparsed = Request(handler, "rtl/reparse", new
            {
                uri,
                instancePathSegments = segments,
                parentUri,
            });
            Assert.True(reparsed.GetProperty("parsed").GetBoolean());
            Assert.True(reparsed.GetProperty("instance").GetBoolean(),
                "rtl/reparse must parse the document AS the instance for " + label);

            // The parse result is now that block's, and only that block's.
            Assert.Equal(new[] { expectedBlock }, ColouredModuleNames(abc));
        }
    }

    /// <summary>
    /// The names of the modules whose <c>module</c> keyword carries the keyword
    /// colour in the file's live buffer.
    /// </summary>
    /// <remarks>
    /// A parse restricted to one building block only parses that block, so only
    /// its <c>module</c> keyword is painted. Reading the name back distinguishes
    /// "the clicked block is highlighted" from "the first block always is".
    /// </remarks>
    private static List<string> ColouredModuleNames(InMemoryFile file)
    {
        List<string> names = new();
        string text = file.CodeDocumentText;
        foreach (ColorSegmentReader.Segment segment in ColorSegmentReader.GetSegments(
            (SystemVerilogCore.Documents.IVerilogTextDocument)file.CodeDocument))
        {
            if (segment.Type != SystemVerilogCore.Documents.VerilogColorType.Keyword) continue;
            if (segment.Index + segment.Length > text.Length) continue;
            if (text.Substring(segment.Index, segment.Length) != "module") continue;

            int index = segment.Index + segment.Length;
            while (index < text.Length && char.IsWhiteSpace(text[index])) index++;
            int start = index;
            while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_')) index++;
            if (index > start) names.Add(text.Substring(start, index - start));
        }
        return names;
    }
}
