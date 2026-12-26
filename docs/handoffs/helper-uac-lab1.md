# Bàn giao Helper/UAC H01–H06 — 22/12/2026

**Trạng thái:** `SIMULATION_PASSED` (102/102), `VM_PROBE_VERIFIED`. Task 5 chưa qua mốc sản phẩm.

- Checkout `LAB_ROOT/projectUSB-fat32-integration`, branch `integration/usb-safe-import-fat32`, base `e6e18a6904bae936912d4db0b47ae5d2cfc73c4c`.
- Công cụ thử mới chưa commit: `tools/HelperConsentProbe/HelperConsentProbe.csproj`, `Program.cs`, `README.md`. Công cụ liên kết trực tiếp các lớp Helper authorization, transactions và SQLite journal hiện có. Backend ghi đúng một setting mô phỏng cố định, độc lập với USB thật.
- Tài liệu cập nhật: [Checklist](../Helper-Explorer-Lab.md), [Task 5](../USB_Safe_Import_Ke_Hoach_Cuoi.md#task-5--helper-xác-thực-và-quy-tắc-nâng-cao), [ma trận](../LAB-MATRIX.md), [status](../STATUS.md), [bản đồ](../WORK-TREE.md), [roadmap quản lý tập trung](../Central-Management-Roadmap.md). Giữ các tài liệu chưa commit từ các task trước.

## Môi trường

Lab1 VirtualBox, Windows 10 IoT Enterprise LTSC 2021 build 19044.1288, 4 vCPU, 6634 MiB RAM, Guest Additions 7.2.4, Windows Desktop .NET 8.0.34. Phiên 1 là tài khoản LabUser (quản trị viên), phiên 2 là LabUser (tài khoản thường). UAC dùng Secure Desktop, Defender và real-time protection bật. Người vận hành cấu hình Hello PIN trong phiên quản trị và thực hiện các xác nhận Windows. Không lưu PIN hoặc mật khẩu plaintext vào biên bản.

Thư mục bằng chứng cục bộ: `LAB_PATH`.

- Probe v1 ZIP SHA-256 `1A38CA570A5BC92CB4298D9E63AA08643790B8491ACE680632017F0581C93560`.
- Probe v2 ZIP SHA-256 `744179AA4B6FE0DD2ABA04967735F95287C7841D3268C7F47C8E200527E3FA20`. Hash 31 tệp triển khai khớp toàn bộ nguồn staging (`guest-v2-hashes.json`).
- Probe v1 run `a44c560c2f8d4719a5fa2f5a89a720a4`, cross-account run `16362c52c213457996bd07cb57a1cf06`, probe v2 run `c474a1e5ad6e4032a2a5e62f1c3d1b4f`.

## Kết quả từng ca

| Ca | Bằng chứng đạt | Phần chờ |
|---|---|---|
| H01 | Token Admin trong session 1, SID token trùng SID session. Hello API trả `Verified` và mật khẩu ứng dụng riêng khớp verifier PBKDF2. `Apply` target mô phỏng, baseline `probe-v2`, nonce riêng → `Authorized/Applied`, 1 lần ghi mô phỏng, replay `MissingChallenge`. SQLite integrity OK, checksum khớp, đúng 1 row và 1 step từ trạng thái absent sang Applied. | Áp dụng/verify thực qua Windows backend và Helper sản phẩm. |
| H02 | UAC từ LabUser token thường (session 2) sang LabUser token Admin. SID session và SID token khác nhau (RID 1001 và 1000). `CrossAccountElevationDisabled`, không phát challenge. | IPC sản phẩm cần xác minh SID caller qua kênh tin cậy; phép so SID session của probe chỉ có giá trị trong ca thử tương tác này. |
| H03 | UAC hủy trả Operation was canceled; Hello hủy trả `Canceled`; trước tạo PIN, CheckAvailabilityAsync báo `DeviceNotPresent`; Hello Verified + mật khẩu ứng dụng sai trả `ConsentMismatch/Denied`, 0 lần ghi mô phỏng, không có transaction ID. | Thử lại ca Hello chưa cấu hình đầy đủ trong executable sản phẩm và bằng chứng zero-write backend Windows. |
| H04 | 25 auth test, 35 pipe test và các test transaction bao phủ yêu cầu sai, thiếu factor, SID, nonce, replay, baseline, protected target; direct run token thường trả MissingAdministratorToken. LabUser bị từ chối mở ghi tất cả 35 tệp v2, gồm binary, thư viện, verifier, journal, writer lease và log. | IPC thực, ACL đọc bí mật sản phẩm, và baseline PnP thực. Probe có ACL Program Files mặc định cho phép đọc; không dùng credential lab cho triển khai. |
| H05 | `CrashAfterFirstApplyWriteReopensAndRestoresOriginalAbsence`, `CrashAfterRestoreWriteReopensWithoutRepeatingThatWrite` và durable tests đạt; mô phỏng lỗi giữa bước ghi/journal, mở lại SQLite, rollback đúng và lặp lại. | Ngắt tiến trình Helper sản phẩm khi Windows backend đang hoạt động. |
| H06 | `ReopenedRollbackRetriesIncompleteStepAndRetainsExternalConflict`, `AThirdPartyWriteWithTheSameValueStillCreatesAConflict` và rollback-failure tests đạt. Preserve external change, ghi conflict và tiếp tục khôi phục phần thuộc giao dịch. | Đối chiếu và phục hồi độc lập các mục thực trên lab; các phép Group Policy thủ công trước đây đã hoàn tác nhưng chưa liên kết với giao dịch Helper. |

Transaction ID H01 `[lab-guid]`, bằng chứng `journal-check.log`, `lab-journal.sqlite`, `UsbGuard-HelperConsentProbe-c474a1e5ad6e4032a2a5e62f1c3d1b4f.jsonl`. Các log khác gồm `uac-cancel.log`, `LabUser-uac.log`, `normal-token.jsonl`, `LabUser-access.log`, `LabUser-access-v2.log`, `final-lab-state.log`, `helper-h01-h06.trx`.

## Kiểm thử và quyết định kỹ thuật

- Dùng SDK 8.0.428. Lệnh đầu gặp MSB4242 do manifest SDK thiếu đã nêu tại [bàn giao tích hợp](fat32-integration.md). Đặt `MSBuildEnableWorkloadResolver=false` trong tiến trình build/test.
- `dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release --filter FullyQualifiedName~Helper --logger "trx;LogFileName=helper-h01-h06.trx"`: 102/102 (25 authorization, 35 pipe, 26 transaction, 16 journal).
- `pwsh -NoProfile -File tools/Run.ps1 verify`: build 0 lỗi, 0 cảnh báo, cached PASS 256 tests, không có test production bị ảnh hưởng. Build riêng probe v2 thành công 0 lỗi, 0 cảnh báo.
- Probe thực gọi `UserConsentVerifierInterop.RequestVerificationForWindowAsync` với HWND cửa sổ WinForms. [Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/api/userconsentverifierinterop/nn-userconsentverifierinterop-iuserconsentverifierinterop) công bố Windows build 22000 là client tối thiểu. Tuy nhiên lab1 19044.1288 thực tế hiện prompt và trả cả Verified/Canceled; kết quả chỉ áp dụng build đã thử. Cần xác minh phiên bản Windows 11 được hỗ trợ khi mở phạm vi triển khai.
- Windows backend phải tôn trọng hợp đồng so sánh toàn bộ trạng thái và receipt trong `IHelperPolicyBackend.TryWrite`. Thiết kế có trách nhiệm kiểm tra quyền sở hữu khi ghi/khôi phục đồng thời với Group Policy/MDM, xử lý kết quả ghi chưa chắc chắn và có đường phục hồi độc lập trước khi mở quyền Apply. Cơ chế backend mô phỏng không cung cấp bảo đảm đó cho Registry/PnP thật.
- Giữ nhánh khác tài khoản ở trạng thái từ chối. Tiếp theo triển khai Helper sản phẩm, baseline thiết bị được duyệt, IPC caller identity, lưu bí mật giới hạn ACL và Windows backend; chạy lại H01–H06 rồi mới chuyển Explorer hay quản trị ghi từ xa.

## Trạng thái bàn giao lab

- Không tạo snapshot, không ghi chính sách Windows trong phép thử. Khi kết thúc, hai giá trị DenyInstanceIDs/DenyInstanceIDsRetroactive và entry thử đều absent. UAC/Defender vẫn bật, keyboard/mouse/NIC được liệt kê Status OK.
- Đã lấy journal và log ra host, xóa hai ZIP staging trong Public, đóng probe v2 ở session 1 và process probe v1 trong phiên LabUser bằng thao tác quản trị riêng. Xác minh không còn process probe hoặc prompt UAC. Hai bản probe cài trong Program Files để tái sử dụng.
- Lab1 để hoạt động trong phiên LabUser, Hello PIN sẵn sàng. Phục vụ tiếp backend và IPC, sử dụng Lexar/PNY khi chạy backend thật.
