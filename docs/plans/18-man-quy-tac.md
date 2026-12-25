# Plan 18: Màn Quy tắc (F02-F04, F07, F08) + form quy tắc dạng modal

## Context
Đã có trong Core: `Profile`/`Rule` (6 kiểu), `ProfileStore` (list/load/save/rename/delete/import/export/khôi phục Mặc định), `CustomRuleValidator` + `CustomRuleError`, `Allowlist` (so khớp chuẩn hóa). Màn Quy tắc hiện chỉ là placeholder (`RulesViewModel` trống). Màn Làm sạch file có ComboBox bộ quy tắc riêng (`CleanFilesViewModel.SelectedProfileName`), màn Dán văn bản cố định "Mặc định", màn Duyệt ghi ngoại lệ thẳng vào `ProfileStore`. Phần này dựng màn Quy tắc theo `mockups/rules.html` (form thêm/sửa là **modal**, ui-design §7), và gom việc "bộ quy tắc đang dùng" về một chỗ để 3 màn luôn đồng bộ. Kèm nợ: quản lý danh sách ngoại lệ (#16), chuỗi cho `ProfileErrorCode` và `CustomRuleError` (#5/#10/#14), dropdown bộ quy tắc ở Dán văn bản (#8).

## 1. Quyết định (người dùng trả lời 2026-12-14)
1. **Lưu ngay** mọi thay đổi (bật/tắt, cách xử lý, thêm/sửa/xóa quy tắc, ngoại lệ); bỏ nút "Lưu" của mockup.
2. **Bộ đang dùng dùng chung cả app** (`LastProfileName`): đổi ở màn Quy tắc / Làm sạch / Dán văn bản thì nơi khác đổi theo. Đổi bộ khi màn Làm sạch đã có kết quả vẫn hỏi quét lại như hiện tại.
3. **Bộ đang dùng bị sửa khi màn Làm sạch đã có kết quả:** giữ kết quả cũ, hiện InfoBar "Bộ quy tắc đã thay đổi · Quét lại"; file thêm sau dùng bộ mới; không tự quét lại. (Phiên Duyệt đang mở cũng giữ nguyên tới khi Quét lại.)
4. **"Thử với văn bản"**: có cho Từ khóa / Mẫu / Sau nhãn (tô đoạn khớp ngay khi gõ). Theo cột / Điều kiện dòng ẩn ô thử, thay bằng ghi chú "Áp cho bảng Excel/Word có dòng tiêu đề" + câu mô tả điều kiện.
5. **Menu "…" bộ quy tắc:** Nhập file, Xuất file, Đổi tên, Nhân bản ("Tên (bản sao)", trùng thì thêm số), Xóa (hỏi xác nhận; hết bộ → tự tạo Mặc định), Khôi phục Mặc định (chỉ khi đang chọn Mặc định, hỏi xác nhận).
6. **Tạo bộ mới:** hộp thoại hỏi tên; nội dung như Mặc định (4 loại bật, không quy tắc riêng/ngoại lệ); tạo xong thành bộ đang dùng.
7. **Quy tắc riêng:** menu "…" từng dòng: Sửa / Nhân bản / Xóa; bấm đúp dòng = Sửa. Không đổi thứ tự (quy tắc mới thêm cuối). Xóa không hỏi, có InfoBar **Hoàn tác**.
8. **Nhãn** mã giả/thay nhãn của quy tắc riêng: tự sinh từ tên (bỏ dấu, viết hoa, nối `_`: "Người liên hệ" → `NGUOI_LIEN_HE`) cho tới khi người dùng sửa ô "Nhãn". Loại có sẵn giữ SĐT/EMAIL/CCCD/CMND, không sửa nhãn ở màn này.
9. **Ngoại lệ:** 2 ô Giá trị + Ghi chú (tùy chọn), Enter để thêm; giá trị đã có (so chuẩn hóa, `1900 6868` ≡ `19006868`) → báo "đã có trong danh sách"; × xóa ngay, có Hoàn tác.
10. **Dán văn bản:** dùng bộ đang dùng, có ComboBox đổi bộ; bộ bị sửa → làm sạch lại ngay bằng `TextCleaner.UpdateProfile` (mã giả phiên giữ nguyên).
11. **Từ khóa:** ô nhiều dòng (mỗi dòng một từ khóa, dán được cả danh sách) + 2 checkbox "Phân biệt hoa/thường" (tắt), "Khớp nguyên từ" (bật), áp ngay vào ô Thử.
12. **Tên quy tắc** bắt buộc, không trùng trong bộ (không phân biệt hoa/thường); lỗi hiện ngay dưới ô, nút Lưu tắt.

## 2. Thiết kế
### Đợt 1 - Core (test `Veil.Core.Tests`)
- `Detection/RulePreview.cs`: `static IReadOnlyList<PreviewMatch> Find(Rule rule, string text, CancellationToken)` - chạy detector của **chỉ quy tắc đó** (dùng `CustomRuleDetectors.Create([rule])`, timeout regex như quét) trên từng dòng, trả vị trí (Start, Length) trong văn bản gốc + cờ `TimedOut`; quy tắc không hợp lệ → rỗng + `CustomRuleError`. Không log nội dung. Chỉ cho Keyword/Pattern/Label.
- `Model/RuleLabel.cs` (hoặc trong Detection): `FromName(string)` bỏ dấu (đ → D), viết hoa, ký tự khác chữ/số → `_`, gộp `_`, rỗng → null (dùng nhãn mặc định `DỮ_LIỆU`).
- `Model/RuleIds.cs`: `NewCustomId()` = `custom.{Guid:N}` (kiểm tra convention id hiện có trong `DefaultProfile`/test trước khi chốt).
- `Allowlist`: thêm (nếu chưa có) `Contains(string value)` công khai để App kiểm tra trùng chuẩn hóa.
- Không đổi schema JSON.

### Đợt 2 - Dịch vụ App + hộp thoại (test `Veil.App.Tests`, namespace `Services` + VM bị sửa)
- `Services/IActiveProfileService` + `ActiveProfileService` (singleton, bọc `ProfileStore` + `SettingsStore`):
  - `Current` (Profile), `Names`, `InitializeAsync`, `SelectAsync(name)` (lưu `LastProfileName`), `UpdateAsync(Func<Profile,Profile>)` (đọc-sửa-ghi tuần tự bằng `SemaphoreSlim`), `CreateAsync/RenameAsync/DuplicateAsync/DeleteAsync/ImportAsync/ExportAsync/RestoreDefaultAsync` trả `ProfileOperationResult`.
  - Sự kiện `CurrentChanged(reason: Selected | Edited)` và `NamesChanged`, phát trên UI thread.
- Chuyển `CleanFilesViewModel` (thay `_profileStore` + `SaveLastProfileAsync`), `PasteTextViewModel` và `ReviewViewModel` (ghi ngoại lệ + Hoàn tác qua `UpdateAsync`) sang dịch vụ này. CleanFiles: `Selected` từ nơi khác → luồng đổi bộ hiện có (hỏi quét lại); `Edited` → nhận bộ mới cho lượt sau + `IsProfileStale` (InfoBar "Bộ quy tắc đã thay đổi · Quét lại" → dùng lại luồng quét lại cả danh sách).
- `DialogHost` mở rộng: `IDialogService.ShowAsync<TResult>(DialogContentViewModel<TResult>)` hiện nội dung tùy ý (DataTemplate) trong cùng overlay modal, vẫn 1 hộp mỗi lúc; giữ `ConfirmAsync`. `PromptDialogViewModel` (nhập tên: tạo bộ, đổi tên; lỗi `NameTaken`/`InvalidName` hiện ngay trong hộp).
- `IFilePickerService`: `PickOpenFileAsync(filter json)` cho Nhập; Xuất dùng hộp Save với đuôi `.json` (thêm tham số kiểu file).
- `Strings`: chuỗi `ProfileErrorCode` (5) và `CustomRuleError` (7) + formatter `ProfileErrorText`/`RuleErrorText`.

### Đợt 3 - ViewModel màn Quy tắc (test `Veil.App.Tests.ViewModels.Rules`)
- `ViewModels/Rules/RulesViewModel`: ComboBox bộ đang dùng, lệnh menu bộ (quyết định 5-6), danh sách `BuiltInRuleRowViewModel` (bật/tắt + ComboBox 6 cách xử lý, nhãn hiện ví dụ "Mã giả nhất quán [SĐT_001]"), `CustomRuleRowViewModel` (tên, kiểu + icon, điều kiện tóm tắt "Công ty A, Công ty B, +8", cách xử lý, bật/tắt, cảnh báo nếu quy tắc có sẵn trong file không hợp lệ), `AllowlistEntryViewModel`, InfoBar Hoàn tác (xóa quy tắc / xóa ngoại lệ), thông báo lỗi lưu.
- `RuleEditorViewModel : DialogContentViewModel<Rule?>`: 5 thẻ kiểu (đổi kiểu giữ tên/cách xử lý); trường theo kiểu (từ khóa nhiều dòng + 2 checkbox; mẫu + công tắc Regex; tiêu đề cột; cột + giá trị điều kiện; danh sách nhãn + "Thêm nhãn" + segmented Hết dòng/Dấu phẩy-chấm/N từ + số từ); Cách xử lý + ô Nhãn (quyết định 8); kiểm tra bằng `CustomRuleValidator` + tên trống/trùng; ô Thử gọi `RulePreview.Find` sau 0,3 giây ngừng gõ, trả các đoạn để tô; tiêu đề "Thêm quy tắc mới"/"Sửa quy tắc", nút "Thêm quy tắc"/"Lưu".
- Mọi thay đổi → `IActiveProfileService.UpdateAsync` ngay; ComboBox/toggle cập nhật lạc quan, lỗi ghi thì trả lại giá trị cũ + InfoBar lỗi.

### Đợt 4 - View
- `Views/RulesView.axaml` theo mockup: thanh bộ quy tắc (ComboBox, Tạo bộ mới, menu "…"), "Tự nhận diện" 4 dòng (KindChip, mô tả, ComboBox cách xử lý, ToggleSwitch), "Quy tắc riêng" (nút Thêm quy tắc, bảng + menu dòng, trạng thái trống), "Danh sách ngoại lệ" (chip giá trị + ghi chú mờ + ×, 2 ô nhập), InfoBar Hoàn tác/lỗi. Cuộn dọc cả trang.
- `Views/Dialogs/RuleEditorView.axaml` (modal, bo 8px, nền mờ, rộng ~720px, cuộn trong nếu cao), `PromptDialogView.axaml`; DataTemplate trong DialogHost.
- `PasteTextView`: thay nhãn chỉ đọc bằng ComboBox bộ quy tắc. `CleanFilesView`: InfoBar "Bộ quy tắc đã thay đổi · Quét lại".
- Không vạch màu một cạnh; icon Fluent có sẵn (`text_t`, `slash_forward`, `table`, `filter`, `tag`, `more_horizontal`...) - thêm geometry còn thiếu.

## 3. File chính
- Core: `src/Veil.Core/Detection/RulePreview.cs` (mới), `RuleLabel.cs`/`RuleIds.cs` (mới), `Detection/Allowlist.cs`.
- App: `Services/IActiveProfileService.cs` + `ActiveProfileService.cs` (mới), `Services/IDialogService.cs`, `DialogService.cs`, `ViewModels/DialogHostViewModel.cs`, `Services/IFilePickerService.cs` + `FilePickerService.cs`, `Services/ServiceCollectionExtensions.cs`, `ViewModels/CleanFilesViewModel.cs`, `ViewModels/PasteTextViewModel.cs`, `ViewModels/Review/ReviewViewModel{,.Decisions}.cs` + factory, `ViewModels/Rules/*` (mới, thay `RulesViewModel.cs`), `Views/RulesView.axaml`, `Views/Dialogs/*` (mới), `Views/MainWindow.axaml` (DialogHost template), `Views/PasteTextView.axaml`, `Views/CleanFilesView.axaml`, `Resources/Strings.resx` (~90 khóa).
- Tái dùng: `ProfileStore` (mọi thao tác file), `DefaultProfile.Create`, `CustomRuleValidator`, `CustomRuleDetectors`, `ProfileSummaryFormatter` (tên cách xử lý, tên loại), `KindChip`, control `Icon`, style InfoBar/bảng/Components.axaml, `SettingsStore.UpdateAsync`.

## 4. Kiểm tra
- Mỗi đợt: `dotnet build Veil.slnx` 0 warning, `dotnet format Veil.slnx --verify-no-changes`, test **chỉ phần liên quan**:
  - Đợt 1: `--filter-class` `RulePreviewTests`, `RuleLabelTests`, `AllowlistTests`.
  - Đợt 2: `--filter-namespace "Veil.App.Tests.Services"`, `--filter-class` `CleanFilesViewModelTests`, `PasteTextViewModelTests`, `DialogHostViewModelTests`, `--filter-namespace "Veil.App.Tests.ViewModels.Review"`.
  - Đợt 3: `--filter-namespace "Veil.App.Tests.ViewModels.Rules"`.
- Test chính: lưu ngay + trả lại khi lỗi; đổi bộ ở một màn → màn khác đổi theo; sửa bộ → CleanFiles báo stale, PasteText làm sạch lại; tên trống/trùng; nhãn tự sinh rồi giữ khi đã sửa; ngoại lệ trùng chuẩn hóa; Hoàn tác xóa quy tắc/ngoại lệ; nhập trùng tên → "Tên (2)"; xóa bộ cuối → Mặc định; preview không chạy cho kiểu bảng; log không chứa từ khóa/giá trị.
- Smoke test agent-desktop headless (chỉ màn Quy tắc + Dán văn bản): thêm quy tắc Sau nhãn, thử văn bản thấy tô, lưu → bảng có dòng; đổi cách xử lý SĐT; thêm/xóa ngoại lệ + Hoàn tác; sang Dán văn bản thấy bộ mới áp; file profile JSON đúng.
- Commit từng đợt (Conventional Commits, không attribution). Sub-agent Sonnet triển khai tuần tự từng đợt.

## 5. Tài liệu cập nhật khi xong
progress (#18, nhật ký, bước tiếp #19), requirements F03/F07/F08 (quyết định 1-12), architecture §3/§6 (`IActiveProfileService`, `RulePreview`, DialogHost nội dung tùy ý), ui-design §6 (lệch: bỏ nút Lưu, ô ngoại lệ 2 trường, ghi chú thay ô thử cho kiểu bảng, InfoBar Hoàn tác, ComboBox ở Dán văn bản), plan 18 mục 6. Lưu plan vào `docs/plans/18-man-quy-tac.md`.

## 6. Điểm lệch khi làm & kết quả
- Đợt 1 (commit 8e042d5): `RulePreview.Find` có thêm overload nhận thời hạn regex (test quá giờ; CA1068); `RuleLabel`/`RuleIds` ở `Model` (`RuleLabel` dùng `TextNormalizer.Fold`); id `custom.{Guid:N}` theo quy ước có sẵn; `Allowlist.ContainsValue`. Quy tắc tắt vẫn xem trước được. 79 test.
- Đợt 2 (commit a0a52f4): thêm `ProfileErrorCode.WriteFailed` (lỗi I/O khi ghi profile); `UpdateAsync(change, origin, profileName)` với nguồn `Editor/Review` - màn Làm sạch bỏ qua sửa từ Review; đổi bộ từ nơi khác mà người dùng từ chối quét lại → giữ bộ mới, kết quả cũ, `IsProfileStale`; Nhân bản/Tạo/Nhập thành bộ đang dùng; Xóa chọn bộ đầu tiên theo tên. Picker `PickOpenProfileFileAsync`/`PickSaveProfileFileAsync`. Test: Services 233, Review 163, CleanFiles 157, PasteText/Dialog 77, ProfileStore 69.
- Đợt 3 (commit cf0778d): VM ở `ViewModels/Rules/` (bỏ `ViewModels/RulesViewModel.cs`); hàng cập nhật tại chỗ khi id không đổi; Hoàn tác chèn lại đúng vị trí; sửa quy tắc giữ `Enabled` đang lưu; tên chỉ so với quy tắc riêng khác; lỗi form hiện sau khi chạm trường hoặc bấm lưu; `ManualTimeProvider` cho test debounce. 128 test Rules.
- Đợt 4 (commit 428c5d1): `RulesView`, `RuleEditorView` (modal, cuộn trong theo chiều cao cửa sổ), `HighlightedText.HitPieces`, ComboBox ở Dán văn bản, InfoBar "Quét lại" ở Làm sạch; icon `slash_forward`, `more_horizontal`, `sparkle`. Lệch mockup ghi ở ui-design §6.
- Smoke test agent-desktop headless (sao lưu rồi khôi phục `%APPDATA%\Veil`, so khớp giống hệt): 3 mục hiện đúng; Thêm quy tắc Sau nhãn → nhãn `NGUOI_LIEN_HE`, xem trước tô đúng, thêm → có dòng, JSON đúng; thêm ngoại lệ, × → Hoàn tác trả lại; Dán văn bản có ComboBox và tóm tắt "1 quy tắc riêng".
- Chưa kiểm tra được headless: Enter trong ô ngoại lệ, menu "…" (bộ và từng dòng), bấm đúp để sửa, InfoBar "Quét lại" ở Làm sạch, bật/tắt loại có sẵn trên UI, hộp chọn/lưu file .json.
