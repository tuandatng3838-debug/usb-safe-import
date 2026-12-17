# Nguyên tắc làm việc trên Windows lab

## Chuẩn bị đúng lượt thử

- Đọc issue hoặc checklist nghiệm thu, [bản đồ tra cứu](WORK-TREE.md) và bàn giao gần nhất. Ghi Run ID, giờ, Windows edition/build, SHA commit và SHA-256 của đúng ZIP. Kiểm hash trước khi giải nén, rồi ghi rõ gói và tiến trình dùng trong từng phép thử.
- Giữ Codex và cache trong phiên Windows làm việc. Dùng tài khoản quyền thường riêng khi ca thử cần hồ sơ sạch. Ghi tài khoản, mức token, session ID, PID và đường dẫn executable. Với UsbGuard, kiểm tra `%LOCALAPPDATA%\UsbGuard` và `%USERPROFILE%\UsbSafeImportViews` trước lần mở ứng dụng.

## Chạy từ dòng lệnh

- Ưu tiên CLI. Với ca WinForms cần thao tác thật, dùng UI Automation từ dòng lệnh, chọn cửa sổ theo PID và điều khiển theo tên hoặc loại. Đọc lại trạng thái sau mỗi thao tác làm thay đổi UI. Khi quyền truy cập hoặc trạng thái cửa sổ yêu cầu người vận hành, ghi rõ bước họ thực hiện.
- Người vận hành khởi động cầu nối một lần trong PowerShell của tài khoản lab. Từ phiên Codex, dùng các lệnh định sẵn của cầu nối và xác minh danh tính cùng PID trước khi thu kết quả. Dùng `Stop` khi đã xong với cầu nối. Nếu PowerShell cần đổi execution policy để chạy script lab, dùng phạm vi `Process` khi chính sách máy cho phép. [Cách dùng cầu nối đã thử](handoffs/demo-clean-account.md#cầu-nối-dòng-lệnh)
- Ghi riêng ngữ cảnh `runas` trên desktop đang làm việc và phiên đăng nhập riêng của tài khoản lab. Khi lỗi phụ thuộc ngữ cảnh, dùng **Switch user** để đo đối chứng trên desktop lab rồi quay lại phiên Codex.

## Xác minh, chẩn đoán và bàn giao

- Với Windows Sandbox, ghi riêng trạng thái tính năng Windows, đăng ký gói và alias theo tài khoản, kết quả `wsb.exe --raw list` với mã thoát, stdout, stderr và thời gian, rồi kết quả mở guest từ ứng dụng. Lưu probe trước và sau mỗi thay đổi. Giữ hành vi dừng an toàn khi ứng dụng chưa xác minh được trạng thái Sandbox.
- Trong ca mở tệp, dùng fixture ghim theo hash và kiểm share chỉ đọc trong guest. Ca UI cần bằng chứng từ luồng thật, gồm tệp hiển thị, xác nhận đóng và PDF xuất từ giao diện nếu checklist yêu cầu. Đối chiếu ảnh, audit và PDF theo cùng mã phiên. Ghi rõ báo cáo xuất trước hay sau khi đóng Sandbox.
- Để log, ảnh và PDF theo từng Run ID. Khi kết thúc, chốt từng tiêu chí theo trạng thái **Đạt**, **Lỗi** hoặc **Chờ**, ghi điều kiện còn thiếu và bước tiếp theo. Cập nhật bản đồ và file bàn giao theo [checklist hoàn tất task](../WORKFLOW.md#task-completion). [Ví dụ bàn giao khi mục C còn chờ](handoffs/demo-clean-account.md)
