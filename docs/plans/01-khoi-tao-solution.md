# Plan 01: Khởi tạo solution Veil

> Trạng thái: Đã duyệt (2026-12-11)
> Backlog: #1 · Chức năng: - (nền tảng) · Mockup: -
> Chế độ chạy: Tuần tự

## Context
Dự án **Veil** (thư mục `D:\Projects\clean-private-data`) đã chốt xong 4 giai đoạn tài liệu: requirements, architecture, conventions, ui-design. Hiện chưa có dòng code nào và chưa có git. Phần việc #1 dựng bộ khung để mọi phần việc sau chỉ việc thêm code:
- Solution .NET 10 với 3 project.
- Cấu hình lint/format được áp ngay lúc build.
- Phiên bản package khóa tập trung.
- Một cửa sổ Avalonia trống chạy được.
- Test chạy được.
- Commit đầu tiên lên `main`.

## 1. Mục tiêu
Sau phần này, các lệnh `dotnet build` (0 warning), `dotnet format --verify-no-changes` và `dotnet test` đều pass. `dotnet run --project src/Veil.App` mở được cửa sổ trống tên "Veil", theme theo hệ thống. Repo git có commit đầu tiên chứa toàn bộ tài liệu, mockup và khung code.

## 2. Bối cảnh đã phân tích
- Repo chưa có code. Máy dev có .NET SDK 10.0.403 và git 2.55. Chưa cài template Avalonia, nên viết tay project App (không cài template global).
- Git global đã có user.name/email, chưa đặt defaultBranch → dùng `git init -b main`. `core.autocrlf` chưa đặt → dùng `.gitattributes` để cố định line ending.
- Phiên bản NuGet tra ngày 2026-12-11 (`dotnet package search --exact-match`):

| Package | Phiên bản |
|---|---|
| Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent | 12.2.1 |
| CommunityToolkit.Mvvm | 8.4.2 |
| Microsoft.Extensions.Hosting | 10.0.16 (giữ dòng 10 theo .NET 10; không dùng 11.x) |
| DocumentFormat.OpenXml | 3.5.1 |
| ExcelDataReader | 3.9.0 |
| xunit.v3 | 4.0.4 (nếu không chạy được với VSTest thì lùi về 3.2.2 và ghi lại) |
| xunit.runner.visualstudio | 4.0.2 |
| Microsoft.NET.Test.Sdk | 18.13.0 |
| coverlet.collector | 10.1.1 |

- Skill dùng: `desktop-mvvm` (cấu trúc App Avalonia 12, compiled bindings), `csharp-xunit` (project test).

## 3. Quyết định nghiệp vụ (người dùng đã trả lời)
| # | Câu hỏi | Người dùng chọn | Ngày |
|---|---|---|---|
| 1 | Tên trong code: `Veil.*` hay `CleanPrivateData.*` | **`Veil.*`**: Veil.slnx, Veil.Core, Veil.App (→ Veil.exe), Veil.Core.Tests; namespace `Veil.Core.Detection`... Thư mục repo giữ nguyên. Ghi ADR-010. | 2026-12-11 |

## 4. Quyết định kỹ thuật (trong khuôn khổ conventions)
- `global.json` ghim SDK `10.0.400` với `rollForward: latestFeature`.
- `Directory.Build.props`:
  - `net10.0`, `Nullable`, `ImplicitUsings`, `LangVersion 14`.
  - `AnalysisLevel latest-recommended`, `EnforceCodeStyleInBuild`, `TreatWarningsAsErrors`, `Deterministic`.
- `Directory.Packages.props` (CPM) khai báo **toàn bộ** phiên bản đã chốt ở bảng trên. Project chỉ tham chiếu những gì đang dùng:
  - Core: chưa có package nào.
  - App: Avalonia.\*, CommunityToolkit.Mvvm.
  - Tests: xunit.v3 và các package đi kèm.
- `Veil.Core` khai báo `InternalsVisibleTo Veil.Core.Tests`.
- App ở mức tối thiểu: `Program.cs` (`BuildAvaloniaApp`), `App.axaml` (FluentTheme, `RequestedThemeVariant="Default"` để theo hệ thống), `MainWindow.axaml` (title "Veil", kích thước tối thiểu 1200×760, nội dung trống), `app.manifest` (khai báo DPI awareness, chạy với quyền người dùng thường, không cần admin).
- **Để lại cho #7:** Generic Host/DI, font, icon, design tokens, rail điều hướng.
- Test: 1 smoke test kiểm tra assembly Core nạp được, để đảm bảo `dotnet test` có ít nhất 1 test. Sẽ xóa ở #2 khi có test thật.
- `.editorconfig`:
  - Mã hóa UTF-8, line ending CRLF.
  - C# thụt 4 space, XAML/JSON/XML/props thụt 2 space.
  - Quy tắc đặt tên theo `conventions.md` §1: field private `_camelCase`, interface tiền tố `I`, hằng PascalCase, method async có hậu tố `Async`.
  - Bắt buộc file-scoped namespace.
  - Mức `warning`, để vi phạm làm hỏng build.
- `.gitattributes`: `* text=auto eol=crlf`; đánh dấu binary cho `*.ttf *.png *.ico *.docx *.xlsx *.xls`.
- `.gitignore`: bin/, obj/, .vs/, \*.user, publish/, TestResults/, coverage\*.
- Commit đầu tiên chứa tài liệu (`CLAUDE.md`, `docs/`), mockup, `.claude/skills/` (skill cài trong dự án) và khung code. Message: `chore: initialize Veil solution and project docs`, **không** có Co-Authored-By.

## 5. Task

### Đợt 1: cập nhật tài liệu cho tên Veil.\* (phiên chính làm ngay sau khi duyệt)
- [ ] **T1 - Lưu plan và cập nhật tài liệu**
  - Việc:
    - Lưu plan này vào `docs/plans/01-khoi-tao-solution.md`.
    - Ghi ADR-010 (tên code `Veil.*`) vào `docs/decisions.md`.
    - Cập nhật `docs/architecture.md`: cấu trúc thư mục với tên Veil.\*, phiên bản chính xác.
    - Cập nhật `docs/conventions.md`: ví dụ namespace `Veil.Core.Detection`.
    - Ghi quyết định vào `docs/requirements.md` (mục câu hỏi đã trả lời).
  - Xong khi: tài liệu không còn chỗ nào dùng `CleanPrivateData.` cho tên code.

### Đợt 2: dựng khung (sub-agent Sonnet, tuần tự)
- [ ] **T2 - Cấu hình gốc repo**
  - File tạo: `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, `.gitattributes`, `.gitignore`, `Veil.slnx`.
  - Phụ thuộc: T1.
  - Xong khi: `dotnet restore` chạy được.
- [ ] **T3 - Project Veil.Core và Veil.Core.Tests**
  - File tạo: `src/Veil.Core/Veil.Core.csproj`, `tests/Veil.Core.Tests/Veil.Core.Tests.csproj`, `tests/Veil.Core.Tests/AssemblySmokeTests.cs`, `tests/TestFiles/.gitkeep`.
  - Phụ thuộc: T2.
  - Test: `dotnet test` → 1 test pass. Nếu xunit.v3 4.0.4 không được VSTest nhận diện thì lùi về 3.2.2 và báo lại.
  - Xong khi: test pass, 0 warning.
- [ ] **T4 - Project Veil.App (cửa sổ trống)**
  - File tạo: `src/Veil.App/Veil.App.csproj` (`AssemblyName` Veil, `OutputType` WinExe), `Program.cs`, `App.axaml(.cs)`, `MainWindow.axaml(.cs)`, `app.manifest`.
  - Phụ thuộc: T2.
  - Xong khi: `dotnet build` 0 warning; `dotnet run` mở cửa sổ "Veil".
- [ ] **T5 - Kiểm tra toàn bộ và commit đầu tiên**
  - Việc:
    - Chạy `dotnet build`, `dotnet format --verify-no-changes`, `dotnet test`.
    - `git init -b main`, `git add -A`, commit.
  - Phụ thuộc: T3, T4.
  - Xong khi: cả 3 lệnh pass; `git log` có 1 commit đúng message, không có trailer Co-Authored-By; `git status` sạch.

Quy tắc cho sub-agent:
- Chỉ tạo/sửa các file liệt kê ở trên.
- Không thêm package ngoài bảng phiên bản.
- Không đổi điều đã chốt.
- Gặp lỗi cần đổi phiên bản hoặc cấu hình ngoài plan thì dừng và báo lại.

## 6. Kiểm tra cuối (phiên chính)
- Lệnh: `dotnet build Veil.slnx` (0 warning, 0 error) → `dotnet format Veil.slnx --verify-no-changes` → `dotnet test Veil.slnx`.
- Kiểm tra quy tắc có hiệu lực: thử tạm một field private đặt tên sai quy ước, kiểm tra build báo lỗi, rồi hoàn tác.
- Giao diện: chạy `dotnet run --project src/Veil.App` ở chế độ nền. Dùng `agent-desktop snapshot --app Veil` (headless) để xác nhận có cửa sổ tên "Veil", rồi đóng bằng `agent-desktop close-app Veil`.
- Git: `git log --format=%B -1` không chứa "Co-Authored-By"; `.gitattributes` có hiệu lực.
- Tài liệu cần cập nhật khi xong:
  - `docs/progress.md`: #1 Đã xong, nhật ký phiên, bước tiếp theo là #2.
  - `docs/architecture.md`: phiên bản chính xác, mục "Lệnh thường dùng".
  - `CLAUDE.md`: mục "Lệnh thường dùng" (build, format, test, run).
  - `docs/plans/01-khoi-tao-solution.md`: trạng thái Đã xong.

## 7. Thay đổi so với lúc duyệt
- `global.json` thêm `"test": { "runner": "Microsoft.Testing.Platform" }`: SDK .NET 10 không chạy xunit.v3 qua VSTest nữa (lỗi "Testing with VSTest target is no longer supported"). Giữ xunit.v3 4.0.4.
- Vì vậy bỏ `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk` (chỉ dành cho VSTest) và thay `coverlet.collector` bằng `coverlet.MTP` 10.1.1 (cùng họ coverlet, MIT) để đo độ phủ được; đã chạy thử `--coverlet` ra báo cáo cobertura.
- `.editorconfig`: tắt CA1707 chỉ cho `tests/**/*.cs` (tên test `Method_Scenario_Expected` bắt buộc có `_`); bật rõ `IDE1006` (đặt tên) và `IDE0161` (file-scoped namespace) ở mức warning vì nếu không `dotnet build` không bắt lỗi đặt tên.
- T5 (commit) do phiên chính làm sau khi kiểm tra lại, không giao sub-agent.
