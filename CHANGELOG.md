# Nhật ký thay đổi

Mọi thay đổi đáng chú ý của Veil được ghi ở đây. Định dạng theo [Keep a Changelog](https://keepachangelog.com/vi/1.1.0/), phiên bản theo [SemVer](https://semver.org/lang/vi/).

## [Unreleased]

## [0.1.0] - 2026-12-14

Bản đầu tiên (MVP).

### Thêm
- Làm sạch file **Word (.docx)**, **Excel (.xlsx)** và **Excel cũ (.xls)**: kéo thả hoặc chọn file, cả thư mục (gồm thư mục con); quét song song nhiều file, có tạm dừng, hủy, quét tiếp.
- Tự nhận diện **số điện thoại** di động Việt Nam, **email**, **CCCD**, **CMND**, kèm lý do phát hiện và đoạn ngữ cảnh.
- **Quy tắc riêng** 5 kiểu: từ khóa, mẫu (regex), theo cột, điều kiện dòng, sau nhãn; ô "Thử với văn bản" để xem ngay đoạn khớp.
- **6 cách xử lý** chọn riêng cho từng loại: xóa hẳn, che toàn bộ, che một phần, thay nhãn, mã giả nhất quán (`[SĐT_001]`, cùng giá trị cùng mã trên cả lô), dữ liệu giả cùng định dạng.
- **Màn Duyệt**: gom theo giá trị, lọc theo loại/file/sheet/độ tin cậy, bỏ chọn từng vị trí, đổi cách xử lý cho một giá trị, "Luôn bỏ qua", ẩn giá trị khi chia sẻ màn hình.
- **Danh sách ngoại lệ** và **bộ quy tắc** (tạo, đổi tên, nhân bản, xóa, nhập/xuất file .json).
- **Xóa thông tin ẩn** của file: tác giả, công ty, comment, thuộc tính tùy chỉnh, sheet ẩn; lịch sử sửa và ảnh xem trước luôn được xóa.
- **Kiểm chứng sau khi xuất**: tự quét lại file mới, báo số phát hiện còn sót.
- **Báo cáo** .xlsx tóm tắt những gì đã xử lý (không chứa giá trị gốc); danh sách file **Gần đây**.
- **Dán văn bản**: làm sạch đoạn chữ để copy vào công cụ AI, không cần file.
- **Cài đặt**: chế độ màu sáng/tối/theo Windows, số file xử lý cùng lúc, thư mục xuất mặc định, hậu tố tên file, giấy phép mã nguồn mở.
- Bản **portable**: một file `.exe`, không cần cài đặt, không cần quyền admin, chạy hoàn toàn offline.
