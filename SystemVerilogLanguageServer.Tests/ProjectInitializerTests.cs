using System.Collections.Generic;
using SystemVerilogCore.Verilog;
using SystemVerilogLanguageServer.Server;
using SystemVerilogLanguageServerWrapper;
using Xunit;

namespace SystemVerilogLanguageServer.Tests;

/// <summary>
/// <see cref="IProjectInitializer"/> is the seam that lets a host configure a
/// project the moment the server creates it.
///
/// <para>
/// It exists because the per-project parser settings are live objects, not
/// serialisable values: a system-task parser is a delegate, so a wire format
/// could only carry the declarative half. The host therefore gets the project
/// itself and writes whatever it needs in C#.
/// </para>
///
/// <para>
/// These tests pin the two things that are easy to get wrong: the hook must run
/// <b>once</b>, at creation (a later re-apply would invalidate a live parse
/// result), and an unset setting must leave the server's default alone.
/// </para>
/// </summary>
public class ProjectInitializerTests
{
    /// <summary>Records the projects it was handed, so "once" can be asserted.</summary>
    private sealed class CountingInitializer : IProjectInitializer
    {
        public List<string> Names { get; } = new();

        public void ProjectInitialized(SystemVerilogCore.Projects.IVerilogProject project)
            => Names.Add(project.Name);
    }

    [Fact]
    public void ProjectInitializer_RunsOnceAtCreation()
    {
        InMemorySystemVerilogCore core = new();
        CountingInitializer initializer = new();
        core.ProjectInitializer = initializer;

        InMemoryProject first = core.GetOrCreateProject("alpha");
        // A second lookup of the same project must not re-apply the settings: the
        // project may already have a parse result, which a settings change would
        // silently invalidate.
        InMemoryProject again = core.GetOrCreateProject("alpha");

        Assert.Same(first, again);
        Assert.Equal(new[] { "alpha" }, initializer.Names);
    }

    [Fact]
    public void ProjectInitializer_RunsForEachProject()
    {
        InMemorySystemVerilogCore core = new();
        CountingInitializer initializer = new();
        core.ProjectInitializer = initializer;

        core.GetOrCreateProject("alpha");
        core.GetOrCreateProject("beta");

        Assert.Equal(new[] { "alpha", "beta" }, initializer.Names);
    }

    [Fact]
    public void ProjectInitializer_NoHookIsFine()
    {
        InMemorySystemVerilogCore core = new();
        // No hook installed: the standalone server's behaviour.
        InMemoryProject project = core.GetOrCreateProject("alpha");
        Assert.NotNull(project);
    }

    /// <summary>
    /// The wrapper applies the <c>projects:</c> section to the parser settings.
    /// </summary>
    [Fact]
    public void WrapperInitializer_AppliesDelimitersAndSystemTasks()
    {
        WrapperSettings settings = new();
        settings.Projects.Entries["*"] = new WrapperProjectSettings
        {
            AnnotationKeyValueDelimiter = "=",
            AnnotationSeparator = ";",
            SystemTasksAdd = new List<string> { "$my_task" },
            SystemTasksRemove = new List<string> { "$display" },
        };

        VerilogProjectSettings parserSettings = new();
        new WrapperProjectInitializer(settings).ApplyTo("alpha", parserSettings);

        Assert.Equal("=", parserSettings.AnnotationKeyValueDelimiter);
        Assert.Equal(";", parserSettings.AnnotationSeparator);
        Assert.True(parserSettings.SystemTaskParsers.ContainsKey("$my_task"));
        Assert.False(parserSettings.SystemTaskParsers.ContainsKey("$display"));
    }

    /// <summary>
    /// A project's own entry overrides the <c>"*"</c> default field by field, so a
    /// project that changes one delimiter inherits the rest.
    /// </summary>
    [Fact]
    public void WrapperInitializer_MergesTheDefaultAndTheProjectEntry()
    {
        WrapperSettings settings = new();
        settings.Projects.Entries["*"] = new WrapperProjectSettings
        {
            AnnotationKeyValueDelimiter = "=",
            AnnotationSeparator = ";",
            SystemTasksAdd = new List<string> { "$from_default" },
        };
        settings.Projects.Entries["alpha"] = new WrapperProjectSettings
        {
            AnnotationKeyValueDelimiter = ":",
        };

        WrapperProjectInitializer initializer = new(settings);

        VerilogProjectSettings alpha = new();
        initializer.ApplyTo("alpha", alpha);
        Assert.Equal(":", alpha.AnnotationKeyValueDelimiter);   // own entry wins
        Assert.Equal(";", alpha.AnnotationSeparator);           // inherited
        Assert.True(alpha.SystemTaskParsers.ContainsKey("$from_default"));

        VerilogProjectSettings beta = new();
        initializer.ApplyTo("beta", beta);
        Assert.Equal("=", beta.AnnotationKeyValueDelimiter);    // default only
    }

    /// <summary>
    /// An unset field leaves the server's default in place. Writing an empty
    /// string would quietly break every annotation in the project.
    /// </summary>
    [Fact]
    public void WrapperInitializer_LeavesUnsetSettingsAlone()
    {
        WrapperSettings settings = new();
        settings.Projects.Entries["*"] = new WrapperProjectSettings
        {
            AnnotationKeyValueDelimiter = "=",
        };

        VerilogProjectSettings parserSettings = new();
        string separatorBefore = parserSettings.AnnotationSeparator;

        new WrapperProjectInitializer(settings).ApplyTo("alpha", parserSettings);

        Assert.Equal("=", parserSettings.AnnotationKeyValueDelimiter);
        Assert.Equal(separatorBefore, parserSettings.AnnotationSeparator);
    }

    /// <summary>
    /// No <c>projects:</c> section means no project is touched at all.
    /// </summary>
    [Fact]
    public void WrapperInitializer_WithNoSectionChangesNothing()
    {
        VerilogProjectSettings parserSettings = new();
        string delimiterBefore = parserSettings.AnnotationKeyValueDelimiter;

        new WrapperProjectInitializer(new WrapperSettings()).ApplyTo("alpha", parserSettings);

        Assert.Equal(delimiterBefore, parserSettings.AnnotationKeyValueDelimiter);
    }

    /// <summary>
    /// The annotation command words are settable by role name, and an unknown role
    /// is reported rather than silently ignored.
    /// </summary>
    [Fact]
    public void WrapperInitializer_SetsAnnotationCommandWords()
    {
        WrapperSettings settings = new();
        settings.Projects.Entries["*"] = new WrapperProjectSettings
        {
            AnnotationCommands = new Dictionary<string, string>
            {
                ["synchronized"] = "@synch",
                ["scope"] = "@where",
            },
        };

        VerilogProjectSettings parserSettings = new();
        new WrapperProjectInitializer(settings).ApplyTo("alpha", parserSettings);

        Assert.Equal("@synch", parserSettings.AnnotationCommands.Synchronized);
        Assert.Equal("@where", parserSettings.AnnotationCommands.Scope);
        // untouched roles keep their defaults
        Assert.Equal("@clock", parserSettings.AnnotationCommands.Clock);
    }
}
