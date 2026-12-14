# Plan 21: Quy trình phát hành tự động (GitHub Actions + CHANGELOG)

## Context
Backlog MVP #1-#20 xong, đã có `publish.ps1` (ADR-015) và repo GitHub `DungTienne/veil`, nhưng chưa có quy trình ra bản: chưa có tag, Release, changelog. Người dùng chọn (2026-12-14): **tự động**, **chưa ký số**, **có CHANGELOG**. Thêm thư mục `.github/` là đổi cấu trúc thư mục → ghi ADR-016 trước khi code. Kết quả: bản đầu tiên `v0.1.0` (MVP) ra được bằng cách push tag.

## 1. Quyết định (người dùng trả lời 2026-12-14)
1. **CI chạy toàn bộ test, chỉ khi phát hành** (trừ test hiệu năng, vốn tự skip khi không có `VEIL_PERF`). Lỗi → không ra bản. Quy tắc "không bao giờ chạy toàn bộ test" vẫn giữ cho Claude/sub-agent; ghi ngoại lệ CI vào conventions §6.
2. **Kích hoạt:** push tag `v*` → workflow kiểm tra → tạo **Release nháp**; người dùng tải thử exe rồi bấm Publish trên GitHub. Không chạy khi push `main`.
3. **Phiên bản + CHANGELOG:** khi người dùng nói "ra bản", Claude đề xuất số SemVer + nháp mục CHANGELOG từ commit kể từ tag trước → người dùng duyệt → Claude sửa `<Version>`, commit `chore(release): vX.Y.Z`, tag, push. Trong lúc code, mỗi phần việc xong ghi vào mục `[Unreleased]`.

Mặc định tôi tự chọn (sửa khi duyệt nếu muốn):
- Định dạng CHANGELOG theo *Keep a Changelog*, tiếng Việt: `## [Unreleased]`, `## [0.1.0] - 2026-12-14` với nhóm **Thêm / Thay đổi / Sửa / Gỡ bỏ**, viết cho người dùng cuối (không tên class).
- File đính kèm Release: `Veil-<version>-win-x64.exe` + `Veil-<version>-win-x64.exe.sha256`. Tên Release `Veil <version>`.
- Nội dung Release = mục CHANGELOG của phiên bản + SHA-256 + ghi chú "chưa ký số, SmartScreen có thể cảnh báo: More info → Run anyway; chạy được không cần admin".
- Dùng `gh release create` có sẵn trên runner (không dùng action bên thứ ba để tạo Release); action chỉ dùng `actions/checkout` và `actions/setup-dotnet` (bản major mới nhất, kiểm tra lúc làm). `permissions: contents: write`, không secret nào khác ngoài `GITHUB_TOKEN`.
- Bản đầu tiên: **v0.1.0** - CHANGELOG mục 0.1.0 tóm tắt toàn bộ tính năng MVP.

## 2. Thiết kế
### Đợt 1 - Tài liệu quyết định (trước code)
- **ADR-016** trong `docs/decisions.md`: workflow phát hành, `.github/workflows/release.yml`, `CHANGELOG.md`, ngoại lệ chạy toàn bộ test trên CI, Release nháp, chưa ký số.
- architecture §3: thêm `.github/workflows/release.yml`, `CHANGELOG.md`; conventions §6 (ngoại lệ CI) + mục Git (ghi `[Unreleased]` khi xong phần việc, commit `chore(release)`, tag `vX.Y.Z`); CLAUDE.md: mục "Ra bản mới" (các bước Claude làm, chờ người dùng duyệt) + quy tắc cập nhật `[Unreleased]` trong "Làm xong một phần việc".

### Đợt 2 - Code
- `CHANGELOG.md` ở gốc: `[Unreleased]` (trống) + `[0.1.0] - 2026-12-14` (tính năng MVP theo README/requirements: nạp file, tự nhận diện, quy tắc riêng 5 kiểu, 6 cách xử lý, Duyệt, ngoại lệ + bộ quy tắc JSON, xóa thông tin ẩn, kiểm chứng, báo cáo, Dán văn bản, Cài đặt, bản portable).
- `.github/workflows/release.yml` (`runs-on: windows-latest`, `on: push: tags: ['v*']`), các bước PowerShell:
  1. checkout; setup-dotnet với `global-json-file: global.json`.
  2. **Kiểm tag:** đọc `<Version>` từ `src/Veil.App/Veil.App.csproj` (`[xml]`), so với tag bỏ chữ `v` → khác thì fail.
  3. **Lấy mục CHANGELOG** `## [<version>]` tới mục `## [` kế tiếp → `release-notes.md`; không có hoặc trống → fail.
  4. `dotnet build Veil.slnx -c Release` (warning = lỗi sẵn có), `dotnet format Veil.slnx --verify-no-changes`, `dotnet test --solution Veil.slnx -c Release --no-build` (toàn bộ; perf tự skip).
  5. `./publish.ps1`; đổi tên exe thành `Veil-<version>-win-x64.exe`; tính SHA-256 → file `.sha256`; nối SHA-256 + ghi chú SmartScreen vào `release-notes.md`.
  6. `gh release create <tag> --draft --title "Veil <version>" --notes-file release-notes.md <exe> <sha256>` (`GH_TOKEN: ${{ github.token }}`); Release đã tồn tại → fail rõ ràng (không ghi đè).
- Không đổi `publish.ps1` trừ khi cần tham số thư mục ra (giữ tương thích khi chạy tay).

## 3. File chính
- Mới: `.github/workflows/release.yml`, `CHANGELOG.md`.
- Sửa: `docs/decisions.md`, `docs/architecture.md`, `docs/conventions.md`, `CLAUDE.md`, `README.md` (mục "Tải về": trang Releases), `docs/progress.md`, `docs/plans/21-quy-trinh-phat-hanh.md`.
- Tái dùng: `publish.ps1` (ADR-015), `global.json`, `<Version>` trong `Veil.App.csproj`.

## 4. Kiểm tra
- Cục bộ (không chạy toàn bộ test trên máy): chạy riêng các đoạn PowerShell của workflow (kiểm tag giả `v0.1.0`, trích CHANGELOG, đổi tên + SHA-256 trên `publish\Veil.exe` có sẵn) trong scratchpad; kiểm cú pháp YAML (đọc lại + `actionlint` nếu có sẵn, không cài thêm nếu không có).
- Thật: sau khi người dùng duyệt plan và đồng ý push - push commit, rồi `git tag v0.1.0` + push tag → theo dõi run bằng `gh run watch`/`gh run view` → kiểm Release nháp có exe + `.sha256` + nội dung đúng; tải exe về so SHA-256. **Push tag và tạo Release chỉ làm khi người dùng xác nhận riêng.**
- Nếu run lỗi (vd. test phụ thuộc máy): sửa, xóa tag lỗi (`git push --delete origin v0.1.0` - hỏi trước), tag lại.
- Commit: `docs: ...` (đợt 1), `ci: add tag-triggered release workflow and changelog` (đợt 2). Phiên chính tự làm (việc nhỏ, chủ yếu YAML/tài liệu) thay vì giao sub-agent.
