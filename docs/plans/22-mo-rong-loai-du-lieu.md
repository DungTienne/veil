# #22 Mở rộng loại dữ liệu tự nhận diện (F11 + loại đề xuất thêm)

## Context
v0.1.0 chỉ tự nhận diện 4 loại (SĐT, Email, CCCD, CMND). F11 (đang xếp "Sau") gồm STK, số thẻ, MST, hộ chiếu, BHXH,
ngày sinh, biển số. Người dùng muốn làm ngay, kèm thêm BHYT, GPLX, IP/MAC, bí mật kỹ thuật (khóa API, token, mật khẩu).
Kết quả mong muốn: các loại mới hoạt động như "loại có sẵn" (bật/tắt, cách xử lý riêng, tin cậy, từ khóa ngữ cảnh,
allowlist, mã giả, dữ liệu giả, báo cáo, kiểm chứng F20). Không được nhận nhầm tràn lan, quét vẫn đạt NFR, bộ quy tắc
cũ vẫn dùng được. Lưu plan vào `docs/plans/22-mo-rong-loai-du-lieu.md` khi bắt đầu triển khai.

## Quyết định của người dùng (2026-12-17)
1. Thêm cả 4 loại đề xuất: **Bí mật kỹ thuật, BHYT, GPLX, IP/MAC**. Tổng cộng 12 loại mới (IP và MAC tách 2 loại để nhãn đúng), tức 16 loại có sẵn.
2. **Bắt buộc có từ khóa** cho loại không có cấu trúc (STK, BHXH, GPLX, ngày sinh). Từ khóa nằm trong 30 ký tự trước hoặc ở tiêu đề cột, như hiện nay.
3. Bộ quy tắc cũ: **tự thêm loại mới, bật sẵn**, với cách xử lý mặc định. Báo một lần.
4. Giao diện **gom theo nhóm**: Liên hệ / Giấy tờ tùy thân / Tài chính / Khác. Thêm 2 màu chip mới vào design tokens (ghi ADR-017).
5. Cách xử lý mặc định **theo nhóm**:
   - STK, thẻ, IP, MAC → mã giả `[STK_001]`, `[THẺ_001]`, `[IP_001]`, `[MAC_001]`.
   - MST, hộ chiếu, BHXH, BHYT, GPLX, biển số, ngày sinh → che toàn bộ.
   - Bí mật → thay nhãn `[BÍ_MẬT]`.
6. Ô Excel kiểu Ngày: **quét khi tiêu đề cột có từ khóa ngày sinh**. Ô bị xử lý trở thành ô chữ.
7. MST:
   - Có từ khóa → Cao. Áp cho 10 số, `10 số-3 số` và 12 số; 12 số có từ khóa MST được báo là MST.
   - Không có từ khóa: chỉ dạng `-NNN` có số kiểm tra đúng → Trung bình.
   - 10 số trơn không có từ khóa → bỏ qua.
8. Che một phần **theo loại**:
   - Thẻ, STK: giữ 4 số cuối.
   - Ngày sinh: giữ năm.
   - Biển số: giữ mã tỉnh.
   - Bí mật: giữ tiền tố.
   - Còn lại: giữ 3 ký tự cuối.
   - Vẫn áp luật "che ít nhất một nửa".
9. Trùng khít một đoạn: **loại có từ khóa thắng**. Nếu không bên nào có, hoặc cả hai đều có, thì giữ luật cũ (Cao thắng, rồi thứ tự quy tắc).
10. Bí mật gồm đủ 4 nhóm:
    - khóa API có tiền tố;
    - JWT, Bearer, khóa riêng PEM;
    - mật khẩu sau nhãn;
    - chuỗi kết nối hoặc URL có mật khẩu.
11. Ngày sinh nhận các dạng: số (`dd/mm/yyyy`, `d-m-yyyy`, `dd.mm.yyyy`, `yyyy-mm-dd`), chữ (`ngày 05 tháng 3 năm 1990`) và chỉ năm (khi có từ khóa "năm sinh").

## Đặc tả nhận diện từng loại (đưa vào requirements F02/F11)
| Loại (`FindingKind`) | Nhóm | Định dạng | Tin cậy | Từ khóa (không dấu, nguyên từ) |
|---|---|---|---|---|
| `PaymentCard` | Tài chính | 13-19 số, liền hoặc nhóm cách nhau bằng 1 dấu cách/gạch. Đầu số Visa 4, MC 51-55/2221-2720, Amex 34/37 (15 số), JCB 3528-3589, UnionPay 62, Napas 9704 (16/19). **Luhn đúng**; riêng 9704 sai Luhn thì cần từ khóa | Cao | số thẻ, thẻ, card, visa, mastercard, atm, napas |
| `BankAccount` | Tài chính | 6-19 số, liền hoặc nhóm cách/chấm/gạch. **Bắt buộc từ khóa** | Cao | stk, số tài khoản, tài khoản, tk, account, a/c, kèm tên ngân hàng phổ biến (vietcombank, vcb, techcombank, bidv, vietinbank, agribank, mbbank, acb, tpbank, vpbank, sacombank, hdbank, vib, shb, ocb, msb, seabank…) |
| `TaxCode` | Giấy tờ | 10 số, `10-3`, 12 số. Số kiểm tra: trọng số 31,29,23,19,17,13,7,5,3; kiểm = 10 − (tổng mod 11), kết quả 10 là sai. Đã thử đúng trên 3 MST công khai (FPT, Vinamilk, Viettel), cần đưa vào test | xem QĐ 7 | mst, mã số thuế, mã số doanh nghiệp, tax code |
| `Passport` | Giấy tờ | 1 chữ in hoa + 7 số (VN). Có từ khóa thì nhận 1-2 chữ + 6-9 số (hộ chiếu nước ngoài) | Từ khóa → Cao; không từ khóa và chữ đầu là B/C/N → Trung bình; trường hợp khác cần từ khóa | hộ chiếu, passport, số hc |
| `SocialInsurance` | Giấy tờ | 10 số. **Bắt buộc từ khóa** | Cao | bhxh, bảo hiểm xã hội, sổ bhxh, mã số bhxh |
| `HealthInsurance` | Giấy tờ | Mẫu cũ: 2 chữ + mức 1-5 + 12 số (15 ký tự). Thẻ mới 10 số khi có từ khóa BHYT | Mẫu 15 ký tự → Cao; 10 số + từ khóa → Cao | bhyt, bảo hiểm y tế, thẻ bhyt |
| `DriverLicense` | Giấy tờ | 12 số; có từ khóa thì nhận thêm 0-2 chữ + 6-12 số (mẫu cũ). **Bắt buộc từ khóa** | Cao | gplx, giấy phép lái xe, bằng lái, driver license/licence |
| `DateOfBirth` | Khác | Theo QĐ 11. Ngày phải hợp lệ, năm ≥ 1900 và không ở tương lai. **Bắt buộc từ khóa** | Cao | ngày sinh, sinh ngày, ngày tháng năm sinh, ns, dob, date of birth, birthday; năm sinh (chỉ cho dạng chỉ năm) |
| `LicensePlate` | Khác | Mã tỉnh 11-99 + seri (1-2 chữ, có thể thêm 1 số, hoặc LD/NG/QT/NN…). Dạng đủ (`30A-123.45`, `59X1-123.45`, `29LD-12345`, cho phép dấu cách) → Cao không cần từ khóa. Dạng liền `30A12345` cần từ khóa | Cao | biển số, bks, bsx, biển kiểm soát |
| `IpAddress` | Khác | IPv4 4 phần 0-255, có thể kèm `/nn`. Nếu cả 4 phần đều 1 chữ số (`1.2.3.4`, thường là số mục hoặc phiên bản) thì cần từ khóa. IPv6 (có `::` hoặc ≥ 5 nhóm hex, loại dạng giờ `12:30:45`) | IPv4 không từ khóa → Trung bình, có từ khóa → Cao; IPv6 → Cao | ip, địa chỉ ip, server, host, máy chủ, gateway |
| `MacAddress` | Khác | 6 cặp hex cùng một dấu ngăn `:` hoặc `-`, hoặc dạng `xxxx.xxxx.xxxx` | Cao | mac |
| `Secret` | Khác | (a) tiền tố: `AKIA`/`ASIA`+16, `ghp_/gho_/ghu_/ghs_/ghr_`+36, `github_pat_…`, `AIza`+35, `xox[abprs]-…`, `sk-…`/`sk-ant-…` ≥ 20, `sk_live_/rk_live_…`; (b) JWT `eyJ…\.…\.…`, `Bearer <≥16 ký tự>`, khối `-----BEGIN … PRIVATE KEY-----…END` trong cùng đoạn; (c) giá trị sau nhãn (mật khẩu, mk, password, pass, pwd, otp, mã pin, api key, secret, token) tới khoảng trắng, kể cả `Password=…;`/`Pwd=…;` trong chuỗi kết nối; (d) `scheme://user:pass@host` → chỉ phần `pass` | Cao | (chính là nhãn ở mục c) |
- Hạn chế đã biết (ghi vào requirements):
  - Khối PEM bị tách mỗi dòng một đoạn (file txt, các đoạn Word) thì chỉ bắt được dòng BEGIN/END. Dòng thân base64 dài đúng 64 ký tự chỉ xét khi có dòng BEGIN ngay trong cùng đoạn.
  - Mật khẩu có khoảng trắng chỉ lấy tới khoảng trắng đầu tiên.

## Cách làm (tái sử dụng code sẵn có)
**Core - nền chung**
- `Model/FindingKind.cs`: thêm 12 giá trị. JSON lưu dạng chuỗi nên không vỡ file cũ.
- Mới: `Model/FindingCategory.cs` (Contact, Identity, Finance, Other, Custom) + `Model/FindingKinds.cs`.
  - `CategoryOf(kind)`.
  - `BuiltInOrder`: thứ tự hiển thị dùng chung. Thay các mảng lặp lại ở `RulesViewModel._builtInOrder`, `PasteTextViewModel`, `ExportViewModel`.
  - `IsNumeric(kind)`.
- `ValueKey.For`: có thêm khóa riêng theo loại.
  - SĐT: giữ `NormalizeNumber`.
  - Số giấy tờ/tài chính khác: chỉ lấy chữ số, không đổi `84→0`.
  - Hộ chiếu, biển số, BHYT: chữ/số viết hoa, bỏ dấu ngăn.
  - Ngày sinh: `yyyy-mm-dd`.
  - Secret: giữ nguyên, phân biệt hoa/thường.
  - `Allowlist` lưu thêm tập "chỉ chữ số" và tập "chữ/số viết hoa" để so đúng theo từng loại.
- `ContextKeywords`: thêm các tập từ khóa ở bảng trên. Detector cần từ khóa dùng `Match()` sẵn có (cửa sổ 30 ký tự + tiêu đề cột).
- `Pipeline/OverlapResolver.cs`: khi 2 đoạn trùng khít, đoạn có `FindingEvidence.ContextKeyword|ColumnHeader` thắng trước khi so tin cậy (QĐ 9).
- `Redaction/Masking.MaskPartial`, `DefaultLabels` (STK, THẺ, MST, HỘ_CHIẾU, BHXH, BHYT, GPLX, NGÀY_SINH, BIỂN_SỐ, IP, MAC, BÍ_MẬT), `FakeValueGenerator` (giữ bố cục như hiện nay):
  - Thẻ: giữ số đầu mạng thẻ và Luhn đúng.
  - MST: số kiểm tra đúng, giữ `-NNN`.
  - BHYT: giữ 2 chữ + mức.
  - Hộ chiếu: giữ chữ đầu.
  - Biển số: mã tỉnh ngẫu nhiên 11-99, giữ hình dạng seri.
  - Ngày sinh: cùng dạng viết, tuổi 18-70.
  - IP: dải tài liệu (192.0.2.x, 198.51.100.x, 203.0.113.x; IPv6 `2001:db8::`).
  - MAC: địa chỉ quản trị cục bộ (`02:…`).
  - Secret: giữ tiền tố, phần còn lại theo `Shape`.
  - STK/BHXH/GPLX: số ngẫu nhiên cùng độ dài.
- `Profiles/DefaultProfile`: 16 quy tắc có sẵn, id dạng `builtin.<kebab>`, cách xử lý theo QĐ 5.
- Mới: `Profiles/BuiltInRuleUpgrade.AddMissing(profile)`. Gọi trong `ProfileStore` khi nạp và khi nhập file.
  - Thêm loại còn thiếu (bật, cách xử lý mặc định, đặt sau các quy tắc có sẵn hiện có), ghi lại nguyên tử.
  - Trả về số loại đã thêm. `IActiveProfileService` phát sự kiện để màn Làm sạch file hiện InfoBar một lần: "Đã thêm N loại dữ liệu mới vào bộ quy tắc".
- Detector mới trong `Detection/`, theo khuôn `CitizenIdDetector`/`LegacyIdDetector`:
  - `[GeneratedRegex]`, lọc nhanh bằng `IndexOfAnyInRange` hoặc `IndexOf`, `Evidence = Format | keyword`.
  - Đăng ký trong `BuiltInDetectors.Create`.
  - Hàm kiểm tra dùng chung: `Luhn`, `TaxCodeChecksum`, `VietnamDate`.
  - Phần "sau nhãn" của Secret dùng lại logic khớp nhãn của `LabelDetector` và `ComposedText`.
- Ô ngày Excel (QĐ 6):
  - `CellContent` thêm `CellTextKind.Date`, trả về chữ `dd/MM/yyyy`, có tính hệ ngày `date1904`.
  - `WorksheetReader` chỉ phát đoạn cho ô ngày khi tiêu đề cột khớp từ khóa ngày sinh. Đoán dòng tiêu đề vẫn coi ô ngày như cũ (không phải ô chữ).
  - `WorksheetWriter` đọc cùng chữ đó. Chỉ ô có edit mới bị ghi thành ô chữ, giống ô số hiện nay.
  - File .xls đi qua `XlsToXlsxConverter`, vốn giữ định dạng ngày, nên tự có tính năng này.

**App**
- Tokens: thêm `--kind-finance` và `--kind-other` (sáng/tối) trong `mockups/styles.css` và `Tokens.axaml`. Thêm icon Fluent mới (thẻ/ngân hàng, lịch, xe, mạng, khóa) dạng path như icon hiện có.
- Cập nhật mockup trước khi code: `mockups/rules.html` (4 mục theo nhóm) và mockup màn Duyệt (ô lọc Tài chính, Khác).
- `KindChip`:
  - Nhóm màu lấy theo `FindingKinds.CategoryOf`, có thêm `IsFinance` và `IsOther`.
  - Icon riêng từng loại.
- `RulesView/RulesViewModel`:
  - Danh sách loại có sẵn chia 4 mục có tiêu đề.
  - `BuiltInRuleRowViewModel` có tiêu đề và chú thích cho 12 loại mới.
  - `RedactionMethodTexts` có ví dụ cho 12 loại mới.
- `ReviewViewModel.Filtering`:
  - Ô lọc gồm Tất cả, SĐT, Email, Giấy tờ, Tài chính, Khác, Quy tắc riêng, Tin cậy TB.
  - Tìm theo chữ số áp cho mọi loại số.
- Cập nhật theo loại/nhóm mới: `EvidenceFormatter`, `CleanFilesViewModel` (đếm), `ExportViewModel`, `PasteTextViewModel` (chip), `ProfileSummaryFormatter`, `ReportText`.
- Chuỗi mới trong `Strings.resx` (tên loại, tiêu đề/chú thích, lý do, ô lọc, InfoBar nâng cấp).

## Chia đợt (sub-agent Sonnet, **tuần tự**, commit sau mỗi đợt; trước mỗi commit: build 0 warning, format, test phần liên quan)
1. **Core nền:**
   - enum, `FindingCategory/FindingKinds`, ValueKey/Allowlist theo loại;
   - Masking, Labels, Fake (khung + loại số đơn giản), DefaultProfile;
   - `BuiltInRuleUpgrade` + ProfileStore, OverlapResolver ưu tiên từ khóa.
   - Test: `Veil.Core.Tests` namespace Detection (ValueKey/Allowlist), Redaction, Profiles, Pipeline (OverlapResolver).
2. **Detector có cấu trúc:** PaymentCard, TaxCode, Passport, HealthInsurance, LicensePlate, IpAddress, MacAddress, kèm fake/mask riêng. Test từng lớp detector mới + Redaction.
3. **Detector cần từ khóa + ô ngày Excel:** BankAccount, SocialInsurance, DriverLicense, DateOfBirth; ô ngày xlsx/xls. Test detector mới, `Documents.Xlsx`, `Documents.Xls` (lọc phần ô ngày/đọc/ghi).
4. **Secret:** 4 nhóm, kèm test nhận nhầm (base64 ảnh, UUID, hash, mã phiên bản).
5. **App:** tokens/icon/mockup, KindChip, màn Quy tắc chia mục, ô lọc màn Duyệt, chip/đếm/báo cáo/tóm tắt, InfoBar nâng cấp bộ quy tắc. Test `Veil.App.Tests` namespace Rules, Review, CleanFiles, PasteText, Export, Services.
6. **Kiểm chứng + tài liệu:**
   - Chạy test hiệu năng (đường quét thay đổi).
   - Smoke test headless với `VEIL_DATA_DIR` tạm, kèm thử bộ quy tắc v0.1.0 được nâng cấp.
   - Cập nhật tài liệu.

## Tài liệu cần cập nhật (đợt 6)
- `requirements.md`: F11 → đã làm, bảng F02 mở rộng + chính sách mới + hạn chế đã biết, F04 che một phần/nhãn/giả theo loại, F07 so chuẩn hóa theo loại.
- `architecture.md` §3 §4: FindingCategory, BuiltInRuleUpgrade, ô ngày Excel.
- `decisions.md` ADR-017: nhóm loại dữ liệu + 2 token màu, tự nâng cấp bộ quy tắc bật sẵn, từ khóa thắng khi trùng khít.
- `ui-design.md`: tokens, mục Quy tắc theo nhóm, ô lọc Duyệt; `mockups/`.
- `CHANGELOG.md` [Unreleased], `progress.md` (backlog #22, Đã xong, Nhật ký phiên), `docs/plans/22-mo-rong-loai-du-lieu.md`.

## Kiểm chứng
- Mỗi đợt chỉ chạy test liên quan, ví dụ `dotnet test --project tests/Veil.Core.Tests --filter-class "Veil.Core.Tests.Detection.PaymentCardDetectorTests"`. Mỗi detector có test đúng, nhận nhầm, biên và từ khóa ở tiêu đề cột. Độ phủ Detection ≥ 80% (`--coverlet-include "[Veil.Core]Veil.Core.Detection.*"`).
- Test đầu-cuối xlsx/docx chứa đủ 12 loại mới:
  - quét, xuất, kiểm chứng F20 báo 0 phát hiện còn sót;
  - hash file gốc không đổi;
  - log không chứa giá trị gốc.
- Ô ngày ở cột "Ngày sinh" bị che, ô ngày ở cột khác không bị đụng.
- Bộ quy tắc JSON v0.1.0 (4 loại) nạp lên có đủ 16 loại, bật sẵn, ghi lại file và chỉ báo một lần.
- Test hiệu năng: `$env:VEIL_PERF='1'` + `Veil.Core.Tests.Performance` và `Veil.App.Tests.Performance` (Release) vẫn đạt NFR ở requirements §6.
- Smoke test headless (`agent-desktop`, `VEIL_DATA_DIR` tạm):
  - màn Quy tắc hiện 4 mục / 16 loại;
  - Dán văn bản có mẫu đủ loại → chip đúng nhóm màu;
  - Làm sạch → Duyệt (ô lọc Tài chính/Khác) → Xuất.
