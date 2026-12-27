# Biên bản phạm vi demo v1 — Task 10 Q4 / Q5.0

**ACCEPT ở phạm vi demo nội bộ**, người vận hành đã xác nhận kết quả. Đây là bản tóm tắt công khai; bằng chứng đầy đủ và chi tiết nhận diện môi trường lab được lưu ngoại tuyến. Mã nguồn của ứng viên công khai giống ứng viên demo đã nghiệm thu; chỉ tài liệu được khái quát hóa.

## Checklist nghiệm thu

| Mục | Bằng chứng |
| --- | --- |
| Q4 USB và quản lý tập trung | Hai máy Windows lab, sáu sự kiện A4/B2, gửi bù không trùng, restart giữ lịch sử, revoke B 401 và A 204. |
| Q4 Dashboard và dừng mềm | Lượt bổ sung A offline/B online sau ngắt A 105s, A online trở lại khoảng 25,2s sau nối mạng trên cùng API. Hai Agent và API exit 0, queue 0, listener đóng. Lượt đầu hồi phục chậm chưa rõ nguyên nhân, ghi OPEN. |
| Q5.0 development hardening | 34/34 fixture tổng hợp: HTTPS, role isolation, enrollment TTL/atomicity, restart, revoke, migration copy/rollback và CLI redaction. |
| Hồi quy mã nguồn | 268/268 test sản phẩm + 16/7/11 CentralLab = 302/302; build sạch. |
| USB vật lý và Windows Sandbox | Người vận hành chọn hai PNG test; mẫu hợp lệ được dựng lại sau Defender, mẫu giả bị chặn. Người vận hành xác nhận thấy ảnh, đóng Sandbox và UI audit khớp lịch sử. Profile ứng dụng chỉ ánh xạ một thư mục read-only, network và clipboard Disable. Thử runtime từ chối tạo tệp, không có adapter non-loopback hoạt động/tuyến IPv4 mặc định đạt theo phép thử. |
| Portable demo package | App/Worker/CentralLab self-contained; kiểm toàn bộ file hash, ZIP tái lập, CentralLab chạy độc lập 34/34, App startup và đóng mềm. Người vận hành xác nhận chạy lại physical USB/WSB trên tài khoản Windows độc lập quyền thường; profile đã có dữ liệu từ lượt trước, không phải clean profile trắng. |

## Quyết định và giới hạn

- GO cho mục tiêu demo; không phải phát hành production. CentralLab demo giả lập là thành phần riêng, không phải dịch vụ điều khiển endpoint triển khai thật.
- Không tuyên bố đã nghiệm thu hoàn toàn clean profile, clipboard runtime hai chiều, mở lại, xuất PDF trong lượt demo này, hoặc Windows Service/ACL/chứng chỉ thực, khôi phục trước revoke, Tailscale/chính sách từ xa.
- Không công bố thông tin xác thực, dữ liệu lab, log riêng, mã phiên, package binary hoặc đường dẫn cá nhân. Bản ZIP và biên bản đầy đủ lưu offline.
- Tài liệu công khai không bao gồm metadata riêng của phiên nghiệm thu; SHA của commit công khai có thể khác bản package nội bộ vì tài liệu đã được ẩn thông tin.

Tham chiếu: [Q4](../handoffs/task10-central-lab.md#q4), [Q5.0](../handoffs/task10-q50.md), [README CentralLab](../../tools/CentralLab/README.md).
