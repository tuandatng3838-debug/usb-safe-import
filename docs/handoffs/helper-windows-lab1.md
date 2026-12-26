# Bàn giao backend Windows và Helper/UAC — lab1 ngày 22/12/2026

**Trạng thái:** `VM_VERIFIED` trong phạm vi một USBSTOR đã duyệt trên Windows workgroup, 265/265 test tự động và 7/7 kiểm thử native Registry trong vùng thử độc lập. Cả hai giao dịch policy thực đã hoàn tác. Mục Task 5 mở rộng chính sách và môi trường quản lý còn chờ.

## Checkout và deliverable

- Checkout `LAB_ROOT/projectUSB-fat32-integration`, branch `integration/usb-safe-import-fat32`, base `e6e18a6904bae936912d4db0b47ae5d2cfc73c4c`, thay đổi chưa commit. Giữ dữ liệu bàn giao trước đó.
- Project riêng [UsbGuard.Helper](../../UsbGuard.Helper/README.md) gồm `UsbGuard.Helper.csproj`, manifest requireAdministrator, `Program.cs`, `HelperForm.cs`, `HelperConfiguration.cs`, `WindowsPrincipalContext.cs`, `RegistryTransaction.cs`, `WindowsDevicePolicyBackend.cs`, `StorageTarget.cs`, `GroupPolicySection.cs`, `PnpActivation.cs`, `HelloPromptForeground.cs`.
- Tích hợp app: `UsbGuard/UsbGuard.csproj`, `UI/MainForm.cs`, `UI/MainForm.Devices.cs`, `Core/Helper/HelperIpc.cs`, `HelperLauncher.cs`. Mở từ nút **Chính sách Windows…**. Helper lấy SID caller từ PID named pipe và session, xác nhận hai yếu tố trong cửa sổ nâng quyền.
- Journal thêm `ListEntries` trong `SqliteHelperJournalStore.cs`. Kiểm thử thêm `UsbGuard.Tests/HelperIpcTests.cs`, `WindowsDevicePolicyBackendTests.cs`, và [WindowsPolicySmoke](../../tools/WindowsPolicySmoke/Program.cs) (project console riêng). Công cụ triển khai [Install-Helper.ps1](../../tools/Install-Helper.ps1) kiểm hash ZIP và tạo Data ACL quản trị viên/SYSTEM.
- Tài liệu cập nhật: [Architecture](../../ARCHITECTURE.md), [checklist](../Helper-Explorer-Lab.md), [kế hoạch tổng](../USB_Safe_Import_Ke_Hoach_Cuoi.md), [ma trận](../LAB-MATRIX.md), [status](../STATUS.md), [bản đồ](../WORK-TREE.md), [roadmap quản lý tập trung](../Central-Management-Roadmap.md).

## Gói thử và môi trường

Lab1, Windows 10 IoT Enterprise LTSC 2021 build 19044.1288, .NET Desktop 8.0.34, 4 vCPU, RAM 6634 MiB, VirtualBox Guest Additions 7.2.4. Tài khoản quản trị LabUser, tài khoản thường LabUser. UAC Secure Desktop và Defender bật. Bằng chứng cục bộ:

`LAB_PATH`.

| Gói | SHA-256 |
| --- | --- |
| App `app-v2.zip` | `A08B16A3428F6C364EDEBEAE728163C19B4413F51D35B8530CD788FDD80C4503` |
| Helper `helper-v5.zip` (Apply có tự refresh PnP) | `8ED7955A39FC3FCE0C73894A105A6535180B2B276E5C292F0B6EE4A6A1E055D1` |
| Helper `helper-v6.zip` (foreground Hello, bảo vệ thay đổi presence của Registry) | `6CD0E04F421B10E6174619E5110AEFFDA246A4E5C2A4E288B9AD2D0DABFAD842` |

DLL Helper v6 trong VM khớp publish host `FC749D26205FEAEB65F4A8BCED76186F06868B84BDED0745110EBF6000474EB0`. DLL app trong VM `F298CB7674233F2981F7097C0A06DF01EB6D948EFC5B38BB5C618B839918E611`. Cấu hình baseline duyệt exact USBSTOR PNY serial USB-LAB-8 và Lexar serial USB-LAB-16. Không lưu PIN hoặc mật khẩu plaintext.

## Bằng chứng H01–H06 và pop-up

| Ca | Kết quả thực và phạm vi |
| --- | --- |
| H01 | App thật dùng UAC và handshake IPC, Helper kiểm SID thực, hai yếu tố, nonce, target và baseline. Cycle 1 Helper v4 ghi ba scoped policy values cho PNY (transaction `[lab-guid]`). Reattach lần đầu vẫn readable vì devnode cũ. PnPUtil remove riêng PNY, reattach → PnP Error 1, không disk/volume, Lexar vẫn đọc mẫu. Verify trả Verified. Rollback trả RolledBack, 3 giá trị absent. Thử gỡ devnode lỗi rồi reattach phục hồi cả hai. Cycle 2 v5 Apply tự gọi PnPUtil và ghi transaction `[lab-guid]`. V6 mở lại và hoàn tác transaction này. |
| H02 | App LabUser session 2 token thường gửi qua IPC thật, sau UAC alternate Admin LabUser, Helper v6 ghi `identityDenied` với SID caller RID 1001 và SID elevated RID 1000, Admin token true. App hiển thị từ chối; policy vẫn absent. |
| H03 | V3 Hello Verified + sai mật khẩu trả ConsentMismatch/Denied, 0 policy writes; hủy Hello trong v5 cũng Denied (có cả challenge hết hạn). UAC hủy và Hello chưa cấu hình đã có ở [probe trước](helper-uac-lab1.md). |
| H04 | Xác minh hạn mức frame, tên pipe, target USBSTOR exact (cả Lexar REV_ trống), core nonce/replay/scope và protected targets. LabUser mở đọc binary được, ghi binary bị từ chối; cả đọc/ghi baseline, verifier, journal và audit đều bị từ chối. Keyboard, mouse, NIC OK sau phép thử. |
| H05 | `DurableRecoveryAfterSealedWrite` trên Registry thử thật: mô phỏng gián đoạn sau seal trước journal confirmation, mở lại SQLite intent Applying, rollback và lặp rollback. V6 cũng mở lại journal của v5, khôi phục policy từ Applied; khi PNY chưa gắn, ghi kết quả cần reattach, lần gắn sau có lỗi 28. Hoàn tác lặp tiếp theo giữ nguyên receipt và tự gỡ devnode PNY exit 0. Reattach, PNY và Lexar Error 0, SHA-256 fixture trùng `B71EC64673F1A342F0F5DF8FD6633197C00E9327ACF9268C40B865A1D94841CB`. |
| H06 | `ConflictJournalAndIndependentRecovery` trên Registry scratch thật: sửa giá trị ngoài giao dịch, rollback trả RollbackIncomplete, journal RollbackConflict; phục hồi chính xác scoped test values và giữ ExternalKeep. TxR cũng phát hiện concurrent write và từ chối commit, thay đổi rồi trả về cùng giá trị vẫn vô hiệu receipt. Windows có thể bỏ qua lần ghi giống hệt, quan sát `identical registry write invalidates ownership=False`; H06 trong môi trường quản lý chưa đạt. |
| Pop-up | Terra bàn giao không có thay đổi nguồn/triển khai. V5 lab hash trùng host. Probe HWND xác nhận Windows Security class Credential Dialog Xaml Host không có owner, foreground false trong khi Helper foreground true. V6 thêm foreground assist trong lúc đang chờ Hello, nhận dạng đúng CredentialUIBroker từ System32 trong cùng session, chỉ cửa sổ mới và khi Helper đang foreground. Kết quả HWND foreground true, không TopMost; người dùng xác nhận PIN và hộp mật khẩu tự hiện trong hai lần Rollback. Hai audit result đều `helloForeground=raised`. |

## Kiểm thử và lưu bằng chứng

- `pwsh -NoProfile -File tools/Run.ps1 full` với `MSBuildEnableWorkloadResolver=false` trong tiến trình kiểm thử (lỗi manifest SDK đã được ghi nhận): build 0 lỗi, 0 cảnh báo; **265/265 test**, `final-full-suite.trx`.
- Build smoke riêng `dotnet build tools/WindowsPolicySmoke/WindowsPolicySmoke.csproj -c Release`; chạy trên lab1 từ account thường. Host có TxR resource manager unavailable (6705), lab1 hỗ trợ TxR. Final `scratch-smoke-final.log` ghi 7 PASS: apply/rollback giữ unrelated, existing policy refused, external changed/restored, concurrent conflict, unsealed receipt denied, durable recovery, conflict journal và independent fixture recovery. Lần thử initial stack overflow do tính revision bằng serialize chính object đã được sửa và hai scratch fixture còn lại đã xóa đúng phạm vi.
- `UsbGuardHelper-final-audit.jsonl`, `UsbGuardHelper-final-journal.sqlite`, `final-result-summary.json`, `final-journal-summary.json`: integrity_check ok, đúng 2 rows, checksum từng row khớp, cả hai step Progress 7 (Restored). Lần rollback lặp giữ receipt `[lab-guid]`.
- `apply-after-reattach.log`, `apply-after-pnp-remove-reattach.log`, `rollback-after-pnp-reset.log`, `v5-apply.log`, `v6-rollback-policy.log`, `v6-repeat-rollback-before-reattach.log`, `v6-repeat-rollback-usb.log`, `LabUser-acl.log`, `hello-window-v6.log`, `final-state.log` lưu đối chứng.
- Bản v6 chính xác đã thử rollback và rollback lặp trên USB thật, alternate-account IPC, pop-up, 7 native Registry smoke. Apply USB thật tự refresh PnP đã thử trên v5; thay đổi kiểm tra presence khi mở key trong v6 đã chạy đủ smoke trên native Registry.

## Quyết định và giới hạn

- Backend Windows phiên bản này ghi effective Registry allowlist/denylist scoped, một mutation bao gồm hai flag và một list entry, có TxR và receipt. Từ chối máy domain/Entra/MDM và danh sách deny đã cấu hình. [Microsoft policy guidance](https://learn.microsoft.com/en-us/windows/client-management/client-tools/manage-device-installation-with-group-policy) và [PnPUtil](https://learn.microsoft.com/en-us/windows-hardware/drivers/devtest/pnputil-command-syntax) mô tả policy và lệnh native.
- TxR commit và SQLite persist là hai thao tác khác nhau. Receipt chưa seal hoặc xung đột quan sát được cần operator phục hồi độc lập. Không suy diễn quyền sở hữu trong cấu hình quản lý tập trung khi Windows bỏ qua lần ghi giống hệt. Direct effective Registry chưa có bằng chứng persistence qua reboot/GPO refresh riêng; backend không ghi Registry.pol.
- Chu trình Apply/Verify/Rollback USB thật trên đúng v6 đã đạt ở lần nghiệm thu bổ sung bên dưới. Còn ngắt process thật đúng khe commit/seal, Hello chưa cấu hình trong executable sản phẩm, persistence qua reboot/GPO refresh, chỉ đọc/AutoRun/HID/composite, Windows 11 hoặc môi trường MDM/domain. Các mục này và E01–E04 giữ trạng thái chờ tương ứng. [Checklist](../Helper-Explorer-Lab.md).

## Bàn giao lab

Lab1 ở desktop LabUser session 3, LabUser disconnected. Không tạo snapshot. UAC Secure Desktop, Defender realtime vẫn bật. Hai USB Lexar và PNY được attach vào lab1 và đọc lại đúng fixture hash. Policy `DenyInstanceIDs`, `DenyInstanceIDsRetroactive`, list entry `1` đều absent. Không còn process Helper. Hai transaction Restored được giữ lại trong Data chỉ quản trị viên/SYSTEM. Các ZIP staging và bản sao bằng chứng Public đã dọn, gói Helper v6 cài ở Program Files, app cuối ở `C:/Users/LabUser\UsbGuardAppHelperLab-v2\UsbGuard.exe`.

## Nghiệm thu chu trình đúng gói v6

**Kết quả bổ sung 22/12/2026:** `VM_VERIFIED` cho cả Apply, Verify và Rollback USB thật qua UI sản phẩm. Không chỉnh sửa mã nguồn hoặc nâng phiên bản gói. Hash DLL app và Helper khớp các giá trị đã ghi ở trên. Lab1 ở phiên LabUser, hai USB gắn vào guest. Bằng chứng: `LAB_PATH`.

| Ca | Kết quả | Bằng chứng |
| --- | --- | --- |
| Baseline | Ba giá trị policy absent, Lexar F: và PNY G: Error 0, cùng hash fixture đã ghim; keyboard/mouse/NIC OK. | `baseline.log` |
| Apply | Authorized (13), Applied (3); ghi đúng ba giá trị policy cho PNY, PnPUtil remove exit 0. Cắm lại PNY → Error 1, không thấy fixture PNY trong các volume removable; Lexar vẫn đọc đúng hash. | `apply-before-reattach.log`, `apply-after-reattach.log` |
| Verify | Authorized (13), Verified (5), PnP Error 1; policy vẫn giữ đúng target PNY, Lexar đọc được. | `verify.log`, `cycle-summary.json` |
| Rollback | Authorized (13), RolledBack (7), PnPUtil remove exit 0. Ba giá trị policy absent; sau cắm lại PNY và Lexar Error 0, cả hai đọc fixture SHA-256 `B71EC64673F1A342F0F5DF8FD6633197C00E9327ACF9268C40B865A1D94841CB`. Thiết bị thiết yếu OK. | `rollback-before-reattach.log`, `rollback-after-reattach.log` |
| Xác thực và nhật ký | Cùng transaction `[lab-guid]` cho cả ba thao tác, Hello Verified (0), mật khẩu đúng, audit `helloForeground=raised`; người dùng xác nhận pop-up PIN và mật khẩu tự hiện cả ba lần. SQLite integrity `ok`, 3 transaction đều Restored (step Progress 7) và checksum hợp lệ. | `cycle-summary.json`, `journal-summary.json`, `audit.jsonl`, `journal.sqlite`, `hashes.json` |

Kết thúc với Helper đã đóng, hai USB phục hồi, không tạo snapshot. Bản sao bằng chứng tạm trong profile guest đã dọn sau khi copy và đối chiếu SHA-256. Kiểm thử tự động 265/265 và smoke Registry 7/7 là kết quả lần xây dựng trước của đúng gói; lần này chỉ nghiệm thu thực tế trên gói đã xác minh hash. Đã rà soát mục Helper/Explorer trong `docs/WORK-TREE.md`; đường dẫn mã, test và handoff hiện có vẫn áp dụng. Checklist và roadmap đã cập nhật tiến độ; Task 5 tổng thể còn các giới hạn nêu trên.
