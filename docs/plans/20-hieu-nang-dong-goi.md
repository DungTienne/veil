# Plan 20: Hiệu năng (file ~1 triệu ô) + đóng gói single-file portable + smoke test bản đóng gói

## Context
Phần việc cuối của backlog MVP (NFR, ADR-005). Tiêu chí trong `docs/requirements.md`: quét 1 file Excel 30 sheet × 30.000 dòng (~1 triệu ô) **< 1 phút**, không treo giao diện, **RAM < 2 GB**. Các phần trước chỉ chạy thử ở quy mô nhỏ hơn và dời việc đo kỹ sang #20:
- xlsx (#9): 500k ô, ghi 1,8 giây, đỉnh ~305 MB do `ZipArchive` chế độ sửa;
- docx (#11): 150k khối, đọc ~1,3 giây, ghi ~0,85 giây;
- xls (#12): chưa đo 65.536 × 256;
- bộ nhớ khi giữ mọi `Finding` cho màn Duyệt (#15/#16).
App chưa từng được đóng gói. Chưa có icon `.ico` (#7). Dòng bản quyền trong hộp Giấy phép viết theo trí nhớ (#19).

## 1. Quyết định (người dùng trả lời 2026-12-14)
1. **Đo bằng test riêng bật bằng biến:** namespace `Veil.Core.Tests.Performance` (+ `Veil.App.Tests.Performance` cho màn Duyệt). Test tự sinh file giả, đo thời gian + RAM. Chỉ chạy khi `VEIL_PERF=1` và lọc namespace; không có biến thì bỏ qua (`Assert.Skip`). Không đổi cấu trúc thư mục.
2. **Phạm vi:** Core (quét + xuất + kiểm chứng: xlsx 1M ô, docx lớn, xls 65.536 dòng) + nạp màn Duyệt (`ReviewViewModel`) với ~100k phát hiện.
3. **Publish:** ReadyToRun + nén single-file (`EnableCompressionInSingleFile`), vẫn self-contained win-x64, không trimming/NativeAOT. Script `publish.ps1` ở gốc repo ra `publish/` (đã gitignore). Ghi **ADR-015** bổ sung ADR-005.
4. **Thuộc tính exe:** Company = "Lê Dũng Tiến", Product = "Veil", Copyright = "© 2026 Lê Dũng Tiến", Description = "Veil".

Mặc định tôi tự chọn (sửa khi duyệt plan nếu muốn):
- **Chỉ một file exe** (giấy phép đã có trong hộp Giấy phép); zip phát hành ngoài phạm vi.
- **Vượt ngưỡng → tối ưu** chỗ nóng (dùng skill `analyzing-dotnet-performance`) tới khi đạt; cải tiến lớn/đổi kiến trúc thì dừng lại hỏi.
- **Dữ liệu đo:** mật độ phát hiện thực tế ~10% ô (SĐT/email/CCCD giả), có công thức, shared string dùng chung, nhiều sheet. Ngưỡng ghi trong test kèm biên 1,5× so với số đo để bắt thụt lùi.
- **Icon `.ico`:** vẽ từ `mockups/brand/logo-b.svg` (hình đơn giản) bằng script Python/Pillow trong scratchpad, các cỡ 16-256, lưu `src/Veil.App/Assets/veil.ico`; dùng cho `ApplicationIcon` và icon cửa sổ.

## 2. Thiết kế
### Đợt 1 - Đo hiệu năng (Core + màn Duyệt)
- `tests/Veil.Core.Tests/Performance/`: `PerfGate` (đọc `VEIL_PERF`, skip), `LargeFileFactory` (sinh xlsx 30 sheet × 30.000 dòng × ~1-2 cột chữ bằng OpenXml SAX writer; docx ~150k đoạn; xls qua file mẫu có sẵn hoặc chuyển từ xlsx nếu có công cụ trong repo, không thì sinh BIFF tối thiểu - kiểm tra `tests` trước), `PerfMeter` (Stopwatch + `GC.GetTotalMemory`/`Process.PeakWorkingSet64`).
- Test: `BatchRunner.ScanAsync` xlsx 1M ô (< 60 giây, RAM < 2 GB), `ApplyService.ExportAsync` + F20 kiểm chứng, docx lớn, xls 65.536 dòng. In số đo ra output test (không log nội dung).
- `tests/Veil.App.Tests/Performance/`: nạp `ReviewViewModel` với ~100k phát hiện (thời gian `LoadAsync`, bộ nhớ), lọc/gom nhóm.
- Ghi số đo **trước** tối ưu vào plan.

### Đợt 2 - Tối ưu (chỉ khi đợt 1 vượt ngưỡng hoặc có điểm nóng rõ)
- Rà đường nóng bằng skill `analyzing-dotnet-performance` (regex, chuỗi, LINQ, cấp phát trong `Scanner`/`WorksheetReader`/`XlsxWriter`/`ReviewSession`). Sửa từng chỗ, đo lại, chạy test liên quan của chỗ bị sửa. Ghi số đo **sau**.

### Đợt 3 - Đóng gói
- `src/Veil.App/Veil.App.csproj`: `ApplicationIcon`, `Company`, `Product`, `Copyright`, `Description`; profile publish (`win-x64`, `SelfContained`, `PublishSingleFile`, `IncludeNativeLibrariesForSelfExtract`, `PublishReadyToRun`, `EnableCompressionInSingleFile`) - thuộc tính chỉ áp khi publish, không ảnh hưởng `dotnet build`.
- `publish.ps1` ở gốc: `dotnet publish src/Veil.App -c Release -r win-x64 -o publish/` + in kích thước file.
- `MainWindow` icon cửa sổ từ `veil.ico`.
- Hộp Giấy phép: soát dòng bản quyền với file LICENSE gốc (gói NuGet trong `%USERPROFILE%\.nuget\packages`, hoặc trang GitHub công khai qua web-fetch); sửa các dòng sai; toàn văn Apache không lệch dòng đầu (giữ xuống dòng gốc, tắt wrap hoặc căn trái).

### Đợt 4 - Smoke test bản đóng gói (agent-desktop headless, chỉ phần bị đóng gói ảnh hưởng)
- Chép `publish\Veil.exe` sang thư mục tạm trong scratchpad, chạy với `VEIL_DATA_DIR` trỏ thư mục tạm (không đụng `%APPDATA%\Veil`).
- Kiểm: khởi động (đo thời gian tới khi cửa sổ có), cửa sổ phóng to, icon exe/cửa sổ, font Be Vietnam Pro + icon Fluent hiển thị (ảnh chụp), mở hộp Giấy phép (asset nhúng đọc được), quét một file xlsx/docx/xls giả → Duyệt → Xuất ra thư mục tạm, file gốc hash không đổi, log ghi vào `<tạm>\logs`.
- Dừng app theo process id.

## 3. File chính
- Mới: `tests/Veil.Core.Tests/Performance/*`, `tests/Veil.App.Tests/Performance/*`, `publish.ps1`, `src/Veil.App/Assets/veil.ico`.
- Sửa: `src/Veil.App/Veil.App.csproj`, `src/Veil.App/Views/MainWindow.axaml`, `src/Veil.App/ViewModels/Dialogs/LicensesDialogViewModel.cs`, `Views/Dialogs/LicensesDialogView.axaml`; file Core chỉ khi tối ưu (đợt 2).
- Tái dùng: `BatchRunner`, `ApplyService`, `ExportRequest`, `DefaultProfile.Create`, harness test sẵn có (`ReviewHarness`, test xlsx đã dùng `Stopwatch` trong `XlsxHandlerApplyTests`), `AppPaths`/`VEIL_DATA_DIR` cho smoke test.

## 4. Tài liệu
- ADR-015 (R2R + nén single-file, thuộc tính exe); architecture §1 (đóng gói), §3 (thư mục `Performance/`, `publish.ps1`, `veil.ico`); conventions §6 (cách chạy test hiệu năng `VEIL_PERF=1`); CLAUDE.md "Lệnh thường dùng" (publish + perf); requirements NFR ghi số đo; `docs/plans/20-hieu-nang-dong-goi.md`; progress (giai đoạn 5 xong backlog MVP).

## 5. Kiểm tra
- Mỗi đợt: `dotnet build Veil.slnx` 0 warning, `dotnet format Veil.slnx --verify-no-changes`, test **chỉ phần liên quan** (không bao giờ chạy toàn bộ):
  - Đợt 1: `$env:VEIL_PERF='1'; dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Performance"` (Release) và tương tự `Veil.App.Tests.Performance`; không có biến → các test này skip.
  - Đợt 2: test của lớp bị sửa (`--filter-class`) + chạy lại perf.
  - Đợt 3: `.\publish.ps1` thành công, exe có thuộc tính đúng (`(Get-Item publish\Veil.exe).VersionInfo`), kích thước ghi vào tài liệu.
- Đợt 4: smoke test như trên, ảnh chụp lưu scratchpad.
- Commit từng đợt (Conventional Commits, không attribution). Sub-agent Sonnet triển khai tuần tự từng đợt; phiên chính kiểm tra sau mỗi đợt.

## 6. Kết quả (2026-12-14)
- **Số đo** (Release, 16 nhân, 32 GB, song song mặc định 4 file / 15 sheet; WS = working set cả tiến trình test):

  | Kịch bản | Thời gian | RAM đỉnh | Phát hiện |
  |---|---|---|---|
  | Quét xlsx 30 × 30.000 (999.030 ô chữ) | 2,4-3,9 giây (một lần nhiễu 8,2) | WS 330-800 MB, managed 245 MB | 129.000 |
  | Xuất + kiểm chứng xlsx | 9,5-15,5 giây | WS 400-600 MB | 129.000 thay, 0 còn sót |
  | Quét docx 150k đoạn + 150 bảng | 0,33-0,56 giây | managed 90-125 MB | 15.750 |
  | Xuất + kiểm chứng docx | 1,4-1,5 giây | managed 124 MB | 0 còn sót |
  | Quét xls 65.536 × 4 | 1,1-2,2 giây | WS 270-340 MB | 8.739 |
  | Xuất + kiểm chứng xls | 2,6-3,8 giây | WS 295-355 MB | 0 còn sót |
  | Màn Duyệt nạp 100k phát hiện | 0,57-0,65 giây | managed 159 MB | mỗi thao tác < 100 ms |

- **Ngưỡng test:** quét xlsx giữ NFR (60 giây, 2 GB) + chặn thụt lùi 12 giây / 1 GB; còn lại ≈ 1,5× lần chậm nhất (xuất xlsx 24 giây, docx 2/3 giây, xls 4/6 giây, WS 1 GB); Duyệt nạp 1 giây / 250 MB.
- **Đợt 2 (tối ưu): bỏ qua** - không kịch bản nào vượt ngưỡng. Điểm có thể tăng tốc ghi ở progress "Đề xuất cải tiến".
- **Đóng gói:** `publish\Veil.exe` 73,9 MB, publish ~45 giây; khởi động ấm ~0,9 giây tới cửa sổ, ~2 giây tới khi cây UI đọc được.
- **Lệch plan:** bộ ghi BIFF8 tối thiểu trong test để sinh .xls (repo không có thư viện ghi xls); `IncludeSourceRevisionInInformationalVersion=false` để ProductVersion không kèm hash; profile bỏ .pdb (SkiaSharp/HarfBuzz ~100 MB); icon dùng accent hổ phách `#E08A3C` thay cho màu mặc định xanh ngọc trong `logo-b.svg` (khớp logo trong app); hộp Giấy phép rộng 1040 px.
- **Commit:** `9ed96b5`, `1b96405`, `369bfba`, `25adfdb`, `81add4c` (+ `17cc711` sửa ToggleSwitch/cửa sổ phóng to theo yêu cầu người dùng).
