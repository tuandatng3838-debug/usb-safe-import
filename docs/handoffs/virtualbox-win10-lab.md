# Bàn giao · VM Windows 10 Enterprise LTSC

## Mục tiêu

Tạo VM riêng Windows 10 để đối chứng hiện tượng chậm/timeout của Windows 11 LTSC trong [VM lab trước](virtualbox-lab.md), cài Guest Additions và xác minh điều khiển CLI. Windows Sandbox trong guest vẫn hoãn theo yêu cầu trước đó.

## VM và ISO

- Tên `USBGuard-Win10-LTSC-Lab`, UUID `[lab-guid]`. [Cấu hình VM](<LAB_VM/USBGuard-Win10-LTSC-Lab/USBGuard-Win10-LTSC-Lab.vbox>), 4 vCPU, 8 GiB RAM, VDI động 64 GiB, BIOS, SATA/AHCI, USB xHCI, NAT, VBoxSVGA, clipboard/drag-and-drop disabled. VM Windows 11 giữ riêng ở trạng thái tắt lúc tạo VM mới.
- ISO Windows 10 Enterprise LTSC 2021 Evaluation x64 en-US (lab cục bộ) 4.898.582.528 byte. SHA-256 `E4AB2E3535BE5748252A8D5D57539A6E59BE8D6726345EE10E7AFD2CB89FEFB5` khớp [Microsoft hash values](https://download.microsoft.com/download/9/3/b/[lab-guid]/Windows10Enterprise21H2HashValues.pdf). ISO detection `Windows10_64`, `EnterpriseSEval`, image index 1. `sources/ei.cfg` có Channel `eval`, VL 0, thiếu `pid.txt`.
- Cài tự động bằng `VBoxManage unattended install` với ISO đúng đường dẫn, image 1, local account `LabUser`, hostname `usbguard-win10`, en-US, timezone SE Asia, `--install-additions`. Dùng thông tin tài khoản lab người dùng đã cho; không ghi mật khẩu ở tài liệu.
- Lượt đầu lỗi Windows Setup `Windows cannot find the Microsoft Software License Terms`, VDI mới chưa ghi hệ điều hành. File answer VirtualBox có `<ProductKey><Key></Key>...` dù edition Evaluation. Tắt riêng VM và tháo media phụ của lượt lỗi. Copy template Oracle sang [template Eval](<LAB_VM/USBGuard-Win10-LTSC-Lab/win10-eval-unattended.xml>), bỏ đúng node ProductKey rỗng để Setup dùng edition và channel Eval của ISO, giữ `AcceptEula`, các trường tài khoản/hostname và Guest Additions. Lượt cài thứ hai bắt đầu thành công, Windows Setup vào `Getting files ready for installation` và VDI tăng dung lượng. Không nhập GVLK của edition volume vào ISO Evaluation.

## Checklist

- [x] Tạo VM mới và xác minh ISO đúng hash.
- [x] Bắt đầu cài Windows với template Eval đã sửa.
- [ ] Xác nhận cài Windows xong và Guest Additions đúng version.
- [ ] Xác minh `guestcontrol` trên tài khoản lab và snapshot offline nếu điều kiện cho phép.

User đã cung cấp VM lab1 riêng có sẵn Windows 10 Enterprise LTSC và Guest Additions; chuyển sang [nghiệm thu lab1](lab1-win10-acceptance.md) và không dùng VM cài tự động trước đó.
