# الموديول 15: النشر (CI/CD) والسيرفر و Kubernetes

Dec 26, 2026 · @Ahmed Nagi

## المقدمة

الموديول ده أخد المتجر من اللابتوب لـ **سيرفر حقيقي على الإنترنت**، بدومين و HTTPS. وأي تعديل بقى بيتختبر، ويتنشر، ويرجع لوحده لو بايظ، ولو حاجة وقعت موبايلك بيرن.

مكانه في الكورس: **المرحلة الخامسة**، بعد الموديول 14 (الاختبارات)، وقبل الموديول 16 (Capstone). النتيجة في الاختبار: **19 من 20**. القرارات في **ADR-012**.

**الملف 3 أجزاء:** مراجعة سريعة، ثم الشرح الكامل لكل درس بأوامره وملفاته، ثم الـ ADR.

**المشكلة قبل الموديول:**

1. الاختبارات و `buf breaking` بيشتغلوا بإيدك، ومفيش حاجة تمنع كود مكسور يدخل `main`.
2. المتجر على اللابتوب بس.
3. الـ Portfolio كان ساكن جوه بوابة مشروع تاني (`system-design`)، فأي حاجة تحصل للمشروع ده توقّعه.
4. مفيش حد هيقولك لو خدمة وقعت وإنت نايم.

**خريطة الدروس:**

| الدرس | الموضوع |
| --- | --- |
| 15.0 | نقل الـ Portfolio لبوابة مستقلة، ومسح `system-design` من السيرفر. |
| 15.1 | تأمين السيرفر: مفاتيح SSH، و sudo، و Swap، و Docker مع الـ Firewall. |
| 15.2 | أول CI: build واختبارات و buf، وحماية `main`. |
| 15.3 | الصور على GHCR، وتثبيت النسخ، وفحص الثغرات. |
| 15.4 | أول CD: الـ Portfolio بـ Atomic Deploy ورجوع. |
| 15.5 | المتجر على السيرفر: أسرار، و Express، و Keycloak للإنتاج. |
| 15.6 | المتجر على الإنترنت: دومينات، وشبكة مشتركة، وأول طلب حقيقي. |
| 15.7 | CD للمتجر: سكريبت، ويوزر روبوت، ورجوع تلقائي، و Expand / Contract. |
| 15.8 | Game Day: فحص من جوه ومن بره، وتنبيهات ككود، وفحص ليلي. |
| 15.9 | Kubernetes على الجهاز: Deployment و Service و readinessProbe. |
| 15.10 | الاختبار، و ADR-012، والملف ده. |

## الصورة الكبيرة

### طلب من الموبايل

| الخطوة | اللي بيحصل |
| --- | --- |
| 1 | الموبايل يسأل الـ DNS عن `shop.ahmed-nagi.pro`، وياخد عنوان السيرفر. |
| 2 | الطلب يوصل لـ Caddy على 443. هو الباب الوحيد المفتوح، وهو اللي ماسك شهادة الـ HTTPS. |
| 3 | Caddy يبص على اسم الدومين (Host)، ويبعت للـ Gateway على شبكة `edge`. |
| 4 | الـ Gateway يبص على المسار، ويبعت للـ Catalog على شبكة `ecommerce`. |

### تعديل في الكود

| الخطوة | مين | اللي بيحصل |
| --- | --- | --- |
| 1 | إنت | برانش من `main`، ثم Pull Request. |
| 2 | CI | buf، ثم build، ثم الاختبارات، ثم 5 صور وفحصها. |
| 3 | الحماية | متسمحش بالـ Merge غير لو الـ 6 فحوصات أخضر. |
| 4 | إنت | Merge. |
| 5 | الروبوت | يبعت رقم الـ Commit للسيرفر. |
| 6 | `deploy-shop` | ينشر، ويستنى `healthy`، ولو فشل يرجّع القديم. |
| 7 | الروبوت | يفتح الموقع من بره ويتأكد (Smoke test). |

### الأماكن المهمة على السيرفر

| المكان | فيه إيه |
| --- | --- |
| `/srv/infra` | ريبو `infra`: البوابة وإعدادات السيرفر. |
| `/srv/portfolio/releases` و `current` | نسخ الـ Portfolio، والنسخة الشغالة. |
| `/srv/shop` | ريبو المتجر، واقف على Commit محدد، ومعاه ملفات `.env`. |
| `/usr/local/bin/deploy-shop` | سكريبت النشر، ملك root. |

## 15.0: بوابة مستقلة

**المشكلة:** الـ Portfolio كان بيتقدّم من Caddy جوه مشروع `system-design`. لو المشروع ده اتشال، الـ Portfolio يقع. وكمان الإعدادات كانت متعدلة بالإيد ومش في أي ريبو.

| المصطلح | بالبلدي |
| --- | --- |
| Reverse Proxy | واحد واقف قدام المواقع، بياخد الطلب ويوصّله للمكان الصح. Caddy للمواقع كلها، و YARP للخدمات جوه المتجر. |
| Configuration Drift | السيرفر بقى مختلف عن اللي في Git، لأن حد عدّل بإيده. |
| Blast Radius | لو حاجة وقعت أو اتسرقت، الضرر هيوصل لحد فين. |
| Make Before Break | ابني الجديد جنب القديم، وبعدين حوّل، وبعدين امسح القديم. |

**الحل:** ريبو `infra`، وفيه مشروع compose اسمه `edge` فيه Caddy لوحده. نقلنا الملفات، وبدّلنا في سطر واحد، ومسحنا القديم بعد ما اتأكدنا.

**الـ Mount شباك مش نسخة:** الكونتينر بيبص على فولدر السيرفر من خلال مسار جواه، فأي مسار في الـ Caddyfile هو المسار **جوه** الكونتينر.

**`depends_on` ترتيب تشغيل بس**، مش معناها إن خدمة جوه التانية.

## 15.1: تأمين السيرفر

| الخطوة | ليه |
| --- | --- |
| يوزر `ahmed` بمفتاح SSH و sudo | متشتغلش بـ root على طول. |
| منع root والباسورد في SSH | كان فيه أكتر من 148 ألف محاولة دخول فاشلة من الـ Bots. |
| مسح يوزرات مش مستخدمة | كل يوزر باب زيادة. |
| Swap بحجم 4 جيجا | يأخّر وقوع السيرفر لو الرامات خلصت، مش بيلغيه. |
| البورتات على `127.0.0.1` | **Docker بيفتح البورت من ورا UFW.** |

- الملف اسمه `00-hardening.conf` لأن sshd بياخد **أول** قيمة يلاقيها.
- قبل ما تقفل طريقة دخول: خلّي ترمنال مفتوح، وجرّب الدخول الجديد من ترمنال تاني.
- المفتاح الخاص بيفضل عندك، والعام بيتحط على السيرفر. وبصمة السيرفر (Host Key) بتأكدلك إنك بتكلّم السيرفر الصح.

## 15.2: أول CI

**CI بيجاوب على «الكود سليم؟»، و CD بيجاوب على «وصل للسيرفر؟».**

- `needs`: الـ Job دي تستنى التانية تنجح.
- Fail Fast: الفحص السريع الأول (buf)، عشان الغلطة تبان بدري.
- `fetch-depth: 0`: buf محتاج `main` كمان عشان يقارن.
- Testcontainers اشتغل على جهاز GitHub من غير أي تعديل.

**الـ CI بيقولك، والحماية بتمنعك.** من غير Ruleset تقدر تعمل Merge والعلامة حمرا.

| الأمر | بيعمل إيه |
| --- | --- |
| `git revert` | Commit جديد عكس القديم. آمن على حاجة اتنشرت. |
| `git reset --hard` | يرجّع البرانش عندك لمكان قديم. للحاجات المحلية بس. |

## 15.3: الصور

| الفكرة | المعنى |
| --- | --- |
| Build Once, Deploy Many | الصورة تتبني في الـ CI، والسيرفر ينزّلها بس. والرجوع = تاج قديم. |
| التاج = رقم الـ Commit | تعرف الكود اللي شغال بالظبط. |
| Matrix | نفس الـ Job على 5 خدمات، كل واحدة على جهاز لوحدها. |
| Digest | بصمة من محتوى الصورة. التاج اسم ممكن يتنقل، والبصمة لأ. |
| Trivy بـ `exit-code: "1"` | لو فيه ثغرة مهمة وليها حل، الفحص يبقى أحمر. |

**ليه Trivy Action مثبتة بالـ SHA؟** لأن في مارس 2026 حد نقل تاجات الأداة دي لكود خبيث. اللي كان مثبت بالـ SHA متأثرش.

## 15.4: أول CD (الـ Portfolio)

**Atomic Deploy:** ارفع النسخة في فولدر جديد، وبعدين حوّل `current` عليها في لحظة واحدة. الزائر يشوف القديم كامل أو الجديد كامل.

- Symlink = اختصار بيشاور على فولدر.
- يوزر `portfolio-deploy` بيكتب في فولدر واحد بس، ومش في sudo ولا docker.
- الرجوع في الطوارئ بتبديل الـ Symlink، **وبعده لازم `git revert`**.

## 15.5: المتجر على السيرفر

**ملف compose واحد، والفرق في `.env`:** `${NAME:-default}` معناها خد القيمة من `.env`، ولو مش موجودة استخدم الافتراضي.

| الحاجة | الجهاز | السيرفر |
| --- | --- | --- |
| الصور | `:local` بتتبني | رقم Commit من GHCR |
| البيئة | Development | Production |
| SQL Server | Developer | Express |
| Keycloak | `start-dev` | `start` ومعاه PostgreSQL |
| الباسوردات | بتاعة التجربة | جديدة، والملفات `600` |

**قيس قبل ما تقرر:** كنا فاكرين الـ 3 قواعد هياخدوا 6 جيجا، والقياس طلع حوالي 2.5.

## 15.6: على الإنترنت

- **الشبكة المشتركة `edge`:** البوابة بتعملها، والمتجر بيدخّل 3 خدمات بس (Gateway و Keycloak و Grafana) بـ `external: true`. القواعد مش عليها، فـ Caddy مش شايفها أصلًا.
- **صاحب الشبكة هو اللي عمره أطول**، لأنها بتتمسح مع المشروع اللي عملها.
- **`/admin` بتاع Keycloak مقفول** من Caddy بـ 404، والإدارة بـ `kcadm.sh`.
- **أول طلب:** توكن، ثم سلة، ثم Checkout رجّع 202، ثم الطلب Confirmed والمخزون نزل.

| Password Grant | Authorization Code + PKCE |
| --- | --- |
| التطبيق بيشوف الباسورد. للتجربة بس. | الباسورد في صفحة Keycloak بس، والتطبيق بياخد Code يبدّله بتوكن. |

## 15.7: CD للمتجر

### السكريبت

```bash
deploy() {  # $1 = commit, $2 = image tag
  local before
  before="$(git rev-parse HEAD)" &&
  git fetch --quiet origin &&
  git checkout --quiet --detach "$1" &&
  sed -i "s/^IMAGE_TAG=.*/IMAGE_TAG=$2/" .env &&
  { docker compose pull --quiet catalog-api basket-api ordering-api gateway-api web-bff ||
    docker compose pull --quiet catalog-api basket-api ordering-api gateway-api web-bff; } &&
  docker compose up -d --no-build --wait --wait-timeout 180 &&
  reload_monitoring_if_changed "$before"
}
```

| مين | شغلته |
| --- | --- |
| `--wait` | يقول **للسكريبت** إن النسخة مقامتش. |
| الـ `else` | يرجّع القديم. |
| `exit 1` | يقول **لـ GitHub** إن النشر فشل، فيبقى أحمر. |

### الروبوت: 3 أقفال

| القفل | بيعمل إيه |
| --- | --- |
| `command=` في `authorized_keys` | أي حاجة الروبوت يكتبها بتتحول لقيمة، والسيرفر بيشغّل `deploy-shop` بس. |
| sudoers | sudo لأمر واحد بس. |
| السكريبت | 40 حرف بس، و Commit موجود على `main`. |

**ليه مش جروب `docker`؟** لأنه يساوي root.

### أول تصليح عدّى على الخط

الـ Gateway كان شايف كل الزباين بعنوان Caddy، فواحد يضرب الـ Rate Limit والكل يتمنع. الحل `UseForwardedHeaders()` **أول** Middleware، وبيصدّق الـ Header من شبكة البوابة بس.

### الرجوع والقاعدة

**الرجوع بيبدّل الكود، والقاعدة بتفضل زي ما آخر نسخة سابتها.** EF Core بيمشي لقدام بس لوحده.

تغيير اسم عمود بأسلوب Expand / Contract:

| الـ PR | القاعدة | الكود |
| --- | --- | --- |
| 1 | ضيف العمود الجديد | اكتب في الاتنين، واقرا القديم |
| 2 | انسخ الداتا | اكتب في الاتنين، واقرا الجديد |
| 3 | مفيش | الجديد بس |
| 4 | امسح القديم | الجديد بس |

ولو بتمسح عمود `NOT NULL`: خلّيه يقبل `NULL` **الأول**، قبل ما الكود يبطّل يكتب فيه.

### Delivery و Deployment

| Continuous Delivery | Continuous Deployment |
| --- | --- |
| **جاهز** للنشر دايمًا، وبني آدم يدوس. | **بيتنشر** لوحده بعد الـ Merge. ده اللي عندنا. |

## 15.8: Game Day

**الميت مبيبعتش رسالة إنه مات.** تنبيه الـ DLQ سكت لما الـ Catalog وقف، لأن الأرقام نفسها بطّلت تيجي.

| النوع | مين بيقول | مثال |
| --- | --- | --- |
| White-box | الخدمة نفسها | رسايل في الـ DLQ |
| Black-box | حد من بره بيخبط | `probe_success` |

### إعدادات التنبيه

| الإعداد | بيعمل إيه |
| --- | --- |
| `for: 1m` | متنبهش غير لو الوقوع طوّل، عشان النشر العادي ميرنّش. |
| `group_wait: 30s` | استنى شوية، ولو فيه تنبيهات تانية اجمعهم. |
| `repeat_interval: 4h` | لو لسه واقع، فكّرني بعد 4 ساعات. |
| `noDataState` | في الـ DLQ عادي (OK)، وفي فحص الخدمات إنذار (Alerting). |

### RabbitMQ وقع

الـ Checkout رجّع 202 عادي، والرسالة استنت في الـ Outbox، ولما RabbitMQ رجع الطلب كمّل لوحده. **الموديول 7 اشتغل بجد.**

### الحاجات اللي بتبوظ بالراحة

| المشكلة | الحل |
| --- | --- |
| الصور القديمة بتملا الهارد | `docker image prune` لأقدم من 72 ساعة بعد كل نشر ناجح. |
| ثغرة اتكشفت بعد البناء | فحص ليلي للصور المنشورة. |
| السيرفر أو Caddy وقع | UptimeRobot من بره. |

**من جوه بيقولك «ليه»، ومن بره بيقولك «الزبون متضايق».**

## 15.9: Kubernetes

| الاسم | هو إيه |
| --- | --- |
| Kubernetes | البرنامج اللي بيشغّل الكونتينرات على أجهزة كتير ويراقبها. |
| `kind` | بيعملك نسخة منه جوه كونتينر على جهازك، للتعلّم. |
| `kubectl` | بتكلّمه بيه، زي `sqlcmd` مع SQL Server. |
| Pod | أصغر حاجة بتشتغل، غالبًا كونتينر واحد. |
| Deployment | «عايز نسختين دايمًا». بيعوّض اللي يموت. |
| Service | اسم ثابت بيوزّع على الـ Pods بالملصق (label). |
| `readinessProbe` | «إزاي تعرف إني جاهز أستقبل زباين». |

- **بتقول عايز إيه، مش اعمل إيه.** مسح Pod بإيدك مش بيوقف حاجة، غيّر `replicas`.
- **التحديث:** الجديد يجهز الأول، وبعدين القديم يخرج. من غير `readinessProbe` فيه طلبات بتقع.
- **`apply`** بيبدأ التحديث، و **`rollout status`** بيتفرج بس، و **`rollout undo`** بيرجّع **بإيدك**. مفيش رجوع تلقائي.
- **`port-forward`** بيمسك Pod واحد بس وللتجربة، والخدمات بتكلّم بعض بالـ Service.

### Compose ولا Kubernetes؟

| Compose | Kubernetes |
| --- | --- |
| سيرفر واحد، وشخص أو اتنين، وثواني وقوف مقبولة. | أكتر من سيرفر، أو نشر من غير وقوف، وفريق بيعرف يديره. |

## أسئلتك وإجاباتها

| الدرس | سؤالك | الإجابة باختصار |
| --- | --- | --- |
| 15.0 | إزاي الكونتينر بيقرا فولدر مش جواه؟ | الـ Mount شباك على فولدر السيرفر. |
| 15.0 | Caddy بيطلب الشهادات إزاي؟ كتبنا إيه؟ | ولا حاجة. اسم الدومين كفاية، وهو بيطلبها لوحده. |
| 15.0 | لازمة `GIT_SSH_COMMAND`؟ | ssh بيدوّر على أسماء مفاتيح معينة، فبنقوله يستخدم أنهي واحد. |
| 15.1 | ssh بيعرف يجرّب أنهي مفتاح؟ | جهازك بيعرض مفاتيحه واحد واحد، والسيرفر يقول أيوه أو لأ. |
| 15.1 | أراجع صلاحيات يوزر إزاي؟ | `sudo -l -U name` و `getent group sudo`. |
| 15.2 | يعني إيه checkout؟ وبيجيب إيه؟ | الروبوت بيجيب الكود. آخر نسخة بس، إلا لو `fetch-depth: 0`. |
| 15.2 | ليه الـ Push المباشر على main اترفض قبل الاختبار؟ | القاعدة: مفيش Push على main خالص. الاختبار على الـ PR. |
| 15.3 | ليه منبنيش على السيرفر، ما الرامات بترجع؟ | التحديثات بتحصل والمتجر شغال، والرجوع يبقى تاج قديم في ثواني. |
| 15.3 | فايدة `exit-code: 1` لو أنا هشوف الثغرة؟ | مع 0 العلامة خضرا، ومحدش بيقرا اللوج. |
| 15.4 | الروبوت معاه المفتاح الخاص بس، بيبعت العام إزاي؟ | العام بيتحسب من الخاص (`ssh-keygen -y`). |
| 15.5 | ليه Keycloak ورا Caddy و Redis لأ؟ | الزبون نفسه بيفتح صفحة الدخول. Redis محدش من بره محتاجه. |
| 15.5 | ليه `docker ps` مش بيعرض البصمة؟ | بيقصّها. استخدم `--no-trunc` أو `docker inspect`. |
| 15.5 | ليه نعمل Clone كامل والصور جاهزة؟ | محتاجين ملفات compose والملفات اللي بتتعمل Mount. |
| 15.6 | ليه البوابة هي اللي تعمل الشبكة؟ | الشبكة بتتمسح مع صاحبها، والبوابة عمرها أطول. |
| 15.6 | `external` يعني إيه؟ | الشبكة موجودة، ادخلها ومتعملهاش. |
| 15.6 | صفحة الدخول بتتعمل في الفرونت؟ | الفرونت فيه زرار، والصفحة نفسها في Keycloak. |
| 15.6 | بعد الدخول الفرونت معاه التوكن؟ | بيرجعله Code في الرابط، وهو يبدّله بتوكن. |
| 15.6 | Keycloak على `127.0.0.1:8180`، إزاي بيفتح من بره؟ | Caddy بيكلّمه على شبكة Docker، مش على البورت ده. |
| 15.7 | الـ CI بيرفع الصور قبل الـ Merge ولا بعده؟ | الاتنين، وبرقمين مختلفين. |
| 15.7 | السيرفر هيجيب آخر Commit من أنهي برانش؟ | ولا برانش: بيروح للرقم اللي بعتّه. |
| 15.7 | إزاي الداتابيز مش بترجع وهي كونتينر؟ | الكونتينر برنامج، والداتا في الـ Volume. |
| 15.7 | `$SSH_ORIGINAL_COMMAND` يعني إيه؟ | الكلام اللي الروبوت كتبه، بيوصل للسكريبت كقيمة. |
| 15.7 | الـ Migrate بيشتغل في الرجوع؟ | بيمشي لقدام بس. `Down` لازم تطلبها بإيدك. |
| 15.8 | Prometheus بياخد الأرقام منين؟ | طريقتين: الـ Collector يبعتله، وهو يروح يسأل الـ Blackbox. |
| 15.8 | `UP` في صفحة Targets يعني الخدمة شغالة؟ | لأ، يعني الـ Blackbox رد. بص على `probe_success`. (مسكتها بنفسك) |
| 15.8 | يعني إيه يتصل بالبورت من غير رسالة؟ | TCP Handshake: 3 خبطات صغيرة، و Linux بيرد بالنيابة عن البرنامج. |
| 15.8 | رسايل الـ Outbox بتفضل ولا بتتمسح؟ | الـ Outbox بيتمسح بعد الإرسال، والـ Inbox بيفضل حوالي 5 دقايق. |
| 15.8 | الـ 5 أجهزة إزاي بتوقف بعض؟ | مش بيكلّموا بعض. GitHub هو اللي بيوقفهم. |
| 15.9 | الفرق بين `kind` و `kubectl`؟ | الأول بيعمل الـ Cluster، والتاني بيكلّمه. |
| 15.9 | Kubernetes جوه كل كونتينر عندي؟ | لأ، كونتينر واحد جديد، والخدمات جواه. |
| 15.9 | Kubernetes فوق Docker ولا بداله؟ | الاتنين بيستخدموا `containerd`. فوق Docker هنا بس بسبب `kind`. |
| 15.9 | `apply` بيرجّع القديم لو فيه مشكلة؟ | لأ. القديم ممشيش أصلًا، والرجوع بـ `undo` بإيدك. |

## المشاكل اللي قابلتها وحلولها

| # | العَرَض | السبب | الحل |
| --- | --- | --- | --- |
| 1 | `Too many authentication failures` | 6 مفاتيح بيتعرضوا، والسيرفر بيقبل 6 محاولات بس | `IdentitiesOnly yes` وتنضيف المفاتيح القديمة |
| 2 | `Invalid workflow file` والفحص واقف على Expected | `images:` من غير مسافات في أول السطر | ظبط المسافات تحت `jobs:` |
| 3 | `connection reset by peer` في الـ pull | مشكلة شبكة مؤقتة مع GHCR | إعادة المحاولة، وبقت جوه السكريبت |
| 4 | الـ Portfolio وقع دقايق بعد تغيير اسم الشبكة | الكونتينر فضل مربوط بالشبكة القديمة | `docker compose up -d --force-recreate` |
| 5 | الروبوت دخل ترمنال كامل | المفتاح كان في سطر لوحده من غير `command=` | سطر واحد بس لكل مفتاح |
| 6 | زبون واحد يمنع كل الزباين | الـ Gateway شايف عنوان Caddy للكل | `UseForwardedHeaders` وشبكات موثوقة |
| 7 | Prometheus مشافش الإعدادات الجديدة | Compose بيقارن تعريف الخدمة مش محتوى الملفات | السكريبت بيعيد المراقبة لو `observability/` اتغير |
| 8 | مفيش تنبيه لما خدمة وقعت | التنبيه الوحيد كان معتمد على أرقام الخدمة نفسها | Blackbox Exporter |
| 9 | الصفحة الرئيسية لـ `auth.` بترجّع 404 | Keycloak بيحوّل على `/admin` المقفول | طبيعي. استخدم رابط الـ Realm |
| 10 | `system doesn't allow 2 identical monitors` | المراقب كان اتعمل خلاص | تعديل الموجود بدل عمل واحد جديد |

## الملخص

### نقاط لازم تفتكرها

1. **أي حاجة على السيرفر لازم يكون أصلها في Git.** اللي يتعدل بالإيد بيضيع أو يكدب.
2. **الـ CI بيقولك، والحماية بتمنعك.**
3. **ادّي كل روبوت أقل صلاحية تكفيه.** جروب `docker` يساوي root.
4. **الرجوع بيرجّع الكود، مش الداتا.**
5. **بعد أي رجوع: `git revert`.**
6. **كود الرجوع اللي متجربش مش موجود.** اكسرها بقصد وإنت مستعد.
7. **المراقبة بتشوف من مكانها بس.** واحدة من جوه، وواحدة من بره.
8. **اختار الأداة حسب المشكلة.** سيرفر واحد يعني Compose.

### الثغرات المفتوحة بعد الموديول

- ⚠️ مفيش Backups للقواعد، ومفيش مراقبة للهارد (Node Exporter).
- ⚠️ الخدمات بتدخل القاعدة بـ `sa`.
- ⚠️ كل نشر فيه ثواني وقوف، والنسخة البايظة لحد 3 دقايق.
- ⚠️ الصور بتتبني مرتين (قبل الـ Merge وبعده).
- ⚠️ عدّاد الـ Rate Limiting في الذاكرة، مش في Redis.
- ⚠️ مفيش مخزن دائم للـ Traces واللوجز.
- ⚠️ مفيش واجهة أمامية، ومفيش Endpoint أو Seed لإضافة منتجات (اتضافوا بـ SQL على السيرفر).

## اختبر نفسك

**نتيجتك: 9 من 10 في الأول، و 10 من 10 في التاني.** السؤال اللي غلطت فيه معلّم عليه ❌.

| # | السؤال | الإجابة |
| --- | --- | --- |
| 1 | بورت `8080:8080` و UFW قافله، بيتفتح؟ | أيوه. Docker بيفتحه من ورا UFW. |
| 2 | ليه الروبوت مش في جروب `docker`؟ | الجروب ده يساوي root. |
| 3 | الروبوت كتب `docker ps`، إيه اللي يتنفذ؟ | `deploy-shop`، والكلام يوصله كقيمة فيرفضها. |
| 4 | إيه اللي بيخلّي GitHub أحمر بعد الرجوع؟ | `exit 1`. |
| 5 | السيرفر رجع لوحده، ليه `git revert`؟ | `main` لسه فيه الغلطة. |
| 6 | نسخة مسحت عمود وبعدين رجعنا؟ | العمود لسه ممسوح. |
| 7 | ليه كل الزباين اتمنعوا مع واحد؟ | الـ Gateway شايفهم كلهم بعنوان Caddy. |
| 8 | ليه RabbitMQ مش في `/health/ready`؟ | البوابة هتقفل المتجر كله من غير داعي. |
| 9 ❌ | Caddy وقف، ليه Grafana سكت؟ | الفحص الداخلي بيكلّم الخدمات من غير ما يعدّي على Caddy. |
| 10 | نسخة مش بتعدّي `readinessProbe`؟ | القديم يفضل يرد، والتحديث يقف لحد ما تتصرف. |
| 11 | ليه البوابة هي صاحبة الشبكة؟ | عمرها أطول من المتجر. |
| 12 | ليه Digest؟ | التاج ممكن يتنقل، والبصمة لأ. |
| 13 | مين بيمنع الـ Merge؟ | حماية `main`. |
| 14 | بصمة السيرفر بتحمي من إيه؟ | سيرفر مزيّف. |
| 15 | ليه فولدر جديد وبعدين `current`؟ | الزائر ميشوفش خليط. |
| 16 | ليه `cancel-in-progress: false`؟ | النشر ميتقطعش في النص. |
| 17 | غيّرت `prometheus.yml` ومشافهوش؟ | تعريف الخدمة متغيرش، فمتعملتش من جديد. |
| 18 | لو شلنا `for: 1m`؟ | الموبايل يرن مع كل نشر. |
| 19 | الفحص الليلي أحمر والكود متلمسش؟ | ثغرة جديدة اتكشفت في مكتبة جوه الصورة. |
| 20 | خدمة في Kubernetes تكلّم التانية بإيه؟ | اسم الـ Service. |

### أسئلة الإنترفيو

1. **إيه الفرق بين CI و Continuous Delivery و Continuous Deployment؟**
   - CI بيتأكد إن الكود سليم. Delivery يعني جاهز للنشر دايمًا. Deployment يعني بيتنشر لوحده.
2. **إزاي تدّي نظام نشر صلاحية على السيرفر بأمان؟**
   - يوزر لوحده، ومفتاح بأمر واحد إجباري، و sudo لسكريبت واحد، والسكريبت بيتحقق من المدخلات.
3. **النشر فشل ورجعت للقديم. إيه اللي مش بيرجع؟**
   - القاعدة، والرسايل اللي اتبعتت. والحل Expand / Contract.
4. **إزاي تغيّر إعدادات Reverse Proxy شغال؟**
   - التغيير في Git، ثم `validate`، ثم خطة رجوع، ثم التطبيق، ثم اختبار المواقع القديمة الأول.
5. **ليه متصدّقش `X-Forwarded-For` من أي حد؟**
   - أي حد يقدر يكتبه، فيهرب من الـ Rate Limit أو يلبّسها لغيره. صدّق البوابة بتاعتك بس.
6. **إيه Alert Fatigue؟**
   - تنبيهات كتير على الفاضي، فالناس تبطّل تبص. الحل `for` والتجميع وتنبيه على المشاكل الحقيقية بس.
7. **ليه مراقبة داخلية وخارجية؟**
   - الداخلية بتقول مين وقع بالظبط، والخارجية بتشوف اللي الزبون شايفه.
8. **البورت بيرد، يبقى الخدمة سليمة؟**
   - لأ. ممكن الهارد مليان أو الاستعلامات واقفة. لازم فحص بيعمل شغل حقيقي.
9. **ليه مستخدمتش Kubernetes؟**
   - سيرفر واحد، فأهم ميزة فيه مش هستفيد منها. جربته، وكان بياخد حوالي نص جيجا وهو فاضي. وهنقل عليه لو احتجت أكتر من سيرفر أو نشر من غير وقوف.
10. **شغّلت 3 نسخ من الـ Gateway والحد 20، الزبون يعدّي كام؟**
    - لحد 60، لأن كل نسخة عدّادها في ذاكرتها. الحل عدّاد مشترك في Redis.

### الأوامر المهمة

```bash
# Server: deploy one commit by hand
sudo deploy-shop <full commit sha>

# Server: status and logs of the shop
cd /srv/shop
sudo docker compose ps
sudo docker compose logs <service> --tail 50

# Server: update the edge (always validate first)
cd /srv/infra && sudo git pull
sudo docker run --rm -v /srv/infra/edge/Caddyfile:/etc/caddy/Caddyfile:ro \
  caddy:2.11.9-alpine caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile
cd edge && sudo docker compose restart

# Undo a merge on main (from a new branch, then open a PR)
git revert --no-edit -m 1 HEAD

# Kubernetes on the laptop
kind create cluster --name shop
kubectl apply -f k8s/gateway.yaml
kubectl rollout status deployment/gateway
kubectl rollout undo deployment/gateway
kind delete cluster --name shop
```

# الشرح الكامل: كل درس بخطواته

اللي فات كان للمراجعة السريعة. من هنا كل درس بالتفصيل: المشكلة، والأوامر، والملفات الحقيقية، والتجربة ونتيجتها، وأسئلتك فيه. لو عايز تعمل سيرفر جديد من الصفر، امشي من هنا بالترتيب.

**علامات ثابتة في الأوامر:**

| اللي مكتوب | معناه |
| --- | --- |
| `ssh vps` | ادخل السيرفر بيوزر `ahmed`. كل أوامر السيرفر بتتكتب منه وبـ `sudo`. |
| `<...>` | حط القيمة بتاعتك مكانها. |
| باسورد أو رابط سري | عمره ما يتكتب في Git ولا في شات. |

## الدرس 15.0 كامل: نقل الجار ومسح المشروع القديم

### كام مصطلح قبل ما نبدأ

| المصطلح | بالبلدي |
| --- | --- |
| السيرفر | جهاز زي جهازك، شغال 24 ساعة، وليه عنوان على الإنترنت. |
| DNS | دليل التليفونات: بيحوّل الاسم لعنوان. |
| سجل A | سطر في الدليل: الاسم ده عنوانه كذا. |
| TTL | الإجابة دي تتحفظ قد إيه قبل ما حد يسأل تاني. |
| Host header | الطلب نفسه مكتوب فيه اسم الموقع، فـ Caddy يعرف يوديه فين. |

### المشكلة اللي اكتشفتها بإيدك

كنا فاكرين الـ Portfolio مستضاف في مكان تاني. `curl -I` ورّانا إن اللي بيرد هو Caddy بتاع `system-design`. والأدلة الخمسة:

1. Caddy كان خدمة جوه compose المشروع القديم.
2. الـ Caddyfile كان فيه `ahmed-nagi.pro` جنب المشروع.
3. ملفات الـ Portfolio كانت معمول لها Mount من بيت اليوزر `deploy`.
4. الملفات على السيرفر كانت مختلفة عن اللي في Git (Drift).
5. Caddy كان فيه `depends_on` على الـ API. لو الـ API مقامش، الـ Portfolio ميقومش.

وفوق ده، الـ Workflow القديم كان بيكتب فوق الـ Caddyfile مع أي Push. قنبلة موقوتة.

### الخطوات

**1. ريبو `infra`** (Private) على جهازك:

```bash
mkdir infra && cd infra && git init
mkdir edge
scp root@13.140.223.133:/home/deploy/app/Caddyfile edge/Caddyfile
```

`scp` بينسخ ملف بين جهازين عن طريق SSH.

**2. ملف البوابة** `edge/compose.yaml` (شكله النهائي بعد 15.6):

```yaml
name: edge

services:
  caddy:
    image: caddy:2.11.9-alpine
    restart: unless-stopped
    ports:
      - "80:80"
      - "443:443"
      - "443:443/udp"
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - /srv/portfolio:/srv/portfolio:ro
      - caddy_data:/data
      - caddy_config:/config
    logging:
      driver: json-file
      options:
        max-size: "10m"
        max-file: "3"

volumes:
  caddy_data:
  caddy_config:

networks:
  default:
    name: edge
```

| السطر | ليه |
| --- | --- |
| `name: edge` | اسم المشروع. ده اللي بيفصله عن المتجر، مش الفولدر. |
| `443:443/udp` | لـ HTTP/3. |
| `:ro` | قراية بس. Caddy ميقدرش يعدّل ملفاتك. |
| `caddy_data` | الشهادات بتتحفظ هنا. لو اتمسح، يطلبها من جديد. |
| مفيش `depends_on` | البوابة متعتمدش على أي مشروع. |

**3. الـ Caddyfile** (شكله النهائي):

```
ahmed-nagi.pro {
	root * /srv/portfolio/current
	encode zstd gzip
	file_server
	# plus the security headers block (HSTS, CSP, nosniff...), see infra/edge/Caddyfile
	@assets path /assets/*
	header @assets Cache-Control "public, max-age=604800"
}

www.ahmed-nagi.pro {
	redir https://ahmed-nagi.pro{uri} permanent
}

shop.ahmed-nagi.pro {
	reverse_proxy ecommerce-gateway-api:8080
}

auth.ahmed-nagi.pro {
	@admin path /admin*
	respond @admin 404
	reverse_proxy ecommerce-keycloak:8080
}

grafana.ahmed-nagi.pro {
	reverse_proxy ecommerce-grafana:3000
}
```

| السطر | بالبلدي |
| --- | --- |
| `root *` | الملفات موجودة هنا. |
| `file_server` | اعرضها زي ما هي. |
| `encode` | اضغطها قبل ما تبعتها. |
| `redir ... permanent` | حوّل `www` للاسم الأساسي. |
| `reverse_proxy` | ابعت الطلب للكونتينر ده. |

ومفيش سطر للشهادات: Caddy لما يشوف اسم دومين، بيطلب شهادته من Let's Encrypt لوحده وبيجددها.

**4. نقل الملفات** (القديم لسه شغال):

```bash
mkdir -p /srv/portfolio
cp -a /home/deploy/portfolio-www/current /srv/portfolio/current
chown -R root:root /srv/portfolio
diff -r /home/deploy/portfolio-www/current /srv/portfolio/current && echo SAME
```

`cp -a` بينسخ بكل الخصائص، و `diff -r` بيقارن الفولدرين.

**5. السيرفر يقرا ريبو Private:** مفتاح للقراية بس (Deploy Key):

```bash
ssh-keygen -t ed25519 -N "" -f /root/.ssh/infra_deploy
cat /root/.ssh/infra_deploy.pub    # add it in GitHub: infra > Settings > Deploy keys
GIT_SSH_COMMAND="ssh -i /root/.ssh/infra_deploy -o IdentitiesOnly=yes" \
  git clone git@github.com:<user>/infra.git /srv/infra
cd /srv/infra
git config core.sshCommand "ssh -i /root/.ssh/infra_deploy -o IdentitiesOnly=yes"
```

**6. المراجعة ثم التبديل:**

```bash
docker run --rm -v /srv/infra/edge/Caddyfile:/etc/caddy/Caddyfile:ro \
  caddy:2.11.9-alpine caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile
cd /srv/infra/edge && docker compose pull
cd /home/deploy/app && docker compose stop caddy && cd /srv/infra/edge && docker compose up -d
```

عملنا `pull` قبلها عشان وقت الوقوف يبقى ثواني. واستخدمنا `stop` مش `down` عشان لو حصلت مشكلة نرجّع القديم بـ `start`.

**7. مسح القديم** (بعد ما اتأكدنا):

```bash
cd /home/deploy/app && docker compose down -v --rmi all
ps -u deploy; crontab -l -u deploy; ls -la /home/deploy
deluser --remove-home deploy
```

والريبو نفسه فضل مفتوح زي ما طلبت. اتشال منه بس الـ Job والأسرار اللي كانت بتدخل السيرفر.

### أسئلتك في الدرس

| السؤال | الإجابة |
| --- | --- |
| Caddy و YARP الاتنين Reverse Proxy؟ | أيوه. Caddy قدام كل المواقع، و YARP جوه المتجر قدام الخدمات. |
| الـ Portfolio كان جوه كونتينر الـ API؟ | لأ. `depends_on` ترتيب تشغيل بس. |
| `/srv/portfolio` كان موجود قبل كده؟ | كان جوه الكونتينر القديم بس، مش على السيرفر. |
| لازم `pull` قبل `up`؟ | مش لازم، بس بيقصّر وقت الوقوف. |
| الـ Deploy Key المسروق يعمل إيه؟ | يقرا ريبو `infra` بس. أما الـ PAT فبيوصل لحسابك كله. |

## الدرس 15.1 كامل: تأمين السيرفر

### حجم المشكلة

```bash
sudo lastb | wc -l
sudo lastb | awk '{print $1}' | sort | uniq -c | sort -rn | head
```

النتيجة: 148,569 محاولة فاشلة، منهم 54,669 باسم `root`. وده طبيعي لأي سيرفر على الإنترنت.

### 1. يوزر ليك بمفتاح

على السيرفر:

```bash
adduser ahmed
usermod -aG sudo ahmed
```

على جهازك:

```bash
ssh-keygen -t ed25519 -f ~/.ssh/vps_ahmed
ssh-copy-id -i ~/.ssh/vps_ahmed.pub -o PubkeyAuthentication=no ahmed@13.140.223.133
```

وملف `~/.ssh/config`:

```
Host github.com
  IdentityFile ~/.ssh/<your github key>
  IdentitiesOnly yes

Host vps
  HostName 13.140.223.133
  User ahmed
  IdentityFile ~/.ssh/vps_ahmed
  IdentitiesOnly yes
```

| الحاجة | معناها |
| --- | --- |
| المفتاح الخاص | عندك إنت بس. |
| المفتاح العام | على السيرفر في `~/.ssh/authorized_keys`. |
| Passphrase | باسورد على ملف المفتاح نفسه. **جهازك** بيسأل عليها، مش السيرفر. |
| باسورد `ahmed` | لسه مهم، لأنه بتاع `sudo`. |

**ليه `ahmed` مش في جروب `docker`؟** لأنه يساوي root من غير باسورد. بنكتب `sudo docker`.

### 2. قفل root والباسورد

الملف في `infra/server/ssh/00-hardening.conf`:

```
PermitRootLogin no
PasswordAuthentication no
KbdInteractiveAuthentication no
PubkeyAuthentication yes
```

```bash
cd /srv/infra && sudo git pull
sudo cp server/ssh/00-hardening.conf /etc/ssh/sshd_config.d/
sudo sshd -t
sudo sshd -T | grep -E 'permitrootlogin|passwordauthentication'
sudo systemctl restart ssh
```

| الأمر | بيعمل إيه |
| --- | --- |
| `sshd -t` | راجع الملفات. لو فيه غلطة، متكمّلش. |
| `sshd -T` | اعرض القيم النهائية اللي هتشتغل. |

**اسم الملف مهم:** sshd بياخد أول قيمة يلاقيها. `00` بييجي قبل `50-cloud-init.conf` اللي كان فاتح الباسورد.

**قاعدة الأمان:** سيب الترمنال القديم مفتوح، وجرّب من واحد جديد. ولو اتقفلت برّه، فيه Console في موقع شركة السيرفر.

**التجربة:** الدخول بالمفتاح نجح، وبالباسورد رجّع `Permission denied (publickey)`.

### 3. اليوزر المنسي

كان فيه يوزر `ubuntu` جاي مع السيرفر، ومعاه ملف بيديله `NOPASSWD:ALL`. اتحققنا إنه مش مستخدم، ومسحناه هو والملف:

```bash
last ubuntu; sudo passwd -S ubuntu; sudo ps -u ubuntu; sudo crontab -l -u ubuntu
sudo deluser --remove-home ubuntu
sudo rm /etc/sudoers.d/90-cloud-init-users
sudo visudo -c
```

### 4. Swap

```bash
sudo fallocate -l 4G /swapfile
sudo chmod 600 /swapfile
sudo mkswap /swapfile
sudo swapon /swapfile
sudo cp /etc/fstab /etc/fstab.bak
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab
sudo findmnt --verify
echo 'vm.swappiness = 10' | sudo tee /etc/sysctl.d/99-swappiness.conf
sudo sysctl --system
```

- الـ Swap مساحة على الهارد بتتستخدم لو الرامات خلصت. أبطأ بكتير، بس أحسن من إن Linux يقتل قاعدة البيانات (OOM Killer).
- `swappiness = 10`: متستخدمهاش غير للضرورة.
- ليه `sudo tee -a` مش `sudo echo >>`؟ لأن `>>` بينفذه الـ Shell بتاعك من غير sudo.

بعدها عملنا reboot: الـ Swap رجع، والبوابة قامت لوحدها.

### 5. Docker بيعدّي UFW

| التجربة | من جهازك |
| --- | --- |
| `-p 8080:80` | فتح، رغم إن UFW قافل 8080. |
| `-p 127.0.0.1:8080:80` | مفتحش من بره، وفتح من السيرفر نفسه. |

```bash
sudo ss -tlnp
```

الأمر ده بيوريك مين سامع على أنهي بورت. **القاعدة: البوابة بس اللي بتنشر للعالم.** ولو عايز أداة داخلية من جهازك، استخدم نفق:

```bash
ssh -L 9090:127.0.0.1:9090 vps
```

### أسئلتك في الدرس

| السؤال | الإجابة |
| --- | --- |
| ليه الإعدادات محتاجة restart؟ | sshd بيقرا ملفاته وهو بيقوم. |
| بصمة السيرفر (Host Key) إيه؟ | بطاقة السيرفر. أول مرة جهازك بيحفظها، ولو اتغيرت بيحذرك. |
| NOPASSWD يعني من غير sudo؟ | لأ، يعني sudo من غير باسورد. مقبول لأمر واحد محدد بس. |
| الـ Swap بيمنع الوقوع؟ | بيأخّره. الحل الحقيقي قياس الرامات وحدود الكونتينرات. |

## الدرس 15.2 كامل: أول CI

### قبلها: ملف سري كان في Git

`grafana.env` كان متسجّل في Git مع إنه في `.gitignore`. الـ `.gitignore` مش بيشيل حاجة متسجلة أصلًا:

```bash
git rm --cached grafana.env
git commit -m "15.2 part 1: stop tracking grafana.env"
```

وغيّرنا الباسورد، لأن الملف **لسه موجود في التاريخ**. القاعدة: سر اتنشر يعني يتغير.

### المصطلحات

| المصطلح | معناه |
| --- | --- |
| Workflow | ملف YAML بيقول الروبوت يعمل إيه وإمتى. |
| Runner | جهاز فاضي من GitHub، بيتمسح بعد ما يخلص. |
| Job | مجموعة خطوات على جهاز واحد. |
| Step | خطوة: يا أمر (`run`)، يا أداة جاهزة (`uses`). |

### ملف `ci.yml` كامل

ده شكله النهائي بعد 15.7، وفيه الـ 3 Jobs:

```yaml
name: CI

on:
  pull_request:
  push:
    branches: [main]

permissions:
  contents: read

jobs:
  build-and-test:
    name: Build and test
    runs-on: ubuntu-24.04
    timeout-minutes: 20
    steps:
      - name: Get the code
        uses: actions/checkout@v7
        with:
          fetch-depth: 0

      - name: Install buf
        uses: bufbuild/buf-action@v1
        with:
          setup_only: true
          version: 1.76.0

      - name: Check gRPC contract (buf breaking)
        if: github.event_name == 'pull_request'
        run: |
          git branch main origin/main
          buf breaking src/Services/Catalog/Catalog.API/Protos --against '.git#branch=main,subdir=src/Services/Catalog/Catalog.API/Protos'

      - name: Install .NET 10
        uses: actions/setup-dotnet@v6
        with:
          dotnet-version: '10.0.x'

      - name: Build
        run: dotnet build ECommerceMicroservices.sln -c Release

      - name: Unit tests
        run: dotnet test --project tests/Ordering.Domain.UnitTests/Ordering.Domain.UnitTests.csproj -c Release

      - name: Integration tests
        run: dotnet test --project tests/Ordering.API.IntegrationTests/Ordering.API.IntegrationTests.csproj -c Release

  images:
    name: Image ${{ matrix.service.name }}
    needs: build-and-test
    runs-on: ubuntu-24.04
    timeout-minutes: 20
    permissions:
      contents: read
      packages: write
    strategy:
      matrix:
        service:
          - name: catalog-api
            dockerfile: src/Services/Catalog/Catalog.API/Dockerfile
          - name: basket-api
            dockerfile: src/Services/Basket/Basket.API/Dockerfile
          - name: ordering-api
            dockerfile: src/Services/Ordering/Ordering.API/Dockerfile
          - name: gateway-api
            dockerfile: src/ApiGateways/Gateway.API/Dockerfile
          - name: web-bff
            dockerfile: src/ApiGateways/Web.Bff/Dockerfile
    steps:
      - name: Get the code
        uses: actions/checkout@v7

      - name: Log in to GHCR
        uses: docker/login-action@v4
        with:
          registry: ghcr.io
          username: ${{ github.actor }}
          password: ${{ secrets.GITHUB_TOKEN }}

      - name: Build and push ${{ matrix.service.name }}
        uses: docker/build-push-action@v7
        with:
          context: .
          file: ${{ matrix.service.dockerfile }}
          push: true
          tags: ghcr.io/ahmednagi96/ecommerce-${{ matrix.service.name }}:${{ github.event.pull_request.head.sha || github.sha }}

      - name: Scan ${{ matrix.service.name }} for vulnerabilities
        uses: aquasecurity/trivy-action@ed142fd0673e97e23eac54620cfb913e5ce36c25 # v0.36.0
        with:
          image-ref: ghcr.io/ahmednagi96/ecommerce-${{ matrix.service.name }}:${{ github.event.pull_request.head.sha || github.sha }}
          severity: CRITICAL,HIGH
          ignore-unfixed: true
          exit-code: "1"

  deploy:
    name: Deploy to server
    needs: images
    if: github.event_name == 'push' && github.ref == 'refs/heads/main'
    runs-on: ubuntu-24.04
    timeout-minutes: 15
    concurrency:
      group: deploy-shop
      cancel-in-progress: false
    env:
      SERVER: shop-deploy@13.140.223.133
    steps:
      - name: Give the robot its SSH key
        env:
          DEPLOY_SSH_KEY: ${{ secrets.DEPLOY_SSH_KEY }}
          DEPLOY_KNOWN_HOSTS: ${{ secrets.DEPLOY_KNOWN_HOSTS }}
        run: |
          install -m 700 -d ~/.ssh
          printf '%s\n' "$DEPLOY_SSH_KEY" > ~/.ssh/id_ed25519
          chmod 600 ~/.ssh/id_ed25519
          printf '%s\n' "$DEPLOY_KNOWN_HOSTS" > ~/.ssh/known_hosts

      - name: Deploy this commit
        run: ssh "$SERVER" "${{ github.sha }}"

      - name: Smoke test from the internet
        run: |
          curl -fsS https://shop.ahmed-nagi.pro/health/live
          curl -fsS https://shop.ahmed-nagi.pro/catalog/api/products/11111111-1111-1111-1111-111111111111
```

### الجزء الأول: `build-and-test`

| السطر | ليه |
| --- | --- |
| `permissions: contents: read` | أقل صلاحية ممكنة. |
| `ubuntu-24.04` مش `latest` | النسخة متتغيرش لوحدها. |
| `fetch-depth: 0` | buf محتاج `main` عشان يقارن. |
| buf قبل .NET | أسرع فحص الأول (Fail Fast). |
| `if: ... pull_request` | المقارنة بـ `main` ملهاش معنى وإنت على `main`. |

### الحماية

من **Settings** ثم **Rules** ثم **Rulesets**، واحدة اسمها `Protect main`:

- Pull Request إجباري، بـ 0 موافقات لأنك لوحدك.
- 6 فحوصات لازم تنجح.
- ممنوع Force push ومسح البرانش.
- من غير أي استثناء، حتى ليك.

### التجارب

| التجربة | النتيجة |
| --- | --- |
| غيّرت رقم حقل في `catalog.proto` | buf أحمر، والباقي متشغّلش. |
| كسرت اختبار بقصد | أحمر، وزرار الـ Merge اتقفل. |
| Push مباشر على `main` | اترفض. |

والوقت الكلي 1m23s: البناء 33 ثانية، والتكامل 35 ثانية بـ SQL Server حقيقي.

## الدرس 15.3 كامل: الصور

### Multi-stage build

كل Dockerfile فيه مرحلتين: `sdk` بيبني، و `aspnet` بيشغّل. الصورة النهائية فيها الناتج بس، فأصغر وأأمن.

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
# restore, copy, publish
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS final
COPY --from=build /app/publish .
```

كانت `10.0`، وده تاج بيتحرك لأي `10.0.x` جديد. ثبتناه، وتمن التثبيت إن إصلاحات الأمان مش بتوصل لوحدها. وعشان كده عندنا فحص ليلي.

### الجزء التاني من `ci.yml`: `images`

| السطر | ليه |
| --- | --- |
| `needs: build-and-test` | متبنيش صورة لكود مكسور. |
| `packages: write` | عشان يرفع على GHCR. للـ Job دي بس. |
| `GITHUB_TOKEN` | توكن مؤقت GitHub بيعمله لوحده. |
| `matrix` | 5 نسخ من الـ Job، كل واحدة على جهاز. |
| `context: .` | الـ Dockerfile محتاج ملفات من جذر الريبو. |
| `head.sha \|\| github.sha` | على الـ PR رقم آخر Commit، وبعد الـ Merge رقم الـ Merge. |
| `ignore-unfixed: true` | متوقفنيش على ثغرة ملهاش حل لسه. |

### قصة هجوم مارس 2026

| الخطوة | اللي حصل |
| --- | --- |
| 1 | مهاجم وصل لصلاحيات ريبو `trivy-action`. |
| 2 | نقل التاجات القديمة لكود خبيث بيسرق الأسرار. |
| 3 | اللي كاتب التاج شغّل الكود الخبيث من غير ما يعرف. |
| 4 | اللي كاتب الـ SHA متأثرش، لأن الـ SHA بصمة من الكود نفسه. |

### أسئلتك في الدرس

| السؤال | الإجابة |
| --- | --- |
| ليه `docker pull` والصورة عندي؟ | التاج ممكن يكون اتحرك، والروبوت بيجيب الأحدث. |
| أعرف نسخة .NET اللي جوه الصورة إزاي؟ | `docker run --rm <image> dotnet --list-runtimes`. |
| `images` جزء من jobs؟ | أيوه، وكل Job على جهاز لوحده، فمفيش ملفات مشتركة. |

## الدرس 15.4 كامل: أول CD (الـ Portfolio)

### 1. شكل الفولدرات

```bash
cd /srv/portfolio
sudo mkdir releases
sudo cp -a current releases/ca5b78e
sudo mv current current.old && sudo ln -s releases/ca5b78e current
```

الـ Symlink **نسبي** (`releases/...` مش `/srv/...`)، عشان يشتغل من جوه كونتينر Caddy كمان.

### 2. اليوزر والمفتاح

```bash
sudo adduser --disabled-password --gecos "" portfolio-deploy
sudo chown -R portfolio-deploy:portfolio-deploy /srv/portfolio
ssh-keygen -t ed25519 -N "" -C "github-actions portfolio" -f /tmp/portfolio_deploy
```

والمفتاح العام في `/home/portfolio-deploy/.ssh/authorized_keys` في سطر واحد:

```
restrict ssh-ed25519 AAAA... github-actions portfolio
```

والأسرار في GitHub: `DEPLOY_SSH_KEY` (الخاص)، و `DEPLOY_KNOWN_HOSTS` (ناتج `ssh-keyscan -t ed25519 <ip>`). وقبل ما نثق فيه، قارنّا البصمة من جوه السيرفر:

```bash
ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub
```

| الحاجة | بتثبت إيه |
| --- | --- |
| مفتاح الروبوت | للسيرفر: أنا الروبوت الصح. |
| بصمة السيرفر | للروبوت: أنا السيرفر الصح. |

### 3. الـ Job

```yaml
  deploy:
    name: Deploy
    needs: check
    if: github.event_name == 'push'
    runs-on: ubuntu-24.04
    timeout-minutes: 10
    concurrency: deploy-portfolio
    env:
      SERVER: portfolio-deploy@13.140.223.133
      RELEASE: ${{ github.sha }}
    steps:
      - name: Get the code
        uses: actions/checkout@v7

      - name: Build the site
        run: sh scripts/build.sh https://ahmed-nagi.pro

      - name: Set up SSH
        run: |
          mkdir -p ~/.ssh
          echo "${{ secrets.DEPLOY_SSH_KEY }}" > ~/.ssh/id_ed25519
          chmod 600 ~/.ssh/id_ed25519
          echo "${{ secrets.DEPLOY_KNOWN_HOSTS }}" > ~/.ssh/known_hosts

      - name: Upload the new release
        run: rsync -a dist/ "$SERVER:/srv/portfolio/releases/$RELEASE/"

      - name: Switch to the new release
        run: ssh "$SERVER" "cd /srv/portfolio && ln -sfn releases/$RELEASE current.tmp && mv -T current.tmp current"

      - name: Check the live site
        run: curl -fsS https://ahmed-nagi.pro/ | grep -q "Ahmed Nagi"

      - name: Keep the last 5 releases
        run: ssh "$SERVER" "cd /srv/portfolio/releases && ls -1t | tail -n +6 | xargs -r rm -rf --"
```

| السطر | بالبلدي |
| --- | --- |
| `rsync -a dist/` | ارفع الملفات لفولدر جديد باسم الـ Commit. |
| `ln -sfn ... current.tmp` | اعمل اختصار جديد على جنب. |
| `mv -T` | بدّله في لحظة واحدة. |
| `tail -n +6 \| xargs rm` | سيب آخر 5 نسخ، وامسح الباقي. |

### 4. الرجوع

```bash
cd /srv/portfolio
ls -1t releases
sudo -u portfolio-deploy ln -sfn releases/<old sha> current.tmp
sudo -u portfolio-deploy mv -T current.tmp current
```

وبعدها `git revert`، وإلا أول Push هيرجّع الغلطة.

## الدرس 15.5 كامل: المتجر على السيرفر

### 1. القياس الأول

```bash
docker stats --no-stream
```

| الحاجة | الذاكرة على الجهاز |
| --- | --- |
| الـ 3 قواعد | حوالي 850 ميجا لكل واحدة |
| الـ 3 APIs | 130 لـ 145 ميجا |
| Keycloak | 290 (وعلى السيرفر 581) |
| الباقي كله | حوالي 500 |

المجموع حوالي 3.8 جيجا من 7.8. فسبنا الـ 3 قواعد زي ما هي.

### 2. ملف واحد، وقيم مختلفة

```yaml
image: ghcr.io/ahmednagi96/ecommerce-catalog-api:${IMAGE_TAG:-local}
ASPNETCORE_ENVIRONMENT: ${ASPNETCORE_ENVIRONMENT:-Development}
MSSQL_PID: ${MSSQL_PID:-Developer}
command: ["${KEYCLOAK_COMMAND:-start-dev}", "--import-realm"]
KC_HOSTNAME: ${KC_HOSTNAME:-http://localhost:8180}
```

وملف `/srv/shop/.env` على السيرفر بس:

```
IMAGE_TAG=<full commit sha>
ASPNETCORE_ENVIRONMENT=Production
MSSQL_PID=Express
KEYCLOAK_COMMAND=start
KC_HOSTNAME=https://auth.ahmed-nagi.pro
COMPOSE_FILE=docker-compose.yml:compose.server.yaml
```

- **Express مش Developer:** نسخة Developer ممنوعة في الإنتاج. وحدود Express بعيدة عننا.
- **تثبيت صور الطرف التالت:** `image: redis:8-alpine@sha256:...`. البصمة من `docker image inspect --format '{{index .RepoDigests 0}}' <image>`.

### 3. Keycloak للإنتاج

```yaml
  keycloak-db:
    image: postgres:18-alpine@sha256:8b91ad9fee480dd9c050dd82285299bd6922db2a7cf19afb00fdb936ec561ce5
    container_name: ecommerce-keycloak-db
    restart: unless-stopped
    networks:
      - ecommerce
    env_file:
      - ./keycloak.env
    environment:
      POSTGRES_DB: keycloak
      POSTGRES_USER: keycloak
    volumes:
      - keycloak-db-data:/var/lib/postgresql
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U keycloak -d keycloak"]
      interval: 5s
      timeout: 3s
      retries: 20
    logging: *default-logging
    deploy:
      resources:
        limits:
          memory: 256m

  keycloak:
    image: quay.io/keycloak/keycloak:26.8.2
    container_name: ecommerce-keycloak
    command: ["${KEYCLOAK_COMMAND:-start-dev}", "--import-realm"]
    restart: unless-stopped
    networks:
      - ecommerce
    env_file:
      - ./keycloak.env
    environment:
      KC_HEALTH_ENABLED: "true"
      KC_HOSTNAME: ${KC_HOSTNAME:-http://localhost:8180}
      KC_HOSTNAME_BACKCHANNEL_DYNAMIC: "true"
      KC_HTTP_ENABLED: "true"
      KC_PROXY_HEADERS: xforwarded
      KC_DB: postgres
      KC_DB_URL: jdbc:postgresql://keycloak-db:5432/keycloak
      KC_DB_USERNAME: keycloak
```

| السطر | بالبلدي |
| --- | --- |
| `KC_HOSTNAME` | العنوان اللي الناس بتكلمني عليه، وبيتكتب جوه التوكن (issuer). |
| `KC_HOSTNAME_BACKCHANNEL_DYNAMIC` | الخدمات من جوه تقدر تكلمني بـ `keycloak:8080`. |
| `KC_HTTP_ENABLED` | اقبل HTTP، لأن Caddy هو اللي ماسك HTTPS. |
| `KC_PROXY_HEADERS` | صدّق الـ Headers اللي البوابة بتحطها. زي TrustProxies في Laravel. |
| `KC_DB_URL` | الـ Connection String بتاعه. |

`POSTGRES_PASSWORD` و `KC_DB_PASSWORD` **نفس القيمة**: الأول القاعدة بتتعمل بيه، والتاني Keycloak بيدخل بيه.

### 4. الأسرار والتشغيل

```bash
cd /srv && sudo git clone https://github.com/ahmednagi96/ecommercemicroservices shop
echo "$(openssl rand -base64 18 | tr -d '/+=')Aa1"    # one new password per secret
sudo chmod 600 /srv/shop/.env /srv/shop/*.env /srv/shop/src/Services/*/.env
cd /srv/shop
sudo docker compose config --quiet && echo OK
sudo docker compose pull
sudo docker compose up -d --no-build
```

7 ملفات سرية: `.env`، و `rabbitmq.env`، و `keycloak.env`، و `grafana.env`، و `.env` لكل خدمة من التلاتة. `Aa1` في الآخر عشان شروط باسورد SQL Server.

### 5. باسوردات المستخدمين

باسوردات `ahmed` و `sara` و `shop-admin` مكتوبة في ملف الـ Realm في ريبو Public، فاتغيرت على السيرفر:

```bash
sudo docker exec -it ecommerce-keycloak bash
cd /opt/keycloak/bin
./kcadm.sh config credentials --server http://localhost:8080 --realm master --user admin
./kcadm.sh set-password -r ecommerce --username ahmed --new-password '<new password>'
```

والنتيجة: 16 كونتينر `healthy`، و 3.2 جيجا فاضيين.

### أسئلتك في الدرس

| السؤال | الإجابة |
| --- | --- |
| الـ 3 قواعد كلهم 1433، مش بيتخانقوا؟ | كل كونتينر ليه عنوانه. التخانق على بورت الجهاز بس. |
| مين بيكتب `DB_HOST`؟ | الـ Compose. والـ `.env` فيه الأسرار بس. |
| 8080 و 8081؟ | HTTP للناس، و gRPC للخدمات (الموديول 12). |
| ليه الـ Gateway بيئته `Docker` مش Production؟ | عناوين الكونتينرات مكتوبة في `appsettings.Docker.json`. |
| غيّرت باسورد Grafana في الـ env ومتغيرش؟ | بيتقري أول مرة بس. بعدها من الواجهة. |
| `keycloak-data` القديم؟ | كان بتاع H2 ومبقاش مستخدم، فاتمسح. |

## الدرس 15.6 كامل: على الإنترنت

### 1. الدومينات

3 سجلات A (`shop` و `auth` و `grafana`) على عنوان السيرفر. والتأكد:

```bash
getent hosts shop.ahmed-nagi.pro
```

### 2. الشبكة المشتركة

Caddy في مشروع، والمتجر في مشروع، وكل مشروع ليه شبكته. `compose.server.yaml`:

```yaml
services:
  gateway-api:
    networks:
      - ecommerce
      - edge
  keycloak:
    networks:
      - ecommerce
      - edge
  grafana:
    networks:
      - ecommerce
      - edge

networks:
  edge:
    external: true
```

| الخطوة | مين | اللي بيحصل |
| --- | --- | --- |
| 1 | البوابة | تعمل شبكة اسمها `edge`، وتقعد فيها. |
| 2 | المتجر | يقرا الملفين بسبب `COMPOSE_FILE`. |
| 3 | المتجر | يدخّل 3 خدمات في `edge`، ويسيبهم في `ecommerce` كمان. |

`external: true` معناها: الشبكة دي موجودة، دوّر عليها ومتعملهاش.

**الحادثة:** بعد تغيير اسم الشبكة، الكونتينر القديم فضل مربوط بالشبكة الممسوحة، والـ Portfolio وقع دقايق:

```bash
sudo docker compose up -d --force-recreate
```

**التأكد إن العزل شغال:**

```bash
sudo docker exec edge-caddy-1 wget -qO- http://ecommerce-gateway-api:8080/health/live
sudo docker exec edge-caddy-1 wget -qO- -T 3 http://ecommerce-catalog-api-1:8080/health/live
```

الأول `Healthy`، والتاني `bad address`. Caddy ميعرفش إن الـ Catalog موجود أصلًا.

### 3. المسارات

خطة الرجوع اتكتبت **الأول**:

```bash
cd /srv/infra && sudo git checkout HEAD~1 -- edge/Caddyfile
cd edge && sudo docker compose restart
```

وبعدها `git pull`، ثم `validate`، ثم `restart`، ثم اختبار الـ Portfolio القديم **قبل** الجديد. والتأكد من Keycloak:

```bash
curl -s https://auth.ahmed-nagi.pro/realms/ecommerce/.well-known/openid-configuration | grep -o '"issuer":"[^"]*"'
curl -sI https://auth.ahmed-nagi.pro/admin/ | head -1
```

### 4. منتجات بالإيد

مفيش Endpoint بيضيف منتج، فاتضافوا بـ SQL:

```bash
sudo docker exec -i ecommerce-catalog-db bash -c '/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$DB_PASSWORD" -d "$DB_NAME"' <<'SQL'
INSERT INTO Products (Id, Name, Description, Price, PriceVersion, Stock, ImageUrl, CreatedAt, UpdatedAt)
VALUES
('11111111-1111-1111-1111-111111111111', N'Laptop', N'Study laptop', 25000, 0, 5, N'', SYSUTCDATETIME(), SYSUTCDATETIME()),
('22222222-2222-2222-2222-222222222222', N'Mouse', N'Wireless mouse', 350, 0, 20, N'', SYSUTCDATETIME(), SYSUTCDATETIME());
GO
SQL
```

- علامات `'` المفردة: `$DB_PASSWORD` بيتقري **جوه** الكونتينر، فالباسورد مش بيظهر عندك.
- **الخطر:** الـ SQL المباشر بيعدّي من جنب قواعد الـ Domain والـ Events. لو غيّرت سعر كده، القاعدة تقول حاجة، والكاش حاجة، والسلة حاجة.

### 5. أول طلب

```bash
read -s -p "Password for ahmed: " PASS; echo
TOKEN=$(curl -s https://auth.ahmed-nagi.pro/realms/ecommerce/protocol/openid-connect/token \
  -d grant_type=password -d client_id=ecommerce-web -d username=ahmed \
  --data-urlencode "password=$PASS" | grep -o '"access_token":"[^"]*"' | cut -d'"' -f4)
unset PASS

curl -s -X POST https://shop.ahmed-nagi.pro/basket/api/basket/items \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"productId":"11111111-1111-1111-1111-111111111111","quantity":1}'

curl -s -w "\nHTTP %{http_code}\n" -X POST https://shop.ahmed-nagi.pro/basket/api/basket/checkout \
  -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"street":"Tahrir St","city":"Cairo","country":"Egypt","zipCode":"11511"}'

curl -s https://shop.ahmed-nagi.pro/ordering/api/orders -H "Authorization: Bearer $TOKEN"
```

النتيجة: 202، ثم الطلب `Confirmed`، والمخزون نزل من 5 لـ 4. التوكن عمره 5 دقايق، وبعدها 401.

### تسجيل الدخول في متجر حقيقي

| الخطوة | اللي بيحصل |
| --- | --- |
| 1 | الزبون يدوس Login، فيتحوّل لصفحة Keycloak. |
| 2 | يكتب الباسورد هناك بس. |
| 3 | Keycloak يرجّعه للفرونت، وفي الرابط `code=...`. |
| 4 | الفرونت يبدّل الـ Code بتوكن من ورا، ويوديه الصفحة الأساسية. |

ليه Code مش توكن على طول؟ لأن الرابط بيتحفظ في الـ History. والـ Code بيتستخدم مرة واحدة وعمره قصير، و PKCE بتضمن إن اللي طلبه هو بس اللي يبدّله.

## الدرس 15.7 كامل: CD للمتجر

### 1. السكريبت كامل

`infra/server/deploy/deploy-shop.sh`:

```bash
#!/usr/bin/env bash
# Deploy one commit of the shop:  deploy-shop <full commit sha>
set -euo pipefail

SHA="${1:-}"
cd /srv/shop

# 1) Accept only a full commit sha (40 characters, 0-9 and a-f)
if [[ ! "$SHA" =~ ^[0-9a-f]{40}$ ]]; then
  echo "usage: deploy-shop <full commit sha>" >&2
  exit 2
fi

# 1b) Accept only commits that are already on main
git fetch --quiet origin
if ! git merge-base --is-ancestor "$SHA" origin/main; then
  echo "refusing: $SHA is not on main" >&2
  exit 3
fi

# 2) Remember what is running now, for the rollback
OLD_SHA="$(git rev-parse HEAD)"
OLD_TAG="$(grep '^IMAGE_TAG=' .env | cut -d= -f2)"

# 3a) Recreate the monitoring containers when observability/ changed
reload_monitoring_if_changed() {  # $1 = the commit we were on before
  if git diff --quiet "$1" HEAD -- observability/; then
    return 0
  fi
  echo "observability/ changed: recreating the monitoring containers"
  docker compose up -d --no-build --force-recreate --wait --wait-timeout 180 \
    prometheus otel-collector grafana blackbox-exporter
}

# 3b) The manual steps, one after the other (stop at the first failure)
deploy() {  # $1 = commit, $2 = image tag
  local before
  before="$(git rev-parse HEAD)" &&
  git fetch --quiet origin &&
  git checkout --quiet --detach "$1" &&
  sed -i "s/^IMAGE_TAG=.*/IMAGE_TAG=$2/" .env &&
  { docker compose pull --quiet catalog-api basket-api ordering-api gateway-api web-bff ||
    docker compose pull --quiet catalog-api basket-api ordering-api gateway-api web-bff; } &&
  docker compose up -d --no-build --wait --wait-timeout 180 &&
  reload_monitoring_if_changed "$before"
}

# 4) Deploy, or go back to the old version
echo "Deploying $SHA (running now: $OLD_TAG)"
if deploy "$SHA" "$SHA"; then
  echo "Deployed $SHA"
  # 5) Free the disk (never fail the deploy for this)
  docker image prune -af --filter "until=72h" | tail -n 1 || true
else
  echo "Deploy failed. Rolling back to $OLD_TAG" >&2
  deploy "$OLD_SHA" "$OLD_TAG"
  exit 1
fi
```

| الجزء | ليه |
| --- | --- |
| شرط الـ 40 حرف | الروبوت المسروق ميقدرش يبعت أمر. |
| `--is-ancestor` | نسخ التجربة على البرانشات متتنشرش. |
| `--detach` | السيرفر على Commit محدد، مش برانش بيتحرك. |
| `pull` مرتين | GHCR ساعات بيقطع أول مرة. |
| `&&` | لو خطوة فشلت، اللي بعدها متتنفذش. |
| `\|\| true` | فشل التنضيف ميخلّيش نشر ناجح يبان أحمر. |
| أرقام الخروج 1 و 2 و 3 | تعرف السبب: فشل ورجع، أو مدخل غلط، أو مش على main. |

```bash
sudo install -o root -g root -m 755 server/deploy/deploy-shop.sh /usr/local/bin/deploy-shop
```

⚠️ أي تعديل في السكريبت محتاج الأمر ده تاني على السيرفر.

### 2. الروبوت

ملف sudoers في `infra/server/sudoers/shop-deploy`:

```
shop-deploy ALL=(root) NOPASSWD: /usr/local/bin/deploy-shop
```

```bash
sudo visudo -cf server/sudoers/shop-deploy
sudo install -o root -g root -m 440 server/sudoers/shop-deploy /etc/sudoers.d/shop-deploy
sudo visudo -c
sudo adduser --disabled-password --gecos "" shop-deploy
sudo -l -U shop-deploy
sudo install -d -o shop-deploy -g shop-deploy -m 700 /home/shop-deploy/.ssh
```

و `authorized_keys` **سطر واحد بس**:

```
restrict,command="sudo /usr/local/bin/deploy-shop \"$SSH_ORIGINAL_COMMAND\"" ssh-ed25519 AAAA... github-actions shop deploy
```

| الروبوت كتب | السيرفر شغّل |
| --- | --- |
| رقم Commit | `deploy-shop "<الرقم>"` فينشر |
| `cat /etc/shadow` | `deploy-shop "cat /etc/shadow"` فيترفض |
| ولا حاجة | `deploy-shop ""` فيترفض |

**التجربة كشفت غلطة:** المفتاح كان في سطر لوحده الأول، فـ `cat` اتنفذ فعلًا والترمنال فتح. sshd بياخد أول سطر فيه المفتاح.

**لو المفتاح اتسرق؟** الحرامي يقدر ينشر نسخة قديمة من `main` بس (Downgrade). ميقدرش يرفع صورة ولا يقرا ملف.

### 3. أول نشر لوحده

الـ Job `deploy` موجودة في `ci.yml` اللي فوق. الجديد فيها:

| السطر | ليه |
| --- | --- |
| `needs: images` | الصور موجودة ومتفحصة. |
| `if: push && main` | على الـ PR بتتخطى. |
| `cancel-in-progress: false` | النشر ميتقطعش في النص. |
| `printf` من `env:` | السر يوصل كمتغير، مش نص جوه الأمر. |
| `Smoke test` | رابط منتج، عشان يعدّي على السلسلة كلها. |

### 4. عنوان الزبون الحقيقي

```csharp
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse("172.20.0.0/16"));
});

app.UseForwardedHeaders();   // before logging and rate limiting
```

**قبل:** اللابتوب بعت 150 طلب، والموبايل على الداتا خد 429. **بعد:** الموبايل فتح عادي.

⚠️ `172.20.0.0/16` هو عنوان شبكة `edge` على السيرفر وقت الدرس. لو الشبكة اتعملت من جديد بعنوان تاني، التصليح ده هيبطّل يشتغل **من غير أي خطأ**. للتأكد:

```bash
sudo docker network inspect edge --format '{{(index .IPAM.Config 0).Subnet}}'
```

### 5. نسخة بايظة بقصد

```csharp
if (app.Environment.IsProduction())
    throw new InvalidOperationException("Broken on purpose (15.7 part 6)");
```

| الخطوة | اللي حصل |
| --- | --- |
| 1 | الـ CI كله أخضر، لأن الكود سليم. |
| 2 | على السيرفر الـ Catalog بيقوم ويقع. |
| 3 | `--wait` فشل، والسكريبت رجّع القديم. |
| 4 | الـ Job حمرا، والـ Smoke test متشغّلش. |
| 5 | `main` لسه فيه البايظ، فعملنا `git revert -m 1` في PR. |

`-m 1` لأن الـ Merge ليه أبين، والأول هو `main`.

### أسئلتك في الدرس

| السؤال | الإجابة |
| --- | --- |
| ليه الـ Smoke test مش هو اللي فشل؟ | الخطوة اللي قبله فشلت، فاتخطى. ولو اشتغل كان هينجح لأن القديم رجع. |
| `exit` ده إيه؟ | كل أمر بيخلص برقم. 0 نجح، وأي رقم تاني فشل. |
| الداتا الممسوحة بترجع؟ | لأ، غير بـ Backup من قبلها. |
| لو رجعت خطوتين في Expand / Contract؟ | مبيحصلش. الرجوع خطوة واحدة، والأبعد يبقى تغيير جديد لقدام. |

## الدرس 15.8 كامل: Game Day

### 1. الصمت

```bash
sudo docker stop ecommerce-catalog-api-1
```

الموبايل شاف خطأ، و Discord ساكت، و Grafana كله Normal.

### 2. اللي بيخبط على الباب

```yaml
modules:
  http_2xx:
    prober: http
    timeout: 5s
    http:
      preferred_ip_protocol: ip4


  tcp_connect:
    prober: tcp
    timeout: 5s
    tcp:
      preferred_ip_protocol: ip4
```

```yaml
global:
  evaluation_interval: 15s

storage:
  tsdb:
    out_of_order_time_window: 30m   # several services push at slightly different times

scrape_configs:
  - job_name: health
    scrape_interval: 15s
    metrics_path: /probe
    params:
      module: [http_2xx]
    static_configs:
      - targets:
          - http://catalog-api:8080/health/ready
          - http://basket-api:8080/health/ready
          - http://ordering-api:8080/health/ready
          - http://gateway-api:8080/health/live
          - http://web-bff:8080/health/live
          - http://keycloak:9000/health/ready
    relabel_configs:
      - source_labels: [__address__]
        target_label: __param_target
      - source_labels: [__param_target]
        target_label: instance
      - target_label: __address__
        replacement: blackbox-exporter:9115

  - job_name: infra
    scrape_interval: 15s
    metrics_path: /probe
    params:
      module: [tcp_connect]
    static_configs:
      - targets:
          - rabbitmq:5672
          - redis:6379
          - catalog-db:1433
          - basket-db:1433
          - ordering-db:1433
          - keycloak-db:5432
    relabel_configs:
      - source_labels: [__address__]
        target_label: __param_target
      - source_labels: [__param_target]
        target_label: instance
      - target_label: __address__
        replacement: blackbox-exporter:9115
```

| السطر | بالبلدي |
| --- | --- |
| `targets` | الأبواب اللي هنخبط عليها. |
| أول `relabel` | حط الهدف في الرابط كـ `target`. |
| تاني `relabel` | سمّي الرقم باسم الهدف. |
| تالت `relabel` | روح لـ Blackbox بدل ما تروح للهدف. |

| الحالة | `UP` في Targets | `probe_success` |
| --- | --- | --- |
| الخدمة شغالة | UP | 1 |
| الخدمة واقعة | **UP برضو** | **0** |
| Blackbox واقع | DOWN | مفيش |

**`http` ولا `tcp`؟** لو فيه Health Endpoint استخدمه، لأنه بيسأل سؤال أذكى. `tcp` بيقول البورت فاتح بس.

### 3. التنبيهات ككود

`observability/grafana/provisioning/alerting/alerts.yaml`:

```yaml
apiVersion: 1

# Where alerts go
contactPoints:
  - orgId: 1
    name: discord-alerts
    receivers:
      - uid: discord-alerts
        type: discord
        settings:
          url: ${DISCORD_WEBHOOK_URL}

# Send every alert to Discord
policies:
  - orgId: 1
    receiver: discord-alerts
    group_by: ['grafana_folder', 'alertname']
    group_wait: 30s
    group_interval: 5m
    repeat_interval: 4h

groups:
  # 15.8: is every service answering?
  - orgId: 1
    name: health
    folder: ECommerce
    interval: 1m
    rules:
      - uid: service-not-answering
        title: Service not answering
        condition: B
        data:
          - refId: A
            relativeTimeRange: { from: 300, to: 0 }
            datasourceUid: prometheus
            model:
              refId: A
              expr: probe_success
              instant: true
          - refId: B
            datasourceUid: __expr__
            model:
              refId: B
              type: threshold
              expression: A
              conditions:
                - evaluator:
                    type: lt
                    params: [1]
        for: 1m
        noDataState: Alerting
        execErrState: Alerting
        labels:
          severity: critical
        annotations:
          summary: A service does not answer its health check.

  # 13.5: the dead letter queue rule, now as code
  - orgId: 1
    name: dlq
    folder: ECommerce
    interval: 1m
    rules:
      - uid: dead-letters
        title: Messages in the dead letter queue
        condition: B
        data:
          - refId: A
            relativeTimeRange: { from: 300, to: 0 }
            datasourceUid: prometheus
            model:
              refId: A
              expr: sum by (job) (increase(wolverine_dead_letter_queue_Messages_total[5m]))
              instant: true
          - refId: B
            datasourceUid: __expr__
            model:
              refId: B
              type: threshold
              expression: A
              conditions:
                - evaluator:
                    type: gt
                    params: [0]
        for: 0s
        noDataState: OK
        execErrState: Error
        labels:
          severity: warning
        annotations:
          summary: Some messages ended in the dead letter queue.
```

| المصطلح | شغلته |
| --- | --- |
| Datasource | الأرقام فين (Prometheus). |
| Alert Rule | سؤال وشرط. |
| Notification Policy | الموزّع: التنبيه يروح لمين وإمتى. |
| Contact Point | الرسالة تتبعت فين (Discord). |

`DISCORD_WEBHOOK_URL` سر، ومكانه `grafana.env`. وعلى جهازك رابط وهمي عشان موبايلك ميرنّش وإنت بتطوّر.

| الوقت بعد الوقوع | اللي بيحصل |
| --- | --- |
| 15 ثانية | `probe_success` بقى 0. |
| حوالي دقيقة | القاعدة Pending. |
| بعد `for: 1m` | Firing. |
| بعد 30 ثانية | الرسالة وصلت. |

### 4. RabbitMQ يقع

```bash
sudo docker stop ecommerce-rabbitmq
sudo docker exec ecommerce-basket-db bash -c '/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$DB_PASSWORD" -d "$DB_NAME" -Q "SELECT COUNT(*) FROM wolverine.wolverine_outgoing_envelopes"'
sudo docker start ecommerce-rabbitmq
```

| اللحظة | الـ Checkout | الـ Outbox | الطلب |
| --- | --- | --- | --- |
| RabbitMQ واقع | 202 | رسالة مستنية | مش موجود |
| بعد ما رجع | | فاضي | Confirmed |

### 5. الفحص الليلي

`.github/workflows/nightly-scan.yml`:

```yaml
name: Nightly image scan

on:
  schedule:
    - cron: "17 3 * * *"   # every day at 03:17 UTC (07:17 in Dubai)
  workflow_dispatch:        # plus a "Run workflow" button for testing

permissions:
  contents: read

jobs:
  scan:
    name: Scan ${{ matrix.service }}
    runs-on: ubuntu-24.04
    timeout-minutes: 15
    strategy:
      fail-fast: false
      matrix:
        service: [catalog-api, basket-api, ordering-api, gateway-api, web-bff]
    steps:
      - name: Scan the image that main deployed
        uses: aquasecurity/trivy-action@ed142fd0673e97e23eac54620cfb913e5ce36c25 # v0.36.0
        with:
          image-ref: ghcr.io/ahmednagi96/ecommerce-${{ matrix.service }}:${{ github.sha }}
          severity: CRITICAL,HIGH
          ignore-unfixed: true
          exit-code: "1"
```

- `17 3 * * *`: دقيقة 17، الساعة 3 بتوقيت UTC، كل يوم.
- `fail-fast: false`: لو صورة فيها ثغرة، كمّل الباقي.
- لو الريبو Public ومفيش أي نشاط 60 يوم، GitHub بيوقف الجدولة.

**لو بقى أحمر:** افتح اللوج، وشوف المكتبة و Fixed Version، وحدّث `FROM` أو الـ Package، ثم PR.

### 6. من بره

UptimeRobot (الخطة المجانية للاستخدام الشخصي): Portfolio، ورابط منتج في Shop، وصفحة إعدادات Auth. وقفنا البوابة 10 دقايق: Grafana سكت، و UptimeRobot بعت.

## الدرس 15.9 كامل: Kubernetes على الجهاز

### 1. التسطيب

```bash
curl -Lo ./kind https://kind.sigs.k8s.io/dl/v0.31.0/kind-linux-amd64
chmod +x ./kind && sudo mv ./kind /usr/local/bin/kind
curl -LO "https://dl.k8s.io/release/$(curl -L -s https://dl.k8s.io/release/stable.txt)/bin/linux/amd64/kubectl"
chmod +x kubectl && sudo mv kubectl /usr/local/bin/kubectl
kind create cluster --name shop
kubectl get nodes
```

| الطبقة | عندك |
| --- | --- |
| 1 | جهازك |
| 2 | Docker |
| 3 | كونتينر `shop-control-plane` |
| 4 | Kubernetes ومعاه containerd |
| 5 | الـ Gateway |

عشان كده `docker ps` مش بيعرض الـ Gateway، و `kubectl get pods` بيعرضه. وعلى سيرفر حقيقي بتستخدم k3s أو kubeadm أو خدمة زي EKS و AKS، مش `kind`.

### 2. الملف

```yaml
# Learning only (module 15.9). The real server runs docker-compose.yml.
# Try it: kind create cluster --name shop && kubectl apply -f k8s/gateway.yaml
apiVersion: apps/v1
kind: Deployment
metadata:
  name: gateway
spec:
  replicas: 2
  selector:
    matchLabels:
      app: gateway
  template:
    metadata:
      labels:
        app: gateway
    spec:
      containers:
        - name: gateway
          image: ghcr.io/ahmednagi96/ecommerce-gateway-api:f6808783c613bc12d747ac74d38cc961660d1ce2
          ports:
            - containerPort: 8080
          env:
            - name: ASPNETCORE_ENVIRONMENT
              value: Docker
          readinessProbe:
            httpGet:
              path: /health/live
              port: 8080
            periodSeconds: 2
          resources:
            limits:
              memory: 256Mi

---
apiVersion: v1
kind: Service
metadata:
  name: gateway
spec:
  selector:
    app: gateway
  ports:
    - port: 8080
      targetPort: 8080
```

| السطر | بالبلدي |
| --- | --- |
| `replicas: 2` | عايز نسختين دايمًا. |
| `matchLabels` و `labels` | الملصق اللي بيربط الـ Deployment والـ Service بالـ Pods. |
| `readinessProbe` | متبعتليش زباين غير لما أرد هنا. |
| `kind: Service` | اسم ثابت قدامهم. |

⚠️ غلطة في `selector` **ساكتة**: الـ `apply` ينجح والـ Service ميردش. شوف سطر Endpoints في `kubectl describe service gateway`.

### 3. التجارب

```bash
kubectl apply -f k8s/gateway.yaml
kubectl delete pod <name>
kubectl exec deployment/gateway -- curl -s http://gateway:8080/health/live
kubectl logs -l app=gateway --prefix --tail=200 | grep hello | cut -d' ' -f1 | sort | uniq -c
```

| التجربة | النتيجة |
| --- | --- |
| مسحت Pod | رجع غيره باسم وعنوان مختلفين. |
| كلّمت الاسم بعد المسح | لسه بيرد. |
| 10 طلبات | اتوزعوا على الاتنين. |
| تحديث من غير فحص | طلبات وقعت (`000`). |
| تحديث مع `readinessProbe` | ولا طلب وقع. |
| صورة `:broken` | الجديد `ImagePullBackOff`، والقديم شغال. |

والزبون اللي كان بيبعت طلبات طول الوقت:

```bash
kubectl run client --image=<gateway image> --command -- sleep infinity
kubectl exec client -- sh -c 'while true; do curl -s -o /dev/null -m 2 -w "%{http_code} " http://gateway:8080/health/live; sleep 0.2; done'
```

### 4. مين بيعمل إيه

| الأمر | بيبدأ التحديث | بيستنى | بيرجّع |
| --- | --- | --- | --- |
| `apply` | ✅ | ❌ | ❌ |
| `rollout status` | ❌ | ✅ | ❌ |
| `rollout undo` | ❌ | ❌ | ✅ بإيدك |

### أسئلتك في الدرس

| السؤال | الإجابة |
| --- | --- |
| `deployment/gateway` اسم الـ Service؟ | لأ، نوع واسم. اللي جوه الرابط `http://gateway` هو الـ Service. |
| `port-forward` على الـ Deployment بيوصل للكل؟ | لأ، بيختار Pod واحد ويمسك فيه. |
| `kind` عمل الكونتينر كمان؟ | أيوه، الكونتينر و Kubernetes اللي جواه. |
| `rollout status` بيستنى الفحص؟ | أيوه، لحد ما كل الجديد يبقى جاهز. |

## لو هتعمل سيرفر جديد من الصفر

| الترتيب | الخطوة | الدرس |
| --- | --- | --- |
| 1 | يوزر بمفتاح، وقفل root والباسورد، و UFW على 22 و 80 و 443. | 15.1 |
| 2 | Swap و Docker. | 15.1 |
| 3 | Deploy Key و Clone لـ `infra`، وتشغيل البوابة. | 15.0 |
| 4 | سجلات الـ DNS على العنوان الجديد. | 15.6 |
| 5 | يوزر `portfolio-deploy`، وتحديث `SERVER` والأسرار. | 15.4 |
| 6 | Clone للمتجر، والملفات السرية، و `up`. | 15.5 |
| 7 | باسوردات Keycloak، والمنتجات. | 15.5 و 15.6 |
| 8 | تأكد من عنوان شبكة `edge` في الـ Gateway. | 15.7 |
| 9 | `deploy-shop` و sudoers و `shop-deploy`، وتحديث `SERVER` والأسرار. | 15.7 |
| 10 | كسّر خدمة، واتأكد إن موبايلك رن. | 15.8 |

⚠️ الداتا نفسها (الطلبات والمستخدمين) **مش هتتنقل** بالخطوات دي. دي محتاجة Backups، وهي في الموديول 16.

## ADR-012: النشر بـ GitHub Actions و GHCR و Docker Compose على سيرفر واحد، والمراقبة من جوه ومن بره، و Kubernetes للتعلّم بس

### الحالة

مقبول · 2026-12-26

### السياق

- الاختبارات و `buf breaking` كانوا بيشتغلوا بإيد المستخدم، ومفيش حاجة بتمنع كود مكسور يدخل `main`.
- المتجر كان شغال على اللابتوب بس.
- السيرفر واحد (4 أنوية و 7.8 جيجا رامات)، وعليه كمان الـ Portfolio، ولازم يفضل شغال مهما حصل للمتجر.
- البوابة القديمة كانت جوه مشروع تاني، ومعدّلة بالإيد ومش في Git.
- المتجر للتعلّم والتجربة، مش شغل حقيقي. المطلوب أقل موارد وأبسط حل يشتغل.

### القرار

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

### الإصدارات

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

### اللي مش هنعمله (بقرار)

- مفيش Backups ولا مراقبة للهارد دلوقتي. اتأجلوا للموديول 16.
- مفيش مخزن دائم للـ Traces واللوجز (Tempo و Loki).
- مفيش Staging: النشر من `main` للسيرفر على طول.
- مفيش نشر من غير وقوف: كل نشر بيوقّف الخدمات ثواني.
- مفيش يوزر قاعدة منفصل لكل خدمة، الخدمات لسه بـ `sa`.

### البدائل اللي اترفضت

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

### العواقب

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

### المراجع

- GitHub Docs: Actions، و Rulesets، و GHCR
- Docker Docs: Compose، و Multi-stage builds، و Packet filtering and firewalls
- Caddy: Automatic HTTPS و reverse_proxy
- Keycloak: Configuring for production و Using a reverse proxy
- Microsoft Learn: Configure ASP.NET Core to work with proxy servers
- Prometheus Blackbox Exporter، و Grafana Alerting (File provisioning)
- Kubernetes Docs: Deployments و Services و Probes
- Sam Newman: Building Microservices (النشر)
- Martin Fowler: Parallel Change (Expand / Contract)
