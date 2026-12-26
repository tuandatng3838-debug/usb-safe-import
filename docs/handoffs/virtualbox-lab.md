# Bàn giao · Windows lab trong Oracle VirtualBox

## Trạng thái ngày 21/12/2026

- Người dùng chọn ISO Windows 11 Enterprise LTSC 2024 sẵn có và hoãn nghiệm thu Windows Sandbox trong VM. PP-E1 trên Windows Pro sẽ được thực hiện sau trên đúng edition.
- Host Windows 11 Enterprise build 26100, Ryzen 7 8845HS, 31,3 GiB RAM, 16 logical processors. VirtualBox `7.2.4r170995` và Extension Pack cùng version đã có. Hyper-V/WHP đang hoạt động trên host; VBox.log ghi `AMD-V is not available` và VirtualBox fallback NEM. `VBoxManage list hostinfo` báo nested HW virtualization chưa khả dụng. [Tài liệu Oracle về Hyper-V và nested Virtualization](https://docs.oracle.com/en/virtualization/virtualbox/7.2/user/AdvancedTopics.html). Không đổi cấu hình host.
- VM `USBGuard-Windows-Lab`, UUID `[lab-guid]`. [File cấu hình](<LAB_VM/USBGuard-Windows-Lab/USBGuard-Windows-Lab.vbox>) và VDI dynamic 80 GiB trên D:. Cấu hình hiện tại 4 vCPU, 12 GiB RAM, EFI, Secure Boot, TPM 2.0, VBoxSVGA, USB xHCI, NAT. Clipboard và drag-and-drop tắt; nested virtualization tắt. Không thêm USB filter tự bắt thiết bị.
- Windows 11 Enterprise LTSC [lab-ip] x64 en-US đã cài xong bằng ISO sẵn có; tài khoản lab `LabUser`. Guest Additions `7.2.4` đã cài và đạt run level 3 sau khởi động. Không ghi mật khẩu vào repo/handoff.
- Snapshot live dừng ở 2% sau hơn hai phút, đã hủy bằng VirtualBox `IProgress.Cancel` (`VERR_SSM_CANCELLED`, VM quay lại running). Checkpoint offline `PreLab-Offline-Checkpoint` UUID `[lab-guid]` đã tạo sau lần poweroff guest được người dùng đồng ý. Checkpoint giữ cấu hình 6 vCPU/12 GiB; khi restore có thể cần trả lại 4 vCPU. Đây là checkpoint phục hồi trước lab, Windows chưa được xác nhận shutdown sạch vào thời điểm chụp.
- Lượt thử 6 vCPU/12 GiB không qua UEFI sau ba phút (Guest Additions run level 0, log dừng ở EFI DXE_AP). Trả về 4 vCPU, giữ 12 GiB. Lượt 4/12 boot, run level 3 và LabUser đăng nhập, host còn 10,8 GiB RAM ở mốc kiểm tra. Không cần thêm thay đổi tài nguyên trước phép đo.

## Kết quả đo hiệu năng và gói ứng viên

VM 4 vCPU/12 GiB, VirtualBox 7.2.4. Sử dụng `VBoxManage guestcontrol` và trả kết quả text/JSON. OCR Windows cục bộ hỗ trợ đọc văn bản UI khi cần; không xem ảnh định kỳ. Root bằng chứng [lab-exchange/out](<LAB_VM/USBGuard-Windows-Lab/lab-exchange/out>).

| Phép đo | Kết quả |
| --- | --- |
| `whoami` khi guest vừa ổn định, 3 lần | 0,31; 0,30; 0,30 giây, exit 0, cùng tài khoản LabUser. [Log](<LAB_VM/USBGuard-Windows-Lab/lab-exchange/out/cli-response-benchmark.log>) |
| PowerShell và truy vấn CIM hệ điều hành/RAM | 7,72 giây, exit 0; Windows 11 Enterprise LTSC, build 26100, RAM guest 12 GiB. |
| `guestcontrol copyto` ZIP ~154 MB và hai script lab | 2,45 giây, exit 0. |
| Giải nén ZIP và preflight | 20,37 giây, exit 0. SHA-256 `8446A01BE705DA43DA70A2A369B16F5AB536BA0B68864F82D9F0530F77D462C1`, 735 file, Worker manifest 245 entry. Guest chưa có `dotnet.exe` và chưa có dữ liệu UsbGuard trước khi launch. Account token không nâng quyền. WSB disabled, Defender MpCmdRun trong Program Files present. [Log](<LAB_VM/USBGuard-Windows-Lab/lab-exchange/out/guest-package-preflight.log>) |
| `guestcontrol start` ứng dụng | Lệnh start exit 0 trong 0,53 giây; guestcontrol xác nhận PID 3148, đường dẫn `C:/Users/LabUser\USBGuard Lab\Portable edf7a6f\UsbGuard.exe`. Chưa xác minh cửa sổ WinForms. |
| Truy vấn UI sau start | 30,16 giây, exit 1 (`Error starting guest session`, status `starting`). [Log](<LAB_VM/USBGuard-Windows-Lab/lab-exchange/out/guest-app-initial.log>) |
| `whoami` lặp lại sau khi app đã có PID | 30,07 giây, exit 1, cùng lỗi guest session starting. |

Guest có giai đoạn phản hồi tốt, nhưng không ổn định sau mở ứng dụng. Bridge shared folder chưa hoạt động (đường dẫn UNC không truy cập được và lệnh bàn phím bị mất ký tự); đường truyền `guestcontrol copyto` đã đạt. Không đánh dấu đạt luồng WinForms. `VBoxManage` dùng được cho CLI và chuyển file khi guest đáp ứng; không có nhu cầu chụp ảnh liên tục.

## Checklist

- [x] Tạo VM và VDI mới, cài Windows Enterprise LTSC.
- [x] Cài Guest Additions, xác minh Windows version và checkpoint offline.
- [x] Chép ZIP ứng viên và xác minh toàn vẹn + preflight trên guest tiêu chuẩn.
- [ ] Nghiệm thu WinForms sạch end-to-end, USB passthrough A/B và Group Policy/rollback. Cả Lexar/PNY hiện còn ở host; chưa chuyển USB và chưa đổi chính sách.
- [ ] PP-E1 trên Windows Pro, PP-E2 đúng môi trường; kết quả Enterprise LTSC chỉ là preflight môi trường.
- [ ] Windows Sandbox/nested virtualization trong VM — hoãn theo yêu cầu.

**Bước tiếp theo đề xuất:** so sánh một VM Windows 10 x64 riêng với cùng ZIP, 4 vCPU/12 GiB và cùng benchmark, vì kết quả Windows 11 LTSC không ổn định. Giữ VM Win11 và checkpoint hiện có. Việc hạ phiên bản hệ điều hành không tự loại bỏ overhead do VirtualBox chạy trên Hyper-V/WHP. [Bàn giao FAT32](fat32-integration.md).
Kết thúc lượt đo: thao tác closesession phiên guestcontrol của ứng dụng trả VERR_TIMEOUT; lệnh liệt kê sau đó không còn phiên guestcontrol. Đã bỏ hai shared folder transient. VM giữ trạng thái running với 4 vCPU/12 GiB để người dùng kiểm tra. USB vẫn ở host.
