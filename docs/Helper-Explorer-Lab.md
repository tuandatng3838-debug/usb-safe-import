# Phiếu nghiệm thu Helper và chế độ hạn chế Explorer

Theo dõi tiến độ các ca dưới đây và đối chiếu [biên bản Helper/UAC trên lab1](handoffs/helper-uac-lab1.md) và [backend Windows và tích hợp Helper](handoffs/helper-windows-lab1.md). Dùng mã phiên, mẫu bằng chứng và đường phục hồi trong [hướng dẫn lab](Endpoint-Lab.md). Ghi phiên bản Helper, phiên bản chính sách, loại tài khoản và người quan sát. Dùng tài khoản lab, che định danh cá nhân trong bản chia sẻ.

## Task 5 · Xác nhận ngay trong Helper

Đầu tiên chạy với backend giả lập. Ghi số lần backend thực hiện thay đổi trước và sau từng ca. Chỉ chuyển ca cho phép ghi sang máy lab sau khi các ca từ chối đều có số lần thay đổi bằng 0.

| Ca | Thao tác thử | Điều kiện đạt |
|---|---|---|
| H01 | Quản trị viên nâng quyền cùng tài khoản, xác nhận Windows Hello và mật khẩu ứng dụng cho một thay đổi cụ thể | Ghi đúng SID quản trị trong log hạn chế, mục tiêu, baseline và kết quả xác minh thực tế. Một giao dịch thành công đúng một lần. |
| H02 | Tài khoản thường nhập thông tin của quản trị viên khác ở UAC | Helper giữ thao tác chờ hoặc từ chối cho tới khi cả hai bước được ràng buộc với đúng danh tính phê duyệt. Một kết quả Hello Verified đơn lẻ chưa đủ bằng chứng về SID. |
| H03 | Hủy UAC hoặc Hello, thử Hello chưa cấu hình, nhập sai mật khẩu ứng dụng | Từng trường hợp đều kết thúc trước bước ghi. Có lý do và mã tra cứu. |
| H04 | Với backend giả lập, gửi yêu cầu sai kiểu, gọi trực tiếp khi thiếu xác nhận, dùng lại yêu cầu đã hoàn tất, đổi mục tiêu hoặc baseline sau xác nhận | Từ chối từng ca, giữ nguyên cấu hình và thiết bị thiết yếu. Tài khoản thường không sửa được binary, cấu hình, baseline hoặc nhật ký phục hồi. |
| H05 | Ngắt giao dịch giả lập sau lần ghi đầu tiên rồi khởi động lại | Nhật ký bền vững cho biết phần nào đã đổi. Hoàn tác đúng trạng thái trước giao dịch, gồm cả giá trị vốn chưa tồn tại. Lần thử hoàn tác thứ hai giữ trạng thái nhất quán. |
| H06 | Mô phỏng thay đổi từ quản trị tập trung giữa lúc áp và hoàn tác, sau đó mô phỏng lỗi hoàn tác | Giữ giá trị bên ngoài giao dịch, ghi mục xung đột hoặc chưa khôi phục. Hạ tầng đối chiếu từng mục rồi thực hiện quy trình phục hồi độc lập trên máy lab. |

### Checklist ngày 22/12/2026 — lab1

- [x] H01 — UAC cùng tài khoản, SID thực, Hello `Verified`, mật khẩu ứng dụng đúng, nonce và baseline gắn với thao tác mô phỏng. SQLite có đúng một giao dịch, phát lại bị từ chối.
- [x] H02 — UAC từ phiên LabUser sang token LabUser. Hai SID khác nhau, probe trả `CrossAccountElevationDisabled` trước xác nhận.
- [x] H03 — Hủy UAC, hủy Hello, mật khẩu ứng dụng sai sau Hello thành công; 0 lần ghi mô phỏng. Trước khi thiết lập PIN, API báo `DeviceNotPresent`.
- [x] H04 — Bộ kiểm thử yêu cầu sai, phát lại, đổi mục tiêu/baseline, thiết bị thiết yếu đạt. Tài khoản LabUser bị từ chối mở ghi toàn bộ binary, cấu hình, verifier và journal của probe.
- [x] H05 — Mô phỏng gián đoạn sau lần ghi đầu, mở lại SQLite, rollback khôi phục giá trị ban đầu (kể cả vắng mặt) và lặp lại không ghi thừa.
- [x] H06 — Mô phỏng xung đột bên ngoài và lỗi rollback; giữ giá trị bên ngoài, phân loại trạng thái và lặp hoàn tác phần còn thuộc giao dịch.
- [x] H01 — Helper sản phẩm nâng quyền qua app, kiểm SID thật, hai yếu tố và giao dịch Apply/Verify/Rollback. PNY bị chặn thật, Lexar vẫn đọc đúng hash.
- [x] H02 — App quyền thường LabUser gửi yêu cầu qua IPC thật; Helper v6 chạy dưới Admin LabUser ghi hai SID khác nhau và từ chối trước xác nhận.
- [x] H03 — Sai mật khẩu ứng dụng và hủy Hello trong Helper sản phẩm bị từ chối, policy không đổi. Hủy UAC và Hello chưa cấu hình đã có bằng chứng probe.
- [x] H04 — 265/265 kiểm thử, gồm IPC giới hạn frame và target USBSTOR chính xác. LabUser bị từ chối đọc/ghi baseline, verifier, journal, audit, và ghi binary.
- [x] H05 — Backend Windows vùng Registry riêng đã phục hồi sau lỗi journal và khi mở lại; giao dịch USB thật được hoàn tác từ journal qua lần mở lại Helper. Hoàn tác lặp giữ nguyên receipt và refresh devnode để mở lại PNY.
- [x] H06 — Backend Registry thật trong vùng thử riêng từ chối xung đột quan sát được, giữ giá trị bên ngoài, ghi journal RollbackConflict và phục hồi từng mục thử độc lập.
- [x] Pop-up — Helper v6 đưa PIN Windows Security lên foreground, hộp mật khẩu Helper tự hiện và focus. Hai lần hoàn tác được người dùng xác nhận, audit ghi `raised`.
- [x] Nghiệm thu đúng gói Helper v6 qua app thật — Apply → Verify → Rollback cùng giao dịch `[lab-guid]`. PNY bị chặn sau cắm lại (PnP Error 1, không thấy fixture PNY trong các volume removable), Lexar đọc đúng hash. Hoàn tác khôi phục ba giá trị policy về absent, hai USB Error 0 và đọc đúng hash. Cả ba thao tác có Hello Verified, mật khẩu đúng, pop-up tự hiện; journal Restored và checksum khớp. [Bằng chứng bổ sung](handoffs/helper-windows-lab1.md#nghiệm-thu-chu-trình-đúng-gói-v6).
- [ ] H03/H04 — Thử đầy đủ Hello chưa cấu hình và các ca gọi trực tiếp executable sản phẩm trong môi trường triển khai khác.
- [ ] H05/H06 — Nghiệm thu ngắt tiến trình thật giữa commit và seal, xử lý phục hồi độc lập chính sách thực trong trường hợp receipt không xác định; chứng minh sở hữu khi ghi giống hệt từ bên ngoài. Backend hiện chỉ hỗ trợ máy workgroup không MDM/Entra/domain; các lần ghi giống hệt có thể không quan sát được.
- [ ] Nghiệm thu persistence qua reboot/GPO refresh của backend effective Registry và các chính sách chỉ đọc, AutoRun, HID, thiết bị tổng hợp trước khi mở rộng phạm vi.

265/265 kiểm thử tự động và 7/7 phép thử native Registry trong vùng riêng của lab1 đạt. Hai giao dịch thật có journal hợp lệ, cùng trạng thái Restored. [Biên bản, phạm vi triển khai và các mục chờ](handoffs/helper-windows-lab1.md).

## Task 6 · Quyền đọc theo danh tính

Hạ tầng ghi edition/build, giấy phép và chính sách hỗ trợ phân biệt người dùng với tài khoản dịch vụ. Chuẩn bị một USB lưu trữ, một tệp vô hại có SHA-256 đã biết và hai danh tính lab. Thực hiện E01 và E02 trong cùng lần gắn USB và cùng phiên bản chính sách.

| Ca | Thao tác thử | Điều kiện đạt |
|---|---|---|
| E01 | Tài khoản thường mở hoặc sao chép tệp qua Explorer | Windows từ chối đọc. Bằng chứng liên kết kết quả với đúng tài khoản, volume, tệp và chính sách có hiệu lực. |
| E02 | Người dùng chọn chính tệp đó qua danh sách do dịch vụ nhập cung cấp | Dịch vụ xác minh người gọi, đọc dưới danh tính riêng và tạo snapshot có SHA-256 khớp mẫu. Worker chỉ nhận snapshot giới hạn. |
| E03 | Thử mã tệp của phiên đã đóng, mã của người dùng khác, rút USB trong lúc đọc và yêu cầu vượt quota bằng bộ mẫu kiểm soát | Từng ca kết thúc có lý do, không công bố đầu ra dở, không tái sử dụng phiên cũ sau khi cắm lại. |
| E04 | Hoàn tác chính sách thử và lặp lại phép đọc chuẩn | Hạ tầng xác minh trạng thái ban đầu được phục hồi. QA lưu bằng chứng trước/sau và đối chiếu với E01, E02. |

QA ghi “chưa hỗ trợ trên cấu hình đã thử” nếu thiếu cơ chế hoặc giấy phép. Khi thiếu kết quả trực tiếp, ghi “chờ thử”. Quyết định cho phép Helper và quyết định mở chế độ hạn chế Explorer được ký riêng.

### Tiến độ lab1 · Tạm hoãn E02–E04 theo quyết định của người dùng

- [x] E01 — GPO riêng cho LabUser qua LGPO chính thức, `gpupdate /target:user /force` thành công, đọc CLI và Explorer bị từ chối trên PNY FAT32.
- [x] Tiền điều kiện E02 — Dịch vụ Windows thật chạy `NT AUTHORITY\LOCAL SERVICE`, session 0, đọc đúng fixture trên PNY trong cùng lần gắn và cùng GPO đang có hiệu lực.
- [ ] E02 sản phẩm — IPC xác thực người gọi, chọn mã tệp, giữ snapshot thô trong dịch vụ, Worker xử lý và chỉ trả đầu ra được duyệt. Người dùng đã chọn kiến trúc này.
- [ ] E03 sản phẩm — Mã tệp hết phiên, khác chủ phiên, quota và rút USB khi đọc qua IPC thật. Mô phỏng kiểm tra các ràng buộc đã có.
- [x] E04 tiền kiểm — Gỡ GPO thử và refresh; sau gắn lại Lexar, LabUser đọc cả hai fixture đúng SHA-256, hai USB Error 0. Nghiệm thu lại khi E02/E03 sản phẩm hoàn tất.
- [ ] E04 sản phẩm — Gỡ GPO thử của lượt sản phẩm, refresh dưới `LabUser`, xác nhận cả PNY và Lexar đọc được và dừng dịch vụ thử. Chờ nghiệm thu E02–E03.

**Điểm dừng Task 6.** Bản PNG thử riêng đạt 10/10 ca host và nhập thành công green-square.png từ PNY qua UI dịch vụ trên lab1, hash đầu ra khớp. Bản đã khôi phục vẫn lỗi tạo window station (Win32 5). GPO chặn đọc của LabUser còn hiệu lực, dịch vụ đang chạy. Khi tiếp tục, tích hợp Worker, thử lại E01/E02 cùng lần gắn, hoàn thành E03 rồi hoàn tác và kiểm E04. [Bàn giao Task 6](handoffs/e02-lab1-session-2026-12-22.md).

[Bằng chứng và quyết định kiến trúc](handoffs/explorer-lab1.md).
