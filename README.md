# USB Safe Import

USB Safe Import là ứng dụng demo WinForms trên Windows. Ứng dụng kiểm tra các tệp mẫu đã ghim SHA-256, tái tạo mẫu hợp lệ bằng Worker trong AppContainer và mở kết quả trong Windows Sandbox.

## Điều kiện chạy

| Mục | Yêu cầu |
| --- | --- |
| Windows | Dùng Windows x64 từ Windows 10 bản 2004 (build 19041). Bản demo đã được thử trên Windows 11 Enterprise x64. |
| Runtime | Cài **.NET Desktop Runtime 8.0 x64** trước khi mở ứng dụng. ZIP dùng runtime cài trên máy cho cả ứng dụng và Worker. Dùng `dotnet --list-runtimes` để kiểm tra có `Microsoft.WindowsDesktop.App 8.0.x`. |
| Tài khoản và quyền ghi | Chạy `UsbGuard.exe` bằng tài khoản Windows thường. Tài khoản cần ghi được vào `%LocalAppData%\UsbGuard` và `%UserProfile%\UsbSafeImportViews`. |
| Windows Sandbox | Để **mở tệp đã kiểm tra**, dùng Windows Pro, Enterprise hoặc Education. Bật ảo hóa trong UEFI/BIOS, bật **Windows Sandbox** trong **Windows Features**, rồi khởi động lại và mở thử Sandbox. Nếu Sandbox thiếu hoặc tắt, ứng dụng khóa nút mở tệp. Bạn vẫn có thể kiểm tra tệp, xem lịch sử và xuất PDF. |
| Microsoft Defender | Cần `MpCmdRun.exe` và Defender phải quét được để duyệt tệp. Nếu thiếu công cụ hoặc lần quét lỗi, mẫu hợp lệ cũng có thể bị ghi **Không thể mở**. Phản hồi quét tiếng Anh đã được kiểm chứng. |

Microsoft đã kết thúc hỗ trợ .NET 8. Bản demo hiện dùng Desktop Runtime 8.0.34 x64 đã được kiểm thử. [Tải .NET 8 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) · [Cài Windows Sandbox](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-install)

## Tải và chạy bản demo

1. Mở run CI và tải artifact **UsbGuard-win-x64**. Lấy `UsbGuard-win-x64.zip` bên trong artifact. [Windows build and test, run 49279523654](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49279523654)
2. Giải nén **toàn bộ** ZIP vào một thư mục cục bộ. Giữ thư mục `Worker` cạnh `UsbGuard.exe`. Nếu ứng dụng báo thiếu tệp Worker, giải nén lại toàn bộ gói.
3. Chạy `UsbGuard.exe`. Khi có mục chưa đạt, banner sẽ hiện lý do. Xem đủ sáu nhóm qua **Cài đặt → Kiểm tra môi trường**.
4. Trong **Nhập tệp an toàn**, chọn **USB mô phỏng → Chỉ dùng lần này → Kiểm tra tệp**. `gold-circle.png` dự kiến hiện **Có thể mở** và `text-fake.png` bị chặn vì sai chữ ký. Chọn **Mở 1 tệp** để xem ảnh đã tái tạo. Sau khi đóng Sandbox, bấm **Xác nhận Sandbox đã đóng** trong ứng dụng.

ZIP từ run trên được dựng tại commit `762bc19e408fd8d16f9a4cf1c7511251ffac588b`. SHA-256 của `UsbGuard-win-x64.zip` là `409B060F78B43B010FB18262A7FC000EAA2722B3F8CBE221CCB5B4F4D31C8A6B`.

## Tài liệu dự án

- Hướng dẫn build từ mã nguồn, thử PDF/DOCX và xuất báo cáo. [USB Guard](UsbGuard/README.md)
- Quy trình nghiệm thu và điều kiện merge. [Checklist Portable Preflight](docs/Checklist-Portable-Preflight.md)
