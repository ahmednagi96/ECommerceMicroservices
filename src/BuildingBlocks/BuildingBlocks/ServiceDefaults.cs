using System.Diagnostics;
using BuildingBlocks.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;
using Serilog.Events;

namespace BuildingBlocks;

public static class ServiceDefaults
{
    // ① التسجيل: قبل builder.Build()
    public static WebApplicationBuilder AddServiceDefaults<TDbContext>(
        this WebApplicationBuilder builder, string serviceName)
        where TDbContext : DbContext
    {
                // 4.4 + 13.4: logs -> Console + OTLP (Aspire Dashboard)
        builder.Services.AddSerilog(lc => lc
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .MinimumLevel.Override("Grpc.Net.Client.Internal.RetryCall", LogEventLevel.Debug)   // one line per gRPC attempt
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName)
            .WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {Service} {TraceId} {Message:lj}{NewLine}{Exception}")
            .WriteTo.OpenTelemetry(o =>
            {
                o.ResourceAttributes = new Dictionary<string, object> { ["service.name"] = serviceName };
                // the sink's own export calls must not become Spans
                o.OnBeginSuppressInstrumentation = OpenTelemetry.SuppressInstrumentationScope.Begin;
            }));
         
            

        // 4.3: شكل الأخطاء
        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

        // 4.1: فحص الصحة
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["live"])
            .AddDbContextCheck<TDbContext>(tags: ["ready"]);

                // 13.2: traces (Spans) -> OTLP -> Aspire Dashboard
        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(o =>
                    o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
                .AddHttpClientInstrumentation()
                .AddSqlClientInstrumentation(o =>
                    o.Filter = _ => Activity.Current is not null)   // drop SQL with no parent (Wolverine polling)
                .AddSource("Wolverine")   // 13.3: send / receive / handle spans
                .AddOtlpExporter())
            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()   // http.server.request.duration
                .AddHttpClientInstrumentation()   // http.client.request.duration (gRPC to Catalog too)
                .AddMeter("System.Runtime")       // .NET built-in: memory, GC, CPU, thread pool
                .AddMeter("Wolverine*")   
                .AddMeter("ECommerce.*")          // 13.4: our own business meters        // messages sent / handled / failed / dead-lettered
                .AddOtlpExporter());   

        return builder;
    }

    // ② الاستخدام: بعد builder.Build()
    public static WebApplication UseServiceDefaults(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseSerilogRequestLogging(o => o.GetLevel = (ctx, _, ex) =>
            ex is not null || ctx.Response.StatusCode >= 500 ? LogEventLevel.Error
            : ctx.Request.Path.StartsWithSegments("/health") ? LogEventLevel.Verbose   // dropped
            : LogEventLevel.Information);
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = c => c.Tags.Contains("live") });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") });

        return app;
    }

    // 4.2: Migration مع Fail Fast
    public static async Task MigrateDatabaseAsync<TDbContext>(this WebApplication app)
        where TDbContext : DbContext
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
        try
        {
            await db.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            app.Logger.LogCritical(ex, "Database migration failed. Shutting down.");
            throw;
        }
    }
}