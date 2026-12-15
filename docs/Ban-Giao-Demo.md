# Bàn giao demo USB Safe Import

**Bàn giao ngày 14/12/2026.** Ứng viên Windows x64 tại `347f66720f2fa654044378219867fd6a89e94c35` trên nhánh `integration/usb-safe-import-demo` đã qua demo bằng USB mô phỏng và sẵn sàng để review. PR này bàn giao bản chạy thử và bằng chứng. Nghiệm thu Group Policy, hoàn tác và USB vật lý vẫn đang chờ lab. [PR #11](https://github.com/tuandatng3838-debug/usb-safe-import/pull/11)

Checkout tích hợp trên máy phát triển là `C:/Users/zbook/.codex/worktrees/usb-demo-integration/projectUSB`. Gói bàn giao cục bộ `Ban-giao-USB-Safe-Import-347f667.zip` có bản Release, mẫu ghim, ảnh chụp Sandbox, báo cáo của phiên thử và checklist. SHA-256 của ZIP Release `USB-Safe-Import-win-x64-347f667.zip` là `23E3A569786E48ACF804A3BD492EEAF29DF23582F6DC68D506CECEC71A7B8A21`.

Luồng mặc định chỉ chọn PNG chuẩn và PNG giả. PDF raster và DOCX là hai lựa chọn bổ sung trong USB mô phỏng. Đường nhập USB Windows giới hạn ở PNG đã ghim, kiểm volume và handle theo phiên gắn, dừng nhập khi mất theo dõi thiết bị và ghi quyết định vào nhật ký SQLite.

## Chạy demo và lưu bằng chứng

1. Giải nén toàn bộ gói ứng dụng vào một thư mục. Giữ thư mục `Worker` cạnh `UsbGuard.exe`. Máy chạy cần .NET 8 Desktop Runtime x64. Dùng tài khoản thường để mở ứng dụng. Kiểm tra Microsoft Defender và Windows Sandbox trên máy demo trước khi trình diễn.
2. Vào **Nhập tệp an toàn**, chọn **USB mô phỏng**, rồi **Chỉ dùng lần này**. Giữ `gold-circle.png` và `text-fake.png` được chọn rồi bấm **Kiểm tra tệp**. Đối chiếu hai kết quả, gồm lý do chữ ký PNG sai tại tệp giả.
3. Bấm **Mở 1 tệp**. Trong Windows Sandbox, đối chiếu ảnh hiển thị. Mở thư mục **Clean** để xác nhận chỉ có PNG đã dựng lại, rồi thử tạo thư mục để kiểm quyền ghi. Với ca tài liệu tùy chọn, chọn thêm `raster-sample.pdf` hoặc `plain-sample.docx` ở bước 2. Với PDF, xác nhận Edge hiển thị đủ hai trang. Với DOCX, xác nhận tab trong Sandbox hiển thị hai đoạn tiếng Việt đã tái tạo.
4. Chụp trạng thái ứng dụng và kết quả quan sát trong guest. Sau khi đóng Windows Sandbox, bấm **Xác nhận Sandbox đã đóng**. Nếu lượt xem vừa được yêu cầu, đợi đủ 30 giây rồi xác nhận lại. Nếu lần mở lỗi, giữ mã phiên và thử lại sau khi Sandbox khả dụng.
5. Trong **Lịch sử demo**, bấm **Kiểm tra nhật ký**. Chọn một dòng của phiên vừa chạy và bấm **Xuất báo cáo PDF**. Đối chiếu nguồn, phiên gắn, quyết định thiết bị, tên tệp, kết quả engine, hash và phiên bản ứng dụng với phiên đã chọn.

Để dựng lại từ mã nguồn, chạy lệnh ở thư mục gốc bằng SDK đã ghim trong `global.json`.

```powershell
dotnet --version
dotnet build UsbGuard/UsbGuard.csproj -c Release
dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release
dotnet publish UsbGuard/UsbGuard.csproj -c Release -r win-x64 --self-contained false
```

## Mốc nghiệm thu

| Ca | Bằng chứng trên `347f667` | Bằng chứng còn cần |
| --- | --- | --- |
| Build, test, publish | Windows 11 Enterprise build 26100, SDK 8.0.428. Build Release 0 lỗi, 0 cảnh báo. QA độc lập trên Git archive đạt 144/144 test. Gói publish x64 có Worker. [CI Windows trên ứng viên](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49238448106) | Chạy lại trên SHA ứng viên tiếp theo nếu mã ứng dụng thay đổi. |
| Nhập mẫu và báo cáo | Phiên `a7ec90ad902c423499531170a295685b` ghi PNG, PDF raster và DOCX đã tái tạo cùng PNG giả bị từ chối. Defender và Worker chạy thật. Báo cáo hai trang khớp nguồn, phiên gắn, quyết định, kết quả engine và hash trong SQLite. | Ghi mã phiên và lưu báo cáo khi diễn tập trên máy nộp bài. |
| Windows Sandbox | Bản 0.8.114.0 hiển thị PNG, hai trang PDF trong Edge và hai đoạn văn bản DOCX. Guest chỉ thấy ba đầu ra đã duyệt. Thử ghi bị từ chối, guest không có tuyến mặc định IPv4/IPv6. Hồ sơ đặt `ClipboardRedirection=Disable`. | Kiểm truyền clipboard hai chiều trong phiên kiểm tra riêng. |
| Bàn phím và DPI | Luồng mặc định qua bàn phím ở 150% từ chọn USB đến mở, đóng Sandbox và vào lịch sử. Phiên `321bfd265908471f81be3a32d9317b2d` ghi đúng một PNG đã mở. Kiểm được vùng hiển thị của 15 điều khiển chính ở 144 DPI thông thường và 96 DPI logic theo chế độ tương thích của tiến trình. | Lặp lại trên màn hình thực đặt 100% và quan sát ba người mới thực hiện luồng chính cùng một ca lỗi. |
| USB vật lý và Group Policy | Ca tự động kiểm quyền phiên gắn và các trạng thái từ chối. | Dùng USB A được duyệt và USB B chưa duyệt. Trên lab, thử USB mới, USB từng cài, thay ổ cùng ký tự, rút giữa lúc đọc, đọc khi app bật và đã đóng dưới tài khoản thường, rồi hoàn tác và xác nhận lại cả A, B. |

Máy phát triển gặp MSB4242 do bộ phân giải workload. Build, test và publish cục bộ trên ứng viên dùng `$env:MSBuildEnableWorkloadResolver = 'false'` cho riêng tiến trình PowerShell. Hai ca thử lại khi Sandbox bận và hủy hoặc rút mô phỏng trong lúc Defender quét đã được ghi trên bản `56cce52`. [Chi tiết các ca và SHA](https://github.com/tuandatng3838-debug/usb-safe-import/pull/11)

## Việc tiếp theo trên lab

1. Có thể dùng VM Windows tự host với QEMU. Tạo hai ảnh đĩa vô hại, gắn dưới dạng `usb-storage`, rồi xác nhận Windows guest thấy hai mã PnP phân biệt và nhận sự kiện cắm/rút. Chỉ áp chính sách thủ công trong guest được duyệt sau khi lưu baseline và tạo snapshot dự phòng. [USB emulation của QEMU](https://www.qemu.org/docs/master/system/devices/usb.html) · [Chính sách thiết bị của Windows](https://learn.microsoft.com/en-us/windows/client-management/client-tools/manage-device-installation-with-group-policy)
2. Chạy đối chứng A/B khi app bật và đã đóng. Ghi kết quả cài thiết bị, sự hiện diện của volume và quyền đọc. Thực hiện quy trình hoàn tác, rồi kiểm lại A, B và các thiết bị thiết yếu. Ca QEMU ghi là **VM với USB giả lập**. Ca vật lý cần hai USB thật.
3. Với mỗi ca, giữ mã ca, phiên gắn, SHA, Windows build, phiên bản Sandbox, tài khoản, ID của A/B, chính sách hiệu lực, thời gian và kết quả quan sát. Dùng ma trận để cập nhật mức xác minh. Helper và chế độ hạn chế Explorer tiếp tục theo phiếu lab riêng. [Ma trận](LAB-MATRIX.md) · [Endpoint Lab](Endpoint-Lab.md) · [Helper và Explorer](Helper-Explorer-Lab.md)

## Hoàn tác trong lab

Dùng bản sao cấu hình ban đầu và đường quản trị dự phòng đã kiểm tra trước khi áp chính sách. Sau hoàn tác, đối chiếu chính sách hiệu lực, thử đọc lại cả hai USB và xác nhận bàn phím hoặc chuột thiết yếu vẫn dùng được. Nếu có cấu hình do domain hoặc MDM thay đổi trong thời gian thử, chuyển việc xử lý xung đột cho người quản trị phụ trách. [Quy trình Group Policy và Windows Sandbox](Endpoint-Lab.md) · [Phiếu thử Helper và Explorer](Helper-Explorer-Lab.md)

## Mã nguồn và hướng dẫn chi tiết

- [Hướng dẫn ứng dụng và lịch sử demo](../UsbGuard/README.md)
- [Kế hoạch demo ngày 14/12/2026](superpowers/plans/2026-12-14-usb-safe-import-demo.md)
- [Phép thử Worker AppContainer](Worker-AppContainer-Lab.md)
- [Kế hoạch và tiêu chí nghiệm thu](USB_Safe_Import_Ke_Hoach_Cuoi.md)
