# Nghiệm thu Portable Preflight · ứng viên FAT32

Gói tự đóng gói từ `edf7a6f0bbb1a8ccbee5d1e8e5e868d2452a7541`, SHA-256 ZIP `8446A01BE705DA43DA70A2A369B16F5AB536BA0B68864F82D9F0530F77D462C1`, 735 tệp. CI run N/A cho gói ứng viên cục bộ. [Bàn giao tích hợp](fat32-integration.md).

## PP-E1 · Windows Pro tắt Sandbox

- [x] Windows 10 Pro x64 build 19045.2965, VM `lab2-win10pro` UUID `[lab-guid]`, .NET Desktop Runtime 8.0.34. Tài khoản `LabHost\LabUser`, token thường, session 1.
- [x] Trạng thái ban đầu đã Disabled. Thực hiện `Disable-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM -NoRestart` bằng quyền admin trong guest. Hoàn tất 2026-12-22T03:03:11.1427045Z, `After=Disabled`. Tắt sạch và boot lại. `LastBootUtc=2026-12-22T03:04:12.5000000Z`, sau lần tắt tính năng. Script bằng chứng xác nhận `Professional`, `X64`, `Elevated=false`, `SandboxInstallState=Disabled` và đúng hash ZIP.
- [x] Banner hướng dẫn bật Windows Sandbox trong Windows Features và ảo hóa xuất hiện khi mở. Với hai mẫu mặc định của USB mô phỏng, `gold-circle.png` có thể mở (Defender NoDetection và điểm ảnh xác minh), `text-fake.png` bị từ chối do chữ ký. Nút `Không mở được: thiếu Windows Sandbox` bị khóa.
- [x] Lịch sử demo hiển thị hai kết quả, audit xác nhận 4 sự kiện khớp. PDF xuất qua hộp thoại lưu thật, một trang, SHA-256 `DB628CF3533D5A46A3CAA9887FF870A381AD7AA3847C25C85F9CC986A1A81226`. Độc lập đối chiếu PDF và SQLite theo run `7bebc22119dd41a69099258c5567a926`, thời gian `2026-12-22T03:08:29.2871335+00:00`, nguồn, quyết định, lý do engine và các hash. Chỉ PNG hợp lệ được công bố, SHA-256 trùng SQLite `736675F5F17D0D072E2CE86B704EB8A0ACDA1F87821119E22E6B4A7C15E134C1`. App đóng bình thường, staging không có tệp.
- [x] VM tắt sạch cuối lượt, NAT đã khôi phục, giữ RAM và CPU ban đầu (5092 MiB, 5 CPU). Hai ISO cài đặt đã tháo sau khi chẩn đoán lỗi firmware trong lần warm reboot. Cold boot với NIC ngắt kết nối đã phục hồi Guest Additions. `final-vm-config.log` xác nhận trạng thái cuối.

**Kết quả PP-E1 `VM_VERIFIED`** cho ứng viên `edf7a6f`. RunId `PP-E1-20261222-100149`. Người xác nhận Codex qua VBoxManage và Windows UI Automation.

Thư mục bằng chứng (lab cục bộ) · Tắt Sandbox (lab cục bộ) · Môi trường sau boot (lab cục bộ) · Kết quả nhập (lab cục bộ) · Audit (lab cục bộ) · PDF (lab cục bộ) · Đối chiếu PDF/DB (lab cục bộ).

## PP-E2 · Thiếu Microsoft Defender

### Lượt nghiệm thu đạt trên lab3 do người dùng chuẩn bị

- [x] Windows Server 2022 Standard **Server Core** build `20348`, x64, VM `lab3-window-server2022`, UUID `[lab-guid]`, RAM 8192 MiB, 6 vCPU theo cấu hình VBoxManage, Guest Additions 7.2.4. Gói self-contained khớp SHA-256 và đủ 735 tệp. Người dùng đã gỡ Defender bằng tính năng Windows Server và khởi động lại. Không tạo snapshot mới trong lượt nghiệm thu theo yêu cầu người dùng.
- [x] Script `Get-PortableLabEvidence.ps1` dưới tài khoản thường `LAB3-WINDOW-SER\pp-e2-test` kiểm tra `Elevated=false`, `DefenderPlatformScanner=Absent`, `DefenderProgramFilesScanner=Absent`, `LastBootUtc=2026-12-22T04:06:26.5000000Z` và đúng ZIP ứng viên. Phiên giao diện thực chạy với cùng tài khoản thường, `Elevated=false`, session 1. Mạng VM ngắt kết nối trong thời gian thiếu Defender.
- [x] Startup banner ghi `Không tìm thấy MpCmdRun.exe` và mọi tệp sẽ có trạng thái Không thể mở. Qua luồng USB mô phỏng, `gold-circle.png` có trạng thái **Không thể mở**, lý do `Không tìm thấy Microsoft Defender.`; `text-fake.png` bị từ chối vì chữ ký PNG không hợp lệ. Nút mở bị khóa. Audit UI xác nhận 4 sự kiện khớp chuỗi.
- [x] Đối chiếu SQLite độc lập cho run `e741548a7bdf4313a684fffdea92d40d`, phiên bản app `1.0.0+edf7a6f0bbb1a8ccbee5d1e8e5e868d2452a7541`. PNG hợp lệ có engine `fixture-rules/v1: NoDetection; microsoft-defender/v1: Unavailable`, hai kết quả có output hash null, 0 view, 0 file published, 0 file staging. App đóng bình thường. Những lượt khởi chạy UI automation ban đầu lỗi lấy handle và mã hóa script đã được sửa ở script thử, kết quả ứng dụng thực tế chỉ ghi từ lượt thành công.
- [x] Hủy tác vụ UI thử tạm thời và gỡ launcher thử. Phục hồi Defender bằng `Install-WindowsFeature -Name Windows-Defender`, tắt sạch rồi mở VM lại. Log sau boot xác nhận feature `Installed`, `WinDefend=Running`, scanner hiện diện, Antivirus và Real-time Protection đều bật. Trả NIC về NAT kết nối, app đóng, VM running RAM 8192 MiB/6 vCPU.

**Kết quả PP-E2 `VM_VERIFIED`** cho ứng viên `edf7a6f`. RunId bằng chứng `PP-E2-UserLab-20261222-104509/resume-20261222-110225`, thời gian bản ghi ứng dụng `2026-12-22T06:11:44.9640722+00:00`. Người xác nhận Codex qua VBoxManage, Windows UI Automation và SQLite.

Thư mục bằng chứng (lab cục bộ) · Môi trường thiếu Defender (lab cục bộ) · Banner (lab cục bộ) · Kết quả UI (lab cục bộ) · Audit (lab cục bộ) · Đối chiếu SQLite và đầu ra (lab cục bộ) · Phục hồi Defender (lab cục bộ) · Cấu hình cuối (lab cục bộ).

### Lịch sử blocker và phục hồi trước lượt đạt

Lượt đầu `PP-E2-20261222-101404` tạo VM `lab3-pp-e2-server2022` từ ISO Server 2022 Standard Evaluation (Desktop Experience) nhưng Setup dừng ở `Windows cannot find the Microsoft Software License Terms`, chưa chạy ứng dụng. Log Setup (lab cục bộ). Người dùng sau đó chuẩn bị VM Server Core khác (`lab3-window-server2022`). Lượt kiểm tra ban đầu trên VM này xác nhận ứng dụng mở được giao diện, nhưng thao tác snapshot đang chạy chậm và được hủy theo yêu cầu người dùng. Guest Control bị timeout, người dùng phục hồi VM và nâng RAM trước lượt nghiệm thu lại. Log trước khi tiếp tục (lab cục bộ) còn giữ các lỗi thử và cấu hình. Ca đạt ở trên đã thay thế trạng thái `BLOCKED` cho PP-E2.

## Tiếp tục từ điểm bàn giao

1. PP-E1 và PP-E2 đã đạt trên ZIP ứng viên FAT32. Tiếp tục Helper/UAC H01–H06 rồi Explorer E01–E04 trong [phiếu nghiệm thu](../Helper-Explorer-Lab.md).
2. Theo [roadmap quản lý tập trung](../Central-Management-Roadmap.md), sau khi hoàn thành Helper và xác định phạm vi Explorer, triển khai Agent/Dashboard chỉ đọc.

PP-E1 đã hoàn tất. VM lab2 tắt sạch, còn bản app và dữ liệu nghiệm thu để đối chiếu. PP-E3 có bằng chứng trên ZIP phát hành `9339bff` ở [bàn giao hậu demo](post-demo.md#kiểm-lại-portable-preflight-từ-bản-phát-hành). Các thay đổi trong worktree hiện tại là tài liệu nghiệm thu cục bộ.
