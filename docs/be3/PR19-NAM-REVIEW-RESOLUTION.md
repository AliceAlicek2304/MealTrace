# Giải trình và Xử lý Review Blockers của Nam trên PR #19 (BE3 / WF-06)

- **Repository:** `AliceAlicek2304/MealTrace`
- **PR mục tiêu:** `#19` — baseline `51212c4d82f4950dce223f4de7408d85a6b2397d` (`integration/p3-monthly-after-pr18`)
- **Reviewer:** Nam (`AndrewwingIT`, review ID `6203718828`, 12 inline comments ngày `2026-12-05T14:49:43Z`)
- **Worktree cô lập:** `D:\Capstone\MealTrace-pr19-nam-blockers`
- **Nhánh làm việc cục bộ:** `review/nam-pr19-blockers` (tách trực tiếp từ `51212c4d82f4950dce223f4de7408d85a6b2397d`; worktree PR #19 gốc và các nhánh PR #20–#23 giữ nguyên 100%, chưa push/merge/rebase)
- **Trạng thái BM04:** Không sửa kết quả BM04 — 30 ca vẫn giữ nguyên `NOT_RUN`. Kết quả test tập trung dưới đây **không** thay thế cổng nghiệm thu release readiness.

---

## 1. Bảng ánh xạ toàn bộ 12 Inline Comments trên PR #19

Toàn bộ 12 inline comments đã được đọc trực tiếp từ GitHub REST API (`repos/AliceAlicek2304/MealTrace/pulls/19/comments`).

| # | Comment ID | Vị trí gốc trên PR #19 | Mức độ | Phân loại | Trạng thái xử lý | Commit |
|---|---|---|---|---|---|---|
| 1 | `4811512588` | `ReportDraftEndpoints.cs:125` | Blocker | `CONFIRMED` (trùng phạm vi sửa ở PR #20) | **FIXED** — Đọc `sub` (`JwtRegisteredClaimNames.Sub ?? ClaimTypes.NameIdentifier`), fail-closed `401 Unauthorized`, bỏ fallback `"admin"`. | `cccb9ca` |
| 2 | `4811512590` | `ReportDraftEndpoints.cs:111` | Blocker | `PARTIALLY CONFIRMED` / `ALREADY FIXED DOWNSTREAM` (`Location` đã sửa ở PR #23; `DbUpdateException` ở PR #20) | **FIXED** — Sửa `Location` dùng đúng chuỗi byte-for-byte với PR #23 (`/api/reports/{id}?view=recomputed&artifactId={artifactId:D}`) để không xung đột khi rebase PR #23 và đóng blocker trực tiếp trên PR #19; thêm `IsTransientConcurrencyConflict` bắt chuỗi `InnerException` cho `40001`/`40P01` (đồng bộ với PR #20). | `cccb9ca` |
| 3 | `4811512592` | `MonthlyReportRepository.cs:210` (`144`, `ServingService.cs:261-263`) | Blocker | `CONFIRMED` | **FIXED** — Áp dụng phương án (A): bổ sung `SettlementId?` & `SnapshotToken?` tùy chọn trên `CreateServingVersionRequest`, xác thực qua `ValidateSettlementAsync` (chỉ KitchenStaff được phép) để tạo Serving V2 gắn Settlement V2 mà giữ nguyên V1 bất biến; tách lỗi stale pin thành `422 REPORT_SETTLEMENT_STALE` (Approval) và `422 HISTORICAL_SETTLEMENT_STALE` (Recompute). | `6ab9f2a` |
| 4 | `4811512595` | `MonthlyReportRepository.cs:190` (`119`) | Blocker | `CONFIRMED` | **FIXED** — Gỡ bỏ hoàn toàn `LOCK TABLE ... IN SHARE MODE` trên 12 bảng. `RecomputeAsync` dùng `RepeatableRead` (MVCC snapshot, không khóa ghi). `ApproveAsync` dùng `RepeatableRead` + khóa mức dòng theo đúng thứ tự chống deadlock: `MonthlyReports (FOR UPDATE)` → `MealDays` trong scope (`ORDER BY "Id" FOR UPDATE`) → `Servings` trong scope (`ORDER BY "Id" FOR UPDATE`). | `d0fe514` |
| 5 | `4811512600` | `MonthlyReportConfiguration.cs:16` | Blocker | `CONFIRMED` | **FIXED** — Thêm partial unique index `IX_MonthlyReports_ScopeHash_Approved` trên `MonthlyReports("ScopeHash") WHERE "State" = 'APPROVED'` (Migration #31), kiểm tra sớm trong `ApproveAsync` và ánh xạ `23505` sang `409 SCOPE_ALREADY_APPROVED`. | `cccb9ca`, `d0fe514` |
| 6 | `4811512603` | `ReportDraftReadRepository.cs:77` (`31`) | Blocker | `CONFIRMED` + `NEEDS POLICY DECISION` (chốt chi tiết ngữ nghĩa `validAt` cấp tháng) | **FIXED (an toàn, giữ tương thích API)** — Đổi sang `SchoolTime.Today(valid)` (UTC+7); mở giao dịch `RepeatableRead READ ONLY` ở đầu `ReadTemporalAsync` khi chưa có ambient transaction; phân giải `IngredientTimeline.PickEffective` theo ngày từng bữa `min(validUtc, endOfMealDaySchoolTimeUtc)` và lưu từ điển theo `IngredientVersion.Id`. Ghi nhận lựa chọn chính sách `validAt` ở Mục 5. | `5743d48` |
| 7 | `4811512608` | `MonthlyReportComparer.cs:26` | Blocker | `CONFIRMED` | **FIXED** — So khớp bằng khóa nghiệp vụ ổn định (`(MealDayId, ClassId)`, `(PlannedRecipeVersionId, ordinal)`, `(IngredientId, ordinal)`, `(SourceEntryId, ordinal)`) bất biến qua tái sinh GUID Serving V1 → V2 và hoán đổi thứ tự; bổ sung diff `PINNED_SETTLEMENT`, `ACTUAL_RECIPE_VERSION`, `SERVED_PORTIONS`, `SUBSTITUTION_REASON`, `INGREDIENT_QUANTITY` (chuẩn hóa g/ml), `INGREDIENT_UNIT`, `WEIGHT_BASIS`, `MISSING_QUANTITY`, `SOURCE_QUANTITY`, `SOURCE_UNIT`, và gắn `ClassId`. | `6113e11` |
| 8 | `4811512610` | `MonthlyReportPdfExport.cs:34` (`53`) | Blocker | `CONFIRMED` | **FIXED** — Thêm `EnsureFontResolver()` khóa tĩnh (`lock`) và gọi một lần khi khởi động trong `Program.cs`; chuẩn hóa `\r\n`/`\r`/`\t`, tách đoạn theo `\n` và character-wrap (theo text element) cho token dài vượt `510pt`. | `6113e11` |
| 9 | `4811512613` | `MonthlyReportReadEndpoints.cs:35` | Blocker + Non-blocking | `CONFIRMED` | **FIXED** — Bổ sung endpoint filter gắn `Cache-Control: no-store, private`, `Pragma: no-cache`, `X-Content-Type-Options: nosniff` cho toàn bộ `/api/reports/*`, `/api/admin/reports/*`, `/api/report-drafts/preview`. Đồng thời xử lý luôn góp ý non-blocking: chỉ cấp Inspector scope khi report đã `APPROVED` (`409 REPORT_NOT_APPROVED`), yêu cầu `FromDate == PeriodStart && ThroughDate == PeriodEnd`, và chống trùng active scope (`409 INSPECTOR_SCOPE_ALREADY_ACTIVE` + partial unique index `WHERE "RevokedAt" IS NULL`). | `cccb9ca`, `d0fe514` |
| 10 | `4811512615` | `MonthlyReportCsvExport.cs:44` (`MonthlyReportPdfExport.cs:87`) | Blocker | `CONFIRMED` | **FIXED** — Bổ sung đủ trường `BR-061` trên CSV (`servingVersionId`, `pinnedSettlementId`, `latestSettlementId`, `nutrientVersionId`, `weightBasis`, `quantity`/`unit` trên `NUTRIENT_INPUT`, `referenceDate`/`lotRef` trên `SOURCE_TRACE`) và trên PDF (`pinned/latest settlement`, `weightBasis`); xuất đầy đủ `Reason`, `ValidAt`, `KnownAt`, `NUTRIENT_DELTA` và `INPUT_DIFFERENCE` kèm lý do hiệu chỉnh theo `BR-064` trên cả CSV và PDF bản `RECOMPUTED`. | `6113e11` |
| 11 | `4811512619` | `MonthlyReportContracts.cs:74` | Blocker | `CONFIRMED` | **FIXED** — Mang `ClassId` lên `DraftSettlementLine`; `MonthlyReportCalculator` trả `SettledPortions = null` nếu có bất kỳ dòng `LatestSettlement` nào thuộc dạng school-wide (`ClassId == null`), tránh cộng trùng `N × Count` qua `N` lớp. | `6113e11` |
| 12 | `4811512622` | `20261204054238_MonthlyReportApproval.cs:88` | Non-blocking | `CONFIRMED` | **FIXED** — Không sửa migration lịch sử #29; thay thế hàm trigger `mealtrace_approved_report_immutable()` trong Migration #31 với `IF TG_OP = 'DELETE' THEN RETURN OLD; END IF; RETURN NEW;`, bổ sung DB trigger append-only cho `MonthlyReportDraftVersions` và `MonthlyReportDraftEvents`, và gỡ hardcode `Assert.Equal(30, known.Length)` trong `ReportDraftMigratedPostgresTests.cs:132`. | `d0fe514`, `522efb5` |

---

## 2. Danh sách Commit Cục bộ & Tệp Thay đổi

Chuỗi commit trên nhánh `review/nam-pr19-blockers` (tính từ baseline `51212c4`):

1. **`cccb9ca`** — `fix(reports): resolve JWT sub actor, unwrap transient concurrency errors, and enforce report security headers`
   - `be/src/MealTrace.Api/Features/ReportDraftEndpoints.cs`
   - `be/src/MealTrace.Api/Features/MonthlyReportReadEndpoints.cs`
2. **`6ab9f2a`** — `fix(serving,reports): support explicit acknowledged settlement re-pin on serving versions and distinguish stale settlement errors`
   - `be/src/MealTrace.Application/Dtos/Kitchen/ServingDtos.cs`
   - `be/src/MealTrace.Application/Features/Kitchen/ServingService.cs`
   - `be/src/MealTrace.Infrastructure/Persistence/Repositories/MonthlyReportRepository.cs`
3. **`d0fe514`** — `fix(reports): replace 12-table SHARE locks with targeted row locks, enforce unique approved ScopeHash, and harden triggers`
   - `be/src/MealTrace.Infrastructure/Persistence/Repositories/MonthlyReportRepository.cs`
   - `be/src/MealTrace.Infrastructure/Persistence/Configurations/MonthlyReportConfiguration.cs`
   - `be/src/MealTrace.Infrastructure/Persistence/Migrations/20261205152119_MonthlyReportConcurrencyAndTriggerHardening.cs`
   - `be/src/MealTrace.Infrastructure/Persistence/Migrations/20261205152119_MonthlyReportConcurrencyAndTriggerHardening.Designer.cs`
   - `be/src/MealTrace.Infrastructure/Persistence/Migrations/MealTraceDbContextModelSnapshot.cs`
4. **`5743d48`** — `fix(reports): use SchoolTime UTC+7, per-meal-date effective nutrients, and single MVCC transaction in ReadTemporalAsync`
   - `be/src/MealTrace.Infrastructure/Persistence/Repositories/ReportDraftReadRepository.cs`
5. **`6113e11`** — `fix(reports): stabilize V1->V2 comparison, prevent school-wide SettledPortions double-count, and harden CSV/PDF exports`
   - `be/src/MealTrace.Application/Features/Reports/Draft/ReportDraftContracts.cs`
   - `be/src/MealTrace.Application/Features/Reports/Draft/ReportDraftCalculator.cs`
   - `be/src/MealTrace.Application/Features/Reports/Draft/MonthlyReportContracts.cs`
   - `be/src/MealTrace.Application/Features/Reports/Draft/MonthlyReportComparer.cs`
   - `be/src/MealTrace.Application/Features/Reports/MonthlyReportCsvExport.cs`
   - `be/src/MealTrace.Api/Features/MonthlyReportPdfExport.cs`
   - `be/src/MealTrace.Api/Features/MonthlyReportReadEndpoints.cs`
   - `be/src/MealTrace.Api/Program.cs`
6. **`522efb5`** — `test(reports): add unit, HTTP, and isolated PostgreSQL regression tests for PR #19 review blockers`
   - `be/tests/MealTrace.Api.Tests/MonthlyReportReviewBlockersTests.cs` (mới)
   - `be/tests/MealTrace.Api.Tests/ReportDraftMigratedPostgresTests.cs`
7. *(Commit tài liệu này)* — `docs(be3): document PR #19 review blocker resolution and dependent PR impact`
   - `docs/be3/PR19-NAM-REVIEW-RESOLUTION.md`

---

## 3. Tóm tắt Nguyên nhân Gốc rễ & Giải pháp Kỹ thuật

### A. Danh tính JWT Actor & Bản duyệt Bất biến
- **Nguyên nhân:** `AuthenticationRegistration` đặt `MapInboundClaims = false`, `JwtTokenService` chỉ phát claim `"sub"`. `ReportDraftEndpoints.Actor(http)` tìm `ClaimTypes.NameIdentifier` / `Identity.Name` nên luôn trả `null` và rơi về chuỗi cứng `"admin"`, đóng băng vào bảng bất biến và SHA-256 hash.
- **Giải pháp:** Dùng `TryActor(http, out var actor)` ưu tiên `JwtRegisteredClaimNames.Sub`, fallback `ClaimTypes.NameIdentifier`, và trả `401 Unauthorized` nếu trống. Không chạm dữ liệu duyệt cũ; mọi thao tác tạo/sửa/từ chối/duyệt/tính lại mới ghi đúng `userId` thật.

### B. Deadlock `STALE_PINNED_SETTLEMENT` (Serving V1 → V2 & PortionSettlement V1 → V2)
- **Nguyên nhân:** `ServingService.AddServingVersionAsync` sao chép cứng `SettlementId` và `SnapshotToken` từ V1, không có đường hợp lệ để Kitchen gắn Serving V2 sang Settlement V2 sau khi Portion Amendment được duyệt. Đồng thời `ApproveAsync` gộp lỗi stale pin vào `REPORT_SOURCE_INCOMPLETE`.
- **Giải pháp:** Mở rộng `CreateServingVersionRequest` thêm hai trường tùy chọn `SettlementId?` và `SnapshotToken?` (tương thích ngược 100%). Khi cung cấp, `AddServingVersionAsync` yêu cầu đủ cả hai trường và kiểm định bằng `IServingRepository.ValidateSettlementAsync` (đảm bảo bản chốt mới nhất đã được Kitchen xác nhận, từ chối `409 STALE_SETTLEMENT` hoặc `400 INVALID_SETTLEMENT_SNAPSHOT` nếu sai), tạo Serving V2 mới mà giữ nguyên Serving V1 bất biến. Tách mã lỗi `422 REPORT_SETTLEMENT_STALE` (Approval) và `422 HISTORICAL_SETTLEMENT_STALE` (Recompute), giữ nguyên cảnh báo `STALE_PINNED_SETTLEMENT` trên Draft.

### C. Đồng thời, Duyệt trùng `ScopeHash` & Deadlock
- **Nguyên nhân:**
  1. `MonthlyReports` thiếu partial unique index trên `ScopeHash` cho trạng thái `APPROVED` → 2 Draft khác nhau cùng phạm vi đều duyệt được.
  2. `ApproveAsync` và `RecomputeAsync` dùng `LOCK TABLE ... IN SHARE MODE` trên 12 bảng lõi → chặn ghi toàn trường và gây rủi ro AB-BA deadlock (`40P01`) với `WorkflowService.SettlePortionsAsync` / `PortionAmendmentService`.
  3. `ReportDraftEndpoints` chỉ `catch (PostgresException)` trực tiếp, bỏ sót `DbUpdateException` bọc `40001`/`40P01` và chưa tách `23505` cho `IX_MonthlyReports_ScopeHash_Approved`.
- **Giải pháp:**
  1. Gỡ hoàn toàn `LOCK TABLE` trên cả `RecomputeAsync` và `ApproveAsync`.
  2. `RecomputeAsync` chạy trong `IsolationLevel.RepeatableRead` (MVCC snapshot nhất quán, không chặn ghi).
  3. `ApproveAsync` chạy trong `IsolationLevel.RepeatableRead`, khóa dòng theo thứ tự cố định: `MonthlyReports` (`FOR UPDATE`) → `MealDays` trong scope (`ORDER BY "Id" FOR UPDATE`, khớp thứ tự `LockMealDaysAsync` và `SettlePortionsAsync`) → `Servings` trong scope (`ORDER BY "Id" FOR UPDATE`). Các phiên ăn/lớp ngoài scope hoàn toàn không bị chặn; cập nhật phục vụ trong scope vẫn được tuần tự hóa đúng.
  4. Migration #31 tạo partial unique index `IX_MonthlyReports_ScopeHash_Approved` (`WHERE "State" = 'APPROVED'`), kết hợp kiểm tra sớm trong `ApproveAsync` và bắt cả `PostgresException` lẫn `DbUpdateException` (`23505` → `409 SCOPE_ALREADY_APPROVED`; `40001`/`40P01` → `409 CONCURRENT_*`).

### D. Tính lại Lịch sử (Temporal Recomputation)
- **Nguyên nhân:** `DateOnly.FromDateTime(valid.UtcDateTime)` lệch lùi 1 ngày từ 00:00–06:59 giờ Việt Nam (`UTC+7`); dùng một `validAt` duy nhất áp lên mọi bữa trong tháng khiến bữa đầu tháng bị gán sai `NutrientVersionId` hoặc fail khi có `EffectiveTo` giữa tháng; gọi `ReadTemporalAsync` ngoài ambient transaction bị tách MVCC snapshot sau `ReadAsync`.
- **Giải pháp:** Mở `RepeatableRead READ ONLY` ở đầu `ReadTemporalAsync` khi `CurrentTransaction is null`; đổi kiểm tra ngày nguồn sang `SchoolTime.Today(valid)` kết hợp ngày bữa ăn (`min(SchoolTime.Today(valid), mealDate)`); phân giải `IngredientTimeline.PickEffective` theo mốc hiệu lực của từng bữa `min(validUtc, endOfMealDaySchoolTimeUtc)` và lưu kết quả theo `IngredientVersion.Id` để nhiều ngày ăn trong cùng tháng giữ đúng phiên bản dinh dưỡng từng thời điểm.

### E. Độ ổn định của `MonthlyReportComparer`
- **Nguyên nhân:** Khóa từ điển theo `IngredientUse.Id` và `SourceAllocation.Id` bị gãy hoàn toàn khi Serving V2 sinh GUID mới, tạo diff giả xóa/thêm và bỏ sót `Quantity`, `Unit`, `WeightBasis`, `ServedPortions`, `ActualRecipeVersionId`, `PinnedSettlement`, `ClassId`.
- **Giải pháp:** Khóa theo định danh nghiệp vụ và thứ tự chuẩn hóa (`(MealDayId, ClassId)` → `(PlannedRecipeVersionId, ordinal)` → `(IngredientId, ordinal)` → `(SourceEntryId, ordinal)`), chuẩn hóa đại lượng sang đơn vị gốc (`kg`/`g` → `g`, `l`/`ml` → `ml`) và đơn vị/trọng số chữ thường, bổ sung đủ các loại diff còn thiếu và gắn `ClassId` trên `MonthlyReportInputDifference`.

### F. Export, Bảo mật & Độ chính xác
- **PDF font resolver & wrap:** Đồng bộ hóa bằng `lock` tĩnh (`EnsureFontResolver()`), gọi một lần tại `Program.cs`; xử lý `\r\n`/`\r`/`\t` và character-wrap token vượt `510pt`.
- **Security headers:** Gắn `Cache-Control: no-store, private`, `Pragma: no-cache`, `X-Content-Type-Options: nosniff` cho toàn bộ `/api/reports/*`, `/api/admin/reports/*`, `/api/report-drafts/preview`.
- **CSV/PDF traceability (`BR-061`, `BR-064`):** Bổ sung đầy đủ mã phiên bản phục vụ/chốt suất/dinh dưỡng, `weightBasis`, `quantity`/`unit` trên `NUTRIENT_INPUT`, `referenceDate`/`lotRef` trên `SOURCE_TRACE`, và toàn bộ `Reason`/`ValidAt`/`KnownAt`/`Comparison` (`NUTRIENT_DELTA`, `INPUT_DIFFERENCE`) cho bản `RECOMPUTED`.
- **`SettledPortions` với `ClassId == null`:** Gắn `ClassId` vào `DraftSettlementLine`; trả `null` nếu có dòng school-wide để tránh cộng trùng `N × Count`.
- **`Location` header của `POST /recomputations`:** Cập nhật về `/api/reports/{id}?view=recomputed&artifactId={result.Document.ArtifactId:D}` khớp chính xác với PR #23 và route GET hiện hữu.

---

## 4. Bằng chứng Kiểm thử (Test Evidence)

### 4.1. Unit & SQLite HTTP Tests (`dotnet test` trên `review/nam-pr19-blockers`)
- **Bộ test chạy:** `MonthlyReportReviewBlockersTests`, `ReportDraftPreviewTests`, `ReportCsvWriterTests`, `ServingServiceTests`
- **Kết quả:** **65 PASSED / 0 FAILED / 0 SKIPPED** (8 giây)
- **Các test mới tiêu biểu trong `MonthlyReportReviewBlockersTests`:**
  - `AddServingVersion_WithValidSettlementAndToken_RepinsWithoutMutatingV1` — **PASS**
  - `AddServingVersion_WithStaleOrPartialSettlementInput_FailsClosed` — **PASS**
  - `Calculator_SchoolWideSettlementAcrossMultipleClasses_DoesNotDoubleCountSettledPortions` — **PASS**
  - `Comparer_RegeneratedIdsAndReorderedRows_ProducesNoFalseInputDiffs` — **PASS**
  - `Comparer_DetectsQuantityUnitServedPortionsAndPinnedSettlementChanges` — **PASS**
  - `PdfExport_ConcurrentColdStartAndLongTokensWithNewlines_Succeeds` — **PASS**
  - `CsvExport_IncludesBr061TraceabilityAndBr064RecomputedComparison` — **PASS**
  - `ReadTemporalAsync_MultiDatePeriod_ResolvesPerMealDateAndRespectsUtcPlus7Boundary` — **PASS**
  - `AuthenticatedHttpEndpoints_PersistDistinctJwtSubActorsAndReturnNoStoreHeaders` — **PASS**

### 4.2. Isolated PostgreSQL 18 Integration & Concurrency Tests
- **Môi trường:** Cụm PostgreSQL 18 riêng biệt tạm thời trong `%TEMP%` (cổng ngẫu nhiên `!= 5432`, user/database riêng, tự dừng và xóa sạch sau khi chạy; không đụng Golden DB hay cổng 5432).
- **`ReportDraftMigratedPostgresTests` (12/12 PASS, 0 FAIL, 0 SKIP):**
  - `PrivateHostConfigurationIsPreparedBeforeStartupAndFailsClosed` — **PASS**
  - `MigratedPublicPreview_AuthorizationLineageSourcesAndSnapshot` — **PASS**
  - `MigratedPublicServing_HttpV1V2AndPreview` — **PASS**
  - `MigratedPublicPhoto_UploadReplayReviewAndPrivateContent` — **PASS**
  - `MonthlyDraft_FrozenAggregationLifecycleAndConflicts` — **PASS**
  - `MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections` — **PASS**
  - `MonthlyApproval_SerializesConcurrentServingCorrection` — **PASS**
  - `MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` — **PASS**
  - `MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules` — **PASS**
  - `MonthlyReviewBlockers_AmendmentRepinServingV2_UnblocksApprovalAndPreservesV1` — **PASS**
  - `MonthlyReviewBlockers_ConcurrentDuplicateScopeApproval_UnscopedWritesAndDraftDeleteTrigger` — **PASS**
  - `MonthlyReviewBlockers_MultiDateTemporalRecompute_UtcPlus7AndExports` — **PASS**
- **`ServingIntegrationTests` (PostgreSQL 18 + SQLite):** **14/14 PASS** (gồm toàn bộ 7 ca `*_Postgres` và 7 ca `*_Sqlite`).

### 4.3. PostgreSQL Migration Parity Rehearsal (`test-postgres-migrations.ps1`)
- **Lệnh:** `be/scripts/test-postgres-migrations.ps1 -PostgresBin "C:\Program Files\PostgreSQL\18\bin" -CandidateRoot "D:/Capstone/MealTrace-pr19-nam-blockers" -BaselineRoot "D:/Capstone/MealTrace-p3-monthly-report" -BaselineMigration "20261204122942_MonthlyReportRecomputedInspectorScope"`
- **Kết quả:** **PASS (exit code 0)**
  - `dotnet ef migrations has-pending-model-changes`: **No pending changes**.
  - Đối chiếu schema `pg_dump` giữa DB tạo mới (`0 → 31`) và DB nâng cấp từ baseline PR #19 (`30 → 31`): **Khớp 100%**.
  - 6 dòng dữ liệu legacy fixture được bảo toàn nguyên vẹn.

---

## 5. Rủi ro Còn lại & Quyết định Chính sách (Policy Decisions)

1. **Ngữ nghĩa `validAt` cho báo cáo đa ngày (`NEEDS POLICY DECISION` cho phiên bản hợp đồng tương lai):**
   - Bản sửa hiện tại giữ nguyên hợp đồng API `POST /api/admin/reports/{id}/recomputations` (vẫn nhận `validAt` + `knownAt`, không breaking FE/PR #23) và tính mốc hiệu lực từng bữa là `min(validUtc, endOfMealDaySchoolTimeUtc)` (cuối ngày `23:59:59.9999999+07:00` của từng `MealDay.Date`).
   - **Các phương án cần team/PO xác nhận nếu muốn tinh chỉnh thêm:**
     - *Phương án 1 (đang áp dụng):* `min(validUtc, endOfMealDaySchoolTimeUtc)` — hỗ trợ đổi phiên bản giữa tháng, hỗ trợ phiên bản hết hạn giữa tháng, đồng thời vẫn tôn trọng `validAt` nếu Admin cắt mốc giữa ngày/giữa tháng.
     - *Phương án 2:* Giải theo thời điểm ghi nhận Serving (`ServingVersion.RecordedAt`) hoặc mốc cố định `12:00+07:00` / `00:00+07:00` của ngày ăn, và coi `validAt` chỉ là trần trên hoặc bỏ tham số `validAt` trên API báo cáo tháng (breaking API).
2. **Dữ liệu đã đóng băng trước khi sửa (nếu có DB staging/test đã chạy PR #19 cũ):**
   - Không có bản sửa nào viết lại bản ghi `APPROVED` cũ (tuân thủ tính bất biến); dữ liệu test/staging cũ có `ApprovedByUserId = "admin"` sẽ giữ nguyên giá trị lịch sử đó, chỉ bản duyệt mới ghi đúng JWT `sub`.
3. **Phạm vi kiểm thử:**
   - Chỉ chạy các bộ test tập trung liên quan BE3/WF-06 và Serving; chưa chạy full regression toàn giải pháp và 30 ca BM04 vẫn là `NOT_RUN`. Không tuyên bố release readiness từ báo cáo này.

---

## 6. Tác động Migration & Schema (Migration #31)

- **Tên migration mới:** `20261205152119_MonthlyReportConcurrencyAndTriggerHardening` (Migration #31, nối tiếp sạch sau #30 `20261204122942_MonthlyReportRecomputedInspectorScope`; 30 migration cũ giữ nguyên 100% ID và nội dung).
- **Thay đổi DDL:**
  1. `CREATE UNIQUE INDEX "IX_MonthlyReports_ScopeHash_Approved" ON "MonthlyReports" ("ScopeHash") WHERE "State" = 'APPROVED';`
  2. Thay `IX_MonthlyReportInspectorScopes_UserId_MonthlyReportId_ClassId` bằng partial unique index `IX_MonthlyReportInspectorScopes_Active_User_Report_Class` (`WHERE "RevokedAt" IS NULL`).
  3. `CREATE OR REPLACE FUNCTION mealtrace_approved_report_immutable()` sửa nhánh `BEFORE DELETE` trả `OLD` cho dòng `DRAFT`.
  4. Tạo hàm `mealtrace_draft_history_immutable()` và 2 trigger `BEFORE UPDATE OR DELETE` trên `MonthlyReportDraftVersions` và `MonthlyReportDraftEvents`.
- **Tác động lên Golden DB:**
  - Golden DB hiện chưa có bảng `MonthlyReports` (hoặc nếu nâng từ PR #19 migration #30 thì cần đảm bảo không tồn tại 2 bản `APPROVED` trùng `ScopeHash` hay 2 dòng active `MonthlyReportInspectorScopes` trùng `(UserId, MonthlyReportId, ClassId)` trước khi chạy migration #31).
  - Không thực hiện bất kỳ thao tác phá hủy nào lên Golden DB.
- **Tác động lên `MealTraceDbContextModelSnapshot.cs`:**
  - EF Core 8.0.11 cập nhật thêm 2 partial unique index và chuẩn hóa định dạng `ToTable(...)` (không thay đổi schema thực tế ngoài 2 index trên; đã chứng minh bằng `test-postgres-migrations.ps1`).

---

## 7. Tác động & Phân tích Chồng lấn với PR Phụ thuộc (#20–#23)

| PR | Trạng thái | Tệp chồng lấn | Mức độ xung đột | Follow-up khuyến nghị (KHÔNG tự động rebase/cherry-pick) |
|---|---|---|---|---|
| **#20** (`codex/fg-revision-pr19`) | Open (pending review) | `ReportDraftEndpoints.cs` | **Trung bình (trùng logic)** | PR #20 đã cài `TryActor` và `IsTransientConcurrencyConflict` giống hệt bản sửa này. Khi rebase PR #20 lên PR #19 mới, giữ bản `ReportDraftEndpoints.cs` của PR #19 (có thêm `ApplySensitiveReportHeadersAsync`, `SCOPE_ALREADY_APPROVED`, `Location`) và chạy lại `ReportDraftEndpointTests.cs` của PR #20 để xác nhận PASS. |
| **#21** (`codex/de-revision-pr19`) | Draft | *(Không có)* | **Không xung đột** | Chỉ cần rebase sạch sau khi PR #19 cập nhật; không cần sửa code. |
| **#22** (`bm04/wf06-test-only-pr19`) | Draft | `ReportDraftMigratedPostgresTests.cs` | **Thấp (khác vùng dòng)** | PR #22 chèn 2 test ở dòng 879; bản sửa này đổi dòng 132, 941 và thêm 4 test ở cuối file. Sau khi PR #19 cập nhật, rebase PR #22 và chạy lại trên PostgreSQL 18 (chú ý Migration #31 cần được apply). |
| **#23** (`be3/fe-integration-readiness`, `2469cfa`) | Draft | `ReportDraftEndpoints.cs`, `Program.cs`, `MonthlyReportContracts.cs`, `MonthlyReportRepository.cs`, `ReportDraftMigratedPostgresTests.cs` | **Thấp (khớp hệt dòng `Location`)** | Dòng `Location` trong `ReportDraftEndpoints.cs` trùng khớp byte-for-byte với PR #23 nên không xung đột logic; các file còn lại khác hoàn toàn vùng dòng. **Follow-up cần làm trên PR #23:** gắn `ReportDraftEndpoints.ApplySensitiveReportHeadersAsync` (`no-store, private` + `nosniff`) cho `MonthlyReportDiscoveryEndpoints.cs` để đồng nhất `BR-SEC-04`, và cập nhật `FE-INTEGRATION-HANDOFF.md` bổ sung mã lỗi mới (`409 SCOPE_ALREADY_APPROVED`, `422 REPORT_SETTLEMENT_STALE`, `409 REPORT_NOT_APPROVED`, `409 INSPECTOR_SCOPE_ALREADY_ACTIVE`) cùng trường tùy chọn `settlementId`/`snapshotToken` khi tạo Serving V2. |

---

## 8. Thứ tự Tích hợp An toàn (Sau khi Reviewer Phê duyệt)

1. Reviewer (Nam) xem xét các commit trên nhánh `review/nam-pr19-blockers` và xác nhận lựa chọn chính sách `validAt` (Mục 5).
2. Khi được duyệt, fast-forward / đưa 7 commit này vào nhánh PR #19 (`integration/p3-monthly-after-pr18`), chạy lại CI + PostgreSQL migration rehearsal (`0 → 31` và `27 → 31`), rồi merge PR #19 vào `main`.
3. Rebase **PR #20** lên `main` mới → bỏ phần trùng `ReportDraftEndpoints.cs`, xác nhận `ReportDraftEndpointTests.cs` PASS, merge PR #20.
4. Rebase **PR #21** và **PR #22** lên `main` mới → chạy lại test PostgreSQL với 31 migrations.
5. Rebase **PR #23** lên `main` mới → áp dụng header `no-store`/`nosniff` cho `MonthlyReportDiscoveryEndpoints.cs`, cập nhật tài liệu handoff FE với mã lỗi mới và re-pin Serving V2, chạy lại `MonthlyReportDiscoveryTests` + `ReportDraftMigratedPostgresTests`.
