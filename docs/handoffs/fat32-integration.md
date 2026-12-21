# Bàn giao · Tích hợp bản sửa FAT32

## Phạm vi và checkout

- Tích hợp công cụ `tools/Run.ps1`, `tools/Test-Affected.ps1`, bản đồ kiến trúc và hướng dẫn từ workspace chính vào nhánh ứng viên `integration/usb-safe-import-fat32`.
- Gốc hậu demo `ffc493b`, hợp nhất tài liệu đã commit từ `main` tại `07b64fc`, tích hợp trình chạy tại `70da99d`, cherry-pick bản vá `5143d22` thành `edf7a6f0bbb1a8ccbee5d1e8e5e868d2452a7541`. Checkout `D:/ai_located/projectUSB-fat32-integration`. Source App, Worker và test trùng `5143d22` trong các thư mục được kiểm tra. Workspace `main` vẫn giữ các chỉnh sửa đang làm.
- Giữ SDK `8.0.428` theo baseline hậu demo. Trên máy lab, lệnh mặc định tái hiện `MSB4242` do thiếu manifest Emscripten .NET 6. Dùng biến `MSBuildEnableWorkloadResolver=false` riêng trong các tiến trình build/test/publish; không đổi cấu hình SDK của máy.
- Gói ứng viên: [ZIP self-contained](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/UsbGuard-win-x64-self-contained-edf7a6f.zip>), SHA-256 `8446A01BE705DA43DA70A2A369B16F5AB536BA0B68864F82D9F0530F77D462C1`. Đã đối chiếu 735 entry ZIP với thư mục publish và 245 entry Worker manifest. [Log](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/package-verification.log>)

## Kiểm tra tự động

| Lệnh | Kết quả |
| --- | --- |
| `pwsh -NoProfile -File tools/Run.ps1 full` | Release build exit 0, 0 cảnh báo, 0 lỗi. xUnit 256/256 PASS, exit 0. [TRX](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/results.trx>) |
| `tools/Run.ps1 plan`, `tools/Run.ps1 test` | Lựa chọn 0 test bị ảnh hưởng; 256 kết quả PASS từ cache, cả hai exit 0. |
| `tools/Publish-PortableDemo.ps1` | App và Worker self-contained win-x64, kiểm manifest/ZIP đạt. |
| `dotnet run --project tools/AppContainerSmoke/AppContainerSmoke.csproj -c Release` | Exit 0. Sáu fixture đạt, mẫu sửa và fixture text bị từ chối. Hai đối chứng host kết nối, guest AppContainer đọc file bị từ chối, loopback timeout và listener không có kết nối từ lượt cô lập. [Log](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/appcontainer-smoke.log>) |

## Kiểm tra USB vật lý ngày 21/12/2026

Windows 11 Enterprise lab, tài khoản `zbook`, session 1, App PID `34148`, đúng file thực thi từ thư mục publish đã đối chiếu SHA từng entry ZIP. A là Lexar FAT32 E:, B là PNY FAT32 F:, cùng PnP và GUID volume với biên bản [A/B trước đó](usb-ab-lifecycle.md). Chỉ đọc fixture ghim SHA-256.

- **Tái hiện trước sửa:** assembly `ffc493b` báo `OperationCanceledException`, lỗi Win32 87 khi truy vấn thuộc tính handle của Lexar. [Log](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/fat32-before.log>)
- **Đọc sau sửa:** chính DLL của ứng viên `edf7a6f` đọc thành công `green-square.png` trên cả A và B; mỗi lần 290 byte, SHA-256 `B71EC64673F1A342F0F5DF8FD6633197C00E9327ACF9268C40B865A1D94841CB`. [A](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/fat32-after-A.log>) · [B](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/fat32-after-B.log>)
- **WinForms A/B:** Lexar nhập PNG thành công với run `d5e7770a7f754c758e16d6f9f13ebf12`. Cấp quyền một lần B từ tab Quản lý USB, mở danh sách A, rút A. UI báo ổ thay đổi, B còn nút Chọn tệp và nhập thành công run `43ff7995da0c4868baa1bc68330cd525` không phải cấp quyền lại. Cả hai run Defender `NoDetection`, hash output `41CF605EBA27AF9F281D59084B5D9884316F167640531E0E32498B548B7E2EA3` khớp SQLite và file published. [UI khi rút A](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/ui-A-removed.log>) · [Quyền B giữ lại](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/ui-B-retained.log>) · [SQLite](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/candidate-imports.log>)
- **Cắm lại A:** người vận hành cắm lại Lexar, Windows cấp E: và GUID volume như trước. UI yêu cầu cấp quyền mới, `gold-circle.png` nhập thành công run `26ad22d57c5140508128626b02aff2ee`; phiên `4b579ce0567f4641b5b9e8a4d589b5c1` khác `bf68051f8d67437691cd0b6f586aaeb9` của lượt A đầu. [UI](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/ui-A-replug.log>) · [SQLite](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/db-A-replug.log>)

- **Hủy lượt nhập WinForms đang chạy:** hai fixture trên Lexar được chọn, người vận hành bấm Kiểm tra tệp. Lúc 15:35:46.205, UI hiện đang kiểm tra. Lúc 15:35:46.572, E: biến mất trong khi F: vẫn gắn. Lúc 15:35:46.899, UI báo đã hủy lượt kiểm tra. Staging giữ nguyên 0, published giữ nguyên 48 tệp. Log snapshot SQLite và hash các tệp staging/published trước và sau giống byte, SHA-256 `F95AD21437B5C923FD36B84E35F52BCAE3C2F96E36F496EC28642484B6BB4E54`. [Quan sát](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/cancel-attempt/physical-read-observation.log>) · [Đối chiếu](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/cancel-attempt/before-after-verification.log>)
- Phép đo snapshot ngoài WinForms trên ứng viên có hai lượt chờ 90 giây hết hạn trước thao tác rút (lượt cuối hết hạn khoảng sáu giây trước phép thử UI thành công). Phép đo gắn stack với thao tác rút vẫn có bằng chứng đạt trên mã nguồn giống hệt ở `5143d22`; ứng viên có bằng chứng đọc hai ổ và hủy trong luồng nhập thật như trên. [Log thử lại](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/fat32-physical-removal-attempt2.log>).
- Lab đóng app exit 0. Sau khi trả thư mục gốc, lần đối chiếu đầu phát hiện 45 file published có trong bản ghi trước thử đang nằm tại thư mục lab đã lưu. Đã khôi phục đúng từng path từ bản lưu, chỉ sao chép file thiếu sau khi đối chiếu SHA-256. Manifest của 51 file gốc trước/sau khớp byte, SHA-256 `1889061FF04EE6432C14A4E2038F608597EE30C8FB9A9E8BD8D2EFF87AECEB51`. [Log khôi phục](<D:/ai_located/UsbGuard FAT32 Candidate 20261221-152450/user-data-restoration.log>)

## Kết luận và việc tiếp theo

- Checklist tích hợp FAT32, full automated regression, portable package, đối chứng vật lý A/B và luồng WinForms gắn/rút/cấp lại/hủy nhập đạt trên ứng viên; đã kiểm tra lại lookup tree và cập nhật trạng thái. Bản đóng gói trỏ đến chính commit đã kiểm thử `edf7a6f`.
- Bàn giao bản ứng viên trên nhánh hậu demo cục bộ. Giữ các cổng nghiệm thu PP-E1, PP-E2, tài khoản Guest1, clipboard hai chiều profile ứng dụng, Group Policy và Helper/Explorer như [kế hoạch](../USB_Safe_Import_Ke_Hoach_Cuoi.md). Không có kiểm thử lại Windows Sandbox/clipboard trong task FAT32 này.
