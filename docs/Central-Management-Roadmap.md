# Roadmap quản lý tập trung USB Safe Import qua Tailscale subnet router

**Trạng thái** — Người dùng đã duyệt hướng phát triển. MVP CentralLab đã được nghiệm thu trong mô phỏng cục bộ. Các mốc triển khai trên máy thật vẫn mở. Baseline ứng dụng là ứng viên FAT32 `edf7a6f`. Theo dõi bằng chứng thực tế tại [STATUS](STATUS.md) và [LAB-MATRIX](LAB-MATRIX.md).

## 1. Thứ tự phát triển

| Thứ tự | Giai đoạn | Kết quả bàn giao | Thời gian dự kiến khi lab sẵn sàng | Trạng thái |
|---|---|---|---|---|
| 1 | Hoàn tất PP-E2 | Nghiệm thu fail-closed khi thiếu Defender | 20–60 phút | `VM_VERIFIED` trên lab3 với `edf7a6f` |
| 2 | Helper và UAC (Task 5) | Helper có quyền hạn chế, xác thực, áp dụng, xác minh, hoàn tác | 2–5 ngày | Helper và backend Windows workgroup đã nghiệm thu USB thật trên lab1; còn mở rộng chính sách và quyền sở hữu trong môi trường quản lý |
| 3 | Hạn chế Explorer (Task 6) | Chặn quyền đọc theo danh tính và nhập qua dịch vụ nếu cấu hình hỗ trợ | 2–5 ngày | E01 và quyền đọc LocalService đã chứng minh với Local Group Policy trên lab1; E02–E04 sản phẩm tạm hoãn |
| 4 | Agent và Admin Dashboard chỉ đọc | Đăng ký máy, heartbeat, USB, lịch sử, kiểm toán và trạng thái chính sách | 3–5 ngày | Kế hoạch |
| 5 | Tailscale subnet router | Truy cập quản trị từ xa có kiểm soát trên subnet lab | 0,5–1 ngày | Kế hoạch |
| 6 | Quản lý chính sách từ xa | Phê duyệt, áp dụng, xác minh, hoàn tác có ràng buộc từng máy | 1–2 tuần | Kế hoạch, phụ thuộc Helper |
| 7 | Pilot 2–3 máy trạm | Nghiệm thu nhiều máy, mất kết nối, phục hồi và bàn giao | 1–2 ngày | Kế hoạch |

Ước lượng là thời gian kỹ thuật dự kiến, có thể thay đổi nếu Windows Hello, quyền theo danh tính hoặc route gặp lỗi. Theo thứ tự mặc định trên, phần quyền ghi từ xa chỉ bắt đầu sau khi Helper được nghiệm thu. Có thể thiết kế giao diện, dữ liệu và Agent chỉ đọc song song nếu người dùng ưu tiên. Các hạng mục Sandbox, clipboard, Worker và demo trong [kế hoạch tổng](USB_Safe_Import_Ke_Hoach_Cuoi.md) tiếp tục có tiêu chí riêng. Trường hợp Explorer thiếu cơ chế hoặc giấy phép, ghi rõ giới hạn hỗ trợ và giữ thao tác quản trị Explorer tương ứng chưa khả dụng.

## 2. Kiến trúc mục tiêu

```mermaid
flowchart TD
    Remote[Quản trị viên từ xa] -->|Tailscale, Grants| Admin[Máy Admin hiện tại\nDashboard + API + kho sự kiện]
    Remote -->|Subnet route được duyệt| Router[Subnet router Tailscale\nCùng máy Admin]
    Router -->|Subnet lab đã cấp quyền| LAN[Mạng LAN hoặc subnet lab]
    Admin <-->|HTTPS đã xác thực| LAN
    LAN <-->|Agent kết nối đến API| A[Máy trạm A\nUSB Guard + Agent]
    LAN <-->|Agent kết nối đến API| B[Máy trạm B\nUSB Guard + Agent]
    A --> HA[Helper và chính sách Windows cục bộ]
    B --> HB[Helper và chính sách Windows cục bộ]
```

- Máy Windows hiện tại kiêm Admin Dashboard, API trung tâm, nơi lưu dữ liệu quản lý và Tailscale subnet router trong pilot. Máy quản trị từ xa truy cập Dashboard từ tailnet. Agent có thể kết nối API qua LAN và chủ động nhận các yêu cầu từ hàng đợi sau khi xác thực.
- Agent tái sử dụng kết quả nhận diện USB, chính sách và audit của USB Guard. Mỗi máy có danh tính đăng ký riêng và chạy chức năng nhập an toàn cục bộ khi mất kết nối. Helper giữ toàn bộ khâu xác thực và thực thi thay đổi có quyền quản trị.
- Subnet router hỗ trợ tiếp cận subnet lab từ tailnet, kể cả máy đích không cài Tailscale. Windows cần cấu hình chuyển tiếp IP theo hướng dẫn, quảng bá CIDR phù hợp, duyệt route trong Tailscale Admin Console và dùng Grants cho các đích/cổng được phép. [Tài liệu subnet router Windows](https://tailscale.com/docs/features/subnet-routers?tab=windows) · [Tailscale Grants](https://tailscale.com/docs/features/access-control/grants/grants-explained).
- Admin API/Dashboard có xác thực ứng dụng và HTTPS. Tailscale cung cấp đường kết nối và phân quyền mạng. Agent, người xem và người phê duyệt vẫn có danh tính và quyền ứng dụng riêng.
- Pilot dự kiến cùng một subnet lab. Ghi IP/CIDR thật, cách nối VM và cổng dịch vụ trước khi triển khai. VM VirtualBox NAT mặc định cần đường mạng phù hợp để kiểm được kết nối qua subnet router. Khi mở rộng nhiều địa điểm, khảo sát router ở từng subnet, overlap CIDR và khả năng kết nối Tailscale của máy trạm trước khi chọn phương án.

## 3. Checklist nghiệm thu từng giai đoạn

### Giai đoạn 1 — Portable Preflight

- [x] PP-E1 đã đạt trên `lab2-win10pro` với ứng viên `edf7a6f`, kiểm tra tệp, audit và PDF vẫn hoạt động khi Sandbox disabled.
- [x] PP-E2 đạt trên lab3 với `edf7a6f`: cả hai vị trí dò `MpCmdRun.exe` đều `Absent`, app hiện đúng lý do, PNG hợp lệ bị từ chối và không công bố đầu ra. Audit khớp SQLite, Defender và mạng VM đã được phục hồi. [Biên bản nghiệm thu](handoffs/portable-preflight-lab2.md#pp-e2--thiếu-microsoft-defender).
- [x] PP-E3 có bằng chứng trên ZIP `9339bff`. [Checklist và phạm vi từng gói](Checklist-Portable-Preflight.md) · [Điểm bàn giao PP-E2](handoffs/portable-preflight-lab2.md).

**Qua mốc khi** PP-E2 đạt trên đúng môi trường và gói nghiệm thu. Đã đạt cho ứng viên `edf7a6f`.

### Giai đoạn 2 — Helper và UAC

- [x] Đã có bằng chứng Group Policy độc lập với app, gồm đang gắn, cắm lại, reboot, cài lần đầu với USB ảo và hoàn tác trên lab1. [Biên bản](handoffs/lab1-group-policy-remaining.md).
- [x] Probe lab1 kiểm chứng UAC cùng/khác tài khoản, Hello thực, mật khẩu ứng dụng, nonce dùng một lần, SQLite và ACL với backend mô phỏng. 102/102 test Helper đạt. [Biên bản H01–H06](handoffs/helper-uac-lab1.md).
- [x] Helper sản phẩm v6 tích hợp app qua IPC, kiểm tra SID, UAC/Hello/mật khẩu thực, chặn và phục hồi PNY, giữ Lexar đọc được. 265/265 test và 7 phép thử Registry lab đạt. [Biên bản](handoffs/helper-windows-lab1.md).
- [x] Chu trình Apply → Verify → Rollback trên đúng gói v6, USB thật, cả ba lần xác thực pop-up tự hiện, policy và hai USB phục hồi baseline. [Bằng chứng](handoffs/helper-windows-lab1.md#nghiệm-thu-chu-trình-đúng-gói-v6).
- [x] Nghiệm thu H01–H03 với SID quản trị thật, Windows Hello + mật khẩu ứng dụng ràng buộc đúng yêu cầu, từ chối khác tài khoản, hủy xác thực và sai mật khẩu. Ca Hello chưa cấu hình có bằng chứng probe, còn thử sản phẩm trên cấu hình đích.
- [x] Nghiệm thu H04 với test IPC/yêu cầu sai kiểu, giả mạo người gọi, đổi mục tiêu, phát lại, baseline cũ và thiết bị thiết yếu; ACL thực cho binary, cấu hình, nhật ký và verifier.
- [ ] Nghiệm thu H05–H06, áp dụng rồi xác minh, gián đoạn giữa chừng, hoàn tác lặp, xung đột chính sách và lỗi hoàn tác có bằng chứng.
- [x] H05/H06 với backend Registry thực trong vùng thử riêng và journal, hoàn tác lặp USB thật. Còn nghiệm thu phục hồi độc lập khi seal không xác định và môi trường domain/MDM, bao gồm quyền sở hữu sau lần ghi giống hệt.

**Qua mốc khi** Helper thật thực hiện được đúng thao tác đã hỗ trợ và hoàn tác chính xác mà không làm mất thiết bị thiết yếu. [Ma trận H01–H06](Helper-Explorer-Lab.md#task-5--xác-nhận-ngay-trong-helper).

### Giai đoạn 3 — Hạn chế Explorer (E02–E04 tạm hoãn)

- [ ] E01/E02 trên cùng USB, tài khoản thường bị từ chối đọc qua Explorer, danh tính dịch vụ được phép đọc đúng tệp mẫu và snapshot có SHA-256 khớp.
- [ ] E03 xác minh mã tệp ràng buộc với người dùng/phiên, rút USB hủy thao tác và yêu cầu sai bị từ chối, không công bố đầu ra dở.
- [ ] E04 hoàn tác và xác minh quyền đọc ban đầu. Ghi rõ phiên bản Windows, giấy phép, chính sách áp dụng và phạm vi hỗ trợ.

**Qua mốc khi** E01–E04 đạt trên cấu hình mục tiêu hoặc có kết quả kỹ thuật xác định cấu hình chưa hỗ trợ. Chỉ đưa tính năng giới hạn Explorer vào quản lý từ xa sau khi các ca tương ứng đạt. [Ma trận E01–E04](Helper-Explorer-Lab.md#task-6--quyền-đọc-theo-danh-tính).

### Giai đoạn 4 — Agent và Admin Dashboard chỉ đọc

**Tiến độ mô phỏng** — Tuấn Đạt đã nghiệm thu [MVP CentralLab và hàng đợi Agent Q1](handoffs/task10-central-lab.md), mỗi mốc đạt 4/4 tiêu chí cục bộ. Giai đoạn 4 còn chờ hai máy thật. Task 6 E02–E04 tạm hoãn.

- [ ] Chốt hợp đồng dữ liệu phiên bản hóa cho danh tính máy, heartbeat, sự kiện gắn/rút USB, quyết định ứng dụng, phiên bản chính sách, kết quả audit và mã truy vết. Ghi phạm vi dữ liệu cần quản lý và thời hạn lưu. Giữ nội dung tệp, khóa API và mật khẩu ở máy cục bộ.
- [ ] Đăng ký được tối thiểu hai Agent có danh tính/credential riêng. Token đăng ký dùng một lần, máy không được đăng ký hoặc credential bị thu hồi bị từ chối. Agent xác thực API trung tâm và API xác thực từng Agent.
- [ ] Dashboard hiển thị đúng từng máy, online/offline, lần liên hệ cuối, USB, trạng thái chính sách và lịch sử. Dùng mốc thử đề xuất heartbeat 30 giây, offline sau 90 giây chưa liên hệ. Hiển thị thời điểm trạng thái cuối khi máy offline.
- [ ] Gắn và rút USB A/B trên hai endpoint, đối chiếu ID máy, phiên, thời gian, loại sự kiện và kết quả Dashboard với log cục bộ. Không lẫn sự kiện giữa hai máy.
- [ ] Mất kết nối rồi kết nối lại, gửi lại các sự kiện cùng ID để chứng minh hàng đợi không làm mất hoặc nhân đôi sự kiện trong phạm vi lưu giữ đã cấu hình. Sandbox và nhập tệp cục bộ tiếp tục hoạt động theo khả năng đã nghiệm thu.
- [ ] Người xem chỉ đọc được dữ liệu theo quyền, quyền ghi chính sách chưa được bật. Nghiệm thu từ chối ứng dụng qua đăng nhập sai, Agent sai danh tính và request ngoài phạm vi.

**Qua mốc khi** một Admin nhận, hiển thị và đối chiếu được trạng thái thật từ ít nhất hai máy trạm, bao gồm offline/reconnect, đăng ký và thu hồi. Lưu log Agent/API và ảnh hoặc trích xuất Dashboard ghép được theo ID sự kiện.

### Giai đoạn 5 — Tailscale subnet router và truy cập từ xa

- [ ] Lập sơ đồ mạng thật cho Admin laptop và hai endpoint. Ghi interface, CIDR LAN/host-only/bridged phù hợp, IP Admin/API, route cần quảng bá, DNS nếu dùng, và cấu hình firewall/network ban đầu để hoàn tác.
- [ ] Cài hoặc cấu hình Tailscale trên Admin và thiết bị quản trị từ xa. Bật chuyển tiếp IP theo hướng dẫn Windows, quảng bá duy nhất CIDR lab đã xác định, duyệt route và giới hạn Grants theo nhóm quản trị/đích/cổng. Giữ cổng quản trị ngoài quyền truy cập từ Internet công cộng.
- [ ] Từ thiết bị ngoài LAN đã đăng ký trong tailnet, mở Dashboard qua HTTPS và kiểm một đích thử có thật nằm sau subnet router bằng địa chỉ LAN, trên cổng thử được phép. Phép thử route dùng đích khác Admin để phân biệt việc truy cập trực tiếp Admin qua tailnet với việc đi qua subnet router. Kiểm endpoint lab có thể thực hiện phép thử mà không cần Tailscale client nếu phù hợp sơ đồ.
- [ ] Đối chứng bằng danh tính không được cấp Grants và bằng cổng/đích ngoài phạm vi. Truy cập bị từ chối. Nếu route hợp lệ nhưng dịch vụ lỗi, ghi riêng kết quả kết nối mạng và ứng dụng.
- [ ] Tạm ngắt route hoặc kết nối Tailscale trong lab, xác nhận truy cập từ xa mất kết nối trong khi Agent trên LAN vẫn liên hệ API nếu đường LAN còn hoạt động. Thử riêng mất kết nối Agent–Admin, xác nhận Dashboard hiển thị offline và nhập cục bộ giữ trạng thái chính sách đã xác minh. Khôi phục kết nối, kiểm lại route, truy cập, heartbeat và audit.
- [ ] Hoàn tác thử route đã duyệt, Grants, firewall và cấu hình chuyển tiếp theo baseline. Ghi lại cách khôi phục cấu hình pilot đã duyệt. Nếu laptop ngủ hoặc tắt, ghi rõ phạm vi mất kết nối quản trị và cách vận hành máy Admin liên tục khi pilot.

**Qua mốc khi** kết nối từ xa đúng qua đường Tailscale, truy cập đích/subnet được cấp phép thành công, truy cập trái quyền thất bại, và đường hoàn tác được chứng minh. Bằng chứng gồm UTC, CIDR đã duyệt, chính sách Grants đã che bí mật, kiểm tra từ hai danh tính và nhật ký API/Agent. [Hướng dẫn thiết lập subnet router](https://tailscale.com/docs/features/subnet-routers/how-to/setup?tab=windows).

### Giai đoạn 6 — Phê duyệt và thay đổi chính sách từ xa

- [ ] Phân quyền ứng dụng gồm ít nhất người xem và quản trị viên được phê duyệt. Ghi ID máy, mục tiêu PnP/chính sách được hỗ trợ, phiên bản baseline, ID yêu cầu, thời hạn, danh tính phê duyệt và lý do. Agent xác thực nguồn yêu cầu quản trị.
- [ ] Chỉ triển khai các yêu cầu có kiểu đã nghiệm thu qua Helper (`Apply`, `Verify`, `Rollback`). Mỗi yêu cầu ràng buộc đúng máy, thao tác và phiên bản chính sách. Helper kiểm lại quyền cục bộ, thực hiện xác nhận Windows Hello + mật khẩu ứng dụng theo luồng Task 5. Thao tác quản trị từ xa chưa có cơ chế xác nhận hợp lệ trên endpoint giữ ở trạng thái chờ hoặc bị từ chối.
- [ ] Trên endpoint A, quản trị viên phê duyệt chặn đúng USB thử, xác nhận Helper áp và kiểm tra trạng thái PnP/volume thực. Thiết bị khác và endpoint B giữ nguyên hành vi dự kiến. Hoàn tác từ Dashboard qua yêu cầu có kiểu và xác minh A đọc được fixture trở lại.
- [ ] Thử từ chối quản trị viên sai quyền, máy sai đích, yêu cầu hết hạn/phát lại, baseline thay đổi, lệnh bị sửa, hủy xác thực và yêu cầu tới thiết bị thiết yếu. Không ghi thay đổi. Không cung cấp giao diện thực thi câu lệnh tùy ý.
- [ ] Mô phỏng gián đoạn hoặc mất mạng trước/sau ghi. Dùng journal cục bộ và ID giao dịch để đối chiếu, thử lại an toàn. Yêu cầu đã hết hạn không tự áp sau khi kết nối lại. Dashboard hiển thị chờ, từ chối, đã áp, đã xác minh, lỗi hoặc xung đột đúng theo bằng chứng endpoint.
- [ ] Thu hồi Agent hoặc quyền quản trị, kiểm lại yêu cầu tiếp theo bị từ chối. Kiểm log trung tâm và journal endpoint khớp ID giao dịch, tác nhân, mục tiêu và kết quả hoàn tác.

**Qua mốc khi** thao tác được duyệt tác động đúng một máy/mục tiêu, có xác minh Windows và truy vết hai phía, bị từ chối khi sai quyền hoặc sai phiên, có phục hồi khi gián đoạn và không tác động thiết bị ngoài phạm vi. Phê duyệt không cần người vận hành tại endpoint được xem xét riêng sau khi có thiết kế ràng buộc danh tính quản trị phù hợp và các ca xác minh thực tế.

### Giai đoạn 7 — Pilot quản lý tập trung

- [ ] Cấu hình một Admin kiêm subnet router, 2–3 máy trạm thử, một thiết bị quản trị từ xa và USB A/B. Ghi phiên bản app/Agent/Helper/API, SHA gói, Windows build, tài khoản và ma trận quyền.
- [ ] Trên hai endpoint thực hiện đồng thời các sự kiện USB, kiểm đúng nhận diện máy, trạng thái, lịch sử và báo cáo. Thử áp/verify/rollback trên một máy và chứng minh máy đối chứng giữ hành vi dự kiến.
- [ ] Diễn tập Agent restart, Admin/server restart, mất router, máy offline và kết nối lại, thu hồi quyền/credential và đổi baseline. Đối chiếu trạng thái cục bộ với Dashboard, nhật ký có đúng người ra yêu cầu và kết quả thực tế.
- [ ] Sao lưu và thử phục hồi dữ liệu trung tâm trong lab, kiểm credential/thiết bị đăng ký và nhật ký theo phạm vi được phép. Thử hoàn tác chính sách trên endpoint và tháo route/quyền mạng khi kết thúc pilot.
- [ ] Chốt hướng dẫn cài đặt, đăng ký, vận hành, xử lý mất kết nối, backup, revoke và phục hồi. Ghi các giới hạn đã kiểm, khả năng hoạt động phụ thuộc Admin/router và các tính năng chưa hỗ trợ.

**Qua mốc khi** QA có bằng chứng từ ít nhất hai máy trạm và một lần truy cập ngoài LAN, đạt các gate trước, tái lập kết quả theo phiên bản gói, hoàn tác được toàn bộ phạm vi thử. Lưu kết quả từng ca vào [LAB-MATRIX](LAB-MATRIX.md) cùng mã phiên, SHA, môi trường, log và trạng thái `VM_VERIFIED`, `PHYSICAL_LAB_VERIFIED`, `FAILED` hoặc `BLOCKED` theo bằng chứng thực tế.

## 4. Điểm dừng và thứ tự thực hiện tiếp

PP-E2 đã đạt trên lab3. Người dùng tạm hoãn Task 6 sau E01 và lượt thử PNG. Có thể tiếp tục chuẩn bị Agent và Admin Dashboard chỉ đọc ở giai đoạn 4. Chức năng hạn chế Explorer qua quản lý từ xa vẫn cần qua cổng E01–E04. [Bàn giao Task 6](handoffs/e02-lab1-session-2026-12-22.md).
