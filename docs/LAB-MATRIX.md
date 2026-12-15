# Ma trận xác minh USB Safe Import

Mốc đối chiếu ngày 09/12/2026 là ứng viên cục bộ `00bd60c958f77a6306486390ae046c9fd427a887`. Lệnh `dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release` trên Windows 11 Enterprise build 26100 với SDK 8.0.428 đạt **125/125**. Trong lần chạy này dùng `MSBuildEnableWorkloadResolver=false`. Branch `origin/main` có SHA `e9aee13853cb11400d8228ba06fedf91f3b1b120`. Cột bằng chứng hiện có chỉ áp dụng cho snapshot đã thử.

## Quy ước

| Trạng thái | Bằng chứng cần có |
|---|---|
| `NOT_IMPLEMENTED` | Ca hoặc adapter chưa có đường chạy. |
| `IMPLEMENTED_UNVERIFIED` | Có triển khai nhưng thiếu kết quả kiểm tra đúng phạm vi. |
| `SIMULATION_PASSED` | Test tự động đạt trên backend giả hoặc logic thuần, có SHA và lệnh. |
| `CI_PASSED` | Run CI đạt trên SHA đang đánh giá. |
| `VM_VERIFIED` | Ca thực tế đạt trên VM Windows đã ghi cấu hình. |
| `PHYSICAL_LAB_VERIFIED` | Ca thực tế đạt trên máy lab có thiết bị thử và bằng chứng. |
| `BLOCKED` | Thiếu điều kiện để chạy mức xác minh tương ứng. |
| `FAILED` | Đã chạy và có điều kiện chấp nhận chưa đạt. |

## Phase A

| Issue | Phần đã có và mức xác minh | Tiêu chí còn mở | Ca Windows |
|---|---|---|---|
| [SIM-01 #4](https://github.com/tuandatng3838-debug/usb-safe-import/issues/4) | `SIMULATION_PASSED` cho interface, adapter và đường gọi chính ở ứng viên `e44a4e0`. | Xác minh WMI trên máy đích. Kịch bản tổng hợp ở SIM-02. | [Endpoint Lab](Endpoint-Lab.md), USB A/B và thiết bị chưa có volume |
| [SIM-02 #5](https://github.com/tuandatng3838-debug/usb-safe-import/issues/5) | `SIMULATION_PASSED` ở logic thuần. `DevicePolicyTests` kiểm quen/lạ/thiếu serial; `AttachmentSessionTests` kiểm rút, dùng lại ký tự ổ, mất quyền và chỉ dùng một lần. | Fake USB tại đường gọi thực, hai ổ cùng lúc, lỗi kiểm kê/nhận diện, rút khi đang đọc và không công bố dữ liệu dở. | [Endpoint Lab](Endpoint-Lab.md), USB A/B, rút/cắm, quyền theo phiên |
| [SIM-03 #3](https://github.com/tuandatng3838-debug/usb-safe-import/issues/3) | `SIMULATION_PASSED` cho kiểm tra baseline, thiết bị bảo vệ, phạm vi target và xung đột theo revision/receipt trong `HelperAuthorizationTests` và `HelperTransactionTests`. | Dry-run có số lần ghi bằng 0, lỗi đọc/ghi từng điểm, apply được nhưng verify mismatch. | [Endpoint Lab](Endpoint-Lab.md), Group Policy; [H04–H06](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper) |
| [SIM-04 #2](https://github.com/tuandatng3838-debug/usb-safe-import/issues/2) | `SIMULATION_PASSED` cho SID và token mô hình, admin, consent, cross-account, hạn nonce, replay đồng thời, đổi target hoặc baseline. | Gắn từng ca với danh tính do server cấp và kiểm input khai quyền từ IPC cùng SIM-05. | [H01–H04](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper) |
| [SIM-05 #6](https://github.com/tuandatng3838-debug/usb-safe-import/issues/6) | `NOT_IMPLEMENTED` cho transport IPC. Mô hình authorization nhận principal đã được dựng từ bên ngoài. | Request sai schema, quota, ngắt kết nối, replay và bỏ qua khai báo quyền từ client qua Named Pipe với fake backend. | [H01–H04](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper), VM-02 |
| [SIM-06 #7](https://github.com/tuandatng3838-debug/usb-safe-import/issues/7) | `NOT_IMPLEMENTED` cho journal bền vững. Có `IHelperJournalStore` và fake bộ nhớ. | Ghi nguyên tử, mở lại sau restart, journal lỗi và quyền sở hữu writer khi đồng thời. | [H05–H06](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper) |
| [SIM-07 #8](https://github.com/tuandatng3838-debug/usb-safe-import/issues/8) | `SIMULATION_PASSED` cho lỗi journal trước apply, ghi một phần, receipt trước journal commit, giá trị ban đầu vắng, xung đột ngoài và retry rollback trong `HelperTransactionTests`. | Crash và mở lại với journal bền vững, đồng thời qua nhiều dispatcher, journal hỏng và trạng thái rollback chưa xong. | [H05–H06](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper), LAB-05 |
| [SIM-08 #10](https://github.com/tuandatng3838-debug/usb-safe-import/issues/10) | `NOT_IMPLEMENTED` cho storage ảo theo danh tính và import service. | Standard User bị từ chối, service đọc đúng phạm vi, tách phiên người dùng, hết hạn ID, quota, hash, rút ổ và không xuất dữ liệu dở. | [E01–E04](Helper-Explorer-Lab.md#task-6--quyền-đọc-theo-danh-tính) |
| [SIM-09 #9](https://github.com/tuandatng3838-debug/usb-safe-import/issues/9) | `SIMULATION_PASSED` cho smoke mẫu ghim và test kiểm dữ liệu Worker hiện có ở các mốc demo. `IMPLEMENTED_UNVERIFIED` cho workflow CI trên SHA cục bộ đang xét. | Chạy CI cho SHA tích hợp. Đối chiếu validation, quota, timeout, output thiếu/thừa và lỗi dở với test rõ ràng. | [Worker AppContainer](Worker-AppContainer-Lab.md), VM-04 |

## Bằng chứng SIM-01

- Commit triển khai từ Symphony là `e44a4e0f654a83034ed45394b26752a3eb4b61f0` trên branch review cục bộ `review/sim-01`. Bundle đã được kiểm tra trước khi nhập. Cây mã nguồn `5c055ed7205d0a18200bdf35f3782282acacb6c3` trùng với bản dựng kiểm tra ban đầu.
- `IUsbDeviceSource` nhận sự kiện, kiểm kê và tra cứu ổ. Điểm vào ứng dụng truyền `UsbMonitor` cho `MainForm`. Ba kiểm thử `UsbDeviceSourceTests` dùng fake cho inventory, lookup, lỗi nguồn và vòng đời đăng ký sự kiện.
- TDD trên Windows gồm phép thử trước khi đưa interface vào, có lỗi biên dịch `CS2001` do thiếu file interface. Sau khi đưa triển khai vào, bộ lọc `FullyQualifiedName~UsbDeviceSourceTests` đạt 3/3, toàn bộ Release đạt 128/128 và build đạt 0 cảnh báo, 0 lỗi trên cây mã nguồn đã đối chiếu. Tập fixture và tài nguyên mẫu ghim giữ nguyên.
- QA độc lập trên chính SHA `e44a4e0` lặp lại build Release đạt 0 lỗi, 0 cảnh báo và test Release đạt 128/128. QA đối chiếu wiring WinForms, lớp `UsbMonitor`, các tệp mẫu ghim và giữ ca tích hợp USB cho SIM-02.
- Giữ ca USB vật lý, hành vi WMI trên VM đích và toàn bộ kịch bản SIM-02 trong backlog. `CI_PASSED` chờ run GitHub Actions trên SHA tích hợp.

## Mốc VM và máy thật

| Mốc | Trạng thái | Bằng chứng cần thu |
|---|---|---|
| VM-01, VM-02, VM-03, VM-05 | `BLOCKED` cho xác minh môi trường. | VM lab được duyệt, tài khoản thử, chính sách và baseline có thể hoàn tác. Thu bằng chứng cho Windows backend, UAC/IPC identity, service account/ACL và apply/verify/rollback. |
| VM-04 | `IMPLEMENTED_UNVERIFIED` trên VM mục tiêu. | Windows host đã chạy AppContainer với mẫu ghim. Dùng VM đích để lặp probe file, mạng và token trước khi ghi `VM_VERIFIED`. |
| LAB-01–LAB-05 | `BLOCKED` cho xác minh vật lý. | Hai USB, đường quản trị dự phòng, cấu hình Windows và giấy phép, rồi chạy [Endpoint Lab](Endpoint-Lab.md), [H01–H06 và E01–E04](Helper-Explorer-Lab.md). |

## Tính khả thi của quyền đọc theo danh tính

Device Installation Restrictions khống chế việc cài hoặc cập nhật thiết bị bằng Group Policy. Removable Storage Access điều khiển quyền truy cập lớp lưu trữ. Với luồng Explorer và Import Service, Microsoft Defender for Endpoint Device Control là phương án cần thử vì điều kiện rule trên Windows có thể gắn với SID của người dùng hoặc nhóm. Microsoft liệt kê Windows 10/11 với anti-malware client từ `4.18.2103.3` và Defender for Endpoint Plan 1, Plan 2 hoặc Defender for Business, cùng các mốc phiên bản bổ sung cho từng tính năng. Edition Windows Enterprise trên máy phát triển chỉ là một phần cấu hình. Phải ghi giấy phép đang có hiệu lực, phiên bản client và nguồn chính sách tại nơi thử. [Device Installation](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-deviceinstallation) · [Removable Storage Access](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-removablestorage) · [Điều kiện Device Control](https://learn.microsoft.com/en-us/defender-endpoint/device-control-overview) · [Rule theo SID](https://learn.microsoft.com/en-us/defender-endpoint/device-control-policies)

Điều kiện quyết định là E01 và E02 trên cùng thiết bị, phiên gắn, volume, tệp và chính sách hiệu lực, với hai danh tính thực thi khác nhau. Thử với hệ thống tệp cần hỗ trợ, gồm FAT32 hoặc exFAT khi nằm trong phạm vi. ACL NTFS, mô phỏng, kết quả nhận diện USB hay việc mở tệp trong Windows Sandbox đều chỉ cung cấp bằng chứng trong phạm vi phép thử của chúng. [Phiếu E01–E04](Helper-Explorer-Lab.md#task-6--quyền-đọc-theo-danh-tính)

## Quy tắc chạy test và bàn giao

Windows backend cần phê duyệt và nghiệm thu trước khi bật. Chạy simulation và CI với dữ liệu giả hoặc mẫu ghim, không sửa Group Policy, Registry policy hoặc thiết bị, không cài service, không nâng quyền. Fake authorization chỉ dùng trong test. Dừng khi phát hiện lỗi bảo mật hoặc không thể xác minh kết quả.

Mỗi issue ghi SHA, lệnh và kết quả, phạm vi dữ liệu, trạng thái theo từng ca và phần còn chờ. QA dùng cùng SHA, chỉ trả lại tiêu chí chưa đạt.
