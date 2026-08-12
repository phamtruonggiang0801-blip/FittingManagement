# QUY TRÌNH TEST — Tầng lưu trữ NOD + Xrecord (Phase 1–7a)

> Mục tiêu: xác minh dữ liệu fitting lưu **trong chính bản vẽ** hoạt động đúng.
> Toàn bộ code Phase 1–5 và 7a **chưa từng chạy lần nào** — đây là lần chạy đầu tiên.
> Test theo ĐÚNG THỨ TỰ (test sau phụ thuộc dữ liệu của test trước).

---

## 0. Chuẩn bị

**DLL cần nạp:**
```
d:\Programming\MacGregor Automation\MCG_FittingManagement\bin\Debug\MCG_FittingManagement_20260813_061305.dll
```
> Bản này đã sửa 3 lỗi phát hiện ở lần test đầu (thiếu tra Vault · view không gom nhóm ·
> chưa sync attribute). **Phải khởi động lại AutoCAD** trước khi NETLOAD bản mới — .NET không
> cho unload assembly cũ trong cùng phiên.
> Mỗi lần build lại sẽ ra file timestamp mới. Tên mới nhất luôn nằm trong
> `bin\Debug\_current_dll_name.txt`.

**Bản vẽ test:** mở một bản vẽ **có sẵn vài block** (lý tưởng: 2–3 block fitting khác nhau, mỗi
block đã được insert ra Model Space). Nên **Save As ra bản copy** để test thoải mái.

**Xem log (khuyến khích):** chạy **DebugView** (Sysinternals) với quyền Admin, bật *Capture Global
Win32*. Mọi bước đều ghi log dạng `[TênClass] ...`, rất hữu ích khi có bước fail.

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

❌ **Nếu vẫn thấy tab cũ** (*Fitting Table*, *Fitting Handle*): AutoCAD nhớ layout theo GUID.
Đóng AutoCAD, mở lại rồi thử lần nữa.

❌ **Nếu palette trống / crash:** lỗi khởi tạo View — xem DebugView tìm dòng `[PaletteManager]`.

---

## 2. Scan trên bản vẽ chưa có dữ liệu

**Làm:** tab **Fitting Manager** → bấm **Scan Fitting Table**

✅ **Mong đợi:** dòng trạng thái dưới đáy ghi **"Bản vẽ chưa có fitting nào."**, bảng trống,
KHÔNG có hộp thoại lỗi.

> Bước này xác minh: đọc NOD trên bản vẽ chưa từng có catalog thì trả rỗng chứ không crash.

---

## 3. ⭐ Add from CAD — lần GHI đầu tiên

**Làm:** **Add ▾** → **Add from CAD** → chọn 1–3 block trên bản vẽ → **Enter**

✅ **Mong đợi:** dòng lệnh AutoCAD in ra:
```
Đã thêm N view block vào catalog của bản vẽ (M item lấy được dữ liệu từ Vault).
Dùng Scan Fitting Table trên palette để xem, hoặc tab Properties để soi dữ liệu.
```
> Bước tra Vault có thể mất vài giây (đăng nhập + tìm kiếm). Nếu Vault không kết nối được sẽ hiện
> *"Cảnh báo: không tra được Vault (...)"* và **vẫn đi tiếp** — khi đó Part ID/Name sẽ trống, đúng
> như thiết kế, không phải lỗi.

❌ **Nếu "Không có đối tượng nào được thêm"** → `PickFeaturesFromCad` không nhận diện được đối
tượng đã chọn. Thử chọn block khác (BlockReference thật, không phải xref/hatch).

❌ **Nếu exception** → ghi lại nguyên văn thông báo + dòng `[FittingRecordWriter]` trong DebugView.

---

## 4. ⭐ Scan thấy dữ liệu vừa ghi

**Làm:** bấm **Scan Fitting Table**

✅ **Mong đợi:**
- Bảng hiện các fitting vừa thêm.
- Trạng thái: **"N fitting / M view block."**
- Cột **File Name** hiện tên đã **bỏ hậu tố view** (vd `CAS-0034664`, không phải `CAS-0034664_tv`).
- Nếu nhiều view cùng 1 Part ID ⇒ phải gom về **1 dòng** (không phải nhiều dòng).

> Xác minh: ghi NOD → đọc lại → gom nhóm theo FittingGuid.

❌ **Nếu mỗi view thành 1 dòng riêng** → quy tắc gom theo `PartNumber` sai; kiểm tra block có
attribute `PART_NUMBER` không.

---

## 5. ⭐⭐ Đối chiếu 2 nơi lưu — bài test then chốt của kiến trúc

**Làm:** tab **Properties** → **Select Object** → chọn đúng block vừa thêm

✅ **Mong đợi:** bảng hiện 6 mục. Xem mục **"6. ĐỐI CHIẾU"**:
```
Kết luận : KHỚP — 2 nơi lưu giống nhau.
```
Đồng thời mục **4 (Xrecord trên block)** và **5 (NOD catalog)** phải có **cùng dữ liệu**:
`FittingGuid`, `BlockGuid`, `BlockName`, `FileName`, `PartCompleteId`…

❌ **Đọc kết luận để biết hỏng ở đâu:**

| Kết luận (tô đỏ) | Nghĩa là |
|---|---|
| CHỈ có trên block | **Ghi NOD thất bại** — `FittingCatalogStore.Upsert` có vấn đề |
| CHỈ có trong NOD | **Ghi Xrecord trên block thất bại** — `FittingBlockXrecord.Write` có vấn đề |
| LỆCH n field | Hai nơi ghi khác nhau — xem danh sách field lệch ngay bên dưới |
| Chưa phải fitting | Không ghi được gì cả — quay lại bước 3 |

---

## 6. ⭐⭐ Dữ liệu sống sót khi Save → đóng → mở lại

**Làm:**
1. `SAVE` bản vẽ
2. **Đóng hẳn bản vẽ** (`CLOSE`)
3. Mở lại bản vẽ đó
4. `MCG_Fitting` → **Scan Fitting Table**

✅ **Mong đợi:** fitting vẫn còn nguyên như bước 4.

> Xác minh: NOD và Xrecord thực sự được **ghi vào file .dwg**, không phải chỉ nằm trong RAM.
> Nếu bước này fail thì mọi thứ phía trên là vô nghĩa.

❌ **Nếu mất sạch** → dữ liệu không persist. Nhiều khả năng transaction không `Commit`, hoặc
`Database` bị thao tác sai ngữ cảnh.

---

## 7. ⭐⭐⭐ PURGE — BÀI TEST QUYẾT ĐỊNH

> **Toàn bộ lý do tồn tại của tầng NOD là để sống sót qua `PURGE`.**
> Nếu bước này fail, mô hình template drawing (spec mục 3.1) **sụp** và phải thiết kế lại.

**Quan trọng:** `PURGE` chỉ xoá block **không còn được tham chiếu**. Nên phải xoá instance trước,
nếu không bài test vô nghĩa.

**Làm:**
1. **Xoá (`ERASE`) instance** của 1 block fitting đã thêm — xoá hình trên bản vẽ, định nghĩa block
   vẫn còn trong BlockTable.
2. Gõ `PURGE` → chọn **Blocks** → **Purge All** (xác nhận xoá).
3. Bấm **Scan Fitting Table**.

✅ **Mong đợi:**
- Fitting đó **VẪN CÒN** trong bảng (dữ liệu lấy từ NOD).
- Vào tab Properties chọn đối tượng khác → với fitting này, nếu soi được sẽ ghi
  *"CHỈ có trong NOD — Xrecord trên block đã MẤT"* → **đúng như thiết kế**, vì block đã bị purge.

❌ **Nếu fitting BIẾN MẤT khỏi bảng** → NOD **không** sống sót qua PURGE ⇒ **DỪNG LẠI, báo ngay**.
Đây là lỗi kiến trúc, không phải lỗi vặt — cần thiết kế lại chỗ lưu dữ liệu.

---

## 8. ⭐⭐ Copy block sang bản vẽ khác — reconcile

**Làm:**
1. Ở bản vẽ gốc: chọn 1 block fitting (còn instance) → `COPYCLIP` (Ctrl+C)
2. Tạo **bản vẽ mới** (`NEW`) → `PASTECLIP` (Ctrl+V)
3. Ở bản vẽ mới: `MCG_Fitting` → **Scan Fitting Table**

✅ **Mong đợi:**
- Fitting hiện ra trong bảng.
- Trạng thái có phần **`(+N block từ bản vẽ khác)`**.

> Xác minh: Xrecord đi theo block khi copy, và `ReconcileFromBlocks` tự đăng ký lại vào NOD của
> bản vẽ mới. Đây là cơ chế giúp mô hình template drawing chạy được.

❌ **Nếu bảng trống** → Xrecord không đi theo block khi copy-paste, hoặc reconcile không chạy.
Vào Properties → Select Object chọn block vừa paste để xem mục 4 có dữ liệu không.

---

## 9. ⭐ Logic Position (đã test logic thuần 17/17, nay test trên UI)

> Cần ít nhất **3 fitting** trong bảng. Chưa đủ thì quay lại bước 3 thêm block.

### 9a. Gán số theo nhóm
**Làm:** bôi đen 3 dòng → double-click ô **Pos** của **dòng đầu** → gõ `005` → **Enter**

✅ **Mong đợi:** 3 dòng lần lượt là `005`, `006`, `007`, cả 3 tô **🔵 xanh**.

### 9b. Trùng số → hỏi renumber
**Làm:** chọn 1 dòng KHÁC → gõ vào ô Pos số `006` → **Enter**

✅ **Mong đợi:**
- Hộp thoại: *"Đã có fitting khác đang dùng Position: 006. Đánh lại số cho các fitting bị trùng đó?"*
- Chọn **Yes** ⇒ dòng vừa nhập = `006` tô **🔵 xanh**; dòng cũ đang giữ 006 bị **đẩy sang số trống
  tiếp theo** và tô **🔴 đỏ**.
- Chọn **No** ⇒ không đổi gì, trạng thái ghi *"Đã huỷ — Position giữ nguyên."*

### 9c. Position bền vững
**Làm:** `SAVE` → đóng → mở lại → **Scan Fitting Table**

✅ **Mong đợi:** số Position vẫn còn (màu xanh/đỏ thì mất — đúng, màu chỉ là tạm thời).

### 9d. Auto Number cho Equipment
**Làm:** bỏ tick **Fittings In Hull**, chỉ để **Fittings In Equipment**

✅ **Mong đợi:** fitting Equipment **chưa có** Position được tự điền từ `01`; fitting **đã có** số
thì **giữ nguyên** (xem mục "Điểm chờ xác nhận" ở cuối file).

---

## 10. Zoom & highlight

**Làm:** bấm icon **⌖** ở cuối 1 dòng

✅ **Mong đợi:**
- Màn hình zoom tới block đó, block được **chọn sẵn** (hiện grip).
- Trạng thái: *"Đã zoom tới N đối tượng."*

✅ **Với fitting đã bị xoá instance ở bước 7:** phải báo
*"Fitting chưa được đặt ra bản vẽ (mới chỉ có định nghĩa block). Dùng nút Insert to CAD để đặt."*
→ Đây là **hành vi đúng**, không phải lỗi.

---

## ⚠️ Những thứ CHƯA LÀM — đừng báo là bug

| Chức năng | Hành vi hiện tại | Sẽ làm ở |
|---|---|---|
| **Fitting Database** (nút) | Mở cửa sổ CŨ, vẫn đọc `FittingCatalog.json` ⇒ **KHÔNG** thấy dữ liệu mới | Phase 10 |
| Add from Inventor | Hộp thoại *"chưa được triển khai"* | Phase 7b |
| Import From Drawing | Hộp thoại *"chưa được triển khai"* | Phase 7b |
| Insert to CAD | Hộp thoại *"chưa được triển khai"* | Phase 8 |
| Insert Fitting Table | Hộp thoại *"chưa được triển khai"* | Phase 8 |
| Tab **Export BOM** (mọi nút) | Hộp thoại *"chưa được triển khai"* | Phase 9 |
| Tab **Detail Manager** | Hộp thoại *"chưa được triển khai"* | Phase 11 |

---

## Bảng ghi kết quả

| # | Nội dung | Kết quả | Ghi chú nếu FAIL |
|---|---|---|---|
| 0 | NETLOAD | ☐ | |
| 1 | Palette 5 tab | ☐ | |
| 2 | Scan bản vẽ trống | ☐ | |
| 3 | ⭐ Add from CAD | ☐ | |
| 4 | ⭐ Scan thấy dữ liệu | ☐ | |
| 5 | ⭐⭐ ĐỐI CHIẾU = KHỚP | ☐ | |
| 6 | ⭐⭐ Save/mở lại còn dữ liệu | ☐ | |
| 7 | ⭐⭐⭐ **PURGE không mất dữ liệu** | ☐ | |
| 8 | ⭐⭐ Copy sang bản vẽ khác | ☐ | |
| 9a | Gán số nhóm 005/006/007 | ☐ | |
| 9b | Trùng số → renumber xanh/đỏ | ☐ | |
| 9c | Position bền vững | ☐ | |
| 9d | Auto number Equipment | ☐ | |
| 10 | Zoom & highlight | ☐ | |

**Khi báo lỗi, gửi kèm:** số bước · thông báo nguyên văn · dòng log `[TênClass]` trong DebugView.

---

## Điểm chờ bạn xác nhận (không phải bug)

Spec ghi *"khi filter ở Fittings in Equipment thì sẽ automatic đánh position từ 01"*.
Hiện cài đặt là **chỉ điền fitting CHƯA có Position**, không ghi đè số đã gán tay — vì ghi đè dữ
liệu chỉ do một cú tick checkbox là quá rủi ro. Muốn đánh lại toàn bộ thì dùng nút **Auto Number**
(có hộp thoại xác nhận).

→ Nếu bạn muốn đúng nghĩa đen của spec (tick filter là đánh lại từ 01, ghi đè tất cả), báo để sửa.
