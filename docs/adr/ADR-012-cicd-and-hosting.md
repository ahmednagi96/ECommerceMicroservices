# ADR-012: النشر بـ GitHub Actions و GHCR و Docker Compose على سيرفر واحد، والمراقبة من جوه ومن بره، و Kubernetes للتعلّم بس

## الحالة

مقبول · 2026-12-26

## السياق

- الاختبارات و `buf breaking` كانوا بيشتغلوا بإيد المستخدم، ومفيش حاجة بتمنع كود مكسور يدخل `main`.
- المتجر كان شغال على اللابتوب بس.
- السيرفر واحد (4 أنوية و 7.8 جيجا رامات)، وعليه كمان الـ Portfolio، ولازم يفضل شغال مهما حصل للمتجر.
- البوابة القديمة كانت جوه مشروع تاني، ومعدّلة بالإيد ومش في Git.
- المتجر للتعلّم والتجربة، مش شغل حقيقي. المطلوب أقل موارد وأبسط حل يشتغل.

## القرار

1. **ريبو `infra` منفصل (Private)** فيه كل إعدادات السيرفر: البوابة، و SSH، والـ sudoers، وسكريبت النشر، و README بيوصف السيرفر.
2. **بوابة واحدة مستقلة (Caddy)** في مشروع compose اسمه `edge`، وهي اللي بتملك الشبكة المشتركة `edge`. هي الوحيدة اللي بتنشر بورتات للإنترنت، وأي حاجة تانية على `127.0.0.1`.
3. **ملف compose واحد للجهاز والسيرفر.** الفرق في `.env`، وملف `compose.server.yaml` بيضيف الشبكة المشتركة على السيرفر بس.
4. **CI على كل Pull Request:** `buf breaking`، ثم build، ثم Unit، ثم Integration، ثم بناء الـ 5 صور وفحصها بـ Trivy.
5. **حماية `main`:** Pull Request إجباري، و 6 فحوصات لازم تنجح، من غير استثناء لحد.
6. **الصور على GHCR** والتاج هو رقم الـ Commit الكامل. صور الطرف التالت مثبتة بـ `tag@sha256:digest`، و Trivy Action مثبتة بالـ Commit SHA.
7. **CD من `main` بس:** الروبوت بيبعت رقم الـ Commit بـ SSH، والسكريبت `deploy-shop` على السيرفر ينشر، ويستنى الكل `healthy`، ويرجّع القديم لو فشل.
8. **يوزر `shop-deploy` بأمر واحد:** `command=` في `authorized_keys`، و sudo لأمر واحد، والسكريبت بيقبل 40 حرف لـ Commit موجود على `main`.
9. **المراقبة بطبقتين:** Blackbox Exporter من جوه (12 فحص كل 15 ثانية)، و UptimeRobot من بره (3 مواقع كل 5 دقايق). والتنبيهات ملف في Git وبتروح Discord.
10. **RabbitMQ مش جزء من `/health/ready`:** الـ Outbox بيتحمل غيابه، فبيتراقب لوحده.
11. **فحص ثغرات كل ليلة** للصور المنشورة، وتنضيف الصور الأقدم من 3 أيام بعد كل نشر ناجح.
12. **الـ Migrations بأسلوب Expand / Contract:** النسخة القديمة لازم تعرف تشتغل على القاعدة بعد أي نشر.
13. **Docker Compose هو اللي بيشغّل المتجر.** ملف `k8s/gateway.yaml` للتعلّم بس.

## الإصدارات

| الحاجة | الإصدار |
| --- | --- |
| Caddy | 2.11.9-alpine |
| Keycloak | 26.8.2 بوضع `start` |
| PostgreSQL (لـ Keycloak) | 18-alpine |
| SQL Server على السيرفر | 2022 Express |
| Trivy Action | v0.36.0 (مثبتة بالـ SHA) |
| buf | 1.76.0 |
| Blackbox Exporter | v0.28.0 |
| kind و Kubernetes (على الجهاز) | v0.31.0 و v1.35.0 |

## اللي مش هنعمله (بقرار)

- مفيش Backups ولا مراقبة للهارد دلوقتي. اتأجلوا للموديول 16.
- مفيش مخزن دائم للـ Traces واللوجز (Tempo و Loki).
- مفيش Staging: النشر من `main` للسيرفر على طول.
- مفيش نشر من غير وقوف: كل نشر بيوقّف الخدمات ثواني.
- مفيش يوزر قاعدة منفصل لكل خدمة، الخدمات لسه بـ `sa`.

## البدائل اللي اترفضت

| البديل | ليه اترفض |
| --- | --- |
| Kubernetes على السيرفر | أهم ميزة فيه نقل الخدمات بين أجهزة، وعندنا جهاز واحد. وبياخد حوالي نص جيجا وهو فاضي |
| البناء على السيرفر | بياخد رامات من المتجر وهو شغال، والرجوع يبقى أبطأ |
| الروبوت في جروب `docker` | الجروب ده يساوي root |
| تاج `latest` | بيتغير لوحده، ومش عارفين إيه اللي شغال فعلًا |
| SQL Server واحد للـ 3 خدمات | القياس طلع حوالي 2.5 جيجا للتلاتة وكفاية، والفصل أبسط وزي جهاز المستخدم |
| Keycloak بـ `start-dev` و H2 | مش للإنتاج |
| لوحة أدمن Keycloak على الإنترنت | الزبون مش محتاجها، والإدارة بـ `kcadm.sh` |
| فحص RabbitMQ جوه `/health/ready` | البوابة هتقفل المتجر كله مع إنه يقدر يشتغل |
| تنبيهات من واجهة Grafana | مش في Git، وبتضيع مع الـ Volume |

## العواقب

- ✅ أي تعديل بيتبني ويتختبر ويتفحص قبل ما يدخل `main`، وبيتنشر لوحده بعدها.
- ✅ نسخة بايظة بترجع لوحدها، والرجوع اتجرّب فعلًا.
- ✅ المتجر يقدر يقع أو يتشال من غير ما الـ Portfolio يتأثر.
- ✅ تنبيه على الموبايل بعد حوالي دقيقة ونص من وقوع أي خدمة.
- ⚠️ السيرفر نقطة فشل واحدة: لو وقع، كله يقع.
- ⚠️ النسخة البايظة بتوقّف الخدمة لحد 3 دقايق قبل ما الرجوع يحصل.
- ⚠️ الصور بتتبني مرتين: مرة على الـ Pull Request، ومرة بعد الـ Merge برقم جديد.
- ⚠️ الرجوع بيرجّع الكود بس، مش القاعدة.
- ⚠️ عدّاد الـ Rate Limiting في ذاكرة الـ Gateway، فمش هيشتغل صح مع أكتر من نسخة.
- ⚠️ مراقبين UptimeRobot متعملين بالإيد، ومتوثقين في README بتاع infra بس.

## المراجع

- GitHub Docs: Actions، و Rulesets، و GHCR
- Docker Docs: Compose، و Multi-stage builds، و Packet filtering and firewalls
- Caddy: Automatic HTTPS و reverse_proxy
- Keycloak: Configuring for production و Using a reverse proxy
- Microsoft Learn: Configure ASP.NET Core to work with proxy servers
- Prometheus Blackbox Exporter، و Grafana Alerting (File provisioning)
- Kubernetes Docs: Deployments و Services و Probes
- Sam Newman: Building Microservices (النشر)
- Martin Fowler: Parallel Change (Expand / Contract)
