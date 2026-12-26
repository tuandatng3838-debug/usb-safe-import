# CentralLab · Bảng theo dõi USB chỉ đọc

Chạy từ thư mục gốc worktree với PowerShell 7 và .NET 8 SDK. Trên máy lab thiếu manifest workload, đặt biến cho phiên PowerShell này trước khi build.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet run --project tools/CentralLab -c Release -- --test
dotnet run --project tools/CentralLab -c Release --no-build
```

Kiểm tra 12 dòng PASS và mã thoát 0. Demo tự chuyển qua năm ảnh chụp trạng thái theo đồng hồ UTC giả. Ở mốc 00:02:00, A quá hạn heartbeat 90 giây, B còn online. Ảnh thứ ba chưa có dòng rút USB A; hàng đợi A in ra `Hàng đợi A trước khi gửi: 1 bản ghi chờ`, rồi `Hàng đợi A sau khi mất ACK: 1 bản ghi chờ`, rồi `Hàng đợi A sau khi gửi lại: 0 bản ghi chờ`. Lần gửi đầu được API chấp nhận (204) nhưng ACK không về Agent nên bản ghi vẫn chờ; lần gửi lại nhận 204 và hàng đợi rỗng. Hai ảnh sau (gửi bù sau mất ACK, kết nối lại) đều có đúng một dòng rút USB A #2, không nhân đôi. Lúc này thời điểm liên hệ của A vẫn là 00:00:30. Chỉ khi heartbeat đến, A mới chuyển lại online. Máy B vẫn ghi nhận USB B, quyết định deny và audit failed. Trạng thái gắn vật lý do Agent báo độc lập với quyết định cho phép dùng USB.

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

Hai Agent và API trao đổi tuần tự trong một tiến trình bằng HttpMessageHandler; hàng đợi chỉ có một người ghi. Danh tính và dữ liệu đều giả lập. API, thông tin đăng ký và lịch sử chỉ nằm trong RAM cho đến khi thoát. Demo mô phỏng Agent khởi động lại bằng cách dựng lại hàng đợi từ các tệp giả trong thư mục fixture tạm, trong cùng một lần chạy và API vẫn còn trong bộ nhớ; thư mục tạm bị xoá khi thoát. Demo chạy lại từ đầu mỗi lần. Không mở cổng, đọc USB thật hoặc gọi Helper.

Giai đoạn 4 còn cần hai máy thật, xác thực API qua HTTPS và cấp/thu hồi danh tính thật, đối chiếu USB A/B với audit tại nguồn, kiểm tra hàng đợi bền qua restart, mất mạng và khả năng nhập cục bộ. Việc dựng lại hàng đợi trong demo không kiểm chứng triển khai máy/tiến trình thật hay restart server bền. Task 6 E02–E04 tạm hoãn. Phần Explorer chưa qua nghiệm thu. Subnet router, quyền mạng và điều khiển chính sách từ xa thuộc các mốc sau.
