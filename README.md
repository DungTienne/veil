<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/assets/logo-dark.svg">
  <img src="docs/assets/logo-light.svg" alt="Logo Veil" width="112" height="112">
</picture>

# Veil

**Che dữ liệu cá nhân trong file Word và Excel trước khi chia sẻ. Chạy hoàn toàn offline.**

[![Nền tảng: Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-B5560F)](#cài-đặt)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Avalonia 12](https://img.shields.io/badge/Avalonia-12-12161B)](https://avaloniaui.net/)
[![Giấy phép: MIT](https://img.shields.io/badge/license-MIT-0F7B0F)](LICENSE)

**Tiếng Việt** · [English](README.en.md)

[Tải về](https://github.com/DungTienne/veil/releases) · [Bắt đầu nhanh](#bắt-đầu-nhanh) · [Nhật ký thay đổi](CHANGELOG.md) · [Báo lỗi](https://github.com/DungTienne/veil/issues)

<img src="docs/assets/demo.gif" alt="Demo: chọn file Excel, duyệt các giá trị Veil phát hiện, xuất bản sạch, rồi so sánh file trước và sau" width="860">

</div>

## Giới thiệu

Trước khi gửi file cho đối tác hoặc đưa vào công cụ AI, bạn cần bỏ số điện thoại, email, số CCCD, số tài khoản... Làm tay bằng Find/Replace thì chậm, dễ sót và dễ làm hỏng định dạng.

Veil quét cả file, cho bạn duyệt từng kết quả, rồi xuất ra một **bản sạch mới, giữ nguyên định dạng**.

- **File gốc không bao giờ bị sửa.** Mọi thay đổi chỉ ghi ra file mới.
- **Offline hoàn toàn.** Không kết nối mạng, không gửi nội dung file, không thống kê sử dụng.
- **Không lưu giá trị nhạy cảm.** Nhật ký chỉ ghi tên file và số lượng. Giá trị phát hiện chỉ nằm trong bộ nhớ của phiên làm việc.

## Mục lục

- [Tính năng](#tính-năng)
- [Cài đặt](#cài-đặt)
- [Bắt đầu nhanh](#bắt-đầu-nhanh)
- [Dữ liệu nhận diện được](#dữ-liệu-nhận-diện-được)
- [Cách xử lý](#cách-xử-lý)
- [Giới hạn cần biết](#giới-hạn-cần-biết)
- [Cấu hình](#cấu-hình)
- [Phát triển](#phát-triển)
- [Lộ trình](#lộ-trình)
- [Đóng góp](#đóng-góp)
- [Giấy phép](#giấy-phép)

## Tính năng

- **Word và Excel**: `.docx`, `.xlsx`, `.xls`. Kéo thả file hoặc cả thư mục, quét song song nhiều file.
- **16 loại dữ liệu có sẵn**, mỗi kết quả kèm lý do phát hiện, độ tin cậy và ngữ cảnh.
- **Quy tắc riêng** theo 5 kiểu: từ khóa, mẫu (gồm regex), theo cột, điều kiện dòng, sau nhãn.
- **Duyệt trước khi xuất**: một số điện thoại xuất hiện 500 lần chỉ là một dòng. Bạn lọc, bỏ chọn từng vị trí hoặc đổi cách xử lý cho riêng một giá trị.
- **Mã giả nhất quán**: cùng một giá trị luôn thành cùng một mã trên cả lô file, nên dữ liệu vẫn đối chiếu được.
- **Xóa thông tin ẩn**: tác giả, công ty, comment, lịch sử sửa, ảnh xem trước; tùy chọn xóa thuộc tính tùy chỉnh và sheet ẩn.
- **Kiểm chứng sau khi xuất**: tự quét lại file mới và báo số phát hiện còn sót.
- **Báo cáo** `.xlsx` tóm tắt những gì đã xử lý, không chứa giá trị gốc.
- **Dán văn bản**: làm sạch một đoạn chữ để copy vào công cụ AI, không cần file.
- **Khôi phục sau khi AI sửa**: nhận file hoặc câu trả lời AI trả về, Veil đưa giá trị gốc trở lại thay cho mã giả mà giữ nguyên mọi thay đổi của AI. Bảng mã lưu trong file khóa `.veilkey` mã hóa bằng mật khẩu.
- **Bộ quy tắc và danh sách ngoại lệ** lưu thành JSON, nhập/xuất để chia sẻ.

<table>
  <tr>
    <td width="50%"><img src="docs/assets/review.png" alt="Màn Duyệt kết quả với danh sách giá trị và chi tiết một số điện thoại"></td>
    <td width="50%"><img src="docs/assets/paste-text.png" alt="Màn Dán văn bản với đoạn gốc và đoạn đã làm sạch"></td>
  </tr>
  <tr>
    <td align="center">Duyệt kết quả</td>
    <td align="center">Dán văn bản</td>
  </tr>
</table>

<sub>Ảnh minh họa chỉ dùng dữ liệu giả.</sub>

## Cài đặt

Cần Windows 10 hoặc 11, 64-bit. **Không cần quyền admin, không cần cài .NET.**

1. Vào trang [Releases](https://github.com/DungTienne/veil/releases), tải `Veil-<phiên bản>-win-x64.exe`.
2. Chạy file vừa tải. Veil là bản portable, không có bước cài đặt.

> [!NOTE]
> File chưa được ký số nên Windows SmartScreen có thể cảnh báo ở lần chạy đầu. Chọn **More info** → **Run anyway**.

Mỗi bản có kèm file `.sha256` để kiểm tra file tải về:

```powershell
Get-FileHash .\Veil-<phiên bản>-win-x64.exe -Algorithm SHA256
```

## Bắt đầu nhanh

1. Mở Veil, kéo thả file hoặc thư mục vào màn **Làm sạch file**. Veil quét ngay.
2. Bấm **Duyệt kết quả**, bỏ chọn những giá trị muốn giữ.
3. Bấm **Tiếp tục: Xuất file** rồi xuất. Bản sạch mặc định nằm trong thư mục con `Veil_cleaned` cạnh file gốc.

Chỉ có một đoạn chữ? Mở màn **Dán văn bản**, dán vào và copy kết quả.

## Dữ liệu nhận diện được

| Nhóm | Loại | Xử lý mặc định |
|---|---|---|
| Liên hệ | Số điện thoại Việt Nam, email | Mã giả |
| Giấy tờ tùy thân | CCCD, CMND, hộ chiếu, giấy phép lái xe, mã số thuế, BHXH, BHYT | Che toàn bộ |
| Tài chính | Số tài khoản ngân hàng, số thẻ | Mã giả |
| Khác | Ngày sinh, biển số xe | Che toàn bộ |
| | Địa chỉ IP, địa chỉ MAC | Mã giả |
| | Khóa API, token, khóa riêng, mật khẩu | Thay nhãn |

Số tài khoản, BHXH, giấy phép lái xe và ngày sinh chỉ được báo khi có từ khóa ở gần hoặc ở tiêu đề cột, để tránh nhầm với số thông thường.

## Cách xử lý

Chọn riêng cho từng loại dữ liệu:

| Cách | `0912345678` thành |
|---|---|
| Xóa hẳn | (rỗng) |
| Che toàn bộ | `**********` |
| Che một phần | `091****678` |
| Thay nhãn | `[SĐT]` |
| Mã giả nhất quán | `[SĐT_001]` |
| Dữ liệu giả cùng định dạng | `0387654321` |

## Giới hạn cần biết

> [!IMPORTANT]
> Không công cụ tự động nào bắt được mọi trường hợp. Hãy duyệt kết quả và xem lại bản sạch trước khi gửi đi.

- **Chưa tự nhận diện họ tên và địa chỉ.** Dùng quy tắc riêng theo cột, từ khóa hoặc sau nhãn cho các dữ liệu này.
- Không đọc chữ nằm trong ảnh.
- File `.xls` được xuất ra `.xlsx`: giữ giá trị và bố cục, mất một phần định dạng trình bày.
- Giao diện hiện chỉ có tiếng Việt.
- Khôi phục chỉ áp cho mã giả. Mã nằm trong dữ liệu đệm của biểu đồ/pivot chỉ đổi khi bạn làm mới dữ liệu trong Office. Lưu mật khẩu khóa hiện chỉ có trên Windows.

## Cấu hình

| Mục | Vị trí |
|---|---|
| Cài đặt | `%APPDATA%\Veil\settings.json` |
| Bộ quy tắc | `%APPDATA%\Veil\profiles\*.json` |
| Nhật ký | `%LOCALAPPDATA%\Veil\logs\` |

Đặt biến môi trường `VEIL_DATA_DIR` (đường dẫn tuyệt đối) để chuyển tất cả sang một thư mục khác, tiện cho kiểm thử.

## Phát triển

Cần .NET SDK 10.0.400 trở lên (xem [`global.json`](global.json)). Chạy ở thư mục gốc repo bằng PowerShell:

```powershell
git clone https://github.com/DungTienne/veil.git
cd veil
dotnet build Veil.slnx               # warning được coi là lỗi
dotnet run --project src/Veil.App    # chạy app
.\publish.ps1                        # tạo publish\Veil.exe (một file, self-contained)
```

Test chạy trên Microsoft Testing Platform, lọc theo phần cần kiểm:

```powershell
dotnet test --project tests/Veil.Core.Tests --filter-namespace "Veil.Core.Tests.Detection"
dotnet test --project tests/Veil.App.Tests --filter-namespace "Veil.App.Tests.ViewModels.Review"
```

<details>
<summary>Test hiệu năng</summary>

Sinh file giả khoảng 1 triệu ô, chỉ chạy khi bật biến môi trường:

```powershell
$env:VEIL_PERF = '1'
dotnet test --project tests/Veil.Core.Tests -c Release --filter-namespace "Veil.Core.Tests.Performance"
```

Số đo gần nhất trên máy 16 nhân: file Excel 30 sheet × 30.000 dòng quét trong 4,3 giây, RAM đỉnh 453 MB.

</details>

<details>
<summary>Phát hành bản mới</summary>

Đặt `<Version>` trong `src/Veil.App/Veil.App.csproj`, thêm mục phiên bản vào `CHANGELOG.md`, rồi push tag `vX.Y.Z`. [Workflow phát hành](.github/workflows/release.yml) sẽ build, chạy toàn bộ test, đóng gói và tạo Release nháp kèm file exe.

</details>

### Kiến trúc

```
src/Veil.Core/   lõi không phụ thuộc giao diện: đọc/ghi file, nhận diện, xử lý, pipeline
src/Veil.App/    ứng dụng Avalonia (MVVM)
tests/           Veil.Core.Tests, Veil.App.Tests (chỉ dùng dữ liệu giả)
docs/            yêu cầu, kiến trúc, quy ước, thiết kế, quyết định
mockups/         mockup HTML của giao diện
```

Ba điểm mở rộng chính: `IDocumentHandler` (định dạng file), `IDetector` (loại dữ liệu), `IRedactionStrategy` (cách xử lý).

Tài liệu: [yêu cầu](docs/requirements.md) · [kiến trúc](docs/architecture.md) · [quy ước code](docs/conventions.md) · [thiết kế giao diện](docs/ui-design.md) · [quyết định (ADR)](docs/decisions.md) · [tiến độ](docs/progress.md)

## Lộ trình

- [ ] Nhận diện họ tên và địa chỉ tiếng Việt (offline)
- [ ] So sánh khác biệt 2 file, đối chiếu trước và sau khi làm sạch
- [ ] Thêm định dạng: csv, txt, pptx, pdf
- [ ] Chế độ dòng lệnh
- [x] Khôi phục giá trị gốc từ mã giả, bằng file đối chiếu có mật khẩu
- [ ] macOS

## Đóng góp

Báo lỗi và đề xuất tính năng ở [Issues](https://github.com/DungTienne/veil/issues). Nếu muốn gửi Pull Request, hãy mở issue trao đổi trước và đọc [quy ước code](docs/conventions.md).

> [!WARNING]
> Đừng đính kèm file hoặc dữ liệu cá nhân thật vào issue. Hãy tạo lại lỗi bằng dữ liệu giả.

## Giấy phép

[MIT](LICENSE) © 2026 Lê Dũng Tiến.

Veil dùng [Avalonia](https://avaloniaui.net/), [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), [Open XML SDK](https://github.com/dotnet/Open-XML-SDK), [ExcelDataReader](https://github.com/ExcelDataReader/ExcelDataReader), [Serilog](https://serilog.net/), font [Be Vietnam Pro](https://github.com/bettergui/BeVietnamPro) và [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons). Các thành phần này giữ giấy phép riêng, xem trong app ở **Cài đặt → Giấy phép mã nguồn mở**.
