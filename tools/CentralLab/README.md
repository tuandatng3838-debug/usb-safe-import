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

## Q3 · HTTP trên cùng máy

Từ gốc worktree, dùng PowerShell 7, SDK .NET 8 và runtime ASP.NET Core 8. Mỗi lệnh tạo lab riêng với dữ liệu USB giả. Trong môi trường thiếu manifest, dùng biến phiên ở đầu trang.

```powershell
dotnet run --project tools/CentralLab -c Release -- --local-test
dotnet run --project tools/CentralLab -c Release --no-build -- --local
```

- **Kiểm tra tự động.** Lệnh đầu in hai PID khác nhau, 7 dòng PASS và thoát 0. Agent A/B gửi HTTP thật vào Kestrel trong tiến trình chính. Stdin/stdout chỉ điều khiển kịch bản và trả trạng thái. API kiểm tra chéo danh tính, tách quyền đọc, từ chối sai Host, sai xác thực và thao tác ngoài phạm vi.
- **Xem Dashboard.** Lệnh thứ hai in URL `http://127.0.0.1:<port>/dashboard`. Mở đúng URL đó trên máy này, dùng tài khoản giả `viewer` và mật khẩu giả `q3`. Kiểm tra A phiên 7, chính sách v1 applied, allow và audit ok. B phiên 8, v2 pending, deny và audit failed. Tải lại để đọc ảnh trạng thái mới.
- **Rút và dừng.** Enter lần đầu tạo detach A và thu hồi B. A hết USB, lịch sử A có đúng hai dòng. B giữ lịch sử, phiên và lần liên hệ cuối. Tải lại sau 90 giây để xem B offline trong khi A online. Enter lần hai dừng hai Agent, đóng API và xóa dữ liệu tạm. Khi còn ở bước đầu có thể nhấn Ctrl+C để dừng sớm.

### Hợp đồng và thời hạn lưu

Q3 giữ hợp đồng v1 bên dưới. Chỉ cấp mã đăng ký một lần cho A/B giả. Sau khi đăng ký, mỗi tiến trình giữ credential riêng trong RAM. SQLite lưu mã băm, trạng thái đã dùng, thu hồi, heartbeat cuối và sự kiện. Quyền xem giả dùng cho bản HTML qua Basic và GET fleet qua bearer. Trang chỉ đọc, không lưu cache hay đưa credential vào URL. Heartbeat 30 giây, offline khi thời gian kể từ heartbeat cuối đạt 90 giây. Rút thiết bị và gửi bù không cập nhật lần liên hệ.

Mỗi lần chạy dùng một cổng động IPv4 127.0.0.1, một thư mục tạm riêng chứa SQLite và hai hàng đợi. Lịch sử, danh tính và thu hồi tồn tại qua lúc đóng và mở lại API trong cùng lượt. Bản ghi hàng đợi được xóa sau 204. Lệnh test đóng listener, cho A xếp hàng khi mất kết nối, mở lại API trên cùng cổng và kho, cộng 90 giây vào đồng hồ API, gửi bù rồi gửi lại cùng sự kiện. B bị thu hồi vẫn nhận 401. A nhận 204, chỉ còn một dòng detach. Đây là lần mở lại máy chủ HTTP trong cùng tiến trình chính. Q2 kiểm tra riêng việc thoát tiến trình ghi SQLite.

Dữ liệu chỉ gồm trường v1 giả lập. Mỗi lượt giữ lịch sử đến khi kết thúc và dọn thư mục tạm trong finally. Nếu buộc tắt cả tiến trình, thư mục tạm có thể còn lại. Q3 chạy trên một máy, HTTP thuần, chỉ dùng credential mẫu và hai Agent giả. USB, audit và phiên bản chính sách đều do kịch bản tạo. Không đọc tệp người dùng, thiết bị thật, khóa hay mật khẩu thật.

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

Ở MVP/Q1/Q2, hai Agent và API giả lập trao đổi tuần tự trong từng tiến trình. Mỗi lần chạy tạo thư mục tạm riêng và dọn sau demo. Chỉ một tiến trình sử dụng kho dữ liệu lab tại mỗi thời điểm. Bộ kiểm tra Q1 dùng API trong RAM. Q2 dùng tệp SQLite cục bộ và hàng đợi trên đĩa. Các lệnh mô phỏng không mở cổng, đọc USB thật hay gọi Helper.

Giai đoạn 4 còn cần hai máy thật, xác thực API qua HTTPS và cấp/thu hồi danh tính thật, đối chiếu USB A/B với audit tại nguồn, kiểm tra hàng đợi bền qua restart, mất mạng và khả năng nhập cục bộ. Task 6 E02–E04 tạm hoãn. Phần Explorer chưa qua nghiệm thu. Subnet router, quyền mạng và điều khiển chính sách từ xa thuộc các mốc sau.

## Q4 · Hai Agent Windows chỉ quan sát

Từ gốc worktree, chạy PowerShell 7 trên máy build có SDK .NET 8. Chọn thư mục xuất riêng dưới hồ sơ người dùng lab. Guest cần .NET 8 và ASP.NET Core 8 x64. Chép đủ thư mục publish, gồm runtimes. Kiểm SHA-256 gói trên từng máy trước khi chạy.

```powershell
$env:MSBuildEnableWorkloadResolver = 'false'
dotnet run --project tools/CentralLab -c Release -- --q4-test
dotnet publish tools/CentralLab -c Release --no-restore --self-contained false -o "$env:LOCALAPPDATA\CentralLab-Q4\pub"
```

Trên Windows, mong đợi 6 PASS, exit 0. Thử HTTPS loopback, SQLite riêng, quyền A/B, viewer, khởi động lại Agent và gửi bù. Bài cuối dùng tín hiệu PnP giả và DPAPI của người chạy. Mỗi lượt tạo thư mục tạm và chứng chỉ riêng. Chỉ Windows chạy được bài DPAPI.

### Cấu hình một phiên lab

1. Tạo thư mục riêng dưới LocalAppData cho từng vai trò. Dùng mạng host-only đã duyệt. Chọn đúng IPv4 của adapter lab và cổng trên 1024. Chứng chỉ máy chủ tự ký ngắn hạn cần SAN IP khớp URL và EKU Server Authentication. Cấp qua kênh quản trị riêng. Đối chiếu SHA-256 của `server.cer` công khai trên mỗi guest với bản host. Agent dùng kho tin cậy riêng cho HTTP client, kiểm chuỗi và IP. Không cài root toàn máy.
2. Trên Windows host, `--q4-server <đường-dẫn/server.bin>` đọc JSON UTF-8 mã hóa DPAPI CurrentUser. Các trường gồm `address`, `port`, `tokenA`, `tokenB`, `viewerPassword`. Mỗi bí mật là 32 byte ngẫu nhiên độc lập, mã hóa hex 64 ký tự. Cùng thư mục có `server.pfx.bin` chứa byte PFX không mật khẩu đã bọc DPAPI CurrentUser. Giữ riêng cả thư mục cho host. Dùng lại đúng `monitor.db` khi khởi động lại. DB lưu digest Agent và trạng thái tiêu thụ, thu hồi. Dữ liệu Q4 dùng schema 2.
3. Mỗi guest đặt chứng chỉ công khai `server.cer` ngay cạnh `agent.json`. Nếu giải nén ứng dụng ở thư mục con `app`, đối chiếu SHA-256 rồi chép chứng chỉ ra thư mục chứa cấu hình. Từ thư mục cấu hình, chạy `.\app\CentralLab.exe --q4-probe https://<IP>:<port>/ .\server.cer` trước khi cấp danh tính. Agent đọc chứng chỉ theo đường dẫn cấu hình. Đối chiếu thumbprint, UTC, HTTP 204 và mã thoát 0. Nếu sai tên, sai trust, trễ giờ hoặc bị chặn, dừng tại bước này. Kiểm TCP riêng. Giữ nguyên firewall.
4. Sau khi cả hai probe đạt, chuyển đúng một mã cấp phát qua kênh riêng mỗi máy. Dưới tài khoản chạy Agent, lưu 64 byte UTF-8 của mã vào `enroll.bin` có DPAPI CurrentUser. Giữ mã trong bộ nhớ khi cấp, tránh tham số dòng lệnh và log. Máy A chỉ nhận mã A. B chỉ nhận mã B. Mỗi file cấu hình `agent.json` cùng thư mục với `server.cer` và `enroll.bin`. Dưới đây là mẫu giả, thay bằng URL và ID PnP đã duyệt tại guest.

```json
{"origin":"https://127.0.0.1:12345/","machine":"A","instanceId":"USB\\VID_1234&PID_ABCD\\SAMPLE123"}
```

5. Chạy `CentralLab.exe --q4-agent agent.json` dưới đúng tài khoản guest. Agent đổi mã một lần, giữ Bearer trong `credential.bin` bọc DPAPI và xóa `enroll.bin`. Nếu mất phản hồi lúc cấp và mã đã tiêu thụ, dừng để cấp lại trong phiên lab mới. Dashboard tại `/dashboard` dùng Basic viewer qua HTTPS tin cậy. GET `/v1/fleet` dùng Bearer của viewer. Chỉ đọc và tải lại để cập nhật. Probe `/health` công khai chỉ trả 204.
6. Đặt file `stop` cạnh cấu hình của từng tiến trình cần dừng, chờ thoát rồi bỏ đúng file đó trước khi chạy lại. Muốn thu hồi, dừng API, chạy `CentralLab.exe --q4-revoke <đường-dẫn/monitor.db> B` rồi mở lại API trên cùng DB. Kiểm tra 401. Không tái sử dụng danh tính đã thu hồi.

Agent thăm dò đúng instance ID mỗi giây. Một lần cắm và rút giữa hai mẫu có thể bị bỏ lỡ. Giữ từng trạng thái đủ lâu để đối chiếu audit. Mỗi Agent có một USB đã chọn. Nhãn A/B nằm trong lịch sử, ID thiết bị gốc nằm ở cấu hình guest. `monitor` v1 là chế độ quan sát. `observe` và `audit=ok` báo đã ghi bản ghi nguồn vào thư mục audit. Chưa đo quyết định của Helper hay nhật ký Windows Security. Không đọc nội dung USB. Khi restart, Agent gửi lại ID cuối kể cả khi đã ACK. Đối chiếu theo cặp máy và eventId.

Dữ liệu chỉ giữ trong lượt lab và qua các lần restart của lượt đó. Đóng tiến trình, xác nhận port đóng, giữ bằng chứng đã loại bỏ bí mật và dọn đúng thư mục phiên khi nghiệm thu xong. [Tiến độ và 5 ca nghiệm thu](../../docs/handoffs/task10-central-lab.md#q4).
