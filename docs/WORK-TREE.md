# Bản đồ tra cứu USB Safe Import

## Bắt đầu mỗi task

1. Xem issue hoặc brief để lấy phạm vi và tiêu chí nghiệm thu. Chạy `git status --short --branch` và `git rev-parse HEAD` để xác định checkout đang làm việc.
2. Đọc [trạng thái dự án](STATUS.md) để biết baseline và ca còn chờ. Đọc bàn giao mới nhất của issue hoặc file tương ứng trong [docs/handoffs/](handoffs/) để lấy commit đã thử, Run ID, SHA-256 của gói và đường dẫn bằng chứng.
3. Chọn dòng khớp task trong bảng. Mở file đầu mối và test liên quan. Khi cần lần theo một symbol, dùng `rg -n -F '<symbol>' -- <file-hoặc-thư-mục-liên-quan>`. Với log, dùng Run ID và đường dẫn từ bàn giao. Mở rộng từng thư mục khi còn câu hỏi cụ thể.

## Tra theo loại task

| Việc cần tra | Đầu mối trong checkout | Kiểm tra hoặc bằng chứng |
| --- | --- | --- |
| Quy trình, thứ tự task, bàn giao | [Checklist hoàn tất task](../WORKFLOW.md#task-completion), [Năm ưu tiên phát triển](USB_Safe_Import_Ke_Hoach_Cuoi.md#bàn-giao-agent--năm-ưu-tiên-phát-triển) | [Trạng thái dự án](STATUS.md), [kế hoạch theo task](superpowers/plans/) |
| Chuẩn bị Windows lab, chạy kiểm thử từ CLI, thu bằng chứng | [Quy trình Windows lab](WINDOWS-LAB-WORKFLOW.md) | [Ví dụ cầu nối và lượt Guest1](handoffs/demo-clean-account.md#cầu-nối-dòng-lệnh), [VM VirtualBox Win11](handoffs/virtualbox-lab.md), [VM VirtualBox Win10](handoffs/virtualbox-win10-lab.md), [nghiệm thu lab1](handoffs/lab1-win10-acceptance.md) |
| App WinForms, demo ba bước, tài khoản lab sạch | [README USB Guard](../UsbGuard/README.md), [MainForm.Demo.cs](../UsbGuard/UI/MainForm.Demo.cs), [Program.cs](../UsbGuard/Program.cs) | [Bàn giao mục C · tạm hoãn](handoffs/demo-clean-account.md), [cầu nối dòng lệnh](handoffs/demo-clean-account.md#cầu-nối-dòng-lệnh), [Portable Preflight tại `ffc493b`](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/docs/Checklist-Portable-Preflight.md#ce-nghiệm-thu-windows) |
| USB A/B, PnP, volume, quyền theo phiên | [UsbMonitor.cs](../UsbGuard/Core/UsbMonitor.cs), [UsbDeviceIdentity.cs](../UsbGuard/Core/UsbDeviceIdentity.cs), [AttachmentSessions.cs](../UsbGuard/Core/AttachmentSessions.cs), [UsbRootFiles.cs](../UsbGuard/Core/UsbRootFiles.cs) | [AttachmentSessionTests.cs](../UsbGuard.Tests/AttachmentSessionTests.cs), [UsbRootFilesTests.cs](../UsbGuard.Tests/UsbRootFilesTests.cs), [bàn giao tích hợp FAT32](handoffs/fat32-integration.md), [USB passthrough lab1](handoffs/lab1-win10-acceptance.md), [bàn giao A/B và log](handoffs/usb-ab-lifecycle.md) |
| Nhập fixture, quét và Worker | [DemoImport.cs](../UsbGuard/Core/DemoImport.cs), [DemoFixtureManifest.cs](../UsbGuard/Core/DemoFixtureManifest.cs), [LabPngWorkerHost.cs](../UsbGuard/Core/LabPngWorkerHost.cs), [entry point Worker](../UsbGuard.Worker/Program.cs) | [DemoFixtureTests.cs](../UsbGuard.Tests/DemoFixtureTests.cs), [lab AppContainer tại `ffc493b`](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/docs/Worker-AppContainer-Lab.md) |
| Windows Sandbox, share, clipboard và đóng phiên | [SandboxLauncher.cs](../UsbGuard/Core/SandboxLauncher.cs), [SandboxSessionProbe.cs](../UsbGuard/Core/SandboxSessionProbe.cs) | [SandboxSessionProbeTests.cs](../UsbGuard.Tests/SandboxSessionProbeTests.cs), [Endpoint Lab](Endpoint-Lab.md), [script smoke](../tools/New-SandboxSmoke.ps1) |
| Lịch sử, SQLite, audit và PDF | [DemoRepository.cs](../UsbGuard/Core/DemoRepository.cs), [DemoAudit.cs](../UsbGuard/Core/DemoAudit.cs), [UI demo](../UsbGuard/UI/MainForm.Demo.cs) | [DemoRepositoryTests.cs](../UsbGuard.Tests/DemoRepositoryTests.cs), [DemoAuditTests.cs](../UsbGuard.Tests/DemoAuditTests.cs), [DemoReportPdf.cs tại `ffc493b`](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/UsbGuard/Core/DemoReportPdf.cs) |
| Group Policy, rollback, Helper và Explorer | [DevicePolicy.cs](../UsbGuard/Core/DevicePolicy.cs), [Core/Helper/](../UsbGuard/Core/Helper/), [Helper Windows](../UsbGuard.Helper/README.md), [HelperForm.cs](../UsbGuard.Helper/HelperForm.cs), [WindowsDevicePolicyBackend.cs](../UsbGuard.Helper/WindowsDevicePolicyBackend.cs), [Helper Consent Probe](../tools/HelperConsentProbe/README.md) | [Helper/Explorer Lab](Helper-Explorer-Lab.md), [Helper Windows lab1](handoffs/helper-windows-lab1.md), [Helper/UAC probe](handoffs/helper-uac-lab1.md), [Windows Policy Smoke](../tools/WindowsPolicySmoke/Program.cs), [Endpoint Lab](Endpoint-Lab.md), [Group Policy lab1](handoffs/lab1-win10-acceptance.md), [Reboot và first-install](handoffs/lab1-group-policy-remaining.md), [HelperTransactionTests.cs](../UsbGuard.Tests/HelperTransactionTests.cs) |
| Hạn chế Explorer, phiên nhập qua dịch vụ | [ImportServiceSession.cs](../UsbGuard/Core/ImportServiceSession.cs), [UsbRootFiles.cs](../UsbGuard/Core/UsbRootFiles.cs), [DemoImport.cs](../UsbGuard/Core/DemoImport.cs), [Dịch vụ](../UsbGuard.ImportService/Program.cs) | [E01–E04](Helper-Explorer-Lab.md#task-6--quyền-đọc-theo-danh-tính), [Bàn giao tạm hoãn Task 6](handoffs/e02-lab1-session-2026-12-22.md), [Biên bản lab1](handoffs/explorer-lab1.md), [ImportServiceSessionTests](../UsbGuard.Tests/ImportServiceSessionTests.cs) |
| Build, CI, ZIP và Portable Preflight | [README USB Guard](../UsbGuard/README.md), [Run.ps1](../tools/Run.ps1), [test tăng dần](../tools/Test-Affected.ps1), [global.json](../global.json), [Windows workflow](../.github/workflows/windows.yml) | [Checklist Portable Preflight](Checklist-Portable-Preflight.md), [Bàn giao PP-E1/PP-E2](handoffs/portable-preflight-lab2.md), [bàn giao hậu demo](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/docs/handoffs/post-demo.md) |
| Quản lý tập trung và Tailscale subnet router (Task 10) | [Roadmap và kiến trúc mục tiêu](Central-Management-Roadmap.md), [kiến trúc hiện có](../ARCHITECTURE.md), [Core/Helper/](../UsbGuard/Core/Helper/), [DevicePolicy.cs](../UsbGuard/Core/DevicePolicy.cs), [DemoAudit.cs](../UsbGuard/Core/DemoAudit.cs) | [Checklist từng giai đoạn](Central-Management-Roadmap.md#3-checklist-nghiệm-thu-từng-giai-đoạn), [Helper/Explorer Lab](Helper-Explorer-Lab.md), [Ma trận](LAB-MATRIX.md), [Bàn giao roadmap](handoffs/central-management-roadmap.md) |
| Task 10 · Giám sát USB giả lập | [API](../tools/CentralLab/LabApi.cs), [Dashboard](../tools/CentralLab/Program.cs), [hàng đợi](../tools/CentralLab/AgentQueue.cs) | [Hướng dẫn](../tools/CentralLab/README.md), [test](../tools/CentralLab/Checks.cs), [bàn giao](handoffs/task10-central-lab.md) |

## Khi tài liệu hoặc mã nằm ở commit khác

`main`, snapshot hậu demo `ffc493b` và bản vá A/B `5143d22` có tập file khác nhau. Chọn snapshot từ bàn giao của task. Ví dụ, đọc checklist hoặc mã sửa FAT32 trực tiếp bằng Git:

```powershell
git show ffc493b:docs/Checklist-Portable-Preflight.md
git show 5143d22:UsbGuard/Core/UsbRootFiles.cs
```

Trước khi kết thúc task, rà dòng đã dùng và cập nhật đầu mối có thay đổi. Ghi tiến độ, kết quả kiểm tra và việc còn chờ vào bàn giao theo [checklist hoàn tất task](../WORKFLOW.md#task-completion).
