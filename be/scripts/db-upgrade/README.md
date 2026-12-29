# Hướng dẫn nâng cấp Shared PostgreSQL Database (SOP Runbook)

Tài liệu này hướng dẫn quy trình chuẩn để nâng cấp an toàn CSDL PostgreSQL dùng chung của dự án **MealTrace** lên phiên bản schema mới nhất (`20261224125340_CookingPreparations`), bao gồm kiểm tra trước nâng cấp, sao lưu, thực thi script idempotent, hậu kiểm và kết quả kiểm toán (audit) các migration mới.

> [!CAUTION]
> - **Tuyệt đối không** chèn mật khẩu, chuỗi kết nối thật hay bí mật vào file script, README hoặc lịch sử Git. Luôn dùng biến môi trường `PGPASSWORD` hoặc nhập tương tác khi gọi `pg_dump` / `psql`.
> - Nên **tạm dừng tiến trình API/Worker** trỏ vào CSDL dùng chung trong cửa sổ bảo trì ngắn (~1–2 phút) trước khi chạy nâng cấp để tránh xung đột khóa bảng (`AccessExclusiveLock` trên `ServedDishes`, `ServingVersions`, `PortionAmendmentResolutions`).

---

## 1. Phạm vi nâng cấp

Gói script [`upgrade-from-20261205.sql`](./upgrade-from-20261205.sql) được xây dựng từ kết quả `dotnet ef migrations script 20261205152119_MonthlyReportConcurrencyAndTriggerHardening --idempotent`, bổ sung thêm pre-DDL guard (`DO $GUARD$`), cờ phiên `mealtrace.upgrade_20261205_guard_ok`, helper theo phiên `pg_temp._apply_upgrade_step`, và mệnh đề `WHERE "Approved" IS NOT NULL` cho lệnh backfill `UPDATE`. Tính tương đương schema của script sau nâng cấp được kiểm chứng khớp **byte-for-byte** qua `pg_dump --schema-only` so với CSDL cài mới từ EF Core. Script nâng cấp CSDL từ mốc:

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

Kiểm tra các kết quả trả về (`[1/4]` → `[4/4]`):
1. **`[1/4]` Lịch sử & trạng thái baseline (`readiness_status`, `recommended_next_step`):** Script an toàn trên cả schema cũ hơn `20261205` (kể cả `20261001122617`, chưa có `ServedDishes`/`ServingVersions`/`MonthlyReports`) nhờ kiểm tra `to_regclass(...)` trước khi đọc bảng:
   - `READY_FROM_20261205`: DB đứng đúng baseline `20261205152119_MonthlyReportConcurrencyAndTriggerHardening`, đủ 32 baseline migrations và 0/3 migration đích — sẵn sàng chạy `upgrade-from-20261205.sql`.
   - `PARTIAL_UPGRADE_RESUME`: Đã có 1 hoặc 2 migration đích theo đúng thứ tự; có thể chạy lại `upgrade-from-20261205.sql` để nối tiếp.
   - `ALREADY_UP_TO_DATE`: Đủ cả 3 migration đích; chạy `post-check.sql` để xác nhận toàn bộ schema.
   - `BASELINE_TOO_OLD` / `UNINITIALIZED` / `INCONSISTENT_HISTORY`: **Không** chạy `upgrade-from-20261205.sql`; xem [Mục 5](#5-xử-lý-nếu-db-đang-ở-baseline-cũ-hơn--20261205152119) và làm theo `recommended_next_step`.
2. **`[2/4]` Bảng tổng hợp kiểm tra bảng nền & trigger (`check_area`, `status`, `readiness`, `metrics_summary`, `next_step`):**
   - `PortionAmendmentResolutions`: Nếu tồn tại, xem `total`, `approved_true`, `approved_false`, và `outcome_exists=false` (khi `READY_FROM_20261205`).
   - `ServedDishes & ServingVersions`: Nếu đã tồn tại, đảm bảo `negative=0` (trước nâng cấp đồng thời `non_positive=0`, `legacy_positive_ck=true`). Nếu đang ở schema `< 20261129120000`, dòng này trả `NOT_AVAILABLE` (`BASELINE_TOO_OLD`) thay vì lỗi.
   - `MonthlyReports* triggers`: Nếu `MonthlyReports` đã tồn tại, đảm bảo `enabled_triggers=5/5`.
3. **`[3/4]` & `[4/4]` Cột đích và 4 bảng mới:** 5 cột mới và 4 bảng mới (`KitchenPreparationLocks`, `FoodSamples`, `FoodSamplePhotos`, `CookingPreparations`) phải chưa tồn tại (`f`) ở mốc baseline, hoặc khớp mức nâng cấp từng phần nếu đang resume.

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

### 4.1. Chạy script nâng cấp có Pre-DDL Guard & Idempotent

```powershell
psql -X -v ON_ERROR_STOP=1 -h <pg-host> -p <pg-port> -U <pg-user> -d <db-name> -f be/scripts/db-upgrade/upgrade-from-20261205.sql
```

Cơ chế bảo vệ 2 lớp của `upgrade-from-20261205.sql`:
1. **Pre-DDL Guard (`DO $GUARD$`) & Cờ phiên `mealtrace.upgrade_20261205_guard_ok`:** Trước khi chạy `$GUARD$`, script commit trạng thái `'false'` cho cờ `mealtrace.upgrade_20261205_guard_ok`. Khối `$GUARD$` từ chối ngay lập tức (`RAISE EXCEPTION`) nếu thiếu `"__EFMigrationsHistory"`, thiếu bất kỳ migration nào trong 32 baseline migrations (đến `20261205152119`), có migration lạ ngoài lịch sử 35 migration của nhánh `main`, thứ tự 3 migration đích bị nhảy cóc/sai trình tự, hoặc thiếu bảng nền (`PortionAmendmentResolutions`, `ServedDishes`, `ServingVersions`, `Classes`, `MealDays`, `MenuVersions`, `PortionSettlements`). Cờ phiên chỉ chuyển sang `'true'` ở dòng cuối `$GUARD$` khi toàn bộ kiểm tra đều đạt.
2. **Mỗi migration là một transaction độc lập (`START TRANSACTION; CALL pg_temp._apply_upgrade_step(...); COMMIT;`):**
   - Bên trong `_apply_upgrade_step` kiểm tra **đầu tiên** `mealtrace.upgrade_20261205_guard_ok = 'true'` trước cả `IF EXISTS` và `EXECUTE` — bảo đảm cả 3 block M1/M2/M3 đều tự từ chối nếu `$GUARD$` thất bại ngay cả khi người chạy quên `-v ON_ERROR_STOP=1`.
   - `20261218160323` (step 1) chỉ chạy khi chưa có trong `"__EFMigrationsHistory"` và đã có `20261205152119`; backfill `Outcome` với `WHERE "Approved" IS NOT NULL`.
   - `20261224122510` (step 2) yêu cầu đã có `20261218160323` trước đó (nếu step 1 lỗi vẫn tự chặn kể cả khi thiếu `-v ON_ERROR_STOP=1`).
   - `20261224125340` (step 3) yêu cầu đã có `20261224122510` trước đó.
3. **Dọn dẹp cuối script:** Xóa giá trị cờ phiên (`mealtrace.upgrade_20261205_guard_ok`) và `DROP` các đối tượng `pg_temp` (`_apply_upgrade_step`, `_upgrade_guard_key`).

#### Xử lý khi nâng cấp bị gián đoạn ở Migration 2 hoặc Migration 3 (Partial Upgrade Recovery)

Do mỗi migration nằm trong 1 transaction riêng:
- Nếu `20261218160323` đã `COMMIT` thành công nhưng `20261224122510` hoặc `20261224125340` gặp lỗi (mất kết nối, lock timeout, thiếu quyền...):
  - Transaction của migration bị lỗi sẽ **tự `ROLLBACK` hoàn toàn** (không để lại bảng/index nửa vời và không ghi vào `"__EFMigrationsHistory"`).
  - Các bảng/cột của migration trước đó đã commit nguyên vẹn.
- **Cách khôi phục an toàn:**
  1. Chạy lại `pre-check.sql` -> xác nhận `readiness_status = 'PARTIAL_UPGRADE_RESUME'` và kiểm tra migration nào đã có mặt.
  2. Khắc phục nguyên nhân gây lỗi (timeout, lock API đang chạy, quyền PostgreSQL).
  3. **Chạy lại nguyên văn lệnh `upgrade-from-20261205.sql`** (với `-v ON_ERROR_STOP=1`): block đã commit sẽ bỏ qua idempotent, các migration còn thiếu sẽ chạy nối tiếp sạch sẽ. Nếu buộc phải quay về trạng thái ban đầu trước nâng cấp, thực hiện `pg_restore` từ file `.dump` tại Mục 3.

### 4.2. Chạy hậu kiểm (`post-check.sql`)

```powershell
psql -X -v ON_ERROR_STOP=1 -h <pg-host> -p <pg-port> -U <pg-user> -d <db-name> -f be/scripts/db-upgrade/post-check.sql
```

Script hậu kiểm không chỉ đếm tên mà **kiểm tra sâu từng thuộc tính ở catalog PostgreSQL** (`pg_constraint`, `pg_class`, `pg_attribute`, `pg_index`, `pg_trigger`) ở `[4/4]` (và in snapshot thực tế ở `[3/4]`). Xác nhận ở bảng kết quả cuối `[4/4]`:
- `applied_target_migrations = 3` (đủ cả 3 migration đích)
- `outcome_violations = 0` (`Approved = TRUE -> 'APPROVED'`, `Approved = FALSE -> 'REJECTED'`/`'EXPIRED'`)
- `new_tables = 4` (`KitchenPreparationLocks`, `FoodSamples`, `FoodSamplePhotos`, `CookingPreparations`)
- `new_columns = 5` (`ServingVersions.{CookedPortions, MealServedPortions, VarianceReason}`, `ServedDishes.DishCookedPortions`, `PortionAmendmentResolutions.Outcome`)
- `validated_fks = 9` (khớp đúng từng cặp bảng con→cha, đúng thứ tự cột con & cột cha tham chiếu qua `conkey`/`confkey`, `convalidated = t`, và `confdeltype = 'r'` tức `ON DELETE RESTRICT`)
- `validated_cks = 6` (đúng bảng, `convalidated = t`, và khớp chính xác biểu thức chuẩn hóa `pg_get_constraintdef(con.oid)`) và `legacy_positive_ck_count = 0` (`CK_ServedDishes_ServedPortions_Positive` đã được gỡ)
- `valid_indexes = 11` (đúng bảng, `indisvalid = t` & `indisready = t`, đúng cờ `indisunique`, đúng thứ tự cột khóa qua `indkey`, và đúng `indpred` cho 2 partial unique index `"ClassId"ISNULL` / `"ClassId"ISNOTNULL` trong khi 9 index còn lại `indpred IS NULL`)
- `intact_monthly_report_triggers = 5` (đang bật `tgenabled = 'O'`)
- `failed_checks = ''` (chuỗi rỗng khi mọi check đạt; liệt kê đúng tên hạng mục fail nếu có sai lệch)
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

---

## 8. Đề xuất Hardening Schema cho `KitchenFoodSamples` & `CookingPreparations` *(Follow-up PR)*

> [!NOTE]
> Mục này chỉ tổng hợp đề xuất để đội ngũ mở **PR hardening riêng về sau**. Trong phạm vi PR #52 tuyệt đối **không** sửa lại migration cũ và **không** phát sinh migration mới làm lệch schema hiện hành của các nhánh/môi trường đang review.

### 8.1. `FoodSamples` & `FoodSamplePhotos` (`20261224122510_KitchenFoodSamples`)

1. **Siết kiểu dữ liệu & `maxLength`:** Thay `text` không giới hạn bằng độ dài hợp lý (`Code` <= 64, `DishName`/`ClassName` <= 256, `TakenBy`/`DisposedBy` <= 256, `Unit` <= 16, `Location` <= 256, `Note`/`DisposalReason` <= 500, `OriginalHash`/`ServedHash` = 64, `ContentType` <= 64, `ObjectKey` <= 512) và `Quantity` sang `numeric(12,2)`.
2. **Bổ sung `CHECK` constraints ở tầng DB:**
   - `"Quantity" > 0`
   - `"Unit" IN ('g', 'ml')`
   - `"Revision" >= 1`
   - Tính nhất quán trạng thái hủy mẫu: `("DisposedAt" IS NULL AND "DisposedById" IS NULL AND "DisposalReason" IS NULL) OR ("DisposedAt" IS NOT NULL AND "DisposedById" IS NOT NULL AND "DisposalReason" IS NOT NULL)`
3. **Bổ sung `UNIQUE` index & FK người thao tác:**
   - `CREATE UNIQUE INDEX "IX_FoodSamplePhotos_ObjectKey"` (đồng bộ với `ServingPhotos` tránh trỏ trùng file trên đĩa).
   - FK `ON DELETE RESTRICT` cho `TakenById`, `DisposedById`, `UploadedById` -> `AspNetUsers("Id")` (hoặc chuẩn hóa cùng pattern `LockedByUserId` nếu giữ decoupling Identity).
4. **Trigger bảo vệ các cột bất biến khi `Revision++`:** Chặn `UPDATE` thay đổi `Code`, `ServedDishId`, `DishName`, `ClassName`, `TakenById`, `TakenAt`, và yêu cầu `NEW."Revision" = OLD."Revision" + 1`.

### 8.2. `CookingPreparations` (`20261224125340_CookingPreparations`)

1. **Kiểu JSON & miền giá trị:** Cân nhắc chuyển `DishesJson` sang `jsonb` (hoặc thêm `CHECK` xác thực cấu trúc JSON không rỗng) và `CHECK ("Revision" >= 1)`.
2. **Bổ sung FK / Trigger append-only ở DB:** Thêm FK `RecordedByUserId -> AspNetUsers("Id")` (`RESTRICT`) nếu chuẩn hóa Identity FK, và thêm trigger PostgreSQL `BEFORE UPDATE OR DELETE` chặn sửa/xóa mọi bản ghi `CookingPreparations` (bổ sung lớp bảo vệ DB song song với `MealTraceDbContext.PrepareEnrollments()`).
