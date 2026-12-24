# MealTrace · Kế hoạch sau phản biện

Mốc kiểm tra ngày 24/12/2026. Đối chiếu mã nguồn trên Git, chưa xác nhận trạng thái triển khai của máy chủ hay dữ liệu dùng chung. Các vai trò dưới đây là đề xuất phối hợp theo nhóm demo.

## Tiến độ tích hợp ngày 24/12/2026

- Đã hợp nhất `origin/main` tại `381ea6c` vào `main-fe` local bằng merge commit `00a0239`, giữ thay đổi Android từ `60ca602`. Bảng bên dưới ghi lại mốc remote trước khi sửa.
- Giáo viên mở Suất ăn và bếp mở chi tiết Tiếp nhận suất ăn để xem cùng thực đơn đã công bố. Bản chỉ mới duyệt chưa thay bản đã công bố. Khi duyệt thay đổi số suất, bếp phải đối chiếu lại bản mới. Web tải lại định kỳ khi đang mở chi tiết. Trên Android, dùng Tải lại hoặc mở lại màn hình.
- API tiếp nhận mới kiểm tra ngày ăn theo giờ Việt Nam. Tiếp nhận và khóa chế biến là hai thao tác riêng. Khóa theo lớp hoặc cả bữa cần xác nhận. Khi còn phiếu chờ, có thể đợi duyệt hoặc xác nhận đóng phiếu trong phạm vi đã chọn. Phiếu đóng có trạng thái `EXPIRED`.
- Android gửi số đã nấu và số thực phục vụ toàn bữa, giữ món đã nhập 0 suất và yêu cầu lý do chênh lệch. Khi điều chỉnh, ứng dụng gửi cả phiên bản phục vụ và thông tin bản chốt.
- Đã chạy 83 kiểm thử backend theo phạm vi trên PostgreSQL riêng, 175 kiểm thử Web và 472 kiểm thử Flutter. Web build, Flutter analyze và build APK debug ARM64 đều đạt. Chưa chạy liên thông trên điện thoại thật hay DB chung. Trước khi thử, kiểm tra DB đích có migration `20261218160323_Wf0304ServingAndPreparationLock` từ main. Đợt sửa này không thêm migration.

## 1. Chọn phiên bản tích hợp

| Nhánh trên origin | SHA | Tình trạng so với main | Việc cần làm |
|---|---|---|---|
| main | 381ea6c | Đã nhận PR #44 và #45 | Dùng làm mốc cho API và Web. Kiểm tra migration Wf0304ServingAndPreparationLock trên DB thử nghiệm trước khi chạy xuyên luồng. |
| main-fe | 60ca602 | Thiếu 20 commit, có 1 commit Android riêng | Giữ thay đổi Android. Tích hợp trên nhánh thử, kiểm tra API mới và chạy lại toàn bộ test. |
| feat/wf03-04-serving-contract và feat/wf03-04-web-fe | 9642351 và bdf06e2 | Đã nằm trong main | Dùng làm tài liệu đối chiếu cho Android. |
| fix/wf06-inspector-trace | 4f53ffe | Thêm 1 commit Web | Kiểm tra truy nguồn bằng tài khoản thanh tra trước khi đưa vào bản tích hợp. |
| feat/wf03-04-demo-seed | 609f015 | Thiếu 11 commit, có 6 commit riêng | Thử với PostgreSQL local cô lập theo README của nhánh. Không reset hay chạy seed này trên Supabase. |
| dat và cuong | 2848dd7 và 535357b | Lần lượt có 6 và 2 commit riêng, nền cũ | So sánh từng thay đổi nếu cần, tránh đưa lại giao diện đã thay thế. |
| nam, hung, Bao | d84666f, 6ea5960, 8eaffa9 | Không có commit riêng | Dùng main làm mốc. |

## 2. Thứ tự xử lý

| Ưu tiên | Phạm vi | Việc cụ thể và tiêu chí hoàn thành |
|---|---|---|
| 1 · Đã sửa local | Cường · Android · Tiếp nhận suất | Mở lịch thứ Hai đến Chủ nhật, lọc ngày, bữa và trạng thái. Ngày khác chỉ đọc. Bữa chưa chốt chưa được xác nhận. Thử lại trên điện thoại với bếp và quản trị viên. |
| 1 · Đã đồng bộ local | Nam và Cường · WF-03/04/05 | Phân biệt xác nhận số suất, khóa chế biến và ghi nhận phục vụ. Đối chiếu `ServingDtos.cs` với `serving_editor.dart`, `kitchen_serving_page.dart`. Gửi `cookedPortions`, `mealServedPortions` khi tạo và sửa. Kiểm tra chênh lệch, phục vụ 0 suất, yêu cầu còn chờ, trạng thái EXPIRED và bản chốt mới. |
| 1 · Đã áp dụng local | Nam và Cường · Web, API | Kiểm tra ngày Việt Nam trong `KitchenSettlementService.AcknowledgeSettlementAsync` và Web. Kiểm thử hôm qua, hôm nay, ngày mai, qua 0 giờ và gửi lại bản đã xác nhận. Giữ quyền xem lịch sử. |
| 1 · Đã sửa local, chờ thử liên thông | Hùng, Nam, Đạt · WF-02/03/04 | Phân biệt duyệt và công bố thực đơn với chốt số suất. Theo dõi cùng một ngày, lớp, bữa từ lúc duyệt tới lúc bếp và giáo viên mở lại. Khi điều chỉnh được duyệt, cả hai phải thấy số mới và bếp biết cần xác nhận lại. |
| 1 · Hai giai đoạn | Hùng và Cường · WF-02/05 | Công thức mẫu chứa định lượng và phiên bản dinh dưỡng. Khi nấu, chọn phiếu nguồn theo nguyên liệu, nhà cung cấp, lô và lượng dùng thực tế. Android đã có `serving_ingredient_editor.dart`. Thử thay lô, chia hai nguồn và thiếu nguồn. Kiểm tra lịch sử và truy xuất giữ đúng nguồn đã dùng. |
| 1 · Lưu mẫu | Hùng và Cường · WF-05 | Chưa thấy chức năng lưu mẫu thức ăn riêng trong phần đã rà. Chốt với nhóm thông tin cần lưu, người thực hiện, mốc lấy và hủy mẫu, quan hệ với món và phiên ăn. Sau đó mới thiết kế dữ liệu, API, giao diện và kiểm thử. Tách việc lưu mẫu khỏi ảnh minh chứng. |
| 1 · Báo cáo | Bảo · WF-06 | Tái hiện từng lỗi trên cùng bộ dữ liệu. So sánh số chốt, số nấu, số thực phục vụ và tổng theo món. Chạy nháp → duyệt → truy nguồn → PDF/CSV → tính lại. Thử quyền thanh tra, nguyên liệu thiếu lịch sử và tên nhà cung cấp. Bản duyệt cũ phải giữ nguyên. |
| 2 · Hồ sơ trẻ | Đạt · WF-01 | Đã có liên kết phụ huynh và quan hệ GUARDIAN trong `ParentLinkService.cs`. Xác định người bảo trợ có thể chưa có tài khoản hay không, thông tin bắt buộc và người được xem. Thử tạo trẻ, liên kết, duyệt, thu hồi và kiểm tra quyền sau thu hồi. |
| 2 · UI/UX | Đạt và Cường · Web, Android | Thống nhất nhãn bữa, trạng thái, ngày giờ Việt Nam và lý do không thể thao tác. Kiểm tra màn hẹp, dữ liệu rỗng, mạng lỗi và chuyển vai trò. |

## 3. Kịch bản chạy thử

1. Chuẩn bị một lớp, trẻ có phụ huynh đã liên kết, tài khoản từng vai trò, lịch cùng tuần và một tháng có đủ lịch sử để xuất báo cáo. Ghi lại SHA, môi trường, ngày ăn và dữ liệu đầu vào.
2. Hùng tạo công thức mẫu, duyệt và công bố thực đơn. Kiểm tra giáo viên và bếp nhìn thấy đúng bữa.
3. Nam cho phụ huynh báo vắng, giáo viên đối chiếu điểm danh, chốt suất và xin điều chỉnh. Ví dụ dùng bản gốc 28 suất. Cho bếp tiếp nhận 28 trước khi quản trị viên duyệt lên 30. Giáo viên mở lại lịch sử điều chỉnh và kiểm tra bản 2 cùng trạng thái chờ bếp tiếp nhận lại. Nếu phiên đã khóa chế biến thì đối chiếu phản hồi từ chối theo quy tắc.
4. Cường mở tuần, lọc đúng ngày, cho xem một ngày khác chỉ đọc. Mở bữa hôm nay, kiểm tra 28 → 30, đánh dấu đã đối chiếu và xác nhận. Kiểm tra lịch sử sau khi mở lại. Bấm Bắt đầu chế biến lớp này, thử Đợi duyệt nếu có phiếu đang chờ rồi kiểm tra phiếu vẫn còn. Khi chốt nấu, chọn Khóa chế biến và xác nhận riêng nếu cần đóng phiếu. Thử nấu 30, phục vụ 29, ghi lý do và chọn nguồn nguyên liệu. Mở lại hồ sơ để đối chiếu. Chụp ảnh ngoại tuyến, kết nối lại, duyệt ảnh và kiểm tra phía phụ huynh.
5. Bảo chạy báo cáo trên tháng đã chuẩn bị. Lưu kết quả thực tế và bằng chứng. Nếu tháng báo cáo khác ngày demo, nêu rõ hai bộ dữ liệu.

## 4. Tài liệu và kiểm thử song song

- Đối chiếu tài liệu đã nộp với `docs/diagrams`. Bổ sung sơ đồ ngữ cảnh, triển khai, gom sơ đồ lớp vào một tệp. Sửa ký hiệu tác nhân, đối tượng và thanh thực thi trên sơ đồ tuần tự. Ba tệp SM-01/02/03 hiện có điểm kết thúc, cần kiểm tra bản xuất và các nhánh kết thúc trong hồ sơ nộp.
- Lập bảng quy tắc nghiệp vụ theo từng thao tác, vai trò, điều kiện, kết quả và lỗi. Liên kết từng quy tắc với màn hình, API và test tương ứng. Rà lại 9 quy tắc hội đồng đã nhận xét.
- Soát `docs/testing/REPORT5-FUNCTIONAL-TEST-CASES.md` cùng mẫu BM04. Viết lại trình tự theo đúng nhãn nút và vai trò. Tách tiền điều kiện, bước, kết quả mong đợi và kết quả thực tế. Đối chiếu Unit Test Report với mẫu của trường và log chạy trên đúng SHA.
- Chỉ đánh dấu đạt khi đã chạy trên phiên bản tích hợp và lưu bằng chứng. Kết quả widget test chưa xác nhận hoạt động trên thiết bị thật.
