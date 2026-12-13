using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Ordering.API.IntegrationTests.Auth;
using Ordering.Domain.Orders;
using Ordering.Domain.ValueObjects;
using Testcontainers.MsSql;
using Wolverine;
using Wolverine.Runtime;
using Wolverine.Runtime.Serialization;
using Wolverine.Tracking;

namespace Ordering.API.IntegrationTests;

public sealed class OrderingApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly MsSqlContainer _db =
        new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();

        var connectionString = new SqlConnectionStringBuilder(_db.GetConnectionString())
        {
            InitialCatalog = "OrderingTests"
        }.ConnectionString
        ;

        // Read by LocalEnvLoader and Program.cs before Build()
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", connectionString);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Auth:RequireHttpsMetadata", "false");

        builder.ConfigureServices(services =>
        {
            services.RunWolverineInSoloMode();
            services.DisableAllExternalWolverineTransports();
            services.ConfigureWolverine(opts =>
                opts.ApplicationAssembly = typeof(Program).Assembly);
            // Trust tokens signed by TestJwt instead of fetching Keycloak's keys
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
            {
                o.Configuration = new OpenIdConnectConfiguration { Issuer = TestJwt.Issuer };
                o.Configuration.SigningKeys.Add(TestJwt.SigningKey);
            });    
        });
    }

    public HttpClient CreateClientAs(string userId, params string[] roles)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
             new AuthenticationHeaderValue("Bearer", TestJwt.CreateToken(userId, roles));
        return client;
    }

    // Hand a message straight to its handler and wait for everything it triggers
    public Task<ITrackedSession> RunMessageAsync(object message) =>
        Services.GetRequiredService<IHost>()
            .TrackActivity()
            .Timeout(TimeSpan.FromSeconds(30))
            .InvokeMessageAndWaitAsync(message);
    public async Task<Order> SeedOrderAsync(string buyerId)
    {
        var order = Order.Create(
            buyerId,
            Address.Create("Tahrir St", "Cairo", "Egypt", "11511"),
            "EGP");
        order.AddItem(Guid.NewGuid(), "Phone", Money.Of(100, "EGP"), 1);
        using var scope = Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        repo.Add(order);
        await repo.SaveChangesAsync(CancellationToken.None);
        return order;
    }

    public async Task<Order?> FindOrderAsync(OrderId id)
    {
        using var scope = Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        return await repo.GetByIdAsync(id, CancellationToken.None);
    }
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }

    // contracts
    // The exact serializer Wolverine uses on the wire
    public IMessageSerializer MessageSerializer =>
        Services.GetRequiredService<IWolverineRuntime>().Options.DefaultSerializer;
}