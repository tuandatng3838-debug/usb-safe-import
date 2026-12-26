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
