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
