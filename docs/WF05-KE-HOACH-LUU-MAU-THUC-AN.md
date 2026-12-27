# WF-05 · Lưu mẫu thức ăn và tra cứu theo mã

**Trạng thái** — Đã triển khai bản đầu trên nền `main-fe` tại `8044a35`. Migration `20261224122510_KitchenFoodSamples` đã chạy trên PostgreSQL thử nghiệm riêng. Chưa áp dụng vào DB dùng chung.

## Chạy thử

1. Chạy backend cùng phiên bản với ứng dụng. Trước khi triển khai, người quản lý DB cần kiểm tra đúng DB đích, sao lưu và áp dụng migration trên môi trường đã chọn. Chỉ áp dụng một lần cho mỗi DB.
2. Bếp mở **Hồ sơ phục vụ → Ảnh minh chứng → Mẫu thức ăn** khi có mạng để tải món. Dùng **Tạo mẫu**, ghi mã lên hộp, chụp ảnh, nhập lượng và vị trí rồi chọn **Lưu và gửi**. Mỗi tài khoản trên máy có một nháp tại một thời điểm. Hoàn tất hoặc bỏ nháp trước khi tạo hộp tiếp theo.
3. Mở lại mã đã đồng bộ trên Android để thêm ảnh hoặc xác nhận hủy kèm lý do. Nhân viên bếp là người ghi nhận hủy. Máy chủ lưu thời điểm xác nhận. Thao tác này cần kết nối mạng và không xóa hồ sơ.
4. Trên Web, đăng nhập quản trị hoặc bếp, mở **Mẫu thức ăn**, lọc và bấm mã mẫu. Khi vừa tải lên từ điện thoại, bấm **Tải lại**.
5. Với APK debug cho USB, chạy API HTTP cổng 5184 và chạy `adb reverse tcp:5184 tcp:5184` sau mỗi lần kết nối lại. Không dùng ảnh thật của trẻ để thử.

**Lưu ảnh** — Dùng chung `IPhotoStorage` với ảnh minh chứng. Đường dẫn mặc định là `be/src/MealTrace.Api/App_Data/evidence-photos/<sampleId>/<fileId>.jpg` hoặc `.png` khi chạy từ dự án API. Cấu hình `PhotoStorage:RootPath` có thể đổi thư mục gốc. Hai bảng `FoodSamples` và `FoodSamplePhotos` chỉ giữ thông tin nghiệp vụ và metadata, bao gồm `ObjectKey` và mã kiểm tra. Sao lưu cả kho tệp và PostgreSQL. Không công khai thư mục ảnh qua static files.

**Giới hạn bản đầu** — Mỗi hộp gắn một món thực tế của một phiên bản phục vụ, thuộc một lớp. Trường hợp một hộp dùng chung nhiều lớp còn chờ chốt cách xác định mẻ. Không có hẹn giờ tự hủy. Mã sinh theo ngày tạo nhãn tại Việt Nam, giờ lấy mẫu thực tế lưu riêng. API `GET /api/kitchen/food-samples/dishes?servingVersionId=...` trả các món thực tế của phiên bản đã chọn.

## 1. Kết quả cần đạt

Nhân viên bếp cầm hộp mẫu trên tay, đọc mã trên nhãn và tra được ảnh, món thực tế, bữa, thời điểm lấy, người lấy, vị trí lưu và nguồn nguyên liệu của đúng lần phục vụ. Từ hồ sơ bữa ăn, quản lý cũng tìm được mã để đối chiếu với hộp trong tủ.

Quy ước đề xuất cho bản đầu là **một hộp vật lý có một mã**. Một món có thể có nhiều hộp. Nếu một nồi phục vụ nhiều lớp và chỉ lấy một hộp, liên kết hộp đó với các món cùng mẻ đã được bếp xác nhận. Không tự ghép dựa trên tên món và không nhân bản hộp theo số lớp. Cần chốt cách xác định cùng mẻ với nhóm trước khi làm quan hệ nhiều lớp.

## 2. Thao tác trên Android

Giữ đường vào **Hồ sơ phục vụ → Ảnh minh chứng**. Thêm hai thẻ trong cùng màn hình.

| Ảnh bữa ăn | Mẫu thức ăn |
|---|---|
| Giữ nút Chụp ảnh, hàng đợi, duyệt ảnh và quyền xem của phụ huynh như hiện tại. | Hiện tên món thực tế, số hộp đã ghi nhận, mã và trạng thái đồng bộ. Có nút Tạo mẫu và ô Tìm mã mẫu. Chỉ dùng nội bộ. |

1. Bếp mở hồ sơ đã lưu. Ứng dụng hiện ngày, bữa, lớp và phiên bản. Bếp chọn **Mẫu thức ăn → Tạo mẫu → Canh bí đỏ thịt băm**. Nếu đã có mẫu, hiện mã cũ và yêu cầu chọn rõ **Thêm hộp khác**.
2. Ứng dụng tạo và lưu nháp mã, ví dụ `MT-261224-7K4M9Q2D`. Bếp ghi mã lên nhãn hộp, kiểm tra lại rồi bấm **Chụp hộp mẫu**. Khi chụp lại hoặc khôi phục camera, giữ nguyên mã.
3. Hiện ảnh xem trước cùng tên món, giờ lấy mẫu theo giờ Việt Nam, lượng mẫu và đơn vị g hoặc ml, vị trí lưu, ghi chú tùy chọn. Mặc định giờ lấy là lúc tạo nháp, cho sửa về giờ thực tế. Tách thời điểm lấy, chụp và nhận trên máy chủ.
4. Bếp chọn **Lưu và gửi**. Yêu cầu ít nhất một ảnh, lượng dương và vị trí lưu. Mất mạng thì hiện **Chờ gửi**. Mở lại ứng dụng vẫn thấy mã và ảnh. Chỉ hiện **Đã đồng bộ** khi máy chủ đã lưu thành công cả hồ sơ lẫn ảnh.
5. Chọn một mã để xem chi tiết. Khi hủy mẫu vật lý, người có quyền xác nhận giờ hủy và lý do. Giữ mã, ảnh và lịch sử thay đổi để tra cứu. Tách trạng thái **Đang lưu / Đã hủy** khỏi **Nháp / Chờ gửi / Đang gửi / Gửi lỗi / Đã đồng bộ**.

**Giới hạn của điểm vào này** — Hồ sơ phục vụ đã phải tồn tại. Muốn lấy mẫu ngay khi nấu xong, trước lúc có hồ sơ, cần thiết kế thêm bản nháp theo mẻ nấu và bước liên kết sau. Bản đầu chỉ hỗ trợ tạo ngoại tuyến nếu máy đã lưu thông tin món và phiên bản.

## 3. Tra cứu và quyền

- **Bếp trên Android** tìm theo mã, kể cả mã đang chờ gửi trên máy hiện tại. Khi có mạng, tra từ máy chủ để dùng được cả trên thiết bị khác.
- **Quản trị trên Web** mở **Bếp → Mẫu thức ăn**, nhập mã hoặc lọc ngày ăn, bữa, món, lớp, trạng thái. Chi tiết có ảnh phóng to, người lấy, vị trí, lịch sử hủy, phiên bản phục vụ và danh sách nguyên liệu kèm phiếu nguồn, nhà cung cấp, lô nếu đã khai báo. Khi thiếu nguồn, ghi rõ phần thiếu.
- **Phụ huynh** không xem được hồ sơ hay nội dung ảnh mẫu. Không đưa ảnh mẫu vào danh sách duyệt để công khai. Chỉ mở quyền đọc cho thanh tra khi nhóm chốt phạm vi. Kiểm tra quyền tại API danh sách, chi tiết và tải ảnh.

## 4. Thứ tự triển khai

| Bước | Thay đổi | Điều kiện hoàn thành |
|---|---|---|
| 1 · Backend và DB | Trả thêm `servedDishId` từ `ServedDish.Id` trong `ServedDishDetail`. Lưu `FoodSample`, liên kết món của đúng phiên bản và ảnh riêng. | Không thể gắn nhầm món sang phiên phục vụ khác. Khi sửa phục vụ, mẫu cũ vẫn trỏ đúng phiên bản cũ. |
| 2 · API | Tạo hồ sơ kèm ảnh, tải ảnh bổ sung, tra mã, lọc phân trang, xem chi tiết và ghi nhận hủy. Tái sử dụng xử lý ảnh, kiểm tra nội dung và lưu tệp riêng tư của WF-05. | Gửi lại sau mất phản hồi trả về cùng hồ sơ. Ảnh mẫu không lọt vào luồng ảnh bữa ăn. |
| 3 · Android | Thêm thẻ Mẫu thức ăn, tạo mã trước khi chụp, lưu nháp và hàng đợi theo tài khoản, khôi phục sau khi camera đóng. | Chụp được khi mất mạng với hồ sơ đã lưu trên máy. Gửi lại không tạo trùng. |
| 4 · Web | Thêm danh sách và chi tiết tra mã từ máy chủ. Cho xem nguồn nguyên liệu theo đúng phiên bản món. | Đọc mã trên hộp tìm đúng ảnh, truy xuất ngược từ bữa ra đúng mẫu. |
| 5 · Kiểm thử | Chạy kiểm thử tích hợp trên PostgreSQL riêng, widget test, Web test và thử hai thiết bị với cùng backend. | Lưu bằng chứng cho các ca bên dưới trước khi đưa migration lên DB chung. |

### Dữ liệu và API đề xuất

- Mỗi hộp có `clientSampleId` kiểu UUID để gửi lại an toàn, `sampleCode` có chỉ mục duy nhất để tìm kiếm. Mã gồm ngày lấy và chuỗi ngẫu nhiên dễ đọc, tránh ký tự dễ nhầm. Nếu trùng mã khác UUID, giữ nháp, báo bếp kiểm tra và xác nhận dán lại nhãn. Không âm thầm đổi mã đã viết lên hộp.
- Lưu `servedDishId`, `servingVersionId`, giờ lấy, người lấy, lượng, đơn vị, vị trí và ghi chú. Lấy danh tính từ tài khoản đăng nhập. Dùng dữ liệu món thực tế đã lưu để tra nguồn. Không tự chuyển sang bản mới nhất.
- Mỗi ảnh có `clientPhotoId`, mã mẫu liên kết, giờ chụp, khóa tệp riêng tư và trạng thái. Chỉ xóa ảnh chờ trên thiết bị sau khi máy chủ xác nhận lưu bền vững. Nếu chưa gửi xong, lần gửi sau dùng lại cùng mã mẫu và mã ảnh. Tài khoản khác trên cùng máy không thấy hàng đợi này.
- Đề xuất `POST /api/kitchen/food-samples` dạng multipart cho hồ sơ kèm ảnh đầu tiên, `POST /api/kitchen/food-samples/{id}/photos` cho ảnh bổ sung, `GET /api/kitchen/food-samples?code=...`, `GET /api/kitchen/food-samples/{id}`, `GET /api/kitchen/food-samples/{id}/photos/{photoId}/content` và `POST /api/kitchen/food-samples/{id}/disposal`.
- Backend hiện dùng `LocalPhotoStorage`. Khi demo trên nhiều máy, dùng một backend có kho ảnh chung hoặc cấu hình lưu trữ tệp dùng chung. Chỉ dùng chung PostgreSQL chưa đủ để máy khác đọc ảnh.

### Các tệp đang có để đối chiếu

- Android — `mobile/lib/features/school/presentation/serving_photo_page.dart`, `photo_sync_controller.dart`, `mobile/lib/features/school/data/serving_device_store.dart`.
- Backend — `be/src/MealTrace.Application/Dtos/Kitchen/ServingDtos.cs`, `be/src/MealTrace.Application/Features/Kitchen/ServingService.cs`, `be/src/MealTrace.Application/Features/Meals/EvidenceService.cs`, `be/src/MealTrace.Api/Features/EvidenceEndpoints.cs`.
- Web — `fe/src/features/kitchen/PhotoReviewPage.tsx`, `PrivatePhoto.tsx` và `ParentMealPhotos.tsx`. Kiểm thử hồi quy luồng duyệt ảnh bữa ăn hiện có.

## 5. Kịch bản nghiệm thu

1. Mở bữa có hai món. Tạo hai hộp cho một món, kiểm tra mã khác nhau và món còn lại chưa có mẫu.
2. Tắt mạng, tạo mã, chụp lại ảnh, đóng ứng dụng rồi mở lại. Kiểm tra mã và ảnh còn nguyên. Bật mạng, giả lập mất phản hồi và gửi lại. Máy chủ chỉ có một hộp và một ảnh tương ứng.
3. Quản trị tra mã trên máy khác. Đối chiếu nhãn trong ảnh, tên món, lượng, vị trí, người lấy và lô nguyên liệu. Thử tìm mã không tồn tại.
4. Sửa món hoặc nguồn ở phiên bản phục vụ mới. Mở lại mẫu cũ và kiểm tra vẫn thấy đúng dữ liệu cũ.
5. Ghi nhận hủy, thử bấm hủy lần nữa. Hồ sơ chỉ có một lần hủy, vẫn truy xuất được. Kiểm tra phụ huynh chỉ thấy ảnh bữa ăn đã duyệt.

**Cần nhóm chốt trước khi áp dụng thực tế** — Lấy mẫu theo mẻ chung hay theo lớp, ai được xác nhận hủy, lượng tối thiểu, thời hạn lưu và yêu cầu về nhãn. Chưa đặt giá trị mặc định bắt buộc hoặc tự động hủy.
