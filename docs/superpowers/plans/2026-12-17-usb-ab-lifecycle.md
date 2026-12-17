# Kế hoạch nghiệm thu vòng đời USB vật lý A/B

> Khi triển khai, dùng `superpowers:executing-plans` và đánh dấu từng bước sau khi có bằng chứng.

**Mục tiêu.** Chứng minh ứng dụng Windows nhận đúng hai USB, thu hồi quyền dùng một lần của ổ vừa rút và dừng phiên nhập bị gián đoạn trước khi công bố đầu ra dở.

**Cách thực hiện.** Chạy cùng ma trận trên ZIP đã phát hành và bản hậu demo có SIM-02. Chỉ sửa lỗi còn tái hiện trên bản hậu demo, qua luồng WinForms đang dùng `UsbMonitor`, `AttachmentSessions` và `DemoImport`.

**Máy lab cho ca A/B.** Laptop hiện tại chạy Windows 11 Enterprise, build `26100`. Cắm trực tiếp hai USB vật lý vào laptop. Dùng app WinForms, .NET SDK `8.0.428`, xUnit và SQLite.

**Đặc tả.** Ưu tiên 1, Task 3 và yêu cầu hủy nhập của Task 4 trong [Kế hoạch cuối](../../USB_Safe_Import_Ke_Hoach_Cuoi.md#bàn-giao-agent--năm-ưu-tiên-phát-triển). [Bàn giao hậu demo](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/docs/handoffs/post-demo.md) · [Bàn giao SIM-02](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/docs/handoffs/sim-02.md)

**Kết quả triển khai.** Theo dõi gói, SHA, test và các ca còn chờ trong [bàn giao nghiệm thu A/B](../../handoffs/usb-ab-lifecycle.md).

## Ràng buộc

- Dùng tài khoản thử quyền thường và dữ liệu ứng dụng riêng cho mỗi bản dựng. Giữ nguyên Group Policy, Registry policy, cấu hình Helper và các sửa đổi cục bộ trên `main`.
- Chỉ nhập PNG mẫu ghim SHA-256. Giữ nguyên quy trình quét, Worker cô lập và điều kiện công bố đầu ra.
- Ca A/B cần hai USB storage vật lý mà laptop nhận qua PnP. Ghi bằng chứng mô phỏng và xUnit riêng. Nghiệm thu Group Policy và hoàn tác thuộc Task 2.

## 1. Chuẩn bị hai bản dựng và thiết bị lab

- [x] Lấy ZIP self-contained từ release `demo-2026-12-15`, commit `9339bff7dacf639677bba573b77748be40343fd0`. Dùng `Get-FileHash -Algorithm SHA256` và chỉ chạy ZIP khớp `16D2A93DA00A9E4D684861C8A4B60C0CC1D8D4F5D10BD571163A5EF6A050435E`. [Bản phát hành](https://github.com/tuandatng3838-debug/usb-safe-import/releases/tag/demo-2026-12-15)
- [x] Dùng worktree hậu demo sạch tại `ffc493b9d7e173aa5b24bc909ebd1e2ef9ecb40f`. Ghi `git status --short --branch`, `git rev-parse HEAD` và `dotnet --version`. Từ gốc checkout, chạy `./tools/Publish-PortableDemo.ps1 -OutputDirectory publish-usb-ab-ffc493b` với thư mục đầu ra mới. Nén toàn bộ nội dung đầu ra thành ZIP, ghi SHA-256 của ZIP và đối chiếu phiên bản assembly trước khi chạy. [Quy trình đóng gói CI](https://github.com/tuandatng3838-debug/usb-safe-import/blob/ffc493b/.github/workflows/windows.yml)
- [x] Kiểm kê hai USB đang cắm trực tiếp. Dùng `Get-Disk` và CIM để ghi `BusType`, model, PnP instance ID, volume và ký tự ổ cho từng mẫu. Ghi Run ID, bản Windows và tài khoản thử. Dùng dữ liệu demo sạch để hai thiết bị bắt đầu ở trạng thái USB lạ.
- [x] Chép bản gốc `gold-circle.png` và `green-square.png` vào thư mục gốc của A, và `green-square.png` vào thư mục gốc của B. Đối chiếu SHA-256 sau khi chép bằng `Get-FileHash` với `UsbGuard/Core/DemoFixtureManifest.cs` ở snapshot hậu demo. Ghi kết quả hash theo ổ.

## 2. Chạy ma trận A/B trên từng bản dựng

Hai baseline dừng ở ca đối chứng nhập fixture vì lỗi FAT32 đã tái hiện. Các ô dưới ghi kết quả trên gói sửa lỗi `5143d22`. Chi tiết phạm vi từng lượt thử nằm trong handoff.

- [x] **Gắn đồng thời và mở app.** Gắn A và B trước khi mở app. Đối chiếu hai ổ trong UI với PnP và ký tự ổ. Chọn **Chỉ dùng lần này** cho từng ổ và xác nhận A có hai fixture còn B có một fixture. Nhập B thành công để làm đối chứng môi trường trước phép thử rút ổ.
- [x] **Rút A khi B vẫn gắn.** Ghi thời điểm Windows nhận sự kiện và trạng thái app. Xác nhận lựa chọn và quyền dùng một lần của A hết hiệu lực. Chuyển sang B và nhập fixture với quyền đã cấp trước đó. Đối chiếu phiên B với bản ghi đối chứng.
- [x] **Cắm lại A ở cùng cổng, rồi đổi cổng.** Mỗi lần cắm lại, kiểm tra quyền dùng một lần phải được cấp lại. Ghi mã phiên trước và sau từ lịch sử nhập hoặc báo cáo của lượt đối chứng. Nếu Windows cấp lại ký tự ổ cũ, ghi riêng kết quả đó. Nếu Windows cấp ký tự khác, để tình huống dùng lại ký tự ổ ở trạng thái **Chờ** trên lab và dùng `UsbDeviceSourceTests` làm bằng chứng tự động riêng.
- [x] **Rút A khi đang đọc.** Cấp quyền cho phiên A mới, chọn cả hai PNG và bắt đầu nhập. Lưu mốc sự kiện rút, trạng thái hủy trên UI và bằng chứng đọc snapshot chưa hoàn tất. So sánh `usbguard.db` và danh sách tệp trong `Demo/staging` và `Demo/published` dưới `%LocalAppData%\UsbGuard` trước và sau lượt thử. Đối chiếu lịch sử để xác nhận lần nhập gián đoạn không thêm phiên, dữ liệu staging hay đầu ra. Xác nhận B vẫn nhập được. Nếu chỉ thấy UI bận hoặc lượt nhập đã xong trước lúc rút, ghi ca vật lý **Chờ**. Dùng `UsbDetachWhileReadingSecondSnapshotDiscardsFirstStagedOutput` chứng minh riêng hành vi hủy giữa lúc đọc.

## 3. Xử lý lỗi và bàn giao

- [x] Đối chiếu kết quả theo từng SHA. Nếu lỗi chỉ xuất hiện ở ZIP phát hành, lưu kết quả của cả hai gói. Nếu lỗi còn tái hiện ở `ffc493b`, dùng `superpowers:systematic-debugging` để khoanh vùng quan sát PnP trong `UsbMonitor`, vòng đời phiên trong `AttachmentSessions` và `MainForm.Devices.cs`, hoặc hủy nhập trong `DemoImport`. Dùng `superpowers:test-driven-development` để bổ sung đúng ca hồi quy nếu test hiện có chưa bắt lỗi. Chạy ca lỗi trước bản vá, sửa ở điểm sở hữu hành vi rồi chạy lại. Giữ nguyên API hiện tại.
- [x] Trên snapshot hậu demo hoặc bản đã sửa, chạy kiểm tra dưới đây. Kỳ vọng các test lọc và toàn bộ test đạt, build Release thành công. Nếu gặp lại lỗi manifest MSB4242 đã ghi trong bàn giao SIM-02, chỉ dùng `MSBuildEnableWorkloadResolver=false` trong tiến trình kiểm tra và ghi riêng kết quả. Nếu có bản vá, tạo lại gói App + Worker và chạy lại ca lỗi cùng ca đối chứng B trên lab.

  ```powershell
  dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release --filter 'FullyQualifiedName~UsbDeviceSourceTests|FullyQualifiedName~UsbDetachWhileReadingSecondSnapshotDiscardsFirstStagedOutput'
  dotnet test UsbGuard.Tests/UsbGuard.Tests.csproj -c Release
  dotnet build UsbGuard/UsbGuard.csproj -c Release
  git diff --check
  ```

- [x] Ghi `docs/handoffs/usb-ab-lifecycle.md` theo [mẫu bàn giao](../../../WORKFLOW.md#handoff-format). Mỗi dòng bằng chứng có Run ID, commit, SHA-256 của gói, thiết bị, kết quả mong đợi và quan sát, đường dẫn log hoặc ảnh, và trạng thái **Đạt / Lỗi / Chờ**. Tách bằng chứng test tự động khỏi ca PnP vật lý. Giữ chung một gói cho kết luận nghiệm thu. Chốt ưu tiên 1 khi hai ổ được nhận đúng, rút A thu hồi đúng phiên trong khi B vẫn dùng được, cắm lại A yêu cầu quyền mới, và có bằng chứng ca rút giữa lúc đọc dừng phiên A mà không công bố đầu ra dở.
