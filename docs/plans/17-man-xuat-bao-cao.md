# Plan 17: Màn Xuất & báo cáo (F06, F10, F20) + "Gần đây"


## Context
#14 đã có `ApplyService.ExportAsync`, `ReportBuilder` + `ReportWriter` (xlsx 3 sheet), `MetadataOptions`, `AppSettings` (nơi lưu, hậu tố, kiểm chứng, metadata). #16 có `ReviewViewModel.BuildExportRequest(ExportOptions)`; nút "Tiếp tục: Xuất file" đang tắt. Phần này làm bước 4 của luồng: chọn tùy chọn xuất → xuất (tiến độ, hủy) → kết quả kiểm chứng từng file, lưu báo cáo, mở file/thư mục; đồng thời ghi "Gần đây" vào màn Làm sạch file (quyết định #15). Kèm nợ: ghi chú "comment sẽ bị gỡ" (nợ #13/#16); `BuildExportRequest` đang bỏ mất cảnh báo quy tắc (InvalidRules/TimedOut) nên báo cáo thiếu cảnh báo.

## 1. Quyết định (người dùng trả lời 2026-12-14)
1. **Tùy chọn trên màn Xuất lưu ngay làm mặc định** (settings.json, cùng chỗ màn Cài đặt #19 sửa).
2. **Nơi lưu:** ComboBox 3 chế độ "Thư mục con Veil_cleaned / Cạnh file gốc / Thư mục khác…"; chọn "Thư mục khác" mở hộp chọn thư mục (hủy → giữ chế độ cũ). Caption hiện đường dẫn; lô ở nhiều thư mục → "Cạnh từng file gốc".
3. **File chưa xong:** chỉ xuất các file đang có ở màn Duyệt; còn file đang quét / chưa "Thêm vào" → InfoBar báo "N file sẽ không được xuất", nút Xuất vẫn bật.
4. **Xem phát hiện còn sót:** hộp thoại (overlay trong màn Xuất) liệt kê loại, vị trí, giá trị che (theo nút con mắt, mặc định theo `HideValuesInReview`), ngữ cảnh; nút "Mở file". Không quét/xuất lại.
5. **Gần đây:** 10 file gốc gần nhất, ghi khi file xuất thành công (đường dẫn gốc + thời điểm), trùng → lên đầu; file không còn → ẩn; "Thêm lại" thêm và quét ngay; nút "Xóa lịch sử".
6. **Lưu báo cáo:** hộp Save, tên gợi ý `Veil_BaoCao_yyyyMMdd_HHmm.xlsx`, thư mục của file xuất đầu tiên; chỉ lưu khi bấm.
7. **Đang/sau xuất:** thanh tiến độ tổng + trạng thái từng dòng (Đang chờ / Đang ghi / Đang kiểm chứng / Xong / Lỗi / Đã hủy) + nút Hủy (giữ file đã xong). Xong → **không quay lại duyệt**; chỉ "Làm sạch file khác" (xóa danh sách, về màn trống).
8. **Mở thư mục:** 1 thư mục → Explorer mở và chọn sẵn file; nhiều → nút dạng dropdown liệt kê thư mục. Nút "Mở" từng dòng mở file bằng app mặc định.

## 2. Thiết kế
### Đợt 1 - Core (test `Veil.Core.Tests`, namespace `Veil.Core.Tests.Profiles` + lớp liên quan)
- `AppSettings.RecentFiles` (`IReadOnlyList<RecentFile>`, mặc định rỗng; `RecentFile(string Path, DateTimeOffset CleanedAt)`); hàm `WithRecentFiles(IEnumerable<string> paths, DateTimeOffset at)` (dedup không phân biệt hoa/thường, mới lên đầu, giữ tối đa 10) và `ClearRecentFiles()`. Thêm vào `SettingsJsonContext`; file cũ không có trường vẫn đọc được (schema giữ 1, trường tùy chọn).
- `SettingsStore.UpdateAsync(Func<AppSettings, AppSettings>)`: load → sửa → save tuần tự hóa bằng `SemaphoreSlim` để màn Làm sạch/Xuất không ghi đè lẫn nhau.
- Không đổi `ApplyService`/`ReportWriter`.

### Đợt 2 - ViewModel + dịch vụ (test `Veil.App.Tests`, namespace `ViewModels.Export` + các lớp bị sửa)
- `ReviewViewModel`: `BuildExportRequest(options, invalidRules, timedOutRuleIds)` giữ cảnh báo quy tắc cho báo cáo; `IsExportAvailable` bật khi có ≥ 1 file; `ContinueCommand` phát `ExportRequested`.
- `ViewModels/Export/`: `ExportViewModel` (+ `ExportViewModelFactory`), `ExportFileRowViewModel` (tên file mới dự kiến, giá trị xử lý, bỏ qua, ghi chú .xls/lỗi; sau xuất: đã thay, kích thước, kiểm chứng), `RemainingFindingViewModel` (dùng lại `LocationFormatter`, `ValueMask`, ngữ cảnh), `OutputFolderChoice`.
  - Trạng thái `Options` → `Running` → `Done`; tóm tắt theo loại (dùng `ReviewPreview`/số nhóm đã có của Review), KPI (file đã xuất, giá trị đã xử lý = `DistinctValuesByKind`, thông tin ẩn đã xóa = tổng `MetadataReport`, thời gian).
  - Đổi tùy chọn → `SettingsStore.UpdateAsync` ngay; caption "comment sẽ bị gỡ" khi mục Comment bật; ghi chú "Luôn xóa" theo requirements F10; tắt công tắc tổng → 5 checkbox mờ.
  - Xuất: `ApplyService.ExportAsync` trên `Task.Run`, `IProgress<ExportProgress>` về UI thread; Hủy qua CTS. Xong → `ReportBuilder.Build` giữ trong bộ nhớ (không giá trị gốc); ghi Gần đây cho file `Exported`.
  - Lệnh: Lưu báo cáo, Mở thư mục (danh sách thư mục duy nhất), Mở file, Xem còn sót, Làm sạch file khác (`Finished` event).
- Dịch vụ: `IShellService` (`OpenFile`, `ShowInFolder` = `explorer /select,`; chỉ đường dẫn, bắt lỗi + log mã), `IFilePickerService.PickSaveFileAsync(suggestedName, folder)`; đăng ký DI.
- `CleanFilesViewModel`: `ActiveExport`/`IsExporting` cạnh `ActiveReview`; truyền cảnh báo quy tắc; số file bị loại (đang quét/chờ thêm); "Làm sạch file khác" → xóa danh sách. Gần đây: `RecentFiles` (lọc file còn tồn tại), `ReAddRecentCommand` (thêm + quét ngay), `ClearRecentCommand`, nạp lại khi quay về màn trống.
- Chuỗi tiếng Việt trong `Strings.resx` (~60 khóa).

### Đợt 3 - View
- `Views/ExportView.axaml` theo `mockups/export.html`: 3 card tùy chọn (nơi lưu, metadata 5 checkbox lưới 2 cột + ghi chú, kiểm chứng), bảng file, aside Tóm tắt + nút; trạng thái đang xuất; trạng thái xong (result hero, KPI, InfoBar còn sót, bảng kết quả); overlay danh sách còn sót. Stepper bước 4.
- `CleanFilesView.axaml`: khung "Gần đây" ở trạng thái trống (ẩn khi rỗng) + `ContentControl` cho `ActiveExport`.
- Dùng lại style Stepper/bảng/status/InfoBar/FileRow có sẵn; không vạch màu một cạnh.

## 3. File chính
- Core: `src/Veil.Core/Profiles/AppSettings.cs`, `RecentFile.cs` (mới), `SettingsStore.cs`, `SettingsJsonContext.cs`.
- App: `ViewModels/Review/ReviewViewModel{,.Preview}.cs`, `ViewModels/CleanFilesViewModel.cs`, `ViewModels/Export/*` (mới), `Services/IShellService.cs`+`ShellService.cs` (mới), `Services/IFilePickerService.cs`+`FilePickerService.cs`, `Services/ServiceCollectionExtensions.cs`, `Resources/Strings.resx`, `Views/ExportView.axaml` (mới), `Views/CleanFilesView.axaml`, `Views/ReviewView.axaml` (tooltip).
- Tái dùng: `ExportOptions.FromSettings`, `OutputPathResolver` (xem trước tên file mới, resolver riêng không giữ chỗ), `ReportBuilder`/`ReportWriter`/`ReportText`, `LocationFormatter`, `ValueMask`, `FileSizeFormatter`, `IDialogService` (xác nhận hủy).

## 4. Kiểm tra
- Mỗi đợt: `dotnet build Veil.slnx` 0 warning, `dotnet format Veil.slnx --verify-no-changes`, test **chỉ phần liên quan**:
  - Đợt 1: `--filter-class` `AppSettingsTests`, `SettingsStoreTests`.
  - Đợt 2: `--filter-namespace "Veil.App.Tests.ViewModels.Export"`, `--filter-namespace "Veil.App.Tests.ViewModels.Review"`, `--filter-class` `CleanFilesViewModelTests`, `ServiceRegistrationTests`.
- Test VM chính: tùy chọn lưu ngay; chế độ Thư mục khác hủy giữ chế độ cũ; tên file mới dự kiến; loại file chưa duyệt; tiến độ/hủy; còn sót → danh sách; Gần đây dedup/tối đa 10/ẩn file mất; báo cáo có cảnh báo quy tắc; không chuỗi nào chứa giá trị gốc ngoài danh sách còn sót.
- Smoke test agent-desktop headless (chỉ màn Xuất + Gần đây): quét file mẫu → Duyệt → Xuất → thấy kết quả kiểm chứng, Lưu báo cáo ra scratchpad; hash file gốc không đổi; log không chứa giá trị.
- Commit từng đợt (Conventional Commits, không attribution).

## 5. Tài liệu cập nhật khi xong
progress (#17, nhật ký, bước tiếp), requirements F06/F09/F10/F20 (Gần đây, lưu tùy chọn), architecture §3/§6 (Export VM, IShellService, RecentFiles trong settings), ui-design §6 (lệch: trạng thái đang xuất, overlay còn sót, dropdown thư mục, ComboBox nơi lưu, không quay lại duyệt), plan 17 mục 6.

## 6. Điểm lệch khi làm & kết quả
- Đợt 1 (commit 919a36f): `SettingsStore` thành `IDisposable` (CA1001, giống `ProfileStore`); danh sách rỗng dùng chung một instance để so sánh bằng.
- Đợt 2 (commit 67e6515): `BuildExportRequest` bắt buộc 2 tham số cảnh báo; thêm overload `PickFolderAsync(title)`; Hủy xuất không hỏi xác nhận (giống Hủy quét); hậu tố lưu sau 400 ms ngừng gõ, lưu ngay khi Xuất/Quay lại; overlay còn sót hiện tối đa 1000 dòng + "…và N phát hiện khác"; file Gần đây đã mất chỉ ẩn, không xóa khỏi settings; seam `ExportRunner` cho test.
- Đợt 3 (commit 9ec95a8): `ExportView`, khung Gần đây; `OutputFolderChoice.ToString()` trả nhãn (accessibility). Lệch mockup ghi ở ui-design §6.
- Kiểm tra: build 0 warning, format sạch; test liên quan pass (Core AppSettings/SettingsStore 66; App Export 67, Review 160, CleanFiles 144, Services 202); smoke test agent-desktop headless: Gần đây → Thêm lại → quét → Duyệt → Xuất → màn xong (0 phát hiện còn sót, KPI) → Làm sạch file khác → Gần đây; hash file gốc không đổi.
- Chưa kiểm tra được headless: overlay còn sót + InfoBar còn sót (không tạo được file còn sót), trạng thái đang xuất (xong ~1 giây), bấm mục menu nhiều thư mục, hộp chọn thư mục/lưu báo cáo (hộp hệ thống).
