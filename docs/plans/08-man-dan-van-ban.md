# Plan 08: Màn Dán văn bản (mốc dùng thử sớm)

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #8 · Chức năng: F18 · Mockup: `mockups/paste-text.html`
> Chế độ chạy: Tuần tự

## Context
Core đã có `TextCleaner` (#6), khung app đã có trang giữ chỗ `PasteTextView` (#7). Phần này nối hai thứ lại thành màn Dán văn bản chạy thật: dán văn bản, Veil che dữ liệu nhạy cảm, người dùng sao chép kết quả sang công cụ AI. Đây là **bản đầu tiên người dùng thử được**. Chưa có lưu/chọn bộ quy tắc (#14, #18), nên màn này dùng bộ quy tắc mặc định.

## 1. Mục tiêu
- Bố cục như mockup:
  - Dòng thông tin trên cùng: tên bộ quy tắc + tóm tắt cách xử lý, cạnh đó dòng "Văn bản chỉ nằm trong bộ nhớ, không được lưu".
  - Hai khung song song:
    - "Văn bản gốc": ô nhập, nút Dán và Xóa, đếm số ký tự, gợi ý phím tắt.
    - "Đã làm sạch": kết quả có tô các chỗ đã thay, nút Sao chép kết quả, chip số lượng theo loại, ghi chú ngoại lệ.
  - Thanh nhắc "họ tên chưa tự nhận diện" ở dưới cùng.
- Mã giả nhất quán suốt phiên + nút "Bắt đầu lại".
- Có project `tests/Veil.App.Tests` để test ViewModel.

## 2. Quyết định (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Lúc làm sạch | **Tự động** khi ngừng gõ/dán ~0,3 giây; Ctrl+Enter làm sạch ngay |
| 2 | Tô khung gốc | **Chỉ tô khung kết quả**: khung gốc là ô nhập thường. Ghi lệch vào `ui-design.md` §6 |
| 3 | Test App | **Tạo `tests/Veil.App.Tests`** (xUnit v3, test ViewModel không mở cửa sổ) → ADR-013, cập nhật architecture §3 + conventions §6 |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Bộ quy tắc:** dùng `DefaultProfile.Create(Strings.Profile_Default_Name)` ("Mặc định"), hiện dạng nhãn chỉ đọc (chưa có dropdown). Khi có ProfileStore (#14) và màn Quy tắc (#18) thì đổi thành ô chọn. Tóm tắt sinh từ quy tắc, vd. "SĐT, email → mã giả · CCCD, CMND → che toàn bộ".
- **Nút và thông báo:**
  - **"Bắt đầu lại"** (nút phụ ở đầu khung kết quả, tooltip "Đánh số mã giả lại từ đầu") gọi `TextCleaner.Reset()` rồi làm sạch lại.
  - **"Xóa"** chỉ xóa ô nhập, không đặt lại mã giả.
  - **"Sao chép kết quả":** sau khi chép hiện chữ "Đã sao chép" khoảng 2 giây. Khi chưa có kết quả thì nút bị tắt.
- **Chip:** loại có sẵn ghi "2 SĐT", "2 email", "1 CCCD", "1 CMND". Quy tắc riêng ghi theo tên quy tắc ("1 Tên KH lớn"). Icon + màu `kind-*`.
- **Ngoại lệ:** ≤ 3 giá trị khác nhau thì ghi rõ ("1900 6868 nằm trong danh sách ngoại lệ"), nhiều hơn thì ghi số ("5 giá trị nằm trong danh sách ngoại lệ"). Giá trị lấy từ `Allowed`. Đây là giá trị người dùng tự thêm vào ngoại lệ, không phải giá trị nhạy cảm.
- **Cảnh báo quy tắc:** quy tắc không hợp lệ hoặc regex quá giờ thì hiện InfoBar mức caution, kèm tên quy tắc.
- **Thanh nhắc họ tên:** cụm "quy tắc riêng" là link chuyển sang màn Quy tắc (qua `INavigationService`).
- **Khung kết quả trống:** hiện chữ mờ "Kết quả đã làm sạch sẽ hiện ở đây".
- **Giá trị đã thay:** tô nền `accent-subtle`, chữ `accent-text`, font mono 13px semibold, giống `.rep` trong mockup.
- **Không** log văn bản hay số liệu theo giá trị. Có thể log số ký tự và số kết quả ở mức Debug.

## 3. Thiết kế
**Core:** không đổi.

**App (`src/Veil.App/`):**
- `Services/IClipboardService` + `ClipboardService`: `GetTextAsync`, `SetTextAsync`. Bên trong lấy clipboard của `TopLevel` cửa sổ chính, theo skill `desktop-mvvm`.
- `Services/INavigationService` + `NavigationService`: `NavigateTo(NavKey)`. `MainWindowViewModel` lắng nghe để đổi `SelectedItem`.
- `ViewModels/PasteTextViewModel`. Constructor nhận `IClipboardService`, `INavigationService`, `ILogger`, và `TimeSpan? debounce` (test truyền 0). Nội dung:
  - **Thuộc tính:** `InputText`, `CharacterCountText`, `ProfileName`, `ProfileSummary`, `OutputPieces` (`IReadOnlyList<OutputPiece>`, gồm Text, IsReplacement, Kind), `HasOutput`, `KindChips` (`KindChip`: Kind, Text), `AllowlistNote`, `RuleWarning`, `IsCopiedNoticeVisible`.
  - **Command:** `PasteCommand`, `ClearCommand`, `CleanNowCommand` (Ctrl+Enter), `CopyCommand`, `StartOverCommand`, `OpenRulesCommand`.
  - **Làm sạch:**
    - Mỗi lần `InputText` đổi: hủy lần trước, chờ debounce, rồi gọi `Task.Run(() => cleaner.Clean(text, ct))`.
    - Có `SemaphoreSlim(1)` vì `TextCleaner` không thread-safe. Lần chạy bị hủy không làm đổi bảng mã giả (#6).
    - Nhận kết quả rồi dựng `OutputPieces` từ `CleanedText` + `Replacements`.
- `ViewModels/ProfileSummaryFormatter` (internal static): tóm tắt từ `Profile` bằng chuỗi trong resource.
- `Views/PasteTextView.axaml`:
  - Bố cục theo mockup: `.split` 2 cột, khoảng cách 16, card cao tối thiểu 460.
  - Ô nhập `TextBox` (AcceptsReturn, wrap, 14/24).
  - Khung kết quả `SelectableTextBlock`. Phần inline dựng qua attached property `Views/Behaviors/HighlightedText.Pieces` (chỉ việc hiển thị, không logic).
  - Phím tắt Ctrl+Enter bằng `KeyBinding`.
  - Mọi control có `AutomationProperties.Name` lấy từ resource.
- `Resources/Icons.axaml` thêm: `document_text`, `delete`, `copy`, `shield_checkmark`, `info`, `warning`, `phone`, `mail`, `contact_card`, `tag`, `arrow_counterclockwise` (Regular/Filled khi cần), chép từ `mockups/icons.js`.
- `Strings.resx` thêm toàn bộ chuỗi của màn.
- DI trong `Program.cs`:
  - Đăng ký 2 service mới.
  - Đăng ký `PasteTextViewModel` (đã có; cache 1 instance/phiên qua `MainWindowViewModel`).

**Test (`tests/Veil.App.Tests/`, mới):**
- csproj tham chiếu `Veil.App` và `xunit.v3` theo mẫu `tests/Veil.Core.Tests`. Thêm vào `Veil.slnx`.
- Clipboard/navigation dùng bản giả tự viết, không thêm package.
- `PasteTextViewModelTests` (namespace `Veil.App.Tests.ViewModels`):
  - Văn bản mẫu mockup ra đúng `OutputPieces` và chip "2 SĐT, 2 email, 1 CCCD".
  - Ô nhập rỗng thì không có kết quả và nút Sao chép bị tắt.
  - `StartOver` đánh số lại từ `[SĐT_001]`; `Clear` giữ mã giả.
  - Copy gửi đúng `CleanedText` sang clipboard; Paste lấy từ clipboard vào ô nhập.
  - Đổi nhanh nhiều lần thì chỉ kết quả cuối được hiện.
  - Đếm ký tự đúng.
  - `OpenRules` gọi điều hướng.
- `ProfileSummaryFormatterTests`.

**Tài liệu:**
- `decisions.md`: ADR-013 (thêm `tests/Veil.App.Tests`).
- `architecture.md`: §3 cây thư mục.
- `conventions.md` §6: lệnh chạy test App có lọc.
- `CLAUDE.md`: lệnh thường dùng.
- `ui-design.md` §6: khung gốc không tô; profile là nhãn chỉ đọc; thêm nút "Bắt đầu lại".

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/08-man-dan-van-ban.md`; ghi ADR-013; cập nhật architecture §3, conventions §6, CLAUDE.md (lệnh test App).

### Đợt 2 (1 sub-agent Sonnet, tuần tự)
- [x] **T2**: `tests/Veil.App.Tests` (csproj, slnx, chạy được với `--filter-namespace`).
- [x] **T3**: `IClipboardService`, `INavigationService` + đăng ký DI + `MainWindowViewModel` nghe điều hướng.
- [x] **T4**: `PasteTextViewModel`, `OutputPiece`, `KindChip`, `ProfileSummaryFormatter` + test.
- [x] **T5**: `PasteTextView` + `HighlightedText`, icon mới, chuỗi resource.

### Đợt 3 (phiên chính)
- [x] **T6**: review, kiểm tra (mục 5), smoke test UI, cập nhật progress/plan 08/ui-design, commit `feat(app): add paste text screen`.

## 5. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Chỉ chạy test mới: `dotnet test --project tests/Veil.App.Tests --filter-namespace "Veil.App.Tests.ViewModels"`. Core không đổi nên không chạy test Core.
- Smoke test UI (agent-desktop headless, chỉ màn Dán văn bản):
  - Mở màn, nhập (`type`/`set-value`) văn bản mẫu mockup.
  - Khung kết quả có `[SĐT_001]`, `[EMAIL_001]`, `************`, `[SĐT_002]`, `[EMAIL_002]`; chip đúng.
  - Bấm Sao chép rồi đọc clipboard; bấm Bắt đầu lại rồi đổi văn bản thì đánh số lại.
  - Chụp màn hình đối chiếu mockup.
- Kiểm tra log không có nội dung văn bản.

## 6. Thay đổi so với lúc duyệt
- `Veil.App` thêm ProjectReference tới `Veil.Core` (trước đó chưa có) và `InternalsVisibleTo Veil.App.Tests`.
- `PasteTextViewModel`:
  - Constructor public nhận `(IClipboardService, INavigationService, ILogger)`. Constructor internal nhận thêm debounce, thời gian hiện "Đã sao chép" và `Profile`, cho test (thay cho tham số `TimeSpan? debounce` trong plan).
  - ViewModel là `IDisposable` vì giữ `SemaphoreSlim`.
  - "Bắt đầu lại" luôn bấm được, kể cả khi chưa có kết quả.
  - Ô nhập chỉ có khoảng trắng coi như rỗng.
- Thêm ngoài plan:
  - `Views/Controls/Icon.cs`: icon 20×20 co giãn, lấy màu chữ của control cha.
  - `Resources/Components.axaml`: style card, nút, KindChip, InfoBar.
  - Token `VeilMonoFontFamily` (Cascadia Mono, Consolas, Courier New).
  - Code-behind có handler `KeyDown` (tunnel) cho Ctrl+Enter trên ô nhập, phòng khi TextBox nhiều dòng nuốt phím trước `KeyBinding`.
- Hạn chế đã biết:
  - Giá trị đã thay có màu nền/chữ, font mono 13 semibold, nhưng không bo góc như `.rep` vì `Run` không có padding/bo góc.
  - Một lần quét đã xong nhưng bị lần nhập mới thay thế vẫn có thể dùng mất một số thứ tự mã giả.
- Bộ quy tắc mặc định chưa có ngoại lệ, nên tổng đài `1900 6868` bị che thành mã giả SĐT. Dòng "nằm trong danh sách ngoại lệ" như mockup chỉ hiện khi người dùng thêm số vào ngoại lệ (#18).
- **Kiểm tra:**
  - Build 0 warning, format sạch, 38 test `Veil.App.Tests.ViewModels` pass.
  - Phiên chính chạy app, nhập văn bản mẫu, rồi chụp màn hình:
    - Kết quả `[SĐT_001]`, `[EMAIL_001]`, `************`, `[SĐT_002]`, `[EMAIL_002]`, `[SĐT_003]` (tổng đài), có tô màu.
    - Chip hiện "3 SĐT · 2 email · 1 CCCD", đếm ký tự đúng.
    - Log không chứa giá trị nào.
  - Sub-agent kiểm tra thêm: "Bắt đầu lại" đánh số lại, "Xóa" xóa ô nhập, link "quy tắc riêng" mở màn Quy tắc.
  - Chưa kiểm tra được trên app thật: Sao chép/Dán (clipboard trong phiên tự động không dùng được, đã có test với clipboard giả) và phím Ctrl+Enter (cần app ở foreground).
