# Bàn giao nhánh hậu demo · 17/12/2026

Nhánh [integration/usb-safe-import-post-demo](https://github.com/tuandatng3838-debug/usb-safe-import/tree/integration/usb-safe-import-post-demo) đã được đẩy lên GitHub. Phạm vi demo đã có bản dựng, test và bằng chứng chạy thật. Nghiệm thu phát hành vẫn chờ hai ca Portable Preflight của PR #11 và các ca Windows lab bên dưới.

## Tiếp nhận công việc

1. Dùng bản demo công bố `demo-2026-12-15` khi trình diễn. Nhánh hậu demo chứa SIM-01–09, bản dựng self-contained và bằng chứng Windows CI **256/256**. Video đã có trong repo. [Bản demo](https://github.com/tuandatng3838-debug/usb-safe-import/releases/tag/demo-2026-12-15) · [Video](usb-safe-import-demo.mp4)
2. Khi có tài khoản lab sạch, chạy mục C trọn luồng qua giao diện. Sau đó thu bằng chứng PP-E1 trên Windows Pro đã tắt Sandbox rồi reboot và PP-E2 trên máy thiếu `MpCmdRun.exe`. PP-E3 đã đạt. Giữ PR #11 mở đến khi đủ tiêu chí merge. [Checklist Portable Preflight](../Checklist-Portable-Preflight.md) · [PR #11](https://github.com/tuandatng3838-debug/usb-safe-import/pull/11)
3. Dùng Windows guest hoặc máy lab cho USB/PnP. UAC/Hello, Device Control và áp dụng rồi hoàn tác policy cần tài khoản, cấu hình và thiết bị thử tương ứng trong ma trận. [Ma trận nghiệm thu](../LAB-MATRIX.md)

## Luồng nhập và mở PNG từ gói CI

- Ngày 17/12, trên Windows 11 Enterprise build 26100, bộ kiểm tra gọi luồng nhập USB mô phỏng của chính App và Worker trích từ ZIP CI có SHA-256 bên dưới. SQLite và thư mục đầu ra được tạo riêng. Phiên **4d79b7dcf4894db48ec0b87c30ec2ddf** ghi nhận Defender thật trả `NoDetection` cho `gold-circle.png`. Worker dựng lại ảnh với SHA-256 `736675F5F17D0D072E2CE86B704EB8A0ACDA1F87821119E22E6B4A7C15E134C1`. `text-fake.png` bị từ chối do sai chữ ký PNG và không có đầu ra. [Log kiểm tra](<D:/ai_located/UsbGuard CI 49851915879/Live intake verification/Evidence/live-intake.log>)
- Khởi chạy Windows Sandbox bằng profile do ứng dụng sinh ra. Phép kiểm trong guest tìm thấy cửa sổ trình xem và tab `gold-circle.png`, xác nhận thư mục chia sẻ chỉ có một ảnh đúng SHA-256 và từ chối thao tác ghi. Đây là phép thử trực tiếp profile qua Windows Sandbox CLI. [Log guest](<D:/ai_located/UsbGuard CI 49851915879/Live intake verification/Evidence/sandbox-viewer.log>)
- Báo cáo PDF một trang khớp SQLite và nhật ký về mã phiên, quyết định, lý do, SHA-256 và năm sự kiện audit. Đã kiểm tra bố cục trang bằng ảnh render. Tại thời điểm xuất PDF, hồ sơ mở ảnh đã được chuẩn bị và đang chờ xác nhận. Phép thử guest qua CLI diễn ra sau đó. [PDF nghiệm thu](<D:/ai_located/UsbGuard CI 49851915879/Live intake verification/Evidence/USB-Safe-Import-4d79b7dcf4894db48ec0b87c30ec2ddf.pdf>) · [Log đối chiếu](<D:/ai_located/UsbGuard CI 49851915879/Live intake verification/Evidence/report-comparison.log>)

## Kiểm tra lại snapshot bàn giao

- GitHub Actions đã chạy trên commit `0d1f47e9da6b678a0b45cc2caf2d79a7ff9464bc`. Windows Server 2022 build Release **0 cảnh báo, 0 lỗi**, đạt **256/256 test** và tạo đủ gói có và không kèm runtime. Mã App, Worker và test trùng bản `ee40fec` đã thử trên lab. [Lượt CI](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49944652822) · [Gói self-contained từ lượt này](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49944652822/artifacts/17065444047)
- Smoke VM-04 chạy trong Windows Sandbox tắt mạng và clipboard. Bộ smoke tự chứa được build từ `0d1f47e` và dùng Worker trích từ ZIP CI `49851915879`. Đối chiếu SHA-256 cho 246 tệp Worker gồm manifest. Guest nhận mã **40** sau khi xác minh sáu mẫu ghim, từ chối mẫu sửa, hai lượt đối chứng loopback và `File=DENIED`. Probe cô lập báo `Loopback=TIMEOUT` và listener không nhận kết nối trong thời hạn theo dõi. Kết quả áp dụng cho Windows Sandbox đã thử. [Log guest](<D:/ai_located/UsbGuard CI 49851915879/Guest Worker smoke/guest-final-probe.log>) · [Log đối chứng host](<D:/ai_located/UsbGuard CI 49851915879/Guest Worker smoke/host-control.log>)

## Kiểm tra clipboard và host QEMU

- Trên profile PNG do ứng dụng sinh ra với `ClipboardRedirection=Disable`, host có định dạng Unicode trong clipboard trước và sau phép thử. Trong guest đã kết nối và hiện cửa sổ xem PNG, định dạng này vắng trong sáu giây quan sát. Số thứ tự clipboard trên host giữ nguyên. Phép kiểm chỉ đọc cờ hiện diện của định dạng. Ca còn chờ là thử chuỗi đánh dấu hai chiều trên clipboard dành riêng cho lab. [Log clipboard](<D:/ai_located/UsbGuard CI 49851915879/Live intake verification/Evidence/clipboard-host-to-guest.log>)
- QEMU portable 11.1.0 trên host khởi tạo máy `q35` bằng WHPX. QMP trả trạng thái `prelaunch` và lệnh tắt kết thúc sạch. Bản portable trả `invalid option` với `-tpmdev` và QMP thiếu `query-tpm-types`. Để dựng mới Windows 11 theo yêu cầu hệ thống, cần môi trường ảo hóa có TPM 2.0 ảo hoặc guest lab đã được chuẩn bị. Máy phát triển chưa có guest Windows boot được để kiểm PnP. [Log WHPX](<D:/ai_located/UsbGuard QEMU SIM-02/windows-whpx-qmp.log>) · [Yêu cầu Windows 11](https://learn.microsoft.com/windows/whats-new/windows-11-requirements)

## Gói từ GitHub Actions

- Windows Server 2022 tại commit `ee40fec2594dafec5cd2796d3fcd0de71c36d05f` build Release **0 cảnh báo, 0 lỗi** và đạt **256/256 test**. Lượt trước trên `bcc1d6a` vượt hạn 15 giây ở ca PowerShell của trình xem PPTX. Commit `ee40fec` dành tối đa 60 giây cho tiến trình test này. [Lượt CI đạt](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49851915879) · [Lượt CI trước](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49851429550)
- [Artifact self-contained win-x64](https://github.com/tuandatng3838-debug/usb-safe-import/actions/runs/49851915879/artifacts/17025427219). SHA-256 của ZIP bên trong artifact là `4F0410D71B2C35EE1B8D5173ABCF373D7B43A233D921B203ACC3B0588FFC1E50`. App và Worker kèm Desktop Runtime 8.0.34. Đủ 245 mục trong manifest Worker. [Log kiểm gói](<D:/ai_located/UsbGuard CI 49851915879/package-verification.log>)
- Từ ZIP CI, guest Windows Sandbox chưa có .NET chia sẻ đã mở app bằng CoreCLR đi kèm và hiển thị đủ bảy mẫu trong USB mô phỏng. Worker trích từ cùng ZIP qua smoke với sáu mẫu ghim, từ chối tệp sửa và đọc sentinel, hai lượt đối chứng loopback kết nối thành công, còn kết nối từ Worker cô lập không xuất hiện trong thời hạn kiểm tra. [Log app](<D:/ai_located/UsbGuard CI 49851915879/packaged-app-guest.log>) · [Log Worker](<D:/ai_located/UsbGuard CI 49851915879/packaged-worker-smoke.log>)

- **Defender trả lỗi trong guest.** Trên đúng ZIP CI, đã đối chiếu 735 tệp trong thư mục chia sẻ với bản ZIP. App phát hiện `MpCmdRun.exe` có sẵn; PNG hợp lệ có trạng thái **Không thể mở** với lý do **Defender trả về lỗi quét**. PNG giả bị từ chối vì sai chữ ký. Windows Sandbox lồng không khả dụng, nút mở bị khóa, thư mục xuất không có tệp và xác minh chuỗi audit qua UI đạt. Đã xuất báo cáo PDF cho phiên bị từ chối qua hộp thoại lưu của app trong lượt guest tiếp theo. App báo đã lưu. Phép kiểm độc lập tìm thấy tệp đúng mã phiên trong thư mục tạm của guest và xác nhận đầu tệp %PDF- cùng dấu kết thúc %%EOF. PP-E1 trên Pro và PP-E2 máy thiếu Defender vẫn chờ. [Log fail-closed](<D:/ai_located/UsbGuard CI 49851915879/packaged-app-defender-fail-closed.log>) · [Log lưu PDF](<D:/ai_located/UsbGuard CI 49851915879/PDF export evidence/export.log>) · [Đối chiếu tệp](<D:/ai_located/UsbGuard CI 49851915879/qa-package-file-comparison.log>)

- **Chuẩn bị lab PP-E1 và PP-E2.** Dùng [script thu môi trường](../../tools/Get-PortableLabEvidence.ps1) theo [checklist](../Checklist-Portable-Preflight.md#thu-môi-trường-cho-pp-e1-và-pp-e2). Đã thử từ PowerShell 5.1 và 7 dưới token không nâng quyền trên host. Host Enterprise 26100 báo Sandbox bật và có trình quét. Guest Enterprise 26100 báo Sandbox tắt và vẫn có `MpCmdRun.exe` tại Program Files. Đã xác nhận script từ chối SHA-256 sai. [Log guest](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/portable-lab-evidence-guest.log>)

## Bản dựng cục bộ trước lượt CI

Commit mã `1e066ce8a6f8df5919a7f6310e9f9375d875a32a` đã bật hai mẫu ghim XLSX/PPTX trong USB mô phỏng. Build và test Release với `-warnaserror` trên Windows 11 Enterprise build 26100 đạt **0 cảnh báo, 0 lỗi và 256/256 test**. Test chọn đủ bảy mẫu xác nhận chỉ sáu đầu ra hợp lệ được chia sẻ.

- [ZIP self-contained win-x64](<D:/ai_located/UsbGuard Post Demo 1e066ce/UsbGuard-win-x64-self-contained.zip>) có SHA-256 `0020041A369FF9224FA25B92619FE81B560FB06889D9E4BBAB7AA060BD2BB78D`. App và Worker kèm .NET Desktop Runtime 8.0.34. Đã đối chiếu 245 mục trong manifest Worker với ZIP. [Log đóng gói](<D:/ai_located/UsbGuard Post Demo 1e066ce/package-verification.log>)
- **Khởi chạy từ ZIP.** Trong Windows Sandbox chưa có .NET chia sẻ, cửa sổ USB Safe Import mở bằng CoreCLR trong gói. Chọn USB mô phỏng qua nút **Chỉ dùng lần này** và xác nhận cả bảy mẫu xuất hiện. [Log kiểm tra gói](<D:/ai_located/UsbGuard Post Demo 1e066ce/packaged-app-guest.log>)
- **Office trong guest.** Windows Sandbox CLI 0.8.114.0 xác nhận sự kiện hiển thị và nội dung của ba tab chỉ đọc DOCX, XLSX A1:B2 và PPTX hai hộp văn bản. Phép thử ghi vào thư mục chia sẻ bị từ chối. Probe cho chương trình đối chứng chưa có trả `0x80070002`, probe khởi tạo và hai probe chỉ tạo sau khi đạt đều thoát mã 0. Profile giữ mạng và clipboard tắt, share chỉ đọc. [Log Office CLI](<D:/ai_located/UsbGuard Post Demo 5c1367a/Office CLI Evidence/guest-probes.log>)
- **Mạng của Windows Sandbox.** Profile Office do ứng dụng sinh ra có SHA-256 `32C3D0E40F7E98DC208FB62FFBB6EC3F8B252DCF91DF2C207F151B673DC2D7BF`. Kiểm trong guest thật ghi nhận không có giao diện mạng hoạt động ngoài loopback, không có tuyến mặc định IPv4/IPv6 và không kết nối được đến điểm TCP thử trên switch ảo. Kết nối đối chứng từ host thành công. Chưa chạy phép thử clipboard hai chiều. [Log kiểm tra mạng](<D:/ai_located/UsbGuard Post Demo 1e066ce/sandbox-offline-network.log>) · [Windows Sandbox CLI](https://learn.microsoft.com/en-us/windows/security/application-security/application-isolation/windows-sandbox/windows-sandbox-cli)
- **AppContainer từ ZIP.** Sáu mẫu ghim qua kiểm tra và mẫu sửa bị từ chối. Worker cô lập báo `File=DENIED`. Hai đối chứng loopback thành công và không có kết nối cô lập trong cửa sổ theo dõi. [Log Worker](<D:/ai_located/UsbGuard Post Demo 1e066ce/packaged-worker-smoke.log>)
- **Bản demo đang phát hành.** Kiểm tra riêng cả 735 tệp giải nén đúng ZIP của `9339bff`. Cửa sổ app mở trong guest Enterprise build 26100 chưa có .NET chia sẻ và nạp CoreCLR trong gói. Guest có `MpCmdRun.exe` tại Program Files, nên PP-E2 vẫn chờ máy phù hợp. [Log bản phát hành](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/PP-exact-ZIP-guest-cli.log>)

## Ứng viên 5c1367a trước nghiệm thu guest

Mã ứng viên `5c1367ac68549204461397de113569d35a935066`. Nhánh `integration/usb-safe-import-post-demo` đã tích hợp các mốc mô phỏng và trình xem Office trong Sandbox. Build/test Release với `-warnaserror` trên Windows 11 Enterprise build 26100 đạt **0 cảnh báo, 0 lỗi và 255/255 test**. Chưa có CI cho ứng viên này.

- [ZIP self-contained win-x64](<D:/ai_located/UsbGuard Post Demo 5c1367a/UsbGuard-win-x64-self-contained.zip>) có SHA-256 `4D85DDC26FB85BB765A54018F4D2A331952DD1C43BB75FF2358FF67E0AABF55C`. App và Worker đều kèm .NET Desktop Runtime 8.0.34. Đã đối chiếu 245 mục trong manifest Worker với ZIP. [Log đóng gói](<D:/ai_located/UsbGuard Post Demo 5c1367a/package-verification.log>)
- Smoke từ Worker trích trực tiếp từ ZIP đạt sáu mẫu ghim, từ chối mẫu đã sửa, cả hai đối chứng đọc/kết nối đạt, Worker cô lập `File=DENIED` và không có kết nối loopback trong cửa sổ quan sát. [Log Worker trong ZIP](<D:/ai_located/UsbGuard Post Demo 5c1367a/packaged-worker-smoke.log>)
- `9977c50` kiểm SID của client thật trên Windows sau khi đọc pipe, xác nhận đã kết thúc impersonation trước khi hỏi consent giả. SID không khớp và client ẩn danh đều thực hiện 0 lần xác nhận và 0 lần ghi giả. Test dùng một tài khoản Windows ở hai đầu. UAC, Hello và hai tài khoản riêng vẫn chờ lab.
- `5c1367a` bổ sung preview đọc riêng A1:B2 trong XLSX mẫu và hai hộp văn bản trong PPTX mẫu. PowerShell 5.1 đã chạy phần đọc từ lệnh Sandbox tạo ra và xác nhận từ chối nội dung sửa. Phiên guest thử chưa cho tín hiệu xác nhận nội dung và công cụ điều khiển cửa sổ báo thiếu native pipe. Ở commit này, hai định dạng còn chờ nghiệm thu guest trước khi đưa vào màn hình chọn tệp. [Profile QA chỉ đọc](<D:/ai_located/UsbGuard Post Demo 5c1367a/Office Sandbox QA/view.wsb>)

## Snapshot tích hợp đầu tiên

Nhánh `integration/usb-safe-import-post-demo` bắt đầu từ bản công bố `9339bff`. Snapshot ở giai đoạn này là `ffb358d`. Bản demo và [PR #11](https://github.com/tuandatng3838-debug/usb-safe-import/pull/11) vẫn ở `9339bff`. Snapshot và kết quả hiện tại nằm ở đầu tài liệu.

| Hạng mục | Commit trên nhánh này | Bằng chứng |
| --- | --- | --- |
| SIM-02 (#5) | `ce6a35a` | Phát hiện phiên USB mất hiệu lực trong lúc đọc, kể cả khi ký tự ổ được dùng lại. [Handoff](sim-02.md) |
| SIM-09 (#9) | `c7f1c7f` | Test ranh giới phản hồi Worker gồm quota, độ dài, exit code, hủy khi đang đọc hoặc chờ kết thúc, và từ chối công bố phản hồi vượt hạn. |
| SIM-03 (#3) | `c68dcd3` | Dry-run có xác nhận riêng và 0 lần ghi vào backend hoặc journal. Kiểm lỗi từng bước và xác minh không khớp. |
| SIM-04 (#2) | `ffb358d` | Kiểm cả hai yếu tố xác nhận, SID, token quản trị, UAC khác tài khoản, thay baseline và phát lại trong mô hình. |

Trên Windows 11 Enterprise build 26100 và SDK 8.0.428, build Release đạt **0 cảnh báo, 0 lỗi** và toàn bộ **188/188** test qua. Dùng `MSBuildEnableWorkloadResolver=false` trong tiến trình chạy vì máy phát triển thiếu manifest Emscripten .NET 6. Chưa có run GitHub Actions cho snapshot này.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet build UsbGuard/UsbGuard.csproj -c Release
dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release
dotnet run --project tools/AppContainerSmoke/AppContainerSmoke.csproj -c Release
```

Smoke AppContainer cùng snapshot thoát với mã 0. Sáu mẫu ghim qua kiểm tra, mẫu chỉnh sửa và mẫu văn bản bị từ chối. Hai lượt đối chứng đọc được sentinel và kết nối loopback. Worker cô lập báo `File=DENIED`, probe loopback hết thời gian và listener không quan sát kết nối trong cửa sổ thử. Smoke thực hiện trên host Windows phát triển. Cần lặp trên VM mục tiêu theo ma trận.

## Ảnh USB QEMU

- [Ảnh raw FAT32](<D:/ai_located/UsbGuard QEMU SIM-02/usb-fixtures-fat32.img>), label `USB_SIM02`, SHA-256 `6593ED5ABF84187433E30EDB951557F0EB407AACD658DC9253E8148876F85288`. Dùng GNU mtools 4.0.50 để tạo phân vùng FAT32. Giải nén bằng 7-Zip và đối chiếu SHA-256 ba tệp với pin trong `DemoFixtureManifest`. [Log kiểm tra](<D:/ai_located/UsbGuard QEMU SIM-02/verify-fat32.log>)
- QEMU 11.1.0 nhận ảnh làm raw block node chỉ đọc. Smoke QMP qua stdio gắn thiết bị, nhận `DEVICE_DELETED` đúng ID, rồi gắn lại cùng ID. Phiên QEMU này chỉ kiểm thiết bị ảo. Windows guest và UsbGuard chưa chạy trong phiên đó. [Log QMP](<D:/ai_located/UsbGuard QEMU SIM-02/qmp-smoke.log>)
- Khi có guest Windows 11 boot được, dùng cùng ảnh ở chế độ chỉ đọc và ghi `BusType USB`, ký tự ổ, PnP và phiên app. Giữ kết quả sau khi rút và thử lại với USB vật lý theo ma trận.

## Tích hợp mô phỏng Helper và dịch vụ nhập

Snapshot mã tiếp theo `b54c6b27a85b586f559bd8107252608fd8eb80ec` đạt **248/248** test Release và build **0 cảnh báo, 0 lỗi** trên cùng host, SDK và biến môi trường ở trên. Chưa có GitHub Actions run cho SHA này.

| Hạng mục | Commit | Phạm vi đã xác minh |
| --- | --- | --- |
| SIM-05 (#6) | `7dc2802` | Named Pipe trong test host chỉ chuyển thao tác cố định, scope và nonce. Kiểm quota, request lỗi, ngắt kết nối, replay và quyền do client tự khai báo. Principal và xác nhận do fixture cấp. Bằng chứng này chưa bao gồm kết nối khác mức nâng quyền. |
| SIM-06/07 (#7, #8) | `3ca48e6` | Journal SQLite ghi bền vững, mở lại, phát hiện bản ghi lỗi và một writer sở hữu. Backend giả kiểm ngắt giữa giao dịch, rollback lặp, giá trị vốn vắng, xung đột ngoài và lỗi khôi phục. |
| SIM-08 (#10) | `b54c6b2` | Mô phỏng Explorer bị từ chối và dịch vụ đọc đúng mẫu theo danh tính, rồi khôi phục quyền. Phiên gắn, chủ phiên, mã tệp, quota và SHA-256 được kiểm. Rút ổ trong lúc đọc không tạo đầu ra. |

## Kiểm tra mục C trên ZIP phát hành 9339bff

- Ngày 17/12, xác nhận ZIP phát hành có SHA-256 `16D2A93DA00A9E4D684861C8A4B60C0CC1D8D4F5D10BD571163A5EF6A050435E` và assembly mang commit `9339bff7dacf639677bba573b77748be40343fd0`. Trên Windows 11 Enterprise 26100, bộ kiểm tra gọi bộ nhập USB mô phỏng của bản phát hành theo quyết định **Chỉ dùng lần này**, với SQLite và dữ liệu thử riêng. Phiên `21687fee6206456eba41658f607ea7cf` ghi Defender `NoDetection` cho `gold-circle.png`, Worker dựng lại đúng SHA-256. `text-fake.png` bị từ chối vì chữ ký PNG. [Log nhập](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/Isolated release intake/Evidence/release-intake.log>)
- Profile của bản phát hành chạy qua Windows Sandbox CLI. Guest hiển thị tab `gold-circle.png`, có đúng một tệp khớp SHA-256 và từ chối ghi. Probe của bản phát hành nhận diện Sandbox đang chạy và giữ phiên xem. Sau khi Sandbox đóng và qua thời gian chờ, xác nhận đóng xóa share và cho phép chuẩn bị phiên xem mới. [Log Sandbox](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/Isolated release intake/Evidence/release-sandbox.log>)
- PDF một trang khớp SQLite về mã phiên, mã phiên gắn, quyền **Chỉ dùng lần này**, hai quyết định tệp, lý do, SHA-256 và trạng thái **Đã xác nhận đóng**. Xác minh chuỗi audit đạt, báo cáo ghi bảy sự kiện. Đã kiểm tra trang render. SHA-256 PDF `CFBE2D56CCC87080DFA0B228E4D90E91FE53FA9558C04F0908671E332863E9F0`. [PDF](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/Isolated release intake/Evidence/USB-Safe-Import-21687fee6206456eba41658f607ea7cf.pdf>) · [Log đối chiếu](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/Isolated release intake/Evidence/report-comparison.log>)
- Mục C còn bước chạy liền mạch qua giao diện của đúng ZIP trên tài khoản lab sạch, gồm kiểm tra sáu điều kiện, nút mở sau khi đóng và hộp thoại lưu PDF. Phép thử trên dùng bộ kiểm tra gọi mã bản phát hành và CLI để giữ dữ liệu tài khoản phát triển nguyên vẹn.

## Worker của ZIP phát hành 9339bff

Mục D đã có bằng chứng smoke AppContainer trên đúng ZIP demo. Bộ smoke được build từ `9339bff7dacf639677bba573b77748be40343fd0`. Đối chiếu SHA-256 của 246 tệp Worker với ZIP phát hành. Trên host Windows và guest Windows Sandbox build 26100 x64 chưa có `dotnet.exe` hệ thống, sáu mẫu ghim đạt, mẫu sửa và PNG giả bị từ chối, cả hai lượt đối chứng loopback thành công. Worker cô lập báo `File=DENIED` và `Loopback=TIMEOUT`. Listener không nhận kết nối trong cửa sổ quan sát. Hai ca mở PDF và DOCX qua giao diện trên đúng ZIP vẫn nằm trong checklist D. [Log nguồn](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/Exact release Worker smoke/source.log>) · [Log host](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/Exact release Worker smoke/host-smoke.log>) · [Log guest](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/Exact release Worker smoke/guest-smoke.log>)

## Kiểm lại Portable Preflight từ bản phát hành

Ngày 16/12/2026, PP-E3 đạt trên Windows 11 Enterprise build 26100. SHA-256 ZIP khớp `16D2A93DA00A9E4D684861C8A4B60C0CC1D8D4F5D10BD571163A5EF6A050435E`. Gỡ `Worker/UsbGuard.Worker.deps.json` trong bản giải nén thử. App khởi chạy, hiện hướng dẫn giải nén lại và bước chọn USB vẫn dùng được. Đối chiếu lại ZIP gốc sau phép thử. [Log PP-E3](<D:/ai_located/UsbGuard PR11 Final Preflight 9339bff/PP-E3.log>)

## Tài liệu demo

- [Video demo 27 giây](usb-safe-import-demo.mp4) ghi từ hai phiên guest thật. Đoạn đầu dùng ứng dụng từ ZIP `1e066ce` để chọn USB mô phỏng và tệp mẫu. Đoạn sau ghi trình xem DOCX, XLSX và PPTX trong một phiên Windows Sandbox riêng. Video có phụ đề tiếng Việt và SHA-256 `9EC3857BE226EDAD6EF73DDAA0747F1D6BFFBA69C9B2D96FE6868D85AE90A115`.
- [Báo cáo PDF mẫu](<D:/ai_located/UsbGuard Portable Preflight 762bc19/USB-Safe-Import-01abff91ada742fbaae85976ca90783b.pdf>) thuộc lượt USB mô phỏng trên bản `762bc19`. Kết quả PNG hợp lệ và tệp giả đã được đối chiếu với SQLite. [Log đối chiếu](<D:/ai_located/UsbGuard Portable Preflight 762bc19/report-comparison.log>)
- Chủ dự án sẽ tự làm slide và thuyết trình sau.

## Việc cần hoàn tất tại lab

- **PR #11** cần chạy PP-E1 trên Windows Pro x64 đã tắt Sandbox rồi reboot và PP-E2 trên một máy thiếu executable Defender ở cả hai vị trí app dò. Dùng đúng ZIP phát hành và lưu log theo [checklist](../Checklist-Portable-Preflight.md). PP-E3 đã đạt. Giữ PR mở đến khi đủ hai kết quả.
- **USB Windows** cần guest Windows 11 boot được trong QEMU để kiểm tra gắn/rút qua QMP, PnP, ký tự ổ và ứng dụng nhận đúng phiên. Dùng hai USB vật lý trên máy lab cho các ca policy. QEMU đã đủ cho ảnh USB ảo. VirtualBox là một lựa chọn khi cần đưa USB vật lý của host vào guest. Windows Sandbox dùng để kiểm trình xem và thư mục chia sẻ.
- **Windows policy và Helper** cần lab độc lập với chủ sở hữu policy, hai USB vật lý và khôi phục đã diễn tập. Thử lúc app đóng, sau refresh, cắm lại, reboot và rollback. Chỉ bật ghi khi backend chứng minh được quyền sở hữu giao dịch và phát hiện thay đổi bên ngoài. API ghi Registry không cung cấp phép so sánh nguyên tử theo revision và receipt mà mô hình Helper yêu cầu. [RegSetValueExW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regsetvalueexw) · [RegQueryInfoKeyW](https://learn.microsoft.com/en-us/windows/win32/api/winreg/nf-winreg-regqueryinfokeyw)
- **Xác thực UAC** cần chứng minh SID từ kết nối Windows đã xác thực, token nâng quyền và hai yếu tố trong đúng ngữ cảnh Helper. API Windows Hello desktop trả trạng thái xác nhận, chưa có bằng chứng SID cho nhánh UAC khác tài khoản. [Windows Hello desktop](https://learn.microsoft.com/en-us/windows/win32/api/userconsentverifierinterop/nf-userconsentverifierinterop-iuserconsentverifierinterop-requestverificationforwindowasync)
- **Explorer** cần thử đúng cùng USB, phiên, tệp và chính sách cho tài khoản thường và danh tính dịch vụ trong cấu hình Device Control có giấy phép, trước khi triển khai dịch vụ Windows. [Defender Device Control](https://learn.microsoft.com/en-us/defender-endpoint/device-control-overview)
- **Nghiệm thu ứng dụng** còn gồm clipboard hai chiều trên profile do app tạo, các ca UX và pilot tệp thật theo kế hoạch đã duyệt. Pilot cần chốt runtime còn được hỗ trợ và thời hạn lưu. [Vòng đời .NET](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)
