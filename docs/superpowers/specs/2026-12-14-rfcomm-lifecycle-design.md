# Bluetooth Transfer Lifecycle Review Design

## Intent
Rà soát toàn bộ ứng dụng Bluetooth Transfer, xác nhận Release build và xử lý lỗi có thể chứng minh trong vòng đời dịch vụ nhận RFCOMM để khởi động thất bại không để lại trạng thái listener/provider nửa vời.

## Goals
- Giữ nguyên WPF, .NET 9, giao thức BFT1 và luồng sử dụng hiện tại.
- Chỉ công bố dịch vụ nhận là sẵn sàng sau khi bind và quảng bá thành công.
- Dọn listener/provider khi khởi động thất bại hoặc ứng dụng thoát.
- Build Release thành công và ghi nhận giới hạn kiểm thử trên phần cứng Bluetooth.

## Non-goals
- Viết lại kiến trúc, thay giao thức hoặc thêm phụ thuộc.
- Thay đổi lựa chọn thư mục mặc định, giao diện, cài đặt SendTo/Startup.
- Khẳng định tương thích thực tế với adapter Bluetooth khi không có máy thử.

## Approaches
1. **Chỉ báo cáo:** không chỉnh mã; không khắc phục trạng thái nửa vời.
2. **Sửa vòng đời tại chỗ (đề xuất/chọn):** khởi tạo listener/provider cục bộ, chỉ gán thành trạng thái hoạt động sau khi bind và quảng bá thành công; rollback khi lỗi và dispose đủ tài nguyên. Giữ thay đổi nhỏ và tương thích.
3. **Viết lại dịch vụ nhận:** tách state machine và thêm tầng kiểm thử mới; phạm vi lớn hơn bằng chứng hiện có.

## Constraints and decisions
- Nền tảng giữ nguyên `net9.0-windows10.0.19041.0`.
- Không thêm package hay thay đổi giao thức.
- Đã được giao quyền tự chốt phạm vi; chọn cách 2.
- Workspace ban đầu không có Git metadata; sandbox không cho ghi vào `.git/index`, nên commit được tạo qua giao diện GitHub và không có lịch sử local để đối chiếu.

## Builder calls
- Build Release là xác nhận tự động chính; kiểm thử truyền tệp đầu-cuối cần hai máy Windows đã ghép đôi và adapter thật.
- Các ghi chú rà soát sẽ phân biệt lỗi xác định từ code với giới hạn cần kiểm chứng trên thiết bị.
