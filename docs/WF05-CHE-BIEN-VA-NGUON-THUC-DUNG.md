# WF-05 · Từ công thức mẫu tới nguồn thực dùng

## Thử trên một lớp

1. Dùng thực đơn đã công bố và phiên ăn hôm nay đã chốt suất. Chuẩn bị ít nhất hai phiếu nhập cùng nguyên liệu, có ngày tham chiếu không sau ngày ăn. Ghi lại nhà cung cấp và số lô.
2. Trên Android, dùng tài khoản nhân viên bếp. Trong **Tiếp nhận suất ăn**, đối chiếu bản chốt và xác nhận. Chọn **Bắt đầu chế biến lớp này** hoặc **Bắt đầu chế biến tất cả lớp**. Kiểm tra các yêu cầu điều chỉnh còn chờ trước khi xác nhận khóa.
3. Mở **Chế biến và phục vụ**, chọn ngày, bữa và lớp. Mở một món, nhập số suất nấu của món nếu khác số đã chốt. Chọn **Chọn từ công thức** để lấy định lượng gợi ý theo số suất, hoặc **Thêm nguyên liệu** nếu dùng nguyên liệu khác. Thay đổi lượng theo thực tế.
4. Chọn **Thêm phiếu nguồn**. Ví dụ dùng 1.000 g thịt, chia 600 g từ phiếu A và 400 g từ phiếu B. Nếu thiếu phiếu cho một phần, nhập lý do. Lưu nguyên liệu, lưu món rồi **Lưu chế biến**. Bản này chưa ghi nhận suất phục vụ và chưa làm tăng số liệu báo cáo.
5. Thoát rồi mở lại lớp để kiểm tra. Trên Web, quản trị hoặc bếp mở chi tiết **Tiếp nhận suất ăn**, chọn lớp ở **Nguồn nguyên liệu khi chế biến** và đối chiếu từng lô. Chọn **Tải lại nguồn** sau khi bếp cập nhật.
6. Sau khi chia suất, mở **Ghi nhận phục vụ**, nhập số suất nấu và phục vụ toàn bữa, số suất từng món và lý do chênh lệch nếu có. Tại bước này chỉ đọc nguồn. Nếu cần sửa nguồn trước khi phục vụ, quay lại màn chế biến, sửa món và lưu lại.
7. Sau khi lưu phục vụ, mở hồ sơ để chụp ảnh và lưu mẫu. Nếu đã phục vụ sai, dùng **Điều chỉnh** trong hồ sơ. Web hiển thị bản chế biến đã lưu trước khi phục vụ, không thay thế lịch sử điều chỉnh phục vụ.

## Tích hợp

- Áp dụng migration `20261224125340_CookingPreparations` sau `20261224122510_KitchenFoodSamples` trên đúng môi trường. Cập nhật đồng bộ API, Android và Web. Không thay đổi các công thức mẫu hay dữ liệu phục vụ trước đây.
- API `GET /api/kitchen/servings/preparation/ingredients?recipeVersionId=...` trả định lượng mỗi suất của phiên bản công thức. Không tự gán phiếu từ công thức.
- `POST /api/kitchen/servings/preparation` lưu một bản mới cho lớp và bữa đã khóa. Gửi toàn bộ các món đang chuẩn bị cùng `expectedRevision` (lần đầu bằng 0), phiên bản thực đơn và bản chốt. Mỗi lần lưu tạo một bản bất biến. Chỉ nhân viên bếp ghi được.
- `GET /api/kitchen/servings/preparation?mealDayId=...&classId=...` đọc bản gần nhất, trả 404 nếu chưa có. Bếp và quản trị xem được tên nhà cung cấp theo phiên bản của phiếu.
- `POST /api/kitchen/servings` có thêm `preparationRevision`. Máy chủ lấy nguồn từ bản đã lưu. Nếu bản đã đổi, tải lại lớp trước khi tiếp tục. Với lớp chưa có bản chế biến, API vẫn nhận luồng phục vụ cũ để hỗ trợ ứng dụng trước đây.
- Cần kết nối mạng khi lưu chế biến. Mỗi bản gắn một lớp và một bữa, chưa gộp nguồn theo mẻ nấu chung nhiều lớp. Ghi nhận nguồn không phải thao tác trừ tồn kho.
