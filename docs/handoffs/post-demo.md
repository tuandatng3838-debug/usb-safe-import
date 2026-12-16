# Bàn giao nhánh hậu demo · 16/12/2026

## Snapshot và kiểm tra

Nhánh `integration/usb-safe-import-post-demo` bắt đầu từ bản công bố `9339bff`. Snapshot mã đã kiểm tra là `ffb358d`. Bản demo và [PR #11](https://github.com/tuandatng3838-debug/usb-safe-import/pull/11) vẫn ở `9339bff`. Các commit của nhánh hậu demo đang ở máy phát triển.

| Hạng mục | Commit trên nhánh này | Bằng chứng |
| --- | --- | --- |
| SIM-02 (#5) | `ce6a35a` | Phát hiện phiên USB mất hiệu lực trong lúc đọc, kể cả khi ký tự ổ được dùng lại. [Handoff](sim-02.md) |
| SIM-09 (#9) | `c7f1c7f` | Test ranh giới phản hồi Worker gồm quota, độ dài, exit code, hủy khi đang đọc hoặc chờ kết thúc, và từ chối công bố phản hồi vượt hạn. |
| SIM-03 (#3) | `c68dcd3` | Dry-run có xác nhận riêng và 0 lần ghi vào backend hoặc journal. Kiểm lỗi từng bước và xác minh không khớp. |
| SIM-04 (#2) | `ffb358d` | Kiểm cả hai yếu tố xác nhận, SID, token quản trị, UAC khác tài khoản, thay baseline và phát lại trong mô hình. |

Trên Windows 11 Enterprise build 26100 và SDK 8.0.428, build Release đạt **0 cảnh báo, 0 lỗi** và toàn bộ **188/188** test qua. Dùng `MSBuildEnableWorkloadResolver=false` trong tiến trình chạy vì máy phát triển thiếu manifest Emscripten .NET 6. Chưa có run GitHub Actions cho snapshot này.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet build UsbGuard/UsbGuard.csproj -c Release
dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release
dotnet run --project tools/AppContainerSmoke/AppContainerSmoke.csproj -c Release
```

Smoke AppContainer cùng snapshot thoát với mã 0. Sáu mẫu ghim qua kiểm tra, mẫu chỉnh sửa và mẫu văn bản bị từ chối. Hai lượt đối chứng đọc được sentinel và kết nối loopback. Worker cô lập báo `File=DENIED`, probe loopback hết thời gian và listener không quan sát kết nối trong cửa sổ thử. Smoke thực hiện trên host Windows phát triển. Cần lặp trên VM mục tiêu theo ma trận.

## Ảnh USB QEMU

- [Ảnh raw FAT32](<D:/ai_located/UsbGuard QEMU SIM-02/usb-fixtures-fat32.img>), label `USB_SIM02`, SHA-256 `6593ED5ABF84187433E30EDB951557F0EB407AACD658DC9253E8148876F85288`. Dùng GNU mtools 4.0.50 để tạo phân vùng FAT32. Giải nén bằng 7-Zip và đối chiếu SHA-256 ba tệp với pin trong `DemoFixtureManifest`. [Log kiểm tra](<D:/ai_located/UsbGuard QEMU SIM-02/verify-fat32.log>)
- QEMU 11.1.0 nhận ảnh làm raw block node chỉ đọc. Smoke QMP qua stdio gắn thiết bị, nhận `DEVICE_DELETED` đúng ID, rồi gắn lại cùng ID. Phiên QEMU này chỉ kiểm thiết bị ảo. Windows guest và UsbGuard chưa chạy trong phiên đó. [Log QMP](<D:/ai_located/UsbGuard QEMU SIM-02/qmp-smoke.log>)
- Khi có guest Windows 11 boot được, dùng cùng ảnh ở chế độ chỉ đọc và ghi `BusType USB`, ký tự ổ, PnP và phiên app. Giữ kết quả sau khi rút và thử lại với USB vật lý theo ma trận.

## Phần còn chờ

Bổ sung IPC test host, nhật ký bền vững và khôi phục giao dịch, luồng mô phỏng dịch vụ nhập và các ca nghiệm thu trình xem. PP-E1/PP-E2, USB vật lý, Group Policy và hoàn tác, Windows Hello/UAC, quyền đọc Explorer theo danh tính, clipboard trên profile do app tạo và nghiệm thu toàn hệ thống vẫn cần bằng chứng của cấu hình mục tiêu.
