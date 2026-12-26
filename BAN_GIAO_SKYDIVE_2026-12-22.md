# Bàn giao USBGuard cho Codex — 22/12/2026

## Bối cảnh
Luồng Codex “Tạo checklist tiến độ công việc” đang xử lý hộp PIN Windows Security nằm sau UsbGuard Helper khi chọn “Hoàn tác giao dịch”. Sau bản sửa trước đó của Codex, người dùng vẫn phải bấm taskbar để đưa hộp lên trước.
Project host: LAB_ROOT/projectUSB-fat32-integration\UsbGuard.Helper. Môi trường kiểm tra: VM lab1.

## Việc đã làm
- Không sửa mã nguồn, không triển khai sang VM; giữ nguyên thay đổi trước đó của Codex.
- Build host thành công: dotnet build UsbGuard.Helper.csproj -c Release --no-restore. Bin/obj được cập nhật. Dùng MSBuildEnableWorkloadResolver=false chỉ trong tiến trình PowerShell để vượt lỗi workload manifest resolver của Visual Studio; đã đóng tiến trình, biến tạm không còn. Lỗi IDE chưa được xử lý.
- Trên lab1, chọn Hoàn tác giao dịch trong Helper hiện có: hộp PIN nằm sau Helper, taskbar nhấp nháy; bấm phần hộp lộ ra thì nó lên trước. Hủy hộp trả ExpiredChallengeOrDenied. Không nhập PIN, không cấp phép hay thực hiện rollback.
- Lần mở Helper mới bị cản bởi journal.sqlite-writer đang được instance hiện có giữ; UAC của lần thử mở lại đã hủy để tránh chạy trùng. Đã đóng Explorer/Task Manager kiểm tra và đưa Helper hiện có về foreground.

## Quan sát
- Source hiện đã gọi UserConsentVerifierInterop.RequestVerificationForWindowAsync(Handle, message). RaiseForConsent bật TopMost, BringToFront/Activate rồi trả TopMost về false trước CheckAvailability và verification.
- CredentialUIBroker (PID 540 lúc kiểm tra) không elevated, còn Helper yêu cầu UAC. Đây chỉ là giả thuyết, chưa chứng minh nguyên nhân. Cột Elevated của Task Manager đã khôi phục.
- DLL lab1: C:\Program Files\UsbGuard Helper\UsbGuard.Helper.dll, 105472 bytes, 14:27:42 ngày 22/12/2026. DLL Release win-x64 host cũng 105472 bytes, 14:27:43; chưa so hash nên chưa chứng minh hai bản giống nhau.
- DLL Release không chỉ định RID sau build mới là 105984 bytes; không nhầm với output win-x64.

## Tiếp theo
Nguyên nhân chưa xác định; chưa có bản sửa mới được kiểm chứng. Đối chiếu hash đúng DLL lab1 và host; kiểm tra HWND owner, foreground/TopMost khi tái hiện trước khi đề xuất sửa và triển khai. Khi cần PIN, người dùng tự nhập.