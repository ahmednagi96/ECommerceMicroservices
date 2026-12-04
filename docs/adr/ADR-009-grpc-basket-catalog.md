# ADR-009: gRPC بين Basket و Catalog

## الحالة

مقبول · 2026-12-04

## السياق

- Basket بيكلّم Catalog بشكل متزامن في مكانين: إضافة منتج للسلة (`GetProductByIdAsync`) والـ Checkout (`GetPricesAsync`).
- الاتصال كان REST + JSON، والعقد متكتب مرتين بالإيد: `CatalogProductDto` في Basket و `ProductResponse` في Catalog، ومفيش حاجة بتربطهم.
- لو حقل اتغير اسمه في Catalog (مثلًا `Price` لـ `UnitPrice`)، الـ Build بينجح، و Basket بيقرا 0 في السكوت، والـ Checkout ممكن يطلّع الطلب ببلاش (`Money` في Ordering بيقبل 0).
- الـ URL نص عادي، وأي غلط فيه بيبان وقت التشغيل بس.
- gRPC كان مؤجل من الموديول 3 للموديول 12.

## القرار

1. **gRPC للنداء الداخلي من Basket لـ Catalog بس.** REST فاضل للعالم الخارجي (البوابة والـ BFF والمتصفح)، و RabbitMQ فاضل لأي حاجة مش محتاجة رد فوري.
2. **عقد واحد:** `src/Services/Catalog/Catalog.API/Protos/catalog.proto`، و `package catalog.v1`، و `option csharp_namespace = "Catalog.Grpc"`. الخدمة `ProductCatalog` فيها `GetProduct` و `GetPrices`، والرسايل على قد اللي Basket محتاجه بس (`id` و `name` و `price` و `price_version`).
3. **صاحب العقد هو Catalog (السيرفر)**، و Basket بيشاور على نفس الملف بـ `<Protobuf Include="..\..\Catalog\..." GrpcServices="Client" Link="..." />`. Catalog بيولّد `Server` بس، و Basket بيولّد `Client` بس.
4. **الفلوس بـ `DecimalValue` (`units` و `nanos`)** بدل `double`، مع `partial class` فيها `implicit operator` من وإلى `decimal`. الكلاس متكرر في المشروعين (15 سطر) لأن كل مشروع بيولّد نسخته.
5. **`Guid` بيتبعت `string`**، والسيرفر بيعمل `Guid.TryParse` ويرمي `InvalidArgument` لو غلط.
6. **الأخطاء بأكواد gRPC:** Catalog بيرمي `NotFound` و `InvalidArgument`، و `CatalogService` في Basket بيترجم `NotFound` لـ `null`، والباقي بيطلع لـ `catch (Exception)` في الـ Controller فيرجّع 503. `ICatalogService` والـ Controller متغيروش.
7. **بابين في Catalog:** 8080 بـ `Http1` بس للـ REST والـ Healthcheck، و 8081 بـ `Http2` بس لـ gRPC (h2c من غير TLS، لأن البورت المختلط من غير TLS بيشتغل HTTP/1.1 بس). الإعداد بـ `Kestrel__Endpoints__*` في الـ compose.
8. **8081 داخلي:** مش متفتح في `ports`، والبوابة متعرفوش، و 8080 بقى HTTP/1.1 بس فـ gRPC مبيعدّيش منه.
9. **العميل بـ `AddGrpcClient<ProductCatalog.ProductCatalogClient>`** (Grpc.Net.ClientFactory)، والعنوان من `CatalogClient__GrpcAddress` (`ValidateOnStart`).
10. **Deadline لكل نداء:** `CatalogClient__DeadlineSeconds` (افتراضي 3، `[Range(1, 30)]`)، أقل بكتير من الـ 35 ثانية بتاعة البوابة على Basket.
11. **إعادة المحاولة بـ gRPC نفسه** (`ServiceConfig` + `RetryPolicy`): 3 محاولات بالأولى، و Backoff من 200ms لحد ثانية، على `Unavailable` بس. الـ Deadline بيغطي كل المحاولات.
12. **`AddStandardResilienceHandler` اتشال من Basket**، و `Microsoft.Extensions.Http.Resilience` اتشال من `Basket.API.csproj` (فاضل في الـ BFF).
13. **`GET /api/products/prices` و `ProductResponse` اتمسحوا** من Catalog، لأن مفيش حد بيستخدمهم بعد gRPC.
14. **قواعد تعديل العقد:** رقم الحقل عمره ما يتغير ولا يتعاد استخدامه، والحقل الممسوح ياخد `reserved` (الرقم والاسم)، والحقل الجديد يتصمم بحيث القيمة الافتراضية آمنة، والسيرفر ينزل الأول، والتغيير المكسّر يبقى `catalog.v2` جنب `v1`.

## الإصدارات

| الباكدج | الإصدار | الرخصة |
| --- | --- | --- |
| Grpc.AspNetCore | 2.85.0 | Apache 2.0 |
| Grpc.Net.ClientFactory | 2.85.0 | Apache 2.0 |
| Grpc.Tools | 2.85.0 | Apache 2.0 |
| Google.Protobuf | 3.36.2 | BSD-3-Clause |

## اللي مش هنعمله (بقرار)

- **مفيش TLS داخلي:** شبكة Docker داخلية، والشهادات والـ mTLS في الموديول 15.
- **مفيش Circuit Breaker:** الفشل بياخد أقل من ثانية (3 محاولات سريعة) أو 3 ثواني (Deadline). نضيفه لو الضغط كبر.
- **مفيش gRPC Reflection:** بنستخدم `grpcurl` بملف الـ proto (`-import-path` و `-proto`)، فمش محتاجين باكدج زيادة ولا كشف للعقد.
- **مفيش مشروع مشترك لـ `DecimalValue`:** خدمة واحدة بس بتستخدم gRPC دلوقتي.
- **مفيش gRPC للـ BFF ولا البوابة:** بيكلّموا Catalog بـ REST، والمتصفح مبيفهمش gRPC.

## البدائل اللي اترفضت

| البديل | ليه اترفض |
| --- | --- |
| نفضل REST + JSON | العقد نسختين بالإيد، والأخطاء بتعدّي في السكوت |
| REST + OpenAPI Client متولّد | حل ممكن، بس بيحتاج خطوة توليد ونشر للـ spec، و gRPC كان جزء من خطة الكورس وبيدّينا Deadlines و Retry بأكواد واضحة |
| نسخة من الـ proto في كل خدمة | رجوع لنسختين |
| الـ proto في `BuildingBlocks.Contracts` | مش واضح مين صاحب العقد |
| `GrpcServices="Both"` في Basket | كود زيادة مالوش لازمة، وبيوحي إن Basket سيرفر |
| `double` للسعر | بيضيّع دقة |
| `string` أو `int64` بالقروش للسعر | Parse أو اتفاق شفهي على الوحدة |
| بورت واحد `Http1AndHttp2` | من غير TLS مفيش ALPN، فـ gRPC بيفشل |
| TLS جوه Docker | شهادات في كل كونتينر، وده موضوع الإنتاج |
| `AddStandardResilienceHandler` على gRPC | أخطاء gRPC بتوصل HTTP 200، ومؤقتات بتتعارض مع الـ Deadline |
| Retry على `DeadlineExceeded` أو `Unknown` | الوقت خلص، أو ممكن يبقى Bug |
| فولدر/Namespace اسمه `Catalog.API.Grpc` | بيغطّي على `Grpc.Core` جوه `Catalog.API`، فاستخدمنا `GrpcServices` |

## العواقب

- ✅ تغيير اسم حقل في العقد بيوقّف الـ Build في الخدمتين (تجربة 12.4).
- ✅ السعر بيروح ويرجع بالظبط (999.99 عدّى الـ Checkout بـ 202).
- ✅ Catalog المعلّق بقى 503 بعد 3 ثواني بدل 504 بعد 35 ثانية من البوابة.
- ✅ Catalog الواقف بيتعاد عليه 3 مرات في أقل من ثانية، وبعدها 503.
- ✅ الـ Controller و `ICatalogService` متغيروش خالص.
- ⚠️ gRPC لسه متزامن: لو Catalog واقع، الإضافة والـ Checkout بيفشلوا (503) زي الأول.
- ⚠️ الـ Build مش بيحمي من تغيير **أرقام** الحقول وقت الـ Deploy (تجربة 12.5: اسم فاضي في السكوت). الحماية هي القواعد و `reserved`.
- ⚠️ الرسايل Binary، فالـ Debug محتاج `grpcurl`، والـ 8081 مش متفتح على الجهاز (بنشغّل `grpcurl` على شبكة `ecommerce`).
- ⚠️ `DecimalValue` متكرر في مشروعين.
- ⚠️ Catalog بقى ليه بورتين، و `ASPNETCORE_URLS` بيتجاهل (لوج `Overriding address(es)` طبيعي).

## المراجع

- Microsoft Learn: gRPC services with ASP.NET Core (HTTP/2 و TLS)، و Create Protobuf messages for .NET apps (Decimal)، و Deadlines and cancellation، و Transient fault handling with gRPC retries
- grpc.io: Deadlines و Retry (A6 client retries)
- Protocol Buffers Language Guide: Updating a message type و Reserved fields
- Sam Newman: Building Microservices (2nd ed)، فصل Communication Styles
- dotnet/eShop: مشاركة الـ proto بين السيرفر والعميل
