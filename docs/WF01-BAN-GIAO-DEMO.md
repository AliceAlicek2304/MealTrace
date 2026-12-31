# Bàn giao WF-01 — Lớp, trẻ và liên kết phụ huynh

## Phạm vi và nguồn kiểm tra

- Nhánh `fix/wf01-guardian-student-profile`.
- SHA source đã chạy demo `b8ffdba538711e7ebeca71dc55eff1e032aba63b`.
- SHA `origin/main` khi đối chiếu `2804cfc7bebde391d35e429112ca574ae9883a4f`.
- Demo dùng Web và API thật với PostgreSQL riêng, dữ liệu giả lập. Không kết nối hoặc thay đổi DB chung. Schema được tạo trên cluster thử nghiệm mới bằng EnsureCreated, không chạy migration.
- Không thay đổi API, model hoặc phân quyền. Đề xuất danh bạ người bảo trợ cần Bảo duyệt trước khi triển khai.

## Lỗi trước và sau

| Trước | Sau / giới hạn |
|---|---|
| Tạo lớp chưa chọn niên khóa phù hợp, thiếu trạng thái khi tải năm học | Mặc định năm đang diễn ra hoặc năm sắp tới gần nhất có cấu hình. Chặn khi đang tải, lỗi hoặc chưa có năm hợp lệ và hiển thị hướng dẫn. |
| Hồ sơ trẻ chưa hiển thị trạng thái yêu cầu liên kết cạnh thông tin tài khoản | Hiển thị tài khoản đang liên kết và các yêu cầu gần đây lấy từ API review; tối đa 100 yêu cầu mới nhất của lớp. Đây vẫn chưa phải danh bạ người bảo trợ độc lập. |
| SĐT Excel dễ bị hiểu là được lưu; lỗi trùng khó nhận ra | Ghi rõ SĐT chỉ xem trước/đối chiếu và không được lưu; lỗi API có nội dung trùng được gắn nhãn “Dữ liệu trùng”. Muốn lưu người liên hệ độc lập cần contract và schema được duyệt. |
| Chưa có bằng chứng chạy trực tiếp cho các ca WF-01 | Đã chạy các ca dưới đây trên API và PostgreSQL riêng. |

## Demo và giới hạn

| Ca | Kết quả |
|---|---|
| Tạo trẻ khi chưa có tài khoản phụ huynh | Web lưu thành công, hiển thị chưa liên kết. |
| Phụ huynh gửi yêu cầu, nhà trường duyệt | Web hiển thị đã duyệt. |
| Từ chối và thu hồi | Web từ chối yêu cầu khác và thu hồi liên kết đã duyệt. |
| Truy cập trẻ khác | API báo vắng trả 403; sau thu hồi danh sách của phụ huynh có 0 trẻ. |
| Nhập Excel có và không có SĐT | Hai tệp XLSX giả lập xem trước và xác nhận qua API, mỗi tệp tạo 1 trẻ. Chưa thử chọn tệp bằng trình duyệt. |
| Chuyển lớp | Web lưu chuyển lớp A sang B theo ngày hiệu lực và hiển thị hai khoảng ghi danh. Chưa xác minh trực tiếp ảnh hưởng lên điểm danh và báo cáo tháng lịch sử. |

Chưa hỗ trợ danh bạ người bảo trợ chưa có tài khoản, liên hệ chính/phụ độc lập hoặc lưu SĐT từ Excel. Không tự cấp quyền vì trùng SĐT hoặc email. Lọc trẻ theo toàn bộ lịch sử niên khóa cần contract riêng.

## Build và kiểm thử

- `npm run build` tại fe: đạt.
- `npm test` tại fe: 33/33 tệp, 197/197 test đạt.
- `dotnet build be/src/MealTrace.Api/MealTrace.Api.csproj -c Release`: đạt, 0 lỗi, 0 cảnh báo.
- `dotnet test` với bộ lọc ParentLinkTests, StudentImport, StudentEnrollment: 42 đạt, 0 lỗi, 6 bỏ qua. Các test PostgreSQL chuyên biệt cần MEALTRACE_TEST_CONNECTION, chưa chạy.
- Kết quả trên SHA source demo nêu đầu tài liệu. Commit bổ sung biên bản không thay đổi code chạy.

### Cập nhật FE sau SHA demo

- Kết quả demo và test ở các mục trên thuộc SHA `b8ffdba538711e7ebeca71dc55eff1e032aba63b`. Branch sau đó có các commit `562ef93` và `3890ff6`; không dùng số liệu test lịch sử để khẳng định các thay đổi mới đã được test lại.
- Working tree hiện có sửa FE ở `StudentDirectory.tsx`, `StudentImportForm.tsx`, `clay.css` và `style.css`. Các sửa đổi chỉ dùng API hiện có, không đổi API, model hoặc phân quyền.
- `npm run build` đã chạy lại trên working tree có các sửa đổi FE và đạt. `git diff --check` đạt. FE tests chưa chạy lại sau các sửa đổi này.
- Trước khi push, cần chạy FE tests trên đúng working tree cuối và cập nhật SHA sau commit. Không đánh dấu test cũ là kết quả của SHA mới.

## Phạm vi file

So với origin/main
- docs/WF01-AUDIT-NGUOI-BAO-TRO.md
- docs/WF01-BAN-GIAO-DEMO.md
- fe/src/clay.css
- fe/src/features/workflow/ClassesPage.tsx
- fe/src/features/workflow/ClassesPage.test.tsx
- fe/src/features/workflow/StudentDirectory.tsx
- fe/src/features/workflow/StudentDirectory.test.tsx
- fe/src/features/workflow/StudentImportForm.tsx
- fe/src/style.css
- fe/src/features/workflow/preferredSchoolYear.ts
- fe/src/features/workflow/preferredSchoolYear.test.ts

## Kịch bản trình bày 3–5 phút

1. Quản lý mở Lớp và trẻ, chọn niên khóa và tạo trẻ khi chưa có tài khoản phụ huynh. Khoảng 40 giây.
2. Phụ huynh gửi yêu cầu liên kết. Quản lý đối chiếu và duyệt. Khoảng 60 giây.
3. Từ chối một yêu cầu khác, thu hồi liên kết đã duyệt và giải thích kết quả kiểm tra quyền 403. Khoảng 60 giây.
4. Giới thiệu hai tệp Excel có và không có SĐT, lưu ý SĐT chỉ để đối chiếu. Khoảng 50 giây.
5. Chuyển lớp theo ngày hiệu lực và mở lịch sử ghi danh. Khoảng 40 giây.

Ảnh đã hiển thị trong phiên demo. Chưa lưu ảnh hoặc video thành tệp bàn giao riêng.
