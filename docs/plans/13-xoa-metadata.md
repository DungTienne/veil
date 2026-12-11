# Plan 13: Xóa metadata từng mục (F10)

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #13 · Chức năng: F10 · Mockup: `mockups/export.html` (khối "Xóa thông tin ẩn của file"), `mockups/settings.html`
> Chế độ chạy: Tuần tự (1 sub-agent Sonnet, 2 đợt)

## Context
F10 (MVP): file Word/Excel mang thông tin ẩn ngoài nội dung (tác giả, công ty, comment, ảnh xem trước trang đầu, đường dẫn `C:\Users\<tên>`, nhật ký sửa Excel chứa giá trị cũ...). Màn Xuất (#17) cho chọn từng mục. #13 làm phần Core: `MetadataCleaner` chạy **sau** handler apply, trên stream file xuất (file tạm do ApplyService #14 mở), trả về báo cáo đếm số mục đã xóa ("Thông tin ẩn đã xóa: 37"). File gốc không bị đụng tới.

## 1. Quyết định (người dùng chọn 2026-12-11)
| # | Câu hỏi | Chọn |
|---|---|---|
| 1 | Giữ comment nhưng bật "Tác giả" | Tên người viết comment đổi thành **Tác giả 1, 2...** (viết tắt TG1, TG2...), nhất quán trong file |
| 2 | Mục "Sheet và dòng/cột ẩn" | **Bỏ ẩn, hiện ra hết** (sheet ẩn/rất ẩn, dòng, cột); không xóa dữ liệu |
| 3 | Nhật ký sửa Excel (`xl/revisions`) | **Luôn xóa**, không phụ thuộc công tắc |
| 4 | Dấu vết ngoài 6 mục | **Luôn xóa** cả 4 nhóm: ảnh xem trước; đường dẫn file/template/máy in; tiêu đề-chủ đề-từ khóa-mô tả; ngày giờ-thời gian sửa-số lần lưu-rsid |
| 5 | Checkbox "Lịch sử sửa" | **Bỏ checkbox**, thêm ghi chú "luôn xóa" dưới danh sách (cập nhật ui-design + mockup) |
| 6 | Tắt công tắc tổng | **Ảnh xem trước + nhật ký sửa Excel vẫn xóa** (chứa dữ liệu gốc chưa che); các thứ "luôn xóa" khác được giữ |

**Đề xuất của mình, chốt khi duyệt:**
- Bảng "Tác giả N" theo **từng file**, đánh số theo thứ tự xuất hiện đầu tiên (docx: `comments.xml` rồi `people.xml`; xlsx: danh sách `authors` của note theo thứ tự sheet, rồi `persons.xml`); cùng tên (so chuẩn hóa) → cùng số. Ghi chú ô kiểu cũ thường bắt đầu bằng run đậm `"<tên tác giả>:"` → đổi thành `"Tác giả N:"`.
- Comment bị xóa thì `date` của comment cũng hết; comment giữ lại thì bỏ `w:date`/`dT` (thuộc nhóm ngày giờ "luôn xóa").
- `.xls`: file xuất là xlsx do Veil dựng (không có docProps) nên phần thuộc tính tự sạch; vẫn chạy cleaner xlsx (cho mục bỏ ẩn sheet). PlainText: không làm gì.
- Ngoài phạm vi (ghi nợ): EXIF/GPS trong ảnh nhúng, chữ ẩn `w:vanish` của Word, tên view tùy chỉnh.

## 2. Ánh xạ mục → nội dung bị xóa
| Mục (mặc định) | docx | xlsx (+ xls) |
|---|---|---|
| Tác giả, người sửa cuối (bật) | core `creator`, `lastModifiedBy`; `w:author`/`w:initials` trong comment → Tác giả N/TGN; `people.xml`: author → Tác giả N, bỏ `presenceInfo` | core như docx; `authors` của note → Tác giả N + run đầu `"tên:"`; `persons.xml`: `displayName` → Tác giả N, bỏ `userId`/`providerId`; `fileSharing@userName` |
| Công ty, người quản lý (bật) | app `Company`, `Manager` | như docx |
| Comment và ghi chú ô (bật) | xóa `comments`, `commentsExtended`, `commentsIds`, `commentsExtensible`, `people`; trong mọi story xóa `commentRangeStart/End`, `commentReference` (run chỉ còn rPr thì xóa cả run) | xóa comments part, threaded comments, persons; trong VML chỉ xóa shape `ObjectType="Note"`, VML rỗng → xóa part + `legacyDrawing` |
| Thuộc tính tùy chỉnh (tắt) | `docProps/custom.xml`; `w:docVars` | `docProps/custom.xml` |
| Sheet và dòng/cột ẩn (tắt) | - | `state` hidden/veryHidden → visible; `row@hidden`, `col@hidden` → bỏ (ghi streaming) |
| **Luôn (kể cả tắt tổng)** | thumbnail | thumbnail; `xl/revisions/*` (+ `userNames`), quan hệ tới chúng |
| **Luôn (khi bật tổng)** | core title/subject/keywords/description/category/contentStatus/identifier, created/modified/lastPrinted/revision; app Template/TotalTime/HyperlinkBase; `w:attachedTemplate` + quan hệ; `printerSettings*`; `w:rsids` + mọi thuộc tính `w:rsid*` (streaming); `w:date` comment còn giữ | core/app như docx; `x15ac:absPath`; `printerSettings*` + `r:id` trong `pageSetup`; `dT` threaded comment |

## 3. Thiết kế
Thư mục mới `src/Veil.Core/Metadata/`:
- `MetadataOptions` (record, public): `Enabled`, `Authors`, `CompanyManager`, `Comments`, `CustomProperties`, `UnhideSheets`; `static Default` theo mockup (bật tổng + 3 mục đầu).
- `MetadataCategory` (enum): Authors, CompanyManager, Comments, CustomProperties, HiddenSheets, Thumbnail, RevisionLog, DocumentInfo, Paths, DatesAndHistory.
- `MetadataReport` (record, public): `IReadOnlyDictionary<MetadataCategory,int> Removed`, `Total`. Đếm: mỗi thuộc tính / comment / part / sheet-dòng-cột bỏ ẩn = 1. Không chứa giá trị.
- `MetadataCleaner` (public, instance): `Task<MetadataReport> CleanAsync(Stream package, DocumentType type, MetadataOptions options, CancellationToken ct)`; stream phải đọc/ghi/seek (như `DocxWriter.Apply`), mở bằng OpenXml SDK `AutoSave=false`, lưu xong `Position = 0`. Lỗi gói → `DocumentReadException(Corrupted)`.
- Nội bộ: `PackagePropertiesCleaner` (core/app/custom/thumbnail, chung), `DocxMetadataCleaner`, `XlsxMetadataCleaner`, `AuthorAliases` (tên → Tác giả N, chuẩn hóa bằng `ValueKey`/`TextNormalizer` sẵn có), `StreamingPartRewriter` (OpenXmlReader/Writer: lọc phần tử/thuộc tính; dùng cho story docx và worksheet - theo pattern `StoryWriter`/`WorksheetWriter`).
- Chuỗi "Tác giả N"/"TGN": hằng trong Core (giống `DefaultLabels`), không phải chuỗi UI.
- Không đổi handler; `IDocumentHandler` giữ nguyên. ApplyService (#14) gọi handler → cleaner.

## 4. Đợt triển khai (sub-agent Sonnet, tuần tự)
1. **Đợt 1:** model + `PackagePropertiesCleaner` + `DocxMetadataCleaner` + test docx.
2. **Đợt 2:** `XlsxMetadataCleaner` (+ đường .xls) + test xlsx/xls.

## 5. Test (skill `csharp-xunit`, namespace `Veil.Core.Tests.Metadata`)
- Dựng file bằng `DocxTestFileBuilder` / builder xlsx sẵn có (thêm docProps, comment, people, persons, revisions, thumbnail, printerSettings, rsid).
- Từng mục bật/tắt: đúng phần bị xóa, phần còn lại giữ nguyên; công tắc tổng tắt chỉ xóa thumbnail + revisions; đếm báo cáo đúng.
- Tác giả N: nhất quán, cùng tên → cùng số, run `"tên:"` của note.
- Xóa comment: không còn anchor/reference, quan hệ sạch; VML còn form control thì giữ.
- Bỏ ẩn: sheet/dòng/cột; sheet đang mở vẫn hợp lệ.
- Đầu-cuối: handler apply → cleaner → `OpenXmlValidator` không thêm lỗi; không còn tên tác giả/đường dẫn trong mọi part (tìm chuỗi trong gói); quét lại 0 phát hiện; file gốc không đổi (hash).
- .xls → xlsx: bỏ ẩn sheet hoạt động.

## 6. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Chỉ chạy `--filter-namespace "Veil.Core.Tests.Metadata"` (không chạy toàn bộ); độ phủ `[Veil.Core]Veil.Core.Metadata.*` ≥ 80%.
- Mở 1 docx + 1 xlsx xuất bằng Word/Excel thật (COM, ẩn): không đòi sửa file; File > Info không còn tác giả/công ty.

## 7. Kết quả & điểm lệch
- 66 test `Veil.Core.Tests.Metadata` pass, độ phủ `Veil.Core.Metadata` ~96%; build 0 warning, format sạch. Word/Excel thật (COM) mở file xuất không đòi sửa; tác giả/công ty/quản lý/tiêu đề rỗng; comment giữ lại hiện "Tác giả 1"/"TG1"; sheet/dòng/cột ẩn hiện ra.
- Thêm ngoài plan:
  - `dateUtc` trong `commentsExtensible` cũng bị xóa (cùng nhóm ngày giờ).
  - Cột ẩn Excel lưu `width="0"` → khi bỏ ẩn đặt lại 9.140625.
  - Tác giả `tc={id}` (ghi chú giữ chỗ của threaded comment) không phải tên → giữ nguyên, không đếm.
  - `w:printerSettings` trong section Word và `pageSetup r:id` bị gỡ cùng part máy in; part máy in do cleaner docx/xlsx gọi (`PackagePropertiesCleaner.RemovePrinterSettings`).
  - Core properties đi qua `PackageProperties` (SDK đánh dấu thử nghiệm OOXML0001) → `#pragma` có lý do.
- Cách đếm: tác giả = creator, lastModifiedBy, mỗi comment, mỗi person; comment = mỗi comment + mỗi part đi kèm; rsid = 1 mỗi part; part máy in dùng chung = 1; mỗi sheet/dòng/cột bỏ ẩn = 1.
- Hạn chế: `w:author` trên tracked change còn sót không đổi (luồng thường đã chấp nhận hết); VML hỏng XML để nguyên; `zeroHeight` chưa xử lý; `dT` bị bỏ dù schema ghi bắt buộc (Excel thật mở bình thường); entry `.bin` trong `[Content_Types].xml` còn lại (không chứa giá trị); worksheet ghi lại dùng tiền tố `x:` (hợp lệ).

## 8. Tài liệu khi xong
- `requirements.md` F10: chi tiết các mục, luôn xóa, quyết định trên.
- `architecture.md` §3 (Metadata/), §4 (`MetadataOptions`, `MetadataReport`), §6 bước 6.
- `ui-design.md` + `mockups/export.html`: bỏ checkbox "Lịch sử sửa", thêm ghi chú luôn xóa; caption settings.
- `progress.md`: #13 Đã xong, mục Đã xong, nhật ký; nợ cho #14 (gọi cleaner sau apply, đưa `MetadataReport` vào báo cáo, lưu `MetadataOptions` trong settings), #16 ghi chú "comment sẽ bị gỡ", #17 UI.
- Lưu plan → `docs/plans/13-xoa-metadata.md` (mục điểm lệch).
