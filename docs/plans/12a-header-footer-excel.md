# Plan 12a: Sửa header/footer Excel – quét theo vùng, bỏ mã định dạng

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #12a (sửa lỗi từ #9, phát hiện ở #12) · Chức năng: F01 (xlsx, xls) · Mockup: - (Core)
> Chế độ chạy: Tuần tự (1 sub-agent Sonnet)

## Context
Header/footer Excel (`oddHeader`… trong `headerFooter`) là chuỗi có mã: vùng `&L/&C/&R`, định dạng `&B &I &U &E &S &X &Y &O &H`, font `&"Tên,Kiểu"`, cỡ chữ `&12`, màu `&KRRGGBB`/`&KTTSNN`, trường `&P &N &D &T &F &A &Z &G`, và `&&` = ký tự `&`. Hiện `WorksheetReader` quét chuỗi thô: `&Lcskh@example.com` cho ra email `Lcskh@example.com`; `WorksheetWriter` thay trên chuỗi thô nên ăn mất `L` của mã `&L` → hỏng mã định dạng. Ảnh hưởng xlsx và xls (xls dùng chung đường xlsx).

## 1. Quyết định (người dùng chọn 2026-12-11)
| # | Câu hỏi | Chọn |
|---|---|---|
| 1 | Đơn vị quét | **Theo từng vùng** trái/giữa/phải; segment = chữ thuần của vùng (đã bỏ mã); vị trí kiểu "Header trang lẻ · bên trái" |
| 2 | Mã nằm giữa giá trị bị thay | **Giữ mã tại chỗ, chữ mới vào phần chữ đầu**, các phần chữ sau bị cắt (giống "run đầu" của docx) |

**Đề xuất của mình, chốt khi duyệt:**
- **Vị trí:** `XlsxLocation.Index` của `XlsxPart.HeaderFooter` đổi quy ước thành `3 × slot + vùng` (vùng 0 trái, 1 giữa, 2 phải; slot như cũ 0..5). Không thêm trường mới. Cập nhật XML doc của `XlsxLocation`.
- **Chữ trước mã vùng đầu tiên** thuộc vùng giữa (mặc định của Excel). Một vùng xuất hiện lại (`&L…&C…&L…`) → nối tiếp vào vùng đó.
- **Trường tự động** (`&P`, `&N`, `&D`, `&T`, `&F`, `&A`, `&Z`, `&G`): trong chữ quét thể hiện bằng **một dấu cách** (ngăn ghép nhầm hai bên); khi ghi luôn giữ nguyên mã. `&&` → `&` trong chữ quét; khi ghi, `&` trong giá trị thay thế được thoát thành `&&`.
- **Cỡ chữ** `&` + chữ số: đọc tối đa 3 chữ số (Excel tự chèn dấu cách nếu chữ sau là số). Mã lạ/`&` cuối chuỗi → coi là chữ thường (không làm hỏng chuỗi).
- Vùng rỗng/chỉ khoảng trắng → không phát segment.

## 2. Thiết kế
- Mới `src/Veil.Core/Documents/Xlsx/HeaderFooterText.cs` (internal static): `Parse(string raw)` → danh sách token (Text / Code, kèm vùng); `GetSections(raw)` → mỗi vùng: chữ thuần + danh sách "phần chữ" (để ánh xạ offset); `ApplyEdits(raw, sectionIndex → ResolvedEdit[])` → chuỗi thô mới: dùng `TextEdits.ApplyToRuns` (`Xlsx/EditIndex.cs`) trên các phần chữ của vùng (trường tự động là phần chữ ảo `" "` có kết quả bị bỏ, mã giữ nguyên), rồi dựng lại chuỗi, thoát `&` → `&&` trong chữ.
- `WorksheetReader` (header/footer, dòng ~118): phát một segment mỗi vùng có chữ, `Index = 3 × slot + vùng`.
- `WorksheetWriter.ProcessHeaderFooter` (dòng ~311): gom edit theo 3 index của slot, gọi `HeaderFooterText.ApplyEdits`, `SetHeaderFooterText`.
- `Model/XlsxLocation.cs`: sửa XML doc quy ước Index.
- Kiểm tra `EditIndex`/`EditGroup` tra theo (part, ref, index) vẫn đúng với index mới; edit trỏ index không có → `ArgumentException` như các part khác.
- Không đổi `XlsToXlsxConverter` (xls chép chuỗi mã nguyên vẹn).

## 3. Test (skill `csharp-xunit`)
- `HeaderFooterTextTests`: tách vùng; mã định dạng/font/cỡ/màu/trường; `&&`; chữ trước mã vùng → giữa; vùng lặp lại; mã lạ, `&` cuối; giá trị bị chia bởi `&B` vẫn liền trong chữ quét; ghi: thay giữ mã, phần sau bị cắt, `&` trong thay thế → `&&`, trường tự động giữ nguyên; round-trip không edit → chuỗi y nguyên.
- Cập nhật test xlsx/xls đang dựa vào index/text header-footer cũ (vd `XlsHandlerExtractTests` assert `EndsWith` → assert bằng `cskh@example.com`).
- Đầu-cuối xlsx + xls: header `&LHotline 0912 345 678&R&Bcskh@&Bexample.com` → phát hiện SĐT (vùng trái) và email (vùng phải), file xuất giữ `&L`, `&R`, `&B`, quét lại 0 phát hiện, validator sạch.

## 4. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Chỉ chạy: `--filter-namespace "Veil.Core.Tests.Documents.Xlsx"` và `"Veil.Core.Tests.Documents.Xls"` (không chạy toàn bộ). Độ phủ `HeaderFooterText` ≥ 80%.
- Mở 1 file xuất bằng Excel (COM, ẩn) kiểm tra header không lỗi.

## 5. Kết quả & điểm lệch
- 320 test Xlsx + 190 test Xls pass, `HeaderFooterText` phủ 100%; build 0 warning, format sạch; Excel thật mở file xuất, header/footer đúng (`&B[X]&B`, `Page &P`, font/cỡ/màu giữ nguyên).
- Thêm ngoài plan: phần chữ đã sửa bắt đầu bằng chữ số ngay sau mã cỡ chữ → chèn dấu cách (tránh đọc nhầm cỡ); mã lạ (vd `&Q`) trong phần chữ bị sửa ghi thành `&&Q` (hiển thị y như cũ). Mã chỉ nhận chữ hoa (`&l` là chữ thường); màu `&K` + đúng 6 ký tự (hex hoặc dạng theme `01+000`), sai → chữ thường. Phần chữ không bị sửa giữ nguyên chuỗi gốc.
- Chưa có file .xls mẫu với header nhiều vùng + `&B` (file mẫu sinh bằng Excel); xls dùng chung đường xlsx nên đã được phủ bởi test xlsx.

## 6. Tài liệu khi xong
- `docs/requirements.md` F01 chi tiết xlsx: header/footer quét theo vùng, bỏ mã.
- `docs/architecture.md` §4 (quy ước Index HeaderFooter).
- `docs/progress.md`: thêm dòng #12a "Đã xong", xóa mục đề xuất, mục Đã xong + nhật ký; #16 dựng chuỗi vị trí "· bên trái/giữa/phải".
- Plan → `docs/plans/12a-header-footer-excel.md` (mục điểm lệch nếu có).
