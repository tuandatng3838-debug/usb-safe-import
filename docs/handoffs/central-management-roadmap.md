# Bàn giao · Roadmap quản lý tập trung

## Phạm vi và kết quả

Người dùng duyệt bổ sung quản lý tập trung qua Tailscale subnet router, yêu cầu thứ tự phát triển và tiêu chí nghiệm thu từng giai đoạn. Task 10 đã được bổ sung vào [kế hoạch tổng](../USB_Safe_Import_Ke_Hoach_Cuoi.md#task-10--quản-lý-tập-trung-qua-tailscale-subnet-router). [Roadmap và checklist chi tiết](../Central-Management-Roadmap.md) là đầu mối để triển khai và thu bằng chứng cho bảy giai đoạn.

- [x] Ghi thứ tự PP-E2 → Helper/UAC → Explorer → Agent/Dashboard chỉ đọc → Tailscale → quản lý từ xa → pilot.
- [x] Ghi mô hình Admin laptop kiêm subnet router, Agent, cơ chế mạng, ranh giới Helper và tiêu chí kiểm phân quyền/hoàn tác.
- [x] Ghi điều kiện qua mốc từng giai đoạn, thời gian dự kiến, quy mô pilot 2–3 máy trạm và yêu cầu bằng chứng.
- [x] Cập nhật kế hoạch tổng và lookup tree. Giữ trạng thái các ca đã thử theo bằng chứng hiện có.
- [ ] Triển khai Agent, Dashboard, Tailscale và quản lý chính sách từ xa theo roadmap. Chưa thực hiện thay đổi mạng hoặc áp chính sách trong task tài liệu này.

## Checkout và thay đổi

`LAB_ROOT/projectUSB-fat32-integration`, nhánh `integration/usb-safe-import-fat32`, HEAD cơ sở `e6e18a6904bae936912d4db0b47ae5d2cfc73c4c`, ứng viên app đang nghiệm thu `edf7a6f0bbb1a8ccbee5d1e8e5e868d2452a7541`. Thay đổi cục bộ trong task này gồm `docs/Central-Management-Roadmap.md`, `docs/USB_Safe_Import_Ke_Hoach_Cuoi.md`, `docs/WORK-TREE.md` và `docs/handoffs/central-management-roadmap.md`. Các tài liệu nghiệm thu và thay đổi cũ trong worktree được giữ lại. Không có issue mới được tạo.

## Kiểm tra và bước tiếp theo

Đối chiếu checklist với [Helper/Explorer Lab](../Helper-Explorer-Lab.md), [Portable Preflight](../Checklist-Portable-Preflight.md), kiến trúc hiện có và tài liệu chính thức [Tailscale subnet router](https://tailscale.com/docs/features/subnet-routers?tab=windows), [Grants](https://tailscale.com/docs/features/access-control/grants/grants-explained). Task chỉ thay đổi tài liệu, kiểm bằng `git diff --check` và kiểm đường dẫn Markdown. Build/test Windows và mạng thực thuộc các giai đoạn triển khai.

PP-E1 và PP-E2 đã đạt trên ứng viên `edf7a6f`. [Bàn giao PP-E1/PP-E2](portable-preflight-lab2.md) giữ chi tiết môi trường và bằng chứng. Tiếp tục Helper/UAC theo H01–H06, rồi Explorer E01–E04. Đối chiếu roadmap trước khi triển khai Agent hoặc thay đổi quyền truy cập mạng.
