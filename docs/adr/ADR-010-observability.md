# ADR-010: المراقبة بـ OpenTelemetry و Collector و Prometheus و Grafana، ومن غير Aspire AppHost

## الحالة

مقبول · 2026-12-08

## السياق

- كان عندنا لوجز (Serilog) فيها `TraceId` من الموديول 4 بس، والتحقيق في أي مشكلة = `grep` في كذا كونتينر.
- مفيش طريقة نعرف بيها الوقت راح فين في طلب عدّى على 4 خدمات و RabbitMQ، ولا نعرف هل Catalog استلم أمر `ReserveStock` ولا لأ.
- مفيش أرقام مجمّعة (كام طلب فشل؟ قد إيه بطيء؟ الذاكرة قد إيه؟)، ومفيش تنبيه لو رسالة راحت الـ DLQ.
- البوابة والـ BFF من غير Serilog، والطلبات اللي بيرفضوها (401 و 429) ملهاش أي أثر.
- الـ `docker-compose.yml` ناضج، وهو اللي هننشر بيه في الموديول 15.

## القرار

1. **OpenTelemetry في كل خدمات .NET** للـ Traces والـ Metrics واللوجز، من مشروع واحد جديد: `BuildingBlocks.Observability` فيه `AddObservability(serviceName)` و `UseObservability()`. الـ `ServiceDefaults` بيناديهم للخدمات التلاتة، والبوابة والـ BFF بيناديهم مباشرة (من غير EF Core).
2. **الـ Traces:** `AddAspNetCoreInstrumentation` (من غير `/health`)، و `AddHttpClientInstrumentation` (ومنه الـ gRPC)، و `AddSqlClientInstrumentation` بفلتر `Activity.Current is not null` (عشان استعلامات Wolverine الخلفية)، و `AddSource("Wolverine")` و `AddSource("Yarp.ReverseProxy")`.
3. **الـ Metrics:** `AddAspNetCoreInstrumentation` و `AddHttpClientInstrumentation` و `AddMeter("System.Runtime")` و `AddMeter("Wolverine*")` و `AddMeter("ECommerce.*")`.
4. **اللوجز:** نفضل على Serilog ونضيف `Serilog.Sinks.OpenTelemetry`، مع `OnBeginSuppressInstrumentation` عشان إرسال اللوجز ميتسجلش كـ Spans. `Microsoft.AspNetCore` و `...Database.Command` على `Warning`، و `Grpc.Net.Client.Internal.RetryCall` على `Debug` (سطر لكل محاولة gRPC)، وطلبات `/health` على `Verbose` (بتتشال).
5. **الإرسال:** OTLP بـ gRPC لـ `otel-collector:4317`، من متغير `OTEL_EXPORTER_OTLP_ENDPOINT` في (Anchor) واحد `x-otel-env` بيستخدمه `x-api-env` والبوابة والـ BFF. و `OTEL_METRIC_EXPORT_INTERVAL=5000` للتطوير.
6. **OpenTelemetry Collector** (`observability/otel-collector.yaml`) هو الموزّع الوحيد: الـ Traces واللوجز للـ Aspire Dashboard، والـ Metrics للـ Dashboard و Prometheus. الخدمات تعرف عنوانه بس.
7. **Aspire Dashboard لوحده** (من غير AppHost) للتطوير: في الذاكرة، و `127.0.0.1:18888` بس، و 18889 داخلي، ومن غير تسجيل دخول.
8. **Prometheus v3** بـ `--web.enable-otlp-receiver`، و `retention.time=7d`، و Volume `prometheus-data`، و `out_of_order_time_window: 30m`.
9. **Grafana** (`grafana/grafana`): ربط Prometheus كملف Provisioning في Git، ونقطة التواصل (Discord) وقاعدة التنبيه من الشاشة (الرابط سري ومش بيدخل Git)، و `grafana.env` برا Git، وبورت 3001 (3000 للواجهة)، و `GF_SERVER_ROOT_URL`.
10. **قاعدة التنبيه:** `sum by (job) (increase(wolverine_dead_letter_queue_Messages_total[5m])) > 0`، كل دقيقة، من غير انتظار (Pending 0s)، و (No data) = `Normal`، لـ Discord.
11. **رقم بيزنس:** `ordering.orders.completed` (Meter `ECommerce.Ordering`) بـ Tag `order.status` (`confirmed` أو `cancelled`)، بيزيد من `OrderConfirmedHandler` و `OrderCancelledHandler` (الـ Domain Events بتغطي الأربع طرق). `OrderingMetrics` Singleton بـ `IMeterFactory`. ممنوع أي `Id` كـ Tag.
12. **الـ HybridCache:** `CatalogQueries` بيمسك `Activity.Current` قبل `GetOrCreateAsync`، ويرجّعه جوه الـ Factory (`Activity.Current ??= parent`)، لأن الـ Factory بتشتغل بـ `UnsafeQueueUserWorkItem` من غير سياق.
13. **مفيش Aspire AppHost:** الـ `docker-compose.yml` يفضل مصدر الحقيقة الوحيد للتطوير والنشر.

## الإصدارات

| الحاجة | الإصدار | الرخصة |
| --- | --- | --- |
| OpenTelemetry.Extensions.Hosting و Exporter.OpenTelemetryProtocol و Instrumentation.AspNetCore و Instrumentation.Http | 1.21.0 (`$(OpenTelemetryVersion)`) | Apache 2.0 |
| OpenTelemetry.Instrumentation.SqlClient | 1.21.0 | Apache 2.0 |
| Serilog.Sinks.OpenTelemetry | 4.3.0 | Apache 2.0 |
| `mcr.microsoft.com/aspire/dashboard` | `latest` | MIT |
| `otel/opentelemetry-collector` | `latest` | Apache 2.0 |
| `prom/prometheus` | `v3` | Apache 2.0 |
| `grafana/grafana` | 13.2.3 | AGPL-3.0 (OSS) |

## اللي مش هنعمله (بقرار)

- **مفيش مخزن دائم للـ Traces واللوجز** (زي Tempo و Loki أو Jaeger): الـ Dashboard في الذاكرة بس. في الموديول 15، كـ Exporter جديد في الـ Collector من غير كود.
- **مفيش Sampling:** بنسجل 100% في التطوير.
- **مفيش أرقام نسخ كاملة للصور** (`latest` و `v3`): في الموديول 15.
- **قواعد التنبيه مش في Git:** تتعمل (Export) ككود في الموديول 15.
- **التنبيه على "حصل" مش "فيه مستني":** مفيش تنبيه على عدد الرسايل القاعدة في الـ DLQ.
- **مفيش `TypeLoadMode.Static` لـ Wolverine:** القفزة في الذاكرة (حوالي 200MB مع أول رسالة) تفضل لحد الموديول 15.
- **مفيش Circuit Breaker:** الأرقام وضحت تمن الـ Retry لما Catalog واقف (P99 ثانية)، بس الحمل الحالي ميستاهلش.
- **مفيش Keep-alive للاتصالات:** البداية الباردة بعد سكون ظهرت في عينة أو اتنين بس، فمش هنصلح من (Trace) واحد.

## البدائل اللي اترفضت

| البديل | ليه اترفض |
| --- | --- |
| اللوجز بس (`grep` بالـ `TraceId`) | مش بتقول الوقت راح فين، ومش بتعدّ، وبتضيع مع `docker compose down` |
| كل خدمة تبعت للأدوات مباشرة (من غير Collector) | الخدمات تعرف أسماء الأدوات، وأي تغيير = تعديل ونشر كل الخدمات |
| مكتبات خاصة بأداة (Jaeger أو Datadog SDK) | الكود بيتربط بالأداة. OTLP قياسي |
| Prometheus يسحب من `/metrics` في كل خدمة | Endpoint زيادة في كل خدمة وإعداد Scrape لكل واحدة. الـ Collector بيبعت (Push) من مكان واحد |
| مزوّد اللوجز بتاع OpenTelemetry بدل Serilog | Serilog شغال من الموديول 4 والـ Console مفيد، فضفنا مخرج بس |
| Aspire AppHost بدل الـ compose | الـ compose ناضج (حدود، و Keycloak، و gRPC ببابين، و Collector و Prometheus و Grafana) وهو اللي هننشر بيه |
| AppHost والـ compose مع بعض | مصدرين للحقيقة، وكل تعديل مرتين، ومع الوقت بيختلفوا |
| `BuyerId` أو `OrderId` كـ Tag | قيمه مالهاش آخر (High Cardinality)، ومكان السؤال ده الداتابيز أو اللوجز |
| تنبيه على عدد الإلغاءات | العدد بيكبر ويصغر مع الحمل. النسبة أصح |
| `Webhook` العام لـ Discord | Discord مستني شكل JSON مختلف (`Cannot send an empty message`) |
| (No data) = تنبيه لقاعدة الـ DLQ | العدّاد بيظهر بعد أول رسالة بس، فـ "مفيش بيانات" هنا معناها مفيش مشكلة |

## العواقب

- ✅ رحلة الـ Checkout كاملة في (Trace) واحد: البوابة والـ BFF و Basket و Catalog و Ordering، وعبر RabbitMQ والـ Outbox والـ Saga والمنبّه، حتى بعد Restart ورسالة استنت 4 دقايق.
- ✅ الطلبات المرفوضة في البوابة (401 و 429) بقت ظاهرة.
- ✅ محاولات الـ gRPC ظاهرة في اللوجز (`RetryCall` على Debug: `ResponseHeadersReceived` و `ExceededAttemptCount` و `DeadlineExceeded`).
- ✅ الإشارات الذهبية الأربعة لكل خدمة، و P50 و P99، وأرقام Wolverine (Inbox و Outbox و Scheduled والـ DLQ).
- ✅ رسالة في الـ DLQ بتوصل Discord في أقل من دقيقتين (FIRING ثم RESOLVED).
- ✅ تغيير أو إضافة أداة مراقبة = تعديل ملف الـ Collector بس.
- ⚠️ 4 كونتينرات جديدة (Dashboard و Collector و Prometheus و Grafana)، حوالي 600MB.
- ⚠️ الـ Traces واللوجز بتضيع مع Restart للـ Dashboard.
- ⚠️ سطرين Debug لكل نداء gRPC (`Starting attempt` و `Call commited`).
- ⚠️ الـ `ResourceAttributes` و `service.name` لازم يتكتبوا صح: الـ BFF اتسجل مرة باسم "Gateway" ولخبط الـ Traces والأرقام.
- ⚠️ ملفات اللي بتتركب في الكونتينرات محتاجة صلاحيات قراءة لمستخدم الكونتينر (`chmod 644`).

## المراجع

- OpenTelemetry .NET (Getting started، و Customizing the SDK، و SqlClient Instrumentation)
- OpenTelemetry Collector (OTLP receiver و `otlp_grpc` و `otlp_http` exporters)
- W3C Trace Context
- Prometheus: Using Prometheus as your OpenTelemetry backend
- Grafana Alerting (Contact points، و No data handling)
- Wolverine: Logging and OpenTelemetry، و Metrics
- aspire.dev: Standalone dashboard، و AppHost
- Google: Site Reliability Engineering (Monitoring Distributed Systems، الإشارات الذهبية الأربعة)
