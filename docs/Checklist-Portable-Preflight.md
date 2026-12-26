# Portable Preflight cho USB Safe Import

## Mục tiêu và phạm vi

Phát hành một ZIP `win-x64` từ CI, chạy bằng tài khoản thường trên Windows có .NET 8 Desktop Runtime x64. App chỉ hiện banner khi có điều kiện môi trường chưa đạt. Khi Windows Sandbox không khả dụng, app khóa chức năng mở tệp và vẫn cho kiểm tra tệp, xem lịch sử, xuất PDF. Demo chỉ dùng mẫu ghim theo hash, Worker chạy trong AppContainer và Sandbox dùng share chỉ đọc.

Triển khai trên `integration/usb-safe-import-demo` trong worktree `C:/Users/LabUser/.codex/worktrees/usb-demo-integration/projectUSB`. Mốc bàn giao ứng dụng là `347f66720f2fa654044378219867fd6a89e94c35`. Lần kiểm tra gần nhất, nhánh tích hợp sạch ở `a07ac26b7dcfbed2de1b024cbd150bcbb3f666ed` và chỉ khác mốc ứng dụng ở tài liệu bàn giao. Patch gốc đã được áp sạch thành commit `830debc9a43f37df6eb11b85ca9d4f7e6b869243`. Bằng chứng bàn giao dùng làm mốc đối chiếu khi kiểm ứng viên mới. [Bàn giao demo](Ban-Giao-Demo.md)

## A–B. Chuẩn bị và tạo gói CI

1. **A · Chuẩn bị.** Kiểm tra Git status và HEAD, đọc bàn giao, rồi lấy file `portable-preflight.patch`. Nếu thiếu file, ghi `BLOCKED` và yêu cầu artifact gốc. Nếu `git am` xung đột, dừng ở A và ghi file xung đột. Khi áp sạch, xem diff và hoàn tất các thay đổi sau trước khi ghi SHA ứng viên.

   - Hoàn nguyên phần refactor trong `WorkerAppContainer.cs` về bản nền. Thêm kiểm tra đủ bộ file Worker ở preflight và đối chiếu tên file với danh sách publish trong CI. Giữ `global.json`.
   - Thay hộp thoại khởi động bằng banner trong cửa sổ chính. Giữ **Cài đặt → Kiểm tra môi trường** để xem sáu nhóm gồm Windows build, kiến trúc, Sandbox, Defender, Worker/runtime và quyền ghi dữ liệu. Máy đủ điều kiện không hiện cảnh báo. Ca Sandbox thiếu hoặc tắt phải khóa nút mở và hiển thị lý do. Ca Sandbox vượt qua preflight nhưng khởi chạy lỗi phải giữ kết quả kiểm tra để thử lại.
   - Cập nhật **Yêu cầu máy demo** trong README. Nêu rõ cách giải nén, yêu cầu Desktop Runtime x64, điều kiện Sandbox và Defender, và việc chạy bằng tài khoản thường. Tạo file checklist tại đường dẫn đầu plan để QA dùng. Ghi SHA sau khi các thay đổi đã được commit.

2. **B · CI.** Chạy **Windows build and test** bằng `workflow_dispatch` trên ref chứa SHA ứng viên. Kiểm `head_sha`, Release build 0 lỗi và toàn bộ test xUnit thật đạt. Dùng file test thực tế để chốt số ca `EnvironmentCheckTests`, vì checklist cũ ghi 13 còn Claude ghi 14 qua lớp giả lập. Ghi cả số ca của nhóm và số ca toàn suite.

   - Xác nhận workflow publish framework-dependent `win-x64`, kiểm nội dung và upload artifact `UsbGuard-win-x64`. Tải ZIP về và xác nhận `UsbGuard.exe` nằm cạnh `Worker/`. Trong `Worker/` phải có `UsbGuard.Worker.exe`, `UsbGuard.Worker.dll`, `UsbGuard.Worker.deps.json`, `UsbGuard.Worker.runtimeconfig.json`, `Microsoft.Windows.SDK.NET.dll` và `WinRT.Runtime.dll`. Ghi link run và SHA-256 của ZIP. Dùng ZIP này cho C và E.

## C–E. Nghiệm thu Windows

3. **C · Máy chuẩn.** Dùng Windows Pro, Enterprise hoặc Education x64, build từ `19041`, đã bật ảo hóa và tính năng Sandbox, có .NET 8 Desktop Runtime x64 và Defender hoạt động. Ghi kết quả từ `Get-ComputerInfo`, `Get-WindowsOptionalFeature`, `dotnet --list-runtimes` và `Get-MpComputerStatus`. Xác nhận Sandbox mở được thực tế. Giải nén ZIP vào đường dẫn có dấu cách và chạy app dưới tài khoản thường. Mong đợi sáu mục đạt và không có cảnh báo lúc mở.

   - Trong USB mô phỏng, chọn `gold-circle.png` và `text-fake.png`. Mong đợi PNG chuẩn **Có thể mở**, PNG giả **Không thể mở** vì sai chữ ký. Mở một tệp và kiểm Sandbox hiển thị ảnh, `Clean` chỉ có PNG dựng lại và thao tác ghi bị từ chối. Đóng Sandbox rồi xác nhận trong app. Nếu thao tác quá sớm, chờ đủ 30 giây và thử lại. Nút mở phải hoạt động lại.
   - Vào **Lịch sử demo**, kiểm tính hợp lệ của chuỗi audit rồi xuất PDF cho phiên vừa chạy. Đối chiếu mã phiên, nguồn, quyết định, tên tệp, kết quả engine và hash với lịch sử.

   - Bằng chứng bổ sung trên ZIP phát hành `9339bff` đã xác minh nhập, xem, đóng phiên, audit và PDF bằng bộ kiểm tra gọi mã bản phát hành. Ca giao diện liền mạch vẫn cần tài khoản lab sạch. [Chi tiết mục C](handoffs/post-demo.md#kiểm-tra-mục-c-trên-zip-phát-hành-9339bff)

4. **D · Worker AppContainer.** Chạy smoke từ checkout cùng SHA theo hướng dẫn lab, dưới tài khoản thường. Hai lượt đối chứng phải đọc được sentinel và kết nối được. Worker cô lập phải báo `File=DENIED` và listener không nhận kết nối trong cửa sổ quan sát. Smoke phải kiểm cả hai PNG, PDF, DOCX, XLSX và PPTX hợp lệ cùng các mẫu bị từ chối. Qua UI, thử thêm PDF hai trang và DOCX. Dùng smoke và các test tái tạo để xác nhận XLSX/PPTX vì UI hiện chưa cho chọn hai mẫu này. Ghi đường kiểm của từng định dạng. [Hướng dẫn lab Worker](Worker-AppContainer-Lab.md)

   - Smoke AppContainer đã đạt trên host và Windows Sandbox bằng Worker từ đúng ZIP phát hành. Hai lượt mở PDF và DOCX qua giao diện của đúng ZIP còn chờ lab. [Bằng chứng mục D](handoffs/post-demo.md#worker-của-zip-phát-hành-9339bff)

5. **E · Máy thiếu điều kiện.** Chạy ba ca bắt buộc trên môi trường thử riêng.

   - **Pro tắt Sandbox sau khi khởi động lại.** App hiện banner, nút mở bị khóa và hướng dẫn bật trong Windows Features. Kiểm tra tệp, lịch sử và xuất PDF vẫn hoạt động. Nếu app báo sẵn sàng dù trạng thái tính năng đã xác nhận là `Disabled`, sửa probe để kiểm trạng thái tính năng thay cho việc suy ra từ tên executable. Sau thay đổi, tạo SHA và ZIP mới rồi chạy lại B–E. Ghi riêng ca Home nếu có máy.
   - **Thiếu Defender.** Xác nhận `MpCmdRun.exe` vắng ở những vị trí app dò tìm. App báo đúng lý do và mẫu hợp lệ có trạng thái **Không thể mở**. Nếu máy chỉ có Defender bị tắt hoặc không quét được, ghi kết quả riêng với lý do thực tế.
   - **Thiếu file Worker.** Xóa một file Worker trong bản sao ZIP đã giải nén. App mở được và hướng dẫn **Giải nén lại toàn bộ gói ứng dụng**.
   - Ghi thêm các ca khi có môi trường. Thiếu Desktop Runtime dẫn đến thông báo từ .NET khi khởi chạy. VM thiếu nested virtualization báo Sandbox không khả dụng hoặc ghi lỗi mở và giữ kết quả. Windows ngôn ngữ khác ghi kết quả quét Defender thực tế. ARM64 ghi cảnh báo phạm vi x64 và kết quả chạy. Ca thiếu môi trường ghi `BLOCKED`.

### Thu môi trường cho PP-E1 và PP-E2

Trên máy thử, dùng PowerShell x64 dưới cùng tài khoản sẽ mở app. Lệnh lấy SHA-256 của ZIP, edition, build, kiến trúc, thời điểm khởi động, trạng thái Sandbox và sự hiện diện của trình quét theo đúng hai vị trí app sử dụng. Lưu JSON cùng ảnh và log từ ca UI. [Trạng thái tính năng Windows](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-optionalfeature) · [Thời điểm khởi động](https://learn.microsoft.com/en-us/windows/win32/cimwin32prov/win32-operatingsystem)

```powershell
.\tools\Get-PortableLabEvidence.ps1 -ZipPath '.\UsbGuard-win-x64-self-contained.zip' `
    -ExpectedSha256 '16D2A93DA00A9E4D684861C8A4B60C0CC1D8D4F5D10BD571163A5EF6A050435E' |
    ConvertTo-Json | Set-Content -Encoding utf8 '.\portable-environment.json'
```

- **PP-E1.** Xác nhận edition Pro x64 và `SandboxInstallState=Disabled`. Đối chiếu `LastBootUtc` với thời điểm người vận hành tắt tính năng để xác nhận đã khởi động lại sau thao tác.
- **PP-E2.** Cả `DefenderPlatformScanner` và `DefenderProgramFilesScanner` phải là `Absent`. Nếu có giá trị `Unknown`, kiểm lại quyền đọc và trạng thái thư mục trên máy lab.
- Đối chiếu hành vi app theo mục E rồi mới chấm kết quả. JSON ghi điều kiện máy và gói đang thử.

### Tiến độ ứng viên FAT32 `edf7a6f`

- [x] PP-E1 `VM_VERIFIED` trên Windows 10 Pro x64, Sandbox Disabled sau boot mới, kiểm tra/khóa mở, audit và đối chiếu PDF đạt.
- [x] PP-E2 `VM_VERIFIED` trên lab3 Windows Server 2022 Standard Server Core x64, cả hai vị trí scanner `Absent` dưới token thường. Banner đúng, PNG hợp lệ bị từ chối vì thiếu Defender, audit 4 sự kiện, SQLite khớp và không có đầu ra. Đã cài lại Defender, reboot và phục hồi kết nối mạng VM. [Bằng chứng](handoffs/portable-preflight-lab2.md#pp-e2--thiếu-microsoft-defender).
- [x] PP-E3 đã đạt trên ZIP phát hành `9339bff` theo [bàn giao hậu demo](handoffs/post-demo.md), chưa thử lại trên ZIP `edf7a6f`. [Biên bản PP-E1/PP-E2](handoffs/portable-preflight-lab2.md).

## F–H. Bằng chứng và điều kiện merge

- **F · Phạm vi còn chờ.** Ghi trong PR rằng self-contained cần nghiệm thu riêng cho cả app và Worker trên máy chưa cài runtime. Ghi phụ thuộc phản hồi Defender tiếng Anh, USB vật lý, Group Policy và hoàn tác, cùng phép thử clipboard hai chiều trên profile Sandbox do app tạo.
- **G · Ma trận.** Ghi vào [docs/LAB-MATRIX.md](LAB-MATRIX.md) mã ca, mã phiên nếu có, SHA đầy đủ, CI run, SHA-256 ZIP, Windows build/edition/kiến trúc, phiên bản Sandbox, loại tài khoản, thời gian, kết quả mong đợi và quan sát, liên kết ảnh/log/PDF, người xác nhận. Dùng `N/A` cho trường không áp dụng, `BLOCKED` khi thiếu điều kiện chạy và `FAILED` khi đã chạy nhưng sai kỳ vọng.
- **H · Merge.** Chỉ đủ điều kiện khi B đạt toàn bộ, C và D đạt trên ít nhất một máy chuẩn, ba ca bắt buộc ở E đạt, và F đã ghi trong PR. Đối chiếu toàn bộ bằng chứng với SHA và ZIP ứng viên trước khi bàn giao.
