# Plan 07: App shell (Generic Host, theme, design tokens, font, icon, rail, Strings.resx)

> Trạng thái: Đã xong (2026-12-11)
> Backlog: #7 · Chức năng: - · Mockup: `mockups/shell.js`, `mockups/styles.css`, `mockups/icons.js`, `mockups/brand/logo-b.svg`
> Chế độ chạy: Tuần tự

## Context
`Veil.App` mới chỉ có một cửa sổ trống (`src/Veil.App/App.axaml`, `MainWindow.axaml`, `Program.cs`). Trước khi làm màn Dán văn bản (#8, mốc dùng thử sớm) và các màn khác, cần dựng khung app dùng chung:
- DI/logging qua Generic Host.
- Theme sáng/tối theo hệ thống, với design tokens giống mockup.
- Font Be Vietnam Pro nhúng trong app, icon Fluent.
- Title bar + rail điều hướng kiểu Microsoft Store, vùng nội dung.
- Chuỗi giao diện trong `Strings.resx`.

Các màn lúc này chỉ là trang giữ chỗ.

## 1. Mục tiêu
- Mở app: cửa sổ ≥ 1200×760, title bar 48px (logo + "Veil"), rail 76px (Làm sạch file, Dán văn bản, Quy tắc; Cài đặt ở đáy; "So sánh" có sẵn nhưng ẩn), vùng nội dung bo góc 8px trên-trái, viền 1px. Bấm mục rail thì đổi trang.
- Theme tự theo Windows (sáng/tối), màu và chữ khớp `mockups/styles.css`.
- Khung sẵn sàng cho #8: thêm một màn chỉ cần thêm ViewModel + View + đăng ký DI.

## 2. Quyết định (người dùng trả lời 2026-12-11)
| # | Câu hỏi | Người dùng chọn |
|---|---|---|
| 1 | Title bar | **Tự vẽ, nền Mica** như mockup. Nội dung tràn lên title bar, nút cửa sổ vẫn là nút chuẩn Windows. Windows 10 dùng nền màu đặc `--bg-base` |
| 2 | Log ra file | **Thêm Serilog** → ADR-012, thêm package qua `Directory.Packages.props`, ghi vào `architecture.md` mục "Thư viện phụ" |
| 3 | Màn mở đầu | **Làm sạch file** (đúng thiết kế) |

**Đề xuất của mình, chốt khi duyệt plan:**
- **Package:**
  - `Serilog.Extensions.Hosting` **10.0.0**: dòng 10, khớp `Microsoft.Extensions.Hosting` 10.0.16; không dùng 11.x.
  - `Serilog.Sinks.File` **8.0.0**.
  - Cấu hình bằng code, không dùng `Serilog.Settings.Configuration` (dùng reflection, không hợp single-file).
- **Log:**
  - Ghi vào `%LOCALAPPDATA%\Veil\logs\veil-YYYYMMDD.log`, mỗi ngày một file, giữ 7 file, mức tối thiểu `Information`.
  - Ghi lúc app khởi động/thoát và khi có exception chưa bắt (`AppDomain`, `TaskScheduler.UnobservedTaskException`, `Dispatcher.UIThread.UnhandledException`).
  - Exception chỉ ghi loại + stack trace, không ghi message của exception do có thể chứa nội dung.
- **Theme:** chỉ "theo hệ thống" ở phần việc này. Chọn Sáng/Tối trong Cài đặt làm ở #19, có sẵn `IThemeService.SetTheme(ThemeVariant)` để #19 gọi.
- **Màu nhấn:** dùng màu hổ phách của Veil (`#B5560F` / `#E08A3C`), ghi đè màu nhấn của Fluent theme. Không dùng màu nhấn hệ thống.
- **Icon Fluent:** lấy path từ `mockups/icons.js` sang `StreamGeometry` trong `Resources/Icons.axaml`. Chỉ chép icon đang dùng: `broom`, `clipboard_paste`, `options`, `settings`, `branch_compare`, Regular + Filled. Thêm dần ở các phần sau.
- **Logo:** vẽ bằng path XAML từ `logo-b.svg`. Icon `.ico` cho file exe/cửa sổ làm ở #20 (đóng gói).
- **Font:** chép 4 file Be Vietnam Pro + `OFL.txt` từ `mockups/fonts/` vào `src/Veil.App/Assets/Fonts/`, đặt làm font mặc định của app.
- **Test:** chưa tạo project test cho App, vì ViewModel ở phần này chỉ điều hướng. Khi #8 có logic ViewModel đáng test sẽ hỏi lại, vì tạo `tests/Veil.App.Tests` là đổi cấu trúc thư mục.

## 3. Thiết kế (`src/Veil.App/`, theo `docs/architecture.md` §3 và skill `desktop-mvvm` + `references/avalonia.md`)
- **`Program.cs`**:
  - Dựng `Host.CreateApplicationBuilder`: Serilog, đăng ký service + ViewModel + View.
  - Khởi động Avalonia, đưa `IServiceProvider` cho `App`, dừng host khi thoát.
  - Giữ `BuildAvaloniaApp()` public static cho previewer.
  - Font mặc định qua `FontManagerOptions`.
- **`App.axaml(.cs)`**:
  - `RequestedThemeVariant="Default"` (theo hệ thống).
  - Merge `Resources/Tokens.axaml` (ThemeDictionaries Light/Dark: màu `--accent`… `--kind-*`; khoảng cách; bo góc), `Resources/Typography.axaml` (class `Caption/Body/BodyStrong/BodyLarge/Subtitle/Title`), `Resources/Icons.axaml`.
  - Ghi đè resource màu nhấn của FluentTheme theo từng variant.
  - `MainWindow` lấy từ DI.
- **`Views/MainWindow.axaml`** (chuyển từ gốc vào `Views/`):
  - Grid 2 cột (76px, *) × 2 hàng (48px, *).
  - Title bar tự vẽ (kéo cửa sổ được).
  - Rail là `ListBox` (style riêng, mỗi item gồm icon 24 + nhãn 11/14). Mục chọn: nền `--bg-subtle`, chữ semibold, icon Filled màu accent. Không có vạch màu một cạnh.
  - `ContentControl` hiện trang hiện tại qua `ViewLocator`.
  - Mica: `TransparencyLevelHint` Mica → nền đặc dự phòng.
  - API extend client area / decorations: kiểm tra đúng tên trong Avalonia 12 (skill `desktop-mvvm`, `references/avalonia.md`).
- **`ViewModels/`:**
  - `ViewModelBase` (ObservableObject).
  - `MainWindowViewModel`: danh sách `NavItem` (key, nhãn từ resource, icon Regular/Filled, `IsVisible`), `SelectedItem`, `CurrentPage`. Trang tạo qua DI factory, cache một instance mỗi trang để giữ trạng thái khi chuyển qua lại.
  - `CleanFilesViewModel`, `PasteTextViewModel`, `RulesViewModel`, `SettingsViewModel` (giữ chỗ).
- **`Views/`:** 4 View giữ chỗ. Mỗi View có tiêu đề (Title 28/36) + mô tả lấy theo page header của mockup, padding trang 32/40 như `.page`. Không emoji, không chữ "sắp ra mắt".
- **`ViewLocator`:** map ViewModel → View bằng `DataTemplate` có `x:DataType`. Không dùng reflection theo tên, để hợp compiled binding và single-file.
- **`Services/IThemeService` + `ThemeService`:** chỉ bọc `Application.RequestedThemeVariant`.
- **`Resources/Strings.resx`:**
  - Strongly-typed, lớp public `Veil.App.Resources.Strings`. Sinh bằng metadata MSBuild `StronglyTyped*`, nên build được bằng `dotnet build`.
  - Key theo `<Màn hình>_<Phần tử>_<Loại>`, vd. `Shell_Nav_CleanFiles`, `CleanFiles_Title_Text`.
  - Mọi control tương tác có `AutomationProperties.Name` từ resource.
- **Cập nhật tài liệu:**
  - `docs/decisions.md`: ADR-012 Serilog.
  - `docs/architecture.md`: Thư viện phụ, §3 `Veil.App/` (Views, ViewModels, Services, Resources, Assets/Fonts).
  - `docs/ui-design.md` §6: ghi điểm lệch so với mockup nếu có.

## 4. Task
### Đợt 1 (phiên chính, ngay sau khi duyệt)
- [x] **T1**: lưu plan vào `docs/plans/07-app-shell.md`. Ghi ADR-012 vào `docs/decisions.md`, thêm Serilog vào `docs/architecture.md` (Thư viện phụ).

### Đợt 2 (1 sub-agent Sonnet, tuần tự)
- [x] **T2**: package Serilog (`Directory.Packages.props` + csproj), Generic Host + Serilog trong `Program.cs`, bắt exception toàn cục, `App` lấy `MainWindow` từ DI.
- [x] **T3**: `Tokens.axaml` (Light/Dark từ `styles.css`), `Typography.axaml`, ghi đè màu nhấn Fluent, font nhúng.
- [x] **T4**: `Icons.axaml` (path từ `icons.js`), logo path, `Strings.resx` strongly-typed.
- [x] **T5**: `MainWindow` (title bar tự vẽ + Mica, rail, vùng nội dung), `MainWindowViewModel` + `NavItem`, `ViewLocator`, 4 trang giữ chỗ, `IThemeService`.

### Đợt 3 (phiên chính)
- [x] **T6**: review, kiểm tra (mục 5), smoke test UI, cập nhật tài liệu, plan 07, progress, commit `feat(app): add app shell with navigation rail, theme and logging`.

## 5. Kiểm tra
- `dotnet build Veil.slnx` 0 warning; `dotnet format Veil.slnx --verify-no-changes`.
- Không có test Core nào bị ảnh hưởng nên **không chạy test**. Chưa có project test App.
- Smoke test UI headless, chỉ phần mới. Chạy `dotnet run --project src/Veil.App`, rồi `agent-desktop snapshot --app Veil -i`, kiểm tra:
  - Có title "Veil", 4 mục rail hiện, "So sánh" không hiện.
  - Mặc định ở Làm sạch file; bấm từng mục thì tiêu đề trang đổi đúng.
- Kiểm tra log được tạo ở `%LOCALAPPDATA%\Veil\logs\` và không có nội dung nhạy cảm (chỉ có sự kiện khởi động/thoát).
- Chụp ảnh màn hình sáng/tối nếu agent-desktop hỗ trợ, đối chiếu mockup bằng mắt (phiên chính).

## 6. Thay đổi so với lúc duyệt
- **API Avalonia 12** (đã đối chiếu XML doc 12.2.1):
  - `ExtendClientAreaToDecorationsHint` + `ExtendClientAreaTitleBarHeightHint=48`.
  - Vùng kéo: `Chrome.WindowDecorationProperties.ElementRole="TitleBar"`.
  - `Chrome.WindowDrawnDecorations.TitleBarDecorations` bỏ nút Fullscreen.
  - `TransparencyLevelHint="Mica, None"` + `TransparencyBackgroundFallback`.
  - Font: `FontManagerOptions.DefaultFamilyName`.
- **Nút cửa sổ** (thu nhỏ/phóng to/đóng) do Avalonia 12 tự vẽ, không phải nút gốc của Windows. Đã chỉnh kích thước 46×48 như mockup; màu hover/đóng vẫn là mặc định Fluent.
- **Log:** `SafeExceptionEnricher` chỉ ghi loại exception + stack trace, template không có `{Exception}`, nên kể cả thư viện log exception cũng không lộ message. Lỗi chưa bắt trên luồng UI hiện chỉ ghi log rồi để app dừng; khi có dịch vụ dialog thì hiện thông báo thân thiện.
- **Rail:** `ListBox` + `DockPanel`, mục Cài đặt ghim đáy bằng `FooterDockConverter`; icon Regular/Filled là 2 `Path` trong `Viewbox` 20×20, đổi theo `:selected`. Nhãn "Làm sạch file", "Dán văn bản" xuống 2 dòng ở cỡ 11px (khung 64px, mockup cũng cho phép).
- **Logo:** UserControl `LogoMark` (Canvas trong Viewbox) thay vì `DrawingImage`, để dải che theo màu nhấn của theme.
- **Màu nhấn:** ghi đè các resource `SystemAccentColor*` trong `Tokens.axaml` (các sắc Dark1-3/Light1-3 tự suy ra). Path icon có tiền tố `F1` để giữ fill rule nonzero như SVG.
- **ViewLocator:** không có class C#, dùng 4 `DataTemplate DataType=…` trong `App.axaml`. Thêm 2 class chữ `Strong`, `Secondary`. Thêm `<NeutralLanguage>vi</NeutralLanguage>` (CA1824).
- **Kiểm tra:**
  - Đạt: build 0 warning, format sạch, không chạy test (Core không đổi).
  - agent-desktop: rail có 4 mục, "So sánh" ẩn, mặc định ở Làm sạch file, bấm Dán văn bản thì đổi trang đúng.
  - Ảnh chụp theme tối khớp mockup: Mica xuyên qua title bar và rail, mục chọn có nền nhạt + icon hổ phách, font hiển thị đủ dấu.
  - Log chỉ có sự kiện khởi động/thoát.
  - Chưa xem bằng mắt: theme sáng, nền đặc dự phòng trên Windows 10.
