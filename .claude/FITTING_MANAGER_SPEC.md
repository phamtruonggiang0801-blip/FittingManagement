# FITTING_MANAGER_SPEC.md — Tái cấu trúc Palette + Pivot sang Xrecord

> Nguồn: `Initial Discussion.docx` + các quyết định chốt trong phiên làm việc 2026-08-12.
> Tài liệu này là spec tham chiếu cho toàn bộ đợt tái cấu trúc. Code chưa viết — đây là bản thiết kế.
> Khi có mâu thuẫn với CLAUDE.md §9 / PALETTE_GUIDE.md, tài liệu này thắng (2 file kia sẽ được cập nhật sau khi triển khai xong).

---

## 1. Tóm tắt thay đổi

| Hạng mục | Trước | Sau |
|---|---|---|
| Nơi lưu dữ liệu | `FittingCatalog.json` (file ngoài) | **Xrecord** trên BlockTableRecord |
| Định danh fitting | `BlockName` (string) | **GUID 2 tầng** (FittingGuid + BlockGuid) |
| Thư viện fitting | File `.dwg` rời trong Project Folder | **BlockTable của bản vẽ hiện tại** |
| Phạm vi database | Project Folder | **Chỉ bản vẽ đang mở** |
| Nạp dữ liệu | `LoadCatalog()` đọc file | **Scan Fitting Table** quét block |
| FittingTableWindow | Cửa sổ quản trị (CRUD) | **Viewer read-only** ("Fitting Database") |
| Số tab palette | 3 | **5** |

**Nguyên tắc cốt lõi**: bản vẽ .dwg tự chứa toàn bộ dữ liệu fitting. Copy file sang máy khác là có đủ — không phụ thuộc project folder, không phụ thuộc file JSON.

---

## 2. Mô hình dữ liệu

### 2.1 GUID 2 tầng

Một fitting logic thường có nhiều view block (top/side/front). Ví dụ từ dữ liệu thật:
`CAS-0034664_tv`, `CAS-0034664_sv`, `CAS-0034664_fv` — cùng Part Complete ID `400284281`,
cùng Name `Guide Assembly`, cùng Position `004`.

```
FittingGuid   ← CHUNG cho mọi view block của cùng 1 fitting
BlockGuid     ← RIÊNG từng view block
ViewType      ← tv | sv | fv | (rỗng nếu block không phải view)
```

- Tab **Fitting Manager** gom theo `FittingGuid` → **1 dòng / fitting**, cột File Name bỏ hậu tố view (`CAS-0034664`).
- **Fitting Database** hiển thị chi tiết theo `BlockGuid` → **nhiều dòng / fitting** (giữ nguyên cách hiện tại).
- Zoom & highlight dùng `BlockGuid` để nhắm đúng view block.

### 2.2 Hai nơi lưu — NOD là nguồn gốc, block Xrecord là bản tự mô tả

Dữ liệu được ghi ở **cả hai nơi**, mỗi nơi giải một bài toán khác nhau:

```
Drawing
├─ NamedObjectsDictionary
│   └─ "MCG_FITTING_CATALOG"  (DBDictionary)      ◀── NGUỒN GỐC
│        ├─ <BlockGuid-1> → Xrecord { JSON đầy đủ }
│        ├─ <BlockGuid-2> → Xrecord { JSON đầy đủ }
│        └─ …                                      ✅ SỐNG SÓT qua PURGE
│
│   Key = BlockGuid (1 entry / view block), KHÔNG phải FittingGuid —
│   vì 1 fitting có nhiều view block, mỗi view là 1 record riêng.
│   Gom nhóm theo FittingGuid thực hiện trên bộ nhớ khi hiển thị.
│
└─ BlockTable
    └─ BTR "CAS-0034664_tv"
        └─ ExtensionDictionary
            └─ "MCG_FITTING_DATA" → Xrecord { JSON đầy đủ }   ◀── BẢN TỰ MÔ TẢ
                                                   ✅ THEO BLOCK khi copy sang bản vẽ khác
```

| | NOD catalog | Block Xrecord |
|---|---|---|
| Vai trò | **Nguồn gốc** (authoritative) | Bản sao tự mô tả |
| Sống sót `PURGE`? | ✅ Có — NOD ở cấp drawing | ❌ Không — mất cùng block |
| Đi theo khi copy block? | ❌ Không | ✅ Có |
| Dùng để | Scan nhanh, giữ fitting chưa Insert | Phục hồi khi block đến từ bản vẽ khác |

**Quy tắc đồng bộ:**
- **Ghi**: mọi thay đổi ghi **đồng thời** vào NOD entry + block Xrecord.
- **Scan**: đọc NOD trước (nguồn chính). Sau đó duyệt BlockTable tìm block có `MCG_FITTING_DATA`
  mà `FittingGuid` **chưa có trong NOD** → đọc từ block, **tự động đăng ký lại vào NOD**.
  → Tự phục hồi khi user copy block từ bản vẽ khác sang.
- **Xung đột**: NOD thắng.

**Format**: JSON (Newtonsoft) trong 1 `TypedValue(DxfCode.Text)`, giống nhau ở cả hai nơi.

> Pattern này ĐÃ có sẵn trong codebase — xem `SaveRowSnapshot` / `TryReadRowSnapshot`
> tại `Services/FittingManagement/Library/FittingManagementService.FittingTable.cs:832-865`.
> Lý do chọn Xrecord thay XData (đã ghi trong code): XData giới hạn 255 ký tự/chuỗi,
> không đủ cho `ExtraProperties` động và `Accessories`.

**Payload (giống nhau ở NOD entry và block Xrecord):**

```jsonc
{
  "FittingGuid":     "8f3a...",      // chung các view
  "BlockGuid":       "1c92...",      // riêng view block này
  "ViewType":        "tv",
  "BlockName":       "CAS-0034664_tv",
  "FileName":        "CAS-0034664",  // đã bỏ hậu tố view
  "PartCompleteId":  "400284281",
  "Name":            "Guide Assembly",
  "Description":     "...",
  "Mass":            "0 kg",
  "Material":        "...",
  "Designer":        "Vu Quan",
  "Revision":        "...",
  "UoM":             "pcs",
  "BomType":         "HULL",         // HULL | EQUIPMENT
  "Position":        "004",
  "Source":          "Vault",
  "CreatedDate":     "2026-08-12T16:00:00",
  "ExtraProperties": { },            // field động từ Vault/iProperty
  "Accessories":     [ ]
}
```

### 2.3 Attribute — bản sao hiển thị (sync 1 chiều)

10 AttributeDefinition hiện có được **giữ nguyên** để hiển thị trên bản vẽ và tương thích
block Inventor import: `PART_NUMBER`, `DESCRIPTION`, `MATERIAL`, `MASS`, `REVISION`,
`DESIGNER`, `TITLE`, `BOM_TYPE`, `POS_NUM`, `VIEW_NAME`
(xem `Utilities/FittingManagement/FittingManagementUtility.cs:375-391`).

```
Xrecord  ──sync 1 chiều──▶  AttributeDefinition  ──▶  AttributeReference (instances)
(nguồn gốc)                  (bản sao hiển thị)
```

⚠️ **Quy tắc**: user sửa Attribute bằng `ATTEDIT` sẽ **bị ghi đè** ở lần sync kế tiếp.
Mọi chỉnh sửa phải đi qua palette. Cần ghi rõ điều này trong hướng dẫn sử dụng.

Tái dùng `EmbedCatalogProperties` + `SyncAttributeReferences` sẵn có cho bước sync.

---

## 3. Luồng làm việc

### 3.1 Mô hình tái dùng — Template Drawing

Thay cho thư viện `.dwg` rời trên đĩa, việc tái dùng fitting đi theo mô hình **template drawing**:

```
Dự án ĐẦU TIÊN
   └→ Import từ Inventor (nhiều fitting)
      → dựng thành FITTING TABLE TEMPLATE cho dự án
         (bản vẽ chứa BlockTable + NOD catalog đầy đủ)

Dự án SAU
   └→ COPY từ template của dự án đầu   ← tái dùng ở mức FILE BẢN VẼ
      → đã có sẵn toàn bộ fitting + dữ liệu
      → chỉ fitting nào CHƯA có trong template mới cần
         chạy Import từ Inventor bổ sung
```

Hệ quả thiết kế:
- Template sẽ chứa **nhiều block definition chưa được Insert** ở bất kỳ dự án cụ thể nào
  → đây chính là lý do **bắt buộc** phải lưu catalog ở NOD (mục 2.2): nếu chỉ để trên block,
  một lệnh `PURGE` là mất sạch fitting chưa dùng.
- Không cần chức năng "copy fitting giữa 2 bản vẽ đang mở" — tái dùng bằng cách copy cả file.

### 3.2 Luồng thao tác

```
┌─ Import từ Inventor (.idw)  /  Import từ Drawing  /  Add from CAD
│     └→ tạo BlockTableRecord trong BlockTable bản vẽ hiện tại
│        + sinh FittingGuid/BlockGuid
│        + ghi NOD catalog entry ĐỒNG THỜI block Xrecord + sync Attribute
│        (definition tồn tại, CHƯA đặt ra model space)
│
├─ Scan Fitting Table  [nút trên tab Fitting Manager]
│     └→ đọc NOD catalog (nguồn chính)
│        + duyệt BlockTable tìm block "lạ" (có Xrecord nhưng chưa có trong NOD)
│          → tự đăng ký lại vào NOD
│        → nạp vào Fitting Manager grid + Fitting Database
│
├─ Hệ thống hóa trên palette
│     └→ gán Position (group-fill / duplicate renumber), order, sửa properties
│        → ghi ngược NOD + block Xrecord → sync xuống Attribute
│
├─ Insert to CAD  [nút trên tab Fitting Manager]
│     └→ đặt BlockReference của fitting đã chọn ra model space
│
└─ Export BOM  [tab Export BOM]
      └→ Scan Fittings trong model space → dựng BOM → Export / Place Balloon
```

---

## 4. Cấu trúc Palette — 5 tab

```
Detail Manager | Fitting Manager | Export BOM | Properties | Block Utilities
```

Thay đổi so với hiện tại:
- ❌ Bỏ tab **Fitting Handle** (BOM Export + Ballooning → chuyển sang tab Export BOM)
- ❌ Bỏ tab **Fitting Table** (chức năng mở window → nút *Fitting Database* trong Fitting Manager)
- ➕ Thêm **Detail Manager**, **Fitting Manager**, **Export BOM**, **Properties**
- ✅ Giữ **Block Utilities** nguyên trạng

> ⚠️ Đổi thứ tự tab vi phạm quy tắc "không đổi thứ tự sau deploy" — **đã được chấp nhận**.
> User cũ phải **Reset Palette** để thấy đúng thứ tự mới (AutoCAD cache theo GUID).

### 4.1 Tab **Detail Manager**

```
┌─────────────────────────────────────┐
│ [ Get Detail ]                      │  Row 1
├─────────────────────────────────────┤
│ No │ Detail        │ Fittings       │  Row 2 — DataGrid
│ 1  │ Detail A      │ 12             │
├─────────────────────────────────────┤
│ Properties                     [▼]  │  Row 3 — pane collapse được
│   Detail Name: ...                  │
│   Fitting Data:                     │
│     File Name │ Part Complete ID │  │
│     Name      │ Description      │  │
└─────────────────────────────────────┘
```
- `Get Detail` — logic **xây dựng sau**, giai đoạn này chỉ dựng UI.
- Click 1 dòng detail → Properties pane hiện Detail Name + list fitting trong detail đó.

### 4.2 Tab **Fitting Manager**

```
┌──────────────────────────────────────────────────────┐
│ [Add ▾] [Insert Fitting Table] [Fitting Database]    │  Row 1
│ [Scan Fitting Table] [Insert to CAD]                 │
│   Add ▾ = Add from CAD / Add from Inventor /         │
│           Import From Drawing                        │
├──────────────────────────────────────────────────────┤
│ ( ) Fittings In Hull   ( ) Fittings In Equipment     │  Row 2 — filter
├──────────────────────────────────────────────────────┤
│ File Name    │ Part Complete ID │ Name      │ Pos │🔍│  Row 3 — DataGrid
│ CAS-0034664  │ 400284281        │ Guide Ass │ 004 │🔍│
├──────────────────────────────────────────────────────┤
│ Properties                                      [▼]  │  Row 4 — pane
│   Part Complete ID / Name / Description / Mass /     │
│   Material / Designer / Revision / UoM / Block Name  │
└──────────────────────────────────────────────────────┘
```

**Nút:**
- `Add` — màu **navy**, kèm dropdown 3 option.
- `Fitting Database` — mở `FittingTableWindow` ở chế độ viewer.
- `Scan Fitting Table` — quét block trong bản vẽ, đọc Xrecord, nạp grid.
- `Insert to CAD` — đặt BlockReference của fitting đã chọn ra model space.

**Filter (option button):**
- Chọn `Fittings In Hull` → chỉ hiện fitting HULL
- Chọn `Fittings In Equipment` → chỉ hiện fitting EQUIPMENT
- Chọn **cả hai** → show all

**DataGrid:**
- Gom theo `FittingGuid` — **1 dòng / fitting**, không tách theo view.
- Cột File Name **bỏ hậu tố view** (`CAS-0034664_tv` → `CAS-0034664`).
- Mỗi dòng có **icon zoom & highlight** tới fitting trên bản vẽ.
- Binding 2 chiều với Fitting Database (cùng đọc/ghi Xrecord).

**Logic đánh Position — chi tiết:**

| Tình huống | Hành vi |
|---|---|
| Ban đầu | Cột Position **để trống** |
| Chọn nhiều row → nhập position cho row đầu | Các row sau **auto number** tiếp theo |
| Click ô góc trên-trái row header | **Select all** (giống Excel) |
| Nhập position đã tồn tại | Cảnh báo *"đã có duplicate position, có muốn re-number không?"* |
| → Đồng ý renumber | Nhóm được chọn giữ số mới; các dòng duplicate bị đẩy tiếp theo số của nhóm |
| Màu nhóm được chọn | 🔵 **Blue** |
| Màu dòng bị renumber do duplicate | 🔴 **Red** |
| Filter = `Fittings In Equipment` | **Tự động** đánh position từ `01` trở đi (vẫn cho renumber + sort) |

> **Nguyên tắc**: Fitting Table là gốc quản lý — `Position` cho fitting in hull,
> `Order number` cho fitting in equipment.

### 4.3 Tab **Export BOM**

```
┌──────────────────────────────────────────────────────┐
│ [ Scan Fittings ]  (navy)                            │  Row 1
├──────────────────────────────────────────────────────┤
│ DataGrid — header đổi theo tên block được scan       │  Row 2
├──────────────────────────────────────────────────────┤
│ [ Export BOM ]                                       │  Row 3
├──────────────────────────────────────────────────────┤
│ [ Place Balloon ]   ( ) Automatic   ( ) Manual       │  Row 4
└──────────────────────────────────────────────────────┘
```

**DataGrid — 2 tình huống theo tên block được scan:**

| | Tình huống 1 | Tình huống 2 |
|---|---|---|
| Tên block | `A1` | dạng `9D-04P_Assy` |
| Panel name | — | tách ra: `9D-04P` |
| Header | Position, Vault Name, Part ID, X.Class, Description, Detail | Vault Name, Part ID, X.Class, Description, Detail, `<panel>Quantity`, `<panel>Position` |
| Nguồn logic | giống `scan hull from drawing` | giống `scan equipment from drawing` |
| `<panel>Quantity` | — | số lượng fitting trong equipment đó |
| `<panel>Position` | — | đánh từ `01`, theo thứ tự order trên Fitting Manager |

- DataGrid **read-only** — chỉ binding từ Fitting Manager, không cho sửa trực tiếp.
- `Place Balloon`: chọn `Automatic` thì ẩn `Manual` và ngược lại.
  Map sang chức năng sẵn có: **Manual** = `Place Balloon`, **Automatic** = `Mass Auto Balloon`.

### 4.4 Tab **Properties**

```
┌──────────────────────────────────────┐
│ [ Select Object ]                    │
├──────────────────────────────────────┤
│ Toàn bộ properties + Xrecord của     │
│ đối tượng được chọn                  │
└──────────────────────────────────────┘
```
- Lệnh CAD: **`MCG_GetFittingProperties`**
- Hiển thị đầy đủ properties + nội dung Xrecord của đối tượng.

### 4.5 Tab **Block Utilities**
Giữ nguyên `BlockUtilitiesView` hiện tại, không thay đổi.

---

## 5. Nguyên tắc thiết kế UI

- **Responsive**: mọi entity trên palette phải auto-resize hài hòa khi user co kéo palette.
  Dùng `Grid` với `*` sizing + `MinWidth/MinHeight`, tránh `Width`/`Height` cứng.
- **Nhiều pane trong 1 tab** → bố trí dạng **StackPanel** với:
  - Icon **collapse / expand** từng pane
  - Cho phép **resize height** của pane (GridSplitter)
- Tái dùng `FittingStyles.xaml` cho toàn bộ tab mới.
- Nút chính mỗi tab dùng `PrimaryButtonStyle` (navy) theo yêu cầu: `Add`, `Scan Fittings`.

---

## 6. FittingTableWindow — tái cấu trúc thành viewer

**Giữ**: layout grid, cây Categories, Global Search, cột hiển thị, Preview pane.

**Bỏ** (vì không còn project folder / không còn CRUD ở đây):
- Nút `Load Folder` + label `Project: ...`
- Nút `Add from CAD`, `Add from Inventor`, `Import from Drawing` (đã chuyển sang palette)
- Nút `Auto-Assign Pos`, `Push Update`, `Insert Fitting Table`, `Insert to CAD` (chuyển sang palette)
- Còn lại: `Refresh` (hoặc bỏ luôn nếu đã binding tự động)

**Mở bằng**: nút `Fitting Database` trên tab Fitting Manager.

---

## 7. Code sẽ bị loại bỏ

| Thành phần | Lý do |
|---|---|
| `Utilities/FittingManagement/CatalogJsonStore.cs` | Không còn JSON |
| `Services/FittingManagement/Library/ActiveProjectContext.cs` | Không còn khái niệm Project Folder |
| `Services/FittingManagement/Library/LastProjectSettingsStore.cs` | Không còn project để nhớ |
| `PublishToCentralLibrary` — phần `db.Wblock()` ra file | Không còn thư viện .dwg trên đĩa |
| `InsertBlockFromLibrary` — phần đọc side-database | Block đã có sẵn trong BlockTable |
| `CatalogItem.FilePath` | Không còn file .dwg tương ứng |
| `MongoDB.Driver` trong .csproj | Vốn đã là dependency chết, chưa từng được dùng |
| Tab `FittingHandleView` + `TemplateView` | Bị bỏ khỏi palette |

⚠️ **Không migrate dữ liệu** — `FittingCatalog.json` hiện có (39 fitting trong Test Dwg)
là dữ liệu test, bắt đầu lại từ đầu theo luồng mới.

---

## 8. Thứ tự triển khai đề xuất

| Phase | Nội dung | Ghi chú |
|---|---|---|
| **1** | Tầng lưu trữ: model + `FittingCatalogStore` (NOD read/write) + `FittingBlockXrecord` (block read/write) + sinh GUID 2 tầng | Nền móng, làm trước tiên |
| **2** | `Scan Fitting Table` — đọc NOD + reconcile block "lạ" → in-memory store | Kiểm chứng phase 1 chạy đúng |
| **3** | Tái cấu trúc PaletteManager → 5 tab; dựng khung UI rỗng cho 4 tab mới | Có thể làm song song phase 1-2 |
| **4** | Tab **Properties** + lệnh `MCG_GetFittingProperties` | Đơn giản nhất, dùng để debug Xrecord các phase sau |
| **5** | Tab **Fitting Manager** — grid, filter, properties pane, binding | Khối lượng lớn nhất |
| **6** | Logic **Position** (group-fill, duplicate renumber, màu blue/red, auto cho Equipment) | Phức tạp, tách riêng |
| **7** | Chuyển Import từ Inventor/Drawing/CAD sang ghi Xrecord thay JSON | Đụng code cũ nhiều |
| **8** | `Insert to CAD` trên palette | Phụ thuộc phase 7 |
| **9** | Tab **Export BOM** — 2 tình huống header, Export, Place Balloon | Tái dùng logic BOM sẵn có |
| **10** | Tái cấu trúc `FittingTableWindow` thành viewer | Sau khi palette đã chạy ổn |
| **11** | Tab **Detail Manager** (UI trước, logic sau) | Logic chưa định nghĩa |
| **12** | Dọn code chết (mục 7) + cập nhật CLAUDE.md §9 + PALETTE_GUIDE.md | Cuối cùng |

---

## 9. Điểm còn mở

### Đã giải quyết

| # | Vấn đề | Kết luận |
|---|---|---|
| 1 | Layout Properties pane (ảnh mockup bị mất) | **Không cần mockup.** Properties pane chỉ là StackPanel ở dưới cùng, hiển thị chi tiết khi click 1 row bất kỳ trên grid fitting. Áp dụng cho cả tab Detail Manager và Fitting Manager. |
| 2 | Logic `Get Detail` của tab Detail Manager | **Làm sau.** Phase 11 chỉ dựng UI, logic định nghĩa sau. |

| 3 | Rủi ro mất dữ liệu do `PURGE` | **Lưu catalog ở NOD của bản vẽ** (mục 2.2). NOD ở cấp drawing, `PURGE` không đụng tới. Block vẫn giữ Xrecord đầy đủ để tự mô tả khi được copy sang bản vẽ khác. |
| 4 | Tái dùng fitting giữa nhiều bản vẽ | **Mô hình template drawing** (mục 3.1). Dự án đầu Import từ Inventor dựng template; dự án sau copy template; chỉ fitting mới chưa có mới cần Import bổ sung. |

### Còn mở

*(chưa có)*
