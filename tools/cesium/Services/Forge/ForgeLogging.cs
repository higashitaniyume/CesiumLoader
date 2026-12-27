#nullable enable
using Microsoft.Extensions.Logging;

namespace Apcsm.Services.Forge;

/// <summary>
/// Provides structured <see cref="ILogger"/> instances writing to stderr so stdout remains
/// clean for human tables and machine-readable <c>--json</c> output.
/// </summary>
internal static class ForgeLogging
{
    public static ILoggerFactory CreateFactory(bool verbose = false)
    {
        var envVerbose = string.Equals(
            Environment.GetEnvironmentVariable("APCSM_VERBOSE"),
            "1",
            StringComparison.OrdinalIgnoreCase);

        var minLevel = (verbose || envVerbose) ? LogLevel.Debug : LogLevel.Warning;
        return LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(minLevel);
            builder.AddConsole(options =>
            {
                options.LogToStandardErrorThreshold = LogLevel.Trace;
            });
            builder.AddSimpleConsole(options =>
            {
                options.SingleLine = true;
                options.TimestampFormat = "HH:mm:ss ";
            });
        });
    }
}
