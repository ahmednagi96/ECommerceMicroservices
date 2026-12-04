# الموديول 12: gRPC بين Basket و Catalog

Dec 4, 2026 · @Ahmed Nagi

## المقدمة

الموديول ده غيّر الاتصال المتزامن من (Basket) لـ (Catalog) من (REST + JSON) لـ (gRPC): عقد واحد في ملف `.proto`، وكود متولّد للناحيتين، و (Protobuf) على (HTTP/2)، ومعاه (Deadline) و (Retry) بطريقة (gRPC) نفسه.

مكانه في الكورس: **المرحلة الرابعة**، بعد الموديول 11 (Saga)، وقبل الموديول 13 (Observability). النتيجة في الاختبار: **9 من 10**. القرارات في **ADR-009**.

**المشكلة في المشروع قبل الموديول:**

1. العقد بين الخدمتين متكتب مرتين بالإيد: `CatalogProductDto` في Basket و `ProductResponse` في Catalog.
2. لو حقل اتغيّر اسمه في Catalog، الـ Build بينجح، و Basket بيقرا 0 في السكوت.
3. الـ (URL) نص عادي، وأي غلط فيه بيبان وقت التشغيل بس.

**خريطة الدروس:**

| الدرس | الموضوع |
| --- | --- |
| 12.1 | ليه (gRPC)؟ المشكلة والفكرة، و (gRPC) مقابل (REST) مقابل (RabbitMQ). |
| 12.2 | العقد `catalog.proto`: السطور والأنواع و `DecimalValue`، ومكان الملف وتوليد الكود. |
| 12.3 | Catalog يبقى (gRPC Server)، ومشكلة (HTTP/2) جوه Docker، وبابين. |
| 12.4 | Basket يبقى (gRPC Client) من غير ما نلمس الـ (Controller)، ونكسر العقد بقصد. |
| 12.5 | الـ (Deadline)، وأكواد الأخطاء، والـ (Retry)، وتعديل العقد من غير كسر. |
| 12.6 | الاختبار، و ADR-009، والتنضيف، والملف ده. |

**المراجع:** توثيق مايكروسوفت لـ (gRPC) في .NET (الـ Protobuf و HTTP/2 و Deadlines و Retries)، و grpc.io (Deadlines و Retry)، و Protocol Buffers Language Guide (Updating a message و Reserved)، و Sam Newman (Building Microservices، فصل Communication Styles)، وريبو `dotnet/eShop`.

## 12.1: ليه gRPC؟

(gRPC) = نداء دالة على سيرفر تاني (Remote Procedure Call): بتكتب العقد مرة واحدة في `.proto`، والأدوات بتولّد الكود للناحيتين، وبتنادي دالة عادية بدل ما تبني (URL) وتقرا (JSON).

### المشكلة: العقد مش مكتوب في أي حتة

سيناريو: فريق Catalog غيّر `Price` لـ `UnitPrice`، والـ Build نجح في الخدمتين.

| الخطوة | اللي بيحصل |
| --- | --- |
| 1 | Catalog بيرجّع (JSON) فيه `UnitPrice`، ومفيهوش `Price`. |
| 2 | Basket بيعمل (Deserialize)، ومش لاقي `Price`، فبيحطها 0 من غير (Exception). |
| 3 | الـ Checkout بيعدّل سعر السلة لـ 0 ويرجّع 409. |
| 4 | العميل بيدوس Checkout تاني، و 0 = 0، فالحدث بيروح لـ Ordering. |
| 5 | `Money` في Ordering بيرفض السالب بس، فالطلب بيتعمل ببلاش. |

**الخلاصة:** الاتصال الداخلي كان معتمد على "اتفاق شفهي" على شكل الـ (JSON). وفي Laravel نفس الحكاية: `Http::get(...)->json()` بيرجّع `null` لو مفتاح اتغير اسمه.

### ليه gRPC أسرع؟

1. **(Protobuf) بيبعت رقم الحقل والقيمة، مش الاسم.** الرسالة أصغر، وقرايتها أسرع لأنها (Binary).
2. **(HTTP/2) بيشيل طلبات كتير على اتصال واحد في نفس الوقت (Multiplexing)**، والـ (Headers) بتتضغط.

بس في مشروعنا **السرعة مش السبب الأساسي**. السبب إن العقد يبقى مكتوب والـ (Compiler) يراجعه.

### المقارنة

|  | REST + JSON | gRPC |
| --- | --- | --- |
| العقد | نسختين بالإيد | ملف `.proto` واحد |
| النداء | (URL) نص + (Deserialize) | دالة متولّدة |
| لو اسم حقل اتغير | 0 في السكوت وقت التشغيل | خطأ وقت الـ Build |
| شكل البيانات | نص | (Binary) أصغر وأسرع |
| النقل | HTTP/1.1 | HTTP/2 لازم |
| من المتصفح | سهل | صعب (محتاج gRPC-Web) |

### gRPC مقابل REST مقابل RabbitMQ

السؤال الأول دايمًا: **هل اللي بينادي محتاج الرد دلوقتي عشان يكمّل؟**

| الموقف | الاختيار | ليه |
| --- | --- | --- |
| المتصفح بيكلّم البوابة. | REST | المتصفح بيفهم HTTP و JSON. |
| Basket بيسأل Catalog عن الأسعار وقت الـ Checkout. | gRPC | داخلي، و Basket مش هيكمّل من غير الرد. |
| Basket بيقول "العميل عمل Checkout". | RabbitMQ حدث | محدش مستني رد. |
| Ordering بيقول لـ Catalog "احجز". | RabbitMQ أمر | جزء من الـ (Saga)، وينفع يستنى في الطابور. |

⚠️ **(gRPC) لسه متزامن (Sync).** لو Catalog واقع، Basket هيرجّع 503 برضه. (gRPC) بيحسّن العقد والسرعة، ومش بيحل ارتباط الخدمتين وقت التشغيل (ده بيحله الموديول 6 والموديول 8).

### إمتى ما تستخدمش gRPC

1. العميل متصفح أو تطبيق برا السيستم.
2. مفيش حد مستني رد: استخدم الرسايل.
3. الفريق محتاج (Debug) سهل: مفيش متصفح ولا `curl` عادي، والرسايل (Binary).
4. خدمة بسيطة و REST شغال من غير مشكلة حقيقية.

## 12.2: العقد catalog.proto

العقد بيتصمم على **اللي المستهلك محتاجه**: Basket بيستخدم دالتين بس (`GetProductByIdAsync` و `GetPricesAsync`)، والاتنين بيرجّعوا `Id` و `Name` و `Price` و `PriceVersion`. مفيش `Stock` ولا `Description`.

### الملف

مكانه: `src/Services/Catalog/Catalog.API/Protos/catalog.proto`

```proto
syntax = "proto3";

option csharp_namespace = "Catalog.Grpc";

package catalog.v1;

service ProductCatalog {
  rpc GetProduct (GetProductRequest) returns (ProductReply);
  rpc GetPrices (GetPricesRequest) returns (GetPricesReply);
}

message GetProductRequest {
  string product_id = 1;
}

message GetPricesRequest {
  repeated string product_ids = 1;
}

message GetPricesReply {
  repeated ProductReply products = 1;
}

message ProductReply {
  string id = 1;
  string name = 2;
  DecimalValue price = 3;
  int64 price_version = 4;
}

message DecimalValue {
  int64 units = 1;
  sfixed32 nanos = 2;
}
```

| السطر | معناه |
| --- | --- |
| `syntax = "proto3";` | نسخة اللغة. |
| `option csharp_namespace` | الـ (namespace) بتاع الكود المتولّد في C#. |
| `package catalog.v1;` | اسم العقد على الشبكة، و `v1` لنسخة مكسّرة بعدين. |
| `service` | زي الـ (Interface) أو الـ (Controller). |
| `rpc` | دالة: رسالة واحدة داخلة، ورسالة واحدة طالعة. |
| `message` | زي الـ (record) أو الـ (DTO). |
| `string product_id = 1;` | النوع، ثم الاسم، ثم **رقم الحقل** (مش قيمة افتراضية). |
| `repeated` | (List). |

- كل دالة بتاخد `message` حتى لو حقل واحد، عشان نضيف حقول بعدين من غير ما نغيّر شكل الدالة.
- `snake_case` في الـ proto بيتحوّل لـ `PascalCase` في C#: `product_ids` تبقى `ProductIds`.

### الأنواع

| C# | proto | ملاحظة |
| --- | --- | --- |
| `string` / `long` | `string` / `int64` | زي ما هي. |
| `List<T>` | `repeated T` | (Property) من غير Setter: `Add` أو `AddRange`. |
| `Guid` | `string` | مفيش Guid، فبنعمل `Guid.Parse`. |
| `decimal` | `DecimalValue` | (Protobuf) فيه `float` و `double` بس. |

### الـ decimal

`double` بيضيّع دقة (0.1 + 0.2 = 0.30000000000000004)، فممنوع في الفلوس. اخترنا `DecimalValue` (الأسلوب اللي توثيق ASP.NET بيشرحه): `units` = الجزء الصحيح، و `nanos` = الكسر × مليار. مثال 120.5: `units = 120` و `nanos = 500000000`.

التحويل بـ `partial class` في الـ namespace `Catalog.Grpc` بالظبط:

```csharp
namespace Catalog.Grpc;

public partial class DecimalValue
{
    private const decimal NanoFactor = 1_000_000_000;

    public DecimalValue(long units, int nanos)
    {
        Units = units;
        Nanos = nanos;
    }

    public static implicit operator decimal(DecimalValue value)
        => value.Units + value.Nanos / NanoFactor;

    public static implicit operator DecimalValue(decimal value)
    {
        var units = decimal.ToInt64(value);
        var nanos = decimal.ToInt32((value - units) * NanoFactor);
        return new DecimalValue(units, nanos);
    }
}
```

الملف ده متكرر في `Catalog.API/GrpcServices/` و `Basket.Infrastructure/ExternalServices/Catalog/`، لأن كل مشروع بيولّد كلاس `DecimalValue` خاص بيه في الـ (Assembly) بتاعته.

### الملف يتحط فين؟

| الاختيار | الحكم |
| --- | --- |
| نسخة في كل خدمة | ❌ رجوع لنسختين. |
| `BuildingBlocks.Contracts` | ⚠️ مش واضح مين صاحب العقد. |
| في Catalog، و Basket يشاور عليه | ✅ نسخة واحدة، والسيرفر صاحب العقد (نفس قاعدة 11.2). |

الـ Dockerfiles بتعمل `COPY . .` قبل `publish`، فملف Catalog موجود وقت Build بتاع Basket.

### الباكدجات (CPM)

```xml
<PackageVersion Include="Grpc.AspNetCore" Version="2.85.0" />
<PackageVersion Include="Grpc.Net.ClientFactory" Version="2.85.0" />
<PackageVersion Include="Grpc.Tools" Version="2.85.0" />
<PackageVersion Include="Google.Protobuf" Version="3.36.2" />
```

`Catalog.API.csproj`:

```xml
<PackageReference Include="Grpc.AspNetCore" />
<Protobuf Include="Protos\catalog.proto" GrpcServices="Server" />
```

`Basket.Infrastructure.csproj`:

```xml
<PackageReference Include="Grpc.Net.ClientFactory" />
<PackageReference Include="Google.Protobuf" />
<PackageReference Include="Grpc.Tools">
  <PrivateAssets>all</PrivateAssets>
  <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
</PackageReference>
<Protobuf Include="..\..\Catalog\Catalog.API\Protos\catalog.proto"
          GrpcServices="Client"
          Link="Protos\catalog.proto" />
```

### الكود المتولّد

وقت الـ Build، (Grpc.Tools) بيقرا الـ proto ويولّد ملفين في `obj` (مش بيتعملهم Commit): `Catalog.cs` (الرسايل) و `CatalogGrpc.cs` (الخدمة).

| الناحية | هتلاقي | معناه |
| --- | --- | --- |
| Catalog | `ProductCatalogBase` | بنورث منه ونكتب جسم الدوال. أي دالة مش مكتوبة بترجّع `Unimplemented`. |
| Basket | `ProductCatalogClient` | الـ (Client) الجاهز. |
| الاتنين | `GetPricesRequest` و `ProductReply` و `DecimalValue` | كلاسات الرسايل. |

## 12.3: Catalog يبقى gRPC Server

Catalog بقى بيخدم `GetProduct` و `GetPrices` بنفس منطق الـ REST بالظبط (`GetProduct` من `ICatalogQueries` بالكاش، و `GetPrices` من الداتابيز على طول)، على بورت 8081 بـ HTTP/2 بس.

### السيرفر

ملف: `Catalog.API/GrpcServices/ProductCatalogService.cs` (الشكل)

```csharp
public sealed class ProductCatalogService(
    ICatalogQueries catalogQueries,
    CatalogDbContext dbContext) : ProductCatalog.ProductCatalogBase
{
    public override async Task<ProductReply> GetProduct(GetProductRequest request, ServerCallContext context)
    {
        var id = ParseId(request.ProductId);
        var product = await catalogQueries.GetProductByIdAsync(id, context.CancellationToken);
        if (product is null)
            throw new RpcException(new Status(StatusCode.NotFound, $"Product {id} was not found."));
        return new ProductReply { Id = product.Id.ToString(), Name = product.Name,
                                  Price = product.Price, PriceVersion = product.PriceVersion };
    }

    // GetPrices: 1..100 ids or InvalidArgument, one AsNoTracking query,
    // reply.Products.AddRange(...), missing ids are skipped.

    private static Guid ParseId(string value) =>
        Guid.TryParse(value, out var id) ? id
            : throw new RpcException(new Status(StatusCode.InvalidArgument, $"'{value}' is not a valid product id."));
}
```

| في الـ REST | في gRPC |
| --- | --- |
| `return NotFound(...)` | `throw new RpcException(... StatusCode.NotFound ...)` |
| `return Problem(400)` | `StatusCode.InvalidArgument` |
| `[FromQuery] Guid[] ids` | `request.ProductIds` (نصوص) |
| `CancellationToken` | `context.CancellationToken` |

الخطأ في gRPC بيتبعت **حالة (Status)** مع الرد، عشان الدالة لازم ترجّع `ProductReply`.

في `Program.cs`: `builder.Services.AddGrpc();` و `app.MapGrpcService<ProductCatalogService>();`. الـ Route شكله `/catalog.v1.ProductCatalog/GetPrices`. ومفيش `[Authorize]` (نداء داخلي زي `/prices` القديم).

**اسم الفولدر `GrpcServices` مش `Grpc`:** لو الـ namespace بقى `Catalog.API.Grpc`، أي كود جوه `Catalog.API` يكتب `Grpc.Core.X` هيدوّر في فولدرنا ويطلع Error.

### مشكلة HTTP/2 جوه Docker

البورت الافتراضي `Http1AndHttp2` على `http://` بيشتغل **HTTP/1.1 بس**: من غير TLS مفيش تفاوض (ALPN)، فـ Kestrel بيقرر من وقت التشغيل إنه HTTP/1.1 ويكتب تحذير. و gRPC بيبعت HTTP/2 من أول بايت (Prior Knowledge)، فبيفشل.

| البورت | فيه TLS؟ | السيرفر يعرف اللغة إزاي؟ | النتيجة |
| --- | --- | --- | --- |
| `Http1AndHttp2` على `https://` | أيوه | من ALPN في الـ Handshake. | الاتنين شغالين. |
| `Http1AndHttp2` على `http://` | لأ | مش عارف، فبيختار HTTP/1.1. | gRPC بيفشل. |
| `Http2` لوحده على `http://` | لأ | مقرر من الإعدادات. | gRPC شغال. |

### الحل: بابين

```yaml
      # NEW 12.3) REST on 8080 (HTTP/1.1), gRPC on 8081 (HTTP/2 only)
      Kestrel__Endpoints__Http__Url: http://+:8080
      Kestrel__Endpoints__Http__Protocols: Http1
      Kestrel__Endpoints__Grpc__Url: http://+:8081
      Kestrel__Endpoints__Grpc__Protocols: Http2
```

- 8081 **مش** في `ports`، والبوابة متعرفوش، و 8080 بقى HTTP/1.1 بس فـ gRPC مبيعدّيش منه (Defense in Depth).
- `EXPOSE 8081` في الـ Dockerfile للتوثيق بس.
- سطر `Overriding address(es)` في اللوج طبيعي، لأن `ASPNETCORE_URLS` بيتجاهل.

### التجارب بـ grpcurl (من جوه شبكة ecommerce)

```bash
docker run --rm --network ecommerce \
  -v "$PWD/src/Services/Catalog/Catalog.API/Protos:/protos:ro" \
  fullstorydev/grpcurl \
  -plaintext -import-path /protos -proto catalog.proto \
  -d '{"product_ids": ["870d6d61-faba-42a5-88c9-b156dee4d19b"]}' \
  catalog-api:8081 catalog.v1.ProductCatalog/GetPrices
```

| التجربة | النتيجة |
| --- | --- |
| قبل الحل على 8080 | `Failed to dial ... context deadline exceeded`. |
| بعد الحل على 8081 | `units: "1000"` من غير `nanos`، و `priceVersion: "1"`. |
| `product_ids: ["ahmed"]` | `InvalidArgument`. |
| (Ids) مش موجودة | `{}` (List فاضية). |
| `GetProduct` بـ Id مش موجود | `NotFound`. |
| REST على 5299 | شغال زي ما هو. |

- الأرقام `int64` بتظهر بين علامات تنصيص: ده عرض grpcurl بس.
- (Protobuf) مبيبعتش القيمة الافتراضية (0 أو نص فاضي أو List فاضية)، فالـ `nanos` بيختفي لو الكسر صفر.

## 12.4: Basket يبقى gRPC Client

Basket بقى بيكلّم Catalog بـ gRPC من غير ما `ICatalogService` ولا `BasketController` يتغيروا: اتغيّر جسم `CatalogService` بس (ثمرة الـ Clean Architecture، زي تغيير `bind` في الـ Service Provider في Laravel).

| الملف | اتغيّر؟ |
| --- | --- |
| `ICatalogService` و `CatalogProductDto` | ❌ |
| `BasketController` | ❌ |
| `CatalogService.cs` | ✅ جسمه كله |
| `CatalogClientOptions.cs` | ✅ `BaseUrl` بقى `GrpcAddress` (و `DeadlineSeconds` في 12.5) |
| `Program.cs` في Basket | ✅ `AddGrpcClient` بدل `AddHttpClient` |
| `docker-compose.yml` | ✅ `CatalogClient__GrpcAddress: http://catalog-api:8081` |

### التسجيل

```csharp
builder.Services.AddGrpcClient<ProductCatalog.ProductCatalogClient>((sp, o) =>
{
    var options = sp.GetRequiredService<IOptions<CatalogClientOptions>>().Value;
    o.Address = new Uri(options.GrpcAddress);
});

builder.Services.AddScoped<ICatalogService, CatalogService>();
```

- `ProductCatalogClient` نفسه (Transient) وخفيف (غلاف فيه الدوال). الاتصال HTTP/2 والـ (Handler) تحته بيتعاد استخدامهم من الـ (HttpClientFactory)، زي `AddHttpClient` في الموديول 3 بالظبط.
- `CatalogClient__BaseUrl` اتشال من `.env`، والعنوان الجديد في الـ compose (مش سر).

### CatalogService (المترجم)

```csharp
public async Task<CatalogProductDto?> GetProductByIdAsync(Guid productId, CancellationToken cancellationToken = default)
{
    try
    {
        var reply = await client.GetProductAsync(
            new GetProductRequest { ProductId = productId.ToString() },
            deadline: NewDeadline(), cancellationToken: cancellationToken);
        return ToDto(reply);
    }
    catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
    {
        return null;
    }
}

private static CatalogProductDto ToDto(ProductReply p) =>
    new(Guid.Parse(p.Id), p.Name, p.Price, p.PriceVersion);
```

| القديم (HTTP) | الجديد (gRPC) |
| --- | --- |
| `$"/api/products/prices?{query}"` | `client.GetPricesAsync(request)` |
| `ReadFromJsonAsync<...>` | `reply.Products` |
| `if (StatusCode == NotFound)` | `catch (RpcException) when (NotFound)` |
| `EnsureSuccessStatusCode()` | أي خطأ = `RpcException` لوحده. |

`using Catalog.Grpc;` لازم **فوق خالص**: الملف جوه `namespace Basket.Infrastructure.ExternalServices.Catalog`، فلو كتبنا `Catalog.Grpc.X` جوه الكود، `Catalog` هتتفهم الـ namespace بتاعنا.

### رحلة "المنتج مش موجود"

| الخطوة | فين | اللي بيحصل |
| --- | --- | --- |
| 1 | Basket: Controller | بينادي `GetProductByIdAsync`. |
| 2 | Catalog: `ProductCatalogService` | بيرمي `RpcException(NotFound)`. |
| 3 | الشبكة | بيتنقل **حالة** `NotFound` بس، مش الـ Exception. |
| 4 | Basket: الـ Client | بيرمي `RpcException` جديدة جوه Basket. |
| 5 | Basket: `CatalogService` | الـ `catch ... when (NotFound)` بيرجّع `null`. |
| 6 | Basket: Controller | `product is null` فبيرجّع `Problem(404)` بنفس الرسالة القديمة. |

أي خطأ تاني (Catalog واقف = `Unavailable`) بيعدّي من `CatalogService`، والـ `catch (Exception)` القديم في الـ Controller بيرجّع 503.

### التجارب

| التجربة | النتيجة |
| --- | --- |
| إضافة الكيبورد | نجحت. |
| منتج مش موجود | 404 بنفس الرسالة العربي. |
| السعر 999.99 ثم Checkout | 202، والطلب Confirmed بـ 999.99 (لو `DecimalValue` ضيّع أي جزء، المقارنة كانت هترجّع 409). |
| `docker compose stop catalog-api` | 503 (`Unavailable`). |
| تغيير `name` لـ `product_name` في الـ proto | الـ Build فشل في الخدمتين (`'ProductReply' does not contain a definition for 'Name'`). |

|  | 12.1: REST + JSON | دلوقتي: gRPC |
| --- | --- | --- |
| حد غيّر اسم حقل | الـ Build نجح | الـ Build فشل |
| إمتى عرفنا؟ | لما العميل أخد المنتج ببلاش | قبل ما الكود يخرج من الجهاز |

## 12.5: الـ Deadline والأكواد والـ Retry وتعديل العقد

كل نداء من Basket لـ Catalog بقى ليه حد 3 ثواني، وبيتعاد لحد 3 محاولات على `Unavailable` بس، والعقد بيتعدّل بقواعد تمنع الكسر وقت الـ Deploy.

### الـ Deadline

- **مفيش Deadline افتراضي في gRPC:** من غيره، Catalog المعلّق كان بيخلّي العميل يستنى 35 ثانية وياخد 504 من البوابة.
- الـ Deadline **وقت معين** (`DateTime.UtcNow.AddSeconds(3)`)، فبنحسبه مع كل نداء (`NewDeadline()`).
- لما يخلص: Basket بيرمي `DeadlineExceeded` فورًا، و Catalog بياخد `context.CancellationToken`، ولأننا بنبعته لـ `ToListAsync`، الاستعلام نفسه بيتلغي.
- زي `Http::timeout(3)` في Laravel.

```csharp
[Range(1, 30)]
public int DeadlineSeconds { get; init; } = 3;

private DateTime NewDeadline() =>
    DateTime.UtcNow.AddSeconds(options.Value.DeadlineSeconds);
```

**قاعدة الطبقات:** كل طبقة جوه الـ Timeout بتاعها أقل من اللي برا منها.

| الطبقة | الحد |
| --- | --- |
| البوابة على Basket (`ActivityTimeout`) | 35 ثانية |
| Basket على Catalog (Deadline) | 3 ثواني |

### أكواد gRPC اللي تهمنا

| الكود | مين بيسببه عندنا | نعيد؟ | Basket بيرد |
| --- | --- | --- | --- |
| `NotFound` | Catalog | ❌ | `null` ثم 404 |
| `InvalidArgument` | Catalog (Id مش Guid) | ❌ | 503 |
| `Unavailable` | Catalog واقف أو الشبكة اتقطعت | ✅ | 503 |
| `DeadlineExceeded` | الـ 3 ثواني بتوعنا | ❌ | 503 |
| `Unknown` | Exception محدش مسكها في Catalog | ❌ | 503 |
| `Cancelled` | العميل قفل | ❌ | مفيش رد |
| `Unimplemented` | Basket أحدث من Catalog | ❌ | 503 |

### ليه مش AddStandardResilienceHandler؟

1. أخطاء gRPC بتوصل **HTTP 200** والكود في الـ (Trailers)، فالـ Handler بيشوف `Unknown` و `NotFound` نجاح، وبيفهم انقطاع الاتصال بس.
2. مؤقتاته (10 ثواني للمحاولة و 30 للكل) بتتعارض مع الـ Deadline.

### الـ Retry بطريقة gRPC

```csharp
var catalogRetry = new MethodConfig
{
    Names = { MethodName.Default },
    RetryPolicy = new RetryPolicy
    {
        MaxAttempts = 3,
        InitialBackoff = TimeSpan.FromMilliseconds(200),
        MaxBackoff = TimeSpan.FromSeconds(1),
        BackoffMultiplier = 2,
        RetryableStatusCodes = { StatusCode.Unavailable }
    }
};

// ... AddGrpcClient<...>(...)
.ConfigureChannel(channel =>
    channel.ServiceConfig = new ServiceConfig { MethodConfigs = { catalogRetry } });
```

- `MaxAttempts = 3` يعني المحاولة الأولى + إعادتين.
- الانتظار عشوائي بين صفر والحد (Jitter جاهز).
- **الـ Deadline بيغطي كل المحاولات**، ولو خلص بيلغي الباقي.
- الإعادة آمنة لأن الدالتين قراية بس (Idempotent).

| الثانية | Catalog واقف (`stop`) |
| --- | --- |
| 0 | المحاولة 1 فشلت. |
| حوالي 0.1 | المحاولة 2 فشلت. |
| حوالي 0.4 | المحاولة 3 فشلت، و 503. |

| الثانية | Catalog معلّق (`pause`) |
| --- | --- |
| 0 | المحاولة 1 بدأت، ومفيش رد. |
| 3 | `DeadlineExceeded`، ومفيش محاولات تانية، و 503. |

التجربة اتعملت بـ `GrpcAttemptLoggingHandler` مؤقت (DelegatingHandler بيكتب سطر مع كل محاولة، لأن كل محاولة طلب HTTP/2 منفصل): 3 سطور مع `stop`، وسطر واحد مع `pause`. واتمسح بعدها.

### تعديل العقد من غير كسر

كل خدمة بتنزل لوحدها، فيه لحظة **Catalog جديد و Basket قديم**. الكونتينر بيتعمل من الكود وقت آخر Build ليه، والـ Build مش بيكلّم الخدمة الشغالة.

| التجربة (بناء Catalog بس) | النتيجة |
| --- | --- |
| إضافة `string image_url = 5;` | Basket القديم شغال عادي، وبيتجاهل رقم 5. |
| `string name = 2;` بقت `= 6` | الـ Build نجح، و Basket القديم حفظ المنتج **باسم فاضي** في السكوت. |

- **الاسم بيفرق مع الكود (الـ Build بيمسكه)، والرقم بيفرق مع الشبكة (محدش بيمسكه).**
- إضافة حقل عمرها ما بتوقّع الـ Build، لأن محدش بيستخدم الـ Property الجديدة.
- **الحقل اللي مجاش = القيمة الافتراضية**، فاختار اسمه بحيث الافتراضي آمن.

مسح حقل:

```proto
message ProductReply {
  reserved 4;
  reserved "price_version";
  string id = 1;
  string name = 2;
  DecimalValue price = 3;
}
```

| التغيير | آمن؟ |
| --- | --- |
| حقل جديد برقم جديد | ✅ |
| دالة جديدة | ✅ |
| تغيير اسم حقل والرقم زي ما هو | ✅ على الشبكة (الكود بس يتعدّل) |
| مسح حقل + `reserved` | ✅ لو العميل بطّل يستخدمه الأول |
| تغيير رقم حقل | ❌ |
| تغيير نوع حقل | ❌ |
| تغيير `package` أو `service` أو اسم دالة | ❌ (`Unimplemented`) |

| التغيير | مين ينزل الأول |
| --- | --- |
| حقل أو دالة جديدة السيرفر بيرجّعها | Catalog، وبعدين Basket. |
| مسح حقل | Basket يبطّل يستخدمه، وبعدين Catalog يمسحه. |

التغيير المكسّر الكبير = `package catalog.v2;` جنب `v1`، والعملاء ينقلوا واحد واحد، زي `/api/v2` في الـ REST.

## 12.6: الاختبار و ADR-009 والتنضيف

اختبار MCQ من 10 أسئلة (**9 من 10**، الغلط في السؤال 10)، و ADR-009 في `docs/adr/ADR-009-grpc-basket-catalog.md`، وتنضيف الكود اللي مبقاش حد بيستخدمه.

**التنضيف:**

1. مسح `GET /api/products/prices` من `ProductsController` وملف `ProductResponse` (مكانش حد بيستخدمهم غير Basket)، وتعديل تعليق `GetSummaries`.
2. مسح `Microsoft.Extensions.Http.Resilience` من `Basket.API.csproj` والـ `using` بتاعه. سطره في `Directory.Packages.props` فاضل لأن الـ BFF بيستخدمه.
3. مسح `GrpcAttemptLoggingHandler` المؤقت بتاع 12.5.

الـ ADR كامل في آخر الملف ده.

## أسئلتك وإجاباتها

| الدرس | سؤالك | الإجابة باختصار |
| --- | --- | --- |
| 12.1 | ليه الـ Build نجح مع REST رغم إن الاسم اتغير؟ | كل خدمة بتعمل Build لوحدها، والـ Compiler في Basket مش شايف `ProductResponse` بتاع Catalog. المقارنة بالاسم بين الـ JSON والـ DTO وقت التشغيل بس (مش لها علاقة بالداتابيز). |
| 12.1 | إنترفيو: سعر الشحن قبل تأكيد الطلب: gRPC ولا RabbitMQ؟ | لو العميل لازم يشوف السعر في صفحة الـ Checkout يبقى gRPC (ولو Shipping واقعة = 503). لو خطوة في الـ Backend بعد الطلب يبقى RabbitMQ جوه `OrderSaga` (الطلب Pending والرسالة بتستنى). |
| 12.2 | `name = 2` لـ `product_name = 2`؟ ولو `name = 5`؟ | الاسم: الرسايل مش هتتأثر، بس الكود مش هيعمل Build. الرقم: الـ Build هينجح، والنسخة القديمة هتقرا اسم فاضي وقت الـ Deploy. الـ proto ملوش علاقة بالداتابيز. |
| 12.2 | لما أعمل Build بيحصل إيه؟ | Grpc.Tools بيولّد `Catalog.cs` و `CatalogGrpc.cs` في `obj` قبل الـ Compile، وبيتعملهم Compile مع الكود، ومش بيتعملهم Commit. |
| 12.2 | ليه `Client` مش `Both` في Basket؟ | Basket بينادي بس. `Both` مش هيكسر الـ Build ومش هيطلّع Unimplemented (محدش بيعمل `MapGrpcService`)، بس كود زيادة وبيوحي إن Basket سيرفر. |
| 12.3 | ليه الفولدر `GrpcServices` مش `Grpc`؟ | الـ Compiler بيدوّر على الاسم من أقرب namespace ويطلع لفوق (زي PHP من غير `\` في الأول)، فـ `Grpc.Core` جوه `Catalog.API.*` هيلاقي `Catalog.API.Grpc` الأول. `using` فوق خالص مش بتتأثر، والحل البديل `global::`. |
| 12.3 | ليه `GetProduct` بالكاش و `GetPrices` من غيره؟ | الإضافة مش لحظة دفع، والـ Checkout لازم الحقيقة. الكاش 30 ثانية ذاكرة و 10 دقايق Redis، و `ChangePrice` بيمسحه، والـ Checkout "حارس" بيرجّع 409. |
| 12.3 | يعني إيه "تفاوض"؟ وليه البورت ميدعمش الاتنين؟ | اللغتين مختلفين من أول بايت. مع HTTPS الاتفاق في الـ TLS Handshake (ALPN). من غيره Kestrel مش بيطبّق `Upgrade: h2c`، وبيقبل Prior Knowledge على بورت `Http2` لوحده بس. |
| 12.3 | السيرفر يعرف إزاي إن بورت 8081 HTTP/2؟ | مش بيعرف، مقرر من الإعدادات. بيستنى الـ Preface، ولو جاله HTTP/1.1 بيقفل. و Basket عارف العنوان من الإعدادات. |
| 12.3 | لو شلنا `Protocols: Http1` من 8080؟ | الـ REST زي ما هو، و gRPC لسه بيفشل. الفرق الوحيد تحذير في اللوج. Kestrel بيقرر مرة وقت التشغيل مش مع كل طلب. |
| 12.4 | Transient إزاي وبيتعاد استخدامه؟ | الـ Client غلاف خفيف جديد كل مرة، والـ Handler والاتصال تحته من الـ Factory وبيتعاد استخدامهم. |
| 12.4 | منتج مش موجود: 503 ولا 404 ولا 204؟ | 404: `CatalogService` بيرجّع `null`، والـ Controller عنده `if (product is null) return Problem(404)`. |
| 12.4 | هو Catalog مش بيرمي `RpcException` مش Problem؟ | ده في Catalog (لغة Catalog لـ Basket)، و `Problem(404)` في Basket (لغة Basket للعميل)، و `CatalogService` هو المترجم. |
| 12.4 | مين رجّع 503 و Catalog واقف؟ | Catalog مش بيشتغل أصلاً. الـ Client في Basket بيرمي `Unavailable`، و `catch (Exception)` القديم في الـ Controller بيمسكها. |
| 12.4 | Catalog معلّق من غير Deadline؟ | البوابة بترجّع 504 بعد 35 ثانية وتلغي الطلب، فالـ `cancellationToken` بيلغي النداء. المشكلة في الـ Timeout مش الـ Retry. |
| 12.5 | Deadline 60 والبوابة 35؟ | 504 بعد 35، والـ Deadline عمره ما يشتغل، حتى إيقاف الاستعلام بيحصل بالـ cancellation. |
| 12.5 | `DeadlineExceeded` في `RetryableStatusCodes`؟ | مش هيعمل حاجة: الوقت كله خلص. إلا لو Catalog نفسه رجّعها قبل الـ 3 ثواني (نادر). |
| 12.5 | الـ Build بيقع إمتى لما أضيف حقل؟ | عمره ما بيقع في أي خدمة. بيقع بس لما كود موجود بيستخدم حاجة اتغير اسمها أو اتمسحت. |
| 12.5 | Catalog يبقى "قديم" إزاي والملف جواه اتعدّل؟ | "قديم" = الكونتينر الشغال من آخر Deploy. والـ Build بيقرا الملف بس، مش بيكلّم Catalog الشغال، فمش هيفشل. |

## المشاكل اللي قابلتها وحلولها

| # | العَرَض | السبب | الحل |
| --- | --- | --- | --- |
| 1 | grpcurl على 8080: `Failed to dial ... context deadline exceeded`. | متوقع: 8080 بيتكلم HTTP/1.1 بس، و grpcurl مستني رد HTTP/2. | بورت 8081 `Http2`. وقبل ما تصدّق السبب، اتأكد من تحذير HTTP/2 في اللوج وإن `/health/live` بيرجّع 200 من نفس الشبكة. |
| 2 | `GetPrices` بيرجّع `{}` بس. | الـ Id فيه غلطة (آخره `F59B` بدل `D19B`)، فالمنتج مش موجود، والـ List الفاضية مبتتبعتش. | انسخ الـ Id من نتيجة SQL أو curl زي ما هو. |
| 3 | تجربة `NotFound` طلعت `{}`. | الأمر كان `GetPrices` مش `GetProduct`. | `GetProduct` مع `product_id` (من غير `s` ومن غير `[ ]`). |
| 4 | لخبطة بين `RpcException` و `Problem(404)`. | فيه سطرين `product is null` في خدمتين مختلفين. | امشي ورا الطلب بجدول "فين" (القسم 12.4). |
| 5 | السؤال 10 في الاختبار ⏳ | اتختار الحل الغلط لحقل `in_stock`. لو Basket الجديد نزل قبل Catalog، الحقل مش هيجي، فقيمته `false` (خلصان)، والمتجر كله يقف. | `bool out_of_stock = 5;` (الافتراضي `false` = متاح = آمن) + Catalog ينزل الأول. |
| 6 | منتج من غير اسم في السلة بعد تجربة تغيير الرقم. | مقصود في التجربة (Basket قديم و Catalog جديد). | رجّع الـ proto وابني Catalog، و `DELETE FROM ShoppingCartItems WHERE ProductName = ''`. |

## الملخص

Basket بقى بيكلّم Catalog بعقد واحد الـ Compiler بيراجعه، وكل نداء ليه حد 3 ثواني وإعادة ذكية، والـ Controller ماحسّش بأي فرق.

### الرحلة الكاملة (Checkout)

| الخطوة | مين | بيعمل إيه |
| --- | --- | --- |
| 1 | البوابة | تتأكد من التوكن وتبعت لـ Basket على 8080 (حد 35 ثانية). |
| 2 | Basket: `CatalogService` | `GetPricesAsync` بـ Deadline 3 ثواني على `catalog-api:8081`. |
| 3 | Basket: الـ Channel | لو `Unavailable` يعيد لحد 3 محاولات جوه الـ 3 ثواني. |
| 4 | Catalog: `ProductCatalogService` | استعلام واحد بـ `context.CancellationToken`، والسعر `DecimalValue`. |
| 5 | Basket: `ToDto` | يرجّع `CatalogProductDto` عادي، والـ Controller يقارن وينشر `BasketCheckedOut` (Outbox). |
| 6 | Basket: Controller | أي `RpcException` (غير `NotFound`) بتبقى 503. |

### نقاط لازم تفتكرها

1. **gRPC للنداء الداخلي اللي محتاج رد، و REST للخارج، و RabbitMQ لما مفيش حد مستني.** و gRPC لسه Sync.
2. **الاسم للكود، والرقم للشبكة.** رقم الحقل عمره ما يتغير ولا يتعاد، و `reserved` للممسوح.
3. **الحقل اللي مجاش = القيمة الافتراضية**، فاختار الأسماء بحيث الافتراضي آمن، والسيرفر ينزل الأول.
4. **من غير TLS: بورت `Http2` لوحده** لـ gRPC، وداخلي بس.
5. **دايمًا Deadline**، أقل من الطبقة اللي برا، و Retry على `Unavailable` بس وللقراية بس.
6. **المترجم بين اللغتين** (`CatalogService`) بيخلّي باقي الكود مش حاسس بالنقل.

**إمتى متستخدمش gRPC:** متصفح أو عميل خارجي، أو مفيش حد مستني رد، أو REST شغال ومفيش مشكلة حقيقية.

## اختبر نفسك

**نتيجتك في اختبار الموديول: 9 من 10.** الأسئلة اللي غلطت فيها أو اتصححت أثناء الدروس معلّم عليها ⏳.

| # | السؤال | الإجابة |
| --- | --- | --- |
| 1 | السبب الأساسي لـ gRPC عندنا؟ | عقد واحد متراجع، مش السرعة. |
| 2 ⏳ | لو غيّرنا رقم حقل، الـ Build هيفشل؟ | لأ، هينجح، والمشكلة وقت الـ Deploy. |
| 3 ⏳ | `Both` بدل `Client` هيطلّع Unimplemented؟ | لأ، كود زيادة بس. |
| 4 | ليه `DecimalValue`؟ | `double` بيضيّع دقة. |
| 5 | ليه بورت 8081 منفصل؟ | من غير TLS مفيش ALPN، فالبورت المختلط HTTP/1.1 بس. |
| 6 ⏳ | منتج مش موجود: العميل ياخد إيه؟ | 404 (مش 204 ولا 503). |
| 7 ⏳ | Catalog معلّق ومفيش Deadline؟ | 504 من البوابة بعد 35 ثانية (مش للأبد). |
| 8 | Catalog معلّق و Deadline 3 و Retry 3؟ | محاولة واحدة، و 503 بعد 3 ثواني. |
| 9 | ليه مش `AddStandardResilienceHandler`؟ | أخطاء gRPC بتوصل 200، ومؤقتات بتتعارض مع الـ Deadline. |
| 10 ⏳ | حقل جديد لمنع المنتجات الخلصانة؟ | `out_of_stock` + Catalog الأول. |

### أسئلة الإنترفيو

1. **إمتى تستخدم gRPC وإمتى REST وإمتى رسايل؟**
   - "السؤال الأول: حد مستني رد؟ لأ = رسايل. أيوه وداخلي = gRPC. أيوه ومتصفح أو خارجي = REST."
2. **إزاي تعدّل عقد gRPC من غير ما تكسر العملاء؟**
   - حقول جديدة بأرقام جديدة، وافتراضي آمن، والسيرفر الأول، و `reserved` للممسوح، و `v2` للمكسّر.
3. **ليه لازم Deadline على كل نداء؟**
   - مفيش افتراضي، وسيرفر معلّق بيحجز الموارد ويوقّع اللي بعده. ولازم يبقى أقل من الطبقة اللي برا.
4. **gRPC جوه Kubernetes أو Docker من غير TLS، إيه اللي محتاج تخلي بالك منه؟**
   - h2c بـ Prior Knowledge على بورت HTTP/2 لوحده، وما تفتحهوش برا.

### الأوامر المهمة

```bash
# Call Catalog's gRPC from inside the Docker network
docker run --rm --network ecommerce \
  -v "$PWD/src/Services/Catalog/Catalog.API/Protos:/protos:ro" \
  fullstorydev/grpcurl \
  -plaintext -import-path /protos -proto catalog.proto \
  -d '{"product_id": "<id>"}' \
  catalog-api:8081 catalog.v1.ProductCatalog/GetProduct

# Simulate Catalog down vs. hung
docker compose stop catalog-api      # then: docker compose start catalog-api
docker compose pause catalog-api     # then: docker compose unpause catalog-api

# Find the generated code
find src/Services -path "*/obj/*" \( -name "Catalog.cs" -o -name "CatalogGrpc.cs" \)
```

## ADR-009: gRPC بين Basket و Catalog

### الحالة

مقبول · 2026-12-04

### السياق

- Basket بيكلّم Catalog بشكل متزامن في مكانين: إضافة منتج للسلة (`GetProductByIdAsync`) والـ Checkout (`GetPricesAsync`).
- الاتصال كان REST + JSON، والعقد متكتب مرتين بالإيد: `CatalogProductDto` في Basket و `ProductResponse` في Catalog، ومفيش حاجة بتربطهم.
- لو حقل اتغير اسمه في Catalog (مثلًا `Price` لـ `UnitPrice`)، الـ Build بينجح، و Basket بيقرا 0 في السكوت، والـ Checkout ممكن يطلّع الطلب ببلاش (`Money` في Ordering بيقبل 0).
- الـ URL نص عادي، وأي غلط فيه بيبان وقت التشغيل بس.
- gRPC كان مؤجل من الموديول 3 للموديول 12.

### القرار

1. **gRPC للنداء الداخلي من Basket لـ Catalog بس.** REST فاضل للعالم الخارجي (البوابة والـ BFF والمتصفح)، و RabbitMQ فاضل لأي حاجة مش محتاجة رد فوري.
2. **عقد واحد:** `src/Services/Catalog/Catalog.API/Protos/catalog.proto`، و `package catalog.v1`، و `option csharp_namespace = "Catalog.Grpc"`. الخدمة `ProductCatalog` فيها `GetProduct` و `GetPrices`، والرسايل على قد اللي Basket محتاجه بس.
3. **صاحب العقد هو Catalog (السيرفر)**، و Basket بيشاور على نفس الملف بـ `<Protobuf Include="..\..\Catalog\..." GrpcServices="Client" Link="..." />`. Catalog بيولّد `Server` بس، و Basket بيولّد `Client` بس.
4. **الفلوس بـ `DecimalValue` (`units` و `nanos`)** بدل `double`، مع `partial class` فيها `implicit operator` من وإلى `decimal`. الكلاس متكرر في المشروعين (15 سطر).
5. **`Guid` بيتبعت `string`**، والسيرفر بيعمل `Guid.TryParse` ويرمي `InvalidArgument` لو غلط.
6. **الأخطاء بأكواد gRPC:** Catalog بيرمي `NotFound` و `InvalidArgument`، و `CatalogService` في Basket بيترجم `NotFound` لـ `null`، والباقي بيطلع لـ `catch (Exception)` في الـ Controller فيرجّع 503. `ICatalogService` والـ Controller متغيروش.
7. **بابين في Catalog:** 8080 بـ `Http1` بس للـ REST والـ Healthcheck، و 8081 بـ `Http2` بس لـ gRPC (h2c من غير TLS). الإعداد بـ `Kestrel__Endpoints__*` في الـ compose.
8. **8081 داخلي:** مش متفتح في `ports`، والبوابة متعرفوش، و 8080 بقى HTTP/1.1 بس فـ gRPC مبيعدّيش منه.
9. **العميل بـ `AddGrpcClient<ProductCatalog.ProductCatalogClient>`**، والعنوان من `CatalogClient__GrpcAddress` (`ValidateOnStart`).
10. **Deadline لكل نداء:** `CatalogClient__DeadlineSeconds` (افتراضي 3، `[Range(1, 30)]`)، أقل بكتير من الـ 35 ثانية بتاعة البوابة على Basket.
11. **إعادة المحاولة بـ gRPC نفسه** (`ServiceConfig` + `RetryPolicy`): 3 محاولات بالأولى، و Backoff من 200ms لحد ثانية، على `Unavailable` بس. الـ Deadline بيغطي كل المحاولات.
12. **`AddStandardResilienceHandler` اتشال من Basket**، و `Microsoft.Extensions.Http.Resilience` اتشال من `Basket.API.csproj` (فاضل في الـ BFF).
13. **`GET /api/products/prices` و `ProductResponse` اتمسحوا** من Catalog.
14. **قواعد تعديل العقد:** رقم الحقل عمره ما يتغير ولا يتعاد استخدامه، والحقل الممسوح ياخد `reserved`، والحقل الجديد افتراضيه آمن، والسيرفر ينزل الأول، والتغيير المكسّر يبقى `catalog.v2` جنب `v1`.

### الإصدارات

| الباكدج | الإصدار | الرخصة |
| --- | --- | --- |
| Grpc.AspNetCore | 2.85.0 | Apache 2.0 |
| Grpc.Net.ClientFactory | 2.85.0 | Apache 2.0 |
| Grpc.Tools | 2.85.0 | Apache 2.0 |
| Google.Protobuf | 3.36.2 | BSD-3-Clause |

### اللي مش هنعمله (بقرار)

- **مفيش TLS داخلي:** شبكة Docker داخلية، والشهادات والـ mTLS في الموديول 15.
- **مفيش Circuit Breaker:** الفشل بياخد أقل من ثانية أو 3 ثواني. نضيفه لو الضغط كبر.
- **مفيش gRPC Reflection:** بنستخدم `grpcurl` بملف الـ proto.
- **مفيش مشروع مشترك لـ `DecimalValue`:** خدمة واحدة بس بتستخدم gRPC دلوقتي.
- **مفيش gRPC للـ BFF ولا البوابة.**

### البدائل اللي اترفضت

| البديل | ليه اترفض |
| --- | --- |
| نفضل REST + JSON | العقد نسختين بالإيد، والأخطاء بتعدّي في السكوت |
| REST + OpenAPI Client متولّد | ممكن، بس خطوة توليد ونشر للـ spec، و gRPC جزء من خطة الكورس وبيدّينا Deadlines و Retry بأكواد واضحة |
| نسخة من الـ proto في كل خدمة | رجوع لنسختين |
| الـ proto في `BuildingBlocks.Contracts` | مش واضح مين صاحب العقد |
| `GrpcServices="Both"` في Basket | كود زيادة، وبيوحي إن Basket سيرفر |
| `double` للسعر | بيضيّع دقة |
| `string` أو `int64` بالقروش للسعر | Parse أو اتفاق شفهي على الوحدة |
| بورت واحد `Http1AndHttp2` | من غير TLS مفيش ALPN، فـ gRPC بيفشل |
| TLS جوه Docker | شهادات في كل كونتينر، وده موضوع الإنتاج |
| `AddStandardResilienceHandler` على gRPC | أخطاء gRPC بتوصل HTTP 200، ومؤقتات بتتعارض مع الـ Deadline |
| Retry على `DeadlineExceeded` أو `Unknown` | الوقت خلص، أو ممكن يبقى Bug |
| Namespace اسمه `Catalog.API.Grpc` | بيغطّي على `Grpc.Core`، فاستخدمنا `GrpcServices` |

### العواقب

- ✅ تغيير اسم حقل في العقد بيوقّف الـ Build في الخدمتين.
- ✅ السعر بيروح ويرجع بالظبط (999.99 عدّى الـ Checkout بـ 202).
- ✅ Catalog المعلّق بقى 503 بعد 3 ثواني بدل 504 بعد 35 ثانية.
- ✅ Catalog الواقف بيتعاد عليه 3 مرات في أقل من ثانية، وبعدها 503.
- ✅ الـ Controller و `ICatalogService` متغيروش.
- ⚠️ gRPC لسه متزامن: لو Catalog واقع، الإضافة والـ Checkout بيفشلوا (503).
- ⚠️ الـ Build مش بيحمي من تغيير **أرقام** الحقول وقت الـ Deploy. الحماية هي القواعد و `reserved`.
- ⚠️ الرسايل Binary، فالـ Debug محتاج `grpcurl` على شبكة `ecommerce`.
- ⚠️ `DecimalValue` متكرر في مشروعين.
- ⚠️ Catalog بقى ليه بورتين، و `ASPNETCORE_URLS` بيتجاهل.

### المراجع

- Microsoft Learn: gRPC services with ASP.NET Core، و Create Protobuf messages for .NET apps، و Deadlines and cancellation، و Transient fault handling with gRPC retries
- grpc.io: Deadlines و Retry
- Protocol Buffers Language Guide: Updating a message type و Reserved fields
- Sam Newman: Building Microservices (2nd ed)، فصل Communication Styles
- dotnet/eShop
