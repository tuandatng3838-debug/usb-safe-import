# Task 10 · Biên bản nghiệm thu MVP mô phỏng

Tuấn Đạt đã chạy hai lệnh trong [CentralLab](../../tools/CentralLab/README.md) lúc 16:29 ngày 26/12/2026. Dot chuyển kết quả cho Codex đối chiếu với 9 nhóm kiểm tra và 5 ảnh trạng thái trên console. Đạt 4/4 cho kịch bản mô phỏng cục bộ.

| Tiêu chí | Quan sát của Tuấn Đạt khớp log tự động | Kết quả |
| --- | --- | --- |
| Kiểm tra tích hợp `--test` | 9 dòng PASS từ đăng ký đến thu hồi, gồm phân quyền, heartbeat, dữ liệu sai, gửi lại, xung đột ID và cô lập phiên USB | Đạt |
| Hai Agent giả lập | Ban đầu A online, B never-seen. Lúc 00:00:30 cả hai online. A gắn USB A, allow và audit=ok. B gắn USB B, deny và audit=failed | Đạt |
| Quá hạn và gửi bù | Lúc 00:02:00 A offline, B online. A gửi bù hai lần, mỗi ảnh sau đó chỉ có một detach #2 phiên 7 của A. A vẫn offline với lần liên hệ cuối 00:00:30 | Đạt |
| Kết nối lại | Heartbeat lúc 00:02:00 đưa A về online. USB A đã rút, lịch sử vẫn đủ attach và detach. B giữ USB B với deny và audit=failed | Đạt |

Ứng viên dựa trên e6e18a6 và checkpoint định danh 207205a trong bản sao riêng. Codex kiểm tra bản thay đổi lịch sử USB, Sol review độc lập ACCEPT. Kiểm tra tự động cục bộ trước nghiệm thu đạt 256/256 test dự án trên nền MVP riêng. Bản tích hợp dùng fixture đã ẩn định danh đạt 268/268 test và 9 nhóm CentralLab, đầu ra demo khớp năm ảnh đã nghiệm thu. Dữ liệu tổng hợp trong bộ nhớ, mỗi lần chạy một phiên.

Giai đoạn 4 còn mở. Cần kiểm tra trên hai máy thật, xác thực và thu hồi, đối chiếu USB và audit, mất mạng, khởi động lại và hoạt động nhập cục bộ. [Roadmap](../Central-Management-Roadmap.md) ghi các mốc tiếp theo. E02–E04 tạm hoãn. Mạng và chính sách từ xa chờ chỉ thị riêng.

## Q1 · Hàng đợi Agent cục bộ

Tuấn Đạt đã nghiệm thu **4/4 tiêu chí Q1** bằng [hai lệnh PowerShell](../../tools/CentralLab/README.md). Codex đã đối chiếu 12 nhóm kiểm tra và 5 ảnh trạng thái với đầu ra của người dùng. Mốc này độc lập với 4/4 tiêu chí MVP ban đầu.

| Ca Q1 | Quan sát của Tuấn Đạt | Kết quả |
| --- | --- | --- |
| Khôi phục hàng đợi | 12 PASS. Ba nhóm mới gồm mở lại nhiều sự kiện theo thứ tự, giữ bản chờ khi mất ACK hoặc bị từ chối, chặn dữ liệu hỏng trước khi gửi | Đạt |
| Mất ACK | Trước khi gửi còn 1, sau khi mất ACK vẫn còn 1, gửi lại thành công còn 0 | Đạt |
| Cô lập | Mỗi ảnh sau gửi lại có đúng một dòng rút USB A #2 phiên 7. Máy B online, giữ USB B phiên 8 với deny và audit=failed | Đạt |
| Heartbeat | Sau gửi bù A vẫn offline, lần liên hệ cuối 00:00:30Z. Sau heartbeat A online lúc 00:02:00Z, không còn USB A đang gắn, lịch sử giữ đủ #1 attach và #2 detach | Đạt |

Agent ghi sự kiện giả xuống tệp trước khi gửi. Nếu API đã nhận nhưng Agent mất xác nhận, Agent giữ tệp và gửi lại cùng mã. API đối chiếu máy và eventId để tránh ghi trùng. Chỉ phản hồi HTTP 204 mới cho phép xóa bản chờ. Hàng đợi có một tiến trình ghi tại một thời điểm. Lịch sử API nằm trong RAM.

Bản tích hợp dựa trên 681c895. Thay đổi gồm [AgentQueue.cs](../../tools/CentralLab/AgentQueue.cs), [Program.cs](../../tools/CentralLab/Program.cs), [Checks.cs](../../tools/CentralLab/Checks.cs), [hướng dẫn](../../tools/CentralLab/README.md) và các mục tra cứu, tiến độ Task 10. Trong phép thử bổ sung, tiến trình ghi đã thoát trước khi tiến trình đọc khôi phục đúng bản ghi máy A, phiên 7, sự kiện 2. Ca gửi lại sau khi mất xác nhận chạy với API giả còn sống.

Trên nhánh tích hợp, PowerShell 7 chạy tools/Run.ps1 verify thành công, build Release có 0 cảnh báo và 0 lỗi. Trình kiểm tra dùng lại 268 kết quả đạt vì không có ca nào bị ảnh hưởng. Chạy riêng hai lệnh CentralLab cho mã thoát 0, đủ 12 dòng PASS và cả 5 ảnh demo khớp đầu ra Q1 đã nghiệm thu.

Bước độc lập đề xuất cho Dot là kiểm tra khả năng khôi phục lịch sử API cục bộ sau khi khởi động lại bằng dữ liệu tổng hợp. Khi API đã lưu và mất xác nhận, khởi động lại cả hai phía rồi gửi bù. Mỗi cặp máy và ID phải có đúng một sự kiện, đúng phiên USB và thời điểm heartbeat.

Giai đoạn 4 trên hai máy thật và Task 10 vẫn mở. Còn chờ xác thực và thu hồi trên hai endpoint, đối chiếu USB và audit tại nguồn, mất mạng thật và kiểm tra nhập cục bộ. E02–E04 tiếp tục tạm hoãn. Các bước lab thật và thay đổi mạng hoặc chính sách cần chỉ thị riêng.

## Q2 · Lịch sử API qua khởi động lại

**Q2 đạt 4/4 ca giả lập.** Sol nghiệm thu theo ủy quyền. Tuấn Đạt đã duyệt Q2 và cho phép tích hợp, commit và push lên GitHub.

### Bàn giao Q2 cho Dot

Nhánh [integration/usb-safe-import-fat32](https://github.com/tuandatng3838-debug/usb-safe-import/tree/integration/usb-safe-import-fat32) đã tích hợp theo kiểu fast-forward từ [Q1](https://github.com/tuandatng3838-debug/usb-safe-import/commit/7754a2c1e0b714676fb223eae5f6d67ac40680b1) tới [commit Q2 đã kiểm tra](https://github.com/tuandatng3838-debug/usb-safe-import/commit/4a16a066eac4e3edce8a909125d9d1e5fa613637). Bản tích hợp tại `D:\ai_located\sol-task10\prior-github`. Commit tiếp theo chỉ cập nhật biên bản này. Khi nhận bàn giao, dùng đầu nhánh tích hợp để có cả mã và kết quả. Thư mục `D:\ai_located\sol-task10\q2-api` giữ đúng commit Q2 ở chế độ detached.

| Kiểm tra lại trên nhánh Q1 sau tích hợp | Kết quả |
| --- | --- |
| `pwsh -NoProfile -File tools/Run.ps1 verify` | Mã 0. Build Release 0 lỗi, 0 cảnh báo. Chạy mới 268/268 test, 0 bỏ qua. |
| CentralLab Release với `--test` | Mã 0. 16 PASS khớp lần nghiệm thu, 12 dòng đầu khớp Q1. Bốn ca Q2 đều đạt. |
| Demo Release với `--no-build` | Mã 0. Năm ảnh trạng thái khớp Q1. Toàn bộ đầu ra khớp nghiệm thu khi bỏ qua PID. |

```text
Khởi động lại thật: PID con 25272 → PID cha 34432; trước gửi lại hàng đợi A=1; lịch sử gốc A=2, B=1.
Gửi lại sau khởi động lại: HTTP 204, bản ghi được nhận đúng một lần.
Gửi lại cùng mã với dữ liệu khác: HTTP 409, hàng đợi giữ 1 bản ghi chờ; lịch sử và máy B không đổi.
```

Sau khi tiến trình ghi thoát, lịch sử A và B đã đủ trước khi gửi bù. HTTP 204 đưa hàng đợi gốc về 0. Bản xung đột vẫn chờ riêng. Trong mỗi ảnh thứ tư và thứ năm có đúng một dòng rút #2, phiên 7. A vẫn offline với heartbeat 00:00:30Z sau gửi bù, chỉ online khi nhận heartbeat lúc 00:02:00Z. B tiếp tục online với phiên 8 và kết quả deny. Các log kiểm tra tích hợp nằm ngoài Git tại `D:\ai_located\sol-task10` gồm `q2-integrated-verify.log`, `q2-integrated-test.log` và `q2-integrated-demo.log`. Đã đối chiếu đường dẫn Q2 trong [bản đồ tra cứu](../WORK-TREE.md).

### Kiểm tra bằng PowerShell 7 và .NET 8 SDK

```powershell
Set-Location 'D:\ai_located\sol-task10\prior-github'
$env:MSBuildEnableWorkloadResolver = 'false'
pwsh -NoProfile -File tools/Run.ps1 verify
dotnet run --project tools/CentralLab -c Release -- --test
dotnet run --project tools/CentralLab -c Release --no-build
```

Cả ba lệnh trả mã 0. Build có 0 cảnh báo và 0 lỗi. Verify dùng lại 268 kết quả PASS. CentralLab chạy trực tiếp đạt 16 PASS, gồm 12 dòng khớp Q1 và 4 dòng Q2. Sol đối chiếu toàn bộ năm ảnh trạng thái của [demo](../../tools/CentralLab/README.md) với baseline Q1, không có sai khác.

| Ca | Dấu hiệu cần thấy | Người nghiệm thu |
| --- | --- | --- |
| 1. Lịch sử đã ghi | Hai PID khác nhau. Trước khi gửi lại, hàng đợi A=1, lịch sử A=2 và B=1. Cả hai máy có sự kiện #1. | Đạt · PID 24668 và 33616, A=2, B=1 trước gửi bù |
| 2. Mất ACK | Hàng đợi gốc 1 → 1 → 1 khi mở lại → 0 sau HTTP 204. Trong từng ảnh thứ tư và thứ năm chỉ có một lần rút USB A #2 phiên 7. | Đạt · 204, hàng đợi về 0, mỗi ảnh cuối đúng một dòng #2 |
| 3. Xung đột | HTTP 409 khi thay nội dung A #2. Hàng đợi thử xung đột còn một sự kiện. Lịch sử gốc giữ nguyên. B vẫn online, phiên 8, deny và audit failed. | Đạt · 409, giữ 1 bản chờ, B độc lập |
| 4. Phiên và heartbeat | Sau gửi bù, A offline, lần cuối 00:00:30Z. Heartbeat lúc 00:02:00Z đưa A về online. USB A đã rút. PASS cuối kiểm tra bản rút cũ không đóng phiên mới. | Đạt · A chỉ online sau heartbeat mới. Phiên mới vẫn mở khi phiên cũ rút |

Sol chạy lại theo ủy quyền và đối chiếu với bản gốc. Ba log ở thư mục cha worktree gồm `q2-sol-acceptance-verify.log`, `q2-sol-acceptance-test.log` và `q2-sol-acceptance-demo.log`. Kết quả áp dụng cho A/B giả lập trên một máy.

### Bằng chứng kỹ thuật của Sol

[LabStore.cs](../../tools/CentralLab/LabStore.cs) lưu lịch sử và chống trùng bằng một hàng SQLite cho mỗi cặp máy và ID. API trả 204 sau commit và đối chiếu toàn bộ nội dung khi gặp khoá cũ. Kho lưu trạng thái đăng ký, thu hồi, dấu băm thông tin xác thực giả, heartbeat UTC và chính sách. Các yêu cầu trao đổi tuần tự trong lab.

[RestartChecks.cs](../../tools/CentralLab/RestartChecks.cs) chạy tiến trình ghi có API và Agent giả. Sau khi nhận 204, Agent mô phỏng mất ACK. Tiến trình cha chờ tiến trình ghi thoát thành công rồi mở lại SQLite và hàng đợi từ đĩa. Kênh riêng chuyển thông tin xác thực giả và văn bản demo. API đọc lại lịch sử trước khi Agent gửi bù. Mỗi lần chạy dùng một thư mục tạm.

```text
Khởi động lại thật: PID con 24668 → PID cha 33616; trước gửi lại hàng đợi A=1; lịch sử gốc A=2, B=1.
Gửi lại sau khởi động lại: HTTP 204, bản ghi được nhận đúng một lần.
Gửi lại cùng mã với dữ liệu khác: HTTP 409, hàng đợi giữ 1 bản ghi chờ; lịch sử và máy B không đổi.
```

- Ép giao dịch ghi lỗi trả 503, giữ hàng đợi, không xuất hiện sự kiện sau mở lại. Kho thiếu và hỏng bị từ chối. Kiểm tra đăng ký lại, thu hồi, quyền xem và ghi chéo sau restart. Đồng hồ mở lại lúc 00:02:30 cho B offline đúng hạn. Tiến trình ghi chạy riêng để lại hai tệp, gồm SQLite 20.480 byte. Đối chiếu dữ liệu hai tệp với hai chuỗi xác thực Agent giả cho 0 kết quả. Đầu ra test và demo không có Bearer hoặc mã xác thực.
- Baseline 12 PASS, 5 ảnh. Q2 verify chạy đạt 268/268. Sau restore lại để xử lý NU1900, verify build 0 cảnh báo, 0 lỗi và dùng lại cache 268 PASS. Hai lệnh CentralLab đạt 16 PASS. Cả 12 dòng đầu và nội dung năm ảnh khớp Q1. Đã review diff, tệp mới và [bản đồ tra cứu](../WORK-TREE.md). Bằng chứng ở thư mục cha gồm q2-verify.log, q2-recheck.log, q2-accepted-candidate-test.log và q2-accepted-candidate-demo.log.
- Kinh nghiệm cho Flash. Dùng UTF-8 khi gọi Aider qua Git Bash trên Windows. Sau khi chuyển sang băm credential, bỏ biến tạm trùng tên gây CS0136. Cộng đủ bốn nhịp 30 giây khi mở lại để tránh đọc sai trạng thái A ở giây 60. Dùng chung hàm gửi của Agent để kiểm tra mã HTTP và thao tác xoá hàng đợi.

### Tệp đã tích hợp so với Q1

- `docs/handoffs/task10-central-lab.md`
- `docs/WORK-TREE.md`
- `tools/CentralLab/CentralLab.csproj`
- `tools/CentralLab/Checks.cs`
- `tools/CentralLab/LabApi.cs`
- `tools/CentralLab/LabStore.cs`
- `tools/CentralLab/Program.cs`
- `tools/CentralLab/README.md`
- `tools/CentralLab/RestartChecks.cs`

### Tiếp theo cho Dot

Thông báo Tuấn Đạt kết quả tích hợp Q2 và chờ chỉ thị cho mốc kế tiếp. Giai đoạn 4 và Task 10 vẫn mở. Hai máy thật, mất mạng, mất điện, USB và audit tại nguồn, nhập cục bộ, HTTPS, mạng và chính sách vẫn chờ. E02–E04 tiếp tục hoãn. Task 7–9 nằm ngoài Q2.

## Q3 · Agent và Dashboard qua HTTP loopback

**Tuấn Đạt đã duyệt Q3 và cho phép commit, tích hợp và push lên GitHub.** Sol đã nghiệm thu theo ủy quyền, đạt 3/3 bước trên localhost với hai Agent giả. Các bước dưới đây dùng để tái hiện kết quả.

### Bàn giao Q3 cho Dot

[Nhánh tích hợp](https://github.com/tuandatng3838-debug/usb-safe-import/tree/integration/usb-safe-import-fat32) đã fast-forward từ `145a4cc656882b6a79ef94912434afeee24b9210` tới [commit Q3 đã kiểm tra](https://github.com/tuandatng3838-debug/usb-safe-import/commit/0ac79c6423c8a13a0d1b2baeb725482850bb9631). Sol kiểm tra trực tiếp tại `D:\ai_located\sol-task10\prior-github`. Worktree `q3-localhost` giữ mã ở commit Q3 dạng detached. Commit kế tiếp chỉ cập nhật biên bản này. Dot dùng đầu nhánh tích hợp để lấy cả mã và kết quả.

| Kiểm tra sau tích hợp trên Windows, PowerShell 7 và .NET 8 | Kết quả |
| --- | --- |
| `pwsh -NoProfile -File tools/Run.ps1 full` | Mã 0. Build Release 0 lỗi, 0 cảnh báo. Chạy mới 268/268, 0 bỏ qua. |
| `pwsh -NoProfile -File tools/Run.ps1 verify` | Mã 0. Build Release 0 lỗi, 0 cảnh báo. Dùng cache 268 PASS từ lượt full. |
| CentralLab Release `--test` và demo mặc định `--no-build` | 16 PASS Q1/Q2. Cả hai lệnh trả mã 0. |
| CentralLab Release `--no-build -- --local-test` | 7 PASS, mã 0. PID A 35072 và B 17288. Kiểm tra quyền, hàng đợi khi mất API, thu hồi qua restart SQLite và gửi lại cùng sự kiện. |

Hai lượt trước và sau tích hợp đều đạt 268/268, 16 PASS và 7 PASS. Môi trường kiểm tra đặt tạm `MSBuildEnableWorkloadResolver=false` và `NuGetAudit=false`. Log ngoài Git ở thư mục cha gồm `q3-before-merge.log`, `q3-integrated-full.log`, `q3-integrated-verify.log` và `q3-integrated-demo.log`. Bằng chứng Chrome và nhịp thực 30/90 giây bên dưới thuộc lượt nghiệm thu trước tích hợp trên cùng mã nguồn.

**Việc tiếp theo của Dot** là ghi nhận Q3 localhost đã duyệt. Task 10 và giai đoạn 4 vẫn mở cho nghiệm thu hai máy thật. Chờ chỉ thị của Tuấn Đạt trước khi triển khai LAN hoặc Tailscale.

### Kiểm tra trên máy lab

Chạy PowerShell 7 ở gốc worktree. Biến đầu xử lý MSB4242 do thiếu manifest workload trên máy lab trong phiên hiện tại.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet run --project tools/CentralLab -c Release -- --local-test
dotnet run --project tools/CentralLab -c Release --no-build -- --local
```

1. Lệnh đầu in hai PID khác nhau và 7 PASS, mã thoát 0. Kiểm tra sai danh tính, quyền viewer, thu hồi và restart. Khi API dừng, A còn một sự kiện trong hàng đợi. Mở lại cùng SQLite, B nhận 401. A gửi bù và lặp lại cùng sự kiện, lịch sử chỉ có một lần rút #2. Đồng hồ API trong test được cộng 90 giây.
2. Mở URL 127.0.0.1 lệnh thứ hai in ra. Đăng nhập viewer với mật khẩu mẫu q3. A/B online, phiên 7/8, v1 applied và v2 pending. Đối chiếu tên máy, phiên, thời điểm, quyết định và audit với console. Tải lại sau 30 giây để kiểm tra lần liên hệ mới.
3. Enter lần đầu rồi tải lại. A đã rút USB, B còn lịch sử gắn. Sau 90 giây B offline, giữ lần liên hệ cuối, A online. Enter lần hai để dừng và dọn dữ liệu. Khi chạy lại, đối chiếu với bảng dưới đây.

### Kết quả nghiệm thu được ủy quyền · 26/12/2026

| Bước | Quan sát trong lần chạy nghiệm thu | Kết quả |
| --- | --- | --- |
| 1. Kiểm tra HTTP | `--local-test` cấp PID A 4248 và B 17132, in 7 PASS và thoát 0. Từ chối sai danh tính và quyền, giữ sự kiện lúc mất API, mở lại SQLite, từ chối B đã thu hồi, gửi bù và gửi trùng có đúng một lần rút. Riêng bài tự động dùng độ lệch +90 giây. | Đạt |
| 2. Xem trạng thái | `--local` chạy API PID 19640 trên 127.0.0.1 cổng 61159 và hai Agent PID 32040, 9664. Chrome headless qua Playwright đăng nhập viewer tại `/dashboard`, HTTP 200. A phiên 7 v1 applied, allow và audit ok. B phiên 8 v2 pending, deny và audit failed. Cả hai online, liên hệ tăng từ 16:17:02Z lên 16:17:32Z. | Đạt |
| 3. Rút A, theo dõi B và dừng | Sau Enter, DOM có đúng một detach A #2 lúc 16:17:57Z, phiên 7, A hết USB. B giữ một attach và lần liên hệ 16:17:32Z. Dùng giờ thực, B online lúc 16:18:59Z (+87 giây) và offline lúc 16:19:03Z (+91 giây). A online với nhịp mới 16:19:02Z. Enter lần hai thoát 0. Đã đóng Chrome kiểm thử, kiểm tra các PID lab đã thoát và cổng đã đóng. | Đạt |

Sol đối chiếu với HEAD và danh sách tệp bên dưới. Hai lệnh dùng biến môi trường riêng trong tiến trình cho workload resolver và NuGetAudit như lượt kiểm tra kỹ thuật. Đã kiểm tra liên kết Q3 trong `docs/WORK-TREE.md`. Phạm vi nghiệm thu là hai tiến trình Agent giả trên một máy. Task 10 và giai đoạn 4 còn chờ hai máy thật.

### Bằng chứng kỹ thuật

- Q1/Q2 dùng handler mô phỏng. Lệnh `--test` đạt 16 PASS, demo Q2 thoát 0. Q3 dùng Kestrel và hai tiến trình Agent con, Dashboard đọc qua HTTP. [Hợp đồng v1, thời hạn lưu và cách dừng](../../tools/CentralLab/README.md).
- Chrome headless qua Playwright nhận 200. Liên hệ A/B từ 16:08:39Z lên 16:09:09Z. Sau khi rút A lúc 16:09:20Z, DOM có hai sự kiện A và một B. Lúc 16:10:39Z A online, B offline với lần cuối 16:09:09Z. Dừng bằng Enter, mã 0. Test tự động sau khi bổ sung gửi trùng đạt 7 PASS.
- Build Release 0 lỗi, 0 cảnh báo. `pwsh -NoProfile -File tools/Run.ps1 verify` chạy mới 268/268, lần sau dùng cache 268 PASS. NuGetAudit=false chỉ trong tiến trình kiểm tra. Log ngoài Git ở thư mục cha gồm q3-verify.log, q3-reg.log, q3-simulation.log.
- Tệp dưới tools/CentralLab gồm CentralLab.csproj, LabApi.cs, Program.cs, README.md, LocalAgent.cs, LocalChecks.cs, LocalHost.cs, LocalRun.cs. Cập nhật docs/WORK-TREE.md và biên bản này. Với Flash trên Windows, dùng UTF-8, đối chiếu diff ngay cả khi Aider thoát 0, giới hạn đầu ra theo ticket và kiểm tra định dạng tên thư mục tạm do .NET cấp.
- Task 10 và giai đoạn 4 còn mở. Hai máy vật lý, USB và audit thật, mất mạng thật, nhập cục bộ và LAN/Tailscale chờ chỉ thị. E02–E04 tạm hoãn. Task 7–9 ngoài phạm vi.

<a id="q4"></a>

## Q4 — HTTPS và hai máy lab

Mục tiêu: thử API giám sát chỉ đọc và Agent trên hai máy Windows dùng mạng lab tách biệt, không áp dụng chính sách từ xa. Bản tóm tắt công khai chỉ giữ kết quả có thể chia sẻ; bằng chứng chi tiết của môi trường thử được lưu riêng.

| Gate | Kết quả và giới hạn |
| --- | --- |
| HTTPS và phân quyền | Hai Agent có danh tính riêng; probe TLS hợp lệ, /dashboard không xác thực 401 và viewer 200. Không tắt xác thực TLS. |
| Heartbeat | Mỗi máy báo trạng thái riêng; sau ngưỡng 90 giây không liên hệ thì offline. Trong lượt thử lại, ngắt riêng A 105 giây, B vẫn online; A trở lại online khoảng 25,2 giây sau khi nối lại trên cùng tiến trình API. |
| USB và hàng đợi | Phiên lab trước ghi sáu sự kiện attach/detach (A4/B2), gửi bù khi mất kết nối, queue về 0, lịch sử không trùng. Lượt thử Dashboard bổ sung chỉ kiểm heartbeat, không lặp ca USB vật lý. |
| Restart và thu hồi | Khởi động lại API/SQLite bảo toàn lịch sử; B đã thu hồi nhận 401, không đăng ký lại; A tiếp tục nhận 204. |
| Dừng mềm | Lượt thử bổ sung, hai Agent và API đều thoát mã 0 trong dưới hai giây, queue trống, listener đóng. |
| Nhập cục bộ | Fixture PNG hợp lệ qua Defender và Worker; PNG giả bị chặn. Chưa xác nhận Windows Sandbox mở file trong các guest thiếu tính năng. |

Lượt thử heartbeat đầu tiên chưa khôi phục A trong thời hạn dự kiến; nguyên nhân nhịp liên hệ chậm vẫn mở. Lượt thứ hai đạt; không suy rộng thành cam kết độ ổn định production. Dashboard được kiểm từ HTML phản hồi trực tiếp qua HTTPS, không phải ảnh chụp trình duyệt ở thời điểm mất kết nối. Phiên lab cũ và dữ liệu thu hồi được bảo toàn; không triển khai host firewall, Windows Service, ACL, Tailscale hoặc điều khiển chính sách từ xa.

Kết quả Q4 được chủ dự án chấp nhận ở phạm vi demo. Xem [Q5.0](task10-q50.md) và [biên bản phạm vi](../acceptance/task10-q4-q50.md).