# Bàn giao demo USB Safe Import

Ứng viên Windows x64 trên nhánh `integration/usb-safe-import-demo` dùng luồng PNG ba bước. Xem SHA, kiểm thử CI và các ca đã có bằng chứng trong [PR tích hợp](https://github.com/tuandatng3838-debug/usb-safe-import/pull/11). Các số liệu của ứng viên `5ac8b72` trong bảng bên dưới là bằng chứng lịch sử.

## Chạy demo và lưu bằng chứng

1. Giải nén toàn bộ gói ứng dụng vào một thư mục. Giữ thư mục `Worker` cạnh `UsbGuard.exe`. Máy chạy cần .NET 8 Desktop Runtime x64. Dùng tài khoản thường để mở ứng dụng. Kiểm tra Microsoft Defender và Windows Sandbox trên máy demo trước khi trình diễn.
2. Vào **Nhập tệp an toàn**, chọn **USB mô phỏng**, rồi **Chỉ dùng lần này**. Giữ `gold-circle.png` và `text-fake.png` được chọn rồi bấm **Kiểm tra tệp**. Đối chiếu hai kết quả, gồm lý do chữ ký PNG sai tại tệp giả.
3. Bấm **Mở 1 tệp**. Trong Windows Sandbox, đối chiếu ảnh hiển thị. Mở thư mục **Clean** để xác nhận chỉ có PNG đã dựng lại, rồi thử tạo thư mục để kiểm quyền ghi. Với ca tài liệu tùy chọn, chọn thêm `raster-sample.pdf` hoặc `plain-sample.docx` ở bước 2. Với PDF, xác nhận Edge hiển thị đủ hai trang. Với DOCX, xác nhận tab trong Sandbox hiển thị hai đoạn tiếng Việt đã tái tạo.
4. Chụp trạng thái ứng dụng và kết quả quan sát trong guest. Sau khi đóng Windows Sandbox, bấm **Xác nhận Sandbox đã đóng**. Nếu lần mở lỗi, giữ mã phiên và thử lại sau khi Sandbox khả dụng.
5. Trong **Lịch sử demo**, bấm **Kiểm tra nhật ký**. Chọn một dòng của phiên vừa chạy và bấm **Xuất báo cáo PDF**. Đối chiếu nguồn, phiên gắn, quyết định thiết bị, tên tệp, kết quả engine, hash và phiên bản ứng dụng với phiên đã chọn.

Để dựng lại từ mã nguồn, chạy lệnh ở thư mục gốc bằng SDK đã ghim trong `global.json`.

```powershell
dotnet --version
dotnet build UsbGuard/UsbGuard.csproj -c Release
dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release
dotnet publish UsbGuard/UsbGuard.csproj -c Release -r win-x64 --self-contained false
```

## Mốc nghiệm thu

| Ca | Bằng chứng hiện có | Bằng chứng còn cần |
| --- | --- | --- |
| Build, test, publish | Windows 11 Enterprise build 26100, SDK 8.0.428. Từ bản sao chỉ chứa tệp đã commit, build Release đạt 0 lỗi và 0 cảnh báo, 125/125 kiểm thử qua. Gói ứng dụng chứa đủ Worker x64. | Ghi lại phiên bản ứng dụng và môi trường trên máy nghiệm thu. |
| Nhập mẫu, Defender và báo cáo | Bản publish chạy với Defender thật ở phiên `9ee18d77ace3436eafb535d0db9b7110`. Sáu đầu ra đã đối chiếu với audit. Tệp giả PNG bị loại. Đã mở lại cấu trúc PDF và Office ở host bằng công cụ độc lập. | Lưu PDF của lần trình diễn và đối chiếu với phiên trên máy nghiệm thu. |
| Sandbox chạy và lỗi | Hai PNG đã hiển thị trên bản thử trước với Windows Sandbox 0.8.114.0. Hồ sơ nhóm hiện tại tắt mạng và clipboard, ánh xạ chỉ đọc. | Chạy nhóm sáu đầu ra trên bản này. Xem trực tiếp PNG và từng định dạng tài liệu. Thử mở khi có phiên Sandbox khác hoặc khi Sandbox không khả dụng, rồi xác nhận có thể thử lại. Kiểm clipboard hai chiều và thử ghi trực tiếp với hồ sơ do ứng dụng tạo. |
| USB vật lý và ứng dụng | Có ca tự động cho quyết định chính sách và nhận diện theo phiên gắn. | Dùng USB A được duyệt và USB B chưa duyệt. Với app bật, thử USB quen sau khởi động lại, quyền chỉ dùng lần này, tệp hợp lệ và tệp giả, rút/cắm lại lúc đang nhập. Với app tắt, ghi kết quả truy cập dưới tài khoản thường. |
| Group Policy và hoàn tác | Có hướng dẫn và tiêu chí xác minh trên máy Windows lab. | Ghi chính sách hiệu lực và cấu hình ban đầu. Thử USB mới, đã cài và đang gắn. Thử đọc khi Windows cấp volume. Hoàn tác rồi xác nhận lại cả A, B và thiết bị nhập liệu thiết yếu. |
| Helper và chế độ hạn chế Explorer | Có phiếu thử giả lập và ca tích hợp theo tài khoản. | Chạy ca xác minh Helper tại máy đích. Trong cùng lần gắn, thử tài khoản thường đọc qua Explorer và danh tính dịch vụ nhập đúng tệp. Ghi edition, giấy phép, chính sách và kết quả hoàn tác. |
| Khả năng sử dụng và video | Có hướng dẫn chạy demo từng bước. | Thử bàn phím và hiển thị 100%/150%. Ghi kết quả của ba người dùng. Quay video thao tác thực tế sau khi có môi trường phù hợp. |

Với mỗi ca thủ công, ghi mã ca và mã phiên, commit, Windows build, phiên bản Windows Sandbox, phiên bản chính sách, loại tài khoản, USB A/B, thời gian, kết quả quan sát và người xác nhận. Trên máy hiện tại bộ lưu trữ được ghi nhận là NVMe. Các ca cần USB và chính sách chờ máy lab cùng bộ USB thử.

## Hoàn tác trong lab

Dùng bản sao cấu hình ban đầu và đường quản trị dự phòng đã kiểm tra trước khi áp chính sách. Sau hoàn tác, đối chiếu chính sách hiệu lực, thử đọc lại cả hai USB và xác nhận bàn phím hoặc chuột thiết yếu vẫn dùng được. Nếu có cấu hình do domain hoặc MDM thay đổi trong thời gian thử, chuyển việc xử lý xung đột cho người quản trị phụ trách. [Quy trình Group Policy và Windows Sandbox](Endpoint-Lab.md) · [Phiếu thử Helper và Explorer](Helper-Explorer-Lab.md)

## Mã nguồn và hướng dẫn chi tiết

- [Hướng dẫn ứng dụng và lịch sử demo](../UsbGuard/README.md)
- [Kế hoạch demo ngày 14/12/2026](superpowers/plans/2026-12-14-usb-safe-import-demo.md)
- [Phép thử Worker AppContainer](Worker-AppContainer-Lab.md)
- [Kế hoạch và tiêu chí nghiệm thu](USB_Safe_Import_Ke_Hoach_Cuoi.md)
