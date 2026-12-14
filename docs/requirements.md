# Yêu cầu & nghiệp vụ

> Trạng thái: **Đã chốt (2026-12-11)**
>
> Quy ước: mục ghi "(đề xuất - đã xác nhận 2026-12-11)" là ý tưởng Claude bổ sung khi brainstorm, chưa được người dùng duyệt.

## 1. Tổng quan
- **Vấn đề cần giải quyết:** File văn phòng (Word, Excel) chứa dữ liệu cá nhân nhạy cảm (SĐT, email, số CCCD/CMND...). Trước khi chia sẻ ra ngoài (đối tác, môi trường test, đưa vào công cụ AI...) cần loại bỏ các dữ liệu này. Làm tay bằng Find/Replace thì chậm, dễ sót và dễ làm hỏng định dạng.
- **Ý tưởng sản phẩm:** Desktop app chạy **offline hoàn toàn** trên máy người dùng: mở file → tự phát hiện dữ liệu nhạy cảm → (xem trước) → xuất bản sạch, giữ nguyên định dạng.
- **Bối cảnh sử dụng (xác nhận 2026-12-11):** nhân viên / người dùng AI làm sạch file **trước khi gửi đối tác hoặc đưa vào công cụ AI**.
- **Mục tiêu / tiêu chí thành công:** (đề xuất - đã xác nhận 2026-12-11) tỷ lệ phát hiện đúng SĐT/email/CCCD ≥ 99% trên bộ file mẫu; không làm hỏng định dạng file; quét 1 file Excel 30 sheet × 30.000 dòng (~1 triệu ô) trong < 1 phút, không treo giao diện, RAM < 2 GB.
- **Loại dự án (xác nhận 2026-12-11):** trước mắt công cụ cá nhân (chỉ người dùng tự dùng), sau có thể thương mại hóa → kiến trúc nên dễ mở rộng (license, đa ngôn ngữ, macOS) nhưng MVP không làm các phần đó.
- **Đội phát triển:** người dùng + Claude. MVP càng sớm càng tốt.

## 2. Người dùng & vai trò
| Vai trò | Mô tả | Quyền chính |
|---|---|---|
| Người dùng | Nhân viên văn phòng / người dùng công cụ AI, không nhất thiết rành kỹ thuật | Dùng toàn bộ chức năng |

(đề xuất - đã xác nhận 2026-12-11) MVP chỉ có 1 vai trò, không đăng nhập (app desktop cá nhân).

## 3. Chức năng

| Mã | Chức năng | Ưu tiên | Ghi chú |
|---|---|---|---|
| F01 | Mở/nạp file docx, xlsx, xls (kéo-thả, chọn file) | MVP | Người dùng nêu |
| F02 | Phát hiện tự động dữ liệu nhạy cảm có sẵn: SĐT, email, CCCD/CMND | MVP | Người dùng nêu |
| F03 | Quy tắc do người dùng tự đặt: cả 5 kiểu (a-e) ở chi tiết F03 | MVP | Người dùng xác nhận 2026-12-11 |
| F04 | Chọn cách xử lý: xóa / che / thay nhãn / giả lập (đủ 6 cách) | MVP | Người dùng xác nhận 2026-12-11 |
| F05 | Xem trước & duyệt kết quả trước khi áp dụng | MVP | Người dùng xác nhận 2026-12-11 |
| F06 | Xuất file sạch (giữ định dạng, không ghi đè bản gốc) + báo cáo tóm tắt | MVP | Người dùng xác nhận 2026-12-11 (theo đề xuất) |
| F07 | Danh sách ngoại lệ (whitelist) - giá trị không bao giờ xóa | MVP | Người dùng xác nhận 2026-12-11 (theo đề xuất) |
| F08 | Lưu/nạp bộ quy tắc (profile) để dùng lại | MVP | Người dùng xác nhận 2026-12-11 (theo đề xuất) |
| F09 | Xử lý hàng loạt nhiều file / cả thư mục, xử lý song song | MVP | Xác nhận 2026-12-11; cách song song xem chi tiết F09 |
| F10 | Xóa metadata file (tác giả, công ty, lịch sử sửa, comment) | MVP | Xác nhận 2026-12-11 |
| F11 | Phát hiện thêm loại dữ liệu: STK ngân hàng, số thẻ, MST, hộ chiếu, BHXH, ngày sinh, biển số xe | Sau | (đề xuất - đã xác nhận 2026-12-11) |
| F12 | Phát hiện họ tên người, địa chỉ (cần NLP/model offline cho tiếng Việt) | Sau | (đề xuất - đã xác nhận 2026-12-11) |
| F13 | So sánh khác biệt 2 file | Sau (Phase 2) | Người dùng nêu |
| F14 | So sánh "trước - sau làm sạch" để kiểm chứng | Sau (Phase 2) | (đề xuất - đã xác nhận 2026-12-11) |
| F15 | Hỗ trợ thêm định dạng: csv, txt, pptx, pdf (text), ảnh/PDF scan (OCR) | Sau | (đề xuất - đã xác nhận 2026-12-11) |
| F16 | Pseudonymize có thể khôi phục (file mapping mã hóa bằng mật khẩu) | Sau | 2026-12-11: người dùng ưu tiên giữ file gốc nguyên vẹn; khôi phục để sau |
| F17 | Chế độ dòng lệnh (CLI) để tích hợp script/tự động | Sau | (đề xuất - đã xác nhận 2026-12-11) |
| F18 | Dán văn bản → làm sạch → copy vào AI (không cần file) | MVP | Xác nhận 2026-12-11 |
| F19 | Khôi phục câu trả lời AI: thay `[SĐT_001]` về giá trị gốc dựa trên mapping của phiên | Sau (gắn với F16) | 2026-12-11: để sau |
| F20 | Kiểm chứng sau khi xuất: tự quét lại file đã làm sạch bằng cùng bộ quy tắc, báo số phát hiện còn sót (mục tiêu 0) | MVP | Bổ sung sau khi chốt, người dùng đồng ý 2026-12-11 (ADR-008) |

### Chi tiết chức năng

#### F01 - Nạp file
- docx: quét **toàn bộ** nơi có chữ: thân văn bản, bảng, header/footer, footnote/endnote, text box, comment, hyperlink (vd. `mailto:`), tracked changes. (đề xuất - đã xác nhận 2026-12-11)
- xlsx/xls: quét mọi sheet, **kể cả sheet/dòng/cột ẩn**, cell note/comment, header/footer, công thức có chứa hằng chuỗi. (đề xuất - đã xác nhận 2026-12-11)
- Lưu ý kỹ thuật cần giữ: Word hay tách một chuỗi thành nhiều "run" định dạng (vd. `0912` + `345678`) → phải ghép để phát hiện mà vẫn giữ định dạng.
- Excel hay lưu SĐT dạng **số** (mất số 0 đầu: `912345678`) → cần nhận diện cả dạng này.
- **Câu hỏi:** file `.xls` cũ khi xuất ra giữ `.xls` hay chuyển sang `.xlsx`? (đề xuất: xuất `.xlsx` - đã xác nhận 2026-12-11)
- File có mật khẩu / bị khóa: báo lỗi rõ ràng, không xử lý. (đề xuất - đã xác nhận 2026-12-11)
- **Chi tiết xlsx** (người dùng chọn 2026-12-11, plan 09):
  - **Nơi quét:**
    - ô chữ (kể cả rich text) và ô số (SĐT mất số 0);
    - hằng chuỗi trong công thức;
    - ghi chú và comment dạng luồng;
    - header/footer: quét **theo từng vùng** trái/giữa/phải, đã bỏ mã định dạng (`&L`, `&B`, `&"font"`, `&12`, `&K…`) và trường tự động (`&P`, `&D`…); khi thay giữ nguyên mã, chữ mới vào phần chữ đầu (plan 12a);
    - chữ trong hình vẽ/text box và tiêu đề/nhãn biểu đồ;
    - danh sách chọn (data validation);
    - không quét tên sheet và tên vùng.
  - **Kết quả lưu sẵn của công thức:** xóa ở mọi công thức trong file xuất, đánh dấu tính lại khi mở, để không còn giá trị cũ nằm sẵn trong file.
  - **Pivot table và biểu đồ:** xóa bản sao dữ liệu lưu sẵn, Excel làm mới khi mở; báo cáo ghi rõ file có pivot/biểu đồ. Nếu không làm rỗng được pivot một cách hợp lệ thì gỡ bảng pivot đó và báo cáo cảnh báo.
  - **Dòng tiêu đề cột** (dùng làm ngữ cảnh nhận diện và cho quy tắc theo cột): tự đoán trong 10 dòng đầu. Đó là dòng đầu tiên có ít nhất 2 ô chữ và không có ô số; không thấy thì coi như không có tiêu đề.
  - **Hyperlink:** quét đích liên kết (`mailto:`, `tel:`, web) và chữ gợi ý; giá trị bị thay thì đích liên kết đổi theo (người dùng chọn 2026-12-11).
  - **Dữ liệu nhúng:** gỡ file Excel nhúng của biểu đồ; quét alt text của ảnh/hình và chữ trong SmartArt (người dùng chọn 2026-12-11).
  - **Liên kết tới file Excel khác:** xóa bản giá trị lưu sẵn, giữ liên kết (người dùng chọn 2026-12-11).
  - **Tiêu đề Bảng Excel** bị thay mà trùng tên: thêm số 2, 3… (ô tiêu đề đổi theo), công thức tham chiếu tên cột cũ được sửa sang tên mới. Nhóm giá trị trong pivot cũng được làm rỗng (người dùng chọn 2026-12-11).
  - **Ô số bị thay** đổi thành ô chữ, giữ định dạng. Chuỗi dùng chung không còn ô nào dùng thì bị xóa nội dung, để giá trị gốc không còn trong file.
- **Chi tiết docx** (người dùng chọn 2026-12-11, plan 11):
  - **Nơi quét:** thân văn bản, bảng, header/footer, footnote/endnote, text box, comment, chữ ẩn, chữ chèn/xóa (tracked), đích và chữ gợi ý của hyperlink, mã trường (field code, vd. `HYPERLINK "mailto:…"`), alt text của ảnh/hình, chữ SmartArt và biểu đồ, content control và bản sao trong custom XML, khối dựng sẵn (glossary). Quét theo **từng đoạn**, ghép các run nên giá trị bị tách định dạng vẫn nhận ra.
  - **Tracked changes:** file xuất **chấp nhận mọi thay đổi** (chữ bị xóa gỡ hẳn, chữ chèn thành chữ thường, bỏ đánh dấu đổi định dạng). Chữ bị xóa vẫn được quét để báo cáo.
  - **Ghép run khi thay:** giá trị mới lấy định dạng của run chứa ký tự đầu; phần ở các run sau bị cắt.
  - **Vị trí:** theo đoạn/bảng (vd. "Thân văn bản · đoạn 15", "Bảng 2 · dòng 3 · cột 1", "Header trang đầu", "Footnote 4", "Comment 2"); không đoán số trang.
  - **Ngữ cảnh từ khóa:** ngoài chữ cùng đoạn, xét đoạn liền trước cùng khu vực nếu đoạn đó ngắn (≤ 50 ký tự). Ô bảng dưới dòng tiêu đề dùng tiêu đề cột.
  - **Biểu đồ và đối tượng nhúng:** giống xlsx - xóa dữ liệu lưu sẵn của biểu đồ, gỡ file Excel kèm biểu đồ; đối tượng nhúng (OLE) bị gỡ nội dung, giữ ảnh xem trước, báo cáo cảnh báo.
- **Chi tiết xls** (người dùng chọn 2026-12-11, plan 12):
  - **Xuất ra `.xlsx`**, dựng lại từ những gì ExcelDataReader đọc được: giá trị ô, tên và thứ tự sheet, sheet ẩn/rất ẩn, sheet đang mở, dòng/cột ẩn, độ rộng cột, chiều cao dòng, ô gộp, căn lề (ngang/dọc/thụt lề), định dạng số/ngày, header/footer. **Mất:** font, màu, viền, xuống dòng trong ô (wrap), chart sheet.
  - **Nơi quét:** ô (kể cả sheet/dòng/cột ẩn), header/footer. Áp dụng đủ quy tắc cột/điều kiện dòng như xlsx.
  - **Công thức:** ghi kết quả thành giá trị (kết quả chữ vẫn được quét); ô lỗi giữ mã lỗi (`#N/A`…).
  - **Phần không đọc được** (công thức, comment, hình vẽ/ảnh/text box/biểu đồ, hyperlink, data validation, tên vùng, macro, chart sheet) không được quét nhưng **không còn trong file xuất** (không rò rỉ). App **báo cụ thể từng loại và số lượng** (đếm từ bản ghi BIFF); không đếm được (file lạ) thì báo câu chung.
  - Metadata của file .xls (tác giả, công ty…) không chép sang file xuất.

#### F02 - Phát hiện tự động
| Loại | Quy tắc nhận diện (đề xuất) |
|---|---|
| SĐT di động VN | 10 số, đầu `03/05/07/08/09`; chấp nhận `+84`/`84`, dấu cách, chấm, gạch (`0912.345.678`, `+84 912 345 678`) |
| SĐT bàn | `02x` + 8 số (10-11 số) |
| Email | Chuẩn RFC đơn giản hóa; cả trong hyperlink `mailto:` |
| CCCD | 12 số; 3 số đầu là mã tỉnh hợp lệ (001-096); số thứ 4 là mã giới tính/thế kỷ; số 5-6 là năm sinh → dùng để giảm nhận nhầm |
| CMND | 9 số (hoặc 12 số mẫu cũ) - dễ nhầm với số khác → nên kết hợp từ khóa ngữ cảnh ("CMND", "số CM") |
- Mỗi kết quả có **mức tin cậy** (cao/trung bình): khớp định dạng + có từ khóa ngữ cảnh gần đó ("SĐT:", "ĐT", "CCCD số") → cao. (đề xuất - đã xác nhận 2026-12-11)
- Người dùng bật/tắt từng loại. (đề xuất - đã xác nhận 2026-12-11)
- **Bộ quy tắc mặc định** (người dùng chọn 2026-12-11, theo mockup): bật cả 4 loại; SĐT và Email → mã giả nhất quán `[SĐT_001]`/`[EMAIL_001]`; CCCD và CMND → che toàn bộ.
- Rủi ro nhận nhầm: mã đơn hàng, số hóa đơn, số tiền 9-12 chữ số... → cần F05 xem trước và F07 whitelist.
- **Chính sách nhận diện** (người dùng chọn 2026-12-11, plan 03):
  - Mức tin cậy theo độ chặt định dạng: Email luôn Cao. Di động đúng đầu số nhà mạng (032-039, 052/055/056/058/059, 070/076-079, 081-089, 09x): Cao. Máy bàn `02x`: Trung bình, có từ khóa thì Cao. CCCD đúng cấu trúc (mã tỉnh, giới tính/thế kỷ 0-3, năm sinh không ở tương lai): Cao, sai cấu trúc thì bỏ qua. CMND 9 số: Trung bình, có từ khóa thì Cao.
  - Tổng đài `1900`/`1800` + 4 hoặc 6 số: phát hiện là SĐT, mức Trung bình (có từ khóa thì Cao). Số tổng đài của mình thì thêm vào allowlist.
  - 9 chữ số (SĐT bị Excel làm mất số 0): chỉ xét khi **cả ô/đoạn** là đúng 9 số và đầu số di động hợp lệ. Có từ khóa CMND → CMND. Có từ khóa SĐT → SĐT mức Cao. Không có từ khóa → SĐT mức Trung bình. Chuỗi 9 số nằm giữa câu chỉ xét là CMND.
  - Từ khóa ngữ cảnh: không phân biệt hoa/thường, không phân biệt dấu, khớp nguyên từ. Tìm trong 30 ký tự đứng trước giá trị và trong tiêu đề cột. Danh sách:
    - SĐT: sđt, sdt, đt, điện thoại, di động, dđ, mobile, phone, tel, hotline, zalo, liên hệ.
    - CCCD: cccd, căn cước, số định danh, định danh cá nhân.
    - CMND: cmnd, chứng minh, cmt, số cm.
  - CMND 12 số mẫu cũ (cùng cấu trúc CCCD) được báo là CCCD. CCCD/CMND chỉ bắt dãy số liền, không có dấu cách hay chấm xen giữa.

#### F03 - Quy tắc do người dùng đặt
Xác nhận 2026-12-11: MVP hỗ trợ **cả 5 kiểu**, có thể kết hợp nhiều quy tắc:
1. **Từ khóa / danh sách giá trị**: xóa mọi chỗ có "Công ty ABC", danh sách tên khách hàng dán vào.
2. **Mẫu (pattern)**: dạng đơn giản cho người không biết kỹ thuật (vd. `KH-####`) và dạng regex cho người rành.
3. **Theo cột Excel**: xóa/che toàn bộ cột có tiêu đề "Họ tên", "Địa chỉ"...
4. **Theo điều kiện dòng**: xóa cả dòng nếu cột "Trạng thái" = "Nội bộ".
5. **Theo ngữ cảnh**: xóa giá trị đứng sau nhãn "Người liên hệ:".
- Quy tắc Từ khóa / danh sách (người dùng chọn 2026-12-11): mặc định **không phân biệt hoa/thường** và **khớp nguyên từ** ("An" không khớp trong "Anh"); vẫn phân biệt dấu tiếng Việt. Mỗi quy tắc chỉnh riêng được.
- **Chi tiết mức văn bản** (người dùng chọn 2026-12-11, plan 05):
  - Kết quả từ quy tắc riêng luôn có mức tin cậy **Cao**.
  - **Mẫu đơn giản**: `#` = 1 chữ số, `A` = 1 chữ cái (kể cả chữ có dấu), `*` = 1 chữ hoặc số. Ký tự khác là chữ cố định, so không phân biệt hoa/thường. Khoảng trắng trong mẫu khớp một hay nhiều khoảng trắng. Mẫu chỉ khớp nguyên cụm (`KH-####` không khớp trong `KH-12345`).
  - **Regex**: sai cú pháp thì form không cho lưu. Mỗi lần so khớp giới hạn 200 ms/đoạn. Quá giờ thì dừng đoạn đó, giữ các kết quả đã tìm được và báo cáo ghi "quy tắc X không quét hết". Phân biệt hoa/thường như người dùng viết (`(?i)` để bỏ). Lấy cả đoạn khớp.
  - **Từ khóa**: bỏ khoảng trắng đầu/cuối, bỏ dòng trống và trùng lặp. Khoảng trắng giữa các từ khớp một hay nhiều khoảng trắng bất kỳ. Từ khóa chồng nhau thì lấy từ dài hơn.
  - **Sau nhãn**: nhãn không phân biệt hoa/thường, vẫn phân biệt dấu, khớp nguyên từ ở bất kỳ đâu ("Tên" không khớp trong "Tênh", nhưng có khớp trong "Họ tên: An", người dùng chọn 2026-12-11). Dấu `:` / `-` / `–` / `=` sau nhãn có hay không đều được. Chỉ xử lý giá trị, giữ nhãn, bỏ khoảng trắng đầu/cuối. Kết thúc:
    - "Hết dòng" = tới chỗ xuống dòng hoặc hết ô/đoạn.
    - "Dấu phẩy / chấm" dừng ở `,` `;` `!` `?`, ở `.` theo sau là khoảng trắng/hết đoạn, hoặc ở chỗ xuống dòng.
    - "N từ" không qua dòng mới.
    - Nhãn ở cuối dòng thì không lấy dòng sau.
  - Văn bản gõ kiểu Unicode tổ hợp (chữ + dấu rời) vẫn khớp từ khóa/nhãn/mẫu viết kiểu dựng sẵn.
- **Chi tiết theo cột / điều kiện dòng** (người dùng chọn 2026-12-11, plan 10):
  - **Bảng Word** cũng áp 2 kiểu quy tắc này (người dùng chọn 2026-12-11, plan 11): dòng tiêu đề là nhóm dòng "lặp tiêu đề" ở đầu bảng (lấy dòng cuối nhóm), không có thì dòng 1.
  - Dòng tiêu đề lấy theo cách đoán ở F01 (xlsx). Sheet không có tiêu đề thì 2 kiểu quy tắc này không áp; báo cáo ghi "không tìm thấy dòng tiêu đề". Dòng tiêu đề và các dòng phía trên không bị xử lý.
  - Khớp tiêu đề cột: tiêu đề **chứa** cụm đã nhập, khớp nguyên từ, không phân biệt hoa/thường, vẫn phân biệt dấu. Nhiều cột khớp thì áp cho tất cả.
  - Áp lên giá trị ô (cả ô số) và hằng chuỗi trong công thức; ghi chú/comment không tính. Kết quả phủ cả nội dung ô (bỏ khoảng trắng đầu/cuối).
  - Điều kiện dòng: ô ở cột điều kiện **bằng** giá trị sau khi bỏ khoảng trắng đầu/cuối và gộp khoảng trắng, không phân biệt hoa/thường, phân biệt dấu; ô công thức ở cột điều kiện không xét.
  - "Xóa cả dòng" = **giữ dòng**, xử lý mọi ô có chữ/số trong dòng bằng cách xử lý của quy tắc ("Xóa hẳn" → dòng trống). Không gỡ dòng khỏi sheet.
  - Quy tắc không hợp lệ (danh sách rỗng, mẫu rỗng, regex sai, số từ < 1, tiêu đề cột trống, giá trị điều kiện trống) không được lưu. Nếu có sẵn trong profile thì bị bỏ qua khi quét và được báo lại.

#### F04 - Cách xử lý (xác nhận 2026-12-11: làm đủ các cách dưới đây)
| Cách | Ví dụ `0912345678` | Khi nào dùng |
|---|---|---|
| Xóa hẳn | `` | Chỉ cần loại bỏ |
| Che toàn bộ | `**********` | Giữ độ dài, dễ thấy đã che |
| Che một phần | `091****678` | Vẫn cần nhận dạng sơ bộ |
| Thay nhãn | `[SĐT]` | Gửi cho AI/đối tác, giữ ngữ nghĩa |
| Giả lập nhất quán | `[SĐT_001]` (cùng số → cùng mã) | Dữ liệu test, phân tích mà vẫn giữ quan hệ |
| Dữ liệu giả cùng định dạng | `0387654321` | Dữ liệu test cần "trông thật" |
- Mỗi loại dữ liệu có thể chọn cách xử lý riêng.
- **Chi tiết** (người dùng chọn 2026-12-11, plan 04):
  - Che (toàn bộ hay một phần) chỉ che chữ và số bằng `*`, giữ dấu cách/chấm/gạch/@ (`0912 345 678` → `**** *** ***`).
  - Che một phần theo loại: SĐT giữ 3 số đầu và 3 số cuối (`091****678`); Email giữ ký tự đầu và cả tên miền (`n***@gmail.com`); CCCD/CMND giữ 3 số cuối (`*********789`); quy tắc riêng giữ ký tự đầu và cuối. Giá trị dưới 10 ký tự chữ/số giữ ít hơn để luôn che ít nhất một nửa; ≤ 2 ký tự chữ/số thì che hết.
  - Mã giả: 3 chữ số tăng dần (`[SĐT_001]`, quá 999 thành `[SĐT_1000]`), quy tắc riêng cũng đánh số (`[KHACH_HANG_001]`). Cùng giá trị viết khác kiểu cho cùng mã (`0912 345 678` ≡ `+84912345678`; email, từ khóa không phân biệt hoa/thường). Đánh số theo thứ tự file → vị trí.
  - Nhãn mặc định khi quy tắc không đặt nhãn: `SĐT`, `EMAIL`, `CCCD`, `CMND`, quy tắc riêng `DỮ_LIỆU`.
  - Dữ liệu giả: ngẫu nhiên mỗi lần chạy, nhất quán trong một lô, không tính ngược được. Giữ nguyên bố cục của giá trị gốc. SĐT giả có đầu số hợp lệ; CCCD giả đúng cấu trúc; email giả dùng tên miền `example.com`; quy tắc riêng giữ hình dạng (`KH-1234` → `QX-8071`). Không trùng giá trị gốc hay dữ liệu giả khác. Veil ghi nhớ các giá trị đã sinh để bước kiểm chứng F20 bỏ qua.

#### F05 - Xem trước & duyệt (xác nhận 2026-12-11: bắt buộc có trong MVP)
- Danh sách kết quả: loại, giá trị (đã che một phần), vị trí (trang/đoạn hoặc sheet!ô), đoạn ngữ cảnh xung quanh.
- Bỏ chọn từng kết quả; "bỏ qua giá trị này ở mọi nơi" (thêm vào whitelist).
- **Chi tiết** (người dùng chọn 2026-12-14, plan 16):
  - Gom theo giá trị trên cả lô (loại + quy tắc + giá trị chuẩn hóa, như mã giả). Giá trị hiển thị là cách viết gặp nhiều nhất.
  - Độ tin cậy giữ 2 mức Cao/Trung bình, **cả hai chọn sẵn**; ô tóm tắt "Tin cậy trung bình" để lọc nhanh (không có mức Thấp).
  - Bỏ chọn theo giá trị **và từng vị trí**; giá trị có vị trí bị bỏ là "Một phần".
  - Đổi cách xử lý riêng cho một giá trị (chỉ trong lần duyệt, không ghi vào bộ quy tắc).
  - Mỗi giá trị có lý do phát hiện (định dạng, từ khóa ngữ cảnh, tiêu đề cột, quy tắc riêng), ngữ cảnh ~40 ký tự mỗi bên (chỉ trong RAM) và kết quả xem trước; mã giả xem trước khớp lúc xuất, dữ liệu giả chỉ là ví dụ.
  - Duyệt khi đang quét: file quét xong sau khi mở màn Duyệt chỉ được báo, bấm "Thêm vào" mới nạp; quyết định cũ giữ nguyên.
  - Đổi bộ quy tắc / quét lại cả danh sách thì phiên duyệt bắt đầu lại.
  - (người dùng chọn 2026-12-14, plan 19) "Ẩn giá trị khi duyệt" trong Cài đặt là trạng thái lúc mở màn Duyệt/Xuất; nút con mắt ở màn Duyệt chỉ đổi tạm cho phiên đó, không lưu; đổi trong Cài đặt khi đang duyệt thì áp ngay.

#### F07 - Danh sách ngoại lệ (allowlist)
- So khớp **chuẩn hóa** (người dùng chọn 2026-12-11): SĐT/CCCD/CMND chỉ so phần chữ số (bỏ dấu cách, chấm, gạch; `+84`/`84` đầu số ≡ `0`), nên `1900 6868`, `19006868` và `1900.6868` là cùng một giá trị. Email và từ khóa so không phân biệt hoa/thường.
- "Luôn bỏ qua" ở màn Duyệt (người dùng chọn 2026-12-14, plan 16): **lưu ngay** vào danh sách ngoại lệ của bộ quy tắc đang dùng, có Hoàn tác; không quét lại. Giá trị đã có sẵn trong danh sách ngoại lệ chỉ hiện một dòng tổng số lần được giữ nguyên.
- Màn Quy tắc (người dùng chọn 2026-12-14, plan 18): nhập **Giá trị + Ghi chú** (tùy chọn), Enter để thêm; giá trị đã có (so chuẩn hóa) → báo "đã có trong danh sách"; × xóa ngay, có Hoàn tác.

#### F08 - Bộ quy tắc & màn Quy tắc (người dùng chọn 2026-12-14, plan 18)
- **Lưu ngay** mọi thay đổi (bật/tắt, cách xử lý, thêm/sửa/xóa quy tắc, ngoại lệ); không có nút Lưu.
- **Một bộ "đang dùng" chung cả app** (màn Quy tắc, Làm sạch file, Dán văn bản; lưu `LastProfileName`). Đổi bộ khi màn Làm sạch có kết quả → hỏi quét lại; từ chối thì vẫn giữ bộ mới (bộ dùng chung), kết quả cũ giữ và màn Làm sạch báo "Quét lại".
- Bộ đang dùng bị sửa khi màn Làm sạch đã có kết quả: giữ kết quả cũ, InfoBar "Bộ quy tắc đã thay đổi · Quét lại"; file thêm sau dùng bộ mới; phiên Duyệt đang mở giữ nguyên. Dán văn bản làm sạch lại ngay (mã giả phiên giữ nguyên).
- Menu bộ: Nhập file, Xuất file (.json), Đổi tên, Nhân bản ("Tên (bản sao)", trùng thêm số), Xóa (hỏi; hết bộ → tạo lại Mặc định), Khôi phục Mặc định (chỉ khi đang chọn Mặc định, hỏi). Tạo bộ mới: hỏi tên, nội dung như Mặc định, thành bộ đang dùng.
- Quy tắc riêng: Sửa (cả bấm đúp) / Nhân bản / Xóa (không hỏi, có Hoàn tác); không đổi thứ tự, quy tắc mới thêm cuối. Tên bắt buộc, không trùng tên quy tắc riêng khác trong bộ (không phân biệt hoa/thường).
- Nhãn mã giả/thay nhãn tự sinh từ tên (bỏ dấu, viết hoa, nối `_`: "Người liên hệ" → `NGUOI_LIEN_HE`) tới khi người dùng sửa ô Nhãn; loại có sẵn giữ SĐT/EMAIL/CCCD/CMND.
- Từ khóa: mỗi dòng một từ khóa + 2 checkbox "Phân biệt hoa/thường" (tắt), "Khớp nguyên từ" (bật).
- "Thử với văn bản" cho Từ khóa / Mẫu / Sau nhãn (tô đoạn khớp sau 0,3 giây ngừng gõ, chỉ trong RAM); Theo cột / Điều kiện dòng thay bằng ghi chú mô tả điều kiện.

#### Kết quả trùng/chồng lấn (người dùng chọn 2026-12-11, plan 06)
- Áp dụng cho mọi detector (có sẵn và quy tắc riêng). **Đoạn dài hơn thắng**: đoạn nằm trọn trong đoạn khác bị bỏ. Hai đoạn chồng một phần thì gộp thành một, lấy loại và cách xử lý của đoạn dài hơn, nên không sót ký tự nào. Trùng khít thì ưu tiên tin cậy Cao, rồi quy tắc đứng trước trong bộ quy tắc.
- Xử lý chồng lấn trước, lọc ngoại lệ sau: giá trị ngoại lệ nằm trong một kết quả dài hơn bị che cùng kết quả đó.

#### F18 - Dán văn bản (người dùng chọn 2026-12-11, plan 06)
- Không có bước duyệt: làm sạch ngay, **che cả kết quả tin cậy Trung bình**.
- Mã giả nhất quán **suốt phiên**: cùng giá trị cho cùng `[SĐT_001]` qua nhiều lần dán, tới khi đóng app hoặc bấm "Bắt đầu lại". Bảng ánh xạ chỉ nằm trong bộ nhớ.
- Giá trị do Veil sinh trong phiên (mã giả, dữ liệu giả) không bị che lại khi dán lại văn bản đã làm sạch.
- Giá trị nằm trong danh sách ngoại lệ được giữ nguyên và được nêu riêng (vd. "1900 6868 nằm trong danh sách ngoại lệ").
- Văn bản xử lý theo từng dòng, giữ nguyên kiểu xuống dòng.

#### F09 - Xử lý hàng loạt & song song (đề xuất - đã xác nhận 2026-12-11)
- Quy mô thực tế (xác nhận 2026-12-11): **tới 20-30 sheet/file, mỗi sheet vài nghìn tới vài chục nghìn dòng** (~ tới 1 triệu ô/file).
- Hệ quả (đề xuất - đã xác nhận 2026-12-11):
  - **Quét song song theo sheet** bên trong 1 file (quét là việc tốn CPU, các sheet độc lập); **ghi file kết quả tuần tự** (1 file chỉ ghi được bởi 1 luồng).
  - Đọc file theo kiểu streaming/tiết kiệm bộ nhớ, không nạp toàn bộ định dạng khi chỉ cần quét.
  - Màn hình duyệt phải chịu được **hàng chục nghìn kết quả**: danh sách ảo (virtualized), lọc theo loại/sheet/độ tin cậy, **gom nhóm theo giá trị** (1 SĐT xuất hiện 500 lần = 1 dòng duyệt).
- **Nạp file** (người dùng chọn 2026-12-14, plan 15): thả hoặc chọn là **quét ngay**; file thêm trong lúc quét được quét ở lượt sau với cùng bộ quy tắc. Thư mục lấy **cả thư mục con**, bỏ file tạm `~$*`, file/thư mục ẩn hoặc hệ thống, thư mục `Veil_cleaned`; chỉ nhận .docx/.xlsx/.xls. File không hỗ trợ (chọn trực tiếp) và file trùng bị bỏ qua, báo một dòng. Bỏ được mọi file trừ file đang quét. Đổi bộ quy tắc khi đã có kết quả → hỏi rồi quét lại cả danh sách.
- **Gần đây** (người dùng chọn 2026-12-14, plan 17): ở trạng thái trống, 10 file gốc gần nhất được xuất thành công (đường dẫn + thời điểm), trùng → lên đầu, file không còn → ẩn; "Thêm lại" thêm và quét ngay; "Xóa lịch sử".
- Song song **theo file**: hàng đợi nhiều file, chạy N file cùng lúc (N mặc định = số nhân CPU - 1, tối đa 4; cho chỉnh trong cài đặt). (người dùng chọn 2026-12-14, plan 19) Cài đặt có stepper 1-16 + "Dùng tự động"; áp từ lượt quét/xuất tiếp theo. Mỗi file xử lý độc lập nên 1 file lỗi không làm hỏng file khác.
- Giao diện không bị treo khi đang quét (quét chạy nền), có thanh tiến độ theo file và theo sheet (xlsx), nút **Tạm dừng** và **Hủy**. Hủy khi quét: file đã quét xong giữ kết quả, file còn lại "Đã hủy" (plan 14); nút "Quét tiếp" quét lại riêng các file đã hủy (plan 15). Có ước lượng thời gian còn lại khi đã có ≥ 1 file xong và chạy ≥ 5 giây.
- Xem trước khi chạy nhiều file: bảng tổng hợp theo file (số phát hiện theo loại) → bấm vào file để duyệt chi tiết, hoặc "Duyệt tất cả" cho kết quả độ tin cậy cao.
- Bộ quy tắc và cách xử lý áp dụng chung cho cả lô; mã giả nhất quán (`[SĐT_001]`) dùng chung cho cả lô để cùng 1 số ở nhiều file ra cùng mã.

#### F20 - Kiểm chứng sau khi xuất (thêm 2026-12-11)
- Sau khi ghi file mới, Veil quét lại file đó bằng cùng profile (bỏ qua các giá trị trong allowlist và các mã/nhãn do chính Veil chèn vào).
- Kết quả theo file: "Đã kiểm chứng - 0 phát hiện còn sót" hoặc "Còn N phát hiện" kèm nút "Xem": (plan 17) hộp thoại liệt kê loại, vị trí, giá trị (ẩn được), ngữ cảnh + nút "Mở file"; không quét/xuất lại.
- Bật mặc định, tắt được trong Cài đặt (và ở màn Xuất; hai nơi cùng một giá trị). Lý do: công cụ redaction phổ biến (Acrobat) từng bị phát hiện để sót dữ liệu ẩn.
- (người dùng chọn 2026-12-11, plan 14) Giá trị người dùng đã cố ý bỏ qua ở màn Duyệt được **đếm riêng** ("0 phát hiện còn sót · 2 giá trị bạn đã bỏ qua"); chỉ phần sót thật mới là cảnh báo. Kiểm chứng chạy trên file tạm trước khi đổi tên; còn sót thì file vẫn được lưu.

#### F10 - Xóa thông tin ẩn (metadata) (người dùng chọn 2026-12-11, plan 13)
- Chạy sau khi ghi file mới (`MetadataCleaner`), không đụng file gốc. Công tắc tổng "Xóa thông tin ẩn của file" + 5 mục chọn riêng:
  - **Tác giả, người sửa cuối** (mặc định bật): người tạo/sửa cuối; nếu giữ comment, tên người viết comment/ghi chú ô/threaded comment đổi thành "Tác giả 1, 2..." (viết tắt TG1...), đánh số theo file, cùng tên → cùng số; chữ "Tên:" đầu ghi chú ô cũng đổi; `fileSharing` userName.
  - **Công ty, người quản lý** (bật).
  - **Comment và ghi chú ô** (bật): gỡ hẳn comment Word (kể cả dấu đánh dấu trong văn bản, people.xml), ghi chú ô, threaded comment, persons của Excel; form control trong VML được giữ.
  - **Thuộc tính tùy chỉnh** (tắt): `custom.xml`, biến tài liệu Word (`docVars`).
  - **Sheet và dòng/cột ẩn** (tắt): **bỏ ẩn** (sheet ẩn/rất ẩn, dòng, cột hiện ra; cột rộng 0 được đặt lại độ rộng mặc định); không xóa dữ liệu.
- **Luôn xóa, kể cả khi tắt công tắc tổng** (chứa dữ liệu gốc chưa che): ảnh xem trước (thumbnail), nhật ký sửa của Excel (`xl/revisions`).
- **Luôn xóa khi bật công tắc tổng** (không có checkbox, màn Xuất ghi chú): tiêu đề/chủ đề/từ khóa/mô tả/danh mục; ngày tạo/sửa/in, số lần lưu, thời gian sửa, rsid của Word, ngày giờ comment; đường dẫn file (`absPath`), template, HyperlinkBase, cài đặt máy in.
- Tracked changes Word luôn được chấp nhận (F01, plan 11) nên không có mục "Lịch sử sửa" riêng.
- .xls: file xuất là xlsx do Veil dựng nên không mang thuộc tính tài liệu cũ; vẫn áp mục bỏ ẩn.
- Báo cáo: đếm số mục đã xóa theo nhóm (`MetadataReport`), không chứa giá trị.
- Chưa làm: EXIF/GPS trong ảnh nhúng, chữ ẩn Word (`w:vanish`), tên view tùy chỉnh, `zeroHeight` (dòng ẩn mặc định).

#### F06 - Xuất kết quả (xác nhận 2026-12-11 theo đề xuất)
- **Nguyên tắc cốt lõi (người dùng nhấn mạnh 2026-12-11): file gốc không bao giờ bị sửa.** Mọi thao tác xóa/thay đổi chỉ áp dụng lên **file mới** được xuất ra; mặc định lưu `ten_file_cleaned.docx` trong **thư mục con `Veil_cleaned` cạnh file gốc**; chọn được "cùng thư mục file gốc" hoặc thư mục tùy chọn; hậu tố `_cleaned` chỉnh được (người dùng chọn 2026-12-11, plan 14).
- (plan 14) Tên đích đã tồn tại hoặc trùng trong lô → **tự thêm số** `ten_cleaned (2).docx`, không bao giờ ghi đè. `.xls` → `ten_cleaned.xlsx`. Ghi vào file tạm cùng thư mục rồi mới đổi tên; lỗi/hủy thì xóa file tạm. File gốc bị sửa sau khi quét → báo lỗi "hãy quét lại" cho file đó. Hủy khi đang xuất: giữ file đã xuất xong.
- Giữ nguyên định dạng (font, màu, bảng, công thức không liên quan, độ rộng cột).
- (người dùng chọn 2026-12-14, plan 17) Màn Xuất: tùy chọn nơi lưu (ComboBox 3 chế độ), hậu tố, metadata, kiểm chứng **lưu ngay làm mặc định**. Chỉ xuất các file đang ở màn Duyệt; file còn đang quét/chưa "Thêm vào" được báo trước và không xuất. Đang xuất: tiến độ từng file + Hủy (giữ file đã xong). Xuất xong không quay lại duyệt; "Làm sạch file khác" xóa danh sách. "Mở thư mục": một thư mục mở luôn (chọn sẵn file), nhiều thư mục → menu chọn. "Lưu báo cáo" mở hộp lưu, tên gợi ý `Veil_BaoCao_yyyyMMdd_HHmm.xlsx` trong thư mục file xuất đầu tiên.
- Báo cáo tóm tắt: số lượng theo loại, theo file. Báo cáo **không chứa giá trị gốc** (nếu không thì báo cáo lại thành file nhạy cảm).
- (người dùng chọn 2026-12-11, plan 14) "Lưu báo cáo" ghi file **Excel .xlsx**, 3 sheet: Tóm tắt, Từng file, **Vị trí** (luôn kèm: file, vị trí, loại, quy tắc theo mã, cách xử lý; không có giá trị gốc/giá trị mới). Kèm cảnh báo: quy tắc không hợp lệ, regex quá giờ, sheet không thấy dòng tiêu đề, phần bị mất khi chuyển .xls, tracked changes/đối tượng nhúng/pivot/biểu đồ được xử lý.

## 4. Đối tượng dữ liệu chính (đề xuất - đã xác nhận 2026-12-11)
- **Tài liệu (Document)**: đường dẫn, loại file, trạng thái xử lý.
- **Quy tắc (Rule)**: loại (có sẵn/từ khóa/pattern/cột/điều kiện), bật/tắt, cách xử lý.
- **Bộ quy tắc (Profile)**: tên, tập Rule, whitelist. Lưu thành file để chia sẻ cho đồng nghiệp. (plan 14) Tên không phân biệt hoa/thường; nhập trùng tên → "Tên (2)"; file của phiên bản mới hơn bị từ chối. Bộ "Mặc định" sửa được, có khôi phục; xóa hết thì tự tạo lại.
- **Kết quả phát hiện (Finding)**: tài liệu, vị trí, loại, giá trị, mức tin cậy, được duyệt hay không.
- **Phiên xử lý (Job)**: danh sách tài liệu, profile dùng, thời gian, báo cáo.

## 5. Quy trình & trạng thái
Luồng chính (đề xuất - đã xác nhận 2026-12-11):
`Chọn file` → `Chọn/chỉnh profile quy tắc` → `Quét` → `Xem trước & duyệt` → `Xuất file sạch` → `Xem báo cáo`

## 6. Yêu cầu phi chức năng
- **Nền tảng (xác nhận 2026-12-11):** Desktop, **Windows trước, macOS sau** → chọn công nghệ chạy được cả hai.
- **Cài đặt:** máy nhân viên **bị khóa quyền admin** → phải có bản **portable / cài cho user hiện tại không cần admin**.
- **File .xls:** xuất ra `.xlsx` (xác nhận 2026-12-11).
- **Offline:** (đề xuất - đã xác nhận 2026-12-11) **Không gửi dữ liệu ra ngoài máy**, không telemetry chứa nội dung file. Đây là điểm bán hàng chính và phù hợp quy định bảo vệ dữ liệu cá nhân.
- **Không lưu nội dung nhạy cảm**: log/cache/lịch sử không chứa giá trị gốc. (đề xuất - đã xác nhận 2026-12-11)
- **Quy mô:** tới 20-30 sheet × vài chục nghìn dòng mỗi file; nhiều file mỗi lần.
- **Đo được (plan 20, 2026-12-14, Release, máy 16 nhân):** xlsx 30 sheet × 30.000 dòng (~1 triệu ô, 129k phát hiện) quét 2,4-3,9 giây, RAM đỉnh 330-800 MB; xuất + kiểm chứng 9,5-15,5 giây; docx 150k đoạn quét < 0,6 giây; xls 65.536 dòng quét < 2,2 giây; màn Duyệt nạp 100k phát hiện 0,6 giây, mỗi thao tác < 100 ms. Đạt tiêu chí < 1 phút, < 2 GB.
- **Ngôn ngữ giao diện:** Tiếng Việt (đề xuất thêm tiếng Anh sau - đã xác nhận 2026-12-11)
- **Thời hạn:** MVP càng sớm càng tốt → ưu tiên công nghệ quen thuộc, ít rủi ro.
- **Thương mại sau này:** chưa làm license/auto-update trong MVP, nhưng không chọn thứ cản trở (vd. thư viện có license cấm dùng thương mại).

## 7. Ngoài phạm vi
- MVP không xử lý: ảnh, PDF, OCR, nhận diện họ tên/địa chỉ bằng AI (F12), loại dữ liệu mở rộng (F11), khôi phục (F16/F19), CLI (F17), macOS, license, đồng bộ cloud, tài khoản người dùng, so sánh file (Phase 2).

## 8. Phase 2 - So sánh 2 file (F13, F14) - ý tưởng (đề xuất - đã xác nhận 2026-12-11)
- **docx**: so sánh theo đoạn và theo từ, hiển thị 2 cột song song hoặc gộp (thêm xanh / xóa đỏ); tùy chọn bỏ qua khác biệt khoảng trắng, hoa/thường, định dạng.
- **xlsx**: so sánh theo ô (cùng vị trí) **hoặc theo cột khóa** (vd. mã KH) để phát hiện dòng thêm/xóa/sửa dù thứ tự dòng thay đổi; so sánh cả công thức hay chỉ giá trị; so sánh theo từng sheet.
- Điều hướng "khác biệt tiếp theo", thống kê số thay đổi.
- Xuất báo cáo khác biệt (Excel/HTML/docx có đánh dấu).
- Dùng để kiểm chứng làm sạch (F14): đảm bảo chỉ dữ liệu nhạy cảm bị đổi, không thay đổi gì khác.

## 9. Giải pháp có sẵn trên thị trường (để cân nhắc)
- **Word "Inspect Document"**: chỉ xóa metadata/comment, không tìm SĐT/CCCD.
- **Adobe Acrobat Redact**: mạnh nhưng chỉ cho PDF, trả phí.
- **Microsoft Presidio** (mã nguồn mở): thư viện phát hiện PII, cần lập trình, hỗ trợ tiếng Việt và giấy tờ VN yếu.
- **Word Compare / Excel Spreadsheet Compare** (có sẵn trong Office bản Pro): đã đáp ứng một phần F13.
- → Khoảng trống: công cụ **offline, giao diện đơn giản, hiểu định dạng giấy tờ VN, làm việc trực tiếp với docx/xlsx và giữ định dạng**.

## 10. Câu hỏi còn mở
- [x] Q1. Người dùng: nhân viên/người dùng AI, làm sạch trước khi gửi đối tác hoặc AI (2026-12-11)
- [x] Q2. F03: cả 5 kiểu (2026-12-11)
- [x] Q3. F04: làm theo đề xuất, đủ 6 cách (2026-12-11)
- [x] Q4. F05: cần xem trước & duyệt (2026-12-11)
- [x] Q5. Vài sheet × vài nghìn dòng/file; song song → đề xuất ở F09 (đã xác nhận 2026-12-11)
- [x] Q6. Windows trước, macOS sau; máy khóa admin; .xls → .xlsx (2026-12-11)
- [x] Q7. Cá nhân trước, có thể thương mại sau (2026-12-11)
- [x] Q8. Giữ file gốc nguyên vẹn; F16/F19 để sau (2026-12-11)
- [x] Q9. F10, F18 vào MVP (2026-12-11)
- [x] Q10. Người dùng + Claude; MVP càng sớm càng tốt (2026-12-11)
- [x] Q11. Tên sản phẩm: **Veil**; tên trong code `Veil.*`, file chạy `Veil.exe` (2026-12-11, ADR-009/010)
