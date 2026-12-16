# Bàn giao SIM-02 · Vòng đời USB

## Snapshot

- Issue [#5](https://github.com/tuandatng3838-debug/usb-safe-import/issues/5).
- Nhánh `feat/sim-02-usb-lifecycle`, commit mã `ce6a35a8ae64c16ed7c1d89d85910e4e765c204f`, dựa trên bản demo `9339bff`.
- Luồng WinForms và test dùng chung việc ghi nhận sự kiện, kiểm volume theo phiên và thu hồi quyền qua `AttachmentSessions`. Lỗi kiểm kê thu hồi mọi phiên, lỗi tra ổ thu hồi phiên của ổ tương ứng. Dữ liệu thử chỉ dùng fixture ghim trong repo.

## Kiểm tra

Windows 11 Enterprise build 26100, SDK 8.0.428. Lệnh thông thường gặp MSB4242 do manifest Emscripten .NET 6 thiếu trên host. Các lệnh dưới đây chạy với cấu hình resolver theo tiến trình.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release --filter 'FullyQualifiedName~UsbDeviceSourceTests|FullyQualifiedName~UsbDetachWhileReadingSecondSnapshot'
dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release
dotnet build UsbGuard/UsbGuard.csproj -c Release
git diff --check
```

- Demo gốc **158/158**. Snapshot SIM-02 đạt **8/8** ca lọc và **163/163** test Release. Build Release **0 cảnh báo, 0 lỗi**.
- Hai ổ cùng lúc, đổi thiết bị dùng lại ký tự ổ, sự kiện đến giữa lần tra mount và lỗi quan sát đều được kiểm. Khi rút ở lần đọc thứ hai, phép thử xác nhận tệp thứ nhất đã vào staging, sau đó không còn dữ liệu staging, đầu ra xuất hoặc bản ghi phiên. Audit hợp lệ.
- Trạng thái `SIMULATION_PASSED`. CI và Windows PnP trên guest chưa có bằng chứng cho snapshot này.

## Bước tiếp theo

- QA lặp lệnh trên đúng commit. Sau khi có guest Windows 11 Pro/Enterprise boot được và ảnh FAT32 chứa mẫu ghim, chạy ca gắn, rút và gắn lại bằng QEMU/QMP. Ghi `BusType USB`, ký tự ổ, thiết bị PnP và phiên app trước/sau. QEMU Portable 11.1.0 đã xác nhận trên máy, còn guest và ảnh USB chưa tìm thấy trong các thư mục lab đã kiểm tra.
- Giữ PR #11 theo điều kiện Portable Preflight hiện tại. Hai ca PP-E1 và PP-E2 vẫn chờ môi trường phù hợp.
