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

- Khi tạo lớp, mặc định niên khóa đang diễn ra; nếu chưa có thì chọn niên khóa sắp tới gần nhất có ngày cấu hình. Nếu có mốc năm học chồng lấn, chọn mốc đang diễn ra có ngày bắt đầu mới nhất.
- Không cho mở thao tác tạo lớp khi năm học đang tải, lỗi hoặc chưa có niên khóa còn hiệu lực/sắp tới; có trạng thái và nút tải lại. Danh sách chọn trong form chỉ gồm niên khóa đã cấu hình và chưa kết thúc.
- Làm rõ SĐT trong Excel chỉ để đối chiếu và chưa được lưu.
- Đối chiếu các khu vực PR #40 với source hiện tại: `DateInput`/calendar, thông báo đăng ký, sidebar cố định và điều hướng đều đã có trong source. Các màn có `QueryState` loading/error/retry, trạng thái rỗng và validation phía form; bảng dùng `ResponsiveTable` và CSS breakpoint cho màn nhỏ. Chưa thấy lỗi cần thêm vào trong phạm vi này qua review code. Chưa xác nhận bằng trình duyệt thật; không coi đây là kiểm thử responsive thực tế.
- Hồ sơ trẻ hiện phân biệt tài khoản đang liên kết với các yêu cầu gần đây (chờ duyệt, từ chối, đã hủy, đã thu hồi) bằng dữ liệu từ API review hiện có. Số liên hệ lấy từ tài khoản; UI không cho sửa như một danh bạ người bảo trợ riêng.
- Bản xem trước Excel làm rõ SĐT chỉ để đối chiếu và phân loại dòng trùng theo lỗi API trả về. API hiện chỉ cung cấp SĐT liên hệ trong preview, không lưu dữ liệu này khi xác nhận.
- FE production build đã chạy lại trên working tree sau các sửa đổi trên và đạt. Chưa chạy lại FE tests trên working tree mới; số liệu test trong tài liệu bàn giao bên dưới là của SHA demo được ghi rõ ở tài liệu đó.

## Rà soát năm học, lớp và trẻ

- Năm học: form cấu hình chặn niên khóa trước năm hiện tại và chặn ngày bắt đầu/kết thúc trong quá khứ; ngày kết thúc không thể trước ngày bắt đầu. Năm học mặc định cho tạo lớp dùng ngày Việt Nam (Asia/Ho_Chi_Minh), chọn năm đang diễn ra hoặc năm tới gần nhất đã cấu hình. Cần cấu hình mốc năm thực tế của trường; code không thể tự suy ra lịch riêng.
- Lọc lớp: danh sách lớp có tìm theo tên hoặc chuỗi niên khóa, phân trang. API hiện nhận `search`, chưa có filter `schoolYear` riêng.
- Lọc trẻ: danh sách lấy lớp hiện tại theo ngày hôm nay, có lọc lớp, trạng thái hôm nay, tên/mã và trạng thái liên kết phụ huynh. Không có lựa chọn niên khóa/lịch sử trong API tìm trẻ; lịch sử ghi danh có API riêng theo từng trẻ. Chọn lớp hiện tại không thay thế được tra cứu toàn bộ trẻ từng học trong một niên khóa.
- Chuyển lớp/ngừng học/ghi danh lại: lưu lịch sử có ngày hiệu lực và lý do; đổi lớp đóng khoảng cũ và mở khoảng mới. Backend áp dụng ngày sớm nhất theo mốc 07:30, chặn ngày sai/chồng lấn, dùng revision chống ghi đè đồng thời. UI ghi rõ quy tắc và yêu cầu lý do.
- Ảnh hưởng lịch sử: test `EnrollmentTests.FutureTransferWithdrawalAndReEnrollmentRespectDatesAndKeepGuardians` chứng minh roster suất ăn hiện tại vẫn thuộc lớp cũ trước ngày hiệu lực, suất ăn tương lai đi theo lớp mới và lịch sử ghi danh được giữ. Chưa có bằng chứng demo live chứng minh từng bản ghi điểm danh/báo cáo tháng sau chuyển lớp; cần kiểm tra ở API thật trước khi kết luận.
- Tạo trẻ thủ công: có thể tạo và ghi danh khi chưa có SĐT/phụ huynh; mã trẻ trùng bị từ chối. API dùng ngày bắt đầu hợp lệ theo quy tắc năm học/thời điểm; FE mặc định hôm nay.
- Import Excel: chọn niên khóa trước, lớp thuộc niên khóa đó sau; ngày bắt đầu mặc định ngày bắt đầu niên khóa hoặc hôm nay nếu năm đã bắt đầu. Preview cho thấy lỗi/trùng; nhập chỉ chạy khi toàn bộ dòng hợp lệ. Trùng họ tên trong file hoặc cùng lớp bị cảnh báo chặn, nhưng có thể chặn nhầm hai trẻ khác nhau cùng tên và cần trường xem xét thủ công. SĐT phụ huynh trong file chỉ preview, không được lưu.

### Gap cần chốt với Bảo / backend owner

1. Muốn lọc lớp theo năm học một cách rõ ràng, cần thêm filter `schoolYear` hoặc API tương đương; hiện Web phải tìm bằng chuỗi tên/niên khóa.
2. Muốn lọc danh sách trẻ theo niên khóa quá khứ, cần contract tra cứu lịch sử enrollment theo niên khóa, phân trang và quyền tương ứng. API hiện chỉ trả vị trí lớp hiện tại theo ngày hôm nay; FE không nên tự ghép nhiều trang/lớp để giả lập kết quả lịch sử.
3. Muốn lưu người liên hệ chưa có tài khoản hoặc SĐT từ Excel, cần contract danh bạ người bảo trợ và import được duyệt. Không tự sửa schema/API trong nhánh này.

## Trạng thái các ca demo và kiểm thử

| Ca cần demo | Bằng chứng source/test | Trạng thái bàn giao |
|---|---|---|
| Tạo trẻ chưa có tài khoản phụ huynh | UI tạo trẻ không yêu cầu SĐT; test ClassesPage hiện có | Đã ghi demo API thật ở `WF01-BAN-GIAO-DEMO.md` tại SHA demo được nêu trong file đó; chưa chạy lại ca này trên working tree mới |
| Phụ huynh gửi yêu cầu và nhà trường duyệt | `ParentLinkTests.VerifiedSignupCanRequestClassLinkAndUseSameSessionAfterSchoolApproval` | Có test tự động và có demo API thật được ghi trong biên bản; chưa chạy lại trên working tree mới |
| Từ chối yêu cầu / thu hồi liên kết | test các quyết định và lifecycle trong `ParentLinkTests` | Có test tự động và có demo API thật được ghi trong biên bản; chưa chạy lại trên working tree mới |
| Phụ huynh không xem được trẻ khác | test quyền sở hữu/yêu cầu trong `ParentLinkTests` và `ScopedStudentSearchTests` | Có test tự động và có demo API thật được ghi trong biên bản; chưa chạy lại trên working tree mới |
| Import có/không có SĐT phụ huynh | `StudentImportTests`; FE nêu rõ SĐT không lưu | Có test import và demo API thật được ghi trong biên bản; chưa quay tệp video, chưa chạy lại trên working tree mới |
| Chuyển lớp, năm học và lịch sử suất ăn | `EnrollmentTests.FutureTransferWithdrawalAndReEnrollmentRespectDatesAndKeepGuardians`; test UI mặc định năm học được thêm ở nhánh này | Có test tự động và demo API thật được ghi trong biên bản; điểm danh/báo cáo sau chuyển lớp cần xác minh thêm |

Các ca live trong bảng được ghi nhận ở SHA demo trong tài liệu bàn giao; chưa chạy lại trên working tree hiện tại. Không đánh dấu các ca là PASS live cho phiên bản cuối cho tới khi chạy lại với tài khoản test và API nhóm, không thay đổi dữ liệu DB dùng chung.

## Kịch bản demo 3–5 phút

1. Chọn niên khóa, tạo lớp và thêm trẻ chưa có tài khoản phụ huynh.
2. Cho phụ huynh gửi yêu cầu liên kết, nhà trường đối chiếu rồi duyệt.
3. Minh họa yêu cầu bị từ chối và liên kết bị thu hồi bằng dữ liệu giả lập.
4. Xem trước Excel có/không có SĐT, giải thích SĐT chưa được lưu.
5. Chuyển lớp theo ngày hiệu lực và mở lịch sử ghi danh.

Các bước demo chưa thực hiện trên API thật cần ghi CHƯA CHẠY.

## Đối chiếu bổ sung với main 2804cfc và PR #40

- Đã tải source main 2804cfc7bebde391d35e429112ca574ae9883a4f và đầu PR #40 2848dd7774416c9bc37569582e9f1971cebb94db. Các commit mới của main bổ sung công cụ nâng cấp và dữ liệu demo, không thay đổi các màn WF-01 được rà soát.
- DateInput, thông báo đăng ký và CSS sidebar trong PR #40 đã có trên main. CSS của main có thêm điều chỉnh giao diện khác, cần giữ các thay đổi đó. Script W06-06 cũng nằm trong diff PR #40, không thuộc phạm vi UI WF-01.
- Trình duyệt đang mở màn đăng nhập ở kích thước hẹp. Đã quan sát bố cục màn này, chưa kiểm tra trực tiếp các màn sau đăng nhập ở desktop, laptop và điện thoại. Cần tài khoản kiểm thử theo từng vai trò để xác nhận.
- Rủi ro cần chốt trước khi đổi quyền. WorkflowService.LinkParentAsync cho phép quản lý hoặc giáo viên phụ trách liên kết trực tiếp tài khoản theo SĐT/email. Khi nhân viên thực hiện thao tác này, backend tạo ParentStudent ngay, không yêu cầu một ParentLinkRequest đã duyệt hoặc lưu bằng chứng đối chiếu. Luồng đăng ký của phụ huynh không tự liên kết chỉ vì trùng SĐT. Đề xuất yêu cầu đối chiếu có ghi nhận cho mọi cách cấp quyền và xác định có giữ đường liên kết trực tiếp hay không.
- Thu hồi qua ParentLinkService xóa ParentStudent và đổi security stamp. AuthenticationRegistration kiểm tra stamp và trạng thái tài khoản ở mỗi lần xác thực token. API thu hồi hiện nhận mã yêu cầu liên kết đã duyệt. Liên kết được tạo trực tiếp cần có cách thu hồi và lưu lý do tương ứng được Bảo chốt.
- Chưa sửa schema, API, logic phân quyền hoặc DB dùng chung. Chưa chạy demo có ghi dữ liệu trên API thật.
