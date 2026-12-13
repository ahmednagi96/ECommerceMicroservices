# الموديول 14: الاختبارات (Testing)

Dec 14, 2026 · @Ahmed Nagi

## المقدمة

الموديول ده حوّل التجربة اليدوية (`docker compose up` و curl والـ Dashboard) لاختبارات بتتشغّل بأمر واحد في ثواني، وبتمسك الغلط قبل ما يوصل للإنتاج. وفي الطريق، الاختبارات كشفت **(Bug) حقيقي** في `Order.Create`.

مكانه في الكورس: **المرحلة الخامسة**، بعد الموديول 13 (المراقبة)، وقبل الموديول 15 (CI/CD). النتيجة في الاختبار: **9 من 10**. القرارات في **ADR-011**.

**المشكلة في المشروع قبل الموديول:**

1. مفيش ولا اختبار في الريبو. التأكد إن الكود شغال كان كله بإيدك.
2. أي تعديل (زي شيل `EnableRetryOnFailure` في 11، أو تغيير الكاش في 13) ممكن يكسر حاجة قديمة من غير ما حد ياخد باله.
3. حالات زي منبّه الـ (Saga) (دقيقتين) والرد المتأخر كانت محتاجة توقف خدمة وتستنى.
4. مفيش حاجة بتمنع حد يغيّر شكل رسالة أو عقد (gRPC) بطريقة تكسر خدمة تانية.

**خريطة الدروس:**

| الدرس | الموضوع |
| --- | --- |
| 14.1 | ليه اختبارات؟ والهرم في المايكروسيرفس، و (xUnit v3)، و `[Fact]` و `[Theory]`. |
| 14.2 | اختبار يكشف (Bug) العملة "egp" ويصلّحه، وباقي قواعد (Order). |
| 14.3 | اختبار تكامل بـ (WebApplicationFactory) و (Testcontainers)، والحفظ والقراية من قاعدة حقيقية. |
| 14.4 | (Endpoints) محمية بـ (JWT) من غير (Keycloak)، وحماية (IDOR) والأدمن. |
| 14.5 | اختبار استقبال الـ (Checkout) والـ (Saga) بأدوات (Wolverine)، والمنبّه في ثانية. |
| 14.6 | اختبارات العقود: شكل رسايل (RabbitMQ)، وعقد (gRPC) بـ (buf). |
| 14.7 | الاختبار، و ADR-011، والملف ده. |

**المشاريع الجديدة:** `tests/Ordering.Domain.UnitTests` و `tests/Ordering.API.IntegrationTests`، و `global.json` في جذر الريبو، و `buf.yaml` جنب `catalog.proto`.

**المراجع:** توثيق xUnit v3، و Microsoft Learn (Integration tests in ASP.NET Core)، و Testcontainers for .NET، و Wolverine (Testing و Tracked Sessions و Sagas)، و buf (Breaking change detection)، و Protocol Buffers Language Guide، و Martin Fowler (Test Pyramid و Contract Test)، و Pact (Consumer-Driven Contracts).

## 14.1: ليه اختبارات؟ والهرم

**الـ (curl) بيثبت إن الكود شغال مرة واحدة، والاختبار بيثبت إنه لسه شغال بعد كل تعديل.** عندنا حوالي 15 سيناريو (Checkout، ورفض، ومنبّه، وتعويض، وإلغاء…). تجربتهم بإيدك بعد كل تعديل = نص ساعة، ومحدش بيعملها. والاختبار بيشتغل في (GitHub Actions) قبل أي نشر (الموديول 15).

⚠️ «طلبات كتير» ده نوع تاني اسمه (Load Testing) بأدوات زي k6. إحنا هنا بنسأل «لسه شغال صح؟»، مش «هيستحمل كام؟».

### زي Laravel

| في Laravel | عندنا |
| --- | --- |
| PHPUnit أو Pest | xUnit v3 |
| `php artisan test` | `dotnet test --project ...` |
| `tests/Unit` | `Ordering.Domain.UnitTests` |
| `$this->postJson()` | (WebApplicationFactory) |
| `RefreshDatabase` | (Testcontainers): SQL Server حقيقي |
| `actingAs($user)` | `CreateClientAs(userId, roles)` |
| `Queue::fake()` | `TrackActivity()` في Wolverine |

### الهرم في مشروعنا

| النوع | بيختبر إيه عندنا | السرعة | العدد |
| --- | --- | --- | --- |
| من الأول للآخر (E2E) | النظام كله بـ compose | بطيء جدًا | شبه مفيش (يدوي) |
| العقود (Contract) | شكل الرسايل و `catalog.proto` | سريع | قليل |
| التكامل (Integration) | خدمة واحدة + SQL Server حقيقي | متوسط | متوسط (شبكة الأمان الأساسية) |
| الوحدة (Unit) | قواعد (Order) و (Money) | سريع جدًا | كتير |

**الجديد في المايكروسيرفس هو اختبارات العقود**، لأن كل خدمة بتتنشر لوحدها.

### الإعداد

- `global.json` في الجذر: `{"test": {"runner": "Microsoft.Testing.Platform"}}` عشان `dotnet test` في .NET 10 يستخدم المشغّل الجديد.
- مشروع الاختبار `OutputType=Exe` (في xUnit v3 الاختبار برنامج بيشغّل نفسه)، و `<Using Include="Xunit" />`.
- `Assert` اللي جاية مع xUnit بدل FluentAssertions (نسخة 8 بقت مدفوعة للاستخدام التجاري).

### Fact و Theory

|  | `[Fact]` | `[Theory]` + `[InlineData]` |
| --- | --- | --- |
| معناه | حالة واحدة ثابتة. | نفس القاعدة بمدخلات كتير، وكل سطر اختبار منفصل. |
| إمتى | قاعدة واحدة واضحة. | عملة فاضية، ومسافات، وحرفين، و 4 حروف. |

- قاعدة جديدة في المعنى = اختبار جديد باسم جديد، حتى لو الكود شبه بعض (`-1` للمبلغ مش مكانه في (Theory) العملة).
- الـ (Attributes) مش بتقبل `decimal`، فمفيش `[InlineData(5.5m)]`.
- شكل كل اختبار: (Arrange) ثم (Act) ثم (Assert)، والاسم `Method_Scenario_Expected`.

```csharp
[Theory]
[InlineData("")]
[InlineData("   ")]
[InlineData("EG")]
[InlineData("EGPX")]
public void Of_InvalidCurrency_Throws(string currency)
{
    Assert.Throws<DomainException>(() => Money.Of(10, currency));
}
```

**التجربة:** شيلنا شرط `_items.Count == 0` من `Confirm()`، فاختبار `Confirm_EmptyOrder_Throws` بقى أحمر في ثانية.

## 14.2: اختبار يمسك غلط حقيقي

### الـ Bug

`Money.Of` بيحوّل العملة لحروف كبيرة، و `Order.Create` كان بيخزّنها زي ما هي.

| الخطوة | اللي بيحصل |
| --- | --- |
| 1 | الحدث جاي بعملة `"egp"`. |
| 2 | `Order.Create` بيخزّن `"egp"`. |
| 3 | `Money.Of` بيحوّلها `"EGP"`. |
| 4 | `AddItem` بيقارن `"EGP"` بـ `"egp"`، فـ (DomainException)، والرسالة تروح الـ DLQ. |

الغلط كان مستخبي لأن Basket باعت `"EGP"` ثابتة.

### أحمر الأول، بعدين أخضر

1. نكتب الاختبار اللي بيوصف السلوك الصح.
2. نشوفه أحمر، فنتأكد إن الغلط موجود **وإن الاختبار نفسه قادر يمسكه**. اختبار عمره ما فشل ممكن يكون مش بيختبر حاجة.
3. نصلّح أقل حاجة.
4. نشوفه أخضر، ويفضل حارس للأبد.

التصليح: القاعدة في مكان واحد، `Money.NormalizeCurrency`، و `Order.Create` بيستخدمها. وفايدة زيادة: `Create` بقى يرفض `""` و `"EG"` من أول لحظة.

```csharp
public static string NormalizeCurrency(string currency)
{
    if (string.IsNullOrWhiteSpace(currency) || currency.Length != 3)
        throw new DomainException("Currency must be a 3-letter code (e.g. EGP).");

    return currency.ToUpperInvariant();
}
```

### أنواع الاختبارات حسب السبب

|  | (Regression Test) | (Characterization Test) |
| --- | --- | --- |
| إمتى | بعد ما تلاقي (Bug) وتصلّحه. | عايز تفهم أو تثبّت سلوك موجود. |
| بيسأل | «الغلط رجع تاني؟» | «السلوك الحالي اتغير؟» |
| مثال | `Create_LowercaseCurrency_IsNormalized` | اختبار السعرين لما الكود خد أول سعر. |

⚠️ تغيير الرقم المتوقع عشان الاختبار يبقى أخضر مسموح **بس** لو قررت إن السلوك صح، وساعتها الاسم يوصفه (`..._KeepsFirstPrice`).

### باقي قواعد Order

| القاعدة | الاختبار |
| --- | --- |
| نفس المنتج مرتين يتدمج. | `AddItem_SameProductTwice_MergesQuantity` |
| نفس المنتج بسعر مختلف يترفض. | `AddItem_SameProductWithDifferentPrice_Throws` |
| الكمية أكبر من صفر. | `AddItem_NonPositiveQuantity_Throws` |
| مفيش تعديل بعد التأكيد. | `AddItem_AfterConfirm_Throws` |
| مفيش تأكيد مرتين. | `Confirm_Twice_Throws` |
| الإلغاء بيعمل حدث. | `Cancel_PendingOrder_RaisesCancelledEvent` |
| الإلغاء مرتين = حدث واحد. | `Cancel_Twice_RaisesOnlyOneEvent` (الـ Saga بتلغي من 3 أماكن) |

**قرار:** `AddItem` بقى يرمي (DomainException) لو نفس المنتج جه بسعر تاني، بدل ما ياخد أول سعر من غير ما حد يعرف. Basket عنده (Unique Index) على `(ShoppingCartId, ProductId)` من الموديول 8، بس (Order) لازم يحمي قواعده لوحده.

**مش بنختبر إلغاء طلب (Shipped):** مفيش `Ship()`، ومينفعش (Reflection) عشان نغيّر `Status` بالعافية: بيختبر حالة مستحيلة، وبيتكسر مع أي إعادة ترتيب.

## 14.3: اختبار تكامل بقاعدة حقيقية

**(WebApplicationFactory)** بيشغّل `Program.cs` بتاع Ordering.API جوه الاختبار، و **(Testcontainers)** بيقوّم SQL Server حقيقي ويمسحه في الآخر (ومعاه كونتينر صغير اسمه ryuk بينضّف لو الاختبار وقع).

**ليه مش InMemory؟** مش بيشغّل الـ (Migrations)، ولا الـ (Unique Index)، ولا الـ (RowVersion)، ولا جداول Wolverine. هتختبر نظام مش بتاعك.

### الحاجات اللي بنغيّرها للاختبار

| المشكلة | الحل |
| --- | --- |
| محتاج SQL Server. | `MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest")` |
| `LocalEnvLoader` ممكن يوصّل بقاعدتك. | `ConnectionStrings__DefaultConnection` كـ (Environment Variable)، و `InitialCatalog = "OrderingTests"`. |
| Wolverine هيتصل بـ RabbitMQ (وممكن يسحب رسايل حقيقية). | `DisableAllExternalWolverineTransports()` |
| Wolverine بطيء في البداية. | `RunWolverineInSoloMode()` |
| في xUnit v3 مشروع الاختبار هو البرنامج الأساسي. | `ApplicationAssembly = typeof(Program).Assembly` |
| الـ Seeder و Swagger. | `UseEnvironment("Testing")` |
| JWT بيطلب https. | `Auth:RequireHttpsMetadata = false` |

`Program` بقى `public` لوحده في .NET 10، فمش محتاج `public partial class Program {}`.

### Class و Collection Fixture

|  | `IClassFixture<T>` | `ICollectionFixture<T>` |
| --- | --- | --- |
| نسخة واحدة لكل | كلاس | مجموعة كلاسات |
| عندنا | كونتينر لكل كلاس (بطيء) | كونتينر واحد لكل الاختبارات |
| التشغيل | الكلاسات ممكن تشتغل مع بعض | اللي في نفس المجموعة ورا بعض |

```csharp
[CollectionDefinition(nameof(OrderingApiCollection))]
public class OrderingApiCollection : ICollectionFixture<OrderingApiFactory>;
```

### الحفظ والقراية

- احفظ بـ (Scope)، واقرا بـ (Scope) **جديد**. نفس الـ (Scope) بيرجّع نفس الـ (Object) من الـ (Change Tracker)، فالقاعدة متختبرتش.
- `Assert.NotSame(order, loaded)` حارس على الاختبار نفسه.
- `Address` و `Money` (records) بيتقارنوا بالقيمة كلها مرة واحدة.
- اختبار تاني: طلبين بنفس `CheckoutId` يترفضوا بـ `DbUpdateException` (الـ Unique Index).

**القاعدة مشتركة بين الاختبارات:** كل اختبار يعمل بياناته بأرقام جديدة (`Guid.NewGuid()`، أو `null` لأن الـ Index بيتجاهله)، ومايفترضش إن القاعدة فاضية. رقم ثابت = اختبار (Flaky) بيفشل حسب الترتيب.

## 14.4: JWT من غير Keycloak

**بنعمل توكن (JWT) حقيقي في الاختبار، والخدمة تتحقق منه بنفس كود الإنتاج.** الحاجة الوحيدة اللي بتتغير هي مكان المفتاح.

|  | الإنتاج | الاختبار |
| --- | --- | --- |
| مين بيعمل التوكن | Keycloak | `TestJwt` |
| التوقيع | RS256 (مفتاح خاص) | HS256 (Secret مشترك، زي المونوليث) |
| المفتاح منين | `MetadataAddress` | `o.Configuration` في المصنع |
| الـ Claims | `sub` و `roles` و `preferred_username` | نفس الأسماء بالظبط |

```csharp
services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, o =>
{
    o.Configuration = new OpenIdConnectConfiguration { Issuer = TestJwt.Issuer };
    o.Configuration.SigningKeys.Add(TestJwt.SigningKey);
});
```

**ليه مش (Fake Authentication Handler)؟** مفيش توكن أصلًا: بيدّي الـ Controller مستخدم جاهز، فكود `AddJwtAuthentication` مش بيشتغل. لو حد شال `MapInboundClaims = false`، الـ Fake يفضل أخضر والإنتاج يقع، وطريقتنا تبقى حمرا.

### الاختبارات

| الحالة | المتوقع |
| --- | --- |
| من غير توكن | 401 |
| `GetMine` | طلبات صاحب التوكن بس (من `sub`) |
| صاحب الطلب بيلغي | 204، والطلب (Cancelled) في القاعدة |
| مستخدم تاني بيلغي (IDOR) | 404، والطلب لسه (Pending) في القاعدة |
| طلب مش بتاعك وطلب مش موجود | نفس الـ Status ونفس الـ Title |
| أدمن (`roles: customer, admin`) | 204 لأي طلب |

- بنبص في القاعدة بعد الـ 404: الـ 404 بيقول الخدمة **ردّت** صح، والقاعدة بتقول **عملت** صح.
- 409 مش متختبر: محتاج طلب (Shipped).

**التجارب:** توكن متوقّع بمفتاح تاني رجّع 401. و `CanAccess => true` وقّع اختبارين الـ IDOR.

## 14.5: الرسايل والـ Saga

**Wolverine بيسجّل كل اللي بيحصل وإحنا بنشغّل رسالة**، فبنسلّم الرسالة للـ Handler مباشرة ونسأل: إيه اللي اتبعت، وإيه اللي اتجدول، وإيه اللي اتغير في القاعدة.

```csharp
public Task<ITrackedSession> RunMessageAsync(object message) =>
    Services.GetRequiredService<IHost>()
        .TrackActivity()
        .Timeout(TimeSpan.FromSeconds(30))   // first run compiles handlers
        .InvokeMessageAndWaitAsync(message);
```

| في الـ Session | فيه إيه |
| --- | --- |
| `Sent` | الرسايل اللي اتبعتت (حتى والـ Broker مقفول) |
| `Scheduled` | الرسايل المتجدولة لبعدين (المنبّه) |
| `Executed` | الرسايل اللي اتنفذت فعلًا |

### الـ Checkout

- رسالة واحدة = طلب (Pending) + سطر (OrderSaga) + `ReserveStockCommand` + منبّه `ReserveStockTimeout`، وكلهم لنفس الـ OrderId.
- نفس الرسالة مرتين = طلب واحد، والمرة التانية مبتبعتش حاجة.
- **طبقتين حماية:** `AnyAsync` في الكود (بهدوء)، والـ Unique Index (بيرفض، فالرسالة تروح الـ DLQ ويرن Discord). لما شيلنا الأولى، الاختبار وقع بـ (Duplicate Key).

### الـ Saga

| الحالة | المتوقع |
| --- | --- |
| Catalog حجز | (Confirmed)، والـ Saga اتمسحت، ومفيش `ReleaseStock` |
| Catalog رفض | (Cancelled)، والـ Saga اتمسحت |
| المنبّه رن | (Cancelled)، والـ Saga اتمسحت |
| «حجزت» وصلت بعد المنبّه (`NotFound`) | `ReleaseStockCommand` |
| العميل لغى والـ Saga لسه موجودة، و«حجزت» وصلت (`Handle`) | `ReleaseStockCommand` (كتبته بنفسك) |

**آلة الزمن:** `checkoutSession.PlayScheduledMessagesAsync(...)` بيشغّل المنبّه فورًا. لازم على الـ Session اللي **شافت** المنبّه وهو بيتجدول.

**التجربة:** شيلنا `MarkCompleted()` من المنبّه، فسطر الـ Saga فضل في القاعدة والاختبار وقع.

## 14.6: اختبارات العقود

**العقد الحقيقي مش كلاس C#، العقد هو اللي ماشي على الشبكة.** الـ Compiler بيحمي الكود، بس الخدمات بتتنشر منفصلة، والرسايل بتعيش في الطوابير والـ Outbox والـ DLQ أطول من الكود.

### رسايل RabbitMQ

| الملف / الاختبار | بيسأل | بيتعدل؟ |
| --- | --- | --- |
| `BasketCheckedOut.snapshot.json` | «شكل اللي بنكتبه النهارده اتغير؟» | أيوه، لما تضيف حقل بوعي (امسحه وشغّل) |
| `BasketCheckedOut.v1.json` | «رسالة قديمة لسه بتتقري؟» | **أبدًا** (اتعمل مرة بـ `cp`) |
| `TypeName_IsStable` | «اسم الرسالة لسه زي ما هو؟» (Wolverine بيوجّه بالاسم الكامل) | — |

- بنستخدم نفس الـ Serializer بتاع Wolverine: `IWolverineRuntime.Options.DefaultSerializer`.
- الـ `Id` والوقت ثابتين في الرسالة، عشان الـ JSON يطابق كل مرة.
- الـ Snapshots جنب الكود (`[CallerFilePath]`)، مش في `bin/`.
- نفس الشغل لـ `StockReservationFailed` (كتبته بنفسك).

| التعديل | snapshot | v1 | المعنى |
| --- | --- | --- | --- |
| حقل اختياري جديد | 🔴 | 🟢 | آمن، حدّث الـ snapshot بس |
| تغيير اسم حقل | 🔴 | 🔴 | ممنوع |
| تغيير اسم + تحديث الـ snapshot | 🟢 | 🔴 | ممنوع، ومحدش يقدر يخبّيه |

**لو لازم تغيّر:**

1. اسم أحلى في الكود بس: `[property: JsonPropertyName("BuyerId")] string CustomerId`.
2. معنى جديد: ضيف الحقل جنب القديم، والمستقبل يقرا `CustomerId ?? BuyerId`، واستنى، وبعدين شيل القديم و `v2.json` جديد.
3. تغيير كبير: رسالة جديدة `...V2`، والاتنين شغالين لفترة.

**الحقل الجديد لازم يكون اختياري**، لأن الرسايل القديمة مش فيها.

### عقد gRPC

|  | رسايل RabbitMQ (JSON) | gRPC (Protobuf) |
| --- | --- | --- |
| بيمشي على الشبكة | الاسم | الرقم |
| تغيير الاسم | ❌ | ✅ |
| تغيير الرقم أو النوع | ❌ | ❌ |
| حذف حقل | ❌ | ⚠️ بس مع `reserved` للرقم والاسم |

`buf` أداة سطر أوامر (ملف واحد في `~/.local/bin`)، بتقارن الـ proto الحالي بنسخة `main` في Git. و `buf.yaml` إعداداتها: `version: v2` هو شكل الملف بتاعهم، و `use: WIRE` معناها «امنع بس اللي بيكسر الشبكة» (الافتراضي أشد وبيمنع تغيير الأسماء).

```yaml
version: v2
breaking:
  use:
    - WIRE
```

```bash
buf breaking src/Services/Catalog/Catalog.API/Protos \
  --against '.git#branch=main,subdir=src/Services/Catalog/Catalog.API/Protos'
```

| التجربة | النتيجة |
| --- | --- |
| `DecimalValue price = 3` بقى `string` | ❌ النوع اتغير |
| مسح `price_version = 4` | ❌ اتمسح ومش `reserved` |
| مسحه مع `reserved 4;` و `reserved "price_version";` | ✅ |
| `name` بقى `title` بنفس الرقم | ✅ (والـ Build في الكود هو اللي يزعّل) |

**ليه مش Pact؟** فكرته فرق كتير وريبوهات منفصلة وسيرفر وسيط (Pact Broker). إحنا ريبو واحد، فملفات JSON في الريبو كفاية. والاختبارات في Ordering لأنه المستقبل (Consumer-Driven).

## أسئلتك وإجاباتها

| الدرس | سؤالك | الإجابة باختصار |
| --- | --- | --- |
| 14.1 | ليه أكتب كود اختبار وأنا جربت بـ curl 3 مرات؟ | الـ curl بيختبر اللي غيرته النهارده بس. الاختبار بيعيد كل السيناريوهات القديمة بعد كل تعديل في ثواني، وبيشتغل في الـ CI. |
| 14.1 | الاختبار المفروض يبقى لطلبات كتير؟ | ده (Load Testing)، نوع تاني بأدوات زي k6. |
| 14.1 | مينفعش أحط `-1` كسطر في (Theory) العملة؟ | لأ: الباراميتر هو العملة مش المبلغ، ودي قاعدة تانية في المعنى. قاعدة جديدة = اختبار جديد. |
| 14.2 | إيه اللي هيحصل لو العملة جت `"egp"`؟ | `AddItem` يرمي (DomainException)، فالرسالة تروح الـ DLQ والطلب ميتعملش. (اكتشفتها بنفسك وجربتها). |
| 14.2 | ليه نشوف الاختبار أحمر الأول؟ | يثبت إن الغلط موجود، **وإن الاختبار نفسه قادر يمسكه**. اختبار عمره ما فشل ممكن يكون مكتوب غلط. |
| 14.2 | السعرين المختلفين: الكود بياخد أول سعر، وده صح؟ | الطلب بيتعمل وقت الـ Checkout نفسه، فمفيش خطوة بعده تراجع السعر. القرار: يرمي (DomainException). |
| 14.2 | Basket عنده (Unique Index) على `(ShoppingCartId, ProductId)` | صح (من موديول 8)، والخطة كانت قديمة. بس (Order) لازم يحمي قواعده لوحده، فالتعديل فضل. |
| 14.2 | إنترفيو: ليه مش Reflection لحالة مش ممكن نوصلها؟ | بيختبر حالة مستحيلة، وبيتربط بالتفاصيل الداخلية، فبيتكسر مع أي إعادة ترتيب وبيدّي ثقة كدابة. |
| 14.3 | ليه `IClassFixture` بدل `new` في كل اختبار؟ | كونتينر واحد للكلاس بدل واحد لكل اختبار. SQL Server بياخد 15–30 ثانية يقوم. |
| 14.3 | إنترفيو: ليه Testcontainers مش InMemory؟ | InMemory مش قاعدة حقيقية: مفيش Migrations ولا Unique Index ولا RowVersion. |
| 14.3 | ليه أول اختبار حفظ من غير `CheckoutId`؟ | القاعدة مشتركة. `null` بيتجاهله الـ Index، و `Guid.NewGuid()` مستحيل يتكرر. رقم ثابت = اختبار (Flaky). |
| 14.3 | ليه قرينا بـ (Scope) جديد؟ | نفس الـ (Scope) بيرجّع الـ (Object) من الذاكرة، فالقاعدة متختبرتش. |
| 14.3 | فرق `IClassFixture` و `ICollectionFixture`؟ | نسخة لكل كلاس، أو نسخة لكل مجموعة كلاسات بتشتغل ورا بعض. وفيه (Assembly Fixture) للمشروع كله. |
| 14.4 | ليه فولدر `Orders` ومش `Persistence`؟ | كل فولدر طبقة: `Persistence` بيكلم الـ Repository مباشرة، و `Orders` بيكلم الـ API بـ HTTP زي العميل. |
| 14.4 | لو شلنا `Configure<JwtBearerOptions>`؟ | الخدمة هتجيب مفاتيح Keycloak (أو متلاقيش)، والتوكن بتاعنا مش متوقّع بيها والـ Issuer مختلف، فـ 401. والاختبار يبقى معتمد على Keycloak شغال ولا لأ. |
| 14.4 | عيب الـ (Fake Handler)؟ | مفيش توكن أصلًا. بيختبر الـ Controller **لو** المستخدم وصل، مش **إزاي** وصل. |
| 14.4 | `NewUser()` ثابت ولا بيتغير؟ | ميثود (`=>`)، فبتعمل `Guid` جديد كل مرة. لو كانت `static readonly` كانت هتتحسب مرة واحدة. |
| 14.4 | ليه بصينا في القاعدة بعد الـ 404؟ | الـ 404 بيقول إنها **ردّت** صح، والقاعدة بتقول إنها **عملت** صح. |
| 14.4 | إنترفيو: IDOR وليه 404 مش 403؟ | (BOLA) رقم 1 في OWASP API. الـ 403 بيقول إن الطلب موجود، فده تسريب معلومة. التوكن بيقول «إنت مين»، و `CanAccess` بيسأل «دي بتاعتك؟». |
| 14.5 | ليه المنبّه في `Scheduled` مش `Sent`؟ | لسه محصلش، متسجّل إنه هيحصل بعد دقيقتين. |
| 14.5 | إنترفيو: إزاي تختبر Handler بيبعت لخدمات تانية؟ | اقفل الـ Broker، وسلّم الرسالة للـ Handler، واتأكد من الرسايل الخارجة واللي اتغير في القاعدة. (MassTransit Test Harness و `Queue::fake()` نفس الفكرة). |
| 14.5 | ليه `PlayScheduledMessagesAsync` على Session الـ Checkout؟ | الـ Session مش بتعرف غير اللي شافته، واللي شافت المنبّه وهو بيتجدول هي دي. |
| 14.5 | إنترفيو: Timeout بعد ساعات؟ | متستناش الوقت، تحكّم فيه: شغّل المتجدول فورًا، أو `TimeProvider` و `FakeTimeProvider`. |
| 14.6 | ليه اختبارين لو بيقروا نفس الملف؟ | كشفت ضعف حقيقي: لو حد مسح الملف وعمله من جديد، الاتنين أخضر. الحل: ملف `snapshot` بيتحدّث، وملف `v1` متجمّد للأبد. |
| 14.6 | إضافة حقل هتفشّل الاختبار الأول؟ | أيوه عن قصد، عشان تقف وتفكر. والتاني أخضر، فالتعديل آمن. |
| 14.6 | أعمل الملف المتجمّد لوحده في الكود؟ | لأ: لو حد مسحه، هيتعمل من الشكل الجديد والثغرة ترجع. والكود كان فيه غلطتين (بيشيك على ملف ويكتب في التاني، واسم واحد لكل الرسايل). |
| 14.6 | `v1` مش موجود، هيقرا منين؟ | بيتعمل بـ `cp` بعد أول تشغيل. أول مرة الاتنين يفشلوا، وده متوقع. |
| 14.6 | لو عايز أغيّر `BuyerId` فعلًا؟ | `JsonPropertyName` للاسم بس، أو مراحل (الاتنين جنب بعض)، أو رسالة `V2`. |
| 14.6 | ليه الـ Shared Contracts مش كفاية؟ | الخدمات بتتنشر منفصلة في الاتجاهين، والرسايل القديمة بتفضل في الطوابير والـ DLQ. |
| 14.6 | إنترفيو: Consumer-Driven Contract؟ | المستقبل بيحدد اللي محتاجه، والمرسل بيتختبر إنه لسه بيدّيه. Pact لريبوهات وفرق كتير، والأبسط لريبو واحد. |
| 14.6 | buf ده إيه؟ وهيعمل إيه على جهازي؟ | أداة سطر أوامر (ملف واحد)، مش مكتبة ولا طريقة كتابة. (Protobuf) هي الصيغة. |
| 14.6 | `buf.yaml` و `v2` و `WIRE`؟ | ملف إعدادات. `v2` = شكل الملف عند buf (ملوش علاقة بـ `catalog.v1`). و `WIRE` بيسمح بتغيير الأسماء. |
| 14.6 | تغيير الاسم في gRPC آمن ليه؟ | الشبكة بتنقل الرقم. والـ Compiler مش هو اللي بيحمينا بين خدمات بتتنشر منفصلة، اخترنا gRPC للسرعة والعقد. |
| 14.6 | إنترفيو: `reserved`؟ | بيقفل الرقم والاسم للأبد. من غيره، حقل جديد بنفس الرقم يتقري كأنه القديم. |
| 14.7 | السؤال 3 (Characterization) | المصطلح اتذكر مرة واحدة بس في 14.2. اتشرح بجدول (Regression مقابل Characterization). |

## المشاكل اللي قابلتها وحلولها

| # | العَرَض | السبب | الحل |
| --- | --- | --- | --- |
| 1 | `NU1903` على `Microsoft.Bcl.Cryptography` 10.0.2 في كل المشاريع، والـ Build وقف. | ثغرة خطيرة جديدة (GHSA-jhxf-6qff-p2jg) في مكتبة جاية بشكل غير مباشر، و `NU1903` = Error من الموديول 4. | تثبيت `10.0.16` في `Directory.Packages.props` (جزء الـ Security pins)، لأن `CentralPackageTransitivePinningEnabled = true`. Commit لوحده. |
| 2 | (Bug) العملة `"egp"`. | القاعدة في (Money) بس، و (Order) مش ماشي عليها. | `Money.NormalizeCurrency` في مكان واحد، و (Regression Test). |
| 3 | (Order) بياخد أول سعر لنفس المنتج من غير ما حد يعرف. | `AddItem` بيزوّد الكمية بس. | (DomainException) لو السعر مختلف. |
| 4 | اختبار الحفظ ممكن ينجح والـ Mapping بايظ. | نفس الـ (Scope) بيرجّع الـ (Object) من الذاكرة. | (Scope) جديد للقراية + `Assert.NotSame`. |
| 5 | كل كلاس اختبار بيقوّم كونتينر لوحده. | `IClassFixture`. | `ICollectionFixture` و `[Collection]`. |
| 6 | ملف عقد واحد بيخلي الاختبارين أخضر حتى لو اتمسح واتعمل من جديد. | التصميم الأول (كشفته إنت). | `snapshot` بيتحدّث، و `v1` متجمّد بـ `cp` ومتعملش أوتوماتيك. |
| 7 | معلومة قديمة في خطة الكورس: «مفيش Unique Index في Basket». | الخطة متحدّثتش بعد الموديول 8. | اتشالت من الثغرات المفتوحة. الكود هو المرجع قبل الخطة. |

## الملخص

كل مسار مهم في Ordering بقى متحمي باختبار بيشتغل في ثواني: قواعد (Order)، والحفظ في SQL Server حقيقي، والصلاحيات، والـ Checkout، والـ Saga بنهاياتها الخمسة، وشكل الرسايل، وعقد gRPC.

### مين بيختبر إيه

| المشروع / الأداة | بيختبر | محتاج Docker؟ |
| --- | --- | --- |
| `Ordering.Domain.UnitTests` | `OrderTests` و `MoneyTests` | لأ |
| `Ordering.API.IntegrationTests/Health` | الخدمة قامت والـ Migrations اشتغلت (`/health/ready`) | أيوه |
| `.../Persistence` | الـ Mapping والـ Unique Index على `CheckoutId` | أيوه |
| `.../Orders` | 401، و `GetMine`، والإلغاء (صاحبه و IDOR والأدمن) | أيوه |
| `.../Messaging` | `BasketCheckedOutHandler` و `OrderSaga` | أيوه |
| `.../Contracts` | شكل `BasketCheckedOut` و `StockReservationFailed` واسمهم | أيوه (بيستخدم المصنع) |
| `buf breaking` | `catalog.proto` مقابل `main` | لأ |

### نقاط لازم تفتكرها

1. **الاختبار بيحرس بكرة مش النهارده.** الـ curl مرة، والاختبار بعد كل تعديل.
2. **أحمر الأول، بعدين أخضر.** اختبار عمره ما فشل ممكن يكون مش بيختبر حاجة.
3. **اختبر على النظام الحقيقي:** SQL Server حقيقي، وتوكن JWT حقيقي، ونفس الـ Serializer بتاع Wolverine.
4. **العزل:** الـ Broker مقفول، وكل اختبار يعمل بياناته بأرقام جديدة.
5. **متستناش الوقت، تحكّم فيه** (`PlayScheduledMessagesAsync`).
6. **العقد = اللي ماشي على الشبكة.** في JSON الاسم، وفي Protobuf الرقم. والتعديل الآمن إضافة اختيارية بس.

### الثغرات المفتوحة بعد الموديول

- ⚠️ مفيش اختبارات لـ Catalog و Basket (بنفس الطريقة لما نحتاج).
- ⚠️ الاختبارات و `buf breaking` بيشتغلوا بإيدك. في الموديول 15 في GitHub Actions على كل Pull Request.
- ⚠️ مش بنختبر RabbitMQ نفسه (الـ Exchanges والطوابير) ولا Keycloak والـ Mappers. ده للتجربة اليدوية أو (E2E).
- ⚠️ 409 في الإلغاء وإلغاء طلب (Shipped) مش متختبرين لحد ما يبقى فيه `Ship()`.
- ⚠️ عقود الرسايل اللي Ordering **بيبعتها** (`ReserveStockCommand` و `ReleaseStockCommand`) مكانها اختبارات في Catalog لأنه المستقبل.

## اختبر نفسك

**نتيجتك في اختبار الموديول: 9 من 10.** السؤال اللي غلطت فيه معلّم عليه ❌.

| # | السؤال | الإجابة |
| --- | --- | --- |
| 1 | الـ Migrations و Address و Money بيتحفظوا صح: أنهي نوع؟ | (Integration) بـ WebApplicationFactory و Testcontainers. |
| 2 | لقيت Bug، الترتيب الصح؟ | اختبار أحمر الأول، بعدين تصليح، بعدين أخضر. |
| 3 ❌ | غيّرت الرقم المتوقع لـ 300 عشان يطابق الكود: اسمه إيه؟ | (Characterization Test): بيسجّل السلوك الحالي، ومفيش Bug اتصلح. |
| 4 | قريت بنفس الـ Scope ونجح، ليه مش كفاية؟ | الـ Change Tracker رجّع نفس الـ Object من الذاكرة. |
| 5 | 4 كلاسات وكونتينر واحد؟ | `ICollectionFixture` و `[Collection]`. |
| 6 | حد شال `MapInboundClaims = false`، مين يمسكها؟ | توكن JWT حقيقي (TestJwt)، مش الـ Fake Handler. |
| 7 | ليه `DisableAllExternalWolverineTransports()`؟ | العزل: ميتصلش بـ RabbitMQ حقيقي ويسحب رسايل، والرسايل بتتسجل. |
| 8 | المنبّه بعد دقيقتين؟ | `PlayScheduledMessagesAsync` على Session الـ Checkout. |
| 9 | حقل اختياري جديد؟ | snapshot أحمر و v1 أخضر: آمن، حدّث الـ snapshot بس. |
| 10 | مسح `price_version = 4` من غير `reserved`؟ | بيكسر: رقم 4 ممكن يترجع يتستخدم، و Basket القديم يقراه غلط. |

### أسئلة الإنترفيو

1. **إيه هرم الاختبارات، وإيه الجديد فيه في المايكروسيرفس؟**
   - Unit كتير، و Integration أقل، و E2E قليل جدًا. والجديد اختبارات العقود، لأن كل خدمة بتتنشر لوحدها.
2. **ليه Testcontainers مش قاعدة InMemory؟**
   - InMemory بيختبر نظام مش هو اللي في الإنتاج: مفيش Migrations ولا Indexes ولا RowVersion.
3. **إزاي تختبر Endpoint محمي بـ JWT من غير الـ Identity Provider؟ وعيب الـ Fake Handler؟**
   - توكن حقيقي متوقّع بمفتاح اختبار، والخدمة تتحقق منه بكودها. الـ Fake بيتخطى كود الـ JWT كله.
4. **إيه IDOR، وليه 404 مش 403؟**
   - (BOLA)، رقم 1 في OWASP API. الـ 403 بيسرّب إن الحاجة موجودة. والحل سؤال «دي بتاعتك؟» في كل Endpoint.
5. **إزاي تختبر Handler بيبعت رسايل من غير Broker؟**
   - اقفل الـ Broker، وسلّم الرسالة للـ Handler، واتأكد من الرسايل الخارجة والقاعدة.
6. **Timeout في Saga بعد ساعات؟**
   - تحكّم في الوقت: شغّل المتجدول فورًا، أو `TimeProvider` و `FakeTimeProvider`.
7. **إيه Consumer-Driven Contract Testing؟ وإمتى Pact؟**
   - المستقبل بيحدد اللي محتاجه، والمرسل بيتختبر إنه لسه بيدّيه. Pact لفرق وريبوهات كتير، والأبسط لريبو واحد.
8. **Regression مقابل Characterization؟**
   - الأول بيحرس تصليح، والتاني بيحرس سلوك موجود.
9. **`reserved` في Protobuf؟**
   - بيقفل الرقم والاسم للأبد، عشان حقل جديد ميتقريش كأنه القديم.

### الأوامر المهمة

```bash
# Unit tests (no Docker)
dotnet test --project tests/Ordering.Domain.UnitTests

# Integration + contract tests (Docker must be running)
dotnet test --project tests/Ordering.API.IntegrationTests

# Watch Testcontainers start and stop (second terminal)
watch -n 1 docker ps

# Freeze a contract once, after reviewing the snapshot
cd tests/Ordering.API.IntegrationTests/Contracts/Snapshots
cp BasketCheckedOut.snapshot.json BasketCheckedOut.v1.json

# gRPC breaking-change check (from the repo root)
git fetch
buf breaking src/Services/Catalog/Catalog.API/Protos \
  --against '.git#branch=main,subdir=src/Services/Catalog/Catalog.API/Protos'

# Who brings a vulnerable transitive package?
dotnet nuget why src/Services/Ordering/Ordering.API/Ordering.API.csproj Microsoft.Bcl.Cryptography
```

## ADR-011: الاختبارات بـ xUnit v3 و Testcontainers و TestJwt وأدوات Wolverine، والعقود بملفات JSON و buf

### الحالة

مقبول · 2026-12-14

### السياق

- مفيش ولا اختبار في الريبو. التأكد من أي تعديل كان يدوي (`docker compose up` و curl والـ Dashboard).
- سيناريوهات زي منبّه الـ Saga (دقيقتين) والرد المتأخر كانت محتاجة توقف خدمة وتستنى.
- Order فيه قواعد DDD، وقاعدة العملة كانت متكررة ومش متطابقة، والـ Bug كان مستخبي.
- الخدمات بتتنشر منفصلة، والرسايل بتعيش في الطوابير والـ Outbox والـ DLQ أطول من الكود، فالـ Shared Contracts لوحده مش كفاية.
- المستخدم بيفضّل أدوات مجانية ومفتوحة المصدر.

### القرار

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

### الإصدارات

| الحاجة | الإصدار | الرخصة |
| --- | --- | --- |
| xunit.v3 | 4.0.4 | Apache 2.0 |
| Microsoft.AspNetCore.Mvc.Testing | `$(AspNetCoreVersion)` (10.0.14) | MIT |
| Testcontainers.MsSql | 4.17.0 | MIT |
| Microsoft.Bcl.Cryptography (تثبيت أمني) | 10.0.16 | MIT |
| buf CLI | 1.76.0 | Apache 2.0 |

### اللي مش هنعمله (بقرار)

- مفيش اختبارات لـ Catalog و Basket دلوقتي.
- مفيش E2E أوتوماتيك على الـ compose كله.
- مفيش اختبار لـ RabbitMQ نفسه ولا لـ Keycloak والـ Mappers.
- مفيش Pact ولا Pact Broker.
- مفيش Mutation Testing ولا Code Coverage كهدف.
- الاختبارات و buf في GitHub Actions في الموديول 15، مش هنا.

### البدائل اللي اترفضت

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

### العواقب

- ✅ قواعد Order والحفظ والصلاحيات والـ Checkout والـ Saga والعقود متحمية، والاختبارات بتمسك الغلط في ثواني.
- ✅ الاختبارات كشفت Bug حقيقي (`"egp"`) وحالة سعر ساكتة.
- ✅ المنبّه والرد المتأخر بيتختبروا من غير انتظار.
- ✅ أي تعديل بيكسر في شكل رسالة أو في `catalog.proto` بيتمسك قبل الـ Merge.
- ⚠️ اختبارات التكامل محتاجة Docker، وأول تشغيل أبطأ (SQL Server وتوليد كود Wolverine).
- ⚠️ `Environment.SetEnvironmentVariable` بيأثر على البرنامج كله، وده تمام مع مصنع واحد بس.
- ⚠️ شكل `TestJwt` لازم يفضل مطابق لتوكن Keycloak.
- ⚠️ ملفات الـ snapshot محتاجة تحديث يدوي مع كل إضافة.

### المراجع

- xUnit.net v3 (Getting started، و Microsoft Testing Platform)
- Microsoft Learn: Integration tests in ASP.NET Core
- Testcontainers for .NET (MsSql module)
- Wolverine: Testing، و Tracked Sessions، و Sagas (Timeout messages)
- buf: Breaking change detection
- Protocol Buffers Language Guide (Updating a message type، و Reserved fields)
- Martin Fowler: The Practical Test Pyramid، و Contract Test
- Pact: Consumer-Driven Contracts
- OWASP API Security Top 10 (API1: BOLA)
