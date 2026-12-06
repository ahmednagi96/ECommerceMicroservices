using System.Diagnostics;
using BuildingBlocks.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

namespace BuildingBlocks;

public static class ServiceDefaults
{
    // ① التسجيل: قبل builder.Build()
    public static WebApplicationBuilder AddServiceDefaults<TDbContext>(
        this WebApplicationBuilder builder, string serviceName)
        where TDbContext : DbContext
    {
        // 4.4: اللوجز
        builder.Services.AddSerilog(lc => lc
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Service", serviceName)
            .WriteTo.Console(outputTemplate:
                "[{Timestamp:HH:mm:ss} {Level:u3}] {Service} {TraceId} {Message:lj}{NewLine}{Exception}"));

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
                .AddOtlpExporter());    

        return builder;
    }

    // ② الاستخدام: بعد builder.Build()
    public static WebApplication UseServiceDefaults(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseSerilogRequestLogging();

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