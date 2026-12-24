
using Microsoft.EntityFrameworkCore;
using BuildingBlocks;
using Wolverine;
using Wolverine.RabbitMQ;
using Wolverine.SqlServer;
using Wolverine.EntityFrameworkCore;
using Catalog.Infrastructure.Data;
using BuildingBlocks.Contracts.Catalog;
using JasperFx.Resources;
using Catalog.Application.Queries;
using Catalog.Infrastructure.Queries;
using Microsoft.Extensions.Caching.Hybrid;
using BuildingBlocks.Authentication;
using Wolverine.ErrorHandling;
using Catalog.Domain.Exceptions;
using Catalog.API.GrpcServices;

LocalEnvLoader.LoadLocalDotEnv();   // ⭐ لو شغّلت المشروع على جهازك، حط سطر ConnectionStrings__DefaultConnection في ملف .env
var builder = WebApplication.CreateBuilder(args);


builder.AddServiceDefaults<CatalogDbContext>("Catalog");   // ⭐ بدل كل كود التسجيل القديم
// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddGrpc();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();



var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")!;
builder.Services.AddDbContext<CatalogDbContext>(
    options => options.UseSqlServer(connectionString),   // EnableRetryOnFailure removed
    optionsLifetime: ServiceLifetime.Singleton);

// Read-side queries (DbContext + HybridCache)
builder.Services.AddScoped<ICatalogQueries, CatalogQueries>();

builder.Host.UseWolverine(opts =>
{
    opts.UseRuntimeCompilation();   // 👈 الجديد
    // 1) الاتصال (نفس متغيرات الـ .env)
    opts.UseRabbitMq(f =>
    {
        f.HostName = builder.Configuration["RabbitMq:HostName"]!;
        f.UserName = builder.Configuration["RabbitMq:UserName"]!;
        f.Password = builder.Configuration["RabbitMq:Password"]!;
    })
    .AutoProvision();   // اعمل الـ Exchanges والـ Queues لوحدك


  // NEW 1) Store outgoing messages in Basket's own database (schema "wolverine")
    opts.PersistMessagesWithSqlServer(connectionString, "wolverine");

  // NEW 2) Let Wolverine join EF Core's transaction
    opts.UseEntityFrameworkCoreTransactions();

    // NEW 3) Every outgoing message goes through the durable outbox
    opts.Policies.UseDurableOutboxOnAllSendingEndpoints();


    // 4) الرسالة دي تروح على الـ Exchange ده
    opts.PublishMessage<ProductPriceChangedIntegrationEvent>()
        .ToRabbitExchange("product-price-changed");

    // NEW 11.2) Catalog owns this queue: only Catalog receives ReserveStock
    opts.ListenToRabbitQueue("catalog.reserve-stock")
        .UseDurableInbox();  
    // NEW 11.6) Compensation commands get their own queue
    opts.ListenToRabbitQueue("catalog.release-stock")
        .UseDurableInbox();      

    // NEW 11.2) The two replies go to their own exchanges
    opts.PublishMessage<StockReservedIntegrationEvent>()
        .ToRabbitExchange("stock-reserved");
    opts.PublishMessage<StockReservationFailedIntegrationEvent>()
        .ToRabbitExchange("stock-reservation-failed");   

        // NEW 11.3) RowVersion conflict: someone changed the row first.
    // Retry fast: each attempt opens a fresh DbContext and re-reads the real stock.
    opts.OnException<DbUpdateConcurrencyException>()
        .RetryWithCooldown(
            TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(100),
            TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(400),
            TimeSpan.FromMilliseconds(800), TimeSpan.FromMilliseconds(1600))
        .Then.MoveToErrorQueue();
    // A broken business rule: retrying won't help
    opts.OnException<DomainException>().MoveToErrorQueue();
    // Anything else: same policy as Basket and Ordering
    opts.OnException<Exception>()
        .RetryWithCooldown(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10))
        .Then.ScheduleRetry(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5))
        .Then.MoveToErrorQueue();    

});
// NEW 4) Create Wolverine's tables at startup
builder.Services.AddResourceSetupOnStartup();    


// L2: Redis (shared by all Catalog instances)
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
    options.InstanceName = "catalog:";   // every key starts with "catalog:"
});

// HybridCache = L1 (memory) + L2 (Redis above, picked up automatically)
builder.Services.AddHybridCache(options =>
{
    options.DefaultEntryOptions = new HybridCacheEntryOptions
    {
        Expiration = TimeSpan.FromMinutes(10),           // how long in Redis
        LocalCacheExpiration = TimeSpan.FromSeconds(30)  // how long in memory (short on purpose)
    };
});

builder.AddJwtAuthentication();
var app = builder.Build();

// 15.7 part 6: broken on purpose. The Catalog refuses to start in Production.
if (app.Environment.IsProduction())
    throw new InvalidOperationException("Broken on purpose (15.7 part 6)");
app.UseServiceDefaults();                       // ⭐ بدل كود الـ middleware والـ health
await app.MigrateDatabaseAsync<CatalogDbContext>();   // ⭐ بدل كود الـ migration


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}


app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGrpcService<ProductCatalogService>();
app.Run();
