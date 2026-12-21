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
| F02 | Phát hiện tự động dữ liệu nhạy cảm có sẵn: SĐT, email, CCCD/CMND; từ 2026-12-17 thêm 12 loại mở rộng (F11) | MVP | Người dùng nêu |
| F03 | Quy tắc do người dùng tự đặt: cả 5 kiểu (a-e) ở chi tiết F03 | MVP | Người dùng xác nhận 2026-12-11 |
| F04 | Chọn cách xử lý: xóa / che / thay nhãn / giả lập (đủ 6 cách) | MVP | Người dùng xác nhận 2026-12-11 |
| F05 | Xem trước & duyệt kết quả trước khi áp dụng | MVP | Người dùng xác nhận 2026-12-11 |
| F06 | Xuất file sạch (giữ định dạng, không ghi đè bản gốc) + báo cáo tóm tắt | MVP | Người dùng xác nhận 2026-12-11 (theo đề xuất) |
| F07 | Danh sách ngoại lệ (whitelist) - giá trị không bao giờ xóa | MVP | Người dùng xác nhận 2026-12-11 (theo đề xuất) |
| F08 | Lưu/nạp bộ quy tắc (profile) để dùng lại | MVP | Người dùng xác nhận 2026-12-11 (theo đề xuất) |
| F09 | Xử lý hàng loạt nhiều file / cả thư mục, xử lý song song | MVP | Xác nhận 2026-12-11; cách song song xem chi tiết F09 |
| F10 | Xóa metadata file (tác giả, công ty, lịch sử sửa, comment) | MVP | Xác nhận 2026-12-11 |
| F11 | Phát hiện thêm loại dữ liệu: STK ngân hàng, số thẻ, MST, hộ chiếu, BHXH, ngày sinh, biển số xe | Đã làm (MVP+, #22, 2026-12-17) | (đề xuất - đã xác nhận 2026-12-11). Người dùng kéo vào làm ngay 2026-12-17 (plan 22), kèm 5 loại thêm: mã thẻ BHYT, giấy phép lái xe, địa chỉ IP, địa chỉ MAC, bí mật kỹ thuật (khóa API, token, mật khẩu...); chi tiết ở F02 |
| F12 | Phát hiện họ tên người, địa chỉ (cần NLP/model offline cho tiếng Việt) | Sau | (đề xuất - đã xác nhận 2026-12-11) |
| F13 | So sánh khác biệt 2 file | Sau (Phase 2) | Người dùng nêu |
| F14 | So sánh "trước - sau làm sạch" để kiểm chứng | Sau (Phase 2) | (đề xuất - đã xác nhận 2026-12-11) |
| F15 | Hỗ trợ thêm định dạng: csv, txt, pptx, pdf (text), ảnh/PDF scan (OCR) | Sau | (đề xuất - đã xác nhận 2026-12-11) |
| F16 | Pseudonymize có thể khôi phục (file mapping mã hóa bằng mật khẩu) | Đã làm (#24, 2026-12-21) | 2026-12-11: để sau. 2026-12-21: người dùng kéo vào làm (plan 24, ADR-019): khôi phục file AI đã sửa, giữ thay đổi của AI; chi tiết ở F16 + F19 |
| F17 | Chế độ dòng lệnh (CLI) để tích hợp script/tự động | Sau | (đề xuất - đã xác nhận 2026-12-11) |
| F18 | Dán văn bản → làm sạch → copy vào AI (không cần file) | MVP | Xác nhận 2026-12-11 |
| F19 | Khôi phục câu trả lời AI: thay `[SĐT_001]` về giá trị gốc dựa trên mapping của phiên | Đã làm (#24, 2026-12-21) | 2026-12-11: để sau. 2026-12-21: làm cùng F16 (plan 24) |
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
    - **ô ngày** (ô số có định dạng ngày): chỉ quét khi **tiêu đề cột có từ khóa ngày sinh/năm sinh** (người dùng chọn 2026-12-17, plan 22), đọc thành chữ `dd/MM/yyyy` (tính cả hệ ngày 1904; số seri < 1 là giờ và seri 60 là ngày 29/2/1900 không có thật nên bỏ qua). Ô ngày ở cột khác không được quét và không bị đụng. Đoán dòng tiêu đề vẫn coi ô ngày như ô không phải chữ;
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
  - **Ô số và ô ngày bị thay** đổi thành ô chữ, giữ định dạng; ô ngày không bị thay vẫn là ô số. Chuỗi dùng chung không còn ô nào dùng thì bị xóa nội dung, để giá trị gốc không còn trong file.
- **Chi tiết docx** (người dùng chọn 2026-12-11, plan 11):
  - **Nơi quét:** thân văn bản, bảng, header/footer, footnote/endnote, text box, comment, chữ ẩn, chữ chèn/xóa (tracked), đích và chữ gợi ý của hyperlink, mã trường (field code, vd. `HYPERLINK "mailto:…"`), alt text của ảnh/hình, chữ SmartArt và biểu đồ, content control và bản sao trong custom XML, khối dựng sẵn (glossary). Quét theo **từng đoạn**, ghép các run nên giá trị bị tách định dạng vẫn nhận ra.
  - **Tracked changes:** file xuất **chấp nhận mọi thay đổi** (chữ bị xóa gỡ hẳn, chữ chèn thành chữ thường, bỏ đánh dấu đổi định dạng). Chữ bị xóa vẫn được quét để báo cáo.
  - **Ghép run khi thay:** giá trị mới lấy định dạng của run chứa ký tự đầu; phần ở các run sau bị cắt.
  - **Vị trí:** theo đoạn/bảng (vd. "Thân văn bản · đoạn 15", "Bảng 2 · dòng 3 · cột 1", "Header trang đầu", "Footnote 4", "Comment 2"); không đoán số trang.
  - **Ngữ cảnh từ khóa:** ngoài chữ cùng đoạn, xét đoạn liền trước cùng khu vực nếu đoạn đó ngắn (≤ 50 ký tự). Ô bảng dưới dòng tiêu đề dùng tiêu đề cột.
  - **Biểu đồ và đối tượng nhúng:** giống xlsx - xóa dữ liệu lưu sẵn của biểu đồ, gỡ file Excel kèm biểu đồ; đối tượng nhúng (OLE) bị gỡ nội dung, giữ ảnh xem trước, báo cáo cảnh báo.
- **Chi tiết xls** (người dùng chọn 2026-12-11, plan 12):
  - **Xuất ra `.xlsx`**, dựng lại từ những gì ExcelDataReader đọc được: giá trị ô, tên và thứ tự sheet, sheet ẩn/rất ẩn, sheet đang mở, dòng/cột ẩn, độ rộng cột, chiều cao dòng, ô gộp, căn lề (ngang/dọc/thụt lề), định dạng số/ngày, header/footer. **Mất:** font, màu, viền, xuống dòng trong ô (wrap), chart sheet.
  - **Nơi quét:** ô (kể cả sheet/dòng/cột ẩn), header/footer. Áp dụng đủ quy tắc cột/điều kiện dòng như xlsx. Ô ngày (định dạng ngày được giữ khi chuyển) quét theo tiêu đề cột ngày sinh như xlsx (plan 22).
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
| Số thẻ (`PaymentCard`) | 13-19 số, liền hoặc nhóm bằng một dấu cách/gạch; đầu số Visa 4, Mastercard 51-55/2221-2720, Amex 34/37 (15 số), JCB 3528-3589, UnionPay 62, Napas 9704 (16/19 số); **Luhn đúng** |
| STK ngân hàng (`BankAccount`) | 6-19 số, liền hoặc nhóm bằng dấu cách/chấm/gạch; **bắt buộc từ khóa** |
| MST (`TaxCode`) | 10 số, `10 số-3 số` (chi nhánh), 12 số (MST cá nhân = số CCCD); có số kiểm tra |
| Hộ chiếu (`Passport`) | 1 chữ in hoa + 7 số (mẫu VN); có từ khóa nhận 1-2 chữ + 6-9 số |
| BHXH (`SocialInsurance`) | 10 số; **bắt buộc từ khóa** |
| BHYT (`HealthInsurance`) | Thẻ cũ 15 ký tự: 2 chữ + mức 1-5 + 12 số; thẻ mới 10 số (cần từ khóa BHYT) |
| GPLX (`DriverLicense`) | 12 số; có từ khóa nhận thêm 0-2 chữ + 6-12 số (mẫu cũ); **bắt buộc từ khóa** |
| Ngày sinh (`DateOfBirth`) | Số (`dd/mm/yyyy`, `d-m-yyyy`, `dd.mm.yyyy`, `yyyy-mm-dd`), chữ (`ngày 05 tháng 3 năm 1990`), chỉ năm; **bắt buộc từ khóa** |
| Biển số xe (`LicensePlate`) | Mã tỉnh 11-99 + seri + số (`30A-123.45`, `59X1-123.45`, `29LD-12345`) |
| IP (`IpAddress`) | IPv4 (có thể kèm `/nn`), IPv6 |
| MAC (`MacAddress`) | 6 cặp hex cùng dấu ngăn `:` hoặc `-`, hoặc `xxxx.xxxx.xxxx` |
| Bí mật kỹ thuật (`Secret`) | Khóa API có tiền tố, JWT/Bearer/khóa riêng PEM, mật khẩu/OTP/PIN sau nhãn, chuỗi kết nối hoặc URL có mật khẩu |
- Mỗi kết quả có **mức tin cậy** (cao/trung bình): khớp định dạng + có từ khóa ngữ cảnh gần đó ("SĐT:", "ĐT", "CCCD số") → cao. (đề xuất - đã xác nhận 2026-12-11)
- Người dùng bật/tắt từng loại. (đề xuất - đã xác nhận 2026-12-11)
- **Bộ quy tắc mặc định** (người dùng chọn 2026-12-11, theo mockup): bật cả 4 loại; SĐT và Email → mã giả nhất quán `[SĐT_001]`/`[EMAIL_001]`; CCCD và CMND → che toàn bộ.
- **Bộ quy tắc mặc định từ 2026-12-17** (người dùng chọn 2026-12-17, plan 22): 16 loại có sẵn, bật cả 16, id `builtin.<kebab>` (vd. `builtin.bank-account`). Cách xử lý mặc định **theo nhóm**:
  - SĐT, Email, STK, số thẻ, IP, MAC → mã giả (`[SĐT_001]`, `[EMAIL_001]`, `[STK_001]`, `[THẺ_001]`, `[IP_001]`, `[MAC_001]`);
  - CCCD, CMND, hộ chiếu, GPLX, MST, BHXH, BHYT, ngày sinh, biển số → che toàn bộ;
  - bí mật kỹ thuật → thay nhãn `[BÍ_MẬT]`.
- **Nhóm loại dữ liệu** (người dùng chọn 2026-12-17, plan 22; ADR-017): Liên hệ (SĐT, Email), Giấy tờ tùy thân (CCCD, CMND, hộ chiếu, GPLX, MST, BHXH, BHYT), Tài chính (STK, số thẻ), Khác (ngày sinh, biển số, IP, MAC, bí mật kỹ thuật); quy tắc riêng là nhóm thứ 5, không nằm trong 16 loại. Nhóm dùng để xếp màn Quy tắc, ô lọc màn Duyệt, tóm tắt bộ quy tắc và màu chip.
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
- **Chính sách nhận diện các loại mở rộng** (người dùng chọn 2026-12-17, plan 22):
  - **Bắt buộc từ khóa** cho loại không có cấu trúc riêng (STK, BHXH, GPLX, ngày sinh), vì rất dễ nhầm với số tiền, mã đơn, ngày tháng thông thường: không có từ khóa trong 30 ký tự đứng trước hoặc ở tiêu đề cột thì bỏ qua. Cách khớp từ khóa như trên (không phân biệt hoa/thường và dấu, nguyên từ). Loại có cấu trúc kiểm tra được (số thẻ, MST dạng `-NNN`, BHYT thẻ cũ, biển số, MAC, IPv6, khóa API có tiền tố) không cần từ khóa.
  - **Số thẻ:**
    - 13-19 số, liền hoặc nhóm bằng **một** loại dấu ngăn (một dấu cách hoặc một dấu gạch) suốt cả dãy.
    - Đầu số Visa 4, Mastercard 51-55/2221-2720, Amex 34/37 (15 số), JCB 3528-3589, UnionPay 62, Napas 9704 (16/19 số); phải đúng độ dài của mạng thẻ và **đúng Luhn**. Riêng Napas 9704 sai Luhn thì chỉ báo khi có từ khóa.
    - Các nhóm số thừa đứng sau số thẻ (vd. CVV `4111 1111 1111 1111 123`) bị cắt về dãy dài nhất còn hợp lệ.
    - Tin cậy Cao. Từ khóa: số thẻ, thẻ, card, visa, mastercard, atm, napas.
    - **Số thẻ hợp lệ (đầu số + độ dài + Luhn) không bao giờ bị báo là STK**, dù đứng cạnh từ khóa ngân hàng ("Vietcombank, thẻ 5555 5555 5555 4444" là số thẻ; người dùng chọn 2026-12-17, plan 22).
  - **STK ngân hàng:**
    - 6-19 số liền, hoặc nhóm bằng cùng một dấu: chấm/gạch cần ≥ 2 nhóm, dấu cách cần ≥ 3 nhóm.
    - **Bắt buộc từ khóa**; tin cậy Cao. Từ khóa: stk, số tài khoản, tài khoản, tk, số tk, account, a/c và tên ngân hàng phổ biến (vietcombank, vcb, techcombank, tcb, bidv, vietinbank, agribank, mbbank, mb bank, acb, tpbank, vpbank, sacombank, hdbank, vib, shb, ocb, msb, seabank, eximbank, lpbank, shinhan).
    - Số tiền không có từ khóa (`1.234.567`) không bị báo.
  - **MST:**
    - 10 số, `10 số-3 số` (mã chi nhánh) hoặc 12 số. Mã chi nhánh `-000` bị loại. Số kiểm tra (10 số đầu): trọng số 31, 29, 23, 19, 17, 13, 7, 5, 3; số kiểm tra = 10 − (tổng mod 11), kết quả 10 là sai.
    - **Có từ khóa** (mst, mã số thuế, mã số doanh nghiệp, tax code): cả 3 dạng → Cao; 12 số đứng sau từ khóa MST được báo là MST, không phải CCCD.
    - **Không có từ khóa**: chỉ dạng `10 số-3 số` có số kiểm tra đúng → Trung bình; 10 số trơn và 12 số bị bỏ qua (MST doanh nghiệp thường công khai, lại trùng độ dài với SĐT/BHXH).
  - **Hộ chiếu:** có từ khóa (hộ chiếu, passport, số hc) → Cao, nhận 1-2 chữ in hoa + 6-9 số. Không có từ khóa: chỉ dạng VN (1 chữ **B, C hoặc N** + 7 số) → Trung bình; mã như `HD2024001` cần từ khóa.
  - **BHXH:** 10 số, bắt buộc từ khóa (bhxh, bảo hiểm xã hội, sổ bhxh, mã số bhxh); Cao.
  - **BHYT:** thẻ cũ 15 ký tự (2 chữ + mức 1-5 + 12 số, cho phép một dấu cách giữa các phần) → Cao, không cần từ khóa; thẻ mới 10 số chỉ khi có từ khóa BHYT (bhyt, bảo hiểm y tế, thẻ bhyt) → Cao.
  - **GPLX:** 12 số; có từ khóa nhận thêm 0-2 chữ + 6-12 số (mẫu cũ). Bắt buộc từ khóa (gplx, giấy phép lái xe, bằng lái, driver license/licence, driving licence); Cao.
  - **Ngày sinh:**
    - Dạng số `dd/mm/yyyy`, `d-m-yyyy`, `dd.mm.yyyy` (một dấu ngăn suốt), `yyyy-mm-dd`; dạng chữ `ngày 05 tháng 3 năm 1990`; chỉ năm (`1990`) **chỉ khi có từ khóa "năm sinh"**.
    - Ngày phải có thật, năm ≥ 1900, không ở tương lai. Phần được báo **bắt đầu từ số ngày** (chữ "ngày" nằm ngoài).
    - **Bắt buộc từ khóa** (ngày sinh, sinh ngày, ngày tháng năm sinh, ns, dob, date of birth, birthday; năm sinh cho cả dạng đủ ngày và dạng chỉ năm); Cao. Cột Excel kiểu ngày xem F01.
  - **Biển số xe:**
    - Mã tỉnh 11-99 + seri (1-2 chữ in hoa, có thể thêm 1 số, hoặc LD/NG/QT/NN...) + 4 số hoặc 5 số (`123.45`); Cao.
    - Dạng đủ có gạch hoặc dạng `ddd.dd`/5 số (`30A-123.45`, `59X1-123.45`, `29LD-12345`) không cần từ khóa. `59-X1 123.45` (gạch giữa tỉnh và seri) chỉ nhận khi seri là chữ + số hoặc hai chữ.
    - Dạng liền (`30A12345`) và dạng dấu cách + 4 số (`12A 2024`, dễ nhầm số phòng hay năm) cần từ khóa (biển số, bks, bsx, biển kiểm soát).
  - **IP:**
    - IPv4: 4 phần 0-255 không có số 0 đứng đầu, có thể kèm `/nn` (`/nn` không hợp lệ thì bị cắt khỏi kết quả). Không từ khóa → Trung bình; có từ khóa (ip, địa chỉ ip, server, host, máy chủ, gateway) → Cao. Cả 4 phần chỉ một chữ số (`1.2.3.4`, thường là số mục hay số phiên bản) thì bắt buộc từ khóa.
    - IPv6: cần `::` hoặc ≥ 5 nhóm, và có chữ hex (hoặc `::`); loại dạng giờ `12:30:45`; Cao.
  - **MAC:** 6 cặp hex cùng một dấu ngăn `:` hoặc `-`, hoặc dạng `xxxx.xxxx.xxxx`; Cao. Giá trị chỉ gồm chữ số thập phân (`12-34-56-78-90-12`, `1234.5678.9012`) thì ở dạng nào cũng cần từ khóa "mac". Dãy dính liền thêm nhóm hex khác (IPv6, chuỗi cặp dài hơn) bị loại.
  - **Bí mật kỹ thuật** (tất cả Cao; chỉ báo giá trị, không báo nhãn):
    - **Khóa API có tiền tố:** `AKIA`/`ASIA` + 16, `ghp_`/`gho_`/`ghu_`/`ghs_`/`ghr_` + 36, `github_pat_...`, `AIza` + 35, `xox[abprs]-...`, `sk-...` (gồm `sk-ant-`, `sk-proj-`), `sk_live_`/`rk_live_`/`sk_test_`/`rk_test_`. `sk-` cần có ít nhất một chữ số hoặc chữ hoa.
    - **JWT** (`eyJ...`), **`Bearer <token>`** (token ≥ 16 ký tự và có chữ số hoặc chữ hoa) và khối **khóa riêng PEM** (`-----BEGIN ... PRIVATE KEY-----` ... `END`) trong cùng một đoạn.
    - **Giá trị sau nhãn:**
      - Nhãn không phân biệt hoa/thường và dấu, nguyên từ. Nhãn nhận dấu `:`/`=`/`-`/`–` hoặc chỉ khoảng trắng: mật khẩu, mk, password, passwd, pwd, otp, mã otp, mã pin. Khi chỉ có khoảng trắng, giá trị phải **trông giống bí mật** (chữ ASCII, có số/ký hiệu hoặc lẫn hoa thường) để câu văn như "mật khẩu phải có 8 ký tự" không bị bắt.
      - Nhãn chung chung: pass, pin, secret, token, api key, client secret, access token bắt buộc có `:` hoặc `=`. `DB_PASSWORD=...` và `Password=...;` / `Pwd=...;` trong chuỗi kết nối đều khớp.
      - Giá trị chạy tới khoảng trắng, `;` hoặc `,`; có nháy thì tới nháy đóng (có thể chứa khoảng trắng). Tối thiểu 4 ký tự. Giá trị giữ chỗ (`trống`, `none`, `null`, `****`...) và từ tiếng Việt thường bị bỏ qua.
    - **Mật khẩu trong URL** (`scheme://user:pass@host`): chỉ phần `pass`, giữ tên người dùng.
  - **Trùng khít một đoạn** (vd. 12 số vừa là CCCD vừa là MST/GPLX): **loại có từ khóa ngữ cảnh/tiêu đề cột thắng**; không bên nào có hoặc cả hai đều có thì giữ luật cũ (Cao thắng, rồi quy tắc đứng trước trong bộ). Xem mục "Kết quả trùng/chồng lấn".
  - **Hạn chế đã biết (ghi nhận 2026-12-17):**
    - "tài khoản 1.234.567 đồng" vẫn bị báo là STK vì có từ khóa "tài khoản" (dương tính giả đã biết); số tiền không có từ khóa thì không.
    - Một từ khóa ngày sinh phủ được nhiều ngày trong 30 ký tự: "Ngày sinh 05/03/1990, ngày vào làm 12/05/2020" có thể báo luôn ngày thứ hai. Người dùng bỏ chọn ở màn Duyệt hoặc đưa vào ngoại lệ.
    - Khối PEM bị tách mỗi dòng một đoạn (file txt, các đoạn Word): chỉ bắt được dòng BEGIN/END; dòng thân base64 đứng riêng không được báo (chỉ xét khi dòng BEGIN nằm trong cùng đoạn).
    - Mật khẩu không có nháy mà chứa khoảng trắng chỉ lấy tới khoảng trắng đầu tiên; "Mã OTP của bạn là 123456" (nhãn và giá trị cách nhau bằng chữ) không khớp.
    - Họ tên, địa chỉ vẫn chưa nhận diện (F12).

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
  - Áp lên giá trị ô (cả ô số) và hằng chuỗi trong công thức. Ô ngày chỉ được xét khi tiêu đề cột có từ khóa ngày sinh/năm sinh (F01), nên quy tắc "Theo cột 'Ngày sinh'" cũng xử lý được cột ngày dạng ngày; cột ngày khác thì không; ghi chú/comment không tính. Kết quả phủ cả nội dung ô (bỏ khoảng trắng đầu/cuối).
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
  - **Che một phần các loại mở rộng** (người dùng chọn 2026-12-17, plan 22; vẫn áp luật "che ít nhất một nửa"):
    - Số thẻ, STK: giữ 4 số cuối (`**** **** **** 1111`).
    - Ngày sinh: giữ năm, che ngày/tháng (`**/**/1990`); chỉ có năm thì che hết.
    - Biển số: giữ 2 số đầu là mã tỉnh (`30*-***.**`).
    - Bí mật có tiền tố (`ghp_`, `AKIA`, `sk-`, `eyJ`, `Bearer `...): giữ tiền tố, che phần còn lại. Bí mật không có tiền tố (mật khẩu, OTP, PIN sau nhãn) **che hết**, vì giữ vài ký tự sẽ lộ nửa mật khẩu hoặc gần hết OTP.
    - MST, hộ chiếu, BHXH, BHYT, GPLX, IP, MAC: giữ 3 ký tự chữ/số cuối.
  - Mã giả: 3 chữ số tăng dần (`[SĐT_001]`, quá 999 thành `[SĐT_1000]`), quy tắc riêng cũng đánh số (`[KHACH_HANG_001]`). Cùng giá trị viết khác kiểu cho cùng mã (`0912 345 678` ≡ `+84912345678`; email, từ khóa không phân biệt hoa/thường). Đánh số theo thứ tự file → vị trí.
  - Nhãn mặc định khi quy tắc không đặt nhãn: `SĐT`, `EMAIL`, `CCCD`, `CMND`, quy tắc riêng `DỮ_LIỆU`; các loại mở rộng (plan 22): `STK`, `THẺ`, `MST`, `HỘ_CHIẾU`, `BHXH`, `BHYT`, `GPLX`, `NGÀY_SINH`, `BIỂN_SỐ`, `IP`, `MAC`, `BÍ_MẬT`.
  - Dữ liệu giả: ngẫu nhiên mỗi lần chạy, nhất quán trong một lô, không tính ngược được. Giữ nguyên bố cục của giá trị gốc. SĐT giả có đầu số hợp lệ; CCCD giả đúng cấu trúc; email giả dùng tên miền `example.com`; quy tắc riêng giữ hình dạng (`KH-1234` → `QX-8071`). Không trùng giá trị gốc hay dữ liệu giả khác. Veil ghi nhớ các giá trị đã sinh để bước kiểm chứng F20 bỏ qua.
  - **Dữ liệu giả các loại mở rộng** (người dùng chọn 2026-12-17, plan 22; giữ bố cục như trên): số thẻ giữ số đầu của mạng thẻ và đúng Luhn; MST đúng số kiểm tra và giữ `-NNN`; BHYT giữ 2 chữ + mức; hộ chiếu giữ chữ đầu; biển số có mã tỉnh ngẫu nhiên 11-99 và giữ hình dạng seri; ngày sinh cùng cách viết, tuổi 18-70; IP lấy từ dải dành cho tài liệu (`192.0.2.x`, `198.51.100.x`, `203.0.113.x`; IPv6 `2001:db8::`) nên không trỏ tới máy thật; MAC là địa chỉ quản trị cục bộ (`02:...`); khóa bí mật giữ tiền tố, phần còn lại ngẫu nhiên theo hình dạng; STK, BHXH, GPLX là số ngẫu nhiên cùng độ dài.

#### F05 - Xem trước & duyệt (xác nhận 2026-12-11: bắt buộc có trong MVP)
- Danh sách kết quả: loại, giá trị (đã che một phần), vị trí (trang/đoạn hoặc sheet!ô), đoạn ngữ cảnh xung quanh.
- Bỏ chọn từng kết quả; "bỏ qua giá trị này ở mọi nơi" (thêm vào whitelist).
- **Chi tiết** (người dùng chọn 2026-12-14, plan 16):
  - Gom theo giá trị trên cả lô (loại + quy tắc + giá trị chuẩn hóa, như mã giả). Giá trị hiển thị là cách viết gặp nhiều nhất.
  - Độ tin cậy giữ 2 mức Cao/Trung bình, **cả hai chọn sẵn**; ô tóm tắt "Tin cậy trung bình" để lọc nhanh (không có mức Thấp).
  - Bỏ chọn theo giá trị **và từng vị trí**; giá trị có vị trí bị bỏ là "Một phần".
  - Đổi cách xử lý riêng cho một giá trị (chỉ trong lần duyệt, không ghi vào bộ quy tắc).
  - Mỗi giá trị có lý do phát hiện (định dạng, từ khóa ngữ cảnh, tiêu đề cột, quy tắc riêng), ngữ cảnh ~40 ký tự mỗi bên (chỉ trong RAM) và kết quả xem trước; mã giả xem trước khớp lúc xuất, dữ liệu giả chỉ là ví dụ.
  - (người dùng chọn 2026-12-17, plan 22) Ô tóm tắt/lọc theo nhóm: Tất cả, SĐT, Email, **Giấy tờ** (CCCD, CMND, hộ chiếu, MST, BHXH, BHYT, GPLX; trước đây là "CCCD/CMND"), **Tài chính** (STK, số thẻ), **Khác** (ngày sinh, biển số, IP, MAC, bí mật), Quy tắc riêng, Tin cậy trung bình. Tìm theo chữ số áp cho mọi loại số.
  - Duyệt khi đang quét: file quét xong sau khi mở màn Duyệt chỉ được báo, bấm "Thêm vào" mới nạp; quyết định cũ giữ nguyên.
  - Đổi bộ quy tắc / quét lại cả danh sách thì phiên duyệt bắt đầu lại.
  - (người dùng chọn 2026-12-14, plan 19) "Ẩn giá trị khi duyệt" trong Cài đặt là trạng thái lúc mở màn Duyệt/Xuất; nút con mắt ở màn Duyệt chỉ đổi tạm cho phiên đó, không lưu; đổi trong Cài đặt khi đang duyệt thì áp ngay.

#### F07 - Danh sách ngoại lệ (allowlist)
- So khớp **chuẩn hóa** (người dùng chọn 2026-12-11): SĐT/CCCD/CMND chỉ so phần chữ số (bỏ dấu cách, chấm, gạch; `+84`/`84` đầu số ≡ `0`), nên `1900 6868`, `19006868` và `1900.6868` là cùng một giá trị. Email và từ khóa so không phân biệt hoa/thường.
- **Chuẩn hóa theo loại** (người dùng chọn 2026-12-17, plan 22; dùng chung cho ngoại lệ, mã giả và gom giá trị ở màn Duyệt):
  - SĐT, CCCD, CMND: chữ số, `+84`/`84` đầu số ≡ `0`.
  - MST, BHXH, GPLX, STK, số thẻ: chỉ lấy chữ số (không đổi `84` thành `0`), nên `4111 1111 1111 1111` ≡ `4111-1111-1111-1111`; MST `0101234567-001` ≡ `0101234567001`.
  - Hộ chiếu, biển số, BHYT: chữ và số viết hoa, bỏ dấu ngăn (`30a-123.45` ≡ `30A12345`).
  - Ngày sinh: theo ngày thật (`05/03/1990` ≡ `5-3-1990` ≡ `1990-03-05`).
  - MAC: 12 chữ số hex, bỏ dấu ngăn, không phân biệt hoa/thường (`AA:BB:...` ≡ `aa-bb-...`).
  - Bí mật: so **đúng từng ký tự, phân biệt hoa/thường**.
  - IP và các loại còn lại: chữ thường, bỏ khoảng trắng đầu/cuối.
  - Tìm theo chữ số ở màn Duyệt áp cho mọi loại số (SĐT, CCCD, CMND, MST, BHXH, GPLX, STK, số thẻ).
- "Luôn bỏ qua" ở màn Duyệt (người dùng chọn 2026-12-14, plan 16): **lưu ngay** vào danh sách ngoại lệ của bộ quy tắc đang dùng, có Hoàn tác; không quét lại. Giá trị đã có sẵn trong danh sách ngoại lệ chỉ hiện một dòng tổng số lần được giữ nguyên.
- Màn Quy tắc (người dùng chọn 2026-12-14, plan 18): nhập **Giá trị + Ghi chú** (tùy chọn), Enter để thêm; giá trị đã có (so chuẩn hóa) → báo "đã có trong danh sách"; × xóa ngay, có Hoàn tác.

#### F08 - Bộ quy tắc & màn Quy tắc (người dùng chọn 2026-12-14, plan 18)
- **Lưu ngay** mọi thay đổi (bật/tắt, cách xử lý, thêm/sửa/xóa quy tắc, ngoại lệ); không có nút Lưu.
- **Một bộ "đang dùng" chung cả app** (màn Quy tắc, Làm sạch file, Dán văn bản; lưu `LastProfileName`). Đổi bộ khi màn Làm sạch có kết quả → hỏi quét lại; từ chối thì vẫn giữ bộ mới (bộ dùng chung), kết quả cũ giữ và màn Làm sạch báo "Quét lại".
- Bộ đang dùng bị sửa khi màn Làm sạch đã có kết quả: giữ kết quả cũ, InfoBar "Bộ quy tắc đã thay đổi · Quét lại"; file thêm sau dùng bộ mới; phiên Duyệt đang mở giữ nguyên. Dán văn bản làm sạch lại ngay (mã giả phiên giữ nguyên).
- Menu bộ: Nhập file, Xuất file (.json), Đổi tên, Nhân bản ("Tên (bản sao)", trùng thêm số), Xóa (hỏi; hết bộ → tạo lại Mặc định), Khôi phục Mặc định (chỉ khi đang chọn Mặc định, hỏi). Tạo bộ mới: hỏi tên, nội dung như Mặc định, thành bộ đang dùng.
- **Tự nâng cấp bộ quy tắc cũ** (người dùng chọn 2026-12-17, plan 22; ADR-017): bộ lưu bởi bản cũ (kể cả "Mặc định" từ v0.1.0) thiếu loại có sẵn nào thì khi nạp (và khi nhập file) Veil **tự thêm quy tắc loại đó, bật sẵn, với cách xử lý mặc định theo nhóm**, đặt sau quy tắc có sẵn cuối cùng của bộ; không đổi hay dời quy tắc đang có. Quy tắc đã có thì tắt hay bật đều giữ nguyên (người dùng tắt là quyết định của họ). Bộ được ghi lại nguyên tử một lần (nên chỉ báo một lần); ghi lỗi (vd. thư mục chỉ đọc) thì ghi log, bộ vẫn dùng được và được nâng cấp lại lần sau. Báo cho người dùng: InfoBar ở màn Làm sạch file "Đã thêm N loại dữ liệu mới vào bộ quy tắc "X" (bật sẵn). Xem ở màn Quy tắc." với nút "Mở Quy tắc", hiện một lần; nhập file thì thông báo hiện ở màn Quy tắc.
- **Màn Quy tắc chia nhóm** (người dùng chọn 2026-12-17, plan 22): loại có sẵn xếp 4 mục có tiêu đề và số loại: Liên hệ (2), Giấy tờ tùy thân (7), Tài chính (2), Khác (5); mỗi loại có tiêu đề, chú thích và ví dụ cách xử lý riêng.
- **Tóm tắt bộ quy tắc theo nhóm** (người dùng chọn 2026-12-17, plan 22): thẻ bộ quy tắc ở màn Làm sạch file và dòng tóm tắt ở màn Dán văn bản gom theo nhóm thay vì mỗi loại một dòng. Thẻ: mỗi nhóm có loại bật một dòng "Tên nhóm (số loại bật)" + cách xử lý ("Nhiều cách" khi các loại trong nhóm khác nhau). Dòng chữ: các nhóm cùng cách gộp lại, vd. "Liên hệ, Tài chính → mã giả · Giấy tờ → che toàn bộ · Khác → nhiều cách". Số đếm "Đã phát hiện" và chip kết quả cũng theo nhóm (SĐT, Email và quy tắc riêng giữ dòng riêng).
- Quy tắc riêng: Sửa (cả bấm đúp) / Nhân bản / Xóa (không hỏi, có Hoàn tác); không đổi thứ tự, quy tắc mới thêm cuối. Tên bắt buộc, không trùng tên quy tắc riêng khác trong bộ (không phân biệt hoa/thường).
- Nhãn mã giả/thay nhãn tự sinh từ tên (bỏ dấu, viết hoa, nối `_`: "Người liên hệ" → `NGUOI_LIEN_HE`) tới khi người dùng sửa ô Nhãn; loại có sẵn giữ SĐT/EMAIL/CCCD/CMND.
- Từ khóa: mỗi dòng một từ khóa + 2 checkbox "Phân biệt hoa/thường" (tắt), "Khớp nguyên từ" (bật).
- "Thử với văn bản" cho Từ khóa / Mẫu / Sau nhãn (tô đoạn khớp sau 0,3 giây ngừng gõ, chỉ trong RAM); Theo cột / Điều kiện dòng thay bằng ghi chú mô tả điều kiện.

#### Kết quả trùng/chồng lấn (người dùng chọn 2026-12-11, plan 06)
- Áp dụng cho mọi detector (có sẵn và quy tắc riêng). **Đoạn dài hơn thắng**: đoạn nằm trọn trong đoạn khác bị bỏ. Hai đoạn chồng một phần thì gộp thành một, lấy loại và cách xử lý của đoạn dài hơn, nên không sót ký tự nào. Trùng khít thì ưu tiên đoạn có **từ khóa ngữ cảnh hoặc tiêu đề cột** (người dùng chọn 2026-12-17, plan 22; vd. 12 số sau "MST" là MST chứ không phải CCCD), rồi tin cậy Cao, rồi quy tắc đứng trước trong bộ quy tắc; khi cả hai hoặc không bên nào có từ khóa thì từ khóa không phân biệt được.
- Xử lý chồng lấn trước, lọc ngoại lệ sau: giá trị ngoại lệ nằm trong một kết quả dài hơn bị che cùng kết quả đó.

#### F18 - Dán văn bản (người dùng chọn 2026-12-11, plan 06)
- Không có bước duyệt: làm sạch ngay, **che cả kết quả tin cậy Trung bình**.
- Mã giả nhất quán **suốt phiên**: cùng giá trị cho cùng `[SĐT_001]` qua nhiều lần dán, tới khi đóng app hoặc bấm "Bắt đầu lại". Bảng ánh xạ chỉ nằm trong bộ nhớ.
- Giá trị do Veil sinh trong phiên (mã giả, dữ liệu giả) không bị che lại khi dán lại văn bản đã làm sạch.
- Giá trị nằm trong danh sách ngoại lệ được giữ nguyên và được nêu riêng (vd. "1900 6868 nằm trong danh sách ngoại lệ").
- Văn bản xử lý theo từng dòng, giữ nguyên kiểu xuống dòng.

#### F16 + F19 - Khôi phục dữ liệu đã che (người dùng chọn 2026-12-21, plan 24, ADR-019)
- Bối cảnh: người dùng gửi file/văn bản đã làm sạch cho AI, AI sửa rồi trả về. Veil đưa giá trị gốc trở lại, **giữ nguyên mọi thay đổi của AI** (nội dung, định dạng, bố cục) vì chỉ thay chữ của mã.
- Chỉ khôi phục **mã giả** (`[SĐT_001]`). Màn Xuất có công tắc "Cho phép khôi phục": bật thì lần xuất đó mọi quy tắc dùng mã giả, và Veil lưu **một file khóa `.veilkey` cho cả lô** vào thư mục dữ liệu app.
- File khóa **bắt buộc mật khẩu** (nhập 2 lần lúc đặt). Mật khẩu được lưu bằng Windows DPAPI trên tài khoản hiện tại nên không phải nhập lại; Cài đặt có "Quên mật khẩu đã lưu". Khóa nhập từ máy khác thì hỏi mật khẩu.
- Khóa giữ đến khi người dùng xóa tay. Màn Khôi phục liệt kê khóa (ngày tạo, số mã, tên file nguồn khi đã mở khóa), có Nhập khóa, Xuất khóa, Xóa (hỏi lại).
- Màn **Khôi phục**: chọn một hoặc nhiều file AI trả về (docx, xlsx, xls) hoặc dán văn bản; Veil gợi ý khóa **khớp nhất** (chứa nhiều mã có trong file nhất), người dùng chọn được khóa khác. Kết quả ghi ra file mới cạnh file AI trả về, hậu tố `_restored`, không ghi đè; không sửa metadata của file AI.
- So khớp: mã đúng nguyên văn tự thay. Mã viết lệch nhẹ (bỏ/thêm ngoặc, đổi hoa/thường, bỏ dấu, thêm khoảng trắng, `-` thay `_`) vào danh sách **Cần xem lại** (ngữ cảnh, vị trí, giá trị đề xuất có thể ẩn), Chấp nhận/Bỏ qua từng mục hoặc "Chấp nhận tất cả". Chỉ tìm các nhãn có trong khóa.
- Một mã ứng nhiều cách viết của cùng giá trị (`0912 345 678` và `+84912345678`) → trả về **cách viết gặp đầu tiên** lúc xuất, ưu tiên cách viết dạng chữ (ô số Excel mất số 0 đầu nên chỉ dùng khi không có dạng chữ; 2026-12-21).
- Excel: ô gốc là số/ngày và cả ô chỉ còn đúng một mã → trả về **kiểu gốc** (số/ngày, giữ định dạng ô AI đặt); mã nằm giữa chữ → thay dạng chữ. Ô ngày mà AI đổi sang định dạng không phải ngày → ghi chữ `dd/MM/yyyy` (2026-12-21).
- Word: khôi phục **giữ nguyên Track changes** của AI, thay mã cả trong phần thêm/xóa (2026-12-21); làm sạch vẫn chấp nhận mọi thay đổi.
- Khôi phục **không dọn dẹp** như làm sạch: giữ object nhúng, giá trị tính sẵn của công thức, bộ nhớ đệm biểu đồ/pivot; chỉ thay chữ của mã (2026-12-21).
- Báo cáo: số đã khôi phục, cần duyệt, **mã AI làm mất** (có trong khóa, không có trong file), **mã lạ** (dạng mã nhưng không có trong khóa). Báo cáo chỉ hiện mã, không hiện giá trị; log chỉ ghi số đếm.
- F19 ở màn Dán văn bản: "Khôi phục câu trả lời của AI" dùng mã của phiên đang mở (chỉ trong RAM tới khi đóng app hoặc "Bắt đầu lại"); mã viết lệch duyệt tại chỗ.
- Màn Dán văn bản có công tắc **"Cho phép khôi phục"** (mặc định bật, lưu trong settings): bật thì mọi giá trị trong phiên thành mã giả; tắt thì theo bộ quy tắc. (2026-12-21)
- Mã lạ chỉ được báo khi viết đúng dạng `[NHÃN_n]`; dạng lệch của số không có trong khóa không báo. (2026-12-21)
- Nút **"Copy lời dặn cho AI"** ở màn Xuất (sau khi xuất) và Dán văn bản: nhắc AI giữ nguyên từng mã, không dịch, không đổi hoa/thường hay bỏ dấu, không thêm/bớt ngoặc và khoảng trắng, không gộp, không xóa.
- Hiệu năng (đề xuất): khôi phục file 1 triệu ô cùng cỡ thời gian xuất (< 20 giây).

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
- **Không lưu nội dung nhạy cảm**: log/cache/lịch sử không chứa giá trị gốc. (đề xuất - đã xác nhận 2026-12-11). Ngoại lệ duy nhất (2026-12-21, ADR-019): file khóa khôi phục `.veilkey`, chỉ tạo khi người dùng bật "Cho phép khôi phục", mã hóa bằng mật khẩu.
- **Quy mô:** tới 20-30 sheet × vài chục nghìn dòng mỗi file; nhiều file mỗi lần.
- **Đo được (plan 20, 2026-12-14, Release, máy 16 nhân):** xlsx 30 sheet × 30.000 dòng (~1 triệu ô, 129k phát hiện) quét 2,4-3,9 giây, RAM đỉnh 330-800 MB; xuất + kiểm chứng 9,5-15,5 giây; docx 150k đoạn quét < 0,6 giây; xls 65.536 dòng quét < 2,2 giây; màn Duyệt nạp 100k phát hiện 0,6 giây, mỗi thao tác < 100 ms. Đạt tiêu chí < 1 phút, < 2 GB.
- **Đo lại sau khi thêm 12 loại (plan 22, 2026-12-17, Release, cùng máy nhưng nhiễu và chậm hơn lúc đo #20; số #20 ở trên giữ nguyên để so):**
  - Bộ phát hiện chạy 16 detector thay vì 4 nên tốn khoảng 3 lần. Đo riêng bằng 150.000 đoạn tiếng Việt giả lập chạy cả 16 detector: **721 ms → 507 ms** sau khi tối ưu nhẹ (bảng gập dấu `TextNormalizer.TryFold`, `SearchValues` lọc từ khóa trước, lọc nhanh trước regex cho MAC, BHYT, IP, bí mật, ngày sinh). Bí mật vẫn là detector nặng nhất.
  - Bộ test hiệu năng (`VEIL_PERF=1`, Release), **6/6 đạt trong ngưỡng giữ nguyên** (plan 20): quét xlsx 30 × 30.000 **4,34 giây** (quét lặp 2,42), xuất + kiểm chứng 9,41 giây, RAM đỉnh WS 453 MB; quét docx 150k đoạn 0,58 giây (lặp 0,43), xuất + kiểm chứng 1,46 giây; quét xls 65.536 × 4 1,35 giây (lặp 1,15), xuất + kiểm chứng 2,56 giây. Quét docx/xlsx chậm hơn #20 nhưng vẫn xa tiêu chí < 1 phút, < 2 GB.
  - Màn Duyệt nạp 100k phát hiện khoảng 1 giây (đạt ngưỡng 1 giây trong 3 / 4 lần chạy trên máy đang nhiễu; lần đầu 1,05 giây).
  - Người dùng chọn 2026-12-17: tối ưu nhẹ và **giữ nguyên ngưỡng test** (không nới), ghi số đo mới.
- **NFR xuất (người dùng chốt 2026-12-21, plan 23):** xuất kèm kiểm chứng F20 một file Excel 30 sheet × 30.000 dòng (~1 triệu ô) mất **< 20 giây**, RAM < 2 GB. Ngưỡng này bằng khoảng 1,5 lần số đo sau tối ưu, giống cách đặt ngưỡng của các test hiệu năng.
  - Số đo sau plan 23 (Release, lúc máy chậm gấp ~3 lần lúc đo #20, quét 12–13 giây): xuất + kiểm chứng 12,0–12,7 giây, gồm ghi + metadata 8,3–8,6 giây và kiểm chứng 3,3–3,8 giây; RAM đỉnh WS ~415 MB.
  - Code cũ đo xen kẽ trong cùng trạng thái máy: ghi + metadata ~14,3 giây (mới ~9,2 giây), kiểm chứng ~5,95 giây (mới ~3,4 giây).
  - Lúc máy bình thường, code cũ mất 9,4–9,6 giây. Ước tính sau plan 23 còn khoảng 5–6 giây (chưa đo lại được).
- **Ngôn ngữ giao diện:** Tiếng Việt (đề xuất thêm tiếng Anh sau - đã xác nhận 2026-12-11)
- **Thời hạn:** MVP càng sớm càng tốt → ưu tiên công nghệ quen thuộc, ít rủi ro.
- **Thương mại sau này:** chưa làm license/auto-update trong MVP, nhưng không chọn thứ cản trở (vd. thư viện có license cấm dùng thương mại).

## 7. Ngoài phạm vi
- MVP không xử lý: ảnh, PDF, OCR, nhận diện họ tên/địa chỉ bằng AI (F12), CLI (F17), macOS, license, đồng bộ cloud, tài khoản người dùng, so sánh file (Phase 2).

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
