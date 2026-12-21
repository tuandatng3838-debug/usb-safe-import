# USB Guard

Demo WinForms dùng SDK .NET 8.0.428. Có thể chạy luồng PNG ba bước với USB mô phỏng. Mục **Quản lý USB** hiển thị thiết bị Windows và quyết định của ứng dụng.

## Build và chạy

Chạy từ thư mục gốc của mã nguồn trên Windows.

```powershell
pwsh -NoProfile -File tools/Run.ps1 verify
dotnet run --project UsbGuard/UsbGuard.csproj -c Release --no-build
```

Trình chạy test cục bộ cần PowerShell 7.3 trở lên. Lần đầu chạy toàn bộ suite và lưu các lớp test PASS vào `TestResults/affected-tests/pass-cache.json`. Các lần sau đối chiếu SHA-256 của mã nguồn, phụ thuộc bắc cầu, cấu hình và dependency đã restore, rồi chỉ chạy những lớp test chưa có PASS hợp lệ. Thư mục cache và artifacts được Git bỏ qua.

```powershell
pwsh -NoProfile -File tools/Run.ps1 build
pwsh -NoProfile -File tools/Run.ps1 test
pwsh -NoProfile -File tools/Run.ps1 plan
pwsh -NoProfile -File tools/Run.ps1 full
```

`verify` build Release rồi chạy test bị ảnh hưởng; `build` chỉ build app; `test` chỉ chạy test bị ảnh hưởng; `plan` xem lựa chọn mà không chạy test; `full` build Release và chạy lại toàn suite khi chuẩn bị merge trên GitHub. Trong quá trình phát triển, dùng `test` hoặc `verify`; nếu mọi kết quả PASS mất hiệu lực, phạm vi test bị ảnh hưởng có thể bao gồm toàn suite. CI vẫn chạy toàn suite.

Giữ nguyên thư mục `Worker` nằm cạnh chương trình khi sao chép hoặc phát hành bản build. Windows Sandbox cần khả dụng trên máy demo để dùng nút mở.

## Yêu cầu máy demo

| Yêu cầu | Ghi chú |
| --- | --- |
| Windows 10 bản 2004 (build 19041) trở lên, x64 | Chưa kiểm chứng trên ARM64. |
| .NET 8 Desktop Runtime x64 | Đã kèm sẵn trong ZIP self-contained cho cả ứng dụng và Worker. ZIP `UsbGuard-win-x64.zip` yêu cầu cài runtime riêng. |
| Windows Sandbox | Chỉ có trên Windows Pro, Enterprise, Education. Bật bằng Windows Features và bật ảo hóa trong BIOS. Không có Sandbox thì nút mở tệp bị khóa, còn kiểm tra tệp, lịch sử và báo cáo PDF vẫn dùng được. |
| Microsoft Defender | Cần để quét. Máy dùng antivirus khác hoặc đã gỡ Defender sẽ cho kết quả Không thể mở. |
| Tài khoản thường | Không cần quyền Administrator. |

Khi mở, ứng dụng hiện banner nếu có mục chưa đạt. Xem cả sáu nhóm kiểm tra qua **Cài đặt → Kiểm tra môi trường**.

Dùng gói `UsbGuard-win-x64-self-contained.zip` từ CI trên Windows Home hoặc Pro x64. Giải nén toàn bộ vào một thư mục, giữ thư mục `Worker` cạnh `UsbGuard.exe` rồi chạy `UsbGuard.exe` bằng tài khoản thường. [Tải và chạy bản demo](../README.md#tải-và-chạy-bản-demo)

## Thử demo

PNG mẫu phải qua engine quy tắc và Microsoft Defender trước khi Worker xử lý. Ứng dụng yêu cầu Defender xác nhận đúng bản sao quét. Khi Defender thiếu quyền, hết thời gian hoặc không trả xác nhận đọc được, tệp sẽ có trạng thái **Không thể mở** và lý do được lưu trong **Lịch sử demo**. Phản hồi quét bằng tiếng Anh đã được kiểm chứng trên Windows 11 Enterprise.

1. Trong **Nhập tệp an toàn**, chọn **Chỉ dùng lần này** ở mục **USB mô phỏng**.
2. Giữ `gold-circle.png` và `text-fake.png` được chọn rồi bấm **Kiểm tra tệp**. Có thể chọn thêm `green-square.png`. Để diễn tập rút ổ, chọn **Mô phỏng rút USB** rồi cắm lại để bắt đầu phiên mới.
3. Kiểm tra `gold-circle.png` có nhãn **Có thể mở** và `text-fake.png` có nhãn **Không thể mở** vì sai chữ ký PNG. Bấm **Mở 1 tệp** để gửi yêu cầu mở ảnh dựng lại trong Windows Sandbox.
4. Xem nguồn **USB mô phỏng**, phiên gắn, quyết định, kết quả và SHA-256 trong **Lịch sử demo**. Khi xem xong, đóng toàn bộ cửa sổ Windows Sandbox rồi chọn **Xác nhận Sandbox đã đóng** trong ứng dụng.

Trong USB mô phỏng, có thể chọn thêm `raster-sample.pdf`, `plain-sample.docx`, `values-sample.xlsx` và `text-slide.pptx`. Với PDF, mở tab tương ứng trong Windows Sandbox rồi bấm **Open in the Sandbox viewer**. Microsoft Edge hiển thị hai trang dựng lại khi guest tắt mạng. Các tab Office dùng ô chỉ đọc của trình xem tích hợp để hiển thị đoạn văn DOCX, bốn giá trị ô XLSX và văn bản từ hai hộp trên slide PPTX.

Khi Windows Sandbox không khởi chạy được, kết quả kiểm tra vẫn được lưu để thử mở lại. Lịch sử ghi **Đã yêu cầu mở** khi Windows nhận yêu cầu khởi chạy. Kiểm tra bằng mắt để xác nhận ảnh thực sự hiện trong cửa sổ Sandbox.

Trong lab, có thể chọn USB Windows ở bước chọn ổ. Với ổ lạ, chọn **Chỉ dùng lần này**, hoặc **Ghi nhớ** khi ổ có định danh ổn định. Ứng dụng chỉ liệt kê tệp trong thư mục gốc và chỉ tái tạo PNG thuộc bộ mẫu đã ghim. Dùng [phiếu Endpoint Lab](../docs/Endpoint-Lab.md) để nghiệm thu cắm/rút, đối chứng A/B và chính sách Windows.

VirusTotal mặc định tắt, kể cả khi đã có API key từ trước. Để bật, chọn **Tra cứu SHA-256 bằng VirusTotal** trong **Cài đặt** rồi lưu. Từ lượt kiểm tra tiếp theo, ứng dụng chỉ gửi SHA-256 đến API tra cứu báo cáo sau khi tệp qua các engine bắt buộc. Báo cáo đánh dấu tệp đáng ngờ hoặc độc hại sẽ chặn tệp. Trạng thái chưa có báo cáo, lỗi hoặc hết thời gian được lưu riêng trong lịch sử.

## Kiểm tra nhật ký demo

Trong **Lịch sử demo**, chọn **Kiểm tra nhật ký** để kiểm tra chuỗi SHA-256 và đối chiếu các phiên, quyết định từng tệp và trạng thái yêu cầu mở với bản ghi SQLite. Bản ghi cũ được đưa vào chuỗi tại thời điểm nâng cấp, với dấu nhận diện riêng và thời điểm gốc được giữ trong dữ liệu.

Kiểm tra xác minh các bản ghi và liên kết hiện có trong cơ sở dữ liệu. Cần điểm kiểm tra được giữ độc lập để phát hiện việc xóa đồng thời phần cuối chuỗi và các bản ghi nguồn tương ứng, hoặc ghi lại toàn bộ chuỗi.

Để lưu báo cáo, chọn một dòng trong **Lịch sử demo** rồi bấm **Xuất báo cáo PDF**. PDF chứa toàn bộ kết quả của phiên được chọn, gồm nguồn và thời gian phiên, phiên bản ứng dụng đã ghi, quyết định và SHA-256 của từng mẫu, lý do xử lý và trạng thái Windows Sandbox. Ứng dụng kiểm tra chuỗi audit và đọc dữ liệu báo cáo trong cùng một snapshot SQLite. Báo cáo phiên cũ hiển thị rõ khi chưa có phiên bản ứng dụng trong dữ liệu gốc.

## Phạm vi và dữ liệu

Ứng dụng đọc bảy mẫu nhúng ghim bằng SHA-256. Với PNG, máy chủ đối chiếu số byte và các hash ghim của điểm ảnh cùng đầu ra. Với PDF, Worker nhận tối đa 128 KiB, kiểm hai trang mẫu rồi chuyển pixel RGB của từng trang. Máy chủ dựng PDF mới từ ảnh, giữ kích thước trang và nội dung nhìn thấy. Văn bản trong ảnh không thể chọn. Với DOCX, Worker giới hạn gói 64 KiB và chỉ nhận cấu trúc đoạn văn bản đơn giản. Ứng dụng dựng gói WordprocessingML mới từ văn bản đã kiểm tra rồi đối chiếu SHA-256 và chuỗi audit khi mở lại tài liệu. Trình xem tích hợp chỉ hiển thị các đoạn văn bản thuộc mẫu DOCX đã ghim. Với XLSX, Worker chỉ nhận một trang tính mẫu và giữ riêng kiểu văn bản với kiểu số. Ứng dụng dựng một workbook mới chỉ từ các giá trị ô đã kiểm tra. Với PPTX, Worker chỉ trả nội dung hai hộp văn bản trên một slide mẫu. Ứng dụng chèn văn bản đã kiểm tra vào mẫu slide nhúng. PDF dùng Microsoft Edge trong guest. XLSX và PPTX dùng trình xem tích hợp theo phạm vi nội dung mẫu.

Dữ liệu demo lưu trong `%LocalAppData%\UsbGuard\Demo` và `usbguard.db`. Mỗi yêu cầu mở chỉ chia sẻ thư mục dữ liệu riêng `%UserProfile%\UsbSafeImportViews\<mã lượt mở>\files`. Tệp `view.wsb` nằm ngoài thư mục được chia sẻ. Cấu hình Windows Sandbox tắt mạng và clipboard, đồng thời gắn thư mục ở chế độ chỉ đọc.

## Kết quả thử trên Windows 11 Enterprise

Ngày 08/12/2026, bản Release với hotfix a23d000 hiển thị đúng hai ảnh trong Windows Sandbox 0.8.114.0. Tệp giả bị từ chối. Phép thử trong guest xác nhận có đúng hai ảnh trong thư mục được chia sẻ, thao tác ghi bị từ chối và không có tuyến IPv4 mặc định. Cấu hình đặt ClipboardRedirection thành Disable, còn ca sao chép giữa guest và host chưa chạy. Khi đã có một phiên Sandbox, ứng dụng giữ kết quả và chờ xác nhận đóng phiên. Sau khi đóng phiên cũ, nút mở hoạt động lại.

Nghiệm thu USB vật lý và Group Policy vẫn đang chờ. Smoke Worker AppContainer trên Windows ngày 09/12/2026 đạt các kiểm tra mẫu ghim và quyền đọc tệp. Listener không nhận kết nối từ Worker cô lập trong thời hạn quan sát. [Kết quả và lệnh kiểm tra Worker](../docs/Worker-AppContainer-Lab.md)

[Xem hướng dẫn bàn giao demo](../docs/Ban-Giao-Demo.md).
