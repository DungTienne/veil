# Veil

Phát hiện và che dữ liệu cá nhân (16 loại có sẵn: số điện thoại, email, CCCD/CMND, hộ chiếu, mã số thuế, BHXH/BHYT, GPLX, số tài khoản, số thẻ, ngày sinh, biển số xe, IP/MAC, khóa API và mật khẩu; cộng quy tắc bạn tự đặt) trong file **Word** và **Excel**, **chạy hoàn toàn offline** trên Windows.

Dùng trước khi gửi file cho đối tác hoặc đưa vào công cụ AI. Làm tay bằng Find/Replace thì chậm, dễ sót và dễ làm hỏng định dạng. Veil quét cả file, cho bạn duyệt từng kết quả, rồi xuất ra **bản sạch mới, giữ nguyên định dạng**.

> Trạng thái: **phiên bản 0.2.0**. Giao diện tiếng Việt.

## Nguyên tắc

- **File gốc không bao giờ bị sửa.** Mọi thay đổi chỉ ghi ra file mới (mặc định trong thư mục con `Veil_cleaned` cạnh file gốc).
- **Offline hoàn toàn.** Không kết nối mạng, không gửi nội dung file, không thống kê sử dụng.
- **Không lưu giá trị nhạy cảm.** Nhật ký chỉ ghi tên file và số lượng; giá trị phát hiện chỉ nằm trong bộ nhớ trong phiên.

## Tính năng

- **Nạp file** `.docx`, `.xlsx`, `.xls`: kéo thả hoặc chọn file, cả thư mục (gồm thư mục con); quét song song nhiều file.
- **Tự nhận diện** SĐT di động Việt Nam, email, CCCD, CMND, kèm lý do phát hiện và đoạn ngữ cảnh.
- **Quy tắc riêng** 5 kiểu: từ khóa, mẫu (regex), theo cột, điều kiện dòng, sau nhãn. Có ô "Thử với văn bản" để xem ngay đoạn khớp.
- **6 cách xử lý**, chọn riêng cho từng loại:

  | Cách | `0912345678` thành |
  |---|---|
  | Xóa hẳn | (rỗng) |
  | Che toàn bộ | `**********` |
  | Che một phần | `091****678` |
  | Thay nhãn | `[SĐT]` |
  | Mã giả nhất quán | `[SĐT_001]` (cùng số → cùng mã, trên cả lô file) |
  | Dữ liệu giả cùng định dạng | `0387654321` |

- **Duyệt trước khi xuất**: gom theo giá trị (một SĐT xuất hiện 500 lần là một dòng), lọc theo loại/file/sheet/độ tin cậy, bỏ chọn từng vị trí, đổi cách xử lý riêng cho một giá trị, "Luôn bỏ qua" để thêm vào danh sách ngoại lệ.
- **Danh sách ngoại lệ** và **bộ quy tắc** lưu thành file JSON, nhập/xuất để chia sẻ.
- **Xóa thông tin ẩn**: tác giả, công ty, comment, thuộc tính tùy chỉnh, lịch sử sửa, ảnh xem trước.
- **Kiểm chứng sau khi xuất**: tự quét lại file mới, báo số phát hiện còn sót (mục tiêu 0).
- **Báo cáo** `.xlsx` tóm tắt những gì đã xử lý (không chứa giá trị gốc).
- **Dán văn bản**: dán đoạn chữ, nhận bản đã làm sạch để copy vào công cụ AI, không cần file.

File `.xls` được xuất ra `.xlsx` (giữ giá trị và bố cục, mất một phần định dạng trình bày).

## Tải về

Vào trang [Releases](https://github.com/DungTienne/veil/releases), tải `Veil-<phiên bản>-win-x64.exe` rồi chạy. Mỗi bản có file `.sha256` để kiểm tra file tải về (`Get-FileHash <file> -Algorithm SHA256` trong PowerShell). File chưa được ký số nên Windows SmartScreen có thể cảnh báo ở lần chạy đầu: chọn **More info** → **Run anyway**. Thay đổi từng bản: [`CHANGELOG.md`](CHANGELOG.md).

## Yêu cầu

- Windows 10 hoặc 11, 64-bit.
- **Không cần quyền admin, không cần cài .NET**: bản phát hành là một file `Veil.exe` chạy được ngay (portable).

## Dữ liệu của app

| Mục | Vị trí |
|---|---|
| Cài đặt | `%APPDATA%\Veil\settings.json` |
| Bộ quy tắc | `%APPDATA%\Veil\profiles\*.json` |
| Nhật ký | `%LOCALAPPDATA%\Veil\logs\` |

Biến môi trường `VEIL_DATA_DIR` (đường dẫn tuyệt đối) đổi toàn bộ các vị trí trên sang một thư mục khác, dùng cho kiểm thử.

## Build từ mã nguồn

Cần .NET SDK 10.0.400 trở lên (xem `global.json`). Chạy ở thư mục gốc repo (PowerShell):

```powershell
dotnet build Veil.slnx                          # build, 0 warning (warning được coi là lỗi)
dotnet run --project src/Veil.App               # chạy app
.\publish.ps1                                   # tạo publish\Veil.exe (self-contained, single-file, ReadyToRun)
```

Phát hành: đặt `<Version>` trong `src/Veil.App/Veil.App.csproj`, thêm mục phiên bản vào `CHANGELOG.md`, rồi push tag `vX.Y.Z`. Workflow `.github/workflows/release.yml` sẽ build, chạy toàn bộ test, đóng gói và tạo Release nháp kèm file exe.

Test chạy trên Microsoft Testing Platform, lọc theo phần cần kiểm, ví dụ:

```powershell
dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Detection"
dotnet test --project tests/Veil.App.Tests --filter-namespace "Veil.App.Tests.ViewModels.Review"
```

Test hiệu năng (sinh file giả ~1 triệu ô) chỉ chạy khi bật biến:

```powershell
$env:VEIL_PERF = '1'
dotnet test --project tests/Veil.Core.Tests -c Release --filter-namespace "Veil.Core.Tests.Performance"
```

## Công nghệ

.NET 10 (C# 14) · Avalonia 12 + Fluent theme · CommunityToolkit.Mvvm · DocumentFormat.OpenXml · ExcelDataReader · Microsoft.Extensions.Hosting · Serilog · xUnit v3. Font Be Vietnam Pro, icon Fluent UI System Icons.

```
src/Veil.Core/   lõi không phụ thuộc giao diện: đọc/ghi file, nhận diện, cách xử lý, pipeline, metadata, bộ quy tắc
src/Veil.App/    ứng dụng Avalonia (MVVM)
tests/           Veil.Core.Tests, Veil.App.Tests (chỉ dùng dữ liệu giả)
docs/            yêu cầu, kiến trúc, quy ước code, thiết kế giao diện, quyết định (ADR), plan từng phần việc
mockups/         mockup HTML của giao diện
```

Mở rộng qua `IDocumentHandler` (định dạng file), `IDetector` (loại dữ liệu), `IRedactionStrategy` (cách xử lý). Chi tiết ở [`docs/architecture.md`](docs/architecture.md).

## Tài liệu

- [`docs/requirements.md`](docs/requirements.md): nghiệp vụ, chức năng (mã Fxx), yêu cầu phi chức năng
- [`docs/architecture.md`](docs/architecture.md): kiến trúc, cấu trúc thư mục, data model
- [`docs/conventions.md`](docs/conventions.md): quy ước code
- [`docs/ui-design.md`](docs/ui-design.md): màn hình, design tokens
- [`docs/decisions.md`](docs/decisions.md): nhật ký quyết định (ADR)
- [`docs/progress.md`](docs/progress.md): tiến độ, backlog

## Dự định sau MVP

Thêm loại dữ liệu (số tài khoản, thẻ, MST, hộ chiếu, BHXH…), nhận diện họ tên/địa chỉ, thêm định dạng (csv, pptx, pdf), chế độ dòng lệnh, so sánh 2 file, macOS.

## Giấy phép

[MIT](LICENSE) © 2026 Lê Dũng Tiến. Thư viện, font và icon bên thứ ba giữ giấy phép riêng của chúng (MIT, Apache-2.0, SIL OFL 1.1), xem trong app: **Cài đặt → Giấy phép mã nguồn mở**.
