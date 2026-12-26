# Nghiệm thu hai ca Local Group Policy còn lại trên lab1

RunId `GroupPolicy-Remaining-20261221-235506`. VM `lab1`, Windows 10 Enterprise LTSC 19044.1288, VirtualBox Guest Additions 7.2.4. App đóng trong suốt các phép thử Windows. Chính sách được áp và hoàn tác bằng LGPO Microsoft trong guest, bằng chứng được trích từ PnP, policy hiệu lực, SetupAPI, volume và phép đọc SHA-256 dưới tài khoản thử. [Biên bản lượt trước](lab1-win10-acceptance.md).

## Checklist nghiệm thu

- [x] B (PNY thật) đang gắn khi áp policy và cắm lại sau khi đã cài driver (lượt trước).
- [x] Reboot với policy đang bật. B vẫn bị chặn, A (Lexar thật) vẫn đọc được.
- [x] Cài lần đầu trên guest sạch đối với instance thử. USB mass-storage ảo VirtualBox bị chặn, hai USB thật vẫn đọc được.
- [x] Hoàn tác chính sách sau từng ca, xác nhận thiết bị và tệp mẫu đọc được trở lại.
- [x] Gỡ USB ảo khỏi VM, bỏ controller thử, trả hai USB thật về host và kiểm tra hash.
- [x] Mở lại Saved State, xác nhận chính sách vắng mặt, VM và thiết bị thiết yếu hoạt động.

## Kết quả và bằng chứng

| Ca | Quan sát | Log trong thư mục bằng chứng |
|---|---|---|
| Reboot với B đã cài | Chính sách `DenyInstanceIDs=1`, `DenyInstanceIDsRetroactive=1` cho `USBSTOR\DISK&VEN_PNY&PROD_USB_FLASH_DRIVE&REV_8.07\LAB-DEVICE`. Sau reboot, mốc boot đổi từ 16:44:26Z sang 16:57:15Z, B PnP error 28, không có disk hay volume để thử đọc. Lexar F: PnP OK, đọc đúng hash. | `reboot-baseline.log`, `reboot-apply-result.json`, `reboot-before.log`, `reboot-after.log` |
| Hoàn tác reboot | Ba giá trị policy về null sau LGPO DELETE và gpupdate. Lexar F: và PNY G: đều PnP OK code 0, đọc đúng hash. | `reboot-Rollback-result.json`, `reboot-rollback-usb.log` |
| Cài lần đầu | Đối chứng USB ảo khi chưa có policy đọc được FAT32. Sau restore checkpoint, PnP, Registry Enum và SetupAPI chưa có instance đích. Áp `DenyInstanceIDs=1`, `DenyInstanceIDsRetroactive=0` trước khi gắn đúng ổ ảo vào đúng cổng. Sau boot, PnP error 1, không có disk/volume. SetupAPI ghi đúng Restricted Instance ID, `Installation of device is blocked by policy!`, `0xE0000248`. A/B thật sau đó vẫn PnP OK và đọc đúng hash. | `first-install-positive-probe.log`, `first-install-absent-before-policy.log`, `first-install-policy-before-attach.log`, `first-install-blocked.log`, `first-install-physical-controls.log` |
| Hoàn tác cài lần đầu | Ba giá trị policy về null. USB ảo H:, Lexar F: và PNY G: đều PnP OK code 0 và đọc đúng hash. | `first-install-Rollback-result.json`, `first-rollback-immediate.log` |

## Phạm vi ca cài lần đầu

Do hai USB vật lý đã từng được cài trong lab1, người dùng duyệt dùng USB mass-storage ảo. Ổ ảo `virtual-usb-first-install.vdi` (UUID `[lab-guid]`) được tạo từ fixture FAT32 có SHA-256 `6593ED5ABF84187433E30EDB951557F0EB407AACD658DC9253E8148876F85288`. Checkpoint `Before-Fresh-USBProbe` (`[lab-guid]`) lưu guest khi controller thử USB còn trống. Restore checkpoint sau phép đối chứng đã loại bỏ lịch sử cài instance `USBSTOR\DISK&VEN_VBOX&PROD_HARDDISK&REV_1.0\LAB-DEVICE` trước phép thử thực tế. Kết quả cài lần đầu áp dụng cho thiết bị ảo trên guest này. USB thật thứ ba chưa được thử.

## Hoàn tác cuối và xác nhận sau Saved State

- Sau khi kiểm chứng hoàn tác bằng LGPO, detach A/B và VDI thử, restore `Before-Fresh-USBProbe`, sau đó bỏ controller `USBPolicyTest`. Giữ VDI và log làm bằng chứng.
- Sau mở lại Saved State, `final-restored-guest.log` xác nhận `PnPRecord=false`, `RegistryRecord=false`, `SetupApiRecord=false`, ba giá trị policy null và `AppClosed=true`. `final-restored-essential-devices.log` ghi bàn phím, chuột và NIC OK, Ethernet Up.
- `final-resumed-vm-config.log` xác nhận VM running, 4 CPU, RAM 6634 MiB và hai controller SATA/Floppy ban đầu. `final-restored-host-usb.log` xác nhận Lexar E: và PNY F: đều đọc được `green-square.png` với SHA-256 `B71EC64673F1A342F0F5DF8FD6633197C00E9327ACF9268C40B865A1D94841CB`.

Thư mục bằng chứng đầy đủ (lab cục bộ) · Reboot (lab cục bộ) · First-install (lab cục bộ) · Hoàn tác cuối (lab cục bộ)

Windows Sandbox, PP-E1 trên Windows Pro, PP-E2, clipboard phát sinh từ ứng dụng và Helper/Explorer vẫn thuộc các lượt nghiệm thu riêng trong [STATUS](../STATUS.md).
