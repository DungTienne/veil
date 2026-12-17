# Veil (repo GitHub: `veil` - https://github.com/DungTienne/veil; thư mục local vẫn là `clean-private-data`)

Desktop app chạy offline giúp phát hiện và xóa/che dữ liệu cá nhân nhạy cảm (16 loại có sẵn: SĐT, email, CCCD/CMND, hộ chiếu, STK, số thẻ, MST, ngày sinh, biển số, IP/MAC, khóa/mật khẩu...; cộng quy tắc tự đặt) trong file Word/Excel. Phase 2: so sánh khác biệt 2 file.

> Dự án được quản lý theo quy trình **project-lifecycle**. Tài liệu trong `docs/` là nguồn sự thật. Mỗi phiên mới không nhớ gì về phiên trước, nên hãy đọc tài liệu trước khi làm.

## Bắt đầu mỗi phiên
1. Đọc `docs/progress.md` để biết giai đoạn hiện tại, việc đang dở và bước tiếp theo.
2. Đọc các tài liệu liên quan tới việc sắp làm (bản đồ bên dưới).
3. Tóm tắt ngắn cho người dùng biết mình đang ở đâu rồi mới bắt đầu.

## Quy tắc bắt buộc
- **Nguyên tắc sản phẩm:** file gốc của người dùng KHÔNG BAO GIỜ bị sửa, mọi thay đổi chỉ ghi ra file mới. App chạy offline, không gửi nội dung file ra ngoài, log/cache không chứa giá trị nhạy cảm gốc.
- **Không tự ý thay đổi** tech stack, kiến trúc, cấu trúc thư mục, conventions, design tokens hay phạm vi chức năng đã chốt. Nếu thấy cần đổi hoặc yêu cầu mâu thuẫn với tài liệu: dừng lại, giải thích ảnh hưởng, hỏi người dùng. Nếu được đồng ý thì ghi ADR vào `docs/decisions.md`, cập nhật tài liệu, rồi mới sửa code.
- **Test: KHÔNG BAO GIỜ chạy toàn bộ test.** Chỉ test những gì mới, có thay đổi, hoặc liên quan tới phần vừa làm (lọc bằng `--filter-namespace/--filter-class/--filter-method`; xem `docs/conventions.md` §6). Áp dụng cả cho sub-agent và smoke test giao diện.
- Code theo đúng `docs/conventions.md` và theo pattern của code hiện có. Tên + comment tiếng Anh; chuỗi UI tiếng Việt trong `Strings.resx`.
- Git: commit thẳng vào `main`, Conventional Commits tiếng Anh, **không** thêm `Co-Authored-By`/attribution. Trước commit: build 0 warning, `dotnet format --verify-no-changes`, test **phần liên quan** pass.
- Mỗi phần việc ở giai đoạn 5: vào **Plan mode** trước khi sửa code, hỏi người dùng mọi quyết định nghiệp vụ (không tự quyết), chia plan thành task/đợt, chờ duyệt, lưu plan vào `docs/plans/NN-ten-phan-viec.md`, rồi giao sub-agent triển khai. Mặc định tuần tự; **chỉ chạy song song khi người dùng đồng ý**.
- Chọn model cho sub-agent: research/phân tích → nhẹ (Haiku); triển khai → tầm trung (Sonnet); brainstorm, nghiệp vụ, lập plan → phiên chính (model hiện tại/mạnh).
- Làm xong một phần việc thì **cập nhật tài liệu** (progress, mục `[Unreleased]` của `CHANGELOG.md`, và architecture/requirements/decisions/ui-design nếu bị ảnh hưởng). Tài liệu chưa cập nhật thì chưa tính là xong.
- **Ra bản mới** (khi người dùng yêu cầu; ADR-016): (1) đề xuất số SemVer + nháp mục CHANGELOG từ `[Unreleased]` và `git log <tag trước>..HEAD` → chờ người dùng duyệt; (2) sửa `<Version>` trong `src/Veil.App/Veil.App.csproj`, chuyển `[Unreleased]` thành `## [X.Y.Z] - ngày`; (3) build 0 warning + format; (4) commit `chore(release): vX.Y.Z`, tag `vX.Y.Z`, push commit + tag (hỏi trước khi push); (5) workflow `.github/workflows/release.yml` tự test toàn bộ, đóng gói, tạo **Release nháp** - nhắc người dùng tải thử exe rồi bấm Publish trên GitHub.
- Trước khi kết thúc phiên, cập nhật "Nhật ký phiên" trong `docs/progress.md`, kèm bước tiếp theo cụ thể.

## Trạng thái giai đoạn
| Giai đoạn | Trạng thái |
|---|---|
| 1. Yêu cầu & nghiệp vụ | Đã chốt (2026-12-11) |
| 2. Kiến trúc & tech stack | Đã chốt (2026-12-11) |
| 3. Conventions | Đã chốt (2026-12-11) |
| 4. Giao diện mẫu | Đã chốt (2026-12-11) |
| 5. Code | Đang làm |

## Tech stack đã chốt
.NET 10 LTS (C# 14) · Avalonia 12.2.x + Fluent theme · CommunityToolkit.Mvvm 8.4.x · DocumentFormat.OpenXml 3.5.x (chỉ sửa node chữ, đọc streaming) · ExcelDataReader 3.9.x (.xls → xlsx) · Microsoft.Extensions.Hosting (DI/logging) · JSON cho settings/profile (không DB) · xUnit v3 · publish self-contained single-file win-x64 portable. Kiến trúc: `Core` (không phụ thuộc UI) + `App` (Avalonia MVVM); mở rộng qua `IDocumentHandler` / `IDetector` / `IRedactionStrategy`. Chi tiết: `docs/architecture.md`, ADR-001..007.

## Skills cho stack
Cài trong `.claude/skills/` (lệnh cài lại: `docs/architecture.md` mục Skills). Khi skill mâu thuẫn với `docs/conventions.md`, làm theo conventions.
- Code ViewModel/View Avalonia: dùng skill `desktop-mvvm` (xem `references/avalonia.md`).
- Code Core (quét, regex, I/O file lớn) và review hiệu năng: dùng skill `analyzing-dotnet-performance`.
- Viết test: dùng skill `csharp-xunit`.
- Test giao diện app đang chạy: dùng skill `agent-desktop` + `agent-desktop-windows` (CLI `agent-desktop`, cài global qua npm). Chỉ chạy headless.
- Không dùng agent-browser (app không phải web).

## Lệnh thường dùng
Chạy ở thư mục gốc repo (PowerShell). Trước mỗi commit phải pass 3 lệnh đầu.
- Build (0 warning): `dotnet build Veil.slnx`
- Format: `dotnet format Veil.slnx --verify-no-changes` (sửa tự động: bỏ `--verify-no-changes`)
- Test (Microsoft Testing Platform) - **không bao giờ chạy toàn bộ**, chỉ phần mới/thay đổi/liên quan: `dotnet test --project tests/Veil.Core.Tests --filter-namespace "<ns>"` (hoặc `--filter-class`, `--filter-method`); ViewModel: `dotnet test --project tests/Veil.App.Tests --filter-namespace "<ns>"`
- Độ phủ (phạm vi liên quan): thêm `--coverlet --coverlet-output-format cobertura --coverlet-include "[Veil.Core]<ns>.*" --coverlet-threshold 80`
- Test hiệu năng (chỉ khi sửa đường quét/xuất/màn Duyệt): `$env:VEIL_PERF='1'; dotnet test --project tests/Veil.Core.Tests -c Release --filter-namespace "Veil.Core.Tests.Performance"` (tương tự `Veil.App.Tests.Performance`)
- Đóng gói portable: `.\publish.ps1` → `publish\Veil.exe` (self-contained single-file, ReadyToRun, nén; ADR-005, ADR-015)
- Smoke test không đụng dữ liệu thật: đặt `$env:VEIL_DATA_DIR` = thư mục tạm (ADR-014)
- Chạy app: `dotnet run --project src/Veil.App` · kiểm tra UI: `agent-desktop snapshot --app Veil -i` (headless)

## Bản đồ tài liệu
- `docs/requirements.md`: nghiệp vụ, chức năng (mã Fxx), yêu cầu phi chức năng
- `docs/architecture.md`: kiến trúc, cấu trúc thư mục, data model, API, biến môi trường
- `docs/conventions.md`: quy ước code (có ví dụ)
- `docs/ui-design.md` + `mockups/`: màn hình, design tokens, mockup HTML
- `docs/progress.md`: backlog, đã xong, nhật ký phiên
- `docs/decisions.md`: nhật ký quyết định (ADR)
- `docs/plans/`: plan đã duyệt của từng phần việc giai đoạn 5
