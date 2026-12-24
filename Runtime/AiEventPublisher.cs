using AioMcp.MlIntelligence.Sdk;
using AIO.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Abstractions;
using AioMcp.MlIntelligence.Sdk.Eventing;
using AioMcp.MlIntelligence.Sdk.Extensibility;

namespace AioMcp.Plugins.MlIntelligence.Runtime;

/// <summary>
/// Publishes root container events on the core AIO-MCP event bus and fans them out to project
/// telemetry storage and registered observability providers. Observability failures never break
/// the originating operation.
/// </summary>
internal sealed class AiEventPublisher
{
    private readonly IPluginContext _context;
    private readonly IAiExtensionRegistry _registry;
    private readonly IPluginLogger _logger;

    public AiEventPublisher(IPluginContext context, IAiExtensionRegistry registry)
    {
        _context = context;
        _registry = registry;
        _logger = context.Logger;
    }

    /// <summary>Publishes an event. Subscriber failures are logged and never propagated.</summary>
    public async Task PublishAsync<TEvent>(TEvent @event, string? projectRootPath = null, CancellationToken cancellationToken = default)
        where TEvent : AioEvent
    {
        try
        {
            await _context.Events.PublishAsync(@event, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warn($"Event '{@event.EventType}' had subscriber failures: {Flatten(ex)}");
        }

        if (!string.IsNullOrWhiteSpace(projectRootPath))
        {
            try
            {
                var paths = new AiProjectPaths(projectRootPath!, ".");
                var line = System.Text.Json.JsonSerializer.Serialize(@event, AioJson.Options);
                await AtomicFile.AppendLineAsync(paths.EventsFile, line, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warn($"Could not append event '{@event.EventType}' to project telemetry: {ex.Message}");
            }
        }

        await NotifyObserversAsync(@event, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Publishes the capability execution event on a best-effort basis.</summary>
    public Task PublishCapabilityExecutedAsync(
        string capabilityId,
        bool succeeded,
        double durationMs,
        string? errorCode,
        string? error,
        CancellationToken cancellationToken) =>
        PublishSafeAsync(new AiCapabilityExecutedEvent
        {
            SourcePluginId = AiContainerSdkInfo.RootPluginId,
            CapabilityId = capabilityId,
            Succeeded = succeeded,
            DurationMs = durationMs,
            ErrorCode = errorCode,
            Error = error
        });

    /// <summary>Publishes an event on a best-effort basis, swallowing cancellation and failures.</summary>
    public async Task PublishSafeAsync<TEvent>(TEvent @event, string? projectRootPath = null)
        where TEvent : AioEvent
    {
        try
        {
            await PublishAsync(@event, projectRootPath, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Warn($"Best-effort publication of '{@event.EventType}' failed: {ex.Message}");
        }
    }

    private async Task NotifyObserversAsync(IAioEvent @event, CancellationToken cancellationToken)
    {
        foreach (var provider in _registry.GetAll<IAiObservabilityProvider>())
        {
            try
            {
                await provider.ObserveAsync(@event, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warn($"Observability provider '{provider.Id}' failed for '{@event.EventType}': {ex.Message}");
            }
        }
    }

    private static string Flatten(Exception exception)
    {
        if (exception is AggregateException aggregate)
        {
            return string.Join("; ", aggregate.InnerExceptions.Select(inner => inner.Message));
        }

        return exception.Message;
    }
}
