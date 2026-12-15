# USB Safe Import

USB Safe Import là ứng dụng demo WinForms trên Windows. Ứng dụng kiểm tra các tệp mẫu đã ghim SHA-256, tái tạo mẫu hợp lệ bằng Worker trong AppContainer và mở kết quả trong Windows Sandbox.

## Điều kiện chạy

| Mục | Yêu cầu |
| --- | --- |
| Windows | Dùng Windows x64 từ Windows 10 bản 2004 (build 19041). Bản demo đã được thử trên Windows 11 Enterprise x64. |
| Runtime | Gói **UsbGuard-win-x64-self-contained** đã kèm .NET Desktop Runtime 8 x64 cho ứng dụng và Worker. Máy demo không cần cài .NET riêng. |
| Tài khoản và quyền ghi | Chạy `UsbGuard.exe` bằng tài khoản Windows thường. Tài khoản cần ghi được vào `%LocalAppData%\UsbGuard` và `%UserProfile%\UsbSafeImportViews`. |
| Windows Sandbox | Để **mở tệp đã kiểm tra**, dùng Windows Pro, Enterprise hoặc Education. Bật ảo hóa trong UEFI/BIOS, bật **Windows Sandbox** trong **Windows Features**, rồi khởi động lại và mở thử Sandbox. Trên Windows Home hoặc khi Sandbox tắt, ứng dụng khóa nút mở tệp. Bạn vẫn có thể kiểm tra tệp, xem lịch sử và xuất PDF. |
| Microsoft Defender | Cần `MpCmdRun.exe` và Defender phải quét được để duyệt tệp. Nếu thiếu công cụ hoặc lần quét lỗi, mẫu hợp lệ cũng có thể bị ghi **Không thể mở**. Phản hồi quét tiếng Anh đã được kiểm chứng. |

Máy Windows Home và Pro x64 dùng cùng một ZIP. Microsoft đã kết thúc hỗ trợ .NET 8, phiên bản runtime được đóng kèm trong bản demo này. [Vòng đời .NET 8](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) · [Cài Windows Sandbox](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-install)

## Tải và chạy bản demo

1. Mở run CI thành công mới nhất và tải artifact **UsbGuard-win-x64-self-contained**. Lấy `UsbGuard-win-x64-self-contained.zip` bên trong artifact. [Windows build and test](https://github.com/tuandatng3838-debug/usb-safe-import/actions/workflows/windows.yml)
2. Giải nén **toàn bộ** ZIP vào một thư mục cục bộ. Giữ thư mục `Worker` cạnh `UsbGuard.exe`. Nếu ứng dụng báo thiếu tệp Worker, giải nén lại toàn bộ gói.
3. Chạy `UsbGuard.exe`. Khi có mục chưa đạt, banner sẽ hiện lý do. Xem đủ sáu nhóm qua **Cài đặt → Kiểm tra môi trường**.
4. Trong **Nhập tệp an toàn**, chọn **USB mô phỏng → Chỉ dùng lần này → Kiểm tra tệp**. `gold-circle.png` dự kiến hiện **Có thể mở** và `text-fake.png` bị chặn vì sai chữ ký. Khi Windows Sandbox khả dụng, chọn **Mở 1 tệp** để xem ảnh đã tái tạo. Sau khi đóng Sandbox, bấm **Xác nhận Sandbox đã đóng** trong ứng dụng.

Workflow cũng cung cấp artifact **UsbGuard-win-x64** cho máy đã cài .NET Desktop Runtime 8 x64. Với artifact này, trình khởi chạy .NET mặc định tìm runtime cùng phiên bản chính, nên nếu máy chỉ có .NET 9 hoặc .NET 10 thì ứng dụng vẫn yêu cầu .NET 8. `global.json` ghim SDK 8.0.428 dùng khi build từ mã nguồn. [Cách .NET chọn SDK và runtime](https://learn.microsoft.com/en-us/dotnet/core/versions/selection)

## Tài liệu dự án

- Hướng dẫn build từ mã nguồn, thử PDF/DOCX và xuất báo cáo. [USB Guard](UsbGuard/README.md)
- Quy trình nghiệm thu và điều kiện merge. [Checklist Portable Preflight](docs/Checklist-Portable-Preflight.md)
