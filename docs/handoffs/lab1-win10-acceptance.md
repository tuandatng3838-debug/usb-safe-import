# Bàn giao · Nghiệm thu Windows 10 lab1

## Checkout, VM và công cụ

- User cung cấp VM `lab1`, UUID `[lab-guid]`, file cấu hình (lab cục bộ), Windows 10 Enterprise LTSC build 19044.1288, VirtualBox GA 7.2.4 run level 3, .NET Desktop Runtime 8.0.34 x64, 4 vCPU/6634 MiB RAM. Tài khoản thực tế `LabHost\LabUser`, token thường, session 1, thông tin đăng nhập lab do user cung cấp. Không lưu mật khẩu trong repo. Không đổi cấu hình mặc định VM.
- `VBoxManage guestcontrol` chạy CLI, `copyto/copyfrom` và UI Automation trên guest. Wrapper UI (lab cục bộ) nhận mật khẩu qua tham số; trả văn bản UTF-8. Chỉ dùng OCR văn bản để xử lý hộp thoại khi UIA không đáp ứng. Không cần xem screenshot liên tục. Evidence root (lab cục bộ).
- Checkout `LAB_ROOT/projectUSB-fat32-integration`, FAT32 candidate `edf7a6f0bbb1a8ccbee5d1e8e5e868d2452a7541`, ZIP SHA-256 `8446A01BE705DA43DA70A2A369B16F5AB536BA0B68864F82D9F0530F77D462C1`. 735 file, Worker manifest 245 entry được đối chiếu trên guest. `whoami` lạnh 0,31–0,33 s, sau sử dụng app 0,38 s; copy ZIP 154 MB 2,85 s, giải nén + preflight 55,01 s. Kết nối ổn định trong luồng WinForms so với timeout 30 s của [Win11](virtualbox-lab.md). Environment (lab cục bộ) · Preflight (lab cục bộ).

## Demo sạch và portable

- Profile chưa có `UsbGuard` và `UsbSafeImportViews` trước chạy. App khởi động qua Guest Control và UIA nhận cửa sổ USB Safe Import. Từ USB mô phỏng, cấp quyền một lần, gold-circle PNG được Defender `NoDetection` và Worker tái tạo với output hash `736675F5F17D0D072E2CE86B704EB8A0ACDA1F87821119E22E6B4A7C15E134C1`; text-fake bị từ chối chữ ký PNG. Windows Sandbox disabled, nút mở bị khóa và banner phù hợp. UI (lab cục bộ).
- Audit UI báo 4 sự kiện khớp. Export PDF qua hộp thoại lưu thật (UIA Invoke bị timeout vì modal; hoàn tất bằng phím tắt của guest). PDF (lab cục bộ) SHA-256 `CB926DCEA5EE8A7B903A1D3796FE2D133896E973A8A9BCCA2329261783355CAA`, 1 trang. Mã phiên `214795f028e04c09850ee78c8374670b` khớp 2 kết quả SQLite cùng các hash. Tất cả 3 file công bố của ba phiên thử khớp hash SQLite, staging = 0 sau đóng app. Audit (lab cục bộ) · Đối chiếu (lab cục bộ) · SQLite (lab cục bộ).
- Đây là kiểm tra trên Enterprise LTSC có .NET 8, không tính PP-E1 Windows Pro hoặc PP-E2 thiếu MpCmdRun. Chưa chạy Windows Sandbox theo yêu cầu hoãn; mục C toàn luồng vẫn thiếu mở/đóng Sandbox.

## USB passthrough thực tế

- VirtualBox chuyển đúng hai USB vật lý theo serial. Guest nhận Lexar FAT32 F: và PNY FAT32 G:, cùng instance ID thiết bị thực, volume GUID riêng guest. Cả hai đọc fixture `green-square.png` SHA-256 `B71EC64673F1A342F0F5DF8FD6633197C00E9327ACF9268C40B865A1D94841CB`. Baseline (lab cục bộ).
- Lexar nhập qua WinForms đạt. Cấp quyền B trước, mở danh sách A, VirtualBox detach riêng A tạo PnP removal trong guest, app báo ổ thay đổi. B giữ nút chọn tệp và nhập mẫu đạt Defender/Worker, không cấp quyền lại. Reattach A yêu cầu quyền mới. A (lab cục bộ) · B sau detach (lab cục bộ) · A reattach (lab cục bộ). Hai run vật lý trong DB `aba1c279700a4abbb0bf173b6d5dd89e`, `f0a571295d34481896e63024a95c42d4`, output hash `41CF605EBA27AF9F281D59084B5D9884316F167640531E0E32498B548B7E2EA3`. Detach guest khác rút USB vật lý trên host; ca rút đang nhập đã được kiểm trên laptop ở [FAT32 handoff](fat32-integration.md).

## Nghiệm thu Local Group Policy và hoàn tác

- Đóng app và detach USB. Shutdown sạch guest, snapshot offline `Before-GroupPolicy-USBGuard` UUID `[lab-guid]`. Khởi động lại, ADMX guest xác nhận chính sách `DeviceInstall_Instance_IDs_Deny`, key `Software\Policies\Microsoft\Windows\DeviceInstall\Restrictions`, `DenyInstanceIDs`, `DenyInstanceIDsRetroactive` và list con `DenyInstanceIDs`. Trước áp policy cả ba giá trị absent, machine Registry.pol chưa tồn tại. Admin guest backup Local GPO bằng LGPO Microsoft đã xác minh Authenticode. ADMX (lab cục bộ) · Backup log (lab cục bộ).
- Sau reboot, dưới token thường, app đóng, A/B đều có volume và đọc đúng hash fixture. Áp Local GPO bằng LGPO `/t` và `gpupdate /target:computer /force`, elevated process trong `LAB1` (không tác động host). Chặn duy nhất instance ID `USBSTOR\DISK&VEN_PNY&PROD_USB_FLASH_DRIVE&REV_8.07\LAB-DEVICE` và bật retroactive với thiết bị đã cài. Baseline A/B (lab cục bộ) · Policy result (lab cục bộ).
- **Đạt ca B đang gắn khi áp**: PNY PnP Error code 1, disk/volume/fixture không đọc được; Lexar OK code 0, volume F:, hash đúng. **Đạt ca B cắm lại**: detach/attach PNY, PnP Error code 28, disk/volume không hiện, Lexar tiếp tục đọc. SetupAPI ghi chính xác Restricted Instance ID, `Installation of device is blocked by policy!` và `0xe0000248`. Đang gắn (lab cục bộ) · Gắn lại (lab cục bộ) · SetupAPI (lab cục bộ).
- **Đạt hoàn tác**: admin dùng LGPO `/t` với DELETE đúng ba giá trị của thử nghiệm, gpupdate; đọc lại effective policy cả ba null như baseline. Detach/attach B, A/B PnP OK code 0, LAB_PATH đọc đúng fixture hash. Keyboard, mouse và NIC OK, Ethernet Up. Rollback (lab cục bộ) · Đối chiếu A/B (lab cục bộ) · Thiết bị thiết yếu (lab cục bộ). Effective policy đã trở về baseline; checkpoint cho phép phục hồi raw disk state nếu cần. Tại thời điểm lượt thử này, ca cài lần đầu và reboot khi policy đang bật còn chờ. Kết quả lượt bổ sung được ghi trong [biên bản tiếp theo](lab1-group-policy-remaining.md). Không thử Device Control/Explorer thật.
- Cuối lượt app đóng, không có phiên guestcontrol còn chạy, VM `lab1` running, hai USB trả host (LAB_PATH) và SHA-256 fixture trên cả hai giữ nguyên. Host restored (lab cục bộ).

## Tiến độ và cổng còn chờ

- Đạt điều khiển CLI và demo nhập/audit/PDF sạch trên `lab1`, A/B USB passthrough, Local GPO chặn instance ID đã cài/đang gắn/cắm lại và hoàn tác. Bằng chứng gắn với đúng candidate và guest Windows10 19044.
- Lượt thử tiếp theo đã đạt cả reboot với PNY thật và first-install với USB mass-storage ảo mới trên lab1. Policy đã hoàn tác và kiểm tra lại sau khi mở Saved State. [Biên bản bổ sung và checklist](lab1-group-policy-remaining.md).
- Còn Windows Sandbox trong VM (đã hoãn), PP-E1 trên Windows Pro, PP-E2 thiếu executable Defender, Helper/UAC/Explorer và pilot tệp thật. Cổng merge vẫn còn các ca chưa nghiệm thu.
