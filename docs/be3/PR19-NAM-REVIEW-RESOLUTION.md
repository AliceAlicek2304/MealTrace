# Giải trình và Xử lý Tổng hợp Review của Nam trên PR #19 & PR #20 (BE3 / WF-06)

- **Repository:** `AliceAlicek2304/MealTrace`
- **PR #19:** baseline `51212c4d82f4950dce223f4de7408d85a6b2397d` (`integration/p3-monthly-after-pr18`), review `6203718828` (12 inline comments — `2026-12-05T14:49:43Z`)
- **PR #20:** HEAD `5986347e` (`codex/fg-revision-pr19`, phụ thuộc PR #19), review `6203781072` (8 inline comments — `2026-12-05T15:01:45Z`)
- **PR #23:** HEAD `2469cfa` (`be3/fe-integration-readiness`, phụ thuộc PR #19 — đã có bản sửa `Location` và bản sửa PostgreSQL `42P18` cho discovery filter)
- **Worktree cô lập:** `D:\Capstone\MealTrace-pr19-nam-blockers` — nhánh cục bộ `review/nam-pr19-blockers` (tách từ `51212c4d`; worktree PR #19 gốc và toàn bộ nhánh PR #20–#23 giữ nguyên 100%, chưa push/merge/rebase)
- **Trạng thái BM04:** Không sửa kết quả BM04 — 30 ca vẫn là `NOT_RUN`. Kết quả test tập trung dưới đây **không** thay thế cổng nghiệm thu release readiness.

---

## Ma trận Đối chiếu Tổng hợp PR #19 (12 comments) & PR #20 (8 comments)

Toàn bộ **20 inline comments** (12 trên PR #19 + 8 trên PR #20) đã được đọc trực tiếp từ GitHub REST API.

| Mã nguồn | Vị trí & Mức độ | Tóm tắt phát hiện | Bản sửa đã có ở downstream (#20/#23) | Khoảng trống còn lại (trên nhánh PR gốc) | PR chịu ảnh hưởng | Phụ trách (Owner) | Trạng thái trên `review/nam-pr19-blockers` |
|---|---|---|---|---|---|---|---|
| `#19` `4811512588` | `ReportDraftEndpoints.cs:125` (`Blocker`) | `Actor(http)` luôn rơi về `"admin"` do `MapInboundClaims=false` + JWT chỉ phát `"sub"`. | **Đã sửa ở PR #20 (`5986347e`)** qua `TryActor` (`sub` → `NameIdentifier`, fail-closed `401`). | PR #19 gốc chưa có; PR #20 chưa phủ `POST /revisions` trong test (`4811564758`). | `#19`, `#20` | BE3 / F-G | Đồng bộ giống hệt PR #20 (`cccb9ca`) + test 2 Admin thật (`522efb5`). |
| `#19` `4811512590` + `#20` `4811564745` | `ReportDraftEndpoints.cs:111/118` (`Blocker`) | (1) `Location` của `POST /recomputations` trỏ route 404; (2) thiếu `catch (DbUpdateException)` bọc `40001`/`40P01`. | **(1) Đã sửa ở PR #23 (`2469cfa`)**; **(2) Đã sửa ở PR #20 (`5986347e`)** qua `IsTransientConcurrencyConflict`. | PR #19 gốc thiếu cả hai; PR #20 vẫn còn `Location` 404; `MonthlyReportReadEndpoints.cs` trả `400` thay vì `401` khi thiếu `sub`. | `#19`, `#20`, `#23` | BE3 / F-G | Đồng bộ byte-for-byte với PR #23 (`Location`) & PR #20 (`IsTransientConcurrencyConflict`) + sửa `401` ở `MonthlyReportReadEndpoints` (`cccb9ca`). |
| `#20` `4811564744` | `ReportDraftEndpoints.cs:106` (`Blocker`) | `catch (DbUpdateException)` cho `23505` trên `/approve` chưa lọc `ConstraintName`, nuốt nhầm unique index khác. | Chưa có ở `#20`. | Cần lọc tường minh `IX_MonthlyReportApprovals_MonthlyReportId` / `IX_MonthlyReportApprovals_DraftVersionId` tách khỏi `IX_MonthlyReports_ScopeHash_Approved`. | `#19`, `#20` | BE3 / F-G | **FIXED** (`cccb9ca`, `ad7dee7`); ghi follow-up cho PR #20 (Mục C). |
| `#19` `4811512592` | `MonthlyReportRepository.cs:210,144` & `ServingService.cs:261` (`Blocker`) | Deadlock vĩnh viễn `STALE_PINNED_SETTLEMENT`: Serving V2 copy cứng `SettlementId` V1; Approval/Recompute chặn cứng bằng `REPORT_SOURCE_INCOMPLETE`. | Chưa có ở `#20`–`#23` (bị sót trong `REMEDIATION-TICKETS.md`). | Cần đường re-pin Settlement V2 đã ack trên Serving V2 (chỉ KitchenStaff) + tách lỗi `REPORT_SETTLEMENT_STALE`. | `#19`, `#20` (docs), `#23` (FE handoff) | BE3 + Kitchen | **FIXED** (`6ab9f2a`) + test HTTP/PG (`522efb5`). |
| `#19` `4811512595` | `MonthlyReportRepository.cs:190,119` (`Blocker`) | `LOCK TABLE ... IN SHARE MODE` trên 12 bảng chặn ghi toàn trường & rủi ro AB-BA deadlock (`40P01`) với `SettlePortionsAsync`. | Chưa có (`TKT-03` ở PR #20 mới ghi nhận). | Bỏ `LOCK TABLE`; `RecomputeAsync` dùng MVCC `RepeatableRead`; `ApproveAsync` khóa dòng theo scope (`MonthlyReports` → `MealDays` → `Servings` theo `Id`). | `#19`, `#20` (docs) | BE3 | **FIXED** (`d0fe514`) + test PG cô lập (`522efb5`). |
| `#19` `4811512600` | `MonthlyReportConfiguration.cs:16` (`Blocker`) | Chưa chặn Double-Approval trên 2 Draft khác nhau cùng `ScopeHash`. | Chưa có (`TKT-01` ở PR #20 mới nói duplicate active drafts). | Partial unique index `MonthlyReports("ScopeHash") WHERE "State" = 'APPROVED'` + ánh xạ `23505` → `409 SCOPE_ALREADY_APPROVED`. | `#19`, `#20` (docs), `#22`/`#23` (migration #31) | BE3 | **FIXED** (`d0fe514`, `cccb9ca`, Migration #31) + test đồng thời 2 phiên PG (`522efb5`). |
| `#19` `4811512603` | `ReportDraftReadRepository.cs:77,31` (`Blocker`) | Lệch UTC vs UTC+7 (`SchoolTime`) từ 00:00–06:59; single `validAt` áp cả tháng làm sai dinh dưỡng đa ngày / `EffectiveTo`; thiếu ambient tx ở `ReadTemporalAsync`. | Chưa có (sót trong PR #20 `REMEDIATION-TICKETS.md`). | Đổi sang `SchoolTime.Today(valid)`, phân giải `PickEffective` theo ngày từng bữa, mở `RepeatableRead READ ONLY` khi chưa có ambient tx; chốt chính sách `validAt`. | `#19`, `#20` (docs) | BE3 + PO | **FIXED** (`5743d48`) + test đa ngày & 02:00+07:00 (`522efb5`); ghi rõ quyết định chính sách `validAt`. |
| `#19` `4811512608` | `MonthlyReportComparer.cs:26` (`Blocker`) | Diff theo `IngredientUse.Id`/`SourceAllocation.Id` gãy khi Serving V1→V2 sinh GUID mới; sót `Quantity`/`Unit`/`ServedPortions`/`PinnedSettlement`/`ClassId`. | Chưa có (sót trong PR #20 `REMEDIATION-TICKETS.md`). | So khớp theo khóa nghiệp vụ & giá trị chuẩn hóa (đơn vị/thứ tự) + đủ trường định lượng/settlement/`ClassId`. | `#19`, `#20` (docs) | BE3 | **FIXED** (`6113e11`) + unit tests (`522efb5`). |
| `#19` `4811512610` | `MonthlyReportPdfExport.cs:34,53` (`Blocker`) | Race condition trên `GlobalFontSettings.FontResolver` (500 cold-start); lỗi wrap `\r`/`\n`/`\t` & token dài > `510pt`. | Chưa có (sót trong PR #20 `REMEDIATION-TICKETS.md`). | `lock` tĩnh + khởi tạo 1 lần ở `Program.cs`; chuẩn hóa newline/tab và character-wrap token dài. | `#19`, `#20` (docs) | BE3 | **FIXED** (`6113e11`) + test 8 luồng đồng thời & token dài (`522efb5`). |
| `#19` `4811512613` | `MonthlyReportReadEndpoints.cs:35` (`Blocker` + `Non-blocking`) | Thiếu `Cache-Control: no-store` / `X-Content-Type-Options: nosniff` (`BR-SEC-04`); Inspector Scope cho trùng active & sub-range vô dụng & cấp trên `DRAFT`. | Chưa có (sót trong PR #20 `REMEDIATION-TICKETS.md`). | Gắn endpoint filter `no-store, private` + `nosniff`; chặn cấp scope trên `DRAFT`, kiểm `FromDate..ThroughDate` khớp kỳ, unique partial index chống trùng active scope. | `#19`, `#20` (docs), `#23` (`MonthlyReportDiscoveryEndpoints`) | BE3 | **FIXED** (`cccb9ca`, `d0fe514`) + test HTTP/PG (`522efb5`). |
| `#19` `4811512615` | `MonthlyReportCsvExport.cs:44` & `MonthlyReportPdfExport.cs:87` (`Blocker`) | CSV/PDF thiếu trường truy xuất (`BR-061`) và bảng `Comparison` + `Reason`/`ValidAt`/`KnownAt` cho `RECOMPUTED` (`BR-064`). | Chưa có (sót trong PR #20 `REMEDIATION-TICKETS.md`). | Bổ sung đủ cột/dòng `BR-061` & `BR-064` cho cả CSV và PDF. | `#19`, `#20` (docs) | BE3 | **FIXED** (`6113e11`) + unit & PG tests (`522efb5`). |
| `#19` `4811512619` | `MonthlyReportContracts.cs:74` (`Blocker`) | `SettledPortions` cộng trùng `N × Count` khi có school-wide settlement (`ClassId == null`). | Chưa có (sót trong PR #20 `REMEDIATION-TICKETS.md`). | Mang `ClassId` lên `DraftSettlementLine` và trả `null` cho `SettledPortions` khi có dòng `ClassId == null`. | `#19`, `#20` (docs) | BE3 | **FIXED** (`6113e11`) + unit test (`522efb5`). |
| `#19` `4811512622` | `20261204054238_MonthlyReportApproval.cs:88` (`Non-blocking`) | Trigger `BEFORE DELETE` trên `MonthlyReports` trả `RETURN NEW;` âm thầm hủy xóa `DRAFT`; hardcode `Assert.Equal(30, known.Length)`; thiếu DB trigger cho draft versions/events. | Chưa có (`TKT-02` ở PR #20 có nhắc DB trigger draft). | Sửa hàm trigger trả `OLD` khi `DELETE` qua Migration #31 (không sửa migration #29); thêm trigger append-only cho draft versions/events; bỏ hardcode `30`. | `#19`, `#20` (docs), `#22` | BE3 | **FIXED** (`d0fe514`, `522efb5`). |
| `#20` `4811564749` | `docs/fg-audit/REMEDIATION-TICKETS.md:5` (`Blocker`) | `TKT-01` đánh giá nhẹ Double-Approval cùng `ScopeHash` & danh sách ticket sót 6 blocker của PR #19. | Chưa có ở `#20`. | Cập nhật `TKT-01` (`ScopeHash WHERE State='APPROVED'`) và bổ sung 6 blocker còn sót (hoặc tham chiếu bản sửa trên PR #19). | `#20` | F-G Audit | **Ghi nhận PR #20 follow-up** (không sửa nhánh `#20`). |
| `#20` `4811564754` | `docs/fg-audit/REMEDIATION-TICKETS.md:11` (`Non-blocking`) | `TKT-02` sót 3 điểm FK/immutability: composite FK `(MonthlyReportId, ApprovalId)`, FK `(MonthlyReportId, Version)` + check constraint trên `MonthlyReportDraftEvents`, guard `MonthlyReport` root trong `PrepareEnrollments()`. | Chưa có ở `#20`. | Bổ sung vào `TKT-02` (follow-up ticket sau merge, không cần mở rộng migration PR #19). | `#20` (follow-up) | F-G / BE3 | **Ghi nhận PR #20 follow-up** (không sửa nhánh `#20`). |
| `#20` `4811564758` | `ReportDraftEndpointTests.cs:79` (`Non-blocking`) | Thiếu coverage `POST /revisions`; `LastActor` mới assert `/drafts`; `MissingSub` mới test `/drafts` & `/approve`. | Chưa có ở `#20`. | Mở rộng `ReportDraftEndpointTests.cs` phủ đủ 5 write routes trong PR #20. | `#20` | F-G Audit | **Ghi nhận PR #20 follow-up** (không sửa nhánh `#20`). |
| `#20` `4811564761` | `be/scripts/bm04-evidence/mapping.json:627` (`Non-blocking`) | `W06-05` (`AuditTests` dùng `MemorySource` in-memory) gắn nhầm `"backing": "sqlite"` thay vì `"fake"` (và `W03-01` trong matrix là pure unit test). | Chưa có ở `#20`. | Đổi `W06-05` sang `"backing": "fake"` trong `mapping.json` và `P3-B03-BM04-EVIDENCE-MATRIX.md`. | `#20` | F-G Audit | **Ghi nhận PR #20 follow-up** (không sửa nhánh `#20`). |
| `#20` `4811564765` | `be/scripts/bm04-evidence/validate.mjs:85` (`Non-blocking`) | `requiresPostgres` chỉ đọc từ `--mapping` đầu vào, chưa pin cứng trong `caseIds`. | Chưa có ở `#20`. | Pin cứng `requiresPostgres` trong `caseIds` của `validate.mjs` + kiểm tra chéo `job` vs `backing`. | `#20` | F-G Audit | **Ghi nhận PR #20 follow-up** (không sửa nhánh `#20`). |
| `#20` `4811564768` | `be/scripts/bm04-evidence/ci-trx-gate.mjs:126,190` (`Non-blocking`) | `RUNNER_TEMP` không tồn tại làm fail `Promise.all(realpath)`; so sánh path phân biệt hoa/thường trên Windows; test `pull/19/merge` fail sớm trước regex `source`. | Chưa có ở `#20`. | Bỏ qua root không tồn tại nếu còn ≥1 root hợp lệ; so sánh case-insensitive trên Windows; bổ sung test `checkoutSha` hợp lệ trong `validate.test.mjs`. | `#20` | F-G Audit | **Ghi nhận PR #20 follow-up** (không sửa nhánh `#20`). |

---

## Mục A — Các Blocker Bắt buộc Trước Khi Merge PR #19 (Core Correctness & Actionable Fixes)

### A.1. Core Correctness Blockers (ưu tiên cao nhất — đã sửa và kiểm chứng trên PostgreSQL 18 cô lập)
1. **Phục hồi `STALE_PINNED_SETTLEMENT` không phá vỡ lịch sử (`6ab9f2a`, `4811512592`):**
   - `CreateServingVersionRequest` nhận thêm `SettlementId?` và `SnapshotToken?` tùy chọn (tương thích ngược).
   - `ServingService.AddServingVersionAsync` (chỉ `KitchenStaff`) yêu cầu đủ cả hai trường khi re-pin và kiểm định qua `IServingRepository.ValidateSettlementAsync` (`409 STALE_SETTLEMENT` / `400 INVALID_SETTLEMENT_SNAPSHOT`), tạo Serving V2 gắn Settlement V2 mà giữ nguyên Serving V1 bất biến.
   - `MonthlyReportRepository` tách lỗi stale pin ra mã riêng `422 REPORT_SETTLEMENT_STALE` (Approval) và `422 HISTORICAL_SETTLEMENT_STALE` (Recompute), không trộn với `REPORT_SOURCE_INCOMPLETE` (Rule 4).
2. **Chống Double-Approval cùng `ScopeHash` (`d0fe514`, `cccb9ca`, `ad7dee7`, `4811512600`, `4811564744`):**
   - Migration #31 (`20261205152119_MonthlyReportConcurrencyAndTriggerHardening`) thêm partial unique index `IX_MonthlyReports_ScopeHash_Approved` trên `"MonthlyReports"("ScopeHash") WHERE "State" = 'APPROVED'`.
   - `ApproveAsync` kiểm tra sớm + bắt `23505` từ `ExecuteUpdateAsync` → `409 SCOPE_ALREADY_APPROVED`; `ReportDraftEndpoints` lọc tường minh `ConstraintName` (`IX_MonthlyReports_ScopeHash_Approved` → `SCOPE_ALREADY_APPROVED`; `IX_MonthlyReportApprovals_MonthlyReportId` / `IX_MonthlyReportApprovals_DraftVersionId` → `REPORT_ALREADY_APPROVED`).
3. **Gỡ bỏ `LOCK TABLE ... IN SHARE MODE` trên 12 bảng & chống AB-BA deadlock (`d0fe514`, `4811512595`):**
   - `RecomputeAsync` dùng `IsolationLevel.RepeatableRead` (chỉ đọc lịch sử `<= knownAt`, không chặn ghi).
   - **Lịch sử tại `d0fe514`:** `ApproveAsync` dùng `IsolationLevel.RepeatableRead` + khóa mức dòng theo thứ tự `MonthlyReports (FOR UPDATE)` → `MealDays` trong scope (`ORDER BY "Id" FOR UPDATE`) → `Servings` trong scope (`ORDER BY "Id" FOR UPDATE`). **Hiện tại tại `4077533`:** đã đổi riêng `ApproveAsync` sang PostgreSQL `ReadCommitted` để đóng cửa sổ snapshot-before-lock; vẫn giữ thứ tự khóa này. Các phiên ăn ngoài scope ghi bình thường không bị chặn.
4. **Tính lại lịch sử theo `SchoolTime` UTC+7 & theo ngày từng bữa (`5743d48`, `4811512603`):**
   - Mở giao dịch `RepeatableRead READ ONLY` ở đầu `ReadTemporalAsync` khi `CurrentTransaction is null`.
   - Đổi `DateOnly.FromDateTime(valid.UtcDateTime)` sang `SchoolTime.Today(valid)` kết hợp ngày bữa ăn `min(SchoolTime.Today(valid), mealDate)` — hết lỗi oan từ 00:00–06:59 giờ Việt Nam.
   - Phân giải `IngredientTimeline.PickEffective` theo mốc từng bữa `min(validUtc, endOfMealDaySchoolTimeUtc)` và lập chỉ mục theo `IngredientVersion.Id` để một tháng nhiều ngày giữ đúng nhiều phiên bản dinh dưỡng (`EffectiveFrom`/`EffectiveTo`).
5. **Ổn định `MonthlyReportComparer` qua Serving V1 → V2 (`6113e11`, `4811512608`):**
   - Khóa theo định danh nghiệp vụ và thứ tự chuẩn hóa (`(MealDayId, ClassId)` → `(PlannedRecipeVersionId, ordinal)` → `(IngredientId, ordinal)` → `(SourceEntryId, ordinal)`), loại bỏ hoàn toàn diff giả khi tái sinh GUID hoặc đảo thứ tự.
   - Bổ sung diff chuẩn hóa cho `PINNED_SETTLEMENT`, `ACTUAL_RECIPE_VERSION`, `SERVED_PORTIONS`, `SUBSTITUTION_REASON`, `INGREDIENT_QUANTITY` (chuẩn hóa g/ml), `INGREDIENT_UNIT`, `WEIGHT_BASIS`, `MISSING_QUANTITY`, `SOURCE_QUANTITY`, `SOURCE_UNIT`, và gắn `ClassId`.
6. **Chống cộng trùng `SettledPortions` với school-wide settlement (`6113e11`, `4811512619`):**
   - Mang `ClassId` lên `DraftSettlementLine`; `MonthlyReportCalculator` trả `SettledPortions = null` khi có bất kỳ dòng `LatestSettlement.ClassId == null`, tránh nhân `N × Count` qua `N` lớp.

### A.2. Actionable PDF / Export / Security Fixes (độc lập, đã kiểm chứng) vs Follow-up Tickets
- **Đã sửa trực tiếp trên `review/nam-pr19-blockers` (pre-merge):**
  - `MonthlyReportPdfExport` (`6113e11`, `4811512610`): khóa tĩnh `EnsureFontResolver()` + gọi 1 lần ở `Program.cs`; wrap đúng `\r\n`/`\r`/`\t` và character-wrap token vượt `510pt`.
  - `Cache-Control: no-store, private` + `Pragma: no-cache` + `X-Content-Type-Options: nosniff` (`cccb9ca`, `4811512613`) trên toàn bộ `/api/reports/*`, `/api/admin/reports/*`, `/api/report-drafts/preview` + chuẩn hóa quy tắc `POST /inspector-scopes` (`APPROVED`, đúng khoảng ngày, partial unique index chống trùng active scope).
  - CSV & PDF `BR-061` / `BR-064` (`6113e11`, `4811512615`): đầy đủ trường truy xuất (`servingVersionId`, `pinnedSettlementId`, `latestSettlementId`, `nutrientVersionId`, `weightBasis`, `quantity`/`unit`, `referenceDate`, `lotRef`) và đầy đủ `Reason`/`ValidAt`/`KnownAt`/`Comparison` (`NUTRIENT_DELTA`, `INPUT_DIFFERENCE`) cho bản `RECOMPUTED`.
  - Trigger `BEFORE DELETE` trên `MonthlyReports` (`d0fe514`, `4811512622`): `CREATE OR REPLACE FUNCTION` trả `OLD` khi `DELETE` dòng `DRAFT` + DB triggers append-only cho `MonthlyReportDraftVersions`/`MonthlyReportDraftEvents` + bỏ hardcode `Assert.Equal(30, known.Length)`.
- **Để lại làm follow-up ticket sau merge (không cần mở rộng migration PR #19):**
  - Composite FK `(MonthlyReportId, ApprovalId)` trên `MonthlyReportRecomputations`, FK `(MonthlyReportId, Version)` + check constraint trên `MonthlyReportDraftEvents`, và guard `MonthlyReport` root trong `PrepareEnrollments()` (nêu ở `#20` `4811564754` — Non-blocking `TKT-02`).

---

## Mục B — Đã Được Sửa Sẵn ở PR #20 / PR #23 & Đối chiếu Tương thích

Không viết lại logic mâu thuẫn với PR #20 (`5986347e`) hay PR #23 (`2469cfa`). Đối chiếu cụ thể các phần chồng lấn đã có sẵn trên nhánh `review/nam-pr19-blockers`:

1. **JWT Actor Identity (`TryActor`) — Đã đúng ở PR #20 (`5986347e`):**
   - **So sánh hành vi:** Chữ ký, thứ tự đọc claim (`JwtRegisteredClaimNames.Sub ?? ClaimTypes.NameIdentifier`), `.Trim()`, và fail-closed `401 Unauthorized` trên `review/nam-pr19-blockers` **trùng khớp 100%** với PR #20. Ngoài ra đã đồng bộ fail-closed `401` cho `POST /inspector-scopes` ở `MonthlyReportReadEndpoints.cs` (theo góp ý ở `#20` `4811564745`).
   - **So sánh kiểm thử:** PR #20 test qua `ReportDraftEndpointTests` với stub repository; nhánh này bổ sung test 2 Admin JWT thật xuyên suốt DB/hash/JSON trên cả SQLite và PostgreSQL 18 (`AuthenticatedHttpEndpoints_PersistDistinctJwtSubActorsAndReturnNoStoreHeaders` & `MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules`).
2. **Wrapped PostgreSQL `40001`/`40P01` (`IsTransientConcurrencyConflict`) — Đã đúng ở PR #20 (`5986347e`):**
   - **So sánh hành vi:** Hàm `IsTransientConcurrencyConflict(Exception)` duyệt toàn bộ chuỗi `InnerException` cho `40001` và `40P01` **trùng khớp 100%** với PR #20 và tương thích hoàn toàn với `ReportDraftEndpointTests.cs` của PR #20.
3. **Recomputation `Location` Header — Đã đúng ở PR #23 (`2469cfa`):**
   - **So sánh hành vi:** Dòng trả về `Results.Created($"/api/reports/{id}?view=recomputed&artifactId={result.Document.ArtifactId:D}", result)` trên `review/nam-pr19-blockers` **khớp byte-for-byte** với PR #23 (đóng luôn blocker `#19` `4811512590` và `#20` `4811564745` mà không tạo xung đột nội dung khi rebase PR #23).
4. **CI TRX Gate, S8707 Path Confinement, và PR #23 PostgreSQL `42P18` Discovery Fix (`2469cfa`):**
   - Nằm hoàn toàn ngoài phạm vi PR #19, giữ nguyên trên nhánh PR #20 và PR #23 — không đụng chạm, không sao chép lại.

---

## Mục C — Danh sách Follow-up Riêng cho PR #20 (Ghi nhận — KHÔNG sửa nhánh PR #20)

Nhánh PR #20 (`codex/fg-revision-pr19`, `5986347e`) được giữ nguyên hoàn toàn. Khi cập nhật PR #20 cần thực hiện các mục sau:

1. **[Blocker — `#20` `4811564744`] Lọc `ConstraintName` cho PostgreSQL `23505` trên `/approve`:**
   - Trong `ReportDraftEndpoints.cs`, chỉ ánh xạ `REPORT_ALREADY_APPROVED` cho `IX_MonthlyReportApprovals_MonthlyReportId` / `IX_MonthlyReportApprovals_DraftVersionId`, và `SCOPE_ALREADY_APPROVED` cho `IX_MonthlyReports_ScopeHash_Approved` (nếu rebase lên PR #19 đã cập nhật, sẽ thừa hưởng trực tiếp từ `ad7dee7`).
2. **[Blocker — `#20` `4811564745`] Ghi nhận bản sửa `Location` của `POST /recomputations`:**
   - Ghi nhận rõ `Location: /api/reports/{id}?view=recomputed&artifactId={artifactId:D}` đã có ở PR #23 (và sẽ có sẵn nếu PR #19 lấy chuỗi commit này trước khi PR #20 rebase); không giữ bản 404 `/api/reports/{id}/recomputations/{artifactId}` trên PR #20.
3. **[Blocker — `#20` `4811564749`] Mở rộng `docs/fg-audit/REMEDIATION-TICKETS.md` & `P3-B01-CONCURRENCY-THREAT-MODEL.md`:**
   - Cập nhật `TKT-01` phản ánh đúng rủi ro Double-Approval trên 2 Draft khác nhau cùng `ScopeHash` (`UNIQUE (ScopeHash) WHERE State='APPROVED'`) thay vì chỉ ghi "duplicate active drafts".
   - Bổ sung đầy đủ 6 blocker từ review PR #19 của Nam (hoặc đánh dấu trạng thái đã có bản sửa chờ merge trên PR #19): (i) deadlock `STALE_PINNED_SETTLEMENT`, (ii) `ReadTemporalAsync` UTC+7 & per-meal `validAt`, (iii) `MonthlyReportComparer` V1→V2, (iv) `GlobalFontSettings.FontResolver` race & PDF wrap, (v) `Cache-Control: no-store` / `nosniff`, (vi) CSV/PDF `BR-061`/`BR-064` & `SettledPortions` khi `ClassId == null`.
4. **[Non-blocking — `#20` `4811564754`] Bổ sung `TKT-02`:**
   - Ghi thêm 3 mục FK/guard: composite FK `(MonthlyReportId, ApprovalId)` trên `MonthlyReportRecomputations`, FK `(MonthlyReportId, Version)` + check constraints trên `MonthlyReportDraftEvents`, và `PrepareEnrollments()` guard entity gốc `MonthlyReport`.
5. **[Non-blocking — `#20` `4811564761`] Sửa phân loại `backing` cho `W06-05` (và `W03-01`):**
   - Trong `be/scripts/bm04-evidence/mapping.json` (L627) và `docs/fg-audit/P3-B03-BM04-EVIDENCE-MATRIX.md`, đổi `AuditTests.ExportRangeEncodingInjectionMaskingAndNestedRedaction` (`MemorySource` in-memory) từ `"sqlite"` sang `"fake"`; ghi rõ `W03-01` (`SchoolTimeTests`) là pure unit test.
6. **[Non-blocking — `#20` `4811564765`] Pin cứng `requiresPostgres` trong `validate.mjs`:**
   - Khóa cứng `requiresPostgres` trong bảng `caseIds` của `be/scripts/bm04-evidence/validate.mjs` (tương tự `requiredInCi`/`mainPath`) và kiểm tra chéo `job` vs `backing`.
7. **[Non-blocking — `#20` `4811564758`] Mở rộng coverage `ReportDraftEndpointTests.cs`:**
   - Thêm test cho `POST /api/admin/reports/{id}/revisions` (cả `LastActor`, `401` khi thiếu `sub`, và `409` khi wrapped `40001`/`40P01`), đồng thời assert `LastActor` và `MissingSubAdminAuthHandler` trên đủ cả 5 write routes (`/drafts`, `/revisions`, `/reject`, `/approve`, `/recomputations`).
8. **[Non-blocking — `#20` `4811564768`] Hardening nhỏ cho `ci-trx-gate.mjs` & `validate.test.mjs`:**
   - Bỏ qua root không tồn tại (như `RUNNER_TEMP` trỏ thư mục chưa tạo) thay vì fail toàn bộ `Promise.all(realpath)`; so sánh đường dẫn không phân biệt hoa/thường trên Windows; thêm case có `checkoutSha` hợp lệ cho `pull/19/merge` trong `validate.test.mjs`.

---

## Mục D — Rủi ro Tích hợp, Xung đột PR #20–#23, Tác động Migration & Thứ tự Đề xuất

### D.1. Chuỗi Commit Cục bộ trên `review/nam-pr19-blockers` (8 commits trên baseline `51212c4`)
1. `cccb9ca` — `fix(reports): resolve JWT sub actor, unwrap transient concurrency errors, and enforce report security headers`
2. `6ab9f2a` — `fix(serving,reports): support explicit acknowledged settlement re-pin on serving versions and distinguish stale settlement errors`
3. `d0fe514` — `fix(reports): replace 12-table SHARE locks with targeted row locks, enforce unique approved ScopeHash, and harden triggers`
4. `5743d48` — `fix(reports): use SchoolTime UTC+7, per-meal-date effective nutrients, and single MVCC transaction in ReadTemporalAsync`
5. `6113e11` — `fix(reports): stabilize V1->V2 comparison, prevent school-wide SettledPortions double-count, and harden CSV/PDF exports`
6. `522efb5` — `test(reports): add unit, HTTP, and isolated PostgreSQL regression tests for PR #19 review blockers`
7. `ad7dee7` — `fix(reports): filter approval 23505 catch by explicit unique constraint names`
8. *(Commit tài liệu này)* — `docs(be3): consolidate PR #19 and PR #20 review resolution matrix`

### D.2. Tác động Migration #31 & Golden DB
- **Migration mới:** `20261205152119_MonthlyReportConcurrencyAndTriggerHardening` (#31, nối sau #30 `20261204122942_MonthlyReportRecomputedInspectorScope`; toàn bộ 30 migration trước giữ nguyên).
- **DDL:** `IX_MonthlyReports_ScopeHash_Approved` (`UNIQUE WHERE "State" = 'APPROVED'`), `IX_MonthlyReportInspectorScopes_Active_User_Report_Class` (`UNIQUE WHERE "RevokedAt" IS NULL`), sửa hàm `mealtrace_approved_report_immutable()` nhánh `DELETE` trả `OLD`, thêm 2 trigger append-only trên `MonthlyReportDraftVersions` và `MonthlyReportDraftEvents`.
- **Kiểm chứng đối chiếu:** `be/scripts/test-postgres-migrations.ps1` chạy trên PostgreSQL 18 cô lập: **PASS (exit 0)** — `has-pending-model-changes` sạch, `pg_dump` schema `0 → 31` khớp 100% với `30 → 31`, bảo toàn 6 dòng legacy fixture.
- **Golden DB:** Không chạm Golden DB. Trước khi áp Migration #31 lên môi trường đã có bảng `MonthlyReports`, cần đảm bảo không có 2 dòng `APPROVED` trùng `ScopeHash` hay 2 dòng active scope trùng `(UserId, MonthlyReportId, ClassId)`.

### D.3. Ma trận Xung đột với PR #20–#23
- **PR #20 (`codex/fg-revision-pr19`, `5986347e`):**
  - Chồng lấn trực tiếp trên `ReportDraftEndpoints.cs`. Vì `TryActor` và `IsTransientConcurrencyConflict` giống hệt nhau, khi rebase PR #20 lên PR #19 đã cập nhật, **giữ nguyên bản `ReportDraftEndpoints.cs` của PR #19** (đã có thêm `ApplySensitiveReportHeadersAsync`, lọc `ConstraintName` cho `23505`, và `Location` khớp PR #23), giữ lại `ReportDraftEndpointTests.cs` của PR #20 và bổ sung coverage `/revisions` + các mục Mục C.
- **PR #21 (`codex/de-revision-pr19`, `784392f`):** **0 tệp chồng lấn** — rebase sạch.
- **PR #22 (`bm04/wf06-test-only-pr19`, `34d879a`):** Chạm `ReportDraftMigratedPostgresTests.cs` ở dòng 879 (khác vùng dòng với thay đổi 132, 941 và cuối file) — xung đột thấp/tự merge sạch; cần chạy lại trên PostgreSQL với 31 migrations.
- **PR #23 (`be3/fe-integration-readiness`, `2469cfa`):** Chạm `ReportDraftEndpoints.cs` (khớp byte-for-byte dòng `Location`), `Program.cs` (dòng 118 vs dòng 11), `MonthlyReportContracts.cs` (dòng 9–14 vs 16 & 74), `MonthlyReportRepository.cs` (dòng 15–55 vs 117 & 188), `ReportDraftMigratedPostgresTests.cs` (dòng 922 vs 941). **Follow-up cho PR #23:** gắn `ReportDraftEndpoints.ApplySensitiveReportHeadersAsync` lên `MonthlyReportDiscoveryEndpoints.cs` và cập nhật `docs/be3/FE-INTEGRATION-HANDOFF.md` với mã lỗi mới + trường re-pin Serving V2.

### D.4. Quyết định Chính sách Còn Mở
- **Ngữ nghĩa `validAt` cấp tháng (`ReportDraftReadRepository.ReadTemporalAsync`):** Bản sửa hiện giữ nguyên hợp đồng API (không breaking PR #23/FE) và dùng `min(validUtc, endOfMealDaySchoolTimeUtc)` cho từng bữa theo ngày trường (`UTC+7`). Team/PO cần xác nhận giữ ngữ nghĩa này hay đổi sang mốc khác (`ServingVersion.RecordedAt` / bỏ `validAt` ở v2).

### D.5. Bằng chứng Kiểm thử Đã Chạy (Trung thực — Không chạy full-suite, BM04 giữ 30 `NOT_RUN`)
- **Isolated PostgreSQL 18 (`ReportDraftMigratedPostgresTests`):** **12/12 PASS** (gồm 4 test mới: 2-Admin JWT + headers + inspector scope; Amendment → Serving V2 re-pin → approve & V1 bất biến; 2-session concurrent duplicate `ScopeHash` approval + unscoped writes + `BEFORE DELETE` trigger; multi-date Nov 1/Nov 20 + `02:00+07:00` boundary + CSV/PDF).
- **Isolated PostgreSQL 18 + SQLite (`ServingIntegrationTests`):** **14/14 PASS** (7 PG + 7 SQLite).
- **PostgreSQL 18 Migration Parity (`test-postgres-migrations.ps1`):** **PASS** (`0 → 31` vs `30 → 31`, 6 legacy rows preserved).
- **Focused Unit & SQLite HTTP (`MonthlyReportReviewBlockersTests`, `ReportDraftPreviewTests`, `ReportCsvWriterTests`, `ServingServiceTests`):** **65/65 PASS** (và **9/9 PASS** trên `MonthlyReportReviewBlockersTests` sau commit `ad7dee7`).

### D.6. Thứ tự Tích hợp Đề xuất (Sau khi Reviewer Phê duyệt)
1. **Chốt review trên `review/nam-pr19-blockers`** (xác nhận Migration #31, giải pháp concurrency, và chính sách `validAt`) → cập nhật PR #19 → chạy CI + migration rehearsal → **merge PR #19 vào `main`**.
2. **Cập nhật & rebase PR #20 lên `main`** → bỏ phần trùng `ReportDraftEndpoints.cs` (thừa hưởng bản đã lọc `23505` + `Location` + `no-store`), hoàn tất các mục Mục C (`REMEDIATION-TICKETS.md`, `W06-05` `"fake"`, pin `requiresPostgres`, mở rộng `ReportDraftEndpointTests.cs`, `ci-trx-gate.mjs`) → **merge PR #20**.
3. **Rebase PR #21 và PR #22 lên `main`** → chạy lại PostgreSQL tests với 31 migrations → **merge #21, #22**.
4. **Rebase PR #23 lên `main`** (giữ bản sửa `42P18` `2469cfa`) → thêm `no-store`/`nosniff` cho `MonthlyReportDiscoveryEndpoints.cs` và cập nhật `FE-INTEGRATION-HANDOFF.md` → chạy lại `MonthlyReportDiscoveryTests` + PostgreSQL tests → **merge PR #23**.

---

## PR #25 final review corrections (2026-12-06, local only)

### Review status and decision

- PR #25: Nam's latest submitted GitHub review remains `CHANGES_REQUESTED` (`6204481438`); there is no GitHub `APPROVED` review. His later clarification (`7441792811`) called the snapshot issue major/should-fix; his PostgreSQL 18 reduced-SQL reproduction (`7441917815`) confirmed stale reads under `REPEATABLE READ`. That reproduction did not exercise C#. After local commit `4077533`, Nam verbally reported LGTM/no remaining concurrency blocker; this is informal and does not change GitHub review state. Migration #31 and existing lock order were accepted. The old inline MVCC comment describes pre-fix code and is obsolete. Security-header middleware remains non-blocking without a demonstrated regression.
- PR #19: Hung's latest `CHANGES_REQUESTED` review is `6204928338` (the earlier `6204362617` review was dismissed). Its two blockers are historical source selection and self-contained CSV/PDF evidence. This local change addresses both; neither review has been re-submitted or approved upstream.

### Approval snapshot and PostgreSQL locks

- Root cause: `GetCurrentAsync` established the `REPEATABLE READ` MVCC snapshot before approval locked scoped `MealDays` and `Servings`; a child revision committed in that gap could be omitted without `40001`.
- `ApproveAsync` now uses PostgreSQL `READ COMMITTED`, with the existing `MonthlyReports` → `MealDays` ordered by Id → `Servings` ordered by Id lock chain. Cancelled days are also locked, so a concurrent uncancellation cannot escape the existing-day lock set. `RecomputeAsync` keeps its read-only `REPEATABLE READ` snapshot. Inputs hash, expected version, stale settlement, and scope uniqueness checks remain in place.
- The real `ServingService.AddServingVersionAsync` HTTP path committed V3 while approval was paused after its report lock and before day locks. Approval then returned `409 STALE_INPUTS`, with no approved row. A second real-service test paused approval after scoped locks, observed PostgreSQL `pg_stat_activity.wait_event_type = 'Lock'` on the `ServingVersions` insert, then released approval; the frozen document retained V2 and V3 committed afterward. This verifies the actual `ServingVersions.ServingId` FK key-share conflict with `Servings FOR UPDATE`, rather than assuming it. `PortionSettlements.MealDayId` and `Servings.MealDayId` have FKs to `MealDays`, whose `FOR UPDATE` conflicts with their insert key-share locks on existing days. A newly inserted `MealDay` is a separate phantom scope case; monthly calendar policy should govern such additions.
- `SERIALIZABLE` would add SSI serialization failures and retry/conflict pressure, including for independent changes. For the existing scoped child-write paths, `READ COMMITTED` plus verified FK/row-lock behavior gives a fresh validation read and the smaller change.

### Historical source and exports

- `ReadTemporalAsync` selects the newest source revision satisfying both `RecordedAt <= KnownAt` and `ReferenceDate <= min(valid school date, meal date)` for each allocation. It retains the append-only lineage walk and still returns explicit missingness when no valid source revision exists. PostgreSQL regression: V1 valid for the meal, V2 recorded before `KnownAt` but with a later `ReferenceDate`; recomputation selects V1 and never claims V2 was valid on the meal date.
- CSV `NUTRIENT_INPUT` now includes actual-use quantity/unit/weight basis, nutrient revision, per-100g factors, edible fraction, density and derived gram measures, and unrounded per-use contributions. Both CSV and PDF include `AlgorithmVersion` and the frozen approval's `RoundingVersion`; PDF also prints those factors and contributions. Existing receipt/lot/supplier trace, recomputed comparison, correction reason, valid/known timestamps, and approval hash are retained. The focused CSV test checks factor and version values by column; existing PDF and PostgreSQL export tests check file generation, trace and recomputed metadata.

### Verification and open policy decisions

- Isolated PostgreSQL 18.6, all 31 existing migrations applied: **6 PASS, 0 FAIL, 0 SKIP** focused tests (pre-lock real-service race; post-lock FK wait; duplicate-scope approval; frozen recomputation/export; multi-date recomputation; historical source revision), plus **1 PASS, 0 FAIL, 0 SKIP** repeat of the frozen export endpoint after its final assertions. Directly impacted unit export tests: **2 PASS, 0 FAIL, 0 SKIP**. No full suite or Golden DB rebuild. All 30 BM04 cases remain `NOT_RUN`. Migration code and chain unchanged.
- PO/Hung decision 1: for a mid-month `validAt`, should later meals use that same cutoff (and later receipts fail closed), or should the API reject a `validAt` before `PeriodEnd`? Current behavior is the former.
- PO/Hung decision 2: should a nutrient revision effective after an actual meal time, but before that meal day's end, apply to that meal? Current day-end rule says yes; the contract has no meal-time cutoff. No policy change was made here.
- Integration handoff: PR #25 targets the existing PR #19 branch (`integration/p3-monthly-after-pr18`), whose `51212c4` HEAD is an ancestor of local `4077533`. After reviewer approval, advance that branch with the complete descendant commit chain (fast-forward where possible) to preserve all PR #19 history; do not squash away its baseline or transplant only `4077533`. Before PR #19 merges to `main`, obtain formal re-review of Nam's concurrency correction and Hung's source/export fixes, settle or explicitly accept the two `validAt` decisions, run focused affected PostgreSQL/HTTP checks and CI on the integrated head, and rehearse Migration #31 parity against a disposable database. Do not apply #31 to the shared Development DB during review; first check for duplicate approved `ScopeHash` and duplicate active inspector scopes, then coordinate its application after integration approval.
- Dependency handoff: PR #20 overlaps `ReportDraftEndpoints.cs` and its audit docs; retain the integrated `sub` actor, wrapped concurrency mapping, filtered `23505`, security headers, and correct Recompute `Location: /api/reports/{id}?view=recomputed&artifactId={artifactId}` while carrying over #20's distinct tests/docs. PR #21 has no known file overlap. PR #22 touches `ReportDraftMigratedPostgresTests.cs` in a different region and must be checked against 31 migrations. PR #23 overlaps endpoints, `Program.cs`, contracts, repository and PostgreSQL tests; preserve its FE discovery PostgreSQL `42P18` fix and the correct Recompute `Location` during its later integration.
- Next action: request formal PR #25 re-review from Nam and Hung, with `4077533` evidence; obtain PO/Hung decisions on the two `validAt` cases before updating PR #19 upstream.

## Review 3: chính sách `ValidAt` cấp ngày cho v1 (quyết định Team Leader, local only)

- Recompute giữ nguyên toàn bộ scope của bản approved. Trước khi đọc dữ liệu lịch sử, hệ thống so `SchoolTime.Today(ValidAt)` (UTC+7) với **mọi `Date` trong `approved.Payload.Projection.Meals` đã đóng băng** của chính report đó. Nếu có bữa sau ngày này, toàn bộ yêu cầu trả HTTP `422 { "code": "HISTORICAL_INPUTS_INCOMPLETE" }`; không tạo `MonthlyReportRecomputation`. Không dùng các Serving hiện còn trả về để quyết định scope, vì truy vấn hiện tại có thể bỏ sót bữa từng được approved. `ValidAt` đúng ngày bữa cuối được phép đi tiếp qua các kiểm tra lịch sử và completeness hiện có.
- Hợp đồng v1 chỉ có **ngày nghiệp vụ của bữa ăn**, không có `ServedAt` đáng tin cậy. Chọn nutrient theo cuối ngày bữa ăn (hoặc `ValidAt` nếu sớm hơn) là quy tắc cấp ngày; hệ thống **không xác nhận** revision lúc 15:00 có hiệu lực tại giờ ăn thực tế 11:00. Không suy diễn giờ ăn từ `RecordedAt`, `CreatedAt` hay `CutoffAt`. `ServedAt` trong ngày là yêu cầu thay đổi tiềm năng cho v2, chưa triển khai.
- Quy tắc này nằm trong scope đã duyệt của Review 2 registration v1.4, Logical ERD và BM04: chỉ làm fail-closed cho recomputation khi `ValidAt` chưa bao phủ ngày bữa đã approved, không mở rộng Serving/FE/Mobile contract, không đổi workflow BE1/BE2 hay migration #1–#31. Ba mươi ca BM04 vẫn `NOT_RUN`. Quyết định giữa tháng ở mục D.4 và phần “open policy decisions” phía trên đã được thay bằng chính sách cấp ngày này; giới hạn độ chính xác trong ngày vẫn còn.
