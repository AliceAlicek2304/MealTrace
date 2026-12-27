# WF-01 · Rà soát hồ sơ trẻ và người bảo trợ

## Phạm vi

Đối chiếu source tại `67014dc36b12b7fc6fbb2e48094330696e8f5f03`. Chưa thay đổi mô hình dữ liệu, API hoặc migration. Chưa kiểm chứng trực tiếp trên cơ sở dữ liệu dùng chung.

## Hiện trạng

- Tạo trẻ lưu họ tên, mã, ngày sinh, giới tính và ghi danh lớp. Có thể tạo khi chưa có tài khoản phụ huynh.
- Danh sách và hồ sơ có thể tra cứu tài khoản đã liên kết. Có thể liên kết từ màn quản trị hoặc qua yêu cầu của phụ huynh để giáo viên/quản lý duyệt.
- Một trẻ có thể liên kết nhiều tài khoản. FATHER/MOTHER/GUARDIAN được ghi trên yêu cầu liên kết. Bảng ParentStudent chỉ lưu cặp tài khoản và trẻ, chưa có quan hệ hoặc cờ liên hệ chính/phụ trên chính liên kết.
- Chưa có danh bạ người bảo trợ độc lập để lưu người chưa có tài khoản hoặc cập nhật thông tin liên hệ theo từng trẻ. Luồng quản trị hiện có thể tạo tài khoản khi liên kết, không đáp ứng nhu cầu chỉ ghi nhận người liên hệ.
- Excel đọc SĐT để xem trước. Khi xác nhận, trẻ và lịch sử nhập được lưu, SĐT không được lưu. Không nên hiểu SĐT là liên kết tài khoản.
- Yêu cầu liên kết có trạng thái chờ, duyệt, từ chối, hủy và thu hồi. Thu hồi bỏ liên kết và lưu lý do, thời điểm. Cần xác minh kết quả trên môi trường demo trước khi đánh dấu đạt.
- Lịch sử ghi danh dùng ngày bắt đầu và ngày kết thúc không bao gồm. Chuyển lớp đóng lần ghi danh trước và tạo lần mới. Các nghiệp vụ theo ngày dùng lịch sử ghi danh. Cần chạy liên thông để xác nhận báo cáo và suất ăn lịch sử không đổi.

## Đề xuất cần Bảo duyệt

1. Lưu người liên hệ độc lập với tài khoản đăng nhập, cho phép nhiều người trên một trẻ, quan hệ, SĐT và một liên hệ chính tại mỗi thời điểm. Cho phép cập nhật và lưu lịch sử thay đổi.
2. Khi người bảo trợ có tài khoản, tạo yêu cầu liên kết để nhà trường đối chiếu và duyệt. Trùng SĐT hoặc email chỉ là gợi ý đối chiếu, không tự cấp quyền xem trẻ. Thu hồi quyền liên kết không xóa thông tin liên hệ.
3. Bổ sung mục Người bảo trợ trong hồ sơ trẻ, phân biệt Liên hệ với Tài khoản đã liên kết. Khi import, hiển thị rõ cột được lưu, dòng lỗi và trường hợp trùng; chỉ lưu liên hệ nếu phương án được duyệt.
4. Dự kiến cần bảng liên hệ và quan hệ trẻ–liên hệ, DTO/API quản lý liên hệ, thay đổi luồng import và migration mới. Tên bảng, quy tắc duy nhất và lưu vết cần thống nhất trước khi triển khai. Không thêm trường tạm vào Student.

## Trường hợp cần xác nhận

- Người bảo trợ chưa có tài khoản, nhiều người cùng số điện thoại, thay liên hệ chính, trùng trẻ, thu hồi rồi yêu cầu lại.
- Phạm vi quản lý của giáo viên theo lớp, quyền cập nhật liên hệ, lịch sử khi chuyển lớp và thời điểm áp dụng.
- Import có/không có SĐT, định dạng SĐT, dữ liệu trùng trong file hoặc với lớp hiện có.

## Web trong thay đổi hiện tại

- Khi tạo lớp, ưu tiên niên khóa đang diễn ra hoặc niên khóa sắp tới gần nhất đã có ngày.
- Làm rõ SĐT trong Excel chỉ để đối chiếu và chưa được lưu.
- Đối chiếu PR #40 với main cho thấy giao diện thông báo đăng ký, sidebar và lịch đã có trong source hiện tại. Chưa xác nhận bằng trình duyệt thật. Các thay đổi UI chung cần tách nhánh riêng nếu phát hiện lỗi còn tái hiện được.

## Kịch bản demo 3–5 phút

1. Chọn niên khóa, tạo lớp và thêm trẻ chưa có tài khoản phụ huynh.
2. Cho phụ huynh gửi yêu cầu liên kết, nhà trường đối chiếu rồi duyệt.
3. Minh họa yêu cầu bị từ chối và liên kết bị thu hồi bằng dữ liệu giả lập.
4. Xem trước Excel có/không có SĐT, giải thích SĐT chưa được lưu.
5. Chuyển lớp theo ngày hiệu lực và mở lịch sử ghi danh.

Các bước demo chưa thực hiện trên API thật cần ghi CHƯA CHẠY.
