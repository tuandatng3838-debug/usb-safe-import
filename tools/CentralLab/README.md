# CentralLab · Bảng theo dõi USB chỉ đọc

Chạy từ thư mục gốc worktree với PowerShell 7 và .NET 8 SDK. Trên máy lab thiếu manifest workload, đặt biến cho phiên PowerShell này trước khi build.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet run --project tools/CentralLab -c Release -- --test
dotnet run --project tools/CentralLab -c Release --no-build
```

Kiểm tra 16 dòng PASS và mã thoát 0. 12 nhóm đầu giữ các ca MVP và Q1. Bốn nhóm Q2 kiểm tra lịch sử sau restart, mất ACK, xung đột ID và phiên USB cùng heartbeat. Demo có năm ảnh trạng thái theo đồng hồ UTC giả.

## Q2 · Đối chiếu sau khởi động lại

1. Đối chiếu hai PID. Tiến trình ghi đã thoát khi tiến trình đọc mở lại SQLite và hàng đợi. Trước khi gửi lại, A đã có hai sự kiện phiên 7, B có một sự kiện phiên 8. Cả hai máy đều dùng ID 1.
2. Hàng đợi A lần lượt còn 1 trước khi gửi, 1 sau mất ACK, 1 khi mở lại và 0 sau khi nhận 204. Ở mỗi ảnh cuối chỉ có một dòng rút USB A #2.
3. Gửi dữ liệu khác cho A #2 nhận 409. Bản xung đột vẫn chờ riêng, lịch sử gốc giữ nguyên. B vẫn online, USB B gắn với deny và audit failed.
4. Lúc 00:02:00, A vẫn offline sau gửi bù. Lần liên hệ cuối là 00:00:30Z. Heartbeat mới đưa A về online lúc 00:02:00Z. USB A đã rút, cả hai sự kiện vẫn còn.


Ca đầu Q2 thử mở lại kho bị thiếu hoặc hỏng và ép SQLite từ chối ghi. Kỳ vọng HTTP 503 khi ghi thất bại. Bản ghi vẫn chờ và lịch sử vẫn trống cả trước lẫn sau khi mở lại. Ca này cũng kiểm tra quyền truy cập và mở lại kho lúc 00:02:30 để xác nhận B chuyển offline đúng 90 giây kể từ heartbeat cuối.

SQLite dùng một dòng sự kiện với khoá chính ghép theo máy và eventId để lưu cả lịch sử và dấu gửi trùng. API trả 204 sau khi giao dịch hoàn tất. Lỗi ghi giữ bản chờ. Khi mở lại, API nạp lịch sử, dựng lại phiên USB, đọc thời điểm heartbeat và chính sách cuối, rồi tính trạng thái theo giờ UTC giả của lần mở. Thông tin đăng ký đã dùng và trạng thái thu hồi tồn tại qua restart. API lưu giá trị băm của thông tin xác thực Agent giả lập.

## Quyền và dữ liệu v1

| Danh tính giả | Thao tác được phép |
| --- | --- |
| Máy chưa đăng ký | POST /v1/enroll với mã dùng một lần đúng máy, không kèm Authorization |
| Agent A hoặc B | POST /v1/machines/{machine}/heartbeat và /events của chính máy đó |
| Người xem | GET /v1/fleet để xem hai máy, thời điểm liên hệ, chính sách, USB và lịch sử |
| Bộ mô phỏng cục bộ | Điều khiển đồng hồ, thu hồi quyền Agent trong kiểm thử |

Agent gửi heartbeat mỗi 30 giây. Chưa từng gửi là never-seen. Từ 90 giây trở đi là offline. Mỗi heartbeat báo phiên bản chính sách 1 hoặc 2 và trạng thái applied hoặc pending. Dashboard chỉ phản ánh báo cáo cuối cùng. API từ chối ghi chính sách.

POST /v1/machines/A/events nhận một bản ghi JSON như sau.

```json
{"machine":"A","usb":"A","session":7,"eventId":1,"occurredUtc":"2030-01-01T00:00:30Z","kind":"attach","decision":"allow","audit":"ok","policyVersion":1}
```

Máy và USB mang nhãn A hoặc B. Phiên và ID là số nguyên dương 32 bit. Mốc UTC đến giây phải nằm trong quá khứ hoặc hiện tại của đồng hồ lab. Quyết định khi gắn là allow hoặc deny, khi rút là none. Kết quả audit là ok hoặc failed. Mỗi sự kiện lưu phiên bản chính sách lúc phát sinh. Mẫu chỉ dùng các trường trên, loại bỏ yêu cầu chứa nội dung tệp, đường dẫn hay thông tin thừa.

Mã truy vết là cặp máy và eventId. Gửi lại cùng bản ghi trả 204, đổi dữ liệu cùng mã trả 409. Lịch sử xếp theo occurredUtc rồi eventId tăng dần. Agent tăng ID theo thứ tự phát sinh trong cùng giây và dùng phiên riêng mỗi lần gắn. Chỉ sự kiện rút khớp phiên mới đóng lần gắn tương ứng. Gửi bù giữ nguyên thời điểm heartbeat. Agent giao ít nhất một lần; chỉ HTTP 204 mới cho phép xoá bản ghi khỏi hàng đợi, còn 401/403/409 hoặc thiếu ACK đều giữ bản ghi chờ. Hàng đợi không lưu thông tin xác thực.

## Giới hạn nghiệm thu

Hai Agent và API giả lập trao đổi tuần tự trong từng tiến trình. Mỗi lần chạy tạo thư mục tạm riêng và dọn sau demo. Chỉ một tiến trình sử dụng kho dữ liệu lab tại mỗi thời điểm. Bộ kiểm tra Q1 dùng API trong RAM. Q2 dùng tệp SQLite cục bộ và hàng đợi trên đĩa. Lab không mở cổng, đọc USB thật hay gọi Helper.

Giai đoạn 4 còn cần hai máy thật, xác thực API qua HTTPS và cấp/thu hồi danh tính thật, đối chiếu USB A/B với audit tại nguồn, kiểm tra hàng đợi bền qua restart, mất mạng và khả năng nhập cục bộ. Task 6 E02–E04 tạm hoãn. Phần Explorer chưa qua nghiệm thu. Subnet router, quyền mạng và điều khiển chính sách từ xa thuộc các mốc sau.
