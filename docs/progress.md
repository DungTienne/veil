# Tiến độ

## Trạng thái giai đoạn
| Giai đoạn | Trạng thái | Ghi chú |
|---|---|---|
| 1. Yêu cầu & nghiệp vụ | Đã chốt (2026-12-11) | |
| 2. Kiến trúc & tech stack | Đã chốt (2026-12-11) | Đã cài skills cho stack trong `.claude/skills/` |
| 3. Conventions | Đã chốt (2026-12-11) | |
| 4. Giao diện mẫu | Đã chốt (2026-12-11) | Ghi chú khi code: icon file từ svgl.app, form quy tắc dạng modal (`ui-design.md` mục 7) |
| 5. Code | Đang làm | **Backlog MVP #1-#20 (+ #12a) xong** (2026-12-14): đủ các màn hình, đạt NFR hiệu năng, có bản portable `Veil.exe`; repo GitHub `DungTienne/veil` (MIT). **Đã phát hành v0.1.0** (2026-12-14, GitHub Release qua workflow tự động). **#22 mở rộng loại dữ liệu (F11) xong** (2026-12-17, chưa phát hành): 16 loại tự nhận diện, gom nhóm giao diện, bộ quy tắc cũ tự nâng cấp (ADR-017). Còn: người dùng thử tay, quyết định ra bản v0.2.0, chọn hướng tiếp |

## Bước tiếp theo
0. **#24 Khôi phục (plan 24) xong code 2026-12-21** (8 đợt, ADR-019, chưa phát hành). **2026-12-22 người dùng thử tay đạt:** xlsx 1 sheet che CCCD + ngày sinh, AI tách thành 3 sheet (dữ liệu ở sheet 3) → khôi phục đúng; bản mới đã cài cho shortcut Desktop (`%LOCALAPPDATA%\Programs\Veil\Veil.exe`). Còn có thể thử thêm: màn Xuất bật "Cho phép khôi phục" + đặt mật khẩu → gửi file sạch cho AI → màn Khôi phục kéo thả file AI trả về (luồng chọn file/kéo thả chưa smoke test headless được), duyệt mã lệch, mở file `_restored` trong Word/Excel; thử Dán văn bản → vùng khôi phục; thử Nhập/Xuất khóa sang máy khác. Đề xuất cải tiến còn mở: dòng tóm tắt bộ quy tắc ở Dán văn bản khi công tắc bật; đếm số ô số/ngày trả về đúng kiểu; báo cáo khôi phục xlsx; mã trong bộ nhớ đệm biểu đồ/pivot; mở nhiều khóa chậm (PBKDF2 600.000 vòng, lần lượt). Test hiệu năng docx xuất + kiểm chứng sát ngưỡng 3 giây khi máy nhiễu (có từ trước #24).
1. **Việc tiếp ngay sau #22 (2026-12-17):**
   - Người dùng thử các loại mới trên **file thật** (Word/Excel có STK, thẻ, MST, ngày sinh, biển số, IP...): xem có nhận nhầm tràn lan không, chỉnh từ khóa/ngoại lệ nếu cần; thử cột Excel kiểu ngày với tiêu đề "Ngày sinh"; thử màn Quy tắc 4 nhóm và màu chip Tài chính/Khác ở theme sáng và tối;
   - thử **nút đóng InfoBar** "Đã thêm N loại dữ liệu mới..." ở màn Làm sạch file (smoke test headless chưa bấm được), cùng với nút "Mở Quy tắc";
   - **v0.2.0 đã push tag (2026-12-17)**: xem tab Actions của workflow `release.yml`; thành công thì tải thử `Veil-0.2.0-win-x64.exe` trong Release nháp rồi bấm Publish; lỗi thì báo Claude sửa, xóa và tạo lại tag như v0.1.0.
2. Người dùng thử tay trên app thật (smoke test headless không làm được):
   - **màn Xuất**: hộp chọn "Thư mục khác…", "Lưu báo cáo" (hộp lưu), file còn sót → InfoBar + hộp "Xem", nhiều thư mục đích → menu "Mở thư mục", trạng thái đang xuất + Hủy với lô lớn;
   - **màn Làm sạch file**: kéo thả file/thư mục, đổi bộ quy tắc khi đã có kết quả;
   - **màn Duyệt**: ComboBox "Cách xử lý", chọn nhiều bằng Ctrl/Shift → BulkBar, ComboBox file/sheet, theme sáng;
   - **màn Quy tắc**: Enter trong ô ngoại lệ, menu "…" của bộ và từng quy tắc (Nhập/Xuất .json, Đổi tên, Nhân bản, Xóa, Khôi phục), bấm đúp để sửa, bật/tắt loại có sẵn, InfoBar "Quét lại" ở màn Làm sạch sau khi sửa bộ;
   - **màn Cài đặt**: đổi Chế độ màu ngay khi đang chạy (Sáng/Tối), "Thư mục khác…" + "Đổi…" (hộp chọn thư mục, Hủy), Hủy hộp Khôi phục mặc định, "Mở thư mục nhật ký";
   - **màn Dán văn bản**: Sao chép nhiều lần (bản sửa thử lại khi clipboard bận, nợ #8 - chưa tái hiện được lỗi thật).
   - **bản portable** `publish\Veil.exe` chép sang máy/thư mục khác (cả máy không quyền admin, Windows 10): khởi động lần đầu, SmartScreen, kéo thả, mở file/thư mục kết quả.
3. Quyết định đề xuất cải tiến từ #20 (mục Đề xuất cải tiến): "Gần đây" thêm lại nhiều file liên tiếp (tăng tốc xuất xlsx đã xong ở #23). Đo lại test hiệu năng xlsx khi máy bình thường (2026-12-21 máy chậm gấp ~3 lần, quét xlsx vượt ngưỡng 12 giây của test quét).
4. Quyết định bước sau MVP: làm tiếp chức năng "Sau" (F12 họ tên/địa chỉ, F17, F15…) / Phase 2, ký số exe. (F11 đã xong ở #22.)
## Backlog (giai đoạn 5)
Thứ tự: nền tảng → lõi nhận diện → **mốc dùng thử sớm** (Dán văn bản chạy thật, #8) → xử lý file → pipeline → các màn hình → hoàn thiện.
| # | Phần việc | Chức năng | Trạng thái | Plan | Ghi chú |
|---|---|---|---|---|---|
| 1 | Khởi tạo solution: git init, `.slnx`, Directory.Build/Packages.props, .editorconfig, .gitattributes, .gitignore; project Core, App (cửa sổ trống), Core.Tests; build 0 warning + test chạy | - | Đã xong | `docs/plans/01-khoi-tao-solution.md` | Ghi phiên bản package chính xác vào architecture.md |
| 2 | Core model & interface: TextSegment, Location, Finding, Rule, Profile, IDocumentHandler, IDetector, IRedactionStrategy | - | Đã xong | `docs/plans/02-core-model-interface.md` | ADR-011 |
| 3 | Detector có sẵn: SĐT (di động/bàn/+84/ô số), Email, CCCD, CMND + mức tin cậy + từ khóa ngữ cảnh + allowlist | F02, F07 | Đã xong | `docs/plans/03-detector-co-san.md` | 284 test |
| 4 | 6 cách xử lý + PseudonymMap nhất quán, thứ tự xác định | F04 | Đã xong | `docs/plans/04-cach-xu-ly.md` | 457 test (cùng Detection) |
| 5 | Quy tắc riêng mức văn bản: Từ khóa/danh sách, Mẫu (#/A), Regex, Sau nhãn | F03 (a, b, e) | Đã xong | `docs/plans/05-quy-tac-rieng-van-ban.md` | 490 test Detection |
| 6 | PlainText handler + pipeline quét/áp dụng trên chuỗi | F18 (lõi) | Đã xong | `docs/plans/06-plaintext-pipeline.md` | 144 test Pipeline + Documents |
| 7 | App shell: Generic Host/DI, theme sáng/tối theo hệ thống, design tokens, Be Vietnam Pro, icon Fluent, rail điều hướng, Strings.resx | - | Đã xong | `docs/plans/07-app-shell.md` | ADR-012 Serilog |
| 8 | Màn Dán văn bản | F18 | Đã xong | `docs/plans/08-man-dan-van-ban.md` | **Mốc dùng thử sớm** đạt; ADR-013 (Veil.App.Tests), 38 test |
| 9 | Xlsx handler: đọc streaming (shared string, inline, ô số, comment, sheet/dòng/cột ẩn, header/footer, literal trong công thức) + ghi file mới | F01 | Đã xong | `docs/plans/09-xlsx-handler.md` | 225 test Xlsx; hash gốc không đổi; validator sạch |
| 10 | Quy tắc theo cột & điều kiện dòng (xlsx) | F03 (c, d) | Đã xong | `docs/plans/10-quy-tac-cot-dong.md` | "Xóa dòng" = giữ dòng, xử lý mọi ô |
| 11 | Docx handler: ghép run, bảng, header/footer, footnote, comment, text box, hyperlink mailto + ghi file mới | F01 | Đã xong | `docs/plans/11-docx-handler.md` | 126 test Docx; chấp nhận mọi tracked changes; quy tắc cột/dòng áp cho bảng Word |
| 12 | Xls handler: đọc ExcelDataReader → ghi xlsx | F01 | Đã xong | `docs/plans/12-xls-handler.md` | 189 test Xls; xlsx trong bộ nhớ; báo phần mất cụ thể |
| 12a | Sửa: header/footer Excel quét theo vùng trái/giữa/phải, bỏ mã định dạng (lỗi từ #9) | F01 | Đã xong | `docs/plans/12a-header-footer-excel.md` | Index = 3 × slot + vùng |
| 13 | Xóa metadata từng mục | F10 | Đã xong | `docs/plans/13-xoa-metadata.md` | 66 test Metadata; ảnh xem trước + nhật ký Excel luôn xóa; bỏ checkbox "Lịch sử sửa" |
| 14 | Pipeline lô: BatchRunner song song (file + sheet), tiến độ, hủy; ApplyService (file tạm → đổi tên); ReportBuilder; kiểm chứng sau xuất; ProfileStore + settings JSON | F06, F08, F09, F20 | Đã xong | `docs/plans/14-pipeline-lo.md` | 497 test liên quan; báo cáo xlsx |
| 15 | Màn Làm sạch file (trống + đang quét) | F01, F09 | Đã xong | `docs/plans/15-man-lam-sach-file.md` | Icon file từ svgl.app |
| 16 | Màn Duyệt kết quả (gom theo giá trị, lọc, chi tiết, bulk, co giãn) | F05, F07 | Đã xong | `docs/plans/16-man-duyet-ket-qua.md` | ListBox ảo hóa, không dùng DataGrid |
| 17 | Màn Xuất & báo cáo | F06, F10, F20 | Đã xong | `docs/plans/17-man-xuat-bao-cao.md` | Kèm "Gần đây" ở màn Làm sạch |
| 18 | Màn Quy tắc (form thêm/sửa dạng **modal**) | F02-F04, F07, F08 | Đã xong | `docs/plans/18-man-quy-tac.md` | `IActiveProfileService` dùng chung; 12 quyết định |
| 19 | Màn Cài đặt | F10, F20, NFR | Đã xong | `docs/plans/19-man-cai-dat.md` | `ISettingsService` dùng chung; `VEIL_DATA_DIR` (ADR-014) |
| 20 | Hiệu năng (file ~1 triệu ô), đóng gói single-file portable, smoke test bằng agent-desktop **chỉ phần bị ảnh hưởng bởi đóng gói** (khởi động, font/icon nhúng, đọc/ghi file từ bản portable) | NFR | Đã xong | `docs/plans/20-hieu-nang-dong-goi.md` | ADR-005, ADR-015; đạt NFR không cần tối ưu; exe 73,9 MB |
| 21 | Quy trình phát hành tự động: GitHub Actions (tag `v*` → test toàn bộ → Release nháp), CHANGELOG | - | Đã xong | `docs/plans/21-quy-trinh-phat-hanh.md` | ADR-016; v0.1.0 đã phát hành |
| 22 | Mở rộng loại dữ liệu tự nhận diện: STK, thẻ, MST, hộ chiếu, BHXH, BHYT, GPLX, ngày sinh (cả ô ngày Excel), biển số, IP, MAC, bí mật kỹ thuật; gom nhóm giao diện; tự nâng cấp bộ quy tắc cũ | F11, F02, F04, F07 | Đã xong | `docs/plans/22-mo-rong-loai-du-lieu.md` | 16 quyết định (2026-12-17), 6 đợt, 9 commit; ADR-017; 16 loại, đạt NFR sau tối ưu nhẹ |
| 23 | Tăng tốc xuất xlsx: kiểm chứng F20 song song theo sheet (`XlsxSheetReader`), áp quy tắc metadata của worksheet ngay trong lượt ghi | NFR, F10, F20 | Đã xong | `docs/plans/23-tang-toc-xuat-xlsx.md` | 3 quyết định (2026-12-21), 3 đợt; ADR-018; NFR xuất < 20 giây; file xuất giống hệt bản cũ |
| 24 | Khôi phục dữ liệu đã che từ file/văn bản AI trả về: file khóa `.veilkey` mã hóa bằng mật khẩu (DPAPI lưu mật khẩu), màn Khôi phục, khớp mềm + duyệt tay, ô số/ngày Excel về kiểu gốc, F19 ở Dán văn bản, Copy lời dặn cho AI | F16, F19 | Đã xong | `docs/plans/24-khoi-phuc.md` | 13 quyết định (2026-12-21), 8 đợt; ADR-019; mockup `restore.html` đã duyệt |

## Đã xong
### 2026-12-11 - #1 Khởi tạo solution
- Đã làm: Veil.slnx (Veil.Core, Veil.App → Veil.exe, Veil.Core.Tests); global.json (SDK 10.0.400, test runner Microsoft Testing Platform); Directory.Build.props (warnings as errors, analyzers latest-recommended); Directory.Packages.props (phiên bản chốt); .editorconfig (quy tắc đặt tên gây lỗi build); .gitattributes/.gitignore; cửa sổ Avalonia trống; 1 smoke test; git init + commit đầu `cc6f8c0`.
- Kiểm tra: build 0 warning, format sạch, test 1/1 pass, coverlet.MTP ra báo cáo cobertura, agent-desktop thấy cửa sổ "Veil".
- File chính: `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `global.json`, `src/Veil.App/*`.
- Tài liệu đã cập nhật: architecture (phiên bản, test MTP), conventions (lệnh độ phủ), decisions (ADR-010), CLAUDE.md (lệnh thường dùng), plan 01 (mục 7 lệch).
- Còn dở / nợ: `AssemblySmokeTests` là test tạm - xóa ở #2 khi có test thật. Lệnh độ phủ có `--coverlet-threshold 80` chỉ có ý nghĩa từ #2 (Core chưa có code).

### 2026-12-11 - #2 Core model & interface
- Đã làm: model trong `Model/` (Location/TextLocation, TextSegment, Finding che giá trị khi in, TextEdit, RedactionOptions, Rule đa hình + 6 kiểu, AllowlistEntry, Profile), `DocumentSource` + `IDocumentHandler` (ExtractAsync/ApplyAsync ra Stream), `IDetector`, `IRedactionStrategy` + `PseudonymMap` rỗng, `DefaultProfile`, `ProfileJsonContext` (source-gen). Quyết định nghiệp vụ: allowlist so khớp chuẩn hóa, từ khóa mặc định không phân biệt hoa/thường + nguyên từ, profile mặc định theo mockup.
- Kiểm tra: build 0 warning, format sạch, 34 test (Model/Documents/Profiles) pass, độ phủ dòng Core 100%.
- Tài liệu đã cập nhật: decisions (ADR-011), architecture §2 §4, requirements (F02, F03, F07), plan 02.
- Còn dở / nợ: `PseudonymMap` rỗng (#4); Location cho Docx/Xlsx thêm ở #9/#11; JSON profile đang escape tiếng Việt, xử lý ở `ProfileStore` (#14); hành động "xóa dòng" của RowConditionRule chốt ở #10.

### 2026-12-11 - #3 Detector có sẵn
- Đã làm: `PhoneDetector` (di động theo đầu số nhà mạng, máy bàn 02x, tổng đài 1900/1800, ô 9 số mất số 0), `EmailDetector`, `CitizenIdDetector` (mã tỉnh, giới tính/thế kỷ, năm sinh), `LegacyIdDetector`; từ khóa ngữ cảnh không dấu, khớp nguyên từ, trong 30 ký tự + tiêu đề cột; `Allowlist` so khớp chuẩn hóa; `BuiltInDetectors.Create(rules)`.
- Kiểm tra: build 0 warning, format sạch, 284 test Detection pass, độ phủ 98.7%.
- Tài liệu đã cập nhật: requirements F02 (chính sách nhận diện), architecture §3, plan 03 (mục 6: các điểm lệch, nhận nhầm đã biết).
- Còn dở / nợ: chưa ghép detector + allowlist trên cả tài liệu (pipeline #6); bỏ trùng giữa các detector khác loại để #6 làm; danh sách từ khóa chưa cho người dùng chỉnh.

### 2026-12-11 - #4 Cách xử lý + PseudonymMap
- Đã làm: 6 strategy (Remove, MaskAll, MaskPartial, Label, Pseudonym, Fake) + `RedactionStrategies.Create`; `PseudonymMap` (mã giả `[NHÃN_001]` theo giá trị chuẩn hóa, dữ liệu giả ngẫu nhiên mỗi lô nhưng nhất quán, `IsGenerated` cho F20); `Masking`, `FakeValueGenerator`, `DefaultLabels`; tách `ValueKey`, `VietnamProvinces`.
- Kiểm tra: build 0 warning, format sạch, 457 test Redaction + Detection pass, độ phủ Redaction 100%.
- Tài liệu đã cập nhật: requirements F04 (chi tiết), ui-design §7 (`[KHACH_HANG_001]`), architecture §4, plan 04.
- Còn dở / nợ: ApplyService (#14) phải gọi `PseudonymMap` theo thứ tự file → vị trí; F20 dùng `IsGenerated`.

### 2026-12-11 - #5 Quy tắc riêng mức văn bản
- Đã làm: `KeywordDetector`, `PatternDetector` (mẫu `#`/`A`/`*` + regex có giới hạn 200 ms, đếm `TimedOutSegments`), `LabelDetector` (3 kiểu kết thúc), `CustomRuleValidator` + `CustomRuleError`, `CustomRuleDetectors.Create` → `CustomRuleDetectorSet` (detector + quy tắc không hợp lệ), `ComposedText` (khớp cả văn bản gõ kiểu tổ hợp). Kết quả quy tắc riêng: `Custom`, tin cậy Cao.
- Kiểm tra: build 0 warning, format sạch, 490 test Detection pass, độ phủ 98.9%.
- Tài liệu đã cập nhật: requirements F03 (chi tiết mức văn bản), architecture §3, plan 05 (mục 6 điểm lệch).
- Còn dở / nợ: #6 ghép detector có sẵn + quy tắc riêng, bỏ trùng/chồng lấn; báo `TimedOutSegments` và quy tắc không hợp lệ ở báo cáo (#14); form #18 hiện mã lỗi `CustomRuleError` bằng chuỗi `Strings.resx`.

### 2026-12-11 - #6 PlainText handler + pipeline
- Đã làm: `PlainTextHandler` + `PlainTextDocument` (theo dòng, giữ kiểu xuống dòng); `Pipeline/Scanner` (detector có sẵn + quy tắc riêng, chồng lấn "đoạn dài thắng, gộp nếu chồng một phần", tách ngoại lệ, bỏ giá trị Veil đã sinh, cảnh báo quy tắc lỗi/regex quá giờ); `EditBuilder`; `TextCleaner` (F18, mã giả suốt phiên, `Reset`, `UpdateProfile`) + `TextCleanResult`/`CleanedSpan` (không chứa giá trị gốc). `PatternDetector.RuleId`.
- Kiểm tra: build 0 warning, format sạch, 79 test Pipeline + 65 test Documents pass (độ phủ 100%), 25 test PatternDetector pass.
- Tài liệu đã cập nhật: requirements (chồng lấn, F18), architecture §3 §6, plan 06 (mục 6).
- Còn dở / nợ: ApplyService/file tạm/báo cáo/F20 ở #14 (dùng lại `Scanner` + `EditBuilder`, `PseudonymMap.IsGenerated`); #8 gọi `TextCleaner.Clean` qua `Task.Run`.

### 2026-12-11 - #7 App shell
- Đã làm: Generic Host + Serilog (log theo ngày, giữ 7 file, không ghi message exception); tokens sáng/tối, typography, màu nhấn hổ phách ghi đè Fluent; font Be Vietnam Pro nhúng; icon Fluent (path); logo `LogoMark`; title bar tự vẽ + Mica; rail (Làm sạch file, Dán văn bản, Quy tắc, Cài đặt ở đáy, So sánh ẩn); 4 trang giữ chỗ; `IThemeService`; `Strings.resx` strongly-typed.
- Kiểm tra: build 0 warning, format sạch; agent-desktop: điều hướng đúng; ảnh chụp theme tối khớp mockup; log chỉ có sự kiện.
- Tài liệu đã cập nhật: decisions (ADR-012), architecture (thư viện phụ, §3), ui-design §6, plan 07 (mục 6).
- Còn dở / nợ: chưa xem theme sáng và nền đặc trên Windows 10 bằng mắt; lỗi UI chưa bắt chưa có dialog thân thiện; icon `.ico` ở #20; chọn theme trong Cài đặt ở #19.

### 2026-12-11 - #8 Màn Dán văn bản
- Đã làm: `PasteTextViewModel` (tự làm sạch sau 0,3 giây, Ctrl+Enter, Dán, Xóa, Sao chép + "Đã sao chép", Bắt đầu lại, chip theo loại, ghi chú ngoại lệ, cảnh báo quy tắc); `PasteTextView` 2 khung theo mockup, tô chỗ đã thay; `IClipboardService`, `INavigationService`; `ProfileSummaryFormatter`; `Components.axaml`, control `Icon`; project `tests/Veil.App.Tests` (ADR-013).
- Kiểm tra: build 0 warning, format sạch, 38 test ViewModel pass; chạy app với văn bản mẫu: kết quả + chip đúng, log không chứa giá trị.
- Tài liệu đã cập nhật: decisions (ADR-013), architecture §3, conventions §6, CLAUDE.md, ui-design §6, plan 08 (mục 6).
- Còn dở / nợ: Sao chép/Dán và Ctrl+Enter chưa kiểm tra trên app thật; bộ quy tắc mặc định chưa có ngoại lệ nên tổng đài 1900 6868 bị che; dropdown bộ quy tắc chờ #14/#18.

### 2026-12-11 - #9 Xlsx handler
- Đã làm: `XlsxHandler` đọc streaming. Nơi quét gồm ô chữ/số, hằng chuỗi công thức, note, threaded comment, header/footer, hình vẽ, biểu đồ, data validation, hyperlink, alt text, SmartArt; đoán dòng tiêu đề trong 10 dòng đầu; `GetSheetCount`/`ExtractSheetAsync` cho quét song song. `ApplyAsync`/`ApplyWithReportAsync` ghi file mới:
  - Thay theo ô, chuỗi dùng chung không còn ô nào dùng thì bị xóa nội dung, ô số đổi thành ô chữ.
  - Xóa kết quả lưu sẵn của mọi công thức, đặt `fullCalcOnLoad`, xóa calcChain.
  - Làm rỗng pivot cache (cả nhóm), xóa chart cache và file Excel nhúng của biểu đồ, xóa giá trị lưu sẵn của liên kết ngoài.
  - Tên cột Bảng Excel trùng thì thêm số và sửa tham chiếu cấu trúc.
  - Thêm `XlsxLocation`/`XlsxPart`, `FileErrorCode`, `DocumentReadException`.
- Kiểm tra: build 0 warning, format sạch, 225 test Xlsx (94.7%) + 17 test Documents pass; file gốc không đổi; file xuất hợp lệ; quét lại file xuất 0 phát hiện.
- Tài liệu đã cập nhật: requirements F01 (chi tiết xlsx), architecture §4, plan 09 (9 quyết định, mục 6).
- Còn dở / nợ: chữ trong khung ghi chú VML cũ, tên vùng, `x14`, custom XML, alt text trong biểu đồ, tham chiếu cấu trúc trong định dạng có điều kiện; chưa kiểm tra bằng Excel thật rằng pivot đã làm rỗng mở không bị đòi sửa file; đo hiệu năng file 1 triệu ô ở #20; #14 phải bỏ `output` khi `ApplyAsync` lỗi giữa chừng.

### 2026-12-11 - #10 Quy tắc theo cột & điều kiện dòng
- Đã làm: `ColumnDetector`, `RowConditionDetector`, `HeaderMatcher` (chứa, nguyên từ, không phân biệt hoa/thường); `TextSegment.Row` + `RowCell` (reader giữ một dòng rồi phát kèm các ô cùng dòng); `CustomRuleError.NoColumnHeader/NoConditionValue`; nối vào `CustomRuleDetectors` (Scanner không đổi). Quyết định: giữ dòng và xử lý mọi ô; so giá trị bằng sau chuẩn hóa; áp cho ô + hằng chuỗi công thức; không có tiêu đề thì không áp.
- Kiểm tra: build 0 warning, format sạch, 234 test Documents.Xlsx + 165 test liên quan pass, độ phủ lớp mới 100%; test đầu-cuối xuất file (che cột, xóa dòng, file gốc không đổi).
- Tài liệu đã cập nhật: requirements F03, architecture (model, Detection), plan 10 (mục 6).
- Còn dở / nợ: #14 báo "không tìm thấy dòng tiêu đề" (suy ra từ sheet có ô nhưng không segment nào có `Context`); form #18 cần chuỗi cho 2 mã lỗi mới; `TextSegment.ToString` còn in `Text`.

### 2026-12-11 - #11 Docx handler
- Đã làm: `DocxHandler` đọc theo từng đoạn, ghép run. Nơi quét gồm thân, bảng, header/footer, footnote/endnote, comment, text box, chữ ẩn, chữ chèn/xóa, hyperlink (đích + tooltip), mã trường, alt text, biểu đồ, SmartArt, custom XML, glossary. `document.xml` đọc/ghi streaming theo đoạn/dòng bảng. `ApplyAsync`/`ApplyWithReportAsync` → `DocxApplyReport`:
  - chấp nhận mọi tracked changes;
  - thay theo "run đầu";
  - Fallback text box chép từ nhánh Choice đã sửa;
  - xóa cache biểu đồ, gỡ workbook nhúng và đối tượng OLE (giữ ảnh xem trước).
  - Thêm `DocxLocation`/`DocxPart`/`DocxContent`/`DocxTableCell`; `CustomFinding.IsTableValue` để quy tắc cột/dòng áp cho bảng Word (tiêu đề = dòng "lặp tiêu đề" hoặc dòng 1); ngữ cảnh = đoạn liền trước nếu ≤ 50 ký tự.
- Kiểm tra: build 0 warning, format sạch, 126 test Docx (~95%) + 234 test Xlsx + 93 test detector cột/dòng pass; file gốc không đổi; `OpenXmlValidator` không thêm lỗi; quét lại file xuất 0 phát hiện, không còn giá trị gốc trong gói.
- Tài liệu đã cập nhật: requirements F01 (chi tiết docx), F03 (bảng Word), architecture §4, plan 11 (7 quyết định, mục 6).
- Còn dở / nợ: hạn chế ở plan 11 mục 6 (dấu đoạn bị xóa không gộp đoạn, bảng bị xóa hết dòng, `mc:AlternateContent` bọc dòng bảng); #13 xử lý tác giả comment/revision, `people.xml`; #14 hiển thị chữ bị xóa với ghi chú "sẽ bị gỡ", đưa `DocxApplyReport` vào báo cáo, bỏ `output` khi apply lỗi; #16 dựng chuỗi vị trí từ `DocxLocation`.

### 2026-12-11 - #12 Xls handler
- Đã làm: `XlsHandler` (Extract/Apply/ApplyWithReport/`InspectAsync`) chuyển .xls → xlsx trong bộ nhớ bằng `XlsToXlsxConverter` (ExcelDataReader) rồi dùng lại đường đọc/ghi xlsx (`XlsxWorkbook.Open(Stream)`, `XlsxHandler.ReadWorkbookAsync`, `XlsxWriter.Apply(Stream)`); giữ giá trị, sheet ẩn/rất ẩn, sheet đang mở, dòng/cột ẩn, độ rộng, chiều cao, ô gộp, căn lề, định dạng số, header/footer; công thức → giá trị, ô lỗi giữ mã. `BiffContentScanner` + `XlsLostContent` đếm phần bị mất (công thức, comment, hình vẽ, hyperlink, DV, tên vùng, chart sheet, macro); `CompoundFile.TryReadStream/HasEntry/HasAnyStream`. File mẫu thật sinh bằng Excel (`tests/TestFiles/xls/`, script `make-xls-fixtures.ps1`).
- Kiểm tra: build 0 warning, format sạch, 189 test Xls (91,8%) + 248 test Xlsx + 126 test Docx pass; file gốc không đổi; validator sạch; quét lại 0 phát hiện, không còn giá trị gốc; Excel thật mở file xuất không đòi sửa.
- Tài liệu đã cập nhật: requirements F01 (chi tiết xls), architecture §4 §6, decisions (bổ sung ADR-004), plan 12 (mục 6).
- Còn dở / nợ: #13 ghi chú .xls tự sạch metadata; #14 đặt đuôi `<ten>_cleaned.xlsx` cho .xls, đưa `XlsLostContent` vào báo cáo, .xls song song theo file (không theo sheet); #15/#16 hiện "sẽ xuất ra .xlsx" + phần bị mất; mất wrap text, cột ẩn sau cột dữ liệu cuối; đo hiệu năng ở #20.
### 2026-12-11 - #12a Sửa header/footer Excel
- Đã làm: `HeaderFooterText` tách header/footer theo vùng `&L/&C/&R`, bỏ mã định dạng/font/cỡ/màu, trường tự động thành dấu cách, `&&` → `&`; khi ghi giữ mã, chữ mới vào phần chữ đầu (`TextEdits.ApplyToRuns`), thoát `&` → `&&`. `WorksheetReader`/`WorksheetWriter` dùng `Index = 3 × slot + vùng` (áp cho cả xls).
- Kiểm tra: build 0 warning, format sạch, 320 test Xlsx + 190 test Xls pass, `HeaderFooterText` 100%; Excel thật mở file xuất, header/footer đúng.
- Tài liệu đã cập nhật: requirements F01, architecture §4, plan 12a.
- Còn dở / nợ: #16 dựng chuỗi vị trí "Header trang lẻ · bên trái/giữa/phải" từ Index.

### 2026-12-11 - #13 Xóa metadata từng mục
- Đã làm: `Metadata/` - `MetadataCleaner.CleanAsync(stream, type, options)` chạy sau apply trên file xuất; `MetadataOptions` (tổng + 5 mục), `MetadataCategory`, `MetadataReport` (chỉ đếm); `PackagePropertiesCleaner` (core/app/custom/thumbnail, máy in), `DocxMetadataCleaner` (comment + part đi kèm, settings, rsid, docVars, template), `XlsxMetadataCleaner` + `XlsxCommentsCleaner` (revisions, absPath, note/threaded/persons, VML chỉ gỡ shape Note, bỏ ẩn sheet/dòng/cột), `AuthorAliases` ("Tác giả N"/"TGN"), `StreamingPartRewriter` (part lớn qua OpenXmlReader/Writer, buffer > 4 MB ra file tạm).
- Quyết định: tên tác giả comment → Tác giả N; bỏ ẩn (không xóa); nhật ký Excel + ảnh xem trước luôn xóa kể cả tắt tổng; tiêu đề/ngày giờ/đường dẫn luôn xóa khi bật tổng; bỏ checkbox "Lịch sử sửa".
- Kiểm tra: build 0 warning, format sạch, 66 test Metadata pass (~96%); validator không thêm lỗi; không còn tên/đường dẫn trong gói; quét lại 0 phát hiện; file gốc không đổi; Word/Excel thật mở file xuất không đòi sửa.
- Tài liệu đã cập nhật: requirements F10, architecture §3 §4 §6, ui-design §5, mockups export/settings, plan 13 (mục 7).
- Còn dở / nợ: #14 gọi `MetadataCleaner` sau apply, đưa `MetadataReport` vào báo cáo ("Thông tin ẩn đã xóa"), lưu `MetadataOptions` trong settings; #16 ghi chú "comment sẽ bị gỡ" khi mục Comment bật; #17 UI 5 checkbox + ghi chú luôn xóa; EXIF ảnh, `w:vanish`, `zeroHeight` chưa làm.

### 2026-12-11 - #14 Pipeline lô
- Đã làm (4 đợt):
  - `Profiles/`: `AppSettings` + `SettingsStore`, `ProfileStore` (list/load/save/rename/delete/import/export/khôi phục Mặc định), ghi nguyên tử, JSON tiếng Việt không escape.
  - `Pipeline/`: `BatchRunner` (N file song song, sheet xlsx song song với giới hạn chung, `PauseGate`, hủy không ném, `FileStamp`, `SheetsWithoutHeader`, `XlsLost`); `ApplyService` (mã giả cả lô trên 1 luồng theo thứ tự file → vị trí, `OutputPathResolver` với `Veil_cleaned` + thêm số, file tạm ẩn → `MetadataCleaner` → F20 → đổi tên, xóa file tạm khi lỗi/hủy, `SourceChanged`); `ReportBuilder` + `ReportWriter` (xlsx 3 sheet, streaming) + `IReportText`.
  - App: `AddVeilCore` đăng ký dịch vụ Core, `ReportText` (140 khóa resx).
- Quyết định: thư mục con `Veil_cleaned`; trùng tên thêm số; F20 tách giá trị đã bỏ qua; báo cáo xlsx luôn có sheet Vị trí; hủy xuất giữ file đã xong; gốc đổi sau quét → báo quét lại; "Mặc định" sửa được + khôi phục.
- Kiểm tra: build 0 warning, format sạch, test liên quan pass (Profiles 123, BatchRunner/PauseGate/XlsxHandlerExtract 97, ApplyService/OutputPathResolver 51, Report 30, App 196); hash file gốc không đổi; báo cáo không chứa giá trị gốc/mã giả; app khởi động bình thường.
- Tài liệu đã cập nhật: requirements (F06, F09, F20, Profile), architecture (§1, §3, §4, §6, §7), decisions (ADR-006), ui-design §5, plan 14 (mục 6).
- Còn dở / nợ: #15-#17 nối UI vào `BatchRunner`/`ApplyService`/`ReportWriter`; #18 `ProfileStore` + chuỗi lỗi `ProfileErrorCode`; #19 `SettingsStore` (theme hiện chưa đọc từ settings); `Random` dùng chung trong `ApplyService`; hiển thị chữ bị xóa docx "sẽ bị gỡ" (#16).

### 2026-12-14 - #17 Màn Xuất & báo cáo
- Đã làm (3 đợt):
  - **Core:** `AppSettings.RecentFiles` (`RecentFile`, tối đa 10, `WithRecentFiles`/`ClearRecentFiles`); `SettingsStore.UpdateAsync` đọc-sửa-ghi tuần tự.
  - **App:** `ViewModels/Export/` (`ExportViewModel` 3 trạng thái Tùy chọn/Đang xuất/Xong + factory, dòng file, phát hiện còn sót), `IShellService`, `IFilePickerService.PickSaveFileAsync`; Review `ContinueCommand` → `ExportRequested`, `BuildExportRequest` giữ cảnh báo quy tắc; CleanFiles `ActiveExport`/`IsExporting`, "Gần đây" (Thêm lại, Xóa lịch sử).
  - **View:** `ExportView` (tùy chọn, đang xuất, kết quả, overlay còn sót), khung Gần đây.
- Quyết định: tùy chọn lưu ngay làm mặc định; ComboBox 3 chế độ nơi lưu; chỉ xuất file đã ở màn Duyệt + báo trước; còn sót → hộp danh sách vị trí; Gần đây 10 file + Xóa lịch sử; Lưu báo cáo qua hộp Save; tiến độ + Hủy, xong không quay lại duyệt; nhiều thư mục → menu.
- Kiểm tra: build 0 warning, format sạch; test liên quan pass (Core 66, App Export 67, Review 160, CleanFiles 144, Services 202); smoke test agent-desktop headless luồng Gần đây → quét → Duyệt → Xuất → xong → Gần đây; hash file gốc không đổi.
- Tài liệu đã cập nhật: requirements F06/F09/F20, architecture §3 §4 §6 §7, ui-design §6, plan 17.
- Còn dở / nợ:
  - Chưa thử trên app thật: overlay còn sót, trạng thái đang xuất, menu nhiều thư mục, hộp chọn thư mục/lưu báo cáo.
  - Accessibility value của ComboBox màn Duyệt (in tên record) - sửa như `OutputFolderChoice.ToString()`.
  - Màn Cài đặt #19 sửa cùng các tùy chọn xuất (`SettingsStore.UpdateAsync`).

### 2026-12-14 - #18 Màn Quy tắc
- Đã làm (4 đợt):
  - **Core:** `RulePreview` (xem trước một quy tắc trên văn bản, vị trí gốc), `RuleLabel.FromName`, `RuleIds.NewCustomId`, `Allowlist.ContainsValue`, `ProfileErrorCode.WriteFailed`.
  - **App dịch vụ:** `IActiveProfileService` (bộ đang dùng chung cả app; Làm sạch/Dán văn bản/Duyệt đi qua đây), `IDialogService.ShowAsync` nội dung tùy ý + `PromptDialogViewModel`, picker .json, chuỗi `ProfileErrorCode`/`CustomRuleError`.
  - **VM:** `ViewModels/Rules/` (`RulesViewModel`, hàng loại có sẵn/quy tắc riêng/ngoại lệ, `RuleEditorViewModel`); CleanFiles `IsProfileStale` + `RescanCommand`; PasteText ComboBox bộ quy tắc.
  - **View:** `RulesView`, `RuleEditorView` (modal), InfoBar "Quét lại", ComboBox ở Dán văn bản.
- Quyết định: lưu ngay; bộ đang dùng chung; sửa bộ → báo "Quét lại"; ô Thử cho 3 kiểu văn bản; menu bộ đủ 6 lệnh; bộ mới như Mặc định; Sửa/Nhân bản/Xóa + Hoàn tác, không đổi thứ tự; nhãn tự sinh sửa được; ngoại lệ Giá trị + Ghi chú; Dán văn bản theo bộ đang dùng; 2 checkbox từ khóa; tên bắt buộc không trùng.
- Kiểm tra: build 0 warning, format sạch; test liên quan pass (Core 79; App Services 233, Review 163, CleanFiles 157, PasteText/Dialog 77, Rules 128; ProfileStore 69); smoke test agent-desktop headless (plan 18 mục 6), `%APPDATA%\Veil` sao lưu và khôi phục giống hệt.
- Tài liệu đã cập nhật: requirements F07/F08, architecture §3 §6, ui-design §6, plan 18.
- Còn dở / nợ:
  - Chưa thử trên app thật: Enter ô ngoại lệ, menu "…", bấm đúp sửa, InfoBar "Quét lại", hộp chọn/lưu .json.
  - App chưa có cách đổi thư mục dữ liệu cho smoke test (phải sao lưu `%APPDATA%\Veil`) - cân nhắc biến môi trường ở #19/#20.
  - Thẻ kiểu trong form là Button + class `.on`, không báo trạng thái chọn cho UI Automation.

### 2026-12-14 - #19 Màn Cài đặt
- Đã làm (3 đợt + 1 sửa nhỏ):
  - **Dịch vụ:** `ISettingsService` (cài đặt dùng chung, lưu lỗi giữ giá trị cũ, sự kiện `Changed`); Làm sạch / Xuất / Duyệt / `ActiveProfileService` chuyển sang dịch vụ này. `AppPaths` + `VEIL_DATA_DIR` (ADR-014). Theme đọc trước khi mở cửa sổ và đổi ngay khi settings đổi. Version 0.1.0.
  - **VM:** `ViewModels/Settings/SettingsViewModel` (theme, stepper 1-16 + Dùng tự động, thư mục xuất, hậu tố + lỗi + ví dụ, 3 công tắc, phiên bản, mở thư mục nhật ký, Khôi phục mặc định); `LicensesDialogViewModel` (10 mục, toàn văn MIT/Apache-2.0/OFL trong `Assets/Licenses`).
  - **View:** `SettingsView` theo mockup, `LicensesDialogView` (modal 2 khung).
  - **Nợ:** #8 clipboard thử lại tối đa 5 lần khi `COMException` (log 2026-12-11 có 5 lần lỗi COM khi ghi clipboard, nhiều khả năng do chương trình khác giữ clipboard); #16/#17 ComboBox màn Duyệt có `ToString()` cho trình đọc màn hình.
- Quyết định: stepper + "Dùng tự động", áp từ lượt sau; "Ẩn giá trị" là trạng thái đầu, con mắt chỉ đổi tạm; hộp Giấy phép; kèm `VEIL_DATA_DIR`, Khôi phục mặc định (giữ bộ gần nhất + Gần đây), nợ #8, accessibility ComboBox.
- Kiểm tra: build 0 warning, format sạch; test liên quan pass (Services 268, Export 67, Review 173, CleanFiles 158, PasteText 43, Settings 48, Licenses 13, ServiceRegistration 8); smoke test agent-desktop headless với `VEIL_DATA_DIR` trỏ thư mục tạm: stepper, hậu tố (cả hậu tố lỗi), công tắc, Dùng tự động, hộp Giấy phép, Khôi phục mặc định đều ghi đúng `settings.json`; khởi động với theme Sáng không nháy; `%APPDATA%\Veil\settings.json` không đổi.
- Tài liệu đã cập nhật: ADR-014, architecture §3 §6 §7, requirements F05/F09/F20, ui-design §6, plan 19.
- Còn dở / nợ:
  - Chưa thử trên app thật: đổi theme khi đang chạy (ComboBox không điều khiển được ở headless), hộp chọn thư mục, Hủy Khôi phục, Mở thư mục nhật ký.
  - Dòng bản quyền trong hộp Giấy phép viết theo trí nhớ; thông tin gói Avalonia ghi "The AvaloniaUI Project", OpenXml đã chuyển sang .NET Foundation → soát ở #20.
  - Toàn văn Apache xuống dòng làm lệch các dòng căn giữa ở đầu; cây accessibility không đọc được ô toàn văn dài.
  - Bản sửa clipboard chỉ kiểm bằng unit test.

### 2026-12-14 - #20 Hiệu năng + đóng gói portable
- Đã làm:
  - **Đo hiệu năng** (`9ed96b5`): `tests/Veil.Core.Tests/Performance/` (6 test: quét + xuất/kiểm chứng xlsx 1M ô, docx 150k đoạn, xls 65.536 dòng; bộ sinh file giả, bộ ghi BIFF8 tối thiểu) và `tests/Veil.App.Tests/Performance/` (màn Duyệt 100k phát hiện); `[PerfFact]` chỉ chạy khi `VEIL_PERF=1`.
  - **Tối ưu: không làm** - mọi kịch bản đạt NFR xa (số đo ở requirements §6).
  - **Đóng gói** (`1b96405`, `369bfba`, `25adfdb`, `81add4c`): profile `win-x64.pubxml` (R2R + nén, bỏ .pdb), `publish.ps1`, thuộc tính exe, `veil.ico` (dải hổ phách) cho exe + cửa sổ; hộp Giấy phép giữ xuống dòng gốc, rộng 1040 px; sửa dòng bản quyền OpenXml (.NET Foundation), ExcelDataReader theo file LICENSE gốc.
  - Kèm (người dùng yêu cầu): ToggleSwitch theme Sáng dùng màu hổ phách, mở app ở cửa sổ phóng to (`17cc711`); README, LICENSE MIT, repo GitHub `veil` + push.
- Quyết định: test hiệu năng bật bằng biến; đo Core + màn Duyệt; R2R + nén (ADR-015); thuộc tính exe "Lê Dũng Tiến".
- Kiểm tra: build 0 warning, format sạch; perf Core 6/6, App 1/1 (Release), không biến thì skip; Licenses 13 test. Smoke test bản portable (agent-desktop headless, `VEIL_DATA_DIR` tạm): exe 73,9 MB, khởi động ấm ~0,9 giây; cửa sổ phóng to; icon exe/cửa sổ/taskbar đúng; font + icon nhúng hiển thị; hộp Giấy phép đọc được asset; xlsx + xls + docx giả → quét 19 phát hiện → Duyệt → Xuất → "0 phát hiện còn sót"; hash file gốc không đổi; log không chứa giá trị giả; `%APPDATA%\Veil` không đổi.
- Tài liệu đã cập nhật: ADR-015, architecture §1 §3, conventions §6, CLAUDE.md (lệnh), requirements §6 (số đo), ui-design §6, README, plan 20.
- Còn dở / nợ:
  - Chưa đo khởi động lạnh sạch (lần đầu ~9,5 giây tính cả độ trễ công cụ đo); chưa thử trên Windows 10 / máy khóa admin.
  - File .xls do test sinh chỉ có ô chữ (không công thức/định dạng) - file .xls thật có thể chậm hơn.
  - Chưa ký số exe.

### 2026-12-14 - #21 Quy trình phát hành tự động
- Đã làm: ADR-016; `.github/workflows/release.yml` (tag `v*` → kiểm tag khớp `<Version>` + mục CHANGELOG → build Release, format, **toàn bộ test**, `publish.ps1` → Release nháp kèm `Veil-<version>-win-x64.exe` + `.sha256`, nội dung từ CHANGELOG + SHA-256 + ghi chú SmartScreen); `CHANGELOG.md` (mục 0.1.0 = MVP); quy trình "Ra bản mới" trong CLAUDE.md; conventions §6 (ngoại lệ CI) + §7; README mục Tải về.
- Quyết định: tự động, chưa ký số, có CHANGELOG; CI chạy toàn bộ test chỉ khi phát hành; Release nháp; Claude chuẩn bị phiên bản + CHANGELOG, người dùng duyệt.
- Kiểm tra: chạy thử cục bộ các bước PowerShell của workflow (kiểm tag đúng/sai, trích mục CHANGELOG 0.1.0, đổi tên + SHA-256 exe). Workflow chưa chạy thật trên GitHub (chưa push tag); máy này không có `gh`/`actionlint`.
- Chạy thật (2026-12-14): lần 1 lỗi ở bước Test - `ExportViewModelOptionsTests.CommentNote_FollowsTheCommentCheckboxAsync` xóa thư mục tạm khi lần lưu settings còn ghi `~veil-*.tmp` (race chỉ lộ trên runner chậm hơn). Sửa harness Export + Settings chờ lần lưu dở sau `ViewModel.Dispose()` (`4d95b84`), xóa và tạo lại tag `v0.1.0` → lần 2 thành công, Release nháp đủ exe + `.sha256`; người dùng tải thử và bấm Publish. **v0.1.0 đã phát hành.**
- Còn dở / nợ:
  - Các harness test khác có thể có race tương tự (ghi file nền rồi xóa thư mục tạm) - sửa theo cùng cách nếu CI lộ ra.
  - Repo đang private: Release chỉ người có quyền truy cập repo thấy; muốn chia sẻ ra ngoài phải chuyển repo sang Public.
  - Máy dev không có `gh` nên Claude không theo dõi được lượt chạy Actions (người dùng xem tab Actions, hoặc cài GitHub CLI).

## Đề xuất cải tiến (chờ người dùng quyết định)

### 2026-12-14 - Từ smoke test #20
- **"Gần đây" thêm lại nhiều file:** khung Gần đây chỉ ở trạng thái trống; bấm "Thêm lại" một file là màn chuyển sang danh sách, không thêm tiếp được file gần đây khác. Đề xuất: nút "Thêm lại tất cả" hoặc giữ một menu "Gần đây" khi đã có danh sách.
- **Tăng tốc xuất xlsx** - **Đã làm ở #23** (2026-12-21, plan 23, ADR-018).

### 2026-12-14 - ToggleSwitch màu xanh ở theme Sáng (phát hiện ở #19) - **Đã sửa**
- Người dùng đồng ý 2026-12-14; commit `17cc711`: accent đặt cả trên `FluentTheme.Palettes` Light/Dark (cùng giá trị token). Cùng commit: mở app ở trạng thái cửa sổ phóng to (người dùng yêu cầu).
- Ở theme Sáng, ToggleSwitch trên màn Cài đặt và Quy tắc tô xanh (accent mặc định của Fluent) thay vì hổ phách; theme Tối đúng màu. Có thể do `ToggleSwitchFillOn` của Light chưa trỏ vào token accent. Đề xuất: sửa trong `Tokens.axaml`/`Components.axaml` (nhỏ, không đổi design token).-

### 2026-12-14 - #15 Màn Làm sạch file
- Đã làm (4 đợt): Core `InputFileCollector` + `CollectedInputFiles`, tham số `skip` của `BatchRunner.ScanAsync`; App `IFilePickerService`, `IDialogService` (modal `DialogHost`), icon Fluent + logo Word/Excel (svgl.app → `DrawingImage`), style Stepper/dropzone/progress/status/bảng, 80+ chuỗi; `CleanFilesViewModel` (quét ngay, lượt nối tiếp, tạm dừng/hủy/quét tiếp, bỏ file, đổi profile → hỏi quét lại, ước lượng thời gian, số theo loại), `FileItemViewModel`, `ScanEstimate`, `FileSizeFormatter`; `CleanFilesView` (trống + đang quét, kéo thả, timer 1 giây).
- Quyết định: quét ngay; thư mục con; Gần đây ở #17; hỏi rồi quét lại khi đổi profile; nút Duyệt hiện nhưng tắt; thời gian còn lại sau khi có dữ liệu; hủy → Quét tiếp; file lạ/trùng bỏ qua + báo 1 dòng; docx cột Sheet "-"; bỏ mọi file trừ đang quét; logo chuyển tay sang XAML.
- Kiểm tra: build 0 warning, format sạch, test liên quan pass (CleanFiles 115, InputFileCollector 24, BatchRunner/Apply/Report 87, ProfileSummaryFormatter 11, DialogHost 12); smoke test agent-desktop headless (plan 15 mục 6); hash file không đổi; log sạch.
- Tài liệu đã cập nhật: requirements F09, architecture §3 §6, ui-design §6, plan 15.
- Còn dở / nợ: chưa thử kéo thả + hộp xác nhận đổi profile trên app thật; sắp xếp tên tự nhiên; bộ nhớ khi rất nhiều phát hiện (#16/#20); #16 nối nút Duyệt + phần mất .xls; #17 "Gần đây".

### 2026-12-14 - #16 Màn Duyệt kết quả
- Đã làm (3 đợt):
  - **Core:** `Finding.Evidence` (cờ lý do) + `Finding.Context` (`FindingContext`, ~40 ký tự mỗi bên); detector gán lý do, `Scanner` gán ngữ cảnh. `ValueGroupKey` là khóa gom. Ghi đè cách xử lý qua `ExportRequest.Overrides` → `EditBuilder`/`ApplyService`. `ReviewPreview` + `ReplacementPlanner` dùng chung với xuất.
  - **App:** `ViewModels/Review/` (`ReviewViewModel` + factory, `ReviewSession`, VM dòng/vị trí/file/ô, `LocationFormatter`, `EvidenceFormatter`). `CleanFilesViewModel` có `ActiveReview`/`IsReviewing`, nút Duyệt bật khi có file xong.
  - **View:** `ReviewView` 3 khung co giãn, behavior `ListBoxSelection`.
- Quyết định:
  - **Tin cậy:** 2 mức, chọn sẵn cả 2.
  - **Ghi đè:** đổi cách xử lý riêng từng giá trị (sửa Core).
  - **Ngữ cảnh:** lưu lúc quét.
  - **Duyệt khi đang quét:** báo + "Thêm vào".
  - **Bỏ chọn:** theo giá trị + từng vị trí.
  - **Luôn bỏ qua:** lưu ngay + Hoàn tác.
  - **Ngoại lệ cũ:** chỉ một dòng tổng.
  - **Khung File:** bỏ thanh "Đã duyệt".
- Kiểm tra:
  - Build 0 warning, format sạch.
  - Test liên quan pass: Core 1091 test (phần mới 100%), App Review 158, CleanFiles 124, ServiceRegistration 6.
  - Lô 200k phát hiện chạy ~3 giây.
  - Smoke test agent-desktop headless (plan 16 mục 6). File profile về đúng byte sau Hoàn tác. Log sạch.
- Tài liệu đã cập nhật: requirements F05/F07, architecture §3 §4 §6, ui-design §6, plan 16.
- Còn dở / nợ:
  - Chưa thử trên app thật: ComboBox ghi đè, chọn nhiều + BulkBar, ComboBox file/sheet, theme sáng.
  - Dư khoảng trắng ở dòng "Theo quy tắc … :".
  - Accessibility value ComboBox.
  - #17 dùng `BuildExportRequest`.
  - Quản lý danh sách ngoại lệ ở #18.
  - Ghi chú "comment sẽ bị gỡ" (nợ #13) chuyển sang #17 vì tùy chọn metadata nằm ở màn Xuất.

### 2026-12-17 - #22 Mở rộng loại dữ liệu tự nhận diện (F11)
- Đã làm (6 đợt sub-agent Sonnet tuần tự, commit từng đợt `fbbc99c`, `76c562a`, `c6485b2`, `aab8106`, `f59aa4b`, `0946c64`, `cc9223b`, `98cb586`, `0bb4dde`; plan `a0e51f5`):
  - **Core nền:** `FindingKind` thêm 12 loại (16 loại có sẵn), `FindingCategory` + `FindingKinds` (`CategoryOf`, `BuiltInOrder`, `IsNumeric`); `ValueKey`/`Allowlist` so theo loại; `ContextKeywords` thêm 12 tập từ khóa; `Luhn`, `TaxCodeChecksum`, `VietnamDate`; `Masking` che một phần theo loại, `DefaultLabels`, `FakeValueGenerator` theo loại, `SecretPrefixes`; `DefaultProfile` 16 quy tắc; `BuiltInRuleUpgrade.AddMissing` trong `ProfileStore` (nạp + nhập); `OverlapResolver` ưu tiên từ khóa khi trùng khít.
  - **Detector:** `PaymentCard` (Luhn, đầu số mạng thẻ), `TaxCode`, `Passport`, `HealthInsurance`, `LicensePlate`, `IpAddress` (IPv4/IPv6), `MacAddress`, `BankAccount`, `SocialInsurance`, `DriverLicense`, `DateOfBirth` (số/chữ/chỉ năm), `Secret` (khóa API có tiền tố, JWT/Bearer/PEM, mật khẩu/OTP sau nhãn, chuỗi kết nối/URL); `PaymentCardNumber` dùng chung để STK bỏ số thẻ hợp lệ.
  - **Ô ngày Excel:** `CellTextKind.Date` trong `CellContent`; `WorksheetReader` chỉ phát đoạn khi tiêu đề cột là ngày sinh/năm sinh, `WorksheetWriter` ghi ô bị sửa thành ô chữ; .xls đi qua converter nên có sẵn.
  - **App:** token `--kind-finance`/`--kind-other` + 12 icon loại + 4 icon nhóm (mockup `rules.html`, `review.html`, `clean-files.html`, `paste-text.html`, `styles.css`, `icons.js` cập nhật trước khi code); `KindChip` theo nhóm; màn Quy tắc 4 mục; ô lọc màn Duyệt thêm Tài chính, Khác; `ProfileSummaryFormatter` + thẻ bộ quy tắc theo nhóm; số đếm Làm sạch file; `IActiveProfileService.PendingUpgrade` + InfoBar nâng cấp một lần; chuỗi mới trong `Strings.resx`.
  - **Sau kiểm chứng:** số thẻ hợp lệ không bị báo là STK (`98cb586`); lọc nhanh trước regex cho Bí mật, MAC, BHYT, IP, ngày sinh (`0bb4dde`).
- Quyết định (người dùng chọn 2026-12-17; plan 22 mục 1 và "Quyết định phát sinh"): thêm cả 4 loại đề xuất (bí mật, BHYT, GPLX, IP/MAC - IP và MAC tách 2 loại); bắt buộc từ khóa cho STK/BHXH/GPLX/ngày sinh; bộ cũ tự thêm loại mới bật sẵn, báo một lần; giao diện gom 4 nhóm + 2 màu chip mới (ADR-017); cách xử lý mặc định theo nhóm; ô Excel ngày quét theo tiêu đề cột ngày sinh; MST có từ khóa hoặc dạng `-NNN`; che một phần theo loại, bí mật không tiền tố che hết; trùng khít thì loại có từ khóa thắng; số thẻ hợp lệ thắng STK; tóm tắt bộ quy tắc theo nhóm; tối ưu nhẹ và giữ ngưỡng test hiệu năng.
- Kiểm tra:
  - Mỗi đợt: build 0 warning, format sạch, test phần liên quan pass (Core Detection/Redaction/Profiles/Pipeline/Documents.Xlsx/Xls; App Rules, Review, CleanFiles, PasteText, Export, Services).
  - **Hiệu năng** (2026-12-17, máy nhiễu hơn lúc đo #20; số đầy đủ ở requirements §6): micro-benchmark 150k đoạn × 16 detector 721 → 507 ms sau tối ưu; test hiệu năng 6/6 đạt trong ngưỡng giữ nguyên (xlsx 30 × 30k quét 4,34 giây, xuất + kiểm chứng 9,41 giây, WS 453 MB; docx 150k quét 0,58 giây; xls 65.536 × 4 quét 1,35 giây); màn Duyệt 100k nạp ≈ 1 giây (đạt ngưỡng 3 / 4 lần, lần đầu 1,05 giây).
  - **Smoke test headless** (agent-desktop, `VEIL_DATA_DIR` tạm, `%APPDATA%\Veil` không đụng): bộ v0.1.0 nâng cấp lên 16 quy tắc + InfoBar một lần (không hiện lại sau khi khởi động lại); màn Quy tắc 4 mục / 16 hàng; Dán văn bản thay đủ 16 loại; quét xlsx + docx → ô lọc/duyệt → xuất "0 phát hiện còn sót"; ô ngày ở cột ngày sinh bị che, ô ngày khác không đụng; hash file gốc không đổi; log không chứa giá trị.
- Tài liệu đã cập nhật: requirements (F01, F02, F03, F04, F05, F07, F08, F11, §6, §7), architecture (§2, §3, §4, §6, §9), decisions (ADR-017), ui-design (§2, §4, §6), CHANGELOG `[Unreleased]`, plan 22 (mục 6).
- Còn dở / nợ:
  - Nút đóng InfoBar "Đã thêm N loại dữ liệu mới..." chưa bấm thử (headless không điều khiển được); chọn file/kéo thả vẫn chưa thử trên app thật.
  - Chưa có fixture `.xls` chứa ô ngày sinh thật; đường .xls chỉ được kiểm bằng test converter đọc một ô ngày.
  - Ngưỡng test hiệu năng giữ nguyên nhưng đo trên máy nhiễu: cần đo lại trên máy rảnh để chốt mốc mới (quét xlsx/docx chậm hơn #20, màn Duyệt sát ngưỡng 1 giây).
  - `Secret` vẫn là detector nặng nhất (cùng MAC); nếu cần nhanh hơn thì tối ưu tiếp ở đó.
  - Một từ khóa ngày sinh phủ nhiều ngày trong 30 ký tự: "Ngày sinh 05/03/1990, ngày vào làm 12/05/2020" có thể báo cả ngày thứ hai.
  - Dương tính giả đã biết: "tài khoản 1.234.567 đồng" bị báo là STK (số tiền không có từ khóa thì không).
  - Hạn chế Secret: dòng thân base64 của khóa PEM đứng riêng không được báo; mật khẩu không nháy chứa khoảng trắng bị cắt ở khoảng trắng đầu; "Mã OTP của bạn là 123456" không khớp.
  - F12 (họ tên, địa chỉ) vẫn để sau.
## Nhật ký phiên
| Ngày | Đã làm | Đang dở | Bước tiếp theo |
|---|---|---|---|
| 2026-12-11 | Khởi tạo tài liệu; brainstorm nháp requirements (F01-F17, Phase 2) | Giai đoạn 1 - chờ trả lời đợt câu hỏi 1 | Cập nhật requirements theo câu trả lời |
| 2026-12-11 | Cập nhật requirements theo trả lời đợt 1 (F03-F09 xác nhận, đề xuất song song theo file, thêm F18-F19) | Giai đoạn 1 - chờ đợt 2 | Hỏi/ghi Q6-Q10, rồi trình chốt Giai đoạn 1 |
| 2026-12-11 | Ghi trả lời đợt 2 (Q6-Q10): Windows trước, portable no-admin, quy mô lớn, F10/F18 MVP, F16/F19 sau | Chờ chốt Giai đoạn 1 | Chốt requirements → Giai đoạn 2 |
| 2026-12-11 | Chốt Giai đoạn 1; bắt đầu Giai đoạn 2, trình 3 phương án stack | Giai đoạn 2 - chờ chọn stack | Viết architecture.md + ADR, tìm skills |
| 2026-12-11 | Chọn .NET 10 + Avalonia 12; viết architecture.md + ADR-001..007 | Chờ duyệt kiến trúc | Duyệt → chốt → tìm skills cho stack → Giai đoạn 3 |
| 2026-12-11 | Chốt kiến trúc; thêm M.E.Hosting; cài skills desktop-mvvm, analyzing-dotnet-performance, csharp-xunit, agent-desktop(+windows) vào project + CLI agent-desktop global; soạn nháp conventions | Giai đoạn 3 - chờ người dùng chọn các điểm conventions | Chốt conventions → Giai đoạn 4 |
| 2026-12-11 | Chốt conventions (comment/commit tiếng Anh, commit thẳng main, warnings-as-errors, coverage Core ≥ 80%); global settings thêm attribution.sessionUrl=false | Giai đoạn 4 - chờ nguồn cảm hứng + duyệt danh sách màn hình | Research → định hướng → mockup |
| 2026-12-11 | Nguồn cảm hứng (Store, theo hệ thống, có icon, tránh AI slop); research 2 sub-agent Haiku; thương hiệu Veil (logo B, hổ phách, ADR-009); thêm F20 kiểm chứng sau xuất (ADR-008); design tokens `mockups/styles.css`, icon Fluent `mockups/icons.js`, shell; mockup nhóm 1 Làm sạch + Duyệt | Giai đoạn 4 - chờ góp ý nhóm 1 | Sửa nhóm 1 → làm nhóm 2 |
| 2026-12-11 | Nhóm 1 duyệt; đổi font Be Vietnam Pro (nhúng `mockups/fonts`), bỏ mọi vạch accent một cạnh; làm mockup nhóm 2 (export, paste-text, rules, settings) | Giai đoạn 4 - chờ góp ý nhóm 2 | Chốt Giai đoạn 4 → backlog Giai đoạn 5 |
| 2026-12-11 | Chốt Giai đoạn 4 (ghi chú: icon file từ svgl.app, form quy tắc dạng modal); lập backlog Giai đoạn 5 (20 phần việc) | Chờ duyệt thứ tự backlog | Phần việc #1 qua Plan mode |
| 2026-12-11 | #1 Khởi tạo solution xong (Plan mode → sub-agent Sonnet → kiểm tra → commit cc6f8c0); chuyển test sang Microsoft Testing Platform + coverlet.MTP | - | #2 Core model & interface |
| 2026-12-11 | Thêm quy tắc người dùng: không bao giờ chạy toàn bộ test, chỉ phần mới/thay đổi/liên quan (conventions §6, CLAUDE.md); chỉnh #20 cho khớp | - | #2 Core model & interface |
| 2026-12-11 | #2 Core model & interface xong (Plan mode, 4 quyết định, ADR-011, sub-agent Sonnet, đổi tên `Redaction` → `RedactionOptions`, commit) | - | #3 Detector có sẵn |
| 2026-12-11 | #3 Detector có sẵn xong (Plan mode, 4 quyết định nghiệp vụ, sub-agent Sonnet, thử rồi bỏ quy tắc dấu ngăn cách, commit) | - | #4 Cách xử lý + PseudonymMap |
| 2026-12-11 | #4 Cách xử lý + PseudonymMap xong (Plan mode, 4 quyết định nghiệp vụ, sub-agent Sonnet, commit) | - | #5 Quy tắc riêng mức văn bản |
| 2026-12-11 | #5 Quy tắc riêng mức văn bản xong (Plan mode, 4 quyết định + 2 điểm lệch người dùng chốt: nhãn khớp nguyên từ ở bất kỳ đâu, regex quá giờ giữ kết quả đã tìm; sub-agent Sonnet, commit) | - | #6 PlainText handler + pipeline |
| 2026-12-11 | #6 PlainText handler + pipeline xong (Plan mode, 3 quyết định: chồng lấn, mã giả suốt phiên, che cả mức Trung bình; sub-agent Sonnet; bổ sung `PatternDetector.RuleId`; commit) | - | #7 App shell |
| 2026-12-11 | #7 App shell xong (Plan mode, 3 quyết định: title bar tự vẽ + Mica, Serilog (ADR-012), màn đầu Làm sạch file; sub-agent Sonnet; smoke test agent-desktop; commit) | - | #8 Màn Dán văn bản |
| 2026-12-11 | #8 Màn Dán văn bản xong - mốc dùng thử sớm (Plan mode, 3 quyết định: tự làm sạch, chỉ tô khung kết quả, tạo Veil.App.Tests (ADR-013); sub-agent Sonnet; chạy app kiểm tra; commit) | - | Người dùng thử màn Dán văn bản; #9 Xlsx handler |
| 2026-12-11 | #9 Xlsx handler xong (Plan mode, 4 quyết định + 5 quyết định phát sinh: hyperlink, dữ liệu nhúng, liên kết ngoài, tên cột Bảng trùng, nhóm pivot; 2 sub-agent Sonnet đọc/ghi; commit) | - | #10 Quy tắc theo cột & điều kiện dòng |
| 2026-12-11 | #10 Quy tắc theo cột & điều kiện dòng xong (Plan mode, 4 quyết định: giữ dòng xử lý mọi ô, khớp tiêu đề chứa nguyên từ, so giá trị bằng, áp ô + công thức; sub-agent Sonnet; commit) | - | #11 Docx handler |
| 2026-12-11 | #11 Docx handler xong (Plan mode, 7 quyết định: chấp nhận mọi tracked changes, vị trí theo đoạn/bảng, nhúng giống xlsx, quy tắc cột/dòng cho bảng Word, quét thêm field code/alt text/SmartArt/biểu đồ/custom XML/glossary, run đầu, ngữ cảnh đoạn trên ≤ 50 ký tự; 2 sub-agent Sonnet đọc/ghi; commit) | - | #12 Xls handler |
| 2026-12-11 | #12 Xls handler xong (Plan mode, 4 quyết định: giữ mọi thứ ExcelDataReader đọc được, báo phần mất cụ thể, giữ + quét header/footer, công thức thành giá trị; 2 sub-agent Sonnet; phát hiện lỗi mã định dạng header/footer từ #9; commit) | - | Quyết định đề xuất header/footer; #13 Xóa metadata |
| 2026-12-11 | #12a Sửa header/footer Excel (Plan mode, 2 quyết định: quét theo vùng, giữ mã chữ mới vào phần đầu; sub-agent Sonnet; commit) | - | #13 Xóa metadata |
| 2026-12-11 | #13 Xóa metadata xong (Plan mode, 6 quyết định: Tác giả N, bỏ ẩn, nhật ký Excel luôn xóa, 4 nhóm dấu vết luôn xóa, bỏ checkbox lịch sử, ảnh xem trước + nhật ký xóa cả khi tắt tổng; sub-agent Sonnet 2 đợt; kiểm tra Word/Excel thật; commit) | - | #14 Pipeline lô |
| 2026-12-11 | #14 Pipeline lô xong (Plan mode, 8 quyết định: Veil_cleaned, thêm số, F20 tách bỏ qua, báo cáo xlsx + sheet Vị trí, hủy giữ file xong, gốc đổi → quét lại, Mặc định sửa được; 4 đợt sub-agent Sonnet, commit từng đợt) | - | #15 Màn Làm sạch file |
| 2026-12-14 | #15 Màn Làm sạch file xong (Plan mode, 11 quyết định; 4 đợt sub-agent Sonnet, commit từng đợt; smoke test agent-desktop headless; sửa lỗi chọn profile lúc khởi động) | Người dùng thử kéo thả + đổi profile | #16 Màn Duyệt kết quả |
| 2026-12-14 | #16 Màn Duyệt kết quả xong (Plan mode, 8 quyết định; 3 đợt sub-agent Sonnet, commit từng đợt; smoke test agent-desktop headless) | Người dùng thử tay ComboBox ghi đè, chọn nhiều, theme sáng | #17 Màn Xuất & báo cáo |
| 2026-12-14 | #17 Màn Xuất & báo cáo xong (Plan mode, 8 quyết định; 3 đợt sub-agent Sonnet, commit từng đợt; smoke test agent-desktop headless) | Người dùng thử tay màn Xuất (còn sót, Lưu báo cáo, nhiều thư mục) | #18 Màn Quy tắc |
| 2026-12-14 | #18 Màn Quy tắc xong (Plan mode, 12 quyết định; 4 đợt sub-agent Sonnet, commit từng đợt; smoke test agent-desktop headless) | Người dùng thử tay màn Quy tắc (menu "…", Enter, bấm đúp, .json) | #19 Màn Cài đặt |
| 2026-12-14 | #19 Màn Cài đặt xong (Plan mode, 4 quyết định + ADR-014 `VEIL_DATA_DIR`; 3 đợt sub-agent Sonnet, commit từng đợt; smoke test headless trên thư mục dữ liệu tạm; kèm nợ #8, #16/#17) | Người dùng thử tay theme khi đang chạy, hộp chọn thư mục; quyết định ToggleSwitch theme Sáng | #20 Hiệu năng + đóng gói |
| 2026-12-14 | Sửa ToggleSwitch theme Sáng + mở app phóng to; #20 xong (Plan mode, 4 quyết định + ADR-015; đo hiệu năng đạt NFR, bỏ đợt tối ưu; đóng gói R2R + nén; smoke test bản portable); repo GitHub `veil`, README, LICENSE MIT, push | Backlog MVP xong; người dùng thử tay + bản portable | Quyết định phát hành / phần việc sau MVP |
| 2026-12-14 | #21 Quy trình phát hành tự động (Plan mode, 3 quyết định + ADR-016; workflow GitHub Actions + CHANGELOG; thử cục bộ các bước) | Workflow chưa chạy thật | Push + tag `v0.1.0` khi người dùng đồng ý |
| 2026-12-14 | Ra bản v0.1.0: push + tag; workflow lần 1 lỗi test (race xóa thư mục tạm khi đang lưu settings) → sửa harness Export/Settings, tạo lại tag → lần 2 thành công; người dùng publish Release | **v0.1.0 đã phát hành** | Người dùng thử tay bản phát hành; chọn hướng sau MVP (đề xuất cải tiến, chức năng "Sau", Phase 2, ký số) |
| 2026-12-17 | #22 Mở rộng loại dữ liệu xong (Plan mode, 16 quyết định + ADR-017; 6 đợt sub-agent Sonnet, commit từng đợt; sửa số thẻ vs STK và tối ưu nhẹ sau kiểm chứng; smoke test headless; ghi tài liệu) | Chưa phát hành; người dùng thử các loại mới trên file thật + nút đóng InfoBar | Quyết định ra bản v0.2.0 (ADR-016); thử tay; F12 để sau |
| 2026-12-17 | Ra bản v0.2.0 (ADR-016): CHANGELOG `[0.2.0]` (bỏ mục Sửa theo người dùng), `<Version>` 0.2.0, README; sửa 2 test Cài đặt so cứng "0.1.0" (đọc phiên bản từ assembly); push commit + tag `v0.2.0` | Chờ workflow tạo Release nháp | Người dùng tải thử exe rồi Publish; thử các loại mới trên file thật |
| 2026-12-18 | Viết lại README theo kiểu dự án mã nguồn mở + bản tiếng Anh `README.en.md`; logo, ảnh chụp và GIF từ app thật (dữ liệu giả) ở `docs/assets/` | - | Các bước còn lại của v0.2.0 như dòng trên |
| 2026-12-21 | #23 Tăng tốc xuất xlsx (plan 23): đo theo pha (ghi 4,1 / metadata 2,7 / kiểm chứng 2,35 giây); kiểm chứng song song theo sheet với XlsxSheetReader; quy tắc metadata worksheet làm ngay lúc ghi (ADR-018); NFR xuất < 20 giây; bỏ đề xuất Gần đây khỏi phiên này | Số đo đo lúc máy chậm gấp ~3 lần | Đo lại test hiệu năng xlsx khi máy bình thường; quyết định đề xuất Gần đây; thử tay xuất Excel trên file thật |
| 2026-12-21 | #24 Khôi phục dữ liệu đã che (plan 24, F16 + F19, ADR-019): mockup restore.html; Core `Restoration/` (file khóa `.veilkey` AES-GCM + PBKDF2, `TokenMatcher` khớp đúng/mềm/mã lạ, `TextRestorer`, `RestoreService` với `RestoreWriteMode` giữ Track changes/OLE/cache/kết quả công thức, ô số/ngày về kiểu gốc); App: màn Khôi phục, công tắc + mật khẩu DPAPI ở màn Xuất, Cài đặt quên mật khẩu, Dán văn bản có công tắc + vùng khôi phục; 15 quyết định người dùng | Chưa thử tay, chưa phát hành | Người dùng thử tay luồng khôi phục; quyết định ra bản v0.3.0 |
| 2026-12-22 | Đóng gói bản mới (vẫn 0.2.0) và cài đè cho shortcut Desktop; người dùng thử tay khôi phục xlsx (AI tách 1 sheet thành 3) đạt | Khôi phục chạy đúng trên app thật | Quyết định ra bản v0.3.0; thử thêm Word, Dán văn bản, Nhập/Xuất khóa |
| 2026-12-22 | Ra bản v0.3.0 (ADR-016): người dùng duyệt số bản + mục CHANGELOG (thêm "Hạn chế đã biết"); `<Version>` 0.3.0; build 0 warning, format sạch; commit `chore(release): v0.3.0`, tag `v0.3.0`, push | Workflow release chạy trên GitHub, chờ Release nháp | Người dùng kiểm tra workflow, tải thử exe từ Release nháp rồi bấm Publish; chọn phần việc tiếp |
