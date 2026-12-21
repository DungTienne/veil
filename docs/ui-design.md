# Thiết kế giao diện

> Trạng thái: **Đã chốt (2026-12-11)**
> Mockup: mở `mockups/index.html` bằng trình duyệt.

## 0. Nguồn cảm hứng, research & định hướng
### Nguồn cảm hứng (người dùng cung cấp 2026-12-11)
- App tham khảo: **Microsoft Store** (Windows 11, Fluent).
- Thương hiệu: **chưa có** → người dùng nhờ Claude tạo tên/logo/bộ nhận diện (đang làm).
- Chế độ màu: **theo hệ thống** (sáng/tối tự động).
- Phong cách: chưa rõ; **không muốn "AI slop"** (giao diện kiểu AI sinh ra hàng loạt: gradient tím-xanh, emoji trang trí, glassmorphism thừa, card bo tròn lồng nhau, chữ "✨ Magic", icon lấp lánh...).
- Thiết bị chính: **màn hình rời lớn** hoặc **laptop 14-16 inch** → thiết kế cho cửa sổ ≥ 1280×800, tận dụng tốt màn rộng (bảng dữ liệu nhiều cột).
- **Icon (người dùng yêu cầu 2026-12-11):** giao diện phải có icon trực quan đi kèm chữ, không chỉ toàn chữ. Đề xuất: bộ **Fluent UI System Icons** (Microsoft, MIT) - cùng bộ Windows 11/Store dùng; kiểu Regular cho trạng thái thường, Filled cho mục đang chọn.
- **Tên sản phẩm (người dùng chọn 2026-12-11): Veil.** Logo + bộ nhận diện: đang làm ở `mockups/brand/`.

### Research (2 sub-agent Haiku, 2026-12-11 - người dùng đồng ý)
Lưu ý: số liệu do sub-agent tóm tắt từ trang Microsoft, cần đối chiếu lại khi code (WinUI Gallery / tài liệu Avalonia Fluent).

**Fluent / Windows 11:**
- Thang chữ Segoe UI Variable: Caption 12/16 · Body 14/20 · Body strong 14/20 semibold · Body large 18/24 · Subtitle 20/28 · Title 28/36 · Title large 40/52. Chỉ Regular 400 + Semibold 600, không Bold/italic, viết hoa kiểu câu. ([typography](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography))
- Bo góc: 8px cho khung cấp cao (cửa sổ, dialog, flyout, card trang); 4px cho control trong trang (nút, ô nhập, dòng danh sách, progress). ([geometry](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/geometry))
- Lưới 4px; khoảng cách: 4, 8, 12, 16, 20, 24, 32, 40, 48... ([fluent2 layout](https://fluent2.microsoft.design/layout))
- 2 lớp: nền Mica (1 lần/app, cả title bar) + lớp nội dung (LayerFill) liền mạch hoặc chia card. Không lồng card trong card. Viền 1px. ([mica](https://learn.microsoft.com/en-us/windows/apps/design/style/mica), [layering](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/layering))
- Màu nhấn dùng tiết kiệm: chỉ cho mục quan trọng và trạng thái tương tác. Không phân biệt chỉ bằng đỏ/xanh lá (mù màu). ([color](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/color))
- Icon chỉ dùng khi nghĩa rõ ràng; Microsoft khuyên Segoe Fluent Icons (font chỉ có trên Windows → Veil dùng Fluent UI System Icons, MIT, cùng phong cách, chạy cả macOS). ([icons](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/icons))
- NavigationView trái hợp với ≥ 5 mục top-level. ProgressBar xác định khi biết tiến độ và người dùng vẫn thao tác được; danh sách ảo hóa: 1 thanh tiến độ trên cùng, không mỗi dòng 1 cái. ([navigation](https://learn.microsoft.com/en-us/windows/apps/design/basics/navigation-basics), [progress](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/progress-controls))
- Dữ liệu dạng bảng → DataGrid; chọn nhiều bằng Ctrl/Shift (Extended), thao tác hàng loạt bằng SelectAll/SelectRange. ([listview](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/listview-and-gridview))

**Công cụ che dữ liệu & so sánh - pattern nên học:**
- Acrobat: 2 bước **đánh dấu (đảo ngược được) → áp dụng**, bước "xóa thông tin ẩn" riêng, lưu file mới. ([Adobe](https://helpx.adobe.com/acrobat/desktop/protect-documents/redact-pdfs/))
- Nightfall: màu theo độ tin cậy, xem trước đoạn trích, lọc theo ngưỡng tin cậy, đánh dấu đúng/nhầm. ([Nightfall](https://help.nightfall.ai/developer-api/key-concepts/scanning_features/redaction))
- QueryPie: trạng thái mỗi kết quả Chấp nhận / Nhầm / Hoàn tác + áp dụng hàng loạt. Bulk Reviewer: lọc theo loại rồi "Bỏ qua tất cả". Relativity: chặn 1 giá trị trên toàn bộ dữ liệu. ([QueryPie](https://docs.querypie.com/en/querypie-manual/10.0.0/scan-results), [Bulk Reviewer](https://bulk-reviewer.readthedocs.io/en/stable/reviewdashboard.html), [Relativity](https://help.relativity.com/RelativityOne/Content/PI_Detect/Blocklisting.htm))
- Kết quả độ tin cậy thấp → duyệt tay; giá trị nhầm lặp lại → allowlist. ([UK gov FOI](https://aws.try.ndx.digital.cabinet-office.gov.uk/walkthroughs/foi-redaction/step-4))
- So sánh (Phase 2): WinMerge/Beyond Compare có điều hướng khác biệt kế/trước + tổng số; Word Compare bị chê vì nhiễu định dạng che mất thay đổi thật → có tùy chọn bỏ qua định dạng. ([WinMerge](https://manual.winmerge.org/en/Compare_files.html))

**Điều nên tránh:**
- Acrobat bị phát hiện còn sót dữ liệu ẩn sau khi "áp dụng" → Veil nên có **bước kiểm chứng sau khi xuất** (quét lại file đã sạch, báo 0 phát hiện). ([ACSC](https://www.cyber.gov.au/sites/default/files/2023-03/PROTECT%20-%20An%20Examination%20of%20the%20Redaction%20Functionality%20of%20Adobe%20Acrobat%20Pro%20DC%202017%20%28October%202021%29.pdf))
- Tùy chọn "tất cả hoặc không có gì" (Acrobat xóa thông tin ẩn) → cho chọn từng mục metadata.
- Giao diện "AI": gradient, kính mờ, card lồng card, emoji/icon lấp lánh, bóng đổ nặng, chữ đậm/nghiêng tràn lan.

### Định hướng đã chọn (người dùng chọn 2026-12-11)
**Kết hợp:** khung app + trang đơn giản (Quy tắc, Cài đặt, Dán văn bản) theo kiểu **Microsoft Store** (thoáng, card, Mica); màn **Duyệt** theo kiểu **bàn làm việc** nhiều khung (quy mô hàng chục nghìn kết quả, màn hình lớn); luồng Làm sạch có **thanh bước** Chọn file → Quét → Duyệt → Xuất.
Thương hiệu: **Veil**, logo B (chữ V dưới dải che), màu nhấn hổ phách - ADR-009.

## 1. Danh sách màn hình (người dùng duyệt 2026-12-11)
| Màn hình | File mockup | Chức năng (Fxx) | Trạng thái mockup |
|---|---|---|---|
| Làm sạch file (màn hình chính) | `mockups/clean-files.html` | F01, F09 | Nhóm 1 - đã duyệt (sửa font + bỏ vạch trái) |
| Duyệt kết quả | `mockups/review.html` | F05, F07 | Nhóm 1 - đã duyệt (sửa font + bỏ vạch trái) |
| Xuất & báo cáo | `mockups/export.html` | F06, F10, F20 | Nhóm 2 - đã duyệt |
| Dán văn bản | `mockups/paste-text.html` | F18 | Nhóm 2 - đã duyệt |
| Quy tắc & bộ quy tắc | `mockups/rules.html` | F02, F03, F04, F07, F08 | Nhóm 2 - đã duyệt |
| Cài đặt | `mockups/settings.html` | phi chức năng, F20 bật/tắt | Nhóm 2 - đã duyệt |
| Khôi phục | `mockups/restore.html` | F16, F19 | Đã duyệt (plan 24, 2026-12-21); đã code (lệch: xem mục 6) |
| Thương hiệu | `mockups/brand/index.html`, `brand/logo-b.svg` | - | Đã chọn |

## 2. Design tokens
Nguồn: `mockups/styles.css` (CSS variables, có bộ sáng + tối). Code Avalonia phải dùng cùng giá trị (ResourceDictionary theo ThemeVariant).
| Token | Sáng | Tối | Dùng cho |
|---|---|---|---|
| --accent | #B5560F | #E08A3C | Nút chính, mục đang chọn, progress, focus |
| --accent-on | #FFFFFF | #1A1208 | Chữ trên nền accent |
| --accent-subtle / --accent-text | #FBEFE4 / #9A4A0D | accent 14% / #F0A867 | Nền nhấn nhạt, highlight giá trị trong ngữ cảnh |
| --ink | #12161B | #12161B | Nền logo |
| --bg-base / --bg-layer / --bg-card | #F3F3F3 / #F9F9F9 / #FFFFFF | #202020 / #272727 / #2D2D2D | Mica (cửa sổ + nav) / lớp nội dung / card |
| --stroke | #E5E5E5 | #383838 | Viền 1px |
| --text-1 / -2 / -3 | #1A1A1A / #5D5D5D / #8A8A8A | #FFFFFF / #C8C8C8 / #9A9A9A | Chữ chính / phụ / mờ |
| --success / --caution / --critical / --info | #0F7B0F / #9D5D00 / #C42B1C / #005FB8 | #6CCB5F / #FCE100 / #FF99A4 / #60CDFF | Trạng thái (luôn kèm icon + chữ) |
| --kind-phone / email / id / custom | xanh lá / xanh dương / nâu cam / tím (xem css) | bản sáng hơn | Chip loại dữ liệu (luôn kèm icon + chữ). `--kind-id` là nhóm Giấy tờ |
| --kind-finance / --kind-other (thêm 2026-12-17, ADR-017) | #0E6B6B (nền #E1F2F1, tương phản 5,45:1) / #9A2F5A (nền #F7E4EC, 5,90:1) - xanh ngọc / hồng đất | #6FD1CC / #F09BBE (nền 13%) | Chip nhóm Tài chính (STK, số thẻ) và Khác (ngày sinh, biển số, IP, MAC, bí mật) |
| Font | **Be Vietnam Pro** (SIL OFL, nhúng trong app - file ở `mockups/fonts/`), 400/600 (500/700 dự phòng); mono: Cascadia Mono / Consolas | | Chữ; giá trị phát hiện dùng mono. Người dùng chọn 2026-12-11 thay Segoe UI Variable |
| Thang chữ | 12/16 · 14/20 · 18/24 · 20/28 · 28/36 | | Caption · Body · Body large · Subtitle · Title |
| Bo góc | 4px control · 8px card/dialog | | |
| Khoảng cách | 4 · 8 · 12 · 16 · 20 · 24 · 32 · 40 · 48 | | Lưới 4px |
| Icon | Fluent UI System Icons, 20px (nav 24px), Regular; Filled cho mục đang chọn | | `mockups/icons.js`. Icon loại dữ liệu (plan 22, tải từ repo Fluent chính thức): `payment` (số thẻ), `building_bank` (STK), `receipt` (MST), `book_globe` (hộ chiếu), `person_board` (GPLX), `shield_person` (BHXH), `heart_pulse` (BHYT), `calendar` (ngày sinh), `vehicle_car` (biển số), `globe` (IP), `router` (MAC), `key` (bí mật); icon nhóm: `person` (Liên hệ), `contact_card` (Giấy tờ), `building_bank` (Tài chính), `more_horizontal` (Khác) |

## 3. Layout & điều hướng
- Title bar 48px (logo + "Veil", nút cửa sổ), nền Mica liền với thanh điều hướng.
- **Thanh điều hướng dạng rail kiểu Microsoft Store** (76px): icon 24px + nhãn nhỏ bên dưới; mục chọn: nền nhạt + chữ đậm + icon Filled màu accent (**không** vạch accent bên trái). Mục: Làm sạch file, Dán văn bản, Khôi phục (plan 24, icon mũi tên quay lại), Quy tắc; Cài đặt ở đáy. "So sánh" (Phase 2) có sẵn nhưng ẩn.
- Lớp nội dung bo góc 8px trên-trái, viền 1px (như Store).
- Cửa sổ tối thiểu 1200px rộng. Màn Duyệt co giãn: ≥ 1520px 3 khung (file │ bảng │ chi tiết); hẹp hơn: khung file thu thành ô chọn trên toolbar, ẩn cột "Xuất hiện ở", khung chi tiết 300-340px.

## 4. Component dùng lại
| Component | Mô tả | Xuất hiện ở |
|---|---|---|
| Stepper | 4 bước Chọn file → Quét → Duyệt → Xuất; bước xong: tròn accent + dấu tích | Làm sạch, Duyệt, Xuất |
| KindChip | Chip loại dữ liệu: icon + nhãn + màu **theo nhóm** (`FindingKinds.CategoryOf`): SĐT xanh lá, Email xanh dương, Giấy tờ nâu cam, Tài chính xanh ngọc, Khác hồng đất, Quy tắc riêng tím. Icon riêng từng loại; chip tóm tắt (số đếm, thẻ bộ quy tắc) dùng icon nhóm. Có cờ `IsFinance`/`IsOther` | Làm sạch, Duyệt, Quy tắc, Dán văn bản, Xuất |
| ConfidenceBars | 3 vạch + chữ Cao/Trung bình/Thấp (thấp màu caution) | Duyệt |
| FileRow | Icon loại file (xlsx xanh lá, docx xanh dương) + tên + đường dẫn/kích thước | Làm sạch, Duyệt, Xuất |
| StatusText | Icon + chữ: Đã quét / Đang chờ / Lỗi / Ngoại lệ | Làm sạch, Duyệt, Xuất |
| InfoBar | Thông báo nền màu nhạt theo mức (info/success/warn/err) + hành động | Nhiều màn |
| SummaryTile | Số lớn + nhãn, bấm để lọc | Duyệt |
| BulkBar | Thanh hành động khi chọn nhiều dòng (nền accent nhạt) | Duyệt |

## 5. Quyết định UX
- **File gốc không bao giờ bị sửa** được nói rõ ngay dưới tiêu đề màn Làm sạch; dòng "Mọi xử lý diễn ra trên máy này" ở cột phải.
- Kéo thả file/thư mục là cách chính; có nút Chọn file / Chọn thư mục; danh sách "Gần đây" ở trạng thái trống.
- Đang quét: 1 thanh tiến độ tổng (không mỗi dòng 1 thanh to) + thanh nhỏ cho file đang quét kèm tên sheet; có Tạm dừng / Hủy; số phát hiện cập nhật dần; **được duyệt file đã quét xong trong khi quét tiếp**.
- File lỗi (mật khẩu, hỏng) hiện ngay trong danh sách với lý do, không chặn cả lô. File .xls ghi rõ "sẽ xuất ra .xlsx".
- Duyệt: **gom theo giá trị** (cả các biến thể định dạng như 0912345678 / 912345678 / +84...) → 1 dòng; quyết định áp cho mọi lần xuất hiện, có ghi đè riêng cho giá trị đó. Mặc định chọn sẵn kết quả tin cậy cao/trung bình; tin cậy thấp **không** chọn sẵn và gắn "Cần xem lại".
- Mỗi kết quả giải thích **vì sao** bị phát hiện (định dạng, cột tiêu đề, từ khóa ngữ cảnh) và xem trước **kết quả sau khi xử lý**.
- 2 mức bỏ qua: "Bỏ qua lần này" và "Luôn bỏ qua" (thêm vào danh sách ngoại lệ của bộ quy tắc).
- Nút con mắt ẩn/hiện giá trị (khi chia sẻ màn hình).
- Không dùng chỉ màu để truyền tải: chip/trạng thái/độ tin cậy đều có icon + chữ.
- **Cấm "vạch màu một cạnh"** (người dùng 2026-12-11: dấu hiệu giao diện AI): không dùng border/box-shadow accent chỉ ở cạnh trái (hay một cạnh) để đánh dấu mục chọn, card, thông báo. Trạng thái chọn = nền tô nhạt (+ viền đủ 4 cạnh nếu cần) + chữ/icon đậm.
- Xuất: cho chọn **từng mục** metadata cần xóa (không "tất cả hoặc không"; 5 mục, bỏ mục "Lịch sử sửa" vì luôn xóa - plan 13), dưới danh sách có ghi chú những thứ luôn xóa; file còn giá trị chưa duyệt được cảnh báo trước khi xuất; sau khi xuất hiện kết quả kiểm chứng từng file (F20) và nút xem lại phát hiện còn sót.
- Nơi lưu mặc định (plan 14): thư mục con `Veil_cleaned` cạnh file gốc (Cài đặt: "Thư mục con Veil_cleaned" / "Cạnh file gốc" / thư mục tùy chọn); trùng tên tự thêm " (2)". Kết quả kiểm chứng tách "phát hiện còn sót" và "giá trị bạn đã bỏ qua". "Lưu báo cáo" ra file .xlsx.
- Dán văn bản: 2 khung song song gốc │ đã làm sạch, giá trị bị thay được tô; nói rõ văn bản không được lưu; nhắc rằng họ tên chưa tự nhận diện (F12 sau MVP).
- Quy tắc: thêm quy tắc bằng 5 thẻ kiểu (Từ khóa, Mẫu, Theo cột, Điều kiện dòng, Sau nhãn) + ô "Thử với văn bản" xem trước ngay.

## 6. Lệch so với mockup khi code
| Màn hình | Khác biệt | Lý do | Ngày |
|---|---|---|---|
| Khung app | Nút thu nhỏ/phóng to/đóng do Avalonia vẽ (46×48), màu hover theo mặc định Fluent | Avalonia 12 tự vẽ decorations khi mở rộng client area | 2026-12-11 |
| Khung app | Nhãn rail "Làm sạch file", "Dán văn bản" xuống 2 dòng | Khung 64px, chữ 11px | 2026-12-11 |
| Dán văn bản | Khung "Văn bản gốc" không tô gạch sóng các giá trị; chỉ khung kết quả được tô | Người dùng chọn (ô nhập Avalonia không tô từng đoạn được) | 2026-12-11 |
| Dán văn bản | Bộ quy tắc là nhãn chỉ đọc "Mặc định", chưa có dropdown | Chưa có ProfileStore (#14) và màn Quy tắc (#18) | 2026-12-11 |
| Dán văn bản | Thêm nút "Bắt đầu lại" ở đầu khung kết quả | Mã giả nhất quán suốt phiên (plan 06) | 2026-12-11 |
| Dán văn bản | Giá trị đã thay không bo góc như `.rep` | `Run` trong Avalonia không có padding/bo góc | 2026-12-11 |
| Dán văn bản | Tự làm sạch khi ngừng gõ 0,3 giây, Ctrl+Enter làm sạch ngay | Người dùng chọn | 2026-12-11 |
| Làm sạch file | Cột "Sheet" (không "Sheet / trang"); file Word hiện "-" | Không đoán số trang (plan 11) | 2026-12-14 |
| Làm sạch file | Số theo loại ở "Đã phát hiện" cập nhật khi từng file xong; "Tổng" cập nhật theo sheet | `ScanProgress` chỉ có tổng số | 2026-12-14 |
| Làm sạch file | Nút "Duyệt file đã xong" / "Duyệt kết quả" hiện nhưng tắt, có tooltip | Màn Duyệt ở #16 | 2026-12-14 |
| Làm sạch file | "Đổi" bộ quy tắc khi đang quét là ComboBox gọn, không phải link | ComboBox ẩn không mở được dropdown | 2026-12-14 |
| Làm sạch file | Khi kéo vào: dropzone đổi chữ "Thả để thêm vào danh sách"; khi đã có file thì card lô viền accent đủ 4 cạnh | Mockup không có trạng thái kéo | 2026-12-14 |
| Làm sạch file | Thêm nút "Quét tiếp" (sau Hủy) và "Xóa danh sách" | Người dùng chọn (plan 15) | 2026-12-14 |
| Chung | Hộp xác nhận modal (`IDialogService`) phủ cả cửa sổ, nền mờ | Dùng lại cho #18 | 2026-12-14 |
| Duyệt kết quả | Không có mức tin cậy Thấp; ô "Cần xem lại" thành "Tin cậy trung bình"; mọi kết quả chọn sẵn | Core chỉ có Cao/Trung bình (plan 16) | 2026-12-14 |
| Duyệt kết quả | Bỏ thanh "Đã duyệt" ở khung File, thay bằng "N giá trị · M sẽ xử lý · K sheet" | Người dùng chọn (plan 16) | 2026-12-14 |
| Duyệt kết quả | Thêm trạng thái "Một phần · n/m vị trí" và checkbox từng vị trí ở khung chi tiết | Bỏ chọn từng vị trí (plan 16) | 2026-12-14 |
| Duyệt kết quả | Ngoại lệ có sẵn không thành dòng trong bảng, chỉ một dòng tổng ở footer | Core chỉ đếm (plan 16) | 2026-12-14 |
| Duyệt kết quả | InfoBar .xls mất nội dung / sheet không có tiêu đề nằm dưới toolbar bảng (không ở khung File) | Khung File ẩn ở chế độ hẹp | 2026-12-14 |
| Duyệt kết quả | Ngưỡng 3 khung theo bề rộng cửa sổ ≥ 1520 px (view ≥ 1444 px) | Đúng §3 | 2026-12-14 |
| Duyệt kết quả | Thêm InfoBar "Có thêm N file đã quét xong · Thêm vào" và InfoBar "Luôn bỏ qua" có Hoàn tác | Người dùng chọn (plan 16) | 2026-12-14 |
| Làm sạch file | Khung "Gần đây" có nút "Xóa lịch sử"; ẩn khi rỗng | Người dùng chọn (plan 17) | 2026-12-14 |
| Xuất | "Lưu vào" là ComboBox 3 chế độ; caption đường dẫn mono dưới tiêu đề; "Đổi thư mục" chỉ hiện ở chế độ thư mục khác | Người dùng chọn (plan 17) | 2026-12-14 |
| Xuất | Thêm trạng thái "Đang xuất": thanh tiến độ tổng, trạng thái từng dòng (Đang chờ/Đang ghi/Đang kiểm chứng/Xong/Lỗi/Đã hủy), nút Hủy | Mockup không có (plan 17) | 2026-12-14 |
| Xuất | Tóm tắt theo loại chỉ có số giá trị, không có mẫu mã giả "[SĐT_001]…" | VM không có mẫu | 2026-12-14 |
| Xuất | Ghi chú "Comment và ghi chú ô sẽ bị gỡ" khi mục Comment bật; InfoBar "N file chưa được xuất" khi còn file đang quét/chưa thêm vào duyệt | Nợ #13/#16; người dùng chọn (plan 17) | 2026-12-14 |
| Xuất | Hero đổi màu cảnh báo khi còn sót; dòng còn sót có nút "Xem" (thay "Mở") mở hộp danh sách vị trí (overlay trong màn Xuất) | Người dùng chọn (plan 17) | 2026-12-14 |
| Xuất | Nhiều thư mục đích → "Mở thư mục" mở flyout liệt kê thư mục | Người dùng chọn (plan 17) | 2026-12-14 |
| Xuất | Xuất xong không có "Quay lại duyệt"; chỉ "Làm sạch file khác" | Người dùng chọn (plan 17) | 2026-12-14 |
| Dán văn bản | Nhãn bộ quy tắc thành ComboBox bộ đang dùng (dùng chung cả app) | Người dùng chọn (plan 18) | 2026-12-14 |
| Làm sạch file | InfoBar cảnh báo "Bộ quy tắc đã thay đổi" + "Quét lại" ngay dưới card lô | Người dùng chọn (plan 18) | 2026-12-14 |
| Quy tắc | Không có nút "Lưu" (lưu ngay); thêm InfoBar thông báo/lỗi có Hoàn tác và nút đóng | Người dùng chọn (plan 18) | 2026-12-14 |
| Quy tắc | Ngoại lệ: 2 ô Giá trị + Ghi chú và nút "Thêm" dưới các chip (không ô nhập nằm trong hàng chip); có trạng thái trống | Ghi chú tùy chọn (plan 18) | 2026-12-14 |
| Quy tắc | Form quy tắc là modal (ui-design §7); nút chính đứng trước "Hủy" như các hộp thoại khác; Theo cột / Điều kiện dòng thay ô "Thử với văn bản" bằng ghi chú | Người dùng chọn (plan 18) | 2026-12-14 |
| Quy tắc | Quy tắc lỗi trong file: icon cảnh báo + lý do dưới cột Điều kiện; menu "…" chỉ có chữ, không icon; trang rộng tối đa 1120 px | Menu Fluent không có cột icon | 2026-12-14 |
| Khung app | Mở app là cửa sổ phóng to (Maximized, không phải toàn màn hình như F11); khôi phục kích thước thì về 1440×900 giữa màn hình | Người dùng yêu cầu | 2026-12-14 |
| Cài đặt | Không có nút "Lưu" (lưu ngay); stepper số file có link "Dùng tự động" khi đang đặt số cố định; thư mục khác hiện đường dẫn ở caption + nút "Đổi…" | Người dùng chọn (plan 19) | 2026-12-14 |
| Cài đặt | Caption "Mặc định xóa thông tin ẩn" ghi 5 mục chọn được (tác giả, công ty, comment, thuộc tính tùy chỉnh, sheet ẩn) + "Chọn chi tiết ở màn Xuất"; công tắc này là công tắc tổng | Lịch sử sửa, ảnh xem trước luôn bị xóa (plan 13) | 2026-12-14 |
| Cài đặt | Dòng phiên bản "Phiên bản 0.1.0 · Windows x64" (bỏ "(MVP)"); thêm nút "Khôi phục cài đặt mặc định" cuối trang và InfoBar lỗi lưu | Người dùng chọn (plan 19) | 2026-12-14 |
| Cài đặt | "Giấy phép mã nguồn mở" mở hộp modal 2 khung (rộng tối đa 1040 px): danh sách thư viện (trái) + bản quyền và toàn văn giấy phép giữ nguyên xuống dòng gốc, font mono, cuộn được (phải), nút "Đóng" | Người dùng chọn (plan 19); rộng hơn ở plan 20 cho vừa dòng 80 ký tự | 2026-12-14 |
| Quy tắc | Loại có sẵn chia 4 mục có tiêu đề + số loại: Liên hệ (2), Giấy tờ tùy thân (7), Tài chính (2), Khác (5); mỗi hàng có icon loại, tiêu đề, chú thích, công tắc, cách xử lý | 16 loại có sẵn (ADR-017); người dùng chọn (plan 22) | 2026-12-17 |
| Duyệt kết quả | Ô tóm tắt: Tất cả, SĐT, Email, **Giấy tờ** (trước "CCCD/CMND"), Tài chính, Khác, Quy tắc riêng, Tin cậy TB; chip trong bảng theo màu nhóm | Gom theo nhóm (ADR-017); người dùng chọn (plan 22) | 2026-12-17 |
| Làm sạch file / Dán văn bản | Thẻ bộ quy tắc và dòng tóm tắt gom theo nhóm: "Liên hệ (2) → Mã giả", "Giấy tờ (7) → Che toàn bộ", "Khác (5) → Nhiều cách"; dòng chữ gộp nhóm cùng cách; "Đã phát hiện" thêm ô Tài chính, Khác | 16 loại làm thẻ dài 15 dòng; người dùng chọn (plan 22) | 2026-12-17 |
| Làm sạch file | InfoBar thông tin ngay dưới tiêu đề và mô tả màn: "Đã thêm N loại dữ liệu mới vào bộ quy tắc "X" (bật sẵn). Xem ở màn Quy tắc." + nút "Mở Quy tắc" + nút đóng; hiện một lần sau khi bộ cũ được nâng cấp. Nhập bộ cũ thì thông báo "Đã nhập bộ quy tắc "X" và thêm N loại dữ liệu mới (bật sẵn)." hiện ở màn Quy tắc | Mockup không có; người dùng chọn (plan 22) | 2026-12-17 |

### Màn Khôi phục (plan 24, 2026-12-21)
- Không có ô sửa hậu tố `_restored` (hằng số `RestoreService.RestoredSuffix`), không có nút "Lưu báo cáo" (chưa có báo cáo khôi phục), bỏ dòng "N ô số/ngày trả về đúng kiểu gốc" (Core chưa đếm).
- Tab Văn bản: khung trái là ô nhập thường (không tô mã), khung phải chỉ tô giá trị đã khôi phục; mã lệch/mã lạ nằm ở danh sách duyệt và chip đếm; bỏ dòng chú giải. Tab Văn bản dùng khóa đang chọn, không gợi ý khóa.
- Thẻ mã lạ dùng icon `info` (bộ icon không có `question_circle`). Hàng khóa là một nút phẳng, nút Xuất/Xóa đứng cạnh (không lồng nút) để dùng bàn phím và trợ năng.
- Danh sách Cần xem lại cuộn trong khung cao tối đa 560px (tab Văn bản 420px); ẩn giá trị lấy mặc định từ "Ẩn giá trị khi duyệt".
- Màn Xuất (Đợt 5): thư mục khóa hiện đường dẫn thật; Cài đặt không hiện số khóa.
- Dán văn bản: công tắc "Cho phép khôi phục" (không có trong mockup, quyết định 10) nằm dưới thanh bộ quy tắc; vùng khôi phục chạy ngay khi dán (không có nút/phím tắt). Dòng tóm tắt bộ quy tắc vẫn mô tả cách xử lý của bộ khi công tắc bật.
- Xuất: nút "Mở màn Khôi phục" trên thẻ khóa đã lưu; InfoBar khi bật khôi phục mà không có mã nào. Cài đặt: chú thích khóa kết thúc bằng liên kết "Khôi phục".

## 7. Ghi chú người dùng khi chốt (2026-12-11) - áp dụng khi code
- **Icon loại file (Word/Excel):** tải SVG từ **svgl.app** (thư viện logo thương hiệu) thay cho ô icon tô màu tự vẽ trong mockup. svgl.app không có icon giao diện → icon giao diện vẫn dùng Fluent UI System Icons. Lưu ý: logo Word/Excel là nhãn hiệu Microsoft - dùng cá nhân được; khi thương mại hóa cần xem lại hướng dẫn thương hiệu.
- **Form "Thêm/Sửa quy tắc"** (màn Quy tắc): làm dạng **modal dialog** (ContentDialog kiểu Fluent, bo 8px, nền mờ phía sau), không mở rộng inline như mockup. Nội dung form giữ nguyên (5 thẻ kiểu + trường + "Thử với văn bản").
- **Mã giả quy tắc riêng** (người dùng chọn 2026-12-11, plan 04): đánh số 3 chữ số như loại có sẵn - `[KHACH_HANG_001]`, không dùng `[KHACH_HANG_A]` như mockup.
