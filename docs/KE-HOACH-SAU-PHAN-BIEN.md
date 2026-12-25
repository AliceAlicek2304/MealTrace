# MealTrace · Kế hoạch sau phản biện

## 1. Phạm vi tích hợp WF-05

Đối chiếu trên `main-fe` từ `4edf641` cùng các thay đổi Web và Mobile trong đợt này. Không sửa API, schema hay migration. Trước khi demo, kiểm tra môi trường đã có `Wf0304ServingAndPreparationLock`, `KitchenFoodSamples` và `CookingPreparations`. Dùng cùng máy chủ API hoặc cùng kho tệp khi cần xem ảnh giữa các máy. Chỉ dùng chung PostgreSQL chưa đủ để đọc ảnh lưu trên đĩa của máy khác.

| Bước | Web | Android |
|---|---|---|
| Tiếp nhận → khóa chế biến | Bếp đối chiếu và khóa theo lớp hoặc tất cả lớp. Admin theo dõi. | Bếp lọc tuần, ngày, bữa và trạng thái. Bữa khác ngày chỉ đọc. |
| Công thức dự kiến → chế biến | Trong chi tiết tiếp nhận, chọn lớp để xem nguồn, món thực tế, món dự kiến nếu tra được đúng phiên bản, và lý do đổi. | Bếp chọn món thay thế, ghi lượng thực dùng, chia phiếu, giải trình thiếu nguồn và lưu bản chế biến. |
| Phục vụ | Xem tình trạng lớp và bản chế biến. | Bếp ghi số suất, gắn bản chế biến đã lưu. Khi sửa hồ sơ phải nêu lý do điều chỉnh. |
| Ảnh và mẫu | Admin duyệt **ảnh bữa ăn**. Bếp và Admin tra cứu **Mẫu thức ăn**. | Bếp chụp ảnh, lưu mẫu, đồng bộ, thêm ảnh và xác nhận hủy. Ảnh hộp mẫu tách biệt với ảnh bữa ăn của phụ huynh. |

Bảng so sánh nhánh ngày 24/12/2026 là dữ liệu lịch sử. Có thể xem bằng `git show 4edf641:docs/KE-HOACH-SAU-PHAN-BIEN.md`. Khi bàn giao, kiểm tra lại nhánh và SHA thực tế.

### Đối chiếu trước khi đóng phiếu

- Xác nhận lần đầu luôn gửi `confirmClosePendingAmendments=false`. Khi API báo còn phiếu chờ, dùng số phiếu trong phản hồi xung đột của đúng phạm vi. Tổng phiếu hiển thị trên phiên ăn là tổng cả bữa.
- Với một lớp, đọc các trang yêu cầu của lớp đó. Với cả bữa, đọc tất cả lớp trong bản đối chiếu. So sánh định danh phiếu chờ trước và sau khi xác nhận, kể cả trường hợp số lượng giữ nguyên. Không đưa mã kỹ thuật lên giao diện.
- Web tải lại bản đối chiếu định kỳ. Mobile kiểm tra lại mỗi 15 giây khi mở cảnh báo đóng phiếu. Cả hai kiểm tra lại trước khi gửi. Nếu bản chốt, trạng thái tiếp nhận, phạm vi lớp, trạng thái khóa, số phiếu toàn bữa hoặc tập phiếu đang kiểm tra thay đổi, yêu cầu đối chiếu lại. Thay đổi tổng ở lớp khác cũng có thể yêu cầu kiểm tra lại. Khi mạng lỗi hoặc đọc thiếu trang, không gửi lệnh đóng.
- **Còn giới hạn ở API.** `snapshotToken` kiểm tra bản chốt. API chưa ràng buộc lần đồng ý với đúng tập phiếu. Phiếu có thể thay đổi sau lần đọc cuối và trước lúc BE ghi. Đề xuất nhóm BE cấp mã xác nhận gắn với phiên, lớp hoặc toàn bữa và tập phiếu chờ, kiểm tra trong cùng giao dịch khóa. Chờ thống nhất contract.

### Khi hai thiết bị cùng thao tác

1. Mở cùng lớp, ngày và bữa ở hai máy Bếp. Máy A lưu bản chế biến. Máy B thử lưu bản cũ. Với `STALE_PREPARATION`, kiểm tra máy B bị chặn lưu, chọn **Tải lại dữ liệu → Giữ thay đổi** và đối chiếu bản nháp.
2. Ngắt mạng trước khi tải lại. Bản nháp phải còn nếu đọc thất bại. Bật mạng, chọn **Bỏ thay đổi và tải lại**. Kiểm tra lại số suất, phiên bản, thực đơn và nguồn vừa lưu. Không tự gửi lại bản cũ.
3. Dùng phiên khác đủ điều kiện điều chỉnh để tạo bản chốt mới. Với `STALE_SETTLEMENT` hoặc `KITCHEN_ACK_REQUIRED`, tải lại và tiếp nhận bản mới nếu cần. Khi đang ghi phục vụ, quay về bản chế biến để kiểm tra. Khi đang điều chỉnh, trở về hồ sơ mới nhất. Mở lại biểu mẫu sau khi đối chiếu.
4. Thử cảnh báo 2 phiếu ở cả hai phạm vi. Cho giáo viên gửi thêm phiếu trước khi Bếp bấm đóng, rồi thử thay một phiếu bằng phiếu mới nhưng giữ tổng 2. Đối chiếu lại danh sách và lịch sử, kiểm tra không phiếu nào hết hạn do lần đồng ý cũ. Với trường hợp hợp lệ, bấm liên tiếp và kiểm tra chỉ tạo một khóa.

## 2. Thứ tự xử lý

| Ưu tiên | Phạm vi | Việc cụ thể và tiêu chí hoàn thành |
|---|---|---|
| 1 · Đã triển khai | Cường · Android · Tiếp nhận suất | Mở lịch thứ Hai đến Chủ nhật, lọc ngày, bữa và trạng thái. Ngày khác chỉ đọc. Bữa chưa chốt chưa được xác nhận. Thử lại trên điện thoại với bếp và quản trị viên. |
| 1 · Đã đồng bộ | Nam và Cường · WF-03/04/05 | Phân biệt xác nhận số suất, khóa chế biến và ghi nhận phục vụ. Đối chiếu `ServingDtos.cs` với `serving_editor.dart`, `kitchen_serving_page.dart`. Gửi `cookedPortions`, `mealServedPortions` khi tạo và sửa. Kiểm tra chênh lệch, phục vụ 0 suất, yêu cầu còn chờ, trạng thái EXPIRED và bản chốt mới. |
| 1 · Đã triển khai | Nam và Cường · Web, API | Kiểm tra ngày Việt Nam trong `KitchenSettlementService.AcknowledgeSettlementAsync` và Web. Kiểm thử hôm qua, hôm nay, ngày mai, qua 0 giờ và gửi lại bản đã xác nhận. Giữ quyền xem lịch sử. |
| 1 · Đã triển khai, chờ thử liên thông | Hùng, Nam, Đạt · WF-02/03/04 | Phân biệt duyệt và công bố thực đơn với chốt số suất. Theo dõi cùng một ngày, lớp, bữa từ lúc duyệt tới lúc bếp và giáo viên mở lại. Khi điều chỉnh được duyệt, cả hai phải thấy số mới và bếp biết cần xác nhận lại. |
| 1 · Hai giai đoạn | Hùng và Cường · WF-02/05 | Công thức mẫu chứa định lượng và phiên bản dinh dưỡng. Khi nấu, chọn phiếu nguồn theo nguyên liệu, nhà cung cấp, lô và lượng dùng thực tế. Android đã có `serving_ingredient_editor.dart`. Thử thay lô, chia hai nguồn và thiếu nguồn. Kiểm tra lịch sử và truy xuất giữ đúng nguồn đã dùng. |
| 1 · Lưu mẫu | Hùng và Cường · WF-05 | Đã có mã hộp, ảnh riêng, vị trí bảo quản, lịch sử hủy và truy nguồn. Cần chạy trên máy thật khi mất mạng, khởi động lại và đối chiếu Web. |
| 1 · Báo cáo | Bảo · WF-06 | Tái hiện từng lỗi trên cùng bộ dữ liệu. So sánh số chốt, số nấu, số thực phục vụ và tổng theo món. Chạy nháp → duyệt → truy nguồn → PDF/CSV → tính lại. Thử quyền thanh tra, nguyên liệu thiếu lịch sử và tên nhà cung cấp. Bản duyệt cũ phải giữ nguyên. |
| 2 · Hồ sơ trẻ | Đạt · WF-01 | Đã có liên kết phụ huynh và quan hệ GUARDIAN trong `ParentLinkService.cs`. Xác định người bảo trợ có thể chưa có tài khoản hay không, thông tin bắt buộc và người được xem. Thử tạo trẻ, liên kết, duyệt, thu hồi và kiểm tra quyền sau thu hồi. |
| 2 · UI/UX | Đạt và Cường · Web, Android | Thống nhất nhãn bữa, trạng thái, ngày giờ Việt Nam và lý do không thể thao tác. Kiểm tra màn hẹp, dữ liệu rỗng, mạng lỗi và chuyển vai trò. |

## 3. Kịch bản chạy thử

1. Chuẩn bị một lớp, trẻ có phụ huynh đã liên kết, tài khoản từng vai trò, lịch cùng tuần và một tháng có đủ lịch sử để xuất báo cáo. Ghi lại SHA, môi trường, ngày ăn và dữ liệu đầu vào.
2. Hùng tạo công thức mẫu, duyệt và công bố thực đơn. Kiểm tra giáo viên và bếp nhìn thấy đúng bữa.
3. Nam cho phụ huynh báo vắng, giáo viên đối chiếu điểm danh, chốt suất và xin điều chỉnh. Ví dụ dùng bản gốc 28 suất. Cho bếp tiếp nhận 28 trước khi quản trị viên duyệt lên 30. Giáo viên mở lại lịch sử điều chỉnh và kiểm tra bản 2 cùng trạng thái chờ bếp tiếp nhận lại. Nếu phiên đã khóa chế biến thì đối chiếu phản hồi từ chối theo quy tắc.
4. Cường mở lịch tuần, kiểm tra một ngày chỉ đọc rồi tiếp nhận bữa hôm nay. Dùng lớp riêng đã chốt 20 suất cho bảng kiểm WF-05 dưới đây. Chi tiết trong [luồng chế biến](WF05-CHE-BIEN-VA-NGUON-THUC-DUNG.md) và [lưu mẫu](WF05-KE-HOACH-LUU-MAU-THUC-AN.md).
5. Bảo chạy báo cáo trên tháng đã chuẩn bị. Lưu kết quả thực tế và bằng chứng. Nếu tháng báo cáo khác ngày demo, nêu rõ hai bộ dữ liệu.

### Bảng kiểm sau phản biện

| Tình huống | Kết quả cần đối chiếu | Bằng chứng tự động và phần còn lại |
|---|---|---|
| Công thức A, nấu B | Ghi lý do đổi. Dùng công thức B để gợi ý nguyên liệu. Mở lại vẫn đúng A và B. | Flutter kiểm tra dữ liệu lưu, mở lại và gửi phục vụ. Web kiểm tra tên theo phiên bản thực đơn cũ. |
| Thực dùng 30 kg | Hai phiếu 15 kg và 10 kg. Chặn lưu nếu chưa giải trình 5 kg thiếu. | Widget kiểm tra 30.000, 15.000, 10.000 và 5.000 g cùng lý do. |
| Chốt 20, nấu 20 | Thử 19, 0 và 21 trên ba phiên tương đương. Cả ba cần lý do, riêng bữa 0 thì mọi món đều 0. | Flutter kiểm tra chặn và nội dung gửi. Dùng bản điều chỉnh nếu thử liên tiếp trên cùng hồ sơ. |
| Lưu mẫu ngoại tuyến | Mở món khi có mạng, tắt mạng, tạo mẫu, chụp và lưu. Thoát hẳn, mở lại, bật mạng và đồng bộ hai lần. | Test kho tệp và hàng đợi kiểm tra mã gửi lại, test API kiểm tra gửi trùng. Chưa thử camera hoặc đóng tiến trình Android thật. |
| Tra cứu và quyền | Tìm mã hộp trên Web, đối chiếu món, lớp, phiếu, lô, nhà cung cấp. Hủy trên Mobile rồi kiểm tra người hủy, thời điểm, lý do. | Web dùng dữ liệu mô phỏng. API kiểm tra vòng đời mẫu và quyền. Admin chỉ đọc nghiệp vụ bếp, vẫn có quyền duyệt ảnh bữa ăn riêng. |
| Hai máy và màn hình nhỏ | So sánh bản mới, tránh gửi lặp, giữ nội dung khi mất mạng. | Hai phiên Bếp mô phỏng. Kiểm tra Chrome với dữ liệu mẫu ở 320, 390 và 1024 px. Cần chạy lại trên hai thiết bị thật. |

**Kết quả trên bản làm việc từ `4edf641`**

| Phạm vi | Kết quả |
|---|---|
| Web | Build thành công. 183/183 test đạt với `npm test -- --maxWorkers=4`. Các ca giao diện WF-05 dùng phản hồi API mô phỏng, kể cả khi kiểm tra bố cục trên Chrome. |
| Android / Flutter | `flutter analyze --no-pub` sạch. 499/499 test đạt với `flutter test --no-pub`. Mô phỏng hai phiên Bếp bằng repository giả hoặc `MockClient`. |
| Ảnh lưu mẫu | Ghi và đọc tệp thật bằng `FileServingDeviceStore` trong thư mục tạm. Tạo lại bộ điều khiển và gửi lại cùng mã sau lỗi mạng mô phỏng. Chưa kiểm tra việc đóng tiến trình Android giữa chừng. |
| API liên quan WF-05 | 90/90 test đạt khi bật PostgreSQL 18 cô lập cho các ca cần PostgreSQL. |
| Thiết bị thật | Chưa kết nối thiết bị qua ADB. Chưa xác nhận thao tác đồng thời trên hai máy hay chụp mẫu bằng camera khi mất mạng. |

**Đối chiếu mã kiểm thử**

- Web dùng `KitchenSettlementsPage.test.tsx` và `photoEvidence.test.tsx` trong `fe/src/features/kitchen`.
- Flutter dùng `kitchen_settlements_test.dart`, `wf05_conflict_test.dart` và `serving_evidence_test.dart` trong `mobile/test`.
- Nhóm API chạy trên SQLite và PostgreSQL 18 cô lập, gồm `Wf0304ContractIntegrationTests`, `ServingIntegrationTests`, `PhotoEvidenceTests` và các test liên quan. Không chạy trên dữ liệu dùng chung.
- Trước khi nghiệm thu, ghi lại SHA, máy, tài khoản theo vai trò, phiên ăn, mã mẫu và ảnh màn hình thực tế. Chưa đánh dấu đạt kiểm thử liên thông trên thiết bị thật.

## 4. Tài liệu và kiểm thử song song

- Đối chiếu tài liệu đã nộp với `docs/diagrams`. Bổ sung sơ đồ ngữ cảnh, triển khai, gom sơ đồ lớp vào một tệp. Sửa ký hiệu tác nhân, đối tượng và thanh thực thi trên sơ đồ tuần tự. Ba tệp SM-01/02/03 hiện có điểm kết thúc, cần kiểm tra bản xuất và các nhánh kết thúc trong hồ sơ nộp.
- Lập bảng quy tắc nghiệp vụ theo từng thao tác, vai trò, điều kiện, kết quả và lỗi. Liên kết từng quy tắc với màn hình, API và test tương ứng. Rà lại 9 quy tắc hội đồng đã nhận xét.
- Soát `docs/testing/REPORT5-FUNCTIONAL-TEST-CASES.md` cùng mẫu BM04. Viết lại trình tự theo đúng nhãn nút và vai trò. Tách tiền điều kiện, bước, kết quả mong đợi và kết quả thực tế. Đối chiếu Unit Test Report với mẫu của trường và log chạy trên đúng SHA.
- Chỉ đánh dấu đạt khi đã chạy trên phiên bản tích hợp và lưu bằng chứng. Kết quả widget test chưa xác nhận hoạt động trên thiết bị thật.
