# USB Safe Import — Kế hoạch đồ án và triển khai cuối

> **Dành cho người triển khai:** Dùng `superpowers:executing-plans` để chạy từng task. Dùng `superpowers:test-driven-development` cho các quy tắc có thể tự động hóa và `superpowers:verification-before-completion` trước khi đánh dấu qua mốc. Các ô kiểm bên dưới dùng để theo dõi tiến độ.

**Mục tiêu** — Windows thực thi chính sách với USB chưa duyệt ngay cả khi đóng app. Tệp nhập từ USB được duyệt vẫn phải qua kiểm tra, tái tạo và xem trong Windows Sandbox (WSB).

**Trạng thái** — Bản hợp nhất sau khi người dùng duyệt giao diện, ba vai trò IT phản biện chéo và Astra tham khảo hai lượt rà soát theo vai senior Windows Endpoint và AppSec/CDR. Đây là tài liệu điều phối triển khai và nghiệm thu. Các cuộc rà soát do agent mô phỏng. Các kết luận về môi trường Windows chỉ được ghi đạt sau ca thử thực tế.

**Giao diện đã duyệt** — [Mockup dành cho người không chuyên CNTT](USB_Safe_Import_UI_Da_Duyet.png).

**Môi trường** — Baseline demo dùng Windows 11 Enterprise, SDK .NET 8.0.428, target `net8.0-windows10.0.19041.0`, WinForms, SQLite và xUnit. `global.json` trong Git ghim SDK 8.0.428. Ghi SDK thực tế, target và SHA khi đối chiếu kết quả build. Nguồn gốc là `UsbGuard.zip`. [Trạng thái dự án](STATUS.md)

## Tiến độ và phạm vi bằng chứng

| Hạng mục | Kết quả đã ghi và việc còn chờ |
|---|---|
| Build và demo | Dùng bản công bố `demo-2026-12-15` khi trình diễn. Handoff hậu demo `ffc493b` ghi nhận Windows CI build Release và 256/256 test ở `0d1f47e`. Các ca nhập, Worker và Sandbox áp dụng cho đúng gói và môi trường đã thử. [Bản demo](https://github.com/tuandatng3838-debug/usb-safe-import/releases/tag/demo-2026-12-15) · [Handoff hậu demo](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/docs/handoffs/post-demo.md) |
| Sandbox và portable preflight | Clipboard hai chiều đã qua với profile độc lập từ `e9aee13`. Profile ứng dụng có bằng chứng kiểm tra chiều host → guest ở mức hiện diện định dạng. PP-E1 đạt trên lab2 Windows 10 Pro và PP-E2 đạt trên lab3 Windows Server 2022 Core với ứng viên FAT32 `edf7a6f`. Ca clipboard hai chiều trên profile ứng dụng và phần mở/đóng Sandbox trong ca UI trên tài khoản lab sạch còn chờ. PP-E3 đã đạt theo handoff của ZIP phát hành trước. [Endpoint Lab](Endpoint-Lab.md) · [Checklist Portable Preflight](Checklist-Portable-Preflight.md) · [Biên bản PP-E1/PP-E2](handoffs/portable-preflight-lab2.md) |
| USB và Windows policy | Lexar và PNY đã qua ca vòng đời USB trên laptop Windows 11 Enterprise với bản sửa `5143d22`; bản tích hợp `edf7a6f` đạt build, 256 test, đóng gói và ca WinForms A/B ngày 21/12. [Bàn giao tích hợp](handoffs/fat32-integration.md). Còn nghiệm thu Windows policy, hoàn tác và Helper/Explorer trên cấu hình tương ứng. [Bàn giao A/B](handoffs/usb-ab-lifecycle.md) · [Endpoint Lab](Endpoint-Lab.md) · [Helper/Explorer Lab](Helper-Explorer-Lab.md) |

## Bàn giao agent · Năm ưu tiên phát triển

**Phạm vi bàn giao** là hoàn thiện demo USB Safe Import và khắc phục lỗi phát hiện được qua các ca dưới đây. Đã có **hai USB vật lý A/B**. Agent bắt đầu từ ưu tiên 1, ghi SHA, phiên bản gói và môi trường, rồi dùng bản demo hiện có để tái hiện trước khi sửa. Ca thiếu môi trường hoặc mẫu phù hợp được ghi là chờ cùng điều kiện cần để chạy tiếp. [Handoff hậu demo](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/docs/handoffs/post-demo.md) · [Quy trình bàn giao](../WORKFLOW.md#handoff-format)

| Thứ tự | Việc agent cần làm | Điều kiện hoàn thành |
|---|---|---|
| **1. Xác nhận vòng đời USB với A/B** | Đã kiểm kê và thử gắn đồng thời, rút A khi B vẫn gắn, cắm lại, đổi cổng và rút trong lúc nhập fixture trên `5143d22`. [Task 3](#task-3--nhận-diện-và-chính-sách-trong-app) · [Bằng chứng A/B](handoffs/usb-ab-lifecycle.md) | App nhận đúng ổ và phiên. Rút A thu hồi phiên A, B vẫn dùng được. Phiên đã mất hiệu lực dừng thao tác đọc và không công bố đầu ra dở. |
| **2. Hoàn thiện luồng demo trên tài khoản lab sạch** | Chạy đúng ZIP `demo-2026-12-15` qua giao diện ba bước. Dùng PNG ghim hợp lệ và fixture giả PNG, mở kết quả trong WSB rồi kiểm lịch sử, xác nhận đóng và lưu PDF. Sửa lỗi cản luồng chính theo ca đã tái hiện. [Task 4](#task-4--luồng-png-và-windows-sandbox) | Chỉ PNG hợp lệ được mở. Lịch sử và PDF khớp mã phiên, quyết định và kết quả quan sát trong WSB. |
| **3. Hoàn tất Portable Preflight** | Đạt PP-E1 trên lab2 Windows Pro đã tắt Sandbox và reboot, PP-E2 trên lab3 Server Core khi hai scanner Defender `Absent`. Cùng gói FAT32 `edf7a6f`, log và dữ liệu đối chiếu đã lưu, môi trường PP-E2 đã hoàn tác. [Checklist Portable Preflight](Checklist-Portable-Preflight.md) · [Biên bản](handoffs/portable-preflight-lab2.md) | Cả hai ca đạt checklist và có log bằng chứng gắn với đúng gói để QA đối chiếu. |
| **4. Nghiệm thu Group Policy và hoàn tác** | Phối hợp với quản trị viên lab áp policy thủ công sau khi đã ghi baseline và thử đường phục hồi. Dùng A đối chứng và B thử hạn chế nếu đủ điều kiện storage. Đối chiếu thiết bị mới, từng cài và đang gắn khi app đóng. [Task 2](#task-2--xác-minh-chính-sách-windows-trên-máy-thử) · [Endpoint Lab](Endpoint-Lab.md) | Biên bản ghi riêng kết quả cài đặt, trạng thái PnP, volume và phép đọc fixture. Hoàn tác đưa hai thiết bị và thiết bị nhập liệu thiết yếu trở về baseline. |
| **5. Xác nhận ranh giới cô lập của gói demo** | Chạy ca clipboard hai chiều trên profile WSB do app tạo, kiểm share chỉ đọc và đúng đầu ra, rồi đối chiếu smoke Worker với gói đang nghiệm thu. Sửa sai lệch nếu tái hiện được và chạy lại ca liên quan. [Task 4](#task-4--luồng-png-và-windows-sandbox) · [Task 7](#task-7--worker-và-các-engine-kiểm-tra) | Có bằng chứng cho đúng profile và gói. Worker chỉ truy cập vùng được cấp, share chỉ chứa đầu ra được duyệt, clipboard bị cô lập theo cấu hình đã thử. |

## Phạm vi sản phẩm và quyết định của Astra

| Lớp | Phạm vi đồ án | Căn cứ nghiệm thu |
|---|---|---|
| Thiết bị | USB lạ/quen, cho phép một lần, ghi nhớ, bỏ ghi nhớ, Allow/Block/Reject, danh sách thiết bị thiết yếu và Group Policy. | Trên máy thử, app đóng và Windows vẫn thực thi chính sách trong phạm vi đã thử. Thử chặn cài và chặn đọc riêng. Đo tác động với thiết bị mới, từng cài và đang gắn. |
| Chính sách nâng cao | USB chỉ đọc, tắt AutoRun, HID, thiết bị tổng hợp, chế độ hạn chế Explorer nếu đủ cơ chế, phần cứng và quyền. | Cấp và kiểm chứng theo từng cấu hình. Nếu thiết bị tổng hợp không tách được theo chính sách, cấu hình nghiêm ngặt từ chối cả thiết bị chưa duyệt. Explorer và dịch vụ nhập phải được thử cùng tệp, cùng ổ, cùng máy với hai danh tính khác nhau. |
| Xác thực và quản trị | App quyền thường, Helper quản trị, Windows Hello và mật khẩu ứng dụng, nhật ký và hoàn tác. | Helper tự kiểm quyền và danh tính cho giao dịch. Phải cấp được phương án phục hồi độc lập với USB đang thử. |
| Nội dung tệp | Kiểm tra định dạng, engine quy tắc, Defender, Worker, tái tạo PNG, PDF và Office. VirusTotal là tùy chọn tắt mặc định. | Mọi tệp nhập đều qua kiểm tra, kể cả từ USB quen. Từng định dạng phải có bộ mẫu, trình xem WSB và ca thất bại. |
| Xem và báo cáo | WSB, giao diện ba bước cho người không chuyên, SQLite, chuỗi băm nhật ký, báo cáo PDF và mã tra cứu dành cho hỗ trợ. | Mỗi lần mở chỉ chia sẻ đúng tập đầu ra đủ điều kiện. Nhật ký phân biệt yêu cầu mở với kết quả người kiểm thử quan sát được. |

USBGuard dựa vào cơ chế cấp quyền thiết bị/giao diện của kernel Linux. Đồ án dùng cơ chế quản trị của Windows với phạm vi đã thử. VID/PID/serial hỗ trợ nhận diện lại, không xác minh firmware. Chứng chỉ thiết bị là nhánh nghiên cứu có điều kiện phần cứng giữ khóa; WinBio/FIDO2, OCR và tray có thể theo sau bản nghiệm thu. Quản lý tập trung đã được duyệt bổ sung theo Task 10, với lộ trình triển khai và nghiệm thu riêng. [USBGuard](https://usbguard.github.io/) · [Chính sách cài đặt thiết bị Windows](https://learn.microsoft.com/en-us/windows/client-management/client-tools/manage-device-installation-with-group-policy) · [NIST về xác thực khóa mật mã](https://pages.nist.gov/800-63-4/sp800-63b.html) · [Roadmap quản lý tập trung](Central-Management-Roadmap.md)

| Mốc duyệt | Điều kiện | Người chịu trách nhiệm |
|---|---|---|
| **Demo lab, Task 1–4** | Thiết bị thử và PNG vô hại có nguồn kiểm soát. GPO áp thủ công, Helper tắt. Xác minh chính sách khi app đóng, hoàn tác và mở đúng đầu ra trong WSB. SDK 8.0.428 giữ nguyên theo yêu cầu đồ án. | Dev phụ trách build/luồng nhập. Hạ tầng ký bằng chứng chính sách và khôi phục. QA ký kết quả thao tác và WSB. Trưởng dự án duyệt mốc sau khi nhận bằng chứng. |
| **Pilot với tệp thật, xét riêng theo cấu hình** | Mọi parser chạy trong môi trường cô lập đã thử quyền tệp/mạng. Snapshot gắn đúng volume và phiên, engine bắt buộc dừng xuất khi lỗi, đầu ra được kiểm tra độc lập, WSB đúng cấu hình. Thêm thử Helper nếu bật. HID, Explorer và định dạng khác có cổng riêng. Runtime còn được hỗ trợ là điều kiện của pilot dài hạn. .NET 10 LTS là đề xuất cần chủ đồ án quyết định riêng. | Chủ quản CNTT duyệt pilot. Hạ tầng sở hữu cấu hình và hoàn tác. An toàn thông tin duyệt cô lập và quyền. QA ký bằng chứng độc lập. PM điều phối và giữ mốc chờ khi thiếu xác nhận kỹ thuật. |
| **Bàn giao** | Người hỗ trợ dùng mã phiên để tái hiện một ca, đối chiếu chính sách và trạng thái WSB, đồng thời diễn tập hoàn tác mà không cần dev thao tác thay. | Hỗ trợ nhận hướng dẫn và đầu mối xử lý. QA xác nhận ca bàn giao. PM chốt phạm vi đã nghiệm thu và liệt kê các chế độ chưa được hỗ trợ trên máy demo. |

[Vòng đời .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)

## Nguyên tắc và trạng thái ban đầu

- Bản sao thử đã build Release thành công sau khi đổi tham chiếu mơ hồ thành `System.IO.FileAttributes.Normal`. SDK trên máy có lỗi manifest workload, nên lần chẩn đoán dùng `MSBuildEnableWorkloadResolver=false` cho tiến trình build. Cần chạy lại build thông thường để xác nhận môi trường chính thức.
- WSB, Group Policy, thiết bị tổng hợp và quyền đọc theo tài khoản vẫn cần thử trên môi trường thật. Ghi bằng chứng và cấu hình cho từng ca. Cơ chế Group Policy được thử thủ công trên máy thử có đường hoàn tác trước khi tích hợp vào app.
- **Allow** cấp quyền nhập trong app khi Windows còn cho phép. **Block** từ chối nhập trong app. **Reject** yêu cầu thay đổi ở Windows. Tách `DenyInstallation` và `DisablePresentDevice` để hiển thị đúng việc Windows đã thực thi.
- App chạy quyền thường. Helper chỉ xử lý yêu cầu quản trị có kiểu dữ liệu xác định. Worker xử lý dữ liệu tệp dưới quyền thường, tách khỏi Helper. WSB cô lập bước xem, sau bước xử lý trên host.
- Nghiệm thu bằng USB, HID và tệp mẫu vô hại. Phạm vi bảo đảm cấp thiết bị giới hạn trong chính sách được xác minh. Định danh lạ/quen dùng thuộc tính USB tự khai báo.

## Cấu trúc và giao diện nội bộ

Giữ `UsbGuard/UsbGuard.csproj` làm project WinForms. Sửa luồng chính qua `UI/MainForm.cs`, dùng lại các lớp trong `Core`, rồi tách `UsbGuard.Core`, `UsbGuard.Helper`, `UsbGuard.Worker` và `UsbGuard.Tests` khi các task tương ứng bắt đầu. Giữ project nguồn trong checkout riêng, dùng bản sao chứa bản vá compile đã thử làm bằng chứng chẩn đoán.

| Giao diện | Dữ liệu hoặc trách nhiệm |
|---|---|
| `DeviceSnapshot` | Khóa thiết bị, PnP instance ID, quan hệ cha/con, lớp thiết bị, danh sách ổ hiện tại và mã phiên gắn. Mã phiên đổi khi thiết bị rút và cắm lại. |
| `DevicePolicy.Evaluate(DeviceSnapshot, PolicySnapshot)` | Quyết định `Allow`, `Block` hoặc `Reject`, kèm lý do, phiên bản chính sách và mục tiêu Windows nếu có. Hàm thuần để kiểm thử mà không thay đổi máy. |
| `PolicyChangeRequest` / `PolicyChangeResult` | ID yêu cầu, thao tác có enum, mục tiêu PnP, phiên bản baseline. Kết quả gồm chính sách dự kiến, trạng thái xác minh, mã lỗi và định danh bản hoàn tác. Helper coi mọi tham số từ App là đề nghị chưa được xác thực, rồi xác thực quản trị viên và mục tiêu trước khi thực thi. |
| `ImportRequest` / `ImportItemResult` | Mã phiên nhập, mã phiên gắn USB và danh sách tệp đã chọn. Mỗi tệp có trạng thái, lý do, kết quả engine, thời gian và tên đầu ra nếu hoàn tất. |
| `IScanEngine.ScanAsync(ScanInput, CancellationToken)` | Nhận cùng bản đầu vào đã đọc. Trả `NoDetection`, `Detected`, `Unavailable`, `Error` hoặc `TimedOut`. Chỉ đi tiếp khi tất cả engine bắt buộc trả `NoDetection`. |
| `SandboxLaunchResult` | `LaunchRequested`, `Unavailable` hoặc `Failed`. Việc trình xem thực sự mở được tệp được đo trong ca nghiệm thu trên máy thử. |

## Luồng giao diện đã duyệt

1. **Chọn ổ USB.** Hiện tên ổ, ký tự ổ và trạng thái quen/lạ bằng chữ. Khi chưa cắm ổ, nhắc **Cắm ổ USB để bắt đầu**. Nếu ổ cần xác nhận, cho chọn **Chỉ dùng lần này**, **Ghi nhớ ổ USB này** hoặc **Quay lại**. Chỉ cung cấp **Ghi nhớ** khi có đủ định danh và chính sách cho phép.
2. **Chọn tệp.** Hiện ổ đang dùng và danh sách tệp đã chọn. Nút **Kiểm tra tệp** bắt đầu xử lý, và **Hủy** dừng phần chưa hoàn thành. Nếu rút ổ trước khi nhập xong, giải thích bằng tiếng Việt và đưa người dùng về bước chọn ổ hoặc chọn lại tệp.
3. **Kiểm tra và mở.** Hiện **Tệp nào có thể mở?** cùng tên từng tệp, nhãn **Có thể mở** hoặc **Không thể mở** và lý do cụ thể. Chỉ bật **Mở N tệp** khi có N đầu ra được phép mở, kèm dòng **Tệp sẽ mở trong cửa sổ riêng.** Khi WSB lỗi, giữ kết quả và hiện hướng xử lý hoặc nút thử lại nếu phù hợp. Nút **Chọn tệp khác** quay về bước 2.

**Quản lý USB và lịch sử** là lối vào riêng cho chính sách thiết bị, lịch sử phiên và cài đặt nâng cao. Kiểm thử luồng chính bằng Tab, Shift+Tab và Enter. Trạng thái phải đọc được bằng chữ và biểu tượng, kể cả khi người dùng khó phân biệt màu. Kiểm tra chữ tiếng Việt ở mức hiển thị 100% và 150%. Ca thử với người dùng không chuyên đạt khi họ tự chọn USB, chọn tệp, mở được đầu ra và nói đúng lý do tệp còn lại không mở được.

Trường hợp danh sách trống, dùng **Chưa thấy ổ USB có thể chọn**. Nếu Windows thấy thiết bị nhưng thiếu ổ đọc được, hiển thị **Windows chưa cung cấp ổ có thể đọc**. Chỉ báo **Windows đã chặn** khi có bằng chứng trùng thiết bị và chính sách. Trạng thái lỗi có bước xử lý ngắn và mã phiên. Nếu WSB đã nhận yêu cầu nhưng tệp không hiện, cho thử lại trong WSB và giữ kết quả kiểm tra. Nghiệm thu với ba người không chuyên hoàn thành độc lập luồng chuẩn và chọn đúng bước tiếp theo với một ca lỗi; ghi điểm mắc và cấu hình hiển thị.

## Task 1 — Khôi phục build và kiểm chứng WSB

- [ ] Ghim `global.json` vào SDK 8.0.428. Sửa `FileAttributes` trong `Core/Cdr.cs`. Chạy `dotnet --version` và build Release. Nếu manifest workload vẫn lỗi, ghi riêng lỗi máy và lệnh chẩn đoán dùng để tái lập.
- [ ] Thử mở một `.wsb` với PNG vô hại trên máy demo. Ghi OS build, phiên bản ứng dụng WSB và bản `.wsb` đã thử. Xác nhận PNG thực sự hiển thị, mạng và clipboard tắt, thao tác ghi thư mục ánh xạ bị từ chối. Tắt chuyển hướng camera, micro, máy in và vGPU trong hồ sơ WSB. Giữ đây là ca tích hợp độc lập với app. [Cấu hình WSB](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-configure-using-wsb-file) · [Phiên bản WSB](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-versions)
- [ ] Chuyển manifest WinForms sang `asInvoker`. Vô hiệu hóa thao tác PnP/Registry có quyền quản trị trong UI cho đến Task 5. Sửa nhánh thiếu WSB thành lỗi trên giao diện, dừng mở đầu ra.
- [ ] **Qua mốc khi** build Release chạy được, app khởi động dưới quyền thường và PNG mẫu mở được trong WSB. `dotnet build -c Release` và kết quả thử WSB được ghi riêng.

## Task 2 — Xác minh chính sách Windows trên máy thử

- [ ] Ghi cấu hình ban đầu, thiết bị thiết yếu và phương án nhập liệu dự phòng. Sao lưu chính sách và diễn tập hoàn tác trước khi thử mặc định từ chối cho nhóm USB lưu trữ mục tiêu.
- [x] Kiểm kê hai USB A/B đã có và ghi model, nhóm thiết bị, instance ID. Khi cả hai phù hợp ca storage, dùng A làm đối chứng được duyệt và B làm mẫu hạn chế. Nếu mẫu nào chưa phù hợp, ghi rõ ca còn thiếu trong biên bản lab. [Endpoint Lab](Endpoint-Lab.md)
- [x] Kiểm thử thủ công hai USB thông thường. Khi app đóng, USB được duyệt sử dụng được và USB chưa duyệt bị Windows chặn theo chính sách thử. Lập ma trận cho thiết bị mới, từng cài và đang gắn, rồi thử lại sau rút/cắm và khởi động lại. Tài khoản thường thử mở và đọc tệp mẫu để phân biệt chặn cài đặt, vô hiệu hóa thiết bị và từ chối truy cập tệp. Đạt trên lab1 với hai USB thật cho ca đã cài, đang gắn, cắm lại và reboot. Ca cài lần đầu dùng USB mass-storage ảo mới theo phương án người dùng duyệt. [Biên bản](handoffs/lab1-group-policy-remaining.md)
- [ ] Giữ ảnh hoặc log trạng thái Windows của từng ca, xác nhận bàn phím và chuột thiết yếu vẫn dùng được, rồi hoàn tác và thử lại. Đóng băng cấu hình đã chứng minh thành baseline của Task 5.
- [ ] Dùng một mã lần chạy cho trước và sau refresh, reboot và rollback. Lưu cấu hình và chủ sở hữu chính sách, kết quả chính sách hiệu lực, PnP/cha-con và quan hệ giữa volume với thiết bị, danh tính tài khoản và kết quả thử đọc. Nếu Windows chưa cấp volume, ghi **chưa thể thử đọc**, không ghi kết quả từ chối quyền đọc. Cấu hình domain/MDM cần một người chịu trách nhiệm và đường khôi phục không phụ thuộc nhóm USB đang thử.
- [x] **Qua mốc khi** kiểm chứng trên máy thử chứng minh được việc chặn ở Windows độc lập với app và hoàn tác đưa máy về trạng thái đã ghi nhận. Đạt trong phạm vi Local Group Policy trên lab1 theo [biên bản nghiệm thu](handoffs/lab1-group-policy-remaining.md).

## Task 3 — Nhận diện và chính sách trong app

- [ ] Tách phần tính quyền nhập thành `DevicePolicy.Evaluate`. Viết ca xUnit cho USB lạ, quen, thiếu serial, nhập một lần hết hiệu lực, bỏ ghi nhớ, baseline được bảo vệ và USB khác dùng lại ký tự ổ.
- [ ] Sửa `UsbMonitor` để liệt kê ổ đã gắn lúc mở app, làm mới khi có sự kiện và hủy lựa chọn của phiên gắn cũ. Dùng định danh VID/PID/serial đầy đủ cho khóa ghi nhớ. PnP instance ID dùng cho thao tác hệ điều hành.
- [ ] Lưu khóa phiên bản mới trong SQLite. Bản ghi cũ chỉ có `model/serial` phải được người dùng xác nhận lại trước khi trở thành USB quen trong schema mới. Hiển thị rõ trạng thái quyết định của app và trạng thái áp dụng Windows.
- [ ] Mục quản lý hiển thị cả thiết bị PnP chưa có ổ đĩa. Khi Windows đã chặn USB, quản trị viên xử lý từ mục PnP, sau đó yêu cầu dò lại hoặc cắm lại và chờ xác nhận của Windows. Nút **Cho nhập** của app chỉ khả dụng khi Windows thực sự cung cấp ổ đọc được.
- [ ] **Qua mốc khi** `dotnet test -c Release` qua các ca chính sách và thử USB thật chứng minh app nhận ra USB quen sau khi khởi động lại.

## Task 4 — Luồng PNG và Windows Sandbox

- [ ] Viết test cho PNG hợp lệ, sai chữ ký, đuôi giả, PNG hỏng, ảnh vượt 16 megapixel, dữ liệu vượt 20 MB, tệp trùng tên, hủy và đổi phiên gắn. Kiểm tra kích thước ảnh trước khi giải mã toàn bộ.
- [ ] Tạo Worker tối thiểu trước khi đưa bộ giải mã PNG vào luồng demo. Đặt timeout và giới hạn tài nguyên bằng Job Object. Giai đoạn đầu dùng mẫu vô hại. Trước khi nghiệm thu với đầu vào chưa tin cậy, chạy Worker trong AppContainer, cấp quyền đọc riêng cho snapshot, quyền ghi riêng cho staging đầu ra và giữ mạng tắt. Ca nghiệm thu phải chứng minh Worker bị từ chối khi đọc một tệp thử nằm ngoài vùng được cấp và khi mở kết nối mạng. Nếu chưa đạt, chỉ demo bằng mẫu vô hại. [AppContainer isolation](https://learn.microsoft.com/en-us/windows/win32/secauthz/appcontainer-isolation)
- [ ] Tạo một snapshot dữ liệu có giới hạn cho mỗi tệp sau khi xác nhận thuộc USB đã chọn. Dùng snapshot cho kiểm tra và tái tạo. Khi rút USB hoặc mã phiên thay đổi, hủy phần chưa đọc. Ghi vào vùng staging nằm ngoài thư mục chia sẻ. Đọc lại đầu ra, chuyển tệp đã hoàn tất vào vùng xuất và chỉ hiển thị **Có thể mở** sau khi kết quả được ghi vào SQLite. Khi mở lại app sau lỗi, đối chiếu SQLite với tệp thực tế và loại đầu ra mồ côi hoặc thiếu tệp khỏi danh sách mở. Kiểm thử lỗi ngay giữa bước ghi tệp và ghi SQLite.
- [ ] CDR tạo ảnh mới từ pixel, giữ độ trong suốt và bỏ metadata mẫu. Mỗi lần mở tạo thư mục chia sẻ riêng chứa đúng N đầu ra đủ điều kiện của nhóm tệp đã chọn. Tệp staging và tệp bị từ chối nằm ngoài thư mục đó. Giữ thư mục chia sẻ cho đến khi phiên WSB đã kết thúc. Khi WSB lỗi, giữ kết quả đã ghi và cho thử mở lại trong WSB. Số tệp trên nút **Mở N tệp** phải khớp nội dung thư mục chia sẻ.
- [ ] Cả luồng thường và luồng dịch vụ xác nhận handle thuộc đúng volume, nằm trong phạm vi chọn và gắn đúng phiên USB trước khi đọc một bản đầu vào. Bên nhận kiểm tra độc lập kích thước, cấu trúc đầu ra và mã phiên trước khi công bố. Phương án PNG tham khảo là Worker chuyển các hàng RGBA8 có quota, bên nhận kiểm độ dài và kích thước trước khi cấp phát, encoder cô lập sinh PNG theo cấu hình đã công bố. Worker không có quyền ghi vào thư mục WSB. Thử đầu ra thiếu/thừa dữ liệu, nhầm phiên, sai cấu trúc và vượt quota bằng Worker giả. [Cô lập AppContainer](https://learn.microsoft.com/en-us/windows/win32/secauthz/appcontainer-isolation) · [Chuẩn PNG](https://www.w3.org/TR/2025/REC-png-3-20250624/)
- [ ] Đối chiếu pixel/alpha trên bộ mẫu và kiểm riêng cấu trúc PNG, danh sách chunk cho phép, metadata nguồn và điểm kết thúc `IEND`. Ghi rõ phạm vi màu và ảnh động đã nghiệm thu. Mỗi lần mở có mã riêng. Thử bấm đúp, WSB đang chạy và app khởi động lại khi phiên xem còn mở. Giữ thư mục chia sẻ nếu chưa xác nhận được WSB đã đóng.
- [ ] **Qua mốc khi** USB quen chứa tệp văn bản đổi đuôi `.png` bị từ chối, PNG hợp lệ mở được trong WSB, thư mục trong WSB chỉ đọc và cả hai kết quả xuất hiện trong lịch sử.
- [ ] Chạy ca thử giao diện ba bước theo mục **Luồng giao diện đã duyệt**. Màn hình kết quả phải dùng đúng hai nhãn trạng thái và nút mở đếm đúng số đầu ra.
- [ ] Thử mở hai đầu ra đủ điều kiện cùng một tệp bị từ chối. Thử lỗi khởi chạy và lỗi trình xem một tệp. Nút vẫn đếm đúng hai đầu ra, kết quả xét duyệt từng tệp được giữ và lịch sử chỉ ghi **Đã yêu cầu mở** nếu chưa có xác nhận xem thành công.

## Task 5 — Helper, xác thực và quy tắc nâng cao

- [x] Viết test cho yêu cầu sai kiểu, người gọi không có quyền, gọi thẳng Helper, phát lại xác nhận, UAC dùng tài khoản khác, baseline đã đổi, mục tiêu thiết yếu, áp dụng dở và rollback thất bại. Quy tắc được thử trước với backend giả lập. Ngày 22/12/2026, 102/102 test Helper đạt và probe lab1 xác nhận UAC cùng/khác tài khoản, Hello, hai yếu tố, phát lại và quyền ghi tệp. [Biên bản](handoffs/helper-uac-lab1.md).
- [x] Helper nhận các thao tác cố định `Apply`, `Verify`, `Rollback` và mục tiêu PnP qua UAC. Ở cửa sổ quản trị của Helper, xác minh quyền Windows và cả hai bước **Windows Hello + mật khẩu ứng dụng** cho đúng SID quản trị đang phê duyệt. Ràng buộc xác nhận với thao tác, mục tiêu, phiên bản baseline và mã dùng một lần có hạn ngắn. Cờ thành công từ WinForms quyền thường không tham gia quyết định cấp quyền. Helper v6 đã thử trên lab1, gồm IPC thật, pop-up PIN/mật khẩu, PNY bị chặn và hoàn tác. Nâng quyền khác tài khoản bị từ chối. [Biên bản](handoffs/helper-windows-lab1.md).
- [x] Backend Windows workgroup giới hạn một USBSTOR được duyệt, journal SQLite, receipt Registry, PnP refresh chính xác và hoàn tác lặp. 265/265 test và 7/7 phép thử Registry riêng đạt; hai giao dịch PNY có trạng thái Restored.
- [x] Nghiệm thu trọn chu trình Apply, Verify, Rollback trên đúng gói Helper v6 với PNY thật và Lexar đối chứng; cả ba pop-up PIN và mật khẩu tự hiện. Hai USB phục hồi, ba giao dịch lịch sử Restored, checksum và integrity SQLite đạt. [Biên bản v6](handoffs/helper-windows-lab1.md#nghiệm-thu-chu-trình-đúng-gói-v6).
- [ ] Ghi trạng thái từng mục trước khi thay đổi, kể cả mục chưa tồn tại và trạng thái thiết bị. Lưu nhật ký và vật liệu hoàn tác ở nơi tài khoản thường không sửa được. Khi hoàn tác, đối chiếu cấu hình hiện tại và khôi phục đúng phần thuộc giao dịch. Nếu domain hoặc MDM đã thay đổi một mục, ghi xung đột và yêu cầu quản trị xử lý qua đường khôi phục riêng. Diễn tập Helper bị ngắt giữa chừng.
- [x] Bảo vệ binary, thư viện, cấu hình, dữ liệu xác thực và baseline của Helper bằng quyền quản trị. Lab1 đã chứng minh quyền ghi binary và quyền đọc/ghi Data đều bị từ chối từ LabUser. Windows Hello cùng tài khoản đạt, nhánh UAC khác tài khoản giữ trạng thái từ chối đến khi chứng minh được ràng buộc danh tính. [Windows Hello cho desktop](https://learn.microsoft.com/en-us/windows/win32/api/userconsentverifierinterop/nf-userconsentverifierinterop-iuserconsentverifierinterop-requestverificationforwindowasync)
- [ ] Chứng minh sở hữu và phục hồi khi nguồn quản trị ngoài giao dịch ghi giống hệt, commit chưa seal, GPO refresh, domain hoặc MDM. Backend workgroup hiện tại từ chối xung đột quan sát được; lần ghi Registry giống hệt có thể không quan sát được. [Giới hạn và bằng chứng](handoffs/helper-windows-lab1.md).
- [ ] Thử riêng **chỉ đọc**, **AutoRun**, **HID** và **thiết bị tổng hợp**. Với thiết bị tổng hợp, chỉ bật cấu hình giữ lưu trữ và chặn HID sau khi đã xác nhận cả hai kết quả. Nếu thiết bị thử không tách được theo chính sách, cấu hình nghiêm ngặt chọn từ chối thiết bị chưa duyệt.
- [ ] **Qua mốc khi** Helper từ chối các yêu cầu sai, giữ thiết bị thiết yếu hoạt động, áp và hoàn tác từng thay đổi đã hỗ trợ. Ghi kết quả riêng cho mỗi loại thiết bị trên máy thử.

## Task 6 — Chế độ giới hạn Explorer

**Tạm hoãn E02–E04 theo quyết định của người dùng.** E01 đã đạt trên lab1. Bản PNG thử đã nhập thành công qua dịch vụ. Bản sản phẩm còn chờ tích hợp và nghiệm thu lại. [Checklist](Helper-Explorer-Lab.md#task-6--quyền-đọc-theo-danh-tính) · [Bàn giao](handoffs/e02-lab1-session-2026-12-22.md).

- [x] Tiền kiểm cơ chế chính sách theo danh tính trên lab1: Local Group Policy riêng cho LabUser (Removable Storage Access) chặn đọc PNY FAT32 qua Explorer và CLI, dịch vụ Windows LocalService session 0 đọc cùng fixture đúng hash. Đã hoàn tác. Device Control của Defender for Endpoint cần xác minh giấy phép riêng nếu chọn triển khai theo từng thiết bị. [Biên bản lab1](handoffs/explorer-lab1.md).
- [ ] Nếu thử nghiệm đạt, tạo dịch vụ nhập có danh tính riêng. Vì hộp chọn tệp chuẩn chạy dưới tài khoản người dùng, chế độ này lấy danh sách tệp từ dịch vụ và cho người dùng chọn bằng mã tệp đã cấp theo phiên. Dịch vụ xác thực người gọi, mở tệp theo handle trên đúng volume, từ chối đường dẫn chuyển hướng ra ngoài phạm vi và kiểm tra quota. Chỉ chuyển snapshot giới hạn sang Worker quyền thường để phân tích.
- [ ] **Qua mốc khi** Explorer bị từ chối trên tài khoản thử nhưng ứng dụng nhập được qua dịch vụ, yêu cầu ngoài phiên bị từ chối, rút ổ hủy được việc đọc và cấu hình hoàn tác được. Nếu thiếu cơ chế hoặc giấy phép, ghi kết quả là chưa hỗ trợ trên cấu hình đó.

## Task 7 — Worker và các engine kiểm tra

- [ ] Mở rộng Worker PNG từ Task 4 cho các bộ xử lý tiếp theo. Cho Worker nhận snapshot hoặc vùng staging riêng. Kiểm tra ca Worker chết, treo, trả kết quả không hợp lệ hoặc tạo đầu ra dở. Ứng dụng chỉ công bố đầu ra được đọc lại thành công.
- [ ] Chuẩn hóa engine quy tắc và Defender theo `IScanEngine`. Kiểm tra từng engine làm việc với đúng snapshot. Nếu Defender cách ly bản đầu vào, ghi kết quả phát hiện hoặc không xác minh được theo dữ liệu engine báo và dừng xử lý tệp đó. Chỉ ghi `NoDetection` khi có kết quả xác nhận cho đúng mẫu. Kiểm thử lỗi, timeout, thiếu quyền và phát hiện. VirusTotal bật riêng theo cấu hình, chỉ thực hiện tra SHA-256. Kết quả tùy chọn thiếu hoặc lỗi vẫn được ghi riêng.
- [ ] VirusTotal tắt mặc định. Khi bật, thông báo rõ SHA-256 được gửi ra ngoài và thử xác nhận chế độ tắt không phát sinh truy vấn. Dùng ACL riêng cho snapshot, đầu ra, SQLite và báo cáo. Chốt thời hạn lưu trước pilot; dọn snapshot hết phiên theo chính sách và giữ thư mục đang được WSB dùng. Gói chẩn đoán người dùng chỉ cần mã phiên và lý do; log IT có quyền hạn chế và loại khóa API, đường dẫn tuyệt đối hoặc định danh đầy đủ ra khỏi gói chia sẻ phổ thông.
- [ ] **Qua mốc khi** các engine có kết quả có thể kiểm toán, lỗi engine bắt buộc chặn việc xuất đầu ra và Helper duy trì vai trò quản trị thiết bị riêng biệt.

## Task 8 — PDF, Office và báo cáo

- [ ] Kiểm tra trình xem PDF, DOCX, XLSX và PPTX bằng một mẫu vô hại cho mỗi định dạng trong phiên WSB mới khi tắt mạng. Chỉ cam kết xem được định dạng nào đã xác nhận có trình xem hoạt động trên máy demo.
- [ ] Thêm PDF dạng raster với giới hạn trang và kích thước. Thử mẫu giữ nguyên số trang, nội dung nhìn thấy và mở được khi WSB tắt mạng. Ghi giới hạn lớp văn bản có thể chọn.
- [ ] Thêm DOCX, rồi XLSX và PPTX. Tạo tài liệu mới từ tập nội dung hỗ trợ và kiểm tra cấu trúc đầu ra. Tệp hỏng, mã hóa hoặc thành phần ngoài phạm vi có trạng thái riêng. Nghiệm thu mỗi định dạng với ca tài liệu hợp lệ và ca từ chối.
- [ ] Thêm hash chain vào các bản ghi audit bằng transaction SQLite. Kiểm thử sửa hoặc xóa giữa chuỗi. Nếu triển khai phát hiện xóa đuôi, dùng điểm kiểm tra độc lập với SQLite và kiểm thử riêng. Báo cáo PDF ghi nguồn phiên, quyết định chính sách, kết quả engine, CDR và phiên bản.
- [ ] **Qua mốc khi** mỗi định dạng được hỗ trợ có bộ mẫu, trình xem đã thử và báo cáo PDF khớp dữ liệu trong SQLite.

## Task 9 — Nghiệm thu toàn hệ thống

- [ ] Chạy `dotnet build -c Release` và `dotnet test -c Release` trên checkout sạch. Chạy lại checklist thử trực tiếp theo ma trận USB được duyệt/chưa duyệt, app bật/tắt, tệp hợp lệ/bị từ chối, WSB chạy/lỗi và hoàn tác.
- [ ] Ghi phiên bản Windows, SDK, build, chính sách, phần cứng và tài khoản sử dụng. Bàn giao mã, hướng dẫn chạy/hoàn tác, bộ mẫu, báo cáo, slide và video demo. Phân biệt những tính năng đã qua ca thực tế với những mục còn phụ thuộc môi trường.
- [ ] **Tính năng tùy chọn sau nghiệm thu:** chứng chỉ hoặc khóa phần cứng có thử thách ký, tray icon, OCR và WinBio/FIDO2. Chứng chỉ chỉ được tính là xác thực thiết bị khi có thử chứng minh sở hữu khóa riêng của phần cứng. [NIST về xác thực bằng khóa mật mã](https://pages.nist.gov/800-63-4/sp800-63b.html)

## Task 10 — Quản lý tập trung qua Tailscale subnet router

**Tiến độ mô phỏng** — Tuấn Đạt đã nghiệm thu [MVP CentralLab và hàng đợi Agent Q1](handoffs/task10-central-lab.md), mỗi mốc đạt 4/4 tiêu chí cục bộ. Giai đoạn 4 còn chờ hai máy thật. Task 6 E02–E04 tạm hoãn.

Máy Windows hiện tại làm Admin Dashboard + API và Tailscale subnet router. Phạm vi pilot gồm 2–3 máy trạm chạy USB Guard Agent và một thiết bị quản trị từ xa. Thứ tự đã duyệt là PP-E2 → Helper/UAC → Explorer → Agent/Dashboard chỉ đọc → Tailscale subnet router → thay đổi chính sách có xác thực từ xa → pilot.

- [x] Hoàn tất PP-E2 trên lab3 với ứng viên `edf7a6f`. [Biên bản](handoffs/portable-preflight-lab2.md#pp-e2--thiếu-microsoft-defender).
- [ ] Nghiệm thu Helper/UAC. Xác định phạm vi Explorer đã chứng minh trên cấu hình đích.
- [ ] Agent và Dashboard chỉ đọc đăng ký được ít nhất hai máy, hiển thị online/offline, vòng đời USB và audit đúng nguồn, xử lý mất kết nối và thu hồi danh tính.
- [ ] Tailscale subnet router chuyển tiếp subnet lab đã duyệt. Kiểm truy cập từ xa, từ chối quyền trái phạm vi và hoàn tác route/firewall.
- [ ] Quản trị chính sách từ xa thông qua Helper và các thao tác đã nghiệm thu, có định danh máy/yêu cầu, xác thực người phê duyệt, verify/rollback, chống phát lại và xử lý gián đoạn.
- [ ] Pilot nhiều máy có bằng chứng độc lập về kết nối, phân quyền, cô lập, audit và khôi phục. Chỉ ghi tính năng đạt sau khi xác minh thực tế.

[Roadmap và checklist nghiệm thu từng giai đoạn](Central-Management-Roadmap.md).

**Thứ tự bàn giao** — Task 1–4 xác định các ca demo tối thiểu gồm luồng PNG và Group Policy thủ công. Task 5–8 nghiệm thu riêng Helper, xác thực hai bước, Defender và các định dạng mở rộng. Task 9 tổng hợp bằng chứng cho bản nộp. Task 10 có lộ trình riêng, ưu tiên giám sát chỉ đọc trước khi mở quyền thay đổi từ xa. Khi bàn giao sang QA, ghi tiêu chí đạt/chờ, checkout, SHA, tệp chỉnh sửa, lệnh và kết quả kiểm tra, ca Windows lab còn chờ và bước tiếp theo. QA đối chiếu đúng snapshot và gói được giao. [Quy trình bàn giao](../WORKFLOW.md#handoff-format)

## Tóm tắt để tiếp tục sau khi thu gọn chat

- Dùng tài liệu này làm nguồn triển khai và ảnh mockup đính kèm làm nguồn UI. Giao diện ba bước đã được duyệt; demo dùng PNG mẫu vô hại, Windows 11 Enterprise, SDK 8.0.428, WSB và GPO thủ công.
- Dùng bảng **Tiến độ và phạm vi bằng chứng** cùng handoff hậu demo để xác định ca đã chạy và đúng snapshot. Bản build từ ZIP đã vá `System.IO.FileAttributes.Normal` là bằng chứng chẩn đoán ban đầu.
- Chuẩn bị tài khoản lab sạch cho ca UI, môi trường PP-E1/PP-E2 và máy thử chính sách riêng cho Task 2. Dùng kết quả kiểm kê trong bàn giao A/B. Demo Task 1–4 và pilot tệp thật có tiêu chí nghiệm thu riêng.
