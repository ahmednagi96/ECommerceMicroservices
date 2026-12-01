# ADR-008: الـ Saga بـ Orchestration في Wolverine

## الحالة

مقبول · 2026-12-01

## السياق

- `Product.Stock` مكانش بيتغير مع الطلبات، واتنين يقدروا يشتروا آخر قطعة.
- التأكيد `Confirm` كان يدوي بالأدمن (ثغرة مؤقتة من ADR-007).
- الطلب في قاعدة Ordering والمخزون في قاعدة Catalog، فمفيش Transaction واحدة، و 2PC مش مناسب (بطيء وهش ومش مدعوم في RabbitMQ).

## القرار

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

## اللي مش هنعمله (بقرار)

- **مفيش رد `StockReleased`:** الـ Outbox والـ Retry والـ DLQ بيضمنوا التنفيذ.
- **مفيش خدمة Payment** دلوقتي. لما تتضاف، هتبقى خطوة جوه `OrderSaga`.
- **مفيش حالة "جاري التأكيد" في الواجهة** (مفيش واجهة)، `Pending` بتظهر في `GET /api/orders`.

## البدائل اللي اترفضت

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

## العواقب

- ✅ مفيش بيع أكتر من المخزون (تجربة 10 طلبات على 3 قطع).
- ✅ التأكيد أوتوماتيك، ومفيش طلب بيفضل Pending أكتر من دقيقتين.
- ✅ كل طرق تسريب المخزون اتقفلت، والإرجاع مرة واحدة.
- ✅ الخدمات مش لازم تكون شغالة في نفس اللحظة: الأمر بيستنى في الطابور.
- ⚠️ العميل بيشوف Pending ثواني (Eventual Consistency).
- ⚠️ لو Catalog اتأخر أكتر من دقيقتين، الطلب يتلغي حتى لو المخزون كان موجود (ويترجّع بعدين).
- ⚠️ الـ Retry بقى من Wolverine بس في Ordering (مفيش `EnableRetryOnFailure`).
- ⚠️ الـ Saga في Infrastructure (فيها منطق تنسيق)، و Infrastructure بقى معتمد على `BuildingBlocks.Messaging`.

## المراجع

- Chris Richardson: microservices.io (Saga)، و Microservices Patterns، فصل Sagas
- Wolverine docs: Sagas، و EF Core Saga Storage، و EF Core Transactional Middleware، و Sending Messages with IMessageBus
- Martin Kleppmann: DDIA، فصل Transactions (Lost Update)
- Hohpe & Woolf: Enterprise Integration Patterns (Command Message و Event Message)
