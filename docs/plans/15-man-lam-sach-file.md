# Plan 15: Màn Làm sạch file (trạng thái trống + đang quét)

> Trạng thái: Đã xong (2026-12-14) · Backlog: #15 · Chức năng: F01, F09 · Mockup: `mockups/clean-files.html`
> Chế độ chạy: Tuần tự (4 đợt, sub-agent Sonnet, commit từng đợt)

## Context
Core đã có `BatchRunner.ScanAsync` (+ `PauseGate`, `ScanProgress`), `ProfileStore`, `SettingsStore`, tất cả đã đăng ký DI qua `AddVeilCore` (#14). Màn Làm sạch file hiện mới là trang giữ chỗ (`CleanFilesViewModel` rỗng). Phần này làm màn chính chạy thật: kéo thả hoặc chọn file/thư mục, chọn bộ quy tắc, quét song song có tiến độ, tạm dừng và hủy, số phát hiện cập nhật dần. Kết quả quét được giữ trong ViewModel để #16 (Duyệt) dùng.

## 1. Quyết định (người dùng trả lời 2026-12-14)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Lúc bắt đầu quét | **Quét ngay** khi thả hoặc chọn file. File thêm trong lúc quét được xếp hàng, quét ở lượt kế tiếp với cùng bộ quy tắc |
| 2 | Thư mục | **Gồm thư mục con**. Bỏ qua `~$*` (file tạm Office), file/thư mục ẩn hoặc hệ thống, thư mục `Veil_cleaned` |
| 3 | "Gần đây" | **Làm ở #17** (ghi khi xuất xong). #15 chưa hiện khung này |
| 4 | Đổi bộ quy tắc khi đã có kết quả | **Hỏi rồi quét lại**: hộp xác nhận "Quét lại N file với bộ quy tắc mới?". Đồng ý thì hủy lượt đang chạy (nếu có) và quét lại cả danh sách. Không đồng ý thì giữ bộ cũ |
| 5 | Nút Duyệt | **Hiện nhưng tắt**, tooltip "Màn Duyệt sẽ có trong bản sau". #16 nối vào |
| 6 | Thời gian còn lại | **Hiện sau khi có dữ liệu**: khi đã có ≥ 1 file xong và đã chạy ≥ 5 giây; làm tròn ("khoảng 25 giây", "khoảng 2 phút") |
| 7 | Sau khi Hủy | **Giữ + "Quét tiếp"**: file xong giữ kết quả, file chưa xong hiện "Đã hủy", nút "Quét tiếp" quét lại riêng các file đó |
| 8 | File lạ/trùng | **Bỏ qua + báo 1 dòng** (infobar): "Đã bỏ qua 2 file không hỗ trợ (.pdf, .doc) và 1 file đã có trong danh sách". Khi thêm thư mục thì không đếm file lạ |
| 9 | Cột trang của docx | **"-"**. Cột đổi tên thành "Sheet" |
| 10 | Nút X bỏ file | **Mọi file trừ file đang quét**. File đang chờ bị bỏ thì không quét nữa. Bỏ hết thì về trạng thái trống. Có nút "Xóa danh sách" khi không quét |
| 11 | Icon Word/Excel | **SVG từ svgl.app chuyển tay sang XAML** (`DrawingImage` trong `Icons.axaml`). Không thêm thư viện. `.xls` dùng logo Excel |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Chỉ nhận .docx/.xlsx/.xls** (F01). `.txt` không nhận dù Core có `PlainTextHandler`.
- **Panel "Đã phát hiện":** số theo loại (SĐT, Email, CCCD/CMND gộp CitizenId+LegacyId, Quy tắc riêng) cập nhật **khi từng file xong**, vì `ScanProgress` chỉ có tổng `FindingsSoFar`. Dòng "Tổng" và cột "Phát hiện" của file đang quét cập nhật theo từng sheet. Ghi điểm lệch nhỏ.
- **Lỗi từng file** (chữ đỏ + icon, không chặn lô): Có mật khẩu - bỏ qua · Đang mở trong chương trình khác · File bị hỏng hoặc không đúng định dạng · Không tìm thấy file · Đã hủy.
- **Ghi chú trên dòng file:** `.xls` → "sẽ xuất ra .xlsx" (theo mockup). Nếu có `SheetsWithoutHeader` → chữ caution nhỏ "N sheet không tìm thấy dòng tiêu đề". Phần bị mất của `.xls` để #16 hiện.
- **Cảnh báo quy tắc** (`InvalidRules`, `TimedOutRuleIds`) → InfoBar caution có tên quy tắc, giống màn Dán văn bản.
- **Bộ quy tắc:** dropdown lấy từ `ProfileStore.ListAsync` (gọi `EnsureDefaultAsync` trước). Mặc định chọn `AppSettings.LastProfileName`, nếu không có thì chọn "Mặc định". Khi đổi thì lưu lại `LastProfileName`. Thẻ bên phải (trạng thái trống) liệt kê từng loại có sẵn kèm cách xử lý, cùng dòng "N quy tắc riêng · Xem" (link sang màn Quy tắc). Trạng thái đang quét chỉ còn tên + "Đổi" (mở dropdown).
- **Song song:** `AppSettings.EffectiveParallelFiles(Environment.ProcessorCount)`, sheet mặc định `BatchOptions.DefaultMaxParallelSheets`.
- **Stepper:** trống → bước 1 đang làm; đang quét → bước 1 xong, bước 2 đang làm; quét xong hết → bước 2 xong, bước 3 đang làm.
- **Rời trang khi đang quét:** quét tiếp chạy nền (trang được giữ trong `MainWindowViewModel`).
- Log chỉ ghi tên file, số lượng, mã lỗi.

## 2. Thiết kế
### Đợt 1 - Core (test: `Veil.Core.Tests`)
- `Pipeline/InputFileCollector.cs` (mới, static, chạy trên luồng nền): `Collect(IEnumerable<string> paths, IReadOnlySet<string> existing) → InputFileCollection(Accepted, UnsupportedExtensions, DuplicateCount)`.
  - Mở rộng thư mục theo đệ quy bằng `EnumerationOptions { RecurseSubdirectories, IgnoreInaccessible, AttributesToSkip = Hidden|System }`. Không vào thư mục tên `AppSettings.OutputSubfolderName`. Bỏ `~$*`.
  - Dùng `DocumentSource.TryGetType` cho đuôi file, nhưng loại `PlainText`.
  - Bỏ trùng theo đường dẫn đầy đủ, không phân biệt hoa thường. Thứ tự giữ ổn định: thứ tự đưa vào, file trong thư mục sắp theo tên.
- `BatchRunner.ScanAsync`: thêm tham số tùy chọn `Func<int, bool>? skip = null`. Hàm này được hỏi khi một file đến lượt; nếu `true` thì file đó trả `Cancelled` mà không đọc. Dùng cho nút X trên file đang chờ. Hành vi cũ không đổi.

### Đợt 2 - Dịch vụ App + tài nguyên
- `Services/IFilePickerService` + `FilePickerService`: `PickFilesAsync()` (lọc docx/xlsx/xls, chọn nhiều) và `PickFolderAsync()`, qua `TopLevel.StorageProvider`. Chỉ trả đường dẫn cục bộ.
- `Services/IDialogService` + `DialogService`: `ConfirmAsync(title, message, primaryText, closeText) → bool`. Hiện modal kiểu ContentDialog bằng lớp phủ trong `MainWindow` (bo 8px, nền mờ phía sau, Esc = đóng). #18 sẽ dùng lại.
- Đăng ký DI trong `Program.cs`.
- `Icons.axaml`: thêm `FileIcon.word` / `FileIcon.excel` (`DrawingImage`) chuyển từ SVG tải ở svgl.app. Ghi nguồn và lưu ý nhãn hiệu (ui-design §7) trong comment. Thêm icon Fluent còn thiếu (`arrow_upload`, `document_multiple`, `folder_open`, `pause`, `play`, `dismiss`, `clock`, `checkmark_circle`, `error_circle`, `shield_checkmark`, `chevron_down`, `arrow_right`, `add`, `info`…), path chép từ `mockups/icons.js`.
- `Strings.resx`: các chuỗi của màn (tiếng Việt).
- Component dùng lại trong `Components.axaml`: Stepper, dropzone, progress (thanh tổng + mini), status text (ok/err/chờ).

### Đợt 3 - ViewModel (test: `Veil.App.Tests`, namespace ViewModels.CleanFiles)
- `ViewModels/CleanFilesViewModel.cs`. Phụ thuộc: `BatchRunner`, `ProfileStore`, `SettingsStore`, `IFilePickerService`, `IDialogService`, `INavigationService`, `TimeProvider`, logger.
  - Trạng thái: `IsEmpty`, `IsScanning`, `IsPaused`, `IsFinished`, `Files` (ObservableCollection<`FileItemViewModel`>), tiêu đề lô ("6 file · 412 MB"), "Đang quét song song N file", "Đã quét 3/6 file · 41/78 sheet", phần trăm tổng, thời gian còn lại, số theo loại + tổng, `Notice` (file bỏ qua), `RuleWarning`, `Profiles` / `SelectedProfile`, stepper.
  - Lệnh: `PickFiles`, `PickFolder`, `AddPathsAsync(paths)` (dùng cho kéo thả), `PauseResume`, `Cancel`, `ContinueScan` (file Đã hủy), `Remove(item)`, `ClearList`, `OpenRules`. Lệnh `Review` có sẵn nhưng luôn tắt.
  - Hàng đợi lượt: một vòng lặp chạy các lượt `ScanAsync` nối tiếp nhau. File thêm trong lúc quét vào lượt sau. `Progress<ScanProgress>` tạo trên luồng UI. `skip` đọc cờ `IsRemoved` (cờ đặt trên luồng UI, đọc bằng `Volatile`).
  - Đổi profile khi có kết quả → `ConfirmAsync` → hủy lượt đang chạy, đặt mọi file về Đang chờ, quét lại. Không đồng ý → đặt lại lựa chọn cũ.
  - Giữ `ScanJob`/`FileScanResult` theo từng file (`ScannedResults`) cùng profile đã dùng, để #16 dùng.
  - `Dispose` hủy CTS.
- `ViewModels/FileItemViewModel.cs`: tên, thư mục + kích thước (+ "sẽ xuất ra .xlsx"), loại icon, chữ cột Sheet ("12/30 sheet", "28 sheet", "-"), trạng thái, tiến độ mini, tên sheet đang quét, số phát hiện, ghi chú thiếu tiêu đề, `CanRemove`, `Result`.
- `ViewModels/ScanEstimate.cs` (thuần, test được): tỉ lệ xong = (file xong + Σ sheetsDone/sheetsTotal của file đang quét)/tổng file. Thời gian chỉ tính lúc không tạm dừng. Còn lại = đã chạy × (1−f)/f. Có ngưỡng hiện (≥ 1 file xong, ≥ 5 giây) và làm tròn (< 60 giây → bội 5 giây, còn lại → phút).
- `ProfileSummaryFormatter`: thêm hàm trả danh sách (loại, cách xử lý) và số quy tắc riêng cho thẻ bên phải.

### Đợt 4 - View
- `Views/CleanFilesView.axaml`: header + stepper; 2 cột như mockup (nội dung │ aside 320px).
  - Trống: dropzone (Chọn file / Chọn thư mục), thẻ Bộ quy tắc, thẻ quyền riêng tư.
  - Đang quét: card lô (thêm file, tạm dừng/tiếp tục, hủy, quét tiếp, xóa danh sách), thanh tiến độ, bảng file, infobar "duyệt file đã xong" (nút tắt), aside Đã phát hiện + profile + nút "Duyệt kết quả (khi quét xong)" (tắt).
- Kéo thả trong code-behind (`DragDrop`, API Avalonia 12, tra Context7/skill `desktop-mvvm`). Cả trang nhận thả, dropzone đổi nền khi kéo vào. Gọi `AddPathsAsync`.
- Danh sách file dùng `ItemsControl` ảo hóa (`VirtualizingStackPanel`) vì có thể có hàng trăm file.

## 3. File chính
- Mới: `src/Veil.Core/Pipeline/InputFileCollector.cs`, `src/Veil.App/Services/{IFilePickerService,FilePickerService,IDialogService,DialogService}.cs`, `src/Veil.App/ViewModels/{FileItemViewModel,ScanEstimate}.cs`, test tương ứng.
- Sửa: `BatchRunner.cs`, `CleanFilesViewModel.cs`, `CleanFilesView.axaml(.cs)`, `MainWindow.axaml` (lớp phủ dialog), `Program.cs`, `Icons.axaml`, `Components.axaml`, `Strings.resx`, `ProfileSummaryFormatter.cs`.
- Dùng lại: `KindChip`, `ProfileSummaryFormatter.KindName`, `DefaultProfile`, `AppSettings.EffectiveParallelFiles`, `PauseGate`, `INavigationService`, style `card/btn/kind/infobar`.

## 4. Kiểm tra
- Mỗi đợt: `dotnet build Veil.slnx` 0 warning, `dotnet format Veil.slnx --verify-no-changes`. **Chỉ test phần liên quan:**
  - Đợt 1: `--filter-class` `InputFileCollectorTests`, `BatchRunnerTests`.
  - Đợt 3: `--filter-namespace` của test CleanFiles, `ProfileSummaryFormatterTests`, `ServiceRegistrationTests`.
  - Độ phủ lớp mới ≥ 80%.
- Đợt 4: chạy app (`dotnet run --project src/Veil.App`) + `agent-desktop snapshot --app Veil -i` (headless):
  - trạng thái trống;
  - chọn thư mục `tests/TestFiles` → đang quét → xong;
  - tạm dừng/tiếp tục;
  - hủy → Quét tiếp;
  - bỏ file;
  - đổi profile → hộp xác nhận;
  - file có mật khẩu hiện lỗi.
- Hash file gốc không đổi sau khi quét. Log không chứa giá trị phát hiện.

## 5. Tài liệu cập nhật khi xong
- progress (#15 xong, nhật ký, nợ cho #16: nối nút Duyệt, phần mất của .xls; #17: Gần đây);
- requirements F01/F09 (quét ngay, thư mục con, bỏ trùng/lạ, hủy → quét tiếp);
- ui-design §6 (lệch: chưa có Gần đây, cột "Sheet", docx "-", số theo loại cập nhật theo file, nút Duyệt tắt);
- architecture (dịch vụ App mới, `InputFileCollector`, tham số `skip`);
- plan 15 mục điểm lệch.

## 6. Điểm lệch khi làm & kết quả
- Tên kiểu `CollectedInputFiles` (không `InputFileCollection`: analyzer CA1711); thêm `UnsupportedCount` (đếm file, không chỉ đuôi). `skip` đứng trước `ct` (CA1068).
- `InputFileCollector`: không đi theo symlink/junction; thư mục người dùng chọn trực tiếp vẫn quét kể cả tên `Veil_cleaned`; file ẩn chọn trực tiếp vẫn nhận; đường dẫn không tồn tại bỏ qua, không báo.
- App: `DialogHostViewModel` + `DialogHost` (modal, hàng đợi 1 hộp/lần, Esc/Enter); `FileSizeFormatter` (vi-VN, "86 MB", "2,0 MB"); `RefreshEstimate()` gọi mỗi giây từ view; sửa nút accent ở giao diện sáng bị màu xanh Fluent.
- Sửa lỗi phát hiện khi smoke test: lúc khởi động với bộ quy tắc khác "Mặc định", ComboBox đẩy giá trị cũ về làm ghi đè `LastProfileName` → đặt `Profiles` + lựa chọn cùng lúc khi chặn sự kiện.
- Kiểm tra: build 0 warning, format sạch; test liên quan: InputFileCollector 24, BatchRunner + Apply/Report 87, CleanFiles 115, ProfileSummaryFormatter 11, DialogHost 12; độ phủ `CleanFilesViewModel` 94,5%, lớp mới khác 96-100%. Smoke test agent-desktop (headless) trên bản sao file test: trống, chọn thư mục qua hộp thoại thật, quét 10 file (file mật khẩu báo lỗi, docx "-"), tạm dừng/tiếp tục, hủy → Quét tiếp, bỏ file, xóa danh sách, link Xem; hash bản sao không đổi; log không chứa giá trị.
- **Chưa kiểm tra trên app thật:** kéo thả, và hộp xác nhận khi đổi bộ quy tắc (agent-desktop headless không mở được ComboBox/kéo thả) → người dùng thử tay.
- Còn để sau: sắp xếp tên tự nhiên (`b2` trước `b10`); bộ nhớ khi rất nhiều phát hiện (giữ mọi `Finding` cho bước duyệt, xem ở #16/#20); snapshot UIA chậm khi CPU bận hết.