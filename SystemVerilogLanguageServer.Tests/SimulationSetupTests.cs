using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace SystemVerilogLanguageServer.Tests
{
    /// <summary>
    /// Regression tests for <c>pluginVerilog.Data.SimulationSetup</c>.
    ///
    /// The NavigatePanel (VerilogCommon.Updater) and SimulationSetup walk the
    /// same instance hierarchy, but through different data:
    ///   - Updater uses BuildingBlock.GetBuildingBlockInstantiations() and
    ///     builds one instance per building block when a file declares several.
    ///   - SimulationSetup used to look the child instance up in file.Items,
    ///     which only holds the internal instantiations when the file declares
    ///     exactly ONE building block.
    /// A file with several building blocks therefore lost its whole subtree in
    /// the setup even though the NavigatePanel could expand it.
    /// </summary>
    public class SimulationSetupTests : IDisposable
    {
        private readonly string _root;

        public SimulationSetupTests()
        {
            _root = Path.Combine(Path.GetTempPath(), "svlsp_simsetup_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try { Directory.Delete(_root, true); } catch { /* best effort */ }
        }

        private static void EnsurePluginRegistered()
        {
            if (CodeEditor2.Global.FileTypes.Count == 0)
            {
                new pluginVerilog.Plugin().Register();
            }
        }

        private class TestProject : CodeEditor2.Data.Project
        {
            [System.Diagnostics.CodeAnalysis.SetsRequiredMembers]
            public TestProject(string name, string path) : base(name, path, "") { }
        }

        /// <summary>
        /// Builds a VerilogFile backed by a real file on disk and parses it with
        /// the real (UI-free) parser.
        /// </summary>
        private static async Task<pluginVerilog.Data.VerilogFile> CreateParsedFile(
            CodeEditor2.Data.Project project, string relativePath, string text)
        {
            string absolute = project.GetAbsolutePath(relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(absolute)!);
            File.WriteAllText(absolute, text);

            pluginVerilog.Data.VerilogFile file = new pluginVerilog.Data.VerilogFile()
            {
                Name = Path.GetFileName(relativePath),
                Project = project,
                RelativePath = relativePath
            };
            file.SystemVerilog = true;

            SystemVerilogCore.Verilog.ParsedDocument? parsed =
                await pluginVerilog.CoreBridge.ParseEngine.ParseSystemVerilogAsync(text, file);
            Assert.NotNull(parsed);
            return file;
        }

        private static CodeEditor2.Data.Project CreateProject(string name, string root)
        {
            TestProject project = new TestProject(name, root);
            project.ProjectProperties.Add(
                pluginVerilog.Plugin.StaticID,
                new pluginVerilog.ProjectProperty(project, new pluginVerilog.ProjectProperty.Setup()));
            return project;
        }

        /// <summary>
        /// Produces and records the parameter-overridden parses of the instances
        /// <paramref name="top"/> writes, exactly as a host does when it expands
        /// them.
        /// </summary>
        /// <remarks>
        /// The parses are what the collector walks. They have to be produced
        /// explicitly because a base parse evaluates the declared default and
        /// <b>skips</b> the branch it does not select - the parser does not descend
        /// into an inactive <c>generate</c> branch, so the WIDTH=8 side does not
        /// exist anywhere until an instance parse creates it.
        /// </remarks>
        private static async Task ParseInstancesOfAsync(pluginVerilog.Data.VerilogFile top)
        {
            SystemVerilogCore.Verilog.ParsedDocument? topParsed =
                ((SystemVerilogCore.Documents.IVerilogSourceFile)top).VerilogParsedResult
                    as SystemVerilogCore.Verilog.ParsedDocument;
            Assert.NotNull(topParsed?.Root);

            CodeEditor2.Data.Project project = top.Project;
            List<string> instantiatedModules = new();

            foreach (SystemVerilogCore.Verilog.INamedElement element in topParsed!.Root!.NamedElements.Values)
            {
                if (element is not SystemVerilogCore.Verilog.BuildingBlocks.BuildingBlock block) continue;
                foreach (SystemVerilogCore.Verilog.INamedElement inner in block.NamedElements.Values)
                {
                    if (inner is SystemVerilogCore.Verilog.Items.ModuleInstantiation instantiation)
                    {
                        instantiatedModules.Add(instantiation.SourceName);
                    }
                }
            }
            Assert.NotEmpty(instantiatedModules);

            // Every distinct (module, overrides) pair the top writes gets its own
            // parse, which is exactly what the editor does per expanded instance.
            foreach (SystemVerilogCore.Verilog.INamedElement element in topParsed.Root.NamedElements.Values)
            {
                if (element is not SystemVerilogCore.Verilog.BuildingBlocks.BuildingBlock block) continue;
                foreach (SystemVerilogCore.Verilog.INamedElement inner in block.NamedElements.Values)
                {
                    if (inner is not SystemVerilogCore.Verilog.Items.ModuleInstantiation instantiation) continue;

                    // The parse has to be registered on the SAME file object the
                    // definition namespace holds: the instance cache lives on the
                    // file, so registering it on a fresh object would leave the
                    // collector's lookup (through the namespace) empty.
                    SystemVerilogCore.Verilog.IVerilogParserSettings? settings =
                        project.ProjectProperties[pluginVerilog.Plugin.StaticID]
                            as SystemVerilogCore.Verilog.IVerilogParserSettings;
                    if (settings == null) continue;

                    object? resolved = settings.DefinitionNameSpace.GetFile(instantiation.SourceName);
                    if (resolved is not pluginVerilog.Data.VerilogFile definitionFile) continue;

                    string absolute = project.GetAbsolutePath(definitionFile.RelativePath);
                    if (!File.Exists(absolute)) continue;

                    SystemVerilogCore.Verilog.ParsedDocument? parsed =
                        await pluginVerilog.CoreBridge.ParseEngine.ParseInstanceAsync(
                            File.ReadAllText(absolute),
                            definitionFile,
                            instantiation.SourceName,
                            instantiation.ParameterOverrides);
                    Assert.NotNull(parsed);
                }
            }
        }

        /// <summary>
        /// A file that declares several building blocks (here: a package plus
        /// the top module) must still contribute the modules instantiated by
        /// the top module to the setup. file.Items holds one instance per
        /// building block in that case, so the old file.Items lookup missed
        /// the child module entirely.
        /// </summary>
        [Fact]
        public async Task MultiBuildingBlockFile_CollectsInstantiatedModule()
        {
            EnsurePluginRegistered();

            CodeEditor2.Data.Project project = CreateProject("simsetup_multi", _root);

            // leaf module in its own file
            await CreateParsedFile(project, "leaf.sv",
                """
                module leaf;
                endmodule
                """);

            // top file declares a package AND the top module that instances leaf
            pluginVerilog.Data.VerilogFile top = await CreateParsedFile(project, "top.sv",
                """
                package pkg;
                endpackage

                module top;
                    leaf u_leaf();
                endmodule
                """);

            SystemVerilogCore.Data.SimulationSetup? setup = SystemVerilogCore.Data.SimulationSetup.Create(top);
            Assert.NotNull(setup);

            // the instantiated leaf module's source file must be collected
            Assert.Contains(setup!.Files, f => f.FileRelativePath.EndsWith("leaf.sv", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// A stale "unfound module" entry (recorded by an earlier parse pass and
        /// never cleared) must not drop the whole subtree of the file. The
        /// NavigatePanel expands the resolved instances of that same file, so
        /// the setup has to collect them too.
        /// </summary>
        [Fact]
        public async Task StaleUnfoundEntry_DoesNotDropTheSubtree()
        {
            EnsurePluginRegistered();

            CodeEditor2.Data.Project project = CreateProject("simsetup_unfound", _root);

            await CreateParsedFile(project, "leaf.sv",
                """
                module leaf;
                endmodule
                """);

            pluginVerilog.Data.VerilogFile top = await CreateParsedFile(project, "top.sv",
                """
                module top;
                    leaf u_leaf();
                endmodule
                """);

            // simulate a stale unfound entry left over from an earlier pass
            top.VerilogParsedDocument!.UnfoundModules.Add("some_removed_module");

            SystemVerilogCore.Data.SimulationSetup? setup = SystemVerilogCore.Data.SimulationSetup.Create(top);
            Assert.NotNull(setup);

            // the resolved leaf instance must still be collected
            Assert.Contains(setup!.Files, f => f.FileRelativePath.EndsWith("leaf.sv", StringComparison.OrdinalIgnoreCase));
            // and the stale entry is surfaced instead of silently ignored
            Assert.Contains(setup.UnfoundModules, m => m.Contains("some_removed_module", StringComparison.Ordinal));
        }

        /// <summary>
        /// The top file itself is a compile unit: the simulator has to be given
        /// it. Nothing else adds it (the traversal only records the files it
        /// reaches through references).
        /// </summary>
        [Fact]
        public async Task TopFile_IsIncludedInFiles()
        {
            EnsurePluginRegistered();

            CodeEditor2.Data.Project project = CreateProject("simsetup_top", _root);

            pluginVerilog.Data.VerilogFile top = await CreateParsedFile(project, "top.sv",
                """
                module top;
                endmodule
                """);

            SystemVerilogCore.Data.SimulationSetup? setup = SystemVerilogCore.Data.SimulationSetup.Create(top);
            Assert.NotNull(setup);

            Assert.Contains(setup!.Files, f => f.FileRelativePath.EndsWith("top.sv", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(setup.GetAllFiles(), f => f.FileRelativePath.EndsWith("top.sv", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// An imported package and a class used by a variable declaration are
        /// compile units of the setup as well (they used to be skipped because
        /// the corresponding branches were left as TODO).
        /// </summary>
        [Fact]
        public async Task ImportedPackageAndClass_AreCollected()
        {
            EnsurePluginRegistered();

            CodeEditor2.Data.Project project = CreateProject("simsetup_pkg", _root);

            await CreateParsedFile(project, "mypkg.sv",
                """
                package mypkg;
                  localparam int W = 4;
                endpackage
                """);
            await CreateParsedFile(project, "packet.sv",
                """
                class Packet;
                  int v;
                endclass
                """);

            pluginVerilog.Data.VerilogFile top = await CreateParsedFile(project, "top.sv",
                """
                module top;
                  import mypkg::*;
                  Packet p;
                endmodule
                """);

            SystemVerilogCore.Data.SimulationSetup? setup = SystemVerilogCore.Data.SimulationSetup.Create(top);
            Assert.NotNull(setup);

            Assert.Contains(setup!.Files, f => f.FileRelativePath.EndsWith("mypkg.sv", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(setup.Files, f => f.FileRelativePath.EndsWith("packet.sv", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(setup.ImportFiles, f => f.FileRelativePath.EndsWith("mypkg.sv", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(setup.ClassFiles, f => f.FileRelativePath.EndsWith("packet.sv", StringComparison.OrdinalIgnoreCase));
            // the definition files must reach the compile list of the backend
            Assert.Contains(setup.GetAllFiles(), f => f.FileRelativePath.EndsWith("mypkg.sv", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(setup.GetAllFiles(), f => f.FileRelativePath.EndsWith("packet.sv", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// A file that declares several building blocks must be able to start
        /// the traversal from the requested one: Create(file, name) selects the
        /// block by name instead of taking the first non-class block.
        /// </summary>
        [Fact]
        public async Task CreateByName_SelectsTheRequestedBuildingBlock()
        {
            EnsurePluginRegistered();

            CodeEditor2.Data.Project project = CreateProject("simsetup_byname", _root);

            await CreateParsedFile(project, "leaf.sv",
                """
                module leaf;
                endmodule
                """);

            pluginVerilog.Data.VerilogFile top = await CreateParsedFile(project, "top.sv",
                """
                module first;
                endmodule

                module second;
                  leaf u_leaf();
                endmodule
                """);

            // "first" has no dependencies, "second" instances leaf
            SystemVerilogCore.Data.SimulationSetup? first =
                SystemVerilogCore.Data.SimulationSetup.Create(top, "first");
            Assert.NotNull(first);
            Assert.Equal("first", first!.TopName);
            Assert.DoesNotContain(first.Files, f => f.FileRelativePath.EndsWith("leaf.sv", StringComparison.OrdinalIgnoreCase));

            SystemVerilogCore.Data.SimulationSetup? second =
                SystemVerilogCore.Data.SimulationSetup.Create(top, "second");
            Assert.NotNull(second);
            Assert.Equal("second", second!.TopName);
            Assert.Contains(second.Files, f => f.FileRelativePath.EndsWith("leaf.sv", StringComparison.OrdinalIgnoreCase));

            // an unknown building block is refused instead of silently walking
            // the first block
            Assert.Null(SystemVerilogCore.Data.SimulationSetup.Create(top, "does_not_exist"));
        }

        /// <summary>
        /// Two instances of the same module with DIFFERENT parameter overrides
        /// must both contribute the files their own <c>generate</c> branch reaches.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The traversal memoises walked subtrees so a second instance path does
        /// not repeat the work. That key used to name only the file and the
        /// building block, so <c>u_wide</c> (WIDTH=8) hit the entry memoised for
        /// <c>u_narrow</c> (WIDTH=4) and its whole subtree was skipped: the file
        /// that only the WIDTH=8 branch instantiates was missing from the compile
        /// list. The key now carries the parameter overrides, which is what this
        /// test pins down.
        /// </para>
        /// <para>
        /// Reverting the fix makes this test fail with only one of the two branch
        /// files collected.
        /// </para>
        /// </remarks>
        [Fact]
        public async Task ParameterDependentGenerateBranches_AreBothCollected()
        {
            EnsurePluginRegistered();

            CodeEditor2.Data.Project project = CreateProject("simsetup_params", _root);

            await CreateParsedFile(project, "narrow.sv",
                """
                module narrow;
                endmodule
                """);

            await CreateParsedFile(project, "wide.sv",
                """
                module wide;
                endmodule
                """);

            // The child selects a different dependency per WIDTH.
            await CreateParsedFile(project, "child.sv",
                """
                module child #(parameter int WIDTH = 4) ();
                  generate
                    if (WIDTH == 4) begin : g_narrow
                      narrow u_narrow();
                    end else begin : g_wide
                      wide u_wide();
                    end
                  endgenerate
                endmodule
                """);

            // The top instantiates the SAME module twice, with different WIDTH.
            pluginVerilog.Data.VerilogFile top = await CreateParsedFile(project, "top.sv",
                """
                module top;
                  child #(.WIDTH(4)) u_narrow_inst();
                  child #(.WIDTH(8)) u_wide_inst();
                endmodule
                """);

            // The parameter-overridden parses are what the collector walks, and
            // they only exist once they have been produced: the base parse of
            // child.sv evaluates the default (WIDTH=4) and SKIPS the else branch
            // entirely (GenerateBlock does not descend into an inactive branch),
            // so the WIDTH=8 side is only reachable through an instance parse.
            // A real host produces them on demand; the test produces both here.
            await ParseInstancesOfAsync(top);

            SystemVerilogCore.Data.SimulationSetup? setup =
                SystemVerilogCore.Data.SimulationSetup.Create(top, "top");
            Assert.NotNull(setup);

            List<string> files = setup!.GetAllFiles()
                .Select(f => f.FileRelativePath)
                .ToList();

            Assert.Contains(files, p => p.EndsWith("narrow.sv", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(files, p => p.EndsWith("wide.sv", StringComparison.OrdinalIgnoreCase));
        }
    }
}
