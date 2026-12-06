# Bàn giao FE — BE3 / WF-06

**Baseline:** `main` (`67779023bbfe943ed156397c1c7f2796be238b13`, đã merge PR #19 `fda2187` và PR #20 `49c61b6`, 31 EF Core migrations), cộng nhánh `be3/fe-integration-readiness`. Đã đối chiếu `Program.cs`, các endpoint classes, DTO, repository và test; route trong kế hoạch chỉ là đề xuất nếu chưa được register. API dùng Bearer JWT từ `POST /api/auth/login` (fail-closed `401` nếu thiếu `"sub"`). Mọi route `/api/admin/reports`, `/api/admin/reports/*`, `/api/report-drafts/preview` và `/api/reports/*` trả header `Cache-Control: no-store, private`, `Pragma: no-cache`, `X-Content-Type-Options: nosniff`. OpenAPI Development: `/swagger/v1/swagger.json`, `/swagger`.

## Phạm vi v1.4 và kết luận từng luồng

FR-06/23/24, NFR-01/02 yêu cầu báo cáo meal/nutrition truy từ serving thực tế đến ingredient use, source entry và supplier; số liệu đã duyệt được giữ, bản tái tính so riêng và xuất CSV/PDF. Đây là ước tính từ dữ liệu ghi nhận, không là chứng nhận an toàn thực phẩm. `GET /api/reports/{id}/lineage` thuộc `MealEndpoints` là lineage legacy một bữa (`ReportSnapshot`), không phải monthly WF-06.

| Luồng | Endpoint thật, DTO | Quyền | Status và lỗi | FE |
| --- | --- | --- | --- | --- |
| A. Tìm lại, preview, tạo/đọc draft, thiếu dữ liệu | `GET /api/admin/reports` (`MonthlyReportListRequest` query → `MonthlyReportPage`); `POST /api/report-drafts/preview` (`ReportDraftRequest` → `ReportDraftPreview`); `POST /api/admin/reports/drafts` (`MonthlyReportCreateRequest` → `MonthlyReportView`); `GET /api/admin/reports/{id}` và `/versions/{version}` → `MonthlyReportView` | ADMIN | List/preview/read 200, create 201; list query sai 400 `INVALID_REPORT_QUERY`; draft scope sai 400 `INVALID_DRAFT_SCOPE`; ID/version không có 404; idempotency key khác scope 409 `IDEMPOTENCY_SCOPE_CONFLICT`. Draft thiếu dữ liệu vẫn 201, `completenessStatus: INCOMPLETE` và `issues`. | **READY_FOR_FE**: list trả ID để mở lại qua GET detail sau phiên khác; không trả frozen payload. |
| B. Review, reject, revise, approve | `POST /api/admin/reports/{id}/reject` (`MonthlyReportRejectRequest` → `MonthlyReportView`); `/revisions` (`MonthlyReportRevisionRequest` → `MonthlyReportView`); `/approve` (`MonthlyReportApproveRequest` → `MonthlyReportApprovedView`) | ADMIN | Reject/approve 200, revise 201; body sai 400; ID không có 404; version/hash/input/state cũ hoặc tranh chấp đồng thời 409 (`STALE_INPUTS`, `STALE_PINNED_SETTLEMENT`, `SCOPE_ALREADY_APPROVED`, `REPORT_ALREADY_APPROVED`, `CONCURRENT_REPORT_CHANGE`); thiếu nguồn 422 `REPORT_SOURCE_INCOMPLETE`, thiếu nutrition 422 `REPORT_NUTRITION_INCOMPLETE`. | **READY_FOR_FE**. Sự kiện reject lưu reason/actor ở DB nhưng API không trả history: **NON_BLOCKING** cho thao tác, release/audit gap cho màn history. |
| C. Approved frozen read và audit metadata | `GET /api/admin/reports/{id}?view=as-approved` → `MonthlyReportApprovedView`; `GET /api/reports/{id}[?view=as-approved]` → `ScopedMonthlyReportResponse` | Admin route: ADMIN. Scoped route: ADMIN hoặc tài khoản Inspector không mang bốn staff role, có grant còn hạn và report scope phủ mọi lớp/toàn kỳ. | 200; view sai 400 `INVALID_REPORT_VIEW`; chưa approve 404; sai scope 403, token không hợp lệ/hết hiệu lực 401. | **READY_FOR_FE**. Admin response có approved hash, actor/time/reason, algorithm/rounding, draft version, inputs hash và frozen payload. Scoped response che supplier contact, `redacted: true`. |
| D. Recompute và compare | `POST /api/admin/reports/{id}/recomputations` (`MonthlyReportRecomputeRequest` → `MonthlyReportRecomputedView`); `GET /api/reports/{id}?view=recomputed&artifactId={artifactId}` → `ScopedMonthlyReportResponse.comparison` | POST ADMIN; GET ADMIN/Inspector đúng scope | POST 201 (`Location: /api/reports/{id}?view=recomputed&artifactId=...`); request sai 400 `INVALID_RECOMPUTATION`; ID không có 404; state/version/hash/concurrency sai 409 (`STALE_PINNED_SETTLEMENT`, `CONCURRENT_REPORT_CHANGE`); historical scope/input thiếu hoặc `validAt` giữa tháng trước ngày bữa ăn đã duyệt (Option D, theo ngày `SchoolTime` UTC+7) 422 `HISTORICAL_MEAL_SCOPE_UNAVAILABLE`/`HISTORICAL_INPUTS_INCOMPLETE`. GET view sai 400, artifact không có 404, sai scope 403. | **READY_FOR_FE**; dùng `artifactId` và `Location` trỏ về GET thật. Độ chính xác `ServedAt` trong ngày dời sang v2 (không thêm Migration #32). Không có `/comparisons/{id}` riêng. |
| E. Export | `GET /api/reports/{id}/csv` hoặc `/pdf`; tùy chọn `?view=recomputed&artifactId={artifactId}` → `text/csv; charset=utf-8` hoặc `application/pdf` | ADMIN/Inspector đúng scope | 200 file; view sai 400 `INVALID_REPORT_VIEW`; chưa approve/artifact không có **404**; sai scope 403; auth hết hạn 401. | **READY_FOR_FE**. 404 của unapproved export khác 409 ở kế hoạch; giữ behavior hiện có chờ reviewer. |
| F. Trace và Inspector | `GET /api/reports/{id}/trace` (cùng view query) → `ScopedMonthlyReportTraceResponse`; `POST /api/admin/reports/{id}/inspector-scopes` (`InspectorScopeRequest` → `InspectorScopeResponse`); `DELETE /api/admin/reports/{id}/inspector-scopes/{scopeId}` | Trace ADMIN/Inspector đúng scope; cấp/thu hồi ADMIN | Trace 200/400/403/404; cấp 201, body/scope sai 400 `INVALID_INSPECTOR_SCOPE`, grant tài khoản không hoạt động 400 `INSPECTOR_GRANT_INACTIVE`, report không có 404; thu hồi 204/404. | **READY_FOR_FE**, còn quyết định chính sách Inspector. Cần grant tài khoản còn hạn trước, report scopes phủ mọi lớp và toàn kỳ. |

Tất cả route trên cần JWT: thiếu token thường 401, staff role sai 403. Các nhánh 400/409/422 nêu trên trả JSON `{"code":"..."}`; vài 400 có thêm `detail`. 403/404 không bảo đảm JSON code. FE phải xử lý HTTP status trước. Endpoint chưa khai báo error code riêng cho lỗi hạ tầng.

## JSON nối FE

Request sau **đối chiếu DTO**. GUID, hash, ngày và số trong các ví dụ là **minh họa**, không phải seed. Response là **trích đoạn các field có thật** (JSON hợp lệ nhưng lược các field còn lại); dùng OpenAPI để sinh kiểu đầy đủ. API serialize camelCase.

Tìm lại báo cáo sau đăng nhập: `GET /api/admin/reports?periodStart=2026-11-01&periodEnd=2026-11-30&classId=11111111-1111-1111-1111-111111111111&state=DRAFT&page=1&pageSize=20`. Các filter là tùy chọn và so khớp chính xác: `periodStart`, `periodEnd` đọc từ scope đã lưu, `classId` nằm trong `classIds`, `state` là `DRAFT`, `REJECTED` hoặc `APPROVED` theo trạng thái bản hiện hành. `REJECTED` được suy từ rejection event của version hiện hành. Mặc định page 1, pageSize 20; pageSize tối đa 50. Sắp xếp `reportCreatedAt DESC, id DESC`, tổng `total` đếm sau filter. Trang rỗng trả `items: []`, `total: 0`. Ví dụ response 200 **minh họa đúng DTO đầy đủ**:

```json
{"items":[{"id":"33333333-3333-3333-3333-333333333333","periodStart":"2026-11-01","periodEnd":"2026-11-30","classIds":["11111111-1111-1111-1111-111111111111"],"mealTypes":["Lunch"],"version":1,"state":"DRAFT","reportCreatedAt":"2026-12-05T08:00:00Z"}],"total":1,"page":1,"pageSize":20}
```

`GET /api/admin/reports` chỉ trả summary; dùng `items[].id` gọi `GET /api/admin/reports/{id}` để lấy `inputsHash`, `payloadHash`, dữ liệu thiếu và version mới nhất. List không trả supplier contact, dữ liệu trẻ hay payload. Page/pageSize ngoài giới hạn, classId rỗng, periodStart > periodEnd hoặc state lạ trả 400 `{"code":"INVALID_REPORT_QUERY"}`. Ngày/GUID không parse được cũng là 400 từ ASP.NET binder nhưng không bảo đảm cùng JSON code. Query phân trang tại DB, không tải toàn bộ báo cáo lên server; filter period/class trên scope JSON hiện có, không cần migration. Đây là offset pagination có thứ tự xác định; nếu dữ liệu được thêm trong lúc duyệt trang thì FE nên refresh trang đầu.

Tạo draft (`POST /api/admin/reports/drafts`); preview dùng bốn trường đầu, bỏ `clientRequestId`:

```json
{"periodStart":"2026-11-01","periodEnd":"2026-11-30","classIds":["11111111-1111-1111-1111-111111111111"],"mealTypes":["Lunch"],"clientRequestId":"22222222-2222-2222-2222-222222222222"}
```

201 draft, ví dụ dữ liệu thiếu:

```json
{"id":"33333333-3333-3333-3333-333333333333","version":1,"state":"DRAFT","inputsHash":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","payloadHash":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","payload":{"completenessStatus":"INCOMPLETE","issues":[{"code":"NO_APPLICABLE_MEALS","detail":"No selected meal days match the selected classes and school years."}]},"createdAt":"2026-12-05T08:00:00Z"}
```

`payload.projection.meals[]` chứa `mealDayId`, `date`, `mealType`, `classId`, `pinnedSettlement`, `latestSettlement`, `serving`, `issues`. Trong `serving.dishes[].ingredientUses[].allocations[]`, dùng `sourceEntryVersionId`, `source.supplierRevisionId` và source reference/date để dựng trace. `sourceStatus: EXPLICIT_GAP` đi kèm `missingQuantity`/`missingReason`; không hiển thị `knownSum` như tổng đầy đủ khi `unknownUses > 0` hoặc `roundedTotalIfKnown` là null. Preview có nutrition `UNCALCULATED`; draft persisted có kết quả tính.

Reject/approve đều yêu cầu version, input hash và reason; revise chỉ dùng hai field đầu sau khi upstream data đã thay đổi:

```json
{"expectedVersion":1,"inputsHash":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","reason":"Đã đối chiếu"}
```

Approve 200 trả trích đoạn metadata đóng băng:

```json
{"state":"APPROVED","approvedHash":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","document":{"reportId":"33333333-3333-3333-3333-333333333333","draftVersionId":"44444444-4444-4444-4444-444444444444","version":2,"inputsHash":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","algorithmVersion":"actual-use-v2-monthly","roundingVersion":"monthly-sum-away-from-zero-v1","approvedByUserId":"admin-user-id","approvedAt":"2026-12-05T08:30:00Z","reason":"Đã đối chiếu","payload":{"completenessStatus":"COMPLETE"}}}
```

Recompute request (validAt ≤ knownAt ≤ giờ server) và trích đoạn response 201:

```json
{"expectedVersion":2,"approvedHash":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","validAt":"2026-11-19T12:00:00+07:00","knownAt":"2026-12-05T09:00:00+07:00","reason":"Đối chiếu sau hiệu chỉnh"}
```

```json
{"view":"RECOMPUTED","hash":"dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd","document":{"artifactId":"55555555-5555-5555-5555-555555555555","approvedHash":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","comparison":{"nutrientDeltas":[{"nutrient":"kcal","approved":1000,"recomputed":1100,"delta":100}],"inputDifferences":[{"inputId":"66666666-6666-6666-6666-666666666666","kind":"NUTRIENT_VERSION","approvedValue":"v1","recomputedValue":"v2","reason":"Hiệu chỉnh"}]}}}
```

Số và diff ở ví dụ là minh họa, không phải test assertion. `GET /api/reports/{id}?view=recomputed&artifactId=…` trả `sourceHash` của artifact và `approvedHash` của bản gốc; `comparison` nằm trong response này. `referenceStatus` hiện là `UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE`, không được diễn giải là đạt chuẩn nhóm tuổi.

Cấp report scope cho Inspector:

```json
{"userId":"77777777-7777-7777-7777-777777777777","classId":"11111111-1111-1111-1111-111111111111","fromDate":"2026-11-01","throughDate":"2026-11-30"}
```

201 trả `id`, `userId`, `monthlyReportId`, `classId`, `fromDate`, `throughDate`. Inspector không dùng role ADMIN.

## Thứ tự gọi FE và lưu identifier

1. Login và gửi Bearer JWT. Để mở lại sau phiên khác, gọi `GET /api/admin/reports` với filter/paging rồi GET detail bằng `items[].id`. Chọn `classIds`, `mealTypes`, `periodStart/End` khi tạo mới (validator cho tối đa 31 ngày, chênh lệch ngày ≤30).
2. Preview nếu cần, rồi create draft. FE giữ `id`, `version`, `inputsHash`, `payloadHash`, `clientRequestId`; retry create bằng cùng key/cùng scope. Sau phiên khác, list + detail trả version/hash hiện hành.
3. Hiển thị `completenessStatus`, `issues`, `sourceStatus`, `nutritionStatus`, missing quantity/reason và total null. Sau sửa source/serving/nutrient, `POST .../revisions` với version/hash đã đọc. 409 → GET lại trước khi thử tiếp.
4. Review bằng reject hoặc approve với `expectedVersion`, `inputsHash`, `reason`. 422 giữ draft và báo code; 409 reload, không tự duyệt bằng hash cũ.
5. Sau approve 200, giữ `approvedHash`; GET admin `?view=as-approved` để đọc metadata và frozen payload. GET scoped để cho Inspector xem bản che contact.
6. Sau correction, POST recomputation với `expectedVersion`, `approvedHash`, `validAt`, `knownAt`, `reason`; theo `Location` 201 hoặc dùng `document.artifactId` để đọc `comparison`. Gắn nhãn **As-Approved** và **Recomputed** riêng.
7. Tải `/csv` hoặc `/pdf` mặc định cho As-Approved; thêm `view=recomputed&artifactId=…` cho artifact. Inspector cần grant tài khoản còn hạn và các report scopes trước khi đọc; revoke ngắt quyền. Grant tài khoản đi qua API ADMIN hiện có `POST /api/admin/users` hoặc `PUT /api/admin/users/{id}` với DTO `AccountInput.inspectorAccessUntil`; thao tác này là account administration riêng, không phải report scope.

## Gaps, phụ thuộc và kiểm thử

- **FE blocker đã khép trên nhánh:** `GET /api/admin/reports` trả summary phân trang và filter để mở lại bằng ID qua phiên đăng nhập khác. Không có unresolved policy hoặc migration cần cho route này. Bản vá trên nhánh ép kiểu tường minh `CAST(... AS text)` cho các tham số lọc tùy chọn (`periodStart`, `periodEnd`, `classId`) trên PostgreSQL để khắc phục lỗi lịch sử `42P18` ở commit `3ab8b66` khi bỏ trống filter. Đã kiểm tra SQLite HTTP, 2 ca PostgreSQL private (đủ filter, bỏ từng filter, không filter, kết quả rỗng và phân trang) và HTTP smoke trên Golden DB restore. FE phải tích hợp theo HEAD mới nhất của nhánh `be3/fe-integration-readiness`, không dùng PR #19 thuần hay `3ab8b66` trước bản vá.
- **Fix recomputation & hardening đã tích hợp từ `main` (`6777902`):** `POST /api/admin/reports/{id}/recomputations` trả `Location: /api/reports/{id}?view=recomputed&artifactId=…` (GET thật); toàn bộ hardening của PR #19 (`fda2187`) và PR #20 (`6777902`) gồm JWT `"sub"` fail-closed `401`, concurrency `40001`/`40P01` → `409`, lọc `ConstraintName` cho `23505`, header `no-store`/`nosniff` (đã áp dụng cho cả `GET /api/admin/reports`), Option D `SchoolTime` UTC+7 và CSV/PDF provenance đều đã được giữ nguyên.
- **POLICY_DECISION:** v1.4 buộc flag thiếu nguồn, không ấn định 422 khi approve. Approved contract v1 và `main` đang dùng 422 `REPORT_SOURCE_INCOMPLETE`; reviewer cần chốt với A/B trong plan. Inspector scoped read và nguồn age-group reference do trường duyệt vẫn chờ quyết định.
- **NON_BLOCKING cho call order, release/audit gap:** reject event reason/actor có trong DB nhưng chưa có API đọc history; không có compare endpoint riêng; unapproved export đang 404 trong code dù plan ghi 409. PR #21 (`784392f`) ghi mismatch này; không đổi 404/409 khi reviewer chưa chốt.
- **Release risk:** PR #19 và PR #20 đã merge vào `main` (`6777902`, 31 EF migrations); PR #21 là D/E evidence, PR #22 (`34d879a`) chỉ thêm test WF-06. 30 BM04 vẫn `NOT_RUN`; CI, PG, migration/restore, staging, performance trên dữ liệu ba năm học và reviewer sign-off cần evidence riêng. Không tuyên bố BM04 PASS hay release ready.

OpenAPI paths cần kiểm: `/api/report-drafts/preview`, **`/api/admin/reports`**, `/api/admin/reports/drafts`, `/api/admin/reports/{id}`, `/api/admin/reports/{id}/versions/{version}`, `/api/admin/reports/{id}/reject`, `/api/admin/reports/{id}/revisions`, `/api/admin/reports/{id}/approve`, `/api/admin/reports/{id}/recomputations`, `/api/admin/reports/{id}/inspector-scopes`, `/api/admin/reports/{id}/inspector-scopes/{scopeId}`, `/api/reports/{id}`, `/api/reports/{id}/trace`, `/api/reports/{id}/csv`, `/api/reports/{id}/pdf`. `GET /api/admin/reports` khai báo 200 `MonthlyReportPage` và 400 trong Swagger; `GET /api/admin/reports/{id}` được `MonthlyReportOpenApiFilter` mô tả response 200 `oneOf` draft/approved. Các endpoint cũ chủ yếu khai báo success schema; xem bảng trên để xử lý lỗi.

```powershell
dotnet test be/tests/MealTrace.Api.Tests/MealTrace.Api.Tests.csproj --filter 'FullyQualifiedName~ApiContractTests' --verbosity minimal
dotnet test be/tests/MealTrace.Api.Tests/MealTrace.Api.Tests.csproj --filter 'FullyQualifiedName~MonthlyReportDiscoveryTests' --verbosity minimal
# Chỉ dùng PostgreSQL test DB biệt lập do nhóm cấp. Discovery test tạo và xóa schema riêng.
$env:MEALTRACE_TEST_CONNECTION = '<isolated PostgreSQL connection string>'
dotnet test be/tests/MealTrace.Api.Tests/MealTrace.Api.Tests.csproj --filter 'FullyQualifiedName~DiscoveryFiltersAndReopensReportOnPrivatePostgres' --verbosity minimal
# Test recomputation cũ cần DB private đã áp đủ 30 migrations cùng MEALTRACE_TEST_DATABASE/USER.
dotnet test be/tests/MealTrace.Api.Tests/MealTrace.Api.Tests.csproj --filter 'FullyQualifiedName~MonthlySlice3_RecomputeFrozenExportsAndInspectorScope' --verbosity minimal
```

Lượt kiểm thử sau bản vá PostgreSQL trên nhánh `be3/fe-integration-readiness`: 10/10 ca trong `MonthlyReportDiscoveryTests` + `ApiContractTests` **PASS** (0 failed, 0 skipped), bao gồm `DiscoveryRequiresAdminAndValidatesQuery` (SQLite), `DiscoveryFiltersPaginatesStablyAndReopensSavedReport` (SQLite), `DiscoveryFiltersAndReopensReportOnPrivatePostgres` (PostgreSQL private), `DiscoveryHandlesOmittedOptionalFiltersEmptyResultsAndPagingOnPrivatePostgres` (PostgreSQL private), và `SwaggerDescribesEverySuccessfulApiResponse`. HTTP smoke trên bản restore `golden-final.dump` cũng **PASS** cho `GET /api/admin/reports` (không filter, bỏ từng filter, phân trang, rỗng), RBAC `401`/`403`, Approve và `POST .../recomputations` + `GET` theo header `Location` (`+100 kcal`). PostgreSQL instance private đã dừng và xóa sau kiểm thử; không dùng DB shared/production. Ca xUnit `MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` chưa chạy lại ở HEAD này (**SKIP/UNVERIFIED** ở mức xUnit).
