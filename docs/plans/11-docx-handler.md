# Plan 11: Docx handler (đọc + ghi file mới)

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #11 · Chức năng: F01 (docx), F03 c/d cho bảng Word · Mockup: - (Core)
> Chế độ chạy: Tuần tự (2 sub-agent Sonnet nối tiếp: đọc → ghi)

## Context
Veil đã đọc/ghi được xlsx (#9, #10) và văn bản thường (#6). Phần này viết `DocxHandler : IDocumentHandler` để quét mọi chỗ có chữ trong `.docx` và ghi ra file mới đã thay, giữ định dạng, file gốc không bao giờ bị sửa. Vấn đề chính của Word: một giá trị bị tách nhiều run định dạng (`0912` + `345678`) → phải ghép theo đoạn để nhận diện, rồi thay mà vẫn giữ định dạng. Phần sau dùng lại: #13 (metadata: tác giả comment, people, core props), #14 (lô, F20 quét lại), #16 (hiển thị vị trí).

## 1. Mục tiêu
- `ExtractAsync` trả `TextSegment` theo **từng đoạn (w:p)** cho mọi nơi ở mục 2, kể cả chữ ẩn (`w:vanish`) và chữ đã chèn (tracked).
- `ApplyAsync` / `ApplyWithReportAsync` ghi bản sao: chấp nhận mọi tracked changes, áp edit đã duyệt, không còn bản sao giá trị gốc nào trong file (cache biểu đồ, file Excel nhúng, bản Fallback, custom XML).
- File gốc không đổi (SHA-256); file xuất không thêm lỗi `OpenXmlValidator`; quét lại file xuất bằng profile mặc định → 0 phát hiện (F20).

## 2. Quyết định nghiệp vụ (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Tracked changes | **Chấp nhận hết khi xuất**: chữ bị xóa gỡ hẳn, chữ chèn thành chữ thường, bỏ đánh dấu đổi định dạng. Vẫn quét chữ bị xóa để báo cáo |
| 2 | Hiển thị vị trí | **Theo đoạn/bảng**, không đoán số trang ("Thân văn bản · đoạn 15", "Bảng 2 · dòng 3 · cột 1", "Header trang đầu", "Footnote 4", "Comment 2") |
| 3 | Biểu đồ & đối tượng nhúng | **Giống xlsx**: quét chữ biểu đồ, xóa cache, gỡ file Excel kèm biểu đồ; đối tượng OLE nhúng: gỡ nội dung nhúng, giữ ảnh xem trước, báo cảnh báo |
| 4 | Quy tắc cột/điều kiện dòng cho bảng Word | **Có**: dòng 1 (hoặc nhóm dòng "lặp tiêu đề" ở đầu bảng) là tiêu đề cột; ô dưới đó có `Context` = tiêu đề, áp quy tắc cột/dòng như Excel |
| 5 | Nơi quét thêm | **Cả 4**: mã trường (field code), alt text + SmartArt + biểu đồ, content control + custom XML gắn kèm, khối dựng sẵn (glossary) |
| 6 | Ghép run khi thay | **Run đầu**: giá trị mới đặt vào run chứa ký tự đầu, cắt phần ở các run sau (đúng architecture §6) |
| 7 | Ngữ cảnh từ khóa | **Đoạn liền trước nếu ngắn**: cùng khu vực (thân/ô bảng/header/text box…), ≤ 50 ký tự sau khi trim, không rỗng. Ô bảng dưới tiêu đề dùng tiêu đề cột |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Chữ của một đoạn** = nối các `w:t` theo thứ tự (gồm run trong `w:ins`, `w:hyperlink`, `w:sdt`, `w:smartTag`, `w:fldSimple`, phần kết quả của trường phức). Ký tự đặc biệt: `w:tab`/`w:ptab` → `\t`, `w:br`/`w:cr` → `\n`, `w:noBreakHyphen` → `-`, `w:sym` bỏ qua. Edit đè lên ký tự đặc biệt thì phần tử đó bị bỏ, chữ mới vào run đầu.
- **Đoạn trong text box / ô bảng lồng** là đoạn riêng, không gộp vào đoạn chứa nó.
- **Chữ bị xóa (tracked)**: một segment riêng mỗi đoạn (`DocxContent.DeletedText`). Edit trên nó hợp lệ nhưng không cần áp vì khi xuất bị gỡ hẳn. #14 hiển thị với ghi chú "sẽ bị gỡ".
- **Accept-all**: `w:ins`/`w:moveTo` mở bọc; `w:del`/`w:moveFrom`/`w:delText`/`w:delInstrText` gỡ; `*PrChange` gỡ; dòng bảng bị xóa (`w:trPr/w:del`) gỡ cả dòng; `w:cellIns` giữ, `w:cellDel` gỡ ô. Dấu đoạn bị xóa (`w:pPr/w:rPr/w:del`): bỏ đánh dấu, **giữ 2 đoạn riêng** (hạn chế đã biết: Word sẽ gộp đoạn). Giữ nguyên cài đặt `w:trackRevisions` của người dùng.
- **Field code**: mỗi trường một segment (`FieldCode`, `Index` = thứ tự trường trong đoạn); trường phức nối các `w:instrText` qua nhiều run, `w:fldSimple` lấy `@w:instr`. Thay theo kiểu run đầu.
- **Hyperlink**: quét đích (`mailto:`/`tel:`/`http(s)` – dùng lại `HyperlinkTargets`) và `w:tooltip`; chữ hiển thị là chữ của đoạn. Đích bị thay mà không còn URI hợp lệ → URI tương đối như xlsx.
- **mc:AlternateContent** (text box, SmartArt…): đọc nhánh `mc:Choice`; khi ghi, `w:txbxContent` của `mc:Fallback` được thay bằng bản sao của nhánh Choice đã sửa (cùng là WordprocessingML) để không còn bản gốc.
- **Custom XML**: quét text node của mọi `CustomXmlPart` (không quét thuộc tính), mỗi node một segment; content control có `w:dataBinding` hiển thị giá trị bằng chữ trong đoạn nên đã quét ở thân.
- **Đối tượng OLE nhúng**: gỡ part nhúng (`EmbeddedObjectPart`/`EmbeddedPackagePart`) và phần tử `o:OLEObject`, giữ `v:shape` ảnh xem trước; báo cáo đếm.
- **Không xử lý ở phần này**: metadata, tên tác giả comment/revision, `people.xml` (#13); `.docm`/`.dotx`; tên bookmark; VML cũ ngoài AlternateContent (chỉ text box VML trong Fallback); số trang.
- **File mã hóa / `.doc` đổi đuôi / hỏng** → `DocumentReadException` với `PasswordProtected` / `UnsupportedFormat` / `Corrupted` (dùng lại `CompoundFile`).

## 3. Thiết kế
**Model** (`src/Veil.Core/Model/`):
- `DocxLocation(DocumentId, DocxPart Part, int PartIndex, int Paragraph, DocxContent Content = Paragraph, int Index = 0, DocxTableCell? Cell = null, bool InTextBox = false) : Location`. Quy ước `PartIndex`/`Paragraph`/`Index` ghi ở XML doc (như `XlsxLocation`):
  - `Body`/`Glossary`/`Footnote`/`Endnote`/`Comment`: `PartIndex` = 0 / id footnote-endnote / thứ tự comment; `Paragraph` = thứ tự `w:p` trong story (gồm đoạn trong bảng, text box), từ 0.
  - `Header`/`Footer`: `PartIndex = 3 × mục (section) + loại` (0 mặc định, 1 trang đầu, 2 trang chẵn), theo lần tham chiếu đầu tiên.
  - `Chart`/`SmartArt`/`CustomXml`: `PartIndex` = thứ tự part, `Paragraph` = thứ tự đoạn/text node.
- `DocxPart` enum: `Body, Header, Footer, Footnote, Endnote, Comment, Glossary, Chart, SmartArt, CustomXml`.
- `DocxContent` enum: `Paragraph, DeletedText, FieldCode, HyperlinkTarget, HyperlinkTooltip, AltDescription, AltTitle`.
- `DocxTableCell(int Table, int Row, int Column)` - bảng trong cùng (thứ tự bảng trong story, lồng tính theo thứ tự tài liệu), dòng/cột từ 0, cột theo lưới (cộng `gridSpan`).

**Detection** (thay đổi nhỏ):
- `CustomFinding.IsSheetValue` → `IsTableValue`: thêm `DocxLocation { Content: Paragraph, Cell: not null }`. `ColumnDetector`/`RowConditionDetector` không đổi gì khác.

**`src/Veil.Core/Documents/Docx/`:**
- `DocxHandler` (public sealed): `ExtractAsync`, `ApplyAsync`, `ApplyWithReportAsync` → `DocxApplyReport(int AcceptedRevisions, bool HasCharts, int RemovedChartWorkbooks, int RemovedEmbeddedObjects)`. Mở chỉ đọc `FileAccess.Read, FileShare.Read`; ghi chạy trong `Task.Run` như `XlsxHandler`.
- `DocxPackage` (mở/kiểm tra lỗi, giống `XlsxWorkbook.Open`/`IsCorruption`).
- `ParagraphText`: dựng chữ đoạn + bảng ánh xạ offset → (run, vị trí trong `w:t`) cho cả đọc lẫn ghi.
- `StoryReader`: đọc **streaming** part lớn (`document.xml`) bằng `OpenXmlReader`, nạp DOM từng `w:p` cấp ngoài / từng `w:tr` (giữ tiêu đề bảng, phát `Row` = `RowCell` của cả dòng như xlsx). Part nhỏ (header, footnote, comment, glossary) dùng cùng logic.
- `TableHeaderTracker`: tiêu đề = nhóm dòng `w:tblHeader` liền ở đầu bảng (lấy dòng cuối nhóm), không có thì dòng 1; ô gộp dọc (`vMerge`) tiếp nối lấy chữ ô đầu.
- `StoryWriter`: `OpenXmlReader` → `OpenXmlWriter` theo cùng đơn vị (đoạn/dòng bảng), accept-all rồi áp edit bằng `TextEdits.ApplyToRuns` (đã có trong `Xlsx/EditIndex.cs`).
- `DocxPartsWriter`: hyperlink relationship, alt text, chart (dùng lại `PartTextReader.EnumerateChartTextParts`/`ReadParagraphs` + phần xóa cache/gỡ workbook của xlsx), SmartArt, custom XML, OLE.
- `DocxEditIndex`: kiểm edit (ngoài segment/chồng nhau → `ArgumentException`, như xlsx).
- Dùng lại thẳng các helper `internal` của `Documents/Xlsx` (cùng assembly); helper nào cần tổng quát hóa thì sửa tại chỗ, **không** tạo thư mục mới.

**Test** (`tests/Veil.Core.Tests/Documents/Docx/`):
- `DocxTestFileBuilder` sinh file bằng OpenXml SDK, dữ liệu giả, trong thư mục tạm; không commit nhị phân.
- Extract: run bị tách; mỗi nơi quét ở mục 2 ít nhất 1 test; chữ ẩn; tracked (ins có, del thành segment riêng); field phức nhiều run; ngữ cảnh đoạn trên (≤ 50 / > 50 ký tự); bảng (tiêu đề dòng 1, `tblHeader`, `gridSpan`, `vMerge`, bảng lồng) + `Row`; file mã hóa/`.doc`/hỏng; hủy bằng `ct`.
- Apply: chỉ phần đã duyệt đổi, định dạng run đầu giữ; edit đè `w:tab`; accept-all (không còn `w:del`/`w:ins`/`*PrChange`/dòng xóa); Fallback = Choice đã sửa; hyperlink relationship đổi; chart không còn cache + workbook nhúng; OLE gỡ, ảnh giữ; custom XML đổi; report đúng số.
- Quy tắc cột/dòng trên bảng Word (đầu-cuối qua `Scanner`).
- SHA-256 nguồn không đổi; `OpenXmlValidator` không thêm lỗi; quét lại file xuất 0 phát hiện và không còn giá trị gốc trong mọi part XML.

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/11-docx-handler.md`; ghi quyết định vào `docs/requirements.md` F01 (chi tiết docx) và F03 (bảng Word).

### Đợt 2 (sub-agent Sonnet A, đọc)
- [x] **T2**: `DocxLocation`, `DocxPart`, `DocxContent`, `DocxTableCell`; `CustomFinding.IsTableValue`.
- [x] **T3**: `DocxTestFileBuilder` + `DocxHandler.ExtractAsync` + `DocxPackage`, `ParagraphText`, `StoryReader`, `TableHeaderTracker` + test extract + test quy tắc cột/dòng trên bảng Word.

### Đợt 3 (sub-agent Sonnet B, ghi; sau khi phiên chính kiểm tra đợt 2)
- [x] **T4**: `StoryWriter` (accept-all + edit), `DocxPartsWriter`, `DocxEditIndex`, `ApplyAsync`/`ApplyWithReportAsync`, `DocxApplyReport` + test apply/hash/validator/quét lại.

### Đợt 4 (phiên chính)
- [x] **T5**: review (cả hiệu năng theo skill `analyzing-dotnet-performance`), kiểm tra mục 5, cập nhật architecture §4 (`DocxLocation`), progress, plan 11 (mục 6 thay đổi), commit `feat(core): add docx handler`.

## 5. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Chỉ chạy test liên quan (không chạy toàn bộ, không chạy test App):
  - `dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Documents.Docx"` + độ phủ `[Veil.Core]Veil.Core.Documents.Docx.*` ≥ 80%.
  - `--filter-class` cho `ColumnDetectorTests`, `RowConditionDetectorTests` (vì đổi `CustomFinding`), `DocumentSourceTests`.
  - `--filter-namespace "Veil.Core.Tests.Documents.Xlsx"` nếu helper xlsx bị sửa.

## 6. Thay đổi so với lúc duyệt
- **Đọc thêm:**
  - Header/footer không mục nào tham chiếu vẫn được quét, `PartIndex = 3 × số mục + k`.
  - Text box VML đứng riêng (ngoài `mc:AlternateContent`) cũng được quét.
  - `w:delInstrText` gộp vào segment `DeletedText`; `w:instrText` lạc (không có `begin`) thành một trường riêng.
  - `w:smartTag` được SDK nạp dạng phần tử lạ, nên đọc theo `LocalName`.
  - Alt text chỉ đọc `wp:docPr`, không đọc `pic:cNvPr`.
- **Ghi:**
  - `StoryWalker` dùng chung cho đọc và ghi, nên số thứ tự đoạn/bảng/hình luôn khớp.
  - Hyperlink: đổi relationship giữ nguyên id; các hyperlink dùng chung một relationship cùng đổi theo (edit đầu tiên thắng). Relationship hyperlink không còn ai dùng (vd. nằm trong chữ bị xóa) bị xóa.
  - `mc:Fallback` cấp khối trong `document.xml` bị bỏ (khi đọc streaming chưa biết nhánh Choice); ở các part khác được thay bằng bản sao Choice đã sửa. Số text box Choice/Fallback lệch nhau thì bỏ cả Fallback. Alt text VML trong Fallback chép theo `wp:docPr`.
  - OLE liên kết ra file ngoài (đường dẫn có thể chứa tên người dùng) cũng bị gỡ và đếm. OLE trong chữ bị xóa bị gỡ trước khi chấp nhận thay đổi.
  - `AcceptedRevisions` đếm mọi `ins`/`del`/`moveFrom`/`moveTo`, dấu sửa trong `pPr/rPr`, `trPr`, `tcPr`, `numPr`, mọi `*PrChange`, `cellIns`/`cellDel`/`cellMerge`, dòng bị xóa.
  - Đích `mailto:` bị thay thành URI tương đối (giống xlsx).
  - Writer nhận edit theo (Part, PartIndex, Paragraph, Content, Index); `Cell`, `InTextBox` chỉ để hiển thị.
- **Hạn chế đã biết:**
  - Dấu đoạn bị xóa chỉ bỏ đánh dấu, 2 đoạn vẫn tách.
  - Bảng có mọi dòng bị xóa không bị gỡ bảng.
  - Khối tương thích (`mc:AlternateContent`) bọc dòng bảng chưa xử lý.
  - Bản vẽ lưu sẵn của SmartArt chỉ chép theo đúng chữ đoạn.
  - `strLit`/`numLit` của biểu đồ chưa xóa (giống xlsx); ActiveX, công thức toán chưa quét; metadata và tác giả sửa/comment để #13.
- **Hiệu năng** (Release, 150k khối, 3.000 edit): ghi ~0,85 giây, đọc ~1,3 giây; writer chỉ giữ một khối trong bộ nhớ. Đo kỹ ở #20.
- **Kết quả kiểm tra:** 126 test Docx (độ phủ ~95%), 234 test Xlsx (helper xlsx được mở `internal`), 93 test ColumnDetector/RowConditionDetector pass. File gốc không đổi (SHA-256); `OpenXmlValidator` không thêm lỗi; quét lại file xuất 0 phát hiện và không còn giá trị gốc trong mọi mục của gói.

