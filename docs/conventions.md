# Conventions

> Trạng thái: **Đã chốt (2026-12-11)**
> Viết bằng ví dụ cụ thể. Khi phân vân, làm theo pattern của code hiện có. Mặc định theo chuẩn cộng đồng .NET. Các điểm lựa chọn đã được người dùng trả lời 2026-12-11.

## 1. Đặt tên
| Đối tượng | Quy ước | Ví dụ đúng | Ví dụ sai |
|---|---|---|---|
| Namespace | `Veil.<Project>.<Folder>`, file-scoped | `namespace Veil.Core.Detection;` | `namespace Core { ... }` |
| File | 1 type public / file, tên file = tên type | `PhoneDetector.cs` | `Detectors.cs` chứa 5 class |
| Class / record / enum | PascalCase, danh từ | `CitizenIdDetector`, `FindingKind` | `citizenIdDetector`, `CCCDDetector` |
| Interface | Tiền tố `I` | `IDocumentHandler` | `DocumentHandlerInterface` |
| Method | PascalCase, động từ; async có hậu tố `Async` | `ExtractAsync`, `ApplyEdits` | `extract`, `DoExtract2` |
| Property | PascalCase | `Confidence` | `confidence` |
| Field private | `_camelCase` | `_pseudonymMap` | `m_map`, `pseudonymMap` |
| Biến cục bộ / tham số | camelCase, đầy đủ nghĩa | `segmentText`, `cancellationToken` | `s`, `ct2` (trừ `ct` cho CancellationToken) |
| Hằng | PascalCase | `MaxParallelFiles` | `MAX_PARALLEL_FILES` |
| View / ViewModel | `<Tên>View.axaml` + `<Tên>ViewModel.cs` | `ReviewView.axaml`, `ReviewViewModel` | `ReviewWindowVM` |
| Key resource UI | `<Màn hình>_<Phần tử>_<Loại>` | `Review_ApproveAll_Button` | `btn1`, `"Duyệt tất cả"` viết cứng trong XAML |
| Test class / method | `<Type>Tests`, `Method_Scenario_Expected` | `PhoneDetectorTests.Detect_PhoneWithDots_ReturnsFinding` | `Test1` |
| Thuật ngữ nghiệp vụ | Dùng tiếng Anh thống nhất theo bảng dưới | | |

**Bảng thuật ngữ** (dùng đúng tên này trong code):
| Nghiệp vụ | Tên trong code |
|---|---|
| SĐT | `Phone` |
| Email | `Email` |
| CCCD / CMND | `CitizenId` / `LegacyId` |
| Kết quả phát hiện | `Finding` |
| Quy tắc / bộ quy tắc | `Rule` / `Profile` |
| Ngoại lệ (whitelist) | `Allowlist` |
| Cách xử lý | `RedactionStrategy` (Remove, MaskAll, MaskPartial, Label, Pseudonym, Fake) |
| Mã giả | `Pseudonym` |
| Lô xử lý | `Job` |
| Làm sạch / file sạch | `Clean` / `_cleaned` |

## 2. Tổ chức code
- Theo cấu trúc thư mục trong `architecture.md` mục 3.
- **Logic nghiệp vụ chỉ nằm trong `Core`.** `Core` không tham chiếu Avalonia, không dùng `Dispatcher`, không hiện dialog.
- ViewModel chỉ điều phối: gọi service Core, giữ trạng thái màn hình. Không chứa regex, không đọc/ghi file trực tiếp.
- Code-behind (`*.axaml.cs`) chỉ cho việc thuần giao diện (focus, animation). Không chứa logic.
- Dịch vụ nền tảng (chọn file, clipboard) lấy qua interface do App cài đặt (`IFilePickerService`...), dùng `TopLevel.StorageProvider` bên trong - theo skill `desktop-mvvm`.
- DI qua Generic Host; không `new` service trong ViewModel.
- Mặc định `sealed` cho class không thiết kế để kế thừa; ưu tiên `record` cho model bất biến (`Finding`, `Location`).

``csharp
// ĐÚNG: detector trong Core, regex sinh lúc biên dịch, không phụ thuộc UI
public sealed partial class PhoneDetector : IDetector
{
    [GeneratedRegex(@"(?<!\d)(?:\+?84|0)(?:3|5|7|8|9)\d(?:[\s.\-]?\d){7}(?!\d)")]
    private static partial Regex MobilePattern();

    public IEnumerable<Finding> Detect(TextSegment segment) { ... }
}

// SAI: regex trong ViewModel, tạo Regex mới mỗi lần gọi
public partial class ReviewViewModel
{
    void Scan(string text) => new Regex(@"0\d{9}").Matches(text);
}
``

## 3. Format & lint
- `.editorconfig` ở gốc repo (chuẩn .NET + quy tắc ở mục 1); kiểm tra bằng `dotnet format --verify-no-changes`.
- `Directory.Build.props`: `<Nullable>enable</Nullable>`, `<ImplicitUsings>enable</ImplicitUsings>`, `<AnalysisLevel>latest-recommended</AnalysisLevel>`, `<EnforceCodeStyleInBuild>true</EnforceCodeStyleInBuild>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>` (đã chốt).
- Avalonia: compiled bindings (mặc định Avalonia 12), mọi View/DataTemplate có `x:DataType`.
- Indent 4 space (C#), 2 space (XAML/JSON/XML); UTF-8; xuống dòng CRLF (Windows) - cố định bằng `.gitattributes`.
- Lệnh kiểm tra trước khi coi một phần việc là xong: `dotnet build` (0 warning) → `dotnet format --verify-no-changes` → `dotnet test` **chỉ phần liên quan** (xem §6 "Phạm vi chạy test").

## 4. Xử lý lỗi & logging
- **Lỗi dự kiến** (file có mật khẩu, file đang mở bởi app khác, định dạng hỏng, không đủ quyền ghi thư mục đích): trả về kết quả có mã lỗi, không ném exception ra UI.
  ``csharp
  public sealed record FileResult(string FilePath, FileStatus Status, FileErrorCode? Error = null);
  public enum FileErrorCode { PasswordProtected, Locked, Corrupted, UnsupportedFormat, OutputNotWritable, Cancelled }
  ``
- **Lỗi lập trình / bất ngờ**: để exception nổi lên, bắt ở ranh giới (BatchRunner cho từng file, App cho toàn cục), log và hiện thông báo thân thiện. 1 file lỗi không dừng cả lô.
- Kiểm tra tham số public: `ArgumentNullException.ThrowIfNull(x)`.
- Thao tác dài nhận `CancellationToken` và báo tiến độ qua `IProgress<T>`; Core dùng `ConfigureAwait(false)`; không `async void` (trừ event handler).
- **Logging** qua `ILogger<T>`, structured. Mức: `Information` cho sự kiện (bắt đầu/kết thúc file, số lượng phát hiện), `Warning` cho lỗi dự kiến, `Error` cho exception.
- **TUYỆT ĐỐI không log nội dung**: giá trị phát hiện, đoạn văn bản, giá trị ô. Được log: tên file, sheet, số lượng, mã lỗi, thời gian.
  ``csharp
  _logger.LogInformation("Scanned {File}: {Count} findings", fileName, findings.Count);   // ĐÚNG
  _logger.LogDebug("Found phone {Value} at {Cell}", finding.Value, cell);                 // SAI - lộ dữ liệu
  ``
- `Finding.ToString()` phải che giá trị (tránh lộ qua log/debug vô tình).

## 5. API
Không có API mạng. Hợp đồng giữa App và Core là các interface trong `Core` (xem `architecture.md` mục 2). Đổi chữ ký interface public của Core = thay đổi kiến trúc → cập nhật `architecture.md`.

## 6. Test
- **Công cụ:** xunit.v3 chạy trên **Microsoft Testing Platform** (bật trong `global.json`; .NET 10 không còn chạy xunit.v3 qua VSTest), project `tests/Veil.Core.Tests` (cấu trúc thư mục giống `Core`). Dùng skill `csharp-xunit`.
- **Phạm vi chạy test (quy tắc người dùng 2026-12-11): KHÔNG BAO GIỜ chạy toàn bộ test.** Chỉ chạy test của code **mới**, **vừa thay đổi**, hoặc **có liên quan** (code gọi tới / bị gọi bởi phần vừa sửa, dùng chung model/interface vừa đổi). Lọc bằng tùy chọn xunit.v3 trên Microsoft Testing Platform:
  ```powershell
  dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Detection"
  dotnet test --project tests/Veil.Core.Tests --filter-class "Veil.Core.Tests.Detection.PhoneDetectorTests" "Veil.Core.Tests.Redaction.PseudonymMapTests"
  dotnet test --project tests/Veil.Core.Tests --filter-method "*Detect_PhoneWithDots*"
  dotnet test --project tests/Veil.App.Tests --filter-namespace "Veil.App.Tests.ViewModels"   # ViewModel (ADR-013)
  ```
  Ngoại lệ duy nhất: workflow phát hành trên GitHub Actions (ADR-016) chạy toàn bộ test khi push tag `v*`; Claude/sub-agent không tự chạy toàn bộ test trên máy.
  Khi sửa interface/model dùng chung, xác định các class phụ thuộc rồi chạy test của chúng (không chạy cả solution). Plan mỗi phần việc ghi rõ phạm vi test sẽ chạy. Build và `dotnet format` vẫn chạy cho cả solution (đó là kiểm tra biên dịch/định dạng, không phải test).- **Bắt buộc test cho:**
  - Mỗi detector: `[Theory]` với bảng ca **đúng** (phải bắt) và ca **dễ nhầm** (không được bắt: mã đơn hàng, số tiền, ngày tháng...).
  - Mỗi handler: round-trip với file mẫu → file xuất mở được, **chỉ** các chuỗi đã duyệt bị đổi, phần còn lại giữ nguyên.
  - **File gốc không đổi**: so hash SHA-256 file nguồn trước/sau `Apply` (mọi handler).
  - Mỗi redaction strategy; mã giả nhất quán và lặp lại được.
  - Log/báo cáo không chứa giá trị gốc.
- **Dữ liệu test:** `tests/TestFiles/`, chỉ dữ liệu **giả** (không bao giờ commit dữ liệu thật). File lớn cho test hiệu năng được sinh bằng code, không commit.
- **Test hiệu năng** (plan 20): namespace `Veil.Core.Tests.Performance` và `Veil.App.Tests.Performance`, attribute `[PerfFact]` - tự bỏ qua trừ khi `VEIL_PERF=1`. Chạy ở Release, chỉ khi sửa đường quét/xuất/màn Duyệt hoặc trước khi phát hành: `$env:VEIL_PERF='1'; dotnet test --project tests/Veil.Core.Tests -c Release --filter-namespace "Veil.Core.Tests.Performance"`. Số đo ghi vào `%TEMP%\veil-perf.log` (đổi bằng `VEIL_PERF_LOG`), chỉ có số lượng/kích thước. Ngưỡng ≈ 1,5× số đo, không vượt NFR.
- **Độ bao phủ** (đã chốt): code Core mới/thay đổi ≥ 80% dòng, đo bằng coverlet.MTP **trên phạm vi liên quan**, vd. `dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Detection" --coverlet --coverlet-output-format cobertura --coverlet-include "[Veil.Core]Veil.Core.Detection.*" --coverlet-threshold 80` (báo cáo ở `TestResults/`); ViewModel test logic quan trọng; App (View) không unit test.
- **Kiểm tra giao diện:** sau mỗi phần việc có UI, chạy app và smoke test **chỉ màn hình/luồng vừa làm hoặc bị ảnh hưởng** bằng `agent-desktop` (headless). Control tương tác phải có `AutomationProperties.Name` (lấy từ resource):
  ``xml
  <Button Content="{x:Static res:Strings.Review_ApproveAll_Button}"
          AutomationProperties.Name="{x:Static res:Strings.Review_ApproveAll_Button}"
          Command="{Binding ApproveAllCommand}" />
  ``

## 7. Git
- Repo khởi tạo (`git init`) ở phần việc đầu tiên của Giai đoạn 5, nhánh `main`.
- **Commit thẳng vào `main`** (người dùng chọn 2026-12-11), không dùng nhánh feature/PR. Mỗi commit phải build + test pass. Remote `origin` = `https://github.com/DungTienne/veil` (2026-12-14); chỉ push khi người dùng đồng ý.
- **Phiên bản & phát hành** (ADR-016): SemVer, nguồn duy nhất là `<Version>` trong `src/Veil.App/Veil.App.csproj`; tag `vX.Y.Z` khớp phiên bản; commit ra bản `chore(release): vX.Y.Z`. Mỗi phần việc xong ghi vào mục `## [Unreleased]` của `CHANGELOG.md` (tiếng Việt, cho người dùng cuối, nhóm Thêm / Thay đổi / Sửa / Gỡ bỏ, không tên class).
- Commit message: Conventional Commits - `feat(core): add phone detector`, `fix(xlsx): keep shared strings used by other cells`, `test: ...`, `docs: ...`, `chore: ...`. Commit message **tiếng Anh**.
- `.gitignore` chuẩn .NET (`bin/`, `obj/`, `*.user`, `publish/`, `TestResults/`).

## 8. Comment & ngôn ngữ
- Tên trong code (biến, hàm, class): **tiếng Anh**, theo bảng thuật ngữ mục 1.
- Comment: **tiếng Anh** (người dùng chọn 2026-12-11), giải thích *vì sao*, không lặp lại *cái gì*. XML doc `///` cho interface và type public của Core.
- Chuỗi hiển thị cho người dùng: **tiếng Việt**, chỉ đặt trong `Resources/Strings.resx` (sẵn sàng thêm `Strings.en.resx` sau).
- Comment bắt buộc ở chỗ có quy tắc nghiệp vụ không hiển nhiên, vd.:
  ``csharp
  // CCCD: first 3 digits = province code 001-096; 4th digit encodes gender + birth century.
  ``

## 9. Khác
- **Nguyên tắc file gốc:** mọi code mở file nguồn dùng `FileAccess.Read, FileShare.Read`. Ghi ra file tạm rồi `File.Move` sang tên đích. Không có code path nào ghi vào đường dẫn nguồn.
- **Hiệu năng (Core):** regex dùng `[GeneratedRegex]`; tránh LINQ/cấp phát trong vòng lặp nóng (theo từng ô/đoạn); dùng `ReadOnlySpan<char>`/`StringBuilder` khi phù hợp; đọc sheet bằng `OpenXmlReader`. Review bằng skill `analyzing-dotnet-performance` cho phần quét.
- **Thêm package:** chỉ qua `Directory.Packages.props`, ghi vào `architecture.md` mục "Thư viện phụ".

- **Không** thêm trailer `Co-Authored-By` hay bất kỳ attribution nào của Claude vào commit (đã cấu hình global: `attribution.commit = ""`, `sessionUrl = false`).
