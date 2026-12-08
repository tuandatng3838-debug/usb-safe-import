# Phiếu nghiệm thu Helper và chế độ hạn chế Explorer

Các ca dưới đây đang chờ thực hiện. Dùng mã phiên, mẫu bằng chứng và đường phục hồi trong [hướng dẫn lab](Endpoint-Lab.md). Ghi phiên bản Helper, phiên bản chính sách, loại tài khoản và người quan sát. Dùng tài khoản lab, che định danh cá nhân trong bản chia sẻ.

## Task 5 · Xác nhận ngay trong Helper

Đầu tiên chạy với backend giả lập. Ghi số lần backend thực hiện thay đổi trước và sau từng ca. Chỉ chuyển ca cho phép ghi sang máy lab sau khi các ca từ chối đều có số lần thay đổi bằng 0.

| Ca | Thao tác thử | Điều kiện đạt |
|---|---|---|
| H01 | Quản trị viên nâng quyền cùng tài khoản, xác nhận Windows Hello và mật khẩu ứng dụng cho một thay đổi cụ thể | Ghi đúng SID quản trị trong log hạn chế, mục tiêu, baseline và kết quả xác minh thực tế. Một giao dịch thành công đúng một lần. |
| H02 | Tài khoản thường nhập thông tin của quản trị viên khác ở UAC | Helper giữ thao tác chờ hoặc từ chối cho tới khi cả hai bước được ràng buộc với đúng danh tính phê duyệt. Một kết quả Hello Verified đơn lẻ chưa đủ bằng chứng về SID. |
| H03 | Hủy UAC hoặc Hello, thử Hello chưa cấu hình, nhập sai mật khẩu ứng dụng | Từng trường hợp đều kết thúc trước bước ghi. Có lý do và mã tra cứu. |
| H04 | Với backend giả lập, gửi yêu cầu sai kiểu, gọi trực tiếp khi thiếu xác nhận, dùng lại yêu cầu đã hoàn tất, đổi mục tiêu hoặc baseline sau xác nhận | Từ chối từng ca, giữ nguyên cấu hình và thiết bị thiết yếu. Tài khoản thường không sửa được binary, cấu hình, baseline hoặc nhật ký phục hồi. |
| H05 | Ngắt giao dịch giả lập sau lần ghi đầu tiên rồi khởi động lại | Nhật ký bền vững cho biết phần nào đã đổi. Hoàn tác đúng trạng thái trước giao dịch, gồm cả giá trị vốn chưa tồn tại. Lần thử hoàn tác thứ hai giữ trạng thái nhất quán. |
| H06 | Mô phỏng thay đổi từ quản trị tập trung giữa lúc áp và hoàn tác, sau đó mô phỏng lỗi hoàn tác | Giữ giá trị bên ngoài giao dịch, ghi mục xung đột hoặc chưa khôi phục. Hạ tầng đối chiếu từng mục rồi thực hiện quy trình phục hồi độc lập trên máy lab. |

## Task 6 · Quyền đọc theo danh tính

Hạ tầng ghi edition/build, giấy phép và chính sách hỗ trợ phân biệt người dùng với tài khoản dịch vụ. Chuẩn bị một USB lưu trữ, một tệp vô hại có SHA-256 đã biết và hai danh tính lab. Thực hiện E01 và E02 trong cùng lần gắn USB và cùng phiên bản chính sách.

| Ca | Thao tác thử | Điều kiện đạt |
|---|---|---|
| E01 | Tài khoản thường mở hoặc sao chép tệp qua Explorer | Windows từ chối đọc. Bằng chứng liên kết kết quả với đúng tài khoản, volume, tệp và chính sách có hiệu lực. |
| E02 | Người dùng chọn chính tệp đó qua danh sách do dịch vụ nhập cung cấp | Dịch vụ xác minh người gọi, đọc dưới danh tính riêng và tạo snapshot có SHA-256 khớp mẫu. Worker chỉ nhận snapshot giới hạn. |
| E03 | Thử mã tệp của phiên đã đóng, mã của người dùng khác, rút USB trong lúc đọc và yêu cầu vượt quota bằng bộ mẫu kiểm soát | Từng ca kết thúc có lý do, không công bố đầu ra dở, không tái sử dụng phiên cũ sau khi cắm lại. |
| E04 | Hoàn tác chính sách thử và lặp lại phép đọc chuẩn | Hạ tầng xác minh trạng thái ban đầu được phục hồi. QA lưu bằng chứng trước/sau và đối chiếu với E01, E02. |

QA ghi “chưa hỗ trợ trên cấu hình đã thử” nếu thiếu cơ chế hoặc giấy phép. Khi thiếu kết quả trực tiếp, ghi “chờ thử”. Quyết định cho phép Helper và quyết định mở chế độ hạn chế Explorer được ký riêng.
