# Nhật ký thay đổi

Mọi thay đổi đáng chú ý của Veil được ghi ở đây. Định dạng theo [Keep a Changelog](https://keepachangelog.com/vi/1.1.0/), phiên bản theo [SemVer](https://semver.org/lang/vi/).

## [Unreleased]

## [0.3.0] - 2026-12-22

### Thêm
- **Khôi phục dữ liệu đã che** sau khi AI sửa file: gửi bản sạch cho AI, nhận file AI trả về, Veil đưa giá trị gốc trở lại mà **giữ nguyên mọi thay đổi của AI** (nội dung, định dạng, bố cục, Track changes trong Word, object nhúng, biểu đồ, công thức).
  - Màn Xuất có công tắc **"Cho phép khôi phục"**: bật thì mọi giá trị thành mã giả như `[SĐT_001]` và Veil lưu một **file khóa `.veilkey`** cho cả lô, mã hóa bằng mật khẩu (AES-GCM). Mật khẩu chỉ cần nhập một lần, được Windows giữ riêng cho tài khoản của bạn; Cài đặt có "Quên mật khẩu đã lưu".
  - Màn mới **Khôi phục**: kéo thả file `.docx`, `.xlsx`, `.xls` AI trả về hoặc dán câu trả lời, Veil gợi ý khóa khớp nhất và ghi file mới `_restored` cạnh file AI (không ghi đè). Mã bị AI viết lệch (thiếu ngoặc, đổi hoa/thường, bỏ dấu, thêm khoảng trắng...) được đưa vào danh sách **Cần xem lại**; báo cáo cho biết mã AI làm mất và mã lạ. Nhập, xuất, xóa khóa để mang sang máy khác.
  - Ô số và ô ngày trong Excel được trả về đúng kiểu gốc.
  - Màn **Dán văn bản** có công tắc "Cho phép khôi phục" (bật sẵn) và vùng **Khôi phục câu trả lời của AI** dùng mã của phiên đang mở.
  - Nút **"Copy lời dặn cho AI"** nhắc AI giữ nguyên các mã.

### Thay đổi
- **Xuất file Excel nhanh hơn:**
  - bước kiểm tra lại file mới quét nhiều sheet cùng lúc;
  - bước xóa thông tin ẩn không còn ghi lại toàn bộ các sheet thêm một lượt.
  - Với file 30 sheet × 30.000 dòng, thời gian xuất kèm kiểm tra giảm khoảng một phần ba. File xuất ra không khác so với trước.

### Hạn chế đã biết
- Mã nằm trong dữ liệu đệm của biểu đồ, pivot hoặc liên kết ngoài chỉ được thay khi bạn làm mới dữ liệu trong Office.
- Có nhiều file khóa thì màn Khôi phục mở chậm hơn, vì mỗi khóa cần vài giây để giải mã.

## [0.2.0] - 2026-12-17

### Thêm
- **12 loại dữ liệu tự nhận diện mới** (tổng 16): số tài khoản ngân hàng, số thẻ (đúng Luhn), mã số thuế, hộ chiếu, số BHXH, mã thẻ BHYT, giấy phép lái xe, ngày sinh, biển số xe, địa chỉ IP, địa chỉ MAC và **bí mật kỹ thuật** (khóa API, token, JWT, khóa riêng, mật khẩu/OTP sau nhãn, chuỗi kết nối có mật khẩu). Loại dễ nhầm với số thường (STK, BHXH, GPLX, ngày sinh) chỉ được báo khi có từ khóa như "STK", "ngày sinh" gần đó hoặc ở tiêu đề cột.
- **Ô ngày trong Excel** ở cột có tiêu đề "Ngày sinh" / "Năm sinh" được quét và che; ô ngày ở các cột khác không bị đụng.
- Các loại mới có **cách xử lý mặc định theo nhóm**: STK, số thẻ, IP, MAC → mã giả; MST, hộ chiếu, BHXH, BHYT, GPLX, ngày sinh, biển số → che toàn bộ; bí mật → thay bằng `[BÍ_MẬT]`. Che một phần giữ phần hợp lý theo loại (4 số cuối thẻ/STK, năm sinh, mã tỉnh biển số, tiền tố khóa API). Dữ liệu giả cùng định dạng cho từng loại (số thẻ hợp lệ, IP dải tài liệu...).
- **Màn Quy tắc chia 4 nhóm**: Liên hệ, Giấy tờ tùy thân, Tài chính, Khác. Màn Duyệt thêm ô lọc **Tài chính** và **Khác**; hai nhóm mới có màu chip riêng và mỗi loại có icon riêng.
- Bộ quy tắc đã lưu từ bản trước **tự được thêm các loại mới, bật sẵn** (không đổi quy tắc có sẵn của bạn). Veil báo một lần ở màn Làm sạch file, kèm nút "Mở Quy tắc".

### Thay đổi
- Ô "CCCD/CMND" ở màn Duyệt và các số đếm đổi thành **"Giấy tờ"** (gồm cả hộ chiếu, MST, BHXH, BHYT, GPLX).
- Thẻ bộ quy tắc (màn Làm sạch file) và dòng tóm tắt (màn Dán văn bản) **gom theo nhóm**, ví dụ "Liên hệ, Tài chính → mã giả · Giấy tờ → che toàn bộ · Khác → nhiều cách".
- Khi hai loại bắt đúng cùng một đoạn (vd. 12 số sau "MST"), loại có từ khóa gần đó được ưu tiên.
- Quét chậm hơn đôi chút vì có thêm 12 loại (đã tối ưu nhẹ); vẫn nhanh: file Excel 30 sheet × 30.000 dòng quét trong khoảng 4 giây, file Word 150.000 đoạn dưới 1 giây.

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
