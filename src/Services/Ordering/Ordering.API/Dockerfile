# المرحلة الأولى: ورشة البناء والترجمة باستخدام قالب التطوير الشامل
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /app

# 0. ملفات الإعدادات المركزية (نسخة الإطار ونسخ الحزم) قبل الـ restore
COPY ["Directory.Build.props", "Directory.Packages.props", "./"]

# 1. ننسخ ملفات المشاريع الموجودة فعليًا (API + Domain + Infrastructure)
COPY ["src/Services/Ordering/Ordering.API/Ordering.API.csproj", "src/Services/Ordering/Ordering.API/"]
COPY ["src/Services/Ordering/Ordering.Domain/Ordering.Domain.csproj", "src/Services/Ordering/Ordering.Domain/"]
COPY ["src/Services/Ordering/Ordering.Infrastructure/Ordering.Infrastructure.csproj", "src/Services/Ordering/Ordering.Infrastructure/"]



COPY ["src/BuildingBlocks/BuildingBlocks/BuildingBlocks.csproj", "src/BuildingBlocks/BuildingBlocks/"]

# 2. نحمل المكتبات لمشروع الواجهة البرمجية (وهو سيحمل مكتبات المشاريع الثلاثة المربوطة به تلقائياً)
RUN dotnet restore "src/Services/Ordering/Ordering.API/Ordering.API.csproj"

# 3. ننسخ باقي ملفات الكود البرمجي
COPY . .

# 4. ندخل إلى مجلد الواجهة البرمجية ونخرج النسخة النهائية المترجمة
WORKDIR "/app/src/Services/Ordering/Ordering.API"
RUN dotnet publish "Ordering.API.csproj" -c Release -o /app/publish /p:UseAppHost=false

# ------------------------------------------------------------------------

# المرحلة الثانية: قالب التشغيل الخفيف النهائي
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16 AS final
WORKDIR /app
EXPOSE 8080

# ✅ جديد: نثبت curl عشان الـ healthcheck في docker-compose يقدر يفحص /health/ready
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

# ننسخ الملفات النهائية المترجمة من ورشة البناء
COPY --from=build /app/publish .

# أمر تشغيل خادم خدمة المعرض
ENTRYPOINT ["dotnet", "Ordering.API.dll"]