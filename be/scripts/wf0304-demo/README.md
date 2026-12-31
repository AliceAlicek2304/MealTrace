# Hướng dẫn khởi tạo, vận hành & kiểm thử dữ liệu demo toàn trình (WF-01 .. WF-06)

Tài liệu này mô tả cách khởi tạo, reset và kiểm chứng bộ dữ liệu demo local toàn trình **WF-01 → WF-06** của **MealTrace** (từ hồ sơ niên khóa, liên kết phụ huynh, thanh tra, thực đơn đa phiên bản, điểm danh & báo vắng, chốt suất & khóa chế biến, chế biến & phục vụ thực tế, ảnh minh chứng & mẫu lưu, cho tới báo cáo tháng bất biến & tính lại đối chiếu).

---

## 1. Khóa an toàn môi trường (Fail-Closed Local Guard)

Trình khởi tạo [`Wf0304DemoSeeder.cs`](../../src/MealTrace.Infrastructure/Persistence/Wf0304DemoSeeder.cs) và script [`run-demo-seed.ps1`](./run-demo-seed.ps1) **tuyệt đối không chạm vào shared DB / staging / production**:
- Chỉ chấp nhận `Host` là loopback local: `localhost`, `127.0.0.1`, hoặc `::1`.
- Tên `Database` **bắt buộc** chứa `demo` hoặc `local` (không phân biệt hoa thường), mặc định là `mealtrace_wf0304_demo`.
- Chỉ chạy `--seed-wf0304-demo` (hoặc alias `--seed-demo`) trong môi trường `Development`.
- Không lưu mật khẩu demo mặc định trong mã nguồn hay tài liệu.

---

## 2. Cách chạy seed & reset dữ liệu

Yêu cầu: .NET 8 SDK và PostgreSQL local đang chạy (cần `psql` trên `PATH`, `$env:PG_BIN` hoặc `-PostgresBin` khi dùng cờ `-Reset`).

### Cách 1: Truyền biến môi trường hoặc nhập tương tác bảo mật
```powershell
$secret = Read-Host 'Mật khẩu tài khoản demo local (>= 8 ký tự, đủ quy tắc Identity)' -AsSecureString
$env:Seed__DemoPassword = [System.Net.NetworkCredential]::new('', $secret).Password
$secret.Dispose()

# Chạy lần đầu hoặc chạy lại (Idempotent — không nhân bản dòng)
.\be\scripts\wf0304-demo\run-demo-seed.ps1
```
*(Nếu PostgreSQL local yêu cầu mật khẩu không lưu trong `pgpass.conf`, đặt trước `$env:PGPASSWORD` hoặc truyền `-Password` khi chạy script, rồi `Remove-Item Env:Seed__DemoPassword, Env:PGPASSWORD` sau khi dùng xong.)*

### Cách 2: Reset sạch DB demo để trình diễn lại từ đầu
```powershell
.\be\scripts\wf0304-demo\run-demo-seed.ps1 -Reset
```
*(Nếu `psql` không nằm trong `PATH` hoặc thư mục cài đặt chuẩn, truyền thêm `-PostgresBin "<duong-dan-thu-muc-bin-postgres>"`.)*

### Cách 3: Nạp ảnh minh chứng thật từ thư mục local (`-DemoPhotosDir` / `Seed:DemoPhotosDir`)

Seeder hỗ trợ cấu hình thư mục ảnh thật qua `Seed:DemoPhotosDir` (env `Seed__DemoPhotosDir` hoặc tham số `-DemoPhotosDir` của `run-demo-seed.ps1`) với **3 slot ảnh riêng biệt** (định dạng `.png`, `.jpg` hoặc `.jpeg`, được kiểm định qua `PhotoMediaSanitizer`):

| Slot | Đường dẫn tìm kiếm trong `DemoPhotosDir` | Gắn vào bản ghi |
|---|---|---|
| `sample-active` | `food-samples/sample-active.{png\|jpg\|jpeg}` hoặc `sample-active.*` | `FoodSamplePhoto` của mẫu lưu active `MT-{yyMMdd}-DEMO0001` (`Lá 1`) |
| `sample-disposed` | `food-samples/sample-disposed.{png\|jpg\|jpeg}` hoặc `sample-disposed.*` | `FoodSamplePhoto` của mẫu lưu đã hủy `MT-{yyMMdd}-DEMO0002` (`Mầm 1`) |
| `serving-tray` | `serving-photos/serving-tray.{png\|jpg\|jpeg}` hoặc `serving-tray.*` | `ServingPhoto` trạng thái `APPROVED` của khay mẫu chia suất (`Lá 1` hôm qua) |

```powershell
.\be\scripts\wf0304-demo\run-demo-seed.ps1 -Reset -DemoPhotosDir "D:\MealTraceDemoPhotos"
```

- **Chống trùng/thế vai trò ảnh:** Nếu các file ảnh cấp cho 2 slot khác nhau có cùng SHA-256 (trước hoặc sau khi gỡ EXIF), hoặc ảnh hỏng định dạng, seeder sẽ từ chối ngay với thông báo lỗi rõ ràng. Tuyệt đối không lấy ảnh khay thức ăn thế cho hộp lưu mẫu hoặc ngược lại.
- **Cơ chế fallback 1×1 khi thiếu ảnh:** Nếu không truyền `DemoPhotosDir` hoặc thiếu slot nào, slot thiếu sẽ dùng ảnh PNG `1×1` tối giản theo màu riêng để API hoạt động và vượt qua kiểm tra kỹ thuật MIME/SHA-256. Tuy nhiên CLI và `WF0304_DEMO_SUMMARY` (`photos.presentationReady = false`) sẽ **in cảnh báo `[CANH BAO ANH DEMO]`** nhắc rằng ảnh `1×1` **không dùng trình diễn hội đồng**, kể cả khi chạy lại mà DB vẫn đang giữ ảnh fallback `1×1` từ lần seed trước (cần chạy `-Reset -DemoPhotosDir <thư-mục>` để nạp ảnh thật thay thế).

### Quy tắc chạy lại theo ngày (`Same-Day Idempotent` vs `Cross-Day -Reset`)

- **Vào sáng ngày demo (khuyến nghị sau `08:00 UTC+7`):** Chạy `.\be\scripts\wf0304-demo\run-demo-seed.ps1 -Reset -DemoPhotosDir "<thu-muc-anh>"` để neo toàn bộ kịch bản vào đúng ngày trình diễn và nạp ảnh thật.
- **Chạy lại trong CÙNG ngày UTC+7 (`Day D → Day D`):** An toàn và **idempotent 100%** — seeder giữ nguyên dữ liệu đã tạo, không nhân bản dòng, không ghi đè mật khẩu hay dữ liệu đang chạy.
- **Chạy lại khi ĐÃ SANG NGÀY MỚI UTC+7 (`Day D → Day D+1`):** Nếu DB hiện tại đang gắn với dữ liệu demo của một ngày anchor `today` trước đó, seeder sẽ **chặn ngay trước khi ghi DB** và yêu cầu chạy kèm **`-Reset`**. Lý do: seed nối sang ngày mới mà không reset sẽ làm phát sinh `MonthlyReport` chồng lấn (không còn diff `v1 -> v2`), nhân đôi các mã mẫu lưu `MT-{yyMMdd}-DEMO0001/0002`, và làm mất trạng thái sạch của các phiên ăn hôm nay.

> [!WARNING]
> **Lưu ý khi dùng `-Reset`:**
> - Cờ `-Reset` thực hiện **`DROP DATABASE IF EXISTS`** (ngắt mọi kết nối hiện tại) rồi tạo mới hoàn toàn CSDL mục tiêu — **mọi dữ liệu cũ trong DB đó sẽ bị xóa sạch**.
> - Mặc định script chỉ cho phép reset trực tiếp đúng DB `mealtrace_wf0304_demo`. Nếu chỉ định tên DB khác (có chứa `demo`/`local`), phải xác nhận đúng từng ký tự tên DB ở chế độ tương tác hoặc truyền `-ConfirmResetDatabase "<ten-db>"`.

### Khung giờ chạy seed & demo phù hợp (UTC+7)

- **Khung giờ vàng:** **`08:00 – 20:59 UTC+7`** *(khuyến nghị **`08:00 – 20:30 UTC+7`** để dư thời gian trình diễn trước mốc 21:00)*. Toàn bộ sự kiện seeded trong ngày `today` kết thúc tại **`07:30 UTC+7`** (`Breakfast` chốt 21:00 hôm qua, `Lunch` & `Snack` chốt `07:00` hôm nay), nên mọi mốc thời gian đều nằm trong quá khứ và `tomorrow · Breakfast` vẫn chưa chạm giờ chốt `21:00` hôm nay.
- **Nếu chạy trước `08:00 UTC+7` (`00:00 – 07:59`):** Một số bản ghi seeded trong `today` (`06:10 – 07:30 UTC+7`) nằm sau giờ hiện tại.
- **Nếu chạy sau `21:00 UTC+7` (`21:00 – 23:59`):** Đã qua giờ chốt `21:00` hôm nay của **`tomorrow · Breakfast`**:
  - `MealSettlementWorker` khi khởi chạy API sẽ **tự động chốt `tomorrow · Breakfast`**.
  - Đơn vắng `[today, tomorrow]` của `ph.khang` sẽ chia **4 phiên trễ (`today` × 3 + `tomorrow Breakfast`) / 2 phiên đúng hạn (`tomorrow Lunch`, `tomorrow Snack`)**.
  - Đơn vắng `[today, today+3]` của `ph.chi` khi sửa/hủy sau `21:00` vẫn **giữ nguyên suất vắng ở `tomorrow · Breakfast`** và chỉ cập nhật từ `tomorrow · Lunch` trở đi.

### Chạy API trỏ vào DB demo vừa seed
Đặt `ConnectionStrings__MealTrace` trỏ vào `mealtrace_wf0304_demo`, `Seed__Enabled=false` (để không trộn thêm `DevelopmentSeeder`), rồi khởi chạy `MealTrace.Api` ở môi trường `Development`.

---

## 3. Danh sách tài khoản demo (11 tài khoản)

Toàn bộ tài khoản mới dùng chung mật khẩu đã nhập qua `Seed:DemoPassword`. Chạy lại seeder sẽ không ghi đè mật khẩu tài khoản đã tồn tại.

| Vai trò | Email đăng nhập | SĐT giả lập | Họ tên | Phạm vi / Dữ liệu gắn kèm |
|---|---|---|---|---|
| `ADMIN` | `admin.wf0304@demo.mealtrace.local` | `0911000001` | Nguyễn Minh Quân | Quản trị toàn trường |
| `TEACHER` | `gv.mam@demo.mealtrace.local` | `0911000002` | Trần Thị Thu Hà | Lớp `Mầm 1 - Hoa Mai` (22 trẻ) |
| `TEACHER` | `gv.choi@demo.mealtrace.local` | `0911000003` | Lê Thị Ngọc Lan | Lớp `Chồi 1 - Hướng Dương` (24 trẻ) |
| `TEACHER` | `gv.la@demo.mealtrace.local` | `0911000004` | Phạm Thị Thanh Tâm | Lớp `Lá 1 - Sơn Ca` (21 trẻ) |
| `KITCHEN_STAFF` | `bep.wf0304@demo.mealtrace.local` | `0911000005` | Vũ Thị Hồng Hạnh | Bếp ăn bán trú |
| **Inspector** *(0 role trong `RoleNames.All`)* | `thanhtra@demo.mealtrace.local` | `0911000006` | Đoàn Thanh Tra Sở GD | `InspectorGrant` 30 ngày + `MonthlyReportInspectorScope` báo cáo 30 ngày lớp `Lá 1` |
| `PARENT` (đã liên kết) | `ph.an@demo.mealtrace.local` | `0911000011` | Nguyễn Văn Hùng | `HM-201` — Nguyễn Hoàng An (`Mầm 1`) + 1 lịch sử `APPROVED` link request |
| `PARENT` (đã liên kết) | `ph.linh@demo.mealtrace.local` | `0911000012` | Lê Thị Mai Anh | `HM-202` — Lê Bảo Linh (`Mầm 1`) |
| `PARENT` (đã liên kết 2 bé) | `ph.khang@demo.mealtrace.local` | `0911000013` | Phạm Quốc Dũng | `HD-201` Phạm Khôi Nguyên (`Chồi 1`) & `SC-201` Phạm Gia Bảo (`Lá 1`) |
| `PARENT` (đã liên kết) | `ph.chi@demo.mealtrace.local` | `0911000014` | Hoàng Thị Thanh Vân | `HM-203` — Hoàng Minh Chi (`Mầm 1`) |
| `PARENT` (**chưa liên kết**) | `ph.moi@demo.mealtrace.local` | `0911000015` | Trần Văn Bình | **0 liên kết active**; 2 `PENDING` `ParentLinkRequest` (`HM-205` `FATHER`, `HD-208` `GUARDIAN`) |

---

## 4. Bản đồ dữ liệu khởi tạo theo từng phân hệ (WF-01 .. WF-06)

### WF-01 — Hồ sơ trường, lớp & liên kết
- **Niên khóa & Lịch ăn:** `2026-2027` (`[today - 90 .. today + 180]`), `WeekdayMask = 127`, `["Breakfast","Lunch","Snack"]`.
- **3 Lớp học & 67 Trẻ:** `Mầm 1 - Hoa Mai` (`22` trẻ `HM-201..HM-222`), `Chồi 1 - Hướng Dương` (`24` trẻ `HD-201..HD-224`), `Lá 1 - Sơn Ca` (`21` trẻ `SC-201..SC-221`), ghi danh hiệu lực từ đầu năm học.

### WF-02 — Nguyên liệu, định mức VDD, nhiều NCC/lô, công thức & thực đơn
- **8 Nguyên liệu** có đủ kcal/protein/fat/carb/edibleFraction/giá:
  - `Thịt nạc thăn` (`g`), `Gạo tẻ thơm` (`g`, có **v1** 345 kcal -> **v2** 360 kcal sau duyệt báo cáo `Lá 1`), `Thịt ức gà ta` (`g`), `Trứng gà ta` (`g`), `Rau ngót tươi` (`g`), `Bí đỏ hồ lô` (`g`), `Cà rốt Đà Lạt` (`g`), `Sữa tươi tiệt trùng không đường` (`ml`, `GramsPerMl = 1.03`).
- **`NutrientReferenceRanges`:** Nhóm tuổi `"3-5 tuổi"` & `"1-3 tuổi"` (cả `perMeal` cho `Lunch` và `daily`).
- **3 Nhà cung cấp:** `HTX Thực phẩm Xanh Minh Tâm` (**v1** -> **v2** `HTX Thực phẩm Xanh Minh Tâm (VietGAP 2026)`), `Công ty Thực phẩm Sạch An Phú`, `Trang trại Nông sản Sạch Đồng Nai`.
- **Nhiều lô/nguồn (`IngredientSourceEntryVersions`):**
  - `Thịt nạc thăn`: **3 lô** từ 2 NCC (`PNK-THIT-MINHTAM-01` / `LOT-THIT-2026A`, `PNK-THIT-ANPHU-01` / `LOT-THIT-2026B`, `PNK-THIT-ANPHU-02` / `LOT-THIT-2026C`).
  - `Gạo tẻ thơm`: **2 lô** từ 2 NCC (`PNK-GAO-01` / `LOT-GAO-2026A` Minh Tâm, `PNK-GAO-02` / `LOT-GAO-2026B` Đồng Nai).
  - Các lô đầy đủ cho 6 nguyên liệu còn lại (`PNK-GA-01`, `PNK-TRUNG-01`, `PNK-RAUNGOT-01`, `PNK-BIDO-01`, `PNK-CAROT-01`, `PNK-SUA-01`).
- **7 Công thức & Trạng thái Thực đơn:**
  - `Cháo thịt bằm rau củ`, `Cơm thịt kho trứng`, `Canh rau ngót thịt bằm`, `Cơm gà xé phay`, `Canh bí đỏ thịt bằm`, `Thịt rim mặn ngọt`, `Sữa tươi buổi xế`.
  - `[today - 30 .. today - 1] Lunch` + `yesterday Breakfast` + `today` (3 bữa) + `today + 1` (3 bữa) + `today + 2` (3 bữa) + `today + 3 Breakfast/Snack`: **`PUBLISHED`**.
  - `today + 3 Lunch`: **`APPROVED` (chưa công bố)** — sẵn sàng cho Admin bấm Publish.
  - `today + 4 Lunch`: **`DRAFT`**.

### WF-03 & WF-04 — Phiên ăn hôm nay (`Today`)
- **Báo vắng & Ngoại lệ:** Đúng hạn (`HM-201`, `HD-202`, `HD-203`, `HD-207`, `SC-202`), báo trễ (`HM-202` 06:30, `HD-204` 06:40), nhiều ngày (`HM-203` `[today..today+3]`), đã hủy trước chốt (`SC-203` `CancelledAt != null`), giáo viên khôi phục ăn trước chốt 07:00 (`HM-201` `MealRegistration` trên `Today Lunch` & `Today Snack`), điểm danh vắng không báo (`HM-204`), đi muộn (`HM-206`).
- **`Today · Breakfast` (Showpiece đa lớp + "Cần xác nhận lại"):**
  - `v1` chốt lúc `yesterday 21:05` (`20/21/20`) → Bếp xác nhận `T1` (`06:10`) → `Mầm 1` khóa chế biến trên `T1` (`06:15`, có `REJECTED` `HM-205` & `EXPIRED` `HM-202`, chặn `8A`) → `Lá 1` có `CookingPreparation rev=1` & `Serving v1` (`20/19`, **0 FoodSamples & 0 ServingPhotos** để Mobile chụp ngay) → `Chồi 1` duyệt `HD-204` (`06:20`, `Chồi 1 v2 = 20`, đẩy snapshot token sang `T2`) + `1 PENDING` (`HD-205`).
  - Trạng thái bếp trên `Today Breakfast`: **`isAcknowledged = false`, `lastAcknowledgedAt != null` ("Cần xác nhận lại")**.
- **`Today · Lunch` (Đường băng sạch 20/20/20 cho WF-05):**
  - Cả 3 lớp đều chốt `20` suất, Bếp **đã xác nhận** (`07:15`), **0 lock, 0 preparation, 0 serving, 0 pending, 0 sample**.
- **`Today · Snack` (Sạch cho bài test #51 `PENDING_AMENDMENTS_CHANGED`):**
  - Cả 3 lớp đều chốt `20` suất, Bếp **đã xác nhận** (`07:20`), **0 lock, 0 preparation, 0 serving**, có đúng **2 phiếu `PENDING` trên `Lá 1`** (`SC-204`, `SC-205`).

### WF-05 & WF-06 — Lịch sử 30 ngày (`[today - 30 .. today - 1]`) & Báo cáo tháng
- **`Lá 1` & `Mầm 1` (`30/30` ngày `Lunch`):** Đầy đủ `CookingPreparation` + `Serving v1` (`COMPLETE`):
  - `Yesterday · Lunch · Lá 1`: Đổi món `Canh rau ngót thịt bằm` → `Canh bí đỏ thịt bằm`, chia nguồn `Thịt nạc thăn` qua 2 NCC (`Minh Tâm` + `An Phú`), **Active `FoodSample`** (`MT-{yyMMdd}-DEMO0001`) và **Approved `ServingPhoto`** (nạp từ slot `sample-active` và `serving-tray` trong `-DemoPhotosDir` định dạng `.png`/`.jpg`/`.jpeg`; nếu không cấu hình `-DemoPhotosDir` sẽ dùng placeholder `1×1` PNG kèm cảnh báo `[CANH BAO ANH DEMO]` và `presentationReady = false`).
  - `Yesterday · Lunch · Mầm 1`: Chia nguồn `Gạo tẻ thơm` qua 2 lô (`PNK-GAO-01` + `PNK-GAO-02`), **Disposed `FoodSample`** (`MT-{yyMMdd}-DEMO0002`, kèm lý do hủy mẫu và ảnh từ slot `sample-disposed` hoặc placeholder `1×1` PNG kèm cảnh báo `[CANH BAO ANH DEMO]` nếu thiếu `-DemoPhotosDir`).
- **`Chồi 1` (`29/30` hoàn chỉnh + 1 ngày thiếu nguồn):** `today - 2 · Lunch` có `CookingPreparation` & `Serving v1` ghi nhận **thiếu nguồn `300g` `Thịt nạc thăn`** (`MissingQuantity = 300`, `MissingReason`).
- **3 Trạng thái Báo cáo tháng (WF-06):**
  1. `Lá 1` (`[today - 30 .. today - 1]`, `Lunch`): Đã **APPROVED** khi `Gạo tẻ thơm v1` & `HTX Minh Tâm v1` đang hiệu lực → đã cấp `MonthlyReportInspectorScope` cho `thanhtra` → đã nâng cấp `Gạo tẻ thơm v2` & `HTX Minh Tâm v2` → đã tạo sẵn **1 `MonthlyReportRecomputation`** cho thấy chênh lệch dinh dưỡng/NCC trong khi `as-approved` giữ nguyên bất biến.
  2. `Chồi 1` (`[today - 7 .. today - 1]`, `Lunch`): Đã tạo **`DRAFT` (`INCOMPLETE`)** do thiếu nguồn ở `today - 2`.
  3. `Mầm 1` (`[today - 30 .. today - 1]`, `Lunch`): **Chưa tạo dòng `MonthlyReport`** nào để Admin tự tạo → xem trước → duyệt → cấp thanh tra → tính lại → xuất PDF/CSV từ đầu.

---

## 5. Ma trận Kiểm chứng (Input vs Expected Result Matrix cho Bảo)

| STT | Luồng / Kịch bản | Tài khoản / Đầu vào cụ thể | Kết quả mong đợi (Expected Result) |
|---|---|---|---|
| 1 | **WF-01 Liên kết phụ huynh chờ duyệt** | Đăng nhập `ph.moi` → `GET /api/parent/link-requests`; đăng nhập `admin.wf0304` hoặc `gv.mam` → `GET /api/student-link-requests?status=PENDING` | `ph.moi` chưa có học sinh ở `/api/parent/students` (`[]`), có 2 yêu cầu `PENDING` (`HM-205`, `HD-208`). `admin` duyệt được `HM-205` và thấy lịch sử `APPROVED` của `ph.an` (`HM-201`). |
| 2 | **WF-01 Thanh tra biệt lập vai trò** | Đăng nhập `thanhtra` → `GET /api/auth/me` & `GET /api/reports/{la1ReportId}?view=as-approved` | `roles = []`, `inspectorAccessUntil != null`; đọc/tải PDF/CSV báo cáo `Lá 1` HTTP `200`, nhưng gọi `/api/admin/reports` hoặc `/api/kitchen/...` bị `403 Forbidden`. |
| 3 | **WF-02 Thực đơn Approved chưa Publish** | Đăng nhập `admin.wf0304` → mở thực đơn `today + 3 · Lunch`; đăng nhập `ph.an` → xem thực đơn `today..today+4` | Admin thấy `today + 3 · Lunch` ở trạng thái `approved` (có thể bấm Publish) và `today + 4 · Lunch` là `draft`; Phụ huynh chỉ thấy các thực đơn `published`, không thấy `today + 3/4 · Lunch`. |
| 4 | **WF-03 Báo vắng nhiều ngày & Hủy/Sửa** | `ph.khang` gửi `POST /api/parent/absences` cho `HD-201` khoảng `[today, tomorrow]`; `ph.chi` sửa/hủy đơn `[today, today+3]` của `HM-203` | `ph.khang` thấy `affectedSessions` tách rõ `LATE_AFTER_CUTOFF` (hôm nay) và `APPLIED_BEFORE_CUTOFF` (ngày mai, nếu chạy trong `08:00–20:59`). `ph.chi` thấy thay đổi được áp dụng sạch cho các phiên chưa chốt. |
| 5 | **WF-03 Điểm danh đối chiếu 3 loại lệch** | `gv.mam` mở điểm danh hôm nay lớp `Mầm 1` (`GET /api/teacher/attendance`) | `HM-201`: `PRESENT_WITHOUT_PORTION` (Breakfast), `HM-202`: `PARTIAL_LATE` + `ABSENT_LATE_REPORT_HAS_PORTION`, `HM-204`: `ABSENT_UNREPORTED_HAS_PORTION`, `HM-206`: `LATE`. |
| 6 | **WF-04 Rào chắn 8A & "Cần xác nhận lại"** | `bep.wf0304` xem `Today Breakfast`; `admin.wf0304` thử tạo điều chỉnh ở `Mầm 1 Today Breakfast`, `Lá 1 Today Breakfast`, `Lá 1 Yesterday Lunch` | `Today Breakfast` hiện `isAcknowledged = false`, `lastAcknowledgedAt != null` ("Cần xác nhận lại"). Admin tạo điều chỉnh nhận `409 KITCHEN_PREPARATION_LOCKED` (`Mầm 1`), `409 SERVING_ALREADY_RECORDED` (`Lá 1`), `409 REPORT_PERIOD_LOCKED` (`Lá 1 hôm qua`). |
| 7 | **WF-04 Khóa khi đổi 1 trong 2 phiếu chờ (#51)** | Trên `Today Snack` (`Lá 1` đang có 2 `PENDING`: `SC-204`, `SC-205`): Bếp gọi `preparation-lock` không confirm → Admin xử lý `SC-204`, GV thêm `SC-206` → Bếp gửi confirm theo list cũ `[SC-204, SC-205]` | Lần 1 trả `409 PENDING_AMENDMENTS_EXIST` (`pendingCount = 2`); sau khi đổi phiếu giữ nguyên count = 2, lần 2 trả `409 PENDING_AMENDMENTS_CHANGED` (`pendingCount = 2`); tải lại lấy đúng ID mới `[SC-205, SC-206]` và confirm thì khóa thành công & 2 phiếu chuyển `EXPIRED`. |
| 8 | **WF-05 Đường băng sạch `Today Lunch` (20/20/20) & Mobile mẫu `Today Breakfast`** | Bếp trên `Today Lunch`: lưu `CookingPreparation` + `Serving` (`Mầm 1`: `20/19`, `Chồi 1`: `20/0`, `Lá 1`: `20/21` kèm lý do); Mobile trên `Today Breakfast Lá 1`: tạo `FoodSample` + upload `ServingPhoto` | `Today Lunch` ghi nhận cả 3 kịch bản chênh lệch & pha loãng `20/19`, `20/0`, `20/21` thành công HTTP `201`. `Today Breakfast Lá 1` đang có `0` mẫu & `0` ảnh nên Mobile upload ngay không trùng dữ liệu. |
| 9 | **WF-05 Mẫu lưu & Ảnh minh chứng lịch sử** | Bếp gọi `GET /api/kitchen/food-samples` (`MT-{yyMMdd}-DEMO0001` & `0002`) và tải ảnh; `ph.khang` gọi `GET /api/parent/students/{SC-201}/photos` | `DEMO0001` trạng thái active (`disposedAt = null`), `DEMO0002` trạng thái đã hủy (`disposedAt != null`, có `disposalReason`); ảnh mẫu & ảnh khay chia suất trả `HTTP 200` đúng `Content-Type` (`image/png` hoặc `image/jpeg` tùy file đã nạp qua `-DemoPhotosDir`) khớp `ServedSha256`; nếu không truyền `-DemoPhotosDir` thì trả `HTTP 200 image/png` (placeholder `1×1`) kèm cảnh báo không dùng trình diễn hội đồng. |
| 10 | **WF-06 Báo cáo bất biến, Tính lại & Chặn thiếu nguồn 422** | Admin/Thanh tra đọc `Lá 1` report (`view=as-approved` vs `view=recomputed&artifactId=...`); Admin bấm Duyệt bản nháp `Chồi 1` (`[today-7..today-1]`); Admin tạo mới & duyệt báo cáo `Mầm 1` (`[today-30..today-1]`) | `Lá 1` `as-approved` giữ nguyên `v1` bất biến, `recomputed` hiển thị chênh lệch `NutrientDeltas` (`Gạo tẻ thơm v2`) và `SUPPLIER_NAME` (`HTX Minh Tâm v2`). Duyệt `Chồi 1` bị chặn **`422 REPORT_SOURCE_INCOMPLETE`** do thiếu `300g` thịt ở `today - 2`. `Mầm 1` đủ 30 ngày cho phép tạo → duyệt → cấp thanh tra → xuất PDF/CSV trơn tru. |
