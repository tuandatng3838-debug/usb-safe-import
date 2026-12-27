# Task 10 — Q5.0 hardening thử nghiệm trên Windows

Q5.0 là ứng viên phát triển dùng fixture tổng hợp, kế thừa các chức năng Q4. Không phải triển khai thực tế. Tài liệu công khai không chứa định danh máy, đường dẫn local, mã phiên, endpoint lab hoặc thông tin xác thực thực tế.

## Kết quả trên Windows

| Lệnh từ gốc repository | Kết quả |
| --- | --- |
| dotnet build tools/CentralLab -c Release -p:NuGetAudit=false --verbosity quiet | Exit 0, 0 cảnh báo, 0 lỗi |
| dotnet run --project tools/CentralLab -c Release --no-build -- --test | 16 PASS, exit 0 |
| dotnet run --project tools/CentralLab -c Release --no-build -- --local-test | 7 PASS, exit 0 |
| dotnet run --project tools/CentralLab -c Release --no-build -- --q4-test | 11 PASS, exit 0 |

Tổng 34/34, dữ liệu giả trên Windows, SQLite và HTTPS loopback. Hồi quy ứng viên demo tích hợp có 268/268 test sản phẩm; tổng 302/302. Các lượt kiểm thử package sau đóng gói xác minh riêng CentralLab 34/34 và App startup. Không gộp số kiểm thử nhiều lượt thành số ca mới.

## Phạm vi P0 và phân quyền

- Viewer chỉ đọc Dashboard qua HTTPS Basic với PasswordHasher có salt; raw password và password hash không được dùng làm Bearer API. Agent không được xem Dashboard, viewer không gửi heartbeat.
- Mã enrollment riêng, ngẫu nhiên 32 byte, digest SHA-256, TTL 10 phút; SQLite tiêu thụ nguyên tử, thử 8 yêu cầu đồng thời chỉ một thành công, replay sau restart bị chặn. Agent dùng DPAPI CurrentUser trên Windows.
- Migration fixture trên bản sao v2 sang v3 bảo toàn định danh, history, ACK và trạng thái revoked; invalid event rollback. Live schema vẫn v2. Không chứng minh khôi phục bản sao trước revoke an toàn nếu không đối soát thu hồi độc lập.
- CLI lỗi chỉ in thông báo cố định; canary giả không xuất hiện ở stdout/stderr/response. External sink chưa được kiểm.
- TLS fixture dùng root riêng và temporary user-profile PFX; xác thực hostname/issuer giữ nguyên. Không suy rộng kết quả sang chứng chỉ hoặc dịch vụ thật.

## Giới hạn và bàn giao

Cần kiểm chứng thực tế Developer/Service/Operator, tài khoản Service, ACL toàn chuỗi binary/runtime, chứng chỉ thật/rotation, rate limit và quy trình khôi phục trước revoke. Tailscale và chính sách từ xa để sau demo. Không triển khai, không tự mở endpoint thật. Auto-review đã cho phép các lệnh test tổng hợp độc lập; không đảm bảo tác vụ quản trị thực tế được duyệt.

Trình tự đọc: [Q4](task10-central-lab.md#q4), [CentralLab](../../tools/CentralLab/README.md), [biên bản demo](../acceptance/task10-q4-q50.md). Phần Q5.0 được chủ dự án nghiệm thu ở phạm vi demo, không phải production.
