# كورس الـ Microservices على مشروع ECommerceMicroservices: الخطة والتقدم

> آخر تحديث: 2026-12-14 · مبني على `docs/PROJECT_CONTEXT.md` وعلى الكود الفعلي في الريبو وملاحظات المذاكرة.
> الملف ده نسخته في الريبو هي `docs/LEARNING_PROGRESS.md` عشان Claude Code جوه Cursor يقرأه أول كل جلسة ويحدّثه في آخرها.

---

## 0. ابدأ من هنا (لأي محادثة جديدة)

1. اقرا الملف ده كله، وبعدين `docs/adr/ADR-011-testing.md` (قرارات الموديول 14)، وملف ملاحظات آخر موديول مقفول: **"الموديول 14: الاختبارات (Testing)"** (Doc + نسخة في مستندات المشروع + Google Doc في فولدر `microservices` على Drive + `docs/notes/14-testing.md`).
2. **الموديول 14 مقفول بالكامل** (اختبار 9/10). ⚠️ **كود 14.1 → 14.7 متعمله Commit محلي على برانش `module_14`، والمستخدم هيعمل Push للبرانش كله** (ومعاه `docs/notes/14-testing.md` و `docs/adr/ADR-011-testing.md` والملف ده). اتأكد إن الريبو فيه الكود ده قبل الموديول 15، ولو لأ اسأل. **ابدأ الموديول 15 (CI/CD و K8s) من الدرس 15.1.**
3. **مكتبة الرسائل المعتمدة: Wolverine** (ADR-003)، والـ Outbox/Inbox بـ Wolverine (ADR-004)، والبيانات عبر الخدمات والكاش (ADR-005)، والبوابة والـ BFF (ADR-006)، والهوية (ADR-007)، والـ Saga (ADR-008)، و gRPC بين Basket و Catalog (ADR-009)، والمراقبة بـ OpenTelemetry و Collector و Prometheus و Grafana من غير Aspire AppHost (ADR-010)، والاختبارات بـ xUnit v3 و Testcontainers و TestJwt وأدوات Wolverine والعقود بملفات JSON و buf (ADR-011). أي كود جديد يتكتب بنفس الأسلوب، **ومعاه اختباراته**.
4. التزم بـ **أسلوب الشرح** في القسم 2 بالحرف.
5. **اقرا الكود من الريبو العام** (`git clone https://github.com/ahmednagi96/ecommercemicroservices`) قبل أي درس. ⚠️ لو آخر Commits مش متعمّلها Push، اسأل المستخدم عن الكود الحالي.

---

## 1. إنت واقف فين دلوقتي (Snapshot)

**اللي خلصته فعلًا (✅):**
- تقسيم النظام لـ 3 خدمات: Catalog و Basket و Ordering، كل خدمة بطبقات Clean Architecture مبسطة (API / Application / Domain / Infrastructure).
- الـ (Database per Service): 3 قواعد SQL Server منفصلة، ومفيش Foreign Keys بين الخدمات.
- Docker: Dockerfile متعدد المراحل، و docker-compose، و YAML anchors (`x-sqlserver` و `x-api` و `x-api-env` و `x-otel-env`)، و healthcheck، وحدود موارد، وشبكة bridge اسمها `ecommerce`، والأسرار عن طريق `env_file`.
- .NET 10، و (Central Package Management) في `Directory.Packages.props`، و `Directory.Build.props`.
- الاتصال المتزامن من Basket لـ Catalog بقى **gRPC** من الموديول 12.
- الموديول 4 ✅ (`BuildingBlocks/ServiceDefaults`) · 5 ✅ (Ordering بـ DDD) · 6 ✅ (RabbitMQ و Wolverine، ADR-003) · 7 ✅ (Outbox و Inbox، ADR-004) · 8 ✅ (ECST و Version و CQRS مستوى 1 و HybridCache + Redis، ADR-005) · 9 ✅ (YARP و Web.Bff، ADR-006) · 10 ✅ (Keycloak و JWT، ADR-007) · 11 ✅ (Saga، ADR-008) · 12 ✅ (gRPC، ADR-009) · 13 ✅ (المراقبة، ADR-010) · **14 ✅ (الاختبارات، ADR-011)**.
- تفاصيل كل موديول في ملفات الملاحظات (`docs/notes/..`) والـ ADRs. الـ Snapshot هنا للحالة الحالية بس.

**حالة الكود بعد الموديول 10:**
- **Keycloak** في compose: `quay.io/keycloak/keycloak:26.8.2` بـ `start-dev --import-realm`، على `127.0.0.1:8180`، و volume `keycloak-data`، و Health Check بـ `/dev/tcp` على بورت 9000، و `keycloak.env` (برا Git) + `keycloak.env.example`. `KC_HOSTNAME: http://localhost:8180` و `KC_HOSTNAME_BACKCHANNEL_DYNAMIC: "true"`.
- **`keycloak/ecommerce-realm.json`**: Realm `ecommerce`، وأدوار `customer` (افتراضي) و `admin`، و `ecommerce-web` (Public Client، Redirect `http://localhost:3000/*`)، و Mappers: `ecommerce-api-audience` و `realm-roles-flat` (← `roles`). المستخدمين: `ahmed` / `Ahmed1234` و `sara` / `Sara12345` (customer)، و `shop-admin` / `Admin1234` (customer + admin).
- **`src/BuildingBlocks/BuildingBlocks.Authentication`**: `AddJwtAuthentication()` (`MapInboundClaims = false`، و `NameClaimType = preferred_username`، و `RoleClaimType = roles`)، و `GetRequiredUserId()` (= `sub`)، و `AppRoles`.
- **Ordering:** `GET /api/orders` = `GetMine` بـ `sub`، و `Cancel` لصاحب الطلب أو الأدمن (404 متطابق). **Basket:** `[Authorize]`، و `BuyerId` من التوكن. **Catalog:** `PUT /api/products/{id}/price` للأدمن بس.
- **Web.Bff:** `ForwardAccessTokenHandler` على `OrderingClient` بس، و `/my-orders` بـ `.RequireAuthorization()`. **Gateway.API:** `ClientKey` = `user:<sub>` أو `ip:<ip>` للـ Rate Limiting، و `AuthorizationPolicy: default` على كل المسارات ما عدا `catalog-route`.

**حالة الكود بعد الموديول 11:**
- **العقود:** `IntegrationCommand`، و `ReserveStockCommand` و `ReleaseStockCommand` و `StockReservedIntegrationEvent` و `StockReservationFailedIntegrationEvent` (في `Catalog/`).
- **Catalog:** `Product.Stock` بـ `private set` و `RowVersion`، و `StockReservation` (Reserved/Rejected/Released)، و `ReserveStockHandler` و `ReleaseStockHandler` بـ `[Transactional]` و Idempotent، و طوابير `catalog.reserve-stock` و `catalog.release-stock` (Durable Inbox).
- **Ordering:** `EnableRetryOnFailure` **اتشال** (ضد `[Transactional]`). `OrderSaga` في Infrastructure (جدول `OrderSagas`)، و `ReserveStockTimeout` دقيقتين، و `UseDurableLocalQueues()`. `BasketCheckedOutHandler` بـ `[Transactional]` و `OrderingDbContext`، و `AnyAsync` على `CheckoutId`. التعويض بـ `ReleaseStock` من 3 أماكن.

**حالة الكود بعد الموديول 12:**
- **العقد:** `Catalog.API/Protos/catalog.proto` (`package catalog.v1`، و `GetProduct` و `GetPrices`، و `DecimalValue`)، و Basket بيشاور عليه بمسار (`GrpcServices="Client"`).
- **Catalog:** `GrpcServices/ProductCatalogService`، وبابين: 8080 `Http1` و 8081 `Http2` (داخلي).
- **Basket:** `AddGrpcClient` + `RetryPolicy` (3 محاولات على `Unavailable` بس)، و Deadline 3 ثواني من `CatalogClient__DeadlineSeconds`.

**حالة الكود بعد الموديول 13 (Commit محلي، مستني Push):**
- **CPM:** `OpenTelemetryVersion` = 1.21.0 (`Extensions.Hosting` و `Exporter.OpenTelemetryProtocol` و `Instrumentation.AspNetCore` و `Instrumentation.Http`)، و `OpenTelemetry.Instrumentation.SqlClient` 1.21.0، و `Serilog.Sinks.OpenTelemetry` 4.3.0 (كلهم Apache 2.0).
- **`src/BuildingBlocks/BuildingBlocks.Observability`** (مشروع جديد): `AddObservability(serviceName)` (Serilog: Console + OpenTelemetry مع `OnBeginSuppressInstrumentation`، و `Microsoft.AspNetCore` و `...Database.Command` على Warning، و `Grpc.Net.Client.Internal.RetryCall` على Debug. Tracing: AspNetCore من غير `/health`، و HttpClient، و SqlClient بفلتر `Activity.Current is not null`، و `AddSource("Wolverine")` و `AddSource("Yarp.ReverseProxy")`. Metrics: AspNetCore و HttpClient و `System.Runtime` و `Wolverine*` و `ECommerce.*`. OTLP Exporter) و `UseObservability()` (`UseSerilogRequestLogging`: 5xx أو Exception = Error، و `/health` = Verbose).
- **`ServiceDefaults`** بقى بينادي `AddObservability` و `UseObservability` (و Serilog و OTel اتشالوا من `BuildingBlocks.csproj`). **Gateway.API و Web.Bff** بيعملوا ProjectReference وبيناديهم مباشرة (`"Gateway"` و `"WebBff"`)، و `UseObservability()` بعد `Build` على طول (قبل الـ Rate Limiter). الـ Dockerfiles بتاعتهم بتنسخ المشروع الجديد.
- **Catalog:** `CatalogQueries.GetProductByIdAsync` بيمسك `Activity.Current` قبل HybridCache ويرجّعه جوه الـ Factory (`Activity.Current ??= parent`).
- **Ordering:** `Application/Common/OrderingMetrics` (Meter `ECommerce.Ordering`، و Counter `ordering.orders.completed` بـ Tag `order.status`)، Singleton، بيتنادى من `OrderConfirmedHandler` و `OrderCancelledHandler`.
- **docker-compose:** Anchor `x-otel-env` (`OTEL_EXPORTER_OTLP_ENDPOINT: http://otel-collector:4317` و `OTEL_METRIC_EXPORT_INTERVAL: "5000"`) في `x-api-env` والبوابة والـ BFF. كونتينرات جديدة: `aspire-dashboard` (`127.0.0.1:18888`، و 18889 داخلي، Anonymous)، و `otel-collector` (`observability/otel-collector.yaml`: Traces و Logs للـ Dashboard، و Metrics للـ Dashboard و Prometheus)، و `prometheus` (`prom/prometheus:v3`، و `--web.enable-otlp-receiver`، و 7 أيام، و `127.0.0.1:9090`، و `observability/prometheus.yml`)، و `grafana` (`grafana/grafana:13.2.3`، و `127.0.0.1:3001`، و `grafana.env` برا Git + `grafana.env.example`، و Provisioning لـ Prometheus في `observability/grafana/provisioning/datasources/prometheus.yaml`). Volumes: `prometheus-data` و `grafana-data`. حد ذاكرة الـ APIs = 512m.
- **Grafana (في الـ Volume، مش في Git):** Contact point `discord` (نوع Discord)، وقاعدة في فولدر `ECommerce` وجروب `messaging`: `sum by (job) (increase(wolverine_dead_letter_queue_Messages_total[5m])) > 0`، كل دقيقة، Pending 0s، و No data = Normal.
- **Aspire AppHost:** اتجرب برا الريبو واترفض. الـ compose هو مصدر الحقيقة.
- ⚠️ لو سطور البوزن المؤقتة (`City == "Poison"`) لسه في `BasketCheckedOutHandler.cs`، تتمسح.

**حالة الكود بعد الموديول 14 (Commit محلي على `module_14`، مستني Push):**
- **`global.json`** في الجذر: `"test": { "runner": "Microsoft.Testing.Platform" }`. التشغيل: `dotnet test --project <path>`.
- **CPM:** `xunit.v3` 4.0.4، و `Microsoft.AspNetCore.Mvc.Testing` = `$(AspNetCoreVersion)`، و `Testcontainers.MsSql` 4.17.0. وتثبيت أمني جديد في Security pins: `Microsoft.Bcl.Cryptography` 10.0.16 (GHSA-jhxf-6qff-p2jg، Commit لوحده).
- **`tests/Ordering.Domain.UnitTests`** (من غير Docker): `Orders/OrderTests` و `ValueObjects/MoneyTests`.
- **`tests/Ordering.API.IntegrationTests`:** `OrderingApiFactory` (`WebApplicationFactory<Program>` + `IAsyncLifetime`، و SQL Server من Testcontainers بقاعدة `OrderingTests` عن طريق `ConnectionStrings__DefaultConnection`، و `Testing`، و `Auth:RequireHttpsMetadata=false`، و `RunWolverineInSoloMode` و `DisableAllExternalWolverineTransports` و `ApplicationAssembly`، و `Configure<JwtBearerOptions>` بـ `TestJwt`، وهيلبرز `CreateClientAs` و `SeedOrderAsync` و `FindOrderAsync` و `RunMessageAsync` و `MessageSerializer`)، و `OrderingApiCollection` (`ICollectionFixture`)، و `Auth/TestJwt` (HS256). الفولدرات: `Health` و `Persistence` و `Orders` و `Messaging` (Checkout + Saga بـ `PlayScheduledMessagesAsync`) و `Contracts` (`Snapshots/*.snapshot.json` بيتحدّث، و `*.v1.json` متجمّد بـ `cp`، لـ `BasketCheckedOut` و `StockReservationFailed`).
- **Ordering.Domain:** `Money.NormalizeCurrency` (قاعدة العملة في مكان واحد) بيستخدمه `Order.Create`، و `AddItem` بيرمي `DomainException` لو نفس المنتج جه بسعر مختلف.
- **`src/Services/Catalog/Catalog.API/Protos/buf.yaml`:** `version: v2` و `breaking.use: WIRE`. الفحص: `buf breaking src/Services/Catalog/Catalog.API/Protos --against '.git#branch=main,subdir=src/Services/Catalog/Catalog.API/Protos'` (buf 1.76.0 في `~/.local/bin`).

**ثغرات معروفة لسه مفتوحة:**
- ⚠️ مفيش Idempotency Key على مستوى الـ API لو العميل داس Checkout مرتين.
- ⚠️ مفيش حدث `ProductRemoved`: المنتج الممسوح بيفضل في السلة لحد الـ Checkout.
- ⚠️ `GET /api/orders` من غير Pagination. (الـ Unique Index على `(ShoppingCartId, ProductId)` في Basket **موجود** من الموديول 8، والسطر القديم هنا كان غلط.)
- ⚠️ البوابة والـ BFF من غير ProblemDetails من ServiceDefaults، ومفيش Passive Health Check، والـ Rate Limiting في الذاكرة.
- ⚠️ Keycloak نسخة واحدة `start-dev` و H2، ومفيش واجهة حقيقية بـ Authorization Code + PKCE.
- ⚠️ مفيش خدمة Payment، ولو Catalog اتأخر أكتر من دقيقتين الطلب بيتلغي.
- ⚠️ gRPC لسه متزامن، ومفيش Circuit Breaker (الأرقام وضحت تمن الـ Retry: P99 حوالي ثانية لما Catalog واقف)، ومفيش TLS داخلي، و `DecimalValue.cs` متكرر.
- ⚠️ **المراقبة:** مفيش مخزن دائم للـ Traces واللوجز (Tempo/Loki أو Jaeger، الموديول 15)، والتنبيه على "حصل" مش "فيه رسايل مستنية في الـ DLQ"، والصور بـ `latest` و `v3` (تتثبت في 15)، وقاعدة التنبيه ونقطة التواصل في الـ Volume مش ككود، و `TypeLoadMode.Static` لـ Wolverine (قفزة الذاكرة والبداية الباردة)، ومفيش Sampling.
- ⚠️ **الاختبارات:** مفيش اختبارات لـ Catalog و Basket، ومفيش E2E، والاختبارات و `buf breaking` بيشتغلوا بإيد المستخدم (هيدخلوا GitHub Actions في 15)، و 409 وإلغاء (Shipped) مش متختبرين (مفيش `Ship()`)، وعقود `ReserveStockCommand` و `ReleaseStockCommand` مكانها اختبارات في Catalog (المستقبل).
- ✅ اتقفلت في الموديول 14: مفيش أي اختبار في الريبو، وBug العملة `"egp"` في `Order.Create`، والسعر الساكت لنفس المنتج، ومفيش حماية لشكل الرسايل ولا لعقد gRPC.
- ✅ اتقفلت في الموديول 13: مفيش Alert على الـ DLQ، والبوابة والـ BFF من غير Serilog (والـ 401 و 429 مش ظاهرين)، ومفيش رؤية لمحاولات gRPC.

**إنت في:** خلصت **الموديول 14** (المرحلة الخامسة)، والجاي **الموديول 15 (CI/CD و K8s)**.

---

## 2. منهجية الكورس وأسلوب الشرح (مهم جدًا)

**أسلوب الشرح اللي المستخدم طالبه:**
- المستخدم **لسه بيتعلم**، وعنده خبرة سابقة في **Laravel** (Events و Listeners و Queues و `dispatch` و `middleware('auth')` و Socialite و Telescope و Horizon). قارن بيها لما تفيد (في 13: Telescope للـ Traces و Horizon للأرقام اشتغلوا كويس).
- **الأسئلة اللي فيها "مين بيعمل إيه" بين خدمتين**: جدول بعمود "فين" بيحلها على طول. والمستخدم بيلخبط أحيانًا بين الملف في الكود والنسخة الشغالة (الكونتينر)، فوضّح الفرق.
- عربي مصري بسيط، والمصطلحات الإنجليزي بين قوسين: «الـ (Exchange)».
- **التنسيق مهم جدًا:** جمل قصيرة، ومتحطش كود أو مصطلحات إنجليزي كتير ورا بعض جوه جملة عربي واحدة. الأحسن خطوات مرقمة، والكود في بلوك لوحده. المستخدم بيفضّل الشرح البرمجي المباشر عن التشبيهات البعيدة. **الأسئلة اللي فيها أسماء إنجليزي كتير اكتبها على سطور قصيرة منفصلة.**
- **قسّم الدرس الكبير لأجزاء صغيرة**، جزء في كل رسالة، واستنى المستخدم يقول "يلا" قبل الجزء اللي بعده. **وكل جزء يخلص بأمر Commit خاص بيه** (المستخدم طلب كده في 13.4).
- لما المستخدم يقول إن دماغه مش مستوعبة كتير (حصل في 13.6): خلّي التجربة صغيرة وبسيطة ومن غير معلومات جديدة كتير.
- **اشرح الكود حتة حتة "بالبلدي"**، وابدأ بأقل كود ممكن، وأجّل التفاصيل.
- قبل كود جديد، اربطه بحاجة المستخدم عملها بإيده أو اتعلمها قبل كده.
- لكل خطوة: **ليه بنعملها، وبتحل إيه**.
- الأسئلة السريعة أثناء المذاكرة: **رد قصير 2–4 سطور** على السؤال بس.
- صحّح إجابات المستخدم بلطف: ✅ الصح، و ⚠️ أو ❌ الغلط مع السبب. **وصحّح نفسك بوضوح لو توقعك طلع غلط** (في 13.3 توقعت 3 Spans لـ HTTP POST مع `stop` وطلع غلط بسبب طبقة الـ Balancer، وفي 13.4 قلت 89% ذاكرة والصح 66%).
- لما المستخدم يقول "مفهمتش" أو "تايه": اشرحها بجدول زمني (Timeline) خطوة بخطوة، أو جدول "مين بيعمل إيه وإمتى". **ممنوع كلام عربي جوه Code Block وممنوع سلاسل أسهم، أي Timeline يبقى جدول Markdown.**
- لما المستخدم يحتار بين اختيارين، **قوله يختار إيه بوضوح** في سطر واحد.
- **اقرا الكود الحقيقي في الريبو** قبل ما تكتب الدرس، ومتفترضش حاجة عن المشروع. **وقبل أي تجربة، اتأكد إنها ممكنة فعلًا، وخلّي المستخدم يعمل `docker compose ps` قبل التجارب اللي فيها `stop` و `pause`** (في 13.4 Catalog كان لسه `stop` والتجربة طلعت غلط).
- لما خدمة تقع أو نتيجة غريبة: **اطلب اللوج الأول** (`docker compose ps` و `docker compose logs <svc> --tail 50`). وراجع الأمر واسم الملف اللي المستخدم كتبه حرف حرف (في 13.5 nano حفظ الملف `.save`).
- **الأسرار** (كلمات السر، و Webhooks) عمرها ما تدخل Git: ملف `.env` برا Git + نسخة `.example`.
- تحقق من إصدارات وتراخيص المكتبات بالبحث قبل ما تذكرها.
- المستخدم بيفضّل **أدوات مجانية/مفتوحة المصدر** تنفع في الشغل (عشان كده مفيش MassTransit ولا Duende).
- المستخدم شغال على Linux (Ubuntu، Bash).
- **المستخدم بيكشف عيوب في التصميم** (في 14.6 كشف إن ملف عقد واحد بيخلي الاختبارين بلا قيمة). خد اعتراضه بجد، واعترف بالغلط بوضوح، وصلّح التصميم.
- **أي مصطلح بيظهر في الاختبار لازم يكون اتشرح كدرس**، مش في سطر جانبي (في 14.7 غلط في سؤال (Characterization) لأنه اتذكر مرة واحدة بس).
- **قبل ما يشغّل أداة أو ملف إعدادات جديد، اشرح هو إيه وبيعمل إيه على جهازه** (في 14.6 سأل عن buf و `buf.yaml` و `v2` و `WIRE` واحدة واحدة). أداة ولا مكتبة؟ بتتنزل فين؟ بتتشال إزاي؟
- لما المستخدم يقترح كود، راجعه سطر سطر وقوله الغلط بالظبط (في 14.6 كان بيشيك على ملف ويكتب في التاني).

**شكل كل درس:** المشكلة → الفكرة + رسمة/تشبيه → الكود في المشروع → المقايضات → إمتى ما تستخدمهاش → تجربة عملية → سؤال مراجعة + سؤال إنترفيو → أمر Commit.

**تعريف الإنجاز لكل موديول:** كود شغال بـ `docker compose up`، وملف ملاحظات (الدروس + كل أسئلة المستخدم وإجاباتها + المشاكل اللي قابلها وحلولها + ملخص + اختبر نفسك)، و ADR. ملف الملاحظات بيتعمل Doc جوه Claude و Google Doc في فولدر `microservices` على Drive ونسخة في مستندات المشروع وملف md للريبو.

---

## 3. الخريطة الكاملة

### المرحلة الأولى: الأساسيات ✅
| # | الموديول | الحالة |
|---|---|---|
| 0 | ليه Microservices، والـ (Bounded Contexts) | ✅ |
| 1 | Docker و Docker Compose | ✅ |
| 2 | Database per Service و EF Core Migrations و CPM | ✅ |
| 3 | Sync HTTP من Basket لـ Catalog والـ Resilience | ✅ |

### المرحلة الثانية ✅
**4.** تقوية الأساس ✅ · **5.** Ordering بـ DDD ✅

### المرحلة الثالثة: الاتصال غير المتزامن والبيانات الموزعة ✅
**6.** أساسيات الرسائل: RabbitMQ و Wolverine ✅ · **7.** الرسائل الموثوقة (Outbox / Inbox) ✅ · **8.** البيانات عبر الخدمات والكاش ✅

### المرحلة الرابعة: الحافة والأمان وسير العمل ✅
**9.** YARP Gateway و BFF ✅ · **10.** الهوية: Keycloak و JWT ✅ (10.1 → 10.6) · **11.** Saga ✅ (11.1 → 11.7) · **12.** gRPC بين Basket و Catalog ✅ (12.1 → 12.6). تفاصيل الدروس في ملفات الملاحظات.

### المرحلة الخامسة: التشغيل والجودة

**13. ✅ المراقبة (Observability) و Aspire**
- 13.1 ✅ التلات أعمدة (الأرقام ثم الرحلة ثم اللوج)، والـ Trace والـ Span والأب، و `traceparent`، و OpenTelemetry (SDK و Instrumentation و Exporter و OTLP). صُحّح: نبدأ بالأرقام مش الـ Traces.
- 13.2 ✅ Aspire Dashboard لوحده في الـ compose، والـ Tracing في ServiceDefaults، وفلتر SQL لضوضاء Wolverine، وإصلاح ضياع السياق في HybridCache، وتجربة رحلة Basket لـ Catalog بـ gRPC.
- 13.3 ✅ الرحلة عبر RabbitMQ (Checkout والرفض والمنبّه والتعويض والبوزن). صُحّح: الـ Exception مش بتكسر الرحلة.
- 13.4 ✅ اللوجز للـ Dashboard، ومحاولات gRPC في اللوج (`RetryCall` على Debug)، والأرقام (الإشارات الذهبية و P50/P99 وتجارب Catalog واقف والذاكرة)، ورقم بيزنس `ordering.orders.completed`.
- 13.5 ✅ `BuildingBlocks.Observability` (البوابة والـ BFF دخلوا الرحلة)، والـ Collector، و Prometheus (OTLP)، و Grafana، وتنبيه الـ DLQ على Discord (FIRING و RESOLVED وصلوا).
- 13.6 ✅ تجربة Aspire AppHost برا الريبو، والقرار: نفضل على الـ compose.
- 13.7 ✅ اختبار MCQ 10 أسئلة (10/10)، و ADR-010، وملف الملاحظات (Doc + Google Doc في `microservices` + نسخة في المشروع + `docs/notes/13-observability.md`).

**14. ✅ الاختبارات (Testing)**
- 14.1 ✅ ليه اختبارات (الـ curl مرة والاختبار كل تعديل)، والهرم في المايكروسيرفس، و xUnit v3 و `global.json`، و Fact و Theory.
- 14.2 ✅ Bug العملة `"egp"` (أحمر الأول ثم أخضر، و `Money.NormalizeCurrency`)، وباقي قواعد Order، و Regression مقابل Characterization، ورفض السعر المختلف.
- 14.3 ✅ WebApplicationFactory و Testcontainers، وتغييرات المصنع، والحفظ والقراية بـ Scope جديد، و ICollectionFixture. مشكلة: `Microsoft.Bcl.Cryptography` (NU1903).
- 14.4 ✅ `TestJwt` (توكن حقيقي HS256) بدل Fake Handler، و 401 و GetMine، والإلغاء (صاحبه و IDOR و 404 متطابق والأدمن).
- 14.5 ✅ `TrackActivity` و `Sent` و `Scheduled`، والـ Checkout والتكرار، والـ Saga بنهاياتها، و `PlayScheduledMessagesAsync`.
- 14.6 ✅ عقود الرسايل (snapshot بيتحدّث و v1 متجمّد واسم الكلاس)، و buf breaking بقواعد WIRE لـ `catalog.proto`.
- 14.7 ✅ اختبار MCQ 10 أسئلة (9/10، غلط في Characterization)، و ADR-011، وملف الملاحظات.

**15.** CI/CD و K8s (ومنها تشغيل `dotnet test` و `buf breaking` في GitHub Actions على كل Pull Request، و `TypeLoadMode.Static` لـ Wolverine، و Keycloak للإنتاج، وتثبيت نسخ الصور، ومخزن دائم للـ Traces واللوجز، وقواعد التنبيه ككود، و TLS داخلي) · **16.** Advanced و Capstone (ومنها Database Read Replicas).

---

## 4. المراجع العالمية المعتمدة
| النوع | المرجع | بنستخدمه في |
|---|---|---|
| كتاب | Sam Newman — Building Microservices (2nd ed) | الحدود، والتواصل، والنشر، والبوابة و BFF، والأمان |
| كتاب + موقع | Chris Richardson — Microservices Patterns و microservices.io | الأنماط كلها |
| رسمي Microsoft | .NET Microservices Architecture eBook، وريبو `dotnet/eShop` | التطبيق على .NET |
| رسمي Microsoft | توثيق YARP، و JWT Bearer و Authorization في ASP.NET Core | الموديول 9 و 10 |
| رسمي | توثيق Keycloak (keycloak.org/server) | الموديول 10 |
| معيار | OWASP API Security Top 10 | الموديول 10 (IDOR) |
| كتاب | Vlad Khononov — Learning DDD | الموديول 5 |
| كتاب | Martin Kleppmann — DDIA | البيانات والاتساق (الموديول 7 و 8 و 11) |
| مقال | Martin Fowler — What do you mean by "Event-Driven"? | ECST (الموديول 8) |
| كتاب | Hohpe & Woolf — Enterprise Integration Patterns | الرسائل |
| رسمي | RabbitMQ docs، وتوثيق Wolverine | الموديول 6 و 7 و 8 و 11 و 13 |
| رسمي | Microsoft Learn: gRPC في .NET، و grpc.io، و Protocol Buffers Language Guide | الموديول 12 |
| رسمي | OpenTelemetry (.NET و Collector)، و W3C Trace Context، و Prometheus، و Grafana Alerting، و aspire.dev | الموديول 13 |
| رسمي | xUnit v3، و Microsoft Learn (Integration tests)، و Testcontainers for .NET، و Wolverine Testing، و buf، و Pact | الموديول 14 |
| مقال | Martin Fowler — The Practical Test Pyramid و Contract Test | الموديول 14 |
| كتاب | Google — Site Reliability Engineering | المراقبة (الإشارات الذهبية) |

---

## 5. متتبع التقدم (Progress Tracker)
| # | الموديول | الحالة | ملف الملاحظات | الـ ADR |
|---|---|---|---|---|
| 0–3 | الأساسيات | ✅ | — | — |
| 4 | Chassis و Production Baseline | ✅ | `docs/notes/04-service-baseline.md` | ADR-001 |
| 5 | Ordering DDD | ✅ | `docs/notes/05-ordering-ddd.md` | ADR-002 |
| 6 | RabbitMQ و Wolverine | ✅ | `docs/notes/06-messaging-rabbitmq.md` | ADR-003 |
| 7 | Outbox / Inbox | ✅ | `docs/notes/07-reliable-messaging.md` | ADR-004 |
| 8 | البيانات عبر الخدمات والكاش | ✅ | `docs/notes/08-data-across-services.md` | ADR-005 |
| 9 | YARP Gateway و BFF | ✅ | `docs/notes/09-api-gateway-bff.md` | ADR-006 |
| 10 | الهوية: Keycloak و JWT | ✅ | `docs/notes/10-identity.md` + Doc + Google Doc | ADR-007 |
| 11 | Saga | ✅ | `docs/notes/11-saga.md` + Doc + Google Doc | ADR-008 |
| 12 | gRPC | ✅ | `docs/notes/12-grpc.md` + Doc + Google Doc | ADR-009 |
| 13 | Observability و Aspire | ✅ (Commit محلي، مستني Push) | `docs/notes/13-observability.md` + Doc + Google Doc | ADR-010: OTel في BuildingBlocks.Observability + Collector + Aspire Dashboard + Prometheus + Grafana (تنبيه DLQ على Discord) + من غير AppHost |
| 14 | Testing | ✅ (Commit محلي، مستني Push) | `docs/notes/14-testing.md` + Doc + Google Doc | ADR-011: xUnit v3 + Testcontainers + TestJwt + أدوات Wolverine + عقود JSON (snapshot و v1) + buf (WIRE) |
| 15 | CI/CD و K8s | ⬜ | | |
| 16 | Advanced و Capstone | ⬜ | | |

**سجل الجلسات:**
- 2026-11-12 → 2026-12-04 · الموديولات 4 → 12 (التفاصيل في ملفات الملاحظات).
- 2026-12-05 · 13.1 (التلات أعمدة و Span و traceparent و OpenTelemetry).
- 2026-12-06 · 13.2 (Dashboard و Tracing، ومشكلة ضوضاء Wolverine، وضياع السياق في HybridCache) و 13.3 (الرحلة عبر RabbitMQ وتجاربها الخمسة).
- 2026-12-07 · 13.4 (اللوجز ومحاولات gRPC والأرقام ورقم البيزنس) و 13.5 (Observability المشترك، و Collector و Prometheus و Grafana، وتنبيه Discord). مشاكل: BFF باسم Gateway، وملف `.save`، وصلاحيات الملف، ونوع Webhook، و `<NAME>`، والروابط على 3000، و DatasourceNoData.
- 2026-12-08 · 13.6 (تجربة Aspire AppHost والقرار) و 13.7 (اختبار MCQ 10/10، و ADR-010، وملف الملاحظات). الموديول 13 اتقفل.
- 2026-12-08 → 2026-12-09 · 14.1 (الهرم و xUnit v3 و Fact و Theory) و 14.2 (Bug العملة، وقواعد Order، ورفض السعر المختلف).
- 2026-12-10 → 2026-12-12 · 14.3 (Testcontainers، ومشكلة `Microsoft.Bcl.Cryptography`)، و 14.4 (TestJwt و IDOR)، و 14.5 (الرسايل والـ Saga).
- 2026-12-13 → 2026-12-14 · 14.6 (العقود و buf، والمستخدم كشف ضعف ملف العقد الواحد) و 14.7 (اختبار MCQ 9/10، و ADR-011، وملف الملاحظات). الموديول 14 اتقفل.
- **اللي جاي:** Push لبرانش `module_14` (ومعاه `docs/notes/14-testing.md` و `docs/adr/ADR-011-testing.md` والملف ده)، و Merge، وبعدين الموديول 15.1 (CI/CD).

**قاعدة التحديث:** في آخر كل جلسة نغيّر الحالة، ونكتب سطر "إيه اللي اتعمل" وسطر "إيه اللي جاي".
