using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;

namespace BuildingBlocks.Observability;

public static class ObservabilityExtensions
{
    // 13.2 -> 13.5: logs + traces + metrics -> Console + OTLP
    public static WebApplicationBuilder AddObservability(
        this WebApplicationBuilder builder, string serviceName)
    {
        builder.Services.AddSerilog(lc => lc
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .MinimumLevel.Override("Grpc.Net.Client.Internal.RetryCall", LogEventLevel.Debug)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName)
            .WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {Service} {TraceId} {Message:lj}{NewLine}{Exception}")
            .WriteTo.OpenTelemetry(o =>
            {
                o.ResourceAttributes = new Dictionary<string, object> { ["service.name"] = serviceName };
                o.OnBeginSuppressInstrumentation = OpenTelemetry.SuppressInstrumentationScope.Begin;
            }));

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(o =>
                    o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation(o =>
                    o.Filter = _ => Activity.Current is not null)
                .AddSource("Wolverine")
                .AddSource("Yarp.ReverseProxy")          // 13.5: the gateway's forwarding step
                .AddOtlpExporter())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddMeter("System.Runtime")
                .AddMeter("Wolverine*")
                .AddMeter("ECommerce.*")
                .AddOtlpExporter());

        return builder;
    }

    // One tidy log line per request, /health dropped
    public static WebApplication UseObservability(this WebApplication app)
    {
        app.UseSerilogRequestLogging(o => o.GetLevel = (ctx, _, ex) =>
            ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
            : ctx.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose
            : LogEventLevel.Information);

        return app;
    }
}