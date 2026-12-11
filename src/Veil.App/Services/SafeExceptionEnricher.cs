using System.Text;
using Serilog.Core;
using Serilog.Events;

namespace Veil.App.Services;

/// <summary>
/// Adds exception type names and stack traces to a log event. The exception message is deliberately
/// never written, because it can echo document content (a sensitive value would leak into the log file).
/// </summary>
public sealed class SafeExceptionEnricher : ILogEventEnricher
{
    /// <summary>Name of the log event property that carries the sanitized exception text.</summary>
    public const string PropertyName = "ExceptionDetail";

    /// <inheritdoc />
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(propertyFactory);

        if (logEvent.Exception is null)
        {
            return;
        }

        logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(PropertyName, Describe(logEvent.Exception)));
    }

    private static string Describe(Exception exception)
    {
        var builder = new StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            builder.AppendLine().Append(current.GetType().FullName).AppendLine();
            builder.Append(current.StackTrace);
        }

        return builder.ToString();
    }
}
