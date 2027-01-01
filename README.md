# SQL Database Manager

<a name="top"></a>

[فارسی](#fa) · [English](#en)

<a name="fa"></a>

## فارسی

<div dir="rtl">

<strong>SQL Database Manager</strong> یک برنامهٔ دسکتاپ ویندوز برای پشتیبان‌گیری از پایگاه‌های دادهٔ کاربری SQL Server و جابه‌جایی فایل‌های داده و لاگ در همان نمونهٔ محلی است. برنامه با C#‎، WPF و ‎.NET 10‎ و با الگوی MVVM ساخته شده است.

<h3>امکانات</h3>

<ul>
<li>نمایش وضعیت، حجم، مسیر فایل‌ها و امکان انتخاب هر پایگاه داده برای عملیات.</li>
<li>پشتیبان‌گیری کامل، تفاضلی و لاگ تراکنش از یک یا چند پایگاه داده، با گزینه‌های فشرده‌سازی، checksum، <code>COPY_ONLY</code> در انواع سازگار و بررسی نسخهٔ پشتیبان با <code>RESTORE VERIFYONLY</code>.</li>
<li>جابه‌جایی فایل‌های داده و لاگ به پوشه‌های جداگانه، با بررسی اندازه و SHA-256 فایل‌های کپی‌شده، تأیید مسیرهای جدید در SQL Server و اجرای اختیاری <code>DBCC CHECKDB</code>.</li>
<li>اجرای ترتیبی عملیات گروهی، توقف در اولین خطا و امکان توقف پس از پایان عملیات پایگاه دادهٔ جاری.</li>
<li>ثبت گزارش اجرا و تولید <code>journal.json</code> و <code>RECOVERY.sql</code> برای بررسی و بازیابی دستی جابه‌جایی.</li>
</ul>

<h3>پیش‌نیازها</h3>

<ul>
<li>ویندوز ۶۴ بیتی و ‎.NET 10 SDK‎ برای ساخت از سورس.</li>
<li>SQL Server روی همان رایانه، با پروتکل Shared Memory فعال و نمونهٔ غیرخوشه‌ای.</li>
<li>اجرای برنامه با دسترسی Administrator در ویندوز و ورود به SQL Server با عضویت در نقش <code>sysadmin</code>.</li>
<li>پوشه‌های محلی روی درایوهای ثابت برای بکاپ و فایل‌های مقصد، با فضای کافی و دسترسی مناسب.</li>
</ul>

<h3>دریافت و ساخت</h3>

دستورهای زیر را در PowerShell اجرا کنید.

</div>

```powershell
git clone https://github.com/moeinkarimi/SqlDatabaseManager.git
cd SqlDatabaseManager
dotnet restore SqlDatabaseManager.csproj
dotnet build SqlDatabaseManager.csproj -c Release
dotnet run --project Tests/SqlDatabaseManager.Tests.csproj -c Release
dotnet publish SqlDatabaseManager.csproj -c Release -r win-x64 --self-contained true -o publish
```

<div dir="rtl">

پس از انتشار، <code>publish\SqlDatabaseManager.exe</code> را روی رایانهٔ میزبان SQL Server اجرا کنید و همهٔ فایل‌های پوشهٔ <code>publish</code> را کنار هم نگه دارید.

<h3>روش استفاده</h3>

<ol>
<li>برای نمونهٔ پیش‌فرض <code>.</code> یا برای نمونهٔ نام‌دار <code>.\INSTANCE</code> را وارد کنید. احراز هویت Windows یا SQL Server را انتخاب کنید یا رشتهٔ اتصال محلی را در <strong>Paste connection string</strong> وارد کنید. سپس <strong>Connect &amp; load databases</strong> را بزنید.</li>
<li>پایگاه‌های دادهٔ دارای وضعیت <strong>Ready</strong> را انتخاب کنید و مسیر <strong>Backup folder</strong> را مشخص کنید.</li>
<li>برای بکاپ، گزینه‌ها را در <strong>Backup settings</strong> تنظیم کنید و <strong>Backup selected</strong> را بزنید. بکاپ تفاضلی به نسخهٔ کاملِ پایه نیاز دارد و بکاپ لاگ تابع مدل بازیابی و زنجیرهٔ بکاپ است.</li>
<li>برای جابه‌جایی، مسیرهای <strong>Data files (MDF / NDF)</strong> و <strong>Transaction logs (LDF)</strong> را مشخص کنید و <strong>Migrate selected</strong> را بزنید. برنامه پیش از آفلاین کردن پایگاه داده یک بکاپ کامل <code>COPY_ONLY</code> با فشرده‌سازی و checksum می‌گیرد و آن را بررسی می‌کند. این مرحله از تنظیمات بکاپ دستی مستقل است.</li>
<li>برای مشاهدهٔ گزارش‌ها و فایل‌های بازیابی، <strong>Open logs &amp; journals</strong> را بزنید. مسیر ذخیره‌سازی <code>%LOCALAPPDATA%\SqlDatabaseManager</code> است.</li>
</ol>

<h3>محدودیت‌ها و بازیابی</h3>

<ul>
<li>جابه‌جایی در بازهٔ نگهداری انجام شود. آفلاین کردن پایگاه داده نشست‌ها را قطع می‌کند و تراکنش‌های در حال اجرا را برمی‌گرداند. زمان قطعی شامل کپی فایل‌ها، بررسی هش و بازیابی داخلی SQL Server است.</li>
<li>نمونه‌های راه‌دور و خوشه‌ای، مسیرهای شبکه، snapshotها، Availability Groups، replication، mirroring، log shipping و فایل‌های ویژه مانند FILESTREAM پشتیبانی نمی‌شوند.</li>
<li>فایل‌های مبدأ پس از جابه‌جایی روی دیسک باقی می‌مانند. با اولین تغییر در پایگاه دادهٔ مقصد، فایل‌های مبدأ دیگر وضعیت جاری را ندارند. پس از تلاش برای آنلاین کردن مقصد، برای بازیابی در صورت خطا، گزارش عملیات و وضعیت واقعی SQL Server باید دستی بررسی شود.</li>
<li>قبل از استفاده روی داده‌های عملیاتی، <a href="TEST-PLAN.md">برنامهٔ آزمون</a> را روی نمونهٔ آزمایشی اجرا کنید و بکاپ را در یک پایگاه دادهٔ جداگانه بازیابی کنید.</li>
</ul>

<a href="#top">بازگشت به بالای صفحه</a>

</div>

<a name="en"></a>

## English

**SQL Database Manager** is a Windows desktop app for backing up SQL Server user databases and moving their data and transaction log files within the same local instance. It uses C#, WPF, .NET 10, and MVVM.

### Features

- View database state, size, file paths, and eligibility for operations.
- Back up one or more databases using full, differential, or transaction log backups. Options include compression, checksums, `COPY_ONLY` for compatible backup types, and validation with `RESTORE VERIFYONLY`.
- Move data and log files to separate folders. The app checks the size and SHA-256 hash of each copy, verifies the new paths in SQL Server, and can run `DBCC CHECKDB`.
- Process databases sequentially, stop on the first error, or stop after the current database finishes.
- Review application logs, a migration journal (`journal.json`), and a SQL file for manual recovery (`RECOVERY.sql`).

### Requirements

- 64-bit Windows and the .NET 10 SDK to build from source.
- A non-clustered SQL Server instance on the same computer, with Shared Memory enabled.
- Windows administrator privileges and a SQL Server login in the `sysadmin` role.
- Backup and destination folders on fixed local drives, with sufficient disk space and appropriate access.

### Get the source and build

Run these commands in PowerShell.

```powershell
git clone https://github.com/moeinkarimi/SqlDatabaseManager.git
cd SqlDatabaseManager
dotnet restore SqlDatabaseManager.csproj
dotnet build SqlDatabaseManager.csproj -c Release
dotnet run --project Tests/SqlDatabaseManager.Tests.csproj -c Release
dotnet publish SqlDatabaseManager.csproj -c Release -r win-x64 --self-contained true -o publish
```

After publishing, run `publish\SqlDatabaseManager.exe` on the SQL Server host. Keep the entire `publish` folder together.

### Usage

1. Enter `.` for the default instance or `.\INSTANCE` for a named instance. Choose Windows or SQL Server authentication, or use **Paste connection string** to enter a local connection string. Click **Connect & load databases**.
2. Select databases marked **Ready** and set the **Backup folder**.
3. To take a backup, configure **Backup settings** and click **Backup selected**. Differential backups require a full backup base. Log backups depend on the recovery model and backup chain.
4. To move files, set the **Data files (MDF / NDF)** and **Transaction logs (LDF)** folders and click **Migrate selected**. Before taking a database offline, the app takes a compressed full `COPY_ONLY` backup with checksums and verifies it. Migration uses its own backup settings.
5. Click **Open logs & journals** to view logs and recovery files under `%LOCALAPPDATA%\SqlDatabaseManager`.

### Limitations and recovery

- Schedule migrations during a maintenance window. Taking a database offline disconnects sessions and rolls back active transactions. Downtime includes copying, hash verification, and SQL Server recovery.
- Unsupported configurations include remote and clustered instances, network paths, snapshots, Availability Groups, replication, mirroring, log shipping, and special file types such as FILESTREAM.
- Migration retains the source files. They become stale as soon as the database accepts writes at the destination. If an error occurs after the app attempts to bring the destination online, review the journal and actual SQL Server state before taking recovery action.
- Before working with production data, run the [validation checklist](TEST-PLAN.md) on a disposable instance and test a backup restore to a separate database.

[Back to top](#top)
