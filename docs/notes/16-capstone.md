# الموديول 16: الختام (Capstone)

Dec 30, 2026 · @Ahmed Nagi

## المقدمة

آخر موديول في الكورس وأخف واحد فيهم. مفيهوش أداة كبيرة جديدة: صلّح غلطتين حقيقيتين في المتجر، وحمى الداتا بنسخ احتياطي، وقسّم صفحات الطلبات، وقفل الكورس.

مكانه في الكورس: بعد الموديول 15 (النشر). النتيجة في الاختبار الأخير على الكورس كله: **9 من 10**. القرارات في **ADR-013**.

**المشكلة قبل الموديول:**

1. الزبون لو لغى الطلب في نفس لحظة تأكيده، المخزون يفضل محجوز للأبد.
2. السلة بتقبل كمية سالبة، والطلب يضيع بعد ما الزبون خد 202.
3. الرجوع بيرجّع الكود بس. لو الداتا ضاعت، مفيش حاجة ترجع لها.
4. `GET /api/orders` بيرجّع كل الطلبات مرة واحدة.

**خريطة الدروس:**

| الدرس | الموضوع |
| --- | --- |
| 16.1 | كمية سالبة، واتنين بيعدّلوا نفس الطلب، ورد 409. |
| 16.2 | نسخة بالإيد، ثم سكريبت، ثم كل ليلة، ثم تجربة استرجاع. |
| 16.3 | تقسيم الصفحات (Pagination)، ومراجعة الـ Pull Request. |
| 16.4 | إمتى Microservices، و README جديد، والاختبار الأخير. |

## الدرس 16.1، الجزء 1: كمية بالسالب

**المشكلة:** `AddItemRequestDTO` مكانش بيفحص `Quantity`.

| الخطوة | اللي كان بيحصل |
| --- | --- |
| 1 | السلة تقبل `-3` وترد 200. |
| 2 | الزبون يعمل Checkout وياخد 202، والسلة تتمسح. |
| 3 | `Ordering` يرمي `DomainException`. |
| 4 | الرسالة تروح للـ DLQ، والطلب مش بيتعمل. |

**الفكرة:** ارفض الغلط على الباب، **قبل** ما تقول 202. بعدها مفيش حد تقوله «لأ».

```csharp
public record AddItemRequestDTO(
    Guid ProductId,
    [Range(1, 500)] int Quantity);
```

`[ApiController]` بيشوف `[Range]` ويرجّع 400 لوحده. زي `validate()` في Laravel.

**التجربة:** نفس الطلب بـ `-3` بقى بيرجّع **400**.

**ليه منشيلش القاعدة من `Ordering`؟** لأنه ميثقش في اللي جاي له: تعديل بالإيد في القاعدة، أو رسالة قديمة، أو خدمة تانية.

## الدرس 16.1، الجزء 2: اتنين بيعدّلوا نفس الطلب

### المشكلة (Lost Update)

| الوقت | الـ Saga | طلب الإلغاء |
| --- | --- | --- |
| 1 | قرت الطلب: `Pending`. | قرا الطلب: `Pending`. |
| 2 | حفظت `Confirmed` وخلصت. | لسه شايف النسخة القديمة. |
| 3 | | حفظ `Cancelled` فوقها. |

الإلغاء شاف `Pending`، ففهم إن مفيش حجز اتأكد، ومبعتش `ReleaseStock`. والـ Saga كانت خلصت. **كل واحد افتكر إن التاني هيتصرف.**

**بتحصل إمتى؟** بس لو الاتنين **قروا** قبل ما أي واحد فيهم **يحفظ**. لو الإلغاء اتحفظ الأول، الـ Saga بتقرا `Cancelled` وترجّع المخزون عادي.

### الفكرة: RowVersion

عمود فيه رقم، و SQL Server بيغيّره لوحده مع كل تعديل على الصف.

| الوقت | اللي بيحصل | رقم الصف |
| --- | --- | --- |
| 1 | الاتنين قروا الطلب. | 5 |
| 2 | الـ Saga حفظت. | بقى 6 |
| 3 | الإلغاء بيدوّر على الصف برقم 5، وملقاهوش. | 6 |

```sql
UPDATE Orders SET Status = 'Cancelled'
WHERE Id = @id AND RowVersion = @theVersionIRead
```

القاعدة عدّلت **صفر صفوف**، و EF Core هو اللي بيلاحظ ويرمي `DbUpdateConcurrencyException`. القاعدة نفسها مبترميش خطأ.

- المقارنة **«يساوي»**، مش «أكبر».
- الرفض في **الحفظ** التاني، مش القراية.

### الكود

في `OrderConfiguration.cs`:

```csharp
// 16.1: reject a save based on an old copy of the order
builder.Property<byte[]>("RowVersion").IsRowVersion();
```

ده Shadow Property: عمود في القاعدة، ومش موجود في كلاس `Order`، لأنه مش قاعدة بيزنس.

```bash
dotnet ef migrations add AddOrderRowVersion \
  -p src/Services/Ordering/Ordering.Infrastructure \
  -s src/Services/Ordering/Ordering.API \
  -o Data/Migrations
```

### الاختبار

```csharp
[Fact]
public async Task TwoWritersOnTheSameOrder_SecondSaveIsRejected()
{
    var ct = TestContext.Current.CancellationToken;
    var order = await factory.SeedOrderAsync("user-race");

    using var sagaScope = factory.Services.CreateScope();
    using var customerScope = factory.Services.CreateScope();
    var sagaRepo = sagaScope.ServiceProvider.GetRequiredService<IOrderRepository>();
    var customerRepo = customerScope.ServiceProvider.GetRequiredService<IOrderRepository>();

    // Both read the order while it is Pending
    var seenBySaga = await sagaRepo.GetByIdAsync(order.Id, ct);
    var seenByCustomer = await customerRepo.GetByIdAsync(order.Id, ct);

    // The saga saves first
    seenBySaga!.Confirm();
    await sagaRepo.SaveChangesAsync(ct);

    // The customer saves an old copy: must fail
    seenByCustomer!.Cancel();
    await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
        () => customerRepo.SaveChangesAsync(ct));
}
```

**ليه 2 Scopes؟** كل Scope ليه `DbContext` و ChangeTracker لوحده، زي طلبين حقيقيين. بواحد بس، القرايتين هيرجّعوا نفس الـ Object، والاختبار ميمسكش حاجة.

## الدرس 16.1، الجزء 3: مين بيعمل إيه بعد الرفض

### لو الـ Saga هي اللي اترفضت

| المحاولة | اللي بيحصل |
| --- | --- |
| الأولى | `Handle` بيتنفذ كله في الميموري. وبعده Wolverine يحفظ، فيطلع `DbUpdateConcurrencyException`، والـ Transaction كلها تتلغي. |
| التانية، بعد ثانية | نفس الرسالة من الأول بـ `DbContext` جديد. تقرا `Cancelled`، وترجّع `ReleaseStockCommand`. |

الـ `Exception` بيحصل **بعد** `Handle` مش جواه، لأن مفيش `SaveChanges` فيه. وعشان كده ممكن تشوف في اللوج `order confirmed` من محاولة اتلغت.

### لو الزبون هو اللي اترفض

مفيش حد يعيد له، فكان هياخد 500. دلوقتي بياخد 409:

```csharp
try
{
    await outbox.SaveChangesAndFlushMessagesAsync(cancellationToken);
}
catch (DbUpdateConcurrencyException)
{
    return Problem(
        statusCode: StatusCodes.Status409Conflict,
        title: "Order changed",
        detail: "The order was updated a moment ago. Refresh and try again.");
}
```

| الرد | إمتى |
| --- | --- |
| 400 | الطلب نفسه غلط، وهيفشل كل مرة. |
| 404 | الحاجة مش موجودة. |
| 409 | الطلب سليم، بس متعارض مع الحالة الحالية. ممكن ينجح بعد Refresh. |

## الدرس 16.2: النسخ الاحتياطي

### ليه؟

| اللي حصل | الـ Volume ينقذك؟ | Backup ينقذك؟ |
| --- | --- | --- |
| الكونتينر اتمسح. | أيوه | أيوه |
| حد كتب `DELETE` من غير `WHERE`. | لأ | أيوه |
| الهارد تلف. | لأ | أيوه، لو في مكان تاني |

### الجزء 1: نسخة بإيدك

```bash
docker exec -i ecommerce-ordering-db bash -c '
  mkdir -p /var/opt/mssql/backup
  /opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -P "$DB_PASSWORD" -v DB="$DB_NAME"' <<'SQL'
BACKUP DATABASE [$(DB)] TO DISK = N'/var/opt/mssql/backup/db.bak' WITH INIT, CHECKSUM;
GO
RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/backup/db.bak' WITH CHECKSUM;
GO
SQL
docker cp ecommerce-ordering-db:/var/opt/mssql/backup/db.bak /tmp/ordering.bak
```

- حجم النسخة على الجهاز طلع حوالي **13 ميجا**.
- `CHECKSUM` بصمة بتكشف التلف. مش حماية من حد بيعدّل بقصد.
- `VERIFYONLY` مش كفاية. الدليل الوحيد إنك ترجّعها فعلًا.

### الجزء 2: السكريبت

`infra/server/backup/backup-shop.sh`، ومتثبت في `/usr/local/bin/backup-shop`:

```bash
#!/usr/bin/env bash
# Back up the 3 shop databases and Keycloak. Keep 7 days.
set -euo pipefail
umask 077

ROOT=/srv/backups/shop
NAME="$(date +%F-%H%M)"
TMP="$ROOT/$NAME.partial"
mkdir -p "$TMP"

for svc in catalog basket ordering; do
  db="ecommerce-$svc-db"

  # 1) Backup inside the container, then check the file
  docker exec -i "$db" bash -c '
    mkdir -p /var/opt/mssql/backup
    /opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa \
      -P "$DB_PASSWORD" -v DB="$DB_NAME"' <<'SQL'
BACKUP DATABASE [$(DB)] TO DISK = N'/var/opt/mssql/backup/db.bak' WITH INIT, CHECKSUM;
GO
RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/backup/db.bak' WITH CHECKSUM;
GO
SQL

  # 2) Copy it out and compress it
  docker cp "$db:/var/opt/mssql/backup/db.bak" "$TMP/$svc.bak"
  docker exec "$db" rm /var/opt/mssql/backup/db.bak
  gzip "$TMP/$svc.bak"
done

# 3) Keycloak (PostgreSQL): users live here
docker exec ecommerce-keycloak-db pg_dump -U keycloak -d keycloak -Fc > "$TMP/keycloak.dump"

# 4) Finished: let ahmed read it, then give it its final name
chown -R root:ahmed "$TMP"
chmod -R g+rX "$TMP"
mv "$TMP" "$ROOT/$NAME"

# 5) Delete backups older than 7 days
find "$ROOT" -mindepth 1 -maxdepth 1 -type d -mtime +7 -exec rm -rf {} +
echo "Backup done: $ROOT/$NAME ($(du -sh "$ROOT/$NAME" | cut -f1))"
```

| الحتة | ليه |
| --- | --- |
| `set -e` و `-b` | لو قاعدة فشلت، السكريبت يقف. |
| `umask 077` | الملفات فيها داتا الزباين. |
| `.partial` ثم `mv` | الاسم النهائي معناه «خلصت كاملة». نفس فكرة Atomic Deploy في 15.4. |
| `-mtime +7` | الهارد ميتمليش. |

```bash
cd /srv/infra && sudo git pull
sudo install -d -o root -g ahmed -m 750 /srv/backups/shop
sudo install -o root -g root -m 755 server/backup/backup-shop.sh /usr/local/bin/backup-shop
sudo backup-shop
```

### الجزء 3: كل ليلة، وبرا السيرفر

`infra/server/backup/shop-backup.cron`:

```
30 2 * * * root /usr/local/bin/backup-shop >> /var/log/shop-backup.log 2>&1
```

```bash
# Server
sudo install -o root -g root -m 644 server/backup/shop-backup.cron /etc/cron.d/shop-backup
sudo env -i PATH=/usr/bin:/bin /usr/local/bin/backup-shop   # test with cron's empty environment

# Laptop, once a week
rsync -a --exclude '*.partial' vps:/srv/backups/shop/ ~/backups/shop/
```

اسم الملف في `/etc/cron.d` من غير نقطة، لأن cron بيتجاهل الأسماء اللي فيها نقطة.

### الجزء 4: تجربة الاسترجاع

عمرك ما تجرّب فوق القاعدة الشغالة. رجّعها على جهازك وباسم تاني:

```bash
gunzip -c ~/backups/shop/<date>/ordering.bak.gz > /tmp/ordering.bak
docker cp /tmp/ordering.bak ecommerce-ordering-db:/tmp/ordering.bak

docker exec -i ecommerce-ordering-db bash -c \
  '/opt/mssql-tools18/bin/sqlcmd -C -b -S localhost -U sa -P "$DB_PASSWORD"' <<'SQL'
RESTORE DATABASE OrderingDrill FROM DISK = N'/tmp/ordering.bak' WITH
  MOVE N'OrderingDb' TO N'/var/opt/mssql/data/OrderingDrill.mdf',
  MOVE N'OrderingDb_log' TO N'/var/opt/mssql/data/OrderingDrill_log.ldf';
GO
SELECT Status, COUNT(*) AS Orders FROM OrderingDrill.dbo.Orders GROUP BY Status;
GO
DROP DATABASE OrderingDrill;
GO
SQL
```

- لو اسم `OrderingDb` مش موجود في النسخة، اعرف الأسماء بـ `RESTORE FILELISTONLY`.
- **وقت الاسترجاع عندي:** ______ دقيقة (اكتبه بعد التجربة).

| المصطلح | السؤال | عندنا |
| --- | --- | --- |
| RPO | هضيّع داتا قد إيه؟ | لحد يوم، ولو السيرفر كله ضاع لحد أسبوع. |
| RTO | هقف قد إيه؟ | وقت التجربة. |

### الحتة الخاصة بالـ Microservices

| الوقت | اللي بيحصل |
| --- | --- |
| 2:30:00 | نسخة `Catalog` خلصت، والمخزون فيها 5. |
| 2:30:03 | زبون اشترى واحد، والطلب اتأكد. |
| 2:30:06 | نسخة `Ordering` خلصت، وفيها الطلب. |

كل نسخة **سليمة لوحدها**، بس من لحظة مختلفة. بعد الاسترجاع قارن الطلبات المؤكدة بجدول `StockReservations`.

ولو الـ Outbox رجع ومعاه رسالة قديمة، هتتبعت تاني **بنفس الرقم**، و `Ordering` تتجاهلها بسبب `CheckoutId`.

## الدرس 16.3: تقسيم الصفحات

**المطلوب:** `GET /api/orders?page=2&pageSize=10` من غير ما أي كود بينادي الـ Endpoint يتكسر.

```csharp
public sealed record PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    // No upper limit: a page past the end is just an empty list
    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = DefaultPageSize;
}
```

```csharp
public static IQueryable<T> Paginate<T>(this IOrderedQueryable<T> query, PageRequest paging)
{
    // long math: a huge page number must not overflow into a negative offset
    var offset = (paging.Page - 1L) * paging.PageSize;

    return query
        .Skip((int)Math.Min(offset, int.MaxValue))
        .Take(paging.PageSize);
}
```

| القرار | ليه |
| --- | --- |
| الرد فضل قايمة | الـ Web.Bff بيقراه كقايمة. لو بقى `{ items, total }` هيقع. |
| `IOrderedQueryable` | يمنع حد يقسّم صفحات من غير ترتيب. |
| `ThenByDescending(o => o.Id)` | لو `CreatedAt` متساوي، من غيره طلب يتكرر في صفحتين وطلب يختفي. |
| `Skip` و `Take` قبل `ToListAsync` | القاعدة ترجّع الصفحة بس، مش كل الطلبات. |
| `1L` | الحساب بـ `long`. من غيره `int` بيلف. |

**الـ Overflow:** `(2147483647 - 1) * 20` المفروض حوالي 43 مليار، بس في `int` بيطلع **-40**، و SQL Server يرفض يتخطى عدد سالب.

**اللي اتعلمته من المراجعة:**

1. `pageNumber` بدل `page` مكانش بيدّي خطأ. الاسم الغلط بيتجاهل، والزبون ياخد الصفحة الأولى بسكات.
2. `MaxPageNumber = 100` كان هيخبّي أي طلب بعد رقم 2000.
3. اختبار بينجح من غير ما يختبر حاجة أخطر من اختبار بيفشل.
4. لو الـ AI كتب الكود، قارنه بالشروط واحد واحد، وشغّل الاختبارات قبل الـ Push.

**لسه مفتوح:** صفحة «طلباتي» بتعرض آخر 20 بس، لأن الـ Web.Bff مش بيمرّر رقم الصفحة.

## الدرس 16.4: إمتى Microservices وإمتى لأ

| Microservices لو | تطبيق واحد لو |
| --- | --- |
| كذا فريق، وكل فريق عايز ينشر لوحده. | الفريق صغير. |
| جزء عليه ضغط أكبر بكتير من الباقي. | الضغط عادي على النظام كله. |
| حدود البيزنس واضحة ومستقرة. | لسه بتكتشف البيزنس. |

- **لمشروع جديد:** Modular Monolith، يعني تطبيق واحد متقسم بحدود واضحة، وتفصل الجزء اللي يحتاج.
- **التمن:** عملية كانت هتبقى Transaction واحدة احتاجت Outbox و Inbox و Saga وتعويض ومنبّه.
- **متقولش «عشان يتحمل ملايين الطلبات».** التطبيق الواحد كمان بيتكرر على كذا نسخة. الميزة إنك تكبّر الجزء المضغوط لوحده.

**علامات Distributed Monolith:** نشر خدمتين مع بعض إجباري، أو قاعدة مشتركة، أو سلسلة نداءات متزامنة. عندنا القواعد منفصلة، بس الـ 5 صور بينزلوا برقم Commit واحد.

### رحلة الـ Checkout (احفظها للإنترفيو)

| الخطوة | مين | اللي بيحصل |
| --- | --- | --- |
| 1 | `Basket` | تسأل `Catalog` عن الأسعار الحالية بـ gRPC (فوري). لو سعر اتغير، ترد 409. |
| 2 | `Basket` | تمسح السلة وتحفظ الرسالة في الـ Outbox في Transaction واحدة. |
| 3 | الزبون | ياخد **202**. |
| 4 | `Ordering` | تستلم الرسالة، وتعمل الطلب `Pending`، وتبدأ الـ Saga والمنبّه (دقيقتين). |
| 5 | `Ordering` | تبعت أمر `ReserveStock` لـ `Catalog`. |
| 6 | `Catalog` | يحجز المخزون ويرد بنجاح أو رفض. |
| 7 | الـ Saga | نجاح يعني `Confirmed`. رفض أو مفيش رد يعني `Cancelled`. |

## أسئلتك وإجاباتها

| الدرس | سؤالك | الإجابة باختصار |
| --- | --- | --- |
| 16.1 | لو الزبون لغى والرد رجع، مش الـ Saga بترجّع المخزون؟ | أيوه، لو الإلغاء اتحفظ قبل ما تقرا. المشكلة لو الاتنين قروا الأول. |
| 16.1 | إيه علاقة `RowVersion` بالـ Exception؟ | الرقم اتغير، فاتعدل صفر صفوف، فـ EF Core يرمي الـ Exception. |
| 16.1 | المقارنة «أكبر»؟ | لأ، «يساوي» بالظبط. |
| 16.1 | `OrderPersistenceTests` بيختبر إيه؟ | إن الطلب بيتحفظ ويتقري صح من SQL Server حقيقي. |
| 16.1 | يعني بيختبر اللي بين الخدمات؟ | لأ، `Ordering` وقاعدتها بس. أقرب حاجة لبين الخدمات هي `Contracts`. |
| 16.1 | الـ Exception هيكسر `Handle` ومفيش سطر يتنفذ؟ | بيتنفذ كله في الميموري، والفشل في الحفظ بعده. وبعدها Wolverine يعيد. |
| 16.2 | النسخ ده هعمله بإيدي؟ | أول مرة بس، وبعدها cron كل ليلة. |

## المشاكل اللي قابلتها وحلولها

| # | العَرَض | السبب | الحل |
| --- | --- | --- | --- |
| 1 | طلب ملغي ومخزون محجوز | الإلغاء والـ Saga حفظوا فوق بعض | `RowVersion` على الطلب |
| 2 | 202 والطلب مش موجود | كمية سالبة اترفضت بعد القبول | `[Range]` في `Basket` |
| 3 | `?page=2` بيرجّع الصفحة الأولى | اسم المتغير كان `pageNumber` | توحيد الاسم `page` |
| 4 | اختبارات الصفحات بتبعت الاسم القديم | الاسم اتغير في الكود بس | تعديل الاختبارات وتشغيلها قبل الـ Push |

## الملخص

1. **ارفض الغلط قبل ما تقول 202.**
2. **بين القراية والحفظ فيه وقت.** أي حاجة ليها أكتر من كاتب محتاجة رقم نسخة.
3. **409 للزبون، وإعادة المحاولة للرسالة.**
4. **نسخة متجربش ترجّعها مش نسخة.**
5. **متغيرش شكل رد حد معتمد عليه.**
6. **أي سطر ترفعه لازم تقدر تشرحه.**
7. **ابدأ بتطبيق واحد متقسم صح.**

### اللي اتأجل للكورس المتقدم

- واجهة أمامية بـ Authorization Code و PKCE، وخدمة دفع.
- رقم الصفحة في الـ Web.Bff، و Index على `BuyerId`.
- اختبارات لـ `Basket` و `Catalog`.
- يوزر قاعدة لكل خدمة بدل `sa`، و Rate Limiting في Redis.
- مخزن دائم للـ Traces واللوجز، وتنبيه لو النسخ الاحتياطي وقف، ومراقبة الهارد.

## اختبر نفسك

**نتيجتك: 9 من 10.** السؤال اللي غلطت فيه معلّم عليه ❌.

| # | السؤال | الإجابة |
| --- | --- | --- |
| 1 | `Ordering` تجيب اسم المنتج منين؟ | نسخة محفوظة جوه الطلب وقت الشراء. |
| 2 | RabbitMQ واقع والزبون خد 202، الرسالة فين؟ | في جدول الـ Outbox جوه قاعدة `Basket`. |
| 3 | رسالة الشراء وصلت مرتين؟ | `Ordering` بتدوّر على `CheckoutId` الأول. |
| 4 | المخزون اتحجز بعد ما الطلب اتلغى؟ | نبعت `ReleaseStock`. |
| 5 | ليه 404 مش 403 لطلب حد تاني؟ | عشان ميعرفش إنه موجود. |
| 6 | إيه اللي يكسر نسخة قديمة في `catalog.proto`؟ | تغيير رقم حقل موجود. |
| 7 ❌ | صفحة بطيئة على 3 خدمات، مين السبب؟ | الـ Trace: الرحلة كلها ووقت كل خدمة. |
| 8 | ليه اختبار `RowVersion` محتاج SQL Server؟ | القاعدة هي اللي بتغيّر الرقم. |
| 9 | الـ Saga خدت `DbUpdateConcurrencyException`؟ | الرسالة تتعاد والطلب يتقري من جديد. |
| 10 | نسخة كل 6 ساعات، واسترجاع في 20 دقيقة؟ | RPO ست ساعات، و RTO عشرين دقيقة. |

### أسئلة الإنترفيو

1. **إيه الفرق بين Optimistic و Pessimistic Concurrency؟**
   - Optimistic بيسيب الكل يقرا، ويرفض الحفظ لو الصف اتغير. مناسب لما التعارض نادر. Pessimistic بيقفل الصف من الأول، ومناسب لما التعارض كتير.
2. **إمتى 400 وإمتى 409؟**
   - 400 الطلب نفسه غلط. 409 الطلب سليم بس متعارض مع الحالة الحالية.
3. **عندك Rollback تلقائي، ليه محتاج Backup؟**
   - الـ Rollback بيرجّع الكود بس. الداتا الممسوحة مبترجعش من غير نسخة.
4. **إزاي تاخد نسخة احتياطية لنظام فيه كذا قاعدة؟**
   - كل قاعدة لوحدها في وقت هادي، وبعد الاسترجاع مقارنة بين الخدمات، والـ Idempotency يحمي من الرسايل المتكررة.
5. **ليه عملت المتجر Microservices؟**
   - للتعلّم. ولفريق صغير كنت هبدأ بـ Modular Monolith.
