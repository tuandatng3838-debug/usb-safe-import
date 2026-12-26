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
