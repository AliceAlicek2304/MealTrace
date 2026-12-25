# Hướng dẫn khởi tạo & reset dữ liệu demo local WF-03 / WF-04 & Serving

Tài liệu này mô tả cách khởi tạo bộ dữ liệu mẫu local phục vụ kiểm thử và trình diễn trực tiếp luồng **WF-03** (Phụ huynh báo vắng trước/sau giờ chốt, Giáo viên điểm danh đối chiếu), **WF-04** (Điều chỉnh suất sau chốt, khóa chế biến, phiếu hết hạn `EXPIRED` vs từ chối `REJECTED`, rào chắn `8A`) và **Serving v1/v2** (Bếp ghi nhận khẩu phần thực tế & đối soát báo cáo).

## 1. Khóa an toàn môi trường (Fail-Closed Local Guard)

Trình khởi tạo [`Wf0304DemoSeeder.cs`](../../src/MealTrace.Infrastructure/Persistence/Wf0304DemoSeeder.cs) và script [`run-demo-seed.ps1`](./run-demo-seed.ps1) **tuyệt đối không chạm vào shared DB / staging / production**:
- Chỉ chấp nhận `Host` là loopback local: `localhost`, `127.0.0.1`, hoặc `::1`.
- Tên `Database` **bắt buộc** chứa `demo` hoặc `local` (không phân biệt hoa thường), mặc định là `mealtrace_wf0304_demo`.
- Chỉ chạy `--seed-wf0304-demo` trong môi trường `Development`; nếu cấu hình trỏ tới host từ xa, multi-host hoặc DB không chứa `demo`/`local`, tiến trình sẽ dừng ngay lập tức trước khi mở kết nối CSDL.

## 2. Cách chạy seed & reset dữ liệu

Yêu cầu: .NET 8 SDK và PostgreSQL local đang chạy (chỉ cần thêm `psql` trên `PATH`, `$env:PG_BIN` hoặc `-PostgresBin` khi dùng cờ `-Reset`).

Trước khi chạy, nhập mật khẩu riêng cho tài khoản demo, tối thiểu 8 ký tự và đáp ứng quy tắc Identity. Sau khi dùng xong, chạy `Remove-Item Env:Seed__DemoPassword` để xóa biến khỏi phiên hiện tại.

```powershell
$secret = Read-Host 'Mật khẩu tài khoản demo local' -AsSecureString
$env:Seed__DemoPassword = [System.Net.NetworkCredential]::new('', $secret).Password
$secret.Dispose()
```

### Chạy lần đầu hoặc chạy lại (Idempotent — không nhân bản dòng)
```powershell
.\be\scripts\wf0304-demo\run-demo-seed.ps1 -Password "<mat-khau-postgres-local>"
```

### Reset sạch DB demo để trình diễn lại từ đầu
```powershell
.\be\scripts\wf0304-demo\run-demo-seed.ps1 -Password "<mat-khau-postgres-local>" -Reset
```
*(Nếu `psql` không nằm trong `PATH` hoặc thư mục cài đặt chuẩn, truyền thêm `-PostgresBin "<duong-dan-thu-muc-bin-postgres>"`.)*

> [!WARNING]
> **Cảnh báo quan trọng khi dùng `-Reset`:**
> - Cờ `-Reset` sẽ thực hiện **`DROP DATABASE IF EXISTS`** (ngắt mọi kết nối hiện tại) rồi tạo mới hoàn toàn CSDL mục tiêu từ đầu — **mọi dữ liệu cũ trong DB đó sẽ bị xóa sạch**.
> - Mặc định script **chỉ cho phép reset trực tiếp đúng DB `mealtrace_wf0304_demo`**.
> - Nếu chỉ định tên DB khác (dù có chứa `demo`/`local`, ví dụ `mealtrace_other_demo`), script bắt buộc phải **nhập xác nhận chính xác từng ký tự tên DB** ở chế độ tương tác, hoặc truyền thêm **`-ConfirmResetDatabase "<ten-db>"`** ở chế độ dòng lệnh/tự động. Nếu nhập sai hoặc thiếu tham số xác nhận khi chạy không tương tác, script sẽ hủy ngay trước khi chạm vào PostgreSQL.

### Khung giờ chạy seed & demo phù hợp (UTC+7)

- **Khung giờ vàng:** **`08:00 – 20:59 UTC+7`** *(khuyến nghị **`08:00 – 20:30 UTC+7`** để có dư thời gian trình diễn trước mốc 21:00)*. Toàn bộ các mốc dữ liệu seeded trong ngày `today` kết thúc tại **`07:35 UTC+7`** nên đều nằm trong quá khứ: `today · Breakfast` và `today · Lunch` đã qua giờ chốt/đã chốt suất, trong khi `tomorrow · Breakfast` vẫn chưa chạm giờ chốt `21:00` hôm nay.
- **Nếu chạy trước `08:00 UTC+7` (`00:00 – 07:59`):** Một số bản ghi seeded trong `today` (`06:10 – 07:35 UTC+7`, mốc chốt trưa `07:00`) nằm sau giờ hiện tại, có thể gây lệch khi kiểm thử theo đồng hồ thời gian thực.
- **Nếu chạy sau `21:00 UTC+7` (`21:00 – 23:59`):** Đã qua giờ chốt `21:00` hôm nay của **`tomorrow · Bữa sáng`**:
  - Khi khởi chạy API, `MealSettlementWorker` sẽ **tự động chốt `tomorrow · Bữa sáng`**.
  - Đơn vắng nhiều ngày `[today, tomorrow]` của `ph.khang` sẽ cho kết quả **3 phiên trễ (`today Breakfast`, `today Lunch`, `tomorrow Breakfast`) / 2 phiên đúng hạn (`tomorrow Lunch`, `tomorrow Snack`)** thay vì `2 trễ / 3 đúng hạn`.
  - Đơn vắng `[today, today+3]` của `ph.chi` (được seed trước `21:00`) nếu sửa hoặc hủy sau `21:00` sẽ **giữ nguyên suất vắng ở `tomorrow · Bữa sáng`** và chỉ áp dụng thay đổi từ `tomorrow · Bữa trưa` trở đi.
  - **Cách chuyển hướng khi demo buổi tối (`> 21:00`):** Với `ph.khang`, chọn khoảng **`[today + 1, today + 2]`** (trễ `tomorrow Breakfast`, đúng hạn `tomorrow Lunch/Snack` + cả 3 bữa `today + 2`) hoặc **`[today + 2, today + 3]`** (nếu đã tạo phiên hoặc muốn thấy `dayAfterTomorrow Breakfast` đúng hạn trước `21:00` ngày mai). Với trường hợp `ph.chi`, có thể dùng chính kịch bản sau `21:00` để minh họa cơ chế bảo vệ chốt suất `tomorrow · Bữa sáng` khi phụ huynh sửa/hủy muộn.

### Chạy API trỏ vào DB demo vừa seed
Đặt biến môi trường `ConnectionStrings__MealTrace` trỏ vào `mealtrace_wf0304_demo` (và `Seed__Enabled=false` để không trộn thêm dữ liệu `DevelopmentSeeder` mặc định) rồi khởi chạy `MealTrace.Api`.

## 3. Danh sách tài khoản demo

Tài khoản mới dùng mật khẩu demo đã nhập ở mục 2. Chạy lại seed không đổi mật khẩu tài khoản đã tồn tại.

| Vai trò | Email đăng nhập | SĐT giả lập | Họ tên | Phạm vi / Liên kết con |
|---|---|---|---|---|
| `ADMIN` | `admin.wf0304@demo.mealtrace.local` | `0911000001` | Nguyễn Minh Quân | Quản trị toàn trường |
| `TEACHER` | `gv.mam@demo.mealtrace.local` | `0911000002` | Trần Thị Thu Hà | Lớp `Mầm 1 - Hoa Mai` (22 trẻ) |
| `TEACHER` | `gv.choi@demo.mealtrace.local` | `0911000003` | Lê Thị Ngọc Lan | Lớp `Chồi 1 - Hướng Dương` (24 trẻ) |
| `TEACHER` | `gv.la@demo.mealtrace.local` | `0911000004` | Phạm Thị Thanh Tâm | Lớp `Lá 1 - Sơn Ca` (21 trẻ) |
| `KITCHEN_STAFF` | `bep.wf0304@demo.mealtrace.local` | `0911000005` | Vũ Thị Hồng Hạnh | Bếp ăn bán trú |
| `PARENT` | `ph.an@demo.mealtrace.local` | `0911000011` | Nguyễn Văn Hùng | `HM-201` — Nguyễn Hoàng An (`Mầm 1`) |
| `PARENT` | `ph.linh@demo.mealtrace.local` | `0911000012` | Lê Thị Mai Anh | `HM-202` — Lê Bảo Linh (`Mầm 1`) |
| `PARENT` | `ph.khang@demo.mealtrace.local` | `0911000013` | Phạm Quốc Dũng | 2 con: `HD-201` Phạm Khôi Nguyên (`Chồi 1`) & `SC-201` Phạm Gia Bảo (`Lá 1`) |
| `PARENT` | `ph.chi@demo.mealtrace.local` | `0911000014` | Hoàng Thị Thanh Vân | `HM-203` — Hoàng Minh Chi (`Mầm 1`) |

## 4. Bản đồ dữ liệu khởi tạo ban đầu

- **Niên khóa & Lịch ăn:** `2026-2027` (`today - 60` đến `today + 180`), tổng **67 trẻ** (`Mầm 1`: `22` trẻ `HM-201..HM-222`, `Chồi 1`: `24` trẻ `HD-201..HD-224`, `Lá 1`: `21` trẻ `SC-201..SC-221`), ghi danh hiệu lực từ đầu năm học.
- **Kho & Công thức Bếp:** 2 nguyên liệu đủ thông tin dinh dưỡng (`Thịt nạc thăn`, `Gạo tẻ thơm`), nhà cung cấp `HTX Thực phẩm Xanh Minh Tâm`, 2 phiếu nhập `500.000g` (`today - 2`), 4 công thức (`Cháo thịt bằm rau củ`, `Cơm thịt kho trứng`, `Canh rau ngót thịt bằm`, `Thịt rim mặn ngọt`) kèm thực đơn đã công bố cho mọi phiên.
- **Phiên 1 — `today · Breakfast` (Showpiece đa lớp WF-03/04):**
  - `Mầm 1` (`20` suất chốt): có đủ 3 loại chênh lệch điểm danh (`HM-201` *Có mặt · thiếu suất*, `HM-202` *Vắng báo trễ 06:30 · còn suất*, `HM-204` *Vắng không báo · còn suất*); có 1 phiếu điều chỉnh `REJECTED` và 1 phiếu `EXPIRED`; **đã khóa chế biến** (`KitchenPreparationLock`), chưa ghi `Serving`.
  - `Chồi 1` (`21 → 20` suất): có 1 phiếu `APPROVED` (tạo v2) và 1 phiếu `PENDING` đang chờ Admin duyệt (`pendingAmendmentCount = 1`); chưa khóa chế biến, chưa ghi `Serving`.
  - `Lá 1` (`20` suất): **đã ghi `Serving v1`** (`20` nấu / `19` phục vụ) để minh họa khóa `SERVING_ALREADY_RECORDED`.
- **Phiên 2 — `today · Lunch` (Đường băng sạch 20/20/20 cho phần Serving):**
  - Cả 3 lớp đều chốt đúng **`20` suất** (`Mầm 1`: 22 − 2, `Chồi 1`: 24 − 4, `Lá 1`: 21 − 1), Bếp đã xác nhận tiếp nhận (`SnapshotToken` hợp lệ), **chưa khóa chế biến, chưa ghi `Serving`, không còn phiếu `PENDING`**.
- **Phiên 3 — `today + 1` & `today + 2` (`Breakfast`, `Lunch`, `Snack`):** Chưa chốt suất, thực đơn đã công bố sẵn sàng cho Phụ huynh báo vắng trước/sau giờ chốt.
- **Phiên 4 — `yesterday · Lunch`:** Đã ghi `Serving v1` cho `Lá 1` (`20/20`) và đã duyệt `MonthlyReport` (`State = APPROVED` cho `[Lá 1]`, `["Lunch"]`) để minh họa khóa kỳ báo cáo `REPORT_PERIOD_LOCKED`.

## 5. Kịch bản trình diễn gợi ý cho Hội đồng

1. **Phụ huynh (`ph.khang` / `ph.chi`):**
   - Đăng nhập `ph.khang` xem 2 bé (`Phạm Khôi Nguyên` và `Phạm Gia Bảo`), tạo báo vắng `[today, today + 1]` cho `Phạm Khôi Nguyên` để thấy `affectedSessions[]` tách rõ `LATE_AFTER_CUTOFF` (hôm nay) và `APPLIED_BEFORE_CUTOFF` (ngày mai).
   - Đăng nhập `ph.chi` sửa hoặc hủy đơn vắng nhiều ngày `[today, today + 3]` của `Hoàng Minh Chi`.
2. **Giáo viên (`gv.mam`):**
   - Mở điểm danh hôm nay lớp `Mầm 1`: đối chiếu trực quan `Có mặt · thiếu suất` (`HM-201`), `Vắng báo trễ · còn suất` (`HM-202` — `PARTIAL_LATE`), và `Vắng không báo · còn suất` (`HM-204`).
   - Vào điều chỉnh suất `today · Breakfast` của `Mầm 1` thấy trạng thái khóa chế biến (`canRequest = false`) cùng lịch sử `REJECTED` vs `EXPIRED`.
3. **Admin (`admin.wf0304`):**
   - Mở màn hình Workflow thấy `today · Breakfast` hiển thị `pendingAmendmentCount = 1`; duyệt/từ chối phiếu `PENDING` của `Chồi 1` (`HD-205`).
   - Thử tạo/duyệt điều chỉnh ở `Lá 1 today Breakfast` (`SERVING_ALREADY_RECORDED`), `Mầm 1 today Breakfast` (`KITCHEN_PREPARATION_LOCKED`), và `Lá 1 yesterday Lunch` (`REPORT_PERIOD_LOCKED`) để xác nhận rào chắn `8A`.
4. **Bếp (`bep.wf0304`) — Phần ghi nhận Serving đa lớp trên `today · Lunch` (`20/20/20`):**
   - `Mầm 1 - Hoa Mai`: ghi nhận nấu **`20`** suất, phục vụ **`19`** suất (kèm lý do chênh lệch).
   - `Chồi 1 - Hướng Dương`: ghi nhận nấu **`20`** suất, phục vụ **`0`** suất (kèm lý do chênh lệch).
   - `Lá 1 - Sơn Ca`: ghi nhận nấu **`20`** suất, phục vụ **`21`** suất (kèm lý do vượt định mức để minh họa cảnh báo pha loãng khẩu phần).
