namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Describes one parameter accepted by a project template.</summary>
public sealed record AiTemplateParameter
{
    /// <summary>Gets the parameter name used in <see cref="AiProjectTemplateRequest.Parameters"/>.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the parameter description shown to callers.</summary>
    public string Description { get; init; } = "";

    /// <summary>Gets a value indicating whether the caller must supply a value.</summary>
    public bool Required { get; init; }

    /// <summary>Gets the default value applied when the caller omits the parameter, if any.</summary>
    public string? DefaultValue { get; init; }

    /// <summary>Gets a value type hint such as <c>string</c>, <c>path</c>, <c>number</c> or <c>boolean</c>.</summary>
    public string Type { get; init; } = "string";
}

/// <summary>Input passed to a project template when planning scaffolding.</summary>
public sealed record AiProjectTemplateRequest
{
    /// <summary>Gets the generated project identifier.</summary>
    public required string ProjectId { get; init; }

    /// <summary>Gets the project name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the project description.</summary>
    public string Description { get; init; } = "";

    /// <summary>Gets the project objective and success criteria.</summary>
    public string Objective { get; init; } = "";

    /// <summary>Gets the selected AI discipline identifier.</summary>
    public string DisciplineId { get; init; } = "";

    /// <summary>Gets the selected AI framework identifier, when the project uses one.</summary>
    public string? FrameworkId { get; init; }

    /// <summary>Gets caller-supplied template parameter values.</summary>
    public IReadOnlyDictionary<string, string> Parameters { get; init; } = new Dictionary<string, string>();
}

/// <summary>A file proposed by a project template scaffold plan.</summary>
public sealed record AiTemplateFile
{
    /// <summary>Gets the file path relative to the AI project root.</summary>
    public required string Path { get; init; }

    /// <summary>Gets the UTF-8 text content of the file.</summary>
    public string Content { get; init; } = "";

    /// <summary>Gets a description of the file's purpose.</summary>
    public string? Description { get; init; }

    /// <summary>Gets a value indicating whether an existing file may be overwritten. Defaults to <see langword="false"/>.</summary>
    public bool Overwrite { get; init; }
}

/// <summary>
/// A side-effect-free plan produced by a project template. The root container validates and applies it.
/// </summary>
public sealed record AiProjectTemplatePlan
{
    /// <summary>Gets directories to create, relative to the AI project root.</summary>
    public IReadOnlyList<string> Directories { get; init; } = [];

    /// <summary>Gets files to create, relative to the AI project root.</summary>
    public IReadOnlyList<AiTemplateFile> Files { get; init; } = [];

    /// <summary>Gets configuration merged into the project metadata under <c>configuration</c>.</summary>
    public IReadOnlyDictionary<string, JsonElement> Configuration { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>Gets additional lifecycle stages contributed by the template.</summary>
    public IReadOnlyList<AiProjectStageDefinition> Stages { get; init; } = [];

    /// <summary>Gets guidance or explanation notes returned to the caller.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>A per-template parameter value validated by the caller.</summary>
public sealed record AiTemplateParameterValue
{
    /// <summary>Gets the parameter name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the effective value after defaults are applied.</summary>
    public string? Value { get; init; }

    /// <summary>Gets a value indicating whether the parameter was supplied by the caller.</summary>
    public bool Provided { get; init; }
}
