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

Snapshot tích hợp `0d1f47e9da6b678a0b45cc2caf2d79a7ff9464bc` đạt `CI_PASSED` cho test tự động SIM-01–09. Windows Server 2022 build Release 0 cảnh báo, 0 lỗi và đạt **256/256 test**, không bỏ qua ca nào. Các ca Windows ở cột cuối cần bằng chứng riêng từ môi trường đích. [CI trên đúng SHA](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49944652822)

| Issue | Phần đã có và mức xác minh | Tiêu chí còn mở | Ca Windows |
|---|---|---|---|
| [SIM-01 #4](https://github.com/tuandatng3838-debug/usb-safe-import/issues/4) | `SIMULATION_PASSED` cho interface, adapter và đường gọi chính ở ứng viên `e44a4e0`. | Xác minh WMI trên máy đích. Kịch bản tổng hợp ở SIM-02. | [Endpoint Lab](Endpoint-Lab.md), USB A/B và thiết bị chưa có volume |
| [SIM-02 #5](https://github.com/tuandatng3838-debug/usb-safe-import/issues/5) | `SIMULATION_PASSED` tại `ce6a35a`. Nguồn USB giả chạy qua bộ theo dõi phiên dùng trong WinForms và luồng nhập PNG. Release 163/163. [Bàn giao](handoffs/sim-02.md) | Ca Windows PnP trong guest. | [Endpoint Lab](Endpoint-Lab.md), USB A/B, rút/cắm, quyền theo phiên |
| [SIM-03 #3](https://github.com/tuandatng3838-debug/usb-safe-import/issues/3) | `SIMULATION_PASSED`. Có dry-run riêng kiểm 0 ghi và lỗi đọc/ghi, verify mismatch tại c68dcd3. [Bàn giao](handoffs/post-demo.md) | Backend Windows và phép áp/hoàn tác thực chờ lab. | [Endpoint Lab](Endpoint-Lab.md), Group Policy; [H04–H06](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper) |
| [SIM-04 #2](https://github.com/tuandatng3838-debug/usb-safe-import/issues/2) | `SIMULATION_PASSED`. Đã kiểm SID, quyền quản trị, hai yếu tố, baseline và phát lại. SIM-05 kiểm client tự khai quyền. [Bàn giao](handoffs/post-demo.md) | VM-02 xác minh token thật, UAC và Hello. | [H01–H04](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper) |
| [SIM-05 #6](https://github.com/tuandatng3838-debug/usb-safe-import/issues/6) | `SIMULATION_PASSED`. Test host Named Pipe và backend giả tại 7dc2802. Probe Windows tại 9977c50 xác minh SID thực của caller cùng tài khoản và kết thúc impersonation trước consent giả. [Bàn giao](handoffs/post-demo.md) | VM-02 xác minh quyền truy cập pipe qua mức nâng quyền và danh tính Windows. | [H01–H04](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper), VM-02 |
| [SIM-06 #7](https://github.com/tuandatng3838-debug/usb-safe-import/issues/7) | `SIMULATION_PASSED`. Journal SQLite bền vững tại 3ca48e6. [Bàn giao](handoffs/post-demo.md) | Triển khai quyền lưu trữ và diễn tập phục hồi trên lab. | [H05–H06](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper) |
| [SIM-07 #8](https://github.com/tuandatng3838-debug/usb-safe-import/issues/8) | `SIMULATION_PASSED`. Ca gián đoạn, mở lại, rollback lặp, xung đột và lỗi hoàn tác với backend giả tại 3ca48e6. [Bàn giao](handoffs/post-demo.md) | Thử giao dịch và hoàn tác thật trong LAB-05. | [H05–H06](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper), LAB-05 |
| [SIM-08 #10](https://github.com/tuandatng3838-debug/usb-safe-import/issues/10) | `SIMULATION_PASSED`. Storage ảo với danh tính riêng, kiểm chủ phiên, mã tệp, quota, rút ổ và hash tại b54c6b2. [Bàn giao](handoffs/post-demo.md) | E01–E04 trên cấu hình và giấy phép mục tiêu. | [E01–E04](Helper-Explorer-Lab.md#task-6--quyền-đọc-theo-danh-tính) |
| [SIM-09 #9](https://github.com/tuandatng3838-debug/usb-safe-import/issues/9) | `SIMULATION_PASSED` tại `c7f1c7f` và snapshot tích hợp `ffb358d`. Có test quota, chiều dài, exit code, hủy và không công bố đầu ra vượt hạn. [Bàn giao](handoffs/post-demo.md) | Smoke từ ZIP CI đạt trên host và Windows Sandbox. Đối chiếu trên VM đích nếu cấu hình khác Windows Sandbox. | [Worker AppContainer](Worker-AppContainer-Lab.md), VM-04 |

## Bằng chứng SIM-01

- Commit triển khai từ Symphony là `e44a4e0f654a83034ed45394b26752a3eb4b61f0` trên branch review cục bộ `review/sim-01`. Bundle đã được kiểm tra trước khi nhập. Cây mã nguồn `5c055ed7205d0a18200bdf35f3782282acacb6c3` trùng với bản dựng kiểm tra ban đầu.
- `IUsbDeviceSource` nhận sự kiện, kiểm kê và tra cứu ổ. Điểm vào ứng dụng truyền `UsbMonitor` cho `MainForm`. Ba kiểm thử `UsbDeviceSourceTests` dùng fake cho inventory, lookup, lỗi nguồn và vòng đời đăng ký sự kiện.
- TDD trên Windows gồm phép thử trước khi đưa interface vào, có lỗi biên dịch `CS2001` do thiếu file interface. Sau khi đưa triển khai vào, bộ lọc `FullyQualifiedName~UsbDeviceSourceTests` đạt 3/3, toàn bộ Release đạt 128/128 và build đạt 0 cảnh báo, 0 lỗi trên cây mã nguồn đã đối chiếu. Tập fixture và tài nguyên mẫu ghim giữ nguyên.
- QA độc lập trên chính SHA `e44a4e0` lặp lại build Release đạt 0 lỗi, 0 cảnh báo và test Release đạt 128/128. QA đối chiếu đường gọi WinForms, lớp `UsbMonitor`, các tệp mẫu ghim và giữ ca tích hợp USB cho SIM-02.
- Mốc SIM-01 kiểm tra đường gọi WinForms và adapter bằng fake. Ca USB vật lý cùng hành vi WMI trên VM đích thuộc ma trận lab.

## Mốc VM và máy thật

| Mốc | Trạng thái | Bằng chứng cần thu |
|---|---|---|
| VM-01, VM-03, VM-05 | `BLOCKED` cho các phần xác minh môi trường còn lại. | VM lab được duyệt, tài khoản thử, chính sách và baseline có thể hoàn tác. Thu bằng chứng cho Windows backend, service account/ACL và apply/verify/rollback. |
| VM-02 / H01–H06 probe (22/12/2026) | `SIMULATION_PASSED` / `VM_PROBE_VERIFIED`. 102 test Helper đạt; lab1 xác minh UAC, SID, Hello, mật khẩu ứng dụng, replay một nonce, ACL và journal SQLite với backend giả lập. | Bằng chứng lịch sử của probe; xem dòng Helper Windows thật bên dưới cho tiến độ sản phẩm. [Biên bản](handoffs/helper-uac-lab1.md). |
| VM-02 / Helper Windows thật (22/12/2026) | `VM_VERIFIED` trong phạm vi workgroup, Helper v6. SID caller IPC thật; H01–H05 cục bộ, H06 xung đột quan sát được trong Registry thử riêng; PNY chặn và phục hồi, Lexar đối chứng. Pop-up Hello và mật khẩu tự hiện. | Còn Hello chưa cấu hình trong sản phẩm, khôi phục khi receipt chưa seal, lần ghi giống hệt từ bên ngoài, persistence/GPO refresh và domain/MDM. [Biên bản](handoffs/helper-windows-lab1.md). |
| VM-02 / Chu trình đúng gói Helper v6 (22/12/2026) | `VM_VERIFIED`: Apply, Verify, Rollback cùng giao dịch PNY; PnP Error 1 khi chặn, Error 0 sau hoàn tác; Lexar luôn đọc được. Cả ba lần Hello/mật khẩu tự hiện; journal Restored, checksum hợp lệ. | [Bằng chứng bổ sung](handoffs/helper-windows-lab1.md#nghiệm-thu-chu-trình-đúng-gói-v6). |
| VM-04 | `VM_VERIFIED` cho phép thử AppContainer trong Windows Sandbox. | Worker trích từ đúng ZIP CI đạt sáu mẫu, từ chối mẫu sửa, hai đối chứng loopback thành công. AppContainer báo `File=DENIED` và `Loopback=TIMEOUT`, listener không nhận kết nối trong thời hạn theo dõi. Lặp trên VM đích nếu cấu hình triển khai khác Windows Sandbox. [Bàn giao](handoffs/post-demo.md#kiểm-tra-lại-snapshot-bàn-giao) |
| LAB-01–LAB-05 | `BLOCKED` cho xác minh vật lý. | Hai USB, đường quản trị dự phòng, cấu hình Windows và giấy phép, rồi chạy [Endpoint Lab](Endpoint-Lab.md), [H01–H06 và E01–E04](Helper-Explorer-Lab.md). |

## Tính khả thi của quyền đọc theo danh tính

Device Installation Restrictions khống chế việc cài hoặc cập nhật thiết bị bằng Group Policy. Removable Storage Access điều khiển quyền truy cập lớp lưu trữ. Với luồng Explorer và Import Service, Microsoft Defender for Endpoint Device Control là phương án cần thử vì điều kiện rule trên Windows có thể gắn với SID của người dùng hoặc nhóm. Microsoft liệt kê Windows 10/11 với anti-malware client từ `4.18.2103.3` và Defender for Endpoint Plan 1, Plan 2 hoặc Defender for Business, cùng các mốc phiên bản bổ sung cho từng tính năng. Edition Windows Enterprise trên máy phát triển chỉ là một phần cấu hình. Phải ghi giấy phép đang có hiệu lực, phiên bản client và nguồn chính sách tại nơi thử. [Device Installation](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-deviceinstallation) · [Removable Storage Access](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-admx-removablestorage) · [Điều kiện Device Control](https://learn.microsoft.com/en-us/defender-endpoint/device-control-overview) · [Rule theo SID](https://learn.microsoft.com/en-us/defender-endpoint/device-control-policies)

Điều kiện quyết định là E01 và E02 trên cùng thiết bị, phiên gắn, volume, tệp và chính sách hiệu lực, với hai danh tính thực thi khác nhau. Thử với hệ thống tệp cần hỗ trợ, gồm FAT32 hoặc exFAT khi nằm trong phạm vi. ACL NTFS, mô phỏng, kết quả nhận diện USB hay việc mở tệp trong Windows Sandbox đều chỉ cung cấp bằng chứng trong phạm vi phép thử của chúng. [Phiếu E01–E04](Helper-Explorer-Lab.md#task-6--quyền-đọc-theo-danh-tính)

## Quy tắc chạy test và bàn giao

Windows backend cần phê duyệt và nghiệm thu trước khi bật. Chạy simulation và CI với dữ liệu giả hoặc mẫu ghim, không sửa Group Policy, Registry policy hoặc thiết bị, không cài service, không nâng quyền. Fake authorization chỉ dùng trong test. Dừng khi phát hiện lỗi bảo mật hoặc không thể xác minh kết quả.

Mỗi issue ghi SHA, lệnh và kết quả, phạm vi dữ liệu, trạng thái theo từng ca và phần còn chờ. QA dùng cùng SHA, chỉ trả lại tiêu chí chưa đạt.

## Nghiệm thu trình xem và đóng gói hậu demo

| Hạng mục | Trạng thái | Bằng chứng |
| --- | --- | --- |
| DOCX, XLSX và PPTX mẫu trong Windows Sandbox | `VM_VERIFIED` | Guest thật hiển thị đủ ba tab chỉ đọc với nội dung đã ghim. Share từ chối ghi. Kiểm trên profile được sinh bởi trình xem, có gắn phép đo lúc hiển thị. |
| Mạng trên profile Office do ứng dụng tạo | `VM_VERIFIED` | Guest không có giao diện hoạt động ngoài loopback và không có tuyến mặc định IPv4/IPv6. TCP từ guest thất bại trong khi đối chứng host trên cùng điểm thử thành công. |
| Gói hậu demo `1e066ce` trong guest không có .NET chia sẻ | `VM_VERIFIED` cho startup và chọn mẫu | Cửa sổ mở bằng runtime kèm ZIP và liệt kê đủ bảy mẫu trong USB mô phỏng. 256/256 test Release trên host, smoke Worker từ ZIP đạt. |
| ZIP demo `9339bff` trong guest không có .NET chia sẻ | `VM_VERIFIED` cho startup | Đối chiếu 735 tệp và xác nhận CoreCLR nạp từ gói. Guest là Enterprise build 26100 có `MpCmdRun.exe`; PP-E1 trên Pro và PP-E2 vẫn chờ. |
| PP-E1 · Pro đã tắt Sandbox | `VM_VERIFIED` cho `edf7a6f` | Windows 10 Pro build 19045.2965 x64, token thường, Disable-WindowsOptionalFeature và boot mới, ZIP `8446A01BE705DA43DA70A2A369B16F5AB536BA0B68864F82D9F0530F77D462C1`. Run `7bebc22119dd41a69099258c5567a926`, banner đúng, nút mở bị khóa, hai fixture có quyết định đúng, audit 4 sự kiện, PDF khớp SQLite. [Biên bản và log](handoffs/portable-preflight-lab2.md). |
| PP-E2 · Thiếu executable Defender | `VM_VERIFIED` cho `edf7a6f` | Windows Server 2022 Standard Server Core build 20348 x64, tài khoản thường, hai scanner `Absent` sau boot. Cùng ZIP `8446A01BE705DA43DA70A2A369B16F5AB536BA0B68864F82D9F0530F77D462C1`. Run `e741548a7bdf4313a684fffdea92d40d`, banner đúng, PNG hợp lệ bị từ chối với engine Defender Unavailable, PNG giả sai chữ ký, audit 4 sự kiện, 0 view/published/staging. Defender và kết nối được phục hồi. [Biên bản và log](handoffs/portable-preflight-lab2.md#pp-e2--thiếu-microsoft-defender). |
| Luồng nhập trên ZIP CI khi Defender trả lỗi và Sandbox lồng không khả dụng | `VM_VERIFIED` cho từ chối đầu ra, audit và xuất PDF | Guest Enterprise có `MpCmdRun.exe`. PNG mẫu bị từ chối do lỗi quét, PNG giả sai chữ ký, nút mở bị khóa và không có đầu ra. Kiểm chuỗi audit đạt. App xác nhận lưu báo cáo và tệp trong guest có đầu và cuối PDF hợp lệ. Ca Pro và ca thiếu executable chờ lab. |
| Luồng nhập thành công và từ chối PNG trên ZIP CI | Đạt trên host cho nhập và audit; `VM_VERIFIED` cho profile xem PNG | Defender thật chấp nhận PNG mẫu, mẫu giả bị từ chối vì chữ ký. Guest hiển thị tab của ảnh dựng lại và từ chối ghi vào share. Báo cáo PDF khớp quyết định, SHA-256 và 5 sự kiện audit. [Log theo snapshot](handoffs/post-demo.md#luồng-nhập-và-mở-png-từ-gói-ci) |
| Clipboard trên profile PNG do ứng dụng tạo | Đã đo host → guest ở mức hiện diện định dạng Unicode | Host có định dạng Unicode và số thứ tự clipboard giữ nguyên. Trong guest đã kết nối, định dạng vắng trong sáu giây quan sát. Ca dùng chuỗi đánh dấu hai chiều còn chờ môi trường clipboard dành riêng. [Log theo snapshot](handoffs/post-demo.md#kiểm-tra-clipboard-và-host-qemu) |

[Commit, hash và log từng ca](handoffs/post-demo.md)
