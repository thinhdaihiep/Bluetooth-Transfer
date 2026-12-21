# Bluetooth Transfer

Ứng dụng WPF gửi nhiều tệp giữa hai máy Windows qua Bluetooth Classic RFCOMM.

## Cài trên hai máy

1. Ghép đôi hai máy trong **Settings → Bluetooth & devices** của Windows.
2. Sao chép toàn bộ thư mục `publish-selfcontained` đến vị trí ổn định trên mỗi máy, ví dụ `%LOCALAPPDATA%\Bluetooth Transfer`.
3. Chạy `BluetoothTransfer.exe` một lần trên mỗi máy. Ứng dụng tự tạo shortcut SendTo và Startup cho tài khoản Windows hiện tại, rồi chạy ở system tray.
4. Để máy nhận ở trạng thái sẵn sàng, giữ Bluetooth Transfer chạy trong system tray. Thư mục nhận mặc định là `D:\Bluetooth`. Ứng dụng không tự tạo thư mục này; nếu chưa có, mở menu system tray → **Chỉ định thư mục nhận…** và chọn thư mục có sẵn.

## Gửi tệp

- Trên máy gửi, kích chuột phải vào một hoặc nhiều tệp, chọn **Send to → Bluetooth Transfer**.
- Lần đầu, chọn máy nhận trong danh sách thiết bị đã ghép đôi. Ứng dụng lưu lựa chọn và gửi các tệp đã chọn.
- Những lần sau, ứng dụng tự gửi đến máy nhận đã lưu. Cửa sổ tiến độ tự đóng sau khi gửi thành công.
- Dùng menu system tray **Đổi máy nhận…** để đổi máy đích. Nếu tên tệp đã tồn tại, bản mới được lưu với hậu tố như `report (1).pdf`.

## Trường hợp thường gặp

- **Máy nhận chưa sẵn sàng:** mở Bluetooth Transfer trên máy nhận và kiểm tra biểu tượng ở system tray.
- **Không tìm thấy thiết bị:** ghép đôi hai máy trong Windows rồi bấm **Làm mới**.
- **Không tạo được thư mục nhận:** mở cửa sổ Bluetooth Transfer, chọn thư mục khác có quyền ghi, rồi lưu thiết đặt.
- **Một số tệp lỗi:** ứng dụng vẫn thử gửi các tệp còn lại; thông báo kết quả nêu số tệp gửi được và lý do lỗi.

Ứng dụng hiện nhắm đến Windows 10 build 19041 trở lên. Bản `publish-selfcontained` đã kèm .NET runtime, nhưng cần kiểm tra đường truyền trên hai máy có adapter Bluetooth thực tế trước khi dùng cho các tệp quan trọng. Tốc độ thực tế phụ thuộc adapter Bluetooth và thường thấp hơn Wi-Fi.
