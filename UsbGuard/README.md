# USB Guard (C# / .NET 8, WinForms)

Hệ thống 3 lớp + xác thực: Lớp 0 (Windows Hello / mật khẩu) → Lớp 1 (giám sát USB, chống BadUSB, read-only)
→ Lớp 2 (quét heuristic + VirusTotal, CDR cho Office/PDF/ảnh) → Lớp 3 (Windows Sandbox, không mạng, chỉ đọc).

## Build & chạy
Yêu cầu: Windows 10/11, .NET 8 SDK, Visual Studio 2022 (hoặc `dotnet`).

    dotnet restore
    dotnet build -c Release
    dotnet run            # app tự xin quyền Administrator (manifest)

## Kiểm thử
- EICAR: tạo file .txt chứa chuỗi EICAR trên USB → phải báo "Nguy hiểm".
- Word có macro (.docm) → sau CDR ra .docx không còn vbaProject.bin.
- Windows Sandbox: bật trong "Turn Windows features on or off" (chỉ Win Pro/Enterprise/Education).

## Dữ liệu
%LocalAppData%\UsbGuard\ : usbguard.db (SQLite), Clean\ (file sạch), session.wsb.

## Việc còn lại
- Engine Defender (`IScanEngine`), hash chain cho nhật ký, chế độ xác thực 2 bước (Hello + mật khẩu), unit test.
- Xuất báo cáo PDF, đóng gói installer.
