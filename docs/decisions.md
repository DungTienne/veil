# Nhật ký quyết định (ADR)

Mỗi quyết định quan trọng ghi thành một mục. Không xóa mục cũ: khi đổi ý, tạo ADR mới và đánh dấu ADR cũ là "Bị thay thế".

## Mục lục
| ADR | Tiêu đề | Trạng thái | Ngày |
|---|---|---|---|
| ADR-001 | Desktop stack: .NET 10 + Avalonia 12 (Fluent) | Đã chấp nhận | 2026-12-11 |
| ADR-002 | Sửa trực tiếp Open XML, chỉ thay node chữ, đọc streaming | Đã chấp nhận | 2026-12-11 |
| ADR-003 | Tách Core/App, mô hình trung gian TextSegment, handler/detector/strategy cắm thêm | Đã chấp nhận | 2026-12-11 |
| ADR-004 | Đọc .xls bằng ExcelDataReader, xuất xlsx chỉ giữ giá trị | Đã chấp nhận | 2026-12-11 |
| ADR-005 | Đóng gói portable self-contained single-file | Đã chấp nhận | 2026-12-11 |
| ADR-006 | Lưu cấu hình/profile bằng JSON, không database | Đã chấp nhận | 2026-12-11 |
| ADR-007 | Song song: theo file và theo sheet khi quét, ghi tuần tự | Đã chấp nhận | 2026-12-11 |
| ADR-008 | Thêm F20 (kiểm chứng sau khi xuất) vào MVP sau khi đã chốt requirements | Đã chấp nhận | 2026-12-11 |
| ADR-009 | Thương hiệu Veil: logo B, màu hổ phách, icon Fluent UI System Icons | Đã chấp nhận | 2026-12-11 |
| ADR-010 | Tên trong code: Veil.* thay CleanPrivateData.* | Đã chấp nhận | 2026-12-11 |
| ADR-011 | Chỉnh chữ ký interface Core và data model (DocumentSource, Stream output, Finding bất biến, Rule đa hình) | Đã chấp nhận | 2026-12-11 |
| ADR-012 | Ghi log ra file bằng Serilog | Đã chấp nhận | 2026-12-11 |
| ADR-013 | Thêm project test `tests/Veil.App.Tests` cho ViewModel | Đã chấp nhận | 2026-12-11 |
| ADR-014 | Biến môi trường `VEIL_DATA_DIR` đổi thư mục dữ liệu | Đã chấp nhận | 2026-12-14 |
| ADR-015 | ReadyToRun + nén cho bản single-file, thuộc tính exe | Đã chấp nhận | 2026-12-14 |
| ADR-016 | Phát hành tự động bằng GitHub Actions + CHANGELOG | Đã chấp nhận | 2026-12-14 |
| ADR-017 | Nhóm loại dữ liệu + 2 màu chip mới, tự nâng cấp bộ quy tắc cũ, từ khóa thắng khi trùng khít | Đã chấp nhận | 2026-12-17 |
| ADR-018 | Áp quy tắc metadata của worksheet ngay trong lượt ghi xlsx | Đã chấp nhận | 2026-12-21 |
| ADR-019 | Khôi phục mã giả (F16, F19): file khóa mã hóa, DPAPI, `Core/Restoration`, ghi lại ô số/ngày | Đã chấp nhận | 2026-12-21 |

---

## ADR-001: Desktop stack .NET 10 + Avalonia 12 (Fluent)
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Người dùng quen C# nhất; muốn giao diện kiểu Windows 11; Windows trước, macOS sau; đội = người dùng + Claude; MVP càng sớm càng tốt.
- **Các phương án:**
  1. Python + PySide6: nhanh ra MVP, thư viện văn bản mạnh; người dùng không quen Python, app nặng.
  2. Tauri 2 (web UI + Rust): nhẹ, nhanh; Rust khó cho người dùng, hệ sinh thái docx/xlsx mỏng.
  3. .NET + WPF/WPF-UI: giống Win 11 nhất, quen thuộc; chỉ Windows → phải viết lại UI cho macOS.
  4. .NET + WinUI 3: chuẩn Win 11; chỉ Windows, đóng gói portable kém ổn định.
  5. .NET + Avalonia 12: Fluent theme kiểu Win 11, đa nền tảng, XAML gần WPF.
- **Quyết định:** .NET 10 LTS + Avalonia 12.2.x + Avalonia.Themes.Fluent + CommunityToolkit.Mvvm.
- **Lý do:** Duy nhất phương án vừa C#, vừa giao diện Win 11, vừa chạy macOS sau này không viết lại.
- **Hệ quả:** FluentAvalonia (NavigationView...) mới có v3 prerelease cho Avalonia 12 → MVP chỉ dùng Fluent theme có sẵn, xem lại khi v3 ổn định.

## ADR-002: Sửa trực tiếp Open XML, chỉ thay node chữ
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Phải giữ nguyên định dạng file; file tới ~1 triệu ô.
- **Các phương án:**
  1. Thư viện mô hình cao (ClosedXML, EPPlus...): dễ code; dựng lại cả file → dễ mất thành phần, tốn RAM; EPPlus có license thương mại.
  2. Open XML SDK, chỉ sửa phần chữ cần thay, các part khác giữ nguyên; đọc sheet bằng `OpenXmlReader` streaming.
- **Quyết định:** Phương án 2 (DocumentFormat.OpenXml 3.5.x, MIT).
- **Lý do:** Giữ định dạng tối đa, nhanh, ít RAM, license MIT phù hợp thương mại.
- **Hệ quả:** Phải tự xử lý run bị tách (docx), shared string dùng chung, ô số (xlsx). Cần bộ file mẫu để test hồi quy.

## ADR-003: Tách Core/App với mô hình trung gian và thành phần cắm thêm
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Nhiều tính năng sau MVP (định dạng mới, detector mới, CLI, so sánh file).
- **Quyết định:** `Core` không phụ thuộc UI; `IDocumentHandler` (Extract/Apply), `IDetector`, `IRedactionStrategy` trên mô hình chung `TextSegment` + `Location`. Regex dùng `[GeneratedRegex]`.
- **Lý do:** Thêm định dạng/loại dữ liệu = thêm 1 class; CLI và Phase 2 dùng lại Core; test Core độc lập.
- **Hệ quả:** Thêm chút trừu tượng ban đầu.

## ADR-004: Đọc .xls bằng ExcelDataReader, xuất xlsx chỉ giữ giá trị
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** .xls là định dạng nhị phân cũ; người dùng đồng ý xuất ra .xlsx.
- **Các phương án:**
  1. ExcelDataReader 3.9 (MIT): đọc giá trị nhanh; không đọc định dạng trình bày.
  2. NPOI 2.8.x: đọc được cả định dạng; từ 2.8.0 bản binary kèm EULA yêu cầu phí bảo trì cho người dùng có doanh thu ≥ 10.000 USD/năm → vướng khi thương mại.
  3. NPOI 2.7.x (Apache-2.0, trước EULA): đọc định dạng, nhưng kẹt ở bản cũ.
- **Quyết định:** Phương án 1 cho MVP.
- **Lý do:** Ít rủi ro license, đủ dùng (mục tiêu là dữ liệu sạch); file .xls ngày càng hiếm.
- **Hệ quả:** File .xls xuất ra mất màu/font/viền; giữ giá trị, tên sheet, định dạng số. Thông báo rõ cho người dùng trong app. Nếu cần giữ định dạng → cân nhắc phương án 3 qua ADR mới.
- **Bổ sung (2026-12-11, plan 12):** ngoài giá trị/tên sheet/định dạng số, giữ thêm những gì ExcelDataReader đọc được (sheet/dòng/cột ẩn, độ rộng, chiều cao, ô gộp, căn lề, header/footer); phần không đọc được (công thức, comment, hình vẽ, hyperlink, data validation, tên vùng, macro) được đếm từ bản ghi BIFF và báo cụ thể. Quyết định không đổi.

## ADR-005: Đóng gói portable self-contained single-file
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Máy công ty khóa quyền admin; chạy từ thư mục người dùng thì không bị chặn.
- **Quyết định:** `dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`; không trimming/NativeAOT trong MVP. Velopack khi thương mại hóa.
- **Lý do:** Không cần cài .NET, không cần admin, chép là chạy.
- **Hệ quả:** File ~60-80 MB; chưa ký số → có thể có cảnh báo SmartScreen.

## ADR-006: JSON thay cho database
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Chỉ cần lưu settings và profile; không lưu lịch sử chứa dữ liệu nhạy cảm.
- **Quyết định:** File JSON trong `%APPDATA%\Veil\` (`settings.json`, `profiles\*.json`; đổi tên thư mục theo ADR-010, cập nhật ở plan 14).
- **Lý do:** Đơn giản, chia sẻ profile bằng cách gửi file.

## ADR-007: Song song theo file và theo sheet
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Tới 30 sheet × vài chục nghìn dòng mỗi file, nhiều file mỗi lô (requirements F09).
- **Quyết định:** Tối đa N file song song (N = min(CPU-1, 4), chỉnh được); trong 1 xlsx quét các sheet song song, mỗi luồng mở package chỉ đọc riêng; ghi file kết quả tuần tự trong 1 file. Mã giả gán sau khi quét theo thứ tự xác định.
- **Lý do:** Quét tốn CPU và độc lập theo sheet; package Open XML không an toàn đa luồng khi ghi.
- **Hệ quả:** RAM tăng theo số luồng → giới hạn N; có nút Hủy (CancellationToken).

## ADR-008: Thêm F20 - kiểm chứng sau khi xuất
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Research Giai đoạn 4: Acrobat từng bị Cơ quan An ninh mạng Úc (ACSC) phát hiện để sót dữ liệu ẩn sau khi "áp dụng redaction". Requirements đã chốt chưa có bước kiểm chứng.
- **Quyết định:** Thêm F20 vào MVP: quét lại file đã xuất bằng cùng profile, báo số phát hiện còn sót; bật mặc định.
- **Lý do:** Công sức thấp (dùng lại pipeline quét), củng cố lời hứa cốt lõi "file sạch thật sự".
- **Hệ quả:** Pipeline sau Apply gọi lại Scan trên file đích; detector phải bỏ qua nhãn/mã giả do Veil chèn.

## ADR-009: Thương hiệu Veil
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Chưa có thương hiệu; người dùng muốn giao diện kiểu Microsoft Store, có icon, không "AI slop".
- **Các phương án:** Tên Kín / Gôm / Mờ / Veil; logo A (dòng bị che) / B (chữ V dưới tấm màn) / C (tài liệu được phủ); màu Teal / Hổ phách / Chàm.
- **Quyết định:** Tên **Veil**, logo **B**, màu nhấn **hổ phách** (#B5560F nền sáng, #E08A3C nền tối), mực #12161B. Icon: Fluent UI System Icons (MIT). Font: **Be Vietnam Pro** (SIL OFL 1.1, nhúng vào app) - người dùng đổi từ Segoe UI Variable cùng ngày.
- **Lý do:** Người dùng chọn. Tên tiếng Anh thuận lợi nếu thương mại quốc tế; hổ phách gợi "dữ liệu nhạy cảm", ít app văn phòng dùng. Fluent UI System Icons cùng phong cách Windows 11 và chạy được trên macOS.
- **Hệ quả:** Design tokens trong `mockups/styles.css`; logo gốc `mockups/brand/logo-b.svg`; font `mockups/fonts/` (nhúng làm resource Avalonia, kèm OFL.txt trong mục giấy phép). Quy tắc thị giác: không dùng vạch accent một cạnh.

## ADR-010: Tên trong code là Veil.*
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Architecture/conventions viết trước khi có thương hiệu, dùng `CleanPrivateData.*`. Sản phẩm đã đặt tên Veil (ADR-009).
- **Quyết định:** Solution `Veil.slnx`; project `Veil.Core`, `Veil.App` (file chạy `Veil.exe`), `Veil.Core.Tests`; namespace `Veil.<Project>.<Folder>`; thư mục dữ liệu `%APPDATA%\Veil\`, `%LOCALAPPDATA%\Veil\logs\` (thay đường dẫn ghi ở ADR-006). Thư mục repo giữ `clean-private-data`.
- **Lý do:** Người dùng chọn; khớp thương hiệu, tên exe/đường dẫn người dùng nhìn thấy là "Veil".
- **Hệ quả:** Đã cập nhật architecture.md, conventions.md, CLAUDE.md.

## ADR-011: Chỉnh chữ ký interface Core và data model
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Khi định nghĩa model ở phần việc #2 (plan `docs/plans/02-core-model-interface.md`), bản phác ở architecture.md §2 và §4 có mấy điểm chưa khớp: tên method chưa có hậu tố `Async`, F18 cần xử lý chuỗi trong bộ nhớ, `Finding` vừa bất biến vừa có `Approved`, và chuỗi hiển thị tiếng Việt nằm trong `Location`.
- **Quyết định:**
  1. `IDocumentHandler.ExtractAsync(DocumentSource, ct)` và `ApplyAsync(DocumentSource, Stream output, IReadOnlyList<TextEdit>, ct)`. `DocumentSource` là file hoặc chuỗi trong bộ nhớ. Stream đầu ra do `ApplyService` mở (file tạm, rồi đổi tên).
  2. `Finding` là record bất biến, không có `Approved` và `Id`. Trạng thái duyệt nằm ở tầng duyệt (#16), Id do pipeline gán nếu cần.
  3. `Location` chỉ chứa dữ liệu có cấu trúc, chuỗi hiển thị do App tạo.
  4. `Rule` đa hình (mỗi kiểu một record con), lưu JSON bằng System.Text.Json source-gen, profile có `SchemaVersion`.
- **Lý do:** Theo conventions (hậu tố Async, Core không chứa chuỗi UI, ưu tiên record bất biến). Handler không bao giờ nhận đường dẫn để ghi, nên củng cố nguyên tắc file gốc. F18 dùng chung pipeline.
- **Hệ quả:** Đã cập nhật architecture.md §2 và §4. Người dùng đồng ý 2026-12-11.

## ADR-012: Ghi log ra file bằng Serilog
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Phần việc #7 (plan `docs/plans/07-app-shell.md`). Architecture §7 cần log ở `%LOCALAPPDATA%\Veil\logs\`, nhưng `Microsoft.Extensions.Logging` không có sẵn kiểu ghi ra file.
- **Quyết định:** Thêm `Serilog.Extensions.Hosting` 10.0.0 (dòng 10, khớp M.E.Hosting 10) và `Serilog.Sinks.File` 8.0.0, cấu hình bằng code, không dùng `Serilog.Settings.Configuration` vì dựa vào reflection. Ghi `veil-YYYYMMDD.log`, mỗi ngày một file, giữ 7 file, mức tối thiểu Information. Code vẫn ghi qua `ILogger<T>`.
- **Lý do:** Người dùng chọn 2026-12-11 thay cho phương án tự viết bộ ghi file nhỏ: thư viện phổ biến, ổn định, nhiều tính năng.
- **Hệ quả:** Thêm 3 assembly (Serilog, Serilog.Extensions.*, Serilog.Sinks.File) vào bản single-file. Quy tắc không log nội dung nhạy cảm vẫn giữ nguyên; message của exception cũng không ghi.

## ADR-013: Thêm project test cho App
- **Ngày:** 2026-12-11
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Phần việc #8 (plan `docs/plans/08-man-dan-van-ban.md`). Màn Dán văn bản có logic ViewModel thật (làm sạch tự động có debounce, đếm theo loại, Bắt đầu lại, sao chép). Conventions §6 yêu cầu test logic ViewModel quan trọng, nhưng cấu trúc thư mục đã chốt chỉ có `tests/Veil.Core.Tests`.
- **Quyết định:** Thêm `tests/Veil.App.Tests` (xUnit v3 trên Microsoft Testing Platform, giống Core.Tests), tham chiếu `Veil.App`. Test ViewModel không mở cửa sổ. Clipboard và điều hướng qua interface, test dùng bản giả tự viết, không thêm package. View không unit test (vẫn smoke test bằng agent-desktop).
- **Lý do:** Người dùng chọn 2026-12-11.
- **Hệ quả:** Cập nhật architecture §3, conventions §6 và CLAUDE.md (lệnh test App). Vẫn giữ quy tắc chỉ chạy test liên quan.

## ADR-014: Biến môi trường `VEIL_DATA_DIR` đổi thư mục dữ liệu
- **Ngày:** 2026-12-14
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Phần việc #19 (plan `docs/plans/19-man-cai-dat.md`). Smoke test phải sao lưu và khôi phục `%APPDATA%\Veil` (nợ #18); architecture §7 ghi "Không dùng biến môi trường".
- **Quyết định:** Nếu `VEIL_DATA_DIR` có giá trị là đường dẫn tuyệt đối thì `settings.json`, `profiles\` nằm trong thư mục đó và log ghi vào `<dir>\logs`. Không có hoặc là đường dẫn tương đối thì dùng như cũ (`%APPDATA%\Veil`, log `%LOCALAPPDATA%\Veil\logs`). Tính trong `Services/AppPaths`. Log chỉ ghi biến có được dùng hay không, không ghi đường dẫn.
- **Lý do:** Người dùng chọn 2026-12-14; cho smoke test chạy trên thư mục tạm, không đụng dữ liệu thật.
- **Hệ quả:** Cập nhật architecture §7. Không có giao diện để đổi thư mục dữ liệu; người dùng thường không cần biết biến này.

## ADR-015: ReadyToRun + nén cho bản single-file, thuộc tính exe
- **Ngày:** 2026-12-14
- **Trạng thái:** Đã chấp nhận (bổ sung ADR-005)
- **Bối cảnh:** Phần việc #20 (plan `docs/plans/20-hieu-nang-dong-goi.md`). ADR-005 chốt self-contained single-file win-x64, không trimming/NativeAOT, nhưng chưa nói về ReadyToRun, nén và thuộc tính file.
- **Quyết định:** Profile `src/Veil.App/Properties/PublishProfiles/win-x64.pubxml` (chỉ dùng khi publish, `dotnet build` không đổi): self-contained, `PublishSingleFile`, `IncludeNativeLibrariesForSelfExtract`, `PublishReadyToRun`, `EnableCompressionInSingleFile`, `DebugType` none, bỏ mọi `.pdb` khỏi thư mục publish; vẫn không trimming/NativeAOT. Script `publish.ps1` ở gốc repo ra `publish\Veil.exe`. Thuộc tính exe: Company/Copyright "Lê Dũng Tiến" (© 2026), Product/Description "Veil", phiên bản 0.1.0 (không kèm hash commit). Icon `Assets/veil.ico` vẽ từ logo B, dải màu accent hổ phách.
- **Lý do:** Người dùng chọn 2026-12-14: khởi động nhanh hơn (biên dịch sẵn), nén bù dung lượng.
- **Hệ quả:** Một file `Veil.exe` 73,9 MB; publish ~45 giây; khởi động ấm ~0,9 giây tới khi có cửa sổ. Chưa ký số (SmartScreen có thể cảnh báo lần đầu).

## ADR-016: Phát hành tự động bằng GitHub Actions + CHANGELOG
- **Ngày:** 2026-12-14
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Plan `docs/plans/21-quy-trinh-phat-hanh.md`. Backlog MVP xong, repo `DungTienne/veil` trên GitHub; chưa có tag, Release hay changelog. Thêm `.github/` là đổi cấu trúc thư mục.
- **Quyết định:**
  - `.github/workflows/release.yml` chạy trên `windows-latest` khi push tag `v*`: kiểm tag khớp `<Version>` trong `Veil.App.csproj` và `CHANGELOG.md` có mục phiên bản đó → build Release + `dotnet format --verify-no-changes` + **toàn bộ test** (test hiệu năng tự skip) → `publish.ps1` → tạo **Release nháp** bằng `gh release create` kèm `Veil-<version>-win-x64.exe` + `.sha256`, nội dung = mục CHANGELOG + SHA-256 + ghi chú SmartScreen. Người dùng tải thử rồi bấm Publish.
  - Chỉ dùng `actions/checkout@v7`, `actions/setup-dotnet@v6` (đọc `global.json`), `GITHUB_TOKEN` với `contents: write`; không action bên thứ ba, không secret khác.
  - `CHANGELOG.md` theo Keep a Changelog, tiếng Việt (Thêm / Thay đổi / Sửa / Gỡ bỏ), viết cho người dùng cuối. Mỗi phần việc xong ghi vào `[Unreleased]`.
  - Ra bản: Claude đề xuất số SemVer + nháp mục CHANGELOG → người dùng duyệt → Claude sửa `<Version>`, commit `chore(release): vX.Y.Z`, tag `vX.Y.Z`, push (push/tag cần người dùng xác nhận).
  - Chưa ký số exe.
- **Lý do:** Người dùng chọn 2026-12-14 (tự động, chưa ký số, có CHANGELOG, chạy toàn bộ test chỉ khi phát hành, Release nháp, Claude chuẩn bị + người dùng duyệt).
- **Hệ quả:** Quy tắc "không bao giờ chạy toàn bộ test" vẫn áp cho Claude/sub-agent; CI là ngoại lệ duy nhất (conventions §6). Không có CI cho push `main`. Cập nhật architecture §3, conventions, CLAUDE.md, README.

## ADR-017: Nhóm loại dữ liệu + 2 màu chip mới, tự nâng cấp bộ quy tắc cũ, từ khóa thắng khi trùng khít
- **Ngày:** 2026-12-17
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Phần việc #22 (plan `docs/plans/22-mo-rong-loai-du-lieu.md`). v0.1.0 chỉ có 4 loại tự nhận diện; #22 thêm 12 loại (STK, số thẻ, MST, hộ chiếu, BHXH, BHYT, GPLX, ngày sinh, biển số, IP, MAC, bí mật kỹ thuật), thành 16. Ba hệ quả buộc phải chốt: (1) giao diện chỉ có 4 màu chip (SĐT, Email, Giấy tờ, Quy tắc riêng) và 16 loại thì danh sách quá dài; thêm màu là đổi design tokens (đã chốt giai đoạn 4); (2) bộ quy tắc đã lưu trên máy (kể cả "Mặc định" từ v0.1.0) chưa có các loại mới; (3) nhiều loại trùng khuôn số (12 số: CCCD/GPLX/MST; 10 số: SĐT/BHXH/STK) nên hai detector có thể bắt cùng đúng một đoạn, mà luật cũ (Cao thắng, rồi thứ tự quy tắc) không phân biệt được loại có từ khóa với loại đoán theo hình dạng.
- **Các phương án:**
  1. Giao diện: (a) 16 chip/ô lọc riêng, mỗi loại một màu; (b) **gom theo 4 nhóm** (Liên hệ, Giấy tờ, Tài chính, Khác) + giữ nhóm Quy tắc riêng; (c) chỉ giữ 4 nhóm cũ, nhét loại mới vào "Giấy tờ".
  2. Màu cho 2 nhóm mới: dùng lại màu cũ (khó phân biệt) hay thêm 2 token (xanh ngọc, hồng đất).
  3. Bộ quy tắc cũ: (a) để nguyên, người dùng tự bật ở màn Quy tắc; (b) tự thêm loại mới nhưng tắt; (c) **tự thêm, bật sẵn**, báo một lần.
  4. Trùng khít một đoạn: (a) giữ luật cũ; (b) **loại có từ khóa/tiêu đề cột thắng**, nếu cả hai hoặc không bên nào có thì giữ luật cũ.
- **Quyết định:**
  1. **Nhóm loại dữ liệu.** `FindingCategory` (Contact, Identity, Finance, Other, Custom) và `FindingKinds` (`CategoryOf`, `BuiltInOrder`, `IsNumeric`) là nguồn duy nhất; màn Quy tắc (4 mục: Liên hệ 2, Giấy tờ tùy thân 7, Tài chính 2, Khác 5), ô lọc màn Duyệt (Tất cả, SĐT, Email, Giấy tờ, Tài chính, Khác, Quy tắc riêng, Tin cậy TB), tóm tắt bộ quy tắc, chip và số đếm đều theo nhóm. Mỗi loại vẫn có icon riêng.
  2. **Hai token màu mới** trong design tokens: `--kind-finance` xanh ngọc `#0E6B6B` (nền `#E1F2F1`, tương phản 5,45:1; tối `#6FD1CC`, nền 13%) và `--kind-other` hồng đất `#9A2F5A` (nền `#F7E4EC`, 5,90:1; tối `#F09BBE`, nền 13%). Vẫn giữ quy tắc: chip luôn kèm icon + chữ, không chỉ dùng màu.
  3. **Tự nâng cấp bộ quy tắc cũ.** `BuiltInRuleUpgrade.AddMissing` chạy khi nạp bộ (ghi lại nguyên tử một lần; lỗi ghi chỉ log) và khi nhập file: thêm quy tắc còn thiếu, bật sẵn, cách xử lý mặc định theo nhóm, đặt sau quy tắc có sẵn cuối cùng; không đổi/dời quy tắc đang có, quy tắc đã có (kể cả đang tắt) được giữ nguyên. Báo một lần bằng InfoBar ở màn Làm sạch file (nhập file thì thông báo ở màn Quy tắc).
  4. **Từ khóa thắng khi trùng khít.** `OverlapResolver`: hai đoạn trùng đúng vị trí và độ dài thì đoạn có `FindingEvidence.ContextKeyword/ColumnHeader` thắng trước khi so tin cậy và thứ tự quy tắc. Đoạn dài hơn vẫn thắng trước tiên như cũ.
- **Lý do:** Người dùng chọn 2026-12-17 (plan 22, các quyết định 4, 3, 9, 13). Gom nhóm giữ giao diện gọn mà vẫn mở rộng được; mỗi nhóm một màu nên người dùng nhận ra lớp dữ liệu ngay (SĐT/email/giấy tờ/tài chính/khác) kể cả khi loại cụ thể mới thêm sau. Bật sẵn vì mục tiêu của Veil là không để lọt dữ liệu: bộ cũ mà tắt loại mới thì người dùng không nhận được giá trị của bản nâng cấp mà không biết; bật sẵn có phát hiện nhầm thì đã có màn Duyệt và ngoại lệ để chỉnh. Từ khóa thắng vì một số 12 chữ đứng sau "MST" là MST chứ không phải CCCD, trong khi hình dạng không phân biệt được.
- **Hệ quả:**
  - Đổi design tokens (`mockups/styles.css`, `Tokens.axaml`), danh sách icon (Fluent, tải từ repo chính thức) và mockup `rules.html`, `review.html`, `clean-files.html`, `paste-text.html`; ghi ở `ui-design.md` §2, §4, §6.
  - Người dùng bộ cũ thấy thêm 12 quy tắc bật sẵn ngay sau khi cập nhật (cũng có thể thêm cả phát hiện mới ở file cũ, kể cả nhận nhầm đã biết ở requirements F02); giảm bằng cách loại không có cấu trúc riêng luôn cần từ khóa. Muốn tắt: màn Quy tắc.
  - Loại mới đi qua cùng đường cắm thêm `IDetector`/`IRedactionStrategy` (không đổi kiến trúc); `ValueKey`, `Allowlist`, `Masking`, `FakeValueGenerator`, `DefaultLabels` có nhánh theo loại.
  - Phát hiện loại `Secret` là detector nặng nhất; 16 detector tốn khoảng 3 lần 4 detector cũ (số đo ở requirements §6), đã tối ưu nhẹ và vẫn đạt NFR.

## ADR-018: Áp quy tắc metadata của worksheet ngay trong lượt ghi xlsx
- **Ngày:** 2026-12-21
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Phần việc #23 (plan `docs/plans/23-tang-toc-xuat-xlsx.md`). Theo kiến trúc, `MetadataCleaner` chạy sau handler, trên file tạm. Với xlsx, nó ghi lại **mọi** worksheet thêm một lượt bằng `StreamingPartRewriter` + `XlsxSheetFilter`, chỉ để bỏ `r:id` của `pageSetup`, bỏ ẩn dòng/cột và gỡ `legacyDrawing` của note đã xóa. Với file 1 triệu ô, lượt này tốn ~2,7 trên ~9,5 giây xuất, kể cả khi không đổi gì.
- **Các phương án:** (a) giữ nguyên; (b) quét nhanh trước để bỏ qua sheet không cần sửa (vẫn phải đọc hết sheet); (c) **làm hai quy tắc đầu ngay trong lượt ghi của `WorksheetWriter`**, cleaner bỏ qua worksheet đã được dọn.
- **Quyết định:** (c), người dùng chọn 2026-12-21.
  - `XlsxSheetCleanup(RemovePrinterLinks, Unhide)` (internal) là nơi duy nhất chứa quy tắc thuộc tính. `XlsxSheetFilter` cũng gọi vào đây.
  - `XlsxWriter`/`WorksheetWriter` áp các quy tắc khi được truyền vào, qua overload internal `ApplyWithReportAsync(..., cleanup, ct)` của `XlsxHandler`/`XlsHandler`. `IDocumentHandler` không đổi.
  - Số dòng/cột đã bỏ ẩn nằm ở `XlsxApplyReport`/`XlsApplyReport.ShownRowsAndColumns`.
  - `ApplyService` chỉ truyền cleanup khi metadata bật, rồi gọi `MetadataCleaner.CleanAsync(..., shownByWriter, ct)`. Cleaner vẫn dọn comment theo thứ tự sheet cũ, nên số thứ tự "Tác giả N" không đổi.
  - Cleaner bỏ qua ghi lại worksheet, trừ ba trường hợp vẫn đi đường cũ: sheet có note bị xóa (cần gỡ `legacyDrawing`), chart sheet, và part không có trong danh sách sheet.
- **Lý do:** Bớt cả một lượt đọc + ghi mọi sheet. Ghi + metadata giảm ~36% khi đo xen kẽ trong cùng trạng thái máy. Kết quả giống hệt đường cũ: test so từng part dạng XML chuẩn hóa và so `MetadataReport` trên mọi tổ hợp tùy chọn, cả nguồn .xls.
- **Hệ quả:**
  - Bước ghi xlsx giờ biết một phần quy tắc metadata; hai nơi gắn với nhau qua `XlsxSheetCleanup`.
  - Gọi `CleanAsync` không kèm `shownByWriter` thì hành vi như cũ.
  - Hạn chế đã biết: `row`/`col`/`pageSetup` nằm sâu trong phần tử lạ ở cấp 1 (vd. `mc:AlternateContent`, `extLst`) không còn được dọn, vì đường cũ khớp tên ở mọi độ sâu còn đường mới thì không. Chưa gặp file thật nào như vậy.

## ADR-019: Khôi phục mã giả (F16, F19): file khóa mã hóa, DPAPI, `Core/Restoration`, ghi lại ô số/ngày
- **Ngày:** 2026-12-21
- **Trạng thái:** Đã chấp nhận
- **Bối cảnh:** Phần việc #24 (plan `docs/plans/24-khoi-phuc.md`). Người dùng gửi file đã làm sạch cho AI, AI sửa file (đổi nội dung, định dạng, bố cục) rồi trả về. Cần đưa giá trị gốc trở lại mà giữ nguyên mọi thay đổi của AI. F16 và F19 trước đây để "Sau"; `PseudonymMap` chỉ sống trong RAM nên không có gì để khôi phục sau khi đóng app. Điều này chạm NFR "không lưu giá trị gốc" (requirements §6) và kiến trúc đã chốt.
- **Các phương án:**
  - Lưu bảng mã: (a) không lưu, chỉ khôi phục trong phiên; (b) **file khóa riêng mã hóa bằng mật khẩu**; (c) nhúng bảng mã vào chính file sạch (bị gửi cho AI, AI hay làm rơi phần ẩn - loại).
  - Cách khôi phục: (a) dựng lại file từ bản gốc + so khác biệt; (b) **mở file AI trả về bằng handler sẵn có, chỉ thay node chữ chứa mã** (đúng ADR-002).
- **Quyết định:** người dùng chọn 2026-12-21.
  1. Đưa F16 + F19 vào làm. Chỉ khôi phục **mã giả**; bật "Cho phép khôi phục" ở màn Xuất thì lần xuất đó mọi quy tắc dùng mã giả.
  2. **Ngoại lệ có kiểm soát cho NFR "không lưu giá trị gốc":** chỉ khi người dùng bật, giá trị gốc được ghi vào **file khóa `.veilkey`** (một khóa cho cả lô) trong thư mục dữ liệu app (`%APPDATA%\Veil\keys\`, hoặc `%VEIL_DATA_DIR%\keys\`), giữ đến khi người dùng xóa; có Nhập/Xuất khóa. Không bao giờ ghi giá trị ra log.
  3. File khóa: phần đầu chỉ có id, ngày tạo, số mã; phần còn lại (giá trị gốc, tên file nguồn) mã hóa **AES-GCM**, khóa dẫn xuất **PBKDF2-SHA256** từ mật khẩu (có sẵn trong .NET). Mật khẩu bắt buộc.
  4. Mật khẩu nhập một lần, lưu bằng **Windows DPAPI** (phạm vi tài khoản Windows hiện tại) qua package `System.Security.Cryptography.ProtectedData` (Microsoft, MIT), bọc sau interface trong App để sau làm macOS. Cài đặt có "Quên mật khẩu đã lưu".
  5. Thêm thư mục `src/Veil.Core/Restoration/` (khóa, mã hóa, kho khóa, bộ tìm mã, khôi phục văn bản/file).
  6. Mở rộng `TextEdit` để handler xlsx **ghi lại ô số/ngày** khi cả ô chỉ còn đúng một mã có giá trị gốc là số/ngày (bổ sung ADR-011). `IDocumentHandler` giữ nguyên chữ ký.
  7. Một mã ứng nhiều cách viết của cùng giá trị → khôi phục **cách viết gặp đầu tiên**. Mã bị AI viết lệch (ngoặc, hoa/thường, dấu, khoảng trắng) → khớp mềm, đưa vào danh sách duyệt tay.
  8. Màn mới "Khôi phục" (`NavKey.Restore`, mockup `restore.html`); màn Dán văn bản thêm khôi phục câu trả lời bằng mã của phiên (F19).
- **Lý do:** Chỉ thay node chữ nên định dạng, bố cục AI đổi được giữ nguyên, dùng lại toàn bộ handler và cơ chế tách run đã có. Mã giả dạng `[NHÃN_nnn]` dễ tìm chính xác, không nhầm với chữ thật như dữ liệu giả. Mã hóa + mật khẩu giữ được tinh thần NFR khi file khóa bị lộ; DPAPI tránh nhập lại mỗi lần.
- **Hệ quả:**
  - Máy người dùng có thể chứa giá trị gốc (đã mã hóa) lâu dài; mất mật khẩu thì khóa từ máy khác không mở được.
  - Thêm 1 package (Windows-only), cần thay khi làm macOS.
  - Mã đánh số theo lô nên `[SĐT_001]` có ở nhiều khóa; chọn sai khóa sẽ thay nhầm. Giảm bằng gợi ý "Khớp nhất" và cảnh báo trên màn.
  - Đã cập nhật requirements (F16, F19, §6, §7), architecture (§1, §3, §4, §6, §7, §8), ui-design (§1, §3).
  - (đợt 2, 2026-12-21) Thêm thuộc tính tùy chọn `OriginalCell? Cell` (`OriginalCellKind` Number/Date + `RawValue` thô trong XML, vd. số serial ngày) vào `TextSegment` (chỉ `WorksheetReader` gán cho ô số và ô ngày) và `Finding` (`Scanner` chỉ gán khi kết quả phủ cả đoạn). Cách viết và kiểu ô lưu vào khóa đều lấy từ kết quả **đầu tiên** của mỗi mã; (sau đợt 4) cách viết ưu tiên kết quả dạng chữ đầu tiên, kiểu ô lấy từ kết quả ô số đầu tiên. Khôi phục docx giữ Track changes; ô ngày dưới định dạng không phải ngày ghi chữ. `TextEdit`/`IDocumentHandler` chưa đổi (đợt 4).
  - Định dạng `.veilkey` v1: header 71 byte dạng thường (magic `VEILKEY\0`, phiên bản, id, ngày tạo, số mã, KDF, số vòng 600.000, salt 16, nonce 12) làm associated data của AES-GCM, rồi ciphertext JSON + tag 16 byte. Sai mật khẩu và file bị sửa cùng báo `WrongPassword` (AES-GCM không phân biệt được).
