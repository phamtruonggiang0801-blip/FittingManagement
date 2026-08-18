# 🎯 CÒN LẠI CẦN TEST: BƯỚC 4, 7, 8, 16 — làm theo phần này

> ✅ **Đã PASS (2026-08-13):** bước 9–15 — toàn bộ UI tab Fitting Manager.
>
> 🔴 **Bước 7 PHẢI CHẠY LẠI.** Lần trước PASS theo tiêu chí cũ ("mất block cũng được, miễn dữ liệu
> còn"). Ngày 2026-08-13N tiêu chí đổi: **block đã vào catalog không được phép purge**, vì NOD giữ
> được dữ liệu nhưng không giữ hình học.
>
> Còn lại: **bước 4** (gom nhóm) · **bước 7** (chống purge — kỳ vọng mới) ·
> **bước 8** (copy sang bản vẽ khác) · **bước 16** (palette theo từng bản vẽ).
>
> Phần đầy đủ vẫn nằm dưới cùng; phần này là bản chi tiết hoá cho các bước còn thiếu.

## Chuẩn bị chung

1. Khởi động lại AutoCAD (bắt buộc nếu đã NETLOAD bản khác trong phiên).
2. `NETLOAD` → `bin\Debug\MCG_FittingManagement_20260813_195209.dll`
3. Bật **DebugView** (Admin, *Capture Global Win32*), lọc chuỗi `[Fitting`.
4. Mở một bản vẽ, `SAVEAS` ra bản copy tên **`T478_A.dwg`** (đặt tên rõ để lát nữa khỏi lẫn).
5. Bản vẽ này cần **ít nhất 2 fitting, trong đó 1 fitting có ≥ 2 view block**
   (vd `CAS-0010334_tv` + `CAS-0010334_sv`). Chưa có thì Add from CAD thêm.

---

## BƯỚC 4 — Scan đọc lại đúng và GOM NHÓM đúng

> Kiểm: ghi NOD → đọc lại → gom nhiều view về 1 fitting theo `FittingGuid`.

### 4.1 Đếm trước khi scan
Đếm tay: bản vẽ đang có bao nhiêu **view block** fitting, thuộc bao nhiêu **fitting** riêng biệt.
Ví dụ `CAS-0010334_tv/_sv/_fv` + `CAS-0011125_tv` ⇒ **4 view block / 2 fitting**.

### 4.2 Scan
**Làm:** tab **Fitting Manager** → tick **cả hai** ô lọc → xoá trắng ô 🔍 → bấm **Scan**

✅ **Phải khớp cả 4 điều:**

| # | Kiểm | Đúng là |
|---|---|---|
| a | Dòng trạng thái | `N fitting / M view block.` — **N và M khớp con số bạn đếm ở 4.1** |
| b | Cột **File Name** | `CAS-0010334` — **KHÔNG có hậu tố** `_tv` / `_sv` / `_fv` |
| c | Số dòng trên bảng | đúng bằng **N** (số fitting), không phải M |
| d | Log DebugView | `[FittingScanService] Scan THÀNH CÔNG — M record, N fitting, 0 block bổ sung vào NOD.` |

### 4.3 Xác nhận nhóm bằng Properties pane
**Làm:** click vào dòng `CAS-0010334` → xem pane **PROPERTIES** dưới đáy

✅ Dòng **Views** ghi `3 (fv, sv, tv)` (hoặc đúng số view fitting đó có).
✅ Dòng **Block Name** hiện tên của view đại diện.

> Đây là bằng chứng trực tiếp cho việc gom nhóm: 1 dòng trên bảng đang đại diện cho 3 view block.

### ❌ Chẩn đoán khi fail

| Triệu chứng | Nguyên nhân |
|---|---|
| Mỗi view thành 1 dòng riêng, cột **Part Complete ID** đều **trống** | Vault không tra được ⇒ không có Part ID để gom. Xem log `[FittingManagementService] Vault ✗`. Gom dự phòng theo File Name lẽ ra phải cứu được — nếu vẫn tách thì là bug, báo lại. |
| Mỗi view 1 dòng, Part ID **có** và **giống nhau** | Bug gom nhóm thật. Gửi log `[FittingRecordWriter]`. |
| Mỗi view 1 dòng, nhưng block thêm từ **trước 2026-08-13** | **Dữ liệu cũ**, không phải bug. Mỗi view mang `FittingGuid` riêng từ bản cũ. Khắc phục: chuột phải → **Delete from Catalog…** → **Add from CAD** lại. |
| `N fitting` đúng nhưng `M view block` thiếu | Có view block chưa được ghi. Vào Properties → Select Object chọn view bị thiếu, xem mục 4/5. |

---

## BƯỚC 7 — ⭐⭐⭐ PURGE: BÀI TEST QUYẾT ĐỊNH — 🔴 PHẢI CHẠY LẠI

> ⚠️ **Kỳ vọng đã ĐỔI ngày 2026-08-13N.** Lần chạy trước PASS theo tiêu chí cũ
> ("mất block cũng được, miễn dữ liệu còn"). Tiêu chí mới chặt hơn: **block đã vào catalog không
> được phép purge**. Vì vậy phải chạy lại toàn bộ bước 7.
>
> Hai lớp phòng vệ, kiểm cả hai:
> | Lớp | Giữ cái gì | Bước |
> |---|---|---|
> | Hard pointer trong NOD | **HÌNH HỌC** (định nghĩa block) | 7.4 |
> | Xrecord JSON trong NOD | **DỮ LIỆU** (Part ID, Position…) | 7.5 |

### 7.1 Ghi lại hiện trạng
**Làm:** bấm **Scan**, chụp màn hình bảng hoặc chuột phải → **Export Table to CSV…**

Ghi lại: tên fitting sẽ đem đi purge + số Position của nó.

### 7.2 Chọn nạn nhân và xoá INSTANCE
> `PURGE` **chỉ xoá block không còn được tham chiếu**. Không xoá instance trước thì PURGE không
> đụng gì và bài test **vô nghĩa** (dễ ngộ nhận là PASS).

**Làm:**
1. Chọn 1 fitting trên bảng → bấm nút **⌖** để zoom tới nó (block được chọn sẵn).
2. Nhấn phím **Delete** trên bàn phím (hoặc gõ `ERASE` → Enter) để xoá hình khỏi Model Space.
3. Nếu fitting có nhiều view / nhiều vị trí: **bấm ⌖ lại** để sang vị trí kế tiếp và xoá **HẾT**.
   Bấm ⌖ tới khi trạng thái báo *"Fitting chưa được đặt ra bản vẽ…"* ⇒ đã sạch instance.

### 7.3 Kiểm định nghĩa block vẫn còn
**Làm:** gõ `INSERT` (hoặc `-INSERT` → `?` → `*`) và tìm tên block đó trong danh sách.

✅ Tên block **vẫn còn** ⇒ đúng trạng thái cần thiết cho bài test: định nghĩa còn, instance hết.

### 7.4 ⭐⭐⭐ PURGE — kỳ vọng ĐÃ ĐẢO NGƯỢC từ 2026-08-13N

> **Trước đây:** chấp nhận block bị purge, miễn dữ liệu trong NOD sống sót.
> **Từ nay:** block đã vào catalog **KHÔNG ĐƯỢC PHÉP purge**. NOD giữ được *dữ liệu* nhưng không
> giữ *hình học*; mất định nghĩa block là Insert không vẽ lại được view đó nữa.

**Bắt buộc bấm Scan ít nhất một lần trước bước này** — cơ chế chống purge được gắn lúc Add và tự
vá lúc Scan.

**Làm:** gõ `PURGE` → tick **Blocks** → **Purge All**.

✅ **PASS:** các block fitting **KHÔNG xuất hiện** trong danh sách purge được, hoặc purge xong
kiểm lại bằng `INSERT` thì tên block **vẫn còn**.

Log lần Scan trước đó phải thấy (chỉ khác 0 ở lần đầu vá dữ liệu cũ):
```
[FittingCatalogStore] Đã gắn chống purge cho N block.
```

❌ **FAIL — block fitting vẫn bị purge mất:** hard pointer (DXF 340) không ngăn được purge trên
bản AutoCAD này. Gửi lại kết quả, sẽ phải đổi sang cách khác (giữ một BlockReference ẩn).

### 7.5 Dữ liệu vẫn phải sống sót kể cả khi block mất

> Lớp phòng vệ thứ hai. Chống purge là để giữ HÌNH; NOD là để giữ DỮ LIỆU. Kể cả block biến mất
> bằng đường khác (xoá bằng script, bản vẽ do bản cũ tạo…) thì dữ liệu vẫn phải còn.

**Làm:** bấm **Scan**

✅ Fitting **VẪN CÒN** trên bảng, **giữ nguyên Position** đã ghi ở 7.1.
✅ Log `[FittingCatalogStore] ReadAll: … record.` đủ số như trước khi purge.

❌ **Fitting BIẾN MẤT khỏi bảng:** gửi ngay log từ dòng `[FittingScanService] Bắt đầu Scan` +
số `ReadAll` trước và sau. **Không test tiếp** — đây là lỗi kiến trúc.

### 7.5b Gỡ khỏi catalog thì purge được trở lại

> "Nằm trong catalog" ⇔ "được bảo vệ". Không có đường gỡ thì bản vẽ phình mãi không dọn được.

**Làm:** chuột phải một fitting → **Delete from Catalog…** → xoá hết instance của nó → `PURGE`.

✅ Lần này block **purge được**.
❌ Vẫn không purge được ⇒ `Remove` chưa gỡ hết tham chiếu, báo lại.

### 7.6 Bền vững sau purge
**Làm:** `SAVE` → `CLOSE` → mở lại `T478_A.dwg` → **Scan**

✅ Fitting đã purge **vẫn còn** ⇒ NOD thực sự nằm trong file `.dwg`, không phải chỉ trong RAM.

---

## BƯỚC 8 — ⭐⭐ Copy block sang bản vẽ khác (reconcile)

> Kiểm: Xrecord **đi theo block** khi copy-paste, và `ReconcileFromBlocks` tự đăng ký lại vào NOD
> của bản vẽ mới. Đây là cơ chế làm cho mô hình template drawing chạy được.

> ℹ️ Lỗi "đổi bản vẽ vẫn thấy dữ liệu bản vẽ cũ" **đã sửa** (xem bước 16). Sang bản vẽ mới, bảng
> phải TRỐNG cho tới khi bấm Scan. Nếu vẫn thấy fitting của bản vẽ cũ ⇒ báo lại.

### 8.1 Chuẩn bị
Ở `T478_A.dwg`: chọn một fitting **CÒN instance** (đừng lấy fitting vừa purge ở bước 7).
Ghi lại **File Name + Part Complete ID + Position** của nó.

### 8.2 Copy
**Làm:** chọn block đó trên bản vẽ → `COPYCLIP` (Ctrl+C)

### 8.3 Paste sang bản vẽ mới
**Làm:** `NEW` (tạo bản vẽ trắng) → `PASTECLIP` (Ctrl+V) → đặt xuống một điểm bất kỳ.

### 8.4 Kết luận
**Làm:** `MCG_Fitting` → tab **Fitting Manager** → tick cả hai ô lọc → **Scan**

✅ **PASS:**
- Fitting hiện ra trên bảng của bản vẽ MỚI.
- **File Name / Part Complete ID / Position giống hệt** những gì ghi ở 8.1 — dữ liệu đi theo block,
  không phải tạo mới.
- Trạng thái có phần **`(+N block từ bản vẽ khác)`**.
- Log: `[FittingCatalogStore] Reconcile: đăng ký bổ sung N record từ block ngoài.`

### 8.5 Reconcile chỉ chạy MỘT lần
**Làm:** bấm **Scan** lần thứ hai.

✅ Trạng thái **KHÔNG còn** phần `(+N block từ bản vẽ khác)`.
✅ Log đổi thành `[FittingCatalogStore] Reconcile: NOD đã đầy đủ, không cần bổ sung.`

> Nếu lần nào scan cũng báo `+N` ⇒ ghi NOD trong lúc reconcile thất bại, dữ liệu không được giữ.

### 8.4b ⭐ Add from CAD trên block vừa paste — KHÔNG được hỏi quét Vault

> Kiểm bản vá 2026-08-13K: block mang sẵn Xrecord không phải là "block mới".

**Làm:** ở bản vẽ MỚI (bản đã paste) → **Add ▾** → **Add from CAD** → chọn block vừa paste

✅ **PASS:**
- **KHÔNG** hiện hộp thoại *"Block mới — chưa có metadata"*.
- **KHÔNG** hiện hộp thoại *"Thêm vào nhóm nào?"* (nhóm đã đi theo Xrecord).
- Dòng lệnh có phần **`N block mang sẵn dữ liệu từ bản vẽ khác`**.
- Log: `[FittingRecordWriter] Classify: 0 block mới, N block mang sẵn dữ liệu, 0 block đã có`.

✅ **Kiểm định danh giữ nguyên:** Properties → Select Object trên block ở **cả hai bản vẽ** →
`FittingGuid` và `BlockGuid` phải **GIỐNG HỆT NHAU**.

❌ **Nếu vẫn hỏi quét Vault** ⇒ `Classify` không đọc được Xrecord. Kiểm Properties mục 4 xem block
có Xrecord thật không.
❌ **Nếu `FittingGuid` khác nhau** ⇒ `BuildRecord` không tái dùng định danh — cùng một fitting sẽ
thành hai fitting khác nhau giữa hai bản vẽ, phá mô hình template drawing. Báo ngay.

### 8.6 Bền vững ở bản vẽ mới
**Làm:** `SAVEAS` thành `T478_B.dwg` → `CLOSE` → mở lại → **Scan**

✅ Fitting vẫn còn, không cần reconcile lại.

### ❌ Chẩn đoán khi fail

| Triệu chứng | Nguyên nhân |
|---|---|
| Bảng trống sau khi Scan | Xrecord không đi theo block khi copy-paste. Kiểm: Properties → Select Object chọn block vừa paste, xem **mục 4 (Xrecord trên block)** có dữ liệu không. Mục 4 trống ⇒ AutoCAD không mang ExtensionDictionary qua clipboard. |
| Fitting hiện nhưng **Part ID / Position trống** | Xrecord qua được nhưng payload hỏng. Xem log `[FittingXrecordCodec] LỖI Read`. |
| Fitting hiện nhưng là **bản ghi mới** (Position trống, GUID khác) | Reconcile không nhận ra, đã cấp định danh mới. So `BlockGuid` ở Properties giữa 2 bản vẽ — phải **giống nhau**. |

---

## BƯỚC 16 — ⭐⭐ Palette theo TỪNG BẢN VẼ (mới làm, chưa test lần nào)

> Kiểm: "palette mở ở bản vẽ nào thì chỉ valid cho bản vẽ đó".
> Cần **2 bản vẽ**: `T478_A.dwg` (đã có fitting) và một bản vẽ **B** khác (trắng cũng được).

### 16.1 Dữ liệu không lẫn giữa 2 bản vẽ
**Làm:**
1. Ở **A**: `MCG_Fitting` → **Scan** → bảng có fitting.
2. Chuyển sang **B** (click tab bản vẽ B).

✅ Palette **tự ẩn đi** (vì B chưa từng mở palette).

3. Ở **B**: gõ `MCG_Fitting`.

✅ Palette hiện, **bảng TRỐNG**, trạng thái *"Chưa scan bản vẽ này. Bấm Scan để nạp dữ liệu."*
❌ **Nếu thấy fitting của A** ⇒ bug chính chưa hết, báo ngay.

### 16.1b Tab Properties cũng phải theo bản vẽ
**Làm:**
1. Ở **A**: tab **Properties** → **Select Object** → chọn 1 block → bảng hiện đầy đủ.
2. Chuyển sang **B** → mở palette → mở tab **Properties**.

✅ Bảng **TRỐNG**, trạng thái *"Đã chuyển bản vẽ — chọn lại đối tượng để xem properties."*
❌ **Nếu vẫn thấy properties của block bên A** ⇒ bug (đây chính là lỗi đã sửa ở 2026-08-13K).

✅ Kéo hẹp palette lại → dòng **Kết luận** ở mục ĐỐI CHIẾU phải **tự xuống dòng**, không bị cắt chữ.

### 16.2 Quay lại thì trạng thái còn nguyên
**Làm:** chuyển về **A**.

✅ Palette **tự hiện lại**, bảng có **đúng fitting của A** như ở 16.1, không cần bấm Scan.

### 16.3 Nhớ đúng ý định đóng/mở
**Làm:**
1. Ở **A**: bấm nút **✕** trên palette để đóng.
2. Chuyển sang **B** → quay lại **A**.

✅ Palette ở A **vẫn đóng** (vì bạn đã chủ động đóng).
❌ **Nếu palette tự mở lại** ⇒ tool đang nhầm thao tác tự ẩn của nó với ý định của user.

3. Ở **A**: `MCG_Fitting` mở lại → sang **B** → về **A**.

✅ Palette ở A **tự mở**.

### 16.4 Màu và dấu vàng cũng theo bản vẽ
**Làm:**
1. Ở **A**: chọn vài dòng → **Set Position…** → gõ `005` (các dòng tô 🔵 xanh).
2. Sang **B** → **Scan** (B trống hoặc có fitting riêng).
3. Về **A**.

✅ Màu xanh ở A **vẫn còn**.
✅ Ô tìm kiếm và 2 checkbox lọc **GIỮ NGUYÊN** khi đổi bản vẽ — đây là **cố ý**, chúng là thói
quen làm việc chứ không phải dữ liệu bản vẽ. Đừng báo là bug.

### 16.5 Đóng bản vẽ là xoá sạch state
**Làm:** ở **A**: `SAVE` → `CLOSE` → mở lại `T478_A.dwg`.

✅ Palette **không tự mở** (state đã bị xoá — đây là quyết định đã chốt: mở lại file là bắt đầu
từ đầu, vì giữa hai lần mở file có thể đã bị sửa nên cache cũ sẽ sai).
✅ `MCG_Fitting` → bảng trống → **Scan** → dữ liệu hiện đầy đủ như cũ (dữ liệu nằm trong file,
chỉ có cache hiển thị là mất).

### 16.6 Nhiều bản vẽ chưa lưu, trùng tên
**Làm:** `NEW` hai lần (được `Drawing1.dwg` và `Drawing2.dwg`, hoặc trùng tên tuỳ AutoCAD) →
mở palette và Scan ở từng bản.

✅ Hai bản vẽ **không lẫn** dữ liệu của nhau, dù tên có trùng.

> Đây là lý do khoá state bằng **đối tượng Document** chứ không phải `Document.Name`.

---

## Bảng ghi kết quả — 3 bước còn lại

| # | Nội dung | Kết quả | Ghi chú nếu FAIL |
|---|---|---|---|
| 4.2 | Scan: N fitting / M view block khớp số đếm tay | ☐ | |
| 4.2b | File Name đã bỏ hậu tố view | ☐ | |
| 4.3 | Properties → Views ghi đúng số view | ☐ | |
| 7.3 | Sau ERASE, định nghĩa block vẫn còn | ☐ | |
| 7.5 | ⭐⭐⭐ **PURGE xong fitting VẪN CÒN + giữ Position** | ☐ | |
| 7.5b | `ScanAll` giảm nhưng `ReadAll` giữ nguyên | ☐ | |
| 7.6 | Sau purge, save/mở lại vẫn còn | ☐ | |
| 8.4 | ⭐⭐ Paste sang bản vẽ mới → dữ liệu đi theo | ☐ | |
| 8.5 | Reconcile chỉ chạy 1 lần | ☐ | |
| 8.6 | Bản vẽ mới save/mở lại vẫn còn | ☐ | |
| 8.4b | ⭐⭐ Block mang Xrecord: Add không hỏi Vault, giữ FittingGuid | ☐ | |
| 16.1 | ⭐⭐ Đổi bản vẽ → KHÔNG thấy dữ liệu bản vẽ cũ | ☐ | |
| 16.1b | ⭐ Tab Properties dọn sạch khi đổi bản vẽ + wrap text | ☐ | |
| 16.2 | Quay lại → palette tự mở, dữ liệu còn nguyên | ☐ | |
| 16.3 | Nhớ đúng ý định đóng/mở của user | ☐ | |
| 16.4 | Màu Position theo bản vẽ; lọc/tìm kiếm giữ toàn cục | ☐ | |
| 16.5 | Đóng bản vẽ → xoá state, Scan lại vẫn đủ dữ liệu | ☐ | |
| 16.6 | Hai bản vẽ chưa lưu trùng tên không lẫn nhau | ☐ | |

---
---

# QUY TRÌNH TEST ĐẦY ĐỦ — Tầng lưu trữ NOD + Xrecord + tab Fitting Manager

> Mục tiêu: xác minh dữ liệu fitting lưu **trong chính bản vẽ** hoạt động đúng.
> Bước 1–8 kiểm tầng lưu trữ (Phase 1–7a). Bước 9–15 kiểm phần UI làm ở session 13B→13I —
> **toàn bộ phần này chưa từng chạy trong AutoCAD lần nào**.
> Test theo ĐÚNG THỨ TỰ (test sau phụ thuộc dữ liệu của test trước).

---

## 0. Chuẩn bị

**DLL cần nạp:**
```
d:\Programming\MacGregor Automation\MCG_FittingManagement\bin\Debug\MCG_FittingManagement_20260813_195209.dll
```
> **Phải khởi động lại AutoCAD** trước khi NETLOAD bản mới — .NET không cho unload assembly cũ
> trong cùng phiên.
> Mỗi lần build lại sẽ ra file timestamp mới. Tên mới nhất luôn nằm trong
> `bin\Debug\_current_dll_name.txt`.

**Bản vẽ test:** mở một bản vẽ **có sẵn vài block** (lý tưởng: 3–4 block fitting khác nhau, mỗi
block đã được insert ra Model Space). Nên **Save As ra bản copy** để test thoải mái.

**Xem log (khuyến khích):** chạy **DebugView** (Sysinternals) với quyền Admin, bật *Capture Global
Win32*. Mọi bước đều ghi log dạng `[TênClass] ...`, rất hữu ích khi có bước fail.

> ⚠️ Lỗi `eNotOpenForWrite` hiện ra dạng hộp **"AutoCAD Error Aborting"** thì KHÔNG có dòng
> `LỖI:` nào trong log — nó abort cả tiến trình. **Dòng log CUỐI CÙNG chính là nơi chết.**

**Nạp plugin:** gõ `NETLOAD` → chọn file DLL ở trên.
- ✅ Mong đợi: không báo lỗi gì.
- ❌ Nếu lỗi *"Cannot load assembly"* → sai bit (phải x64) hoặc thiếu Vault Client 2023.

---

## 1. Palette hiện 5 tab

**Làm:** gõ `MCG_Fitting`

✅ **Mong đợi:** palette *"Fitting Management"* hiện ra, dock bên phải, có **đúng 5 tab**:
```
Detail Manager | Fitting Manager | Export BOM | Properties | Block Utilities
```

Tab **Fitting Manager** phải có bố cục:
```
[Add ▾] [Scan] [Database] [Insert]
☑ Fittings In Hull   ☑ Fittings In Panel
🔍 [ô tìm kiếm................................] ✕
(bảng fitting)
PROPERTIES (thu gọn được)
(dòng trạng thái)
```

❌ **Nếu vẫn thấy tab cũ** (*Fitting Table*, *Fitting Handle*): AutoCAD nhớ layout theo GUID.
Đóng AutoCAD, mở lại rồi thử lần nữa.

❌ **Nếu vẫn thấy nút "Auto Number" / "Delete"** → đang chạy DLL cũ, NETLOAD lại.

---

## 2. Scan trên bản vẽ chưa có dữ liệu

**Làm:** tab **Fitting Manager** → bấm **Scan**

✅ **Mong đợi:** dòng trạng thái dưới đáy ghi **"Bản vẽ chưa có fitting nào."**, bảng trống,
KHÔNG có hộp thoại lỗi.

---

## 3. ⭐ Add from CAD — lần GHI đầu tiên

**Làm:** tick riêng **Fittings In Hull** (bỏ tick Panel) → **Add ▾** → **Add from CAD** →
chọn 2–4 block trên bản vẽ → **Enter**

✅ **Mong đợi, theo đúng thứ tự:**
1. Hộp thoại **"Block mới — chưa có metadata"**, liệt kê tên block → chọn **Yes** (quét Vault).
2. Không hiện hộp thoại "Block đã có trong catalog" (vì đây là lần đầu).
3. Dòng lệnh in ra:
```
Đã thêm N view block vào catalog của bản vẽ (M item lấy được dữ liệu từ Vault, 0 block được add lại).
```

> Vì đã tick riêng Hull nên KHÔNG bị hỏi "thêm vào nhóm nào" — fitting tự vào nhóm Hull.
> Bước tra Vault có thể mất vài giây. Vault hỏng ⇒ hiện cảnh báo và **vẫn đi tiếp**, Part ID/Name
> để trống — đúng thiết kế, không phải lỗi.

❌ **Nếu bị hỏi "Thêm vào nhóm nào?"** → bạn đang tick cả hai (hoặc không tick ô nào). Đúng hành vi.

---

## 4. ⭐ Scan thấy dữ liệu vừa ghi

**Làm:** bấm **Scan**

✅ **Mong đợi:**
- Bảng hiện các fitting vừa thêm.
- Trạng thái: **"N fitting / M view block."**
- Cột **File Name** hiện tên đã **bỏ hậu tố view** (vd `CAS-0034664`, không phải `CAS-0034664_tv`).
- Nhiều view của cùng 1 fitting ⇒ gom về **1 dòng**.

❌ **Nếu mỗi view thành 1 dòng riêng** → nếu là block đã thêm từ TRƯỚC bản vá gom nhóm thì đây là
dữ liệu cũ, không phải bug (xoá bằng menu chuột phải rồi Add lại). Nếu là block **vừa thêm mới** ở
bước 3 thì là bug — báo lại.

---

## 5. ⭐⭐ Đối chiếu 2 nơi lưu — bài test then chốt của kiến trúc

**Làm:** tab **Properties** → **Select Object** → chọn đúng block vừa thêm

✅ **Mong đợi:** bảng hiện 6 mục. Xem mục **"6. ĐỐI CHIẾU"**:
```
Kết luận : KHỚP — 2 nơi lưu giống nhau.
```

❌ **Đọc kết luận để biết hỏng ở đâu:**

| Kết luận (tô đỏ) | Nghĩa là |
|---|---|
| CHỈ có trên block | **Ghi NOD thất bại** — `FittingCatalogStore.Upsert` có vấn đề |
| CHỈ có trong NOD | **Ghi Xrecord trên block thất bại** — `FittingBlockXrecord.Write` có vấn đề |
| LỆCH n field | Hai nơi ghi khác nhau — xem danh sách field lệch ngay bên dưới |
| Chưa phải fitting | Không ghi được gì cả — quay lại bước 3 |

---

## 6. ⭐⭐ Dữ liệu sống sót khi Save → đóng → mở lại

**Làm:** `SAVE` → `CLOSE` → mở lại bản vẽ → `MCG_Fitting` → **Scan**

✅ **Mong đợi:** fitting vẫn còn nguyên như bước 4.

❌ **Nếu mất sạch** → dữ liệu không persist. Nhiều khả năng transaction không `Commit`.

---

## 7. ⭐⭐⭐ PURGE — BÀI TEST QUYẾT ĐỊNH

> **Toàn bộ lý do tồn tại của tầng NOD là để sống sót qua `PURGE`.**
> Nếu bước này fail, mô hình template drawing (spec mục 3.1) **sụp** và phải thiết kế lại.

**Quan trọng:** `PURGE` chỉ xoá block **không còn được tham chiếu**. Phải xoá instance trước.

**Làm:**
1. **`ERASE` instance** của 1 block fitting đã thêm (định nghĩa block vẫn còn trong BlockTable).
2. Gõ `PURGE` → chọn **Blocks** → **Purge All**.
3. Bấm **Scan**.

✅ **Mong đợi:**
- Fitting đó **VẪN CÒN** trong bảng (dữ liệu lấy từ NOD).
- Properties → chọn fitting này (nếu soi được) ghi *"CHỈ có trong NOD — Xrecord trên block đã MẤT"*
  → **đúng thiết kế**, vì block đã bị purge.

❌ **Nếu fitting BIẾN MẤT khỏi bảng** → **DỪNG LẠI, báo ngay**. Lỗi kiến trúc, không phải lỗi vặt.

---

## 8. ⭐⭐ Copy block sang bản vẽ khác — reconcile

**Làm:**
1. Bản vẽ gốc: chọn 1 block fitting (còn instance) → `COPYCLIP`
2. `NEW` → `PASTECLIP`
3. Bản vẽ mới: `MCG_Fitting` → **Scan**

✅ **Mong đợi:** fitting hiện ra, trạng thái có phần **`(+N block từ bản vẽ khác)`**.

> ⚠️ Nếu ở bước này bạn thấy palette hiện **dữ liệu của bản vẽ CŨ** trước khi bấm Scan — đó là
> lỗi ĐÃ BIẾT, đang chờ làm (xem mục 🔴 đầu SESSION_LOG.md). Không cần báo lại.

---

## 9. ⭐ Add LẠI block đã có — cảnh báo trùng + dấu vàng

**Làm:** **Add ▾** → **Add from CAD** → chọn lại **đúng những block đã thêm ở bước 3**

✅ **Mong đợi:**
1. Hộp thoại **"Block đã có trong catalog"**, liệt kê tên block, có **3 nút** Yes / No / Cancel.
2. Chọn **Yes** (add lại + đồng bộ Vault).
3. Trên bảng, nút **⌖** của các dòng đó chuyển sang **nền vàng hổ phách, chữ đậm**.
4. Rê chuột lên nút ⌖ → tooltip *"⚠ Fitting này vừa được ADD LẠI…"*.
5. Bấm **Scan** → dấu vàng **biến mất**.

✅ Thử lại với **No** ⇒ chỉ thêm block mới, bỏ qua block đã có.
✅ Thử lại với **Cancel** ⇒ không thêm gì cả.

---

## 10. ⭐ Zoom & highlight — duyệt vòng qua các vị trí

**Làm:** bấm icon **⌖** ở cuối 1 dòng

✅ **Mong đợi:**
- Zoom tới block, **nhìn RÕ** (không phải một chấm nhỏ giữa màn hình).
- Block được chọn sẵn (hiện grip).
- Nếu fitting xuất hiện ở nhiều nơi: trạng thái ghi
  *"Đã zoom tới vị trí 1/3 — bấm lại để sang vị trí kế tiếp."*
- **Bấm lại nút ⌖ cùng dòng** → nhảy sang vị trí 2/3, rồi 3/3, rồi quay về 1/3.

✅ **Với fitting đã bị purge ở bước 7:** báo *"Fitting chưa được đặt ra bản vẽ…"* → **đúng**.

❌ **Nếu vẫn zoom ra chấm nhỏ** → bug chưa hết, báo kèm số vị trí trong thông báo trạng thái.

---

## 11. ⭐ Bộ lọc Hull / Panel

**Làm:** lần lượt thử 4 tổ hợp tick.

✅ **Mong đợi:**

| Hull | Panel | Bảng hiện |
|---|---|---|
| ☑ | ☑ | tất cả (kể cả fitting chưa phân loại) |
| ☑ | ☐ | chỉ Hull |
| ☐ | ☑ | chỉ Panel |
| ☐ | ☐ | **trống** + trạng thái *"Chưa tick nhóm nào — bảng đang ẩn hết."* |

❌ **Nếu bỏ tick mà fitting vẫn hiện** → đang chạy DLL cũ.

---

## 12. ⭐ Re-assign nhóm (menu chuột phải)

**Làm:** tick cả hai ô lọc → bôi đen 1–2 dòng → **chuột phải** → **Re-assign to Panel**

✅ **Mong đợi:**
- Không hỏi xác nhận (thao tác đảo ngược được).
- Trạng thái: *"Đã chuyển N fitting sang nhóm Panel."*
- Bỏ tick **Fittings In Hull** → các dòng đó vẫn hiện; bỏ tick **Panel** → chúng biến mất.

✅ **Thử tiếp:** tick riêng Hull → chuột phải một dòng Hull → **Re-assign to Panel** ⇒ trạng thái
phải nói thêm *"— bộ lọc hiện tại đang ẩn chúng đi."*

---

## 13. ⭐⭐ Position — đánh số, trùng số, quy ước màu

> Cần ít nhất **4 fitting**, trong đó có cả Hull lẫn Panel. Chưa đủ thì quay lại bước 3.

### 13a. Đánh số theo nhóm (menu chuột phải)
**Làm:** tick riêng **Hull** → bôi đen 3 dòng → **chuột phải** → **Set Position…** → gõ `005`

✅ 3 dòng lần lượt `005`, `006`, `007`, cả 3 tô **🔵 xanh**.
✅ Bảng **tự sắp lại** theo Position tăng dần; dòng chưa có số nằm **cuối bảng**.
✅ Gõ `01` thay vì `005` ⇒ ra `01, 02, 03` (giữ đúng số chữ số đã gõ).

### 13b. Sửa trực tiếp trên ô Pos
**Làm:** bôi đen 3 dòng → double-click ô **Pos** của **dòng đầu** → gõ `010` → Enter

✅ Ra `010, 011, 012`. (Sửa ô Pos đánh số **từ dòng vừa sửa** trở đi, khác menu chuột phải là
đánh từ **dòng đầu vùng chọn** — cả hai đều đúng thiết kế.)

### 13c. ⭐⭐ Trùng số → hộp thoại có DANH SÁCH
**Làm:** chọn 1 dòng khác → **Set Position…** → gõ số **đã có** (vd `006`)

✅ **Mong đợi:** hiện cửa sổ **"Trùng Position"** (không phải MessageBox), gồm:
- Dòng tóm tắt số trùng.
- Bảng **xanh**: *"N fitting sẽ được đánh số"* — File Name / Part Complete ID / Name / Group / **New Pos**
- Bảng **đỏ**: *"M fitting đang giữ số bị trùng"* — … / **Current Pos**
- 3 nút: **Huỷ** · **Để trùng, sửa sau** · **Đánh số lại các dòng trùng**

✅ **Nút "Đánh số lại"** ⇒ dòng bạn chọn nhận số mới (**🔵 xanh**), dòng cũ bị đẩy sang số trống kế
tiếp và **cũng 🔵 xanh** (nó đã hết trùng).

✅ **Nút "Để trùng, sửa sau"** ⇒ dòng bạn chọn **🔵 xanh**, dòng còn trùng **🔴 ĐỎ**, trạng thái ghi
*"CÒN N dòng trùng số chưa xử lý (tô ĐỎ)"*. Rê chuột lên dòng đỏ → tooltip giải thích.

✅ **Nút "Huỷ"** ⇒ không đổi gì.

> **Quy ước màu:** 🔵 = vừa được đánh số mới · 🔴 = ĐANG còn trùng, cần dọn.

### 13d. ⭐⭐ Đánh số CHUNG cho cả 2 nhóm một lượt
**Làm:** tick **cả hai** ô lọc → bôi đen lẫn lộn dòng Hull và dòng Panel → **Set Position…** → `005`

✅ **Mong đợi:** **mỗi nhóm chạy dãy RIÊNG từ 005** — có hai dòng cùng mang `005`, **đây là đúng**.
✅ Trạng thái nói rõ: *"… Hull và Panel được đánh số RIÊNG, mỗi nhóm bắt đầu từ 005."*

### 13e. Hull và Panel không đụng nhau
**Làm:** đảm bảo một fitting Panel đang giữ `005`. Tick riêng Hull → gán một fitting Hull số `005`.

✅ **KHÔNG được** hiện hộp thoại trùng số. Hai dãy độc lập.

### 13f. Position bền vững
**Làm:** `SAVE` → đóng → mở lại → **Scan**

✅ Số Position còn nguyên. Màu xanh/đỏ **mất** — đúng, màu chỉ là tạm thời.
✅ Bấm **Scan** cũng xoá hết màu và dấu vàng.

---

## 14. ⭐ Tìm kiếm

**Làm:** gõ lần lượt vào ô 🔍

| Gõ | Mong đợi |
|---|---|
| `stopper` | mọi dòng có "stopper" ở File Name / Part ID / Name (không phân biệt hoa thường) |
| `CAS-0012*` | chỉ dòng có File Name **bắt đầu** bằng CAS-0012 |
| `*Stopper` | chỉ dòng **kết thúc** bằng Stopper |
| `CAS-001* eye` | phải khớp **cả hai** điều kiện |
| (xoá trắng / bấm ✕) | hiện lại đầy đủ |

✅ Trạng thái ghi *"{đang hiện} / {tổng} fitting (đang lọc)"*.
✅ Không khớp gì ⇒ *"Không fitting nào khớp \"…\"."*

---

## 15. ⭐ Copy / Export / Delete / Insert (menu chuột phải + nút Insert)

### 15a. Copy Table
**Làm:** chuột phải → **Copy Table** → dán vào Excel

✅ Ra **13 cột**, đúng hàng đúng cột. Trạng thái: *"Đã chép N dòng vào clipboard."*

### 15b. Export to CSV
**Làm:** chuột phải → **Export Table to CSV…**

✅ File `.csv` nằm **cùng thư mục với file .dwg**, tên có dấu thời gian.
✅ Hỏi *"Mở file ngay bây giờ?"* → **Yes** mở được.
✅ Mở bằng Excel: **tiếng Việt trong cột Description không bị lỗi font**, cột Description có dấu
phẩy vẫn nằm đúng một ô.

✅ **Thử với bản vẽ chưa lưu bao giờ** ⇒ báo *"Bản vẽ chưa được lưu lần nào…"*, không ghi file.

### 15c. Insert — phụ thuộc vùng chọn
**Làm:** **không chọn dòng nào** → bấm **Insert** → chọn điểm chèn

✅ Vẽ bảng cho **toàn bộ fitting đang hiển thị**.

**Làm tiếp:** bôi đen 1–2 dòng → **Insert**

✅ Bảng chỉ gồm **các fitting đó**.
✅ Nếu có fitting thiếu Part Complete ID ⇒ hỏi trước *"…sẽ tạm dùng File Name thay thế"*.

### 15d. Delete
**Làm:** bôi đen 1 dòng → chuột phải → **Delete from Catalog…**

✅ Hộp xác nhận nói rõ *"Block và hình vẽ VẪN GIỮ NGUYÊN"*.
✅ Sau khi xoá: bấm **Scan** ⇒ fitting **không quay lại** (đã gỡ cả NOD lẫn Xrecord).

❌ **Nếu fitting sống lại sau khi Scan** → `FittingBlockXrecord.Remove` không chạy, reconcile đăng
ký lại. Báo ngay.

---

## ⚠️ Những thứ CHƯA LÀM — đừng báo là bug

| Chức năng | Hành vi hiện tại | Sẽ làm ở |
|---|---|---|
| **Database** (nút) | Mở cửa sổ CŨ, vẫn đọc `FittingCatalog.json` ⇒ **KHÔNG** thấy dữ liệu mới | Phase 10 |
| Add from Inventor | Hộp thoại *"chưa được triển khai"* | Phase 7b |
| Import From Drawing | Hộp thoại *"chưa được triển khai"* | Phase 7b |
| Tab **Export BOM** (mọi nút) | Hộp thoại *"chưa được triển khai"* | Phase 9 |
| Tab **Detail Manager** | Hộp thoại *"chưa được triển khai"* | Phase 11 |

---

## Bảng ghi kết quả

| # | Nội dung | Kết quả | Ghi chú nếu FAIL |
|---|---|---|---|
| 0 | NETLOAD | ☐ | |
| 1 | Palette 5 tab, bố cục mới | ☐ | |
| 2 | Scan bản vẽ trống | ☐ | |
| 3 | ⭐ Add from CAD + hộp thoại Vault | ☐ | |
| 4 | ⭐ Scan thấy dữ liệu, gom nhóm đúng | ☐ | |
| 5 | ⭐⭐ ĐỐI CHIẾU = KHỚP | ☐ | |
| 6 | ⭐⭐ Save/mở lại còn dữ liệu | ☐ | |
| 7 | ⭐⭐⭐ **PURGE không mất dữ liệu** | ☐ | |
| 8 | ⭐⭐ Copy sang bản vẽ khác | ☐ | |
| 9 | ⭐ Add lại → hộp thoại + dấu vàng | ☐ | |
| 10 | ⭐ Zoom rõ + duyệt vòng vị trí | ☐ | |
| 11 | ⭐ Bộ lọc 4 tổ hợp | ☐ | |
| 12 | ⭐ Re-assign Hull ⇄ Panel | ☐ | |
| 13a | Set Position theo nhóm + tự sort | ☐ | |
| 13b | Sửa trực tiếp ô Pos | ☐ | |
| 13c | ⭐⭐ Hộp thoại trùng số có 2 danh sách | ☐ | |
| 13d | ⭐⭐ Đánh số chung 2 nhóm một lượt | ☐ | |
| 13e | Hull 005 không đụng Panel 005 | ☐ | |
| 13f | Position bền vững | ☐ | |
| 14 | ⭐ Tìm kiếm (4 kiểu) | ☐ | |
| 15a | Copy Table → Excel | ☐ | |
| 15b | ⭐ Export CSV + font tiếng Việt | ☐ | |
| 15c | ⭐ Insert theo vùng chọn | ☐ | |
| 15d | ⭐ Delete không sống lại | ☐ | |

**Khi báo lỗi, gửi kèm:** số bước · thông báo nguyên văn · dòng log `[TênClass]` trong DebugView.

---

## Điểm chờ bạn xác nhận (không phải bug)

**Đã bỏ tự đánh số cho nhóm Panel.** Spec mục 4.2 ghi *"khi filter ở Fittings in Equipment thì sẽ
automatic đánh position từ 01"*. Hàm `AutoNumberEquipmentIfNeeded` đã **xoá** ở session 13E cùng
lúc bỏ nút Auto Number, vì yêu cầu mới là "user đánh trực tiếp vào datagrid" — giữ lại việc tự ghi
số im lặng khi tick checkbox sẽ tranh chấp với số user vừa gõ.

→ Nếu vẫn muốn Panel tự đánh số, báo để khôi phục.
