# حجز المنتجات

مشروع عملي للكورس المجاني «إزاي نبني برامج مع الـAI Agents؟». هتتابع طلب حجز قطعة واحدة من واجهة Angular لحد الـAPI بـASP.NET Core، وبعدها تشوف الحجز والمخزون في قاعدة SQLite.

## تشغيل المشروع محليًا

هتحتاج .NET SDK 10.0.201 أو إصدار 10 أحدث يدعمه `global.json`. استخدم Node.js 20.19+ ضمن خط 20، أو 22.12+ ضمن خط 22، أو 24 فأحدث. اختبار التكامل بيستخدم Python 3.

من جذر المشروع، ابنِ الواجهة والـAPI:

```bash
npm --prefix app/Reservations.Web ci
npm --prefix app/Reservations.Web run build
dotnet build app/Reservations.Api --configuration Release
```

شغّل المشروع بالإعدادات دي في bash أو zsh:

```bash
ASPNETCORE_ENVIRONMENT=Development \
ASPNETCORE_URLS=http://127.0.0.1:5148 \
Course__EnableDemoProfiles=true \
Course__WebRoot="$PWD/app/Reservations.Web/dist/reservations/browser" \
dotnet app/Reservations.Api/bin/Release/net10.0/Reservations.Api.dll
```

افتح [المتجر التجريبي](http://127.0.0.1:5148)، اختار «ندى» أو «عمر»، واحجز السماعة. البداية فيها قطعة واحدة. الحسابات تجريبية وبوابة اختيارها متاحة في تشغيل التطوير على الجهاز المحلي. الإعداد الافتراضي للبيانات بيستخدم ملف `reservations.sqlite3` في مجلد التشغيل. غيّر `Course__Database` لمسار ملف جديد لو عايز تبدأ تجربة ببيانات جديدة.

## اختبار السيناريوهات

بعد البناء، شغّل:

```bash
python3 verify/integration.py
```

الاختبار بيشغّل الـAPI على منفذ محلي مؤقت، ويستخدم قاعدة بيانات جديدة. بيأكد إن طلبين لآخر قطعة بيطلع لهم حجز واحد، وإن إعادة الطلب بنفس رقم المحاولة بترجّع نفس الحجز. بيجرّب كمان التحقق من المدخلات، نتائج الصفحات، صلاحيات الحسابات، وملكية الحجز.

## أماكن الكود

| الجزء | المسار |
|---|---|
| شاشة المتجر ومكوّن المنتج وعميل الـAPI | `app/Reservations.Web/src/app` |
| مسارات HTTP وإعداد الحسابات التجريبية | `app/Reservations.Api/Program.cs` |
| قواعد الخدمة | `app/Reservations.Api/ReservationService.cs` |
| إنشاء الجداول والاستعلامات ومعاملة الحجز | `app/Reservations.Api/ReservationDatabase.cs` |
| اختبار التشغيل المتكامل | `verify/integration.py` |
