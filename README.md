# 📮 Document Correspondence Management System (DCMS)

نظام متكامل لإدارة المراسلات الصادرة والواردة، مبني بتقنية **C# + WPF** مع **Clean Architecture**.

## ✨ المميزات الرئيسية

### 📊 لوحة القيادة (Dashboard)
- إحصائيات فورية للمراسلات
- رسوم بيانية تفاعلية
- دعم كامل للغة العربية (RTL)

### 📥 إدارة الوارد (Inbound)
- تصنيفات متعددة: Posta, Request, Mission
- إدارة الإيميلات
- إدارة العقود
- تتبع حالة المعاملات
- رفع المرفقات

### 📤 إدارة الصادر (Outbound)
- ربط بالوارد
- أرشفة الوثائق
- إدارة المرفقات

### 🔍 البحث والتقارير
- بحث متقدم في جميع المعاملات
- فلترة حسب التاريخ والحالة
- تصدير إلى Excel

### 📅 التقويم
- إدارة الاجتماعات
- تتبع المواعيد النهائية
- كشف التعارضات

### 🔔 نظام الإشعارات
- إشعارات داخل التطبيق
- عداد الإشعارات غير المقروءة
- إشعارات التعيين والمهام المتأخرة

### 👥 إدارة المستخدمين (Admin)
- ثلاثة أدوار: Admin, Technical Manager, Follow-up Staff
- صلاحيات محددة لكل دور

### 💾 النسخ الاحتياطي (Admin)
- نسخ احتياطي لقاعدة البيانات
- استعادة من نسخة سابقة

---

## 🛠️ التقنيات المستخدمة

| المكون | التقنية | الإصدار |
|--------|---------|---------|
| **Framework** | .NET | 8.0 |
| **UI** | WPF | - |
| **Architecture** | Clean Architecture + MVVM | - |
| **Database** | PostgreSQL (NeonDB) | 16+ |
| **ORM** | Entity Framework Core | 8.0 |
| **DB Driver** | Npgsql | 8.0 |
| **DI Container** | Microsoft.Extensions.DependencyInjection | 8.0 |
| **Validation** | FluentValidation | 11.9 |
| **UI Library** | MaterialDesignInXAML | 5.0 |

---

## 📂 هيكلية المشروع

```
DCMS/
├── src/
│   ├── DCMS.Domain/              # Core Layer - Entities & Enums
│   │   ├── Entities/
│   │   │   ├── User.cs
│   │   │   ├── Inbound.cs
│   │   │   ├── Outbound.cs
│   │   │   ├── Email.cs
│   │   │   ├── Contract.cs
│   │   │   ├── ContractParty.cs
│   │   │   ├── CalendarEvent.cs
│   │   │   ├── EventAttendee.cs
│   │   │   ├── Notification.cs
│   │   │   └── AuditLog.cs
│   │   └── Enums/
│   │       ├── UserRole.cs
│   │       ├── CorrespondenceStatus.cs
│   │       ├── InboundCategory.cs
│   │       ├── ContractStatus.cs
│   │       └── NotificationType.cs
│   │
│   ├── DCMS.Application/         # Use Cases Layer
│   │   ├── Interfaces/
│   │   ├── DTOs/
│   │   ├── UseCases/
│   │   └── Validators/
│   │
│   ├── DCMS.Infrastructure/      # Data Access Layer
│   │   ├── Data/
│   │   │   ├── DCMSDbContext.cs
│   │   │   └── Configurations/
│   │   ├── Repositories/
│   │   └── Services/
│   │
│   └── DCMS.WPF/                 # Presentation Layer
│       ├── Views/
│       ├── ViewModels/
│       ├── Controls/
│       ├── Resources/
│       └── appsettings.json
│
└── DCMS.sln
```

---

## 🚀 التشغيل والإعداد

### المتطلبات
- .NET 8.0 SDK
- PostgreSQL Database (NeonDB)
- Visual Studio 2022 أو VS Code

### 1. إعداد قاعدة البيانات

قم بتحديث `appsettings.json` في مشروع `DCMS.WPF`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=YOUR_NEON_HOST;Database=neondb;Username=neondb_owner;Password=YOUR_PASSWORD;SSL Mode=Require;Trust Server Certificate=true"
  },
  "AppSettings": {
    "AttachmentsPath": "D:\\DCMS_Attachments",
    "BackupsPath": "D:\\DCMS_Backups"
  }
}
```

### 2. تطبيق Migrations

```bash
cd src/DCMS.Infrastructure
dotnet ef migrations add InitialCreate --startup-project ../DCMS.WPF
dotnet ef database update --startup-project ../DCMS.WPF
```

### 3. تشغيل التطبيق

```bash
cd src/DCMS.WPF
dotnet run
```

أو من Visual Studio: اضغط F5

---

## 🗄️ قاعدة البيانات

### الجداول الرئيسية

- **users** - المستخدمون والصلاحيات
- **inbound** - المراسلات الواردة
- **outbound** - المراسلات الصادرة
- **emails** - الإيميلات
- **contracts** - العقود
- **contract_parties** - أطراف العقود
- **calendar_events** - الأحداث والاجتماعات
- **event_attendees** - الحضور
- **notifications** - الإشعارات
- **audit_log** - سجل التغييرات

### المستخدم الافتراضي

```
Username: admin
Password: admin (سيتم تشفيره بـ SHA-256)
```

---

## 🏗️ Clean Architecture

المشروع يتبع مبادئ Clean Architecture:

1. **Domain Layer** - لا يعتمد على أي طبقة أخرى
2. **Application Layer** - يعتمد فقط على Domain
3. **Infrastructure Layer** - يعتمد على Application و Domain
4. **Presentation Layer** - يعتمد على جميع الطبقات

### مميزات الهيكلة:
- ✅ Separation of Concerns
- ✅ Testability
- ✅ Maintainability
- ✅ Scalability
- ✅ Independence من Frameworks

---

## 📝 الخطوات القادمة

### المرحلة الثانية - Core Features
- [ ] تنفيذ Authentication
- [ ] تنفيذ Dashboard
- [ ] تنفيذ Inbound Forms
- [ ] تنفيذ Outbound Form
- [ ] تنفيذ File Storage Service

### المرحلة الثالثة - Advanced Features
- [ ] تنفيذ Search
- [ ] تنفيذ Calendar
- [ ] تنفيذ Contracts
- [ ] تنفيذ Notifications
- [ ] تنفيذ User Management

### المرحلة الرابعة - DevOps
- [ ] GitHub Actions Pipeline
- [ ] WiX Installer
- [ ] Auto-Update System
- [ ] Unit Tests

---

## 📄 الترخيص

جميع الحقوق محفوظة © 2025

---

## 👨‍💻 المطور

**Mohamed Gamal**

تم بناء المشروع بنجاح! ✅
