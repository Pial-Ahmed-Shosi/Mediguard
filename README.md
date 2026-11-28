<div align="center">

# 💊 MediGuard

### Right Medicine. Right Place. Right Time.

**A role-based pharmacy operations platform** combining a public medicine storefront, branch-level inventory, prescription review, POS sales, delivery management, audit logs, and an API-key-protected pharmacy-to-pharmacy network (**Medi+ B2B**).

![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)
![ASP.NET Core MVC](https://img.shields.io/badge/ASP.NET%20Core-MVC-5C2D91?logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-EF%20Core%20%2F%20Npgsql-4169E1?logo=postgresql&logoColor=white)
![Supabase](https://img.shields.io/badge/Storage-Supabase-3ECF8E?logo=supabase&logoColor=white)
![Bootstrap](https://img.shields.io/badge/Frontend-Bootstrap%20%2B%20jQuery-7952B3?logo=bootstrap&logoColor=white)
![Tests](https://img.shields.io/badge/E2E-xUnit%20%2B%20Selenium-43B02A?logo=selenium&logoColor=white)
![Status](https://img.shields.io/badge/Status-In%20Progress%20Prototype-orange)

[✨ Features](#-key-features) · [🔐 Roles](#-roles-and-access) · [🏗️ Architecture](#%EF%B8%8F-tech-stack-and-architecture) · [🚀 Getting Started](#-getting-started) · [🧭 Usage](#-usage-and-main-workflows) · [🧪 Testing](#-testing-and-quality)

</div>

---

## 📑 Table of Contents

- [✨ Key Features](#-key-features)
- [🔐 Roles and Access](#-roles-and-access)
- [🏗️ Tech Stack and Architecture](#%EF%B8%8F-tech-stack-and-architecture)
- [🗄️ Database Model](#%EF%B8%8F-database-model)
- [📋 Prerequisites](#-prerequisites)
- [⚙️ Configuration](#%EF%B8%8F-configuration)
- [🚀 Getting Started](#-getting-started)
- [🧭 Usage and Main Workflows](#-usage-and-main-workflows)
- [🤝 Medi+ B2B API](#-medi-b2b-api)
- [🧪 Testing and Quality](#-testing-and-quality)
- [📌 Project Status and Notes](#-project-status-and-notes)
- [⚠️ Disclaimer](#%EF%B8%8F-disclaimer)

---

## ✨ Key Features

| | Feature | Description |
| :-: | --- | --- |
| 🛍️ | **Public storefront** | Search medicine listings by brand/generic name, pharmacy, location, and category. |
| 🛒 | **Customer shopping** | Persisted cart, checkout, saved payment methods, order placement, reordering, cancellation, and order history. |
| 📝 | **Prescription workflow** | Upload prescription documents for an order, view prescription history, and approve or reject documents in a branch review queue. |
| 📦 | **Inventory management** | Medicine and batch CRUD, category/manufacturer management, FEFO stock deduction, restocking, batch disposition, low-stock indicators, and expiry alerts. |
| 💳 | **Point of sale** | Branch-manager POS search and checkout with FEFO inventory deduction. |
| 🚚 | **Orders and fulfillment** | Customer order queues, invoice views, fulfillment status updates, and reordering. |
| 🏍️ | **Delivery operations** | Pharmacy staff assign delivery tasks; delivery users view assigned jobs and update status. |
| 📊 | **Dashboards and notifications** | Role-aware dashboards, pharmacy branch status, and expiry/low-stock alert feeds. |
| 🛡️ | **RBAC and tenant isolation** | ASP.NET Core Identity roles, custom role/permission records, per-user permission overrides, branch scoping, audit logging, and middleware tenant resolution. |
| 🏥 | **Pharmacy administration** | Admin approval/rejection of pharmacy registrations and Medi+ B2B applications. |
| 🤝 | **Medi+ B2B** | Network inventory discovery, bulk and emergency B2B orders, order status, inter-pharmacy stock transfers, printable invoices, and API-key authentication. |
| ☁️ | **File storage** | Supabase Storage for prescription uploads with a local-disk fallback. |
| 🧰 | **Development fixtures** | A development-only seeder creates a demo pharmacy, demo accounts, catalog data, batches, storefront listings, and sample operational records. |

---

## 🔐 Roles and Access

The canonical application roles are:

| Role | Intended scope |
| --- | --- |
| 👑 `Admin` | Platform-level pharmacy and B2B administration |
| 🏪 `Pharmacy Manager` | Branch operations, inventory, POS, staff, prescriptions, delivery, B2B, and audit |
| 💊 `Pharmacist` | Prescription verification, inventory, orders, and audit |
| 💵 `Cashier` | POS, inventory visibility, and order access |
| 🏍️ `Deliveryman` | Assigned delivery viewing and status updates |
| 🙋 `Customer` | Storefront, cart, checkout, orders, and prescription uploads |

> 🔄 The `MediGuard.Models.ApplicationRoles` and `RoleDefaults` types also normalize legacy names such as `Manager`, `User`, `Rider`, and `Staff`. Fine-grained permission codes are seeded in the database and include POS, inventory, prescription, order, delivery, staff, B2B, branch, and audit permissions.

---

## 🏗️ Tech Stack and Architecture

### 🧱 Tech Stack

| Area | Technology |
| --- | --- |
| Runtime | .NET 10 / ASP.NET Core MVC |
| Data | PostgreSQL, Entity Framework Core, Npgsql |
| Authentication | ASP.NET Core Identity, cookie authentication, custom RBAC middleware |
| Object storage | Supabase Storage HTTP API, with local fallback storage |
| Frontend | Razor views, Bootstrap, jQuery, vanilla JavaScript, CSS |
| E2E testing | xUnit, Selenium WebDriver, Selenium Manager |
| Database tooling | EF Core migrations, standalone `Tools/DbSql` console utility |

### 🧩 Application Structure

The application follows an MVC/service-oriented structure:

- 🎮 **Controllers** handle HTTP actions and authorization.
- ⚙️ **Services** contain inventory, prescription, payment, order, cart, delivery, B2B, storage, notification, dashboard, and user logic.
- 🗃️ **EF Core entities** and `ApplicationDbContext` define the PostgreSQL model.
- 🖼️ **Razor views** in `Views/` provide server-rendered UI.
- 🎨 **Static assets** in `wwwroot/` provide JavaScript, CSS, Bootstrap, and uploaded-display support.
- 🌱 **Seeders** establish RBAC and development fixture data.
- ⏰ A **background hosted service** performs a 24-hour expiry/low-stock inventory sweep.

### 🔒 Request Pipeline and Security Model

1. ASP.NET Core Identity cookie authentication identifies the signed-in user.
2. `TenantRbacMiddleware` loads the user's pharmacy, canonical role set, role grants, and per-user overrides.
3. Admin users receive every registered permission code.
4. Branch staff and delivery users are resolved against a pharmacy tenant.
5. `[HasPermission(...)]` checks a fine-grained permission in `HttpContext.Items["UserPermissions"]`.
6. The global `AuditLoggingFilter` inspects state-changing requests and writes branch audit records for successful mutations.

> 🛡️ **Important tenant and authorization details**
>
> - The middleware uses Identity roles as authoritative, with `ApplicationUser.Role` retained as a fallback.
> - Legacy role spellings are normalized before role and permission checks.
> - A user permission override can add or revoke a role-derived permission.
> - Pharmacy-scoped users are connected to a `PharmacyId`; platform actions for an admin do not depend on a branch.
> - Closed branches remain visible in catalogue code where implemented but stop accepting normal new orders.
> - The B2B API has a separate API-key filter and does not use the browser Identity cookie.

### 🛠️ Service Responsibilities

| Service area | Responsibility |
| --- | --- |
| `AuthService`, `UserService` | Authentication support, staff accounts, profile data, and permission management |
| `MedicineService`, `CategoryService`, `ManufacturerService` | Branch catalog and classification CRUD |
| `BatchService`, `InventoryDeductionService` | Batch lifecycle, restocking, and FEFO stock deduction |
| `CartService`, `OrderPlacementService` | Persisted cart operations and order creation/reservation |
| `POSService` | Walk-in medicine lookup, checkout, sale records, and receipt data |
| `PrescriptionService`, `PrescriptionDocumentLink` | Upload records, review decisions, document lookup, and order linkage |
| `DeliveryService` | Delivery assignment and status lifecycle |
| `MediPlusB2BService`, `ApiKeyService` | B2B order allocation and API-key lifecycle |
| `PaymentService`, `PaymentWebhookService` | Payment intent ledger entries and webhook reconciliation |
| `NotificationService`, `ExpiryScannerHostedService` | In-app alerts, expiry scans, and low-stock notifications |
| `AuditLogService`, `AuditLoggingFilter` | Mutation metadata and branch audit history |
| `SupabaseStorageService`, `FallbackFileStorageService`, `LocalStorageService` | Prescription/object storage with local fallback |
| `StorefrontCatalogSync` | Backfills public storefront rows for active medicines |
| `DashboardService` | Role-aware KPI and dashboard aggregates |

### 📁 Project Structure

```text
MediGuard/
├── Controllers/        MVC and REST API controllers
├── Models/             Entities and view models
├── Views/              Razor pages/views
├── Services/           Application and integration services
├── Data/               DbContext and database seeders
├── Migrations/         EF Core PostgreSQL migrations
├── Middlewares/        Tenant/RBAC middleware
├── Filters/            Permission, audit, and B2B API-key filters
├── Attributes/         Custom authorization attributes
├── wwwroot/            CSS, JavaScript, images, and client libraries
├── Tests/MediGuard.E2E/  xUnit/Selenium browser tests
├── Tools/DbSql/        Standalone SQL execution utility
└── Scripts/            SQL helper scripts
```

---

## 🗄️ Database Model

PostgreSQL is configured through `ConnectionStrings:DefaultConnection`. EF Core migrations cover Identity tables and the MediGuard domain.

### 🧬 Main Entity Groups

| Group | Entities |
| --- | --- |
| 🔑 Identity and access | Users, custom roles, permissions, role grants, user permissions |
| 🏥 Pharmacy | Pharmacies and branch state |
| 💊 Catalog | Medicines, categories, manufacturers |
| 📦 Inventory | Batches, inventory batches, sales |
| 🛒 Commerce | Storefront products, carts, orders, order items, saved payment methods, payments |
| 🚚 Fulfillment | Deliveries |
| 📋 Compliance/workflows | Prescriptions, audit logs, notifications |
| 🤝 B2B | Pharmacy API keys |

> ⚠️ **Heads up:** Migrations are stored in `Migrations/`. Startup seeds RBAC DML and development demo data, but it does **not** call `Database.Migrate()` or `EnsureCreated()`, so schema changes must be applied explicitly.

### 📚 Domain Entities and Lifecycle Fields

| Entity | Main purpose and notable state |
| --- | --- |
| `ApplicationUser` | ASP.NET Identity user with full name, role, pharmacy link, activity state, and profile information |
| `Pharmacy` | Branch identity, license/domain, address, open/active state, and Medi+/B2B onboarding state |
| `Medicine` | Brand/generic name, prescription requirement, category, manufacturer, unit, barcode, image, price, and active state |
| `Batch` | Branch medicine batch with batch number, quantity, FEFO expiry, purchase/selling prices, low-stock threshold, and `ACTIVE`/`EXPIRED`/`FROZEN`-style status |
| `InventoryBatch` | Alternative inventory-batch schema tracked by migrations for inventory quantities |
| `StorefrontProduct` | Public listing snapshot with pharmacy/category/medicine links, brand/generic, price, stock, active state, and image |
| `CartLine` | Customer cart item with user, medicine, pharmacy, quantity, and unit price |
| `Order` | POS, B2C, or B2B order with totals, payment/fulfillment status, customer/deliveryman, address, notes, and supplier |
| `OrderItem` | Individual order line with medicine, quantity, unit price, subtotal, and optional B2B fields |
| `Delivery` | B2C/B2B task with recipient, address, assigned rider, status, assignment/completion timestamps |
| `Prescription` | Customer document linked to a branch and order, with file path/type, customer note, `PENDING`/`APPROVED`/`REJECTED` status, verifier, and timestamps |
| `Payment` | Pharmacy/order payment ledger entry with gateway transaction ID, amount/currency, method, and `PENDING`/`SUCCESS`/`FAILED` status |
| `SavedPaymentMethod` | Stored checkout instrument metadata associated with a customer |
| `Notification` | In-app expiry/stock alert with severity, acknowledgement state, and linked batch/medicine context |
| `AuditLog` | Branch mutation record with user, action, entity, old/new JSON, IP address, and timestamp |
| `Role`, `Permission`, `RolePermission`, `UserPermission` | Custom RBAC catalog and role/user grants |
| `PharmacyApiKey` | Active/revoked B2B key metadata; stores a SHA-256 key hash rather than the raw key |

### 🕰️ Migration History

The migration set includes, in order:

1. Initial Identity, pharmacy, and core schema
2. RBAC and permission schema
3. Additional inventory/medicine model synchronization
4. Notifications and batch status
5. Model mismatch fixes
6. Storefront products
7. Payments ledger
8. Audit logs
9. Orders and order items
10. Prescriptions and deliveries
11. Cart
12. Storefront-to-medicine linking
13. Checkout and saved payment methods
14. Prescription customer notes
15. Branch open state
16. Medicine image URLs
17. POS cash payment support
18. Pharmacy active state
19. Medi+ B2B module and partner API keys

---

## 📋 Prerequisites

- 🟣 **.NET SDK 10.0**
- 🐘 **PostgreSQL**, or the Supabase PostgreSQL connection represented by the configured connection string
- 🌐 A browser for the MVC UI
- 🧪 Chrome, Edge, or Brave for Selenium E2E tests
- ☁️ Internet access if the application is configured to use Supabase Storage

> ✅ No Node.js/npm setup is required: frontend libraries are already vendored in `wwwroot/lib`.

---

## ⚙️ Configuration

There is no `.env` file or `.env.example` in the repository. Configuration is read from ASP.NET Core configuration sources, primarily `appsettings.json` and `appsettings.Development.json`.

### 🔧 Configuration Keys

| Key | Purpose |
| --- | --- |
| `ConnectionStrings:DefaultConnection` | PostgreSQL/Npgsql connection string |
| `Supabase:Url` | Supabase project/storage base URL |
| `Supabase:ApiKey` | Supabase API key used by the storage HTTP client |
| `Supabase:BucketName` | Prescription storage bucket; defaults to `prescriptions` in code |
| `PaymentGateway:WebhookSecret` | HMAC secret read by the payment webhook service; the code has a test-secret fallback |

ASP.NET Core environment variables use normal double-underscore mapping, for example:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ConnectionStrings__DefaultConnection = "Host=...;Port=5432;Database=...;Username=...;Password=..."
$env:Supabase__Url = "https://<project>.supabase.co"
$env:Supabase__ApiKey = "<replacement-api-key>"
$env:Supabase__BucketName = "prescriptions"
$env:PaymentGateway__WebhookSecret = "<replacement-webhook-secret>"
```

> 🔐 **Security note:** Treat any checked-in credential as sensitive: replace it with your own secret-bearing configuration and do not publish real passwords or API keys.

### 🌍 Additional Environment Variables (Utilities/Tests)

| Variable | Used by | Purpose |
| --- | --- | --- |
| `DG_CONN` | `Tools/DbSql` | PostgreSQL connection string |
| `E2E_BASE_URL` | Selenium tests | Running application base URL; default `http://localhost:5251` |
| `E2E_HEADLESS` | Selenium tests | `1`, `true`, `True`, or `yes` enables headless mode |
| `E2E_BROWSER` | Selenium tests | `edge`, `chrome`, or `brave` |

---

## 🚀 Getting Started

### 1️⃣ Restore dependencies

```powershell
dotnet restore
```

### 2️⃣ Configure PostgreSQL and Supabase

Set `ConnectionStrings:DefaultConnection` in `appsettings.Development.json` or through environment variables. Configure `Supabase:Url`, `Supabase:ApiKey`, and `Supabase:BucketName` if Supabase uploads are required.

> 💾 When Supabase rejects an upload or is unavailable, the fallback file storage service saves files under `App_Data/uploads/prescriptions`.

### 3️⃣ Apply EF Core migrations

Use the EF Core CLI against a PostgreSQL database:

```powershell
dotnet tool install --global dotnet-ef
dotnet ef database update
```

> ℹ️ `dotnet-ef` is not declared as a repository-local tool manifest, so installing it is an optional global-tool setup step for migrations.

The repository also includes a standalone SQL utility if the EF CLI is unavailable:

```powershell
$env:DG_CONN = "<postgresql-connection-string>"
dotnet run --project Tools/DbSql/DbSql.csproj -- Scripts/ActivateTopAdmin.sql
```

> ⚠️ `ActivateTopAdmin.sql` is a one-off SQL helper and should be reviewed before use.

### 4️⃣ Run the application

```powershell
dotnet run
```

The launch profiles in `Properties/launchSettings.json` use:

| Profile | URL(s) |
| --- | --- |
| HTTP | `http://localhost:5251` |
| HTTPS | `https://localhost:7151` and `http://localhost:5251` |

At startup, the app:

1. Synchronizes custom and Identity RBAC reference data.
2. Creates missing storefront listings for active medicines.
3. In development, seeds demo accounts and operational fixture data.
4. Starts the daily expiry/low-stock background scanner.

### 🧑‍💻 Development Demo Accounts

Development seeding creates these accounts with the password `Mediguard123`:

| Email | Role |
| --- | --- |
| `admin@mediguard.app` | 👑 Admin |
| `manager@citypharmacy.app` | 🏪 Pharmacy Manager |
| `pharmacist@citypharmacy.app` | 💊 Pharmacist |
| `cashier@citypharmacy.app` | 💵 Cashier |
| `rider@citypharmacy.app` | 🏍️ Deliveryman |
| `customer@example.com` | 🙋 Customer |

> 🚧 The demo password is hard-coded in `Data/DemoDataSeeder.cs` and is intended only for local development. The seeder creates one demo branch, **City Pharmacy**.

---

## 🧭 Usage and Main Workflows

### 🗺️ MVC Routes

| Area | Example routes |
| --- | --- |
| 🌐 Public and information | `/`, `/Home/About`, `/Home/Services`, `/Home/Privacy`, `/Storefront/Index` |
| 🔑 Authentication | `/Account/Login`, `/Account/Register`, `/Account/RegisterPharmacy`, `/Account/RegisterSecretAdmin`, `/Account/UserProfile`, `/Account/Logout` |
| 📊 Dashboard | `/Dashboard/Index`, `/Admin/Index`, `/Audit/Index` |
| 💊 Catalog | `/Medicine/Index`, `/Category/Index`, `/Manufacturer/Index`, `/Inventory/Index` |
| 🛒 Shopping | `/Cart/Index`, `/Checkout/Payment`, `/Checkout/Complete`, `/Checkout/Confirmation`, `/Order/Index`, `/Order/Details/{id}` |
| 📝 Prescriptions | `/Prescription/Upload`, `/Prescription/MyPrescriptions`, `/Prescription/PendingQueue`, `/Prescription/Review/{id}` |
| 💳 POS and delivery | `/POS/Index`, `/Delivery/Index`, `/Deliveryman/Index` |
| 🔔 Notifications | `/Notification/Index`, `/Notification/ExpiredMedicines`, `/Notification/BranchAlerts` |
| 🏥 Pharmacy admin | `/Admin/PendingPharmacies`, `/Admin/B2BRequests`, `/Pharmacy/B2BSettings` |

### 🎮 Controller Coverage

| Controller | Implemented capabilities |
| --- | --- |
| `AccountController` | Customer/staff/pharmacy/admin registration, login/logout, profile editing, pending activation/approval pages, and access-denied pages |
| `AdminController` | Platform dashboard, pharmacy approval, B2B request approval, Medi+ configuration/subscription, and API-key generation |
| `AuditController` | Branch audit-log search and audit table rendering |
| `B2BController` | B2B invoice rendering and emergency transfer requests |
| `BranchController` | Branch open/closed status and open-state management |
| `CartController` | Cart page, count, add, quantity, removal, and clear operations |
| `CategoryController` | Category list/create/edit and quick AJAX creation |
| `CheckoutController` | Cart-to-order placement, payment page, saved-method removal, checkout completion, and confirmation |
| `DashboardController` | Role/branch dashboard aggregation |
| `DeliveryController` | Pharmacy delivery board and assigning deliveryman jobs |
| `DeliverymanController` | Rider job list and status updates |
| `FilesController` | Avatar and medicine-image file serving |
| `HomeController` | Public landing, about, services, privacy, and error pages |
| `InventoryController` | Inventory search/views, batch creation, restocking, and medicine batch lookup |
| `ManufacturerController` | Manufacturer list/create/edit and quick AJAX creation |
| `MediPlusB2BController` | Browser-side B2B order creation |
| `MedicineController` | Medicine search/list/details, catalog creation/editing, barcode checks, and AJAX table loading |
| `NotificationController` | Notification feed, expiry/disposal queue, branch alerts, and alert acknowledgement |
| `OrderController` | Customer order history/details/invoices, reorder/cancel, manager queue, and fulfillment status |
| `PaymentController` | Authenticated payment-intent JSON endpoint |
| `PaymentWebhookController` | Anonymous payment webhook payload reception and signature processing |
| `POSController` | Manager POS search/checkout and printable receipt |
| `PharmacyController` | Pharmacy B2B settings, application submission, key regeneration/revocation |
| `PrescriptionController` | Prescription upload/history/document access and pharmacist pending/review/approve/reject workflow |
| `StorefrontController` | Public medicine discovery with pharmacy/location/category filters |
| `UserController` | Staff listing, staff creation, and per-user permission editing |

### 🙋 Example Customer Flow

1. Register or sign in as a customer.
2. Browse `/Storefront/Index`.
3. Add products to `/Cart/Index`.
4. Submit checkout and complete payment/fulfillment choices.
5. Open `/Checkout/Confirmation/{orderId}` and view or re-order from `/Order/Index`.
6. If required items need a prescription, upload the document under `/Prescription/Upload`.

> 💳 The checkout service supports delivery and available fulfillment choices, saved payment instruments, and order status/payment status updates. A `POST /api/Payment/create-intent` endpoint exists, but the current `PaymentService` validates the order and creates synthetic transaction/client identifiers; `CheckGatewayConnectivity()` is hard-coded to return `true` and no external payment SDK is integrated.

### 🏪 Example Pharmacy Flow

1. Sign in as a pharmacy manager, pharmacist, cashier, or deliveryman.
2. Review the dashboard and expiry/branch notifications.
3. Maintain categories, manufacturers, medicines, and batches.
4. The inventory scanner records expired, near-expiry, and low-stock warnings.
5. Process walk-in sales from `/POS/Index`.
6. Review prescription documents and approve or reject them.
7. Fulfill or assign customer and B2B orders.

> 📐 Stock deductions use active, unexpired **FEFO** batches, earliest expiry first.

### 📝 Prescription Document Rules

- Prescription uploads accept `.jpg`, `.jpeg`, `.png`, and `.pdf` files.
- The maximum prescription file size is **5 MB**.
- Profile photos and medicine images use **2 MB** limits and image-only extensions.
- Extension and MIME type must match before upload.
- Uploads are associated with a linked order and branch, and begin in `PENDING` status.
- A pharmacist with `prescription.verify` can approve or reject the document.
- Rejection requires a non-empty reason; approval/rejection also records verifier and timestamp information.
- Supabase is attempted first. Supabase HTTP rejection or unavailable configuration falls back to `App_Data/uploads/prescriptions`.
- Document delivery is branch-owner- or customer-owner-aware where the controller checks ownership/tenant access.

### ⏳ Inventory and Alert Lifecycle

- A batch is normally initialized as `ACTIVE`.
- The daily hosted scanner runs once after application startup and then every 24 hours.
- Expired active batches are changed to `EXPIRED`.
- Active batches expiring within **60 days** receive near-expiry warnings.
- Remaining quantity at or below the batch threshold (default **10**) produces low-stock notifications.
- Healthy stock resolves existing stock notifications.
- Notification records are created or updated by batch and pharmacy context.
- Batch restocking and FEFO deduction update quantity/remaining quantity and mark fully consumed batches `EXHAUSTED` in inventory deduction code.

### 💸 Payment Endpoint and Webhook

`POST /api/Payment/create-intent` requires an authenticated user context containing a pharmacy ID and accepts:

```json
{
  "orderId": "00000000-0000-0000-0000-000000000000"
}
```

The intent response shape is:

```json
{
  "clientSecret": "generated-value",
  "transactionId": "generated-value"
}
```

`POST /api/webhooks/payment` is allow-anonymous and reads raw JSON plus `Stripe-Signature`, `X-Webhook-Signature`, or `X-Signature`. The webhook reconciles `payment_intent.succeeded` and `payment_intent.payment_failed` events. Supported configuration key: `PaymentGateway:WebhookSecret`.

---

## 🤝 Medi+ B2B API

Partner endpoints require the following header:

```text
X-MediGuard-API-Key: <active pharmacy API key>
```

> 🔑 The key is SHA-256 hashed in the database; the raw key is displayed only when it is generated or regenerated.

| Method | Endpoint | Purpose |
| --- | --- | --- |
| `GET` | `/api/v1/b2b/inventory` | Network inventory across active B2B pharmacies |
| `POST` | `/api/v1/b2b/orders/create` | Create a bulk B2B order |
| `GET` | `/api/v1/b2b/orders/{id}` | Read a B2B order visible to the caller pharmacy |
| `POST` | `/api/v1/b2b/transfers/request` | Create an emergency inter-pharmacy stock transfer/order |

| Status | Meaning |
| :-: | --- |
| `401` | Missing key |
| `403` | Invalid, revoked, inactive, or non-activated key |

### 📦 Bulk Order JSON Shape

```json
{
  "supplierPharmacyId": "00000000-0000-0000-0000-000000000000",
  "shippingAddress": "Branch address",
  "notes": "Optional note",
  "items": [
    {
      "medicineId": "00000000-0000-0000-0000-000000000000",
      "quantity": 10
    }
  ]
}
```

> 🚑 The transfer endpoint also accepts `supplierPharmacyId`, `medicineId`, `quantity`, `reason`, and `deliveryNotes`.

---

## 🧪 Testing and Quality

### 🌐 Selenium E2E Tests

Start the MediGuard web application first, then run:

```powershell
dotnet test Tests/MediGuard.E2E/MediGuard.E2E.csproj
```

The suite is browser-driven and serializes test classes to avoid shared database/cart races. Default test settings use:

| Setting | Default |
| --- | --- |
| Base URL | `http://localhost:5251` |
| Browser | Edge |
| Headless | `false` |
| Demo accounts | The development demo accounts and password above |

Override settings with `E2E_BASE_URL`, `E2E_BROWSER`, and `E2E_HEADLESS`. Selenium Manager resolves Chrome/Edge drivers. Brave requires an installed Brave binary.

### ✅ Test Coverage

| Test file | Covers |
| --- | --- |
| `LoginTests.cs` | Demo-account sign-in behavior |
| `AccessControlTests.cs` | Protected-route/role access |
| `AccountRegistrationTests.cs` | Customer/staff-style registration flows |
| `PharmacyApprovalTests.cs` | Registration approval workflow |
| `ShoppingCheckoutTests.cs` | Storefront, cart, checkout, and confirmation |
| `CustomerOrderManagementTests.cs` | Order listing/details/reorder/cancel behavior |
| `PaymentGatewayTests.cs` | Payment UI/API request behavior |
| `PrescriptionFlowTests.cs` | Upload and review queue behavior |
| `PrescriptionLifecycleTests.cs` | Approval/rejection lifecycle behavior |
| `DeliveryJourneyTests.cs` | Branch assignment and rider status journey |

The test assembly has xUnit `[Fact]` and `[Theory]` methods and disables test parallelization for all tests in the assembly because the suite uses a shared running app and database. Browser state is created once per test class instance and closed after each test.

> 📸 Failed browser tests attempt to capture screenshots under the test assembly's `TestResults/screenshots` directory.

### 🔨 Build

```powershell
dotnet build
dotnet publish -c Release
```

> ℹ️ There are no repository scripts for linting or formatting. There is no separate unit-test project for non-browser tests in the current solution file.

### 📖 Useful Command Reference

```powershell
# Run the HTTP launch profile
dotnet run --launch-profile http

# Run the HTTPS launch profile
dotnet run --launch-profile https

# Build the web project in Release mode
dotnet build -c Release

# Publish the web project
dotnet publish MediGuard.csproj -c Release -o publish

# Run Selenium tests against a local server
$env:E2E_BASE_URL = "http://localhost:5251"
$env:E2E_BROWSER = "edge"
$env:E2E_HEADLESS = "true"
dotnet test Tests/MediGuard.E2E/MediGuard.E2E.csproj

# Run a SQL helper through DG_CONN
$env:DG_CONN = "<postgresql-connection-string>"
dotnet run --project Tools/DbSql/DbSql.csproj -- Scripts/ActivateTopAdmin.sql
```

For EF migrations, useful commands include:

```powershell
dotnet ef migrations add <MigrationName>
dotnet ef database update
dotnet ef migrations list
```

---

## 📌 Project Status and Notes

- 🚧 The repository is a functional in-progress ASP.NET Core application with EF migrations and a substantial browser test suite.
- 🌱 Development data is seeded only while `ASPNETCORE_ENVIRONMENT=Development`.
- 🔁 Startup seeding catches database errors and continues rather than blocking application startup.
- ☁️ Supabase storage has a local fallback, but media/profile storage and configured prescription storage should be reviewed for the target deployment.
- 💳 The payment intent implementation is not a real external gateway integration in the current code; it returns synthetic identifiers and has no SDK/API configuration keys.
- 🔔 No email, SMS, push, or external webhook transport implementation is present for the notification features beyond in-app records and the stored B2B webhook URL field.
- 🐳 No Docker configuration or `.env` template is currently present.
- 🔐 The checked-in appsettings contain environment-specific configuration; move them to environment/user secrets or server configuration before deployment.
- 🪛 The standalone SQL helper contains a machine-specific path in `runsql.ps1`; adjust or replace it with repository/environment-relative configuration before use.
- ⚠️ The current webhook verifier contains a final fallback that accepts a non-empty signature when the HMAC result does not match. Treat this as a security/implementation limitation and correct it before production use.
- 🏭 The current fallback and demo behavior are development-friendly; production deployment should review file retention, secret handling, account activation, and external gateway configuration.

---

## ⚠️ Disclaimer

> MediGuard is a software prototype for pharmacy workflow demonstration and evaluation. It does not replace professional pharmaceutical, clinical, or regulatory review. Prescription records, inventory decisions, and medical availability must be validated by authorized professionals and applicable healthcare systems.

---

<div align="center">

💊 **MediGuard** · *Right Medicine. Right Place. Right Time.*

</div>