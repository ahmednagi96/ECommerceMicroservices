# الموديول 11: الـ Saga (Orchestration بـ Wolverine)

Dec 1, 2026 · @Ahmed Nagi

## المقدمة

الموديول ده خلّى تأكيد الطلب أوتوماتيك: (Ordering) بيطلب من (Catalog) يحجز المخزون بأمر (Command)، ويأكد أو يلغي حسب الرد، ولو حصلت مشكلة بيرجّع المخزون (Compensation). كل ده بـ (Saga) من نوع (Orchestration) بـ (Wolverine).

مكانه في الكورس: **المرحلة الرابعة**، بعد الموديول 10 (الهوية)، وقبل الموديول 12 (gRPC).

**المشكلة في المشروع قبل الموديول:**

1. `Product.Stock` محدش بيغيّره لما حد يطلب.
2. الطلب بيتعمل `Pending`، والتأكيد `Confirm` كان بيعمله الأدمن بإيده.
3. اتنين ممكن يشتروا آخر قطعة، والنظام ميعرفش.

**خريطة الدروس:**

| الدرس | الموضوع |
| --- | --- |
| 11.1 | المشكلة، والـ (Saga)، و (Choreography) مقابل (Orchestration). |
| 11.2 | الأمر (Command) مقابل الحدث (Event)، والعقود والطوابير. |
| 11.3 | (Catalog) بيحجز المخزون بأمان (`RowVersion` والتكرار والكل أو لا شيء). |
| 11.4 | (Ordering) بيبعت ويستقبل، والتأكيد بقى أوتوماتيك. |
| 11.5 | `OrderSaga` بـ (Wolverine) والمنبّه (Timeout). |
| 11.6 | التعويض: `ReleaseStock`. |
| 11.7 | الاختبار، و ADR-008، والملف ده. |

**المراجع:** Chris Richardson (microservices.io: Saga و Command/Event)، وتوثيق (Wolverine) (Sagas و EF Core Transactional Middleware)، و Kleppmann DDIA (الاتساق والـ Lost Update).

## 11.1: المشكلة، والـ Saga، و Choreography مقابل Orchestration

الـ (Saga) هي سلسلة معاملات محلية (Local Transactions)، كل خدمة في قاعدتها، ولو خطوة فشلت بنعمل خطوات تعويض (Compensation) تلغي اللي قبلها.

### ليه مش DB::transaction زي Laravel؟

1. الطلب في قاعدة (Ordering)، والمخزون في قاعدة (Catalog) (Database per Service من الموديول 2).
2. مفيش (Transaction) واحدة تلم قاعدتين.
3. الـ (Distributed Transaction) أو (2PC): بطيئة (Locks)، وهشة (خدمة تقع فالكل يقف)، ومش مدعومة في (RabbitMQ).

### التعويض مش Rollback

- الـ (Rollback) بيمسح كأن الحاجة محصلتش.
- الـ (Compensation) عملية **جديدة** بتعكس اللي حصل، زي الاسترداد (Refund) في البنك. عندنا: `ReleaseStock`.

### السيناريو اللي بيوجع

| الثانية | اللي بيحصل |
| --- | --- |
| 0 | ahmed داس Checkout على آخر Laptop. |
| 1 | sara داست Checkout على نفس الـ Laptop. |
| 2 | Ordering عمل طلبين Pending، ومحدش سأل Catalog. |
| 60 | الأدمن أكد الاتنين، فاتباعت قطعتين وعندنا واحدة. |

### مين بينظم الخطوات؟

| السؤال | Choreography | Orchestration |
| --- | --- | --- |
| فيه مدير؟ | لأ، كل خدمة بتسمع أحداث وترد. | أيوه، مدير واحد. |
| الرسائل | أحداث (Events) بس. | أوامر (Commands) وردود. |
| الطلب واقف فين؟ | لازم تقرا كود كل الخدمات. | المدير شايل الحالة. |
| خطوة جديدة | تعديل في كذا خدمة. | تعديل في المدير بس. |
| الـ Timeout | صعب، محدش مسؤول. | سهل، المدير بيستنى. |
| مناسبة لـ | خطوتين أو تلاتة بسيطين. | خطوات كتير وقرارات وتعويض. |

- **Laravel:** الـ (Choreography) زي `event()` وعندك (Listeners)، والـ (Orchestration) زي (Job) واحد فيه الخطوات بالترتيب.
- (Basket) لما بينشر `BasketCheckedOut` و (Ordering) يسمعه = (Choreography) (إنت عملتها من الموديول 6).
- مشكلة الـ (Choreography) مع الكبر: (Event Spaghetti)، محدش يقدر يرسم الـ (Flow).

**الاختيار:** (Orchestration)، والمدير (Saga) بـ (Wolverine) جوه (Ordering)، لأن (Ordering) صاحب دورة حياة الطلب، ومحتاجين (Timeout)، والدفع بعدين هيتضاف في مكان واحد، و (Wolverine) مجاني (MIT).

**الـ Hybrid (إجابتك في سؤال الإنترفيو):** حجز المخزون والدفع بـ (Orchestration) لأنهم مربوطين ومحتاجين تعويض، والشحن والإيميل بـ (Choreography) بعد ما الـ (Saga) تنشر `OrderConfirmed`.

**الانتظار مقبول؟** أيوه، ده (Eventual Consistency): ثواني مقابل إنك متبيعش حاجة مش عندك. بس العميل لازم يشوف "جاري التأكيد"، والانتظار لازم يبقى ليه حد أقصى (Timeout).

## 11.2: الأمر (Command) مقابل الحدث (Event)

`ReserveStock` أمر مش حدث: حاجة **عايزها تحصل** من خدمة واحدة بعينها، مش حاجة حصلت خلاص.

| السؤال | الحدث (Event) | الأمر (Command) |
| --- | --- | --- |
| معناه | حاجة حصلت خلاص. | اعمل الحاجة دي. |
| الاسم | فعل ماضي: `OrderCreated`. | فعل أمر: `ReserveStock`. |
| بيروح لمين؟ | صفر أو أكتر من الخدمات. | خدمة واحدة بس. |
| ينفع يترفض؟ | لأ. | أيوه. |
| في RabbitMQ | (Exchange)، وكل خدمة تربط طابورها. | طابور واحد مباشرة: `catalog.reserve-stock`. |
| صاحب العقد | الباعت. | **المستقبل** (زي الـ API بتاعه). |
| في Wolverine | `PublishAsync`: لو مفيش مشترك، عادي. | `SendAsync`: لو مفيش مشترك، (Exception). |
| في Laravel | `event(new OrderShipped)` | `dispatch(new ProcessPodcast)` |

**الرسالة بتضيع إمتى؟**

| الحالة | النتيجة |
| --- | --- |
| أمر على طابور، ومحدش بيسمع | بيستنى في الطابور (و AutoProvision في المرسل بيعمل الطابور). |
| حدث على Exchange، ومفيش طابور مربوط | RabbitMQ بيرميه. |

### العقود (`BuildingBlocks.Contracts`)

```csharp
public abstract record IntegrationCommand
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime CreatedOn { get; init; } = DateTime.UtcNow;
}

// Catalog/ folder: the receiver owns a command
public sealed record ReserveStockCommand(Guid OrderId, IReadOnlyList<StockItem> Items) : IntegrationCommand;
public sealed record StockItem(Guid ProductId, int Quantity);
public sealed record ReleaseStockCommand(Guid OrderId) : IntegrationCommand;   // 11.6

public sealed record StockReservedIntegrationEvent(Guid OrderId) : IntegrationEvent;
public sealed record StockReservationFailedIntegrationEvent(Guid OrderId, string Reason) : IntegrationEvent;
```

- `OrderId` نوعه `Guid` مش `OrderId` بتاع الدومين: العقود متشاركش أنواع الدومين.
- الردود أحداث على (Exchanges) (`stock-reserved` و `stock-reservation-failed`)، عشان (Catalog) ميعرفش إن (Ordering) موجود.

### التوصيل

```csharp
// Catalog: receives the commands
opts.ListenToRabbitQueue("catalog.reserve-stock").UseDurableInbox();
opts.ListenToRabbitQueue("catalog.release-stock").UseDurableInbox();   // 11.6
opts.PublishMessage<StockReservedIntegrationEvent>().ToRabbitExchange("stock-reserved");
opts.PublishMessage<StockReservationFailedIntegrationEvent>().ToRabbitExchange("stock-reservation-failed");

// Ordering: now it SENDS, so it needs the outbox
opts.UseEntityFrameworkCoreTransactions();
opts.Policies.UseDurableOutboxOnAllSendingEndpoints();
opts.PublishMessage<ReserveStockCommand>().ToRabbitQueue("catalog.reserve-stock");
opts.PublishMessage<ReleaseStockCommand>().ToRabbitQueue("catalog.release-stock");   // 11.6
```

## 11.3: Catalog بيحجز المخزون بأمان

الحجز بيواجه 3 مشاكل، واتحلوا كلهم جوه قاعدة (Catalog) بـ `SaveChangesAsync` واحدة.

| المشكلة | يعني إيه | الحل |
| --- | --- | --- |
| السباق (Lost Update) | Wolverine بيشغّل رسايل Parallel، فاتنين يقروا Stock = 1 ويحجزوا الاتنين. | `RowVersion` (Optimistic Concurrency) + Retry سريع. |
| التكرار | أمر جديد لنفس الطلب (Id رسالة مختلف) والـ Inbox مش هيعرفه. | جدول `StockReservations` و Unique Index على `OrderId`. |
| الكل أو لا شيء | منتج متاح وتاني خلصان. | `FindProblem` يتأكد من الكل قبل أي تعديل. |

### ليه RowVersion مش PriceVersion؟

`PriceVersion` بيتغير مع السعر بس. `rowversion` في SQL Server بيتغير لوحده مع أي تعديل في الصف، و EF بيحط `WHERE RowVersion = @old` في كل UPDATE.

| اللحظة | أمر ahmed | أمر sara |
| --- | --- | --- |
| 1 | قرا Stock = 1 و RowVersion = A. | قرا Stock = 1 و RowVersion = A. |
| 2 | حفظ، نجح، وبقى B. | حفظ، فشل (بقى B). |
| 3 | اتحجزله. | Retry: قرا Stock = 0. |
| 4 |  | بعت StockReservationFailed. |

**من غير RowVersion:** EF بيبعت `SET Stock = 2` (القيمة اللي اتحسبت في الذاكرة) مش `Stock - 1`، فكلهم بيكتبوا نفس الرقم فوق بعض. المخزون مش هيبقى سالب، بس هتبيع أكتر من اللي عندك.

### الطرق التلاتة

| الطريقة | المشكلة | القرار |
| --- | --- | --- |
| Pessimistic Lock | بطيء، والرسايل بتقف ورا بعض. | لأ |
| Conditional Update (`WHERE Stock >= 1`) | برا SaveChanges، فمش في نفس المعاملة مع الحجز والـ Outbox. | لأ |
| Optimistic Concurrency | محتاج Retry، و Wolverine بيعمله. | ✅ |

### الدومين

```csharp
public int Stock { get; private set; }
public byte[] RowVersion { get; private set; } = default!;   // .IsRowVersion()

public bool HasStock(int quantity) => Stock >= quantity;
public void Reserve(int quantity) { /* guard: throws DomainException if !HasStock */ Stock -= quantity; }
public void Release(int quantity) { Stock += quantity; }   // 11.6
```

- `StockReservation` (Aggregate): `OrderId` Unique، وحالة `Reserved` / `Rejected` / `Released`، و `RejectionReason`، و `Items` (OwnsMany في `StockReservationItems`).
- **ليه بنسجّل `Rejected` كمان؟** نفس الطلب = نفس الرد. لو الأمر اتكرر بعد ما المخزون زاد، مينفعش نحجز لطلب Ordering لغاه.
- **"مفيش مخزون" مش خطأ:** `HasStock` + رد Failed. الـ `DomainException` في `Reserve` حارس (Guard) بس. لو اعتمدنا عليها، الأمر يروح DLQ من غير رد، والطلب يفضل Pending.

### ReserveStockHandler (الشكل)

```csharp
[Transactional]   // Wolverine: SaveChangesAsync + outbox in ONE transaction, AFTER Handle
public async Task<OutgoingMessages> Handle(ReserveStockCommand command, CatalogDbContext db, CancellationToken ct)
{
    // 1) existing reservation for this order? same answer again (+ log "Duplicate")
    // 2) sum quantities per product, load all products in ONE query
    // 3) FindProblem → Rejected + StockReservationFailed
    // 4) Reserve each + StockReservation.Reserved(...) + StockReserved
}
```

- (Wolverine) بيلاقي الـ Handler بالـ Convention: اسم بينتهي بـ `Handler`، ودالة `Handle`، وأول Parameter نوع الرسالة.
- `OutgoingMessages` = `List<object>`. اللي بيرجع بيتسجل في `wolverine_outgoing_envelopes` بعد `Handle`، ويتبعت بعد الـ Commit.
- `[Transactional]`: Wolverine يفتح Transaction قبل `Handle`، ويعمل SaveChanges و Commit بعدها لو نجحت، و Rollback لو رمت.

### قواعد الأخطاء في Catalog (الترتيب مهم: أول قاعدة تنطبق)

```csharp
opts.OnException<DbUpdateConcurrencyException>()
    .RetryWithCooldown(50.ms, 100.ms, 200.ms, 400.ms, 800.ms, 1600.ms)   // TimeSpan.FromMilliseconds(...)
    .Then.MoveToErrorQueue();
opts.OnException<DomainException>().MoveToErrorQueue();
opts.OnException<Exception>()  /* 1s, 5s, 10s → schedule 1m, 5m → DLQ */;
```

### التجارب

| التجربة | النتيجة |
| --- | --- |
| 10 أوامر في نفس اللحظة على Stock = 3 | Stock = 0، و 3 Reserved، و 7 Rejected، وسطور concurrency في اللوج. ✅ |
| نفس الطلب 5 مرات (Stock = 10) | Stock = 9، وصف واحد بس. ✅ |

## 11.4: Ordering بيبعت ويستقبل

`BasketCheckedOutHandler` بقى يعمل الطلب ويبعت `ReserveStockCommand` في نفس الـ (Transaction)، والردود بقت تأكد أو تلغي أوتوماتيك، وزرار `Confirm` بتاع الأدمن اتمسح.

### ليه OrderingDbContext مش IOrderRepository في الـ Handler؟

`[Transactional]` بيخلي Wolverine يحفظ الـ `DbContext` اللي **شايفه** مع الـ Outbox. لو الـ DbContext مستخبي جوه الـ Repository، مش مضمون إنها نفس النسخة.

| الحالة | النتيجة |
| --- | --- |
| ورقة واحدة (DbContext واحد) | الطلب وصف الـ Outbox اتحفظوا مع بعض. ✅ |
| ورقتين | الأمر اتبعت، والمخزون اتحجز، **والطلب مش موجود**. ❌ |

- في الـ (Controller) الـ Repository عادي: ASP.NET بيعمل نسخة واحدة لكل Request (Scoped)، وإنت اللي بتحفظ.

### ليه AnyAsync بدل catch 2601؟

الحفظ بقى بيحصل **بعد** ما `Handle` تخلص، فالـ `catch` جوه `Handle` مش هيشوف الخطأ أبدًا.

| الحالة | مين بيمسكها |
| --- | --- |
| تكرار عادي | `AnyAsync` على `CheckoutId`، من غير أي خطأ. |
| رسالتين في نفس اللحظة | Unique Index يرمي 2601، فـ Retry، فـ `AnyAsync` يلاقيه. |

### الـ Handler (بعد 11.5)

```csharp
[Transactional]
public async Task<OutgoingMessages> Handle(BasketCheckedOutIntegrationEvent e, OrderingDbContext db, CancellationToken ct)
{
    var messages = new OutgoingMessages();
    if (await db.Orders.AnyAsync(o => o.CheckoutId == e.Id, ct)) return messages;   // duplicate

    var order = Order.Create(...);  /* + AddItem */
    db.Orders.Add(order);
    db.Add(new OrderSaga { Id = order.Id.Value, StartedAt = DateTime.UtcNow });   // 11.5

    messages.Add(new ReserveStockCommand(order.Id.Value, /* items */));
    messages.Add(new ReserveStockTimeout(order.Id.Value));                       // 11.5
    return messages;
}
```

- **الـ Commit الواحد فيه:** الطلب + صف الـ Saga + الأمر + المنبّه. يا كلهم يا ولا حاجة.
- في 11.4 الردود كان ليها Handlers عادية (`StockReplyHandlers.cs`)، واتمسحت في 11.5 لما الـ Saga خدت شغلها.
- الطوابير: `ordering.stock-reserved` و `ordering.stock-reservation-failed` مربوطين بالـ Exchanges، و Durable Inbox.
- الـ `if (order.Status != Pending)` قبل `Confirm()`: نفس درس `HasStock`، الرد المكرر مش خطأ.

**اكتشفت بنفسك في آخر الدرس:** لو العميل لغى والطلب Pending، وبعدين "تم" وصل، المخزون بيفضل محجوز لطلب ملغي (Stock Leak). ده اتحل في 11.6.

## 11.5: OrderSaga بـ Wolverine والمنبّه

الـ (Saga) في (Wolverine) مجرد **صف في جدول `OrderSagas`**: موجود يعني "لسه مستنيين"، و `MarkCompleted()` بتمسحه. مفيش حاجة شغالة في الخلفية بتستنى.

### ليه محتاجين OrderSagas وعندنا Order.Status = Pending؟

| السؤال | Order.Status | OrderSaga |
| --- | --- | --- |
| لمين؟ | للعميل (حالة البيزنس). | للنظام (خطة الشغل). |
| مستنيين إيه؟ | مش بتقول. | رد المخزون (وبعدين الدفع). |
| من إمتى ولحد إمتى؟ | مش بتقول. | `StartedAt` والمنبّه. |

### أسماء الدوال

| الاسم | بيتنادي إمتى |
| --- | --- |
| `Start` | الـ Saga مش موجودة ودي أول رسالة (مستخدمناهاش: بنبدأها بـ `db.Add`). |
| `Handle` | الـ Saga موجودة ووصلها رد. |
| `NotFound` | رد وصل والـ Saga اتمسحت. من غيرها Wolverine يرمي Exception. (`static`) |

### خطة OrderSaga

| الرسالة | الـ Saga بتعمل إيه |
| --- | --- |
| (البداية في BasketCheckedOutHandler) | صف جديد، والأمر اتبعت، والمنبّه على دقيقتين. |
| `StockReserved` | Confirm لو Pending (وإلا ReleaseStock، 11.6)، ثم `MarkCompleted`. |
| `StockReservationFailed` | Cancel، ثم `MarkCompleted`. |
| `ReserveStockTimeout` | Cancel (من غير Release)، ثم `MarkCompleted`. |
| أي رد بعد القفل | `NotFound`. |

```csharp
public record ReserveStockTimeout(Guid OrderId) : TimeoutMessage(TimeSpan.FromMinutes(2));

public class OrderSaga : Saga
{
    public Guid Id { get; set; }          // = OrderId
    public DateTime StartedAt { get; set; }

    public async Task<ReleaseStockCommand?> Handle(
        [SagaIdentityFrom(nameof(StockReservedIntegrationEvent.OrderId))] StockReservedIntegrationEvent e,
        OrderingDbContext db, ILogger<OrderSaga> logger, CancellationToken ct) { /* ... */ }
    // + Handle(StockReservationFailed), Handle(ReserveStockTimeout), 3 static NotFound
}
```

### الفخاخ والقرارات

1. **الـ Identity:** Wolverine بيدوّر بالترتيب على `[SagaIdentity]` ثم `[SagaIdentityFrom]` ثم `OrderSagaId` ثم `SagaId` ثم `Id`. عقودنا فيها `Id` بتاع الرسالة، فكان هيدوّر بالرقم الغلط. الحل `[SagaIdentityFrom]` على الـ Parameter، مش على العقد (العقود متعتمدش على Wolverine).
2. **مكانها في Infrastructure:** لازم تتعرّف في `OrderingDbContext` (نفس الـ Transaction مع الطلب)، و Infrastructure مش شايف API. فضفنا ProjectReference لـ `BuildingBlocks.Messaging`، و `OrderSagaConfiguration` (جدول `OrderSagas`، `ValueGeneratedNever`) + Migration `AddOrderSagas`.
3. **الـ Discovery:** Wolverine بيمسح مشروع API بس، فلازم `opts.Discovery.IncludeAssembly(typeof(OrderSaga).Assembly)`. المسح بيحصل مرة واحدة وقت التشغيل.
4. **البداية بـ `db.Add` مش `return`:** عشان حالة الـ Checkout المكرر (مش عايزين نراهن على `null` مكان الـ Saga).
5. **المنبّه = شبكة الأمان:** بيضمن إن كل Saga تخلص خلال دقيقتين. من غيره: طلب Pending وصف عالق للأبد.
6. **`UseDurableLocalQueues()`:** المنبّه رسالة داخلية (مفيش `PublishMessage` ليها، وليها Handler جوه Ordering). من غير السطر بتستنى في الذاكرة، ومعاه صف في `wolverine_incoming_envelopes`. زي `QUEUE_CONNECTION=database` في Laravel.

### الرحلة: الرد بيوصل إزاي؟

| الخطوة | اللي بيحصل |
| --- | --- |
| 1 | Catalog حفظ الرد في الـ Outbox، وبعد الـ Commit بعته لـ Exchange `stock-reserved`. |
| 2 | RabbitMQ حطه في طابور `ordering.stock-reserved`، وبعته لـ Ordering المتوصل (زي `queue:work`). |
| 3 | Wolverine قرا نوع الرسالة، ولقاها بتاعة `OrderSaga.Handle`. |
| 4 | قرا `OrderId`، وعمل SELECT من `OrderSagas`: لقاه = `Handle`، ملقاهوش = `NotFound`. |
| 5 | Commit: الطلب اتأكد، وصف الـ Saga اتمسح. |

### التجارب

| التجربة | النتيجة |
| --- | --- |
| الحالة العادية | الطلب Confirmed، و `OrderSagas` فاضي (الصف اتعمل واتمسح في أقل من ثانية). ✅ |
| Catalog مبيسمعش `reserve-stock` (تعليق `ListenToRabbitQueue` بس) | الصف والمنبّه ظاهرين، وبعد دقيقتين Cancelled، ولما Catalog رجع حجز متأخر و `NotFound` اشتغلت، فاتسرب مخزون (اتحل في 11.6). ✅ |

## 11.6: التعويض (ReleaseStock)

القاعدة: **المخزون اتحجز + الطلب اتلغى = لازم نرجّع.** وده بيحصل في 3 مواقف، وكلهم اتقفلوا.

| الموقف | مين بيبعت ReleaseStock | الحماية |
| --- | --- | --- |
| العميل لغى وهو Pending، وبعدين "تم" وصل | `OrderSaga.Handle(StockReserved)` (بـ `return`) | الطلب مش Pending. |
| المنبّه لغى، وبعدين "تم" وصل متأخر | `OrderSaga.NotFound(StockReserved)` (بـ `IMessageBus.SendAsync`) | الطلب **Cancelled بس**. |
| العميل لغى طلب متأكد | `OrdersController.Cancel` (بـ `IDbContextOutbox<OrderingDbContext>`) | الطلب كان Confirmed. |
| أي ReleaseStock مكرر | `ReleaseStockHandler` في Catalog | الحجز Reserved بس. |

### الفخ في NotFound

في `NotFound` الطلب **أكيد** Confirmed أو Cancelled (الـ Saga مبتتمسحش غير مع تأكيد أو إلغاء في نفس الـ Commit)، مش Pending.

| اللحظة | اللي بيحصل لو NotFound بترجّع دايمًا |
| --- | --- |
| 1 | الطلب اتأكد عادي والـ Saga اتقفلت. |
| 2 | ReserveStock مكرر وصل Catalog، فرد "تم" تاني (Idempotency). |
| 3 | NotFound اشتغلت وبعتت ReleaseStock، فالمخزون رجع للرف والطلب متأكد! |

**الحمايتين مع بعض:**

| الحماية | فين | بتسأل إيه |
| --- | --- | --- |
| حالة الطلب | Ordering | هل لازم نرجّع أصلًا؟ |
| حالة الحجز | Catalog | رجّعنا قبل كده؟ |

### ليه المنبّه مبيبعتش ReleaseStock؟

لأنه مش عارف إذا كان الحجز حصل. ولو بعته، ممكن ReleaseStock يوصل قبل ReserveStock فميلاقيش حجز، وبعدين الحجز يحصل لطلب ملغي. فبنستنى "تم" المتأخر يثبت إن فيه حاجة اتحجزت، و `NotFound` ترجّع ساعتها.

### ليه مفيش رد StockReleased؟

"ابعت بأمان وانسى": الـ Outbox يضمن الوصول، والطابور يحفظه لو Catalog واقع، والـ Retry والـ DLQ يضمنوا التنفيذ. الـ Saga مش محتاجة تفضل مفتوحة.

### الكود

```csharp
// Catalog: StockReservation
public void MarkReleased()
{
    if (Status != StockReservationStatus.Reserved)
        throw new DomainException("Only a reserved reservation can be released.");
    Status = StockReservationStatus.Released;
}

// Catalog: ReleaseStockHandler [Transactional]
// 1) no reservation → return   2) not Reserved → return (idempotency)
// 3) product.Release(qty) for each item   4) reservation.MarkReleased()

// Ordering: OrderSaga.NotFound(StockReserved)
if (order?.Status == OrderStatus.Cancelled)
    await bus.SendAsync(new ReleaseStockCommand(e.OrderId));

// Ordering: OrdersController.Cancel
var stockWasReserved = order.Status == OrderStatus.Confirmed;
order.Cancel();
if (stockWasReserved)
    await outbox.PublishAsync(new ReleaseStockCommand(order.Id.Value));
await outbox.SaveChangesAndFlushMessagesAsync(ct);
```

- `IDbContextOutbox<OrderingDbContext>` متربط بالـ DbContext من الأول، فمش محتاج `Enroll` (عكس `IDbContextOutbox` من غير `<T>` في BasketController).
- `ExecuteAsync` اتمسحت (مبقتش مستخدمة)، و `CanAccess` فاضلة.
- مش محتاج Migration: `Released` موجودة في الـ Enum من 11.3.

### التجارب

| التجربة | النتيجة |
| --- | --- |
| إلغاء طلب Confirmed | Stock رجع، والحجز Released. ✅ |
| المنبّه لغى وبعدين Catalog حجز متأخر | NotFound لقته Cancelled فرجّعت. ✅ |
| العميل لغى والـ Saga لسه موجودة | Handle لقته Cancelled فرجّعت. ✅ |
| المنبّه بعد ما الـ Saga اتقفلت | NotFound بتاعته تجاهلت (LogDebug مش بيظهر لأن المستوى Information). ✅ |

## أسئلتك وإجاباتها

| الدرس | سؤالك | الإجابة باختصار |
| --- | --- | --- |
| 11.1 | التأخير بين Pending والتأكيد مقبول؟ | أيوه (Eventual Consistency)، بس العميل يشوف "جاري التأكيد"، ولازم Timeout. |
| 11.1 | Checkout بـ 4 خطوات: Choreography ولا Orchestration؟ | Hybrid: الحجز والدفع Orchestration، والشحن والإيميل Choreography. الـ Orchestration مش أبطأ، الاتنين Async، الفرق في مين شايل الخطة. ومشكلة آخر قطعة بيحلها Catalog بمعاملة محلية، مش اختيار الطريقة. |
| 11.2 | لو نسيت ListenToRabbitQueue، الأمر بيضيع؟ | لأ، المرسل بيعمل الطابور (AutoProvision) والرسالة بتستنى. اللي بيضيع هو الحدث على Exchange من غير طابور. وهتعرف من Ready بتزيد في RabbitMQ. |
| 11.3 | الـ Handler بيتنادي إمتى؟ | Wolverine بيلاقيه بالـ Convention وقت التشغيل، وبيناديه لما رسالة من نوعه توصل على الطابور (زي Event Discovery في Laravel). |
| 11.3 | ليه الأمر المكرر بعد الرفض مبيبصش على المخزون تاني؟ | لأن Ordering لغى الطلب خلاص، والحجز دلوقتي هيفضل للأبد. العميل يعمل Checkout جديد. |
| 11.3 | الـ OutgoingMessages إيه؟ وفين التسجيل في الـ Outbox؟ | List\<object>. الرسايل في الذاكرة لحد ما Handle تخلص، وبعدين Wolverine يكتبها في wolverine\_outgoing\_envelopes ويعمل SaveChanges و Commit مع بعض، زي SaveChangesAndFlushMessagesAsync. |
| 11.3 | \[Transactional\] بتعمل SaveChanges بعد الكود؟ | أيوه لو Handle نجحت، ولو رمت Exception يبقى Rollback وقواعد الأخطاء تقرر. |
| 11.3 | نوع الـ Exception لما نفس الطلب يتكرر؟ | غالبًا مفيش. لو في نفس اللحظة: DbUpdateException (2601) أو DbUpdateConcurrencyException، والاتنين بيعملوا Retry. |
| 11.4 | الفرق بين catch و AnyAsync؟ | النتيجة واحدة، بس الحفظ بقى برا Handle فالـ catch مش هيشوف الخطأ. |
| 11.4 | الـ Repository مجرد ملف بينظم، إيه المشكلة؟ | المشكلة في الـ DbContext جواه: Wolverine مش ضامن إنه نفس النسخة اللي هيحفظها مع الـ Outbox. |
| 11.5 | dotnet build بيعمل الجدول؟ | لأ. migrations add بيكتب الملف، و MigrateDatabaseAsync وقت التشغيل هو اللي بيطبّق. |
| 11.5 | Wolverine عارف منين إن الـ Saga مستنية؟ والصف بيتعمل إمتى؟ | الـ Saga صف بس. بيتعمل في Commit الـ Checkout، ولما رد يوصل Wolverine يعمل SELECT بالـ OrderId. المسح بيحصل مرة واحدة وقت التشغيل. |
| 11.5 | المنبّه مش بيمسح الصف لو نسينا MarkCompleted؟ | صح، هو شبكة الأمان، بس بعد ما يلغي الطلب. |
| 11.5 | المنبّه رن والرد وصل متأخر؟ | NotFound بتاعة الرد (مش المنبّه): Failed تتجاهل، و Reserved لازم ترجّع (11.6). |
| 11.5 | UseDurableLocalQueues يعني إيه؟ وإزاي Wolverine بيفرّق الداخلي من الخارجي؟ | فيه PublishMessage = خارجي. مفيش، وليه Handler جوه الخدمة = داخلي. الداخلي في incoming\_envelopes بدل الذاكرة. |
| 11.5 | لو الطلب مش موجود في Handle؟ | مستحيل تقريبًا (اتحفظوا مع بعض). لو حصل: FirstAsync ترمي، Rollback، Retry ثم DLQ. |
| 11.6 | مش لازم Enroll في Cancel؟ | لأ، IDbContextOutbox\<OrderingDbContext> متربط من الأول. |
| 11.6 | اللوج مظهرش؟ | استخدم --since 15m بدل --tail 100 (Wolverine بيكتب كتير)، و LogDebug مش بيتكتب. |

## المشاكل اللي قابلتها وحلولها

| # | العَرَض | السبب | الحل |
| --- | --- | --- | --- |
| 1 | بعد \[Transactional\] في Ordering الطلب متحفظش والأمر متبعتش. | `EnableRetryOnFailure` في `AddDbContext`: الـ Retrying Execution Strategy مبيقبلش Transaction بيفتحها حد بإيده (Wolverine). | شيله زي Catalog. الـ Retry بقى من قواعد Wolverine للـ Handler كله. |
| 2 | `grep` مطلعش حاجة من اللوج. | حرف `h` زيادة في آخر الأمر، فـ grep قرا ملف اسمه h بدل اللوج. | راجع الأمر حرف حرف. |
| 3 | تجربة "وقّف Catalog" مستحيلة (503). | الـ Checkout في Basket بيكلّم Catalog بـ HTTP يتأكد من الأسعار. | علّق `ListenToRabbitQueue("catalog.reserve-stock")` بس: Catalog يرد على HTTP ومش بيسمع الأمر. |
| 4 | جدول `OrderSagas` مش ظاهر. | قايمة الجداول في أداة الـ SQL محتاجة Refresh، والجدول فاضي في الحالة العادية. | Refresh، أو `sys.tables` و `__EFMigrationsHistory`. |
| 5 | سطور اللوج مش ظاهرة بعد دقيقتين. | `--tail 100` قليل (Wolverine بيكتب كتير في الخلفية)، و LogDebug مش بيتكتب. | `docker compose logs ... --since 15m`. |
| 6 | الردود اترمت في 11.2 و 11.3. | Ordering لسه مكانش رابط طوابير بالـ Exchanges. | طبيعي لحد 11.4. والطلبات دي فضلت Pending (ودي سبب المنبّه). |

## الملخص

الطلب دلوقتي بيتأكد أو يتلغي لوحده حسب المخزون، ومفيش طريقة نبيع فيها قطعة مرتين أو نسيب مخزون محجوز لطلب ملغي.

### الرحلة الكاملة

| الخطوة | مين | بيعمل إيه |
| --- | --- | --- |
| 1 | Basket | Checkout، وبينشر BasketCheckedOut (Outbox). |
| 2 | Ordering | طلب Pending + صف OrderSaga + ReserveStockCommand + المنبّه، في Commit واحد. |
| 3 | Catalog | يحجز أو يرفض (RowVersion + StockReservations)، وينشر الرد. |
| 4 | Ordering | OrderSaga تأكد أو تلغي، وتتقفل. |
| 5 | Ordering | لو الرد مجاش في دقيقتين: المنبّه يلغي. |
| 6 | Ordering ثم Catalog | مخزون محجوز لطلب ملغي: ReleaseStock، و Catalog يرجّع مرة واحدة. |

### نقاط لازم تفتكرها

1. **الـ Saga = معاملات محلية + تعويض**، والتعويض عملية جديدة مش Rollback.
2. **الأمر لخدمة واحدة على طابورها وبيستنى، والحدث على Exchange وبيترمي لو مفيش طابور.**
3. **الـ Exceptions للحاجات اللي مكانش المفروض تحصل**، مش لنتائج البيزنس (مخزون خلصان، رد مكرر).
4. **Idempotency = نفس الطلب، نفس الرد**، بسجل في القاعدة (StockReservations) + Unique Index كـ Safety Net.
5. **مع \[Transactional\] ادّي Wolverine الـ DbContext بنفسك**، والحفظ بيحصل بعد Handle، وشيل EnableRetryOnFailure.

**إمتى متستخدمش Saga:** لو الخطوات كلها في قاعدة واحدة (Transaction عادية أبسط)، أو العملية رد فعل بسيط ملوش تعويض (زي الإيميل، Choreography كفاية).

## اختبر نفسك

**نتيجتك في اختبار الموديول: 10 من 10.** أسئلة المراجعة اللي غلطت فيها أثناء الدروس معلّم عليها ⏳، راجعها قبل الإنترفيو.

| # | السؤال | الإجابة |
| --- | --- | --- |
| 1 | ليه مش Transaction واحدة للطلب والمخزون؟ | قاعدتين منفصلتين، و 2PC بطيئة وهشة. |
| 2 | BasketCheckedOut و Ordering بيسمعه: إيه؟ | Choreography. |
| 3 ⏳ | حدث على Exchange من غير طابور راح فين؟ | RabbitMQ رماه (مش في الـ Outbox). |
| 4 ⏳ | أمر على طابور محدش بيسمعه؟ | بيستنى في الطابور. |
| 5 ⏳ | 10 حجوزات على Stock = 3 من غير RowVersion؟ | Lost Update: Stock = 2 أو 1، وأكتر من 3 Reserved، مش -7. |
| 6 ⏳ | لو اعتمدنا على Exception في Reserve بس؟ | DLQ من غير رد، والطلب Pending. |
| 7 | أمر مكرر بعد الرفض والمخزون زاد؟ | نفس الرد: Failed. |
| 8 | ليه AnyAsync مش catch مع \[Transactional\]؟ | الحفظ بعد Handle. |
| 9 | ليه \[SagaIdentityFrom\]؟ | عشان Wolverine مياخدش Id الرسالة. |
| 10 ⏳ | NotFound(StockReserved) ترجّع إمتى؟ | لو الطلب Cancelled بس (مش Pending ولا Confirmed). |
| 11 | لو شلنا المنبّه؟ | طلب Pending وصف عالق للأبد، وممكن مخزون محجوز لو الرد ضاع. |
| 12 | MarkCompleted حتى لو الطلب ملغي؟ | الـ Outbox يضمن ReleaseStock، والـ Saga المفتوحة هتخلي المنبّه يرجّع تاني. |

### أسئلة الإنترفيو

1. **Checkout بـ 4 خطوات (مخزون، دفع، شحن، إيميل): Choreography ولا Orchestration؟**
   - Hybrid: "الـ Orchestration للخطوات اللي محتاجة قرار وتعويض، والـ Choreography للي بعد كده."
2. **الفرق بين Orchestrator في Saga و Service بينادي خدمات بـ HTTP ورا بعض؟**
   - "الـ Saga بتحفظ حالتها في القاعدة وبتتكلم بالرسايل، فالخدمات مش لازم تكون شغالة في نفس اللحظة، ولو أي حاجة وقعت الشغل بيكمل من مكانه. سلسلة HTTP الحالة فيها في الذاكرة، وأي وقوع بيسيب بيانات نص مكتملة، والعميل مستني."
3. **إزاي تمنع إن آخر قطعة تتباع لاتنين؟**
   - Optimistic Concurrency (RowVersion) + Retry، والتحقق من الكل قبل أي تعديل، كله في معاملة محلية واحدة في الخدمة صاحبة المخزون.
4. **إيه اللي يحصل لو الرد وصل بعد الـ Timeout؟**
   - الـ Saga اتقفلت، فـ NotFound تشوف حالة الطلب: Cancelled = تعويض، Confirmed = تجاهل.

## ADR-008: الـ Saga بـ Orchestration في Wolverine

### الحالة

مقبول · 2026-12-01

### السياق

- `Product.Stock` مكانش بيتغير مع الطلبات، واتنين يقدروا يشتروا آخر قطعة.
- التأكيد `Confirm` كان يدوي بالأدمن (ثغرة مؤقتة من ADR-007).
- الطلب في قاعدة Ordering والمخزون في قاعدة Catalog، فمفيش Transaction واحدة، و 2PC مش مناسب (بطيء وهش ومش مدعوم في RabbitMQ).

### القرار

1. **Saga بـ Orchestration:** `OrderSaga : Saga` (Wolverine، MIT) جوه Ordering، هي اللي بتقرر التأكيد أو الإلغاء. الـ Choreography تفضل للخطوات اللي بعد التأكيد (شحن، إيميل).
2. **Commands لـ Catalog:** `ReserveStockCommand` و `ReleaseStockCommand` على طوابير Catalog مباشرة (`catalog.reserve-stock` و `catalog.release-stock`)، والعقد في فولدر `Catalog` (المستقبل صاحبه)، وأساس `IntegrationCommand`. الردود أحداث على Exchanges (`stock-reserved` و `stock-reservation-failed`).
3. **Optimistic Concurrency في Catalog:** `RowVersion` (`IsRowVersion`) + Retry سريع لـ `DbUpdateConcurrencyException` (50ms → 1.6s ثم DLQ).
4. **سجل الحجز `StockReservation`:** `OrderId` Unique، وحالات `Reserved` / `Rejected` / `Released`، والـ Items. نفس الطلب = نفس الرد، والإرجاع مرة واحدة، والكل أو لا شيء.
5. **"مفيش مخزون" نتيجة مش خطأ:** `HasStock` + رد Failed، والـ `DomainException` في `Reserve` و `MarkReleased` حارس بس.
6. **`[Transactional]` مع `DbContext` كـ Parameter** في كل Handler بيبعت رسايل (مش الـ Repository)، و `EnableRetryOnFailure` اتشال من Ordering.
7. **الـ Saga في `Ordering.Infrastructure`**، متعرّفة في `OrderingDbContext` (جدول `OrderSagas`) عشان تتحفظ مع الطلب في نفس الـ Transaction، و `Discovery.IncludeAssembly`.
8. **البداية** بـ `db.Add(new OrderSaga)` في `BasketCheckedOutHandler`، مع الطلب والأمر والمنبّه في Commit واحد.
9. **الـ Identity** بـ `[SagaIdentityFrom(nameof(...OrderId))]` على الـ Parameters، مش على العقود.
10. **المنبّه:** `ReserveStockTimeout` بعد دقيقتين يلغي الطلب **من غير إرجاع**، و `UseDurableLocalQueues()` عشان ميضيعش مع الـ Restart.
11. **التعويض من 3 أماكن:** `Handle(StockReserved)` لو الطلب مش Pending، و `NotFound(StockReserved)` لو الطلب Cancelled بس، و `OrdersController.Cancel` لو الطلب كان Confirmed (بـ `IDbContextOutbox<OrderingDbContext>`).
12. **`Confirm` بتاع الأدمن اتمسح.** التأكيد بقى من الـ Saga بس.

### اللي مش هنعمله (بقرار)

- **مفيش رد `StockReleased`:** الـ Outbox والـ Retry والـ DLQ بيضمنوا التنفيذ.
- **مفيش خدمة Payment** دلوقتي. لما تتضاف، هتبقى خطوة جوه `OrderSaga`.
- **مفيش حالة "جاري التأكيد" في الواجهة** (مفيش واجهة)، `Pending` بتظهر في `GET /api/orders`.

### البدائل اللي اترفضت

| البديل | ليه اترفض |
| --- | --- |
| Distributed Transaction (2PC) | Locks، وهش، ومش مدعوم في RabbitMQ |
| Choreography بالأحداث بس | محدش عارف الطلب فين، ومفيش مكان للـ Timeout والتعويض، و Event Spaghetti |
| MassTransit State Machine | v9 تجاري، ومعتمدين Wolverine (ADR-003) |
| سلسلة HTTP من Ordering لـ Catalog | الحالة في الذاكرة، و Catalog واقع = فشل فوري |
| Pessimistic Lock | بطيء، والرسايل بتقف ورا بعض |
| UPDATE شرطي (`WHERE Stock >= qty`) | برا SaveChanges، فمش في نفس المعاملة مع السجل والـ Outbox |
| `PriceVersion` كـ Concurrency Token للمخزون | بيتغير مع السعر بس |
| `DomainException` للمخزون الخلصان | DLQ من غير رد، والطلب Pending للأبد |
| `IOrderRepository` في Handler عليه \[Transactional\] | مش مضمون إنه نفس الـ DbContext اللي Wolverine بيحفظه |
| `[SagaIdentity]` على العقود | العقود تبقى معتمدة على Wolverine |
| Saga بتخزين Wolverine الخفيف (Lightweight) | مش في نفس Transaction الـ EF مع الطلب |
| المنبّه يبعت ReleaseStock | ممكن يوصل قبل ReserveStock، والحجز يحصل لطلب ملغي |
| `NotFound` ترجّع دايمًا | رد مكرر لطلب Confirmed يرجّع مخزونه، فنبيع القطعة مرتين |

### العواقب

- ✅ مفيش بيع أكتر من المخزون (تجربة 10 طلبات على 3 قطع).
- ✅ التأكيد أوتوماتيك، ومفيش طلب بيفضل Pending أكتر من دقيقتين.
- ✅ كل طرق تسريب المخزون اتقفلت، والإرجاع مرة واحدة.
- ✅ الخدمات مش لازم تكون شغالة في نفس اللحظة: الأمر بيستنى في الطابور.
- ⚠️ العميل بيشوف Pending ثواني (Eventual Consistency).
- ⚠️ لو Catalog اتأخر أكتر من دقيقتين، الطلب يتلغي حتى لو المخزون كان موجود (ويترجّع بعدين).
- ⚠️ الـ Retry بقى من Wolverine بس في Ordering (مفيش `EnableRetryOnFailure`).
- ⚠️ الـ Saga في Infrastructure (فيها منطق تنسيق)، و Infrastructure بقى معتمد على `BuildingBlocks.Messaging`.

### المراجع

- Chris Richardson: microservices.io (Saga)، و Microservices Patterns، فصل Sagas
- Wolverine docs: Sagas، و EF Core Saga Storage، و EF Core Transactional Middleware، و Sending Messages with IMessageBus
- Martin Kleppmann: DDIA، فصل Transactions (Lost Update)
- Hohpe & Woolf: Enterprise Integration Patterns (Command Message و Event Message)
