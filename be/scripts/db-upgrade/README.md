# Hướng dẫn nâng cấp Shared PostgreSQL Database (SOP Runbook)

Tài liệu này hướng dẫn quy trình chuẩn để nâng cấp an toàn CSDL PostgreSQL dùng chung của dự án **MealTrace** lên phiên bản schema mới nhất (`20261224125340_CookingPreparations`), bao gồm kiểm tra trước nâng cấp, sao lưu, thực thi script idempotent, hậu kiểm và kết quả kiểm toán (audit) các migration mới.

> [!CAUTION]
> - **Tuyệt đối không** chèn mật khẩu, chuỗi kết nối thật hay bí mật vào file script, README hoặc lịch sử Git. Luôn dùng biến môi trường `PGPASSWORD` hoặc nhập tương tác khi gọi `pg_dump` / `psql`.
> - Nên **tạm dừng tiến trình API/Worker** trỏ vào CSDL dùng chung trong cửa sổ bảo trì ngắn (~1–2 phút) trước khi chạy nâng cấp để tránh xung đột khóa bảng (`AccessExclusiveLock` trên `ServedDishes`, `ServingVersions`, `PortionAmendmentResolutions`).

---

## 1. Phạm vi nâng cấp

Gói script [`upgrade-from-20261205.sql`](./upgrade-from-20261205.sql) được sinh trực tiếp bằng lệnh `dotnet ef migrations script 20261205152119_MonthlyReportConcurrencyAndTriggerHardening --idempotent`, nâng cấp CSDL từ mốc:

- **Baseline chuẩn:** `20261205152119_MonthlyReportConcurrencyAndTriggerHardening`

qua **3 migration** đến mốc mới nhất:

1. `20261218160323_Wf0304ServingAndPreparationLock`
2. `20261224122510_KitchenFoodSamples`
3. `20261224125340_CookingPreparations`

---

## 2. Bước 1 — Kiểm tra hiện trạng trước nâng cấp (`pre-check.sql`)

Chạy script chỉ đọc [`pre-check.sql`](./pre-check.sql) để xác nhận mốc migration hiện tại và kiểm tra dữ liệu trước khi thay đổi schema:

```powershell
psql -X -v ON_ERROR_STOP=1 -h <pg-host> -p <pg-port> -U <pg-user> -d <db-name> -f be/scripts/db-upgrade/pre-check.sql
```

Kiểm tra các kết quả trả về:
1. **`latest_migration`:** Xác nhận DB đang đứng ở `20261205152119_MonthlyReportConcurrencyAndTriggerHardening` (`has_20261205_baseline = t`). Nếu DB cũ hơn mốc này, xem [Mục 5](#5-xử-lý-nếu-db-đang-ở-baseline-cũ-hơn--20261205152119).
2. **`PortionAmendmentResolutions`:** Ghi nhận `total_resolutions`, `approved_true_count`, `approved_false_count`, và đảm bảo `outcome_column_already_exists = f` (không có cột `Outcome` mồ côi trước đó).
3. **`ServedDishes`:** Đảm bảo `negative_served_portions = 0` và `non_positive_served_portions = 0` (khớp với constraint cũ `CK_ServedDishes_ServedPortions_Positive`).
4. **Bảng/cột đích:** Các cột mới và 4 bảng mới (`KitchenPreparationLocks`, `FoodSamples`, `FoodSamplePhotos`, `CookingPreparations`) phải chưa tồn tại (`f`), hoặc nếu đã nâng cấp một phần trước đó thì ghi nhận rõ để dựa vào tính chất idempotent của script.
5. **Triggers bất biến `MonthlyReports*`:** Đảm bảo đủ **5** trigger đang bật (`tgenabled = 'O'`).

---

## 3. Bước 2 — Sao lưu bắt buộc (DB + Thư mục ảnh minh chứng)

### 3.1. Sao lưu PostgreSQL dạng custom (`pg_dump --format=custom`)

```powershell
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$backupFile = "mealtrace-pre-upgrade-$stamp.dump"

pg_dump --format=custom --no-owner --no-privileges -h <pg-host> -p <pg-port> -U <pg-user> -d <db-name> -f $backupFile
```

Xác minh file backup đọc được hoàn chỉnh (bắt buộc trước khi nâng cấp):

```powershell
pg_restore --list $backupFile | Select-Object -First 30
```

### 3.2. Sao lưu đồng bộ thư mục ảnh minh chứng trên filesystem

> [!IMPORTANT]
> CSDL chỉ lưu metadata và SHA-256 (`ServingPhotos.ObjectKey`, `FoodSamplePhotos.ObjectKey`), còn tệp nhị phân `.png`/`.jpg` nằm trên đĩa tại `PhotoStorage:RootPath` (mặc định `be/src/MealTrace.Api/App_Data/evidence-photos`).
> Hãy **nén/sao lưu đồng bộ thư mục `evidence-photos`** cùng thời điểm với `pg_dump` để tránh lệch dữ liệu giữa DB và file ảnh trên đĩa nếu cần restore về sau.

---

## 4. Bước 3 — Thực thi nâng cấp & Hậu kiểm

### 4.1. Chạy script nâng cấp idempotent

```powershell
psql -X -v ON_ERROR_STOP=1 -h <pg-host> -p <pg-port> -U <pg-user> -d <db-name> -f be/scripts/db-upgrade/upgrade-from-20261205.sql
```

- Mỗi migration được bọc trong transaction (`START TRANSACTION; ... COMMIT;`) và kiểm tra `"__EFMigrationsHistory"` qua `DO $EF$ ... END $EF$;`, nên an toàn khi chạy lại nếu trước đó bị ngắt giữa các migration.

### 4.2. Chạy hậu kiểm (`post-check.sql`)

```powershell
psql -X -v ON_ERROR_STOP=1 -h <pg-host> -p <pg-port> -U <pg-user> -d <db-name> -f be/scripts/db-upgrade/post-check.sql
```

Xác nhận ở bảng kết quả cuối cùng:
- `applied_target_migrations = 3`
- `outcome_violations = 0` (`Approved = TRUE -> 'APPROVED'`, `Approved = FALSE -> 'REJECTED'`/`'EXPIRED'`)
- `new_tables = 4` (`KitchenPreparationLocks`, `FoodSamples`, `FoodSamplePhotos`, `CookingPreparations`)
- `validated_fks = 9` (toàn bộ `convalidated = t`, `on_delete_action = 'r'`)
- `validated_cks = 6` và `legacy_positive_ck_count = 0`
- `valid_indexes = 11` (bao gồm 2 partial unique index của `KitchenPreparationLocks`, `IX_FoodSamples_Code`, `IX_CookingPreparations_MealDayId_ClassId_Revision`)
- `intact_monthly_report_triggers = 5`
- **`overall_status = 'PASS'`**

---

## 5. Xử lý nếu DB đang ở baseline cũ hơn (`< 20261205152119`)

Nếu `pre-check.sql` cho thấy `latest_migration` cũ hơn `20261205152119_MonthlyReportConcurrencyAndTriggerHardening` (ví dụ `20261204122942_*` hoặc `20261028090000_*`):

1. **Không** chạy trực tiếp `upgrade-from-20261205.sql` (script này bỏ qua các migration trước `20261205152119`).
2. Sinh lại script idempotent bắt đầu từ đúng `latest_migration` ghi nhận được trong `"__EFMigrationsHistory"`:

```powershell
dotnet build be/MealTrace.sln -c Release -m:1 -p:UseSharedCompilation=false
dotnet ef migrations script <current-migration-id> --idempotent `
  --project be/src/MealTrace.Infrastructure `
  --startup-project be/src/MealTrace.Api `
  --configuration Release --no-build `
  --output upgrade-from-<current-migration-id>.sql
```

3. Có thể diễn tập trước trên cụm PostgreSQL local tạm bằng script có sẵn [`be/scripts/test-postgres-migrations.ps1`](../test-postgres-migrations.ps1) để đối chiếu parity schema giữa bản `upgraded` và `fresh` trước khi áp lên DB dùng chung.

---

## 6. Hướng dẫn Rollback & Giới hạn của EF Core `Down()`

> [!WARNING]
> **Phương án rollback chuẩn duy nhất cho DB dùng chung là `pg_restore` từ bản backup custom trước nâng cấp** (kèm khôi phục thư mục `evidence-photos` tương ứng).

**Lý do không nên chạy `ef database update <baseline>` (`Down()`) sau khi hệ thống đã nhận dữ liệu mới:**
1. **Lỗi cứng nếu có `ServedPortions = 0`:** Migration `20261218160323_Wf0304ServingAndPreparationLock` đã nới constraint `CK_ServedDishes_ServedPortions_Positive` (`> 0`) thành `CK_ServedDishes_ServedPortions_NonNegative` (`>= 0`). Hàm `Down()` của migration này cố khôi phục lại `CK_ServedDishes_ServedPortions_Positive` (`"ServedPortions" > 0`) mà không xóa/sửa dữ liệu — nên **`Down()` sẽ thất bại ngay lập tức với lỗi constraint violation** nếu sau khi nâng cấp đã có bất kỳ bản ghi `ServedDishes` nào phục vụ `0` suất.
2. **Mất ngữ nghĩa `EXPIRED` khi hạ cấp `PortionAmendmentResolutions`:** Hàm `Down()` xóa bỏ cột `"Outcome"`, làm mất thông tin phân biệt giữa phiếu bị từ chối (`REJECTED`) và phiếu hết hạn do bếp chốt nấu (`EXPIRED`) vì cả hai đều có `"Approved" = FALSE`.
3. **Mất toàn bộ bảng mới:** `Down()` thực hiện `DROP TABLE` trên `CookingPreparations`, `FoodSamplePhotos`, `FoodSamples`, `KitchenPreparationLocks` — toàn bộ dữ liệu chế biến và mẫu lưu phát sinh sau nâng cấp sẽ bị xóa vĩnh viễn.

---

## 7. Kết quả Audit các Migration (Ghi chú bàn giao cho Bảo)

| Migration | Tóm tắt thay đổi | Đánh giá an toàn nâng cấp | Ghi chú kỹ thuật cần lưu ý |
|---|---|---|---|
| `20261218160323_Wf0304ServingAndPreparationLock` | Bỏ `CK_ServedDishes_ServedPortions_Positive`, thêm `CookedPortions`/`MealServedPortions`/`VarianceReason`/`DishCookedPortions`, thêm `Outcome` + backfill `Approved -> Outcome`, tạo `KitchenPreparationLocks` với 2 partial unique index. | **An toàn**; backfill cập nhật mọi dòng hiện có nhất quán với 2 constraint `CHECK` mới; partial unique index không xung đột vì bảng mới trống. | `LockedByUserId` không có FK tới `AspNetUsers` (kiểm tra ở tầng app). Rollback `Down()` bị chặn nếu có `ServedPortions = 0` (xem Mục 6). |
| `20261224122510_KitchenFoodSamples` *(Cường)* | Tạo `FoodSamples` (unique `Code`, FK `ServedDishId -> ServedDishes`) và `FoodSamplePhotos` (FK `FoodSampleId -> FoodSamples`), đều `ON DELETE RESTRICT`. | **An toàn khi nâng cấp**; không sửa bảng cũ, không đụng trigger `MonthlyReports*`. | **4 điểm thiếu cứng hóa schema ở tầng DB (hiện được bảo vệ bởi `FoodSampleService` & `LocalPhotoStorage`):**<br>1. Toàn bộ cột chuỗi dùng `text` không `maxLength` (`Code`, `OriginalHash`, `ServedHash`, `ObjectKey`, `Location`, `Unit`...) và `Quantity` dùng `numeric` không chỉ định precision/scale.<br>2. Chưa có DB `CHECK` constraint cho `Quantity > 0`, `Unit IN ('g', 'ml')`, `Revision >= 1`, hay tính nhất quán khi hủy mẫu (`DisposedAt` vs `DisposedById`/`DisposalReason`).<br>3. `FoodSamplePhotos.ObjectKey` chưa có `UNIQUE` index (khác với `ServingPhotos`); `TakenById`/`DisposedById`/`UploadedById` chưa có FK tới `AspNetUsers`.<br>4. Không có trigger chặn `UPDATE` các cột định danh (`Code`, `ServedDishId`, `TakenAt`) khi hủy mẫu (`Revision++`). *(Không sửa trực tiếp migration cũ để bảo toàn lịch sử DB đã triển khai; nên cân nhắc làm một migration hardening riêng nếu cần siết chặt DB sau khóa luận.)* |
| `20261224125340_CookingPreparations` *(Cường)* | Tạo `CookingPreparations` với 4 FK (`Classes`, `MealDays`, `MenuVersions`, `PortionSettlements` - `RESTRICT`) và unique index `(MealDayId, ClassId, Revision)`. | **An toàn khi nâng cấp**; bảng mới hoàn toàn, khóa ngoại đầy đủ và khớp `CookingPreparationConfiguration`. | 1. `DishesJson` lưu dạng `text` tự do (không phải `jsonb` hay `CHECK` JSON).<br>2. Chưa có `CHECK ("Revision" >= 1)` và `RecordedByUserId` chưa có FK tới `AspNetUsers`.<br>3. Tính append-only được bảo vệ ở `MealTraceDbContext.PrepareEnrollments()` (chặn EF `Modified`/`Deleted`), chưa có PostgreSQL trigger riêng ở DB tầng dưới. |
| **Tương tác với `MonthlyReports*`** | Kiểm tra 5 trigger `monthly_report_*_immutable` từ `20261204054238`, `20261204122942`, `20261205152119`. | **Nguyên vẹn 100%**; cả 3 migration mới không sửa hay tắt trigger nào. | Đã được `post-check.sql` kiểm chứng tự động (`tgenabled = 'O'`). |
