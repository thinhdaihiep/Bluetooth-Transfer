# Rà soát dự án Bluetooth Transfer

Ngày: 2026-12-14

## Phạm vi

Đã đọc cấu hình dự án, README, giao diện WPF, khởi động/thoát ứng dụng, lưu thiết đặt, tích hợp SendTo/Startup, liệt kê thiết bị đã ghép đôi, giao thức RFCOMM và dịch vụ nhận tệp. Build Release dùng .NET SDK đã cài sẵn; không có adapter/thiết bị ghép đôi để chạy kiểm thử truyền thực tế. Workspace ban đầu không có Git metadata; sandbox không cho ghi vào `.git/index`, nên commit được tạo qua giao diện GitHub.

## Kết quả

- Ứng dụng là WPF `net9.0-windows10.0.19041.0`, gửi tệp qua RFCOMM; receiver chạy nền và ghi từng tệp vào file tạm trước khi đổi tên để giữ file chưa hoàn tất khỏi xuất hiện như file hoàn chỉnh.
- Tên tệp nhận được lấy basename, đích được đặt tên duy nhất và file hiện có không bị ghi đè.
- Đã sửa lỗi vòng đời ở `BluetoothReceiveService`: listener/provider trước đây được gán vào trạng thái của service trước khi bind thành công. Nếu bind/advertise lỗi, lần gọi sau có thể nhầm listener tồn tại là service đã sẵn sàng. Giờ tài nguyên chỉ được công bố sau khi start thành công; lỗi khởi động rollback tài nguyên; Dispose dừng quảng bá và giải phóng listener; gọi Start sau Dispose bị từ chối.
- Không thêm package, không đổi giao thức hoặc UI.

## Điểm cần lưu ý

1. **Cần xác minh trên hai máy Windows thật:** discovery, pairing, quyền Bluetooth, thông lượng, kết nối lại và các trường hợp rút adapter/ngắt kết nối không thể được xác nhận bằng build.
2. **Mức tin cậy khi nhận:** receiver tự lưu ngay tệp từ thiết bị kết nối được tới dịch vụ; không có hộp thoại chấp nhận từng lần gửi. Liên kết yêu cầu mã hóa nhưng cho phép null authentication. Nên coi các thiết bị đã ghép đôi là bên được tin cậy.
3. **Giới hạn tài nguyên:** giao thức nhận kích thước tệp 64-bit và không đặt hạn mức dung lượng/thời gian nhận. Một thiết bị đã ghép đôi có thể giữ kết nối hoặc tiêu thụ dung lượng lớn; cân nhắc timeout, giới hạn cấu hình và kiểm tra dung lượng đĩa.
4. **Lưu thiết đặt khi restart receiver lỗi:** `SaveAndSendAsync` lưu thư mục mới trước khi thử khởi động receiver. Nếu bind thất bại, màn hình báo không lưu được nhưng giá trị mới đã nằm trên đĩa. Nên đổi thành cập nhật có rollback trong một thay đổi riêng.
5. **Kiểm thử tự động:** hiện không thấy test project. Phần giao thức và xử lý file chưa được bao phủ bằng test hồi quy trong công việc này.
6. **Tài liệu hiện có:** README đã mô tả cách ghép đôi, thư mục mặc định `D:\Bluetooth`, SendTo và giới hạn phải thử với Bluetooth thực tế.

## Build

`dotnet build BluetoothTransfer.csproj -c Release --no-restore` — thành công, 0 cảnh báo, 0 lỗi. Cần đặt `DOTNET_CLI_HOME` vào `.dotnet-home` của workspace vì CLI mặc định cố ghi first-run marker ngoài vùng ghi.
