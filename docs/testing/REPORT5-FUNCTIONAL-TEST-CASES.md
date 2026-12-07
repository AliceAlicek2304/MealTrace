# MealTrace — Report 5: Detailed Functional Test Case Catalog (30 Formal BM04 Cases)

- **Project:** MealTrace (`FA26SE270`) — `AliceAlicek2304/MealTrace`
- **Verified Baseline SHA:** `da2d3b3eb5d3045eeabfe99c67b63b9615bb1d11` (`origin/main`)
- **Formal Commitment:** Exactly **30 formal BM04 test cases** (`W01-01`..`W06-06`): **24 CI**, **4 Manual**, **2 Physical Android Device**.
- **Separate Staging Demos:** The 12 live staging demonstration scripts (`DS-01a/b`..`DS-06a/b`) are tracked separately in `docs/acceptance/REVIEW3-ACCEPTANCE-RUNBOOK.md` §10 and `be/scripts/bm04-evidence/mapping.json` (`demos[]`) and are **NOT** counted in this 30-case catalog.
- **Formal Execution Status:** **All 30 cases are `NOT_RUN`** until executed on the frozen Release Candidate (RC) SHA with verified artifacts. Execution-specific fields (`Actual Result`, `Execution Date`, `Tester`, `Defect ID`) are intentionally left blank.

---

## Inventory Summary by Workflow

| Workflow | Owner | Case IDs | Count | Split (`CI` / `Manual` / `Device`) |
| --- | --- | --- | :---: | --- |
| **WF-01** | Đạt | `W01-01` .. `W01-05` | 5 | 4 CI, 1 Manual |
| **WF-02** | Hùng | `W02-01` .. `W02-05` | 5 | 4 CI, 1 Manual |
| **WF-03** | Nam | `W03-01` .. `W03-04` | 4 | 3 CI, 1 Manual (Isolated Harness) |
| **WF-04** | Nam | `W04-01` .. `W04-04` | 4 | 4 CI |
| **WF-05** | Cường | `W05-01` .. `W05-06` | 6 | 4 CI, 2 Device |
| **WF-06** | Bảo | `W06-01` .. `W06-06` | 6 | 5 CI, 1 Manual |
| **Total** | — | **`W01-01` .. `W06-06`** | **30** | **24 CI, 4 Manual, 2 Device** |

---

## WF-01 — Enrollment and Parent Linkage (`W01-01` .. `W01-05`)

### W01-01 — Parent OTP Registration Least-Privilege Enforcement & Invalid/Expired OTP Rejection
- **Workflow & Owner:** `WF-01` | Owner: **Đạt**
- **Related FR/NFR & Commitment:** `FR-18`, `FR-22`, `NFR-03` | `M1` | `mandatoryMainPath: true` | `evidenceSource: ci`
- **Test Objective:** Verify that public parent OTP registration creates an account with role `Parent` only (ignoring/rejecting client-supplied staff role or child-link fields) and grants zero child access prior to school approval, while invalid, wrong-phone, or expired OTP codes return `400 Bad Request` without creating a user.
- **Test Category:** Positive, Negative, Security (Privilege Escalation), Boundary (OTP Expiry)
- **Preconditions:**
  - Clean disposable test database (CI backend) and mobile unit test runner.
  - Rate-limiting policies (`registrationOtp`, `register`) active; synthetic phone numbers not yet registered.
- **Required Accounts & Roles:** Anonymous caller (unauthenticated public signup); newly registered `Parent` account (`Parent PA`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - **Scenario A (Negative — Privilege/Unknown Fields & Invalid/Expired OTP):** Synthetic Phone A1 `+84900000101`, mismatch Phone B `+84900000199`, invalid OTP `"000000"`, expired OTP clock offset (`>= 5 min`), and unmapped/privileged payload fields (`roles: ["ADMIN"]`, `studentIds: ["<Child_CA_Id>"]`, `isActive: true`, `phoneNumberConfirmed: true`) governed by `[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]` on `RegisterParentRequest`.
  - **Scenario B (Positive — Valid OTP Registration):** Separate synthetic Phone A2 `+84900000103`, full name `"Phụ huynh A"`, strong password from test fixture, and a fresh valid OTP obtained strictly via the documented test transport/fixture (`RecordingOtpSender` in CI or documented Staging OTP transport — never an OTP bypass).
- **Detailed Execution Steps:**
  1. **[Scenario A — Privilege/Unmapped Field Rejection]** Call `POST /api/auth/register` with Phone A1 (`+84900000101`) and extra unmapped fields (`roles`, `studentIds`, `isActive`, `phoneNumberConfirmed`) per `RegisterParentRequest`'s `JsonUnmappedMemberHandling.Disallow`.
  2. **[Scenario A — Invalid/Different-Phone/Expired OTP]** Call `POST /api/auth/register/otp` for Phone A1, then attempt `POST /api/auth/register` with: (a) wrong OTP `"000000"`, (b) Phone B (`+84900000199`) reusing Phone A1's OTP, and (c) Phone A1's OTP after advancing the clock past OTP expiry (`>= 5 min`).
  3. **[Scenario B — Valid OTP Registration]** Using separate synthetic Phone A2 (`+84900000103`), call `POST /api/auth/register/otp`, retrieve the fresh OTP from the documented test transport/fixture, and call `POST /api/auth/register` with **valid public fields only** (`fullName`, `phoneNumber`, `password`, `challengeId`, `otpCode`).
  4. **[Scenario B — Role & Least-Privilege Verification]** Authenticate as Phone A2 via `POST /api/auth/login` and call `GET /api/auth/me`.
  5. **[Scenario B — Zero Child Access & Staff Route Denial]** Using Phone A2's Bearer JWT, call `GET /api/parent/students` and `GET /api/admin/users`.
  6. **[Mobile Projection Check]** Run `mobile/test/parent_registration_test.dart` confirming only public registration fields are projected and no local auth session is persisted prior to sign-in.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns **`400 Bad Request`** (deserialization rejects unmapped privilege/link fields via `JsonUnmappedMemberHandling.Disallow`); zero `"Users"` rows are created for Phone A1.
  2. Step 2: Wrong OTP, different-phone OTP, and expired OTP each return **`400 Bad Request`**; zero `"Users"` rows are created for Phone A1 or Phone B.
  3. Step 3 returns **`204 No Content`**; exactly `1` `"Users"` row is created for Phone A2 and the OTP challenge is marked consumed (`Used = true`, `CodeHash` cleared).
  4. Step 4 returns `200 OK` from `/api/auth/login` and `/api/auth/me` with `role == "Parent"` only (zero staff roles, zero `TeacherAssignments`).
  5. Step 5: `GET /api/parent/students` returns `200 OK` with empty array `[]` (zero `"ParentStudents"` links); `GET /api/admin/users` returns `403 Forbidden`.
  6. Step 6 passes in Flutter test: signup payload includes only public fields and stores no session.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/auth/register/otp` → `200 OK`
  - `POST /api/auth/register` → `400 Bad Request` (Scenario A: unmapped privilege/link fields or invalid/different-phone/expired OTP) / `204 No Content` (Scenario B: valid public fields + fresh valid OTP)
  - `POST /api/auth/login` → `200 OK`
  - `GET /api/auth/me` → `200 OK`
  - `GET /api/parent/students` → `200 OK` (`[]`)
  - `GET /api/admin/users` → `403 Forbidden`
- **Database / State Transitions to Verify:**
  - Failed OTP attempts produce `0` new rows in `"Users"` and `"ParentStudentLinks"`.
  - Valid signup creates exactly `1` `"Users"` row with `Role = 'Parent'` and `0` rows in `"ParentStudentLinks"`; OTP record is marked consumed and cannot be replayed.
- **Required Evidence:** `backend.trx`, `mobile-results.json` (`ci-results-v1`), provenance JSONs (`backend-run.json`, `mobile-run.json`) bound to RC SHA.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ParentSignupTests.PublicSignupRejectsPrivilegeOrLinkFields` (`backend`)
  - `MealTrace.Api.Tests.ParentSignupOtpTests.ExpiredOrDifferentPhoneCannotUseTheCode` (`backend`)
  - `mobile/test/parent_registration_test.dart :: Signup projects only public fields and stores no session` (`mobile`)
- **Test Environment:** CI (Backend xUnit + Mobile Flutter test)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState` is currently `"unresolved"` pending owner (Đạt) confirmation (`TKT-06`).
  - Mobile Flutter CI job is not yet wired in `.github/workflows/backend-ci.yml` (`TKT-05`).
  - Staging OTP delivery transport must be explicitly documented during `DS-01a` (never mislabel stub as live carrier SMS).

---

### W01-02 — Parent–Child Linkage Lifecycle (Pending, Approved, Rejected, Cancelled, Revoked)
- **Workflow & Owner:** `WF-01` | Owner: **Đạt**
- **Related FR/NFR & Commitment:** `FR-02`, `FR-10`, `NFR-02`, `NFR-03` | `M1` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that a pending parent–child link grants no child data access until approved by an authorized school reviewer (`Teacher TA` for Class A or `Admin A`), after which the linked parent reads child data (`200`), and that reject, cancel, and revoke transitions preserve audit/link history while revoking child access.
- **Test Category:** Lifecycle, Positive, Negative, Security (Authorization & Optimistic Revision)
- **Preconditions:**
  - PostgreSQL 18 with schema initialized; `S1` seed loaded (`Class A` with `Child CA` unlinked, `Class B` with `Teacher TB`).
- **Required Accounts & Roles:** `Parent PA` (`Parent`), `Teacher TA` (`Teacher`, assigned Class A), `Teacher TB` (`Teacher`, assigned Class B), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `Child CA` enrolled in `Class A` (`2026-2027`).
  - Link request payload: `classId = Class A`, student match details for `Child CA`, relationship note.
  - Review payloads: `approved: true/false`, captured `revision`, Vietnamese verification/rejection/revocation reason.
- **Detailed Execution Steps:**
  1. As `Parent PA`, call `POST /api/parent/link-requests` for `Child CA` in `Class A`.
  2. While request is `Pending`, call `GET /api/parent/students` and `GET /api/parent/students/{childCAId}/menus` as `Parent PA`.
  3. Attempt to review Class A's link request as unassigned `Teacher TB` via `POST /api/student-link-requests/{requestId}/review`.
  4. As assigned `Teacher TA` (or `Admin A`), list pending requests via `GET /api/student-link-requests?classId={classAId}` and approve with matching `revision` via `POST /api/student-link-requests/{requestId}/review`.
  5. As `Parent PA`, call `GET /api/parent/students` to verify `Child CA` is now accessible.
  6. Test negative/terminal transitions on separate/subsequent requests:
     - `Parent PA` cancels a pending request via `POST /api/parent/link-requests/{id}/cancel`.
     - `Teacher TA` rejects a pending request via `POST /api/student-link-requests/{id}/review` (`approved: false`, reason required).
     - `Admin A`/`Teacher TA` revokes an approved link via `POST /api/student-link-requests/{id}/revoke` with reason.
  7. After revoke/reject/cancel, re-query `GET /api/parent/students` as `Parent PA` and query link history via `GET /api/student-link-requests` / `GET /api/parent/link-requests`.
  8. Run mobile link review test (`parent_link_test.dart`) verifying boolean decision + captured revision payload.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `204 No Content`; request recorded with `Status = Pending`.
  2. Step 2: `GET /api/parent/students` excludes `Child CA`; child-scoped endpoints deny access (`403`/`404`).
  3. Step 3 returns `403 Forbidden` (out-of-scope teacher cannot approve Class A).
  4. Step 4 returns `204 No Content`; link transitions to `Approved` with reviewer actor and timestamp.
  5. Step 5 returns `200 OK` containing `Child CA`.
  6. Step 6: Cancel, reject, and revoke each return `204 No Content` and retain historical rows/reasons (never hard-deleted).
  7. Step 7: `Parent PA` loses access to `Child CA`; history endpoints still return the prior rejected/cancelled/revoked records.
  8. Step 8: Mobile client sends exact boolean decision and captured `revision` to the targeted request ID.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/parent/link-requests` → `204 No Content`
  - `GET /api/parent/link-requests` → `200 OK`
  - `POST /api/parent/link-requests/{id}/cancel` → `204 No Content`
  - `GET /api/student-link-requests` → `200 OK`
  - `POST /api/student-link-requests/{id}/review` → `204 No Content` (authorized) / `403 Forbidden` (wrong class) / `409 Conflict` (stale revision)
  - `POST /api/student-link-requests/{id}/revoke` → `204 No Content`
  - `GET /api/parent/students` → `200 OK`
- **Database / State Transitions to Verify:**
  - `"ParentLinkRequests"`: `Pending -> Approved` (or `Rejected` / `Cancelled`); `ReviewedByUserId`, `ReviewedAt`, and `Reason` populated; row never deleted.
  - `"ParentStudentLinks"`: created on approval; on revoke, `RevokedAt`/`RevokedByUserId`/`RevokeReason` populated while row remains in DB for history.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `mobile-results.json` (`ci-results-v1`), provenance JSONs.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ParentLinkTests.PostgreSqlApprovalRequiresSchoolReviewBeforeChildAccess` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.ParentLinkTests.DecisionsPreserveOwnershipAndEligibility` (`backend`, `backing: "sqlite"`)
  - `mobile/test/parent_link_test.dart :: Review sends a boolean decision and the captured revision to the correct request` (`mobile`)
- **Test Environment:** CI (Backend PostgreSQL 18 + Mobile Flutter test)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Đạt) confirmation (`TKT-06`) and Mobile CI wiring (`TKT-05`).

---

### W01-03 — Teacher Class-Scoped Authorization Boundary (Roster, Student Import & Meal Writes)
- **Workflow & Owner:** `WF-01` | Owner: **Đạt**
- **Related FR/NFR & Commitment:** `FR-01`, `FR-07`, `FR-22`, `NFR-03` | `M1` | `mandatoryMainPath: false` | `evidenceSource: ci`
- **Test Objective:** Verify that a Teacher assigned exclusively to Class A receives `200 OK` for owned Class A roster reads and operations, but receives `403 Forbidden` when attempting to read Class B students or import/modify Class B records, with zero out-of-scope database writes.
- **Test Category:** Security (RBAC & Record-Level Scope), Positive, Negative
- **Preconditions:**
  - `S1` seed loaded: `Teacher TA` assigned to `Class A` only; `Teacher TB` assigned to `Class B` only; distinct students enrolled in Class A and Class B.
- **Required Accounts & Roles:** `Teacher TA` (`Teacher`, Class A), `Admin A` (`Admin`, for verification).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `Class A` (`classAId`) with `Child CA`; `Class B` (`classBId`) with `Child CB`.
  - Valid synthetic student create payload & XLSX import targeting `classBId`.
- **Detailed Execution Steps:**
  1. Authenticate as `Teacher TA` and call `GET /api/classes/{classAId}/students`.
  2. Call `GET /api/classes/{classBId}/students` as `Teacher TA`.
  3. Call `POST /api/students` with `classId = classBId` as `Teacher TA`.
  4. Call `POST /api/admin/students/import/preview` and `/confirm` targeting `classBId` as `Teacher TA`.
  5. Call meal-day decisions/exceptions endpoints (`GET /api/meal-days/{dayId}/decisions?classId={classBId}`, `POST /api/meal-days/{dayId}/exceptions` for `Child CB`) as `Teacher TA`.
  6. Query Class B student count and exception rows as `Admin A` to verify zero out-of-scope writes occurred.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `200 OK` listing only Class A students.
  2. Step 2 returns `403 Forbidden`.
  3. Step 3 returns `403 Forbidden`.
  4. Step 4 returns `403 Forbidden` (Teacher cannot access `/api/admin/students/import/*` or Class B scope).
  5. Step 5 returns `403 Forbidden`.
  6. Step 6 confirms Class B student roster and meal exceptions are completely unchanged (0 out-of-scope DB writes).
- **Actual API Routes & HTTP Status Codes:**
  - `GET /api/classes/{classAId}/students` → `200 OK`
  - `GET /api/classes/{classBId}/students` → `403 Forbidden`
  - `POST /api/students` (Class B) → `403 Forbidden`
  - `POST /api/admin/students/import/preview` & `/confirm` (Teacher) → `403 Forbidden`
  - `GET /api/meal-days/{id}/decisions` & `POST /api/meal-days/{id}/exceptions` (Class B) → `403 Forbidden`
- **Database / State Transitions to Verify:**
  - Zero rows inserted/modified in `"Students"`, `"Enrollments"`, or `"MealExceptions"` for `Class B`.
- **Required Evidence:** `backend.trx` + `backend-run.json` bound to RC SHA.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.PhaseOneHttpScopeTests.ClassesPortionsDecisionsAndExceptionWritesEnforceHttpRolesAndScope` (`backend`)
  - *(Supporting existing test for import authorization: `MealTrace.Api.Tests.StudentImportTests.InvalidOrUnauthorizedImportsNeverWrite`, currently mapped under `W01-04`)*
- **Test Environment:** CI (Backend xUnit)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` — per `BM04-ACCEPTANCE-READINESS-AND-POLICY-DECISIONS.md` §3, owner (Đạt) must explicitly confirm that class-scoped import `403` denial is covered (e.g., by also mapping `StudentImportTests.InvalidOrUnauthorizedImportsNeverWrite` or verifying coverage) before marking `"confirmed"`.

---

### W01-04 — XLSX Student Import Validation, Atomicity (No Partial Writes) & Replay Protection
- **Workflow & Owner:** `WF-01` | Owner: **Đạt**
- **Related FR/NFR & Commitment:** `FR-01`, `NFR-02` | `M1` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that uploading an XLSX file containing invalid or duplicate student rows reports row-level errors in preview and blocks confirmation with zero partial DB writes, while a valid XLSX import atomically creates students, enrollments, and import history and prevents duplicate replay.
- **Test Category:** Positive, Negative, Boundary (Atomicity & Idempotency/Replay)
- **Preconditions:**
  - PostgreSQL 18 initialized; `AcademicYear 2026-2027` and `Class A` exist.
  - Frontend Vitest runner available for `StudentImportForm.test.tsx`.
- **Required Accounts & Roles:** `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - **Invalid XLSX fixture:** 1 valid row + 1 invalid row (missing student name or invalid DOB) + 1 duplicate student code row.
  - **Valid XLSX fixture:** 2 distinct synthetic students (`STD-SYN-001`, `STD-SYN-002`) targeting `Class A`, valid enrollment `StartDate`.
- **Detailed Execution Steps:**
  1. As `Admin A`, upload the Invalid XLSX fixture to `POST /api/admin/students/import/preview`.
  2. Attempt to confirm the invalid preview via `POST /api/admin/students/import/confirm`.
  3. Query `GET /api/classes/{classAId}/students` and DB `"Students"`/`"Enrollments"` to verify even the valid row from the invalid file was NOT written.
  4. Upload the Valid XLSX fixture to `POST /api/admin/students/import/preview`.
  5. Confirm the valid preview via `POST /api/admin/students/import/confirm`.
  6. Attempt to replay the exact same confirm token/request a second time via `POST /api/admin/students/import/confirm`.
  7. Query `GET /api/admin/students/import/history` and `GET /api/admin/students/import/history/{batchId}`.
  8. Run frontend test `StudentImportForm.test.tsx` verifying UI renders row errors and disables/blocks confirmation.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `200 OK` with per-row error details (`canConfirm: false` / non-empty `errors`).
  2. Step 2 returns `400`/`409`/`422` (blocked confirmation).
  3. Step 3 confirms `0` students and `0` enrollments were inserted from the invalid file (strict all-or-nothing atomicity).
  4. Step 4 returns `200 OK` with zero row errors and a valid preview/confirmation payload.
  5. Step 5 returns `200`/`201` creating exactly 2 students and 2 active `Class A` enrollments plus 1 import history record.
  6. Step 6 rejects replay (`409 Conflict` / `400 Bad Request`) with zero duplicate students or enrollments.
  7. Step 7 returns `200 OK` with recorded batch metadata, actor (`Admin A`), timestamp, and imported row count.
  8. Step 8 passes: FE displays row-level errors and blocks confirmation without partial import.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/admin/students/import/preview` → `200 OK`
  - `POST /api/admin/students/import/confirm` → `200`/`201` (valid once) / `400` or `409` (invalid or replay)
  - `GET /api/admin/students/import/history` & `GET /api/admin/students/import/history/{id}` → `200 OK`
  - `GET /api/classes/{classId}/students` → `200 OK`
- **Database / State Transitions to Verify:**
  - Invalid batch: `0` rows added to `"Students"`, `"Enrollments"`.
  - Valid batch: `+2` `"Students"`, `+2` `"Enrollments"` (`EndDate IS NULL`, `ClassId = Class A`), `+1` import batch history row; replay adds `0` rows.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `frontend-results.json` (`ci-results-v1`), provenance JSONs.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.StudentImportTests.InvalidOrUnauthorizedImportsNeverWrite` (`backend`, `backing: "sqlite"`)
  - `MealTrace.Api.Tests.StudentImportTests.PostgreSqlImportsOnlyChildrenWithEnrollmentAndCannotReplay` (`backend`, `backing: "postgres"`)
  - `fe/src/features/workflow/StudentImportForm.test.tsx :: shows row errors and blocks confirmation without partially importing` (`frontend`)
- **Test Environment:** CI (Backend PostgreSQL 18 + Frontend Vitest)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Đạt) confirmation (`TKT-06`) and Frontend CI wiring (`TKT-05`).

---

### W01-05 — Staging Web Vietnamese Responsive UX for Parent-Link Review & Class Roster
- **Workflow & Owner:** `WF-01` | Owner: **Đạt**
- **Related FR/NFR & Commitment:** `FR-01`, `FR-02`, `FR-18`, `NFR-05`, `NFR-03` | `M1` | `mandatoryMainPath: false` | `evidenceSource: manual`
- **Test Objective:** Verify that the Staging React web application renders natural Vietnamese UI cleanly across 4 responsive viewports (`320px`, `390px`, `768px`, `1440px`) for class roster and parent-link review workflows without horizontal clipping, state loss on reload, console/5xx errors, or cross-class student leakage.
- **Test Category:** Usability, Responsive Layout, Functional E2E, Security (UI Scope Isolation)
- **Preconditions:**
  - Staging FE and API deployed from exact frozen RC SHA; `S1` seed loaded (`Class A` with `Child CA` and pending `Parent PA` link request; `Class B` with `Child CB`).
  - Chrome DevTools Device Toolbar open with Console & Network recording active.
- **Required Accounts & Roles:** `Teacher TA` (`Teacher`, Class A).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `S1` seed (`Lớp Mầm A`, `Child CA`, pending link from `Parent PA`); Vietnamese verification reason `"Đã đối chiếu hồ sơ nhập học"`.
  - Target viewports: `320×568`, `390×844`, `768×1024`, `1440×900`.
- **Detailed Execution Steps:**
  1. **[320×568 — Sign-in, Roster & Single Parent-Link Review]** Open Staging Web URL in Chrome DevTools at `320×568`, sign in as `Teacher TA`, and run `document.documentElement.scrollWidth <= window.innerWidth` in Console; verify Vietnamese navigation labels, buttons, and status badges.
  2. Navigate to Class Roster (`Lớp Mầm A`), search `Child CA`, test filter/pagination, and verify zero `Class B` children appear.
  3. Navigate to Parent-Link Review, open the **one** pending request for `Parent PA → Child CA`, enter Vietnamese verification reason `"Đã đối chiếu hồ sơ nhập học"`, submit the decision **once** (`204 No Content`), reload the page (`F5`), confirm the reviewed status persists without reverting, and save screenshot `w01-05-320.png`.
  4. **[390×844 — Responsive & Persisted State Check]** Resize DevTools viewport to `390×844` (do **not** re-submit the already-reviewed link request). Verify `scrollWidth <= innerWidth`, Vietnamese labels, Class A roster isolation (`Child CB` absent), and the persisted reviewed status of `Parent PA → Child CA`; save screenshot `w01-05-390.png`.
  5. **[768×1024 — Tablet Responsive Check]** Resize viewport to `768×1024`; verify `scrollWidth <= innerWidth`, Class A roster filter/pagination, and persisted reviewed link status; save screenshot `w01-05-768.png`.
  6. **[1440×900 — Desktop Responsive Check & Console/Network Audit]** Resize viewport to `1440×900`; verify layout, Class A roster, and persisted reviewed link status; save screenshot `w01-05-1440.png` and inspect DevTools Console/Network across all 4 viewports for zero uncaught JS exceptions and zero unintended `5xx` responses.
- **Expected Results (Aligned to Steps):**
  1. Sign-in succeeds (`200 OK`) and lands on Vietnamese Teacher workspace with `scrollWidth <= innerWidth` (`true`) and zero clipped controls or broken diacritics.
  2. Only Class A students (`Lớp Mầm A`) render; `Child CB` is never displayed or returned.
  3. The single pending link review submits cleanly (`204 No Content` once), persists across `F5` reload, and displays the updated Vietnamese status badge without losing state.
  4. `390×844` renders cleanly (`scrollWidth <= innerWidth`) with persisted reviewed state and zero Class B leakage (no duplicate review submission).
  5. `768×1024` renders cleanly (`scrollWidth <= innerWidth`) with persisted reviewed state and zero Class B leakage.
  6. `1440×900` renders cleanly; zero uncaught JS exceptions and zero `5xx` HTTP responses across all 4 viewports; all 4 screenshots and HAR/console notes captured with RC SHA and UTC+7 timestamps.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/auth/login` → `200 OK`
  - `GET /api/classes/{classAId}/students` → `200 OK`
  - `GET /api/student-link-requests` → `200 OK`
  - `POST /api/student-link-requests/{id}/review` → `204 No Content`
- **Database / State Transitions to Verify:**
  - Reviewed link request remains `Approved`/`Rejected` in `"ParentLinkRequests"` after browser reload.
- **Required Evidence:** `observations.json` (`kind: "manual"`, `environment: "staging"`), 4 screenshots (`w01-05-320.png`, `w01-05-390.png`, `w01-05-768.png`, `w01-05-1440.png`), HAR/console log (`w01-05-notes.txt`) with SHA-256 digests.
- **Existing Automated Test Method Identities:**
  - *(Supporting unit lead only — does not replace manual Staging check)* `fe/src/features/workflow/ParentLinksPage.test.tsx :: school reviews a pending request with revision and verification reason` (`frontend`)
- **Test Environment:** Web / Staging (`staging`)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - Requires deployed RC-SHA Staging FE + API; manual observation required for formal BM04 acceptance.

---

## WF-02 — Menu, Nutrition & Source Catalogue (`W02-01` .. `W02-05`)

### W02-01 — Menu Version Lifecycle (Draft, Submit, Reject with Reason, Resubmit v2, Approve/Publish & History Retention)
- **Workflow & Owner:** `WF-02` | Owner: **Hùng**
- **Related FR/NFR & Commitment:** `FR-05`, `FR-13`, `FR-23`, `NFR-02`, `NFR-03` | `M3` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify end-to-end menu versioning lifecycle on PostgreSQL: Kitchen drafts and submits v1, Kitchen is denied Admin review/publish (`403`), Admin rejection requires a reason (`400` without reason), rejected v1 cannot be published (`409`), Kitchen creates/submits v2 (`priorVersionId` linked), Admin approves and publishes v2 (`200`) with frozen nutrition snapshot, and creating a post-publish v3 draft preserves published v2 and full history.
- **Test Category:** Lifecycle, State Transition, Authorization, Negative, Concurrency
- **Preconditions:**
  - PostgreSQL 18 initialized; active non-cancelled `MealDay`, valid Ingredient with complete nutrients, and valid Recipe v1 exist.
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `S3` seed: `Egg` (`100 kcal / 10g P / 5g F / 2g C per 100g`), `Fried Egg v1`, active `MealDay`.
  - Rejection reason: `"Thiếu món canh rau xanh"`.
- **Detailed Execution Steps:**
  1. As `Kitchen K`, create Menu v1 draft via `POST /api/kitchen/menus`.
  2. As `Kitchen K`, attempt to call `POST /api/admin/menus/{menuId}/review` and `POST /api/admin/menus/{menuId}/publish`.
  3. As `Kitchen K`, submit v1 via `POST /api/kitchen/menus/{menuId}/submit` (`expectedVersion: 1`).
  4. As `Admin A`, attempt to reject v1 via `POST /api/admin/menus/{menuId}/review` with empty/blank reason; then reject with valid reason.
  5. As `Admin A`, attempt to publish rejected v1 via `POST /api/admin/menus/{menuId}/publish`.
  6. As `Kitchen K`, create revision v2 via `POST /api/kitchen/menus/{menuId}/versions` (`expectedVersion: 1`), attempt stale submit with `expectedVersion: 1`, then submit v2 (`expectedVersion: 2`).
  7. As `Admin A`, approve v2 via `POST /api/admin/menus/{menuId}/review` (`approved: true`) and publish v2 via `POST /api/admin/menus/{menuId}/publish`.
  8. As `Kitchen K`, create post-publish draft v3 via `POST /api/kitchen/menus/{menuId}/versions` (`expectedVersion: 2`), then inspect `GET /api/kitchen/menus/{menuId}/history` and `GET /api/kitchen/menus/{menuId}/nutrition?mode=pinned`.
  9. Run FE test `operations.test.tsx` verifying rejection reason requirement and Admin-only publish routing.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `201 Created` (`version: 1`, `status: Draft`).
  2. Step 2 returns `403 Forbidden` (Kitchen cannot review or publish).
  3. Step 3 returns `200 OK` (`status: Submitted`).
  4. Step 4: Blank reason returns `400 Bad Request`; valid reason returns `200 OK` (`status: Rejected`, reason stored).
  5. Step 5 returns `409 Conflict` (`MENU_STATE_INVALID`).
  6. Step 6: v2 returns `201 Created` (`priorVersionId` points to v1); stale submit returns `409 Conflict` (`MENU_VERSION_CONFLICT`); v2 submit returns `200 OK`.
  7. Step 7: Approve returns `200 OK`; publish returns `200 OK` (`publishedVersion: 2`, frozen nutrition snapshot persisted).
  8. Step 8: v3 returns `201 Created` (`status: Draft`); `publishedVersion` remains `2`; pinned nutrition snapshot is unchanged; history returns all 3 versions (`v1 Rejected`, `v2 Published`, `v3 Draft`).
  9. Step 9 passes in Vitest.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/menus` → `201 Created`
  - `POST /api/kitchen/menus/{id}/versions` → `201 Created`
  - `POST /api/kitchen/menus/{id}/submit` → `200 OK` / `409 MENU_VERSION_CONFLICT`
  - `POST /api/admin/menus/{id}/review` → `200 OK` / `400` (missing reason) / `403` (Kitchen)
  - `POST /api/admin/menus/{id}/publish` → `200 OK` / `409 MENU_STATE_INVALID` / `403` (Kitchen)
  - `GET /api/kitchen/menus/{id}/history` & `GET /api/kitchen/menus/{id}/nutrition` → `200 OK`
- **Database / State Transitions to Verify:**
  - `"MenuVersions"` contains 3 immutable rows (`v1`, `v2`, `v3`) with linked `PriorVersionId`; `"Menus"."PublishedVersionNumber" = 2`; frozen nutrition snapshot preserved for v2.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `frontend-results.json` (`ci-results-v1`), provenance JSONs.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.KitchenMenuAndEstimatePostgresTests.MenuLifecycleDraftSubmitRejectResubmitPublishPreservesHistoryOnPostgreSql` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.KitchenBe1Tests.MenuVersionsFollowDraftSubmitReviewPublishAndKeepRejectedHistory` (`backend`, `backing: "fake"`)
  - `fe/src/features/kitchen/operations.test.tsx :: requires a rejection reason and publishes only an approved version through admin routes` (`frontend`)
- **Test Environment:** CI (Backend PostgreSQL 18 + Frontend Vitest)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Hùng) confirmation (`TKT-06`) and Frontend CI wiring (`TKT-05`).
  - Note: `KitchenMenuAndEstimatePostgresTests` uses `AuthTestFactory(postgres: true)` (`GenerateCreateScript()`), while 31-migration upgrade parity is verified separately by `test-postgres-migrations.ps1`.

---

### W02-02 — Nutrition Calculation Accuracy (g/ml/Gross/Edible) & Fail-Closed 422 on Missing Density/Macros
- **Workflow & Owner:** `WF-02` | Owner: **Hùng**
- **Related FR/NFR & Commitment:** `FR-11`, `FR-12`, `NFR-01` | `M3` | `mandatoryMainPath: true` | `evidenceSource: ci`
- **Test Objective:** Verify that recipe and menu nutrition calculations produce exact rounded kcal, protein, fat, and carbohydrate figures across independent `g`, `ml` (with confirmed density), `gross` (applying `edibleRatio`), and `edible` (not double-applying `edibleRatio`) fixtures, and fail closed with `422 Unprocessable Entity` without publishing when density or required macro data is missing.
- **Test Category:** Calculation, Boundary, Negative (Fail-Closed Validation)
- **Preconditions:**
  - Backend unit/integration test environment initialized with documented rounding rules.
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Solid `g` ingredient (gross weight with `ediblePercent < 100`, e.g., `80%`) vs edible-basis weight (`ediblePercent` NOT applied twice).
  - Liquid `ml` ingredient (`Cooking Oil`): (a) with confirmed density `0.92 g/ml` (`100 ml -> 92 g`), (b) with missing/unconfirmed density (`null`).
  - Legacy ingredient with missing required macronutrient (`protein/fat/carb` null).
- **Detailed Execution Steps:**
  1. Create ingredients with complete kcal/protein/fat/carb per 100g, documented `ediblePercent`, and confirmed `densityGPerMl` for `ml` lines.
  2. Create recipes using (a) `g` gross weight, (b) `g` edible weight, and (c) `ml` with confirmed density; query `GET /api/kitchen/recipes/{id}/versions/{v}/nutrition` and `GET /api/kitchen/menus/{id}/nutrition`.
  3. Compare returned rounded per-serving kcal, protein, fat, and carbohydrate totals against independently hand-calculated expected values.
  4. Create a recipe using an `ml` ingredient **without** a confirmed density (`densityGPerMl = null`), attach to an approved menu, and call `POST /api/admin/menus/{id}/publish`.
  5. Create a recipe using an ingredient with a missing macro field, attach to an approved menu, and call `POST /api/admin/menus/{id}/publish`.
- **Expected Results (Aligned to Steps):**
  1. Ingredients and versions persist with explicit conversion factors and nutrient basis.
  2. `edibleRatio` is applied **only** to `gross` weights (never to `edible` weights); `ml` lines convert via `ml * densityGPerMl` and are **never** silently treated as `1 ml = 1 g`.
  3. Rounded per-serving kcal and all macros match independent fixture expectations within documented rounding rules.
  4. Step 4 returns `422 Unprocessable Entity` (`UNIT_CONVERSION_MISSING` / `LEGACY_CONVERSION_UNVERIFIED`); menu is **not** published.
  5. Step 5 returns `422 Unprocessable Entity` (`NUTRIENT_DATA_INCOMPLETE`); menu is **not** published.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/ingredients` & `POST /api/kitchen/recipes` → `201 Created`
  - `GET /api/kitchen/recipes/{id}/versions/{v}/nutrition` → `200 OK`
  - `POST /api/admin/menus/{id}/publish` → `200 OK` (complete) / `422 Unprocessable Entity` (`NUTRIENT_DATA_INCOMPLETE`, `UNIT_CONVERSION_MISSING`, `LEGACY_CONVERSION_UNVERIFIED`)
- **Database / State Transitions to Verify:**
  - On `422` publish failure, `"Menus"."PublishedVersionNumber"` remains unchanged (`NULL` or prior published version) and zero new frozen nutrition snapshot is written.
- **Required Evidence:** `backend.trx` + `backend-run.json` bound to RC SHA.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.KitchenNutritionV13Tests.NutritionPerServingCoversKcalAndAllMacros` (`backend`)
  - `MealTrace.Api.Tests.KitchenNutritionV13Tests.MlLinesNeedAConfirmedDensityAndAreNeverTreatedAsGrams` (`backend`)
  - `MealTrace.Api.Tests.KitchenNutritionV13Tests.EdibleRatioIsAppliedOnlyToGrossWeights` (`backend`)
- **Test Environment:** CI (Backend xUnit)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Hùng) confirmation (`TKT-06`).

---

### W02-03 — Multi-Supplier Physical Source Entries, Optimistic Correction Concurrency & Nutrient SourceRef Isolation
- **Workflow & Owner:** `WF-02` | Owner: **Hùng**
- **Related FR/NFR & Commitment:** `FR-11`, `FR-23`, `NFR-01`, `NFR-02` | `M3` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that a single ingredient (`Egg`) can have multiple distinct physical suppliers and dated receipts (`SourceEntry A`, `SourceEntry B`), that source corrections create immutable v2 versions preserving v1 history, that concurrent/stale corrections from the same prior version allow exactly 1 winner and return `409 Conflict` for the loser, and that correcting physical sources never mutates the ingredient's nutrient `SourceRef`.
- **Test Category:** Functional, Concurrency, Audit / Immutability, Negative
- **Preconditions:**
  - PostgreSQL 18 initialized; `Ingredient Egg` created with explicit nutrient `SourceRef` (e.g., `"VDD-2017"` / `"SYNTHETIC TEST ONLY"`).
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `Supplier A` → `SourceEntry A` (`Egg`, date `D-1`, `2000g`, ref `DN-A18`).
  - `Supplier B` → `SourceEntry B` (`Egg`, date `D`, `3000g`, ref `DN-B19`).
  - Two concurrent correction payloads targeting `SourceEntry A` `priorVersionId = v1` with distinct reasons/references.
- **Detailed Execution Steps:**
  1. As `Kitchen K`, create `Supplier A` and `Supplier B` via `POST /api/kitchen/suppliers`.
  2. Create `SourceEntry A` (`Supplier A`, `DN-A18`) and `SourceEntry B` (`Supplier B`, `DN-B19`) for `Egg` via `POST /api/kitchen/ingredient-source-entries`.
  3. Submit two simultaneous correction requests for `SourceEntry A` via `POST /api/kitchen/ingredient-source-entries/{entryAId}/versions`, both citing `priorVersionId = v1`.
  4. Submit an additional stale correction referencing `v1` after `v2` has already committed.
  5. Fetch source history via `GET /api/kitchen/ingredient-source-entries/{entryAId}/history` and ingredient details via `GET /api/kitchen/ingredients`.
- **Expected Results (Aligned to Steps):**
  1. Both suppliers created (`201 Created`) with distinct IDs.
  2. Both source entries created (`201 Created`) with distinct IDs for the same ingredient `Egg`.
  3. Exactly **1** concurrent correction succeeds (`201 Created`, creating `v2`) and the other fails with **`409 Conflict`**; zero duplicate `v2` rows.
  4. Stale correction returns **`409 Conflict`** leaving source and menu history intact.
  5. History returns both `v1` (immutable) and `v2` (linked to `v1` with actor, timestamp, reason); `Egg`'s nutrient `SourceRef` is completely unchanged.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/suppliers` → `201 Created`
  - `POST /api/kitchen/ingredient-source-entries` → `201 Created`
  - `POST /api/kitchen/ingredient-source-entries/{id}/versions` → `201 Created` (winner) / `409 Conflict` (concurrent loser or stale `priorVersionId`)
  - `GET /api/kitchen/ingredient-source-entries/{id}/history` → `200 OK`
- **Database / State Transitions to Verify:**
  - `"IngredientSourceEntries"` has 2 distinct rows for `Egg`; `"IngredientSourceEntryVersions"` for `SourceEntry A` has exactly 2 rows (`v1`, `v2`), no duplicate `PriorVersionId`; `"IngredientVersions"."SourceRef"` unchanged.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.KitchenSourceHttpTests.SimultaneousSourceCorrectionsFromTheSamePriorVersionCommitOnlyOne` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.KitchenSourceHttpTests.AStaleSourceCorrectionConflictsAndLeavesSourceAndMenuHistoryIntactOnPostgreSql` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.KitchenBe1Tests.OneIngredientCanHaveTwoSourcesAndCorrectionsKeepHistory` (`backend`, `backing: "fake"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Hùng) confirmation (`TKT-06`).

---

### W02-04 — Planning Ingredient Estimate from Latest Settled Portions, Stale Token 409 & CSV Formula Sanitization
- **Workflow & Owner:** `WF-02` | Owner: **Hùng**
- **Related FR/NFR & Commitment:** `FR-16`, `FR-14`, `FR-24`, `NFR-01`, `NFR-02` | `M3` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that ingredient planning estimates require a published menu (`422` if unpublished), consume latest settled class portion counts (`100g × 30 = 3000g`), reject stale settlement snapshot tokens (`409 STALE_SETTLEMENT`), export formula-sanitized CSV, and keep historical estimates immutable after subsequent portion amendments (`20 -> 25` yields new estimate `3500g` while prior `3000g` estimate remains unchanged).
- **Test Category:** Calculation, Concurrency (Stale Token), Security (CSV Injection), Immutability, Negative
- **Preconditions:**
  - PostgreSQL 18 initialized; settled `MealDay` with `Class A = 20`, `Class B = 10` (`latest total = 30`) and current `snapshotToken`.
  - Recipe with `100g/portion` of ingredient (including formula-injection name fixture `=SUM(1+1)` and quoted `"Pork, \"lean\""`).
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Unpublished draft menu (negative check) vs published menu (`100g/portion`).
  - Settled counts v1: `Class A = 20`, `Class B = 10` (`total = 30`).
  - Amended settled counts v2: `Class A = 25`, `Class B = 10` (`total = 35`).
- **Detailed Execution Steps:**
  1. As `Kitchen K`, call `POST /api/kitchen/ingredient-estimates` referencing an **unpublished** draft menu.
  2. Publish the menu as `Admin A`, then call `POST /api/kitchen/ingredient-estimates` with an invalid/stale `snapshotToken`.
  3. Call `POST /api/kitchen/ingredient-estimates` with the valid latest `snapshotToken` (`total = 30`).
  4. Export CSV via `GET /api/kitchen/ingredient-estimates/{estimateId}/export?format=csv` and test unsupported format `?format=xlsx`.
  5. Advance Class A settlement to `Version = 2` (`20 -> 25`, new total `35`, new `snapshotToken`).
  6. Call `POST /api/kitchen/ingredient-estimates` with the **old** `snapshotToken`, then with the **new** `snapshotToken`.
  7. Re-read the original estimate via `GET /api/kitchen/ingredient-estimates/{estimateId}`.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `422 Unprocessable Entity` (`MENU_NOT_PUBLISHED`).
  2. Step 2 returns `409 Conflict` (`STALE_SETTLEMENT`).
  3. Step 3 returns `201 Created` with total `3000g` (`100g × 30`), `isPlanningEstimate: true`, and 64-char SHA-256 `payloadHash`.
  4. Step 4: CSV returns `200 OK` (`text/csv`) with `=SUM(1+1)` neutralized to `'=SUM(1+1)` and `"Pork, ""lean"""` properly quoted; `?format=xlsx` returns `400 Bad Request` (`UNSUPPORTED_FORMAT`).
  5. Step 5 updates latest settlement version and rotates `snapshotToken`.
  6. Step 6: Old token returns `409 STALE_SETTLEMENT`; new token returns `201 Created` with `3500g` (`100g × 35`) proving consumption of latest settled counts (not original planned portions).
  7. Step 7 returns `200 OK` with original `3000g` and original `payloadHash` completely unchanged.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/ingredient-estimates` → `201 Created` / `422 MENU_NOT_PUBLISHED` / `409 STALE_SETTLEMENT`
  - `GET /api/kitchen/ingredient-estimates/{id}` → `200 OK`
  - `GET /api/kitchen/ingredient-estimates/{id}/export?format=csv` → `200 OK` / `400 UNSUPPORTED_FORMAT`
- **Database / State Transitions to Verify:**
  - Two distinct immutable rows in `"IngredientEstimates"` (`3000g` and `3500g`) with distinct `PayloadHash` and `SnapshotToken`; first row never mutated.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.KitchenMenuAndEstimatePostgresTests.IngredientEstimateUsesLatestPortionsRejectsUnpublishedAndStaleTokensAndSanitizesCsvOnPostgreSql` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.KitchenBe1Tests.EstimateUsesLatestClassCountsRejectsStaleTokensAndNeverChangesAfterwards` (`backend`, `backing: "fake"`)
  - `MealTrace.Api.Tests.KitchenBe1Tests.EstimateRequiresPublishedMenusAndConfirmedConversions` (`backend`, `backing: "fake"`)
  - `MealTrace.Api.Tests.KitchenBe1Tests.CsvExportNeutralisesFormulasAndQuotesSpecialCharacters` (`backend`, `backing: "fake"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Hùng) confirmation (`TKT-06`).
  - Boundary note (`P2-2`): In `KitchenMenuAndEstimatePostgresTests`, settlement v2 is seeded directly; the full amendment HTTP workflow is covered by WF-04 (`W04-01`, `W04-02`).

---

### W02-05 — School-Approved Age-Group Nutrition Reference Comparison, Hand-Calculation & Frozen R1 vs Superseding R2
- **Workflow & Owner:** `WF-02` | Owner: **Hùng**
- **Related FR/NFR & Commitment:** `FR-12`, `FR-24`, `NFR-01` | `M3` | `mandatoryMainPath: true` | `evidenceSource: manual`
- **Test Objective:** Verify against real school-approved preschool age-group nutrition reference ranges that menu publication records the exact reference group, basis, and official source, matches independent manual hand-calculation, fails closed (`reference_missing` / `reference_basis_mismatch`, never `0`) for unknown age groups, and preserves the As-Published `R1` comparison after a superseding reference `R2` is recorded.
- **Test Category:** Calculation (Hand-Calculation Cross-Check), Immutability, Policy / Data Verification, Negative
- **Preconditions:**
  - **BLOCKING PREREQUISITE:** Real school-approved preschool age-group nutrition reference table (age group, nutrient, min/max, basis, official source) provided by PO/school — **never** substitute `"SYNTHETIC TEST ONLY"` placeholder values.
  - Staging API & Web deployed from frozen RC SHA.
- **Required Accounts & Roles:** `Admin A` (`Admin`), `Kitchen K` (`KitchenStaff`), School/PO Reviewer.
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - School-approved age-group reference `R1` (e.g., `3-5 tuổi`, per-meal lunch basis, official MOH/VDD citation).
  - Superseding reference `R2` (updated min/max range with later effective timestamp).
  - Unknown age group identifier (e.g., `"99-100 tuổi"`).
- **Detailed Execution Steps:**
  1. As `Admin A`, seed school-approved reference `R1` via `POST /api/admin/nutrition-references` and verify via `GET /api/kitchen/nutrition-references`.
  2. Publish a menu (`v1`) referencing `R1` via `POST /api/admin/menus/{menuId}/publish`.
  3. Query `GET /api/kitchen/menus/{menuId}/nutrition?mode=pinned&ageGroup=<approvedGroup>` and perform an independent manual hand-calculation of kcal/macros vs `R1` min/max/basis.
  4. Query `GET /api/kitchen/menus/{menuId}/nutrition?mode=pinned&ageGroup=99-100` (unknown age group).
  5. As `Admin A`, record a superseding reference version `R2` via `POST /api/admin/nutrition-references` with updated range values.
  6. Re-query `GET /api/kitchen/menus/{menuId}/nutrition?mode=pinned&ageGroup=<approvedGroup>` (As-Published) and `GET /api/kitchen/menus/{menuId}/nutrition?mode=recompute&ageGroup=<approvedGroup>` (Recomputed).
- **Expected Results (Aligned to Steps):**
  1. `R1` persists (`201 Created`) and is returned by `GET /api/kitchen/nutrition-references` with exact group, basis, and official source.
  2. Menu publishes (`200 OK`) pinning `R1`'s comparison snapshot.
  3. Pinned response matches manual hand-calculation exactly, including `min`, `max`, `basis`, `source`, and comparison status (`within`/`below`/`above`).
  4. Unknown age group returns explicit `reference_missing` status — **never** coerces missing range to `0`.
  5. `R2` persists (`201 Created`) without overwriting `R1`.
  6. `mode=pinned` still displays **As-Published `R1`** figures/ranges unchanged; `mode=recompute` reflects `R2` separately without mutating the stored snapshot.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/admin/nutrition-references` → `201 Created`
  - `GET /api/kitchen/nutrition-references` → `200 OK`
  - `POST /api/admin/menus/{id}/publish` → `200 OK`
  - `GET /api/kitchen/menus/{id}/nutrition?mode=pinned|recompute&ageGroup=...` → `200 OK`
- **Database / State Transitions to Verify:**
  - `"NutritionReferences"` retains both `R1` and `R2`; published menu snapshot still references `R1` ID/values.
- **Required Evidence:** `observations.json` (`kind: "manual"`, `environment: "staging"`), signed hand-calculation sheet (`w02-05-handcalc.pdf`), API JSON responses, school/PO reference approval note.
- **Existing Automated Test Method Identities:**
  - *(Supporting unit lead only — does not replace school-approved manual verification)* `MealTrace.Api.Tests.KitchenNutritionV13Tests.AgeGroupComparisonUsesRecordedRangesWithTheirSource` (`backend`)
- **Test Environment:** Web / Staging (`staging`) with school-approved reference dataset
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - **`BLOCKED_BY_REVIEW_OR_POLICY`:** Missing school-approved preschool reference table from PO/school; also requires reviewer confirmation that monthly report scope remains `UNAVAILABLE_NO_AGE_GROUP_IN_MONTHLY_SCOPE` in v1.4 (`MonthlyReportRepository.cs:200`).

---

## WF-03 — Meal Non-Participation & Automatic Settlement (`W03-01` .. `W03-04`)

### W03-01 — Meal-Specific Cutoff Boundaries (21:00 D-1 Breakfast, 07:00 D Lunch/Snack UTC+7) & Unknown Meal Type 400
- **Workflow & Owner:** `WF-03` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-03`, `FR-08`, `FR-19`, `NFR-02`, `NFR-06` | `M2` | `mandatoryMainPath: true` | `evidenceSource: ci`
- **Test Objective:** Verify that server-side `SchoolTime` (UTC+7) enforces exact meal-specific cutoffs (`21:00 D-1` for Breakfast, `07:00 D` for Lunch and Afternoon Snack), accepting changes strictly before cutoff, denying changes at the exact cutoff timestamp (`== cutoff`) so prior decisions cannot be rewritten, supporting exactly the 3 defined meal types, and rejecting unknown meal types with `400 Bad Request`.
- **Test Category:** Boundary (Time & Enum), Positive, Negative, Timezone (`UTC+7`)
- **Preconditions:**
  - Backend unit/integration test runner with controllable `TimeProvider` set in `SchoolTime` (UTC+7).
  - Active `MealDays` on serving date `D` for `Breakfast`, `Lunch`, and `Snack`; `Parent PA` linked to `Child CA`.
- **Required Accounts & Roles:** `Parent PA` (`Parent`), `Admin A` (`Admin`, for meal-day creation validation).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Serving date `D`:
    - `Breakfast`: cutoff `D-1 21:00:00+07:00`.
    - `Lunch`: cutoff `D 07:00:00+07:00`.
    - `Snack`: cutoff `D 07:00:00+07:00`.
  - Test timestamps: `20:59:59+07:00` (before Breakfast cutoff), `21:00:00+07:00` (exact Breakfast cutoff), `06:59:59+07:00` (before Lunch/Snack cutoff), `07:00:00+07:00` (exact Lunch/Snack cutoff).
  - Invalid meal type string: `"Dinner"` / `"UnknownMeal"`.
- **Detailed Execution Steps:**
  1. Compute/verify cutoff timestamps for `Breakfast`, `Lunch`, and `Snack` on date `D` in `SchoolTime` (UTC+7).
  2. At `D-1 20:59:59+07:00`, submit a Parent absence for `Child CA` (`Breakfast`) via `POST /api/parent/absences`.
  3. Advance clock to exact cutoff `D-1 21:00:00+07:00` and attempt to modify/cancel or submit a new change affecting `Breakfast` via `POST /api/parent/absences` / `POST /api/parent/absences/{id}/replace` / `POST /api/parent/absences/{id}/cancel`.
  4. Repeat Steps 2–3 for `Lunch` and `Snack` at `D 06:59:59+07:00` (accepted) and exact `D 07:00:00+07:00` (denied/locked).
  5. Submit a request with an unknown `mealType` (`"Dinner"`) to `POST /api/meal-days` (Admin) and/or `POST /api/parent/absences` (Parent).
- **Expected Results (Aligned to Steps):**
  1. Cutoff timestamps equal exactly `D-1 21:00:00+07:00` (`Breakfast`) and `D 07:00:00+07:00` (`Lunch`, `Snack`).
  2. Before-cutoff submission returns `201 Created` and applies to `Breakfast`.
  3. At exact `21:00:00+07:00`, the locked before-cutoff decision is NOT rewritten (rejected or excluded from automatic locked-session updates).
  4. Same exact boundary enforced at `06:59:59+07:00` (applied) vs `07:00:00+07:00` (locked) for both `Lunch` and `Snack`.
  5. Unknown `mealType` returns `400 Bad Request`; only the 3 committed meal types are accepted.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/meal-days` → `201 Created` (valid 3 types) / `400 Bad Request` (unknown `mealType`)
  - `POST /api/parent/absences` → `201 Created` / `400 Bad Request` (unknown `mealType`)
  - `POST /api/parent/absences/{id}/replace` → `200 OK` (future only) / locked sessions unaffected
  - `POST /api/parent/absences/{id}/cancel` → `204 No Content` (future only) / locked sessions unaffected
- **Database / State Transitions to Verify:**
  - `"MealDays"."CutoffAt"` matches UTC+7 `21:00 D-1` / `07:00 D`; prior before-cutoff absence decision remains intact after exact-cutoff attempt.
- **Required Evidence:** `backend.trx` + `backend-run.json` bound to RC SHA.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.SchoolTimeTests.MealSpecificCutoffCalculatesCorrectTimestampsForBreakfastAndDaytimeMeals` (`backend`)
  - `MealTrace.Api.Tests.SchoolTimeTests.ParentChangeAtExactCutoffCannotRewriteDecisionBeforeCutoff` (`backend`)
- **Test Environment:** CI (Backend xUnit)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` — per `BM04-ACCEPTANCE-READINESS-AND-POLICY-DECISIONS.md` §3, owner (Nam) must confirm that the unknown `mealType -> 400` assertion is mapped alongside `SchoolTimeTests` before confirming `W03-01`.

---

### W03-02 — Delayed/Restarted/Multi-Instance PostgreSQL Automatic Settlement Worker & Cutoff-As-Of Integrity
- **Workflow & Owner:** `WF-03` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-03`, `FR-04`, `FR-19`, `NFR-02` | `M2` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that when `MealSettlementWorker` runs delayed, restarts, or executes concurrently across multiple instances on PostgreSQL 18 alongside late absences or post-cutoff student transfers, it produces exactly **1** original `Version = 1` settlement snapshot per class/meal using strictly decisions and enrollments recorded before cutoff.
- **Test Category:** Concurrency, Idempotency, Recovery, Data Integrity
- **Preconditions:**
  - PostgreSQL 18 initialized; unsettled active `MealDay` on date `D`, enrolled `Class A` students, `Parent PA` linked to `Child CA`.
- **Required Accounts & Roles:** Background `MealSettlementWorker` (`system` actor), `Parent PA` (`Parent`), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Before-cutoff absence for `Child CA` (`RecordedAt < CutoffAt`).
  - Post-cutoff absence for `Child CB` (`RecordedAt >= CutoffAt`) and/or post-cutoff Class A → Class B transfer (`RecordedAt = CutoffAt + 15m`).
  - Simultaneous settlement worker invocations + concurrent absence writes on PostgreSQL.
- **Detailed Execution Steps:**
  1. Record a valid Parent absence before cutoff (`CutoffAt - 10m`).
  2. Advance clock past cutoff (`CutoffAt + 15m`) while worker has not yet settled; record a late absence (and/or post-cutoff transfer).
  3. Trigger delayed `MealSettlementWorker` execution; then trigger concurrent/restarted worker passes against the same `MealDay` on PostgreSQL 18.
  4. Query `GET /api/meal-days/{dayId}/portions` and PostgreSQL `"PortionSettlements"` / `"MealDays"`.
- **Expected Results (Aligned to Steps):**
  1. Before-cutoff absence persists with `RecordedAt < CutoffAt`.
  2. Late absence/transfer is recorded with timestamp `>= CutoffAt` and does not retroactively alter historical cutoff eligibility.
  3. Delayed and concurrent worker runs converge cleanly with **zero** unhandled unique-constraint crashes and **zero** duplicate `Version = 1` settlement rows.
  4. Exactly **1** `Version = 1` row per class exists (`SettledBy = 'system'`); before-cutoff absence is subtracted; post-cutoff absence and post-cutoff transfer are excluded from `Version = 1`.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/parent/absences` → `201 Created`
  - `GET /api/meal-days/{id}/portions` → `200 OK`
  - *(Worker runs internally via `MealSettlementWorker` — zero manual `POST /api/meal-days/{id}/settle` required)*
- **Database / State Transitions to Verify:**
  - `"MealDays"."SettledAt"` transitions `NULL -> non-NULL`; `"PortionSettlements"` has `COUNT(*) = 1` per `(MealDayId, ClassId)` with `Version = 1` and `SettledBy = 'system'`.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.MealSettlementWorkerTests.Worker_DelayedRecovery_AppliesAbsencesBeforeCutoff_AndIgnoresAbsencesAfterCutoff` (`backend`, `backing: "sqlite"`)
  - `MealTrace.Api.Tests.PostgresConcurrencyTests.SimultaneousAbsencesAndSettlementsDoNotDuplicateRows` (`backend`, `backing: "postgres"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Nam) confirmation (`TKT-06`), including confirming multi-instance PG coverage (`P3-B03-BM04-EVIDENCE-MATRIX.md`).

---

### W03-03 — Teacher Cross-Class 403, Parent Date-Range Edit/Cancel Preserving Locked Sessions & Cancelled Meal Skip
- **Workflow & Owner:** `WF-03` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-07`, `FR-08`, `FR-19`, `FR-22`, `NFR-02`, `NFR-03` | `M2` | `mandatoryMainPath: false` | `evidenceSource: ci`
- **Test Objective:** Verify that an unauthorized Teacher receives `403 Forbidden` on another class's meal decisions/exceptions, that Parent date-range absence replacement/cancellation preserves already-locked sessions while updating only future open sessions, and that a cancelled `MealDay` (`IsCancelled = true`) is never settled by the worker.
- **Test Category:** Authorization, Lifecycle, Negative, Boundary
- **Preconditions:**
  - `Class A` (`Teacher TA`) and `Class B` (`Teacher TB`); `Parent PA` linked to `Child CA`.
  - Multi-day meal schedule spanning: (a) a past/locked `MealDay` (past cutoff), (b) a future open `MealDay` (before cutoff), and (c) a cancelled `MealDay` (`IsCancelled = true`, past its nominal cutoff).
- **Required Accounts & Roles:** `Teacher TA` (`Teacher`, Class A), `Parent PA` (`Parent`), `MealSettlementWorker` (`system`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Date range `[D_locked, D_future]` absence submitted by `Parent PA` for `Child CA`.
  - Cancelled `MealDay` (`IsCancelled = true`) on `D_cancelled`.
- **Detailed Execution Steps:**
  1. As `Teacher TA`, attempt to read `GET /api/meal-days/{dayId}/decisions?classId={classBId}` and record an exception for `Child CB` via `POST /api/meal-days/{dayId}/exceptions`.
  2. As `Parent PA`, submit a date-range absence covering `[D_locked, D_future]` before `D_locked` cutoff.
  3. Advance clock past `D_locked` cutoff (and settle `D_locked`), while `D_future` remains before cutoff.
  4. As `Parent PA`, call `POST /api/parent/absences/{id}/replace` or `POST /api/parent/absences/{id}/cancel`.
  5. Run `MealSettlementWorker` past `D_cancelled`'s nominal cutoff time.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `403 Forbidden` with zero writes to Class B.
  2. Step 2 returns `201 Created`.
  3. Step 3 locks `D_locked` snapshot reflecting the original absence.
  4. Step 4 updates/cancels **only** `D_future` (open session); `D_locked` settled snapshot and decision history remain unchanged.
  5. Step 5 skips `D_cancelled`: `SettledAt` remains `NULL` and `0` rows are created in `"PortionSettlements"`.
- **Actual API Routes & HTTP Status Codes:**
  - `GET /api/meal-days/{id}/decisions` & `POST /api/meal-days/{id}/exceptions` (wrong class) → `403 Forbidden`
  - `POST /api/parent/absences` → `201 Created`
  - `POST /api/parent/absences/{id}/replace` → `200 OK`
  - `POST /api/parent/absences/{id}/cancel` → `204 No Content`
- **Database / State Transitions to Verify:**
  - Cancelled `MealDay`: `"MealDays"."SettledAt" IS NULL`, `COUNT("PortionSettlements") = 0`.
  - Locked `MealDay`: `Version = 1` count and decision record unchanged after parent range replace/cancel.
- **Required Evidence:** `backend.trx` + `backend-run.json` bound to RC SHA.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.MealSettlementWorkerTests.Worker_SkipsCancelledMealDay` (`backend`)
- **Test Environment:** CI (Backend xUnit)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` — per `BM04-ACCEPTANCE-READINESS-AND-POLICY-DECISIONS.md` §3, `mapping.json` currently maps only `Worker_SkipsCancelledMealDay`; owner (Nam) must confirm/add tests covering Teacher wrong-class `403` and Parent range update/cancel preserving locked snapshots before marking `"confirmed"`.

---

### W03-04 — Isolated Clock-Controlled Worker Shutdown & Automatic Recovery (Breakfast/Lunch/Snack + Cancelled Skip)
- **Workflow & Owner:** `WF-03` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-03`, `FR-04`, `NFR-02` | `M2` | `mandatoryMainPath: false` | `evidenceSource: manual`
- **Test Objective:** Verify in an isolated, controllable-clock PostgreSQL 18 harness (running exact RC SHA) that stopping/restarting `MealSettlementWorker` across `21:00 D-1` (Breakfast), `07:00 D` (Lunch/Snack), a post-cutoff `07:15` student transfer, and `21:00 D` (cancelled `D+1` Breakfast) automatically creates exactly 1 `Version = 1` settlement per class/meal (`SettledBy = 'system'`) with accurate before-cutoff counts, zero manual `/settle` calls, zero duplicates on second restart, and zero settlements for the cancelled meal day.
- **Test Category:** Recovery, Idempotency, Clock-Controlled System Test
- **Preconditions:**
  - **BLOCKING PREREQUISITE (`BLOCKED_BY_TEST_INFRASTRUCTURE`):** Isolated disposable PostgreSQL 18 database (31 migrations applied) + RC-SHA host with injected controllable `TimeProvider` and explicit `MealSettlementWorker` start/stop control.
  - **Strict Separation:** Staging uses `TimeProvider.System` and has no clock override. Do **NOT** alter Staging OS clock, shared DBs, or reuse `W03-04` evidence to mark `DS-03a`/`DS-03b` `PASSED`.
- **Required Accounts & Roles:** `Parent PA` (`Parent`), `Teacher TA` (`Teacher`, Class A), `Admin A` (`Admin`), `MealSettlementWorker` (`system`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Fixture **`S2-WF03-RECOVERY`** (distinct from `S2-WF04-SETTLED` and `DS-03a/b`):
    - `D = 2026-11-19`: active unsettled `Breakfast` (`CutoffAt = 2026-11-18 21:00+07:00`), `Lunch` (`2026-11-19 07:00+07:00`), `Snack` (`2026-11-19 07:00+07:00`).
    - `D+1 = 2026-11-20`: cancelled `Breakfast` (`IsCancelled = true`, `CutoffAt = 2026-11-19 21:00+07:00`, `SettledAt IS NULL`) — separate date avoids `UNIQUE("Date", "MealType")`.
- **Detailed Execution Steps:**
  1. Run pre-run SQL (`w03-04-pre-db.txt`) confirming all 4 seeded `MealDays` have `SettledAt IS NULL` and `settlement_rows = 0`.
  2. Start isolated harness with injected clock at `2026-11-18 20:30+07:00`; submit `Parent PA` absence for `Child CA` (`Breakfast`) and `Teacher TA` Class A exception before cutoff.
  3. Pause/stop worker per `REVIEW3-ACCEPTANCE-RUNBOOK.md` §7.2:
     - **Approach A (Preferred — worker-only pause):** Pause only `MealSettlementWorker` while API stays up; advance clock to `2026-11-19 07:15+07:00`; submit Class A → Class B transfer via `POST /api/admin/students/{id}/enrollments` (`204`); advance clock to `2026-11-19 07:20+07:00` and restart worker.
     - **Approach B (Fallback — full host stop + deterministic DB transfer fixture):** Stop host, record deterministic `Enrollments` rows with `EndRecordedAt = 07:15+07:00` (Class A) and `RecordedAt = 07:15+07:00` (Class B), capture `w03-04-pre-worker-enrollments.txt`, restart host at `2026-11-19 07:20+07:00` (never claim an HTTP call occurred while stopped).
  4. Do **not** call `POST /api/meal-days/{id}/settle`. Wait 1 polling interval (`<= 35s`) for automatic recovery of `D` (`Breakfast`, `Lunch`, `Snack`).
  5. Advance clock to `2026-11-19 21:05+07:00` (past `D+1` cancelled `Breakfast` cutoff) and wait 1 polling interval (`<= 35s`).
  6. Run post-recovery SQL (`w03-04-post-db.txt`).
  7. Restart the isolated worker a **second time** and re-run post-recovery SQL to verify idempotency.
- **Expected Results (Aligned to Steps):**
  1. All 4 rows start with `SettledAt IS NULL` and `0` settlement rows.
  2. Before-cutoff absence and exception succeed (`201`/`200`).
  3. Transfer is recorded strictly at `07:15+07:00` (`> 07:00+07:00` cutoff).
  4. Worker automatically settles `D` `Breakfast`, `Lunch`, and `Snack` with `SettledBy = 'system'`.
  5. `D+1` cancelled `Breakfast` is evaluated past its cutoff and skipped.
  6. `w03-04-post-db.txt` confirms: `D` meals each have `SettledAt IS NOT NULL` and **1** `Version = 1` row per class reflecting before-cutoff decisions and excluding the `07:15` transfer; `D+1` cancelled `Breakfast` has `SettledAt IS NULL` and `0` rows.
  7. Second restart creates `0` duplicate rows in `"PortionSettlements"`.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/parent/absences` → `201 Created`
  - `POST /api/meal-days/{id}/exceptions` → `200 OK`
  - `POST /api/admin/students/{id}/enrollments` (Approach A) → `204 No Content`
  - `POST /api/meal-days/{id}/settle` → **MUST NOT BE CALLED**
- **Database / State Transitions to Verify:**
  - `3` active `MealDays` (`D`): `SettledAt: NULL -> non-NULL`, `1` `Version = 1` row/class, `SettledBy = 'system'`.
  - `1` cancelled `MealDay` (`D+1`): `SettledAt: NULL`, `0` settlement rows.
- **Required Evidence:** `observations.json` (`id: "W03-04"`, `kind: "manual"`, `environment: "isolated-pg18-harness"`), `w03-04-pre-db.txt`, `w03-04-pre-worker-enrollments.txt` (if Approach B), `w03-04-post-db.txt`, `w03-04-worker.log` with SHA-256 digests.
- **Existing Automated Test Method Identities:** *(None mapped — `tests: []` in `mapping.json`)*
- **Test Environment:** Isolated Harness (`isolated-pg18-harness`, disposable PostgreSQL 18 + controllable `TimeProvider`)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - **`BLOCKED_BY_TEST_INFRASTRUCTURE`:** Controllable-clock isolated harness is not yet provisioned. Never label harness output `"staging"` and never substitute it for Staging demos `DS-03a`/`DS-03b`.

---

## WF-04 — Post-Cutoff Portion Adjustments & Kitchen Acknowledgement (`W04-01` .. `W04-04`)

### W04-01 — Post-Cutoff Amendment Approval Creates New Version & Preserves Original; Rejection Keeps Counts & Blocks Stale Pending
- **Workflow & Owner:** `WF-04` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-04`, `FR-09`, `NFR-02` | `M2` | `mandatoryMainPath: true` | `evidenceSource: ci`
- **Test Objective:** Verify that an Admin approving a Teacher's post-cutoff portion amendment creates a new settlement version (`Version = 2`) while preserving `Version = 1` immutably and updating Kitchen's applied total, whereas rejecting an amendment preserves existing counts and prevents stale pending requests from being approved later.
- **Test Category:** Lifecycle, Immutability, Positive, Negative
- **Preconditions:**
  - Settled `MealDay` with `Class A` `Version = 1` (`Count = 18`) and `Class B` `Version = 1` (`Count = 10`).
- **Required Accounts & Roles:** `Teacher TA` (`Teacher`, Class A), `Admin A` (`Admin`), `Kitchen K` (`KitchenStaff`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Fixture `S2-WF04-SETTLED`: `Class A = 18` (`v1`), `Class B = 10` (`v1`).
  - Justified amendment request `+2` (`18 -> 20`) with Vietnamese reason `"2 trẻ đi học lại sau giờ chốt"`.
  - Second pending amendment request for rejection & stale-approval check.
- **Detailed Execution Steps:**
  1. As `Teacher TA`, submit a post-cutoff amendment (`+2`) for `Class A` via `POST /api/meal-days/{dayId}/amendments`.
  2. As `Admin A`, inspect comparison via `GET /api/meal-days/{dayId}/amendments/{requestId}` and approve via `POST /api/meal-days/{dayId}/amendments/{requestId}/review` (`approved: true`).
  3. As `Kitchen K`, read latest settled total via `GET /api/kitchen/settlements/{dayId}/diff` and `GET /api/meal-days/{dayId}/portions`.
  4. Submit two pending amendment requests (`Req B`, `Req C`) against the same `sourceVersion`; as `Admin A`, reject `Req B` with reason (`approved: false`), then approve another superseding change or attempt to approve stale `Req C`.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `200 OK` (`AmendmentCreatedResponse`, status `Pending`).
  2. Step 2 returns `200 OK` (`AmendmentReviewedResponse`), creating `Class A Version = 2 (Count = 20)` while `Version = 1 (Count = 18)` remains intact.
  3. Step 3 returns `200 OK` with Kitchen reading applied latest total `30` (`20 + 10`).
  4. Step 4: Rejection returns `200 OK`, keeps current portion count unchanged, and any stale pending request targeting a superseded `sourceVersion` cannot be approved (`409 Conflict`).
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/meal-days/{dayId}/amendments` → `200 OK`
  - `GET /api/meal-days/{dayId}/amendments/{requestId}` → `200 OK`
  - `POST /api/meal-days/{dayId}/amendments/{requestId}/review` → `200 OK` (valid) / `409 Conflict` (stale pending)
  - `GET /api/kitchen/settlements/{dayId}/diff` → `200 OK`
- **Database / State Transitions to Verify:**
  - `"PortionSettlements"` retains `Version = 1` (`Count = 18`) unmodified and inserts `Version = 2` (`Count = 20`) linked to the approved amendment; rejected amendment adds `0` settlement rows.
- **Required Evidence:** `backend.trx` + `backend-run.json` bound to RC SHA.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.PortionAmendmentTests.ApprovalCreatesNewVersionPreservesOriginalAndKitchenReadsAppliedTotal` (`backend`)
  - `MealTrace.Api.Tests.PortionAmendmentTests.RejectionKeepsCountAndStalePendingRequestCannotBeApproved` (`backend`)
- **Test Environment:** CI (Backend xUnit)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "confirmed"` in `mapping.json`. Ready for RC SHA CI execution.

---

### W04-02 — Concurrent Amendment Approvals on Same Source Version (PostgreSQL 1 Winner / 1 409 Conflict)
- **Workflow & Owner:** `WF-04` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-04`, `FR-09`, `FR-23`, `NFR-02` | `M2` | `mandatoryMainPath: false` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify under real PostgreSQL 18 concurrency that two simultaneous Admin approval requests targeting different pending amendments against the same `sourceVersion` commit **exactly one** winner (`Version = 2`) and reject the loser with `409 Conflict`, producing zero partial updates or duplicate settlement versions.
- **Test Category:** Concurrency, Data Integrity, Negative
- **Preconditions:**
  - PostgreSQL 18 initialized; settled `MealDay` (`Class A Version = 1`); two distinct pending amendment requests (`Req 1`, `Req 2`) referencing `Version = 1`.
- **Required Accounts & Roles:** `Admin A` (`Admin`), `Admin A2` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `Req 1` (`+1`) and `Req 2` (`+2`), both targeting `Class A Version = 1`.
- **Detailed Execution Steps:**
  1. Issue two concurrent `POST /api/meal-days/{dayId}/amendments/{req1Id}/review` (`Admin A`) and `POST /api/meal-days/{dayId}/amendments/{req2Id}/review` (`Admin A2`) calls with `approved: true` using `Task.WhenAll` against PostgreSQL 18.
  2. Inspect HTTP status codes of both responses.
  3. Query PostgreSQL `"PortionSettlements"` and `"PortionAmendmentRequests"` for the `MealDay` and `Class A`.
- **Expected Results (Aligned to Steps):**
  1. Both requests complete without unhandled `500` server errors.
  2. Exactly **1** response is `200 OK` (winner) and exactly **1** response is `409 Conflict` (loser).
  3. `"PortionSettlements"` contains exactly 2 rows (`Version = 1` and `Version = 2` from the winner only); zero duplicate `Version = 2` rows; loser request is not applied.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/meal-days/{dayId}/amendments/{requestId}/review` → `1 × 200 OK` + `1 × 409 Conflict`
- **Database / State Transitions to Verify:**
  - `COUNT(*)` in `"PortionSettlements"` for `(MealDayId, ClassId, Version = 2)` equals `1`; winner request `Status = Approved`; loser request not `Approved`.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`, enforced by `ci-trx-gate.mjs`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.PortionAmendmentTests.ConcurrentApprovalsOfDifferentRequestsOnSameSourceHaveOneWinner` (`backend`, `backing: "postgres"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "confirmed"` in `mapping.json` and enforced by `ci-trx-gate.mjs`. Ready for RC SHA CI execution.

---

### W04-03 — Kitchen Settlement SnapshotToken Rotation, Stale Ack 409, Idempotent Retry & Admin Ack 403
- **Workflow & Owner:** `WF-04` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-14`, `FR-22`, `NFR-02`, `NFR-03` | `M2` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that an approved portion amendment rotates the settlement `snapshotToken` so Kitchen acknowledgement with the old token returns `409 Conflict`, acknowledgement with the new token returns `201 Created`, retrying the same Kitchen/version acknowledgement returns the same acknowledgement ID (idempotent), prior acknowledgements are retained in history, and `Admin` is forbidden (`403`) from posting Kitchen acknowledgements.
- **Test Category:** Concurrency (Token Rotation), Idempotency, Authorization, Lifecycle
- **Preconditions:**
  - PostgreSQL 18 initialized; settled `MealDay` (`v1`) acknowledged by `Kitchen K` with `token_v1`, followed by an approved amendment creating `v2` (`token_v2 != token_v1`).
  - Mobile Flutter test runner available for `kitchen_settlements_test.dart`.
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`, non-Admin), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `token_v1` captured from `GET /api/kitchen/settlements/{dayId}/diff` before amendment.
  - `token_v2` captured from `GET /api/kitchen/settlements/{dayId}/diff` after amendment.
  - Optional note `"Đã nhận bản cập nhật suất ăn"` (`<= 500` chars).
- **Detailed Execution Steps:**
  1. As `Kitchen K`, fetch `GET /api/kitchen/settlements/{dayId}/diff` (`token_v1`) and acknowledge via `POST /api/kitchen/settlements/{dayId}/acknowledge`.
  2. Approve an amendment creating `Version = 2`.
  3. As `Kitchen K`, attempt to acknowledge using stale `token_v1` via `POST /api/kitchen/settlements/{dayId}/acknowledge`.
  4. As `Kitchen K`, refresh diff via `GET /api/kitchen/settlements/{dayId}/diff` to obtain `token_v2` and post `POST /api/kitchen/settlements/{dayId}/acknowledge` with `token_v2`.
  5. Retry the exact same `POST /api/kitchen/settlements/{dayId}/acknowledge` with `token_v2` as `Kitchen K`.
  6. As `Admin A`, attempt to call `POST /api/kitchen/settlements/{dayId}/acknowledge` with `token_v2`.
  7. Fetch `GET /api/kitchen/settlements/{dayId}/acknowledgements` as `Admin A` and `Kitchen K`.
  8. Run mobile test `kitchen_settlements_test.dart` confirming Admin sees snapshot & history without reception/acknowledge controls.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `201 Created` (`ack_1`).
  2. Step 2 creates `v2` and changes `snapshotToken` (`token_v2 != token_v1`); `IsAcknowledged` resets to `false` for `v2`.
  3. Step 3 returns `409 Conflict` (stale token rejected).
  4. Step 4 returns `201 Created` (`ack_2`, distinct ID from `ack_1`, bound to `token_v2` and `Kitchen K`).
  5. Step 5 returns `201 Created` with the **exact same `ack_2` ID** (zero duplicate acknowledgement rows).
  6. Step 6 returns `403 Forbidden` (`KitchenSettlementEndpoints.cs:29-30` requires `KitchenStaff` and `!Admin`).
  7. Step 7 returns `200 OK` containing both `ack_1` (retained history) and `ack_2` (current version).
  8. Step 8 passes in Flutter test.
- **Actual API Routes & HTTP Status Codes:**
  - `GET /api/kitchen/settlements/{id}/diff` → `200 OK`
  - `POST /api/kitchen/settlements/{id}/acknowledge` → `201 Created` (fresh & idempotent retry) / `409 Conflict` (stale token) / `403 Forbidden` (Admin)
  - `GET /api/kitchen/settlements/{id}/acknowledgements` → `200 OK`
- **Database / State Transitions to Verify:**
  - `"SettlementAcknowledgements"` retains `ack_1` and contains exactly 1 row for `ack_2` after retry.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `mobile-results.json` (`ci-results-v1`), provenance JSONs.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.KitchenSettlementRegressionTests.PostgreSqlNewSettlementVersionMustRequireFreshKitchenAcknowledgement` (`backend`, `backing: "postgres"`)
  - `mobile/test/kitchen_settlements_test.dart :: Admin reads the snapshot and history without reception controls` (`mobile`)
- **Test Environment:** CI (Backend PostgreSQL 18 + Mobile Flutter test)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Nam) confirmation (`TKT-06`) and Mobile CI wiring (`TKT-05`).

---

### W04-04 — Latest-Version Total Aggregation (A18->20, B10 = 30, Never 48) & Missing Legacy Roster Safety
- **Workflow & Owner:** `WF-04` | Owner: **Nam**
- **Related FR/NFR & Commitment:** `FR-04`, `FR-07`, `FR-14`, `NFR-01`, `NFR-02` | `M2` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that Kitchen and Admin portion summaries sum only the **latest** settlement version per class (`A: 18->20, B: 10 => total 30`, never history sum `18 + 20 + 10 = 48`), and that when a historic `v1` settlement lacks a legacy per-student roster snapshot, the diff endpoint sets `hasCompleteRoster: false` and **never** invents synthetic added children.
- **Test Category:** Calculation, Data Integrity, Negative (Legacy Missing Data)
- **Preconditions:**
  - PostgreSQL 18 initialized; `Class A` (`v1 = 18`, `v2 = 20`) and `Class B` (`v1 = 10`); plus a legacy settlement row whose historic student-roster JSON/detail is missing/empty.
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `Class A`: `v1 = 18`, `v2 = 20`. `Class B`: `v1 = 10`.
  - Legacy `MealDay` with `v1` missing historic roster rows and `v2` having current roster rows.
- **Detailed Execution Steps:**
  1. Query `GET /api/kitchen/settlements/search?date={D}`, `GET /api/kitchen/settlements/{dayId}/diff`, and `GET /api/meal-days/{dayId}/portions` for the amended day (`A18->20, B10`).
  2. Verify the reported total portions and per-class breakdown.
  3. Query `GET /api/kitchen/settlements/{legacyDayId}/diff` for the settlement missing historic `v1` roster data.
- **Expected Results (Aligned to Steps):**
  1. All endpoints return `200 OK`.
  2. Latest total equals **`30`** (`Class A = 20`, `Class B = 10`); history sum **`48`** is never returned as current total.
  3. `hasCompleteRoster` is `false` and the diff list does **not** fabricate false "added children" from the missing historic roster.
- **Actual API Routes & HTTP Status Codes:**
  - `GET /api/kitchen/settlements/search` → `200 OK`
  - `GET /api/kitchen/settlements/{id}/diff` → `200 OK`
  - `GET /api/meal-days/{id}/portions` → `200 OK`
- **Database / State Transitions to Verify:**
  - Read-only aggregation queries select `MAX(Version)` per `(MealDayId, ClassId)` without mutating historical rows.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.KitchenSettlementRegressionTests.PostgreSqlMissingHistoricRosterMustNotInventAddedChildren` (`backend`, `backing: "postgres"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` — per `BM04-ACCEPTANCE-READINESS-AND-POLICY-DECISIONS.md` §3, owner (Nam) must confirm that the `A18->20, B10 => total 30 (not 48)` assertion is explicitly mapped alongside `PostgreSqlMissingHistoricRosterMustNotInventAddedChildren` before confirming `W04-04`.

---

## WF-05 — Actual Serving, Offline Photo Capture & Guardian Visibility (`W05-01` .. `W05-06`)

### W05-01 — Actual Serving Split Source Allocations (600g/400g), Dish Substitution with Reason & Immutable v2 Correction
- **Workflow & Owner:** `WF-05` | Owner: **Cường**
- **Related FR/NFR & Commitment:** `FR-15`, `FR-23`, `NFR-01`, `NFR-02` | `M4` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify that Kitchen can record an actual serving (`1000g Egg` split `600g Source A + 400g Source B`) and a dish substitution with explicit reason returning `201 Created` with accurate cook actor, class, and session metadata persisted on PostgreSQL, and that recording a serving correction (`Version = 2`) preserves `Version = 1` immutably.
- **Test Category:** Functional, Lineage, Immutability, Positive
- **Preconditions:**
  - PostgreSQL 18 (including migrated `public` schema in `ReportDraftMigratedPostgresTests`); `Class A`, active `MealDay`, published menu (`Fried Egg v1`), second recipe (`Steamed Egg v1`), and 2 dated `Egg` source entries (`SourceEntry A`, `SourceEntry B`).
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`), `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `S3` seed: `Class A`, `20 portions`, `1000g Egg` allocated `600g` from `SourceEntry A` (`DN-A18`) + `400g` from `SourceEntry B` (`DN-B19`).
  - Dish substitution: `Steamed Egg v1` replacing `Fried Egg v1`, substitution reason `"Đổi sang trứng hấp do dầu ăn thiếu chứng từ"`.
  - Correction v2 payload with explicit `correctionReason` and updated quantity/allocation.
- **Detailed Execution Steps:**
  1. As `Kitchen K`, call `POST /api/kitchen/servings` with `Class A`, `MealDay`, `20 portions`, `1000g Egg` split `600g SourceEntry A` + `400g SourceEntry B`, and substitution reason.
  2. Read back the serving via a fresh HTTP client / scope using `GET /api/kitchen/servings/{servingId}` and `GET /api/kitchen/servings/lookup?mealDayId=...&classId=...`.
  3. As `Kitchen K`, submit a serving correction `v2` via `POST /api/kitchen/servings/{servingId}/versions` with `correctionReason`.
  4. Fetch full version history via `GET /api/kitchen/servings/{servingId}/history`.
- **Expected Results (Aligned to Steps):**
  1. Step 1 returns `201 Created` (`ServingResponse`) with `version == 1`, actor `Kitchen K`, `classId == Class A`, `mealDayId`, and both split allocations (`600g` + `400g`).
  2. Step 2 returns `200 OK` persisting exact `600g` + `400g` split allocations, source entry IDs, and substitution reason across a new DB scope/client.
  3. Step 3 returns `201 Created` with `version == 2`.
  4. Step 4 returns `200 OK` containing **both** immutable `Version = 1` (original values untouched) and `Version = 2` (linked to prior version with actor, timestamp, and reason).
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/servings` → `201 Created` (initial) / `200 OK` (idempotent replay)
  - `GET /api/kitchen/servings/lookup` & `GET /api/kitchen/servings/{id}` → `200 OK`
  - `POST /api/kitchen/servings/{id}/versions` → `201 Created`
  - `GET /api/kitchen/servings/{id}/history` → `200 OK`
- **Database / State Transitions to Verify:**
  - `"Servings"` + `"ServingVersions"` retain `Version = 1` unmodified when `Version = 2` is added; `"ServingIngredientUses"` and `"ServingIngredientSourceAllocations"` store exact `600g` + `400g` split linked to `SourceEntry A` and `SourceEntry B`.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ServingIntegrationTests.SplitAllocations_600And400_PersistAcrossScopeAndNewClient_Postgres` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.ServingIntegrationTests.CorrectionVersion2_PreservesVersion1Immutably_Postgres` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MigratedPublicServing_HttpV1V2AndPreview` (`backend`, `backing: "postgres"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Cường) confirmation (`TKT-06`).

---

### W05-02 — Android Durable Offline Photo Queue Persistence Across Storage Adapter Restart
- **Workflow & Owner:** `WF-05` | Owner: **Cường**
- **Related FR/NFR & Commitment:** `FR-17`, `NFR-04` | `M4` | `mandatoryMainPath: true` | `evidenceSource: ci`
- **Test Objective:** Verify that the Flutter offline serving-photo queue writes both the local image file and metadata (`clientPhotoId`, `capturedAt`, `servingId`, content hash) durably to disk so that re-initializing the storage adapter after a simulated app crash/restart or lost upload response preserves the queued item intact and replays the exact same photo without duplication.
- **Test Category:** Offline Reliability, Persistence, Recovery
- **Preconditions:**
  - Flutter test runner (`flutter test`) with temp local filesystem directory for durable queue storage.
- **Required Accounts & Roles:** Simulated authenticated `Kitchen K` mobile client.
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Synthetic food-only JPEG byte payload, deterministic `clientPhotoId` UUID, explicit `capturedAt` timestamp (`UTC+7`), `servingId`.
  - Simulated network failure dropping the HTTP upload response after transmission.
- **Detailed Execution Steps:**
  1. Enqueue a captured photo file + metadata into the mobile durable queue adapter.
  2. Trigger upload while simulating a dropped/lost HTTP response.
  3. Dispose and re-instantiate the storage adapter against the same local persistence path (simulating app restart).
  4. Read pending queue items and trigger replay sync.
- **Expected Results (Aligned to Steps):**
  1. Image bytes and metadata JSON/DB record persist locally with `clientPhotoId` and `capturedAt`.
  2. Lost response keeps the item in retryable queued state rather than discarding it.
  3. After adapter re-initialization, the exact queued item, local file path, `clientPhotoId`, and original `capturedAt` remain intact.
  4. Replay transmits the exact same `clientPhotoId` and byte payload and marks synced upon `200`/`201` acknowledgement.
- **Actual API Routes & HTTP Status Codes:**
  - Mocked/intercepted `POST /api/kitchen/servings/{id}/photos` → simulated transport drop, then `200 OK` / `201 Created` on replay.
- **Database / State Transitions to Verify:**
  - Local mobile queue store: `Queued -> Uploading -> (drop) -> Queued (persisted across restart) -> Synced`; local image file exists until confirmed synced.
- **Required Evidence:** `mobile-results.json` (`ci-results-v1`), `mobile-run.json` bound to RC SHA.
- **Existing Automated Test Method Identities:**
  - `mobile/test/serving_evidence_test.dart :: a lost upload response survives restart and replays the same photo` (`mobile`)
- **Test Environment:** CI (Mobile Flutter test)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Cường) confirmation (`TKT-06`) and Flutter CI job wiring (`TKT-05`).

---

### W05-03 — Photo Upload Idempotent Replay (3x Retry -> Same ID 200, 1 Object) & Hash Mismatch 409 Conflict
- **Workflow & Owner:** `WF-05` | Owner: **Cường**
- **Related FR/NFR & Commitment:** `FR-17`, `NFR-02`, `NFR-04` | `M4` | `mandatoryMainPath: false` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify on PostgreSQL 18 that when a client retries uploading the same `clientPhotoId` with identical bytes 3 times (including under concurrent races or clock skew), the server returns `201 Created` on first commit and `200 OK` with the **exact same `photoId`** on replays while storing only **1** physical file object, whereas reusing the same `clientPhotoId` with different image bytes (different SHA-256 hash) returns `409 Conflict`.
- **Test Category:** Idempotency, Concurrency, Negative, Data Integrity
- **Preconditions:**
  - PostgreSQL 18 initialized (including migrated `public` schema); isolated private `PhotoStorage:RootPath`; valid `Serving` created by `Kitchen K`.
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Synthetic JPEG A (`bytes_A`, `sha256_A`), synthetic altered JPEG B (`bytes_B`, `sha256_B != sha256_A`).
  - Stable `clientPhotoId` UUID; `capturedAt` with client offset/clock-skew test value.
- **Detailed Execution Steps:**
  1. As `Kitchen K`, upload JPEG A with `clientPhotoId` via `POST /api/kitchen/servings/{servingId}/photos` (`multipart/form-data`: `file` + `metadata`).
  2. Retry the exact same request (same `clientPhotoId` and JPEG A) 3 times sequentially and under concurrent race.
  3. Inspect `GET /api/kitchen/photos/{photoId}`, PostgreSQL `"ServingPhotos"`, and physical file count in `PhotoStorage:RootPath`.
  4. Send `POST /api/kitchen/servings/{servingId}/photos` with the **same `clientPhotoId`** but altered image bytes (JPEG B).
- **Expected Results (Aligned to Steps):**
  1. Initial upload returns `201 Created` with `photoId`, `clientPhotoId`, preserved `capturedAt`, and server-assigned `receivedAt`.
  2. All 3 retries return `200 OK` with the **exact same `photoId`** and original `receivedAt`; concurrent race commits exactly 1 record without 500 errors.
  3. `"ServingPhotos"` contains exactly `1` row for `clientPhotoId`; `PhotoStorage:RootPath` contains exactly `1` stored object.
  4. Altered bytes with same `clientPhotoId` return **`409 Conflict`**; stored bytes and metadata remain untouched.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/servings/{id}/photos` → `201 Created` (first) / `200 OK` (idempotent replay) / `409 Conflict` (different hash)
  - `GET /api/kitchen/photos/{id}` → `200 OK` (`Cache-Control: no-store`)
- **Database / State Transitions to Verify:**
  - `SELECT COUNT(*) FROM "ServingPhotos" WHERE "ClientPhotoId" = '<uuid>'` equals `1`; physical file hash equals `sha256_A`.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.PhotoEvidenceTests.Acceptance1_UploadRetryOffsetClockSkewAndConcurrentRace_Postgres` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MigratedPublicPhoto_UploadReplayReviewAndPrivateContent` (`backend`, `backing: "postgres"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Cường) confirmation (`TKT-06`).

---

### W05-04 — Private Serving Photo Authorization Matrix (Approved+Linked 200 vs Pending/Rejected/Unlinked/Revoked 403 & Anonymous 401)
- **Workflow & Owner:** `WF-05` | Owner: **Cường**
- **Related FR/NFR & Commitment:** `FR-05`, `FR-20`, `FR-22`, `NFR-03` | `M4` | `mandatoryMainPath: false` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify strict private-storage and guardian authorization for serving photos on PostgreSQL 18: anonymous requests return `401 Unauthorized`; pending, rejected, unlinked-parent, and revoked-parent content requests return `403 Forbidden`; only an `Approved` photo requested by an actively linked Parent returns `200 OK` image bytes (`Cache-Control: no-store, private`); and private storage objects are never exposed via public web-root URLs.
- **Test Category:** Security, Privacy, Authorization, Positive, Negative
- **Preconditions:**
  - PostgreSQL 18 initialized; `Child CA` enrolled in `Class A`, linked to `Parent PA`; `Parent PX` unlinked; `Parent PRevoked` previously linked then revoked; `PhotoStorage:RootPath` outside web-root.
- **Required Accounts & Roles:** Anonymous, `Kitchen K`, `Admin A`, `Parent PA` (linked), `Parent PX` (unlinked), `Parent PRevoked` (revoked).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Synthetic food-only photo `P_Pending`, `P_Rejected`, `P_Approved` uploaded for `Class A` serving.
- **Detailed Execution Steps:**
  1. Upload serving photo as `Kitchen K` (`Status = PENDING`).
  2. Call `GET /api/parent/students/{childCAId}/photos/{photoId}/content` as: (a) Anonymous, (b) `Parent PA` (while `PENDING`), (c) `Parent PX` (unlinked).
  3. As `Admin A`, preview via `GET /api/admin/photos/{photoId}/content` (`200 OK`), then reject via `POST /api/admin/photos/{photoId}/review` (`approved: false`, reason).
  4. As `Parent PA`, call `GET /api/parent/students/{childCAId}/photos` and `/content` for the rejected photo.
  5. Upload a second photo and approve it as `Admin A` via `POST /api/admin/photos/{photoId}/review` (`approved: true`).
  6. Call `GET /api/parent/students/{childCAId}/photos/{approvedPhotoId}/content` as: (a) `Parent PA` (linked), (b) `Parent PX` (unlinked), (c) `Parent PRevoked` (after revoking link), (d) Anonymous.
  7. Verify response headers (`Cache-Control: no-store, private`) and confirm direct unauthenticated static-file access to storage key is unavailable.
- **Expected Results (Aligned to Steps):**
  1. Upload succeeds (`201 Created`, `Status = PENDING`).
  2. Anonymous → `401 Unauthorized`; `Parent PA` (pending) → `403 Forbidden`; `Parent PX` → `403 Forbidden`.
  3. Admin preview → `200 OK`; Admin reject → `200 OK` (`Status = REJECTED`).
  4. Rejected photo is omitted from Parent list and `/content` returns `403 Forbidden`.
  5. Admin approve → `200 OK` (`Status = APPROVED`).
  6. `Parent PA` → `200 OK` returning exact JPEG bytes; `Parent PX` → `403 Forbidden`; `Parent PRevoked` → `403 Forbidden`; Anonymous → `401 Unauthorized`.
  7. Private content responses carry `Cache-Control: no-store, private` and objects are not publicly served.
- **Actual API Routes & HTTP Status Codes:**
  - `GET /api/admin/photos/{id}/content` → `200 OK` (Admin)
  - `POST /api/admin/photos/{id}/review` → `200 OK`
  - `GET /api/parent/students/{studentId}/photos` → `200 OK` (approved only)
  - `GET /api/parent/students/{studentId}/photos/{photoId}/content` → `200 OK` (approved + active link) / `403 Forbidden` (pending/rejected/unlinked/revoked) / `401 Unauthorized` (anonymous)
- **Database / State Transitions to Verify:**
  - `"ServingPhotos"."Status"` transitions `PENDING -> REJECTED` or `PENDING -> APPROVED` with `ReviewedByUserId`, `ReviewedAt`, `ReviewReason`.
- **Required Evidence:** `backend.trx` (PG18 `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.PhotoEvidenceTests.Acceptance2_ReviewAndPrivateGuardianRetrievalWithStrictAuthorization_Postgres` (`backend`, `backing: "postgres"`)
- **Test Environment:** CI (Backend PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Cường) confirmation (`TKT-06`).

---

### W05-05 — Physical Android Offline Capture (Airplane Mode), Force-Kill, Relaunch & Idempotent Sync
- **Workflow & Owner:** `WF-05` | Owner: **Cường**
- **Related FR/NFR & Commitment:** `FR-17`, `NFR-04` | `M4` | `mandatoryMainPath: true` | `evidenceSource: device`
- **Test Objective:** Verify on a **real physical Android device** (not emulator) that capturing a serving photo in Airplane Mode, force-killing the app, waiting, relaunching offline, and reconnecting preserves the local photo file, `clientPhotoId`, and original `capturedAt` timestamp, and synchronizes idempotently to Staging with a single database row and single private storage object.
- **Test Category:** Offline Reliability, Device E2E, Idempotency
- **Preconditions:**
  - Physical Android device (record exact Model & Android OS) with RC-SHA Staging APK installed, USB debugging enabled (`adb`), Staging API reachable over Wi-Fi/LTE, `S3` + `S4` seeded (Class A Lunch serving exists).
  - **Pre-Reconnect Preservation Prerequisite (Replay Sub-Step):** In `mobile/lib/features/school/data/serving_device_store.dart`, `FileServingDeviceStore` stores queued items under `getApplicationSupportDirectory()/serving/<sha256(scope)>/` as `photo-<clientPhotoId>.bin` and `photo-<clientPhotoId>.json`, and `updatePhoto()` **deletes `photo-<clientPhotoId>.bin` immediately when `photo.sync == PhotoSync.synced`**. Therefore, before executing the idempotent replay sub-step, an authorized capture mechanism MUST be provisioned:
    - **Method A (Debuggable authorized test build):** Verified `adb shell run-as <package_name>` access to copy app-private `photo-<clientPhotoId>.bin` and `photo-<clientPhotoId>.json` **while still offline before reconnect**. *(Do NOT assume `adb run-as` works on non-debuggable release APKs; do NOT root the device or bypass Android sandbox protections.)*
    - **Method B (Non-debuggable RC release APK):** An explicitly authorized, pre-configured Staging request-capture mechanism (e.g., authorized Staging proxy/ingress capture) that preserves the original uploaded JPEG bytes and metadata JSON during initial synchronization (stripping/redacting all `Authorization` tokens from stored evidence).
    - **Blocker Rule:** If neither Method A nor Method B is provisioned and approved, mark the replay sub-step **`BLOCKED_BY_TEST_INFRASTRUCTURE`** (do not claim it is executable or invent an app export feature).
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`), `Admin A` (`Admin`, for pending queue verification).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Physical synthetic food-only dish (no human faces); wall-clock capture time `T_capture` (UTC+7).
- **Detailed Execution Steps:**
  1. Sign in as `Kitchen K` on the physical Android device and open **Class A / Lunch** serving screen.
  2. Start Android screen recording (`w05-05-device.mp4`) and `adb logcat -v time | findstr /i "mealtrace flutter"` (`w05-05-adb.log`).
  3. Enable **Airplane Mode** (confirm both Wi-Fi and Mobile Data are OFF).
  4. Capture a food-only serving photo; record wall-clock `T_capture` (UTC+7) and verify UI shows `Đang chờ đồng bộ (Queued)` with thumbnail and `clientPhotoId`.
  5. **Force-kill** the app (`adb shell am force-stop <package_name>`).
  6. Wait 10 seconds, then **relaunch** the app while still in Airplane Mode; verify thumbnail, `clientPhotoId`, and `capturedAt ≈ T_capture` are still intact.
  7. **[PRE-RECONNECT Preservation — While Still Offline]** Because `FileServingDeviceStore.updatePhoto()` deletes `photo-<clientPhotoId>.bin` as soon as `sync == PhotoSync.synced`, preserve the original queued synthetic food-only JPEG bytes and metadata (`clientPhotoId`, `servingId`, `servingVersionId`, `capturedAt`, `sha256`, `contentType`) **before** reconnecting (Method A: copy `photo-<clientPhotoId>.bin` & `photo-<clientPhotoId>.json` via authorized `adb shell run-as <package_name>` on a debuggable test build) **or** confirm Method B (authorized Staging request-capture mechanism) is armed for the upcoming initial upload on a non-debuggable RC APK. *(Never root the device, never bypass sandbox protections, and never expose Bearer auth tokens in saved evidence.)*
  8. **[Physical Android Reconnect & Initial Sync]** Disable **Airplane Mode** and allow the mobile app (`photo_sync_controller.dart`) to sync automatically; capture the initial `POST /api/kitchen/servings/{servingId}/photos` response (`201 Created` → record exact `photoId`, `clientPhotoId`, `capturedAt`, `receivedAt >= T_capture`).
  9. **[Pre-Replay Integrity Check & Authorized Replay on Staging]** Before replaying: compute SHA-256 of the preserved JPEG bytes and verify it equals `sha256` in the queued metadata JSON and the initial upload hash, and confirm `clientPhotoId`, `servingId`, `servingVersionId`, `capturedAt`, and `contentType` match. Using an authenticated `KitchenStaff` HTTP client (`Kitchen K` Bearer JWT, never stored in evidence artifacts) against `POST /api/kitchen/servings/{servingId}/photos`, resend the **identical JPEG bytes** and **identical semantic metadata values** (multipart boundaries need not be byte-for-byte identical) and verify HTTP **`200 OK`** returning the exact same `photoId` and `receivedAt`.
  10. Verify metadata via `GET /api/kitchen/photos/{photoId}` (`200 OK`), verify 1 pending entry in `GET /api/admin/photos` (`Admin A`), and run read-only Staging SQL `SELECT count(*) FROM "ServingPhotos" WHERE "ClientPhotoId" = '<uuid>';`.
- **Expected Results (Aligned to Steps):**
  1. Kitchen K opens Class A serving screen cleanly.
  2. Screen recording and `adb logcat` capture full session.
  3. Device is completely offline.
  4. Photo queues locally (`photo-<clientPhotoId>.bin` + `.json`) with `capturedAt ≈ T_capture`.
  5. App process terminates completely.
  6. Relaunched app retains local image file, thumbnail, `clientPhotoId`, and `capturedAt` without loss.
  7. Original queued JPEG bytes and metadata are preserved via authorized Method A (pre-reconnect) or Method B (authorized Staging capture) with zero auth tokens exposed in evidence.
  8. Reconnect syncs photo (`201 Created`) with `capturedAt ≈ T_capture` and `receivedAt >= T_capture` (mobile app then deletes local `.bin` upon `PhotoSync.synced`).
  9. Preserved JPEG SHA-256 and metadata match the initial upload; authenticated replay returns **`200 OK`** with the exact same `photoId` and `receivedAt`.
  10. `GET /api/kitchen/photos/{photoId}` returns `200 OK`, Admin pending list shows exactly `1` entry, and Staging SQL + `PhotoStorage:RootPath` confirm exactly `1` DB row and `1` private file.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/servings/{id}/photos` → `201 Created` (initial) / `200 OK` (replay)
  - `GET /api/kitchen/photos/{id}` → `200 OK` *(note: no `GET /api/kitchen/servings/{id}/photos` route exists)*
  - `GET /api/admin/photos` → `200 OK`
- **Database / State Transitions to Verify:**
  - Exactly `1` row in `"ServingPhotos"` for `clientPhotoId` with `CapturedAt` preserved and `ReceivedAt >= CapturedAt`; `1` file in `PhotoStorage:RootPath`.
- **Required Evidence:** `observations.json` (`kind: "device"`, `device: "<Model / Android OS>"`), `w05-05-device.mp4`, `w05-05-adb.log`, preserved synthetic food-only JPEG + sanitized metadata JSON (`w05-05-preserved-sha256.txt`, zero auth tokens), `w05-05-upload-and-replay.json`, `w05-05-kitchen-photo-detail.json`, `w05-05-admin-pending.json` with SHA-256 digests.
- **Existing Automated Test Method Identities:** *(None — physical device test; `tests: []` in `mapping.json`)*
- **Test Environment:** Physical Android Device + Staging API (`device`)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - Requires RC-SHA Android APK installed on physical Android hardware (never emulator).
  - **Replay Capture Prerequisite:** Because `FileServingDeviceStore.updatePhoto()` deletes `photo-<clientPhotoId>.bin` when synced, the replay sub-step requires an approved Method A (debuggable `adb run-as` pre-reconnect copy) or Method B (authorized Staging request-capture) mechanism; if neither is provisioned, the replay sub-step is **`BLOCKED_BY_TEST_INFRASTRUCTURE`**.

---

### W05-06 — Physical Android Multi-Receipt Split Source Picker, Explicit Missing-Source Gap & Guardian Photo Visibility Boundary
- **Workflow & Owner:** `WF-05` | Owner: **Cường**
- **Related FR/NFR & Commitment:** `FR-15`, `FR-17`, `FR-20`, `NFR-01`, `NFR-03` | `M4` | `mandatoryMainPath: true` | `evidenceSource: device`
- **Test Objective:** Verify on a **real physical Android device** that Kitchen can pick two distinct dated receipts (`SourceEntry A` + `SourceEntry B`) for `Egg` and split `600g + 400g`, that an under-allocated serving (`600g` of `1000g`) explicitly displays a `400g` missing-source gap without fabricating a supplier, and that pending/rejected photos remain hidden (`403`) from `Parent PA` while approved photos are visible (`200`) to linked `Parent PA` only (and `403` to unlinked `Parent PX`).
- **Test Category:** Device E2E, Functional, Negative, Security / Privacy
- **Preconditions:**
  - Physical Android device with RC-SHA APK; Staging seeded with `S3` (`Egg` with `SourceEntry A` / `DN-A18` and `SourceEntry B` / `DN-B19`, `Fried Egg v1`) and `S4`.
- **Required Accounts & Roles:** `Kitchen K` (`KitchenStaff`), `Admin A` (`Admin`), `Parent PA` (linked to `Child CA`), `Parent PX` (unlinked).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Complete serving: `Class A / Lunch`, `20 portions`, `1000g Egg` split `600g SourceEntry A` + `400g SourceEntry B`.
  - Incomplete serving: `Class A / Snack`, `1000g Egg` allocated `600g SourceEntry A` (`400g` unallocated gap).
- **Detailed Execution Steps:**
  1. As `Kitchen K` on physical Android, create Class A Lunch serving (`Fried Egg v1`, `20 portions`, `1000g Egg`), open source picker, select both `SourceEntry A` (`600g`) and `SourceEntry B` (`400g`), save, and screenshot (`w05-06-split.png`).
  2. Create a second serving (`1000g Egg`) allocating only `600g` from `SourceEntry A` (`400g` missing); verify UI explicitly displays the `400g` missing-source gap without inventing a supplier; screenshot (`w05-06-gap.png`).
  3. Upload a serving photo (`PENDING`); as `Parent PA` on a second session, call `GET /api/parent/students/{childCAId}/photos` and `GET /api/parent/students/{childCAId}/photos/{photoId}/content`.
  4. As `Admin A`, preview via `GET /api/admin/photos/{photoId}/content` (`200 OK`) and reject with reason via `POST /api/admin/photos/{photoId}/review`; verify `Parent PA` still gets `403 Forbidden` on `/content`.
  5. As `Admin A`, approve the valid photo from `W05-05` via `POST /api/admin/photos/{photoId}/review`; verify `Parent PA` reads bytes (`200 OK`, `Cache-Control: no-store, private`) while `Parent PX` gets `403 Forbidden`.
- **Expected Results (Aligned to Steps):**
  1. Both receipts appear distinctly; split `600g + 400g` saves cleanly (`201 Created`).
  2. UI clearly flags the `400g` missing-source gap and never fabricates a supplier.
  3. Pending photo is excluded from `Parent PA`'s list and `/content` returns `403 Forbidden`.
  4. Rejected photo remains `403 Forbidden` to `Parent PA`.
  5. Approved photo returns `200 OK` bytes to `Parent PA` and `403 Forbidden` to `Parent PX`.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/kitchen/servings` → `201 Created`
  - `POST /api/kitchen/servings/{id}/photos` → `201 Created`
  - `GET /api/admin/photos/{id}/content` & `POST /api/admin/photos/{id}/review` → `200 OK`
  - `GET /api/parent/students/{studentId}/photos` → `200 OK`
  - `GET /api/parent/students/{studentId}/photos/{photoId}/content` → `200 OK` (approved + `Parent PA`) / `403 Forbidden` (pending/rejected/`Parent PX`)
- **Database / State Transitions to Verify:**
  - Split serving stores 2 allocation rows (`600g`, `400g`); gap serving records explicit `400g` gap; photo approval/rejection status transitions persisted.
- **Required Evidence:** `observations.json` (`kind: "device"`, `device: "<Model / Android OS>"`), `w05-06-split.png`, `w05-06-gap.png`, `w05-06-auth-boundary.json` with SHA-256 digests.
- **Existing Automated Test Method Identities:** *(None — physical device test; `tests: []` in `mapping.json`)*
- **Test Environment:** Physical Android Device + Staging API (`device`)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - Requires RC-SHA Android APK on physical Android hardware + Staging `S3`/`S4` seed.

---

## WF-06 — Monthly Reporting, Lineage Traceability, Recomputation & Governance (`W06-01` .. `W06-06`)

### W06-01 — Monthly Report Draft/Approve Lifecycle, Frozen Hash/Inputs Immutability & Concurrency Protection
- **Workflow & Owner:** `WF-06` | Owner: **Bảo**
- **Related FR/NFR & Commitment:** `FR-06`, `FR-24`, `NFR-01`, `NFR-02` | `M5` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify on migrated PostgreSQL 18 (`31` EF Core migrations) that an Admin can create a monthly actual nutrition draft, approve it freezing canonical JSON inputs, totals, and SHA-256 `ApprovedHash`, replay the identical frozen document after subsequent nutrient/supplier/serving corrections, block DB-level `UPDATE`/`DELETE` on approved reports via triggers, and reject duplicate scope approval or interleaved serving revisions with `409 Conflict`.
- **Test Category:** Lifecycle, Immutability, Concurrency, Security (RBAC)
- **Preconditions:**
  - Migrated PostgreSQL 18 (`public` schema, all 31 EF Core migrations applied, including `MonthlyReportConcurrencyAndTriggerHardening`).
  - Complete Class A actual serving (`20 portions`, `1000g Egg`, `1000 kcal`, `50 kcal/portion`) with complete source allocations.
- **Required Accounts & Roles:** `Admin A` (`Admin`), `Admin A2` (`Admin`), `Kitchen K` / `Teacher TA` (for `403` RBAC checks).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Period `[periodStart, periodEnd]`, `Class A`, unique `clientRequestId` UUID.
  - Post-approval nutrient correction (`100 -> 110 kcal/100g`), supplier correction, and serving correction.
- **Detailed Execution Steps:**
  1. As non-Admin (`Kitchen K`/`Teacher TA`), call `POST /api/admin/reports/drafts` and `POST /api/admin/reports/{id}/approve`.
  2. As `Admin A`, create a monthly draft via `POST /api/admin/reports/drafts` (verify idempotent replay with same `clientRequestId`).
  3. Approve draft via `POST /api/admin/reports/{id}/approve` and record `ApprovedHash`, canonical totals (`1000 kcal`, `50 kcal/portion`), and frozen input IDs.
  4. Apply post-approval corrections to ingredient nutrients, supplier name, and serving version.
  5. Re-read `GET /api/admin/reports/{id}?view=as-approved` and `GET /api/reports/{id}?view=as-approved`.
  6. Test concurrency/immutability guards: concurrent duplicate `ScopeHash` approval, approval with stale/interleaved serving version, and DB trigger resistance against `UPDATE MonthlyReportApprovals` / `DELETE MonthlyReports` on `APPROVED`.
- **Expected Results (Aligned to Steps):**
  1. Non-Admin calls return `403 Forbidden` (anonymous `401`).
  2. Draft creation returns `201 Created`; same `clientRequestId` replays idempotently.
  3. Approval returns `200 OK` persisting immutable `ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`, and frozen totals.
  4. Subsequent corrections succeed as new versions without altering historical approved inputs.
  5. Both `GET /api/admin/reports/{id}?view=as-approved` and `GET /api/reports/{id}?view=as-approved` return `200 OK` with the **exact same `ApprovedHash` and totals** (`1000 kcal`) as at approval time.
  6. Concurrent duplicate `ScopeHash` yields `1 × 200 OK` + `1 × 409 SCOPE_ALREADY_APPROVED`; interleaved serving revision returns `409 STALE_INPUTS`; DB triggers reject mutating/deleting approved artifacts.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/admin/reports/drafts` → `201 Created`
  - `POST /api/admin/reports/{id}/approve` → `200 OK` / `409 SCOPE_ALREADY_APPROVED` / `409 STALE_INPUTS` / `403 Forbidden`
  - `GET /api/admin/reports/{id}?view=as-approved` & `GET /api/reports/{id}?view=as-approved` → `200 OK` *(note: invalid `view` values return `400 INVALID_REPORT_VIEW`)*
- **Database / State Transitions to Verify:**
  - `"MonthlyReports"."Status"` transitions `DRAFT -> APPROVED`; `"MonthlyReportApprovals"` stores immutable canonical JSON + `ApprovedHash`; PostgreSQL triggers block `UPDATE`/`DELETE` on approved records.
- **Required Evidence:** `backend.trx` (PG18 migrated `public` `[PostgresFact]`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlyDraft_FrozenAggregationLifecycleAndConflicts` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections` (`backend`, `backing: "postgres"`)
  - *(Supporting PG tests also in source: `MonthlyApproval_SerializesConcurrentServingCorrection`, `Approval_RejectsServingServiceVersionCommittedAfterReportLockBeforeDayLocks`, `MonthlyReviewBlockers_ConcurrentDuplicateScopeApproval_UnscopedWritesAndDraftDeleteTrigger`)*
- **Test Environment:** CI (Backend Migrated PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - `mappingState: "unresolved"` pending owner (Bảo) confirmation (`TKT-06`). BE3 local engineering dry-run passed (`BE3-WF06-ACCEPTANCE-DRYRUN.md`), which is NOT formal acceptance.

---

### W06-02 — End-to-End Multi-Source Lineage Traceability & Policy A Missing-Source Gate (422 REPORT_SOURCE_INCOMPLETE)
- **Workflow & Owner:** `WF-06` | Owner: **Bảo**
- **Related FR/NFR & Commitment:** `FR-06`, `FR-15`, `FR-23`, `NFR-01` | `M5` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify on migrated PostgreSQL 18 that monthly report preview and trace endpoints resolve a served meal through actual dishes, ingredient-use quantities, two distinct dated source entries (`600g` + `400g`), and physical suppliers (never mistaking nutrient `SourceRef` for a supplier), and that any missing physical source quantity emits an explicit gap (`EXPLICIT_GAP` + `MissingQuantity`/`MissingReason`) and blocks approval under **Policy A** with HTTP `422 REPORT_SOURCE_INCOMPLETE`.
- **Test Category:** Traceability, Policy Gate, Positive, Negative
- **Preconditions:**
  - Migrated PostgreSQL 18 (`31` migrations).
  - Complete serving (`1000g` split `600g SourceEntry A` + `400g SourceEntry B`) AND incomplete serving with unallocated source quantity (`400g` gap in staging `DS-06b` / `100 ml` gap in PG integration fixture).
- **Required Accounts & Roles:** `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Complete lineage: `Egg` (`1000g` = `600g SourceEntry A / Supplier A` + `400g SourceEntry B / Supplier B`), distinct from nutrient `SourceRef`.
  - Incomplete lineage: serving missing physical source allocation (`EXPLICIT_GAP`).
- **Detailed Execution Steps:**
  1. Call `POST /api/report-drafts/preview` for the complete serving scope and inspect returned lineage tree (`serving -> dish -> ingredient use -> 2 dated source entries -> 2 physical suppliers`).
  2. Call `POST /api/report-drafts/preview` and `POST /api/admin/reports/drafts` for the incomplete serving scope (missing physical source).
  3. Attempt to approve the incomplete draft via `POST /api/admin/reports/{incompleteId}/approve`.
  4. Verify zero approved document was created for the incomplete draft.
- **Expected Results (Aligned to Steps):**
  1. Preview returns `200 OK` tracing cleanly to both dated source entries (`600g`, `400g`) and both physical suppliers; nutrient `SourceRef` is strictly separated from physical supplier records.
  2. Incomplete draft/preview returns `200`/`201` with explicit `EXPLICIT_GAP`, exact `MissingQuantity`, and `MissingReason` (never fabricating a supplier).
  3. Approval returns **`422 Unprocessable Entity`** with error code **`REPORT_SOURCE_INCOMPLETE`** (locked **Policy A** per `docs/monthly-report-approval-contract-v1.md`).
  4. `"MonthlyReportApprovals"` has `0` rows for the incomplete draft; draft remains unapproved.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/report-drafts/preview` → `200 OK`
  - `POST /api/admin/reports/drafts` → `201 Created`
  - `POST /api/admin/reports/{id}/approve` → `422 Unprocessable Entity` (`REPORT_SOURCE_INCOMPLETE`)
  - `GET /api/reports/{id}/trace` → `200 OK` (approved)
- **Database / State Transitions to Verify:**
  - Incomplete draft stays `Status = DRAFT` with `0` rows in `"MonthlyReportApprovals"`.
- **Required Evidence:** `backend.trx` (PG18 migrated `public`), `backend-run.json`, signed reviewer Policy A confirmation.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MigratedPublicPreview_AuthorizationLineageSourcesAndSnapshot` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlyApproval_ValidationRbacImmutableDocumentAndCorrections` (`backend`, `backing: "postgres"`)
- **Test Environment:** CI (Backend Migrated PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - **`BLOCKED_BY_REVIEW_OR_POLICY`:** Policy A (`422 REPORT_SOURCE_INCOMPLETE`) is implemented and documented in `docs/monthly-report-approval-contract-v1.md` (2026-12-04), but requires **formal Review 3 reviewer sign-off** to close `LD-09` ("Policy A vs B") plus owner (Bảo) mapping confirmation (`TKT-06`).
  - Minor fixture note: PG test exercises the identical `EXPLICIT_GAP -> 422 REPORT_SOURCE_INCOMPLETE` path on `100 ml` (`volumeIngredient`), while `600g + 400g` split is verified on the `1000g` ingredient; Staging `DS-06b` exercises `400g` Egg explicitly.

---

### W06-03 — Historical Recomputation Deltas (+100 kcal & Supplier-Only 0 Delta + Source Diff) under Locked Option D (SchoolTime UTC+7)
- **Workflow & Owner:** `WF-06` | Owner: **Bảo**
- **Related FR/NFR & Commitment:** `FR-06`, `FR-24`, `NFR-01`, `NFR-02` | `M5` | `mandatoryMainPath: false` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify on migrated PostgreSQL 18 that post-approval recomputation produces an exact `+100 kcal` delta when `Egg` nutrient changes `100 -> 110 kcal/100g` over `1000g` (`Approved = 1000`, `Recomputed = 1100`), produces `0` numeric delta plus a non-empty `SUPPLIER_NAME` source diff with reason on a supplier-only correction, leaves the `As-Approved` report `R1` completely intact, and enforces locked **Option D** (`SchoolTime` UTC+7 day-level `ValidAt`, rejecting mid-period `ValidAt` before an approved meal date with `422 HISTORICAL_INPUTS_INCOMPLETE`).
- **Test Category:** Calculation, Temporal / Bitemporal, Immutability, Negative
- **Preconditions:**
  - Migrated PostgreSQL 18 (`31` migrations); approved monthly report `R1` (`1000g Egg @ 100 kcal/100g = 1000 kcal`, `ApprovedHash = H1`).
- **Required Accounts & Roles:** `Admin A` (`Admin`), `Kitchen K` (`KitchenStaff`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Nutrient correction: `Egg` `100 -> 110 kcal/100g` on `1000g` (`+100 kcal` delta).
  - Supplier-only correction: `Supplier A` renamed with explicit reason (`0` numeric delta, non-empty `SUPPLIER_NAME` diff).
  - Mid-period `ValidAt` timestamp earlier than an approved meal date in `SchoolTime` (UTC+7).
- **Detailed Execution Steps:**
  1. Record post-approval nutrient correction (`100 -> 110 kcal/100g`) and call `POST /api/admin/reports/{reportId}/recomputations`.
  2. Inspect recomputation result: verify `Approved = 1000`, `Recomputed = 1100`, `Delta = +100 kcal`, changed input IDs, and reason.
  3. Record a supplier-only name correction (no nutrient/quantity change) and call `POST /api/admin/reports/{reportId}/recomputations`.
  4. Verify numeric delta equals `0` while source diff explicitly lists `SUPPLIER_NAME` change + reason.
  5. Re-read `As-Approved` report (`GET /api/reports/{reportId}?view=as-approved` and `GET /api/admin/reports/{reportId}?view=as-approved`) and CSV export (`GET /api/reports/{reportId}/csv?view=as-approved`) to confirm `R1` remains `1000 kcal` with identical `ApprovedHash = H1`, and read the recomputed artifact via `GET /api/reports/{reportId}?view=recomputed&artifactId=<actual-guid>`.
  6. Call `POST /api/admin/reports/{reportId}/recomputations` with a `ValidAt` whose `SchoolTime.Today(ValidAt)` (UTC+7) is earlier than an approved meal date in the report.
- **Expected Results (Aligned to Steps):**
  1. Recomputation succeeds (`201 Created`, `Location: /api/reports/{id}?view=recomputed&artifactId=<guid>`) storing a separate recomputation artifact.
  2. Exact delta `+100 kcal` (`1000 -> 1100`) and changed nutrient version ID reported.
  3. Supplier-only recomputation succeeds (`201 Created`).
  4. Numeric delta is `0` with explicit `SUPPLIER_NAME` source diff and correction reason.
  5. `R1` `as-approved` figures (`1000 kcal`) and `ApprovedHash = H1` are completely unchanged (`200 OK`); `view=recomputed&artifactId=<actual-guid>` returns `200 OK` with the separate recomputed document and comparison deltas.
  6. Mid-period `ValidAt` returns **`422 Unprocessable Entity`** (`HISTORICAL_INPUTS_INCOMPLETE`) and inserts `0` recomputation rows (Option D).
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/admin/reports/{id}/recomputations` → `201 Created` (valid) / `422 HISTORICAL_INPUTS_INCOMPLETE` (mid-period `ValidAt` under Option D)
  - `GET /api/admin/reports/{id}?view=as-approved` → `200 OK`
  - `GET /api/reports/{id}?view=as-approved` & `GET /api/reports/{id}?view=recomputed&artifactId=<actual-guid>` → `200 OK` *(invalid `view` returns `400 INVALID_REPORT_VIEW`)*
- **Database / State Transitions to Verify:**
  - `"MonthlyReportRecomputations"` inserts new artifacts per valid recomputation and `0` rows on `422`; `"MonthlyReportApprovals"` row for `R1` never changes.
- **Required Evidence:** `backend.trx` (PG18 migrated `public`), `backend-run.json`.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` (`backend`, `backing: "postgres"`)
  - *(Recommended supporting PG tests in source for Bảo to add upon mapping confirmation: `MonthlyReviewBlockers_MultiDateTemporalRecompute_UtcPlus7AndExports`, `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction`)*
- **Test Environment:** CI (Backend Migrated PostgreSQL 18)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - **Option D Locked for v1.4:** Team Leader locked day-level `SchoolTime` (UTC+7) semantics (`docs/be3/PR19-NAM-REVIEW-RESOLUTION.md:184-188`); intraday `ServedAt` deferred to v2. Requires formal reviewer acknowledgment at Review 3 and owner (Bảo) mapping confirmation (`TKT-06`).

---

### W06-04 — Approved Frozen CSV/PDF Exports, Formula/Quote/Newline Safety, Rejected History & Unapproved Export 404 Sign-off
- **Workflow & Owner:** `WF-06` | Owner: **Bảo**
- **Related FR/NFR & Commitment:** `FR-06`, `FR-23`, `FR-24`, `NFR-01`, `NFR-02` | `M5` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify on migrated PostgreSQL 18 that exporting an approved monthly report as CSV and PDF returns `200 OK` with identical frozen figures (`ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`), neutralizes CSV formula injection (`=SUM(...)`), quotes, and embedded newlines, preserves rejected/stale draft history, and denies exporting unapproved/rejected drafts (`404 Not Found`; formal reviewer sign-off remains pending).
- **Test Category:** Export / Formatting, Security (CSV Injection), Negative, Lifecycle
- **Preconditions:**
  - Migrated PostgreSQL 18 (`31` migrations); approved monthly report `R1` + unapproved draft `D1` + rejected draft `D2`; malicious supplier/source fixture containing `=SUM(1,1)`, quotes, and newlines.
- **Required Accounts & Roles:** `Admin A` (`Admin`).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - Approved report `R1` (`ApprovedHash = H1`), unapproved draft `D1`, rejected draft `D2`.
  - Malicious CSV fields: `=SUM(1,1)`, `"Quoted, ""Supplier"""`, `"Line1\nLine2"`.
- **Detailed Execution Steps:**
  1. Export approved report `R1` CSV via `GET /api/reports/{R1}/csv` and PDF via `GET /api/reports/{R1}/pdf`.
  2. Replay CSV export and verify deterministic frozen figures, `UTF-8 BOM`, `AS_APPROVED`, `ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`, and valid PDF binary (`%PDF-`, `PageCount >= 1`).
  3. Run CSV writer unit test with malicious formula/quote/newline supplier names and source references.
  4. Reject draft `D2` via `POST /api/admin/reports/{D2}/reject` with reason and verify draft history persists (`GET /api/admin/reports/{D2}`).
  5. Attempt to export unapproved draft `D1` and rejected draft `D2` via `GET /api/reports/{id}/csv` and `GET /api/reports/{id}/pdf`.
- **Expected Results (Aligned to Steps):**
  1. Both CSV (`text/csv`) and PDF (`application/pdf`) return `200 OK`.
  2. Frozen figures and `ApprovedHash` match `R1` identically across JSON, CSV, and PDF; PDF parses cleanly with `PageCount >= 1`.
  3. Formula payloads (`=SUM(1,1)`) are prefixed (`'=SUM(1,1)`), and quotes/newlines stay safely escaped inside their own CSV fields.
  4. Rejected draft history (`reason`, `actor`, `timestamp`) is preserved; stale approval against rejected/superseded draft is blocked.
  5. **Implementation verified:** `MonthlyReportReadEndpoints.cs:63-94` returns HTTP `404 Not Found` for authorized unapproved/rejected As-Approved exports because no approved artifact exists; PostgreSQL tests assert this behavior. **Documentation reconciled:** P3 §5 and §7 now record `404`. **Formal sign-off pending:** do not mark `W06-04` confirmed until reviewers acknowledge this contract decision.
- **Actual API Routes & HTTP Status Codes:**
  - `GET /api/reports/{id}/csv` → `200 OK` (approved) / **`404 Not Found`** (authorized unapproved/rejected As-Approved export)
  - `GET /api/reports/{id}/pdf` → `200 OK` (approved) / **`404 Not Found`** (authorized unapproved/rejected As-Approved export)
  - `POST /api/admin/reports/{id}/reject` → `200 OK`
- **Database / State Transitions to Verify:**
  - Rejected draft remains in `"MonthlyReports"` (`Status = REJECTED`) with zero rows in `"MonthlyReportApprovals"`; exports are strictly read-only.
- **Required Evidence:** `backend.trx` (PG18 migrated `public` + unit), `backend-run.json`, signed reviewer acknowledgment of the `404` export contract.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.ReportCsvWriterTests.KeepsMaliciousSupplierNamesAndSourceReferencesInsideTheirOwnFields` (`backend`, `backing: "fake"`)
  - *(Supporting PG test in source: `MonthlyExport_ApprovedArtifactsAndRejectedDraftAreSeparated`)*
- **Test Environment:** CI (Backend Migrated PostgreSQL 18 + Unit)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - **`BLOCKED_BY_REVIEW_OR_POLICY` (OPEN BLOCKER — Classification B + C):** Implementation and PostgreSQL tests support `404 Not Found` for authorized unapproved/rejected As-Approved exports; P3 §5 and §7 have been reconciled to `404`. Formal reviewer acknowledgment of the contract decision remains pending. Keep `mappingState: "unresolved"`; the supporting PostgreSQL test `MonthlyExport_ApprovedArtifactsAndRejectedDraftAreSeparated` also remains unmapped.

---

### W06-05 — Inspector Scoped Grant/Expiry/Revocation, Role Isolation, SupplierContact Redaction & Audit History
- **Workflow & Owner:** `WF-06` | Owner: **Bảo**
- **Related FR/NFR & Commitment:** `FR-22`, `FR-23`, `NFR-03` | `M5` | `mandatoryMainPath: true` | `evidenceSource: ci` (`requiresPostgres: true`)
- **Test Objective:** Verify on PostgreSQL 18 that Inspector access follows `LD-01` (scoped `InspectorGrant` + `MonthlyReportInspectorScope` on an approved report, with no 5th global staff role), allows Class A scoped read/trace/CSV/PDF (`200`), denies Class B / unscoped reports / admin writes / wrong roles (`403`), enforces server-time expiry (`401`) and revocation (`204 -> 403`), redacts `SupplierContact` (`null`, secret absent from JSON/trace/CSV) with `Cache-Control: no-store, private` & `X-Content-Type-Options: nosniff`, and preserves persisted ingredient/recipe version audits and masked/sanitized audit exports.
- **Test Category:** Security, Privacy, Authorization, Audit, Negative
- **Preconditions:**
  - Migrated PostgreSQL 18 (`31` migrations); approved Class A report `R1` with non-null `SupplierRevision.Contact` (e.g., secret phone/email); unapproved draft `D1`; `Inspector I` user with active `InspectorGrant` (`ExpiresOn >= SchoolTime.Today`).
- **Required Accounts & Roles:** `Admin A` (`Admin`), `Inspector I` (no global staff role + `InspectorGrant` + `MonthlyReportInspectorScope`), `Teacher TA` / `Kitchen K` / `Parent PA` (wrong-role probes).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - `SupplierRevision.Contact = "secret-contact@supplier.local / 0909-999-888"`.
  - Scoped grant for `R1` (`Class A`, `[PeriodStart, PeriodEnd]`).
  - Audit export fixture with phones, secrets, nested sensitive fields, and CSV formula payloads.
- **Detailed Execution Steps:**
  1. As `Admin A`, attempt to attach an inspector scope to unapproved draft `D1` via `POST /api/admin/reports/{D1}/inspector-scopes`, then attach scope to approved `R1` (and attempt duplicate active scope).
  2. As `Inspector I`, call `GET /api/reports/{R1}`, `/trace`, `/csv`, and `/pdf`; verify `SupplierContact` is `null` (`Redacted = true`), secret contact string is absent from JSON/trace/CSV, and headers include `Cache-Control: no-store, private` and `X-Content-Type-Options: nosniff`.
  3. As `Inspector I`, attempt to read an unscoped Class B report and call admin write routes (`POST /api/admin/reports/drafts`, `GET /api/admin/audit-logs`).
  4. As wrong roles (`Teacher TA`, `Kitchen K`, `Parent PA`), call `/api/reports/{R1}` and `/api/admin/audit-logs`.
  5. Revoke `Inspector I`'s scope via `DELETE /api/admin/reports/{R1}/inspector-scopes/{scopeId}` and re-read `GET /api/reports/{R1}`; also test an anonymous request and an expired `InspectorGrant` (`ExpiresOn` strictly before both `SchoolTime.Today` and UTC today, e.g., `SchoolTime.Today - 2 days`).
  6. Verify persisted ingredient/recipe version audit trails on PostgreSQL (`KitchenVersionAuditTests`) and audit export masking/nested redaction/formula safety (`GET /api/admin/audit-logs/export`).
- **Expected Results (Aligned to Steps):**
  1. Draft scope returns `409 REPORT_NOT_APPROVED`; approved `R1` scope returns `201 Created`; duplicate active scope returns `409 INSPECTOR_SCOPE_ALREADY_ACTIVE`.
  2. All 4 scoped reads return `200 OK`, `SupplierContact` is redacted (`null` / absent), and `no-store` + `nosniff` headers are present.
  3. Unscoped report and admin write/audit routes return `403 Forbidden`.
  4. Wrong roles return `403 Forbidden` (`AUDIT_FORBIDDEN` on `/api/admin/audit-logs`).
  5. Revocation returns `204 No Content` and subsequent authenticated Inspector read returns `403 Forbidden` (`CanReadAsync` -> `Results.Forbid()`); anonymous request and fully expired `InspectorGrant` (`AuthenticationRegistration.cs:44-45` `OnTokenValidated` failure) return `401 Unauthorized`.
  6. Persisted ingredient/recipe version audits exist on PostgreSQL; audit CSV export masks phones/secrets, redacts nested sensitive fields, and escapes formula payloads without leaking secrets or child data.
- **Actual API Routes & HTTP Status Codes:**
  - `POST /api/admin/reports/{id}/inspector-scopes` → `201 Created` / `409 REPORT_NOT_APPROVED` / `409 INSPECTOR_SCOPE_ALREADY_ACTIVE`
  - `DELETE /api/admin/reports/{id}/inspector-scopes/{scopeId}` → `204 No Content`
  - `GET /api/reports/{id}` / `/trace` / `/csv` / `/pdf` → `200 OK` (scoped active) / `403 Forbidden` (authenticated unscoped/revoked/wrong role via `CanReadAsync`) / `401 Unauthorized` (anonymous or expired `InspectorGrant` rejected by `JwtBearerEvents.OnTokenValidated`)
  - `GET /api/admin/audit-logs` & `/export` → `200 OK` (Admin) / `403 AUDIT_FORBIDDEN` (non-Admin)
- **Database / State Transitions to Verify:**
  - `"MonthlyReportInspectorScopes"` records `RevokedAt` (never hard-deleted); `"AuditLogs"` preserves persisted ingredient/recipe version history.
- **Required Evidence:** `backend.trx` (PG18 migrated `public` + PG audit + unit), `backend-run.json`, signed reviewer `LD-01` confirmation.
- **Existing Automated Test Method Identities:**
  - `MealTrace.Api.Tests.ReportDraftMigratedPostgresTests.MonthlySlice3_RecomputeFrozenExportsAndInspectorScope` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.KitchenVersionAuditTests.IngredientAndRecipeAuditUsesPersistedVersionsOnPostgres` (`backend`, `backing: "postgres"`)
  - `MealTrace.Api.Tests.AuditTests.ExportRangeEncodingInjectionMaskingAndNestedRedaction` (`backend`, `backing: "fake"`)
  - *(Recommended supporting PG tests in source for Bảo to add upon confirmation: `MonthlyInspector_GrantScopeRevocationExpiryAndWrongRole`, `MonthlyReviewBlockers_JwtActorIdentityTwoAdmins_LocationHeadersAndInspectorScopeRules`, `MonthlyAcceptanceDryRun_ExactRecompute100To110Over1000gAndSupplierContactRedaction`)*
- **Test Environment:** CI (Backend Migrated PostgreSQL 18 + PG Audit + Unit)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - **`BLOCKED_BY_REVIEW_OR_POLICY`:** `LD-01` (4 standard roles + scoped `InspectorGrant`) is implemented and dry-run verified, awaiting formal Review 3 reviewer sign-off confirming FR-22/M5 compliance, plus owner (Bảo) mapping confirmation (`TKT-06`).
  - **Timezone Boundary Discrepancy (`AuthenticationRegistration.cs:44` vs `MonthlyReportReadEndpoints.cs:193`):** Production JWT `OnTokenValidated` checks `ExpiresOn >= DateOnly.FromDateTime(DateTime.UtcNow)` (UTC -> `401 Unauthorized`), whereas `MonthlyReportReadEndpoints.CanReadAsync` checks `ExpiresOn >= SchoolTime.Today(DateTimeOffset.UtcNow)` (UTC+7 -> `403 Forbidden`). During `00:00–06:59 UTC+7` (`17:00–23:59 UTC`), a grant expiring on `SchoolTime.Today - 1` still passes JWT auth and is denied with `403` by `CanReadAsync` instead of `401`. Logged as a known production timezone discrepancy (not modified in this documentation/test PR).

---

### W06-06 — 3-Year Staging Performance Benchmark (NFR-06 <=5s/<=10s), Vietnamese PDF Inspection & Consistent DB + Photo Backup/Restore
- **Workflow & Owner:** `WF-06` | Owner: **Bảo**
- **Related FR/NFR & Commitment:** `FR-06`, `FR-24`, `NFR-05`, `NFR-06`, `NFR-02`, `NFR-03` | `M5` | `mandatoryMainPath: false` | `evidenceSource: manual`
- **Test Objective:** Verify on a documented 3-academic-year PostgreSQL 18 dataset that class register latency is `<= 5.0 s` and monthly report latency is `<= 10.0 s` (with read-only preview separated from non-contaminating draft creation), that exported Vietnamese PDF reports render cleanly across pages with zero diacritic corruption, that 31-migration upgrade parity passes, and that a consistent point-in-time backup & restore of **both** PostgreSQL (`pg_dump`) and `LocalPhotoStorage` (`PhotoStorage:RootPath`) preserves all 31 migrations, `ApprovedHash`, and authorized/unauthorized private photo access.
- **Test Category:** Performance (NFR-06), Usability (Vietnamese PDF), Backup/Restore & Migration Parity
- **Preconditions:**
  - **BLOCKING PREREQUISITE (`NEEDS_TEST_DATA`):** Isolated disposable PostgreSQL 18 database (`mealtrace_perf_3y`, 31 migrations) seeded with **3 academic years** (`2024-2025`, `2025-2026`, `2026-2027`) and documented in `dataset-3y-manifest.json` (never substitute the 20-child demo seed).
  - Reviewer sign-off on proposed measurement statistic (`30` timed requests + `p95` / `max`, zero retries, zero dropped `4xx`/`5xx`) per `REVIEW3-ACCEPTANCE-RUNBOOK.md` §9.1.
- **Required Accounts & Roles:** `Admin A` (`Admin`), `Teacher TA` (`Teacher`), `Parent PA` (linked), `Parent PX` (unlinked).
- **Exact Synthetic Test Data & Fixture Dependencies:**
  - 3-year synthetic dataset (`10 classes/year`, `30 students/class`, `200 school days/year × 3 meals`, settlements, servings, source entries, audit logs) + baseline dump `perf-3y-baseline.dump`.
  - Staging approved report `R1` (`ApprovedHash = H1`) with Vietnamese dish/supplier names + approved serving photo `photoId` linked to `Child CA`.
- **Detailed Execution Steps:**
  1. Verify 3-year dataset table counts, hardware specs, and PostgreSQL 18 version in `dataset-3y-manifest.json`; run 3 discarded warmup calls per endpoint.
  2. **Benchmark A (Read-only, target `<= 5.0 s`):** Run 30 sequential/documented-concurrency requests to `GET /api/classes/{classId}/students` (`200 OK` only, zero retries).
  3. **Benchmark B (Read-only, target `<= 10.0 s`):** Run 30 requests to `POST /api/report-drafts/preview` for a full 1-month scope (`200 OK` only, zero DB writes).
  4. **Benchmark C (Write, target `<= 10.0 s`, non-contaminating):** Run 30 independent `POST /api/admin/reports/drafts` requests (`201 Created` only) using a fresh unique `clientRequestId` UUID per request and either baseline restore between batches or 30 disjoint non-overlapping scopes; record `min`/`p50`/`p95`/`max` in `w06-06-benchmark.json`.
  5. **Vietnamese PDF Visual & Pagination Check (As-Approved + Conditional Recomputed):**
     - Export the **as-approved** Vietnamese PDF via `GET /api/reports/{R1}/pdf?view=as-approved` (`sample-vn-as-approved.pdf`) and visually inspect every page for Vietnamese diacritics (no tofu/boxes), clean table pagination, approved totals, `ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`, and lineage receipts. *(Note: an `as-approved` PDF has `Comparison = null` and does **not** include a `RECOMPUTED` comparison table.)*
     - **Conditional Recomputed PDF Check:** If a recomputation artifact (`<actual-guid>`) exists for `R1` in this test fixture, ALSO export `GET /api/reports/{R1}/pdf?view=recomputed&artifactId=<actual-guid>` (`sample-vn-recomputed.pdf`) and verify the `RECOMPUTED` comparison table and Vietnamese pagination; if no recomputation artifact is part of the fixture, record the recomputed PDF check as **N/A (conditional)** rather than falsely failing the valid `as-approved` PDF.
  6. Run `be/scripts/test-postgres-migrations.ps1` against disposable PostgreSQL 18 (`0 -> 31` vs incremental upgrade parity).
  7. **Consistent Backup & Restore Rehearsal:** Quiesce writes on Staging, run `pg_dump -Fc` AND archive `PhotoStorage:RootPath` together; restore into isolated `mealtrace_restore_verify` + `D:\restore-verify-photos`; boot disposable RC-SHA API pointing to restored DB + photo root and verify:
     - `SELECT count(*) FROM "__EFMigrationsHistory";` == `31`.
     - `GET /api/reports/{R1}/csv` and `/pdf` return `200 OK` with identical `ApprovedHash = H1`.
     - `GET /api/parent/students/{childCAId}/photos/{photoId}/content` returns `200 OK` (exact SHA-256 bytes) for `Parent PA` and `403 Forbidden` for `Parent PX`; `GET /api/admin/photos/{photoId}/content` returns `200 OK` for `Admin A`.
     - Zero orphan `ServingPhotos` rows missing physical files.
  8. Drop `mealtrace_restore_verify` and remove `D:\restore-verify-photos`; save `w06-06-restore.log`.
- **Expected Results (Aligned to Steps):**
  1. `dataset-3y-manifest.json` documents full 3-year row counts and host environment.
  2. Benchmark A meets `<= 5.0 s` with `30/30` `200 OK` responses (zero `4xx`/`5xx`).
  3. Benchmark B meets `<= 10.0 s` with `30/30` `200 OK` responses.
  4. Benchmark C meets `<= 10.0 s` with `30/30` `201 Created` responses (zero `409`/`422`/`5xx`).
  5. `sample-vn-as-approved.pdf` renders Vietnamese diacritics cleanly with intact pagination, approved totals, `ApprovedHash`, `AlgorithmVersion`, `RoundingVersion`, and lineage receipts; if a recomputation artifact is present, `sample-vn-recomputed.pdf` (`?view=recomputed&artifactId=<actual-guid>`) also renders the `RECOMPUTED` comparison table cleanly (otherwise marked conditional N/A).
  6. Migration parity script passes with identical schema dump and preserved legacy rows.
  7. Restored DB + photo root pass all 4 post-restore checks (31 migrations, `H1` match, `200`/`403` private photo bytes, 0 orphans).
  8. Verification database and temp photo directory cleaned up; all evidence hashed.
- **Actual API Routes & HTTP Status Codes:**
  - `GET /api/classes/{classId}/students` → `200 OK` (`<= 5.0 s`)
  - `POST /api/report-drafts/preview` → `200 OK` (`<= 10.0 s`)
  - `POST /api/admin/reports/drafts` → `201 Created` (`<= 10.0 s`)
  - `GET /api/reports/{id}/pdf` & `/csv` → `200 OK`
  - `GET /api/parent/students/{studentId}/photos/{photoId}/content` → `200 OK` (`Parent PA`) / `403 Forbidden` (`Parent PX`)
  - `GET /api/admin/photos/{id}/content` → `200 OK`
- **Database / State Transitions to Verify:**
  - Restored `"__EFMigrationsHistory"` = `31` rows; pre/post `ApprovedHash` identical; `0` orphan `"ServingPhotos"` metadata rows.
- **Required Evidence:** `observations.json` (`kind: "manual"`), `dataset-3y-manifest.json`, `w06-06-benchmark.json`, `sample-vn-as-approved.pdf` (plus `sample-vn-recomputed.pdf` when a recomputation artifact is present), `w06-06-restore.log`, migration parity log, and 12-story owner pack readiness checklist (`REVIEW3-ACCEPTANCE-RUNBOOK.md` §9.3).
- **Existing Automated Test Method Identities:** *(None — `tests: []` in `mapping.json`; `BackendBaselineTests` does NOT replace the 3-year staging benchmark)*
- **Test Environment:** Web / Staging + Isolated 3-Year PostgreSQL 18 & Restore Target (`staging` / documented perf host)
- **Current Execution Status:** `NOT_RUN`
- **Execution Record:** Actual Result: *(blank)* | Execution Date: *(blank)* | Tester: *(blank)* | Defect ID: *(blank)*
- **Discrepancies & Prerequisites:**
  - **`NEEDS_TEST_DATA`:** Requires 3-year synthetic dataset generation, reviewer confirmation of the proposed `30 requests` + `p95`/`max` timing statistic (`P3-B03`), and Staging backup/restore rehearsal window.

---

## Appendix A — Separate Staging Demonstration Scripts (`DS-01a/b` .. `DS-06a/b`)

> **Governance Reminder:** The 12 demonstration scripts below are **NOT** part of the 30 formal BM04 test cases (`W01-01`..`W06-06`). They are executed live on **real Staging** (`environment: "staging"`) from the frozen RC SHA and recorded separately in `observations.json` (`kind: "demo"`). Full step-by-step live scripts are maintained in [`docs/acceptance/REVIEW3-ACCEPTANCE-RUNBOOK.md`](../acceptance/REVIEW3-ACCEPTANCE-RUNBOOK.md#L328-L346).

| Demo ID | Kind | Workflow | Owner | Supporting Formal Cases | Key Staging Separation Notes |
| --- | :---: | :---: | --- | --- | --- |
| `DS-01a` | Main | WF-01 | Đạt | `W01-01`, `W01-02`, `W01-04` | `S1` (`Child CA` unlinked at start) |
| `DS-01b` | Exception | WF-01 | Đạt | `W01-01`, `W01-02`, `W01-03` | Invalid/expired OTP `400`, link reject/revoke history, Class B `403` |
| `DS-02a` | Main | WF-02 | Hùng | `W02-01`..`W02-05` | `S3` + `S2-WF04-SETTLED` (`30` portions), `100g × 30 = 3000g` |
| `DS-02b` | Exception | WF-02 | Hùng | `W02-01`, `W02-02`, `W02-05` | Missing density/macro `422`, unknown age range never `0` |
| `DS-03a` | Main | WF-03 | Nam | `W03-01`, `W03-02` | `S2-WF03-STAGING-A` (future date `D_a`, `TimeProvider.System`, no clock override; separate from isolated `W03-04`) |
| `DS-03b` | Exception | WF-03 | Nam | `W03-02`, `W03-03` | `S2-WF03-STAGING-B` (independent future date `D_b >= D_a + 2` + cancelled `D_b + 1`; requires authorized Staging worker pause) |
| `DS-04a` | Main | WF-04 | Nam | `W04-01`, `W04-03`, `W04-04` | `S2-WF04-SETTLED` (`A18->20, B10 = 30`), Kitchen ack + retry |
| `DS-04b` | Exception | WF-04 | Nam | `W04-02`, `W04-03`, `W04-04` | Concurrent review `409`, stale ack `409`, Admin ack `403`, never `48` |
| `DS-05a` | Main | WF-05 | Cường | `W05-01`, `W05-02`, `W05-05`, `W05-06` | `S3` + `S4`, real Android airplane capture/kill/relaunch/sync |
| `DS-05b` | Exception | WF-05 | Cường | `W05-03`, `W05-04`, `W05-06` | 3× retry, hash mismatch `409`, revoked/unlinked `403`, missing `400g` gap |
| `DS-06a` | Main | WF-06 | Bảo | `W06-01`, `W06-02`, `W06-04`, `W06-05` | `S3` + `S4`, Class A `1000 kcal`, PDF + CSV export, Inspector scoped read |
| `DS-06b` | Exception | WF-06 | Bảo | `W06-02`, `W06-03` | Nutrient `100->110` (`+100 kcal`), supplier-only (`0` delta + diff), Policy A `422` |
