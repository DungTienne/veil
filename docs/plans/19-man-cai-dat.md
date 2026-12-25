# Plan 19: Màn Cài đặt (+ nợ #8, #16/#17, #18)

## Context
`SettingsViewModel`/`SettingsView` mới là placeholder. `AppSettings` + `SettingsStore` (`UpdateAsync` đọc-sửa-ghi tuần tự) đã có đủ trường. Hiện:
- Theme luôn "Theo hệ thống" (`App.axaml` `RequestedThemeVariant="Default"`), không đọc `AppSettings.Theme`.
- `HideValuesInReview` chỉ màn Xuất đọc; màn Duyệt (`ReviewViewModel.AreValuesHidden`) luôn bắt đầu "hiện".
- `CleanFilesViewModel` đọc settings **một lần** lúc khởi tạo → đổi số luồng không có hiệu lực tới khi mở lại app.
- Tùy chọn xuất (nơi lưu, hậu tố, kiểm chứng, metadata) chỉ sửa được ở màn Xuất.
Phần này dựng màn Cài đặt theo `mockups/settings.html`, gom settings về một dịch vụ dùng chung, kèm 4 nợ người dùng chọn: `VEIL_DATA_DIR`, Khôi phục mặc định, lỗi `PasteTextViewModel.CopyAsync` (#8), accessibility ComboBox màn Duyệt.

## 1. Quyết định (người dùng trả lời 2026-12-14)
1. **Số file cùng lúc:** stepper 1-16 như mockup, caption "Máy này có N nhân CPU…"; khi đang đặt số cố định có link "Dùng tự động" (về `null`); đang tự động thì caption ghi "Tự động: 4". Áp từ lượt quét/xuất tiếp theo, không ảnh hưởng lượt đang chạy.
2. **Ẩn giá trị khi duyệt:** settings là mặc định lúc mở màn Duyệt/Xuất; nút con mắt ở màn Duyệt chỉ đổi tạm cho phiên đó, không lưu. Đổi settings khi màn Duyệt đang mở → áp ngay.
3. **Giấy phép mã nguồn mở:** hộp thoại modal liệt kê thư viện + giấy phép + bản quyền, toàn văn MIT/Apache-2.0/OFL nhúng sẵn (offline).
4. **Kèm:** biến môi trường thư mục dữ liệu; nút Khôi phục mặc định; sửa nợ CopyAsync; accessibility ComboBox màn Duyệt.

Mặc định tôi tự chọn theo tài liệu/pattern có sẵn (người dùng sửa khi duyệt plan nếu muốn):
- **Lưu ngay** mọi thay đổi (như màn Xuất/Quy tắc); hậu tố lưu sau 0,3 giây ngừng gõ; hậu tố không hợp lệ (trống/ký tự cấm) → lỗi dưới ô, không lưu, ví dụ vẫn hiện `_cleaned`.
- **Chế độ màu:** ComboBox Theo hệ thống / Sáng / Tối, áp ngay; lúc khởi động đọc trước khi mở cửa sổ (không nháy).
- **Thư mục xuất:** ComboBox 3 chế độ dùng lại `OutputFolderChoice`; chọn "Thư mục khác…" mở hộp chọn thư mục, Hủy → trả lựa chọn cũ; đang Custom thì hiện đường dẫn + nút "Đổi…".
- **"Mặc định xóa thông tin ẩn"** = công tắc tổng `Metadata.Enabled`; 5 mục con vẫn chỉnh ở màn Xuất.
- **Khôi phục mặc định:** hỏi xác nhận; về `AppSettings.Default` nhưng **giữ** `LastProfileName` và `RecentFiles`; không đụng bộ quy tắc.
- **`VEIL_DATA_DIR`:** nếu có và là đường dẫn tuyệt đối → settings/profiles ở đó, log ở `<dir>\logs`; không có/không hợp lệ → như cũ (`%APPDATA%\Veil`, log `%LOCALAPPDATA%\Veil\logs`). Ghi ADR-014 (architecture §7 đang ghi "Không dùng biến môi trường").
- **Phiên bản:** đặt `<Version>0.1.0</Version>` trong `src/Veil.App/Veil.App.csproj`; Giới thiệu hiện "Phiên bản 0.1.0 · Windows x64" từ `InformationalVersion` (bỏ hậu tố `+hash`).
- **Mở thư mục nhật ký:** `IShellService.OpenFolder(logFolder)`; thư mục chưa có thì tạo trước.

## 2. Thiết kế
### Đợt 1 - Dịch vụ settings + khởi động (test `Veil.App.Tests.Services`, các VM bị sửa)
- `Services/ISettingsService` + `SettingsService` (singleton, bọc `SettingsStore`, pattern như `ActiveProfileService`): `Current`, `InitializeAsync`, `UpdateAsync(Func<AppSettings,AppSettings>)` (lỗi ghi → giữ `Current` cũ, trả false + log), sự kiện `Changed(old, new)` phát trên UI thread.
- `Services/AppPaths` (static hoặc record đăng ký DI): tính `DataFolder`/`LogFolder` từ `VEIL_DATA_DIR`; `Program.CreateLogger` + `AddVeilCore` dùng nó.
- Theme: `ThemeService` thêm `Apply(ThemePreference)`; `Program` nạp settings (đồng bộ, file nhỏ) trước khi tạo `App`, `SettingsService` khởi tạo sẵn `Current`; `App` áp theme trước khi tạo `MainWindow`; `Changed` → áp lại theme.
- Chuyển sang dịch vụ: `CleanFilesViewModel` (đọc `Current.EffectiveParallelFiles` lúc bắt đầu mỗi lượt quét; "Gần đây" ghi qua `UpdateAsync`), `ExportViewModel`/factory (khởi tạo từ `Current`, lưu qua `UpdateAsync`, bỏ hàng đợi lưu riêng nếu dịch vụ đã tuần tự), `ActiveProfileService` (`LastProfileName` qua `ISettingsService`), `ReviewViewModel` (`AreValuesHidden` khởi tạo từ `HideValuesInReview` + nghe `Changed`).
- Nợ #8: tái hiện lỗi `CopyAsync` từ log (`%LOCALAPPDATA%\Veil\logs`, chỉ đọc loại exception/stack, không có nội dung), sửa nguyên nhân + test.
- Nợ #16/#17: các record lựa chọn của ComboBox màn Duyệt (`OverrideChoice`, lựa chọn file/sheet/loại…) override `ToString()` trả nhãn như `OutputFolderChoice`.

### Đợt 2 - ViewModel màn Cài đặt (test `Veil.App.Tests.ViewModels.Settings`)
- `ViewModels/Settings/SettingsViewModel` (thay placeholder): `ThemeChoice` (3 mục), `ParallelFiles` + `IsParallelAuto` + lệnh Tăng/Giảm/Dùng tự động (giới hạn 1-16), `CpuCount` (inject được để test), folder choice + `CustomOutputFolder` + lệnh Đổi thư mục (`IFilePickerService`), `FileNameSuffix` + lỗi + ví dụ "bao_cao.xlsx → bao_cao_cleaned.xlsx", `VerifyAfterExport`, `RemoveMetadataByDefault`, `HideValuesInReview`, `Version`, lệnh `OpenLogFolder`, `ShowLicenses`, `RestoreDefaults` (xác nhận qua `IDialogService.ConfirmAsync`).
- Nghe `ISettingsService.Changed` để cập nhật khi màn Xuất/Khôi phục đổi settings (cờ chặn vòng lặp như `_initializing`).
- `ViewModels/Dialogs/LicensesDialogViewModel : DialogContentViewModel<bool>` + `LicenseEntry` (tên, phiên bản, giấy phép, bản quyền, toàn văn) - danh sách tĩnh trong code: Avalonia (MIT), CommunityToolkit.Mvvm (MIT), DocumentFormat.OpenXml (MIT), ExcelDataReader (MIT), Microsoft.Extensions.Hosting (MIT), Serilog + sinks (Apache-2.0), Be Vietnam Pro (OFL-1.1, đọc `Assets/Fonts/OFL.txt`), Fluent UI System Icons (MIT), logo Word/Excel từ svgl.app (ghi nguồn). Toàn văn MIT/Apache nhúng `Assets/Licenses/*.txt`.

### Đợt 3 - View
- `Views/SettingsView.axaml` theo mockup: cuộn dọc; 4 nhóm Giao diện / Xử lý / An toàn / Giới thiệu; card + `setting-row` (icon-box 24, chữ + caption, control bên phải); stepper số (− số +); ToggleSwitch; đường dẫn Custom; nút "Khôi phục cài đặt mặc định" cuối trang (subtle); khối Giới thiệu dùng `LogoMark`.
- `Views/Dialogs/LicensesDialogView.axaml`: danh sách trái/trên, toàn văn cuộn được, nút Đóng; DataTemplate trong DialogHost.
- Icon thiếu (`document_multiple`, `text_t`, `document_search`, `eye_off`, `document_text`…) thêm geometry Fluent nếu chưa có. Không vạch màu một cạnh. ~40 chuỗi `Settings_*` trong `Strings.resx`.

## 3. File chính
- Mới: `src/Veil.App/Services/ISettingsService.cs`, `SettingsService.cs`, `AppPaths.cs`; `ViewModels/Settings/*` (thay `ViewModels/SettingsViewModel.cs`); `ViewModels/Dialogs/LicensesDialogViewModel.cs`; `Views/Dialogs/LicensesDialogView.axaml`; `Assets/Licenses/*.txt`.
- Sửa: `Program.cs`, `App.axaml.cs`, `Services/ThemeService.cs`/`IThemeService.cs`, `Services/ServiceCollectionExtensions.cs`, `Services/ActiveProfileService.cs`, `ViewModels/CleanFilesViewModel.cs`, `ViewModels/Export/ExportViewModel*.cs` + factory, `ViewModels/Review/ReviewViewModel.cs` + record lựa chọn, `ViewModels/PasteTextViewModel.cs`, `Views/SettingsView.axaml`, `Views/MainWindow.axaml` (template dialog), `Resources/Strings.resx`, `Veil.App.csproj` (Version).
- Tái dùng: `SettingsStore.UpdateAsync`, `AppSettings.EffectiveParallelFiles`/`GetNormalizedFileNameSuffix`, `OutputFolderChoice`, `IFilePickerService` (chọn thư mục), `IShellService.OpenFolder`, `IDialogService.ConfirmAsync`/`ShowAsync`, `LogoMark`, control `Icon`, style card/InfoBar trong `Components.axaml`.
- Core: không đổi (trừ khi đợt 1 thấy cần).

## 4. Tài liệu
- ADR-014 (`VEIL_DATA_DIR`) trong `docs/decisions.md`; architecture §3 (ISettingsService), §6, §7 biến môi trường; requirements F20/F10/nfr nhắc Cài đặt; ui-design §6 màn Cài đặt; `docs/plans/19-man-cai-dat.md` (bản này); progress.

## 5. Kiểm tra
- Mỗi đợt: `dotnet build Veil.slnx` 0 warning, `dotnet format Veil.slnx --verify-no-changes`, test **chỉ phần liên quan**:
  - Đợt 1: `--filter-namespace "Veil.App.Tests.Services"`, `--filter-namespace "Veil.App.Tests.ViewModels.Export"`, `"...ViewModels.Review"`, `--filter-class` `CleanFilesViewModelTests`, `PasteTextViewModelTests`.
  - Đợt 2: `--filter-namespace "Veil.App.Tests.ViewModels.Settings"`, `--filter-class LicensesDialogViewModelTests`.
- Test chính: lưu ngay + giữ giá trị cũ khi ghi lỗi; stepper giới hạn 1-16, "Dùng tự động" → null; hậu tố không hợp lệ không lưu; Custom Hủy → về lựa chọn cũ; Khôi phục giữ LastProfileName/RecentFiles; màn Xuất đổi → màn Cài đặt cập nhật; số luồng mới áp lượt quét sau; Duyệt mở theo HideValuesInReview, con mắt không lưu; `AppPaths` với biến có/không/tương đối; theme áp lúc khởi động.
- Smoke test agent-desktop headless với `VEIL_DATA_DIR` trỏ thư mục tạm trong scratchpad (không đụng `%APPDATA%\Veil`): mở Cài đặt, đổi theme Tối, stepper, hậu tố, toggle; kiểm `settings.json` trong thư mục tạm; sang màn Xuất thấy hậu tố mới; mở hộp Giấy phép; Khôi phục mặc định.
- Commit từng đợt (Conventional Commits, không attribution). Sub-agent Sonnet triển khai tuần tự từng đợt; phiên chính kiểm tra sau mỗi đợt.

## 6. Kết quả (2026-12-14)
- Commit: `60c88c9` (nợ #8 clipboard, ToString ComboBox Duyệt), `6a03cfc` (ISettingsService, AppPaths, theme, chuyển consumer), `a565b05` (VM Cài đặt + Giấy phép), `b985aa8` (View), `eebf28a` (bỏ đường dẫn thư mục hiện 2 lần).
- Lệch plan: màn Xuất vẫn giữ chuỗi lưu tuần tự riêng (cần task để chờ khi rời màn), mỗi lần lưu gọi `ISettingsService.UpdateAsync`; hậu tố debounce 0,4 giây như màn Xuất (plan ghi 0,3); `SettingsService` không phát `Changed` lúc khởi tạo.
- Smoke test: xem `docs/progress.md` mục #19. Chưa thử: đổi theme khi đang chạy, hộp chọn thư mục, Hủy Khôi phục, Mở thư mục nhật ký.
