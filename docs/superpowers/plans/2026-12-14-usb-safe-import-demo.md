# Kế hoạch triển khai demo USB Safe Import

> Khi bắt đầu triển khai, dùng `superpowers:executing-plans` để làm từng đầu việc. Khi có phân công agent, dùng quy trình Astra + Symphony và QA độc lập theo hướng dẫn bên dưới.

**Mục tiêu.** Trong 5–7 phút, trình diễn được luồng chọn USB, kiểm tra tệp, tái tạo PNG, mở bản dựng trong Windows Sandbox và tra lại phiên. Khi có lab, chứng minh chính sách Windows trên hai USB thử, kể cả khi ứng dụng đã đóng.

**Kiến trúc.** Giữ WinForms, .NET SDK 8.0.428, SQLite, Microsoft Defender, Worker AppContainer, Windows Sandbox và xUnit. Dùng lại `IUsbDeviceSource`, `AttachmentSessions`, `DevicePolicy`, bộ quét, trình xuất và chuỗi băm audit. Cùng một giao diện ba bước dùng cho nguồn USB mô phỏng và nguồn Windows. [Định hướng đồ án](../../USB_Safe_Import_Ke_Hoach_Cuoi.md) · [Mẫu UI đã duyệt](../../USB_Safe_Import_UI_Da_Duyet.png)

## 1. Chốt nền tích hợp và phạm vi

- [ ] Tạo nhánh tích hợp riêng từ `review/sim-01` tại `e44a4e0`, đưa ma trận từ `docs/simulation-matrix` vào nhánh đó và đối chiếu với `origin/main` trước khi mở PR. Hai nhánh đã có trên GitHub. Bản nền SIM-01 đã qua QA với 128/128 test. Ghi lại kết quả mới cho đúng SHA tích hợp. Giữ các sửa đổi cục bộ của maintainer. [Nhánh SIM-01](https://github.com/tuandatng3838-debug/usb-safe-import/tree/review/sim-01) · [Ma trận nghiệm thu](https://github.com/tuandatng3838-debug/usb-safe-import/blob/f00ae79a7c35683fa79d69bd058094846a44c127/docs/LAB-MATRIX.md)
- [ ] Chạy `dotnet build UsbGuard/UsbGuard.csproj -c Release` và `dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release` trên Windows. Nếu máy gặp lại lỗi bộ phân giải workload, chỉ đặt `MSBuildEnableWorkloadResolver=false` cho process kiểm tra và ghi điều kiện đó vào biên bản. Ghi `CI_PASSED` khi GitHub Actions đã qua trên đúng SHA.
- [ ] Giữ P0 ở luồng PNG mẫu, lịch sử và nghiệm thu thiết bị. Bộ mẫu đã nằm trong repo: `gold-circle.png`, `green-square.png` và `text-fake.png`. Kịch bản chính dùng một PNG hợp lệ và tệp giả. Khi có USB thử A, chép nguyên các tệp đã ghim lên thư mục gốc của ổ và đối chiếu SHA-256. USB B dùng cho ca chính sách. [Tệp mẫu đã ghim](https://github.com/tuandatng3838-debug/usb-safe-import/tree/e44a4e0f654a83034ed45394b26752a3eb4b61f0/UsbGuard/DemoFixtures)

## 2. P0 · Demo ba bước, triển khai ngay bằng mô phỏng

### Giao diện WinForms

| Bước | Giao diện và hành vi |
| --- | --- |
| **1. Chọn USB** | Hiện tên ổ, ký tự ổ, dung lượng khi đọc được và trạng thái quen/lạ. Giữ nhãn **USB mô phỏng** trên mọi bước khi đang dùng nguồn giả. Cho chọn **Chỉ dùng lần này** hoặc **Ghi nhớ** khi thiết bị đủ điều kiện. Đặt VID/PID/serial và **Thu hồi** trong **Quản lý USB**. Phân biệt **Ứng dụng chưa cho nhập**, **Windows chưa cấp ổ đọc được** và **Windows đã chặn**. Trạng thái cuối chỉ hiện khi có bằng chứng đúng thiết bị và chính sách. |
| **2. Chọn và kiểm tra tệp** | Hiện ổ đang dùng, tên và kích thước các tệp gốc. Có thao tác **Kiểm tra tệp** và **Hủy**. Danh sách chỉ đọc metadata và không tạo bản xem trước từ tệp đầu vào. Khi mất phiên gắn, hủy và đưa người dùng về bước chọn USB. |
| **3. Kiểm tra và mở** | Hiện **Có thể mở** hoặc **Không thể mở**, biểu tượng và lý do ngắn ở từng dòng. Nút **Mở N tệp** đếm theo đầu ra đã xác minh. Giữ kết quả khi Sandbox lỗi và cho thử lại. Đặt hash, mã phiên và chi tiết engine trong **Lịch sử**. |

Giữ bố cục từ mẫu đã duyệt, dùng Segoe UI, căn trái danh sách, dùng một nút chính mỗi bước. Màu và biểu tượng đi cùng nhãn chữ. Kiểm focus bàn phím, tab order, chữ tiếng Việt và độ đọc ở 100%/150%.

### Tích hợp nguồn và xử lý tệp

- [ ] Tiếp tục SIM-02 trên interface SIM-01. Dùng fake cho sự kiện cắm/rút, hai thiết bị cùng lúc, USB thiếu serial, đổi thiết bị trên cùng ký tự ổ và lỗi kiểm kê. Cho phép dùng một lần gắn với phiên hiện hành. Cả nguồn mô phỏng và nguồn Windows dùng cùng đường kiểm tra quyền.
- [ ] Luồng USB Windows chỉ mở tệp được chọn trong thư mục gốc của volume đang gắn. Xác minh handle thuộc volume và phiên đó, từ chối đường dẫn ra ngoài volume hoặc qua liên kết, rồi đọc một snapshot tối đa 20 MiB bằng `LabPngSnapshot`. Kiểm lại phiên trước khi công bố. Hủy trước khi xuất nếu rút ổ, đổi phiên hoặc không xác nhận được handle. Hết hạn quyền cũ khi thiết bị khác dùng lại ký tự ổ.
- [ ] Dùng cùng snapshot cho kiểm chữ ký định dạng, SHA-256, Defender và Worker. Chỉ chuyển mẫu ghim đúng hash đến Worker. Tệp ngoài phạm vi, lỗi quét, timeout, mất bằng chứng Defender hoặc đầu ra Worker sai đều dừng trước khi chia sẻ. Tệp hỏng bị từ chối theo bước thực tế phát hiện lỗi. Giữ mẫu chuẩn để đối chiếu digest và kích thước đầu ra.
- [ ] Ghi nguồn thật/mô phỏng, mã phiên gắn, thời gian, quyết định thiết bị, từng lựa chọn và lý do, kết quả engine, SHA-256 khi đã đọc, kết quả CDR và trạng thái Sandbox. Thêm dữ liệu theo phiên vào audit cùng giao dịch với kết quả và giữ khả năng đọc lịch sử cũ. Trạng thái **Đã yêu cầu mở** phục vụ tra cứu. Ảnh hiển thị trong guest được xác minh bằng quan sát riêng.
- [ ] Tái sử dụng hồ sơ Sandbox chỉ đọc, tắt mạng và clipboard, chỉ ánh xạ đầu ra đã kiểm lại với audit. Giữ thư mục xem tới lúc xác nhận Sandbox đã đóng. Lỗi khởi chạy hoặc thiếu Sandbox giữ kết quả để người dùng thử lại. [Cấu hình Windows Sandbox](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file)

**Điều kiện qua mốc.** Chạy test tự động cho trạng thái gắn/rút, đổi ổ trên cùng ký tự, tệp giả, PNG hỏng, loại ngoài phạm vi, vượt quota, Defender lỗi hoặc timeout, Worker lỗi hoặc đầu ra sai, sửa audit và lỗi Sandbox. Chạy thử tay với đúng SHA: mở được ảnh dựng lại trong guest, tệp giả vắng trong thư mục chia sẻ, ghi vào share bị từ chối và lịch sử khớp kết quả. Thử bàn phím, DPI 100%/150% và quan sát ba người mới thực hiện luồng chính cùng một ca lỗi. Ghi các lần thử còn thiếu.

## 3. Lab cá nhân và USB thật

| Môi trường | Việc cần làm và bằng chứng |
| --- | --- |
| **Máy hiện tại, chưa có USB mẫu** | Dùng nguồn mô phỏng và bộ mẫu ghim. Chạy Defender, AppContainer và Windows Sandbox trên Windows. Ghi `SIMULATION_PASSED` theo ca và ghi quan sát guest riêng. |
| **VM Windows cá nhân** | Đề xuất Hyper-V với Windows 11 Pro/Enterprise, 4 vCPU, RAM 8 GiB và đĩa ảo động 80 GB. Dùng tài khoản thường và quản trị viên lab. Tạo checkpoint trước thay đổi. Thử chính sách và phục hồi trong VM. Nếu chạy Sandbox trong guest, cần ảo hóa lồng nhau và kiểm tra mở được bằng thực tế. Có thể thử Sandbox trực tiếp trên máy hiện tại trước. [Cài Windows Sandbox](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-install/) · [Checkpoint Hyper-V](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/checkpoints) |
| **Máy Windows thử riêng hoặc VM có USB passthrough trực tiếp** | Khi có hai USB, xác minh thiết bị A/B và sự kiện PnP trong hệ điều hành đang thử. Chạy app bật, app tắt, rút giữa lúc nhập, cắm lại và hoàn tác. Ổ chia sẻ qua Enhanced Session chỉ dùng làm dữ liệu kiểm tra ở mức chia sẻ. Với USB passthrough, ghi rõ guest, hypervisor và bằng chứng PnP. [Chia sẻ thiết bị Hyper-V](https://learn.microsoft.com/en-us/windows-server/virtualization/hyper-v/enhanced-session-mode) |

- [ ] Quản trị viên áp dụng Group Policy thủ công trên lab được duyệt. Trước khi áp, ghi baseline và kiểm tra đường quản trị phục hồi. Xác minh USB A đọc được, USB B bị giới hạn đúng chính sách khi app bật và đã đóng. Ghi riêng trạng thái PnP, có volume và đọc được. Dùng quy trình hoàn tác chính sách rồi kiểm lại A/B và thiết bị thiết yếu. Checkpoint là đường phục hồi dự phòng. [Quy trình Endpoint Lab](../../Endpoint-Lab.md) · [Phạm vi Windows Device Installation](https://learn.microsoft.com/en-us/windows/client-management/mdm/policy-csp-deviceinstallation)
- [ ] Chạy ca Defender phát hiện hoặc cách ly EICAR riêng trong lab được duyệt, theo hướng dẫn Microsoft. Nếu Defender cách ly trước khi ứng dụng đọc được, ghi đúng nguồn quan sát. Giữ bộ mẫu nhập chính dùng dữ liệu vô hại. [Ca xác minh Defender](https://learn.microsoft.com/en-us/defender-endpoint/validate-antimalware)
- [ ] Ghi Windows build, SDK, phiên bản Sandbox, SHA ứng dụng, mã phiên, loại tài khoản và bằng chứng cho từng ca. Dùng `VM_VERIFIED` cho ca chạy trong guest và `PHYSICAL_LAB_VERIFIED` cho ca chạy trực tiếp trên máy thử vật lý. Nếu thiếu USB hoặc môi trường, giữ ca tương ứng ở trạng thái chờ và trình diễn phần mô phỏng có nhãn rõ.

## 4. P1 và bàn giao demo

- [ ] Sau khi luồng PNG ổn định, chỉ đưa PDF raster và DOCX vào buổi demo khi mỗi loại có mẫu đạt, mẫu bị từ chối và trình xem hiển thị được trong Sandbox tắt mạng trên máy demo. Tái sử dụng báo cáo PDF và đối chiếu từng trường với đúng phiên SQLite đã chọn.
- [ ] Kịch bản 5–7 phút gồm chọn USB, dùng một lần, kiểm tra PNG và tệp giả, mở ảnh dựng lại trong Sandbox rồi tra lịch sử. Khi thiết bị đã qua lab, thêm ca đối chứng A/B và bằng chứng chính sách khi app đóng. Nếu thiếu lab, dùng kịch bản USB mô phỏng. Bàn giao bản Release, bộ mẫu, checklist và log nghiệm thu gắn với SHA.
- [ ] Để sau đợt demo này: Helper có Windows Hello và mật khẩu, hạn chế Explorer, mở rộng XLSX/PPTX/JPEG, VirusTotal/YARA, quản trị tập trung và presentation. Giữ backlog hiện có để tiếp tục sau demo.

## 5. Hướng dẫn dùng skill, plugin và công cụ

| Khi nào | Cách dùng và đầu ra cần có |
| --- | --- |
| **Rà yêu cầu hoặc chia issue** | Dùng `@andrej-karpathy-skills` với `karpathy-guidelines` để nêu giả định, giới hạn diff và viết điều kiện đạt quan sát được. Dùng `@feature-dev` cho đầu việc xuyên UI, phiên USB và backend. Đi theo các bước đọc đường gọi hiện có, chốt trường hợp lỗi, đề xuất thay đổi tối thiểu rồi review diff. Với sửa nhỏ, giới hạn ở phần liên quan của quy trình. |
| **Lập hoặc thực thi kế hoạch** | Dùng `superpowers:writing-plans` để chia mốc có đầu vào, kết quả và cách kiểm. Dùng `superpowers:using-git-worktrees` khi tạo checkout riêng, `superpowers:test-driven-development` cho hành vi mới, `superpowers:systematic-debugging` khi có lỗi chưa rõ nguyên nhân, và `superpowers:verification-before-completion` trước khi ghi đã hoàn thành. |
| **Đổi giao diện** | Dùng `@frontend-design` để đối chiếu mẫu duyệt và chốt bố cục, chữ, thứ tự focus, nhãn trạng thái và hành động chính cho mỗi bước. Build và unit test bằng CLI trước, sau đó mở WinForms khi cần kiểm giao diện thực, chụp đúng màn hình có thay đổi hoặc lỗi. Playwright chỉ dùng nếu một đầu việc có giao diện web. |
| **Đọc nhiều log hoặc nối lại phiên làm việc** | Dùng `@context-mode`: gọi `ctx_resume` khi mất bối cảnh, dùng `ctx_search` cho từ khóa đã lập chỉ mục và Context Mode để rút gọn log dài. Với dữ liệu ngắn, dùng `rg`, `git` hoặc test lọc trực tiếp. Giữ lệnh, mã thoát, SHA và chẩn đoán đủ để lặp lại. |
| **Tìm skill còn thiếu** | Dùng `@omgskills` để tìm đúng mục đích cần hỗ trợ. Đọc nội dung và nguồn ghim trước khi đề xuất cài. Checklist `acceptance-verification` phù hợp cho QA đối chiếu từng tiêu chí với hành vi quan sát ở đúng SHA. Dùng skill sẵn có khi đã đủ cho đầu việc. |
| **Làm việc với GitHub và Symphony** | Dùng GitHub connector cho issue, PR và comment bàn giao khi đã được giao thao tác đó. Astra chốt một issue, gắn `symphony-ready`, rồi Symphony chạy Dev Agent trong checkout riêng. Chuyển `symphony-review` khi có commit và bằng chứng. QA độc lập dùng cùng SHA, kiểm thử và chỉ chuyển lại các tiêu chí chưa đạt. Khi Symphony bàn giao bằng Git bundle, xác minh rồi nhập đúng commit để QA chạy trên Windows. [WORKFLOW.md](../../../WORKFLOW.md) |
| **Công việc nền Windows** | Dùng PowerShell và CLI trước. Khi cần thiết lập Windows SDK, manifest hoặc đóng gói MSIX, kiểm `winapp --version` và trợ giúp lệnh rồi dùng WinAppCli theo hướng dẫn workspace. Kiểm thử chính sách thực chỉ chạy trong lab được duyệt. |

Mẫu comment bàn giao cho mỗi issue: **mục đã làm → nhánh và SHA → lệnh kiểm thử, môi trường và kết quả → bằng chứng theo tiêu chí → ca còn chờ và lý do**. Dùng các trạng thái trong ma trận, chạy lại trên đúng SHA trước khi ghi một mức xác minh mới.

