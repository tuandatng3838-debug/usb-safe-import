# Nghiệm thu trên máy Windows 11 Enterprise dành cho lab

Hạ tầng chuẩn bị hai USB lưu trữ thông thường có thể phân biệt theo instance ID. Ghi Windows build, phiên bản Sandbox nếu có, tài khoản thử, mã phiên và trạng thái hai USB trước khi đổi cấu hình. Giữ bản sao cấu hình chính sách ban đầu. Kiểm tra đường quản trị và bàn phím phục hồi hoạt động khi rút cả hai USB. Nếu không khôi phục được bằng đường này, dừng trước bước áp chính sách.

## Thử Group Policy thủ công

Nghiệm thu bổ sung trên Windows 10 Enterprise LTSC (`lab1`) đã đạt các ca Local Group Policy với hai USB vật lý và ca cài lần đầu với USB mass-storage ảo mới. Xem [checklist, bằng chứng và hoàn tác](handoffs/lab1-group-policy-remaining.md).

1. Với ứng dụng đã đóng, kiểm tra hai USB đọc được tệp mẫu bằng tài khoản thường. Trong Device Manager, ghi instance ID của đúng thiết bị lưu trữ thử. Đặt tên A cho USB được duyệt, B cho USB bị hạn chế.
2. Trên máy lab độc lập, quản trị viên mở Local Group Policy Editor, vào Computer Configuration → Administrative Templates → System → Device Installation → Device Installation Restrictions. Chọn chính sách ngăn cài thiết bị khớp device instance ID và nhập đúng ID của B. Ghi trạng thái tùy chọn áp cho thiết bị đã cài, chính sách hiệu lực và thời điểm làm mới. Tránh chọn ID của hub, lớp thiết bị hoặc bộ điều khiển dùng chung.
3. Thử theo từng trạng thái B mới cài lần đầu, B đã cài rồi cắm lại, B đã gắn khi chính sách đổi. Muốn thử lần đầu, dùng trạng thái máy lab sạch hoặc thiết bị thử tương ứng. Ghi trước/sau khi khởi động lại nếu Windows yêu cầu. Với mỗi ca, đối chiếu instance ID và thời gian với Device Manager hoặc nhật ký cài thiết bị, ghi rõ có volume hay không và phép đọc tệp mẫu có thành công không. Cắm A và kiểm tra lại quyền đọc dưới cùng tài khoản. Chỉ kết luận Windows chặn khi có bằng chứng chính sách đúng ID. Nếu chỉ kiểm được cài đặt, để kết luận về hạn chế đọc ở trạng thái chờ.
4. Khôi phục đúng giá trị chính sách ban đầu bằng đường quản trị dự phòng, làm mới chính sách, thực hiện cắm lại hoặc khởi động lại khi cần. Ghi bằng chứng A và B đọc được như ban đầu, bàn phím vẫn hoạt động và cấu hình hiệu lực đã trở về baseline. Hạ tầng ký kết quả chính sách và hoàn tác.

## Thử Windows Sandbox với PNG vô hại

1. Chạy `tools/New-SandboxSmoke.ps1` bằng Windows PowerShell. Script tạo một phiên trong thư mục tạm với ảnh 128 × 128 có hình tròn vàng trên nền xanh. Ghi lại RunId, đường dẫn Smoke.wsb và SHA-256. Script chỉ tạo tệp.
2. Trên máy lab đã có Windows Sandbox, đóng phiên Sandbox cũ sau khi người đang dùng xác nhận. Mở đúng Smoke.wsb vừa tạo. Trong guest, đến `LAB_PATH`, đếm đúng một tệp, mở sample.png bằng trình xem có sẵn và đối chiếu hình với mô tả. Ghi riêng thời điểm yêu cầu mở và ảnh chụp khi đã thấy ảnh.
3. Trong thư mục chia sẻ, thử tạo tệp văn bản và ghi đè ảnh bằng một bản sao mẫu. Cả hai thao tác phải bị từ chối. Kiểm SHA-256 trên host sau thử. Dùng một chuỗi đánh dấu để kiểm tra clipboard host → guest và guest → host. Kiểm tra guest không có giao diện mạng hoạt động ngoài loopback và không tới được điểm thử nội bộ mà host truy cập được.
4. Ghi kết quả từng ca cùng build Windows, phiên bản Sandbox và file WSB thực dùng. Khi chưa thấy ảnh, đánh dấu “đã yêu cầu mở, chưa xác minh hiển thị”. Giữ thư mục phiên tới khi đã xác nhận guest đóng. Sau đó người vận hành có thể xóa đúng thư mục UsbGuard-Smoke gắn với RunId.

| RunId | Máy/build/tài khoản | Ca và thiết bị | Kỳ vọng | Quan sát/bằng chứng | Đạt/chờ/lỗi | Người xác nhận |
|---|---|---|---|---|---|---|
| | | | | | | |

### Kiểm tra clipboard độc lập ngày 09/12/2026

RunId `ca8864d841b544e4a8cf10800813b1bc`, Windows 11 Enterprise build 26100, Windows Sandbox 0.8.114.0, tài khoản thường. Hồ sơ `Smoke.wsb` do `tools/New-SandboxSmoke.ps1` tạo từ `e9aee13` giữ `ClipboardRedirection=Disable`. Phiên thử thêm `LogonCommand` để guest đặt và đọc chuỗi đánh dấu trong clipboard của chính nó.

| Chiều | Đối chứng | Quan sát |
|---|---|---|
| Host → guest | Host đặt và đọc lại chuỗi của phiên thử | Guest không đọc được chuỗi của host trong 10 giây kiểm tra |
| Guest → host | Guest đặt và đọc lại chuỗi của phiên thử, xác nhận trên hộp thoại | Host không đọc được chuỗi của guest trong 90 giây kiểm tra và đã khôi phục clipboard ban đầu |

SHA-256 của `sample.png` trên host giữ nguyên sau ca thử. Kết quả clipboard áp dụng cho hồ sơ lab độc lập. Ca clipboard trên hồ sơ do ứng dụng tạo vẫn chờ kiểm tra trực tiếp.
