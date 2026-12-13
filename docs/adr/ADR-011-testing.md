# ADR-011: الاختبارات بـ xUnit v3 و Testcontainers و TestJwt وأدوات Wolverine، والعقود بملفات JSON و buf


## الحالة

مقبول · 2026-12-14

## السياق

- مفيش ولا اختبار في الريبو. التأكد من أي تعديل كان يدوي (`docker compose up` و curl والـ Dashboard).
- سيناريوهات زي منبّه الـ Saga (دقيقتين) والرد المتأخر كانت محتاجة توقف خدمة وتستنى.
- Order فيه قواعد DDD، وقاعدة العملة كانت متكررة ومش متطابقة، والـ Bug كان مستخبي.
- الخدمات بتتنشر منفصلة، والرسايل بتعيش في الطوابير والـ Outbox والـ DLQ أطول من الكود، فالـ Shared Contracts لوحده مش كفاية.
- المستخدم بيفضّل أدوات مجانية ومفتوحة المصدر.

## القرار

1. **xUnit v3** (4.0.4) بالمشغّل الجديد: `global.json` فيه `"test": { "runner": "Microsoft.Testing.Platform" }`، ومشاريع الاختبار `OutputType=Exe`. والتشغيل `dotnet test --project ...`.
2. **`Assert` اللي جاية مع xUnit**، من غير FluentAssertions.
3. **مشروعين:** `tests/Ordering.Domain.UnitTests` (من غير Docker)، و `tests/Ordering.API.IntegrationTests` (فولدرات `Health` و `Persistence` و `Orders` و `Messaging` و `Contracts`).
4. **`OrderingApiFactory`:** `WebApplicationFactory<Program>` + `IAsyncLifetime`، و SQL Server من Testcontainers (`mssql/server:2022-latest`، قاعدة `OrderingTests`) عن طريق `ConnectionStrings__DefaultConnection`، و `UseEnvironment("Testing")`، و `Auth:RequireHttpsMetadata=false`، و `RunWolverineInSoloMode()` و `DisableAllExternalWolverineTransports()` و `ApplicationAssembly = typeof(Program).Assembly`.
5. **كونتينر واحد لكل الاختبارات:** `ICollectionFixture` (`OrderingApiCollection`). وكل اختبار يعمل بياناته بأرقام جديدة.
6. **JWT حقيقي:** `TestJwt` (HS256، Issuer `https://test-issuer`، Audience `ecommerce-api`، و `sub` و `roles` و `preferred_username`)، و `Configure<JwtBearerOptions>` يدّي `Configuration` جاهزة بالمفتاح. من غير Fake Authentication Handler.
7. **الرسايل:** `RunMessageAsync` = `TrackActivity().Timeout(30s).InvokeMessageAndWaitAsync`، و `Sent` و `Scheduled` و `Executed`، و `PlayScheduledMessagesAsync` للمنبّه.
8. **عقود الرسايل (Consumer-Driven) في مشروع المستقبل:** لكل رسالة 3 اختبارات بنفس الـ Serializer بتاع Wolverine: `<Message>.snapshot.json` (بيتحدّث بوعي)، و `<Message>.v1.json` (متجمّد، بيتعمل مرة بـ `cp` ومش أوتوماتيك)، واسم الكلاس الكامل.
9. **عقد gRPC:** `buf.yaml` (`version: v2`، `breaking.use: WIRE`) جنب `catalog.proto`، و `buf breaking` مقابل `main`. buf 1.76.0 كأداة سطر أوامر.
10. **تعديلات في الكود جت من الاختبارات:** `Money.NormalizeCurrency` يستخدمه `Order.Create`، و `AddItem` يرفض نفس المنتج بسعر مختلف.
11. **قواعد تطوير العقود:** إضافة اختيارية بس. إعادة تسمية في الكود بـ `JsonPropertyName`، وتغيير المعنى على مراحل، والتغيير الكبير = رسالة `V2`. وفي Protobuf الحذف بـ `reserved` للرقم والاسم.

## الإصدارات

| الحاجة | الإصدار | الرخصة |
| --- | --- | --- |
| xunit.v3 | 4.0.4 | Apache 2.0 |
| Microsoft.AspNetCore.Mvc.Testing | `$(AspNetCoreVersion)` (10.0.14) | MIT |
| Testcontainers.MsSql | 4.17.0 | MIT |
| Microsoft.Bcl.Cryptography (تثبيت أمني) | 10.0.16 | MIT |
| buf CLI | 1.76.0 | Apache 2.0 |

## اللي مش هنعمله (بقرار)

- مفيش اختبارات لـ Catalog و Basket دلوقتي.
- مفيش E2E أوتوماتيك على الـ compose كله.
- مفيش اختبار لـ RabbitMQ نفسه ولا لـ Keycloak والـ Mappers.
- مفيش Pact ولا Pact Broker.
- مفيش Mutation Testing ولا Code Coverage كهدف.
- الاختبارات و buf في GitHub Actions في الموديول 15، مش هنا.

## البدائل اللي اترفضت

| البديل | ليه اترفض |
| --- | --- |
| EF Core InMemory أو SQLite | مش بيشغّل Migrations ولا Indexes ولا RowVersion ولا جداول Wolverine |
| FluentAssertions 8 | رخصة مدفوعة للاستخدام التجاري |
| Fake Authentication Handler | بيتخطى كود الـ JWT كله، فـ `MapInboundClaims` و `roles` مش بيتختبروا |
| تشغيل Keycloak في الاختبارات | بطيء، ومحتاج Realm ومستخدمين، ومش هو اللي بنختبره |
| RabbitMQ حقيقي في Testcontainers | أبطأ، وأدوات Wolverine بتسجّل الرسايل من غيره |
| `Task.Delay` للمنبّه | الاختبار يستنى دقيقتين |
| ملف عقد واحد للاختبارين | لو اتمسح واتعمل من جديد، الاختبارين أخضر والثغرة بتعدّي |
| الملف المتجمّد يتعمل أوتوماتيك | نفس حركة «امسح وشغّل»، فسهل يتعمل من الشكل الجديد بالغلط |
| Pact | لفرق وريبوهات كتير، وعندنا ريبو واحد |
| قواعد buf الافتراضية (أشد) | بتمنع تغيير الأسماء، وده آمن على الشبكة، والـ Compiler بيمسكه في الكود |
| `IClassFixture` لكل كلاس | كونتينر لكل كلاس |

## العواقب

- ✅ قواعد Order والحفظ والصلاحيات والـ Checkout والـ Saga والعقود متحمية، والاختبارات بتمسك الغلط في ثواني.
- ✅ الاختبارات كشفت Bug حقيقي (`"egp"`) وحالة سعر ساكتة.
- ✅ المنبّه والرد المتأخر بيتختبروا من غير انتظار.
- ✅ أي تعديل بيكسر في شكل رسالة أو في `catalog.proto` بيتمسك قبل الـ Merge.
- ⚠️ اختبارات التكامل محتاجة Docker، وأول تشغيل أبطأ (SQL Server وتوليد كود Wolverine).
- ⚠️ `Environment.SetEnvironmentVariable` بيأثر على البرنامج كله، وده تمام مع مصنع واحد بس.
- ⚠️ شكل `TestJwt` لازم يفضل مطابق لتوكن Keycloak.
- ⚠️ ملفات الـ snapshot محتاجة تحديث يدوي مع كل إضافة.

## المراجع

- xUnit.net v3 (Getting started، و Microsoft Testing Platform)
- Microsoft Learn: Integration tests in ASP.NET Core
- Testcontainers for .NET (MsSql module)
- Wolverine: Testing، و Tracked Sessions، و Sagas (Timeout messages)
- buf: Breaking change detection
- Protocol Buffers Language Guide (Updating a message type، و Reserved fields)
- Martin Fowler: The Practical Test Pyramid، و Contract Test
- Pact: Consumer-Driven Contracts
- OWASP API Security Top 10 (API1: BOLA)
