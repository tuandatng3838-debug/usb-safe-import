# Task 6 — tiền kiểm Explorer theo danh tính trên lab1

Ngày 22/12/2026, checkout `integration/usb-safe-import-fat32`, base `e6e18a6904bae936912d4db0b47ae5d2cfc73c4c`. Lab1 Windows 10 IoT Enterprise LTSC 2021 build 19044, Defender 4.18.26110.10 đang chạy; Device Control Disabled, Sense không chạy. Chưa có bằng chứng giấy phép Defender for Endpoint. Hai USB Lexar F: và PNY G: FAT32, fixture `green-square.png` SHA-256 `B71EC64673F1A342F0F5DF8FD6633197C00E9327ACF9268C40B865A1D94841CB`.

## Bằng chứng

Thư mục `LAB_PATH`.

1. Giá trị user policy ghi trực tiếp trong HKU của LabUser không đủ để chặn đọc, dù LabUser không có quyền ghi khóa cha hoặc `Deny_Read`. Phép thử được hoàn tác, LocalService scheduled task dọn sạch.
2. Tải LGPO 3.0.2004.13001 từ Microsoft Security Compliance Toolkit, chữ ký Authenticode Valid Microsoft Corporation. SHA-256 executable `0C97F29543418B30340C4FF5D930D31E6196DD59C2CC74B6B890FA7B90C910C7`. Dùng `/u:LabUser` với registry.pol duy nhất cho `RemovableStorageDevices\{[lab-guid]}\Deny_Read=1`. `gpupdate /target:user /force` dưới LabUser exit 0, `Get-FileHash` PNY trả Access is denied. Người dùng xác nhận Explorer cũng Access is denied. `gpo-refresh.log`, `gpo-gpo-admin.log`.
3. Dịch vụ Windows thử nghiệm chạy qua SCM dưới `NT AUTHORITY\LOCAL SERVICE`, SID S-1-5-19, session 0, đọc đúng hash từ G: trong khi `Deny_Read=1`, không rút PNY giữa E01 và phép đọc. `gpo-service-real.txt`. Dịch vụ và vùng probe đã gỡ.
4. Phiên PowerShell áp GPO bị đóng khi chuyển phiên đăng nhập LabUser, nên lần hoàn tác đầu chưa hoàn tất. Tiến hành phục hồi độc lập elevated: xác minh thư mục MLGPO của riêng LabUser vốn absent, chỉ chứa `gpt.ini` và `User\Registry.pol`, hash pol đúng fixture đã tạo, gỡ đúng thư mục và policy thử; `gpupdate` dưới LabUser exit 0. Lexar cần cắm lại để làm mới trạng thái. `gpo-finished.txt`, `gpo-recovery-files.txt`, `gpo-rollback-reattach.log` xác minh policy root absent, PNY và Lexar Error 0, LabUser đọc đúng hash cả hai.

## Phạm vi và bước tiếp

E01 và tiền điều kiện E02/E04 đã qua trong phạm vi Local Group Policy riêng cho user. Chính sách này áp dụng theo lớp removable disk của user, cần kiểm thử tương thích cho các tài khoản đích khác và thiết bị lưu trữ không thuộc lớp removable. Đây là phép thử quyền đọc; chưa có IPC sản phẩm hoặc Worker dưới danh tính dịch vụ trong ca này. Không tạo snapshot VM.

Người dùng đã chọn dịch vụ giữ snapshot thô trong vùng riêng, dùng Worker để kiểm tra/tái tạo và chỉ trả đầu ra được duyệt. Không cung cấp IPC trả snapshot thô. Cần tích hợp dịch vụ, xác thực SID thực, dùng mã tệp theo phiên, bảo vệ vùng dữ liệu và Worker, kiểm thử E02–E03 sản phẩm cùng GPO rồi hoàn tác E04.

## Chẩn đoán E02 sau reset lab1 · 22/12/2026

- Guest Additions chạy lệnh dưới `LabHost\LabUser`. Đã gắn lại Lexar F: và PNY G:, giữ hash fixture ban đầu. Dịch vụ `UsbGuardImportService` chạy dưới `LOCAL SERVICE`. DLL chẩn đoán v3 đã đối chiếu SHA-256 `3D673BE4E5E45EAFFF455A109FF5F98537FC6761110ED091CBC081172D8CC62E`. DLL trước v3 được giữ tại `C:/Users/LabUser\AppData\Local\UsbGuardImportLab\service-before-v3.dll`.
- Lượt IPC `[lab-guid]` liệt kê và nhập `green-square.png` với hash ghim. Fixture scan và Defender đều trả `NoDetection`. Kết quả `CanOpen=false`, `OutputHash=null`, 0 đầu ra. Log dịch vụ lúc `15:33:27.5649278Z` ghi `InvalidDataException: AppContainer Worker exited with 0xC0000142`. Bản trích ở `C:/Users/LabUser\UsbGuard-E02-diag.txt` trên guest. Đây là lỗi khởi tạo DLL của tiến trình Worker, chưa xác định DLL hoặc điều kiện khởi tạo cụ thể.
- `Registry.pol` riêng của LabUser khớp hash file GPO thử. Sau `gpupdate /target:user /force`, chưa thấy `Deny_Read` trong HKCU và LabUser vẫn đọc được PNY với hash đúng. Lượt IPC vừa rồi dùng được để tái hiện lỗi Worker. E02 vẫn chờ chạy dưới GPO có hiệu lực. Không ghi đè thư mục GPO trong lượt này.
- Truy vấn Application Event Log từ 15 giây trước đến 75 giây sau lần lỗi không trả sự kiện lỗi/cảnh báo hoặc sự kiện nhắc đến UsbGuard. Bước tiếp theo là khoanh vùng môi trường khởi tạo Worker dưới `LOCAL SERVICE` session 0 và kiểm tra vì sao GPO chưa có hiệu lực trên desktop của LabUser. Chạy lại E02 khi cả hai điều kiện được xác minh, sau đó thực hiện các ca E03 còn thiếu và E04. Đã đối chiếu đầu mối Task 6 trong `WORK-TREE.md`.

Nguồn tham khảo: [ADMX Removable Storage](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-removablestorage), [Microsoft Security Compliance Toolkit](https://learn.microsoft.com/en-us/windows/security/operating-system-security/device-management/windows-security-configuration-framework/security-compliance-toolkit-10), [Device Control theo danh tính](https://learn.microsoft.com/en-us/defender-endpoint/device-control-policies), [mẫu Microsoft Device Control](https://github.com/microsoft/mdatp-devicecontrol).
