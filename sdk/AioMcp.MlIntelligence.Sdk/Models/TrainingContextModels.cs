using AioMcp.MlIntelligence.Sdk.Abstractions;

namespace AioMcp.MlIntelligence.Sdk.Models;

/// <summary>Result of synchronously validating a training job configuration.</summary>
public sealed record AiTrainingValidationResult
{
    /// <summary>Gets a value indicating whether the configuration is valid and the job may be submitted.</summary>
    public bool IsValid { get; init; } = true;

    /// <summary>Gets validation errors that block submission.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Gets non-blocking warnings the caller should surface to the user.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Creates a valid result with optional warnings.</summary>
    /// <param name="warnings">Non-blocking warnings.</param>
    public static AiTrainingValidationResult Valid(params string[] warnings) =>
        new() { IsValid = true, Warnings = warnings };

    /// <summary>Creates an invalid result with errors and optional warnings.</summary>
    /// <param name="errors">Blocking validation errors.</param>
    /// <param name="warnings">Non-blocking warnings.</param>
    public static AiTrainingValidationResult Invalid(IReadOnlyList<string> errors, IReadOnlyList<string>? warnings = null) =>
        new() { IsValid = false, Errors = errors, Warnings = warnings ?? [] };
}

/// <summary>Context passed to a training executor for synchronous validation before a job is accepted.</summary>
public sealed record AiTrainingJobValidationContext
{
    /// <summary>Gets the candidate job definition.</summary>
    public required AiTrainingJobDefinition Job { get; init; }

    /// <summary>Gets the owning project.</summary>
    public required AiProject Project { get; init; }

    /// <summary>Gets the experiment the job runs for.</summary>
    public required AiExperimentRecord Experiment { get; init; }

    /// <summary>Gets the absolute path of the AI project root.</summary>
    public required string ProjectRootPath { get; init; }
}

/// <summary>Context passed to a training executor when starting a job in the background.</summary>
public sealed record AiTrainingJobStartContext
{
    /// <summary>Gets the job definition.</summary>
    public required AiTrainingJobDefinition Job { get; init; }

    /// <summary>Gets the owning project.</summary>
    public required AiProject Project { get; init; }

    /// <summary>Gets the experiment the job runs for.</summary>
    public required AiExperimentRecord Experiment { get; init; }

    /// <summary>Gets the absolute path of the AI project root.</summary>
    public required string ProjectRootPath { get; init; }

    /// <summary>Gets the absolute job working directory inside the AI project (<c>.aio-ai/runs/{jobId}</c>).</summary>
    public required string WorkingDirectory { get; init; }

    /// <summary>Gets the sink used to report progress, telemetry, checkpoints and warnings.</summary>
    public required IAiTrainingJobSink Sink { get; init; }
}
