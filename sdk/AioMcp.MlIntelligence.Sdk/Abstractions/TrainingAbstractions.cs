using AioMcp.MlIntelligence.Sdk.Models;

namespace AioMcp.MlIntelligence.Sdk.Abstractions;

/// <summary>
/// Receives asynchronous progress, telemetry, checkpoint and warning reports from a training job.
/// </summary>
/// <remarks>
/// All sink methods are safe to call from background threads. The root container persists the data
/// and publishes corresponding events on the core AIO-MCP event bus. Await each call so ordering is
/// preserved and data is durable before the job reports completion.
/// </remarks>
public interface IAiTrainingJobSink
{
    /// <summary>Reports coarse job progress.</summary>
    /// <param name="progress">The progress snapshot.</param>
    /// <param name="cancellationToken">A token that cancels reporting.</param>
    Task ReportProgressAsync(AiJobProgress progress, CancellationToken cancellationToken = default);

    /// <summary>Reports one training telemetry sample.</summary>
    /// <param name="telemetry">The telemetry sample.</param>
    /// <param name="cancellationToken">A token that cancels reporting.</param>
    Task ReportTelemetryAsync(AiTrainingTelemetry telemetry, CancellationToken cancellationToken = default);

    /// <summary>Reports a newly created checkpoint.</summary>
    /// <param name="checkpoint">Checkpoint information including the project-relative path.</param>
    /// <param name="cancellationToken">A token that cancels reporting.</param>
    Task ReportCheckpointAsync(AiCheckpointInfo checkpoint, CancellationToken cancellationToken = default);

    /// <summary>Reports a non-fatal warning that should be visible in job status.</summary>
    /// <param name="message">The warning message.</param>
    /// <param name="cancellationToken">A token that cancels reporting.</param>
    Task ReportWarningAsync(string message, CancellationToken cancellationToken = default);
}

/// <summary>
/// A running training job returned by <see cref="IAiTrainingJobExecutor.StartAsync"/>.
/// </summary>
/// <remarks>
/// The run has an independent lifetime from the chat or MCP request that submitted it. The executor
/// must observe the cancellation token passed to <see cref="IAiTrainingJobExecutor.StartAsync"/> for job cancellation and
/// report completion through <see cref="Completion"/>. Pause and resume are optional capabilities.
/// </remarks>
public interface IAiTrainingJobRun
{
    /// <summary>
    /// Gets a task that completes when the job finishes, fails, is cancelled or is disposed.
    /// </summary>
    /// <remarks>
    /// The task should complete with an <see cref="AiTrainingJobResult"/>; throwing
    /// <see cref="OperationCanceledException"/> signals cancellation. Throwing any other exception
    /// is treated as a structured training failure by the job manager.
    /// </remarks>
    Task<AiTrainingJobResult> Completion { get; }

    /// <summary>Gets a value indicating whether <see cref="PauseAsync"/> is supported by this run.</summary>
    bool SupportsPause { get; }

    /// <summary>Gets a value indicating whether <see cref="ResumeAsync"/> is supported by this run.</summary>
    bool SupportsResume { get; }

    /// <summary>Requests that a paused run resume.</summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    Task ResumeAsync(CancellationToken cancellationToken);

    /// <summary>Requests a running job to pause.</summary>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    Task PauseAsync(CancellationToken cancellationToken);

    /// <summary>Requests the job to stop and release resources cooperatively.</summary>
    /// <param name="cancellationToken">A token that cancels the cancellation request.</param>
    Task CancelAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Starts training jobs in the background for one or more AI disciplines.
/// </summary>
/// <remarks>
/// <para>
/// The root container validates a job with <see cref="Validate"/>, persists it, and then calls
/// <see cref="StartAsync"/> in the background with its own cancellation token. Implementations
/// should return a run handle promptly (start the actual training before returning) and must not
/// block on job completion inside <see cref="StartAsync"/>.
/// </para>
/// <para>
/// The executor is responsible for the training itself; the root container owns job lifetime,
/// persistence, status transitions, telemetry storage, artifact registration and event publication.
/// </para>
/// </remarks>
public interface IAiTrainingJobExecutor : IAiExtension
{
    /// <summary>Gets discipline identifiers this executor supports; use <c>*</c> for all disciplines.</summary>
    IReadOnlyList<string> Disciplines { get; }

    /// <summary>Synchronously validates a job configuration before submission.</summary>
    /// <param name="context">The validation context.</param>
    /// <returns>Validation errors and warnings.</returns>
    AiTrainingValidationResult Validate(AiTrainingJobValidationContext context);

    /// <summary>Starts the job in the background and returns a handle to the running job.</summary>
    /// <param name="context">The job start context including the reporting sink and working directory.</param>
    /// <param name="cancellationToken">A token cancelled when the job is cancelled or the container shuts down.</param>
    /// <returns>The running job handle.</returns>
    Task<IAiTrainingJobRun> StartAsync(AiTrainingJobStartContext context, CancellationToken cancellationToken);
}
