# الموديول 13: المراقبة (Observability) و Aspire

Dec 8, 2026 · @Ahmed Nagi

## المقدمة

الموديول ده خلّى السيستم "يتكلم": كل طلب بقى ليه رحلة (Trace) ظاهرة عبر البوابة والـ BFF والخدمات و RabbitMQ، وكل خدمة بتبعت أرقام (Metrics) ولوجز لمكان واحد، ولو رسالة راحت الـ (DLQ) بيوصلنا تنبيه على Discord.

مكانه في الكورس: **المرحلة الخامسة**، بعد الموديول 12 (gRPC)، وقبل الموديول 14 (Testing). النتيجة في الاختبار: **10 من 10**. القرارات في **ADR-010**.

**المشكلة في المشروع قبل الموديول:**

1. اللوجز بس، وفيها `TraceId`، والتحقيق في أي مشكلة = `grep` في كذا كونتينر.
2. مفيش طريقة نعرف بيها الوقت راح فين في طلب عدّى على 4 خدمات و RabbitMQ.
3. مفيش أرقام مجمّعة (كام طلب فشل؟ قد إيه بطيء؟)، ومفيش تنبيه لما رسالة تموت.
4. البوابة والـ BFF من غير Serilog، فالطلبات اللي بيرفضوها (401 و 429) ملهاش أثر.

**خريطة الدروس:**

| الدرس | الموضوع |
| --- | --- |
| 13.1 | ليه المراقبة؟ التلات أعمدة (Logs و Metrics و Traces)، والـ (Span)، و (OpenTelemetry) و (OTLP). |
| 13.2 | Aspire Dashboard في الـ compose، و (Tracing) في الخدمات، ومشكلتين (ضوضاء Wolverine وضياع السياق في HybridCache). |
| 13.3 | الـ Trace بيعدّي RabbitMQ: الـ Checkout والـ Saga والتعويض في رحلة واحدة. |
| 13.4 | اللوجز للـ Dashboard، والـ Metrics (الإشارات الذهبية والنسب المئوية)، ورقم بيزنس. |
| 13.5 | `BuildingBlocks.Observability`، و (Collector)، و Prometheus، و Grafana، وتنبيه الـ DLQ على Discord. |
| 13.6 | تجربة Aspire AppHost، وقرار إننا نفضل على الـ compose. |
| 13.7 | الاختبار، و ADR-010، والملف ده. |

**المراجع:** توثيق OpenTelemetry لـ .NET والـ Collector، و W3C Trace Context، و Prometheus (OTLP)، و Grafana Alerting، و Wolverine (OpenTelemetry و Metrics)، و aspire.dev، وكتاب Google SRE (فصل Monitoring Distributed Systems).

## 13.1: ليه المراقبة؟

**المراقبة** = إنك تقدر تجاوب على سؤال عن السيستم وهو شغال **من غير ما تضيف كود جديد**.

### التلات أعمدة

| العمود | بيجاوب على | مثال عندنا | زي في Laravel |
| --- | --- | --- | --- |
| الأرقام (Metrics) | فيه مشكلة؟ وقد إيه؟ | 3% من طلبات Basket بقت 503. | Horizon (الأرقام) |
| الرحلات (Traces) | المشكلة فين؟ | الوقت ضاع في نداء gRPC لـ Catalog. | Telescope (طلب واحد) |
| اللوجز (Logs) | ليه حصلت؟ | `Catalog unavailable` بالتفاصيل. | `storage/logs` |

**الترتيب في التحقيق:** الأرقام الأول (فيه مشكلة؟)، وبعدين الرحلة (فين؟)، وبعدين اللوج (ليه؟).

### الـ Trace والـ Span

- **(Trace)** = رحلة طلب واحد من أوله لآخره، ليه `TraceId` واحد.
- **(Span)** = خطوة جوه الرحلة (طلب HTTP، استعلام SQL، رسالة). ليه بداية ومدة وأب.
- **الأب** = الـ (Span) المفتوح في اللحظة اللي الخطوة الجديدة بدأت فيها.
- في .NET الـ (Span) اسمه (Activity)، و `Activity.Current` هو المفتوح دلوقتي.

### السياق بيعدّي إزاي بين الخدمات؟

الخدمة اللي بتنادي بتحط (Header) اسمه `traceparent` (معيار W3C):

```text
traceparent: 00-<traceId>-<parentSpanId>-01
```

| الجزء | معناه |
| --- | --- |
| `00` | النسخة. |
| `traceId` | رقم الرحلة كلها (نفسه في كل الخدمات). |
| `parentSpanId` | الـ (Span) اللي نادى، عشان الخدمة التانية تعرف أبوها. |
| `01` | الرحلة دي متسجلة (Sampled). |

نفس الفكرة في HTTP و gRPC، وفي (Headers) رسايل RabbitMQ.

### OpenTelemetry

| الحتة | دورها |
| --- | --- |
| (SDK) | جوه كل خدمة: بيجمع الـ Spans والأرقام واللوجز. |
| (Instrumentation) | باكدجات جاهزة بتعمل Spans لـ ASP.NET Core و HttpClient و SqlClient. |
| (Exporter) | بيبعت البيانات برا الخدمة. |
| (OTLP) | لغة الإرسال القياسية (Protobuf على gRPC)، فأي أداة بتفهمها. |

**الفايدة الكبيرة:** الكود بيتربط بالمعيار مش بأداة. تغيير الأداة = تغيير عنوان.

## 13.2: Aspire Dashboard والـ Tracing

### الـ Dashboard في الـ compose

Aspire Dashboard ينفع يشتغل **لوحده** من غير AppHost: بيستقبل OTLP على 18889، وبيعرض على 18888، وكل حاجة في الذاكرة.

```yaml
  aspire-dashboard:
    image: mcr.microsoft.com/aspire/dashboard:latest
    hostname: aspire-dashboard
    environment:
      ASPIRE_DASHBOARD_UNSECURED_ALLOW_ANONYMOUS: "true"
    ports:
      - "127.0.0.1:18888:18888"   # UI only on this machine; 18889 stays internal
```

### الـ Tracing في الخدمات

```csharp
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService(serviceName))
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation(o =>
            o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health"))
        .AddHttpClientInstrumentation()                      // also covers gRPC calls
        .AddSqlClientInstrumentation(o => o.Filter = _ => Activity.Current is not null)
        .AddSource("Wolverine")
        .AddOtlpExporter());                                 // reads OTEL_EXPORTER_OTLP_ENDPOINT
```

### المشكلة 1: ضوضاء Wolverine

Wolverine بيسأل الداتابيز كل شوية (الـ Outbox والـ Inbox والـ Scheduled)، فكل سؤال كان بيطلع (Trace) لوحده، والـ Dashboard اتملى.

**الحل:** نسجل SQL بس لو فيه رحلة مفتوحة (`Activity.Current is not null`). استعلام جوه طلب = جزء من رحلة، واستعلام خلفي = مفيش أب، فمش بيتسجل.

### المشكلة 2: ضياع السياق في HybridCache

أول طلب لمنتج كان بيطلع من غير (Span) الـ SQL، رغم إن الاستعلام حصل.

| الخطوة | اللي بيحصل |
| --- | --- |
| 1 | الطلب داخل، و `Activity.Current` = Span الـ gRPC. |
| 2 | HybridCache مش لاقي المنتج، فبيشغّل الـ (Factory). |
| 3 | الـ Factory بتشتغل بـ `UnsafeQueueUserWorkItem`، وده بيرمي السياق. |
| 4 | جوه الـ Factory `Activity.Current` = `null`. |
| 5 | فلتر الـ SQL بتاعنا بيشوف `null`، فبيتجاهل الاستعلام. |

**الحل:**

```csharp
var parent = Activity.Current;                         // capture before the cache
return await cache.GetOrCreateAsync(key, async ct =>
{
    Activity.Current ??= parent;                       // restore inside the factory
    return await db.Products.AsNoTracking()...;
}, ...);
```

⚠️ مسح الفلتر مكانش هيحل: الـ Span هيظهر، بس كـ (Trace) لوحده من غير أب.

## 13.3: الـ Trace بيعدّي RabbitMQ

Wolverine بيحط `traceparent` في (Headers) الرسالة، والمستقبل بيكمّل نفس الرحلة. فالـ Checkout بقى رحلة واحدة: البوابة، ثم الـ BFF، ثم Basket، ثم Catalog (gRPC)، ثم الـ Outbox، ثم RabbitMQ، ثم Ordering، ثم الـ Saga، ثم Catalog (`ReserveStock`)، ثم الرد.

### التجارب

| التجربة | اللي ظهر |
| --- | --- |
| Checkout عادي | رحلة واحدة عبر 4 خدمات، والـ Saga بتأكد الطلب. |
| مخزون مش كفاية | `StockReservationRejected` والطلب `Cancelled` في نفس الرحلة. |
| Catalog واقف والـ Saga مستنية | المنبّه (Timeout) بعد دقيقتين بيلغي الطلب، وبرضه في نفس الرحلة. |
| التعويض (`ReleaseStock`) | الرسالة اللي استنت وقت طويل كمّلت نفس الـ `TraceId` بعد الـ Restart. |
| رسالة في البوزن (`City = "Poison"`) | المحاولات وبعدها الـ DLQ ظاهرين كـ Spans. |

- **الـ Exception مش بتكسر الرحلة:** الـ Span بيتعلّم `Error` والرحلة بتكمّل.
- الفجوة اللي شفناها (حوالي ثانية في أول طلب بعد سكون) = بداية باردة. مش هنصلح حاجة من عينة واحدة.

## 13.4: اللوجز والأرقام

### اللوجز للـ Dashboard

نفضل على Serilog، ونضيف مخرج `Serilog.Sinks.OpenTelemetry`. كل سطر لوج بيتربط بالـ `TraceId`، فمن الرحلة تفتح اللوجز بتاعتها بضغطة.

```csharp
.WriteTo.OpenTelemetry(o =>
{
    o.ResourceAttributes = new Dictionary<string, object> { ["service.name"] = serviceName };
    o.OnBeginSuppressInstrumentation = OpenTelemetry.SuppressInstrumentationScope.Begin;
})
```

`OnBeginSuppressInstrumentation` عشان إرسال اللوجز نفسه ميتسجلش كـ (Spans).

**إعادة محاولات gRPC ظاهرة:** `Grpc.Net.Client.Internal.RetryCall` على `Debug` بيكتب سطر لكل محاولة (`Starting attempt` و `ExceededAttemptCount` و `DeadlineExceeded`). الـ Spans مكانتش بتبيّن المحاولات لأن الفشل بيحصل في طبقة الـ (Balancer) قبل ما الطلب يتبعت.

| Catalog | اللي في اللوج |
| --- | --- |
| واقف (`stop`) | 3 محاولات، ثم `Unavailable`. |
| معلّق (`pause`) | محاولة واحدة، ثم `DeadlineExceeded` بعد حوالي 3 ثواني. |

### الأرقام (Metrics)

الرقم = قيمة **مجمّعة لكل خدمة** على فترة، مش لكل طلب. الخدمة بتبعت كل 5 ثواني (`OTEL_METRIC_EXPORT_INTERVAL`).

**الإشارات الذهبية الأربعة (Google SRE):**

| الإشارة | السؤال | الرقم عندنا |
| --- | --- | --- |
| الكمية (Traffic) | كام طلب؟ | `http.server.request.duration` (العدد) |
| الأخطاء (Errors) | كام فشل؟ | نفس الرقم بـ `error.type` أو `http.response.status_code` 5xx |
| الوقت (Latency) | قد إيه بطيء؟ | P50 و P99 من الـ (Histogram) |
| الضغط (Saturation) | قرّبنا نخلص؟ | الذاكرة والـ ThreadPool من `System.Runtime` |

**النسب المئوية:** P50 = نص الطلبات أسرع من كده، و P99 = 99% أسرع. المتوسط بيخبّي البطء اللي بيحصل لقلة.

- 429 و 401 مش أخطاء سيرفر. الخطأ الحقيقي 5xx.
- الـ Histogram بيعدّ الطلبات في (Buckets)، فالـ P99 تقريبي.

### التجارب

| التجربة | اللي ظهر |
| --- | --- |
| Catalog شغال | P50 أقل من 10ms. |
| Catalog واقف | 503 من Basket، والـ P99 بتاع Basket طلع حوالي ثانية (تمن الـ Retry). |
| رسايل Wolverine | `wolverine_*` (المعالجة والـ Inbox والـ Outbox). |
| الذاكرة في Ordering | قفزة حوالي 200MB مع أول رسالة (Wolverine بيولّد كود وقت التشغيل). 337MiB من 512MiB. |

### رقم بيزنس

```csharp
public sealed class OrderingMetrics
{
    private readonly Counter<long> _completed;

    public OrderingMetrics(IMeterFactory factory)
    {
        var meter = factory.Create("ECommerce.Ordering");
        _completed = meter.CreateCounter<long>("ordering.orders.completed", unit: "{order}");
    }

    public void OrderCompleted(string status) =>
        _completed.Add(1, new KeyValuePair<string, object?>("order.status", status));
}
```

- بيزيد من `OrderConfirmedHandler` و `OrderCancelledHandler`، لأن الـ (Domain Events) بتغطي كل الطرق اللي الطلب بيخلص بيها.
- `AddMeter("ECommerce.*")` في الإعداد، و `OrderingMetrics` Singleton.
- **ممنوع `BuyerId` أو `OrderId` كـ Tag:** كل قيمة جديدة = سلسلة أرقام جديدة (High Cardinality). السؤال عن عميل معيّن مكانه الداتابيز أو اللوجز.
- العدّاد بيظهر بعد أول زيادة بس.

## 13.5: الـ Collector و Prometheus و Grafana والتنبيه

### مشروع مشترك

`BuildingBlocks.Observability` فيه `AddObservability(serviceName)` و `UseObservability()`. الـ `ServiceDefaults` بيناديهم للخدمات التلاتة، والبوابة والـ BFF بيناديهم مباشرة. النتيجة: البوابة والـ BFF دخلوا الرحلة، والـ 401 و 429 بقوا ظاهرين.

⚠️ الـ BFF اتسجل مرة باسم "Gateway" بالغلط، فالرحلات والأرقام اتلخبطت. الاسم لازم يبقى صح في كل خدمة.

### الـ Collector

| من غير Collector | مع Collector |
| --- | --- |
| كل خدمة تعرف كل أداة. | الخدمات تعرف عنوان واحد. |
| أداة جديدة = تعديل ونشر كل الخدمات. | أداة جديدة = سطر في ملف الـ Collector. |

```yaml
receivers:
  otlp:
    protocols:
      grpc:
        endpoint: 0.0.0.0:4317

exporters:
  otlp_grpc/aspire:
    endpoint: aspire-dashboard:18889
    tls:
      insecure: true
  otlp_http/prometheus:
    endpoint: http://prometheus:9090/api/v1/otlp

service:
  pipelines:
    traces:  { receivers: [otlp], exporters: [otlp_grpc/aspire] }
    logs:    { receivers: [otlp], exporters: [otlp_grpc/aspire] }
    metrics: { receivers: [otlp], exporters: [otlp_grpc/aspire, otlp_http/prometheus] }
```

والعنوان في الخدمات من (Anchor) واحد:

```yaml
x-otel-env: &otel-env
  OTEL_EXPORTER_OTLP_ENDPOINT: http://otel-collector:4317
  OTEL_METRIC_EXPORT_INTERVAL: "5000"
```

### Prometheus

- بيخزّن الأرقام على الديسك (7 أيام، Volume `prometheus-data`)، عكس الـ Dashboard اللي في الذاكرة.
- بيستقبل OTLP مباشرة بـ `--web.enable-otlp-receiver`.
- بيغيّر الأسماء: النقط بتبقى `_`، والعدّاد بياخد `_total`، والوحدة بتتضاف. مثال: `wolverine_dead_letter_queue_Messages_total`.
- العدّاد بيزيد بس (Cumulative)، فبنسأل عن الزيادة: `increase(...[5m])`.

### Grafana والتنبيه

| الحاجة | مكانها |
| --- | --- |
| ربط Prometheus | ملف Provisioning في Git. |
| كلمة سر الأدمن | `grafana.env` برا Git، و `grafana.env.example` في Git. |
| رابط Discord | من الشاشة بس (سري). |
| قاعدة التنبيه | من الشاشة (تتصدّر ككود في الموديول 15). |

**القاعدة:**

```promql
sum by (job) (increase(wolverine_dead_letter_queue_Messages_total[5m]))
```

أكبر من 0، كل دقيقة، من غير انتظار، و (No data) = `Normal`.

| الدقيقة | اللي بيحصل |
| --- | --- |
| 0 | طلب بمدينة `Poison`، والرسالة بتفشل وتروح الـ DLQ. |
| 1 | القاعدة شافت زيادة، ورسالة FIRING وصلت Discord. |
| 6 | الزيادة خرجت من نافذة الـ 5 دقايق، ورسالة RESOLVED وصلت. |

- **(No data) = Normal:** العدّاد مش بيظهر غير بعد أول رسالة ميتة، وبعد Restart لـ Ordering بيختفي، فـ "مفيش بيانات" هنا معناها "مفيش مشكلة".
- **تعب التنبيهات (Alert Fatigue):** نبّه على حاجة محتاجة تدخّل من إنسان بس.

## 13.6: Aspire AppHost

جربنا مشروع Aspire جديد برا الريبو. الـ AppHost = ملف C# بيوصف الخدمات والداتابيز وبيشغلهم (زي `docker-compose.yml` بس بالكود)، ومعاه الـ Dashboard والـ (Service Discovery) جاهزين.

| | Aspire AppHost | docker compose |
| --- | --- | --- |
| مكتوب بـ | C# | YAML |
| الخدمات بتشتغل | (Processes) على الجهاز | كونتينرات |
| للتطوير | ممتاز | كويس |
| للنشر | محتاج أداة تحوّل | هو نفسه اللي بننشر بيه |

**القرار:** نفضل على الـ compose. عندنا compose ناضج (حدود الذاكرة، و Keycloak، و gRPC ببابين، و Collector و Prometheus و Grafana)، والاتنين مع بعض = مصدرين للحقيقة بيختلفوا مع الوقت. خدنا من Aspire الـ Dashboard بس.

## 13.7: الاختبار و ADR-010

اختبار MCQ من 10 أسئلة (**10 من 10**)، و ADR-010 في `docs/adr/ADR-010-observability.md`.

**تنضيف:** امسح سطور البوزن المؤقتة من `BasketCheckedOutHandler.cs` (`if (e.ShippingAddress.City == "Poison") throw ...`) لو لسه موجودة.

الـ ADR كامل في آخر الملف ده.

## أسئلتك وإجاباتها

| الدرس | سؤالك | الإجابة باختصار |
| --- | --- | --- |
| 13.1 | نبدأ بالـ Traces (زي Telescope)؟ | لأ، الأرقام الأول: بتقولك فيه مشكلة ولا لأ قبل ما تدوّر في رحلات. |
| 13.1 | يعني إيه "ابن للي فوقه"؟ | الـ Span الجديد أبوه هو اللي كان مفتوح لحظة ما بدأ (`Activity.Current`). |
| 13.1 | الـ SDK والـ OTLP بيعملوا إيه؟ | الـ SDK بيجمع جوه الخدمة، و OTLP لغة الإرسال، والـ Exporter بيبعت بيها. |
| 13.1 | كل خدمة بتبعت لوحدها؟ | أيوه، والـ Dashboard بيجمّع بالـ `TraceId`. |
| 13.1 | الأرقام بتتحسب في الـ Dashboard؟ | بتتجمّع في الخدمة (لكل خدمة، مش لكل طلب)، والـ Dashboard بيعرض ويحسب النسب. |
| 13.2 | ليه مانشيلش فلتر الـ SQL بدل ما نصلح الكاش؟ | الـ Span هيظهر بس كرحلة لوحده من غير أب، ومعاه ضوضاء Wolverine ترجع. |
| 13.2 | ليه أول طلب فيه Span واحد بس؟ | المنتج كان في Redis (10 دقايق)، فمفيش SQL أصلًا. `FLUSHALL` وجرّب تاني. |
| 13.3 | لو حصل Exception الرحلة بتتكسر؟ | لأ، الـ Span بيتعلّم Error والرحلة بتكمّل. |
| 13.4 | Catalog معلّق ليه مش 3 محاولات؟ | المحاولة الأولى بتاكل الـ Deadline كله (3 ثواني)، فمفيش وقت لمحاولة تانية. |
| 13.4 | الـ Retry بيضاعف الوقت؟ | لما Catalog واقف، P99 بتاع Basket طلع حوالي ثانية (3 محاولات بـ Backoff). |
| 13.4 | 4 طلبات ونعمل Restart، الذاكرة؟ | القفزة من توليد كود Wolverine مع أول رسالة، مش من عدد الطلبات. MiB = 1024×1024. |
| 13.4 | إنترفيو: `BuyerId` كـ Tag؟ | لأ: High Cardinality، والسؤال ده للداتابيز أو اللوجز. |
| 13.5 | الداتا بتتخزن فين بالظبط؟ | الأرقام في Prometheus (ديسك، 7 أيام)، والرحلات واللوجز في الـ Dashboard (ذاكرة). |
| 13.5 | Prometheus بيخزن الأرقام، أمال الـ Dashboard؟ | للتطوير والبص السريع، وبيضيع مع الـ Restart. |
| 13.5 | ليه RESOLVED بعد 5 دقايق؟ | الزيادة بتخرج من نافذة `[5m]`، فالقيمة بترجع 0. |
| 13.5 | إنترفيو: ليه Collector؟ | الخدمات تعرف عنوان واحد، وتغيير الأدوات من غير ما تلمس الخدمات. |
| 13.6 | Aspire أحسن من الدوكر والشركات بتفضّل إيه؟ | للتطوير مريح، بس النشر غالبًا بكونتينرات (compose أو Kubernetes). |
| 13.6 | `AppHost.cs` زي `docker-compose.yml`؟ | أيوه في الفكرة، بس C# وبيشغّل Processes مش كونتينرات. |

## المشاكل اللي قابلتها وحلولها

| # | العَرَض | السبب | الحل |
| --- | --- | --- | --- |
| 1 | `connection reset by peer` من `mcr.microsoft.com` وقت الـ Build. | الشبكة (IPv6). | `docker pull` للصور الأول، وبعدين الـ Build. |
| 2 | Traces SQL كتير جدًا. | استعلامات Wolverine الخلفية. | فلتر `Activity.Current is not null`. |
| 3 | أول طلب من غير Span الـ SQL. | HybridCache بيرمي السياق. | `parent` قبل الكاش و `Activity.Current ??= parent` جواه. |
| 4 | Catalog "معلّق" بيطلّع `Unavailable` ×3. | Catalog كان لسه `stop` مش `pause`. | `docker compose ps` قبل كل تجربة. |
| 5 | رحلات الـ BFF باسم Gateway، وعدد الـ 200 نقص. | `AddObservability("Gateway")` في الـ BFF. | `"WebBff"`. |
| 6 | Grafana من غير Datasource. | الملف اتحفظ `prometheus.yaml.save` (nano). | `mv` للاسم الصح. |
| 7 | Grafana بيعيد التشغيل: `permission denied`. | الملف مش مقروء لمستخدم الكونتينر. | `chmod 644`. |
| 8 | Discord: `Cannot send an empty message`. | اخترنا `Webhook` العام. | نوع `Discord`. |
| 9 | القاعدة بتطلّع خطأ. | `<NAME>` متكتبة حرفيًا. | اسم الرقم الحقيقي من Prometheus. |
| 10 | روابط Discord على 3000. | Grafana مش عارف عنوانه. | `GF_SERVER_ROOT_URL=http://localhost:3001`. |
| 11 | تنبيه `DatasourceNoData` بعد Restart لـ Ordering. | العدّاد اختفى. | (No data) = `Normal`. |
| 12 | Aspire Dashboard في التجربة بيلف ومش بيفتح (websocket 1006). | شهادة التطوير على Linux. | سيبنا التجربة (القرار اتاخد خلاص). |

## الملخص

السيستم بقى بيقولنا فيه مشكلة ولا لأ (Prometheus)، وفين (الرحلات في الـ Dashboard)، وليه (اللوجز مربوطة بالرحلة)، ولو رسالة ماتت بيبعتلنا (Discord).

### الرحلة الكاملة للبيانات

| الخطوة | مين | بيعمل إيه |
| --- | --- | --- |
| 1 | كل خدمة (SDK) | تجمع الـ Spans والأرقام واللوجز. |
| 2 | كل خدمة (Exporter) | تبعت OTLP لـ `otel-collector:4317`. |
| 3 | الـ Collector | يبعت الرحلات واللوجز للـ Dashboard، والأرقام للـ Dashboard و Prometheus. |
| 4 | Prometheus | يخزّن الأرقام 7 أيام، ويحسب القاعدة كل 15 ثانية. |
| 5 | Grafana | يسأل Prometheus كل دقيقة، ولو فيه زيادة في الـ DLQ يبعت لـ Discord. |

### نقاط لازم تفتكرها

1. **الأرقام ثم الرحلة ثم اللوج:** فيه مشكلة؟ فين؟ ليه؟
2. **السياق بيعدّي في `traceparent`** في HTTP و gRPC والرسايل، وأي كود بيرمي السياق (زي `UnsafeQueueUserWorkItem`) بيقطع الرحلة.
3. **OTLP + Collector:** الكود مربوط بمعيار مش بأداة، والأدوات بتتغير من ملف واحد.
4. **الأرقام لكل خدمة مش لكل طلب**، وممنوع Tags قيمها مالهاش آخر.
5. **P99 مش المتوسط**، و 5xx بس هي أخطاء السيرفر.
6. **التنبيه على حاجة محتاجة إنسان**، وفكّر في (No data) لكل قاعدة.

## اختبر نفسك

**نتيجتك في اختبار الموديول: 10 من 10.** الأسئلة اللي اتصححت أثناء الدروس معلّم عليها ⏳.

| # | السؤال | الإجابة |
| --- | --- | --- |
| 1 ⏳ | نبدأ التحقيق بإيه؟ | الأرقام (فيه مشكلة؟)، ثم الرحلة، ثم اللوج. |
| 2 ⏳ | أب الـ Span الجديد مين؟ | الـ Span المفتوح لحظة ما بدأ. |
| 3 | الـ `TraceId` بيعدّي RabbitMQ إزاي؟ | في (Headers) الرسالة (`traceparent`). |
| 4 | ليه فلتر `Activity.Current is not null` على SQL؟ | يشيل استعلامات Wolverine الخلفية. |
| 5 | ليه أول طلب كان من غير Span الـ SQL؟ | الـ Factory بتاعة HybridCache بتشتغل من غير سياق. |
| 6 ⏳ | Exception في خدمة بتكسر الرحلة؟ | لأ، الـ Span بيتعلّم Error. |
| 7 | ليه مش `BuyerId` كـ Tag؟ | High Cardinality. |
| 8 | ليه Collector؟ | الخدمات تعرف عنوان واحد، والأدوات بتتغير من غير نشر. |
| 9 | (No data) لقاعدة الـ DLQ؟ | `Normal`، لأن العدّاد بيظهر بعد أول رسالة ميتة. |
| 10 | ليه مش Aspire AppHost؟ | مصدرين للحقيقة، والـ compose هو اللي بننشر بيه. |

### أسئلة الإنترفيو

1. **إيه الفرق بين Logs و Metrics و Traces، وبتستخدم أنهي إمتى؟**
   - الأرقام بتقول فيه مشكلة وقد إيه، والرحلة بتقول فين، واللوج بيقول ليه.
2. **إزاي الـ Trace بيعدّي بين خدمتين بينهم RabbitMQ؟**
   - الـ (Producer) بيحط `traceparent` في (Headers) الرسالة، والـ (Consumer) بيبدأ Span أبوه اللي في الـ Header.
3. **ليه تحط Collector بين الخدمات والأدوات؟**
   - عنوان واحد، وتغيير أو إضافة أداة من غير نشر الخدمات، ومكان واحد للفلترة والـ Sampling بعدين.
4. **إيه الإشارات الذهبية الأربعة؟ وليه P99 مش المتوسط؟**
   - Traffic و Errors و Latency و Saturation. المتوسط بيخبّي البطء اللي بيحصل لقلة من العملاء.
5. **إيه الـ High Cardinality وليه خطر؟**
   - Tag قيمه كتير جدًا (Id)، كل قيمة = سلسلة أرقام جديدة، فالذاكرة والتخزين بيفرقعوا.

### الأوامر المهمة

```bash
# Open the tools (all bound to 127.0.0.1)
xdg-open http://localhost:18888   # Aspire Dashboard (traces, logs, metrics)
xdg-open http://localhost:9090    # Prometheus (query metrics)
xdg-open http://localhost:3001    # Grafana (alerts)

# Clear Redis so the next request hits SQL
docker compose exec redis redis-cli FLUSHALL

# Simulate Catalog down vs. hung (check state first)
docker compose ps catalog-api
docker compose stop catalog-api     # then: docker compose start catalog-api
docker compose pause catalog-api    # then: docker compose unpause catalog-api

# Memory per container
docker stats --no-stream

# Collector / Grafana problems
docker compose logs otel-collector --tail 50
docker compose logs grafana --tail 50
```

```promql
# Messages moved to the DLQ in the last 5 minutes (the alert query)
sum by (job) (increase(wolverine_dead_letter_queue_Messages_total[5m]))

# Business metric
sum by (order_status) (increase(ordering_orders_completed_total[1h]))
```

## ADR-010: المراقبة بـ OpenTelemetry و Collector و Prometheus و Grafana، ومن غير Aspire AppHost

### الحالة

مقبول · 2026-12-08

### السياق

- كان عندنا لوجز (Serilog) فيها `TraceId` من الموديول 4 بس، والتحقيق في أي مشكلة = `grep` في كذا كونتينر.
- مفيش طريقة نعرف بيها الوقت راح فين في طلب عدّى على 4 خدمات و RabbitMQ، ولا نعرف هل Catalog استلم أمر `ReserveStock` ولا لأ.
- مفيش أرقام مجمّعة (كام طلب فشل؟ قد إيه بطيء؟ الذاكرة قد إيه؟)، ومفيش تنبيه لو رسالة راحت الـ DLQ.
- البوابة والـ BFF من غير Serilog، والطلبات اللي بيرفضوها (401 و 429) ملهاش أي أثر.
- الـ `docker-compose.yml` ناضج، وهو اللي هننشر بيه في الموديول 15.

### القرار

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

### الإصدارات

| الحاجة | الإصدار | الرخصة |
| --- | --- | --- |
| OpenTelemetry.Extensions.Hosting و Exporter.OpenTelemetryProtocol و Instrumentation.AspNetCore و Instrumentation.Http | 1.21.0 (`$(OpenTelemetryVersion)`) | Apache 2.0 |
| OpenTelemetry.Instrumentation.SqlClient | 1.21.0 | Apache 2.0 |
| Serilog.Sinks.OpenTelemetry | 4.3.0 | Apache 2.0 |
| `mcr.microsoft.com/aspire/dashboard` | `latest` | MIT |
| `otel/opentelemetry-collector` | `latest` | Apache 2.0 |
| `prom/prometheus` | `v3` | Apache 2.0 |
| `grafana/grafana` | 13.2.3 | AGPL-3.0 (OSS) |

### اللي مش هنعمله (بقرار)

- **مفيش مخزن دائم للـ Traces واللوجز** (زي Tempo و Loki أو Jaeger): الـ Dashboard في الذاكرة بس. في الموديول 15، كـ Exporter جديد في الـ Collector من غير كود.
- **مفيش Sampling:** بنسجل 100% في التطوير.
- **مفيش أرقام نسخ كاملة للصور** (`latest` و `v3`): في الموديول 15.
- **قواعد التنبيه مش في Git:** تتعمل (Export) ككود في الموديول 15.
- **التنبيه على "حصل" مش "فيه مستني":** مفيش تنبيه على عدد الرسايل القاعدة في الـ DLQ.
- **مفيش `TypeLoadMode.Static` لـ Wolverine:** القفزة في الذاكرة (حوالي 200MB مع أول رسالة) تفضل لحد الموديول 15.
- **مفيش Circuit Breaker:** الأرقام وضحت تمن الـ Retry لما Catalog واقف (P99 ثانية)، بس الحمل الحالي ميستاهلش.
- **مفيش Keep-alive للاتصالات:** البداية الباردة بعد سكون ظهرت في عينة أو اتنين بس، فمش هنصلح من (Trace) واحد.

### البدائل اللي اترفضت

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

### العواقب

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

### المراجع

- OpenTelemetry .NET (Getting started، و Customizing the SDK، و SqlClient Instrumentation)
- OpenTelemetry Collector (OTLP receiver و `otlp_grpc` و `otlp_http` exporters)
- W3C Trace Context
- Prometheus: Using Prometheus as your OpenTelemetry backend
- Grafana Alerting (Contact points، و No data handling)
- Wolverine: Logging and OpenTelemetry، و Metrics
- aspire.dev: Standalone dashboard، و AppHost
- Google: Site Reliability Engineering (Monitoring Distributed Systems، الإشارات الذهبية الأربعة)
