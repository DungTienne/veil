# Plan 24: Khôi phục dữ liệu đã che từ file/văn bản AI trả về (F16 + F19)

Người dùng duyệt 2026-12-21. Triển khai tuần tự bằng sub-agent Sonnet, mỗi đợt dừng cho người dùng xem.

## Quyết định đã chốt (2026-12-21)
1. Đưa F16 + F19 từ "Sau" vào làm ngay.
2. Chỉ khôi phục **mã giả** (`[SĐT_001]`). Bật "Cho phép khôi phục" ở màn Xuất thì lần xuất đó mọi quy tắc dùng mã giả.
3. File khóa `.veilkey` **bắt buộc mật khẩu**, 1 khóa cho cả lô, lưu trong thư mục dữ liệu app, giữ đến khi xóa tay; có Nhập/Xuất khóa để mang sang máy khác.
4. Mật khẩu nhập một lần rồi **lưu bằng Windows DPAPI** (gắn tài khoản Windows); Cài đặt có "Quên mật khẩu đã lưu". Khóa từ máy khác thì hỏi mật khẩu.
5. So khớp mềm (ngoặc, hoa/thường, dấu, khoảng trắng): mã đúng tự thay, mã biến dạng đưa vào danh sách **duyệt tay**.
6. Một mã ứng nhiều cách viết → trả về **cách viết gặp đầu tiên**.
7. Ô Excel gốc là số/ngày và cả ô chỉ còn đúng một mã → trả về **kiểu gốc**; mã giữa câu → thay dạng chữ.
8. Màn **"Khôi phục"** mới trên thanh điều hướng; màn Dán văn bản thêm nút "Khôi phục câu trả lời" dùng mã của phiên đang mở (F19).
9. Nút **"Copy lời dặn cho AI"** (giữ nguyên các mã `[XXX_nnn]`) ở màn Xuất (sau khi xuất) và Dán văn bản.

### Quyết định phát sinh (2026-12-21, sau đợt 3)
10. Màn Dán văn bản có công tắc **"Cho phép khôi phục", mặc định bật**: bật thì mọi giá trị trong phiên thành mã giả (như màn Xuất); tắt thì theo bộ quy tắc như cũ. Trạng thái công tắc lưu trong settings.
11. **Mã lạ chỉ báo khi viết đúng dạng** `[NHÃN_n]` (nhãn có trong khóa, số không có); dạng lệch của số không có trong khóa thì không báo, tránh báo nhầm chữ thường.

### Quyết định phát sinh (2026-12-21, sau đợt 4)
12. Word: khi **khôi phục**, giữ nguyên Track changes của AI (thay mã cả trong phần thêm/xóa); khi làm sạch vẫn chấp nhận mọi thay đổi như cũ.
13. Cách viết lưu trong khóa: **ưu tiên cách viết dạng chữ gặp đầu tiên**; chỉ khi mã chỉ xuất hiện ở ô số thì dùng cách viết của ô số. Ô số vẫn trả về giá trị thô đã lưu.
14. Ô ngày: ô đang có định dạng ngày → trả về kiểu ngày; định dạng khác → ghi chữ `dd/MM/yyyy`.
15. Khôi phục **tắt mọi bước dọn dẹp** của làm sạch: Word giữ object nhúng (OLE); Excel giữ giá trị tính sẵn của công thức, bộ nhớ đệm biểu đồ/pivot (thay mã trong đó nếu có; ô công thức có mã trong kết quả thì để Excel tính lại). Làm sạch giữ nguyên như cũ.

## Đề xuất của em (anh/chị comment nếu muốn đổi)
- File khôi phục ghi cạnh file AI trả về, hậu tố `_restored`, không bao giờ ghi đè; không đụng metadata file AI.
- Mã hóa: AES-GCM, khóa dẫn xuất PBKDF2-SHA256 (có sẵn trong .NET, không thêm thư viện). Phần đầu file khóa chỉ có id, ngày tạo, số mã; tên file nguồn nằm trong phần mã hóa.
- Thêm package `System.Security.Cryptography.ProtectedData` (Microsoft, MIT) cho DPAPI, bọc sau interface trong App để sau này làm macOS.
- Màn Khôi phục tự gợi ý khóa khớp nhất (khóa nào chứa nhiều mã có trong file nhất), người dùng vẫn chọn được khóa khác.
- Báo cáo khôi phục: đã thay, cần duyệt, mã có trong khóa nhưng AI làm mất, mã lạ không có trong khóa. Log chỉ ghi số đếm.
- Định dạng nhận: docx, xlsx, xls (qua handler sẵn có) và văn bản dán. Mục tiêu hiệu năng: khôi phục file 1 triệu ô cùng cỡ thời gian xuất (< 20 giây).

## Đợt 0: Mockup (giao diện đã chốt ở giai đoạn 4 nên phải duyệt trước)
- `mockups/restore.html`: chọn khóa, kéo thả file hoặc tab dán văn bản, danh sách cần duyệt, kết quả + báo cáo.
- Bổ sung `export.html` (công tắc "Cho phép khôi phục", hộp đặt mật khẩu, nút Copy lời dặn) và `paste-text.html` (nút Khôi phục câu trả lời). Chờ duyệt.

## Đợt 1: Tài liệu trước code
- ADR-019: phạm vi F16/F19; ngoại lệ có kiểm soát cho NFR "không lưu giá trị gốc" (chỉ khi bật, mã hóa, không log); DPAPI + package mới; thư mục mới `Core/Restoration/`; mở rộng `TextEdit` để handler xlsx ghi lại ô số/ngày (sửa ADR-011).
- Cập nhật requirements (chi tiết F16, F19, NFR), architecture (data model, luồng), ui-design (màn mới, nav).

## Đợt 2: Core - ghi nhận mã và file khóa
- `PseudonymMap` nhớ cách viết đầu tiên + kiểu ô gốc (số/ngày) của mỗi mã, xuất ra danh sách mục khôi phục; vẫn không in giá trị.
- `RecoveryKey` (model), `RecoveryKeyCipher` (AES-GCM + PBKDF2), `RecoveryKeyStore` (lưu/liệt kê/xóa/nhập/xuất trong thư mục dữ liệu, ghi nguyên tử).
- `ApplyService`: tùy chọn khôi phục → ép mã giả, trả về khóa sau khi xuất. Test round-trip mã hóa, sai mật khẩu, file hỏng.

## Đợt 3: Core - bộ tìm mã + khôi phục văn bản (F19)
- `TokenMatcher`: khớp đúng, khớp mềm (dùng `TextNormalizer.Fold`), mã lạ; chỉ tìm nhãn có trong khóa để tránh nhận nhầm.
- `TextRestorer` cho văn bản thuần, dùng chung cho Dán văn bản và tab văn bản của màn Khôi phục. Test các kiểu biến dạng.

## Đợt 4: Core - khôi phục file
- `RestoreService`: đọc file AI bằng handler có sẵn → tìm mã → `TextEdit` → `ApplyAsync` (chỉ sửa node chữ, giữ định dạng AI đổi).
- Handler xlsx ghi lại ô số/ngày khi cả ô là một mã. Test: file "AI đã sửa" (đổi font, thêm dòng/sheet, mã tách nhiều run, mã trong header/comment/công thức) → giá trị về đúng, định dạng còn nguyên. Test hiệu năng nếu chạm đường ghi.

## Đợt 5: App - phía xuất
- Màn Xuất: công tắc, hộp đặt mật khẩu (nhập 2 lần), dùng mật khẩu đã lưu, lưu khóa sau khi xuất, Copy lời dặn.
- `ISecretStore` (DPAPI), Cài đặt "Quên mật khẩu đã lưu". Test ViewModel.

## Đợt 6: App - màn Khôi phục + Dán văn bản
- `NavKey.Restore`, `RestoreViewModel`: danh sách khóa (xóa/nhập/xuất), mở khóa, chọn file/dán văn bản, duyệt mã biến dạng, xuất, báo cáo.
- Dán văn bản: nút Khôi phục câu trả lời. Chuỗi UI trong `Strings.resx`. Test ViewModel + smoke test headless (dữ liệu tạm `VEIL_DATA_DIR`).

## Đợt 7: Hoàn tất
- Build 0 warning, format, chỉ test phần liên quan; cập nhật progress, CHANGELOG `[Unreleased]`, README nếu cần; commit theo từng đợt.
