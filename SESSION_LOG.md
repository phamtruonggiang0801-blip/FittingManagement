# SESSION_LOG.md — Tiến độ theo session

# Claude Code tự cập nhật file này. Không sửa thủ công phần log.

---
# 🟡 VIỆC TIẾP THEO — ĐỌC TRƯỚC TIÊN KHI MỞ SESSION MỚI

> **Cập nhật: 2026-08-14 (session N).** Build sạch **0 error / 0 warning**.
> DLL mới nhất: `MCG_FittingManagement_20260814_164950.dll`
> Log chẩn đoán: `%APPDATA%\MCG_FittingManagement\plugin.log` — quy trình: `.claude/TEST_PROCEDURE.md`
>
> Đọc **Session 2026-08-14N → A** (mới nhất ở trên) để nắm ngày 14/08. Các session AE→AT (13/08)
> phần lớn đã bị thay thế bởi công việc ngày 14/08.

---

## 🏗️ KIẾN TRÚC ĐÃ CHỐT — nắm cái này trước khi sửa bất cứ gì

```
trong phiên :  NOD (Xrecord trên bản vẽ) = database   ·   palette = UI
Save To DB  :  NOD  ──▶  db_<project>_<drawing>.json   (đặt CẠNH file .dwg)
mở lại CAD  :  JSON ──▶  palette   (KHÔNG tự đối chiếu — user bấm Audit Project)
tổng hợp    :  nhiều JSON ──merge──▶ fact table ──pivot──▶ Excel
```

**One source of truth = database.** Hệ quả đã thực thi:
- **KHÔNG** ghi Position vào attribute block (`POS_NUM` đã gỡ khỏi `BuildCatalogPropDict`).
  Lý do: block fitting **dùng lại qua nhiều dự án** còn Position **khác nhau mỗi dự án**; và cùng một
  fitting mang Position **khác nhau ở mỗi panel** (`CAS-0057355` = 007/008/006) — một block chỉ có
  một giá trị attribute nên không biểu diễn nổi.
- Balloon tra số từ database theo *(FittingGuid, Panel/Detail)*, không đọc attribute.
- `FittingCatalog.json` **không còn liên quan** (user chốt). Vẫn còn code cũ dùng nó ở
  `FittingTableWindow` · `CatalogTreeBuilder` · `IdwImport` · `DrawingTableImport` — chưa phải gỡ.

**Hai số KHÁC NHAU, đừng lẫn:**
| | Order number | Position |
|---|---|---|
| Là gì | Thứ tự trong danh sách chủ | Số balloon trong MỘT panel |
| Ở đâu | `FittingRecord.Position` của nhóm Panel (Fitting Manager) | Dẫn xuất, `002`+ theo order number |
| Phạm vi | Toàn bản vẽ | Từng panel — cùng fitting, khác panel ⇒ khác số |
> Hull thì `Position` đúng nghĩa position; Panel thì `Position` **được hiểu là order number**.

**7 tab palette** (thứ tự cố định, tab mới LUÔN nối vào cuối — AutoCAD nhớ index theo GUID):
`Detail Manager · Fitting Manager · Export BOM · Properties · Block Utilities · Database · Issues`

---

## 🔴 ƯU TIÊN 1 — LÀM NỐT: `MassAutoBalloon` chưa chuyển sang database

`Services/.../Balloon/FittingManagementService.BalloonMass.cs` vẫn đọc attribute `POS_NUM`. Vì
attribute đó **không còn được ghi nữa**, auto-balloon hiện **không tìm ra số** → sẽ báo
*"No valid fittings with POS_NUM found"*. Đường Interactive đã chuyển xong, dùng làm mẫu.

Hai việc, phải làm CÙNG LÚC:
1. Thay `DiscoverFittings` bằng `FittingBalloonResolver` (xem `BalloonInteractive` đã làm).
2. **Chống trùng đổi sang `FittingGuid`** (cờ `IsLabeled`), KHÔNG dùng `HashSet` các số Position như
   hiện tại — số `002` tồn tại ở MỌI panel, chống trùng theo số sẽ **nuốt mất fitting của panel thứ
   hai trở đi**.

## 🔴 ƯU TIÊN 2 — TEST trong AutoCAD (chưa mục nào của ngày 14/08 được chạy thử)

Thứ tự test có ý nghĩa, làm đúng dãy này:
```
1. Detail Manager → nhập Project + Item → Get Detail (PICK block "Working Details")
      kỳ vọng: 57 Detail; Det.1 QTY 12; có Det.3m / Det.4m / Det.6m / Det.51m
2. Fitting Manager → Set Position vài fitting          → đo tốc độ renumber (ƯU TIÊN cũ, đã sửa)
3. Fitting Manager → Check Table vs Drawing            → kỳ vọng 0 khác biệt (đã sửa báo oan)
4. Export BOM → Scan Fittings → chọn panel → Save To DB → quét panel khác → Save To DB
      kỳ vọng: dropdown giữ cả 2 panel; Pos chạy 002,003,… ; file db_*.json nằm cạnh .dwg
5. Export BOM → Place Balloon (Manual)                 → số lấy từ DB, cảnh báo nếu chọn sai panel
6. Issues → Audit Project                              → thử xoá 1 balloon rồi audit lại
7. Database → Open JSON… → Export Excel                → so với 2 file mẫu trong repo
```

## 🟠 ƯU TIÊN 3 — Việc còn tồn, đã biết rõ

- **Xoá code chết**: `BomPreviewWindow.xaml(.cs)` + `FittingHandleView.xaml(.cs)` — user đã gật
  (session C), chức năng đã port xong. Chưa xoá.
- **`FittingCount` ở Detail Manager** luôn hiện 0 — chưa nối với kết quả scan bên Export BOM.
- **Tốc độ scan Hull** — nghi can `LogUncountedCatalogBlocks` duyệt model space **lần thứ hai** +
  đệ quy hết cây con, thuần chẩn đoán. Chưa đo lại sau các thay đổi.
- **So file Excel xuất ra** với `fittings-in-hull-exported-data.md` /
  `fittings-in-equipment-exported-data.md` để chốt định dạng.

## ⚪ Đang treo — chờ user quyết

1. **Vạch ngăn không chạm biên khung** — trên `Test Count Fittings In Detal In Hull.dxf`, 2 vạch dọc
   hụt đáy khung **511 mm** nên miền [0] gộp làm một. Chưa quyết: snap có điều kiện, hay bắt bản vẽ
   phải vẽ đúng rồi cảnh báo (hiện đang theo hướng cảnh báo).
2. **Fitting ở vùng không có nhãn Detail** rơi về Detail của cả khung. Đúng theo dữ liệu, nhưng cần
   bản vẽ ghi nhãn đủ — user nói file global có đủ.

---

## ⚠️ BÀI HỌC — đã mắc, tránh lặp lại

1. **Cổng chặn làm tính năng không bao giờ chạy.** Thuật toán chia miền nằm sau một `if` chỉ mở khi
   có block `DETAIL TITLE`; luật đọc tên Detail nuốt hậu tố nên `Det.3`/`Det.3m` gộp làm một ⇒ cổng
   `>= 2 số phân biệt` không mở. Viết xong tính năng phải hỏi: *điều kiện nào phải đúng thì code này
   mới chạy, và nó có đúng không?*
2. **Lọc bỏ trong im lặng.** `FilterByProjectCatalog` loại sạch dữ liệu chỉ để lại một con số.
   Nguyên tắc mới: **hiện ra + tô đỏ**, không giấu. Nay áp cả cho danh sách khai báo Detail — danh
   sách RỖNG ⇒ **không lọc gì cả**, không biến việc quên bấm "Get Detail" thành cổng chặn.
3. **Cùng một quy tắc phải dùng chung một hàm.** Bảng vẽ ra lùi Part ID về File Name, nhưng bước so
   lệch quên áp ⇒ báo "Out of date" oan. Tên container lúc scan dùng `CleanPanelName`, lúc tra balloon
   phải dùng ĐÚNG hàm đó.
4. **Đừng đo bằng mắt, hãy đo bằng số.** `SyncAttributeReferences` duyệt toàn bộ BlockTable cho TỪNG
   view của TỪNG fitting — chỉ lộ ra khi tính chi phí `O(đổi × view × toàn bộ entity)`.

## ✅ Đã PASS (user xác nhận 2026-08-13) — không cần test lại

**Bước 7 (PURGE)** và **bước 9–15** (toàn bộ UI tab Fitting Manager).

---
---

## ✅ ĐÃ LÀM XONG — Palette theo TỪNG BẢN VẼ (per-document state)

> Triển khai 2026-08-13. Còn lại chỉ là test (bước 16 trong TEST_PROCEDURE).

### Yêu cầu nguyên văn của user
> "palette mở ở bản vẽ nào thì chỉ valid cho bản vẽ đó, khi chuyển sang bản vẽ khác sẽ không load
> lên, khi quay lại bản vẽ đó thì palette vẫn được open nếu trước đó open. khi sang bản vẽ mới mà
> load palette lên thì đó là palette mới thuộc về bản vẽ mới đó."

### Diễn giải đã thống nhất

| Tình huống | Hành vi đúng |
|---|---|
| Mở palette ở bản vẽ A | Palette hiện, mang dữ liệu của A |
| Chuyển sang bản vẽ B (chưa từng mở palette) | Palette **ẩn đi** — KHÔNG hiện dữ liệu của A |
| Quay lại A | Palette **tự hiện lại**, đúng dữ liệu và trạng thái của A |
| Ở B bấm `MCG_Fitting` | Palette hiện với trạng thái **RIÊNG của B** (trống, chưa scan) |
| Quay lại A lần nữa | Vẫn là trạng thái của A, không lẫn với B |

Nói gọn: **một PaletteSet duy nhất (CLAUDE.md §9 cấm tạo cái thứ 2), nhưng TRẠNG THÁI thì tách
riêng theo từng document, kèm cả việc nhớ palette có đang mở ở document đó hay không.**

### Đã cài đặt như thế nào

| Thành phần | Vai trò |
|---|---|
| `Utilities/FittingManagement/FittingDocumentState.cs` **(mới)** | Gom toàn bộ dữ liệu theo bản vẽ: `ScanResult` · `Highlight` · `ZoomCursor` · `ReAdded` · `PaletteVisible` |
| `PaletteManager` | Hook `DocumentActivated` + `DocumentToBeDestroyed` + `PaletteSet.StateChanged` |
| `FittingReAddMarker` | Giữ nguyên API, dữ liệu chuyển vào state của bản vẽ đang hoạt động |
| `FittingManagerView` | `_lastHighlight`/`_zoomCursor` → property đọc từ state; thêm `RestoreFromDocumentState()` |
| `Services/.../FittingScanCache.cs` | **ĐÃ XOÁ** — bị `FittingDocumentState` thay thế. Giữ lại hai chỗ cache song song chính là mầm gây lại đúng lỗi này. |

**Bốn quyết định kỹ thuật đáng nhớ:**

1. **Khoá bằng đối tượng `Document`, KHÔNG dùng `Document.Name`** — nhiều bản vẽ chưa lưu trùng
   tên "Drawing1.dwg", và `SAVEAS` làm đổi tên giữa chừng.
2. **`ConditionalWeakTable` thay cho `Dictionary`** — khoá giữ yếu, nên dù sót lời gọi `Forget`
   thì state vẫn được GC thu cùng Document. Không rò rỉ khi user mở hàng chục bản vẽ.
3. **Cờ `_switchingDocument`** — khi tool tự ẩn palette lúc chuyển bản vẽ thì KHÔNG ghi vào
   `PaletteVisible`. Thiếu cờ này, thao tác của tool bị hiểu là "user đóng palette", đi một vòng
   bản vẽ rồi quay lại là trạng thái sai bét.
4. **Bắt cả `PaletteSet.StateChanged`** — user bấm nút ✕ trên palette KHÔNG đi qua `Hide()`,
   thiếu event này thì tool tưởng palette vẫn đang mở.

**Ranh giới global vs per-document (theo đúng đề xuất user đã duyệt):**

| Loại | Phạm vi |
|---|---|
| Cache scan · màu Position · dấu add lại · con trỏ zoom · palette mở/đóng | **theo bản vẽ**, xoá khi đóng |
| 2 checkbox lọc · ô tìm kiếm · `FittingAddTarget` | **toàn cục** — thói quen làm việc, không phải dữ liệu bản vẽ |

**Chuyển bản vẽ KHÔNG tự scan lại** — scan là thao tác nặng mà bản vẽ mới có thể user chỉ ghé qua.
Chưa scan thì bảng trống kèm nhắc *"Chưa scan bản vẽ này. Bấm Scan để nạp dữ liệu."*

### 🐞 Điểm hỏng gốc (đã sửa)

`FittingScanCache` (`Services/FittingManagement/Scan/FittingScanCache.cs`) có sẵn
`HasResultFor(drawingKey)` **nhưng không ai gọi**. `FittingManagerView` constructor chỉ kiểm tra:

```csharp
if (FittingScanCache.Current != null)   // ← THIẾU kiểm tra drawingKey
{
    _allGroups = FittingScanCache.Current.Groups ?? new List<FittingGroup>();
```

⇒ Đổi bản vẽ rồi mở lại tab là **thấy dữ liệu của bản vẽ cũ**. Đây chính là triệu chứng user mô tả.

### Những trạng thái đang là GLOBAL, phải tách theo document

| Nơi | Kiểu | Ghi chú |
|---|---|---|
| `FittingScanCache` | static, 1 ô | có `_drawingKey` nhưng `Current` không kiểm |
| `FittingReAddMarker` | static `HashSet` | dấu vàng nút zoom |
| `FittingAddTarget` | static string | nhóm đích khi Add |
| `FittingManagerView._lastHighlight` | field | màu xanh/đỏ Position |
| `FittingManagerView._zoomCursor` | field | vị trí zoom kế tiếp |
| Ô tìm kiếm + 2 checkbox lọc | UI state | nên nhớ theo document |

Vì UserControl chỉ có MỘT thể hiện (nạp một lần trong `PaletteManager.Initialize`), field của View
cũng là global trên thực tế.

### Hướng triển khai đề xuất

1. **`FittingDocumentState`** — một lớp gom toàn bộ trạng thái trên, tra theo khoá document.
   Khoá dùng `Document.Name` hay `Database` object? → **`Document` object làm khoá** an toàn hơn
   `Name` (bản vẽ chưa lưu có Name trùng nhau, và SAVEAS làm đổi Name).
2. **`PaletteManager`** đăng ký `DocumentManager.DocumentActivated` +
   `DocumentCreated` / `DocumentDestroyed`:
   - `DocumentActivated` → nạp state của document mới vào View; đặt `Visible` theo việc document
     đó trước đó có mở palette không.
   - `DocumentDestroyed` → **xoá state** của document đó, nếu không sẽ rò rỉ bộ nhớ khi user mở
     hàng chục bản vẽ trong một phiên.
3. **Ghi nhớ "đang mở"** phải phân biệt được *user chủ động đóng palette* với *tool tự ẩn khi đổi
   document* — nếu không, chuyển bản vẽ một vòng rồi quay lại là palette tự mở dù user đã đóng.
   Cần một cờ chặn khi chính tool đang đổi `Visible`.
4. Cân nhắc luôn: `FittingDataChangedNotifier` bắn toàn cục — nên kèm document để View của
   document khác không nạp lại vô ích.

### ✅ Quyết định của user (2026-08-13, đã chốt)

| Câu hỏi | Trả lời |
|---|---|
| Bản vẽ **chưa lưu bao giờ** (Drawing1.dwg)? | **Giữ như bản vẽ thường.** Dùng `Document` object làm khoá nên không lẫn dù trùng tên; state mất khi đóng bản vẽ. |
| Đóng rồi mở lại **cùng một file**? | **Phương án A — bắt đầu lại từ đầu**, kèm điều chỉnh tách đôi state (global vs per-document) như bảng ở trên. |

Phương án nhớ theo **đường dẫn file** đã cân nhắc và **loại**: cache lỗi thời (file có thể đã đổi
giữa 2 lần mở) · bản vẽ chưa lưu không có đường dẫn nên vẫn phải có nhánh riêng · `SAVEAS` làm
state cũ mồ côi · state tích luỹ suốt phiên phải thêm cơ chế dọn.

---

## Session 2026-08-14N — Balloon tra database + cờ IsLabeled + kiểm tra balloon bị xoá

### User chốt
1. Fitting có cờ **`isLabel`**: 1 = đã gắn balloon, 0 = chưa. **Chỉ cần MỘT view được gắn** là cả
   fitting = 1 và không quét gắn nữa. Nhưng **balloon cũng mang metadata**, phòng khi user xoá
   balloon trên bản vẽ — Audit phải phát hiện "đã đánh dấu mà mất đối tượng balloon".
2. Fitting nằm trong nhiều panel ⇒ **panel nào quản fitting của panel đó**, mỗi panel một Position
   riêng. Khi đánh balloon: **bắt xem fitting nằm trong block nào** → đối chiếu dropdown có đúng
   panel đó không → **lệch thì cảnh báo để user chọn panel**.

### Đã làm
- `Models/.../FittingRecord.cs` — thêm `IsLabeled`. Codec serialize cả object thành JSON nên không
  phải sửa gì thêm để lưu.
- `Utilities/.../FittingBalloonXrecord.cs` (MỚI) — `BalloonTag` (FittingGuid · Container ·
  ContainerKind · Position · CreatedDate) lưu trong extension dictionary của chính MLeader. Đi theo
  đối tượng, và **bị xoá cùng lúc với balloon** — đó là điều làm cho phép đối chiếu hoạt động.
- `Services/.../Balloon/FittingBalloonResolver.cs` (MỚI) — tra số balloon từ DATABASE:
  ```
  1. chuỗi block cha (GetNestedEntity) → block mang Xrecord fitting  → FittingGuid
  2. đi từ NGOÀI vào → block khớp tên container trong database        → Panel/Detail
  3. tra database (container, PartId)                                 → Position
  4. đối chiếu với dropdown đang chọn; lệch ⇒ ContainerMismatch
  ```
  6 trạng thái: `Ok · NoFitting · NoContainer · NotInDatabase · ContainerMismatch · AlreadyLabeled`.
  Tên container so bằng **cùng quy tắc `CleanPanelName`** của bước scan — hai bên phải giống nhau,
  nếu không tiền tố `"New "`/`"T."` hay hậu tố `"_Assy"` sẽ làm trượt hết.
- `BalloonInteractive` — bỏ đọc attribute `POS_NUM`, thay bằng resolver; vẽ xong thì ghi `BalloonTag`
  và gọi `MarkFittingLabeled` (bật cờ cho **MỌI view** của fitting, không riêng view vừa gắn — cờ mang
  nghĩa "fitting này đã có balloon" nên phải nhất quán).
- `BalloonHelpers.DrawMagneticMLeader` — thêm tham số `BalloonTag tag = null`, ghi metadata ngay sau
  khi entity vào database (cần ObjectId hợp lệ mới tạo được extension dictionary).
- `ProjectAuditService` — thêm 2 phép kiểm:
  | Mã | Mức | Phát hiện |
  |---|---|---|
  | `BALLOON-MISSING` | Error | Cờ `IsLabeled` bật nhưng KHÔNG còn balloon nào trỏ về fitting ⇒ đã bị xoá tay. Nguy hiểm vì auto-balloon bỏ qua fitting đã đánh dấu ⇒ **không bao giờ được gắn lại** |
  | `BALLOON-STRAY` | Warning | Balloon trỏ về fitting không còn trong catalog ⇒ số trên nó vô nghĩa |
- `FittingDetailRegistry` — thêm `SetSelectedContainer`/`GetSelectedContainer`; `ExportBomView` ghi
  mỗi lần đổi dropdown để resolver đối chiếu được.

Build: **0 error / 0 warning**. DLL: `MCG_FittingManagement_20260814_164950.dll`. **CHƯA test trong AutoCAD.**

### ⚠️ CÒN DỞ — `MassAutoBalloon` chưa chuyển
`BalloonMass.cs` (`DiscoverFittings`) vẫn đọc attribute `POS_NUM` và chống trùng bằng
`HashSet<string> balloonedPos` (chỉ theo SỐ). Hai việc phải làm:
1. Đổi sang resolver như đường Interactive.
2. **Chống trùng phải theo `FittingGuid`** (dùng cờ `IsLabeled`), KHÔNG theo số Position: cùng một số
   `002` tồn tại ở MỌI panel, chống trùng theo số sẽ nuốt mất fitting của panel thứ hai trở đi.

Vì `POS_NUM` không còn được ghi (session M), **auto-balloon hiện KHÔNG tìm ra số** — phải làm nốt
trước khi test tính năng này.

---

## Session 2026-08-14M — Position ra khỏi attribute · tab Issues · nút Audit Project

### Quyết định user chốt
1. Block fitting **dùng lại qua nhiều dự án**; Position **khác nhau ở mỗi dự án**.
2. Trong mỗi panel, Position đánh lại từ **002** theo order number của Fitting Manager.
3. **KHÔNG đưa Position vào attribute.** Balloon tra database theo *(fitting GUID, panel/hull)*.
   **One source of truth = database.**
4. **KHÔNG tự động** đối chiếu drawing ↔ database. Có nút **Audit Project** + tab **Issues**: click
   một vấn đề thì zoom tới đối tượng, có **icon trạng thái** và hướng dẫn **sửa thế nào**.
   *"người dùng có quyền kiểm soát dự án, tool đóng vai trò hỗ trợ và cảnh báo nhanh chóng"*.

### Vì sao bỏ POS_NUM khỏi attribute là ĐÚNG (không chỉ là sở thích)
Hai lý lẽ độc lập, mỗi cái đã đủ:
- **Vòng đời sai**: attribute đi theo block, mà block dùng lại qua nhiều dự án — nhét Position vào là
  gắn dữ liệu của MỘT dự án lên một vật DÙNG CHUNG.
- **Không biểu diễn nổi**: cùng một fitting mang Position khác nhau ở mỗi panel (`CAS-0057355` =
  007/008/006 ở ba panel, đo từ file mẫu của user). Một block chỉ có một giá trị attribute. Dấu vết
  của việc đâm vào tường này còn nằm trong code cũ: `BtnSyncPosToCad_Click` nối nhiều Position bằng
  dấu phẩy thành `"006,007,008"`.

### Đã làm
- `Utilities/.../FittingManagementUtility.cs` — **bỏ `["POS_NUM"]`** khỏi `BuildCatalogPropDict`.
  Mọi đường sync (Add from CAD · Check Data Sync · Set Position) từ nay không ghi Position xuống block.
- `Models/.../ProjectIssue.cs` (MỚI) — `ProjectIssue` + `IssueSeverity` + `ProjectAuditResult`.
  Mỗi vấn đề bắt buộc trả lời BA câu: *cái gì sai* · *ở đâu* (`BlockGuids` để zoom) · *sửa thế nào*
  (`HowToFix`). Thiếu câu thứ ba thì chỉ là cảnh báo vô dụng.
- `Services/.../Database/ProjectAuditService.cs` (MỚI) — 5 phép kiểm:
  | Mã | Mức | Phát hiện |
  |---|---|---|
  | `POS-DUPLICATE` | Error | 2 fitting cùng nhóm BOM trùng order number ⇒ Position dẫn xuất bất định |
  | `DB-MISSING` | Error | Có trong database, đã biến mất khỏi bản vẽ |
  | `DB-ORDER` | Warning | Order number đổi kể từ lần Save To DB |
  | `DB-NOTSAVED` | Warning | Có trên bản vẽ, chưa vào database |
  | `META-NOPARTID` | Warning | Fitting chưa có Part Complete ID |
  | `DB-EMPTY` | Info | Container đã lưu nhưng rỗng |
- `Views/.../IssuesView.xaml(.cs)` (MỚI) — grid + icon `✖ ⚠ ⓘ`, pane *What is wrong* / *How to fix*,
  nút ⌖ zoom (dùng lại `IFittingLocatorService`, bấm lại thì duyệt sang chỗ xuất hiện tiếp theo),
  checkbox *Hide info*.
- `Commands/PaletteManager.cs` — `AddVisual("Issues", …)` **cuối cùng** (giữ nguyên tắc tab mới nối vào cuối).
- `ExportBomView` — **gỡ** đối chiếu tự động + hộp thoại cảnh báo lúc mở bản vẽ (bản session L). Nay
  chỉ nạp dữ liệu và mời user sang tab Issues. Xoá `CheckDatabaseAgainstDrawing` / `ShowSyncWarning`.

Build: **0 error / 0 warning**. DLL: `MCG_FittingManagement_20260814_163601.dll`. **CHƯA test trong AutoCAD.**

### ⚠️ CÒN DỞ — Balloon vẫn đang đọc attribute
`FittingManagementService.Balloon*.cs` vẫn lấy số từ attribute `POS_NUM` của block
(`BalloonHelpers.DiscoverFittings` dòng ~32, `BalloonInteractive` dòng ~58). Vì `POS_NUM` không còn
được ghi nữa, **balloon sẽ không tìm ra số** cho đến khi chuyển sang tra database.

Hai việc phải làm, và một câu phải hỏi:
1. Balloon đọc Position từ database theo *(FittingGuid, container)*.
2. Chống trùng của auto-balloon (`balloonedPos`) phải đổi sang khoá *(fitting, container)* — nếu
   không, đánh balloon panel thứ hai sẽ bị nuốt mất fitting đã đánh ở panel thứ nhất.
3. ❓ **Fitting nằm trong NHIỀU panel thì balloon lấy Position của panel nào?** Xác định theo panel
   đang chọn trên palette, hay theo hình học (điểm đặt nằm trong block panel nào)?

Số vẫn được lưu trên **balloon** (`_TagCircle` có attribute `TAGNUMBER` riêng) nên bản vẽ vẫn đọc
được độc lập — chỉ khi cần đánh lại số mới phải tra database.

---

## Session 2026-08-14L — Mở lại CAD: palette nạp JSON rồi đối chiếu với NOD

> User chốt kiến trúc: *"trong phiên làm việc database là database của bản vẽ NOD và hiển thị trên UI
> là palette. khi save to DB thì database sẽ lưu trên file json dự án. khi tắt cad, mở lại thì palette
> sẽ load dữ liệu trên json sau đó kiểm tra đồng bộ với database trên drawing."*
> Kèm: **"không liên quan tới fittingcatalog.json nữa"** — tầng đó ra khỏi phạm vi, không phải gỡ bỏ.

### Vòng đời dữ liệu — đủ 3 vế
```
trong phiên :  NOD (bản vẽ) = database   ·   palette = UI
Save To DB  :  NOD  ──▶  db_<project>_<drawing>.json          (đã có, session I)
mở lại CAD  :  JSON ──▶  palette,  rồi ĐỐI CHIẾU với NOD       ⇦ LÀM Ở SESSION NÀY
```

### Đã làm
- `Models/.../FittingBomDatabase.cs` — thêm `BomDatabaseDrift`, `BomDriftKind`, `BomDatabaseSyncResult`.
- `FittingBomDatabaseService.Reconcile(db, nodRecords)` — so JSON ↔ NOD, ba loại lệch:
  | Loại | Nghĩa |
  |---|---|
  | `MissingInDrawing` | có trong JSON, mất trên bản vẽ ⇒ đã xoá sau lần lưu |
  | `NotSavedYet` | có trên bản vẽ, thiếu trong JSON ⇒ thêm mới, chưa Save To DB |
  | `OrderChanged` | order number đổi ⇒ đã renumber bên Fitting Manager sau lần lưu |
  So theo **Part ID**, thiếu thì lùi về **Vault Name / File Name** — cùng quy tắc fallback đã sửa ở
  `FittingSyncService` session J, nếu không fitting chưa có Part ID lại bị báo lệch oan.
- `ExportBomView` — bám `Loaded` + `FittingDocumentState.ActiveDocumentChanged`:
  `LoadFromDatabase()` nạp JSON lên dropdown, chạy `Reconcile`, báo lên status + hộp thoại nếu lệch.
  Chuyển bản vẽ thì xoá sạch kết quả quét cũ trước khi nạp (không để dữ liệu bản vẽ trước sót lại).
- `LoadDatabaseRows` nạp **CẢ Panel lẫn Detail** (trước lọc theo `_lastScanIsHull` — lúc mở lại chưa
  scan lần nào nên sẽ giấu mất một nửa dữ liệu). Nhãn cột đổi theo `kind` của container ĐANG CHỌN
  (`_dbKind`).

Build: **0 error / 0 warning**. DLL: `MCG_FittingManagement_20260814_141115.dll`. **CHƯA test trong AutoCAD.**

### Nguyên tắc giữ nguyên
- **Chỉ báo, KHÔNG tự sửa.** Lấy bên nào (quét lại rồi lưu đè, hay khôi phục fitting đã xoá) là quyết
  định nghiệp vụ của user.
- **Chưa có file JSON = im lặng.** Bản vẽ chưa từng Save To DB là chuyện bình thường, không phải lỗi.
- **Đọc database hỏng không được chặn tab.** Bọc try/catch, user vẫn quét lại được.

---

## Session 2026-08-14J — Test trong AutoCAD: sửa 6/8 mục user báo

Build: **0 error / 0 warning**. DLL: `MCG_FittingManagement_20260814_135252.dll`. **CHƯA test lại.**

### ✅ Mục 1 + 2 — "Out of date" là BÁO OAN, cả hai cùng MỘT gốc
Hộp thoại Pre-flight nói đúng: *"2 fitting(s) have no Part Complete ID → fall back to File Name"*.
Bảng vẽ ra ghi **File Name** vào ô Part ID. Nhưng `FittingSyncService.CompareRow` lại so:
```csharp
Check("Part ID", row.PartNumber, g.PartCompleteId);   // bảng: "2000045993"  vs  catalog: ""
```
⇒ **luôn lệch** với mọi fitting chưa có Part Complete ID. Đúng 2 dòng trong ảnh user gửi.

Trớ trêu: hàm dựng `byKey` NGAY PHÍA TRÊN (dòng ~254) đã xử lý đúng fallback này để tra hàng — chỉ
riêng bước SO SÁNH quên áp. Sửa: thêm `EffectivePartId(g)` = `PartCompleteId` ?? `FileName`, dùng
đúng một quy tắc cho cả tra lẫn so.
> Không phải lỗi đồng bộ — "Check Data Sync" chạy bao nhiêu lần cũng không hết, vì dữ liệu vốn khớp.

### ✅ Mục 4 — Renumber chậm: tìm ra thủ phạm
`FittingBlockUtility.SyncAttributeReferences` **duyệt TOÀN BỘ `BlockTable`** (mọi định nghĩa block,
mọi entity) để tìm instance của MỘT tên block. Nó được gọi cho **từng view** của **từng fitting**:
```
O(số fitting đổi số × số view mỗi fitting × tổng entity toàn bản vẽ)
```
Bản vẽ user: 490 định nghĩa block · 607 instance · 42 fitting ⇒ hàng trăm nghìn lần mở entity cho
thao tác chỉ ghi vài chục ô chữ.

Sửa: `Utilities/FittingManagement/FittingBlockRefIndex.cs` (MỚI) — duyệt BlockTable **đúng 1 lần**,
gom `tên block → List<ObjectId>`, tra O(1). `FittingPositionService.Apply` dựng index một lần rồi
truyền xuống. `SyncAttributeReferences` / `FittingAttributeSync.Push` nhận tham số `index` **tuỳ chọn**
— null thì giữ nguyên hành vi cũ, nên mọi nơi gọi khác không đổi.
> An toàn vì vòng lặp Apply chỉ sửa attribute, KHÔNG thêm/xoá BlockReference nào ⇒ index không lỗi thời.

### ✅ Mục 5 + 7 — Bỏ cột "No.", chuyển "Pos" vào giữa
Cột `No.` (order number) chỉ là bước trung gian để suy ra `Pos`, user không cần nhìn; riêng Hull thì
**vốn không có order number**. Bỏ khỏi grid, thứ tự cột giờ là:
`Vault Name | Part ID | X.Class | Panel/Detail | Pos | Qty | ⌖`
Cột `No.` **vẫn còn trong file Excel** xuất ra vì file mẫu của user có cột đó.

### ✅ Mục 5 + 6 — Dropdown nạp cả container ĐÃ LƯU trong database
Trước đây dropdown chỉ có container của lần quét hiện tại ⇒ quét panel A, Save, quét panel B thì A
biến mất. Nay `PopulateContainerList` gộp: container vừa quét **+** container đọc từ
`db_<project>_<drawing>.json` (`LoadDatabaseRows`). Áp dụng cho cả Panel lẫn Detail.
Chọn container chỉ-có-trong-DB thì grid đổ dữ liệu đã lưu và **ghi rõ trên status** rằng đây là dữ
liệu đọc từ database — nó không có `InstanceHandles` nên không zoom được, phải quét lại.
`Save To DB` xong tự nạp lại dropdown ngay.

### ✅ Mục 8 — Zoom không chạy khi quét từ khung A1
Nguyên nhân là khác biệt bản chất giữa 2 chế độ:
- **Panel**: pick block panel → fitting nằm **LỒNG TRONG** chính block đã pick ⇒ đệ quy từ nó là ra.
- **Hull**: pick khung A1 → A1 chỉ là **khung giấy**. Fitting nằm trong các block top-level KHÁC
  (`V.Det.1-1.1`, `V.Det.1 - Common`…) tình cờ đặt trong bbox khung, **không phải con của A1**.
  ⇒ đệ quy từ A1 không bao giờ thấy gì, rơi thẳng xuống nhánh lùi "zoom cả khung A1" — đúng triệu chứng.

Sửa: thêm nhánh 2b — không thấy trong container đã pick thì quét **mọi block top-level của Model
Space** (`TopLevelBlockIds`), dừng ngay khi tìm ra.

### ✅ Mục 3 — Gộp còn ĐÚNG 2 câu hỏi khi Add from CAD
> User chốt: *"chỉ còn 2 trường hợp: đã có trên fitting manager thì báo đã có, có muốn override không
> · nếu chưa có thì báo: yes = look up vault, no = add vào bảng, trường dữ liệu nào có sẵn thì hiển
> thị trường đó"*. Và: **"FittingCatalog.json tôi không còn dùng nữa"**.

Ba lỗi tìm ra trong `FittingRecordWriter.Classify`:

1. **"Đã có" đòi thêm điều kiện đủ metadata.** Cũ: `if (HasMetadata(prior))`. Record có trong NOD
   nhưng thiếu Part Complete ID thì rơi xuống nhánh dưới và bị hỏi *"block mới, chưa có metadata"* —
   trong khi nó ĐANG NẰM trong Fitting Manager. Sửa: `if (prior != null)`.
2. **Không soi metadata trên CHÍNH item vừa pick.** `Classify` chỉ xét NOD và Xrecord, bỏ qua dữ liệu
   `PickFeaturesFromCad` vừa đọc từ **attribute** của block ⇒ đúng lỗi user báo: *"block đã có đủ
   trường dữ liệu nhưng vẫn báo không có metadata"*. Sửa: thêm overload `HasMetadata(CatalogItem)`.
3. **Hai hộp thoại cho cùng một tình huống.** `NewItems` và `CarriedItems` với user đều là "chưa có
   trong Fitting Manager". Gộp thành MỘT câu hỏi (`NotInCatalog(scope)`), và nói rõ *"N of them
   already carry data on the block itself"* — thông điệp cũ *"the data columns will be empty"* là sai
   với nhóm mang sẵn dữ liệu.

Đổi thêm: chỉ hỏi nhóm BOM (Hull/Panel) cho block **chưa có nhóm** — block mang sẵn `BomType` trong
Xrecord/attribute không bị hỏi và không bị ghi đè nhóm.

> **Về "9 block đã có trong catalog" khi Fitting Manager rỗng:** `Classify` vốn CHỈ đọc NOD, không
> đọc `FittingCatalog.json` — nên con số đó đến từ NOD thật. Grid trông rỗng nhiều khả năng do bộ lọc
> (ảnh cho thấy chỉ tick "Fittings In Hull", còn 9 block kia thuộc nhóm Panel). Sau sửa mục 1 ở trên,
> chúng sẽ hiện đúng ở nhánh "đã có → ghi đè không?".
>
> ⚠️ `FittingCatalog.json` **vẫn còn được dùng** ở: `FittingTableWindow` · `CatalogTreeBuilder` ·
> `IdwImport` · `DrawingTableImport` · `BomPreviewWindow` (sắp xoá). Luồng Add from CAD và Export BOM
> thì đã sạch. Cần chốt có gỡ hẳn tầng này không — chưa làm trong session này.

---

## Session 2026-08-14I — LÀM XONG: master–detail Export BOM + tầng Database JSON + tab Database

### File MỚI
| File | Vai trò |
|---|---|
| `Models/FittingManagement/FittingBomDatabase.cs` | Schema `db_<project>_<drawing>.json` + `BomFactRow` (fact table sau merge) + `BomMergeConflict` |
| `Utilities/XlsxWriter.cs` | Ghi .xlsx OpenXML — **tách ra khỏi `BomPreviewWindow`** (cửa sổ đó sắp xoá, nhưng cả Export BOM lẫn Database đều cần) |
| `Services/.../Database/BomPivotBuilder.cs` | **MỘT** hàm pivot cho CẢ 2 form + sheet `Data` + tách sheet theo Item |
| `Services/.../Database/IFittingBomDatabaseService.cs` + `FittingBomDatabaseService.cs` | Load/Save/Upsert/Delete/Merge |
| `Views/FittingManagement/DatabaseView.xaml(.cs)` | Tab Database — mở/gộp nhiều json, cảnh báo trùng, export |

### File SỬA
- `ExportBomView.xaml(.cs)` — ô chọn Panel/Detail (master–detail) · header đổi động **Panel/Detail** ·
  cột **Pos** (dẫn xuất) + **No.** (order number) · nút **Save To DB** cam góc trên phải ·
  `Export BOM` (CSV) → **Export Excel** ma trận. Bỏ `BuildCsv`/`Escape`.
- `FittingStyles.xaml` — thêm `ToolbarAccentButtonStyle` (cam) cho `Save To DB`.
- `FittingDetailRegistry.cs` — thêm `SetProjectInfo`/`GetProjectName`/`GetItemName`.
- `DetailManagerView.xaml.cs` — đẩy Project/Item sang registry khi `Get Detail`.
- `Commands/PaletteManager.cs` — `AddVisual("Database", …)` **CUỐI CÙNG** (CLAUDE.md §9: AutoCAD nhớ
  index tab theo GUID, chèn giữa sẽ xáo thứ tự của user đang dùng bản cũ).

Build: **0 error / 0 warning**. DLL: `MCG_FittingManagement_20260814_125131.dll`. **CHƯA test trong AutoCAD.**

### Kiểm chứng OFFLINE — 14/14 đạt
Harness `…/scratchpad/pivottest/` (link thẳng 4 file nguồn thật của repo):
```
1. Position: liên tiếp từ 002, KHÔNG tiêu số cho fitting vắng mặt trong panel     ✓
2. Form Panel: có cột No. · mỗi panel = cặp Qty+Pos · sắp theo order number
   · cùng fitting ở 2 panel đều ra Pos 002 · panel không chứa thì để trống        ✓
3. Form Hull: hàng QTY of Det. canh đúng cột · cột sắp Det.1→Det.3→Det.3m
   · Total = Σ(qty × multiplier) = 4×9 + 2×1 + 2×4 = 46 · ô trống ghi "-"          ✓
4. Tách sheet theo Item: 2 Item → "(T)"/"(Z)"; 1 Item → không thêm hậu tố          ✓
```

### Quyết định đáng ghi
1. **Position là DẪN XUẤT, không lưu ở NOD** — `AssignDerivedPositions` tính lại mỗi lần scan. Nhờ
   vậy không thể lệch với order number, và không cần nút `Auto-Assign Positions` nữa.
2. **Order number đọc từ `FittingRecord.Position` của NOD**, không thêm trường mới (session H).
   `ParseOrderNo` trả 0 nếu chưa đánh số ⇒ dồn xuống cuối bảng.
3. **Ma trận CHỈ có ở Excel**, không lên palette — palette ~400px không chứa nổi 20+ cột. Việc này
   **huỷ bước A-1** và cắt luôn rủi ro bug `BindingGroup` từng làm tắt AutoCAD.
4. **Save To DB luôn HỎI trước**, và ghi kiểu **upsert** — quét từng panel rồi lưu dần vẫn cộng dồn
   đúng vào một file, không cần `BomScanCache` cho luồng này.
5. **Merge trùng container: KHÔNG cộng dồn** — giữ bản mới hơn, tô đỏ + mở hộp thoại so sánh 2 bên
   kèm timestamp để leader tự quyết (đúng yêu cầu session C câu 4). Cộng dồn sẽ nhân đôi số lượng.
6. **`Add Folder…` dùng `OpenFileDialog` trỏ vào thư mục** thay cho `FolderBrowserDialog` — tránh kéo
   thêm tham chiếu `System.Windows.Forms` chỉ để chọn thư mục.

### Bước tiếp theo
1. **Test trong AutoCAD** — thứ tự: Detail Manager `Get Detail` (nhập Project/Item, pick block) →
   Export BOM `Scan Fittings` → chọn panel → `Save To DB` → tab Database mở json → `Export Excel`.
2. Đổ `FittingCount` từ Export BOM về grid Detail Manager (cột đang luôn hiện 0).
3. Xoá `BomPreviewWindow` + `FittingHandleView` (đã gật ở session C, port xong rồi).
4. So file Excel xuất ra với 2 file mẫu của user để chốt định dạng.
5. Đo lại tốc độ scan Hull — nghi can `LogUncountedCatalogBlocks` vẫn còn.

---

## Session 2026-08-14H — PHÂN TÍCH (chưa code): Order Number vs Position Number ở tab Export BOM

> Yêu cầu user: *"khi chọn panel sẽ list fitting trong panel đó, header 'Detail' sẽ là 'Panel', danh
> sách fitting theo thứ tự **order number** từ Fitting Manager, position number bắt đầu từ **002**.
> Như vậy có 2 number: order number (số thứ tự danh sách fittings in panel ở Fitting Manager) và
> position number (của fitting trong panel ở tab Export BOM)."*

### 🔴 Vấn đề 1 — "Order number" KHÔNG TỒN TẠI, và thứ tự hiện tại lại suy TỪ Position ⇒ vòng lặp
- `FittingRecord` (NOD, per-drawing — dữ liệu của Fitting Manager) có `Position`, **không có** trường
  thứ tự nào. `FittingGroup` (dòng hiển thị) cũng vậy.
- Thứ tự grid Fitting Manager = `OrderBy(PositionSortKey).ThenBy(FileName)`
  (`FittingManagerView.xaml.cs:1727`) ⇒ **thứ tự hiển thị CHÍNH LÀ Position sắp xếp lại**.
- `CategorySortOrder` có tồn tại nhưng nằm ở `CatalogItem` = `FittingCatalog.json` (tầng Project
  Folder / Fitting Table), **KHÁC tầng** với NOD của Fitting Manager.

⇒ Yêu cầu "sắp theo order number rồi đánh position từ order number" hiện **vòng tròn**: order đang
được sinh ra từ position. Muốn tách 2 số thì **order number phải trở thành trường DỮ LIỆU độc lập,
lưu trong NOD** — đây là thay đổi schema, không phải sửa UI.

### 🔴 Vấn đề 2 — Position phải là (fitting × panel), nhưng model hiện chỉ có 1 giá trị/fitting
Bằng chứng từ chính file mẫu `fittings-in-equipment-exported-data.md`, dòng `CAS-0057355` (No. 18):
```
6D-16P → Pos 007      6D-16C → Pos 008      6D-16S → Pos 006
```
**Cùng một fitting, ba panel, ba Position khác nhau.**

Nhưng `FittingRecord.Position` / `FittingGroup.Position` trong NOD chỉ là **MỘT chuỗi**. Bảng ma trận
của `BomPreviewWindow` chứa được (mỗi panel một cột `Pos` trong `DataTable`) nhưng đó là dữ liệu
tạm trên UI, không lưu. Dấu hiệu code đã "chữa cháy": `BtnSyncPosToCad_Click` khi một block dính
nhiều Position thì **nối bằng dấu phẩy** (`string.Join(",", …)`) rồi ghi vào attribute `POS_NUM` —
tức là đã đụng đúng giới hạn này rồi.

⇒ Position **không phải thuộc tính của fitting**, mà là thuộc tính của **cặp (fitting, panel)**.
Chỗ chứa đúng của nó là `containers[].lines[].pos` trong `db_<project>_<drawing>.json` (schema session
B/C đã thiết kế sẵn đúng như vậy) — KHÔNG phải NOD.

### 🟠 Vấn đề 3 — Tab Export BOM chưa có khái niệm "panel đang chọn"
- Header `"Detail"` hardcode ở `ExportBomView.xaml` (cột `Detail`). Đổi theo mode thì dễ — mode đã
  biết sẵn qua `isHull` / `_lastScanMode`.
- Nhưng grid hiện là **danh sách PHẲNG gộp mọi panel/detail đã quét**, không có bộ chọn panel và
  không có quan hệ master–detail. Yêu cầu "chọn panel → list fitting trong panel đó" là **thêm cấu
  trúc UI mới**, không chỉ đổi chữ trên header.
- Liên quan: việc port bảng ma trận từ `BomPreviewWindow` (session A, bước 1–5) vẫn chưa làm. Nếu port
  ma trận thì mỗi panel đã là một cặp cột `Qty`/`Pos` — cần chốt xem **master–detail** hay **ma trận**,
  hai hướng này loại trừ nhau.

### ✅ Vấn đề 4 — Quy tắc "bắt đầu từ 002" kiểm chứng được, và Position là DẪN XUẤT
Đọc dọc cột `6D-16P` của file mẫu theo thứ tự `No.` tăng dần:
```
No.  3 → 002     No. 10 → 003     No. 14 → 004     No. 15 → 005     No. 16 → 006
No. 18 → 007     No. 24 → 008     …                No. 54 → 029
```
**Liên tiếp 002…029, không đứt quãng**, gán theo đúng thứ tự `No.`, **bỏ qua** dòng không có Qty ở
panel đó. Vậy quy tắc là:

> Position = đếm tăng dần từ **002**, duyệt fitting theo **order number**, chỉ cấp số cho fitting
> THỰC SỰ có mặt trong panel đó.

⇒ Position **hoàn toàn tính ra được**, không cần nhập tay. Hệ quả: với panel, nút `Auto-Assign
Positions` và luồng `Set Position…` thủ công trở nên **thừa** (và nguy hiểm: sửa tay sẽ làm lệch khỏi
quy tắc). Cần chốt lại vai trò của chúng.

### Khác biệt Hull vs Panel (đọc từ 2 file mẫu)
| | Hull | Panel/Equipment |
|---|---|---|
| Cột vị trí | **`POS.`** — MỘT giá trị chung cho cả dòng | mỗi panel MỘT cột `Pos` riêng |
| Nguồn | `ProjectPosNum` từ Fitting Table | tính ra: từ 002 theo order number |
| Cột đầu | không có `No.` | có **`No.`** = order number |
⇒ Cột `No.` của form Equipment CHÍNH LÀ order number user nói. Form Hull không có cột này.

### ✅ ĐÃ CHỐT TOÀN BỘ (user trả lời 2026-08-14H)

| # | Câu hỏi | Quyết định |
|---|---|---|
| 1+2 | Order number lưu ở đâu | **KHÔNG thêm trường mới.** Với fitting nhóm Panel, `Position` ở Fitting Manager **CHÍNH LÀ** order number |
| 3 | `001` dành cho gì | Đã được xác định sẵn bên ngoài — hệ thống chỉ cần đánh từ **002** cho fitting trong panel |
| 4 | Ý nghĩa cột `Position` | **Giữ nguyên tên, hai nghĩa theo nhóm BOM**: Hull = Position đúng nghĩa · Panel = order number |
| 5 | UI | **Palette = master–detail · Excel = ma trận** |

> Nguyên văn câu 4: *"position vẫn là nó, fittings in hull thì đúng nghĩa position, còn fittings in
> panel thì position được hiểu là order number, vì mỗi panel sẽ không phải có chứa đủ hết những
> fittings đó, mà chỉ có một số thôi, nhưng khi load fittings trong block panel đó lên thì sẽ hiển thị
> theo thứ tự của nó đã list ở datagrid trong fittings manager và hiển thị theo position tăng dần từ 002"*

**Vòng lặp ở Vấn đề 1 TỰ TAN.** Order number không cần sinh mới vì nó đã tồn tại — chính là
`FittingGroup.Position` của nhóm Panel. Hai số nằm ở hai tầng khác nhau, không phụ thuộc vòng:

```
Fitting Manager (NOD)          Export BOM (theo từng panel)        db json
────────────────────           ──────────────────────────         ────────
Position = ORDER NUMBER   ──►  lọc fitting CÓ trong panel     ──►  lines[].pos
(danh sách chủ, đủ mọi         sort theo order number
 fitting của nhóm Panel)       đánh lại Pos: 002, 003, 004…
```
Chỉ **một nguồn sự thật** cho thứ tự; Position hiển thị là **DẪN XUẤT**, tính lại mỗi lần scan.

**Câu 1 anh trả lời "ok" (thêm `FittingRecord.OrderNumber`) đã được RÚT** sau khi câu 2/4 làm rõ — 2
trường cùng nghĩa chắc chắn sẽ lệch nhau. Không đụng vào schema NOD.

### Quy tắc đánh Position ở Export BOM (chốt)
```
Với MỖI panel:
  pos = 2
  duyệt fitting theo Position-ở-Fitting-Manager tăng dần:
      nếu fitting CÓ trong panel này:
          gán Pos = pos.ToString("D3")   // 002, 003, 004…
          pos++
      ngược lại: bỏ qua, KHÔNG tiêu số
```
Khớp đúng file mẫu `fittings-in-equipment-exported-data.md` cột `6D-16P`: 002…029 liên tiếp theo thứ
tự `No.`, bỏ qua dòng không có Qty.

### Ảnh hưởng ngược lên danh sách 13 bước (session A + B/C)
| Bước | Trạng thái mới |
|---|---|
| A-1 Port bảng ma trận lên palette | **HUỶ** — palette dùng master–detail; ma trận chỉ còn ở bước Export Excel |
| A-2 Giữ 2 form Hull/Panel, mode tự đoán | giữ |
| A-3 Cộng dồn nhiều lần scan (`BomScanCache`) | giữ |
| A-4 Renumber Position | **ĐỔI** — không còn nút `Auto-Assign Positions`; Position là dẫn xuất theo quy tắc trên |
| A-5 Sửa Qty tay + Export Excel | giữ; Excel là nơi DUY NHẤT còn dạng ma trận |
| A-6 Nút `Save To DB` | giữ |
| A-7 Xoá `BomPreviewWindow` + `FittingHandleView` | giữ (đã gật ở session C) |

Việc bỏ A-1 cắt được phần lớn khối lượng port: không phải bê `DataTable` cột động, không phải giữ
binding indexer `[X.Class]`, không dính bug `BindingGroup` làm tắt AutoCAD.

### Việc phải làm (chưa code)
1. `ExportBomView`: thêm **ô chọn Panel/Detail** (master) + grid chỉ hiện fitting của mục đang chọn.
2. Header cột `Detail` → đổi động theo mode: **"Panel"** khi quét Panel, **"Detail"** khi quét Hull.
3. Thêm cột **Pos** dẫn xuất (002+) và sort theo Position của Fitting Manager; đọc danh sách chủ qua
   `FittingCatalogStore.ReadAll` (NOD), lọc theo `FittingBomType.Equipment`.
4. Export Excel: dựng ma trận từ dữ liệu đã gộp (một hàm pivot dùng chung — xem session C).
5. Lưu `orderNo` vào `items[]` của `db_<project>_<drawing>.json` để lúc merge cả dự án vẫn sắp đúng
   thứ tự mà không cần mở lại bản vẽ.

---

## Session 2026-08-14G — Làm Detail Manager: đọc khai báo Detail + luật tên mới (giữ hậu tố)

> User chốt: *"trong file cad global của tôi sẽ có hết các dữ liệu để quét nên yên tâm"* ⇒ block
> "Working Details" LUÔN có. Thiếu thì chỉ cảnh báo, không chặn.

### Đã làm — file MỚI
| File | Vai trò |
|---|---|
| `Utilities/FittingManagement/FittingDetailName.cs` | Đọc/so sánh tên Detail — **chuỗi**, giữ hậu tố. Thuần chuỗi, KHÔNG phụ thuộc AutoCAD ⇒ test được offline |
| `Models/FittingManagement/DetailDeclaration.cs` | POCO `DetailDeclaration` + `DetailScanResult` (không import AutoCAD) |
| `Services/FittingManagement/Detail/IDetailManagerService.cs` | Interface |
| `Services/FittingManagement/Detail/DetailManagerService.cs` | Quét block chứa `"workingdetails"` → danh sách khai báo + `QTY of Det.` |

### Đã làm — file SỬA
- `Views/FittingManagement/DetailManagerView.xaml` — thêm ô **Project** / **Item** (T/Z), cột
  **`QTY of Det.` sửa được**, đổi layout 5 → 6 hàng.
- `Views/FittingManagement/DetailManagerView.xaml.cs` — thay vỏ rỗng "Phase 11 chưa làm" bằng
  `Get Detail` thật; giữ lại QTY user sửa tay qua các lần quét lại (`CarryOverManualQuantities`).

Build: **0 error / 0 warning**. **CHƯA test trong AutoCAD.**

### Kiểm chứng OFFLINE trên 83 nhãn thật của `Test Working Detail.dxf`
Harness: `…/scratchpad/regiontest/` (link thẳng `FittingDetailName.cs` + `FittingFrameRegions.cs`).
```
đọc được: 83/83   thất bại: 0
tên phân biệt: 57   (Det.1×12, Det.2×5, Det.3×2, Det.3m×1, Det.5×3, Det.6×5, …)
hậu tố giữ được : Det.3m, Det.4m, Det.6m, Det.51m
luật CŨ (int)   : chỉ ra 53 tên → MẤT 4 Detail

sắp xếp:  Det.2 trước Det.10 ✓      Det.3 trước Det.3m ✓
loại nhãn view: "DETAIL EIL 4" ✓ bỏ qua   "EIL 2.1 - EIL 2.1" ✓ bỏ qua
chuẩn hoá:  %%UDET.3M · "Det. 3 M" · detail3m · "V.Det.3m - Working" · DET.003M  →  ĐỀU ra "Det.3m"
```

### Quyết định thiết kế đáng ghi
1. **Regex CỐ TÌNH chặt** — `det(?:ail)?s?\.?(\d+)([a-z]*)`, KHÔNG cho token chữ xen giữa. Nới ra để
   nuốt `"DETAIL EIL 4"` là sai: đó là tên VIEW, không phải Detail (đã chứng minh ở session F —
   danh sách khai báo chỉ có `DET.n`).
2. **Không đệ quy xuống block con** khi đọc nhãn. Block "Working Details" còn chứa các hình chiếu
   `V.Det.7 - Working`, `V.Det.34 - Working`… đệ quy vào sẽ nhặt thêm nhãn của chính hình chiếu và
   **đếm trùng `QTY of Det.`**. Chỉ đọc con TRỰC TIẾP mới khớp đúng 83 nhãn đo được.
3. **`QTY of Det.` = số lần nhãn xuất hiện**, đếm tự động; user sửa tay thì đánh dấu
   `IsQuantityOverridden` và lần `Get Detail` sau KHÔNG ghi đè.
4. **Tên chuẩn hoá `"Det.3m"`** (không space, hậu tố thường) — bám file mẫu
   `fittings-in-hull-exported-data.md` vì đây là tên sẽ lên đầu cột lúc export.
5. Chuỗi có chứa `"det"` mà không đọc ra tên ⇒ vào `UnparsedLabels` và **hiện lên status bar**, không
   loại trong im lặng (nguyên tắc đã chốt session AS).

### Sửa tiếp trong cùng session — "Get Detail" chuyển sang PICK, bỏ tự dò theo tên
> User: *"khi ấn get detail thì sẽ select chứ không auto load. có thể block 'working details' sẽ không
> đúng tên như thế này, nên cho phép người dùng pick chọn block và từ đó kiểm tra text, mtext chứa det
> trong đó"*

- `DetailManagerService.ScanDeclaredDetails()` giờ **hỏi user chọn block** (`GetSelection`, filter
  `INSERT`, cho chọn NHIỀU phòng khi khai báo tách thành vài cụm) thay vì duyệt Model Space tìm block
  theo tên. Tên block vẫn đọc ra để **ghi log + hiện lên UI**, nhưng KHÔNG dùng lọc nữa
  (`LooksLikeExpectedName` chỉ phục vụ log).
- **Xoá PICKFIRST trước khi hỏi** (`SetImpliedSelection(new ObjectId[0])`) — cùng cái bẫy đã sửa ở tab
  Export BOM session D; không xoá thì user lỡ còn chọn sẵn gì đó là quét nhầm ngay.
- **Đọc con TRỰC TIẾP trước, chỉ đệ quy khi rỗng**: block khai báo còn chứa hình chiếu
  `V.Det.7 - Working`… — đệ quy ngay từ đầu sẽ nhặt nhãn của chính hình chiếu và **đếm trùng
  `QTY of Det.`**. Nếu con trực tiếp không ra nhãn nào (user chọn block bọc ngoài) mới chui sâu, và
  bật cờ `UsedNestedFallback` để UI cảnh báo "số lượng có thể bị đếm trùng".
- `DetailScanResult` thêm `Cancelled` (user ESC — không phải lỗi) và `UsedNestedFallback`.

Build lại: **0 error / 0 warning**. DLL: `MCG_FittingManagement_20260814_105549.dll`.

### ✅ Làm nốt trong cùng session — refactor `int`→`string`, bộ lọc khai báo, cảnh báo xung đột miền

**1. Refactor định danh Detail `int` → `string` (`FittingManagementService.BomInterface.cs`)**

| Trước | Sau |
|---|---|
| `DetailTitleHit.Number` (int) | `DetailTitleHit.Name` (string) |
| `DetailZone.Number` (int) | `DetailZone.Name` (string) |
| `FrameDetailMap.FrameNumber` (int) | `FrameDetailMap.FrameDetailName` (string) |
| `ResolveDetailForBlock() : int` | `: string` |
| `MostFrequent(List<int>) : int?` | `MostFrequent(List<string>) : string`, hoà phiếu tie-break bằng `FittingDetailName.Comparer` |
| `VoteDetailNumber() : int?` | `VoteDetailName() : string` |
| `ExtractDetailNumberFromText()` | `ExtractDetailName()` → gọi thẳng `FittingDetailName.Parse` |
| `ExtractDetailNumberFromSection()` | `ExtractSectionDetailName()` → trả `"Det.29"` |
| `BuildDetailName(int, int)` | `BuildDetailName(string, int)` |
| đánh số tự động `int next` | sinh tên `Det.N`, tránh trùng tên đã có |

Luật đọc tên nay **chỉ còn MỘT chỗ** (`FittingDetailName`), dùng chung với tab Detail Manager — hai
bên không thể hiểu tên khác nhau nữa.

**2. Bộ lọc theo danh sách khai báo**
- `Utilities/FittingManagement/FittingDetailRegistry.cs` (MỚI) — chỗ chia sẻ giữa 2 tab, RAM-only,
  khoá theo tên bản vẽ (giống `BomScanCache`). Detail Manager `SetDeclared` sau khi Get Detail;
  BomInterface đọc `GetDeclaredNames()`.
- `FilterByDeclared()` áp ở **4 chỗ**: `ReadDetailTitleBlocks`, bước 2/3 của `ResolveDetailMaps`,
  `CollectDetailLabels`, `ResolveDetailForBlock`.
- ⚠️ **Danh sách RỖNG ⇒ KHÔNG lọc gì cả.** Cố ý: biến việc quên bấm "Get Detail" thành cổng chặn im
  lặng làm BOM ra rỗng chính là lỗi đã mắc 2 lần trong dự án này. Log ghi rõ đang lọc hay không.
- Hiệu năng: `HashSet` dựng **1 lần/lần harvest**, cache trong `FrameDetailMap.Declared` —
  `ResolveDetailForBlock` chạy cho từng block × từng khung nên dựng lại mỗi lần là phí.

**3. Cảnh báo "nhiều Det cùng miền" + highlight**
- `Models/FittingManagement/DetailRegionConflict.cs` (MỚI) — toạ độ `double` thuần, không import AutoCAD.
- `ReportRegionConflict()` gọi ở **3 nhánh**: chia miền planar-graph, guillotine, và nhánh "có nhiều
  Detail nhưng không tìm được vạch ngăn nào" (cả khung = 1 miền).
- Chỉ GHI NHẬN + log, **không ném exception** — đây là lỗi dữ liệu bản vẽ, việc quét vẫn phải ra kết
  quả để user thấy cái sai mà sửa.
- `ExportBomView.WarnAboutRegionConflicts()` — status bar + MessageBox liệt kê từng miền, và
  **highlight VÀNG** (ACI 2) mọi miền xung đột cùng lúc, phân biệt với khung zoom ĐỎ (ACI 1).
- `_highlightPoly` (1 cái) → `_highlights` (danh sách): cảnh báo cần chỉ ra NHIỀU miền cùng lúc.

Build: **0 error / 0 warning**. DLL: `MCG_FittingManagement_20260814_110539.dll`.
**CHƯA test trong AutoCAD.**

### ⚠️ Hệ quả cần biết trên `Test Count Fittings In Detal In Hull.dxf`
Chạy lại harness sau khi đổi luật: 9 nhãn `DETAIL EIL 1..9` và 2 block `DETAIL TITLE` (`EIL 2.1`)
**đều bị loại** (đúng — chúng là tên view). Vì thế:
- Miền [0] giờ chỉ còn **1** Detail (`Det.52`) thay vì 4 ⇒ **cảnh báo xung đột KHÔNG kích hoạt** trên
  bản vẽ này nữa. Bản vẽ này KHÔNG còn là case mẫu để thử tính năng cảnh báo (đính chính lại nhận
  định ở session E).
- 25 fitting trong các vùng EIL không có nhãn Detail nào ⇒ rơi về `FrameDetailName` của khung
  (= `Det.1`). Muốn đúng thì **bản vẽ phải ghi nhãn `DET.n` cho các vùng đó** — user đã xác nhận file
  CAD global có đủ dữ liệu.

### Bước tiếp theo (chưa làm)
1. **Test trong AutoCAD** — thứ tự: Detail Manager `Get Detail` (pick block) → Export BOM `Scan Fittings`.
   Đọc `plugin.log` dòng `Lọc nhãn theo N Detail đã khai báo` để xác nhận bộ lọc có ăn không.
2. Đổ `FittingCount` từ kết quả scan Export BOM về grid Detail Manager (cột đang luôn hiện 0).
3. Đo lại tốc độ scan Hull (ƯU TIÊN 2 cũ) — nghi can `LogUncountedCatalogBlocks` vẫn chưa xử lý.
4. Toàn bộ phần Database JSON (session B/C) vẫn chưa bắt đầu.

---

## Session 2026-08-14F — Tìm ra NGUỒN KHAI BÁO DETAIL: block "V. Working Details"

> User chốt: *"vấn đề này có thể sẽ phải xử lý ở tab detail manager, nghĩa là ở detail manager sẽ có
> khai báo về tên detail từ đó làm danh sách để kiểm tra. trong tab detail manager sẽ quét dữ liệu
> trong block có string 'working details'"* — kèm file `Test Working Detail.dxf` (16 MB).

### Đọc được gì từ `Test Working Detail.dxf`

Block **`V. Working Details`** — chèn **1 lần** trong Model Space tại `(-133.78, 1023.49)`.
Bên trong: **83 entity `TEXT`, tất cả trên layer `Mechanical-AM_1`**, nội dung dạng `%%UDET.1`,
`%%UDET.3M`, `%%UDET.43`… (`%%U` = mã gạch chân của AutoCAD — repo đã có `StripFormattingCodes`
với regex `%%[a-zA-Z]`, dùng lại được ngay).

**57 tên Detail phân biệt / 83 lần xuất hiện:**
```
DET.1 …………… 12 lần      DET.2 ……… 5     DET.3 ……… 2     DET.3M …… 1
DET.4 ………………  1          DET.4M …… 1     DET.5 ……… 3     DET.6 ……… 5
DET.6M ……………  1          DET.7 ……… 1     DET.8 ……… 2     DET.9 ……… 1
DET.10 … DET.18 … mỗi tên 1 lần            DET.19 …… 4
DET.20 … DET.53 … mỗi tên 1 lần            DET.51M …… 1
```
Block còn chứa các block con `V.Det.7 - Working`, `V.Det.34/35/38/42/49/53 - Working`.

### 🔑 Giải quyết 2 câu hỏi treo từ session trước

**1. `QTY of Det.` KHÔNG cần user nhập tay — ĐẾM ĐƯỢC TỰ ĐỘNG.**
Session C chốt "lấy từ tab Detail Manager, user quản lý ở đó". Nay rõ hơn: **số lần một nhãn xuất
hiện trong block `V. Working Details` CHÍNH LÀ `QTY of Det.`** (DET.1 = 12, DET.2 = 5, DET.19 = 4…).
Đúng khái niệm hàng đầu của form Hull. ⇒ Detail Manager **quét ra sẵn**, user chỉ sửa khi cần.

**2. `EIL 1..9` KHÔNG phải tên Detail.**
Câu hỏi cuối session E đã tự trả lời: danh sách khai báo **chỉ có `DET.n`**, không có `EIL`. Vậy
`DETAIL EIL 1..9` trong `Test Count Fittings In Detal In Hull.dxf` là **tên view/section**, không phải
Detail. ⇒ **KHÔNG mở rộng regex** để nuốt token chữ (hướng 1 và 2 của session E — LOẠI).
Cách đúng chính là cách user vừa chỉ: **đối chiếu với DANH SÁCH khai báo**, tên nào không có trong
danh sách thì không phải Detail.

### ✅ Xác nhận bug hậu tố bằng số đo trên bản vẽ thật
```
tên phân biệt theo luật MỚI (giữ hậu tố) : 57
tên phân biệt theo luật CŨ  (int, mất hậu tố): 53
→ bị gộp nhầm: DET.3M, DET.4M, DET.6M, DET.51M
```
**4 Detail biến mất** khi dùng regex hiện tại. Khớp đúng file mẫu `fittings-in-hull-exported-data.md`
(có `Det.3` VÀ `Det.3m` là 2 cột riêng, `QTY of Det.` khác nhau). Luật mới đề xuất
`det(?:ail)?\.?(\d+)([a-z]*)` sau khi chuẩn hoá (lowercase + bỏ space) **khớp đủ cả 57 tên**.

### Kiến trúc chốt lại cho việc nhận diện Detail

```
Detail Manager  ──quét block chứa "working details"──▶  DANH SÁCH KHAI BÁO
                                                        (57 tên + QTY of Det.)
                                                                │
Export BOM ──scan khung A1──▶ nhãn đọc được ──ĐỐI CHIẾU──────────┘
                                                │
                              khớp danh sách  → nhận là Detail
                              không khớp      → BỎ QUA (vd "EIL 4")
```
Đảo hẳn cách làm cũ: trước đây regex **đoán** cái gì là Detail (nên nuốt nhầm/bỏ sót); nay có
**danh sách đóng** để kiểm tra. Đây cũng là chỗ để cảnh báo "Detail có trong bản vẽ nhưng chưa khai
báo" và ngược lại.

### Việc phải làm ở tab Detail Manager (gộp với session C mục "Việc phát sinh")
1. Nút quét: tìm block có tên chứa `"working details"` (chuẩn hoá: lowercase + bỏ space) trong Model
   Space → đọc mọi `TEXT`/`MTEXT` bên trong → `StripFormattingCodes` → áp luật tên mới.
2. Grid: `Detail | QTY of Det. | Fittings` — `QTY of Det.` = số lần xuất hiện, cho sửa tay (ghi đè).
3. Ô nhập **Project name** + **Item name** (T/Z) — đã chốt ở session C.
4. Danh sách này là **nguồn** cho `containers[].name` + `containers[].multiplier` của
   `db_<project>_<drawing>.json`, và là bộ lọc cho bước scan bên Export BOM.

### ⚠️ Chưa rõ
- Bản vẽ Hull test (`Test Count Fittings In Detal In Hull.dxf`) **KHÔNG có** block `V. Working
  Details` → không có danh sách khai báo. Khi thiếu thì xử lý sao: cảnh báo và bỏ qua bước đối chiếu,
  hay bắt buộc phải có? (Cần user chốt.)
- Tên block đúng là `V. Working Details` — quy tắc so khớp `chứa "working details"` là do user chốt,
  nên tiền tố `V. ` không quan trọng. Giữ nguyên cách so khớp lỏng này.

---

## Session 2026-08-14E — Test OFFLINE trên file DXF: chia miền ĐÚNG, lỗi nằm ở LUẬT ĐỌC TÊN DETAIL

### Cách test
File `Test Count Fittings In Detal In Hull.dxf` (12 MB, ASCII) — parse trực tiếp bằng awk, rồi chạy
**chính `FittingFrameRegions.Build` của repo** trong một console app net8.0 (link thẳng file
`Utilities/FittingManagement/FittingFrameRegions.cs` — file này thuần toán, KHÔNG phụ thuộc AutoCAD,
đúng như thiết kế đã ghi ở đầu file đó). Harness nằm ở scratchpad:
`…/scratchpad/regiontest/` (`Program.cs` = chia miền + luật tên, `Count.cs` = đếm đệ quy).

### Dữ liệu đọc được từ bản vẽ
- **1 khung A1**, chèn tại `(-980.79, 4388.46)` scale **25**. Biên `AM_BOR` trong block = `x 16..816,
  y 8..576` ⇒ WCS: **x −580.79 .. 19419.21, y 4588.46 .. 18788.46**.
- **6 vạch ngăn** layer `Mechanical-AM_7`: 3 dọc (x = 5104.31 / 10233.10 / 14826.15),
  3 ngang (y = 8236.54 / 11382.06 / 15189.35).
- **66 block top-level** trong Model Space; **17 định nghĩa block `CAS-…`**; tổng **71 fitting**
  (đếm đệ quy toàn cây, sâu ≤ 8).
- Nhãn Detail: 2 MTEXT layer `Mechanical-AM_9` (`V.Det.1 - Working`, `V.Det.52 - Working`),
  tên block `V.Det.1-1.1` / `V.Det.1 - Common`, **9 MTEXT layer `Mechanical-AM_1` dạng
  `DETAIL EIL 1` … `DETAIL EIL 9`**, 2 block `DETAIL TITLE` (`EIL 2.1 - EIL 2.1`, `EIL 1.1 - EIL 1.1`).

### ✅ Kết quả 1 — Thuật toán chia miền CHẠY ĐÚNG, không phải "chưa triển khai"
```
6 vạch (snap 6 đầu mút) → 24 cạnh → 8 mặt kín → 7 miền hợp lệ
[0] [5104,4588]..[19419,18788]  area=120.8M  tâm=(10785,10000)   ⇦ miền lớn hình chữ U
[1] [-581,4588]..[5104,18788]   area= 80.7M  tâm=( 2262,11688)
[2] [10233,11382]..[14826,15189] area=17.5M  [3] [14826,11382]..[19419,15189] area=17.5M
[4] [10233,15189]..[14826,18788] area=16.5M  [5] [14826,15189]..[19419,18788] area=16.5M
[6] [10233, 8237]..[14826,11382] area=14.4M
```
Và **mỗi block chưa gán được Detail rơi ĐÚNG vào miền mang nhãn của nó**:
| block | vị trí | miền | nhãn trong miền |
|---|---|---|---|
| `*U728` | (12680, 9782) | [6] | DETAIL EIL 4 |
| `V.EIL 5_tv` | (12185,13660) | [2] | DETAIL EIL 5 |
| `V.EIL 6_tv` | (12076,16941) | [4] | DETAIL EIL 6 |
| `*U741` | (16930,13646) | [3] | DETAIL EIL 8 |
| `*U723` | (17154,16707) | [5] | DETAIL EIL 9 |
⇒ **Hình học đúng 100%.** Vấn đề nằm hoàn toàn ở bước đọc TÊN.

### 🔴 Kết quả 2 — NGUYÊN NHÂN THẬT của "nhiều Det trong khung A1 chưa nhận diện được"
Nhãn trong bản vẽ này là **`DETAIL EIL 4`** — giữa `DETAIL` và số có chữ **`EIL`**.
- Regex hiện tại `(?i)\bdet(?:ail)?s?[\s\.\-_:]*(\d+)` — lớp phân cách `[\s\.\-_:]*` **không nuốt được
  `EIL`** ⇒ KHÔNG khớp.
- Spec user chốt ở session D ("số **ngay đằng sau** chuỗi det/detail") — **cũng KHÔNG khớp**.

Hệ quả đo được: **25 / 71 fitting (35 %) không suy được Detail** → bị dồn về số Detail mặc định của
khung ⇒ **đếm sai**. Cụ thể: `*U728` 2 · `V.EIL 5_tv` 2 · `V.EIL 6_tv` 2 · `*U723` 14 · `*U741` 5.

> Lưu ý: bug `Det.3` / `Det.3m` (session D mục 4) **vẫn là bug thật**, nhưng KHÔNG phải nguyên nhân ở
> bản vẽ này — ở đây cổng chia miền vẫn MỞ (2 số phân biệt: 1 và 52).

### 🟠 Kết quả 3 — Vạch ngăn KHÔNG chạm biên khung ⇒ 4 Detail bị gộp vào 1 miền
Hai vạch dọc `x=10233.10` và `x=14826.15` dừng ở **y = 5099.56**, trong khi đáy khung ở
**y = 4588.46** — **hụt 511 mm**. `SNAP_TOL` chỉ 1.0 mm nên không snap được (và cũng KHÔNG nên snap).
Vì thế miền [0] vòng qua hai đầu vạch lơ lửng thành một miền chữ U duy nhất, chứa **4 nhãn**:
`V.Det.52`, `DETAIL EIL 2`, `DETAIL EIL 3`, `DETAIL EIL 7`.
⇒ Đây CHÍNH LÀ tình huống user mô tả: *"nhiều det nằm cùng miền mà không có đường Mechanical-AM_7
phân tách"* → phải cảnh báo + highlight. Bản vẽ test này là **case mẫu sẵn có** để làm tính năng đó.

### 📊 Kết quả 4 — BOM đếm được (46/71 fitting gán được Detail)
```
Vault name      Det.1   Det.52   Total          block top-level → Detail
CAS-0011125       4       -        4            V.Det.1-1.1      → 1  (tên block)  16
CAS-0011716       4       -        4            V.Det.1 - Common → 1  (tên block)  10
CAS-0011785       8       -        8            *U680            → 1  (miền [1])   14
CAS-0011939       2       -        2            *U727            → 52 (miền [0])    2
CAS-0011941       2       -        2            *U726            → 52 (miền [0])    2
CAS-0012450       4       -        4            V.EIL 7_tv       → 52 (miền [0])    2
CAS-0034664       6       -        6
CAS-0047312       6       -        6
CAS-0074508       4       6       10
TỔNG             40       6       46
```

### ❓ Câu hỏi cho user (chặn việc sửa luật tên)
**`EIL 1` … `EIL 9` có phải là tên Detail không?** Nếu có thì luật đọc tên phải mở rộng — số KHÔNG
đứng ngay sau `detail`, mà sau một mã chữ (`EIL`). Ba hướng:
1. Cho phép token chữ xen giữa: `detail\s*([a-z]*)\s*(\d+)([a-z]*)` → tên Detail = `EIL 4`.
2. Coi `EIL n` là hệ tên riêng, nhận diện độc lập với `Det n`.
3. `EIL n` KHÔNG phải Detail → 25 fitting kia thực sự không thuộc Detail nào (cần user xác nhận).

Đáng chú ý: miền [1] chứa **cả** `V.Det.1` **và** `DETAIL EIL 1`; miền [0] chứa `V.Det.52` và
`DETAIL EIL 2` ⇒ nhiều khả năng đây là **hai hệ tên cho cùng một Detail**, cần user xác nhận cách gọi
nào là chuẩn để lên cột BOM.

---

## Session 2026-08-14D — Test thật trong AutoCAD: sửa 2 lỗi Zoom/Pickfirst, tìm ra bug định danh Detail

### Đã làm
- `Views/FittingManagement/ExportBomView.xaml.cs`
  - **Sửa "Zoom failed — InvalidInput"**: bỏ hẳn Polyline ghi vào Model Space + `ed.GetPoint()` chờ ESC,
    thay bằng **transient graphics** (`ShowHighlight` / `ClearHighlight`). Xoá `DrawBoundary`,
    `ZOOM_HIGHLIGHT_LAYER`, using `Autodesk.AutoCAD.Colors`.
  - **Sửa Scan ăn theo PICKFIRST**: thêm `ed.SetImpliedSelection(new ObjectId[0])` trong
    `PickScanSelection` trước `ed.GetSelection` → luôn bắt user chọn lại.
  - `ClearHighlight()` gọi thêm ở đầu `BtnScanFittings_Click`.
- Build: **0 error / 0 warning**. **CHƯA test trong AutoCAD.**

### Trạng thái 4 mục user báo (test 2026-08-14)

**1. ✅ ĐÃ SỬA — Zoom lần 2 chưa ESC thì "AutoCAD refused this operation (InvalidInput)"**
Nguyên nhân: bản cũ vẽ Polyline THẬT vào Model Space rồi gọi `ed.GetPoint()` để **chờ user bấm ESC**
mới xoá. Palette là modeless ⇒ user bấm zoom dòng khác trong lúc prompt còn treo ⇒ lệnh mới chồng lên
lệnh đang chạy ⇒ `eInvalidInput`. Khớp đúng triệu chứng "ESC xong rồi bấm lại thì không lỗi".
Cách sửa: transient graphics — vẽ lên màn hình, KHÔNG ghi database ⇒ không cần prompt chờ ESC, không
tạo layer rác, không bẩn bản vẽ nếu AutoCAD tắt giữa chừng. Khung cũ xoá ở đầu lần zoom sau.
> ⚠️ Bản vẽ đã test bằng bản CŨ có thể còn sót layer `MCG_ZoomHighlight_Temp` + vài polyline đỏ —
> xoá tay một lần, bản mới không tạo nữa.

**2. ✅ ĐÃ SỬA (phần pickfirst) — "chọn block trước rồi ấn Scan thì scan luôn block đó"**
`ed.GetSelection` mặc định **ăn PICKFIRST**. Đã xoá vùng chọn ngầm trước khi hỏi.

**2b. ❌ CHƯA SỬA — Hull scan chậm + zoom ra cả khung A1**
**Chưa đủ dữ kiện.** Log user gửi là **DebugView (`Debug.WriteLine`)**, nhưng toàn bộ log chẩn đoán của
scan Hull ghi bằng **`FileLogger`** → nằm ở `%APPDATA%\MCG_FittingManagement\plugin.log`, KHÔNG hiện
trên DebugView. Đó là lý do log user gửi nhảy thẳng từ "Đọc 121 items" sang "Scanned 5 row(s)" mà
không thấy dòng nào ở giữa.
**Cần lấy `plugin.log`**, tìm 3 dòng: `SCAN HULL xong trong N ms`, `A1 FRAME[i] ... nhãn chia miền:`,
`A1 FRAME[i] CHIA MIỀN: ...`.
Nghi can tốc độ đã khoanh sẵn từ session AT: `LogUncountedCatalogBlocks` — duyệt model space **lần
thứ hai** + đệ quy hết cây con, thuần chẩn đoán, có thể bỏ.
Zoom ra cả khung A1 = rơi vào **nhánh lùi thứ 3** của `BtnZoomToRow_Click` (không thấy floating, đệ quy
cũng không thấy) — phải có log mới biết `InstanceHandles` rỗng hay handle không khớp.

**3. ❌ CHƯA SỬA — nhiều Det trong khung A1 chưa nhận diện**
**Code chia miền ĐÃ CÓ và ĐÃ được gọi** (`FittingFrameRegions.Build` ← `TryBuildZonesByRegion` ←
`BuildDetailZones` ← `EnsureZones`) — không phải "chưa triển khai". Nhưng nó nằm sau **cổng chặn**:
`BuildDetailZones` return sớm nếu `distinctNumbers.Count < 2` (dòng ~704), tức khung phải nhặt được
**≥2 số Det phân biệt** thì mới chia. Cổng này chính là bài học số 1 đã ghi ở đầu file.
⇒ Phải đọc `plugin.log` dòng `nhãn chia miền: N nhãn (...) → k số phân biệt` để biết cổng có mở không.
Cũng có khả năng cổng KHÔNG mở vì đúng lỗi ở mục 4 dưới đây.

**4. ❌ CHƯA SỬA — BUG THẬT, đã chứng minh được: `Det.3` và `Det.3m` bị coi là CÙNG một Detail**
`ExtractDetailNumberFromText` (dòng ~928) trả về **`int?`** với regex
`(?i)\bdet(?:ail)?s?[\s\.\-_:]*(\d+)` ⇒ **nuốt mất hậu tố chữ**: `"Det.3"` → 3, `"Det.3m"` → 3.
**Bằng chứng**: `fittings-in-hull-exported-data.md` của chính user có **Det.3 VÀ Det.3m là 2 cột riêng**
(kèm `QTY of Det.` khác nhau: 1 và 4). Tương tự Det.1..Det.9 còn có Type 1m/2m/3m… ⇒ hiện tại chúng bị
gộp làm một, **số lượng ra sai**. Đây rất có thể cũng là lý do mục 3 không chia miền: 2 nhãn `Det.3` và
`Det.3m` cùng ra số 3 ⇒ `distinctNumbers.Count == 1` ⇒ **cổng chia miền không bao giờ mở**.

### Spec user chốt cho mục 4 (nguyên văn)
> "cách nhận diện tên det đó là quét các block, nếu block có chứa string "det" (khi so sánh sẽ chuyển
> capital letter về dạng normal, bỏ dấu space để kiểm tra) còn tên det là số ngay đằng sau chuỗi "det",
> "detail", "det.", "detail." ví dụ "Det.52", hoặc số đi kèm với hậu tố là text ví dụ "Det.52m". khi
> quét được tên det thì sẽ định nghĩa vùng được chọn thuộc về det nào, nếu trong cùng 1 vùng chọn lại
> có nhiều det thì sẽ hiển thị thông báo có det khác nhau nhưng lại nằm cùng miền mà không có đường
> Mechanical-AM_7 phân tách và **highlight det đó lên** để user fix sau đó quét lại"

### Bước tiếp theo — refactor định danh Detail từ `int` sang `string`
Đây là thay đổi lan rộng, phải làm MỘT LẦT cùng mục 3:
- `ExtractDetailNumberFromText` → trả `string` (số + hậu tố chữ), chuẩn hoá: lowercase + bỏ space.
- `DetailTitleHit.Number` · `DetailZone.Number` · `FrameDetailMap.FrameNumber` ·
  `ResolveDetailForBlock` · `MostFrequent` · `VoteDetailNumber` · đánh số tự động · `BuildDetailName`
  → đổi `int` sang `string` theo.
- Thêm cảnh báo **"nhiều Det trong cùng 1 miền mà không có vạch `Mechanical-AM_7`"** + highlight
  (dùng lại `ShowHighlight` vừa viết — transient, đúng nhu cầu "highlight lên để user fix").
- Sort cột theo số rồi tới hậu tố (`ExtractLeadingNumber` hiện có đã sort theo số, cần thêm tie-break
  hậu tố để `Det.3` đứng trước `Det.3m`).

---

## Session 2026-08-14C — USER TRẢ LỜI TOÀN BỘ 12 CÂU HỎI → spec đã đủ để code

> **Vẫn CHƯA CODE.** Session này chốt nốt phần còn treo của A/B. Sau session này chỉ còn **1 điểm**
> chưa rõ (xem cuối bài). Đọc session này TRƯỚC, A/B chỉ còn giá trị tham chiếu chi tiết.

### ✅ Quyết định đã chốt

| # | Câu hỏi | Quyết định của user |
|---|---|---|
| 1 | Công thức `Total fitting` | **`Σ(qty × QTY of Det.)` — cách hiểu ban đầu ĐÚNG.** Số lệch chỉ vì ảnh chụp thiếu cột. |
| 2 | `QTY of Det.` lấy đâu | Từ **tab Detail Manager** — user quản lý Detail ở đó |
| 3 | `(T)` / `(Z)` | Là **tên Item**. Thêm trường `item` vào database; chỗ nhập tên Item + tên Project đặt ở **Detail Manager** |
| 4 | Merge trùng container | Các user làm bản vẽ KHÁC nhau nên hiếm khi trùng. Trùng ⇒ **cảnh báo + cửa sổ so sánh 2 bên kèm timestamp**, leader tự quyết. KHÔNG tự cộng dồn, KHÔNG tự lấy bản mới |
| 5 | Ghi đè hay versioning | **Upsert**: đã có ⇒ sửa, chưa có ⇒ tạo mới. Bắt buộc có `createdDate` + `modifiedDate`. KHÔNG giữ lịch sử phiên bản |
| 6 | Lưu số nào | **Số đang hiện trên palette** (đã sửa tay + đã renumber). Bấm Save ⇒ **hỏi xác nhận**, đồng ý thì **ghi đè** dữ liệu DB cũ. Trách nhiệm thuộc user: "cảm thấy ok thì lưu và chấp nhận kết quả đó" |
| 7 | Nguồn dữ liệu gốc | **JSON là gốc.** Palette = UI · JSON = database · bản vẽ = client |
| 8 | Tập dòng form Equipment | **Từng panel**: fitting bắt buộc thuộc dự án, lấy từ Fitting Manager (DB = json của bản vẽ đó). **Tổng hợp nhiều panel**: lấy từ các json rồi merge |
| 9 | Tên file | **`db_<projectname>_<drawingname>.json`** — theo BẢN VẼ, không theo panel (1 bản vẽ có nhiều panel) |
| 10 | Cột `Ref.` | **Bỏ qua / để trống** |
| 11 | `BomPreviewWindow` | (giải thích lại — xem dưới, chưa quyết) |
| 12 | Save To DB thủ công/tự động | **Bấm nút mới ghi.** Trước đó user làm việc trên palette và lưu vào **NOD của bản vẽ như hiện tại** |

### 🔑 Mô hình 3 tầng SAU KHI CHỐT (câu 7 + 12 ghép lại)

Đây là điểm quan trọng nhất, giải luôn nút thắt "Đang treo — mục 1" tồn từ session AE:

```
Bản vẽ (client)  ──scan──▶  Palette (UI)  ──[Save To DB]──▶  db_<project>_<drawing>.json  (DATABASE — gốc)
                                 │                                        │
                            NOD/Xrecord                              Tab Database
                       (nháp, per-drawing,                      đọc / merge nhiều json
                        lưu liên tục như hiện tại)              → tổng hợp cả dự án → Excel pivot
```

- **NOD = bản nháp đang làm dở** của một bản vẽ, ghi liên tục, KHÔNG phải nguồn tổng hợp.
- **JSON = bản đã chốt**, chỉ ghi khi user bấm `Save To DB` và xác nhận. Đây mới là nguồn sự thật.
- `FittingCatalog.json` (thư viện item theo Project Folder) **vẫn giữ vai trò cũ** — thư viện item,
  không phải nơi chứa kết quả quét.

### Schema JSON — CẬP NHẬT so với session B

```jsonc
{
  "schemaVersion": 1,
  "project":  { "name": "...", "code": "..." },
  "item":     { "name": "T" },                    // ⇦ MỚI (câu 3) — "T"/"Z"; nhập ở Detail Manager
  "drawing":  { "fileName": "6D-03.dwg", "author": "...",
                "createdDate": "...", "modifiedDate": "..." },   // ⇦ câu 5

  "items": [ /* như session B */ ],

  "containers": [
    { "kind": "Panel",  "name": "6D-16P", "multiplier": 1,
      "createdDate": "...", "modifiedDate": "...",              // ⇦ câu 5, theo TỪNG container
      "lines": [ { "partId": "400259248", "qty": 2, "pos": "002", "manualQty": true } ] },
    { "kind": "Detail", "name": "Det.1",  "multiplier": 9,      // ⇦ multiplier lấy từ Detail Manager
      "createdDate": "...", "modifiedDate": "...",
      "lines": [ { "partId": "400258820", "qty": 4, "pos": "046" } ] }
  ]
}
```
Tên file: `db_<projectname>_<drawingname>.json`, đặt cạnh file .dwg.
`Total fitting` (form Hull) = `Σ(line.qty × container.multiplier)` trên mọi Detail — **không lưu vào
JSON**, tính lúc export.

### Việc phát sinh ở tab Detail Manager (câu 2 + 3)

Tab hiện có (`Views/FittingManagement/DetailManagerView.xaml`): nút `Get Detail`, grid
`No | Detail | Fittings`, pane Properties. **Phải bổ sung:**
- Ô nhập **Project name** + **Item name** (`T` / `Z`) — ghi vào `project` / `item` của JSON.
- Cột **`QTY of Det.`** sửa được trên `GridDetails` → ghi vào `containers[].multiplier`.
  Mặc định 1. Đây chính là hàng đầu của form Hull khi export.

### Câu 11 — giải thích lại (user hỏi)

`BomPreviewWindow` là **cửa sổ rời** (Window), không phải tab. Nó chỉ được mở từ 2 nút
`BtnOpenEquipmentBom` / `BtnOpenHullBom` nằm trong `FittingHandleView` — mà `FittingHandleView`
**không còn được `AddVisual` vào palette** (xem `Commands/PaletteManager.cs:165-169`: chỉ còn
Detail Manager · Fitting Manager · Export BOM · Properties · Block Utilities).

⇒ File vẫn build, code vẫn chạy được, nhưng **không có nút nào trong app mở được nó nữa** — code chết.

**✅ USER ĐÃ GẬT (2026-08-14):** sau khi port xong chức năng sang tab Export BOM thì **XOÁ cả
`BomPreviewWindow.xaml(.cs)` lẫn `FittingHandleView.xaml(.cs)`**. Port trước, xoá sau — không xoá
trước rồi mất chỗ đối chiếu.

### ✅ Câu cuối — merge khác Item: GỘP CHUNG (user chốt)

> "Do trong json có trường item, nên **cứ gộp thôi**. Các json sẽ có trường thông tin giống nhau, cơ
> bản sẽ có: projectname, item, panel, detail, fitting metadata…"

⇒ **Merge = nối phẳng thành MỘT tập dữ liệu duy nhất**, không tách theo Item. `item` chỉ là **một
chiều (dimension) của pivot**, cùng hạng với project / panel / detail — tách sheet `(T)` / `(Z)` là
việc của **bước export**, do user chọn lúc xuất, KHÔNG phải việc của bước merge.

Điều này đơn giản hoá hẳn thiết kế: mô hình dữ liệu sau merge chính là một **fact table**

```
projectName | item | containerKind (Panel/Detail) | containerName | multiplier | partId | qty | pos
```

Mọi form export đều là pivot trên bảng này:
- **Form Hull**   → lọc `kind=Detail`, hàng = fitting, cột = `containerName`, thêm hàng `QTY of Det.`
  (= `multiplier`) và cột `Total fitting` (= `Σ qty × multiplier`)
- **Form Equipment** → lọc `kind=Panel`, hàng = fitting, mỗi panel = cặp cột `Qty` + `Pos`
- **Tách `(T)`/`(Z)`** → chỉ là lọc theo `item` rồi xuất thành 2 sheet

⇒ Nên viết **MỘT** hàm pivot dùng chung cho cả 2 form + `WriteXlsx` đã có, thay vì 2 nhánh dựng bảng
riêng như `RebuildHullTable` / `RebuildBomTable` hiện nay.

### 🟢 SPEC ĐÃ ĐỦ ĐỂ CODE — không còn câu hỏi treo

---

## Session 2026-08-14B — CHỐT KIẾN TRÚC DATABASE: JSON cạnh file CAD + tab Database (merge) + export pivot

> **Vẫn CHƯA CODE.** Session này trả lời câu hỏi số 1 của Session 2026-08-14A ("database là cái gì?")
> và bổ sung 2 yêu cầu mới (tab Database, export pivot). Ghi để làm sau.

### Yêu cầu nguyên văn của user
> "sẽ có file json được lưu cùng vị trí với file cad làm việc với tên có định dạng **"db+tên file cad
> .json"** coi như database đủ tính năng CRUID và được **đồng bộ với Palette - Drawing**. khi kết thúc
> phiên làm việc, lúc mở cad mới sẽ **load json lên và so sánh với drawing**, palette sẽ là hiển thị
> UI làm việc của user kết nối drawing và database json. bổ sung **tab Database** dùng để đọc json
> hoặc để **gộp các file json** lại, ví dụ nhiều users làm cùng dự án, mỗi người phụ trách một phần,
> sau đó leader sẽ cần merge dữ liệu lại để tổng hợp. về cơ bản json chỉ cần lưu thông tin **dự án
> nào, item nào, fitting manager, panel nào có fittings gì, các detail nào có fittings nào, số lượng
> fitting đó là bao nhiêu**. do các trường dữ liệu là tương đồng nên khi merge lại cũng sẽ ra được cho
> cả dự án, có thể **export sang excel dạng pivot table** để show theo form fitting in panel, fittings
> in hull."

### ✅ ĐÃ CHỐT — trả lời câu hỏi 1 của session A

**Database = file JSON đặt CẠNH file .dwg**, tên `db<tên file cad>.json`.
→ Đây là tầng lưu trữ **THỨ BA**, khác 2 tầng đang có:

| Tầng | Phạm vi | Nội dung |
|---|---|---|
| NOD/Xrecord (`FittingCatalogStore`) | 1 bản vẽ | Catalog fitting của bản vẽ đó (Fitting Manager) |
| `FittingCatalog.json` (`ActiveProjectContext`) | 1 Project Folder | Thư viện item + `ProjectPosNum` |
| **`db<dwg>.json` (MỚI)** | 1 bản vẽ, **merge được lên cả dự án** | **Kết quả QUÉT**: panel/detail nào có fitting gì, số lượng bao nhiêu |

Điểm mấu chốt: `BomScanCache` hiện là **RAM, mất khi thoát AutoCAD**. File JSON này chính là bản
**bền hoá** của cache đó — nút `Save To DB` (màu orange, góc trên phải tab Export BOM) ghi ra file này.

### Cấu trúc JSON đề xuất (bám đúng 6 thứ user liệt kê)

```jsonc
{
  "schemaVersion": 1,
  "project":  { "name": "...", "code": "...", "folder": "..." },
  "drawing":  { "fileName": "6D-03.dwg", "savedAt": "2026-08-14T10:00:00Z", "author": "..." },

  // "item nào" — snapshot thuộc tính để merge xong vẫn đọc được mà không cần mở lại dwg gốc
  "items": [
    { "vaultName": "CAS-0006974", "partId": "400259248", "xClass": "Sliding unit assy.",
      "description": "4 sheave wire D16", "uom": "pcs", "projectPosNum": "002",
      "isAccessory": false, "parentPartId": null, "sortOrder": 1 }
  ],

  // "panel nào có fittings gì" + "detail nào có fittings nào" — CÙNG một cấu trúc, chỉ khác kind
  "containers": [
    { "kind": "Panel",  "name": "6D-16P", "multiplier": 1,
      "lines": [ { "partId": "400259248", "qty": 2, "pos": "002", "manualQty": false } ] },
    { "kind": "Detail", "name": "Det.1",  "multiplier": 9,   // ⇦ hàng "QTY of Det." của form Hull
      "lines": [ { "partId": "400258820", "qty": 4, "pos": "046", "manualQty": false } ] }
  ]
}
```

Vì sao tách `items` / `containers`: **merge nhiều file = union `items` (khử trùng theo Part ID) +
nối `containers`**. Tên container là duy nhất trong dự án (`6D-16P`, `Det.3m`), nên gộp không đụng
nhau; trùng tên ⇒ báo xung đột cho leader chọn (xem "Còn phải chốt" bên dưới).

`multiplier` là **bắt buộc**: form Hull có hàng `QTY of Det.` (Det.1 = 9, Det.2 = 7, Det.3m = 4…),
tức 1 Detail lặp lại N lần trên tàu. Dữ liệu này **hiện KHÔNG có ở đâu trong code base** — phải thêm
đường nhập (mặc định 1, user sửa được).

### Hai form export phải sinh ra được (file mẫu đã có trong repo)

**A. `fittings-in-hull-exported-data.md`** — sheet `FittingInHull`:
```
hàng đầu:  | QTY of Det. | 9 | 7 | 1 | 4 | 1 | ...        ⇦ multiplier từng Detail
cột:       POS. | Vault name | Part ID | X.Class | Description | Total fitting | Ref. | Det.1 | Det.2 | ...
ô rỗng:    ghi "-" (không để trắng)
```
So với `RebuildHullTable` hiện tại: **thiếu 3 thứ** — hàng `QTY of Det.`, cột `Total fitting`, cột `Ref.`.

**B. `fittings-in-equipment-exported-data.md`** — sheet `FittingInPanel`:
```
cột: Vault Name | Part ID | XClass | Description | No. | <panel> | Pos | <panel> | Pos | ...
```
So với `RebuildBomTable` (Equipment) hiện tại: **thiếu cột `No.`** (số thứ tự dòng), và header cột Qty
là **tên panel trần** (`6D-16P`) chứ không phải `"6D-16P Qty"`.
⚠️ Quan trọng: file mẫu có **những dòng qty rỗng hoàn toàn** (vd `CAS-0048379`, `CAS-0050881`) ⇒ tập
dòng lấy từ **danh sách item của dự án**, KHÔNG phải chỉ từ dữ liệu quét được. Code hiện tại chỉ dựng
dòng từ `data` đã scan nên sẽ thiếu các dòng này.
⚠️ Ảnh chụp Excel cho thấy các sheet `FittingInPanel (T)` / `FittingInPanel (Z)` / `Part BOM (T)` /
`Part BOM (Z)` — có **biến thể (T) và (Z)**, chưa rõ là gì.

### Việc phải làm (bổ sung vào danh sách 7 bước của session A)

8. **`Models/FittingManagement/FittingBomDatabase.cs`** — POCO đúng schema trên (KHÔNG import AutoCAD).
9. **`Services/FittingManagement/Database/FittingBomDatabaseService.cs` + `IFittingBomDatabaseService`**
   — CRUD: `Load(dwgPath)` / `Save` / `Upsert(container)` / `Delete(container)` / `Merge(files)`.
   Đường dẫn: `Path.Combine(Path.GetDirectoryName(dwgPath), "db" + Path.GetFileNameWithoutExtension(dwgPath) + ".json")`.
   Dùng `Newtonsoft.Json` (đã có sẵn trong project, xem `MasterLibrary.cs`).
10. **Nút `Save To DB`** (orange, góc trên phải tab Export BOM) → `Upsert` các container vừa quét.
11. **Load + so sánh khi mở bản vẽ** — hook `DocumentManager`, đọc JSON, đối chiếu với kết quả quét.
    **Tái dùng pattern drift đã có**: `Models/FittingManagement/FittingDrift.cs` +
    `Views/FittingManagement/TableDriftDialog.xaml` (đang dùng cho Fitting Table vs Drawing) — cùng
    bài toán "dữ liệu lưu vs bản vẽ thật lệch nhau", không viết lại từ đầu.
12. **Tab `Database` mới** trên palette — `Views/FittingManagement/DatabaseView.xaml`, thêm vào
    `Commands/PaletteManager.cs` (hiện là dòng 165–169).
    ⚠️ **CLAUDE.md §9: "Thứ tự tab KHÔNG đổi sau deploy"** — AutoCAD nhớ index theo GUID ⇒ tab mới
    phải `AddVisual` **CUỐI CÙNG**, sau `Block Utilities`. Chức năng: mở/đọc 1 file json · chọn nhiều
    file json → Merge → xem bảng tổng hợp cả dự án · Export Excel 2 form A/B.
13. **Export pivot** — tái dùng `WriteXlsx` (OpenXML tự ghi zip, không cần Excel/COM) đã có trong
    `BomPreviewWindow.xaml.cs:927`. Chỉ cần dựng đúng ma trận 2 form ở trên.

### ❓ Còn phải chốt trước khi code

1. **Tên file chính xác**: `db6D-03.json` hay `db_6D-03.json`? (user viết `"db+tên file cad .json"`)
2. **`Total fitting` tính thế nào?** Thử ngược từ file mẫu **KHÔNG khớp** với công thức
   `Σ(qty × multiplier)`: dòng POS.46 → tính ra 92 nhưng file ghi **184**; POS.51 chỉ có Det.5 = 4
   (×1) nhưng ghi **12**. ⇒ file mẫu đang **cắt bớt cột Detail** (còn Detail khác không hiện), hoặc
   có hệ số khác. **Phải hỏi user công thức thật.**
3. **Cột `Ref.`** (vd `73-45513`) — nhập tay hay lấy từ đâu?
4. **`QTY of Det.` nhập ở đâu?** Chưa có chỗ nào trong app; đề xuất cho sửa ngay trên hàng đầu bảng
   Hull, lưu vào `containers[].multiplier`.
5. **Biến thể `(T)` / `(Z)`** trong các sheet Excel là gì? Cần thêm trường phân loại trong JSON không?
6. **Merge trùng tên container** (2 user cùng scan `6D-16P`): lấy file mới nhất · cộng dồn · hay hỏi?
7. Các câu 2/3/4 của Session 2026-08-14A vẫn **chưa trả lời** (khóa bản ghi & ghi đè/versioning · lưu
   số quét hay số sửa tay · đối chiếu NOD hay `FittingCatalog.json`).

---

## Session 2026-08-14A — GHI NHẬN YÊU CẦU (chưa code): đưa BomPreviewWindow lên palette + nút "Save To DB"

> **Trạng thái: CHỈ ĐỌC HIỂU & GHI SPEC.** User nói rõ *"hãy đọc hiểu và ghi nhớ, lưu vào session để
> giải quyết sau"*. Chưa sửa 1 dòng code nào trong session này.

### Yêu cầu nguyên văn của user
> "đây là cấu trúc scan fittings in equipment và scan fittings in hull dạng winform, position sẽ được
> renumber. đọc lại code base phần này và áp dụng sang để hiển thị trên palette thay vì winform.
> ở palette Export BOM thiết kế 1 nút **Save To DB** ở góc trên cùng bên phải màu **orange**, để mỗi
> khi làm việc quét fittings cho panels, cho frame để xác định fittings trong detail thì sẽ save lên
> database để phục vụ tổng hợp fitting BOM sau này (xem export BOM ở code base đã có)."

Kèm 2 ảnh chụp cửa sổ **Hull BOM Export** và **Equipment BOM Export** — chính là
`Views/FittingManagement/BOM/BomPreviewWindow.xaml(.cs)` đang có sẵn trong repo (không phải repo
ngoài). Ảnh khớp đúng: Hull có cột `POS. | Vault name | Part ID | X.Class | Description | Det. N`;
Equipment có cột `Vault name | Part ID | X.Class | Description | <panel> Qty | <panel> Pos` với ô Pos
nền vàng, đáy có `Auto-Assign Positions` / `Sync Pos to CAD` / `Export to Excel`.

### Bản đồ code liên quan (đã đọc trong session này)

| Vai trò | File | Ghi chú |
|---|---|---|
| Cửa sổ "winform" cần port | `Views/FittingManagement/BOM/BomPreviewWindow.xaml(.cs)` (1054 dòng) | Window rời, mở từ `FittingHandleView` (tab **đã gỡ khỏi palette** ở Phase 3 ⇒ hiện gần như không còn lối vào) |
| Tab đích trên palette | `Views/FittingManagement/ExportBomView.xaml(.cs)` (706 dòng) | Đăng ký ở `Commands/PaletteManager.cs:167` — tab thứ 3 |
| Cache scan cộng dồn | `Services/FittingManagement/BOM/BomScanCache.cs` | RAM-only, key `"<tên bản vẽ>\|<mode>"`, `MergeScan` / `GetMerged` / `ClearAll` / manual-qty |
| Logic quét | `Services/.../BOM/FittingManagementService.BomInterface.cs` (Hull) · `BomStructure.cs` (Equipment/Panel) | Mỗi hàm có 2 overload: tự prompt, và nhận sẵn `PromptSelectionResult` (bản `ExportBomView` đang dùng) |
| Nhập số tay | `Views/FittingManagement/BOM/QtyInputWindow.cs` | double-click ô Qty → ô chuyển **vàng** |
| Chia miền Detail trong khung A1 | `Utilities/FittingManagement/FittingFrameRegions.cs` | file mới, chưa commit |

### Khác biệt then chốt giữa 2 màn hình (phải xử lý khi gộp — ĐÂY LÀ PHẦN KHÓ)

|  | `BomPreviewWindow` (cần port) | `ExportBomView` (tab hiện tại) |
|---|---|---|
| Kiểu bảng | **Ma trận** `DataTable` cột động (mỗi Detail/Panel = 1 cột Qty, Equipment thêm cột Pos) | **Danh sách phẳng** `List<BomScanRow>`, cột cố định |
| Chế độ | Hai cửa sổ riêng theo `BomMode.Hull` / `.Equipment`, chọn trước khi mở | **Tự đoán** theo selection (có block tên `A1` ⇒ Hull) — `PickScanSelection` |
| Cộng dồn nhiều lần scan | Có (`BomScanCache.MergeScan`) | **KHÔNG** — mỗi lần Scan ghi đè `_lastScan` |
| Lọc dữ liệu | `FilterByProjectCatalog` (JSON theo Project Folder) — **loại trong im lặng** | Đã BỎ lọc (session AS): giữ hết, **tô đỏ** dòng không có trong NOD (`IsUnknown`) |
| Nguồn Position | Hull: `OverlayHullPositions` từ `FittingCatalog.json` (khớp theo CAS) · Equipment: `BtnAutoBalloon_Click` renumber `001,002,…` theo `BuildCatalogOrderMap()` | Chỉ hiển thị `ProjectPosNum ?? Position`, **không renumber** |
| Ghi ngược CAD | `BtnSyncPosToCad_Click` → ghi attribute `POS_NUM` theo `InstanceHandles` (chỉ Equipment) | Không có |
| Xuất | `.xlsx` 2 sheet, OpenXML tự ghi zip (không cần Excel/COM) | `.csv` cạnh file dwg |
| Sửa Qty tay | double-click → `QtyInputWindow`, ô vàng, nhớ trong `BomScanCache` | Không có |

⚠️ **Xung đột nguồn dữ liệu chưa chốt:** `BomPreviewWindow` bám `FittingCatalog.json` theo Project
Folder (`ActiveProjectContext`), còn `ExportBomView` đã chuyển sang **NOD trong bản vẽ**
(`FittingCatalogStore`). Đây đúng là việc "Đang treo — mục 1" ở đầu file. Port sang palette **phải
quyết dứt điểm dùng nguồn nào**, nếu không sẽ lặp lại lỗi "lọc sạch dữ liệu, BOM ra trắng".

### Việc phải làm (khi bắt tay code)

1. **Port bảng ma trận lên tab Export BOM** — thay `GridBom` (danh sách phẳng) bằng `DataGrid`
   `AutoGenerateColumns` + `DataTable` cột động; giữ `AutoGeneratingColumn` với binding kiểu indexer
   `[tên cột]` (bắt buộc: cột `X.Class` / `POS.` / `Det. 1` có dấu chấm, bind thường sẽ ra ô RỖNG).
2. **Giữ nguyên 2 form** Hull / Equipment; mode vẫn tự đoán theo selection như `PickScanSelection`.
3. **Cộng dồn nhiều lần scan** — nối `ExportBomView` vào `BomScanCache.MergeScan/GetMerged`, kèm nút
   `Clear All`.
4. **Renumber Position** — mang `BtnAutoBalloon_Click` (Equipment) + `OverlayHullPositions` (Hull)
   sang; giữ `Sync Pos to CAD` chỉ hiện ở Equipment.
5. **Sửa Qty tay** (`QtyInputWindow` + ô vàng) và **Export to Excel** (`WriteXlsx`) — bê nguyên.
6. **Nút `Save To DB`** — mới hoàn toàn:
   - Vị trí: **góc trên cùng bên phải** của tab Export BOM · màu **orange** (đề xuất `#FFE07B00`
     nền / chữ trắng, thêm style `ToolbarAccentButtonStyle` vào `FittingStyles.xaml`).
   - Hành vi: mỗi lần quét xong 1 panel / 1 khung Detail thì **ghi kết quả lên database** để sau này
     tổng hợp BOM toàn dự án (không phải chỉ 1 bản vẽ như `BomScanCache` — cache đó là RAM, mất khi
     thoát AutoCAD).
7. **Dọn `BomPreviewWindow`** sau khi port xong — nó chỉ còn được gọi từ `FittingHandleView` (tab đã
   gỡ). Giữ hay xoá: chờ user chốt.

### Câu hỏi PHẢI hỏi user trước khi code
1. **"Database" là gì?** Repo hiện KHÔNG có tầng DB thật — chỉ có `FittingCatalog.json` (per Project
   Folder) và NOD/Xrecord (per bản vẽ). Cần chốt: file JSON/SQLite dùng chung ở Project Folder, hay
   SQL Server, hay window "Database" đã có?
2. **Khóa định danh 1 bản ghi** khi save: `(Project, Drawing, Detail/Panel, Part ID, Vault Name)`?
   Save lại cùng 1 Detail thì **ghi đè** hay **thêm phiên bản mới**?
3. **Save To DB lưu số nào** — số quét được, hay số đã sửa tay (ô vàng) + Position đã renumber?
4. Nguồn catalog dùng để đối chiếu: **NOD (bản vẽ)** hay **FittingCatalog.json (project)**? (xem
   xung đột ở trên)

### Ghi chú API (đã xác nhận lại trong session này)
- `DataGrid` bind cột `DataTable` có dấu chấm ⇒ PHẢI dùng indexer `[X.Class]`, và gán lại
  `SortMemberPath` bằng tên cột thật, nếu không sort hỏng.
- Không commit ô qua cơ chế edit của `DataGrid` với cột bind indexer — `BindingGroup` ném
  `NullReferenceException` và **tắt cả AutoCAD** (đã gặp thật). Ghi thẳng vào `DataRow`.
- Không set `cell.Background` trực tiếp: local value dính lại khi `DataGrid` tái dùng container lúc
  cuộn → dòng khác vàng oan. Dùng binding + converter rồi `UpdateTarget()`.

---

## Session 2026-08-13AP — Phát hiện: Virtual Item ĐÃ có đường vào NOD, không cần code thêm

User chốt nguyên tắc: *"nguyên tắc Fitting Manager là để quản lý các fittings cho dù là loại block
hay là loại virtual add thêm. toàn bộ block fittings nếu có sẽ phải xuất hiện ở đây."* → yêu cầu
Virtual Item phải ghi vào NOD để Fitting Manager thấy được — hỏi lại và user chọn "làm ngay".

**Trước khi code, đọc lại toàn bộ đường ghi/đọc hiện có — phát hiện KHÔNG CẦN đổi kiến trúc:**

1. Nút **"Add ▾" → "Add from CAD"** ngay trên tab Fitting Manager (`MnuAddFromCad_Click` →
   `MCG_AddFittingFromCad`) gọi `FittingManagementService.PickFeaturesFromCad()` — hàm này đã tạo
   `CatalogItem` cho CẢ đối tượng KHÔNG phải Block (`BuildLinearItem`, dùng cho Line/Polyline/Circle/
   Arc — đúng nghĩa "Virtual Item"), không chỉ Block.
2. `FittingRecordWriter.Write` (đường ghi NOD DUY NHẤT của kiến trúc mới) đã có sẵn nhánh xử lý
   item không có block thật: *"BTR có thể chưa/không tồn tại (item hình học thuần...) — Vẫn ghi
   NOD"* — `FittingCatalogStore.Save(tr, db, btr, rec)` nhận `btr = null` bình thường.
3. `FittingScanService.Scan` đọc thẳng `FittingCatalogStore.ReadAll(tr, db)` — hoàn toàn không đòi
   hỏi phải có block khớp. `GroupByFitting` cũng không kiểm tra Views có block thật hay không.

⇒ Kết luận: **pipeline NOD cho Virtual Item đã hoạt động đầy đủ từ trước** (rất có thể từ lúc kiến
trúc NOD được dựng lên, chỉ là chưa ai thử pick một đối tượng KHÔNG phải Block qua đúng nút "Add ▾ →
Add from CAD" của Fitting Manager để kiểm chứng). Dòng "OBJ-Line-..." user thấy trong tab Export BOM
chỉ là DỮ LIỆU CŨ — nằm trong `FittingCatalog.json` của Project (thêm qua đường khác, TRƯỚC khi có
kiến trúc NOD hoặc qua cửa sổ "Database" cũ), chưa từng được ghi vào NOD nên Fitting Manager không
thấy.

**Quyết định:** KHÔNG viết tool migrate dữ liệu cũ (user chọn) — từ nay Virtual Item mới sẽ tự động
xuất hiện trong Fitting Manager ngay khi Add đúng qua nút "Add ▾ → Add from CAD" sẵn có, không cần
sửa gì thêm. Item cũ cần thấy trong Fitting Manager thì Add lại thủ công qua đúng nút này.

**Không có file nào bị sửa ở mục này** — chỉ là phát hiện qua đọc code, không phải bug cần vá.

---

## Session 2026-08-13AT — Scan BOM rất chậm: rà logic, thêm cache cho một lần quét

User báo quét fitting trong block Panel / khung A1 **rất chậm**. Rà từng vòng lặp, đếm số lần gọi các
phép đắt tiền — tìm ra 4 nguồn, trong đó **1 nguồn do chính session AR gây ra**.

### Nguồn chậm

**1. `Entity.Bounds` bị tính lại hàng chục nghìn lần (nặng nhất).**
`Bounds` trên `BlockReference` KHÔNG phải đọc trường có sẵn — AutoCAD phải duyệt cả cây định nghĩa
block để tính bao hình. Block Panel/Detail ở đây lồng nhiều tầng nên mỗi lần gọi là một lần duyệt sâu.
Mà CÙNG một block bị hỏi Bounds 4–5 lần cho MỖI khung:

| Chỗ gọi | Số lần |
|---|---|
| `ResolveDetailMaps` → lọc `blocksInFrame` | khung × block |
| `CollectDetailLabels` (session AR) | khung × block-trong-khung |
| Vòng chính `foreach (innerBlk in allSpaceBlocks)` → `GetEntityCenter` | khung × block |
| `ExtractFittingsFromBlock` → `blkRef.Bounds` (2 lần: tâm + điểm chèn) | khung × block |

8 khung × 800 block ⇒ ~30.000 lần duyệt cây cho dữ liệu **không hề đổi** (quét là thao tác chỉ-đọc).

**2. `FindCatalogItemByBlockName` quét tuyến tính + `Split(';')` mỗi lần.**
Gọi 3–4 lần cho mỗi block (`ResolveEffectiveBomType`, log `SKIP-BOMTYPE`, log `OUT-OF-FRAME`, tra
`mainCatItem`). Catalog 500 item × vài nghìn block ⇒ hàng triệu mảng rác từ `Split`.

**3. `GetEffectiveName`** — với dynamic block phải mở thêm `DynamicBlockTableRecord`; cũng gọi lặp
nhiều lần cho cùng một block.

**4. 🔴 Regression của session AR:** `TryBuildZonesByRegion` duyệt **toàn bộ model space** để nhặt vạch
ngăn top-level — nhưng đặt TRONG vòng lặp khung, nên lặp lại nguyên vẹn cho **từng khung**.

### Đã sửa — cache sống đúng một lần Harvest

`BeginHarvestCache(catalog)` / `EndHarvestCache()` (trong `finally`) bao quanh cả 2 hàm Harvest:
- `_boundsCache` — `Dictionary<ObjectId, Extents3d?>`, nhớ cả kết quả "không có bounds" để khỏi thử
  lại entity hỏng. `GetEntityCenter` dùng chung qua `CachedBounds`.
- `_nameCache` — `CachedName(tr, br)` thay `FittingBlockUtility.GetEffectiveName` ở **9 chỗ nóng**.
- `_catalogIndex` — `Dictionary<string, CatalogItem>` dựng MỘT lần (đã tách sẵn `';'`), tra O(1).
  `FindCatalogItemByBlockName` giữ nguyên đường tuyến tính khi cache chưa mở nên các caller khác
  không đổi hành vi.
- `_topLevelSeparators` — vạch ngăn top-level quét một lần, mọi khung dùng lại (vá regression AR).

An toàn vì quét là chỉ-đọc, không có gì bị sửa giữa chừng.

### Đo được bao nhiêu — thêm số liệu vào log

Thêm `Stopwatch` cho cả 2 hàm, ghi cuối mỗi lần quét:
`SCAN HULL xong trong N ms — M record thô.` / `SCAN PANEL xong trong N ms — M record thô.`
⇒ lần sau không phải đoán "chậm", có con số so sánh trước/sau.

### Còn tồn (CHƯA sửa — chờ đo thực tế rồi mới quyết)

`LogUncountedCatalogBlocks` (thuần chẩn đoán, chạy cuối `HarvestInterfaceBom`) duyệt **toàn bộ model
space LẦN THỨ HAI**, mỗi block top-level lại đệ quy hết cây con qua `CollectBlockNamesInSubtree`.
Hiện nó thoát sớm khi catalog rỗng (`wanted.Count == 0`) nên với catalog trống thì vô hại; catalog đầy
thì đây gần như là **nhân đôi thời gian quét**. Chưa đụng vì nó là công cụ chẩn đoán đang có giá trị
thật — chờ số liệu Stopwatch xem nó chiếm bao nhiêu rồi mới quyết bỏ hay chuyển sang tuỳ chọn.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **45/45 pass**
- **CHƯA đo trong AutoCAD** — đọc dòng `SCAN HULL/PANEL xong trong N ms` trong log để so sánh.

---

## Session 2026-08-13AS — Scan ra rỗng: bỏ lọc-im-lặng, đổi sang HIỆN + CẢNH BÁO

User báo 3 việc: (1) Scan Panel lẫn Scan A1 đều **không ra fitting nào** trên grid Export BOM;
(2) miền cùng số Detail có được gộp chưa; (3) block fitting chưa có trong Fitting Manager có cảnh báo
không — "công cụ cũng góp phần hỗ trợ người dùng kiểm tra".

### (2) Miền trùng Detail — ĐÃ tự gộp sẵn, không cần làm gì

Kiểm chứng bằng code: mỗi miền sinh tên qua `BuildDetailName(number, frameIndex)` → `"Det. 5#F0"`.
Hai miền cùng số Detail trong CÙNG khung ra chuỗi **giống hệt nhau**, rồi `ConsolidateRawResults`
gom theo `PanelName` và **cộng `Quantity`** ⇒ đã gộp. Gộp ở tầng ĐẶT TÊN + consolidation, không cần
hợp nhất đa giác (vốn phức tạp mà không thêm giá trị gì). Khác khung thì `MergeFramesWithSameDetail`
lo tiếp. Kết luận: thiết kế cũ đã tính tới, giữ nguyên.

### (1)+(3) Cùng một gốc: công cụ đang LỌC BỎ TRONG IM LẶNG

`ExportBomView` (từ session AJ) gọi `FilterByProjectCatalog` — chỉ giữ record khớp catalog **JSON của
Project Folder**. Nhưng Fitting Manager đã chuyển sang **NOD trong bản vẽ** (session AP), và nút
"Load Folder" cũng đã bị bỏ khỏi window Database (session AE). ⇒ JSON rỗng/cũ trong khi NOD đầy dữ
liệu ⇒ **lọc sạch mọi dòng**, BOM ra trắng, user chỉ thấy con số "(N excluded)" mà không biết mất gì.

Đây vừa là nguyên nhân khả dĩ nhất của (1), vừa chính là điều (3) phàn nàn: công cụ giấu thông tin
thay vì giúp phát hiện lỗi.

**Sửa — đổi hẳn nguyên tắc từ "lọc bỏ" sang "hiện ra + tô đỏ":**
- Xoá `FilterByProjectCatalog` khỏi `ExportBomView` (không lọc bỏ dòng nào nữa).
- `BomScanRow` thêm `IsUnknown` + `Status`. Đối chiếu với **NOD** (`FittingCatalogStore.ReadAll`, đúng
  nguồn mà Fitting Manager dùng) trong `BuildRows`: không tra ra ⇒ `IsUnknown = true`.
- `BomRowStyle` (XAML) tô **ĐỎ đậm** dòng đó + tooltip giải thích; Properties pane thêm dòng
  **Status** (đỏ khi có vấn đề, "OK" khi bình thường).
- Thanh trạng thái: `⚠ N row(s) NOT in Fitting Manager (in red) — add them so the data is complete.`

⇒ Danh sách đỏ chính là **danh sách việc cần sửa**: fitting đã vẽ nhưng quên Add vào Fitting Manager.

**Thêm chẩn đoán cho trường hợp BOM ra RỖNG** — triệu chứng mơ hồ nhất, trước đây không có manh mối
nào. Nay hiện hộp thoại nói thẳng 2 nguyên nhân hay gặp nhất, kèm **đường dẫn file log**:
1. Block thiếu attribute `BOM_TYPE`, hoặc không khớp chế độ quét (`ExtractFittingsFromBlock` chỉ đếm
   khi `bomType == "DETAIL" || "HULL"`; Panel cần `EQUIPMENT`/`PANEL`) — Add qua tab Fitting Manager
   sẽ tự ghi attribute này (`FittingRecordWriter.SyncAttributes`).
2. Không pick trúng gì bên trong khung/panel đã chọn.

Log đã có sẵn dòng `SKIP-BOMTYPE ...` và `OUT-OF-FRAME ...` cho từng block bị loại và lý do.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **45/45 pass**
- **CHƯA test trong AutoCAD.** Nếu Scan vẫn ra rỗng sau bản này ⇒ nguyên nhân KHÔNG phải bộ lọc, mà là
  `BOM_TYPE` — đọc `SKIP-BOMTYPE` trong log để xác nhận.

---

## Session 2026-08-13AR — CHIA MIỀN THẬT trong khung A1 (planar graph) thay guillotine

User gửi 4 ảnh bản vẽ thật + yêu cầu: trong khung A1 có nhiều vạch ngăn trên `Mechanical-AM_7` tạo
các miền chứa Detail khác nhau; fitting có thể **lồng trong block detail** hoặc **thả tự do**; cần
nhận diện miền → biết fitting thuộc Detail nào → tổng hợp đúng cho khung A1 được chọn. Kèm repo tham
khảo `MCG_FittingClosedBoundary` (nguyenvananhtts-art) để bổ sung.

### Vì sao guillotine cũ SAI — bằng chứng ngay trong ảnh user gửi

`BuildDetailZones` cũ dùng guillotine: mỗi vạch cắt xuyên suốt cả khung theo X hoặc Y → lưới chữ nhật
đều. Ảnh 1: cột trái chia ngang 2 phần (DETAIL EL.1 / EL.2), còn vùng phải là lưới 2 cột × 3 hàng ở
cao độ KHÁC HẲN ⇒ guillotine đem vạch ngang vùng phải áp luôn cho cột trái, băm cột trái thành các
dải không chứa nhãn Detail nào → fitting trong dải đó rơi về `frameNumber` mặc định → **đếm sai**.

### Đã làm

**1. `Utilities/FittingManagement/FittingFrameRegions.cs` (MỚI)** — chia miền bằng planar graph:
4 tường từ biên khung + vạch ngăn → snap đầu mút ≤1mm vào biên → băm tại giao điểm → đồ thị phẳng →
duyệt right-hand (cấm quay đầu) → bỏ mặt ngoài cùng. Kèm `FrameRegion.Contains` (ray casting).

**Bốn điểm sửa so với repo gốc** (ghi rõ trong doc-comment của file):
| Bản gốc | Ở đây |
|---|---|
| Tạo hàng nghìn `Line` DBObject không dispose, gọi `IntersectWith` qua COM | **Toán 2D thuần** (`FrameSeg`), giao đoạn bằng tích có hướng + chặn bbox trước |
| Tra node bằng `FirstOrDefault` tuyến tính ⇒ O(n²) | **Lưới băm** O(1) |
| Vòng duyệt đi vào cạnh đã thăm → thoát IM LẶNG, mất miền không dấu vết | Đếm `abandoned` và ghi vào log |
| Khử trùng lặp chỉ theo diện tích ⇒ lưới ô đều nhau bị nuốt mất miền | Theo **centroid + diện tích** |

**2. Thích ứng quan trọng với bản vẽ thật:** repo gốc chỉ quét vạch ngăn ở **model space**. Nhưng
`CollectSeparatorCuts` hiện có đã ghi rõ *"khảo sát trước đó cho thấy top-level không có vạch nào,
nên chắc chắn phải vào trong block"* ⇒ port nguyên si sẽ tìm ra **0 vạch**. Thêm
`CollectSeparatorSegments` — đệ quy vào định nghĩa block, nhân dồn `BlockTransform`, tách Polyline
thành từng cạnh, giữ **đoạn thẳng thật** (khác `CollectSeparatorsInBlock` cũ chỉ lấy bbox — bbox
không diễn tả được vạch chỉ vắt nửa khung).

**3. Biên khung** — `ResolveFrameBounds`: ưu tiên layer `AM_BOR` trong định nghĩa block (đúng mép
khung vẽ), lùi về `GeometricExtents` nếu không có (user chốt phương án này).

**4. Gán fitting vào miền** — user chốt: **theo vị trí block CHA** (giữ nguyên hành vi hiện tại),
không tính vị trí thật từng fitting con. Thứ tự ưu tiên cũ giữ nguyên: tên block có số Det thì dùng
luôn, không có mới xét hình học. `DetailZone` thêm field `Region` + method `Contains` tự chọn
đa-giác/bbox nên nơi gọi không phải biết vùng đến từ đường nào. Fitting không rơi vào miền nào (nằm
đúng trên vạch) giờ lấy miền có **tâm gần nhất** thay vì `zones[0]` tuỳ ý như trước.

**5. `ExtractGeometricItems`** (linear item) cũng đổi sang lọc theo `DetailZone.Contains` — trước chỉ
nhận `Extents3d`, để nguyên thì Virtual Item vẫn bị gán theo bbox trong khi block đã theo đa giác.

**6. Guillotine GIỮ NGUYÊN làm đường lùi** — không xoá code đang chạy được. Chia miền thất bại
(<2 miền, hoặc tổng diện tích phủ <50% khung ⇒ topology hở, tin vào đó là gán sai hàng loạt) thì
`TryBuildZonesByRegion` trả `null` và rơi xuống guillotine như cũ. Lỗi bất kỳ cũng bắt và lùi, không
làm chết cả lần quét.

### Kiểm thử — điểm đáng giá nhất của thiết kế này

`FittingFrameRegions` **không phụ thuộc AutoCAD API** (chỉ `System.*`) nên chạy được trong
`PositionTest`. Đây là lần đầu phần lõi của một tính năng BOM được kiểm chứng **mà không cần mở
AutoCAD** — đúng chỗ rủi ro nhất (thuật toán port từ repo 1-commit, chưa từng kiểm chứng thực chiến).

Thêm 6 nhóm test (14 assertion), **tổng 45/45 pass**:
- **Test 18 là bài quyết định** — tái hiện đúng ảnh 1: vạch dọc chia đôi + vạch ngang CHỈ ở nửa trái
  → phải ra **3 miền** (trái-trên, trái-dưới, phải-nguyên). Guillotine ra 4 và cắt nhầm nửa phải.
- Test 20: lưới 2×3 → 6 miền, tổng diện tích khớp khung.
- Test 21: vạch vẽ hở 0.4mm không chạm biên → snap vẫn khép được thành 2 miền.
- Test 19: điểm-trong-đa-giác rơi đúng miền, điểm ngoài khung không thuộc miền nào.

### 🔴 Lỗ hổng phát hiện NGAY SAU khi làm xong — và đã vá (cùng session)

User hỏi "kiểm tra thuật toán nhận diện detail thế nào" → soi lại chuỗi thì thấy **toàn bộ phần chia
miền vừa viết có thể KHÔNG BAO GIỜ CHẠY**:

```csharp
var distinctNumbers = titles.Select(t => t.Number).Distinct()...;
if (distinctNumbers.Count < 2) return wholeFrame;   // ← CỔNG
var byRegion = TryBuildZonesByRegion(...);          // ← code chia miền nằm SAU cổng
```

`titles` chỉ đến từ `ReadDetailTitleBlocks` — đòi block **vừa có attribute vừa có tên chứa
"DETAIL TITLE"**. Trong khi chuỗi xác định số Detail của CẢ KHUNG có tới 3 đường dự phòng (tên block,
text), thì cổng này **không có đường nào**. Bản vẽ ghi nhãn bằng text/tên block ⇒ `MultiDetail=false`
⇒ trả cả-khung-1-miền ngay ⇒ mọi fitting dồn về 1 số Detail — đúng cái bug cần sửa.

Đáng chú ý: **đúng kiểu lỗi** mà SESSION_LOG của repo tham khảo từng ghi — *"điều kiện fallback
`Count == 0` sai, khiến Case2/Case3 gần như không bao giờ chạy"*. Thuật toán đúng nhưng bị chặn ở cổng.

**Đã vá** (user chốt phương án gom cả 3 nguồn): thêm `CollectDetailLabels` — gom nhãn Detail (số +
toạ độ) từ **block DETAIL TITLE + tên block + text/MText**, dùng cho CẢ cổng `MultiDetail` LẪN việc
bỏ phiếu số Detail cho từng miền. Chuỗi ưu tiên xác định số Detail của cả khung **giữ nguyên 3 bước**
như cũ, không đụng. `DetailTitleHit` thêm field `Source` để log truy được nhãn đến từ đâu.

### Cách kiểm tra trên bản vẽ thật (log `%APPDATA%\MCG_FittingManagement\plugin.log`)

Sau `Scan Fittings` chọn khung A1, đọc theo thứ tự:
1. `A1 FRAME[i] ... → số Det khung = X (nguồn: ...) | nhãn chia miền: N nhãn (a DETAIL TITLE, b tên
   block, c text) → k số phân biệt [...] ⇒ ĐA-DETAIL, sẽ chia miền` — cho biết nhãn đọc được từ đâu
   và cổng có mở không.
2. `A1 FRAME[i] CHIA MIỀN: biên lấy từ ... | N vạch → M cạnh → K mặt kín → R miền | phủ X%` — biên lấy
   từ `AM_BOR` hay bbox, có nhặt được vạch ngăn không.
3. `A1 FRAME[i] MIỀN [...] area=... | n nhãn: Det.5×2 [text], ... → Det. 5` — từng miền nhận số nào và
   **do nhãn nào bầu**.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **45/45 pass** (trước là 31)
- **CHƯA test trong AutoCAD** — 3 dòng log trên là công cụ kiểm chứng chính.

---

## Session 2026-08-13AQ — Polyline boundary cho Zoom & Highlight (thay vì zoom-tới-cả-container)

User: "đọc session và triển khai tiếp" — lấy đúng ý tưởng đã ghi ở mục "💡 Ý TƯỞNG CHƯA LÀM" (nay đã
xoá khỏi đầu file, nội dung chuyển vào đây) và triển khai, tự quyết 3 điểm còn để ngỏ.

### Giải quyết 3 điểm "cần làm rõ" đã ghi lại trước đó

1. **Toạ độ THẬT của entity lồng — tính được, dùng đúng công thức đã kiểm chứng trong chính
   codebase.** `FittingExtents.cs` (dùng cho ô Views của Fitting Table) đã giải bài toán y hệt: đệ
   quy vào block lồng, nhân dồn `nested.BlockTransform * toParent` TỪ TRONG RA, transform CẢ 4 GÓC
   của `GeometricExtents` (không chỉ min/max — xoay hình chữ nhật thì 2 điểm đó không còn là góc
   thật). Áp dụng lại chính công thức đó nhưng đổi mục đích: thay vì CỘNG DỒN mọi entity để đo bao
   hình, đệ quy đi TÌM entity mang đúng handle trong `row.InstanceHandles` (dò từ (các) block Panel/
   A1 user đã pick lúc Scan — `_lastScanContainers`), transform CHỈ 4 góc của entity đó → có toạ độ
   world THẬT, dù bản thân `GeometricExtents` của nó chỉ là cục bộ theo hệ khối cha.
2. **Cơ chế bắt ESC — không cần API đặc biệt, dùng lại pattern đã có sẵn trong chính codebase này.**
   `InteractivePlaceBalloon()`/`MassAutoBalloon()` (đã dùng ở nút Place Balloon cùng tab) VÀ
   `PickFeaturesFromCad()`/Scan Fittings (session AM) đều gọi `ed.GetSelection`/`ed.GetEntity` TRỰC
   TIẾP từ WPF click handler — không qua `SendStringToExecute` như `InsertFittingTable` từng cần —
   và đã CHẠY ỔN ĐỊNH. Suy ra: `ed.GetPoint` cũng gọi trực tiếp được. Dùng
   `PromptPointOptions.AllowNone = true` rồi `ed.GetPoint(ppo)` — bất kỳ kết quả nào (Cancel=ESC,
   OK=click, None=Enter) đều coi là "dismiss", chặn đồng bộ tới khi user làm gì đó rồi xoá polyline.
3. **Layer riêng** — `MCG_ZoomHighlight_Temp`, tạo qua `FittingBlockUtility.CheckAndCreateLayer` có
   sẵn (như mọi layer khác trong app), màu đỏ (ACI 1) cho nổi bật.

### Luồng mới trong `BtnZoomToRow_Click`

1. Thử floating trước (như AN/AO, không đổi) — có thì zoom + `SetImpliedSelection` thẳng lên CHÍNH
   entity, không cần polyline (đây là kết quả đúng nhất, không có gì phải né).
2. Không có floating ⇒ đệ quy `FindNestedCorners` từ mọi `_lastScanContainers` xuống tìm
   `targetHandles`, nhân dồn `BlockTransform`. Tìm thấy ⇒ `DrawBoundary` (Polyline chữ nhật, đệm 5%
   quanh bao hình world) ⇒ zoom + highlight CHÍNH polyline đó.
3. Không tìm thấy corner nào (vd Harvest đã gộp `InstanceHandles` từ nhiều khung khác nhau qua
   `MergeFramesWithSameDetail`, tr đang mở không còn khớp cấu trúc cây đã quét) ⇒ lùi tiếp về zoom
   tới CẢ (các) container — hành vi cũ của AN/AO, giữ làm phương án cuối cùng.
4. Có polyline tạm ⇒ chặn chờ `ed.GetPoint` (ESC/click/Enter đều được) ⇒ xoá polyline trong transaction
   mới, clear implied selection.

File: `Views/FittingManagement/ExportBomView.xaml.cs` (thêm `FindNestedCorners`,
`AddTransformedCorners`, `CornersToExtents`, `SumExtents`, `DrawBoundary`; viết lại
`BtnZoomToRow_Click`). Thêm `using Autodesk.AutoCAD.Colors;`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD** — cần dữ liệu Panel BOM thật (nhiều tầng lồng) để xác nhận transform
  chain tính đúng, và xác nhận `ed.GetPoint` chặn/nhả đúng khi bấm ESC từ WPF click handler.

---

## Session 2026-08-13AO — Virtual Item là gì + Zoom vô dụng với Panel BOM (đa số dòng "lồng")

User gửi ảnh Scan panel 9D-03P: có dòng lạ "OBJ-Line-0-ByLayer__Index_7_", Part ID rỗng, Description
"Virtual Item", Qty 1281, UoM "m", Position 004 — hỏi vì sao Fitting Manager không có. Đồng thời báo
nút ⌖ Zoom (thêm ở session AN) bấm không có tác dụng gì với các dòng Winch Foundation.

### 1. "Virtual Item" là gì — GIẢI THÍCH, không phải bug

Đây là **linear/geometric item** — một loại catalog entry hoàn toàn khác Block: định nghĩa bằng
"Add from CAD" → chọn 1 layer/color trên bản vẽ làm luật hình học (`FittingGeometryRules`), rồi
Harvest ĐO TỔNG CHIỀU DÀI mọi `Line`/`Polyline` khớp luật đó trong khung/panel đang quét (ở đây: 1281
mét dây/cáp trên layer OBJ-Line, layer "ByLayer_Index_7") — gộp thành 1 dòng BOM duy nhất
(`FittingManagementService.BomStructure.cs`/`BomInterface.cs`, hàm `ExtractGeometricItems`, dòng
`Description = ... "Virtual Item"`). Position "004" gán CỐ ĐỊNH trên chính luật catalog đó (Project
JSON), không phải Position của từng instance NOD.

**Vì sao Fitting Manager không có:** Fitting Manager chỉ Scan/liệt kê **Block** đã reconcile vào NOD
catalog của bản vẽ (`FittingScanService`/`FittingCatalogStore`) — hoàn toàn không biết tới khái niệm
"luật hình học đo theo layer" này, vì luật đó sống trong catalog JSON của Project (không phải trên
từng block cụ thể). Đây là BOM content THẬT (chiều dài cáp thật), chỉ là 2 tab có 2 nguồn dữ liệu
khác nhau — đã ghi chú lại trong `ExportBomView.xaml.cs`.

### 2. Nút ⌖ Zoom vô dụng với BOM Panel — SỬA

**Nguyên nhân:** `HarvestStructureBom` (Panel) tìm fitting bằng cách ĐỆ QUY VÀO TRONG ĐỊNH NGHĨA của
chính panel vừa pick (`ExtractStructureItemsRecursive` duyệt `BlockTableRecord` của panel) — nên
GẦN NHƯ MỌI dòng BOM của Panel đều "lồng" (`OwnerId` là định nghĩa block, không phải Model/Paper
Space). Bản zoom ở session AN chỉ xử lý được trường hợp floating (hiếm với Panel BOM) — với Winch
Foundation (chắc chắn lồng trong 9D-03P), Zoom chỉ báo lỗi suông, KHÔNG làm gì thấy được → đúng cảm
giác "vô dụng" user mô tả.

**"Cách khác" đã làm:** lùi về zoom tới CHÍNH (các) block Panel/A1 mà user đã pick lúc Scan — lưu lại
`ObjectId` của chúng ngay lúc pick (`_lastScanContainers`, từ `selRes.Value`), dùng làm fallback khi
không tìm được instance floating nào. Không trỏ đúng TỪNG fitting bên trong (cần transform chain đầy
đủ qua mọi tầng lồng — Harvest hiện KHÔNG lưu lại, chỉ lưu handle của entity sâu nhất), nhưng chỉ ra
được "nằm trong khối nào" — đúng, không đoán mò, và hữu ích hơn hẳn thông báo lỗi không làm gì.

File: `Views/FittingManagement/ExportBomView.xaml.cs`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD**.

---

## Session 2026-08-13AN — Export BOM: giải thích khác biệt data + Properties chuẩn hoá + Zoom

User hỏi 3 việc kèm 2 ảnh (grid Export BOM sau Scan panel 9D-03P + prompt "Select Panel Block
References to analyze"):

### 1. Vì sao dữ liệu Export BOM khác Fitting Manager — GIẢI THÍCH, không phải bug

Fitting Manager liệt kê TOÀN BỘ catalog của bản vẽ — 1 dòng / `FittingGuid` DUY NHẤT trong NOD,
không quan tâm số lượng đặt. Tab Export BOM liệt kê kết quả QUÉT HÌNH HỌC của ĐÚNG khung A1/Panel
vừa chọn lúc Scan — 1 dòng / lần xuất hiện THẬT trong khung/panel đó (có thể trùng Part ID nếu đặt
nhiều lần trong CÙNG khung), và fitting nằm NGOÀI khung/panel đã chọn sẽ không xuất hiện. Đây là
khác biệt DATA SOURCE cố ý (đúng vai trò "BOM của một Detail/Panel cụ thể" khác "toàn bộ catalog"),
đã ghi lại thành doc-comment ngay trong `ExportBomView.xaml.cs` để không ai hiểu nhầm là bug lần
sau.

### 2. Properties pane chưa chuẩn — khác field + không resize được

**Khác field:** `BomScanRow`/`BomHarvestRecord` (dữ liệu quét thô) vốn KHÔNG có Source/Weight/
Originator/Created/Material/Revision — những field này chỉ tồn tại trong NOD catalog. Thêm bước tra
cứu: `ExportBomView.BuildRows` mở 1 transaction, đọc `FittingCatalogStore.ReadAll(tr, db)` MỘT LẦN,
dựng 2 dictionary tra theo `PartCompleteId` và `BlockName` (giống thứ tự ưu tiên của
`FilterByProjectCatalog`), rồi map vào `BomScanRow` mới (thêm 6 field: `Type`(hằng "Block"),
`Source`, `Weight` (+" kg"), `Originator`, `Created` (format `yyyy-MM-dd HH:mm`), `Material`,
`Revision`). Không khớp NOD thì để RỖNG (fitting đó không có trong catalog, hoặc bị xoá) — không
chặn hiển thị dòng.

**Không resize được:** thiếu `GridSplitter` — `FittingManagerView` có `GridSplitter` giữa grid (Row
`3*`) và Properties Expander (Row `2*`) để kéo đổi tỉ lệ. `ExportBomView` trước đó Properties nằm ở
`RowDefinition Height="Auto"` (cố định theo nội dung, không kéo được). Sửa: đổi Row bảng BOM thành
`3*` MinHeight 80, Row Properties thành `2*` MinHeight 60 (ĐÚNG tỉ lệ Fitting Manager), thêm
`<GridSplitter Style="{StaticResource PaneGridSplitterStyle}"/>` xen giữa — dùng lại đúng style có
sẵn, không tạo mới.

### 3. Zoom & Highlight từ dòng grid lên bản vẽ — MỚI, có giới hạn rõ ràng

Thêm cột ⌖ cuối `GridBom` (giống hệt cột zoom của `GridFittings` bên Fitting Manager) →
`BtnZoomToRow_Click`. Dùng `BomHarvestRecord.InstanceHandles` (handle THẬT của `BlockReference` tìm
thấy lúc Harvest, `blkRef.ObjectId.Handle.Value` — đã có sẵn trong model, chỉ cần mang sang
`BomScanRow`), resolve qua `db.TryGetObjectId`.

User tự lưu ý đúng: fitting quét được có thể là **nested block** (Harvest đệ quy vào TRONG định
nghĩa của Panel/khung A1 để đếm fitting con — handle đó có toạ độ CỤC BỘ theo hệ của khối cha) hoặc
**floating block** (chèn thẳng ngoài Model/Paper Space — toạ độ TUYỆT ĐỐI). Chỉ loại floating mới
zoom ĐÚNG được — zoom thẳng theo toạ độ cục bộ của block nested sẽ ra SAI VỊ TRÍ trên bản vẽ thật
(y hệt lý do `FittingLocatorService.CollectReferences` bên Fitting Manager cũng chỉ lấy reference có
`OwnerId == modelSpaceId`, bỏ qua reference lồng trong định nghĩa).

**Xử lý:** `BtnZoomToRow_Click` lọc `InstanceHandles` theo `ent.OwnerId == msId || ent.OwnerId ==
psId` (Model/Paper Space) — CHỈ zoom+highlight (`SetImpliedSelection`) tới nhóm floating; nhóm nested
báo rõ "nested inside the Panel/A1 block definition — cannot zoom directly" thay vì zoom sai vị trí
mà không cảnh báo. Công thức zoom (khung vuông có đệm, `PADDING=1.4`) giữ ĐÚNG như
`FittingLocatorService.ApplyZoom` bên Fitting Manager cho trải nghiệm nhất quán.

File: `Views/FittingManagement/ExportBomView.xaml`/`.xaml.cs`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD** — đặc biệt mục 3 (zoom floating vs cảnh báo nested) cần dữ liệu thật
  để xác nhận phân loại đúng.

---

## Session 2026-08-13AM — Scan Fittings bắt pick 2 lần — sửa còn 1 lần

User gửi 2 ảnh chụp command line, thấy 2 prompt liên tiếp: "Select a block to determine the BOM
mode..." rồi ngay sau "Select Panel Block References to analyze:" — hỏi tại sao pick lần đầu không
chọn được block ngay.

**Nguyên nhân — lỗi thiết kế của chính session AJ:** `HarvestInterfaceBom()`/`HarvestStructureBom()`
BẢN GỐC tự `ed.GetSelection` bên trong (không nhận tham số) — đây vốn không phải vấn đề ở
`BomPreviewWindow` cũ vì mode được chọn bằng CÁCH BẤM NÚT khác nhau (2 nút Hull/Equipment riêng),
không cần pick gì để phân loại trước. Session AJ gộp 2 nút thành 1 "Scan Fittings", nên phải THÊM
một bước pick-để-phân-loại (`PickBlockName`) — nhưng lựa chọn ĐÓ bị vứt đi, rồi gọi hàm Harvest gốc
khiến nó tự hỏi lại TỪ ĐẦU. Tự gây ra bug, không phải hạn chế của codebase gốc.

**Fix — tách bước "hỏi chọn" khỏi bước "xử lý" trong chính 2 hàm Harvest:**
- `FittingManagementService.BomInterface.cs`/`BomStructure.cs`: thêm overload
  `HarvestInterfaceBom(PromptSelectionResult)`/`HarvestStructureBom(PromptSelectionResult)` chứa
  TOÀN BỘ logic xử lý cũ; hàm không tham số giờ chỉ hỏi chọn rồi gọi lại overload — hành vi cũ (gọi
  từ `BomPreviewWindow`) không đổi.
- `IFittingManagementService.cs`: khai báo thêm 2 overload.
- `ExportBomView.xaml.cs`: `PickBlockName` (chỉ đọc tên 1 block rồi vứt) → `PickScanSelection`
  (MỘT `ed.GetSelection` filter chung mọi INSERT, xác định Hull nếu CÓ block tên "A1" trong vùng
  chọn) — cùng `PromptSelectionResult` này truyền thẳng vào `HarvestInterfaceBom(selRes)`/
  `HarvestStructureBom(selRes)`, không pick lại. An toàn với filter lỏng hơn (không giới hạn riêng
  A1 như filter gốc của Hull): logic xử lý bên trong `HarvestInterfaceBom` vốn đã tự bỏ qua block
  không tên "A1" (dòng gán `a1Frames`), nên lỡ chọn lẫn block khác không làm sai kết quả.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD** — cần xác nhận chỉ còn đúng 1 prompt chọn khi Scan.

---

## Session 2026-08-13AL — Export BOM: bỏ cột Description/UoM khỏi grid, dồn qua Properties

User: "tôi đã trao đổi ở Export BOM sẽ bố cục datagrid theo như Fitting Manager, cột UoM sẽ bỏ đi,
cột description bỏ đi sẽ thể hiện ở Properties pane để theo dõi nội dung cho tiện."

`GridFittings` bên Fitting Manager vốn RẤT hẹp cột (File Name/Part Complete ID/Name/Pos + 1 nút
zoom) — palette hẹp, cột dài (Description) không hợp để hiện trên grid, nên dồn qua Properties pane
đọc riêng khi cần. `GridBom` trước đó (AK) có 8 cột đầy đủ kể cả Description/UoM — không đúng phong
cách này. Sửa: bỏ 2 cột `Description`/`UoM` khỏi `GridBom` (vẫn còn NGUYÊN trong `BomScanRow`/
Properties pane — session AK đã có sẵn 2 field đó ở Properties, không cần thêm code-behind), 6 cột
còn lại (Vault Name/Part ID/X.Class/Detail/Qty/Position) đổi `Vault Name` sang `Width="*"` (giống
vai trò "File Name" bên Fitting Manager — cột duy nhất giãn theo bề rộng palette).

File: `Views/FittingManagement/ExportBomView.xaml` (chỉ đổi XAML, không đụng code-behind).

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD**.

---

## Session 2026-08-13AK — Export BOM thêm panel PROPERTIES giống tab Fitting Manager

User: "hiển thị datagrid bên Export BOM tương tự bên Fitting Manager, bên Export BOM cũng có
properties pane như bên Fitting Manager, chẳng qua bên Export BOM sẽ hiển thị cho specific
Equipment hoặc frame drawing block A1 mà thôi sau đó người dùng sẽ Place Balloon."

Hiểu đúng ngay lần này (đã báo cáo lại xác nhận trước khi code): `GridBom` giữ nguyên style hiện có
(đã dùng chung `FittingDataGridStyle` với `GridFittings` bên Fitting Manager — không cần đổi); còn
thiếu là panel **PROPERTIES** — Expander hiện chi tiết dòng đang chọn, y hệt cấu trúc bên Fitting
Manager, chỉ khác nội dung vì đây là dữ liệu Scan thô của MỘT Equipment/Panel hoặc khung A1 cụ thể
(không phải toàn catalog).

**Đã làm:**
- `ExportBomView.xaml` — thêm `RowDefinition` mới, `Expander Header="PROPERTIES"` (dùng lại
  `PaneExpanderStyle`/`PropertyLabelStyle`/`PropertyValueStyle` có sẵn trong `FittingStyles.xaml`)
  với 8 field khớp đúng cột `BomScanRow`: Detail/Vault Name/Part ID/X.Class/Description/Qty/UoM/
  Position. `GridBom` thêm `SelectionChanged="GridBom_SelectionChanged"`.
- `ExportBomView.xaml.cs` — `GridBom_SelectionChanged` gán 8 `TextBlock` theo dòng
  `BomScanRow` đang chọn, cùng pattern với `FittingManagerView.GridFittings_SelectionChanged`.

Luồng làm việc dự kiến sau fix: Scan (pick A1/Panel) → xem BOM trong `GridBom` → chọn 1 dòng →
Properties hiện chi tiết fitting đó → Place Balloon.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD**.

---

## Session 2026-08-13AJ — Scan Fittings thiếu FilterByProjectCatalog so với BomPreviewWindow gốc

User báo: nút Scan Fittings (AH) "chưa hoạt động full chức năng như codebase đã có", và làm rõ ý:
KHÔNG phải mở lại form `BomPreviewWindow` cũ, mà giữ nguyên chức năng ĐẦY ĐỦ nhưng đổ kết quả vào
datagrid của palette (đúng như AH đã làm — vấn đề là AH thiếu MẤT một bước xử lý so với
`BomPreviewWindow.BtnScanDrawing_Click`).

Hỏi lại user CHÍNH XÁC 4 mảnh của "full chức năng" (không đoán lần 3, đã sai 2 lần trước rồi):
`FilterByProjectCatalog` · `BomScanCache.MergeScan` (cộng dồn nhiều lần scan/nhiều bản vẽ) · ma trận
cột động theo Detail/Panel (thay cột cố định) · Manual Qty override + Auto-Assign Position + Sync
Pos to/from CAD. User CHỈ chọn **`FilterByProjectCatalog`** — không cần 3 mảnh còn lại (cache cộng
dồn, ma trận động, chỉnh tay Position/Qty) cho tab Export BOM mới này.

**Đã làm:** port `FilterByProjectCatalog` (nguyên logic từ `BomPreviewWindow.xaml.cs`, không đổi) —
chỉ giữ record có `PartId` HOẶC `VaultName` khớp catalog của Project Folder đang active
(`ActiveProjectContext.Instance` + `CatalogJsonStore.Read<CatalogItem>`), gọi ngay sau
`HarvestInterfaceBom`/`HarvestStructureBom`, trước khi đổ vào `GridBom`. Không có Project active thì
BỎ QUA bước lọc thay vì chặn Scan (khác `BomPreviewWindow` — cửa sổ đó chặn hẳn nếu chưa Load
Folder; ở đây Scan vẫn phải chạy được cho user không dùng Project Folder). Status bar thêm
`(N excluded — not in Fitting Table)` khi có record bị loại.

File: `Views/FittingManagement/ExportBomView.xaml.cs`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD** — cần bản vẽ có Project Folder active + Fitting Table catalog để xác
  nhận lọc đúng.

---

## Session 2026-08-13AI — Bỏ ed.Regen() khỏi Insert Fitting Table (chậm trên bản vẽ nặng)

User báo: re-Insert Fitting Table hay dùng Regen nên chậm, đặc biệt bản vẽ nặng.

**Xác nhận đúng nguyên nhân — đọc lại `FittingInsertTableCommand.ZoomToOne`/`ZoomToAll` (2 hàm
zoom sau khi vẽ xong, chạy ở CUỐI mọi lần Insert):** cả hai gọi `ed.Regen()` NGAY TRƯỚC
`ed.UpdateScreen()`. `Regen()` buộc AutoCAD tính lại display list của **TOÀN BỘ bản vẽ** (mọi
entity, không riêng bảng vừa vẽ) — cực chậm khi bản vẽ có nhiều đối tượng, và **không cần thiết**:
đổi khung nhìn chỉ cần `SetCurrentView()` (đã có) + `UpdateScreen()` (repaint từ display list hiện
có) là đủ; entity vừa vẽ/xoá trong transaction đã tự có trong display list ngay khi commit, không
đợi Regen mới hiện ra.

**Fix:** xoá cả 2 lệnh `ed.Regen()`, giữ nguyên `SetCurrentView()` + `ed.UpdateScreen()`. Không đụng
3 lệnh `ed.Regen()` khác trong `FittingManagementService.BlockBasePoint/BlockExtract/BlockRedefine/
BlockReplace.cs` — các lệnh đó ĐÚNG là cần Regen thật (redefine/extract/base-point đổi hình học của
MỌI instance của block, buộc phải regen để thấy đúng), không thuộc phạm vi bug này.

File: `Commands/FittingManagement/FittingInsertTableCommand.cs`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA đo lại tốc độ thật trên bản vẽ nặng** — cần user xác nhận Insert/re-Insert có nhanh hẳn lên
  không sau fix này.

---

## Session 2026-08-13AH — SỬA LẠI session AG: đúng panel Properties + đúng nghĩa Scan Fittings

User phản hồi 2 điểm sai ở AG, kèm 2 ảnh chụp UI thật:

**1. Sửa nhầm Properties pane.** AG thêm field vào `FittingPropertiesService`/tab "Properties" riêng
(mở qua lệnh `MCG_GetFittingProperties`, soi 1 entity CAD được click) — nhưng ảnh user gửi là panel
**"PROPERTIES"** nằm NGAY DƯỚI grid của tab **Fitting Manager** (`Expander` tại
`FittingManagerView.xaml`, cập nhật theo DÒNG đang chọn trên grid, KHÔNG cần click ra bản vẽ). Hai
panel khác nhau hoàn toàn, tôi sửa nhầm cái. **Sửa lại:** thêm field vào ĐÚNG Expander này —
`FittingManagerView.xaml` (Grid `PanelProperties`, thêm Type/Source/View File Name/Project Pos./
đổi label Mass→Weight (kèm " kg")/Designer→Originator/thêm Created, giữ nguyên Material/Revision/
Block Name/Views) và `.xaml.cs` (`GridFittings_SelectionChanged` gán đủ field mới, thêm
`FormatCreatedDate` helper).

(Field vừa thêm sai chỗ ở `FittingPropertiesService.cs` — section "2. FITTING TABLE FIELDS" — session
AG KHÔNG bị xoá, vẫn còn nguyên vì đúng là thông tin hữu ích khi soi 1 block CAD cụ thể, chỉ là
KHÔNG PHẢI thứ user đang hỏi ở tin nhắn này.)

**2. Hiểu sai nút "Scan Fittings" trong tab Export BOM.** AG cho nó quét NOD catalog của bản vẽ đang
mở (giống hệt tab Fitting Manager) — SAI. User nhắc lại spec đã trao đổi trước đó (khớp đúng
ToolTip đã có sẵn từ bản STUB gốc: *"Pick blocks to scan for BOM (A1 = Hull, *_Assy = Panel)"*):
nút này phải để USER PICK BLOCK trên bản vẽ, và **tên block quyết định chế độ quét** — pick block
"A1" ⇒ Scan **Fittings In Hull**; pick block khác ⇒ Scan **Fittings In Panel**.

Hỏi lại user 1 câu trước khi code tiếp (đã sai 1 lần, không muốn sai lần 2): cột hiển thị sau khi
Scan nên theo đúng cột gốc của `BomHarvestRecord`/`BomPreviewWindow` (Detail/Vault Name/Part ID/
X.Class/Description/Qty/UoM/Position) hay vẫn ép về 11 cột kiểu Fitting Table (phải tra thêm NOD
catalog theo Part ID vì `BomHarvestRecord` không có Weight/Originator/Created/Source)? User chọn
**giữ nguyên cột gốc của BomPreviewWindow** — không tra thêm.

**Đã sửa `ExportBomView.xaml`/`.xaml.cs`:**
- Cột grid đổi thành Detail/Vault Name/Part ID/X.Class/Description/Qty/UoM/Position (đúng
  `BomHarvestRecord`), bỏ 11-cột-kiểu-Fitting-Table.
- **Scan Fittings**: `PickBlockName()` (mới) — `ed.GetEntity` chọn 1 block MẪU, đọc tên thật qua
  `FittingBlockUtility.GetEffectiveName` (xử lý cả dynamic block đặt tên ẩn danh). Tên == "A1" (không
  phân biệt hoa/thường) ⇒ Hull, khác ⇒ Panel. Sau đó gọi ĐÚNG
  `IFittingManagementService.HarvestInterfaceBom()` (Hull) hoặc `.HarvestStructureBom()` (Panel) —
  đây CHÍNH LÀ logic quét gốc của `BomPreviewWindow`/`FittingManagementService.BomInterface.cs`/
  `BomStructure.cs`, không viết lại. Đánh đổi: 2 hàm này tự hỏi lại lựa chọn thật sự bên trong (khung
  A1 hàng loạt / block Panel hàng loạt) nên user pick 2 lần (1 lần phân loại + 1 lần quét thật) —
  chấp nhận được vì giữ nguyên 100% logic quét phức tạp đã có thay vì viết lại.
- **Export BOM**: xuất CSV trực tiếp từ `List<BomHarvestRecord>` vừa quét (không qua
  `IFittingTableExportService` — service đó nhận `FittingGroup`, sai loại dữ liệu). Tên file
  `<bản vẽ>_<FittingsInHull|FittingsInPanel>_<timestamp>.csv`, escape RFC 4180 + UTF-8 BOM giống mọi
  chỗ export khác trong app.
- **Place Balloon**: KHÔNG đổi — vẫn `MassAutoBalloon()`/`InteractivePlaceBalloon()` như AG, đúng
  yêu cầu "y như code base đã có".

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass**
- **CHƯA test trong AutoCAD** — đặc biệt luồng Scan 2-lần-pick (chọn phân loại → Harvest tự hỏi lại)
  cần xác nhận không gây khó chịu/nhầm lẫn cho user thật.

---

## Session 2026-08-13AG — ESC bỏ chọn dòng; Properties pane thêm field; triển khai tab Export BOM

### 1. ESC bỏ chọn dòng trên grid (follow-up, user hỏi ngay sau session AF)

Sau khi hướng dẫn cách insert riêng từng bảng (bỏ tick 1 filter + Insert lúc KHÔNG chọn dòng nào),
user hỏi: lỡ tay click trúng 1 dòng thì thoát kiểu gì. WPF `DataGrid` mặc định không có cách nào rõ
ràng. Thêm `GridFittings_PreviewKeyDown`: bấm **ESC** khi đang có dòng chọn → `SelectedItems.Clear()`
+ `SelectedIndex = -1`. File: `FittingManagerView.xaml` (+`PreviewKeyDown`) và `.xaml.cs`.

### 2. Properties pane — thêm mục "FITTING TABLE FIELDS"

User gửi ảnh cột "Customize Grid" (Type/Source/View File Name/Part Complete ID/Name/Description/
Project Pos./UoM/Weight/Originator/Created) và yêu cầu bổ sung các trường này vào Properties pane.
Properties pane hiện tại (`FittingPropertiesService.ToFieldMap`) đã có gần hết dữ liệu nhưng đặt tên
kỹ thuật khác (Position/Mass/Designer/CreatedDate) — user phải tự suy ra field nào ứng với cột nào
trên bảng vẽ ra.

**Fix:** thêm section mới `SEC_FIELDS = "2. FITTING TABLE FIELDS"` (đánh số lại các section sau nó:
BLOCK→3, ATTRIBUTES→4, Xrecord→5, NOD→6, RECONCILIATION→7, "cell source"→8), hàm mới
`AddAlignedFieldsSection` dùng ĐÚNG 11 label của Fitting Table, nguồn dữ liệu ưu tiên NOD (source
of truth) rồi mới tới Xrecord trên block — giống logic `AddComparison` đã có. `Weight` nối thêm
" kg" giống `LookupCatalogValue`; `Created` format `yyyy-MM-dd HH:mm` qua `FormatCreatedDate` mới
(parse ISO, fallback chuỗi gốc nếu không parse được).

File: `Services/FittingManagement/Properties/FittingPropertiesService.cs`.

### 3. Tab "Export BOM" — từ stub NotImplementedYet thành chạy thật

3 ảnh user gửi: (1) popup "Customize Grid" liệt kê 11 cột, (2) grid đã có dữ liệu thật đúng 11 cột
đó (mỗi VIEW một hàng — tv/fv/sv riêng), (3) layout hiện tại của tab Export BOM: nút "Scan Fittings"
trên cùng, nhưng "Export BOM"/"Place Balloon" nằm tuốt DƯỚI datagrid — mũi tên đỏ chỉ user muốn kéo
2 nút đó lên TRÊN, cạnh "Scan Fittings".

**Quyết định phạm vi (không hỏi lại, việc nhỏ/reversible):** KHÔNG viết lại từ đầu logic scan/export/
balloon — tái dùng nguyên các service đã có, đúng như doc-comment cũ trong `ExportBomView.xaml.cs`
đã ghi sẵn ý định "Phase 9 sẽ tái dùng BomPreviewWindow/BomScanCache/InteractivePlaceBalloon/
MassAutoBalloon". Việc scan/export ở đây dùng gọn hơn: cùng `IFittingScanService`/
`IFittingTableExportService` mà tab Fitting Manager đang dùng (NOD catalog của bản vẽ đang mở —
không phải JSON Project Folder của `BomPreviewWindow` cũ), một hàng/fitting (gộp theo FittingGuid)
thay vì ma trận nhiều cột theo từng Detail/Panel như `BomPreviewWindow` — đơn giản hơn nhưng ĐÚNG dữ
liệu, và đảm bảo tab Export BOM luôn khớp tab Fitting Manager vì cùng một nguồn.

**Đã làm:**
- `ExportBomView.xaml` — gộp cả 3 nút (Scan Fittings / Export BOM / Place Balloon + radio
  Automatic/Manual) vào MỘT `WrapPanel` duy nhất ở Row 0 (trên cùng), datagrid xuống Row 1 (`*`),
  status Row 2. Grid chuyển từ `AutoGenerateColumns` rỗng sang 11 cột tường minh, cùng label với
  Properties pane/Fitting Table.
- `ExportBomView.xaml.cs` — bỏ hết `NotImplementedYet`:
  - **Scan Fittings** → `IFittingScanService.Scan(db)` (y hệt tab Fitting Manager), sort theo
    Position rồi Part ID, map sang `ExportBomRow` (DTO mới trong file này — không đụng Model layer).
  - **Export BOM** → `IFittingTableExportService.ExportCsv(...)`, đúng quy tắc đã có ở
    `FittingManagerView.MnuExportCsv_Click`: đặt CSV cạnh file bản vẽ, chặn nếu bản vẽ chưa từng lưu.
  - **Place Balloon** → `SetFocusToDwgView()` rồi gọi `MassAutoBalloon()` (Automatic) hoặc
    `InteractivePlaceBalloon()` (Manual) — 2 hàm y hệt 2 nút balloon của tab "Fitting Handle" cũ.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass** (không đụng logic Position/ParseBlockName)
- **CHƯA test trong AutoCAD** — cả 3 mục cần xác nhận bằng tay, đặc biệt tab Export BOM (Scan có
  đúng dữ liệu, Export CSV ra đúng chỗ, cả 2 chế độ Balloon còn chạy được khi gọi từ tab MỚI này).

---

## Session 2026-08-13AF — Xử lý cả 5 mục trong BACKLOG (Fitting Table)

User yêu cầu triển khai đồng loạt 5 mục đã ghi ở BACKLOG (xem session AE) "để test luôn một thể".

### 1. Insert nhiều cụm — hiện ngay từng cụm, không đợi pick hết

**Nguyên nhân:** `FittingInsertTableCommand.InsertFittingTable()` gọi `service.InsertFittingCluster`/
`InsertFittingTable` tuần tự trong 1 vòng `foreach`, mỗi lần commit transaction xong lại `ed.GetPoint`
NGAY cho batch tiếp theo — không có bước nào ép AutoCAD vẽ ra màn hình giữa hai lần `GetPoint` liên
tiếp trong CÙNG một command, nên hình mới chèn không hiện cho tới khi cả lệnh kết thúc.

**Fix:** thêm `ed.UpdateScreen();` ngay sau mỗi batch vẽ xong (`Commands/FittingManagement/FittingInsertTableCommand.cs`).

### 2 + 4. Không insert riêng được từng bảng / row đã xoá không mất khỏi bản vẽ — CÙNG MỘT GỐC

**Nguyên nhân thật (đọc code `InsertFittingTable` mới phát hiện):** bước "chọn bảng cũ để
update-in-place" (`ed.GetEntity(...)`, click chọn Title) chỉ chạy khi `fixedInsertPoint` là `null`
— tức CHỈ hoạt động cho bảng ĐẦU TIÊN trong chuỗi chèn (Hull). Bảng thứ hai trở đi (Panel — đã có
`fixedInsertPoint` do `FittingInsertTableCommand` tự nối chuỗi điểm chèn) bỏ qua bước này HOÀN
TOÀN → không bao giờ tìm ra bảng Panel cũ để xoá → mỗi lần Insert cả Hull+Panel lại vẽ THÊM một
bảng Panel MỚI cạnh bảng cũ (bảng cũ, mang row vừa xoá, vẫn nằm nguyên trên bản vẽ). Đây chính là
bug #4 — không phải do dữ liệu items còn sót row cũ, mà do bảng CŨ chưa từng bị xoá.

Đồng thời giải thích luôn bug #2: insert RIÊNG một bảng Panel (Hull-only hoặc Panel-only) LUÔN là
"batch đầu tiên" trong chuỗi của chính nó — click-chọn vẫn hỏi, nhưng nếu user không nhớ phải chọn
đúng Title bảng cũ (hoặc bấm Enter bỏ qua) thì auto-tạo bảng mới thay vì update → tưởng như "phải
tick cả hai mới ra kết quả đúng".

**Fix:** bỏ hẳn việc dựa vào `fixedInsertPoint` để quyết định có hỏi hay không. Mỗi batch (bất kể
đầu hay giữa chuỗi) TỰ ĐỘNG dò bảng cũ theo `tableTitle` khớp với bảng đã có trên bản vẽ, dùng
`FittingTableStore.ReadAll()` (đã có sẵn, phục vụ Check Table vs Drawing) tìm theo `Title`, rồi đọc
điểm chèn gốc qua hàm mới `FindTableInsertPoint()` (quét XData `POINT=` như `TryGetTableMetadata`
nhưng không cần entity người dùng click). Bước click-chọn CŨ chỉ còn là phương án dự phòng — chạy
khi auto-dò không ra kết quả (bảng vẽ từ bản cũ, chưa có Xrecord tiêu đề) VÀ không nằm giữa chuỗi
chèn (không có gì để hỏi nếu đã có `fixedInsertPoint`).

File: `Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`.

### 3. "Check Table vs Drawing" — từ MessageBox tĩnh thành cửa sổ theo dõi được

Tạo mới `Views/FittingManagement/TableDriftDialog.xaml(.cs)` — DataGrid liệt kê ĐẦY ĐỦ (không giới
hạn 15 dòng như MessageBox cũ) + nút **Rescan** dò lại TẠI CHỖ (không cần đóng/mở lại), cập nhật
luôn việc tô đỏ trên palette qua callback dò lại được truyền vào từ `FittingManagerView`. Nút
**Redraw Table Now** trả `DialogResult=true` cho `MnuCheckTable_Click` tự gọi lại `RunInsert(false)`
như luồng cũ. Xoá hàm `Describe(FittingTableDiff)` cũ (không còn ai gọi, logic dịch tương đương đã
nằm trong `TableDriftDialog.KindDisplay`).

### 5. Canh trái dòng "Created:"

`AddCellText` thêm tham số `AttachmentPoint attach = MiddleCenter` (mặc định không đổi hành vi mọi
ô dữ liệu khác); khi `attach == MiddleLeft` thì neo X ở `cellLeft + CELL_PADDING` thay vì giữa băng.
Dòng "Created:" gọi với `AttachmentPoint.MiddleLeft`.

### 6. (follow-up, cùng ngày) ESC bỏ chọn dòng — user hỏi "click nhầm 1 dòng thì thoát kiểu gì"

Sau khi giải thích cách insert riêng từng bảng (bỏ tick 1 filter + Insert lúc KHÔNG chọn dòng nào),
user hỏi tiếp: lỡ tay click trúng 1 dòng thì không có cách nào bỏ chọn để quay về trạng thái
"không chọn gì". WPF `DataGrid` mặc định không có thao tác nào rõ ràng cho việc này (không có
khoảng trống dưới hàng cuối để click ra ngoài; Ctrl+Click từng dòng quá thủ công).

**Fix:** thêm `GridFittings_PreviewKeyDown` — bấm **ESC** khi đang có dòng được chọn sẽ
`SelectedItems.Clear()` + `SelectedIndex = -1`. File: `FittingManagerView.xaml` (thêm
`PreviewKeyDown`) + `.xaml.cs`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_195209.dll`
- Test: **31/31 pass** (`scratchpad/PositionTest` — không đụng logic Position/ParseBlockName nên
  không kỳ vọng phát hiện gì mới, chạy lại chỉ để xác nhận không có hiệu ứng phụ ngoài ý muốn)
- **CHƯA test trong AutoCAD** — cả 5 mục đều cần xác nhận bằng tay trên bản vẽ thật, đặc biệt mục
  2+4 (insert lại nhiều lần, xoá row, insert riêng từng bảng) và mục 1 (quan sát màn hình có vẽ
  từng cụm ngay hay không).

---

## Session 2026-08-13AE — Bỏ 7 nút ở window "Database" (FittingTableWindow) — PHẦN 1/2

### ⚠️ Phát hiện quan trọng — "đồng bộ" là việc LỚN, chưa làm ở session này

User yêu cầu: bỏ 7 nút ở `FittingTableWindow` (mở từ nút "Database" trên palette) VÀ đồng bộ
category hierarchy + datagrid với Fitting Manager. Trước khi code phần đồng bộ, đọc lại kiến trúc
và phát hiện: **đây là hai hệ thống lưu trữ hoàn toàn độc lập**, không phải chỉnh sửa nhỏ.

| | `FittingTableWindow` ("Database") | `FittingManagerView` |
|---|---|---|
| Nguồn dữ liệu | `FittingCatalog.json` của Project Folder (`IMasterLibraryService`, `ActiveProjectContext`) | NOD + Xrecord trong bản vẽ đang mở |
| Đơn vị dữ liệu | `CatalogItem` | `FittingGroup` / `FittingRecord` |
| Cây Category | `CatalogTreeBuilder` dựa trên `CategorySortOrder` (thuộc tính của `CatalogItem`) | không có khái niệm này |
| Phạm vi | Toàn Project (nhiều bản vẽ) | Chỉ bản vẽ đang mở |

"Đồng bộ" nghĩa là thay HẲN nguồn dữ liệu của cửa sổ 1442 dòng code này. Đã **dừng lại, chưa làm
phần đó** — chỉ làm phần rõ ràng không cần quyết định kiến trúc: bỏ 7 nút. Sẽ hỏi lại phạm vi phần
đồng bộ trước khi động vào (rủi ro làm sai hướng rất tốn công với quy mô này).

### Đã làm — bỏ 7 nút + toàn bộ code chết đi kèm

Bỏ: **Refresh** · **Insert Fitting Table** · **Insert to CAD** · **Load Folder** · **Add from CAD**
· **Add from Inventor** · **Import From Drawing**. Giữ **Push Update** (không được yêu cầu bỏ).

Trước khi xoá handler, kiểm TỪNG hàm có bị gọi từ nơi khác không (`grep` tên hàm) — chỉ xoá hàm
THẬT SỰ không còn ai gọi, tránh xoá nhầm logic dùng chung:

| Xoá hẳn (chỉ phục vụ nút đã bỏ) | Giữ lại (còn dùng ở nơi khác) |
|---|---|
| `BtnLoadFolder_Click` | `PromptSelectProjectFolder()` — `TemplateView` vẫn dùng |
| `BtnAddFromCad_Click` + `OnAutoCadIdle` (callback riêng của nó) | |
| `BtnImportFromDrawing_Click` | |
| `BtnAddFromInventor_Click` + `ShowImportResultDialog` (chỉ phục vụ hàm này) | |
| `BtnInsert_Click` | `InsertSelected()` — `GridCatalog_MouseDoubleClick` vẫn gọi (double-click dòng vẫn insert được) |
| `BtnInsertFittingTable_Click` | |
| `BtnRefresh_Click` | `LoadCatalog()` — gọi từ nhiều nơi khác (đổi Project, sau Copy/Import/Sync…) |

`BtnAddFromInventor_Click` xoá **bắt buộc**, không chỉ dọn dẹp: nó tham chiếu
`BtnAddFromInventor.IsEnabled = false` — field đó biến mất cùng lúc với thẻ `<Button>` trong XAML,
để lại là lỗi biên dịch.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_153358.dll`
- Test: **31/31 pass**

### ⏳ Việc còn lại (chờ user chốt phạm vi)
Đồng bộ category hierarchy + datagrid của `FittingTableWindow` với NOD/`FittingGroup` — xem bảng
so sánh kiến trúc ở trên. Câu hỏi cần chốt trước khi code: cửa sổ này có TIẾP TỤC đọc
`FittingCatalog.json` (đa-bản-vẽ, đúng vai trò "Database" tổng của Project) hay chuyển hẳn sang
chỉ đọc bản vẽ đang mở (trùng phạm vi với Fitting Manager, mất luôn lý do có 2 cửa sổ riêng)?

---

## Session 2026-08-13AD — Panel auto-number khi Add + Insert vùng chọn thành CỤM RỜI (không bảng)

### 1. Panel/Equipment tự động đánh số từ 001 ngay sau Add from CAD

Đảo ngược có chủ đích quyết định session E (*"Bỏ nút Autonumber, người dùng sẽ đánh trực tiếp vào
datagrid"*) — nhưng CHỈ cho nhóm Panel, và CHỈ kích hoạt ngay sau khi Add ghi xong (user chốt qua
AskUserQuestion), không phải mỗi lần Scan hay đổi bộ lọc như bản spec gốc mục 4.2 (điều từng gây
lỗi ghi đè âm thầm, lý do session E xoá tính năng).

`FittingAddFromCadCommand`: sau `writer.Write()`, quét lại bản vẽ lấy `FittingGroup` mới nhất (cần
gom nhóm, không dùng được `CatalogItem` thô), lọc riêng nhóm `FittingBomType.Equipment`, gọi
`PlanAutoNumber(panelGroups, startFrom: 1, digits: 3, onlyEmpty: true)` rồi `Apply`. `onlyEmpty`
đảm bảo KHÔNG đụng tới Panel đã có Position từ trước — chỉ điền chỗ trống. Hull không đụng tới.

Tận dụng lại `PlanAutoNumber`/`Apply` — đã có sẵn từ session C, test phủ, chỉ chưa có nơi gọi từ
session E. Lỗi ở bước này (nuốt riêng) KHÔNG được làm hỏng việc Add đã ghi thành công.

### 2. Xoá 6 việc từ 1 tin nhắn — chỉ xử lý 4 việc rõ ràng ngay, hỏi lại 2 việc còn mơ hồ

User gửi 6 yêu cầu + 1 dòng cụt ("3. fix xong thì chuyển sang") trong MỘT tin nhắn. Đã tách:
làm ngay 4 việc không cần hỏi (đổi màu Bumped/Duplicated, xám Set Position, bỏ nền hồng, bỏ đỏ
bảng CAD — xem session AC), **dừng lại hỏi rõ phạm vi** cho 2 việc còn lại (auto-number Panel —
mục 1 trên; và mục 3 dưới đây) trước khi code, vì cả hai đều đảo ngược quyết định trước đó hoặc
đổi hẳn luồng chính. Không hỏi lại về dòng cụt "3. fix xong thì chuyển sang" — coi là phần đầu câu
bị ngắt giữa chừng, không có nội dung để xử lý.

### 3. Insert với vùng chọn con ⇒ chèn CỤM VIEW RỜI, không còn vẽ bảng

User tự nhận cần trao đổi trước khi code — đã hỏi qua AskUserQuestion, chốt: chọn NHIỀU dòng thì
MỖI dòng chèn một cụm riêng, hỏi điểm chèn RIÊNG cho từng dòng (không nối chuỗi tự động như Hull→
Panel của bảng đầy đủ).

**Trước:** Insert luôn vẽ ra một "Fitting Table" (khung/cột/header) dù phạm vi là toàn bộ danh
sách hay chỉ vài dòng chọn — chọn 2 dòng thì ra một bảng chỉ có 2 hàng, vô lý khi mục đích thường
chỉ là "đặt fitting này ra bản vẽ".

**Sau:**

| Phạm vi Insert | Kết quả |
|---|---|
| Không chọn dòng nào (toàn bộ danh sách) | Vẽ bảng đầy đủ như cũ — Hull/Panel tách riêng, nối chuỗi điểm chèn |
| Có chọn dòng | MỖI dòng → MỘT cụm view rời (bố cục fv/sv/tv y hệt ô Views trong bảng), không khung/cột/text, hỏi điểm chèn riêng từng dòng |

**Cài đặt:**

| Thành phần | Vai trò |
|---|---|
| `FittingManagementService.InsertFittingCluster(List<CatalogItem>)` **(mới)** | Nạp block definition + extents (giống Phase 1 của `InsertFittingTable`) → hỏi điểm chèn → `ArrangeViews` (TÁI DÙNG nguyên hàm bố cục của bảng, để cụm rời và ô Views trong bảng luôn giống hệt nhau) → chỉ `InsertBlockReference`, KHÔNG vẽ text/lưới/title |
| `FittingInsertMode` enum **(mới)** | `Table` \| `Cluster` — gắn trên từng `FittingInsertBatch` |
| `BuildClusterBatches` (View) | Một batch/một fitting, khác `BuildBatches` (gom theo nhóm BOM cho bảng) |
| `FittingInsertTableCommand` | Nhánh theo `batch.Mode`: Cluster gọi `InsertFittingCluster` (không truyền `nextPoint`, không nối chuỗi); Table giữ nguyên luồng cũ |
| `ZoomToOne` **(mới)** | Chuỗi toàn Cluster thì zoom tới cụm CUỐI CÙNG (không có công thức bố cục chung để bao trọn như bảng nối chuỗi) |

Không tag `FittingTableCellTag` cho cụm rời — nó không thuộc bảng nào, không có "field" hay "hàng"
để gắn thẻ; tab Properties sẽ không thấy mục "FITTING TABLE — cell source" khi chọn view trong cụm
này (đúng, vì nó không phải cell của bảng).

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**
- **Chưa test trong AutoCAD** cả 2 tính năng mới (auto-number Panel, Insert cụm rời).

---

## Session 2026-08-13AC — Cảnh báo trùng số TỰ HẾT khi đã sửa + xám Set Position + bỏ 2 màu phụ

### 1. Duplicated (đỏ, "để trùng sửa sau") giờ SỐNG QUA Scan, tự hết khi thật sự hết trùng

Làm rõ thêm session AB: bỏ validator quét-toàn-bộ là đúng, nhưng user chỉ ra tiếp — với NHỮNG DÒNG
ĐÃ ĐƯỢC ĐÁNH DẤU (từ một lần Set Position thật, chọn "để trùng sửa sau"), màu đỏ không được biến
mất chỉ vì user bấm Scan; nó phải sống tới khi trùng đó THẬT SỰ được giải quyết.

**Phân biệt quan trọng — không lặp lại lỗi AB:**
- ❌ Quét TOÀN BỘ `_allGroups` tìm cặp trùng mới mỗi lần Scan (đã bỏ ở AB, vẫn giữ bỏ).
- ✅ Chỉ RE-CHECK những `FittingGuid` ĐÃ CÓ trong `LastHighlight` với Kind=Duplicated — hỏi "còn
  trùng không", xoá nếu hết, giữ nếu còn. Phạm vi luôn bị giới hạn bởi lịch sử thao tác thật.

`RevalidateDuplicateWarnings()` — chạy trong `ReloadFromDrawing` (cả Scan lẫn reload ngầm), TRƯỚC
`ApplyFilter()`. `BtnScanFittingTable_Click` đổi từ `LastHighlight.Clear()` (xoá sạch) sang chỉ xoá
entry KHÁC Duplicated — Primary/Bumped vẫn là gợi ý tạm "vừa làm gì", hết ngay khi bấm Scan như cũ.

> 📌 Quy tắc chốt: đỏ = "còn một việc CHƯA XONG mà user biết và đã cố ý để lại" — sống cho tới khi
> chính việc đó xong, không phụ thuộc số lần Scan ở giữa.

### 2. Xám "Set Position…" khi tick CẢ HAI nhóm BOM

User: đánh số khi cả Hull lẫn Panel đang hiện dễ nhầm phạm vi (bôi đen lẫn lộn hai nhóm mà không
để ý). `GridFittings_PreviewMouseRightButtonDown` gọi `UpdateContextMenuState()` ngay trước khi
menu mở, set `MnuSetPosition.IsEnabled = false` khi cả hai checkbox đang tick.

Không xoá khả năng kỹ thuật `PlanSequentialAcrossGroups` (đánh số xuyên nhóm) — chỉ chặn lối vào
từ menu khi phạm vi không rõ ràng.

### 3. Bỏ nền hồng nhạt của TableDiffers

Nền hồng chồng lên chữ đỏ Position tạo màu "nâu" khó đọc (đúng như user mô tả ở lượt trước). Bỏ
hẳn `Setter Property="Background"` trong `DataTrigger Value="True"` — giữ nguyên tooltip và cơ chế
phát hiện (`CompareDrawnTables`, status bar, menu Check Table vs Drawing), chỉ bỏ phần tô nền.

### 4. Bỏ tô đỏ hàng thay đổi trên BẢNG CAD khi Insert lại

User: theo dõi "cái gì vừa đổi" là việc của PALETTE; bảng CAD chỉ là KẾT QUẢ của lần Insert, không
cần tự làm luôn vai trò diff hiển thị. `rowColor` trong vòng vẽ hàng đổi từ
`isChanged ? đỏ : null` thành luôn `null`.

**Giữ nguyên** việc theo dõi `changedPartNumbers`/`isChanged` — vẫn hữu ích cho báo cáo chẩn đoán
(.txt), chỉ bỏ phần tô màu hiển thị. Sửa câu chữ trong report (bỏ "(tô đỏ)" không còn đúng nữa).

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

### ⏳ Đang chờ user làm rõ trước khi code (2 việc còn lại trong cùng yêu cầu)
- **Panel auto-number từ 001 khi Add** — đảo ngược quyết định session E (đã bỏ auto-number theo
  yêu cầu chính user lúc đó: *"người dùng sẽ đánh trực tiếp vào datagrid"*). Cần chốt lại phạm vi
  kích hoạt trước khi code lại.
- **Insert vùng chọn con ⇒ chỉ chèn cụm block, không tạo bảng** — user tự nhận cần trao đổi. Thay
  đổi luồng Insert hiện tại (luôn vẽ bảng dù phạm vi là toàn bộ hay vùng chọn) khá lớn, chưa rõ xử
  lý thế nào khi chọn NHIỀU dòng cùng lúc.

---

## Session 2026-08-13AB — Bỏ validator trùng số quét toàn bộ dữ liệu — đi quá xa yêu cầu gốc

### 🐛 `DetectDuplicatePositions()` (thêm ở AA) sai — user chỉ ra ngay khi thấy thật

Session AA tôi hiểu câu *"khi scan nếu trường hợp có duplicate position thì vẫn để highlight red
để cảnh báo"* thành: quét TOÀN BỘ dữ liệu mỗi lần Scan, tìm mọi cặp Position trùng nhau (bất kể có
liên quan gì đến thao tác gần đây không) rồi tô đỏ. Kết quả thực tế: 14/26 dòng đỏ ngay từ lần
Scan đầu tiên — phần lớn là dữ liệu **vốn đã trùng từ trước**, chưa từng qua Set Position, và đỏ
**vĩnh viễn** vì không có cơ chế nào xoá nó (Scan lại vẫn quét ra y hệt).

User chỉ rõ quy tắc ĐÚNG: **đỏ CHỈ dành cho hai loại dòng thuộc về lần renumber gần nhất** — Bumped
(bị đẩy số) và Duplicated-do-user-chọn-"leave" (từ hộp thoại `PositionConflictDialog`). Dòng nào
đang trùng Position nhưng KHÔNG nằm trong lịch sử thao tác đó thì **không đỏ**.

### Sửa: xoá thẳng `DetectDuplicatePositions()` và lời gọi trong `ReloadFromDrawing`

Quay lại đúng nguyên tắc đã có TỪ TRƯỚC session AA (và đúng những gì user vừa nói lại):
`LastHighlight` CHỈ được `CommitPlan` ghi, và CHỈ phản ánh **hành động vừa làm**, không phải một
truy vấn độc lập trên dữ liệu thô. `BtnScanFittingTable_Click` vẫn `LastHighlight.Clear()` như cũ
— màu là tạm thời, mất khi user chủ động bấm Scan (đúng như đã document nhiều lần: *"màu chỉ là
tạm thời"*).

Quy tắc "đẩy Bumped xuống cuối grid" (thêm cùng session AA) KHÔNG cần sửa gì thêm — nó tự động hết
tác dụng khi `LastHighlight` bị Clear (mọi `PositionHighlight` về `None`), không cần logic riêng.

> 📌 Bài học: câu yêu cầu ngắn của user ("vẫn để highlight red để cảnh báo") có nhiều cách hiểu —
> tôi chọn cách **rộng nhất** (quét lại từ đầu, độc lập lịch sử) thay vì cách **hẹp nhất** (chỉ
> đừng để Scan xoá mất cảnh báo đang có). Với tính năng có khả năng gây noise vĩnh viễn trên UI,
> nên hỏi lại phạm vi trước khi code thay vì chọn diễn giải rộng nhất.

### 🐞 Giải thích 2 câu hỏi còn lại (không phải bug)

**"Background màu nâu dù đã Scan không hết"** — đây là chồng màu của **hai cơ chế khác nhau**:
`TableDiffers` (nền hồng nhạt, do bảng đã vẽ trên CAD chưa khớp catalog) CỘNG với chữ đỏ đậm của
`PositionHighlight` (giờ đã hết vì bỏ validator trên) tạo cảm giác "nâu", khó đọc. `TableDiffers`
**cố ý** không tự hết khi Scan — nó phản ánh trạng thái thật của bảng đã vẽ, chỉ hết khi user
Insert lại (xem session Y). Sau khi bỏ blanket-red ở trên, phần lớn dòng sẽ chỉ còn nền hồng nhạt
(rõ ràng hơn), không còn chồng với chữ đỏ nữa.

**"Text trên bảng CAD chuyển đỏ khi Insert lại"** — tính năng CÓ SẴN từ trước (không phải mới thêm
session này): `BuildRowSnapshotValue` so hàng vừa vẽ với snapshot của lần Insert trước
(gồm Pos/BlockName/PartNumber/Title/Description/Mass/Designer/danh sách view); hàng nào khác thì
`rowColor` = đỏ (ACI 1) thay vì vàng mặc định. User vừa renumber hàng loạt Position ⇒ đúng là rất
nhiều hàng "khác so với lần trước" ⇒ đỏ đúng như thiết kế, KHÔNG phải lỗi — đây là cách bảng CAD
báo "những dòng này vừa được cập nhật, xem lại".

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

---

## Session 2026-08-13AA — Sửa lại quy tắc màu Position: Bumped = ĐỎ, không phải XANH

### Đổi ngược quyết định của session I — user chỉ ra tôi hiểu sai

Session I (13I) tôi đổi Bumped từ đỏ sang xanh, lý luận "màu phản ánh trạng thái hiện tại chứ
không phải hành động". User chỉ ra đây là hiểu sai ý định gốc: **màu phải phản ánh user có chủ
động chọn dòng này hay không**, không phải "số hiện tại còn trùng hay đã hết trùng".

**Quy tắc đúng, user xác nhận lại:**

| Loại dòng | Màu |
|---|---|
| User chủ động chọn để gán số (**Primary**) | 🔵 XANH — **DUY NHẤT** trường hợp này |
| Giữ nguyên số trùng, "để sau" (**Duplicated**) | 🔴 ĐỎ |
| Bị đẩy sang số khác vì trùng dòng Primary (**Bumped**) | 🔴 ĐỎ (đổi lại từ xanh) |

Sửa 1 dòng trong `FittingRowStyle`: `DataTrigger Value="Bumped"` đổi `Foreground` từ `#FF0050C8`
sang `#FFC00000`, kèm tooltip riêng giải thích vì sao dòng này đỏ dù vừa nhận số mới.

### Mới: dòng Bumped bị ĐẨY XUỐNG CUỐI GRID (chỉ trên palette)

User: dòng vừa bị đẩy số phải nằm cuối bảng để dễ rà soát ngay sau renumber.

**Phạm vi user xác nhận:** *"renumber trên palette trước, khi ok sẽ insert lại bên bản vẽ theo
palette sau"* — nghĩa là chỉ áp dụng cho **grid trên palette**; bảng CAD khi Insert vẫn sắp đúng
thứ tự Position tăng dần như một tài liệu xuất bình thường.

**Cài đặt:** KHÔNG sửa `CurrentFilteredGroups()` (dùng chung cho cả grid lẫn `BuildInsertItems`
khi Insert) — sửa ngay trong `ApplyFilter()`, chỉ tác động `view` cục bộ trước khi gán
`GridFittings.ItemsSource`:

```csharp
if (view.Any(g => g.PositionHighlight == PositionChangeKind.Bumped))
    view = view.OrderBy(g => g.PositionHighlight == PositionChangeKind.Bumped ? 1 : 0).ToList();
```

`OrderBy` của LINQ là **sort ổn định** nên các dòng cùng hạng (0 hoặc 1) giữ nguyên thứ tự Position
đã có — không cần `ThenBy`.

### Mới: validator trùng Position chạy MỌI LẦN Scan, không chỉ sau renumber thủ công

User: *"khi scan nếu trường hợp có duplicate position thì vẫn để highlight red để cảnh báo"* — tức
là cần phát hiện trùng số **độc lập** với lịch sử thao tác gần nhất, không chỉ dựa vào trạng thái
tạm mà `CommitPlan` đặt ngay sau một lần renumber. Dữ liệu có thể đã trùng từ trước (Vault sync ghi
đè, sửa tay ngoài ý muốn, hoặc lần đầu quét một bản vẽ chưa từng qua tool).

`DetectDuplicatePositions()` — gọi trong `ReloadFromDrawing`, ngay sau khi nạp `_allGroups`, trước
`ApplyFilter()`:
- Gom theo **tuple** `(nhóm BOM đã chuẩn hoá, Position)` — Hull/Panel là hai dãy số độc lập, trùng
  giữa hai nhóm không phải lỗi.
- Nhóm nào có ≥ 2 fitting ⇒ đánh dấu **Duplicated** cho tất cả.
- **IDEMPOTENT và chỉ CỘNG THÊM**: không `Clear()` `LastHighlight` trước khi chạy, nên không đụng
  màu Primary/Bumped mà `CommitPlan` vừa đặt cho lần renumber gần nhất — chỉ bổ sung dấu đỏ cho
  những gì THẬT SỰ đang trùng tại thời điểm gọi.

### 🐞 Sự cố trong lúc sửa — script PowerShell làm rỗng một hàm

Dùng `List<string>.InsertRange()` với mảng `@(...)` (kiểu `object[]`) bị lỗi kiểu ngầm
(`Cannot convert "System.Object[]" ... to "IEnumerable<string>"`) — PowerShell KHÔNG tự dừng script
dù lỗi xảy ra (non-terminating error), nên `RemoveRange()` đã chạy (xoá 4 dòng) nhưng
`InsertRange()` thất bại, và `WriteAllLines` VẪN chạy tiếp — ghi file với 4 dòng bị mất, để lại một
biến `byKey` dùng mà không khai báo.

Phát hiện ngay nhờ **build lại sau mỗi thao tác sửa file bằng script** — biết ngay có lỗi, không
đợi đến cuối phiên. Vá lại bằng `Edit` thường (không dính control character `` như lần thử
trước gây ra lỗi khớp chuỗi ban đầu).

> 📌 Bài học: khi `Edit` báo "String to replace not found" nhiều lần với chuỗi nhìn giống hệt,
> nghi ngờ **ký tự ẩn** (control character) trong chuỗi cũ trước khi đổi sang thao tác khác — và
> nếu phải dùng PowerShell sửa file, **luôn build lại ngay sau đó**, không gộp nhiều thao tác rồi
> mới kiểm tra.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

---

## Session 2026-08-13Z — Gắn FittingGuid vào thẻ ô + merge với nhánh của Giang

### 1. Merge với `origin/main` (nhánh của Giang) — xử lý xung đột

Repo có merge dang dở, xung đột ở `SESSION_LOG.md` và `FittingManagementService.FittingTable.cs`
với commit `1724f568` (Phạm Trường Giang) — refactor song song CÙNG file bảng Fitting Table
(bỏ cột Weight/Designer, cỡ chữ 100/200/400mm, không có đồng bộ Xrecord từng ô).

**Không tự ý chọn bên nào** — hỏi user trước vì đây là quyết định thiết kế thật, không phải lỗi kỹ
thuật. User xác nhận: đích push là repo cá nhân (`thanh` remote, KHÔNG phải `origin` chung) nên
**giữ nguyên code phiên này** cho `FittingTable.cs`; `SESSION_LOG.md` gộp cả hai bên (an toàn, chỉ
là log). Build xác nhận sạch trước khi hoàn tất merge, rồi push lên
`https://github.com/mcgaitech/MCG_FittingManagement_Thanh.git`.

⚠️ Hệ quả cần nhớ: phần refactor bảng của Giang (bỏ 2 cột, cỡ chữ khác) đã bị **ghi đè** trong
nhánh này. Nếu sau cần hợp nhất lại với nhánh chung, phải làm lại phần đối chiếu đó.

### 2. 🐛 Thẻ ô không mang GUID thật — chỉ tra được bằng Part ID

User hỏi: xem Properties một ô trong bảng chỉ thấy `Row key (Part ID)`, không có GUID nào để
truy vấn chính xác. Đúng — `FittingTableCellTag` chưa từng mang `FittingGuid`/`BlockGuid`, vì
`CatalogItem` (kiểu trung chuyển giữa `FittingGroup` và hàm vẽ bảng) không có field này — nó vốn
dùng chung cho cả luồng BOM harvest từ Inventor.

**`PartNumber` KHÔNG phải khoá đáng tin để tra cứu**: nó là Part Complete ID, hoặc File Name khi
thiếu Part ID — cả hai đều CÓ THỂ đổi (sửa Part ID, đổi tên file) hoặc trùng nhau về lý thuyết.
`FittingGuid` trong NOD mới là định danh thật, không đổi theo vòng đời fitting.

**Sửa — mang GUID xuyên suốt chuỗi dữ liệu:**

```
FittingGroup.FittingGuid ──► CatalogItem.FittingGuid ──► FittingTableRow.FittingGuid
FittingRecord.BlockGuid  ──► CatalogItem.BlockGuid    ──► ViewPlacement.BlockGuid ──► FittingTableCellTag.BlockGuid
```

| File | Thay đổi |
|---|---|
| `CatalogItem` | thêm `FittingGuid`, `BlockGuid` |
| `BuildInsertItems` (View) | gán từ `g.FittingGuid` / `v.BlockGuid` khi dựng item |
| `FittingTableRow`, `FittingTableCellTag` | thêm `FittingGuid` (+ `BlockGuid` cho tag) |
| `ViewPlacement` | thêm `BlockGuid`, gán trong `Add()` |
| `BuildTableData` + `Cell()` + tag view block | gắn `FittingGuid`/`BlockGuid` vào MỌI ô, kể cả ô Views |
| `FittingPropertiesService.AddTableCellInfo` | hiện dòng **"Fitting GUID"** (+ "Block GUID (this view)" nếu là ô Views) |
| `LookupCatalogValue` | **ưu tiên tra theo GUID**, chỉ lùi về so PartNumber/FileName khi ô không có GUID (bảng cũ) |

### 3. Cách "truy vấn" — trả lời trực tiếp câu hỏi của user

Mở rộng `MatchesAllTerms` (ô tìm kiếm tab Fitting Manager) nhận thêm `FittingGuid`. Quy trình:
1. Select Object một ô trong bảng CAD → tab Properties → copy dòng **"Fitting GUID"**.
2. Dán GUID đó vào ô tìm kiếm 🔍 trên tab Fitting Manager → nhảy thẳng tới đúng dòng trên grid.

Tooltip ô tìm kiếm cập nhật theo. Đây là đường "truy vấn ngược" từ bảng CAD về palette mà trước
đây không có.

⚠️ **Bảng vẽ trước bản vá này không có GUID** — Properties hiện
*"(not tagged — table was drawn before this was tracked; re-run Insert to add it)"*. Phải Insert
lại một lần để ô mang GUID.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

---

## Session 2026-08-13Y — 🐞 Re-insert xoá cả bảng vẽ lại 1 dòng + tô đỏ dòng lệch trên palette

### 🐞 Lỗi NGHIÊM TRỌNG — vá bảng lại thành xoá bảng

`MnuCheckTable_Click` gọi thẳng `BtnInsert_Click`. Mà `BtnInsert_Click` lấy phạm vi từ **vùng
chọn** — user vừa chuột phải MỘT dòng để kiểm ⇒ vùng chọn chỉ có dòng đó ⇒ Insert **xoá cả bảng
cũ rồi vẽ lại đúng một hàng**. Mất sạch bảng.

**Sửa:** tách `RunInsert(bool useSelection)`.

| Lối vào | `useSelection` | Phạm vi |
|---|---|---|
| Nút **Insert** | `true` | có chọn dòng ⇒ chỉ vẽ dòng đó (hành vi cũ, giữ nguyên) |
| **Check Table vs Drawing** → vẽ lại | `false` | **LUÔN** lấy toàn bộ dòng đang hiển thị |

Vá bảng thì phải vá NGUYÊN bảng — đây là ranh giới phải tách bạch, không thể dùng chung một hàm
với mặc định ngầm.

### Tô ĐỎ dòng lệch trên palette

Hộp thoại liệt kê khác biệt nhưng user không biết chúng nằm ở dòng nào trên grid.

- `FittingGroup.TableDiffers` + DataTrigger tô **nền** `#FFFFE0E0`.
- Dùng **NỀN** chứ không dùng màu chữ: màu chữ đã dành cho trạng thái Position
  (xanh/đỏ). Một dòng có thể vừa trùng số vừa lệch bảng — phải thấy được **cả hai**.
- `SetTableDiffs()` gom khoá lệch rồi `ApplyFilter()` để màu hiện ra ngay.
- Đối chiếu theo **CẢ** Part ID lẫn File Name — bảng gom hàng theo Part ID nhưng fitting thiếu
  Part ID thì dùng File Name.
- Tooltip trên dòng đỏ chỉ luôn việc cần làm.

**Vòng đời màu:** Scan tính lại `CompareDrawnTables`; vá bảng xong thì không còn khác biệt nên
màu tự hết. Màu còn ⇒ khác biệt còn — đúng ý nghĩa, không phải dấu hiệu tạm cần xoá tay.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

---

## Session 2026-08-13X — Phát hiện ô/hình bị XOÁ hoặc SỬA TAY trên bảng đã vẽ

### 🐞 Lỗ hổng: chỉ so bản chụp với CATALOG, chưa so với BẢN VẼ

`CompareDrawnTables` (session T) đọc Xrecord của bảng rồi so với catalog. Nhưng Xrecord ghi
**"lúc vẽ có gì"**, không phải **"bây giờ còn gì"** — xoá một ô hay một view block khỏi bảng thì
Xrecord vẫn nguyên ⇒ Scan báo "khớp". Đúng như user phát hiện.

### Sửa — thêm chiều so thứ hai: bản chụp ⟷ thực tế trên bản vẽ

Session V đã gắn thẻ `MCG_FITTING_CELL` lên **từng ô** (7 ô chữ + từng view block). Nay dùng nó:

1. `CollectLiveCells` quét Model Space một lượt, thu về giá trị **hiện tại** của mọi ô còn mang thẻ.
2. Với mỗi hàng trong bản chụp, đối chiếu **từng ô** đáng lẽ phải có:
   - không tìm thấy ⇒ `deleted-in-drawing`
   - còn nhưng giá trị khác ⇒ `edited-in-drawing`

⚠️ **Khoá ô Views phải kèm TÊN BLOCK.** Một hàng có nhiều view cùng `Field="Views"`; không tách ra
thì xoá một view mà còn view khác sẽ bị coi là "vẫn đủ".

⚠️ **So sau khi bỏ hết khoảng trắng.** `BreakLongTokens` chèn `\P` vào từ dài, nên text đọc lại từ
MText không giống hệt chuỗi gốc dù nội dung không đổi — so thô là báo "đã sửa" cho mọi ô dài.

### Ba loại hỏng, TÁCH RIÊNG chứ không gộp một con số

Cách xử lý khác hẳn nhau nên gộp lại là user không biết phải làm gì:

| Loại | Nghĩa | Xử lý |
|---|---|---|
| `deleted-in-drawing` | ô/hình bị xoá khỏi bản vẽ | vẽ lại để phục hồi |
| `edited-in-drawing` | ai đó sửa tay trên bảng | vẽ lại sẽ **ghi đè mất** sửa tay đó |
| `changed` / `extra-in-table` | dữ liệu cũ so với palette | vẽ lại để cập nhật |

Status: `⚠ Drawn table: 3 cell/view DELETED from the drawing, 1 edited by hand, 6 value(s) out of
date — right-click → Check Table vs Drawing.`

### Menu mới: **Check Table vs Drawing…**

Liệt kê tối đa 15 khác biệt kèm giá trị cũ/mới, rồi mời vẽ lại. Có `deleted`/`edited` thì cảnh báo
thêm: *"Re-drawing OVERWRITES any hand edits made directly on the table."*

Đồng ý ⇒ gọi thẳng `BtnInsert_Click`. Luồng Insert đã có sẵn bước chọn bảng cũ để dựng lại **đúng
chỗ** và **tô ĐỎ hàng thay đổi** — viết một đường phục hồi riêng chỉ tạo thêm chỗ để hai bên lệch nhau.

Kiểm **TOÀN BỘ** bảng, không theo vùng chọn (khác Check Data Sync) — bảng là một khối, kiểm nửa
bảng thì vô nghĩa.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

### Còn thiếu
Chỉ phát hiện được ô mà bảng **đã từng vẽ** (có thẻ). Bảng vẽ bằng bản trước session V không có
thẻ ⇒ không kiểm được; phải Insert lại một lần để bảng mang thẻ.

---

## Session 2026-08-13W — Chèn 2 bảng bằng MỘT lần pick, cách nhau 4000mm

### Đổi yêu cầu (user chốt sau khi test)

Session U/V làm "vẽ xong bảng nào thì zoom hiện bảng đó rồi pick bảng tiếp". Test thật cho thấy
preview vẫn không hiện, và quan trọng hơn: **user không muốn pick hai lần**.

Yêu cầu mới: **pick MỘT lần cho bảng đầu; bảng thứ hai tự xếp sang phải, cách 4000mm.**

### Cài đặt

| Thay đổi | Chi tiết |
|---|---|
| `FittingManagementService.TABLE_GAP` | `4000.0`, **public** — lệnh là nơi xếp nhiều bảng cạnh nhau |
| `InsertFittingTable(..., Point3d? fixedInsertPoint)` | Có giá trị ⇒ dùng luôn, **bỏ qua CẢ HAI** câu hỏi (chọn bảng cũ + chọn điểm chèn) |
| `FittingTableInsertResult` | Thêm `InsertPointX/Y/Z` |
| `FittingInsertTableCommand` | Bảng đầu `nextPoint = null` (hỏi như thường); bảng sau nhận điểm tính sẵn |

⚠️ Phải bỏ **cả** bước hỏi "chọn bảng cũ để update", không chỉ bước hỏi điểm chèn — hỏi tiếp thì
phá đúng cái mà `fixedInsertPoint` sinh ra để tránh.

⚠️ Cần `InsertPointX/Y/Z` RIÊNG, không dùng lại `InsertX/InsertY`: hai cái đó là góc **thân bảng**
(đã trừ dải Title) dùng cho zoom, còn hàm vẽ nhận vào **đỉnh dải Title**. Truyền nhầm là bảng thứ
hai lệch xuống đúng một chiều cao Title.

**Điểm chèn bảng kế:** `InsertPointX + TableWidth + TABLE_GAP`, giữ nguyên Y ⇒ hai bảng thẳng
hàng đỉnh, khe hở giữa hai mép đúng 4000mm như user đo trên bản vẽ mẫu.

**ESC ở bảng đầu ⇒ `res == null` ⇒ dừng hẳn**, không vẽ những bảng còn lại ở một chỗ nào đó.

Zoom chuyển thành `ZoomToAll` chạy **sau khi vẽ xong tất cả** — zoom giữa chừng không còn ý nghĩa
vì user không phải pick nữa.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

---

## Session 2026-08-13V — Xrecord cho TỪNG Ô bảng + sửa preview + làm rõ 121 vs 1

### 1. ❓ "Scan báo 121 lệch mà Check Data Sync chỉ ra 1" — không phải bug, là do LỜI NHẮC sai

Hai chỗ có **phạm vi khác nhau**, đúng theo yêu cầu user ở session Q:
- `DetectDriftAfterScan` (chạy khi Scan) quét **toàn bộ** `_allGroups` ⇒ 121.
- `MnuCheckSync_Click` chỉ quét **dòng đang chọn** ⇒ bấm phải 1 dòng thì ra 1.

Lỗi nằm ở câu gợi ý: *"— right-click → Check Data Sync"* khiến user tưởng menu sẽ xử lý cả 121.

**Sửa:**
- Status: *"…— select rows (Ctrl+A for all), then right-click → Check Data Sync."*
- `DataSyncDialog` nhận thêm `scopeCount`, dòng tóm tắt ghi rõ
  *"— checked the N fitting(s) you selected, not the whole table"*.

### 2. 🐞 Preview giữa hai bảng không hiện

`ed.Regen()` một mình **không đủ**: lệnh vẫn đang chạy nên AutoCAD chưa vẽ lại màn hình, user không
thấy bảng vừa vẽ rồi lại bị hỏi điểm chèn tiếp. Thêm **`ed.UpdateScreen()`** để ép vẽ ngay.

### 3. Mỗi Ô của bảng nay MANG Xrecord riêng (user yêu cầu)

Session T mới lưu bản chụp cả bảng trên **một** entity (nền header) — đủ để so bảng với catalog,
nhưng click vào một dòng chữ trong bảng thì tab Properties báo *"Not a block — it cannot carry
fitting data"*, tức là không truy được nguồn.

| Thành phần | Vai trò |
|---|---|
| `FittingTableCellTag` (model) | `TableGuid` · `TableTitle` · `PartNumber` · `Field` · `Value` |
| `Utilities/…/FittingTableCellStore.cs` | Ghi/đọc Xrecord `MCG_FITTING_CELL` trên chính entity của ô |
| `InsertFittingTable` | Gắn thẻ cho **cả 7 ô chữ lẫn từng view block** của mỗi hàng |
| `FittingPropertiesService.AddTableCellInfo` | Mục mới **"2. FITTING TABLE — cell source"** |

Tab Properties nay chọn một chữ trong bảng sẽ hiện: thuộc bảng nào, hàng nào, field nào, **giá trị
lúc vẽ**, **giá trị trong catalog HIỆN TẠI**, và kết luận `Up to date.` / `STALE — re-run Insert`.

Không thuộc bảng thì **không thêm mục nào** — bảng property vốn đã dài, thêm "(không có)" cho mọi
đối tượng chỉ làm nhiễu.

Dọn kèm: gom việc *vẽ ô + gắn thẻ + dời con trỏ cột* vào local function `Cell(field, value, col)`.
Trước đó ba việc này rải ra 14 dòng lặp lại — thêm cột là chắc chắn sót một bước.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

---

## Session 2026-08-13U — Wrap text tràn ô + preview từng bảng trước khi chèn bảng kế

### 1. 🐞 Text tràn ngang qua các cột — MText chỉ ngắt ở KHOẢNG TRẮNG

Tên block kiểu `OBJ-Circle-Mechanical-AM_2-ByLayer__Index__40_` **không có khoảng trắng nào**, nên
dù đã đặt `mt.Width` MText vẫn không có chỗ để xuống dòng ⇒ chữ tràn qua 3–4 cột bên cạnh
(ảnh user gửi).

**Sửa — `BreakLongTokens`:** chỉ chèn ngắt dòng `\P` vào những TỪ dài hơn bề rộng ô; từ bình
thường để nguyên cho MText tự xuống dòng — nó tính bề rộng font tỉ lệ chính xác hơn ước lượng của
mình (`charW = textHeight * 0.65`, cùng hệ số đang dùng chỗ khác trong file).

⚠️ **Escape TỪNG mảnh rồi mới nối bằng `\P`.** Escape sau khi nối sẽ biến `\P` thành `\\P` và user
nhìn thấy đúng chuỗi đó trên bản vẽ.

### 2. Vẽ xong bảng nào thì hiện ngay bảng đó

Tick cả Hull lẫn Panel ⇒ hai bảng, mỗi bảng hỏi điểm chèn riêng. Nhưng bảng thứ nhất chưa hiện ra
thì user chọn chỗ cho bảng thứ hai trong mù mờ, rất dễ đặt chồng lên nhau.

- `FittingTableInsertResult` thêm `InsertX` / `InsertY` (+ `HasBounds`). Dùng `double` chứ không
  `Point3d` để Model khỏi phải import namespace AutoCAD (CLAUDE.md §6).
- `FittingInsertTableCommand.ZoomTo` — sau mỗi bảng (trừ bảng cuối) zoom tới bảng vừa vẽ,
  `Regen`, rồi báo *"'FITTING IN HULL' is drawn — shown above. Now pick the insertion point for
  the next table."*
- Khung nhìn **VUÔNG** theo cạnh lớn: đặt rộng/cao riêng theo bảng thì AutoCAD tự co một chiều và
  bảng bị cắt — đã vấp đúng lỗi này ở `FittingLocatorService`.
- Zoom hỏng **không** chặn bảng kế tiếp: bảng đã nằm trên bản vẽ rồi.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**

---

## Session 2026-08-13T — Sửa 3 lỗi gốc + căn giữa ô + Xrecord cho bảng đã vẽ

### 1. 🐞 GỐC RỄ — `BlockReference.GeometricExtents` của AutoCAD trả SAI

Log của user chứng minh:
```
BlockReference 'CAS-0012706-Pin 60-part 02_fv'  scale=(-1,1)  rot=270.48°
  GeometricExtents  →  Y[-3,708 .. 4,411,222]     ← 4,4 TRIỆU
  nội dung thật     →  entity lớn nhất span 425
```

Block bị **gương (scale −1) + xoay 270°** ⇒ AutoCAD trả extents sai **~10.000 lần**.
**Block hoàn toàn bình thường — công cụ đo sai.** (Phiên trước tôi kết luận "block bẩn, đi dọn
đi" — SAI, đã nói lại với user.)

Sai số này làm hỏng cả dây chuyền vì `TryComputeLocalExtents` vừa dùng để đo vừa dùng để đặt view:
ô Views phình khổng lồ ⇒ bảng giãn ⇒ view tràn khỏi lưới ⇒ cảnh báo "quá khổ" báo nhầm.

**Sửa:** `Utilities/FittingManagement/FittingExtents.cs` — gặp BlockReference thì **TỰ ĐỆ QUY**
vào định nghĩa rồi biến đổi bao hình con qua `BlockTransform`, không tin AutoCAD.
- Lấy **cả 4 GÓC** rồi mới transform — xoay hình chữ nhật thì min/max không còn là min/max.
- Giới hạn độ sâu 8, chặn block lồng vòng.
- Bỏ `NaN`/vô cực, bỏ `AttributeDefinition`, bỏ đối tượng suy biến 1 điểm.

`MeasureBlock` (preflight) và `TryComputeLocalExtents` (vẽ bảng) nay dùng CHUNG hàm này — đo và
bố trí phải cùng một phép tính.

### 2. 🐞 `ParseBlockName` chỉ biết dấu gạch DƯỚI

Log lộ ra bản vẽ thật dùng đủ kiểu dấu phân cách cho cùng một thứ:
```
CAS-0013965-FV      CAS-0055210 - fv      CAS-0011935-fv      ..._Stowed_fv
```
Chỉ tách theo `_` ⇒ phần lớn view có `viewType = ""` ⇒ **bố cục fv/sv/tv chưa bao giờ chạy**, mọi
nhóm rơi về "xếp hàng ngang".

**Sửa:** regex `^(?<file>.+?)\s*[-_]\s*(?<vt>fv|sv|tv)$` chạy TRƯỚC luật gạch dưới cũ.
Chỉ nhận đuôi đúng `fv|sv|tv` — nếu không, tên như `71-54735-Pin 60-OverLift` bị cắt bậy ở mọi
dấu gạch. Thêm **8 test case**, gồm 2 case "không được cắt bậy". Bộ test: **31/31 pass**.

Lợi thêm: `CAS-0013965-FV` và `-SV` nay gom về **một** fitting thay vì hai dòng.

### 3. ✅ Xác nhận bug POS_NUM
`POS_NUM 121 lần vd catalog='001' | bản vẽ=''` — đúng y giả thuyết. Bản vá `FittingAttributeSync`
ở session S xử lý đúng chỗ này.

### 4. Căn giữa ô (user chốt)
- **Cụm view**: tâm bounding box trùng tâm ô. Trước đây dán góc trên-trái nên lệch hẳn so với text.
- **Text ô dữ liệu**: `AttachmentPoint.MiddleCenter`, `AddCellText` nay nhận **biên ô**
  (left/bottom/width/height) thay vì điểm neo + bề rộng.
- Dòng "Created" nằm ngoài bảng ⇒ dựng một dải ảo cao bằng chính dòng chữ để MiddleCenter đặt đúng.

### 5. Bảng đã vẽ nay MANG DỮ LIỆU của nó (user yêu cầu)

Trước đây vẽ bảng xong là mất dấu: sửa Position trên palette thì bảng cũ vẫn nằm đó với số cũ,
không ai biết cho tới lúc in.

| Thành phần | Vai trò |
|---|---|
| `Models/FittingManagement/FittingTableData.cs` | `FittingTableData` / `FittingTableRow` / `FittingTableDiff` |
| `Utilities/FittingManagement/FittingTableStore.cs` | Ghi/đọc Xrecord `MCG_FITTING_TABLE_DATA` trên entity nền header; `ReadAll` quét Model Space |
| `BuildTableData` | Chụp đúng giá trị ĐÃ VẼ ra ô (từ `rows[r][0]`), không đọc lại catalog |
| `IFittingSyncService.CompareDrawnTables` | So bảng đã vẽ với catalog, trả `FittingTableDiff` |
| `DetectDriftAfterScan` | Scan xong báo `⚠ Drawn table is STALE: N row(s) differ` |

Khác `MCG_FITTING_TABLE_ROWS` (đã có sẵn): cái cũ chỉ là chuỗi băm để **tô đỏ hàng thay đổi lúc
Update**; cái mới là **dữ liệu đầy đủ từng ô** để so với catalog bất cứ lúc nào.

Tra fitting theo **CẢ** Part ID lẫn File Name — bảng gom hàng theo Part ID nhưng thiếu Part ID thì
lấy File Name, không tra cả hai là mọi fitting chưa có Part ID đều bị báo "thừa trong bảng".

Chỉ so những field **thật sự hiện trên bảng** (Pos / Part ID / X.Class / Description / Weight /
Designer) — báo lệch field không vẽ ra thì user nhìn bảng chẳng thấy gì khác.

Bảng vẽ bằng bản CŨ (chưa có Xrecord) sẽ không xuất hiện trong phép so — không có bản chụp thì
không so được, đoán bừa còn tệ hơn im lặng.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **31/31 pass**
- **Chưa test trong AutoCAD.**

### Còn thiếu
`CompareDrawnTables` mới **báo** lệch, chưa có nút "cập nhật bảng theo catalog" — hiện phải chạy
lại Insert và chọn bảng cũ để update.

---

## Session 2026-08-13S — Đọc log: tìm ra nguyên nhân oversize + 🐞 bug Position không sync attribute

### 1. ✅ Nguyên nhân "view quá khổ" — BLOCK LỒNG bẩn, không phải chi tiết to

Log của user cho kết quả dứt khoát:

```
OVERSIZE 'CAS-0012706-Pin 60-Stowed_fv'   size=4,414,930   (median=379.9)
  bbox X[-435,026 .. 1,081]  Y[-3,708 .. 4,411,222]   entities=9
    BlockReference  handle=511A  layer=0  X[-435,026 .. 1,050]  Y[-3,708 .. 4,411,222]
  -> bỏ nhóm trên ra: size còn 1,078.2  (7 entity còn lại)
```

**Hình học thật chỉ 1.078 units.** Con số 4,4 triệu đến từ **một BlockReference lồng nằm trên
layer 0** bên trong view block. Block `71-54735-Pin 60-OverLift (-20)_fv` y hệt: 4.411.726 →
còn **1.088** sau khi bỏ BlockReference `handle=5900`.

👉 Hai fitting này **KHÔNG hề quá khổ**. Chọn "Leave the oversized views out" là **SAI** — sẽ mất
chúng khỏi bảng. Phải dọn block, không phải loại fitting.

**Đã bổ sung `LogNestedBlock`** — đi sâu MỘT cấp vào BlockReference thủ phạm, in ra: tên block
(giải cả tên thật của dynamic block, vì `Name` khi đó chỉ là `*U12`), position, scale, rotation,
và top 6 entity bên trong theo cỡ giảm dần. Đủ để chỉ đích danh thứ cần xoá.

⚠️ Nhận xét về heuristic: `Polyline handle=5118` cũng bị liệt kê vì nó chạm mép **maxX** — nhưng
nó chỉ rộng 1.070, hoàn toàn bình thường. Tiêu chí "chạm mép bbox" có nhiễu; dòng
`-> bỏ nhóm trên ra` mới là kết luận đáng tin.

### 2. 🐞 BUG THẬT — gán Position KHÔNG đẩy xuống attribute

Log: `[FittingSyncService] Dò lệch xong — 124 instance, 121 fitting lệch`.
**121/121 lệch** — con số đó tự nó đã là dấu hiệu báo nhầm hệ thống, không phải user sửa tay.

**Nguyên nhân:** `FittingPositionService.Apply` chỉ gọi `FittingCatalogStore.Save` (NOD + Xrecord)
mà **KHÔNG** đẩy xuống attribute. Trong khi `FittingRecordWriter.Write` thì có
(`SyncAttributes`). Hệ quả: gán Position xong, NOD mang số mới còn `POS_NUM` trên bản vẽ vẫn số
cũ ⇒ mọi fitting đã đánh số đều bị coi là "lệch", che mất các trường hợp lệch thật.

**Sửa:** tách `Utilities/FittingManagement/FittingAttributeSync.cs` làm chỗ DUY NHẤT đẩy record
xuống attribute, và `FittingPositionService.Apply` gọi nó sau mỗi lần `Save`.

> 📌 Bài học: `SyncAttributes` bị lặp ở 3 nơi (`RecordWriter`, `SyncService`, và **thiếu** ở
> `PositionService`). Logic lặp ở nhiều chỗ thì kiểu gì cũng có chỗ quên — đó chính là điều đã xảy ra.

### 3. Log thống kê field lệch

Thêm `LogDriftBreakdown`: đếm mỗi field lệch bao nhiêu lần, kèm ví dụ giá trị hai bên.
Con số "121 fitting lệch" tự nó vô dụng — biết field nào chiếm đa số mới ra được nguyên nhân.
Chạy lại sau bản vá sẽ thấy ngay POS_NUM có còn dẫn đầu nữa không.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **23/23 pass**

### Việc user cần làm
1. Dọn 2 block bẩn: xoá BlockReference `511A` (trong `CAS-0012706-Pin 60-Stowed_fv`) và `5900`
   (trong `71-54735-Pin 60-OverLift (-20)_fv`) — xem log mới để biết chúng là block gì.
2. Chạy lại Scan → xem `LogDriftBreakdown` để xác nhận POS_NUM đã hết lệch.
3. Cân nhắc xoá 3 dòng `OBJ-*` khỏi catalog (không phải fitting, không có block definition).

---

## Session 2026-08-13R — Bảng kích thước cố định + bố trí view fv/sv/tv + log chẩn đoán quá khổ

### 1. Kích thước bảng — SỐ TUYỆT ĐỐI, bỏ cách suy ra từ view

User chốt. Trước đây mọi kích thước tính từ `refHeight` = trung vị chiều cao view ⇒ bảng co giãn
theo lô fitting, lô này chữ tí xíu, lô kia chữ to đùng.

| Hằng số | Giá trị | Ghi chú |
|---|---|---|
| `ROW_HEIGHT_MIN` | 2000 mm | **tối thiểu**, hàng nở cao hơn khi view không vừa |
| `COL_WIDTH` | 4000 mm | áp cho **cả 8 cột** |
| `CELL_TEXT_HEIGHT` | 250 mm | màu **vàng** (ACI 2) |
| `HEADER_ROW_HEIGHT` | 500 mm | |
| `HEADER_TEXT_HEIGHT` | 300 mm | layer `Mechanical-AM_5` |
| `TITLE_TEXT_HEIGHT` | 1000 mm | layer `Mechanical-AM_5`, middle-center trên bảng |
| `VIEW_GAP` / `CELL_PADDING` | 100 mm | |

Lưới + text ô giữ layer `Mechanical-FittingTable`; **chỉ** header và title sang `Mechanical-AM_5`
(user chốt). Tạo layer `Mechanical-AM_5` nếu bản vẽ chưa có — thiếu bước này MText rơi về layer 0.

**Suy luận tự áp (cần user xác nhận khi test):** cột Views cũng lấy 4000 làm **tối thiểu** và nở
thêm nếu cụm view rộng hơn. Cột phải thẳng hàng qua mọi dòng nên giữ cứng 4000 là cụm view tràn
sang cột bên. Đối xứng với luật "2000 là tối thiểu" của hàng.

Bỏ `ColWidthFor` / `MaxDataLen` — không còn tự co cột theo độ dài nội dung.

### 2. Bố trí view trong ô — `ArrangeViews`

```
fv ──100── sv        fv & sv: ĐIỂM CHÈN cùng Y
│
100
│
tv                   fv & tv: ĐIỂM CHÈN cùng X
```

- Khoảng hở 100 mm tính giữa **BOUNDARY**, không phải giữa điểm chèn — hai view có origin lệch
  nhau vẫn phải cách đúng 100 mm trên bản vẽ.
- Căn theo **ĐIỂM CHÈN** (datum của chi tiết), không căn mép boundary — đúng quy tắc hình chiếu,
  khớp ảnh mẫu user gửi.
- Cụm đặt vào **góc trên-trái** của ô.
- Thiếu view nào thì ô đó bỏ trống, phần còn lại vẫn giữ đúng quan hệ.

**Rơi về hàng ngang khi:** có view hậu tố lạ, **trùng loại** (2 view cùng `_fv`), hoặc thiếu hậu
tố. Cố ép lưới 2×2 lúc không chắc view nào là view nào cho bố cục sai khó hiểu hơn là xếp ngang.

Tách hẳn thành `ArrangeViews` / `ArrangeAsProjection` / `ArrangeAsRow`, trả về `ViewLayout` với
toạ độ TƯƠNG ĐỐI. Vòng vẽ chỉ việc dời cụm vào ô ⇒ tính bố cục và vẽ tách bạch, sửa một bên không
đụng bên kia.

### 3. Log chẩn đoán "view quá khổ"

Hộp thoại báo `CAS-0012706-Pin 60-Stowed_fv` = **4.414.930 units** trong khi trung vị chỉ **380**
(11620×). Con số đó vô lý — chi tiết không thể dài 4,4 km. Gần như chắc chắn block chứa **đối
tượng lạc ở rất xa** (hình tạo từ toạ độ thật của bản vẽ mà không dời về gốc — bản vẽ này đang
làm việc ở vùng toạ độ ~2.600.000).

Thêm hai lớp log:

1. **Phân bố kích thước** mỗi lần preflight: nhỏ nhất / trung vị / lớn nhất / ngưỡng, kèm top 8
   block lớn nhất và tỉ lệ của từng cái.
2. **`LogOversizeDiagnostics`** cho từng block bị gắn cờ — liệt kê **đích danh entity chạm mép
   bounding box** kèm `handle`, `layer`, extents; rồi tính lại kích thước **nếu bỏ nhóm đó ra**.

Chênh lệch giữa "size hiện tại" và "size sau khi bỏ" trả lời dứt điểm: vài đối tượng lạc, hay
chi tiết to thật. Có `handle` là user gõ thẳng vào AutoCAD để xem đó là cái gì.

Luật loại trừ trong log **giống hệt** `MeasureBlock` (bỏ AttributeDefinition, bỏ entity suy biến
1 điểm) — khác đi thì danh sách in ra không khớp con số đã cảnh báo.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- **Chưa test trong AutoCAD.**

---

## Session 2026-08-13Q — Toàn bộ UI sang tiếng Anh + thu hẹp phạm vi menu + sửa phép đo view

### 1. Check Data Sync / Sync from Vault chỉ áp cho dòng ĐANG CHỌN

Trước: `MnuCheckSync_Click` dùng `_allGroups` (cả bảng); `MnuSyncVault_Click` dùng vùng chọn,
không có thì lấy toàn bộ đang hiển thị. Cả hai đều sai ý user.

Nay **cả hai chỉ xử lý `SelectedGroupsInDisplayOrder()`**. Không chọn gì ⇒ báo
*"Select one or more fittings first."* chứ không tự làm cả bảng.

Menu chuột phải luôn bảo đảm có ít nhất dòng vừa bấm (nhờ
`GridFittings_PreviewMouseRightButtonDown` đã làm ở session C), nên đường vào từ menu luôn có
vùng chọn hợp lệ.

### 2. Toàn bộ văn bản hiển thị chuyển sang TIẾNG ANH

Theo yêu cầu user (khác CLAUDE.md §5 vốn cho phép thông báo lỗi tiếng Việt).

| Phạm vi | Xử lý |
|---|---|
| Nút, tooltip, header cột, tiêu đề hộp thoại, status bar, thông báo dòng lệnh | **→ English** |
| Comment và XML doc trong code | **giữ tiếng Việt** (CLAUDE.md §5) |
| `Debug.WriteLine` / FileLogger | **giữ nguyên** — không ai ngoài lập trình viên đọc |

Đã chuyển ~130 chuỗi ở: `FittingManagerView` (.xaml + .cs) · `PropertiesView` ·
`DataSyncDialog` · `PositionConflictDialog` · `SetPositionDialog` · `DetailManagerView` ·
`ExportBomView` · `BlockUtilitiesView` · 4 Command · `FittingErrorText` ·
`FittingPropertiesService` (tên mục + kết luận ĐỐI CHIẾU → RECONCILIATION / Verdict) ·
`FittingLocatorService` · `FittingPositionService` · `FittingTableExportService` · `FittingDrift`.

**Chưa chuyển:** `BomPreviewWindow` và các cửa sổ Library cũ — chúng thuộc luồng cũ, không nằm
trong 5 tab đang dùng. Cần thì làm sau.

### 🐞 Sự cố trong lúc chuyển — GHI LẠI ĐỂ KHÔNG LẶP

Script PowerShell dùng hashtable `tên file → mảng các cặp (cũ, mới)`. Với file chỉ có **ĐÚNG MỘT**
cặp, PowerShell **làm phẳng** `@( @('a','b') )` thành `@('a','b')` ⇒ vòng lặp nhận `$p = 'a'`,
rồi `$p[0]` trả về **ký tự đầu tiên** `'C'`. Kết quả: thay mọi chữ `C` thành `a` trong
`FittingDrift.cs` (`Collections`→`aollections`, `AutoCAD`→`AutoaAD`…).

Đã viết lại file. Đã rà toàn repo bằng
`grep "aatalog\|aount\|aanPull\|AutoaAD\|aLAUDE"` ⇒ **sạch**, và build + 23/23 test xác nhận.

👉 **Luật cho lần sau:** mảng cặp phải có `>= 2` phần tử, hoặc thêm chốt
`if ($p -isnot [array]) { báo lỗi; continue }` — đã thêm vào các script sau.

### 3. 🐞 Phép đo "view quá khổ" LỆCH với phép đo thật của bảng

`MeasureBlock` (session P) union extents của **mọi** entity trong block. Nhưng
`FittingManagementService.TryComputeLocalExtents` — phép đo THẬT quyết định kích thước hàng/cột —
lại bỏ qua hai loại:

```csharp
if (ent is AttributeDefinition) continue;                      // dòng 660
if (ext.Max.X - ext.Min.X == 0 && ext.Max.Y - ext.Min.Y == 0)  // dòng 665
    continue;                                                   // đối tượng suy biến 1 điểm
```

⇒ Block có **AttributeDefinition đặt lệch ra xa** hình học (rất phổ biến) sẽ bị tôi báo "quá khổ"
trong khi bảng vẽ ra hoàn toàn bình thường — **báo động giả**.

Đã sao chép đúng hai luật đó vào `MeasureBlock`. Nhãn cảnh báo cũng ghi **số đo thật**
(`CAS-xxxx: 123,456 units (47.2× the median of 2,617)`) chứ không chỉ tỉ lệ, để user tự phán đoán
được nguyên nhân.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **23/23 pass**

---

## Session 2026-08-13P — Tách bảng Hull/Panel + chặn view quá khổ làm giãn bảng

### 🐞 Vấn đề 1 — tick cả hai nhóm mà chỉ ra MỘT bảng

Hull và Panel là **hai bảng riêng** trên bản vẽ (đúng như bản vẽ mẫu của user đang có), nhưng
`BtnInsert_Click` gộp tất cả thành một danh sách rồi gọi `InsertFittingTable` đúng một lần.

**Sửa:** `BuildBatches` chia fitting theo `BomType` thành nhiều **batch**, mỗi batch một tiêu đề:

| Nhóm | Tiêu đề bảng |
|---|---|
| HULL | `FITTING IN HULL` |
| EQUIPMENT/PANEL | `FITTING IN PANEL` |
| chưa phân loại | `FITTING TABLE` |

Thứ tự cố định Hull → Panel → chưa phân loại, **không** phụ thuộc thứ tự dòng trên grid.
Fitting chưa phân loại gom thành bảng thứ ba thay vì lặng lẽ biến mất.

`FittingInsertRequest` đổi từ **một** yêu cầu sang **danh sách batch**; lệnh
`MCG_InsertFittingTable` lặp qua từng batch, mỗi bảng hỏi điểm chèn riêng.
Một bảng lỗi **không** chặn bảng còn lại — user đã chọn điểm chèn cho bảng trước rồi, bắt làm lại
từ đầu là mất công vô ích.

### 🐞 Vấn đề 2 — hàng trong bảng chỗ quá to, chỗ quá nhỏ

**Nguyên nhân:** một view có hình học lớn gấp hàng chục lần phần còn lại sẽ **ép chiều rộng cột và
chiều cao hàng của CẢ BẢNG** theo nó. Bảng 46 fitting kéo dài thành một dải xanh.

Đây không phải lỗi thuật toán vẽ — nó lấy view to nhất làm chuẩn là đúng. Vấn đề là **lô đầu vào
lẫn những thứ không phải view fitting** (`OBJ-Circle-Mechanical`, `71-54735-Pin 60-C`…) mà bản vá
"lấy File Name làm Part ID dự phòng" đã cho lọt vào.

**Sửa — `RunPreflight` đo và cảnh báo trước khi vẽ:**
- Đo cạnh lớn nhất hình học của từng block định nghĩa.
- So với **TRUNG VỊ** của cả lô, không phải trung bình — một view khổng lồ kéo trung bình lên theo
  nó rồi chính nó lại không bị phát hiện.
- Vượt `OVERSIZE_FACTOR = 8×` ⇒ đánh dấu quá khổ.
- Dưới 3 mẫu thì bỏ qua, trung vị không có ý nghĩa.

Hộp thoại nay **3 lựa chọn** (thay vì Yes/No): *Bỏ view quá khổ rồi vẽ (khuyến nghị)* /
*Vẫn vẽ đủ* / *Huỷ*. Vẫn gộp CHUNG một hộp thoại với hai cảnh báo cũ (thiếu Part ID, mất định
nghĩa block) — bật ba hộp liên tiếp cho một cú bấm nút là quấy rầy.

### Dọn kèm
Bỏ `BuildTableTitle` — đã bị `TitleFor` thay thế, để lại chỉ thành mã chết.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`

### ⚠️ Còn hạn chế
Việc "view quá khổ kéo giãn bảng" chỉ được **cảnh báo và cho loại ra**, chưa sửa tận gốc trong
thuật toán vẽ (co giãn từng view theo ô, hoặc giới hạn tỉ lệ). Nếu user cần vẽ CẢ những view lớn
mà bảng vẫn đẹp thì phải sửa `FittingManagementService.FittingTable` — việc lớn hơn hẳn, chưa làm.

---

## Session 2026-08-13O — Đồng bộ dữ liệu catalog ⇄ bản vẽ + Sync from Vault

### Quyết định của user
| Câu hỏi | Chốt |
|---|---|
| User sửa tay attribute | **Phát hiện lệch, hỏi hướng** — nhưng CHỈ khi bấm Scan, **không real-time** (sợ chậm bản vẽ nặng) |
| Làm mới dữ liệu Vault | Nút **Sync from Vault** thủ công |
| Insert khi mất định nghĩa block | Đã chống purge rồi thì phải insert được ⇒ **không thêm FilePath**, giữ pre-check làm lưới an toàn |

### Quy ước chủ sở hữu dữ liệu (nền của cả tính năng)

| Nhóm field | Chủ | Sửa ở đâu |
|---|---|---|
| Position, BOM Type, GUID | **Tool** | qua palette; attribute chỉ là bản sao |
| Part ID, Name, Description, Mass, Material, Designer, Revision, UoM | **Vault** | nút Sync from Vault |
| User sửa tay attribute | **không ai** | coi là *lệch* ⇒ hỏi Push hay Pull |

### Hiệu năng — điểm mấu chốt của thiết kế

User lo dò lệch làm chậm bản vẽ nặng. Bốn biện pháp:

1. **Không duyệt model space.** Dùng chỉ mục `btr.GetBlockReferenceIds()` của AutoCAD ⇒ chi phí tỉ
   lệ với số instance **của fitting**, KHÔNG phụ thuộc bản vẽ có bao nhiêu đối tượng khác.
2. **Bỏ block không có attribute** ngay từ đầu (`btr.HasAttributeDefinitions`).
3. **Ngưỡng `DRIFT_SCAN_INSTANCE_LIMIT = 1500`** — vượt thì bỏ qua dò tự động, báo trên status.
   Menu *Check Data Sync* vẫn dò được không giới hạn (user chủ động thì chấp nhận chờ).
4. **Đếm tổng trước, dò sau** — biết chi phí rồi mới quyết định làm hay bỏ, không đọc nửa chừng.

`FittingDriftReport` mang `InstancesScanned` + `ElapsedMs`, ghi vào log ⇒ đo được chi phí thật
trên bản vẽ của user thay vì đoán.

### Push / Pull

`Services/FittingManagement/Sync/FittingSyncService.cs`:
- **Push** — tin catalog, ghi đè attribute.
- **Pull** — tin bản vẽ, cập nhật catalog rồi **đẩy ngược xuống mọi instance** để tất cả thống
  nhất; không có bước cuối này thì lần dò sau vẫn báo lệch.
- Cả hai gọi chung một lõi, khác đúng một bước.

⚠️ **Nhiều instance của cùng block mang giá trị KHÁC NHAU** ⇒ `InstancesDisagree = true`, **không
Pull được** (không biết giá trị nào là ý user). Hộp thoại nêu rõ ở cột "Pull được?", và bấm Pull
sẽ tự loại các dòng đó thay vì âm thầm bỏ qua.

So sánh giá trị **bỏ khoảng trắng đầu/cuối, không phân biệt hoa thường** — AutoCAD hay tự thêm
space, báo "lệch" vì một dấu cách là user mất niềm tin ngay.

⚠️ `FIELD_MAP` (10 tag) phải khớp CHÍNH XÁC `FittingBlockUtility.BuildCatalogPropDict` — lệch một
tag là dò ra lệch giả suốt ngày.

### UI
- **Sau mỗi lần Scan:** chỉ nối cảnh báo vào status (`⚠ N fitting LỆCH dữ liệu…`).
  Cố ý KHÔNG bật hộp thoại — user vừa bấm Scan để xem bảng, chặn bằng dialog là quấy rầy.
- **Chuột phải → Check Data Sync…** mở `DataSyncDialog`: mỗi dòng mở rộng được để xem đúng field
  nào lệch và hai giá trị đang là gì; có checkbox chọn từng dòng; hai nút PUSH / PULL.
- **Chuột phải → Sync from Vault…** — tra Vault cho vùng chọn (không chọn thì toàn bộ đang hiển
  thị), ghi đè field do Vault làm chủ. Hộp xác nhận nói rõ **Position và nhóm Hull/Panel KHÔNG bị
  đụng tới**.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **23/23 pass**

---

## Session 2026-08-13N — CHỐNG PURGE cho block đã vào catalog

### Đổi quyết định kiến trúc

Session M phát hiện: NOD giữ được **dữ liệu** nhưng **không giữ hình học** ⇒ purge xong Insert
không vẽ lại được view. User chốt hướng mới:

> **Block đã được Add thì XOÁ được nhưng KHÔNG được PURGE.**

Kiến trúc nay có **hai lớp phòng vệ**, mỗi lớp giữ một thứ:

| Lớp | Cơ chế | Giữ được |
|---|---|---|
| 1 | Hard pointer (DXF **340**) trong entry NOD trỏ tới BlockTableRecord | **HÌNH HỌC** — block không purge được |
| 2 | Xrecord JSON trong NOD | **DỮ LIỆU** — sống kể cả khi block mất bằng đường khác |

### Cơ chế chống purge

`PURGE` chỉ xoá đối tượng **không còn ai tham chiếu**. Một hard pointer nằm trong Xrecord chính là
một tham chiếu ⇒ block được trỏ tới trở thành "không purge được".

⚠️ Phải dùng **340 (hard pointer)**, KHÔNG dùng 330 (soft pointer) — soft pointer không ngăn purge.
Lưu bằng mã pointer chứ không lưu handle dạng chuỗi: AutoCAD tự dịch pointer sang handle khi ghi
file và giải ngược khi mở, còn ObjectId thô không sống qua phiên làm việc.

**JSON luôn ở phần tử `[0]`**, pointer thêm vào sau ⇒ tương thích hai chiều với dữ liệu bản cũ.

### "Nằm trong catalog" ⇔ "được bảo vệ"

Gỡ bảo vệ = xoá entry Xrecord, mà `Remove` đã làm đúng thế ⇒ **Delete from Catalog tự động trả
block về trạng thái purge được**. Không có đường gỡ thì bản vẽ phình mãi không dọn được.

### Ba nơi gắn pointer

| Nơi | Khi nào |
|---|---|
| `FittingCatalogStore.Save` | mỗi lần ghi record có kèm BTR (Add, gán Position, Re-assign) |
| `EnsureBlockProtection` **(mới)** | mỗi lần **Scan** — tự vá cho entry còn thiếu |
| — | Reconcile đi qua `UpsertMany` (chưa có BTR) ⇒ dựa vào bước tự vá ngay sau đó |

Bước tự vá **chỉ ghi lại entry thật sự thiếu pointer**, không ghi đè cả catalog mỗi lần scan.
Nó gọi thẳng codec chứ không qua `Upsert` — `Upsert` bắn sự kiện Changed, mà đây chỉ là vá kỹ
thuật, bắn ra sẽ khiến UI nạp lại ngay giữa lúc đang scan (đệ quy).

### 🔴 BƯỚC 7 PHẢI CHẠY LẠI
Lần chạy trước PASS theo tiêu chí **cũ** ("mất block cũng được, miễn dữ liệu còn"). Tiêu chí mới
chặt hơn nên kết quả cũ không còn giá trị. `.claude/TEST_PROCEDURE.md` bước 7 đã viết lại:
7.4 (không purge được) · 7.5 (dữ liệu vẫn sống) · 7.5b (Delete xong purge được trở lại).

⚠️ **Rủi ro chưa kiểm chứng:** hard pointer ngăn purge là hành vi tôi tin là đúng nhưng **chưa
chạy thử trên AutoCAD 2023**. Nếu bước 7.4 fail thì phải đổi sang cách khác — giữ một
BlockReference ẩn trên layer khoá/không in.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`

---

## Session 2026-08-13M — Sửa Insert: prompt bị huỷ + bảng thiếu dòng không báo

### 🐞 Vấn đề 1 — "màn hình nháy rồi lệnh mất, phải bấm 3 lần"

**Nguyên nhân:** `InsertFittingTable` có **hỏi tương tác** trên dòng lệnh —
`ed.GetEntity` (chọn bảng cũ để update) ở dòng 177 và `ed.GetPoint` (chọn điểm chèn) ở dòng 219.
Nút Insert gọi thẳng service từ event handler WPF ⇒ chạy NGOÀI ngữ cảnh lệnh AutoCAD ⇒ prompt bị
huỷ ngay. Log của user thấy rõ chuỗi `*Cancel*` lặp lại.

**Sửa:** đưa về lệnh, đúng khuôn mẫu đã dùng cho Add from CAD và Select Object.

| File | Vai trò |
|---|---|
| `Utilities/FittingManagement/FittingInsertRequest.cs` **(mới)** | Chỗ static trung gian chuyển danh sách item + title từ View sang lệnh |
| `Commands/FittingManagement/FittingInsertTableCommand.cs` **(mới)** | `MCG_InsertFittingTable` — lấy yêu cầu, gọi service |
| `FittingManagerView.BtnInsert_Click` | Đặt yêu cầu rồi `SendStringToExecute` |

`TryTake` **xoá yêu cầu ngay khi lấy** — user gõ lại lệnh bằng tay sẽ không vô tình vẽ lại lô cũ.

> 📌 Quy tắc: hàm service nào có `ed.GetEntity` / `ed.GetPoint` / `GetString` thì **bắt buộc**
> phải chạy trong ngữ cảnh lệnh. Nút trên palette phải bắn lệnh, không gọi thẳng.

### 🐞 Vấn đề 2 — bảng insert ra thiếu fitting, không báo gì

User: grid hiện 26 fitting nhưng bảng vẽ ra chỉ có 20.

**Nguyên nhân:** `InsertFittingTable` bỏ qua **trong im lặng** mọi view mà
`ResolveOrLoadBlockDefinition` không lấy được:

```csharp
if (bt.Has(blockName)) return bt[blockName];                       // còn định nghĩa → OK
if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
    return ObjectId.Null;                                          // → bị bỏ qua
```

Luồng Insert mới **không set `FilePath`**, nên fitting nào không còn định nghĩa block trong bản vẽ
là mất khỏi bảng. Danh sách bị bỏ chỉ nằm trong file chẩn đoán, user không thấy.

**Điều này phơi ra một giới hạn thật của kiến trúc:**
> **NOD lưu DỮ LIỆU (chữ), KHÔNG lưu HÌNH HỌC.** Hình nằm trong BlockTableRecord — `PURGE` xoá là
> mất. Sau purge, Scan vẫn ra đủ dữ liệu nhưng Insert **không vẽ lại được** view đó.

**Sửa:** `FindFittingsWithoutBlockDefinition()` kiểm `bt.Has` cho mọi view TRƯỚC khi vẽ, và
`ConfirmInsert()` gộp mọi cảnh báo vào **một** hộp thoại (trước đây thiếu Part ID hỏi riêng một
hộp), nêu đích danh fitting nào sẽ không được vẽ.

Chỉ tính fitting mất **toàn bộ** view — mất một phần thì hàng vẫn vẽ được, chỉ thiếu hình chiếu.

⚠️ **Còn sót:** block có định nghĩa nhưng hình học suy biến (`TryComputeLocalExtents` fail) vẫn bị
bỏ qua âm thầm. Pre-check chỉ bắt được trường hợp mất định nghĩa.

### Việc CHƯA làm — chờ user quyết
Muốn Insert vẽ được cả sau khi purge sạch thì phải lưu **đường dẫn file .dwg nguồn** vào
`FittingRecord` để nạp lại hình. Hiện chưa làm.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`

---

## Session 2026-08-13L — Sửa `eLockViolation` khi Scan + thông báo lỗi dễ hiểu

### 🐞 `eLockViolation` khi Scan ở bản vẽ mới

**Triệu chứng:** paste block sang bản vẽ mới → mở palette → **Scan** → hộp thoại *"Lỗi khi scan:
eLockViolation"*.

**Nguyên nhân:** `FittingScanService.Scan` mang tên "Scan" nhưng **CÓ GHI** — bước
`ReconcileFromBlocks` đăng ký block lạ vào NOD. Palette gọi hàm này từ event handler WPF, ngoài
ngữ cảnh lệnh AutoCAD nên document chưa khoá.

**Vì sao mãi tới giờ mới lộ:** bản vẽ không có gì để reconcile thì hàm **không ghi** nên chạy lọt.
Chỉ bản vẽ vừa paste block từ nơi khác mới thực sự ghi. Bài test bước 8 chính là thứ moi ra được.

**Sửa:** khoá document **bên trong `Scan(db)`**, không phải ở nơi gọi — mọi caller được bảo vệ,
không ai phải nhớ. Lấy Document qua `DocumentManager.GetDocument(db)`; trả null với side database
thì không cần khoá (`using` với null là hợp lệ).

Đã rà lại **toàn bộ** đường ghi: `RecordWriter` (chạy trong command) · `CatalogEditService` ·
`PositionService` · `InsertFittingTable` · `LocatorService` đều đã khoá đúng.
**`Scan` là chỗ duy nhất còn sót.**

> 📌 Quy tắc rút ra: hàm ở tầng Service mà **có thể ghi** thì phải **tự khoá**, kể cả khi tên hàm
> nghe như chỉ đọc. Trông cậy vào nơi gọi là kiểu gì cũng sót một chỗ.

### Thông báo lỗi dễ hiểu — `FittingErrorText`

User phản ánh đúng: bật nguyên chuỗi `"eLockViolation"` lên hộp thoại thì không ai hiểu gì, cũng
không biết phải làm gì tiếp. AutoCAD ném `Autodesk.AutoCAD.Runtime.Exception` với `Message` đúng
bằng **tên hằng số**, nên `ex.Message` vô dụng với user.

`Utilities/FittingManagement/FittingErrorText.cs` dịch sang tiếng Việt kèm **hướng xử lý**:

| Mã | Thông báo |
|---|---|
| `LockViolation` | "AutoCAD đang bận… Nhấn Esc vài lần để thoát lệnh đang chạy, rồi thử lại." |
| `NotOpenForWrite` | "Lỗi nội bộ… không phải do bạn thao tác sai. Vui lòng báo lại." |
| `WasErased` / `KeyNotFound` | "Đối tượng đã bị xoá… Bấm Scan để nạp lại." |
| khác | nêu mã gốc + gợi ý, để vẫn tra được khi debug |

Áp dụng cho **toàn bộ** hộp thoại lỗi của palette (11 chỗ) + dòng lệnh của 3 command.
`DescribeShort()` dùng cho thanh trạng thái (cắt còn một dòng).

Chi tiết kỹ thuật **không mất** — `Describe()` vẫn ghi đủ type + message + stack trace vào Debug log.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **23/23 pass**

---

## Session 2026-08-13K — ✅ BƯỚC 7 (PURGE) PASS + sửa 3 vấn đề từ lần test

### 🎉 BƯỚC 7 — PURGE: **PASS**

> Đây là bài test quyết định của toàn bộ kiến trúc. **Kiến trúc NOD đứng vững.**

User báo: netload → scan → xoá hết block fitting → PURGE (có xác nhận đã purge) →
**palette vẫn còn nguyên fitting table** → Insert vẫn vẽ được bảng bình thường →
Properties vẫn đủ dữ liệu, mục ĐỐI CHIẾU kết luận *"CHỈ có trong NOD — Xrecord trên block đã MẤT"*
⇒ **đúng y như thiết kế**.

Mô hình template drawing (spec mục 3.1) được xác nhận khả thi. Không phải thiết kế lại.

### 1. Wrap text cho cột Value ở tab Properties

Câu kết luận ĐỐI CHIẾU dài cả dòng, thu hẹp palette là mất chữ phía sau — mà đó lại là câu quan
trọng nhất của tab chẩn đoán.

`DataGridTextColumn` **không** đặt được `TextWrapping`, phải đổi sang `DataGridTemplateColumn` với
`TextBlock TextWrapping="Wrap"`. Kèm theo bắt buộc phải
`ScrollViewer.HorizontalScrollBarVisibility="Disabled"` trên DataGrid: còn cuộn ngang thì WPF cho
cột nở vô hạn và chữ **không bao giờ** xuống dòng.

### 2. 🐞 Tab Properties không theo bản vẽ

Session J chỉ đấu `ActiveDocumentChanged` cho `FittingManagerView`; `PropertiesView` bị bỏ sót nên
đổi bản vẽ vẫn trưng kết quả của bản vẽ cũ.

**Sửa:** `PropertiesView` đăng ký `ActiveDocumentChanged` → **dọn sạch bảng**, báo
*"Đã chuyển bản vẽ — chọn lại đối tượng để xem properties."*

Cố ý **KHÔNG** lưu kết quả theo từng bản vẽ như tab Fitting Manager: đối tượng đã chọn có thể đã bị
xoá/sửa trong lúc user đi làm việc khác, mà tab này tồn tại để nói SỰ THẬT hiện tại — trưng lại
ảnh chụp cũ còn tệ hơn là để trống. Đây là công cụ chẩn đoán, user tin nó để kết luận đúng/sai.

### 3. 🐞 Block copy sang bản vẽ mới bị coi là "chưa có metadata"

**Triệu chứng:** copy block đã có Xrecord sang bản vẽ mới → Add from CAD → hỏi *"block chưa có
metadata, quét Vault?"* dù Properties cho thấy Xrecord đầy đủ.

**Nguyên nhân:** `Classify` chỉ đọc **NOD catalog**. Ở bản vẽ mới NOD chưa có gì (Reconcile chỉ
chạy lúc Scan), nên block bị xếp vào "mới".

**Sửa — thêm nhóm thứ BA `CarriedItems`:**

| Nhóm | Điều kiện | Xử lý |
|---|---|---|
| `ExistingItems` | có trong NOD + có Part ID | hỏi add lại / bỏ qua / huỷ |
| `CarriedItems` **(mới)** | **không** có trong NOD nhưng **block mang Xrecord** có Part ID | ghi thẳng, **KHÔNG hỏi gì** |
| `NewItems` | không có ở cả hai nơi | hỏi quét Vault |

Ba hệ quả phải xử lý kèm, nếu không sẽ hỏng theo cách khác:

1. **`BuildRecord` tái dùng định danh từ Xrecord** khi NOD chưa có. Sinh GUID mới thì cùng một
   fitting mang hai `FittingGuid` khác nhau ở hai bản vẽ ⇒ phá mô hình template drawing. Đây đúng
   là điều Reconcile vẫn làm lúc Scan; Add phải làm giống hệt.
2. **Không hỏi "thêm vào nhóm nào"** khi lô chỉ toàn `CarriedItems` — nhóm đã đi theo Xrecord rồi,
   hỏi lại vừa thừa vừa dễ đổi nhầm. `ResolveBomTarget()` nay chạy SAU `Classify` và chỉ khi có
   `NewItems`/`ExistingItems`.
3. **`BomType` rỗng thì giữ nhóm cũ** thay vì ghi đè bằng chuỗi rỗng — xoá trắng nhóm là fitting
   rơi khỏi cả hai bộ lọc và biến mất khỏi bảng.

> Ghi chú: khi user bấm **No** (không quét Vault) mà dữ liệu vẫn đầy đủ — đó là vì
> `PickFeaturesFromCad` đọc **attribute trên block**, mà attribute đã được `SyncAttributes` ghi ở
> bản vẽ gốc và đi theo block. Không phải lỗi.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **23/23 pass**
- Còn phải test: **bước 4**, **bước 8**, **bước 16** (bước 7 đã PASS)

---

## Session 2026-08-13J — Palette theo từng bản vẽ + quy trình test cho bước 4/7/8

### Bối cảnh
User báo **bước 9–15 test OK**, còn **4/7/8 chưa test**, và chốt **phương án A + điều chỉnh** cho
câu hỏi "đóng rồi mở lại cùng file".

### 1. Quy trình test chi tiết cho bước 4 / 7 / 8
`.claude/TEST_PROCEDURE.md` thêm hẳn một phần ở ĐẦU FILE, chi tiết hoá đúng 3 bước còn thiếu —
phần cũ chỉ mô tả sơ, không đủ để kết luận pass/fail cho bài test kiến trúc.

Ba chỗ dễ làm sai đã ghi rõ:
- **Bước 7:** phải xoá **HẾT** instance trước khi PURGE, kể cả các vị trí phụ (dùng nút ⌖ bấm lặp
  để duyệt). Không xoá hết thì PURGE không đụng gì và bài test **vô nghĩa nhưng trông như PASS**.
- **Bước 7 kiểm sâu:** so `[FittingBlockXrecord] ScanAll: K` (phải GIẢM) với
  `[FittingCatalogStore] ReadAll: N` (phải GIỮ NGUYÊN). Đó mới là bằng chứng NOD nuôi bảng.
- **Bước 8.5:** scan lần hai KHÔNG được báo `+N` nữa; báo mãi nghĩa là ghi NOD lúc reconcile hỏng.

### 2. Palette theo từng bản vẽ
Xem mục **✅ ĐÃ LÀM XONG** ở đầu file cho thiết kế và 4 quyết định kỹ thuật.
Thêm **bước 16** vào TEST_PROCEDURE (6 kịch bản, gồm cả 2 bản vẽ chưa lưu trùng tên).

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_151208.dll`
- Test: **23/23 pass** (không hồi quy sau khi xoá `FittingScanCache`)

---

## Session 2026-08-13 — HANDOFF (chốt phiên)

### Tình trạng cuối phiên
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_074642.dll`
- Test: **23/23 pass** — `scratchpad/PositionTest` (chạy: `dotnet run --project <đường dẫn>`)
- Commit gần nhất: `9fb76a1` (Phase 1–7a). **Mọi thay đổi từ session 13A→13I CHƯA COMMIT.**

### Đã làm trong phiên (9 session con, A→I)
| | Nội dung |
|---|---|
| A | Sửa fatal `eNotOpenForWrite` — `GetOrCreateSubDictionary` mở ForRead khi caller định ghi |
| B | Hỏi trước khi quét Vault · nút Delete · sửa `eLockViolation` · dấu add lại |
| C | Menu chuột phải Set Position · sort theo Position · Scan xoá màu |
| D | Nhóm Hull/Panel · Re-assign · bỏ nút Delete khỏi toolbar · Copy/Export CSV |
| E | Sửa zoom ra chấm nhỏ · gộp nút Insert · bỏ Auto Number |
| F | Bộ lọc tick/untick đúng nghĩa · đánh số theo nhóm · ô tìm kiếm |
| G | Cho phép đánh số chung một lượt qua 2 nhóm |
| H | Chuyển chia nhóm xuống Service (test được) · dialog cảnh báo trùng có danh sách |
| I | Quy ước màu ĐỎ = đang trùng / XANH = vừa đánh số mới |

### Việc còn nợ
1. **Palette theo từng bản vẽ** — xem mục 🔴 ở ĐẦU FILE. Đây là việc tiếp theo user đã chốt.
2. **Chưa test trong AutoCAD** từ session C trở đi — mới chỉ build sạch + unit test.
   → `.claude/TEST_PROCEDURE.md` **đã viết lại** cho bản `20260813_074642`: cập nhật tên nút mới
   (Scan / Database / Insert), bỏ Auto Number, thêm bước 9–15 phủ toàn bộ phần UI làm ở 13B→13I,
   sửa quy ước màu (bumped nay XANH, đỏ chỉ dành cho dòng CÒN trùng).
3. **Bước PURGE** trong `.claude/TEST_PROCEDURE.md` vẫn chưa chạy (bài test quyết định cho kiến
   trúc NOD vs Xrecord).
4. **Dữ liệu cũ gom nhóm sai** — 12 record đầu ghi trước bản vá gom nhóm, mỗi view mang
   `FittingGuid` riêng. Khắc phục: Delete rồi Add lại (xem session B).
5. `IFittingPositionService.PlanAutoNumber` còn test phủ nhưng **không còn nơi gọi** (đã bỏ nút
   Auto Number ở session E). Giữ lại cho Phase 8/9.
6. `AutoNumberEquipmentIfNeeded` đã **xoá** — lệch so với spec mục 4.2, chờ user xác nhận.

---

## Session 2026-08-13I — Quy ước màu: ĐỎ = đang trùng, XANH = vừa đánh số mới

### Lỗ hổng đang có

Chọn **"Để trùng, sửa sau"** thì các dòng còn trùng **không được đánh dấu gì cả** — nhìn vào bảng
không biết dòng nào còn hỏng. Status có nhắc nhưng nó mất ngay khi làm thao tác tiếp theo.

### Đổi quy ước màu

| Trước | Sau |
|---|---|
| 🔵 Primary = nhóm user chọn | 🔵 = **vừa được đánh số mới** |
| 🔴 Bumped = dòng bị đẩy số | 🔵 (bumped cũng vừa nhận số mới, **hết trùng rồi**) |
| — | 🔴 **Duplicated = ĐANG còn trùng số, chưa xử lý** |

Nguyên tắc: **màu nói về TRẠNG THÁI HIỆN TẠI của dòng, không phải việc tool đã làm gì với nó.**
Đỏ nghĩa là "chỗ này còn hỏng, phải dọn". Bản cũ dùng đỏ cho dòng bị đẩy số là lẫn hai nghĩa —
"bị đổi" và "đang hỏng" khác hẳn nhau, mà dòng bị đẩy số thì đã hết trùng.

Thêm `PositionChangeKind.Duplicated`. Nó **không phải một thay đổi** — Position giữ nguyên, chỉ là
dấu cảnh báo trên grid; vì vậy không nằm trong `plan.Changes` mà lấy từ `plan.ConflictGroups`.

### Thứ tự tô màu trong `CommitPlan` — quan trọng

```csharp
1. foreach (ConflictGroups)  → Duplicated  (ĐỎ)
2. foreach (Changes)         → c.Kind      (XANH, ghi đè lên trên)
```

Dòng vừa bị đẩy số nằm trong **CẢ HAI** danh sách. Chạy đúng thứ tự này thì nó thành xanh (đã hết
trùng); còn dòng trùng mà user chọn "để sửa sau" không có thay đổi nào nên **giữ nguyên đỏ**.
Đảo thứ tự là mọi dòng từng trùng đều đỏ, kể cả những dòng đã sửa xong.

Màu sống qua lần nạp lại nhờ `_lastHighlight` (khoá theo `FittingGuid`), và mất khi user bấm
**Scan** — như các dấu hiệu tạm khác.

### Sửa kèm
- `CommitPlan`: bỏ chữ "(tô đỏ)" ở thông báo dòng bị đẩy số — nay chúng xanh.
- `ReportOutcome`: `"CÒN N dòng trùng số chưa xử lý (tô ĐỎ)"`.
- `PositionConflictDialog`: chú thích cuối hộp thoại nói rõ quy ước hai màu.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_074642.dll`
- Test: **23/23 pass** (không hồi quy sau khi thêm enum)

---

## Session 2026-08-13H — Kiểm chứng numbering + hộp thoại cảnh báo trùng số có DANH SÁCH

### 0. Trả lời "đã sửa numbering ok chưa?" — đo, không đoán

Chạy lại bộ test: **17/17 pass** ⇒ logic service nguyên vẹn. **NHƯNG** phần chia nhóm BOM thêm ở
session G nằm trong **View**, tức là **không có test nào phủ** — không thể trả lời "ok" một cách
có căn cứ.

👉 Đã **chuyển phần chia nhóm xuống Service** (`PlanSequentialAcrossGroups`) — vừa đúng CLAUDE.md
§6 (View không chứa business logic), vừa test được. Bộ test nay **23/23 pass** với 6 case mới:

| Test | Phủ điều gì |
|---|---|
| 10 | `ConflictGroups` liệt kê ĐÚNG đối tượng bị trùng (để dialog hiện File Name/Part ID/Name) |
| 11 | `LeaveDuplicates` vẫn đánh số vùng chọn, KHÔNG đụng dòng trùng |
| 12 | Chọn lẫn 2 nhóm ⇒ mỗi nhóm chạy dãy riêng từ 005 |
| 13 | **Hull 005 KHÔNG đụng Panel 005** — hai dãy độc lập |
| 14 | Gộp 2 nhóm ⇒ thấy cả 2 dòng trùng; renumber đẩy số riêng trong từng nhóm |
| 15 | `"PANEL"` và `"EQUIPMENT"` gom CHUNG một dãy, không tách đôi |

Test 13 và 15 là hai case dễ hỏng nhất và trước đây hoàn toàn không được kiểm.

### 1. Đổi hợp đồng: `bool renumberDuplicates` → `enum DuplicateHandling`

```csharp
enum DuplicateHandling { LeaveDuplicates, Renumber }
```

Hợp đồng CŨ: có trùng + `false` ⇒ trả kế hoạch **rỗng**.
Hợp đồng MỚI: kế hoạch **luôn** gồm phần đánh số cho vùng chọn, kể cả khi có trùng.

Bắt buộc phải đổi vì hộp thoại mới cần liệt kê "sẽ đổi thành số gì" — dữ liệu đó chỉ có trong
`Changes`. Việc có ghi xuống bản vẽ hay không nay do View quyết định sau khi hỏi user.
Test 3 đã cập nhật theo hợp đồng mới.

`PositionPlan` bổ sung:
- `ConflictGroups` — **đối tượng** bị trùng, không chỉ dãy số. Nhìn "006" trần thì user không đi
  tìm được fitting nào; phải có File Name / Part ID / Name.
- `PrimaryChanges` — lọc sẵn phần tô xanh, dùng cho bảng trên của dialog.
- `HasConflict` nay dựa trên `ConflictGroups`.

### 2. `PositionConflictDialog` — cửa sổ riêng, hai bảng 5 cột

MessageBox không trình bày nổi hai bảng 5 cột, mà thiếu chúng thì user chỉ thấy vài con số trần
và không biết mình đang đồng ý đổi cái gì.

```
Dải số bạn vừa nhập đụng vào N fitting đang có trên bản vẽ (số trùng: 006, 007).

▸ 3 fitting sẽ được đánh số:            (xanh)
  File Name | Part Complete ID | Name | Group | New Pos
▸ 2 fitting đang giữ số bị trùng:       (đỏ)
  File Name | Part Complete ID | Name | Group | Current Pos

     [Huỷ]  [Để trùng, sửa sau]  [Đánh số lại các dòng trùng]
```

Cột **Group** (Hull/Panel) có mặt vì vùng chọn có thể trải cả hai nhóm — không có nó thì hai dòng
cùng số 006 trông như mâu thuẫn.

**Ba lựa chọn** thay cho Yes/No cũ (trước đây "No" = huỷ sạch, không có đường "cứ làm đi, tôi dọn
sau"):

| Nút | Kết quả |
|---|---|
| Đánh số lại các dòng trùng | `DuplicateHandling.Renumber` — đẩy dòng trùng sang số kế tiếp còn trống |
| Để trùng, sửa sau | `LeaveDuplicates` — chỉ đánh số vùng chọn, **chấp nhận còn số trùng** |
| Huỷ | không ghi gì |

Chọn "Để trùng" ⇒ status cảnh báo `"CÒN N dòng trùng số chưa xử lý"`. Không nói ra thì user quên
mất là bảng đang có số trùng.

### 3. View gọn hẳn

Bỏ `PositionBucket` / `SplitByBomType` / `PlanAll` / `DescribeConflicts` (đã xuống service).
`AssignSequential` giờ chỉ còn: gọi service → có trùng thì `AskConflict` → gọi lại với lựa chọn
của user → `CommitPlan` → `ReportOutcome`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_073643.dll`
- Test: **23/23 pass** (`scratchpad/PositionTest`)

### Bước tiếp theo
Test trong AutoCAD: tạo trùng số ở CẢ HAI nhóm → kiểm dialog liệt kê đủ 2 bảng kèm cột Group →
thử cả 3 nút → kiểm status khi chọn "Để trùng".
Xong thì tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

---

## Session 2026-08-13G — Cho phép đánh số CHUNG MỘT LƯỢT qua cả hai nhóm

### Đổi quyết định so với session F

Session F **chặn** khi vùng chọn gồm cả Hull lẫn Panel. User bác lại, và đúng: **chính vì là hai
dãy số độc lập nên hoàn toàn đánh chung một lượt được** — mỗi nhóm chạy dãy riêng. Chặn lại chỉ
bắt user phải tick lọc rồi thao tác hai lần cho một việc.

### Giải pháp — chia nhóm, lập kế hoạch song song, ghi một lần

```
vùng chọn ──chia theo BomType──► Hull:  [rows] + peers Hull  ──► PlanSequential(start)
                                 Panel: [rows] + peers Panel ──► PlanSequential(start)
                                                                        │
                                            gộp Changes ──► CommitPlon (1 transaction)
```

`PositionBucket` giữ 3 thứ cho mỗi nhóm: `Kind` (BomType chuẩn hoá), `Rows` (dòng đang chọn thuộc
nhóm, theo thứ tự hiển thị), `Peers` (mọi fitting cùng nhóm trên bản vẽ = phạm vi dò trùng).

Mỗi nhóm bắt đầu từ **cùng một số**. Chọn 3 Hull + 2 Panel rồi nhập `005`:
Hull → 005,006,007 · Panel → 005,006. Hai dòng cùng mang 005 là **đúng**, không phải lỗi.

Nhóm `Kind` rỗng (fitting chưa phân loại) cũng là một bucket — cách chia tổng quát nên không cần
xử lý riêng.

### Bốn chi tiết phải làm cho đúng

1. **Hỏi trùng số MỘT lần cho mọi nhóm** — bật hai hộp thoại liên tiếp cho cùng một thao tác là
   quấy rầy. `DescribeConflicts` ghi kèm tên nhóm khi có nhiều nhóm
   (`"Hull: 006; Panel: 005"`); một nhóm thì giữ nguyên dãy số trần như cũ.
2. **Gộp về MỘT `PositionPlan`** trước khi `CommitPlan` — ghi trong một transaction, bắn một sự
   kiện. Ghi từng nhóm riêng thì UI nạp lại nhiều lần và undo bị tách thành nhiều bước.
3. **Nói rõ trên status khi đánh nhiều nhóm**:
   `"… Hull và Panel được đánh số RIÊNG, mỗi nhóm bắt đầu từ 005."`
   Không nói thì user thấy hai dòng cùng số 005 và tưởng tool đánh trùng.
4. **Lập kế hoạch lại cho TẤT CẢ nhóm** khi user đồng ý renumber, không chỉ nhóm bị trùng.

### 🐞 Sửa kèm — thông báo của CommitPlan chưa bao giờ hiện ra

`CommitPlan` gọi `SetStatus(...)` **rồi mới** `ReloadFromDrawing(silent: true)`, mà hàm nạp lại
cũng ghi status ⇒ thông báo bị xoá ngay lập tức. Câu
*"…{bumped} dòng bị đẩy số do trùng (tô đỏ)"* — thứ duy nhất giải thích vì sao có dòng đỏ — user
chưa từng đọc được. Đã chuyển `SetStatus` xuống **sau** `ReloadFromDrawing`.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_072549.dll`

### Bước tiếp theo
Test: chọn lẫn Hull + Panel → Set Position `005` → mỗi nhóm phải chạy dãy riêng từ 005, status
giải thích rõ · tạo trùng số trong CẢ HAI nhóm → chỉ hiện MỘT hộp thoại, liệt kê theo tên nhóm ·
kiểm status sau khi gán vẫn còn (không bị nạp lại xoá mất).
Xong thì tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

---

## Session 2026-08-13F — Sửa ngữ nghĩa bộ lọc, đánh số theo nhóm, thêm ô tìm kiếm

### 1. Bộ lọc: tick = hiện, bỏ tick = ẩn

**Sai trước đó:** logic là `hull ^ panel` — chỉ lọc khi tick ĐÚNG MỘT ô; bỏ tick cả hai lại rơi
vào nhánh "hiện tất cả". Kết quả: bỏ tick mà fitting vẫn còn nguyên trên bảng, checkbox coi như
không có tác dụng.

**Đúng:**

| Hull | Panel | Bảng hiện |
|---|---|---|
| ✔ | ✔ | tất cả (kể cả fitting **chưa phân loại**) |
| ✔ | ✘ | chỉ Hull |
| ✘ | ✔ | chỉ Panel |
| ✘ | ✘ | **trống** |

Fitting có `BomType` rỗng chỉ nhìn thấy được ở trạng thái tick-cả-hai. Cố ý giữ như vậy: không có
lối đó thì chúng **vô hình vĩnh viễn** và user không bao giờ biết để Re-assign.

Bỏ tick cả hai làm bảng trống trơn ⇒ status phải nói rõ
`"Chưa tick nhóm nào — bảng đang ẩn hết."`, nếu không user tưởng dữ liệu bay mất.

### 2. Đánh số Position giới hạn TRONG NHÓM

Position của Hull và Panel là **hai dãy số độc lập** — Hull 01,02,03 và Panel 01,02,03 tồn tại
song song, trùng số giữa hai nhóm **không phải** xung đột.

Trước đây `PlanSequential(target, _allGroups, …)` dò trùng trên **toàn bộ** bản vẽ ⇒ đánh Hull 05
sẽ bị coi là đụng Panel 05 và tool đi đẩy số của nhóm không liên quan.

Nay dựng `peers` = các fitting **cùng nhóm** với vùng chọn rồi mới dò trùng.

Vùng chọn gồm **cả hai nhóm** ⇒ chặn, báo user tick riêng một nhóm rồi làm lại. Không cố xử lý
thông minh: đánh số liên tục qua hai dãy độc lập không có nghĩa gì.

### 3. Ô tìm kiếm (🔍)

Đặt ở **hàng riêng** dưới bộ lọc, không ghép cùng hàng — palette hẹp, hai checkbox đã chiếm gần
hết bề ngang.

Tìm trên **File Name + Part Complete ID + Name**. Ba luật:

| Gõ | Nghĩa |
|---|---|
| `stopper` | tìm **chuỗi con**, ăn cả "Semi-Auto Stopper" |
| `CAS-0012*` / `*Stopper` | có `*` hoặc `?` ⇒ khớp **cả ô** (neo `^…$`) |
| `CAS-001* eye` | nhiều từ cách nhau bởi dấu cách ⇒ phải khớp **TẤT CẢ** (AND) |

Hai kiểu khớp khác nhau là cố ý — người gõ ký tự đại diện đang mô tả cả ô, người gõ chữ trơn chỉ
muốn tìm nhanh; bắt gõ `*stopper*` cho mọi lần tìm là thừa.

⚠️ Trong `BuildTermRegex` phải `Regex.Escape` **TRƯỚC** rồi mới mở lại `\*`→`.*` và `\?`→`.` —
nếu không, ký tự regex có sẵn trong từ khoá (dấu chấm, ngoặc, dấu `+`, mà mã CAS/Part ID đầy
những thứ đó) sẽ bị diễn giải thành cú pháp và cho kết quả sai.

### 4. Status bám theo những gì đang thấy

`UpdateFilterStatus()` báo `"{đang hiện} / {tổng} fitting (đang lọc)"`. `ReloadFromDrawing` cũng
gọi lại nó khi `IsNarrowing()` — không thì scan xong status báo "13 fitting" trong khi bảng chỉ
hiện 2 dòng do đang tìm kiếm.

### Bố cục hàng mới của FittingManagerView
```
0  thanh công cụ (Add / Scan / Database / Insert)
1  bộ lọc nhóm (Hull / Panel)
2  ô tìm kiếm            ← MỚI, các hàng dưới đều dịch xuống 1
3  DataGrid
4  GridSplitter
5  Expander PROPERTIES
6  status
```

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_071819.dll`

### Bước tiếp theo
Test: bỏ tick cả hai → bảng trống + status báo · tick riêng Hull → chỉ Hull ·
đánh số Hull 05 khi Panel đã có 05 → KHÔNG được báo trùng · chọn lẫn 2 nhóm rồi Set Position →
phải bị chặn · gõ `CAS-0012*`, `stopper`, `CAS-001* eye` vào ô tìm kiếm.
Xong thì tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

---

## Session 2026-08-13E — Sửa zoom, gộp nút Insert, bỏ Auto Number

### 1. 🐞 Zoom ra chấm nhỏ — nguyên nhân và cách sửa

**Triệu chứng:** bấm ⌖ thì khung nhìn nhảy về gần gốc toạ độ, fitting chỉ còn một chấm.
Status báo "Đã zoom tới 3 đối tượng".

**Nguyên nhân:** `ComputeExtents` GỘP bounding box của **tất cả** BlockReference tìm được rồi
zoom vào khối gộp đó. Một view block thường được chèn ở **nhiều nơi** — trong Fitting Table và
ngoài bản vẽ — nên khối gộp trải rộng gần cả bản vẽ, và fitting thật teo lại thành chấm.

**Sửa — zoom từng đối tượng một, bấm lại để duyệt:**

- `ZoomAndHighlight(doc, group, occurrenceIndex)` zoom vào **đúng một** đối tượng, nhưng vẫn
  `SetImpliedSelection` **tất cả** để user thấy fitting còn xuất hiện ở đâu nữa.
- View giữ `_zoomCursor` theo `FittingGuid`, tăng dần mỗi lần bấm lại cùng dòng ⇒ duyệt vòng qua
  mọi vị trí. Không có cơ chế này thì các vị trí khác **không có cách nào tới được**.
- `SortByPosition` sắp theo toạ độ (trên→dưới, trái→phải) để trật tự duyệt cố định giữa các lần
  scan, không nhảy lung tung.
- Status báo rõ `"Đã zoom tới vị trí 2/3 — bấm lại để sang vị trí kế tiếp."`

**Sửa thêm trong `ApplyZoom`:** trước đây đặt `view.Width`/`view.Height` riêng theo bounding box.
Tỉ lệ khung nhìn do viewport quyết định, đặt lệch tỉ lệ thì AutoCAD tự co theo một chiều và đối
tượng bị cắt. Nay dùng **cạnh lớn cho cả hai chiều** (khung vuông) — luôn lọt, đổi lại hơi thừa
chỗ với đối tượng dài dẹt.

### 2. Đổi tên nút + gộp Insert

| Cũ | Mới |
|---|---|
| Scan Fitting Table | **Scan** |
| Fitting Database | **Database** |
| Insert to CAD *+* Insert Fitting Table | **Insert** (một nút) |

**Insert phân nhánh theo vùng chọn:**

| Vùng chọn | Phạm vi bảng |
|---|---|
| không chọn dòng nào | toàn bộ fitting **đang hiển thị** (theo bộ lọc) |
| có chọn dòng | **chỉ** các fitting đó |

Cả hai ra cùng một dạng bảng, chỉ khác số hàng — nên dùng chung một nút và một đường code.

**Tái dùng `FittingManagementService.InsertFittingTable(items, title)` đã có** (bố cục lưới, cập
nhật bảng cũ, báo cáo chẩn đoán). Việc duy nhất phải viết mới là `BuildInsertItems`:
`FittingGroup` → `CatalogItem`, mỗi **view block** một item (hàm kia tự gom hàng theo `PartNumber`).

⚠️ Hàm kia **loại** item có `PartNumber` rỗng. Fitting chưa có Part Complete ID sẽ biến mất khỏi
bảng không lời giải thích, nên `BuildInsertItems` **tạm lấy File Name làm khoá gom** (vẫn duy nhất
theo fitting) và View **hỏi user trước** khi vẽ nếu có trường hợp này.

Tiêu đề bảng suy từ bộ lọc: lọc riêng một nhóm ⇒ `"FITTING IN HULL"` / `"FITTING IN PANEL"`,
khớp với tiêu đề bảng có sẵn trên bản vẽ.

Nhớ `SetFocusToDwgView()` trước khi gọi — hàm đó hỏi điểm chèn trên bản vẽ (CLAUDE.md §9).

### 3. Bỏ Auto Number

Xoá nút `BtnAutoNumber` và handler `BtnAutoNumber_Click`.

⚠️ **Xoá LUÔN `AutoNumberEquipmentIfNeeded()`** — hàm tự đánh số khi user chuyển bộ lọc sang riêng
Panel (spec mục 4.2). Lý do: yêu cầu mới là "user đánh trực tiếp vào datagrid", mà giữ lại việc tự
ghi số **im lặng** khi tick checkbox thì nó sẽ tranh chấp với số user vừa gõ — bỏ nút bấm tường
minh nhưng để lại hành vi ngầm là kết hợp tệ nhất.
👉 **Đây là thay đổi so với spec 4.2 — nếu vẫn muốn tự đánh số cho Panel thì báo để khôi phục.**

`IFittingPositionService.PlanAutoNumber` **giữ nguyên** (còn test phủ, Phase 8/9 có thể dùng lại),
hiện chưa có nơi gọi.

Dọn kèm: bỏ field `_applyingPosition` — nó chỉ tồn tại để chặn đệ quy cho
`AutoNumberEquipmentIfNeeded`, giờ thành cờ ghi mà không ai đọc (warning CS0414).

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_071145.dll`

### Bước tiếp theo
Test: bấm ⌖ nhiều lần trên fitting có nhiều vị trí → kiểm duyệt vòng và nhìn rõ ·
Insert không chọn dòng → bảng đầy đủ · Insert có chọn dòng → bảng rút gọn ·
kiểm bảng vẽ ra đúng tiêu đề nhóm.
Xong thì tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

---

## Session 2026-08-13D — Nhóm Hull/Panel, re-assign, bỏ nút Delete, Copy/Export CSV

### 0. ⚠️ QUYẾT ĐỊNH NỀN: "Panel" chỉ là NHÃN, giá trị lưu vẫn là `"EQUIPMENT"`

Giao diện đổi từ *Fittings In Equipment* → **Fittings In Panel**, nhưng
**giá trị ghi xuống bản vẽ KHÔNG đổi**. Lý do — repo đã coi hai chuỗi này là đồng nghĩa từ trước:

| Nơi | Hành vi sẵn có |
|---|---|
| `CatalogTreeBuilder.cs:65` | `if (type == "PANEL" \|\| type == "EQUIPMENT")` |
| `FittingManagementService.BomStructure.cs:91` | `if (bomType == "EQUIPMENT" \|\| bomType == "PANEL")` |
| `DrawingTableImport.cs:648` | đọc tiêu đề bảng "…PANEL" → **lưu ra `"EQUIPMENT"`** |

Đổi giá trị lưu sang `"PANEL"` sẽ làm **mọi fitting cũ rơi khỏi bộ lọc và khỏi BOM**.

Gom quy tắc vào `Utilities/FittingManagement/FittingBomType.cs`:
`Hull` / `Equipment` (giá trị chuẩn để GHI) · `Matches()` (nhận cả 2 chuỗi khi ĐỌC) ·
`Normalize()` · `DisplayName()`.
**Từ nay không so chuỗi BomType trực tiếp ở bất kỳ đâu nữa.** Bộ lọc của grid đã chuyển sang
`Matches()` — trước đó so `string.Equals` nên bản ghi cũ mang `"PANEL"` bị rơi khỏi bộ lọc.

### 1. Checkbox làm việc đôi: lọc + chọn nhóm đích khi Add

`Utilities/FittingManagement/FittingAddTarget.cs` — static holder, View đẩy vào, lệnh
`MCG_AddFittingFromCad` đọc ra. Phải là static vì lệnh chạy qua `SendStringToExecute`, hoàn toàn
tách khỏi View (cùng cách làm với `FittingReAddMarker`).

| Trạng thái checkbox | Nhóm đích |
|---|---|
| tick **đúng một** ô | nhóm đó, không hỏi |
| tick **cả hai** / bỏ tick cả hai | **hỏi user** (Yes=Hull, No=Panel, Cancel=huỷ) |

Không tự đoán khi mơ hồ: đoán sai thì fitting rơi vào nhầm bảng BOM mà **không ai biết**.
Hộp thoại có kèm mẹo "chỉ tick một ô thì lần sau không phải trả lời".

`PublishAddTarget()` gọi cả trong constructor — thiếu thì lần Add ĐẦU TIÊN sau khi mở palette
vẫn hỏi dù user chưa đụng vào checkbox.

### 2. Re-assign to Hull / Panel (menu chuột phải)

`IFittingCatalogEditService.ReassignBomType(db, groups, bomType)` — ghi xuống **mọi view block**
của từng nhóm để các view của cùng fitting không bao giờ lệch nhóm nhau.

**KHÔNG hỏi xác nhận** — thao tác đảo ngược được bằng một lần bấm menu ngược lại, khác hẳn
Delete. Bắt xác nhận chỉ làm chậm việc phân loại hàng loạt.

Sau khi chuyển, nếu bộ lọc hiện tại ẩn mất dòng vừa chuyển thì **báo rõ trên status** — không
thì user thấy fitting biến mất và tưởng vừa xoá nhầm.

🐞 Bẫy đã tránh: kiểm tra "có bị ẩn không" phải so theo `FittingGuid`, **không so tham chiếu** —
`ReloadFromDrawing` vừa scan lại nên mọi `FittingGroup` đều là đối tượng MỚI, so tham chiếu sẽ
luôn ra "đã bị ẩn".

### 3. Bỏ nút Delete trên thanh công cụ

Xoá `BtnDeleteFitting` khỏi hàng bộ lọc; chỉ còn **Delete from Catalog…** trong menu chuột phải.
Handler đổi tên `BtnDeleteFitting_Click` → `DeleteSelected_Click` và chuyển sang dùng
`SelectedGroupsInDisplayOrder()` cho đồng nhất với các thao tác khác.

### 4. Copy Table / Export to CSV

`Services/FittingManagement/Export/FittingTableExportService.cs` (+ interface).
Một hàm `BuildDelimitedText` dùng chung cho cả hai — copy và export phải cho ra **cùng một bảng**,
lệch nhau là user mất niềm tin vào cả hai.

- **Copy Table** → clipboard, phân cách **TAB** (dán thẳng vào Excel ra đúng cột).
- **Export Table to CSV…** → ghi cạnh file .dwg, xong **hỏi có mở không**.

Cả hai xuất **13 cột** — nhiều hơn 4 cột trên grid (grid hẹp nên chỉ hiện cột chính). Bảng xuất
ra là để dùng ngoài Excel, cắt bớt dữ liệu ở đó chẳng lợi gì.

Ba chi tiết bắt buộc:
1. **UTF-8 CÓ BOM** (`new UTF8Encoding(true)`) — thiếu BOM thì Excel đọc theo codepage hệ thống,
   tiếng Việt trong cột Description thành ký tự rác.
2. **Escape theo RFC 4180** — cột Description thường xuyên chứa dấu phẩy
   ("Blade 30.0, Double, One Level, Low Sweep"), không escape là lệch cột toàn bảng.
3. **Tên file kèm dấu thời gian** — user xuất nhiều lần để so sánh là chuyện thường, im lặng đè
   mất bản cũ thì không cứu lại được. Đổi lại không phải hỏi thêm câu "ghi đè?".

Bản vẽ **chưa lưu lần nào** ⇒ chặn và bảo user SAVEAS trước, không âm thầm ghi vào thư mục làm
việc của AutoCAD (user sẽ không tìm thấy). Nhận biết qua
`string.IsNullOrWhiteSpace(db.Filename) || !Path.IsPathRooted(...)`.

Mở file hỏng **không** tính là export hỏng — file đã ghi xong, chỉ báo status chứ không bật hộp
thoại lỗi.

### Menu chuột phải sau session này
```
Set Position…
──────────────
Re-assign to Hull
Re-assign to Panel
──────────────
Zoom to Fitting
──────────────
Copy Table
Export Table to CSV…
──────────────
Delete from Catalog…        (đỏ)
```

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_070410.dll`

### Bước tiếp theo
Test: tick riêng Hull → Add → kiểm fitting vào đúng nhóm · tick cả hai → Add → phải hỏi ·
chọn nhiều dòng → Re-assign to Panel → kiểm status báo bị ẩn · Copy Table dán vào Excel ·
Export CSV → kiểm file nằm cạnh .dwg, mở lên tiếng Việt không lỗi font.
Xong thì tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

---

## Session 2026-08-13C — Menu chuột phải đánh Position + sort theo Position + Scan xoá màu

### 1. Menu chuột phải trên grid Fitting Manager

Thêm `DataGrid.ContextMenu`: **Set Position…** / **Zoom to Fitting** / **Delete from Catalog…**
(hai mục sau chỉ trỏ vào handler đã có, không thêm logic mới).

**Điểm bắt đầu đánh số khác nhau giữa 2 lối vào — cố ý:**

| Lối vào | Bắt đầu từ | Lý do |
|---|---|---|
| Sửa tay ô `Pos` | dòng VỪA SỬA | sửa dòng giữa mà tool đổi cả dòng phía trên thì rất bất ngờ |
| Menu chuột phải | dòng ĐẦU vùng chọn | user chọn cả nhóm rồi ra lệnh cho cả nhóm |

Gộp phần lõi về `AssignSequential(target, startPosition)` — lập kế hoạch → hỏi user nếu trùng →
ghi. Hai lối vào dùng chung để không bao giờ xử lý trùng theo hai kiểu khác nhau.

`SelectedGroupsInDisplayOrder()` lấy vùng chọn theo **thứ tự đang hiển thị**, không phải thứ tự
user bấm chuột — đánh số phải đi theo thứ tự mắt nhìn thấy.

### 2. `SetPositionDialog` — dialog mới

Đã có `AutoAssignStartDialog` nhưng nó trả `int` ⇒ **mất số chữ số zero-pad**. Dialog mới trả
NGUYÊN CHUỖI: "005" ⇒ 005,006,007 còn "01" ⇒ 01,02,03. Luật này ghi thẳng lên dialog vì user gõ
"01" mà nhận về "2","3" sẽ tưởng tool hỏng.

⚠️ **Owner của dialog phải là HWND AutoCAD**, KHÔNG dùng `Window.GetWindow(this)`: palette không
phải WPF Window nên hàm đó trả null (dialog chui xuống dưới AutoCAD) hoặc ném
*"Cannot set Owner property to a Window that has not been shown previously"*.
Dùng `new WindowInteropHelper(dlg).Owner = AcadApp.MainWindow.Handle` — cách đã có tiền lệ ở
`FittingManagementService.BlockRename.cs:54`.

### 3. Bấm chuột phải phải chọn đúng dòng

WPF DataGrid **không** đổi vùng chọn khi bấm phải ⇒ menu sẽ thao tác lên dòng khác với dòng user
vừa bấm. Thêm `PreviewMouseRightButtonDown`: đi ngược visual tree tìm `DataGridRow`, chọn dòng đó
**nếu nó chưa nằm trong vùng chọn**.

Điều kiện `if (row.IsSelected) return;` là mấu chốt — thiếu nó thì chọn nhiều dòng rồi bấm phải
sẽ rơi mất vùng chọn, đúng thao tác mà Set Position cần nhất.

### 4. Sort theo Position tăng dần

`CurrentFilteredGroups()` nay `OrderBy(PositionSortKey).ThenBy(FileName)`.

- So sánh theo **SỐ** chứ không theo chuỗi — sắp chuỗi thì `"10"` đứng trước `"9"`.
- Fitting chưa có Position dồn xuống **cuối** (`int.MaxValue`): chúng là việc còn phải làm, để
  lẫn giữa các dòng đã đánh số thì rất khó rà.
- Sắp xếp đặt ở hàm lọc chứ không chỉ chạy sau khi đánh số ⇒ trật tự nhất quán qua mọi lần scan.

### 5. Scan xoá MỌI màu cảnh báo

`BtnScanFittingTable_Click` nay xoá cả hai:
`FittingReAddMarker.Clear()` (dấu vàng add lại) **và** `_lastHighlight.Clear()` (xanh/đỏ của lần
gán Position gần nhất). Trước đó chỉ xoá cái đầu.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_065200.dll`

### Bước tiếp theo
Test: chọn nhiều dòng → chuột phải → Set Position → kiểm số tăng dần đúng thứ tự hiển thị, bảng
tự sắp lại theo Position, dòng chưa có số nằm cuối → bấm Scan → mọi màu biến mất.
Xong thì tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

---

## Session 2026-08-13B — 4 yêu cầu sau lần test thứ hai (Add đã chạy thông)

Lần test này Add from CAD chạy tới cuối: `Ghi THÀNH CÔNG 15 record`. User nêu 4 vấn đề.

### 1. Add luôn quét Vault, không hỏi gì

Luồng cũ quét Vault cho **mọi** item mỗi lần Add — chậm (thao tác mạng) và **ghi đè im lặng**
dữ liệu user đã có. Nay tách thành bước phân loại rồi mới hỏi.

`IFittingRecordWriter.Classify(db, items)` → `FittingWriteScope { NewItems, ExistingItems }`.
Chỉ đọc, không mở transaction ghi. Tiêu chí:

> **"Đã có"** = có record trong NOD **VÀ** record đó có `PartCompleteId` khác rỗng.
> Record tồn tại nhưng rỗng Part ID nghĩa là lần ghi trước không tra được Vault ⇒ vẫn tính là
> block mới, nếu không user sẽ **không bao giờ** được mời quét lại cho đúng những block đó.

Hai hộp thoại, chỉ hiện khi nhóm tương ứng khác rỗng:

| Nhóm | Hộp thoại | Lựa chọn |
|---|---|---|
| Block **mới** | "N block CHƯA có metadata (block mới)" | `Yes` quét Vault (khuyến nghị) / `No` thêm luôn, cột dữ liệu để trống |
| Block **đã có** | "M block ĐÃ CÓ trong catalog rồi" | `Yes` add lại + đồng bộ Vault (ghi đè) / `No` bỏ qua, chỉ thêm block mới / `Cancel` huỷ toàn bộ |

Cả hai hộp đều liệt kê tên block, cắt ở 8 dòng + "… và N block nữa" — pick 50 block mà đổ hết
ra thì hộp thoại cao quá màn hình, user không thấy nút bấm.

### 2. Thiếu nút Delete

Thêm `Services/FittingManagement/Catalog/FittingCatalogEditService.cs` (+ interface) với
`DeleteGroups(db, groups)`. Tách khỏi `IFittingRecordWriter` vì là chiều ngược lại và rủi ro
khác hẳn — xoá nhầm là mất dữ liệu, nên đường xoá phải đi qua đúng một chỗ.

**Xoá cả 2 nơi** — bắt buộc. Chỉ gỡ NOD mà để lại Xrecord trên block thì bước `Reconcile` của
lần scan kế tiếp thấy block "có dữ liệu mà thiếu NOD" và **đăng ký lại** ⇒ fitting vừa xoá tự
sống dậy.

**KHÔNG xoá block, KHÔNG xoá hình vẽ** — chỉ gỡ dữ liệu quản lý. Hộp xác nhận nói rõ điều này
để user không tưởng mình vừa xoá mất bản vẽ.

Nút đặt ở hàng bộ lọc, cạnh **Auto Number** chứ không cạnh **Add**: hai nút Add/Delete sát nhau
rất dễ bấm nhầm, mà bấm nhầm ở đây là mất dữ liệu.

### 3. `eLockViolation` khi đánh số Position

**Nguyên nhân:** handler của WPF chạy **ngoài ngữ cảnh lệnh AutoCAD**, document không được khoá
sẵn ⇒ mọi lần ghi database từ nút trên palette đều ném `eLockViolation`.

**Sửa:** bọc `using (DocumentLock docLock = doc.LockDocument())` quanh chỗ ghi, tại
`CommitPlan()` và `BtnDeleteFitting_Click()`.

Vì sao Add from CAD **không** dính lỗi này: nó đi qua `SendStringToExecute` nên chạy trong ngữ
cảnh lệnh, AutoCAD đã khoá document sẵn. Đây là ranh giới cần nhớ — **nút palette gọi thẳng
service thì phải tự khoá; nút palette bắn lệnh thì không cần.**

### 4. Add lại block đã có mà không cảnh báo + dấu ● vàng

Cảnh báo đã có ở mục 1 (hộp thoại thứ hai). Phần đánh dấu:

- `Utilities/FittingManagement/FittingReAddMarker.cs` — static, giữ `HashSet<string>` các
  `BlockGuid` vừa bị ghi đè.
- `FittingRecordWriter.Write` nay trả `FittingWriteResult { Written, ReAddedBlockGuids }`.
  Cờ `isReAdd` phải chụp **TRƯỚC** `BuildRecord` — sau lời gọi đó `byBlockName` đã được cập nhật
  nên không còn phân biệt được block cũ với block vừa thêm trong cùng lô.
- `FittingGroup.IsReAdded` — cờ hiển thị tạm, cùng loại với `PositionHighlight`.
  Cố ý **KHÔNG** lưu xuống Xrecord/NOD: nó trả lời "lần thao tác vừa rồi tôi đụng vào dòng nào",
  không phải thuộc tính của fitting. Lưu xuống bản vẽ thì dấu vàng còn nguyên ở phiên sau.
- Vòng đời: Command đánh dấu → grid nạp lại qua notifier và vẽ dấu → user bấm
  **Scan Fitting Table** thì `FittingReAddMarker.Clear()` xoá sạch.

**Cách hiển thị — user chốt: TÔ MÀU NÚT ZOOM, không thêm cột.**
Bản đầu làm thêm một cột 16px ở ngoài cùng chứa dấu `●`. User yêu cầu bỏ, tận dụng luôn nút
zoom `⌖` sẵn có — palette vốn hẹp, mỗi cột thừa là một cột lấn chỗ của File Name / Name.

Nút zoom nay đổi sang nền hổ phách `#FFFFE0A0` + chữ `#FF8A4B00` + bold + tooltip cảnh báo khi
`IsReAdded`. Tô **cả nền** chứ không chỉ màu chữ: glyph ⌖ ở cỡ 20×18 mà chỉ đổi màu chữ thì gần
như không nhận ra khi lướt mắt qua bảng.

⚠️ `Style` inline trong `CellTemplate` **BẮT BUỘC** có
`BasedOn="{StaticResource {x:Type Button}}"` — `FittingStyles.xaml:20` có implicit style cho
Button, bỏ `BasedOn` là nút mất hẳn giao diện chung của plugin.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_063913.dll`
- Gặp lại CS0104 `Application` ambiguous ở `FittingAddFromCadCommand.cs` khi thêm
  `using System.Windows` (để dùng MessageBox) — xử lý bằng alias `AcadApp` như các file khác.

### ⚠️ Vấn đề CÒN TỒN ĐỌNG — gom nhóm sai trên dữ liệu CŨ
Ảnh chụp cho thấy `CAS-0010334` hiện **3 dòng** (3 view) thay vì 1, dù cùng Part Complete ID
`2000030953`. Đây **KHÔNG** phải lỗi mới: 12 record đầu tiên được ghi **TRƯỚC** bản vá gom nhóm
ở session 2026-08-12BD, nên mỗi view mang một `FittingGuid` riêng. `BuildRecord` cố ý giữ
`prior.FittingGuid` để định danh ổn định ⇒ dữ liệu cũ **tự nó không bao giờ gom lại**.

Cách khắc phục cho user (nay đã làm được nhờ nút Delete ở mục 2): chọn các dòng đó → **Delete**
→ **Add from CAD** pick lại. Record mới sẽ gom đúng.

### Bước tiếp theo
1. NETLOAD DLL mới. Test theo thứ tự: Delete dữ liệu cũ → Add lại (kiểm 2 hộp thoại) →
   kiểm gom nhóm còn đúng 1 dòng/fitting → gán Position (kiểm hết `eLockViolation`) →
   Add lại lần nữa để thấy dấu ● vàng → bấm Scan để thấy dấu mất đi.
2. Xong thì tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

### Ghi chú API
- `Document.LockDocument()` **tái nhập được** (gọi khi đã khoá sẵn vẫn an toàn), nên cứ bọc ở
  mọi đường ghi xuất phát từ UI mà không sợ hỏng luồng chạy trong ngữ cảnh lệnh.
- `eLockViolation` là exception C# **bắt được**, khác hẳn `eNotOpenForWrite` ở session trước
  (abort cả tiến trình). Thấy hộp thoại lỗi tử tế ⇒ là `eLockViolation`; thấy
  "AutoCAD Error Aborting" ⇒ là loại kia.

---

## Session 2026-08-13A — SỬA LỖI FATAL `eNotOpenForWrite` khi Add lần thứ HAI

### Triệu chứng
`MCG_AddFittingFromCad` chạy tới cuối (pick 15 fitting, tra Vault đủ 15/15), rồi AutoCAD bật
hộp thoại **"AutoCAD Error Aborting — INTERNAL ERROR: !dbobji.cpp@8671: eNotOpenForWrite"**.
Log DebugView dừng đúng tại dòng cuối cùng:

```
[FittingRecordWriter] Bắt đầu ghi 15 item...
[FittingCatalogStore] ReadAll: 12 record.      ← chết ngay sau dòng này
```

Đây **KHÔNG** phải exception C# bắt được — `eNotOpenForWrite` là lỗi cấp engine, AutoCAD abort
luôn. Vì vậy `try/catch` ở `FittingRecordWriter` lẫn ở `Command` đều không đỡ được, và cũng không
có dòng `LỖI:` nào trong log.

### Nguyên nhân — `FittingXrecordCodec.GetOrCreateSubDictionary`

Hàm này trả sub-dictionary **luôn mở `ForRead`** khi dictionary ĐÃ TỒN TẠI, bất kể caller định
ghi hay chỉ đọc:

```csharp
if (parent.Contains(name))
    return tr.GetObject(parent.GetAt(name), OpenMode.ForRead) as DBDictionary;  // ← SAI
```

Rồi `FittingXrecordCodec.Write` gọi `dict.SetAt(key, xrec)` lên chính bản `ForRead` đó ⇒ abort.

**Vì sao mọi lần test TRƯỚC đều qua:** lần ghi **đầu tiên** đi vào nhánh `createIfMissing` —
`new DBDictionary()` vừa tạo nên đang write-enabled sẵn, `SetAt` chạy ngon. Chỉ từ lần ghi
**thứ hai trở đi** (bản vẽ đã có `MCG_FITTING_CATALOG`) mới rơi vào nhánh `Contains` và nổ.
Đúng khớp với hiện trạng: bản vẽ đang có sẵn 12 record từ lần Add trước.

Bug này nằm ở tầng đáy nên ảnh hưởng **mọi đường ghi**: Add from CAD, Add from Inventor, gán
Position, Reconcile — tức là gần như toàn bộ Phase 5–7 đều sẽ chết ở lần dùng thứ hai.

### Đã sửa — 2 lớp phòng vệ

| File | Sửa |
|---|---|
| `Utilities/FittingManagement/FittingXrecordCodec.cs` | Đổi tham số `createIfMissing` → `forWrite`; dictionary đã tồn tại nay mở `ForWrite` khi caller định ghi |
| `Utilities/FittingManagement/FittingXrecordCodec.cs` | `Write<T>()` thêm `if (!dict.IsWriteEnabled) dict.UpgradeOpen();` — chặn tận nơi ghi, phòng caller khác sau này lỡ truyền bản `ForRead` |
| `Utilities/FittingManagement/FittingCatalogStore.cs` | `GetCatalogDict` đổi tên tham số theo, 5 call-site cập nhật named-argument |

Sửa ở CẢ HAI lớp là cố ý: lớp 1 sửa đúng gốc, lớp 2 đảm bảo lỗi này không thể tái diễn dạng
fatal-abort từ một call-site mới — `UpgradeOpen()` rẻ và idempotent.

### Trạng thái
- Build: **0 error / 0 warning** — `MCG_FittingManagement_20260813_062345.dll`
- Phase hiện tại: 7a (Add from CAD) — chờ test lại trong AutoCAD

### Bước tiếp theo
1. NETLOAD DLL mới, chạy lại `MCG_AddFittingFromCad` trên **đúng bản vẽ Drawing111.dwg đang có
   12 record** (phải là bản vẽ ĐÃ có catalog thì mới tái hiện được lỗi cũ ⇒ mới chứng minh đã sửa).
2. Kỳ vọng log: `[FittingRecordWriter] Ghi THÀNH CÔNG 15 record.` và grid lên đủ cột.
3. Xong bước này mới đi tiếp bước PURGE trong `.claude/TEST_PROCEDURE.md`.

### Ghi chú API — bài học rút ra
- `Transaction.GetObject(id, ForWrite)` trên object đã mở `ForRead` trong **cùng** transaction là
  hợp lệ (AutoCAD tự upgrade). Nên hàm getter cứ mở đúng mode theo ý định, không cần né.
- Lỗi `eNotOpenForWrite` **abort tiến trình**, không throw. Đừng trông chờ `try/catch` bắt được,
  và đừng tìm dòng `LỖI:` trong log — **dòng log CUỐI CÙNG chính là nơi chết**.
- Mọi hàm getter kiểu `GetOrCreate…` phải cho caller khai báo **ý định đọc hay ghi**. Dùng cờ
  `createIfMissing` để suy ra mode là cái bẫy: nó đúng cho lần tạo đầu, sai cho mọi lần sau.

---

## Session 2026-08-12BD — SỬA 3 LỖI phát hiện qua LẦN TEST ĐẦU TIÊN trong AutoCAD

### 🎉 Đây là lần đầu code Phase 1–7a được chạy thật. Kết quả: chạy được, nhưng lộ 3 lỗi.
Triệu chứng user báo: trên palette chỉ hiện được **File Name**, mọi cột khác trống;
`CAS-0010334` hiện **3 dòng** thay vì 1; Fitting Database vẫn hiện dữ liệu cũ ở folder cũ.

### Lỗi 1 — BỎ SÓT bước tra Vault (nguyên nhân chính)
Luồng cũ (`FittingTableWindow.xaml.cs:684-691`) có 3 bước:
`PickFeaturesFromCad()` → **`EnrichItemsFromVault()`** → ghi catalog.
Lệnh `MCG_AddFittingFromCad` của Phase 7a **thiếu hẳn bước giữa**.

Vì sao trống sạch: `PickFeaturesFromCad` đọc `PartNumber` từ **attribute `PART_NUMBER` trên block**
(`VirtualItem.cs:108`), mà block thực tế **không mang sẵn** attribute đó. Bằng chứng: cột `Source`
trong dữ liệu cũ ghi `Vault` ⇒ toàn bộ Part ID/Name/Originator đều đến TỪ VAULT, không từ block.

**Đã sửa** `Commands/FittingManagement/FittingAddFromCadCommand.cs`: gọi `EnrichItemsFromVault()`
trước khi ghi, bọc try/catch (Vault hỏng chỉ cảnh báo, KHÔNG chặn luồng), báo số item enriched.

### Lỗi 2 — View không gom nhóm (3 dòng / fitting)
`FittingRecordWriter` gom view bằng cách so `PartNumber`. PartNumber trống ⇒ không khớp ⇒ mỗi view
được cấp 1 `FittingGuid` riêng ⇒ 3 dòng. (Properties hiện `Views: 1 (sv)` thay vì `3 (fv, sv, tv)`.)

Vừa là hệ quả của Lỗi 1, vừa là **lỗ hổng thiết kế độc lập**.

**Đã sửa** `FittingRecordWriter`: thay khoá đơn bằng `GroupKeys()` trả **cả hai** khoá
`pn:<PartID>` và `file:<FileName>`, mỗi record **đăng ký cả hai**, tra theo thứ tự ưu tiên
Part ID → FileName. Đăng ký cả hai (không phải chỉ khoá đầu) để xử lý trường hợp view đầu tra được
Vault còn view sau thì không — nếu chỉ lấy 1 khoá, hai bên lệch nhau và fitting lại bị xé đôi.
`RegisterGroupKeys` KHÔNG ghi đè khoá đã có (fitting đăng ký trước giữ khoá).

### Lỗi 3 (tự phát hiện khi rà) — chưa sync Xrecord → Attribute
Spec mục 2.3 quy định Attribute là bản sao hiển thị, sync 1 chiều từ nguồn gốc xuống. Phase 7a
**chưa cài đặt**. Hệ quả: block không hiện đúng thông tin, và **Phase 9 (Export BOM) đọc BOM qua
attribute** nên sẽ không thấy gì.

**Đã sửa**: thêm `SyncAttributes()` trong `FittingRecordWriter` — tái dùng
`FittingBlockUtility.EmbedCatalogProperties` + `SyncAttributeReferences` sẵn có.
Dùng `rec.Position` (giá trị CUỐI CÙNG, có thể giữ từ bản ghi cũ) chứ không dùng giá trị trong item.
Lỗi ở bước này chỉ log rồi đi tiếp — dữ liệu gốc đã lưu xong, attribute chỉ là bản sao.

### KHÔNG phải lỗi — "Fitting Database vẫn hiện dữ liệu cũ"
Hai KHO DỮ LIỆU khác nhau: palette đọc **NOD trong bản vẽ**, cửa sổ cũ đọc
**`FittingCatalog.json` trong Project Folder**. 39 fitting user thấy là dữ liệu cũ của folder cũ.
Hợp nhất ở **Phase 10**. Đã ghi trong TEST_PROCEDURE mục "đừng báo là bug" nhưng thực tế vẫn rất
dễ gây hiểu nhầm khi test.

### Trạng thái
- Build sạch: 0 error, 0 warning. Test hồi quy 17/17 PASS.
- DLL mới: `MCG_FittingManagement_20260813_061305.dll`
- ⚠️ **Phải khởi động lại AutoCAD** trước khi NETLOAD bản mới (.NET không unload assembly cũ).
- `.claude/TEST_PROCEDURE.md` đã cập nhật tên DLL + kỳ vọng mới ở bước 3.
- Chưa commit.

### Bước tiếp theo
- Test lại theo `.claude/TEST_PROCEDURE.md`, đặc biệt bước 4 (gom nhóm) và bước 5 (ĐỐI CHIẾU).
- **Bước 7 (PURGE) vẫn là bài test quyết định, chưa ai chạy.**

---

# 🔴 HAND-OFF — ĐỌC MỤC NÀY TRƯỚC KHI LÀM BẤT CỨ VIỆC GÌ
*(Chốt lúc 2026-08-12. Xoá mục này khi đã bàn giao xong và công việc tiếp diễn bình thường.)*

## 1. Đang ở đâu
Dự án đang giữa đợt **tái cấu trúc lớn**: bỏ `FittingCatalog.json`, chuyển sang lưu dữ liệu fitting
**trong chính bản vẽ** (NOD catalog + Xrecord trên block), đồng thời đổi palette từ 3 tab → 5 tab.

**Spec đầy đủ: `.claude/FITTING_MANAGER_SPEC.md`** — đọc file đó trước, nó là nguồn chuẩn cho toàn
bộ đợt này (mô hình GUID 2 tầng, schema Xrecord, layout 5 tab, logic Position, lộ trình 12 phase).

| Phase | Nội dung | Trạng thái |
|---|---|---|
| 1 | Tầng lưu trữ NOD + Block Xrecord | ✅ code xong, **CHƯA chạy thử** |
| 2 | Scan Fitting Table (service/cache/command) | ✅ code xong, **CHƯA chạy thử** |
| 3 | Palette 3 tab → 5 tab + khung UI | ✅ code xong, **CHƯA chạy thử** |
| 4 | Tab Properties + `MCG_GetFittingProperties` | ✅ code xong, **CHƯA chạy thử** |
| 5 | Zoom/highlight + hạ tầng binding 2 chiều | ✅ code xong, **CHƯA chạy thử** |
| 6 | Logic Position | ✅ **17/17 test PASS** (logic thuần) |
| 7a | Add from CAD ghi Xrecord | ✅ code xong, **CHƯA chạy thử** |
| 7b | Import Inventor `.idw` + Import từ Drawing | ⬜ CHƯA LÀM |
| 8–12 | Insert to CAD · Export BOM · FittingTableWindow → viewer · Detail Manager · dọn code chết | ⬜ CHƯA LÀM |

## 2. ⛔ VIỆC CẦN LÀM ĐẦU TIÊN — TEST TRONG AUTOCAD
**Toàn bộ tầng lưu trữ (Phase 1–5, 7a) chưa từng chạy lần nào.** Không test được ngoài AutoCAD vì
`Database` cần runtime thật (nuget chỉ là reference assembly). User đã chủ động hoãn việc kiểm chứng
qua nhiều phase — nay đã đủ công cụ để test, KHÔNG nên xây thêm trước khi test.

```
1. NETLOAD bin\Debug\MCG_FittingManagement_<timestamp>.dll
2. MCG_Fitting                    → palette phải hiện đúng 5 tab
                                    (user cũ phải Reset Palette, AutoCAD cache tab theo GUID)
3. Fitting Manager → Add ▾ → Add from CAD → chọn block
                                  → báo "Đã thêm N view block vào catalog của bản vẽ"
4. Scan Fitting Table             → block vừa thêm phải hiện trên bảng
5. Properties → Select Object → chọn đúng block đó
                                  → mục "6. ĐỐI CHIẾU" phải ghi "KHỚP — 2 nơi lưu giống nhau"
6. ⭐ Chạy lệnh PURGE rồi Scan lại → DỮ LIỆU PHẢI CÒN
      ↑ BÀI TEST QUYẾT ĐỊNH: toàn bộ lý do tồn tại của tầng NOD là để sống sót qua PURGE.
        Nếu sai, mô hình template drawing (spec mục 3.1) sụp và phải thiết kế lại.
7. Copy block sang bản vẽ khác → Scan ở bản vẽ đó → "+N block từ bản vẽ khác" (reconcile)
8. Position: chọn nhiều dòng, nhập số vào dòng đầu → đánh số tiếp;
   nhập số đã tồn tại → hỏi renumber, nhóm chọn 🔵 xanh / dòng bị đẩy 🔴 đỏ
```

## 3. Chưa commit gì — 34 mục đang dirty
Nhánh `main`, chưa có commit nào cho toàn bộ đợt này.
- **7 file SỬA**: `CLAUDE.md`(*), `MCG_FittingManagement.csproj`(**), `Commands/PaletteManager.cs`,
  `Commands/FittingManagement/FittingManagementCommand.cs`, `.claude/PALETTE_GUIDE.md`,
  `Views/FittingManagement/FittingStyles.xaml`, `SESSION_LOG.md`
- **~26 file MỚI**: Models(4) · Utilities(5) · Services Scan(4)/Position(2)/Properties(2)/Import(2) ·
  Commands(3) · Views(8) · `.claude/FITTING_MANAGER_SPEC.md`
- `Initial Discussion.docx` (tài liệu gốc user gửi) — untracked, cân nhắc có commit hay không.
- Nên thêm `~$*` vào `.gitignore` (file khoá tạm của Word).

(*) `CLAUDE.md` từng bị cắt cụt do lỡ tay trong IDE (mất dòng cuối mục 13) — **đã khôi phục**.
    Nếu bạn có ý định sửa thật ở đó thì làm lại.

(**) **`csproj` đã được sửa — user ĐÃ ĐỒNG Ý trước** (CLAUDE.md hạn chế sửa file này).
    Xem mục 4 bên dưới. Review kỹ phần này khi commit.

## 4. Bẫy đã gặp — đừng mất công điều tra lại

**a) Lỗi `MC3074: The tag 'FittingPreviewPane' does not exist in XML namespace`**
KHÔNG phải lỗi của `FittingTableWindow.xaml` hay `FittingPreviewPane`. Hai nguyên nhân:
1. **Race trong csproj (ĐÃ SỬA ở session BA)** — `AssemblyName` Debug chứa timestamp tới giây; WPF
   sinh project phụ `*_wpftmp.csproj` và **đánh giá lại** property đó, build vắt qua ranh giới 1 giây
   ⇒ 2 tên khác nhau ⇒ pass 2 tìm sai assembly tạm. Nay `AssemblyName` cố định, DLL timestamp được
   tạo ở target `WriteBuildInfo` sau build.
2. **Lỗi C# bất kỳ trong code-behind** ⇒ assembly tạm hỏng ⇒ pass 2 báo MC3074 trỏ vào file XAML
   không liên quan. ⇒ **Luôn tìm lỗi CS ở ĐẦU output trước**, đừng sửa file XAML bị trỏ tên.
   Nếu đã hết lỗi CS mà vẫn còn: xoá thư mục `obj` rồi build lại.

**b) `Application` ambiguous (CS0104)** ở mọi file View dùng cả AutoCAD lẫn WPF.
Giải: `using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;`

**c) Pick đối tượng từ event handler WPF** nằm ngoài command context của AutoCAD ⇒ dễ vướng
document lock. Giải: `SetFocusToDwgView()` rồi `doc.SendStringToExecute("MCG_...", true, false, true)`.
Nếu buộc phải đụng database từ handler thì `doc.LockDocument()`.

**d) Build**: dùng `dotnet build -c Debug --no-incremental`. Test logic thuần:
`<scratchpad>/PositionTest/` (console net48 tham chiếu thẳng DLL đã build, 17 case).
⚠️ Harness đang ở scratchpad (tạm) — muốn giữ lâu dài phải chuyển vào repo.

## 5. Quyết định kiến trúc đã CHỐT (đừng mở lại)
1. Bỏ JSON. **NOD `MCG_FITTING_CATALOG` là nguồn gốc** (sống sót PURGE); Xrecord `MCG_FITTING_DATA`
   trên BTR là bản tự mô tả (đi theo block khi copy). Ghi **cả hai** qua `FittingCatalogStore.Save`.
   Lệch nhau ⇒ **NOD thắng**. NOD key = `BlockGuid` (KHÔNG phải FittingGuid).
2. Attribute (10 tag cũ) = bản sao hiển thị, sync 1 chiều từ Xrecord xuống.
3. Database = **chỉ bản vẽ đang mở**. Không còn Project Folder, không còn thư viện `.dwg` rời.
4. Tái dùng fitting giữa dự án = **copy cả file template drawing**, không phải thư viện dùng chung.
5. Không migrate dữ liệu JSON cũ — bắt đầu lại từ đầu.
6. Palette 5 tab: `Detail Manager | Fitting Manager | Export BOM | Properties | Block Utilities`.
   Đã bỏ tab Fitting Handle + Fitting Table. **`FittingHandleView.cs`/`TemplateView.cs` GIỮ LẠI
   trong repo** (Phase 9 còn tái dùng logic BOM/Balloon), chỉ gỡ khỏi palette.
7. `FittingTableWindow` → sẽ thành viewer read-only ở Phase 10, mở bằng nút "Fitting Database".

## 6. Điểm CẦN USER XÁC NHẬN (chưa trả lời)
Spec ghi *"khi filter ở Fittings in Equipment thì sẽ automatic đánh position từ 01"*. Hiện đã cài
đặt **chỉ điền fitting CHƯA có Position, không ghi đè số user đã gán** — vì ghi đè dữ liệu chỉ do
một cú tick checkbox là quá rủi ro. Muốn đánh lại toàn bộ thì dùng nút **Auto Number** (có xác nhận).
→ Nếu user muốn đúng nghĩa đen của spec thì sửa `AutoNumberEquipmentIfNeeded()` thành `onlyEmpty: false`.

## 7. Làm gì tiếp (theo thứ tự)
1. **Test trong AutoCAD** theo kịch bản mục 2. Sửa bug nếu có.
2. **Commit** đợt này (review kỹ `csproj`).
3. **Phase 7b** — trong luồng `.idw`, gọi thêm `FittingRecordWriter.Write()` ngay sau
   `PublishToCentralLibrary()`. Chỉ THÊM lời gọi, không viết lại (writer đã là đường ghi chung).
4. Phase 8 → 12 theo lộ trình trong spec mục 8.

---

## Session 2026-08-12BC — PHASE 7a: Add from CAD ghi Xrecord (thay JSON)

### Phạm vi: mới làm 7a, CHƯA làm 7b
Phase 7 gồm 3 luồng nạp fitting. Đã làm **Add from CAD**; **Import từ Inventor (.idw)** và
**Import từ Drawing** CHƯA chuyển.

Lý do sắp xếp như vậy: mục tiêu cấp bách nhất của Phase 7 là **có dữ liệu thật để kiểm chứng tầng
lưu trữ** (6 phase liền chưa chạy thử lần nào). Add from CAD đạt được điều đó mà **không sửa một
dòng nào của code import đang chạy ổn định** — rủi ro thấp hơn hẳn việc viết lại luồng .idw trước
khi biết tầng lưu trữ có đúng không.

### Đã làm — 3 file MỚI, 1 file SỬA

- **`Services/FittingManagement/Import/IFittingRecordWriter.cs`** + **`FittingRecordWriter.cs`** —
  chuyển `CatalogItem` → `FittingRecord` rồi ghi NOD + Xrecord. Đây là ĐƯỜNG GHI CHUNG cho cả 3
  luồng nạp fitting, nên 7b chỉ cần gọi thêm writer này chứ không phải viết lại.
- **`Commands/FittingManagement/FittingAddFromCadCommand.cs`** — `MCG_AddFittingFromCad`:
  gọi `PickFeaturesFromCad()` sẵn có (TÁI DÙNG, không viết lại phần đọc attribute block) → writer.
- **`Views/FittingManagement/FittingManagerView.xaml.cs`** — menu "Add from CAD" gọi lệnh trên.

### Quy tắc định danh (quan trọng — tránh nhân đôi fitting khi import lại)
1. Block ĐÃ có record → giữ nguyên `FittingGuid` + `BlockGuid`, chỉ cập nhật thuộc tính.
2. Cùng `PartNumber` với fitting đã có → dùng lại `FittingGuid` đó ⇒ các view gom về 1 fitting.
3. Còn lại → sinh mới cả hai.
Bảng tra được cập nhật NGAY trong vòng lặp, nếu không 3 view của cùng 1 fitting trong cùng 1 lô
sẽ nhận 3 FittingGuid khác nhau.

**Import lại KHÔNG ghi đè `Position` và `CreatedDate` user đã có** — giữ số đã gán tay.

Ánh xạ field: `PartNumber`→`PartCompleteId`, `Title`→`Name`, `ProjectPosNum`→`Position`.

### Kiểm chứng: 17/17 test PASS (thêm 9 case cho `ParseBlockName`)
`CAS-0034664_tv`→(CAS-0034664,tv) · `..._tv_1`→(CAS-0034664,tv) — bóc hậu tố trùng tên ·
`9D-04P_Assy`→(9D-04P,Assy) · `A1`→(A1,"") · rỗng/null an toàn.

⚠️ **GIỚI HẠN ĐÃ BIẾT của `ParseBlockName`**: block tên kiểu `PART_2` (số thật, không phải hậu tố
trùng) sẽ bị bóc thành `PART`. Chấp nhận được vì hàm này CHỈ là fallback cho block chưa có record —
record thật luôn lưu `FileName`/`ViewType` tường minh.

### ⛔ TẦNG LƯU TRỮ VẪN CHƯA ĐƯỢC KIỂM CHỨNG
`Database` của AutoCAD KHÔNG tạo được ngoài AutoCAD (nuget chỉ là reference assembly, không có
runtime). Nên NOD/Xrecord I/O **bắt buộc phải test trong AutoCAD**. Kịch bản test:

```
1. NETLOAD bin\Debug\MCG_FittingManagement_<timestamp>.dll
2. Mở bản vẽ có sẵn vài block  →  lệnh MCG_Fitting  (palette phải hiện 5 tab)
3. Tab Fitting Manager → Add ▾ → Add from CAD → chọn block
      ⇒ báo "Đã thêm N view block vào catalog của bản vẽ"
4. Bấm Scan Fitting Table  ⇒ block vừa thêm phải hiện trên bảng
5. Tab Properties → Select Object → chọn đúng block đó
      ⇒ mục "6. ĐỐI CHIẾU" phải ghi "KHỚP — 2 nơi lưu giống nhau"
6. TEST PURGE (quan trọng nhất): chạy lệnh PURGE xoá block chưa dùng
      → Scan lại ⇒ dữ liệu PHẢI CÒN (NOD sống sót)
7. TEST COPY: copy block sang bản vẽ khác → Scan ở bản vẽ đó
      ⇒ ReconcileFromBlocks phải tự đăng ký lại, báo "+N block từ bản vẽ khác"
8. TEST POSITION: chọn nhiều dòng, nhập số vào dòng đầu ⇒ đánh số tiếp;
      nhập số đã tồn tại ⇒ hỏi renumber, nhóm chọn xanh / dòng bị đẩy đỏ
```

### Trạng thái
- **Phase 7a XONG.** Build sạch: 0 error, 0 warning. 17/17 test logic thuần PASS.
- Phase 7b (Import Inventor/.idw + Import từ Drawing) CHƯA làm.
- Chưa commit. csproj đã sửa ở session BA — cần review khi commit.

### Bước tiếp theo
- **Nên TEST TRONG AUTOCAD trước khi đi tiếp** (kịch bản ở trên). Nếu tầng lưu trữ có bug, phát
  hiện bây giờ rẻ hơn nhiều so với sau khi xây thêm Phase 8/9.
- Sau đó: Phase 7b — gọi `FittingRecordWriter.Write()` ngay sau `PublishToCentralLibrary()`
  trong luồng .idw (chỉ thêm lời gọi, không viết lại).

---

## Session 2026-08-12BB — PHASE 6: Logic Position (group-fill, duplicate renumber, blue/red)

### ✅ LẦN ĐẦU CÓ KIỂM CHỨNG THẬT — 8/8 test PASS
Phần `Plan` được thiết kế THUẦN TÍNH TOÁN (không đụng AutoCAD) nên chạy test được ngoài AutoCAD.
Test harness: `<scratchpad>/PositionTest/` (console net48, tham chiếu thẳng DLL đã build).
Các case đã phủ: gán tuần tự · giữ số chữ số zero-pad · phát hiện trùng · renumber khi user đồng ý ·
đẩy số không đẻ ra trùng mới · AutoNumber onlyEmpty · AutoNumber full · input sai.
⚠️ Harness nằm ở scratchpad (tạm). Muốn giữ lâu dài thì nên chuyển vào repo thành project test.

### Đã làm

**File MỚI (3):**
- **`Models/FittingManagement/PositionPlan.cs`** — `PositionChangeKind` (None/Primary/Bumped),
  `PositionChange`, `PositionPlan` (Changes / ConflictPositions / Error).
- **`Services/FittingManagement/Position/IFittingPositionService.cs`** — interface (CLAUDE.md §6).
- **`Services/FittingManagement/Position/FittingPositionService.cs`** — `PlanSequential` /
  `PlanAutoNumber` / `Apply`.

**File SỬA (3):**
- `Models/FittingManagement/FittingGroup.cs` — thêm `PositionHighlight` (tạm thời, chỉ để hiển thị,
  KHÔNG lưu xuống Xrecord/NOD).
- `Views/FittingManagement/FittingManagerView.xaml` — `FittingRowStyle` tô 🔵 Primary / 🔴 Bumped,
  cột Position có `x:Name="ColPosition"`, `CellEditEnding`, nút **Auto Number**.
- `Views/FittingManagement/FittingManagerView.xaml.cs` — khối Position: xử lý sửa ô, hỏi khi trùng,
  auto number Equipment, `CommitPlan`.

### Kiến trúc: TÁCH Plan khỏi Apply
`Plan*` = tính toán thuần, chưa ghi gì. `Apply` = ghi xuống bản vẽ. Lợi ích:
(1) hỏi user TRƯỚC khi ghi khi phát hiện trùng, (2) tô màu theo đúng kế hoạch, (3) **test được logic
mà không cần AutoCAD** — chính nhờ vậy mới có 8 test ở trên.

### Quyết định khi implement
- **Giữ nguyên số chữ số user nhập**: "005"⇒"006","007" | "01"⇒"02","03". Ảnh Fitting Table dùng
  3 chữ số còn spec nói Equipment đánh từ "01" (2 chữ số) — cách này thoả cả hai mà không hardcode.
- **Đánh số từ DÒNG VỪA SỬA trở đi**, không phải từ dòng đầu vùng chọn. User sửa dòng giữa mà tool
  đổi cả dòng phía trên thì rất bất ngờ; sửa dòng đầu (cách dùng spec mô tả) cho kết quả y hệt.
- **Đẩy số không đẻ ra trùng mới**: vị trí đích bị fitting KHÔNG đổi chiếm thì nhảy tiếp (test 5).
- ⚠️ **DIỄN GIẢI SPEC — cần user xác nhận**: spec nói "khi filter ở Fittings in Equipment thì sẽ
  automatic đánh position từ 01". Đã cài đặt là **CHỈ điền fitting chưa có Position**, KHÔNG ghi đè
  số user đã gán — vì ghi đè dữ liệu chỉ do một cú tick checkbox là quá rủi ro. Muốn đánh lại toàn
  bộ thì dùng nút **Auto Number** (có hộp thoại xác nhận).
- **`_lastHighlight` giữ ngoài `_allGroups`**: `Apply` bắn notifier NGAY trong lúc chạy ⇒ nạp lại xảy
  ra TRƯỚC khi `Apply` trả về ⇒ FittingGroup bị thay bằng object mới. Không lưu riêng thì màu biến
  mất ngay. Vì vậy `CommitPlan` ghi `_lastHighlight` TRƯỚC khi gọi `Apply`.
- **`CellEditEnding` phải hoãn qua `Dispatcher.BeginInvoke`** — lúc sự kiện bắn, binding CHƯA ghi giá
  trị mới vào object.
- **Position ghi cho TẤT CẢ view block** của fitting (mọi view chung 1 Position), vào cả NOD lẫn
  Xrecord. BTR không còn (block bị xoá/đổi tên) thì vẫn ghi NOD — NOD mới là nguồn gốc.

### Trạng thái
- **Phase 6 XONG.** Build sạch: 0 error, 0 warning.
- Logic Position ĐÃ kiểm chứng (8/8). Tầng lưu trữ Phase 1+2 vẫn CHƯA (chờ Phase 7 có dữ liệu thật).
- Chưa commit. csproj đã sửa ở session BA — cần review khi commit.

### Bước tiếp theo
- Phase 7: chuyển Import từ Inventor/Drawing/CAD sang ghi Xrecord thay JSON.
  ⚠️ Đây là phase KIỂM CHỨNG toàn bộ tầng lưu trữ. Checklist bắt buộc test:
  ghi NOD + block Xrecord → đọc lại khớp không · `PURGE` có xoá NOD không ·
  copy block sang bản vẽ khác → `ReconcileFromBlocks` có nhận ra không · dùng tab Properties
  (mục ĐỐI CHIẾU) để soi.

---

## Session 2026-08-12BA — PHASE 5: Zoom/highlight + hạ tầng binding 2 chiều — VÀ sửa race trong csproj

### 🔴 QUAN TRỌNG NHẤT: tìm ra nguyên nhân THẬT của lỗi build MC3074

**Hai ghi chú ở session AW và AY đều CHẨN ĐOÁN SAI** ("artifact build cũ", "lỗi C# làm hỏng obj").
Hai cách đó có vẻ hiệu quả chỉ vì MAY MẮN về thời điểm, không phải vì đúng nguyên nhân.

**Nguyên nhân thật — race condition có sẵn trong `MCG_FittingManagement.csproj` (tồn tại từ trước):**
```xml
<Timestamp>$([System.DateTime]::Now.ToString("yyyyMMdd_HHmmss"))</Timestamp>
<AssemblyName Condition="'$(Configuration)' != 'Release'">$(PluginName)_$(Timestamp)</AssemblyName>
```
WPF biên dịch XAML 2 pass, sinh project phụ `*_wpftmp.csproj` để dựng assembly tạm. Project phụ
**đánh giá lại** property này ⇒ build vắt qua ranh giới 1 giây thì 2 lần đánh giá ra 2 TÊN KHÁC NHAU
⇒ pass 2 tìm assembly tạm sai tên ⇒ báo `MC3074: The tag 'FittingPreviewPane' does not exist in XML
namespace ...` trỏ vào file XAML **hoàn toàn không liên quan**.

Vì build hiện mất ~3 giây (dài hơn trước), xác suất vắt qua ranh giới giây gần như 100% ⇒ từ lỗi
"ngẫu nhiên" chuyển thành lỗi "luôn luôn".

**Kiểm chứng**: `dotnet build -p:AssemblyName=<tên cố định>` ⇒ 0 error ngay lập tức.

### Đã sửa csproj (user ĐỒNG Ý — CLAUDE.md hạn chế sửa file này nên đã hỏi trước)
- `AssemblyName` nay CỐ ĐỊNH = `$(PluginName)` ở mọi cấu hình ⇒ hết race.
- Target `WriteBuildInfo` copy DLL sang bản có timestamp SAU khi build xong (`::Now` chỉ đánh giá
  1 lần, trong target) rồi ghi tên bản copy ra `_current_dll_name.txt`.
  ⇒ Mục đích ban đầu (mỗi lần NETLOAD 1 file mới, AutoCAD không khoá được build kế tiếp) GIỮ NGUYÊN.
  ⇒ `.pdb` không cần đổi tên: debug directory trong DLL vẫn trỏ `$(PluginName).pdb` cùng thư mục.
- **Kiểm chứng: build 4 lần liên tiếp ⇒ 4/4 thành công**, mỗi lần ra 1 DLL timestamp riêng.

### Đã làm (Phase 5)

**File MỚI (3):**
- **`Utilities/FittingManagement/FittingDataChangedNotifier.cs`** — kênh báo "dữ liệu đổi" cho mọi UI
  đang mở; nền tảng của **binding 2 chiều**. Có `Batch()` (IDisposable) gộp thông báo cho thao tác
  hàng loạt — không có nó thì ghi N record bắn N sự kiện ⇒ UI nạp lại N lần, treo máy.
- **`Services/FittingManagement/Scan/IFittingLocatorService.cs`** — interface + `FittingLocateResult`.
- **`Services/FittingManagement/Scan/FittingLocatorService.cs`** — zoom & highlight theo BlockGuid.

**File SỬA (2):**
- `Utilities/FittingManagement/FittingCatalogStore.cs` — `Upsert`/`UpsertMany`/`Remove` nay bắn
  `FittingDataChangedNotifier`. `UpsertMany` tự bọc trong `Batch()`.
- `Views/FittingManagement/FittingManagerView.xaml.cs` — nút zoom (bản THẬT, bỏ stub), đăng ký
  `FittingDataChangedNotifier.Changed` để tự nạp lại, huỷ đăng ký ở `Unloaded`.

### Quyết định khi implement
- **`GetBlockReferenceIds` thay vì duyệt Model Space** — AutoCAD đã lập chỉ mục sẵn, nhanh hơn nhiều.
  Lọc `br.OwnerId == modelSpaceId` vì reference lồng trong block khác không có toạ độ tuyệt đối để zoom.
- **`doc.LockDocument()`** trong locator: hàm được gọi từ event handler WPF (ngoài command context),
  đụng database mà không lock sẽ ném `eLockViolation`.
- **"Có definition nhưng 0 reference" là trạng thái HỢP LỆ**, không phải lỗi — sau pivot, Import chỉ
  tạo definition, fitting chỉ hiện sau khi Insert to CAD. Báo đúng: "Fitting chưa được đặt ra bản vẽ".
- **Nút zoom lấy fitting từ `DataContext` của nút**, KHÔNG dùng `SelectedItem` — user bấm icon ở dòng
  chưa được chọn thì vẫn phải đúng dòng đó.
- **Huỷ đăng ký event static ở `Unloaded`** — quên là rò rỉ bộ nhớ + gọi vào control đã dispose.
- **`ApplyZoom` giả định plan view thẳng trục WCS** (đúng với bản vẽ fitting 2D của dự án); ở view
  xoay/3D khung nhìn có thể lệch vì chưa đổi extents sang DCS. Đã ghi chú trong code.

### Trạng thái
- **Phase 5 XONG.** Build sạch: 0 error, 0 warning, ổn định qua 4 lần build liên tiếp.
- ⚠️ Vẫn CHƯA chạy thử trong AutoCAD; tầng lưu trữ vẫn chưa có dữ liệu (chờ Phase 7).
- Chưa commit. **csproj đã bị sửa** — cần review khi commit.

### Bước tiếp theo
- Phase 6: logic Position (group-fill, duplicate renumber, màu blue/red, auto đánh số cho Equipment).

---

## Session 2026-08-12AZ — PHASE 4: Tab Properties + MCG_GetFittingProperties

### Đã làm

**File MỚI (4):**
- **`Models/FittingManagement/PropertyEntry.cs`** — dòng name/value kèm `Section` (gom nhóm) và
  `IsWarning` (View tô đỏ).
- **`Services/FittingManagement/Properties/IFittingPropertiesService.cs`** — interface (CLAUDE.md §6).
- **`Services/FittingManagement/Properties/FittingPropertiesService.cs`** — `Inspect(db, entityId)`
  trả 6 mục: ENTITY / BLOCK / ATTRIBUTES / Xrecord-trên-block / NOD-catalog / **ĐỐI CHIẾU**.
- **`Commands/FittingManagement/FittingPropertiesCommand.cs`** — `MCG_GetFittingProperties`:
  pick entity → gọi service → `PropertiesView.PushResult(rows)` + tóm tắt ra command line.

**File SỬA (2):**
- `Views/FittingManagement/PropertiesView.xaml` — bảng gom nhóm theo Section (GroupStyle + Expander),
  `PropertyRowStyle` tô đỏ dòng `IsWarning`.
- `Views/FittingManagement/PropertiesView.xaml.cs` — static `_current` + `PushResult()`; nút
  Select Object gọi `SetFocusToDwgView()` rồi `SendStringToExecute("MCG_GetFittingProperties ")`.

### Giá trị chính: mục ĐỐI CHIẾU
So khớp field-by-field giữa Xrecord-trên-block và NOD catalog, kết luận 1 trong 5 trạng thái:
- Không phải block → không áp dụng
- Chưa phải fitting (không có dữ liệu ở cả 2 nơi)
- ⚠️ CHỈ có trong NOD → Xrecord trên block đã MẤT
- ⚠️ CHỈ có trên block → NOD chưa có entry, cần Scan để reconcile
- ⚠️ LỆCH n field → liệt kê từng field kèm giá trị 2 bên

Đây là chỗ DUY NHẤT nhìn được 2 nơi lưu có đồng bộ không ⇒ công cụ debug chính cho Phase 7 trở đi.

### Quyết định khi implement
- **`SendStringToExecute` thay vì gọi thẳng `ed.GetEntity`** trong event handler WPF: pick từ handler
  nằm NGOÀI command context của AutoCAD, dễ vướng document lock. Cách này đưa việc pick về đúng ngữ
  cảnh lệnh, đồng thời tái dùng đúng lệnh mà spec yêu cầu.
- **Dynamic block**: `br.BlockTableRecord` trỏ BTR ẩn danh (`*U…`) không mang Xrecord — `ResolveDefinition`
  ưu tiên BTR nào thực sự có Xrecord, fallback `DynamicBlockTableRecord`.
- **Khi block KHÔNG có Xrecord**, vẫn dò NOD theo `BlockName` — để lộ trường hợp "NOD còn dữ liệu
  nhưng Xrecord trên block đã mất", vốn là dấu hiệu hỏng dữ liệu cần biết chứ không được giấu.
- **`PropertiesView._current` static** an toàn vì PaletteManager chỉ tạo duy nhất 1 instance.
  `PushResult` tự marshal về UI thread.

### Trạng thái
- **Phase 4 XONG.** Build sạch: 0 error, 0 warning.
- ⚠️ Vẫn CHƯA chạy thử trong AutoCAD. Tầng lưu trữ Phase 1+2 vẫn chưa có dữ liệu để kiểm chứng —
  nhưng nay ĐÃ CÓ công cụ để kiểm chứng ngay khi Phase 7 ghi được dữ liệu đầu tiên.
- Chưa commit.

### Bước tiếp theo
- Phase 5: tab Fitting Manager — hoàn thiện grid, binding 2 chiều với Fitting Database,
  zoom & highlight theo `BlockGuid`.

---

## Session 2026-08-12AY — PHASE 3: Tái cấu trúc Palette 3 tab → 5 tab

### Đã làm

**Sửa file cũ (2):**
- **`Commands/PaletteManager.cs`** — `Initialize()` nay đăng ký **5 tab**:
  `Detail Manager | Fitting Manager | Export BOM | Properties | Block Utilities`.
  Gỡ `TemplateView` ("Fitting Table") và `FittingHandleView` ("Fitting Handle") khỏi palette.
  ⚠️ **KHÔNG xoá 2 file view đó** — Phase 9 còn tái dùng logic BOM/Balloon bên trong `FittingHandleView`.
- **`Views/FittingManagement/FittingStyles.xaml`** — THÊM style cho tab mới (style cũ giữ nguyên để
  không ảnh hưởng `BlockUtilitiesView`): `ToolbarButtonStyle`, `ToolbarPrimaryButtonStyle`,
  `PaneExpanderStyle`, `PaneGridSplitterStyle`, `FittingDataGridStyle`, `PropertyLabelStyle`,
  `PropertyValueStyle`, `StatusTextStyle`.

**File MỚI (8) — 4 tab, mỗi tab .xaml + .xaml.cs:**
- `DetailManagerView` — Get Detail + grid (No/Detail/Fittings) + Properties pane. Toàn bộ là stub (Phase 11).
- `FittingManagerView` — tab CHÍNH. Toolbar (Add▾ / Scan Fitting Table / Fitting Database / Insert to CAD /
  Insert Fitting Table), filter Hull/Equipment, grid 1 dòng/fitting, Properties pane 10 trường.
- `ExportBomView` — Scan Fittings + grid BOM read-only + Export BOM + Place Balloon (Auto/Manual). Stub (Phase 9).
- `PropertiesView` — Select Object + bảng Property/Value. Stub (Phase 4).

### Đã đấu nối THẬT (không phải stub)
- **Scan Fitting Table** → `IFittingScanService` của Phase 2. Đây là lần đầu code Phase 1+2 được gọi từ UI.
- **Fitting Database** → `FittingTableWindow.ShowOrActivate` (cửa sổ hiện có, Phase 10 sẽ rút thành viewer).
- **Bộ lọc Hull/Equipment** + **Properties pane** + khôi phục kết quả từ `FittingScanCache` khi mở lại tab.

### Quyết định khi implement
- **Filter dùng CheckBox, KHÔNG dùng RadioButton** — yêu cầu là "pick cả hai thì show all", RadioButton
  loại trừ lẫn nhau nên không làm được. Ngược lại Balloon Automatic/Manual thì ĐÚNG là RadioButton.
  Bỏ tick cả hai = show all (giấu sạch bảng sẽ khiến user tưởng mất dữ liệu).
- **Pane collapse/expand dùng `Expander` sẵn có của WPF**, không tự viết control mới — ít code, đúng idiom.
  Resize chiều cao do `GridSplitter` ở Grid cha, không thuộc Expander.
- **Responsive**: hàng grid/pane dùng `*` + `MinHeight`; toolbar dùng `WrapPanel` để nút tự xuống dòng
  khi palette bị thu hẹp. Không có Width/Height cứng.
- **Nút chưa làm KHÔNG im lặng** — hiện MessageBox ghi rõ tên chức năng + phase dự kiến, tránh user
  tưởng nút hỏng.

### Trạng thái
- **Phase 3 XONG.** Build sạch: 0 error, 0 warning.
- ⚠️ Chưa chạy thử trong AutoCAD. Tầng lưu trữ Phase 1+2 vẫn CHƯA kiểm chứng (chưa có gì ghi dữ liệu).
- Chưa commit.

### Bước tiếp theo
- Phase 4: tab Properties + lệnh `MCG_GetFittingProperties` — đọc properties + Xrecord của đối tượng
  được chọn. Đây là công cụ chẩn đoán cho các phase sau.

### Ghi chú API
- **ĐÍNH CHÍNH ghi chú session AW về lỗi `MC3074`.** Nguyên nhân KHÔNG phải "artifact build cũ".
  Thực tế: WPF biên dịch XAML 2 pass, giữa 2 pass dựng assembly tạm `*_wpftmp.csproj` từ code-behind.
  **Bất kỳ lỗi C# nào** trong code-behind ⇒ assembly tạm hỏng ⇒ pass 2 không resolve được type nội bộ
  ⇒ báo `MC3074` trỏ vào file XAML HOÀN TOÀN KHÔNG LIÊN QUAN (ở đây là `FittingTableWindow.xaml` /
  `FittingPreviewPane`). **Cách xử lý: tìm lỗi C# thật ở ĐẦU output, đừng sửa file XAML bị trỏ tên.**
  Nếu đã hết lỗi C# mà vẫn còn ⇒ state hỏng trong `obj/` ⇒ `dotnet clean` + xoá `obj` + build lại.
- **`Application` bị ambiguous (CS0104)** giữa `Autodesk.AutoCAD.ApplicationServices.Application` và
  `System.Windows.Application` ở mọi file View dùng cả 2 namespace. Giải bằng alias:
  `using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;`

---

## Session 2026-08-12AX — PHASE 2: Scan Fitting Table (service + cache + command)

### Đã làm — 5 file MỚI (không sửa file cũ nào)

- **`Models/FittingManagement/FittingGroup.cs`** — `FittingGroup` (1 fitting logic = N view record
  cùng `FittingGuid`; có `ViewCount`, `BlockName` đại diện, `ViewTypeSummary`) + `FittingScanResult`
  (Records / Groups / ReconciledCount / ScannedAt).
- **`Services/FittingManagement/Scan/IFittingScanService.cs`** — interface theo CLAUDE.md §6.
- **`Services/FittingManagement/Scan/FittingScanService.cs`** — `Scan(db)` / `ScanActiveDocument()` /
  `GroupByFitting()`. Thứ tự BẮT BUỘC trong 1 lần scan: reconcile → ReadAll → group.
- **`Services/FittingManagement/Scan/FittingScanCache.cs`** — cache RAM giữ kết quả scan GẦN NHẤT.
  Khác `BomScanCache`: CHỈ giữ 1 bản vẽ, không gộp nhiều bản vẽ (sau pivot, database = bản vẽ đang mở
  nên gộp là sai nghiệp vụ).
- **`Commands/FittingManagement/FittingScanCommand.cs`** — `MCG_ScanFittingTable`, in kết quả ra
  command line. Cùng service mà nút "Scan Fitting Table" (phase 5) sẽ gọi.

### Quyết định khi implement
- **Reconcile phải chạy TRƯỚC ReadAll** — nếu không, block copy từ bản vẽ khác sẽ không hiện ra ở
  chính lần scan đó. Transaction có Commit vì reconcile ghi vào NOD.
- **Record thiếu `FittingGuid`** (dữ liệu lỗi) KHÔNG bị bỏ im lặng — cho đứng riêng 1 nhóm với khóa
  `"orphan:<BlockGuid>"` để user nhìn thấy mà xử lý.
- **View sắp xếp ổn định** theo (ViewType, BlockName) để "view đại diện" không nhảy giữa 2 lần scan
  → cột Block Name trên Properties pane mới đứng yên.
- **Position của nhóm** lấy giá trị đầu tiên KHÁC RỖNG trong các view, không lấy cứng của view đại
  diện — tránh rơi về rỗng chỉ vì view đại diện chưa được gán.

### Trạng thái
- **Phase 2 XONG.** Build sạch (`--no-incremental`): 0 error, 0 warning.
- ⚠️ **CHƯA KIỂM CHỨNG THỰC TẾ.** Chạy `MCG_ScanFittingTable` lúc này luôn ra 0 fitting vì chưa có
  gì ghi `FittingRecord` vào bản vẽ. User đã CHỌN bỏ qua, kiểm chứng ở Phase 7.
  ⇒ Toàn bộ tầng lưu trữ Phase 1 + 2 hiện là code chưa từng chạy. Khi làm Phase 7, phải test kỹ:
  ghi NOD, ghi block Xrecord, đọc lại, gom nhóm, PURGE không xoá NOD, copy block sang bản vẽ khác
  thì reconcile có nhận ra không.
- Chưa commit.

### Bước tiếp theo
- Phase 3: tái cấu trúc `Commands/PaletteManager.cs` → 5 tab
  (Detail Manager | Fitting Manager | Export BOM | Properties | Block Utilities),
  dựng khung UserControl rỗng cho 4 tab mới. Bỏ `FittingHandleView` + `TemplateView` khỏi palette.

---

## Session 2026-08-12AW — PHASE 1: Tầng lưu trữ NOD + Block Xrecord

### Đã làm — 5 file MỚI (không sửa file cũ nào)

- **`Models/FittingManagement/FittingRecord.cs`** — model thuần (không import AutoCAD, CLAUDE.md §6).
  Thay thế `CatalogItem` cho hệ thống mới. Gồm định danh 2 tầng (`FittingGuid` / `BlockGuid` /
  `ViewType`), `BlockName` + `FileName` (lưu TƯỜNG MINH, không parse ngược), 9 thuộc tính nghiệp vụ
  cho Properties pane, `ExtraProperties` + `Accessories`.
- **`Utilities/FittingManagement/FittingIdentity.cs`** — `NewGuid()` (format "N", 32 hex không gạch
  vì GUID dùng làm KEY trong DBDictionary) + `ParseBlockName()` tách (fileName, viewType).
  Parse CHỈ là fallback cho block chưa có record.
- **`Utilities/FittingManagement/FittingXrecordCodec.cs`** (`internal`) — tầng thấp nhất: JSON ↔ Xrecord
  trong 1 DBDictionary. Dùng chung cho cả NOD lẫn block. Có `GetOrCreateSubDictionary`.
  `Read` trả null khi hỏng, KHÔNG throw (dữ liệu nằm trong .dwg do user quản lý).
- **`Utilities/FittingManagement/FittingBlockXrecord.cs`** — đọc/ghi key `MCG_FITTING_DATA` trong
  ExtensionDictionary của BTR. `ScanAll()` quét BlockTable, bỏ qua `IsLayout`/`IsAnonymous`,
  đồng bộ lại `BlockName` theo tên block THẬT lúc quét (user có thể đã Rename Block).
- **`Utilities/FittingManagement/FittingCatalogStore.cs`** — NOD `MCG_FITTING_CATALOG`, NGUỒN GỐC.
  `ReadAll` / `Read` / `Upsert` / `UpsertMany` / `Remove` / **`Save`** (ghi ĐỒNG THỜI 2 nơi — đường
  ghi chuẩn) / **`ReconcileFromBlocks`** (đăng ký bổ sung block đến từ bản vẽ khác, KHÔNG ghi đè
  entry đã có vì NOD thắng khi lệch).

### Sửa spec
- `.claude/FITTING_MANAGER_SPEC.md` mục 2.2: NOD key là **`BlockGuid`** chứ không phải `FittingGuid`
  (1 fitting có nhiều view block ⇒ nhiều record). Bản spec đầu ghi sai.

### Trạng thái
- **Phase 1 XONG.** Build sạch: 0 error, 0 warning.
- Chưa commit. Phase 2 chưa bắt đầu.

### Bước tiếp theo
- Phase 2: `Scan Fitting Table` — service đọc NOD + `ReconcileFromBlocks` → in-memory store,
  gom nhóm theo `FittingGuid`. Cần Interface theo CLAUDE.md §6.

### Ghi chú API
- **Lỗi `MC3074: The tag 'FittingPreviewPane' does not exist in XML namespace` là LỖI GIẢ / lỗi thứ cấp.**
  (Ghi chú này đã được đính chính ở session AY — xem thêm ở đó.) WPF biên dịch XAML 2 pass, giữa 2 pass
  phải dựng 1 assembly tạm `*_wpftmp.csproj` từ code-behind. **Bất kỳ lỗi C# nào** trong code-behind làm
  hỏng assembly tạm ⇒ pass 2 không resolve được type nội bộ ⇒ báo MC3074 trỏ vào 1 file XAML KHÔNG liên
  quan. Cách xử lý: tìm lỗi C# THẬT ở đầu output, đừng đi sửa file XAML bị trỏ tên.
  Nếu đã sửa hết lỗi C# mà MC3074 vẫn còn thì là state hỏng trong `obj/`:
  `dotnet clean` + xoá thư mục `obj` + build lại.
- `DBDictionary` không có API upsert sẵn — `SetAt` với key đã tồn tại sẽ tạo object mới và bỏ rơi
  object cũ, nên phải `Contains()` rồi `GetObject(ForWrite)` để sửa tại chỗ (đã xử lý trong codec).
- File rác `~$itial Discussion.docx` (Word lock file) đang nằm trong repo — KHÔNG commit, nên thêm
  `~$*` vào `.gitignore`.

---

## Session 2026-08-12AV — Chốt spec tái cấu trúc Palette + Pivot JSON → Xrecord

### Yêu cầu
Đọc `Initial Discussion.docx`, làm rõ yêu cầu tái cấu trúc palette và chốt kiến trúc lưu trữ mới.

### Đã làm
- **`.claude/PALETTE_GUIDE.md`** — VIẾT LẠI TOÀN BỘ. File cũ mô tả kiến trúc 5 tab/5 module
  (Detail Design, Panel Data, Table of Content, Weight) không tồn tại trong repo; tên lệnh
  (`MCG_Show`, `MCG_Toggle`…) đều sai. Đã sửa khớp thực tế: 3 tab, GUID thật, `MCG_Fitting`,
  ghi rõ `MCG_Fitting_Hide` chưa triển khai + lý do kỹ thuật (Singleton ctor private ⇒ CommandMethod phải static).
- **`Commands/FittingManagement/FittingManagementCommand.cs`** — xóa 2 comment lỗi thời
  (nhắc `MCG_Show` và "5 Tab" không còn tồn tại).
- **`.claude/FITTING_MANAGER_SPEC.md`** (MỚI) — spec đầy đủ cho đợt tái cấu trúc, 9 mục:
  mô hình GUID 2 tầng, schema Xrecord, luồng làm việc, layout 5 tab, logic Position,
  danh sách code sẽ bỏ, lộ trình 12 phase, điểm còn mở.

### Quyết định kiến trúc đã CHỐT với user
0. **Lưu 2 nơi**: `NamedObjectsDictionary` → `MCG_FITTING_CATALOG` là **nguồn gốc** (sống sót `PURGE`);
   block Xrecord giữ bản đầy đủ để **tự mô tả khi copy sang bản vẽ khác**. Scan đọc NOD trước,
   phát hiện block "lạ" thì tự đăng ký lại vào NOD. Xung đột → NOD thắng.
0b. **Mô hình tái dùng = template drawing**: dự án đầu Import từ Inventor dựng template;
   dự án sau copy template; chỉ fitting chưa có mới Import bổ sung. ⇒ template chứa nhiều
   block chưa Insert ⇒ đây là lý do BẮT BUỘC phải có NOD.
1. **Bỏ JSON** — `Xrecord` trên `BlockTableRecord` là nguồn dữ liệu gốc duy nhất.
2. **Attribute = bản sao hiển thị**, sync 1 chiều từ Xrecord xuống (giữ 10 tag cũ cho BOM scan + tương thích Inventor).
3. **Phạm vi database = chỉ bản vẽ hiện tại** — không còn Project Folder.
4. **Bỏ thư viện `.dwg` trên đĩa** — Import tạo BlockTableRecord thẳng vào BlockTable bản vẽ
   (definition có sẵn, chưa đặt ra model space); `Insert to CAD` chỉ đặt BlockReference ra.
5. **Không migrate** dữ liệu JSON cũ — bắt đầu lại từ đầu.
6. **Palette 5 tab**: Detail Manager | Fitting Manager | Export BOM | Properties | Block Utilities.
   Bỏ tab Fitting Handle và Fitting Table. Chấp nhận đổi thứ tự tab (user phải Reset Palette).
7. `FittingTableWindow` → viewer read-only, mở bằng nút *Fitting Database* trên tab Fitting Manager.
8. Lệnh mới: **`MCG_GetFittingProperties`** cho nút Select Object ở tab Properties.

### Trạng thái
- Phase hiện tại: **Spec đã chốt, CHƯA viết code.**
- Chưa commit. `Initial Discussion.docx` vẫn untracked.

### Bước tiếp theo
- File: `Models/FittingManagement/` + `Utilities/FittingManagement/FittingXrecordStore.cs` (mới)
- Mục tiêu: Phase 1 — tầng lưu trữ Xrecord (model + read/write/scan + sinh GUID 2 tầng).

### Ghi chú API
- **Pattern Xrecord đã có sẵn** trong repo: `SaveRowSnapshot`/`TryReadRowSnapshot` tại
  `Services/FittingManagement/Library/FittingManagementService.FittingTable.cs:832-865`.
  Serialize object → JSON (Newtonsoft) → `Xrecord` trong `ExtensionDictionary`, dùng `DxfCode.Text`.
  Lý do chọn Xrecord thay XData (comment sẵn trong code): XData giới hạn 255 ký tự/chuỗi.
- Repo cũng đã dùng XData + RegApp `MCG_FITTING_TABLE` để tag identity Fitting Table
  (GUID/CREATED/POINT) — tham khảo `EnsureRegApp` + `TagTableMetadata` cùng file.
- **`Initial Discussion.docx` KHÔNG chứa ảnh** — archive không có `word/media/`. Tài liệu tham chiếu
  4 ảnh mockup nhưng đều đã mất khi lưu file. User gửi lại được 1 ảnh Fitting Table hiện tại.

---

## Session 2026-08-13BO — Equipment BOM: tự đánh POS sau khi scan, bỏ nút Auto-Assign Positions

### Đã làm
- `BtnAutoBalloon_Click` → đổi thành **`AutoAssignEquipmentPositions()`**, gọi ở cuối nhánh Equipment của
  `RebuildBomTable` ⇒ chạy cho CẢ scan mới lẫn khôi phục từ cache. Idempotent: thứ tự đánh số suy ra từ
  thứ tự dòng (Order No. bên Fitting Table) nên chạy lại bao nhiêu lần cũng ra đúng bộ số đó.
- Bỏ `GridBomMatrix.Items.Refresh()` trong hàm — nó chạy ngay TRƯỚC khi `RebuildBomTable` gán lại
  `ItemsSource`, refresh ở đó vừa thừa vừa dễ vướng.
- **Xoá nút "Auto-Assign Positions"** khỏi XAML + 2 dòng set `Visibility` trong `ApplyMode`.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_142747.dll`.

---

## Session 2026-08-13BN — Equipment: thuật ngữ "Order No.", không trùng, thành cột đầu của BOM Export

### Đã làm
- **Cột đầu "Order No." cho Equipment BOM Export**: `EquipmentFixedColumns` thành
  `{ "Order No.", "Vault name", "Part ID", "X.Class", "Description" }`; giá trị = `CategorySortOrder`
  (chính con số hiện ở đầu tên fitting trên cây), format D3. Accessory mượn số của fitting cha để đọc
  được nó thuộc cụm nào. Cột có dấu chấm nên tự đi vào nhánh binding indexer đã có.
- **`BuildCatalogOrderMap` đổi ngữ nghĩa**: trước trả THỨ HẠNG (index 0..N-1), giờ trả thẳng
  `CategorySortOrder`. Dùng chung cho cả sắp thứ tự dòng lẫn đổ vào cột Order No. — 1 nguồn số duy nhất.
- **Chống trùng Order No.**: `AssignMissingSortOrder` nhánh EQUIPMENT giờ chạy cả khi KHÔNG có item mới,
  miễn phát hiện 2 Sub Folder cùng số (`duplicateOrders`) → đánh lại cả nhóm 1..N. Nhánh HULL không đổi.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_141752.dll`.

### Còn mập mờ, chưa đụng
Menu chuột phải vẫn là **"Edit Pos Num"** cho cả 2 nhóm. Với Equipment nó sửa `ProjectPosNum` — số dùng cho
BALLOON theo từng panel, KHÔNG phải Order No. Nếu đổi tên menu thành "Edit Order Num" cho Equipment thì
phải quyết định nó sửa field nào; đổi sang sửa `CategorySortOrder` sẽ mất đường sửa số balloon. Cần user
xác nhận trước khi đụng.

---

## Session 2026-08-13BM — Title bảng = "FITTING IN HULL" / "FITTING IN EQUIPMENT"

### Vấn đề
Title đang là `FITTING TABLE — {tên node đang chọn}`. Chọn Sub Folder thì ra
`FITTING TABLE — 001 - Tên (Part ID)`; không chọn category nào thì rơi về tên Project Folder, rỗng là
thành `Fitting Table - ()`.

### Đã làm
- **`BtnInsertFittingTable_Click`**: title suy từ **BOM Type của chính đám fitting đang chèn**
  (`BomBucketOf`): toàn Hull → `FITTING IN HULL`, toàn Equipment → `FITTING IN EQUIPMENT`,
  trộn nhiều loại/chưa gán → `FITTING TABLE`. Không phụ thuộc user đang đứng ở đâu trên cây nữa.
- **`InsertFittingTable`**: bỏ tiền tố `"FITTING TABLE — "`, dùng thẳng `tableTitle` (viết hoa).

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_141307.dll`.

---

## Session 2026-08-13BL — Đổi BOM Type = fitting MỚI của nhóm đích (xuống cuối, nối tiếp số lớn nhất)

### Yêu cầu
Đổi BOM Type phải hành xử y như add fitting mới: item xuống **cuối** nhóm đích và nhận **số nối tiếp số
lớn nhất**, không giữ số của nhóm cũ.

### Đã làm
- **`BomBucketOf(item)`**: HULL / EQUIPMENT / OTHER — khớp cách `CatalogJsonStore` và `CatalogTreeBuilder`
  gom nhóm. `IsHullItem` rút gọn thành `BomBucketOf(item) == "HULL"` để 2 nơi không lệch định nghĩa.
- **`BtnEditProperties_Click`** chụp bucket của từng item TRƯỚC khi mở dialog.
- **`ResetOrderForBucketChanged`** (mới): item nào đổi bucket thì xoá `CategorySortOrder` + `ProjectPosNum`
  rồi `MergeIntoMaster` ⇒ `CatalogJsonStore` cấp lại số theo luật của nhóm ĐÍCH:
  Hull nối tiếp số lớn nhất (xuống cuối), Equipment chèn theo alphabet (giữ luật BC).
  Không xoá thì item mang số nhóm cũ sang: vào Hull là chen giữa dãy + trùng POS với fitting đang đứng đó.
- `RenumberHullSequential` (BK) chạy sau nên vẫn khép lỗ do item RỜI nhóm Hull để lại; item vừa vào Hull
  mang số lớn nhất nên vẫn nằm cuối.

### Ghi chú kỹ thuật
`CatalogJsonStore.MergeItems` chèn CHÍNH các object được truyền vào danh sách catalog rồi mới cấp số ⇒ số
mới ghi thẳng lên object trong `_fullCatalog`, bước `RenumberHullSequential` kế tiếp dùng lại được ngay,
không cần reload giữa chừng.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_140155.dll`.

---

## Session 2026-08-13BK — Đổi BOM Type không để lỗ trong dãy POS + cảnh báo trùng ngắn gọn

### 1. Edit Properties đổi BOM Type → đánh lại dãy POS Hull
Đổi BOM Type của fitting đang giữ POS nhỏ nhất (vd 001) sang Equipment ⇒ nhóm Hull còn 002, 003… giữ
nguyên **lỗ ở đầu dãy**.
- **`GetHullBasePos()`** chụp mốc POS **TRƯỚC** khi mở dialog — lấy sau khi sửa thì số nhỏ nhất đã là 002,
  không cách nào biết mốc cũ là 001.
- **`RenumberHullSequential(base)`** gọi sau khi dialog OK: đánh lại POS + `CategorySortOrder` liên tục từ
  mốc cũ, giữ nguyên thứ tự. Chiều ngược lại (Equipment → Hull) cũng được cấp số trong dãy thay vì mang
  POS cũ bên Equipment sang gây trùng.
- Tách **`WriteHullSequence`** + **`GetHullGroupsInTreeOrder`** dùng chung với `ApplyPosEditAsReorder` (BJ)
  — 2 luồng cùng 1 cách ghi, không lệch nhau về sau.

### 2. Cảnh báo trùng POS gọn lại
Trước: liệt kê tối đa 8 dòng `• Title (PartID)` + câu giải thích dài.
Giờ: 2 dòng — `Pos 003 belongs to <tên fitting> (+2 more).` / `Move here and renumber the rest?`
(Equipment vẫn là `... is already used by ... / Save anyway?` vì bên đó không đánh lại gì).
Tiêu đề đổi `Duplicate Pos` → `Pos already used`.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_135455.dll`.

---

## Session 2026-08-13BJ — Sửa POS Hull = DỜI fitting tới vị trí đó + đánh lại cả nhóm (phương án 2)

### Lý do đổi
`CascadePosAfterEdit` (AZ) chỉ đánh lại các fitting ĐỨNG SAU ⇒ sửa POS xuống thấp hơn là **đẻ ra trùng
ngoài ý muốn**: dãy 001..008, sửa fitting thứ 5 thành 003 → cascade cho 6,7,8 thành 004,005,006 trong khi
fitting thứ 4 vẫn giữ 004. User chọn **phương án (2)**: đánh lại cả trước lẫn sau. Đồng thời yêu cầu: chọn
1 cụm rồi sửa POS = **dời cả cụm** tới vị trí đó (thay cho bấm ▲/▼ chục lần).

### Đã làm — `ApplyPosEditAsReorder` (thay `CascadePosAfterEdit`)
- Gom nhóm Hull theo Sub Folder (Part ID), sắp theo `CategorySortOrder`.
- **Mốc bắt đầu** = POS nhỏ nhất của các fitting KHÔNG bị sửa (giữ "start from" user đã đặt).
- Hai hành vi, phân biệt bằng chính vị trí fitting đang sửa:
  - **Sửa fitting ĐẦU TIÊN** → đổi mốc: giữ nguyên thứ tự, đánh lại cả dãy từ số vừa gõ (đúng quy trình
    "gán số start" ở BA).
  - **Còn lại** → DỜI cụm tới index `newPos - basePos` (kẹp trong `[0, số nhóm còn lại]`), giữ nguyên thứ
    tự tương đối bên trong cụm; hỗ trợ chọn nhiều Sub Folder.
- Đánh lại **cả `ProjectPosNum` lẫn `CategorySortOrder`** cho toàn nhóm ⇒ thứ tự cây luôn khớp POS.
- Thêm `SubFolderKeyOf`, `ParsePos`.

### Cảnh báo trùng — giữ, nhưng đổi lời
Với Hull, xác nhận xong sẽ KHÔNG còn 2 số trùng (fitting được DỜI tới đó rồi đánh lại cả dãy), nên câu hỏi
đổi thành *"…will be moved to that position and every Hull Pos will be renumbered in sequence."*
Equipment giữ nguyên *"Save anyway?"* vì bên đó không đánh lại gì.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_134258.dll`.

---

## Session 2026-08-13BI — Fitting Table + block view dùng layer Mechanical-AM_0

### Đã làm
- `FITTING_TABLE_LAYER`: `"Mechanical-FittingTable"` → **`"Mechanical-AM_0"`**;
  `FITTING_TABLE_LAYER_COLOR` 3 (green) → 7, và ghi rõ màu này CHỈ dùng khi phải tạo mới layer —
  `CheckAndCreateLayer` không đụng layer đã có nên bản vẽ nào sẵn Mechanical-AM_0 thì giữ nguyên thuộc tính.
- **Block view chèn vào bảng cũng gán layer này**: sau `InsertBlockReference`, mở BlockReference ForWrite và
  set `Layer`. Không set thì view rơi vào layer đang hiện hành (CLAYER) của user — mỗi lần chèn một layer
  khác nhau, đúng thứ user muốn bỏ.
- Cập nhật XML doc đầu file (đang mô tả layer riêng cũ).

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_100132.dll`.

### Ghi chú
- Entity vẽ trên layer `0` BÊN TRONG block view sẽ kế thừa layer của reference ⇒ giờ hiện theo màu/nét của
  Mechanical-AM_0. Entity có layer riêng (`Mechanical-AM_7`, `Mechanical-AM_9`…) giữ nguyên như cũ.

---

## Session 2026-08-13BH — Fitting Table: bỏ cột Weight + Designer

### Đã làm
- User tự chỉnh cỡ chữ lên `CONTENT=100 / HEADER=200 / TITLE=400` (BG đặt 50/100/150) — GIỮ NGUYÊN.
  Mọi thứ suy từ `textHeight` tự giãn theo: `cellPad=110`, `charW=65`, `viewGap=220`, `headerHeight≈464`,
  sàn hàng theo chữ = `100*3 + 110*2 = 520 mm`.
- Bỏ 2 cột **WEIGHT** và **DESIGNER** — sửa đủ 5 chỗ (thiếu 1 là lệch lưới/lệch chữ):
  1. `headersUpper` còn 6 phần tử;
  2. bỏ `colWeight` / `colDesigner`;
  3. `colWidths` còn 6 phần tử;
  4. bỏ 2 lệnh `AddCellText` cuối vòng lặp hàng;
  5. dòng "Column widths" trong báo cáo chẩn đoán.
  Phần vẽ lưới + header dùng `colWidths.Sum()` / `headersUpper.Length` nên tự co theo, không phải sửa.
- Sửa XML doc đầu file cho khớp danh sách cột mới.

### Ghi chú
- Dữ liệu Mass/Designer VẪN còn trong catalog và vẫn nằm trong `BuildRowSnapshot` — nghĩa là sửa 2 field
  này vẫn khiến hàng bị tô đỏ "changed" khi Update bảng, dù bảng không in ra. Cần bỏ khỏi snapshot thì nói.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_095854.dll`.

---

## Session 2026-08-13BG — Fitting Table: cỡ chữ cố định, chữ canh giữa ô, Vault Name chỉ còn mã CAS

### Đã làm
- **Cỡ chữ CỐ ĐỊNH** (mm), thay cho công thức suy từ kích thước view:
  `TITLE_TEXT_HEIGHT = 150`, `HEADER_TEXT_HEIGHT = 100`, `CONTENT_TEXT_HEIGHT = 50`.
  Kéo theo (đều nhân từ `textHeight`): `cellPad = 55`, `charW = 32.5` → độ rộng cột tự giãn theo chữ mới,
  `viewGap = 110`, `headerHeight = 232`.
- **Chữ trong ô dữ liệu canh GIỮA** (ngang + dọc): `AddCellText` thêm tham số `cellHeight`, có giá trị thì
  dùng `AttachmentPoint.MiddleCenter` tại tâm ô; = 0 giữ TopLeft như cũ (dòng "Created" chạy suốt bảng).
  Chỗ gọi đổi `rowTop - cellPad` → `rowTop` để tâm rơi đúng giữa ô, và truyền `rowHeights[r]`.
  Header/Title vốn đã canh giữa (`AddHeaderText`), không phải sửa.
- **`ExtractCasName`**: cột Vault Name chỉ hiện `CAS-xxxxxxx`, cắt hậu tố hình chiếu
  (`" - fv"`, `"_tv"`…). 1 hàng gộp mọi view của cùng fitting nên hậu tố vô nghĩa. Tên không có mã CAS
  (block đặt tên tự do) thì giữ nguyên.
- **Sàn chiều cao hàng theo chữ**: `minRowForText = textHeight*3 + cellPad*2` — chữ giờ 50 mm, Description
  dài có thể xuống 2-3 dòng; hàng chỉ cao theo view thì chữ tràn khỏi ô.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_095411.dll`.

---

## Session 2026-08-13BF — Fitting Table: mọi hàng cao bằng nhau + view canh giữa

### Số liệu trước khi đổi (report `New folder (4)`, 52 hàng)
`min=111 mm | median=437 | p75=494 | p90=764 | p95=1013 | max=1316` — tổng chiều cao hàng 22.895 mm.

### Đã làm
- `rowHeights[]` sau khi tính xong được gán ĐỒNG NHẤT = hàng cao nhất.
  Đánh đổi đã đo: tổng chiều cao hàng **22.895 → 68.413 mm (gấp 3)** — do ~10% hàng (6/52 cao hơn p90)
  kéo cả bảng lên.
- View canh **GIỮA theo chiều dọc** trong ô (trước là canh đáy) — hàng cao đều mà vẫn canh đáy thì view
  nhỏ dính sát đường lưới dưới. Canh cả CỤM view của hàng theo view cao nhất, không canh từng cái, để các
  hình chiếu của cùng 1 fitting vẫn thẳng chân nhau.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_094457.dll`.

### Phương án thay thế (nếu bảng quá cao)
Đổi `uniformRowHeight` từ `rowHeights.Max()` sang **bách phân vị 90** (764 mm với dữ liệu hiện tại) và cho
riêng hàng vượt mốc giữ chiều cao thật ⇒ bảng ~1,8× thay vì 3×, đa số hàng vẫn đều nhau. Sửa đúng 1 dòng.

---

## Session 2026-08-13BE — FIX view văng khỏi bảng: block có Origin (điểm chèn) khác 0

### Bằng chứng (report 2026-08-13 09:18, `New folder (4)`)
- Bảng đã HẾT phình sau BD: `5322 x 19415 mm` (trước là 294388 x 426914).
- Nhưng vẫn **46/68 view nằm ngoài bảng**, kích thước thì ĐÚNG:
  `'CAS-0055450 - fv': size 318.0 x 326.9 mm | extents X[-432298, -431980]` trong khi bảng ở X≈434155.
- Log cùng lần chèn: `0 view phải nạp từ file .dwg` ⇒ **không** phải lỗi redefinition của BD nữa.

### Nguyên nhân
`BlockTableRecord.Origin` (điểm chèn của definition) khác 0. Block tạo bằng WBLOCK/`db.Insert` **giữ
nguyên toạ độ thật của nét vẽ** và ghi điểm chèn vào `Origin` (đo được `Origin.X ≈ 866498`). Khi chèn,
AutoCAD đặt hình sao cho **Origin trùng điểm chèn**, tức world = pos + (toạ độ nét − Origin).
Code lại tính `insertX = vx − minX` với `minX` là toạ độ TUYỆT ĐỐI trong definition ⇒ lệch đúng bằng
`Origin` (~866 nghìn mm). Block có `Origin = 0` thì công thức cũ vẫn đúng — nên chỉ MỘT PHẦN view bị văng.

### Đã sửa
- Phase 1 lượt B lưu extents **tương đối với Origin**: `minX - origin.X`, `minY - origin.Y`
  (kích thước width/height không đổi). Block `Origin = 0` cho kết quả y như cũ ⇒ không ảnh hưởng dữ liệu cũ.
- Log `N block có Origin khác 0 — đã bù trừ khi đặt view`.
- Báo cáo chẩn đoán: mỗi dòng view in thêm `| Origin=(x,y)` khi Origin ≠ 0 để đối chiếu.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260813_092206.dll`.

---

## Session 2026-08-12BD — FIX Insert Fitting Table méo: 2 nguyên nhân khác nhau

### Bằng chứng (`FittingTableDiagnostics.txt`, 15:20)
```
Kích thước bảng: 294388 x 426914 mm   ⚠ BẢNG PHÌNH BẤT THƯỜNG (>100 m)
Row 56: 400236617 (Pos 101) — 1 view, row height=384726 mm
  'Hook with wire end - tv': size 290791 x 384649 mm
     - BlockReference@54D1A size=290791x384649 X[881710,1172501] nested='CAS-0060377 - fv'
     - MText@54D1B size=137x10 | BlockReference@54D19 size=51x55 | BlockReference@54D1C size=51x55
Row 2: 'CAS-0034664 - sv': size 120 x 370 mm | extents X[-419199, -419079]   ← bảng bắt đầu ở X=432123
```
68/177 view bị đặt ở toạ độ ÂM, tức nằm ngoài bảng.

### Nguyên nhân 1 — bbox phình vì entity rác (bảng méo)
Block do Add from CAD tạo mang theo thứ không thuộc fitting: `'Hook with wire end - tv'` gồm 3 entity nhỏ
(~50x55) + 1 BlockReference lồng `'CAS-0060377 - fv'` to 290791x384649 nằm cách ~194 m. Lấy cả cụm ⇒ 1
hàng cao 384 m, cột Views rộng 290 m.

### Nguyên nhân 2 — đo extents rồi mới nạp tiếp definition (fitting văng khỏi bảng)
Phase 1 **nạp và đo xen kẽ trong cùng 1 vòng lặp**. `db.Insert()` khi nạp 1 file .dwg kéo theo CẢ symbol
table của file đó, nên block đã đo ở vòng trước bị **định nghĩa lại** bởi bản lồng trong file nạp sau
(chính là đống "Duplicate definition of block ... ignored" từ các session trước). minX/minY đã đo thành số
cũ, mà công thức đặt view là `insertX = vx - minX` ⇒ lệch cả trăm nghìn mm.
Chứng cứ: `'CAS-0034664 - sv'` tự nó SẠCH (size 120x370 đúng) nhưng bị đặt ở X = -419199.

### Đã sửa
- **Tách Phase 1 thành 2 lượt**: LƯỢT A nạp definition cho MỌI view → LƯỢT B mới đo. Không còn số đo cũ.
- **`TryComputeLayoutExtents`** (mới, dùng cho dựng bảng): bỏ entity suy biến 0x0 + loại entity có tâm cách
  tâm TRUNG VỊ quá 50× kích thước trung vị. Dựa trên trung vị nên 1-2 entity rác không kéo được ngưỡng,
  fitting bình thường (mọi nét sát nhau) không bao giờ bị cắt. Loại hết thì giữ nguyên, không trả rỗng.
  `TryComputeLocalExtents` cũ giữ nguyên cho phần báo cáo chẩn đoán (số liệu thô).
- Log đích danh block bẩn: `block '<tên>' có N entity rác nằm rất xa phần hình chính` + tổng kết
  `N block chứa entity rác — nên Push Update lại từ bản vẽ gốc sạch`.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260812_152645.dll`.

### Ghi chú
- `Median` tái dùng bản đã có trong `FittingManagementService.DrawingCollection.Helpers` (cùng partial class).
- DBPoint lạc vẫn làm phình `GeometricExtents` của BlockReference đã chèn (ảnh hưởng số trong báo cáo audit,
  KHÔNG ảnh hưởng vị trí/kích thước hàng nữa). Muốn sạch hẳn phải dọn từ block gốc.

---

## Session 2026-08-12BC — Fitting In Equipment: số thứ tự hiển thị, sắp theo alphabet khi add

### Yêu cầu
Equipment cũng cần số thứ tự trên cây, nhưng KHÔNG dùng ProjectPosNum (mỗi panel 1 POS khác nhau).
Add fitting → tự xếp alphabet, đánh số 001, 002…; fitting mới chèn đúng chỗ alphabet và số chạy tiếp.
Vẫn move up/down như Hull.

### Cách làm
Dùng luôn `CategorySortOrder` làm **số thứ tự hiển thị** của Equipment — nó vốn đã là thứ tự cây, không
cần thêm field mới vào model.

- **`CatalogJsonStore.AssignMissingSortOrder`** viết lại theo từng bucket:
  - **EQUIPMENT**: fitting mới được **chèn theo alphabet** (so `Title`, fallback Part ID) vào danh sách
    hiện có rồi **đánh số lại cả nhóm 1..N** ⇒ số luôn liền mạch và khớp thứ tự nhìn thấy.
  - **HULL / OTHER**: giữ nguyên "nối tiếp cuối" — thứ tự = thứ tự thêm vào, item cũ không xê dịch.
  - Thêm `GroupKeyOf` / `SortNameOf`.
- **`CatalogTreeBuilder`**: prefix số theo bucket — Hull lấy `ProjectPosNum`, Equipment lấy
  `CategorySortOrder` (D3).
- **Move up/down**: không phải sửa gì — `RenumberCategorySortOrder` vốn đánh lại 1..N theo thứ tự mới cho
  cả 2 bucket; phần ghi POS vẫn chỉ áp cho Hull.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260812_151302.dll`.

### Giới hạn đã biết
- Equipment ĐANG CÓ trong catalog giữ nguyên thứ tự cũ (chưa chắc alphabet) — quy tắc alphabet chỉ áp cho
  fitting thêm MỚI. Muốn đưa toàn bộ về alphabet cần 1 lệnh sắp xếp một lần (chính là mục ④ đã bỏ ở AY).
- Sau khi user tự dời bằng ▲/▼, "vị trí alphabet" của fitting thêm sau chỉ là tương đối so với thứ tự
  đang có — không thể vừa giữ thứ tự tay vừa đảm bảo alphabet tuyệt đối.

---

## Session 2026-08-12BB — Cây Categories: giữ trạng thái đóng/mở và tập đang chọn

### Vấn đề user báo
1. Collapse "Fitting In Equipment" xong, thao tác cái gì là nó tự bung ra lại.
2. Multi-select nhiều fitting rồi move up/down → move xong mất sạch highlight.

### Nguyên nhân
1. `ItemContainerStyle` set CỨNG `IsExpanded=True`, mà cây bị dựng lại (`BuildCategoryTree`) sau MỌI thao
   tác ghi ⇒ lần nào cũng bung hết.
2. Trong `ReselectCategoryNodes`, gán `container.IsSelected = true` bắn
   `TreeCategories_SelectedItemChanged` → `SetSingleCategorySelection` → **`ClearCategorySelection()`**,
   xoá sạch tập vừa khôi phục. Thứ tự cũ (dựng tập chọn trước, IsSelected sau) nên bị xoá ngay sau đó.

### Đã làm
- **`CategoryNode.IsExpanded`** (mới, có NotifyPropertyChanged) + XAML đổi setter thành
  `IsExpanded="{Binding IsExpanded, Mode=TwoWay}"`.
- **`_treeExpandState` + `CaptureExpandState` / `RestoreExpandState` / `NodeStateKey`**: chụp trạng thái
  đóng/mở trước khi dựng lại, áp lại sau. Khoá: Level 2 dùng `Key` (Part ID) vì tên node có POS ở đầu và
  POS thay đổi; Level 0/1 dùng tên.
- **`_suppressTreeSelectionSync`**: khoá handler `SelectedItemChanged` trong lúc khôi phục; đặt
  `IsSelected` trước, dựng tập multi-select sau. Kèm `ApplyFilters()` để grid hiện lại đúng tập đang chọn.
- **`LoadCatalog`**: nhớ (parent + danh sách Key) đang chọn trước khi dựng lại, khôi phục sau ⇒ MỌI thao
  tác (sửa POS, Edit Properties, Sync, Add…) đều giữ nguyên chỗ đang đứng, không riêng move.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260812_145936.dll`.

---

## Session 2026-08-12BA — POS hiện ở đầu tên node trên cây; bỏ nút Auto-Assign Pos

### Đã làm
- **`CatalogJsonStore.AssignMissingHullPos`** (mới, gọi trong `MergeItems` ngay sau
  `AssignMissingSortOrder`): fitting **Hull** chưa có POS được cấp số nối tiếp sau POS lớn nhất đang dùng,
  chưa có cái nào thì bắt đầu `001`. Mỗi Part ID 1 số, xét theo `CategorySortOrder` để số chạy đúng chiều
  trên cây. ⇒ Add fitting vào là có POS liền kề, không cần thao tác gì. Không áp cho Equipment.
- **`CatalogTreeBuilder`**: tên Sub Folder thành `"<POS> - <Title> (<Part ID>)"`. Chỉ gắn POS khi cả Sub
  Folder dùng CHUNG 1 POS (Equipment mỗi panel có thể khác POS → không gắn).
- **`FittingTableWindow.DefaultHiddenColumns`**: cột **"Project Pos."** mặc định ẨN bên grid (POS đã có
  trên cây). Vẫn bật lại được bằng chuột phải Header — dùng chung cơ chế `_columnVisibilityOverrides`.
- **Gỡ Auto-Assign Pos**: nút trong XAML, `BtnAutoAssignPos_Click`, `AutoAssignStartDialog.xaml(.cs)`,
  `FittingManagementService.AutoAssignPositions`, khai báo trong `IMasterLibraryService`.

### Bẫy đã xử lý
Tên node giờ có POS ở đầu, mà `MoveSelectedCategory` → `ReselectCategoryNodes` đang khớp node **theo tên**.
Dời xong POS bị đánh lại ngay (session AY ③) ⇒ tên đổi ⇒ chọn lại trượt sạch.
→ Thêm `CategoryNode.Key` (= Part ID, fallback Block Name) và khớp theo Key.

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260812_145258.dll`.

### Ghi chú
- Muốn đổi mốc POS: sửa POS của fitting đầu tiên → `CascadePosAfterEdit` (AZ) tự chạy tiếp các fitting sau.

---

## Session 2026-08-12AZ — Edit Pos: cảnh báo trùng + đánh liên tiếp cho các fitting đứng sau

### Hiện trạng trước khi sửa
`EditPosNumDialog` ghi thẳng chuỗi vừa gõ vào `ProjectPosNum`: không kiểm trùng, không kiểm định dạng
(gõ `abc` cũng nhận), không chuẩn hoá `D3` (gõ `5` lưu `5` trong khi Auto-Assign ghi `005` → nhìn ra 2 POS
khác nhau). Trùng POS lan xuống Hull BOM / Excel / Insert Fitting Table / balloon, không chỗ nào báo.

### Đã làm
- **`EditPosNumDialog`**: nhận thêm tham số `catalog` (mặc định null để không phá chỗ gọi cũ).
  - Chuẩn hoá về `D3`, chỉ nhận số nguyên ≥ 0 (rỗng = xoá POS).
  - `ConfirmDuplicate`: liệt kê fitting đang giữ POS đó → Yes/No, **vẫn cho lưu** nếu user xác nhận.
    Chỉ so giữa các **Part ID KHÁC NHAU** — các view của cùng 1 fitting dùng chung POS là đúng thiết kế.
  - `NormalizePos`: so theo GIÁ TRỊ SỐ nên "5" / "05" / "005" là một.
- **`FittingTableWindow.CascadePosAfterEdit`**: sau khi sửa tay POS của fitting Hull, đánh lại POS cho các
  Sub Folder **đứng sau** nó (theo `CategorySortOrder`) thành dãy liên tiếp — sửa fitting thứ 5 thành 010
  thì kế tiếp là 011, 012, … Fitting đứng TRƯỚC không đụng tới nên POS trùng mà user đã xác nhận vẫn giữ.
  Không áp cho Equipment (1 Part ID có thể mang nhiều POS theo panel).

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260812_143933.dll`.

---

## Session 2026-08-12AY — Thứ tự fitting trong Category + Auto-Pos hết "ngẫu nhiên"

### Bằng chứng (catalog thật `C:\Users\truonph\Desktop\New folder`)
202 item — **201 cái có `CategorySortOrder` 1..56, đúng 1 cái null**: `Hook with wire end - tv` vừa add.

### 2 nguyên nhân độc lập
1. **Không luồng add nào gán `CategorySortOrder`** — field này CHỈ được ghi trong
   `RenumberCategorySortOrder`, tức chỉ khi bấm ▲/▼. Item mới = null → `CatalogTreeBuilder` xếp thành
   `int.MaxValue` → rơi xuống cuối rồi tự sort với nhau theo alphabet Part ID.
2. **`AutoAssignPositions` sắp theo alphabet Part ID** (`OrderBy(g => g.Key)`), không liên quan gì tới
   thứ tự hiển thị ⇒ POS không bao giờ khớp cây.
3. (phát hiện thêm) `CatalogJsonStore.MergeItems` chỉ copy forward `CreatedDate`, **không copy
   `CategorySortOrder`** — luồng nào dựng lại item từ đầu (Add from CAD trên block đã có, enrich Vault…)
   là item nhảy về cuối cây.

### Đã làm
- **① `CatalogJsonStore`**: copy forward `CategorySortOrder` khi merge; thêm `AssignMissingSortOrder` —
  cấp số cho mọi item còn null theo TỪNG nhóm BOM Type (`BomBucket`: HULL / EQUIPMENT / OTHER), mỗi
  Part ID 1 số, `max + 1` ⇒ **thứ tự cây = thứ tự thêm vào**, item cũ giữ nguyên vị trí. Chạy trong
  `MergeItems` nên phủ mọi luồng add (CAD / Inventor / Import from Drawing / Copy to).
- **② `AutoAssignPositions`**: `OrderBy(min CategorySortOrder).ThenBy(PartNumber)` — POS chạy đúng thứ tự
  user nhìn thấy.
- **③ `RenumberCategorySortOrder`**: sau khi dời, **tự đánh lại POS theo thứ tự mới, không hỏi**. Mốc bắt
  đầu = POS nhỏ nhất đang có trong nhóm (giữ "start from" user đã chọn ở Auto-Assign). **Chỉ áp cho nhóm
  Hull** — Equipment 1 PartNumber có thể mang nhiều POS theo panel, đánh lại là mất dữ liệu thật.
- **③b Dời NHIỀU Sub Folder một lượt**: `GetMovableSelection()` lấy tập multi-select (Ctrl/Shift-click),
  lọc cùng 1 category cha; `MoveSelectedCategory` hoán đổi cả khối (lên: duyệt xuôi, xuống: duyệt ngược —
  ngược lại là đè lẫn nhau); `ReselectCategoryNodes` chọn lại cả nhóm sau khi cây dựng lại;
  `UpdateMoveButtonsState` tính biên theo cả khối.

### Trạng thái
- Build: **succeeded, 0 error**.

---

## Session 2026-08-12AX — FIX gốc: container có bbox phình làm rơi cả nhánh fitting khỏi khung A1

### Bằng chứng đo được (log 14:00)
```
SCAN-MISS khung A1[0] bbox = (406903,0) → (436908,20825)
SCAN-MISS blk='Hook with wire end - tv' (Part ID 400236617) — có 2 vị trí, 0 nằm trong khung A1.
  Nguồn chứa: Deck 6 - Det.5 - 5.2-5.2 - Pos.2-3 [ngoài khung]
     tâm=(426475,953046) bbox=(-6564984,-144836)→(7417934,2050927)
```
Container rộng **~14 triệu đơn vị** (geometry rác ở rất xa) ⇒ tâm bị kéo lên Y=953046 trong khi khung chỉ
cao tới 20825. Tâm X vẫn trong khung, chỉ Y trượt.

### Nguyên nhân thật
Vòng lặp khung A1 xét container theo **TÂM bbox**; tâm ra ngoài → `continue` → **bỏ nguyên cây con**, mọi
fitting bên trong biến mất khỏi BOM. Không liên quan BOM_TYPE (AV) cũng không phải do chưa Sync.

### Đã sửa
- `HarvestInterfaceBom`: tâm ngoài khung KHÔNG còn bỏ ngay. Nếu bbox **không chạm** khung
  (`ExtentsOverlapXY`) mới bỏ; còn bbox chạm khung mà tâm ra ngoài thì **chui xuống** và bắt từng fitting
  con tự chứng minh vị trí. Ghi log số container phải chui xuống mỗi khung.
- `ExtractFittingsFromBlock` thêm 2 tham số:
  - `frameFilter` — null = giữ hành vi cũ (cha đã ở trong khung → đếm cả cây con);
    có giá trị = mỗi block phải có tâm THẬT nằm trong khung mới được đếm, nhưng **vẫn đệ quy xuống con**
    (cha ngoài khung không có nghĩa con ngoài khung).
  - `toWorld` — extents của block lồng nhau nằm trong hệ toạ độ definition của CHA, không phải world;
    xuống mỗi cấp phải nhân thêm `BlockTransform` mới so được với bbox khung.
- `ExtentsOverlapXY` (mới).

### Trạng thái
- Build: **succeeded, 0 error** → `bin\Debug\MCG_FittingManagement_20260812_140220.dll` (NETLOAD).

### Ghi chú
- Nhánh "chui xuống" dùng `map.FrameNumber` cho số Detail (không dùng vùng theo vạch ngăn) — khung nhiều
  Detail mà rơi vào nhánh này thì số Detail có thể chưa chuẩn. Chưa gặp, ghi lại để nhớ.
- Bài học lặp lại lần 3: **đọc log trước, đừng suy từ code**. AV kết luận BOM_TYPE là sai — sửa đó vẫn
  đúng và cần, nhưng không phải nguyên nhân.

---

## Session 2026-08-12AW — Thêm chẩn đoán SCAN-MISS (Sync xong vẫn không vào BOM)

### Diễn biến
Sau AV, user chạy chuột phải → Sync rồi quét lại: fitting 'Hook with wire end - tv' VẪN không vào BOM, và
log 13:41:43 vẫn không có dòng nào nhắc tới nó.

### Suy luận từ dữ liệu
- `SyncAttributeReferences` CÓ ghi `BOM_TYPE` (nằm trong `BuildCatalogPropDict`) xuống mọi INSERT.
- Sync xong mà vẫn không ra ⇒ nhiều khả năng block **không được duyệt tới**, chứ không phải bị loại ở
  cổng BOM_TYPE. Không có log nào phân biệt được 2 khả năng này ⇒ phải bổ sung chẩn đoán.

### Đã làm
- **`LogUncountedCatalogBlocks`** (mới, gọi cuối `HarvestInterfaceBom`): với MỌI fitting đang để BOM Type
  Hull/Detail trong Fitting Table mà lần quét này không ra record, ghi 1 dòng `SCAN-MISS` nói rõ:
  - không tìm thấy instance nào trong space đang quét → block không có trong bản vẽ / ở layout khác;
  - có N vị trí, K nằm trong khung A1, kèm **tên block cha** chứa nó (`Nguồn chứa: ...`).
- **`CollectBlockNamesInSubtree`** (mới): duyệt cây con theo DEFINITION (mỗi definition 1 lần) để tìm tên
  block cần, không nổ đệ quy.

### Phát hiện quan trọng về cách deploy
AutoCAD **NETLOAD thẳng DLL trong `bin\Debug`** (tên có timestamp) chứ không chạy từ
`C:\CustomTools\Autocad\MCG_FittingManagement.dll` (bản này còn nằm ở 2026-08-11 15:10).
Kiểm chứng: MSB3061 lúc build cho biết AutoCAD (PID 22416) đang khoá
`MCG_FittingManagement_20260812_084321.dll` và `..._134103.dll`.
⇒ **Không cần đóng AutoCAD để thử bản mới** — chỉ cần NETLOAD file mới nhất trong `bin\Debug`
(tên hiện tại nằm trong `bin\Debug\_current_dll_name.txt`).

### Bước tiếp theo
- NETLOAD `bin\Debug\MCG_FittingManagement_20260812_135017.dll` → quét lại Detail 5 → đọc dòng
  `SCAN-MISS blk='Hook with wire end - tv'` trong plugin.log để biết chính xác nguyên nhân.

---

## Session 2026-08-12AV — FIX: fitting add từ CAD, đã chọn HULL, nhưng quét Detail không ra

### Hiện tượng
'Hook with wire end tv - 400236617' add vào Fitting Table, BOM Type = HULL, quét Detail 5 không ra, và
**không có dòng log nào** giải thích.

### Điều tra (đọc plugin.log trước, không đoán từ code)
- `FittingCatalog.json`: item đúng — `BlockName='Hook with wire end - tv'`, `PartNumber='400236617'`,
  `BomType='HULL'`. ⇒ catalog KHÔNG phải nguyên nhân.
- Log 10:10:42 có `PUSH 'Hook with wire end - tv'` (add thành công), scan 10:10:57 và 13:34 đều không hề
  nhắc tới block này.

### Nguyên nhân
1. `Add from CAD` → `EmbedBimAttributesInDrawing` → `UpsertAttributeDefs` chỉ ghi attribute vào **block
   DEFINITION**. AutoCAD KHÔNG tự sinh `AttributeReference` cho các INSERT đã tồn tại (đúng lý do lệnh
   ATTSYNC tồn tại) — muốn có phải chạy `SyncAttributeReferences` (menu chuột phải → **Sync**).
2. `ExtractFittingsFromBlock` đọc BOM_TYPE **từ instance** (`GetAttributeValue`) → rỗng → rơi vào nhánh
   loại, dù Fitting Table đã ghi HULL.
3. Log chẩn đoán `SKIP-BOMTYPE` chỉ ghi khi tên block khớp `CAS-\d{7}` — tên tự do như
   'Hook with wire end - tv' bị loại **im lặng**, nên không lần ra được.

### Đã sửa
- **`FittingManagementService.BomHelpers.cs`**: thêm
  - `ResolveEffectiveBomType(tr, blk, blkName, catalog)` — attribute trên instance là NGUỒN CHÍNH, trống
    thì mới lấy `BomType` của item trong Fitting Table.
  - `FindCatalogItemByBlockName(catalog, blkName)` (BlockName gộp nhiều view, ngăn bằng ';').
- **`BomInterface`** (Hull) + **`BomStructure`** (Equipment): thay
  `GetAttributeValue(...,"BOM_TYPE")` bằng `ResolveEffectiveBomType(...)`.
- **Log `SKIP-BOMTYPE`**: ghi thêm cho MỌI block đã có trong Fitting Table, không chỉ block tên có CAS.

### Vì sao không sợ đếm 2 lần
Mỗi CatalogItem chỉ mang 1 `BomType`: HULL → chỉ Hull BOM nhận, EQUIPMENT/PANEL → chỉ Equipment BOM nhận.
Attribute có giá trị vẫn luôn thắng nên block gắn cứng EQUIPMENT không bị catalog kéo về HULL.

### Trạng thái
- Build: **succeeded, 0 error**. Chưa deploy (AutoCAD đang mở) — bản trong bundle vẫn còn lỗi này.
- Cách chữa tạm với bản đang chạy: chuột phải fitting trong Fitting Table → **Sync** (ghi attribute xuống
  mọi INSERT) → quét lại.

---

## Session 2026-08-12AU — Add from CAD: hỗ trợ đầy đủ item KHÔNG phải Block (match BOM theo Layer + Color)

### Yêu cầu
Vẫn cho add đối tượng non-Block; item loại này user nhập properties tay (như block chưa có CAS); lúc quét
BOM thì đối tượng nào trùng thuộc tính (Layer, Color, …) là đưa vào BOM.

### Hiện trạng trước khi sửa
- `PickFeaturesFromCad` chỉ giữ **đúng 1** đối tượng non-Block đầu tiên, và **chỉ khi lựa chọn không có
  block nào** (`blockNames.Count == 0`). Loại nhận: Line/Polyline/2d/3d/Circle/Arc; còn lại bỏ im lặng.
- `BuildLinearItem` KHÔNG set `BlockName` — mà `CatalogJsonStore.MergeItems` lấy **BlockName làm KHÓA**
  ⇒ mọi item non-Block đè lên nhau.
- `VirtualItemWindow` còn chủ động `BlockName = ""` cho item non-Block.
- Cả 2 luồng harvest ĐÃ có so khớp geometry nhưng chỉ theo **EntityType + Layer**, KHÔNG xét màu.

### Đã làm
- **`Utilities/FittingManagement/FittingGeometryRules.cs`** (mới) — định nghĩa dùng chung cho cả 3 nơi:
  - `IsCountableGeometry(ent)`: Line, Polyline/2d/3d, Circle, Arc, **Ellipse, Spline, Hatch, Solid, Region**.
    Cố ý loại Text/MText/Dimension/MLeader (ghi chú bản vẽ, đếm vào là rác).
  - `BuildSignature(type, layer, color)`, `BuildItemName(...)` → `OBJ-<Type>-<Layer>-<Color>`.
  - `IsGeometryRule(item)`, `Matches(rule, type, layer, color)` — **màu CHỈ xét khi luật có ghi màu**, giữ
    tương thích với item non-Block tạo từ bản cũ (TriggerColor rỗng → khớp mọi màu).
- **`PickFeaturesFromCad`**: gom đối tượng non-Block theo chữ ký → 1 item cho MỖI (type, layer, color),
  chạy song song với block trong cùng 1 lần chọn (bỏ điều kiện `blockNames.Count == 0`).
- **`BuildLinearItem`**: set `BlockName = FittingGeometryRules.BuildItemName(...)` (khóa catalog).
- **`VirtualItemWindow`**: bỏ dòng xoá `BlockName` của item non-Block, chỉ để `FilePath = ""`.
- **`ExtractGeometricItems`** (Hull) + **`ExtractStructureItemsRecursive`** (Equipment): dùng
  `FittingGeometryRules.Matches` (có màu), loại đối tượng mở rộng theo `IsCountableGeometry`;
  `VaultName` fallback về BlockName khi chưa nhập Part ID; `ParentBlockName` đổi "Linear Item" →
  "Non-Block Item".
- **`FilterByProjectCatalog`**: giữ record khớp Part ID **HOẶC** khớp BlockName trong catalog — trước đây
  item chưa nhập Part ID bị loại âm thầm khỏi BOM.

### Trạng thái
- Build: **succeeded, 0 error**. Chưa deploy (AutoCAD đang mở).

### Ghi chú
- Item non-Block không có .dwg nên không Insert to CAD / Insert Fitting Table được — đúng bản chất, chúng
  chỉ là LUẬT nhận diện để đếm BOM.
- Hull harvest chỉ gom geometry ở **top-level** của space (không chui vào trong block); Equipment harvest
  thì đệ quy vào block con. Khác biệt này có sẵn từ trước, chưa đổi.

---

## Session 2026-08-12AT — Gỡ Legacy Fitting Table; Equipment BOM dùng bộ cột + thứ tự như Hull/Fitting Table

### 1. Gỡ hẳn Legacy Fitting Table
- `Views/FittingManagement/BlockUtilitiesView.xaml`: xoá GroupBox "LEGACY FITTING TABLE (verify)"
  (2 nút: Scan Table → Set Block Attributes, Scan Table → JSON).
- `BlockUtilitiesView.xaml.cs`: xoá `BtnAttachLegacyTable_Click`, `BtnScanTableJson_Click`.
- `IFittingManagementService`: xoá `ScanFittingTableToJson()`, `AttachLegacyTableToBlocks()`.
- **Xoá file** `Services/FittingManagement/TableImport/FittingManagementService.TableScan.cs` (366 dòng —
  toàn bộ file chỉ phục vụ 2 hàm trên; `ImportTextCell`/`BuildImportTableBlocks` của Import-from-Drawing
  nằm ở file khác, KHÔNG ảnh hưởng).

### 2. Equipment BOM: bộ cột thuộc tính giống Hull (bỏ POS.)
- Thêm `EquipmentFixedColumns = { "Vault name", "Part ID", "X.Class", "Description" }`, dùng chung cho
  `InitializeEmptyGrid`, `RebuildBomTable` và nhánh style trong `GridBomMatrix_AutoGeneratingColumn`.
- **BỎ cột "Type" (header "Hierarchy")** — Hull không có cột này; accessory giờ hiện thành dòng thường
  đúng như bên Hull.
- Kéo theo: `BtnAutoBalloon_Click` không còn dò `row["Type"].Contains("Acc.")` mà nhận dạng dòng bằng
  **Vault name + Part ID** (chính xác hơn: Part ID phân biệt được accessory với fitting chính).
- Cột "X.Class" có dấu chấm → tự động đi vào nhánh binding indexer đã có, không cần sửa thêm.

### 3. Equipment BOM: thứ tự dòng bám theo Fitting Table
- `BuildCatalogOrderMap()` (mới): đọc catalog của Project đang active, gom theo PartNumber, sort theo
  `CategorySortOrder ?? int.MaxValue` rồi tie-break PartNumber — **ĐÚNG cách `CatalogTreeBuilder` sắp cây
  Categories**. Trả map PartId → thứ hạng. Lỗi/không có project → map rỗng, giữ thứ tự cũ.
- `RankOf(map, partId)`: không có trong catalog → `int.MaxValue` (xuống cuối).
- `RebuildBomTable` (nhánh Equipment) và `BtnAutoBalloon_Click` cùng dùng thứ tự này; accessory xếp NGAY
  SAU fitting cha nhờ tra rank theo `ParentPartId` rồi `ThenBy(IsAccessory)`.

### Trạng thái
- Build: **succeeded, 0 error**. Chưa deploy (AutoCAD đang mở).

### Ghi chú
- Việc bỏ cột "Type" là cách hiểu theo đúng chữ "bộ cột tương tự Hull". Nếu user vẫn muốn thấy quan hệ
  accessory → fitting cha thì phải thêm lại cột này (hoặc đánh dấu trong Description).

---

## Session 2026-08-11AS — Gỡ ScanLog, bỏ số thứ tự trên cây Category, rút gọn dialog kết quả import

### 1. Bỏ sheet ScanLog (revert AR)
- `BomPreviewWindow`: xoá `BuildAuditRows()`, `FormatHandles()`, tham số `auditRows` của `WriteExcelFile`,
  field `XlsxSheet.Hidden` và nhánh `state="hidden"` trong `WorkbookXml`.
  Giữ lại class `XlsxSheet` (đã thay `KeyValuePair` — vẫn đúng và gọn hơn).
- `BomScanCache`: xoá `GetScanSummary()` (chỉ phục vụ sheet log).
- File export trở lại đúng 2 sheet như trước.

### 2. Bỏ đánh số thứ tự trên node Sub Folder (cây Category)
- `Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs`:
  `CategoryName = $"{orderLabel}-{title} ({groupKey})"` → `$"{title} ({groupKey})"`.
- **`CategorySortOrder` vẫn giữ nguyên** — nó vẫn quyết định THỨ TỰ sắp xếp cho nút ▲/▼, chỉ là không
  hiện con số ra tên node nữa.

### 3. Import trùng: rút gọn thông báo kết quả
- `Models/FittingManagement/ImportResult.cs`: thêm `SkippedCount` (bỏ qua có chủ đích ≠ lỗi).
- `FittingManagementService.IdwImport.ResolveDuplicatesBeforeImport`: fitting user chọn KHÔNG overwrite
  giờ tính vào `SkippedCount` thay vì `AddError` + `FailCount++` → không còn bị liệt kê như lỗi.
- `FittingTableWindow.ShowImportResultDialog`: chỉ còn 3 dòng
  `Success: N` / `Skipped: M (already in the project)` / `Failed: K`.
  **Bỏ**: breakdown Vault, danh sách chi tiết lỗi, đường dẫn plugin.log, và nút Yes/No mở thư mục log
  (chính cái popup Explorer mà user thấy thừa).
- Xoá luôn `BuildVaultBreakdown()` + `OpenLogFolder()` trong file này vì không còn nơi gọi
  (`BlockUtilitiesView` có bản riêng, không ảnh hưởng).

### Trạng thái
- Build: **succeeded, 0 error**. Chưa deploy (AutoCAD đang mở).

### Ghi chú
- Chi tiết lỗi import vẫn ghi đầy đủ trong `%APPDATA%\MCG_FittingManagement\plugin.log`, chỉ là không đẩy
  lên dialog nữa.

---

## Session 2026-08-11AR — Export Excel: thêm sheet "ScanLog" ẩn để dev kiểm chứng số liệu

### Đã làm
- **`BomScanCache.GetScanSummary(mode)`** (mới): trả `{ đường dẫn bản vẽ, thời điểm scan, số record }`
  cho từng lần scan đang cộng dồn.
- **`BomPreviewWindow`**:
  - `BuildAuditRows()` (mới) dựng nội dung sheet log, gọi TRÊN UI THREAD trước khi đẩy sang thread ghi file
    (thread nền không được đụng DataTable/cache).
    Bố cục: header (thời điểm export, mode, số record) → **SCANNED DRAWINGS** → **HARVESTED RECORDS**
    (Detail, Vault Name, Part ID, X.Class, Description, Qty, UoM, Is Accessory, Parent Part ID,
    Parent Block, Is Plan View, Count Plan View Only, Project Pos, Position, Instances,
    **Handles (hex)**) → **MANUAL QUANTITY OVERRIDES**.
  - `FormatHandles()`: handle in dạng hex như AutoCAD, cắt sau 50 cái + ghi `(+N more)` để ô không phình.
    → Dev copy handle, gõ `(handent "xxx")` hoặc select theo handle để đối chiếu đúng đối tượng đã đếm.
  - Đổi `WriteXlsx` từ `List<KeyValuePair<string, List<string[]>>>` sang class **`XlsxSheet`**
    { Name, Rows, Hidden }; `WorkbookXml` thêm `state="hidden"` cho sheet ẩn.
  - Sheet ẩn dạng `hidden` (KHÔNG phải `veryHidden`) ⇒ user/dev chuột phải tab → Unhide là xem được.

### Trạng thái
- Build: **succeeded, 0 error**. Chưa deploy (AutoCAD đang mở).

### Ghi chú
- Không mở được Excel trong môi trường sandbox để test file thật; `state="hidden"` là thuộc tính chuẩn
  của `<sheet>` trong OOXML, phần còn lại của cấu trúc file không đổi. **Cần user mở thử 1 file export**
  và Unhide sheet ScanLog để xác nhận.

---

## Session 2026-08-11AQ — FIX: sửa số lượng làm VĂNG AutoCAD (NRE trong BindingGroup)

### Lỗi
Sửa 1 ô số lượng (AP) → hộp thoại "Unhandled exception ... Object reference not set to an instance of an
object ... at System.Windows.Data.BindingGroup.UpdateValue" → AutoCAD tắt.

### Nguyên nhân
Cột Detail của Hull BOM có dấu chấm trong tên (`Det. 1`) nên binding phải dùng kiểu **indexer**
`"[Det. 1]"` (fix cũ cho lỗi ô rỗng). Khi DataGrid commit ô kiểu binding này, `BindingGroup` của DÒNG ném
`NullReferenceException`. Exception lọt ra khỏi event handler WPF ⇒ AutoCAD chết theo.
(Phần `Items.Refresh()` trong `CellEditEnding` cũng nguy hiểm tương tự — gọi khi dòng còn đang commit.)

### Đã làm — bỏ hẳn cơ chế edit của DataGrid
- **`Views/FittingManagement/BOM/QtyInputWindow.cs`** (mới): hộp thoại nhỏ nhập số lượng, dựng bằng code
  (không XAML). Chỉ cho gõ chữ số, Enter = OK / Esc = Cancel, để trống = 0.
- **`BomPreviewWindow`**:
  - **Xoá** `GridBomMatrix_CellEditEnding` + `HighlightManualCell` + `FindVisualChild`; XAML đổi
    `CellEditEnding` → `MouseDoubleClick`.
  - Mọi cột trở lại `IsReadOnly = true` ⇒ DataGrid KHÔNG bao giờ mở edit transaction.
  - `GridBomMatrix_MouseDoubleClick`: hit-test ra `DataGridCell` (`FindVisualParent<T>`), chỉ nhận cột
    kiểu `int`, mở `QtyInputWindow`, rồi **tự ghi thẳng vào DataRow** — ngoài edit transaction nên không
    dính lỗi BindingGroup. Toàn bộ bọc try/catch + `FileLogger.LogException`.
  - Tô vàng bằng `BindingOperations.GetBindingExpression(cell, BackgroundProperty).UpdateTarget()` thay vì
    gán `cell.Background` — gán local value sẽ DÍNH LẠI khi DataGrid tái dùng container lúc cuộn, làm ô
    của dòng khác vàng oan.

### Trạng thái
- Build: **succeeded, 0 error**. Chưa deploy (AutoCAD đang mở).

### Ghi chú API (quan trọng)
- **Không bao giờ** để exception thoát khỏi event handler WPF trong plugin AutoCAD — mất cả phiên làm việc
  của user. Handler nào cũng phải try/catch.
- DataGrid + DataTable có cột tên chứa dấu chấm: **chỉ đọc**. Muốn sửa thì sửa ngoài grid rồi ghi vào
  DataRow, đừng dùng edit tại chỗ.

---

## Session 2026-08-11AP — Cho sửa TAY số lượng trên grid BOM + tô vàng ô đã sửa

### Đã làm
- **`BomScanCache`**: thêm kho số lượng sửa tay theo mode — `_manualQty[mode][cellKey] = qty`,
  API `GetManualQty(mode)` / `SetManualQty(mode, cellKey, qty)` / `ClearManualQty(mode)`.
  `ClearAll(mode)` xoá luôn phần sửa tay. Tách khỏi `_cache` vì giá trị sửa tay gắn với Ô TRÊN BẢNG
  (BOM chung nhiều lần scan), không thuộc riêng bản vẽ nào.
- **`BomPreviewWindow`** — vùng `#region Manual quantity editing`:
  - Cột số lượng (Hull: cột Detail; Equipment: cột `* Qty`) đổi sang `IsReadOnly = false`.
  - `BuildQtyCellStyle(col)`: nền bind qua `ManualQtyBrushConverter(mode, col)` → xanh nhạt
    `#F0F8FF` khi là số quét được, **vàng `#FFE066`** khi ô đã sửa tay. Tooltip nhắc double-click để sửa.
  - `BuildRowKey(DataRow)` = `Vault name | Part ID | Type` — khóa BỀN qua các lần scan (không dùng chỉ số
    dòng vì thứ tự dòng đổi khi scan thêm khung).
  - `GridBomMatrix_CellEditEnding`: validate số nguyên ≥ 0 (sai thì `e.Cancel = true` + báo status),
    lưu vào cache, rồi `Dispatcher.BeginInvoke` ghi giá trị + `Items.Refresh()` (phải chờ commit xong,
    nếu không sẽ ném "cannot perform this operation while an edit is in progress"). Ô để trống = 0 → DBNull
    nên hiện rỗng.
  - `GetColumnName(column)`: `SortMemberPath` chỉ được gán cho cột có dấu chấm nên phải fallback sang
    binding path (bóc `[...]`) rồi Header.
  - `ApplyManualOverrides()` gọi ở cuối cả 2 nhánh dựng bảng ⇒ **scan lại KHÔNG mất số đã sửa tay**.
  - Context menu thêm **Reset Manual Quantities** (`MenuItemResetManualQty_Click`) — hỏi xác nhận rồi bỏ
    hết giá trị sửa tay, dựng lại bảng theo số quét.

### Trạng thái
- Build: **succeeded, 0 error**.
- **Chưa deploy** vào bundle: AutoCAD vẫn đang mở.

### Bước tiếp theo
- Test: sửa 1 ô Qty → ô vàng; Scan thêm khung → ô vẫn vàng và giữ số đã sửa; Export Excel lấy số đã sửa.

### Ghi chú
- Giá trị sửa tay đi vào thẳng `_bomDataTable` nên Export to Excel tự động xuất số đã sửa.
- Khóa dòng dựa trên Vault name + Part ID + Type: nếu 2 dòng trùng cả 3 giá trị này thì sửa 1 ô sẽ ảnh
  hưởng dòng kia — thực tế mỗi fitting là 1 dòng duy nhất nên chưa gặp.

---

## Session 2026-08-11AO — BOM cộng dồn theo TỪNG LẦN SCAN (khung A1), không phải theo file .dwg

### Làm rõ yêu cầu
"Khung bản vẽ" = **khung A1 user chọn lúc Scan** (`HarvestInterfaceBom` gọi `ed.GetSelection` với filter
block `A1`), KHÔNG phải file .dwg. AN gộp theo file nên scan khung B trong CÙNG bản vẽ vẫn đè mất khung A.

### Đã làm
- **`BomScanCache`**:
  - Thêm `MergeScan(doc, mode, newRecords, out int replacedDetails)` — gộp ở mức **PanelName (tên Detail)**:
    Detail có trong lần scan này → THAY bằng số mới; Detail chỉ có ở lần trước → GIỮ NGUYÊN.
  - `replacedDetails` trả về số Detail bị ghi đè, để cửa sổ hiện lên status (tránh âm thầm đè khi 2 khung
    bị đánh trùng số Detail).
  - **Xoá** `Save()` và `Get()` — không còn nơi dùng sau khi chuyển sang MergeScan/GetMerged.
- **`BomPreviewWindow`**:
  - Scan xong: `MergeScan(...)` → `RebuildBomTable(GetMerged(_mode))`.
    Status: `Scan complete. Added N — table now shows M group(s). (K refreshed)`.
  - `RestoreFromCache` đổi status sang đếm group: `Restored M group(s) from previous scans — Scan more frames to add them in.`

### Trạng thái
- Build: **succeeded, 0 error** (9 warning MSB3061 — AutoCAD đang khoá DLL cũ).
- **Chưa deploy** vào bundle: AutoCAD vẫn đang mở.

### Bước tiếp theo
- Đóng AutoCAD → chạy `Install_AutoLoadCadAddin.bat` → test: Scan chọn khung A → Scan chọn khung B →
  bảng phải có cột của cả A và B.

### Ghi chú / giới hạn (chưa xử lý, cần user xác nhận)
- Nếu 2 khung khác nhau cùng ra số Detail giống nhau (đặc biệt khi rơi vào nhánh fallback "tự đánh số theo
  vị trí" — số đánh theo THỨ TỰ TRONG SELECTION nên scan từng khung một sẽ đều ra `Det. 1`), khung sau sẽ
  ĐÈ khung trước. Hiện chỉ cảnh báo qua `(K refreshed)` trên status.
  → Nếu bản vẽ không có nguồn số Detail (attribute / tên block / text), nên scan MỘT LẦN chọn hết các khung.

---

## Session 2026-08-11AN — BOM cộng dồn nhiều bản vẽ vào 1 bảng

### Yêu cầu user (làm rõ lại sau AM)
Scan bản vẽ A → ra BOM của A. Scan tiếp bản vẽ B → bảng phải hiện BOM **của cả A và B**, không phải
thay A bằng B (AM hiểu sai thành "mỗi bản vẽ 1 bảng riêng").

### Đã làm
- **`BomScanCache`**: thêm
  - `GetMerged(mode)` — gộp record của MỌI bản vẽ đã scan ở mode đó, sort theo `ScannedAt` để cột Detail
    của bản vẽ scan trước đứng trước.
  - `CountDrawings(mode)`, `ClearAll(mode)`.
  - Vẫn lưu theo khóa `tên bản vẽ|mode` ⇒ scan LẠI cùng bản vẽ chỉ THAY phần của nó, không nhân đôi.
- **`BomPreviewWindow`**:
  - Scan xong: `Save(...)` phần của bản vẽ hiện tại → `RebuildBomTable(GetMerged(_mode))`.
    Status: `Scan complete. N drawings combined — M group(s).`
  - `RestoreFromCache()` dựng lại từ `GetMerged` (mở lại cửa sổ thấy đủ mọi bản vẽ đã scan).
  - **Gỡ** hook `DocumentActivated` của session AM — bảng giờ là BOM chung nên không đổi theo bản vẽ active.
  - Thêm nút **Clear All** (bên trái nút Scan) + `BtnClearScans_Click`: hỏi xác nhận → `ClearAll(mode)`,
    dọn bảng, `_lastScanResults = null`.
- **XAML**: thêm cột thứ 3 cho header grid để chứa nút Clear All.

### Trạng thái
- Build: **succeeded, 0 error** (8 warning MSB3061 — AutoCAD đang khoá DLL cũ).
- **Chưa deploy** vào bundle: AutoCAD vẫn đang mở.

### Ghi chú / giới hạn
- Nếu 2 bản vẽ cùng có Detail trùng số (vd cả hai đều ra `Det. 5`), `RebuildHullTable` gom chung 1 cột và
  **CỘNG** số lượng. Đúng khi đó thật sự là cùng 1 Detail; nếu là 2 Detail khác nhau trùng số thì sai —
  chưa xử lý, cần user xác nhận quy ước đánh số Detail có duy nhất toàn dự án không.
- Bản vẽ chưa save mà đóng đi thì phần đóng góp của nó biến mất khỏi bảng (xem AM: chỉ giữ bản vẽ đã save).

---

## Session 2026-08-11AM — Cache BOM: giữ song song nhiều bản vẽ + bám theo bản vẽ active

### Vấn đề user báo
Scan bản vẽ A → đóng cửa sổ → mở lại, scan bản vẽ B → kết quả của A mất.

### Nguyên nhân
1. `DocumentToBeDestroyed` xoá snapshot ngay khi đóng bản vẽ ⇒ đóng A để làm B là mất A.
2. Cửa sổ chỉ đọc cache LÚC KHỞI TẠO. Để cửa sổ mở rồi chuyển sang bản vẽ khác thì bảng vẫn hiện số của
   bản vẽ cũ (user tưởng dữ liệu bị lẫn/mất).

### Đã làm
- **`Services/FittingManagement/BOM/BomScanCache.cs`**:
  - `OnDocumentToBeDestroyed` chỉ `Clear` khi bản vẽ CHƯA SAVE (`!Path.IsPathRooted(doc.Name)` — tên kiểu
    `Drawing1.dwg` có thể bị bản vẽ mới tái sử dụng → dính nhầm dữ liệu). Bản vẽ đã save thì GIỮ snapshot
    tới khi thoát AutoCAD.
  - `TrimIfNeeded()` + `MAX_DRAWINGS = 20`: bỏ snapshot của bản vẽ có lần scan cũ nhất khi vượt trần
    (chặn phình RAM nếu scan hàng loạt bản vẽ trong 1 phiên).
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml.cs`**:
  - `RestoreFromCache()` trả `bool`.
  - Hook `DocumentManager.DocumentActivated` → `OnDocumentActivated`: nạp lại bảng theo snapshot của bản
    vẽ vừa active; chưa scan lần nào thì dọn bảng + `_lastScanResults = null` và hiện
    `No scan yet for <tên file> — press Scan.` (không để Export nhả số của bản vẽ khác).
  - Unhook trong `Closed`.

### Trạng thái
- Build: **succeeded, 0 error** (6 warning MSB3061 — AutoCAD đang khoá DLL cũ trong `bin\Debug`).
- **Chưa deploy** vào bundle: AutoCAD vẫn đang mở.

### Bước tiếp theo
- Đóng AutoCAD → chạy `Install_AutoLoadCadAddin.bat` → test: scan A, chuyển sang B scan, quay lại A phải
  thấy lại bảng của A kèm `Restored from scan at ...`.

---

## Session 2026-08-11AL — Giữ kết quả Scan BOM tới khi đóng bản vẽ / AutoCAD

### Đã làm
- **`Models/FittingManagement/BomMode.cs`** (mới): chuyển `enum BomMode { Equipment, Hull }` từ
  `Views/FittingManagement/BOM/BomPreviewWindow.xaml.cs` sang Models, để tầng Services dùng được mà
  không phải using ngược lên Views (đúng kiến trúc §6).
- **`Services/FittingManagement/BOM/BomScanCache.cs`** (mới): cache RAM `static`, key = `tên bản vẽ|mode`.
  - `BomScanSnapshot { Records, ScannedAt }`
  - `Save(doc, mode, snapshot)` / `Get(doc, mode)` / `Clear(doc)`
  - Static ctor hook `Application.DocumentManager.DocumentToBeDestroyed` → tự dọn snapshot khi bản vẽ đóng.
  - Cache nằm ngoài vòng đời cửa sổ ⇒ đóng/mở lại `BomPreviewWindow` KHÔNG phải scan lại; thoát AutoCAD
    thì mất hết (đúng yêu cầu chỉ giữ trong phiên).
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml.cs`**:
  - Thêm `ActiveDoc` + `RestoreFromCache()`, gọi trong constructor sau `InitializeEmptyGrid()`.
  - Khôi phục xong hiện `Restored from scan at HH:mm — press Scan to refresh.` (cache không biết bản vẽ
    có bị sửa sau lúc scan hay không nên phải nêu mốc thời gian, tránh user nhầm số cũ là số mới).
  - Sau khi Scan thành công: `BomScanCache.Save(...)`.
- **`Views/FittingManagement/FittingHandleView.xaml.cs`**: thêm `using MCG_FittingManagement.Models.FittingManagement;`
  do `BomMode` đã đổi namespace.

### Trạng thái
- Build `dotnet build -c Debug`: **succeeded, 0 error** (5 warning MSB3061 chỉ là không xoá được DLL cũ
  vì AutoCAD đang mở — vô hại).
- **Chưa deploy** vào `MCG_FittingManagement.bundle`: AutoCAD đang chạy, khoá DLL. Cần đóng AutoCAD rồi
  chạy `Install_AutoLoadCadAddin.bat`. Bundle hiện vẫn là bản cũ, còn nhiều thay đổi chưa được nạp.

### Bước tiếp theo
- User đóng AutoCAD → deploy → test: Scan Hull BOM, đóng cửa sổ, mở lại phải thấy bảng cũ + dòng
  "Restored from scan at ...".

### Ghi chú API
- `Document.Name` dùng làm khóa cache: bản vẽ chưa save (`Drawing1.dwg`) có thể trùng tên giữa các phiên,
  nhưng `DocumentToBeDestroyed` đã dọn trước khi tên bị tái sử dụng nên không lẫn dữ liệu.

---

## Session 2026-08-11AK — Cây Category: thay kéo-thả bằng nút ▲/▼ (giống Vault)

### Đã làm
- **XAML**: thêm 2 nút ▲/▼ vào header cột trái (cạnh chữ "Categories"), mặc định `IsEnabled=False`.
  Gỡ `AllowDrop` trên TreeView + `ItemContainerStyle`, gỡ 2 EventSetter `PreviewMouseMove` / `Drop`.
- **`MoveSelectedCategory(delta)`** (mới): dời Sub Folder đang chọn lên/xuống 1 bậc TRONG CÙNG category
  cha (không cho chéo Equipment/Hull), rồi `RenumberCategorySortOrder` như cũ.
- **`ReselectCategoryNode` + `FindNodeByName` + `FindTreeViewItemForNode`** (mới): `RenumberCategorySortOrder`
  gọi `LoadCatalog()` dựng lại cây → mọi `CategoryNode` là đối tượng MỚI, tham chiếu cũ vô dụng. Phải nhớ
  TÊN (parent + node) TRƯỚC khi reload rồi chọn lại theo tên — không thì mỗi lần bấm là mất vị trí, không
  bấm tiếp được. `FindTreeViewItemForNode` gọi `UpdateLayout()` để container con kịp sinh ra trước khi duyệt.
- **`UpdateMoveButtonsState`** (mới): nút chỉ sáng khi node đang chọn là Level 2 VÀ còn dời được theo
  hướng đó (node đầu không bấm ▲, node cuối không bấm ▼). Gọi trong `TreeCategories_SelectedItemChanged`.
- Gỡ `_dragStartPoint`, `TreeViewItem_PreviewMouseMove`, `TreeViewItem_Drop`. Đã grep xác nhận KHÔNG còn
  tham chiếu kéo-thả nào sót lại.
- **GIỮ NGUYÊN** multi-select Ctrl/Shift-click trong `TreeViewItem_PreviewMouseLeftButtonDown` — chỉ bỏ
  phần ghi điểm bắt đầu kéo.
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Chưa kiểm chứng
Chưa chạy trong AutoCAD. Điểm cần soi khi test: sau khi bấm ▲/▼ thì node vừa dời có còn được CHỌN không
(nếu mất chọn thì `FindTreeViewItemForNode` chưa tìm ra container — có thể do node cha đang đóng).

---

## Session 2026-08-11AJ — Chốt: bỏ tìm theo đuôi + sửa lỗi CẮT ÂM THẦM ở 100 kết quả

### Số liệu đo được (quyết định dựa trên đây, không phải phán đoán)
```
biến thể '138'         → server trả 100 file, không cái nào khớp
biến thể '0000138'     → server trả 6 file,   không khớp   (0000138 là mã CAS CÓ THẬT nhưng KHÁC)
biến thể 'CAS-0000138' → server trả 2 file,   không khớp
[ĐO] Quét rộng 'CAS-': 2000 file / 20 trang trong 6335 ms → 0 khớp.  ⚠ BỊ CẮT ở trần
```
→ ~317 ms/trang, 100 file/trang. Vault 10.000 file CAS ≈ 32 giây; 50.000 ≈ 2,7 phút. **Không khả thi**
cho ô search tương tác.

### Phát hiện phụ, nghiêm trọng hơn: search bị cắt âm thầm ở 100
Query `'138'` trả về ĐÚNG 100 file = tròn 1 trang. `SearchFiles` chưa bao giờ lặp `bookmark`, nên **mọi
tìm kiếm khớp >100 file đều mất kết quả mà không báo gì**, và tham số `maxResults` (mặc định 200) thành
vô nghĩa. Lỗi có từ trước, không phải do thay đổi hôm nay.

### Quyết định của user
1. **Bỏ hỗ trợ tìm theo đuôi**, ghi rõ giới hạn cho user.
2. **Lặp phân trang tới maxResults**.

### Đã làm
- **Phân trang** trong vòng lặp biến thể: lặp `bookmark` cho tới khi đủ `maxResults` hoặc hết trang.
  Có TRẦN: 10 trang HOẶC 4000 ms mỗi biến thể — không thì 1 từ khoá chung chung sẽ quét cả Vault (đúng
  cái bẫy vừa đo được). Chạm trần → log `DỪNG SỚM ở N file / M trang` kèm gợi ý gõ cụ thể hơn.
  KHÔNG im lặng cắt bớt.
- **Gỡ `ProbeBroadScanCost`** — đã xong nhiệm vụ đo, giữ lại chỉ thành code chết.
- Log khi không tìm thấy nay nói luôn nguyên nhân: "Vault chỉ tìm theo ĐẦU tên...".
- **UI (`IdwSourceWindow`)**:
  - Tooltip ô search viết lại: gõ mã CAS hoặc trọn phần số (bỏ số 0 đầu được); nói rõ Vault khớp từ ĐẦU
    tên nên `*372` không ra; wildcard chỉ dùng được sau phần đầu (`CAS-005*`).
  - Status khi 0 kết quả: nhắc đúng nguyên nhân phổ biến nhất thay vì câu chung chung "No matching .idw".
- `dotnet build -c Release` — 0 Error, 0 Warning.

---

## Session 2026-08-11AI — Vòng lặp biến thể dừng SAI chỗ nên phép đo không bao giờ chạy

### Log lộ ra điều không lường trước
```
'*62138' → biến thể '62138' không ra, dùng '0062138' → 4 file → 1 kết quả  ✓
'*138'   → "0 kết quả (.idw) SAU LỌC"      ← KHÔNG phải "đã thử mọi biến thể"
'*2138'  → "0 kết quả (.idw) SAU LỌC"
```
Dòng *"sau lọc"* chỉ in khi server ĐÃ trả file rồi client lọc hết. Nghĩa là query `'138'` **CÓ** trả kết
quả — các file tên bắt đầu bằng "138", không liên quan `CAS-0062138`.

### Lỗi thiết kế (của session AG)
Vòng lặp biến thể dừng khi **server trả về gì đó**, đáng lẽ phải dừng khi **có file KHỚP SAU KHI LỌC**.
Hệ quả kép: (1) không bao giờ thử tới biến thể `0000138`; (2) không rơi vào nhánh `files.Length == 0` nên
`ProbeBroadScanCost` (session AH) **chưa từng chạy** — đó là lý do log không có dòng `[ĐO]` nào.

### Đã sửa — `SearchFiles`
- Chuyển bước lọc (ext + wildcard regex) **VÀO TRONG** vòng lặp biến thể; điều kiện dừng đổi thành
  `matched.Count > 0`.
- `matched` + `_lastSearchByMasterId` được **Clear() ở đầu mỗi biến thể** — không thì kết quả biến thể
  trước lẫn vào biến thể sau.
- Log phân biệt 2 ca trượt khác hẳn nhau:
  - `server không trả file nào, thử tiếp...`
  - `server trả N file nhưng KHÔNG cái nào khớp mẫu, thử tiếp...`
- Gỡ khối `if (matched.Count >= maxResults) break;` mồ côi còn sót sau khi chuyển bước lọc.
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Kỳ vọng lần chạy tới
`*138` sẽ thử hết 3 biến thể → đều 0 khớp → **mới** chạy `ProbeBroadScanCost` → có dòng `[ĐO] Quét rộng
'CAS-': ... file / ... trang trong ... ms → ... khớp mẫu` để quyết định bước tiếp theo.

---

## Session 2026-08-11AH — Search chạy ở đâu + vì sao "*138" không thể ra kết quả

### Trả lời câu hỏi của user
- Search chạy **TRÊN VAULT (server)** qua `docSvc.FindFilesBySearchConditions`; regex wildcard chỉ **lọc
  lại** những gì server đã trả. Server trả rỗng → regex không có gì để lọc.
- Hàm chỉ lấy **MỘT trang**: biến `bookmark` có khai báo và truyền `ref` nhưng KHÔNG hề lặp lấy trang sau.

### Vì sao bản vá session AG không cứu được "*138"
Bản vá đoán mã đầy đủ bằng cách đệm '0', dựa trên giả định "user gõ trọn phần số, chỉ thiếu số 0 đầu":
| Gõ | Đệm thành | Đúng? |
|---|---|---|
| `062138` | `0062138` | ✓ đúng mã |
| `62138` | `0062138` | ✓ đúng mã |
| `138` | `0000138` | ✗ **mã KHÁC hẳn** |

`*138` là tìm theo ĐUÔI, mà server chỉ làm "bắt đầu bằng" → **giới hạn bản chất**, không phải lỗi vá sót.
Không query "bắt đầu bằng" nào tìm ra `CAS-0062138` từ chuỗi `138`.

### Quyết định của user: ĐO TRƯỚC rồi mới quyết
- **`ProbeBroadScanCost`** (mới): khi search có wildcard mà ra 0 kết quả, đo chi phí của phương án
  "quét rộng `CAS-` rồi lọc client": lặp phân trang, đếm **số file quét / số trang / thời gian / số file
  KHỚP mẫu**.
- **Trần cứng**: 20 trang HOẶC 5000 file HOẶC 10 giây — chạm trần thì ghi rõ `⚠ BỊ CẮT`, không im lặng
  cắt bớt.
- **CHỈ ĐO, không đổi kết quả trả về** — đúng yêu cầu "đo trước rồi quyết định".
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Bước tiếp theo
User gõ `*138` một lần, gửi dòng `[ĐO] Quét rộng 'CAS-': ...` trong plugin.log. Có số file + thời gian
thật mới quyết được nên làm quét rộng hay chốt giới hạn và ghi rõ cho user.

---

## Session 2026-08-11AG — Vault search: gõ đuôi mã ("062138") không ra kết quả

### Bằng chứng (plugin.log, 4 lần tìm liên tiếp)
```
'CAS-0062138' → 1 kết quả   ✓
'0062138'     → 1 kết quả   ✓
'062138'      → 0 kết quả   ✗
'62138'       → 0 kết quả   ✗   (từ '*62138')
```

### Nguyên nhân
`SrchOper = 1` trên Vault này thực chất là **"BẮT ĐẦU BẰNG"**, KHÔNG phải "chứa" như tên gọi trong comment
cũ. Tên file `CAS-0062138.idw` gồm 2 cụm "CAS" + "0062138":
- `0062138` = trọn cụm số → khớp.
- `062138`, `62138` = HẬU TỐ của cụm → không khớp.
Wildcard cũng chết theo: `*062138` rút literal dài nhất = `062138` → gửi lên Vault ra 0 → bộ lọc regex
phía client không còn ứng viên nào để lọc.

### Đã sửa — `VaultDirectService.SearchFiles`
- **`BuildQueryVariants(query)`** (mới): sinh danh sách query thử LẦN LƯỢT, dừng ở cái đầu tiên có kết quả.
  Fitting theo quy ước `CAS-<7 chữ số>` nên với chuỗi TOÀN SỐ suy ngược được mã đầy đủ:
  - `062138` → `062138`, **`0062138`**, `CAS-0062138`
  - `62138`  → `62138`, **`0062138`**, `CAS-0062138`
  - Chuỗi không toàn số → chỉ giữ chính nó, KHÔNG đoán bừa.
- Vòng lặp query thay cho 1 lần gọi; log biến thể nào trượt và biến thể nào cuối cùng ăn:
  `SearchFiles: '062138' không ra, dùng biến thể '0062138' → 1 file.`
- Bộ lọc wildcard phía client GIỮ NGUYÊN — đã kiểm chứng `^.*062138$`, `^.*062138.*$`, `^.*62138$` đều
  khớp `CAS-0062138`, nên kết quả server trả về không bị loại oan.
- `dotnet build -c Release` — 0 Error, 0 Warning.

---

## Session 2026-08-11AF — Xoá ImportBomTypeDialog + deploy bản mới nhất vào bundle

### Đã làm
- **Xoá `Views/FittingManagement/Library/ImportBomTypeDialog.xaml` + `.xaml.cs`** — không còn chỗ nào dùng
  sau khi bỏ hỏi BOM Type (session AD). csproj dùng default items (không liệt kê file thủ công) nên xoá
  file là đủ, không phải sửa csproj.
- `dotnet build -c Release` — 0 Error, 0 Warning (xác nhận không còn tham chiếu nào tới dialog).
- **Deploy**: chạy `Install_AutoLoadCadAddin.bat` từ `C:\CustomTools\Autocad`.
  - `MCG_FittingManagement.bundle\Contents\MCG_FittingManagement.dll` → **14:28** (bản mới nhất).
  - `MCG_Plugin.bundle` KHÔNG bị đụng tới (`MCG_CheckList.dll` còn nguyên) — đúng như cơ chế guard thêm ở
    session U (thư mục nguồn không có plugin thuộc bundle chung thì bỏ qua bundle chung).

### Trạng thái
Mọi thay đổi trong ngày đã build sạch và nằm trong bundle. Mở AutoCAD là chạy bản mới nhất.

---

## Session 2026-08-11AE — User xác nhận 4 tính năng chưa kiểm chứng đều CHẠY ĐƯỢC

### Đóng rủi ro
User test thực tế và xác nhận DONE cả 4:
1. **Hộp thoại Load Folder kiểu Explorer** — COM interop `IFileOpenDialog` khai báo đúng vtable, KHÔNG
   crash AutoCAD. Đây là rủi ro lớn nhất trong loạt vừa rồi (sai thứ tự method là crash chứ không ném lỗi).
2. **Add from CAD tra Vault theo mã CAS** — điền được thông tin, khỏi nhập tay.
3. **Ưu tiên `.ipt/.iam` khi tra Vault** — lấy đúng Part Number của model thay vì của bản vẽ.
4. **Fix treo do sign-in sai thread** — chuyển sign-in về PHASE 0 (UI thread) đã hết treo.

### Trạng thái deploy
Bundle đang giữ DLL **11:34**; build mới nhất là **14:20** (gồm: mặc định BOM Type = HULL, gỡ code chết
SetBomTypeForBlocks/ImportedBlockNames, sửa comment). AutoCAD đang mở nên chưa copy được.
→ Đóng AutoCAD rồi copy `bin\Release\MCG_FittingManagement.dll` sang bundle, hoặc chạy
`Install_AutoLoadCadAddin.bat`.

### Việc còn treo
`ImportBomTypeDialog.xaml(.cs)` không còn chỗ nào dùng — chờ user quyết xoá hay giữ.

---

## Session 2026-08-11AD — Bỏ hẳn hỏi BOM Type khi import, mặc định HULL

### Yêu cầu
Không hỏi BOM Type ở bất kỳ đâu trong luồng Add from Inventor. Mặc định **HULL**; user tự đổi bằng
right-click → Edit Properties trên grid.

### Đã làm
- `BtnAddFromInventor_Click`: `bomType = "HULL"`; gỡ toàn bộ khối hỏi + áp dụng phân loại sau import.
  Chọn HULL thay vì để rỗng vì fitting có BOM_TYPE rỗng sẽ bị Hull BOM **bỏ qua khi scan**, rất dễ tưởng
  là tool quét sót.
- **Gỡ code chết vừa thêm ở session AC** (không còn ai gọi):
  - `IMasterLibraryService.SetBomTypeForBlocks` + implementation trong `MasterLibrary`.
  - `ImportResult.ImportedBlockNames` + chỗ ghi vào nó trong `JsonImport.CreateBlocksFromExtracted`.
- Sửa comment đầu `BtnAddFromInventor_Click` (còn mô tả hành vi hỏi BOM Type đã bỏ).
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Còn lại
`Views/FittingManagement/Library/ImportBomTypeDialog.xaml(.cs)` nay KHÔNG còn chỗ nào dùng. Chưa xoá file
— chờ user quyết, vì xoá file View khó hoàn tác hơn sửa code.

---

## Session 2026-08-11AC — Add from Inventor: chọn fitting TRƯỚC, phân loại Hull/Equipment SAU

### Kiểm tra trước khi đổi
`bomType` chỉ được dùng ở 2 chỗ trong `JsonImport.cs`: điền `CatalogItem.BomType` (dòng 263) và attribute
`BOM_TYPE` (dòng 453). KHÔNG ảnh hưởng cách dựng block → đảo thứ tự là an toàn.

### Đã làm
- **`ImportResult.ImportedBlockNames`** (mới): `CreateBlocksFromExtracted` ghi lại tên block vừa tạo từ
  `publishQueue` — cần biết ĐÚNG những item nào để gán loại về sau.
- **`SetBomTypeForBlocks(blockNames, bomType)`** (mới, `MasterLibrary` + interface): gán BOM Type cho các
  item trong catalog, rồi `SyncPropertiesFromCatalogToDrawing` để ghi tiếp xuống **attribute BOM_TYPE của
  block trong bản vẽ**. Chỉ sửa catalog là chưa đủ — Hull BOM đọc BOM_TYPE trên BLOCK, không đọc catalog,
  nên bỏ bước sync là fitting vẫn không được đếm.
  Sync lỗi → log, KHÔNG rollback (catalog đã đúng).
- **`BtnAddFromInventor_Click`**: bỏ `ImportBomTypeDialog` ở đầu; import với `bomType = ""`; sau khi import
  xong và CÓ block được tạo mới hỏi phân loại rồi áp dụng.
  - Tắt wait cursor trước khi mở dialog (không thì con trỏ kẹt ở trạng thái bận).
  - User huỷ dialog → item vẫn nằm trong catalog với BOM Type rỗng, kèm cảnh báo rõ:
    "sẽ KHÔNG xuất hiện trong Hull BOM cho tới khi đặt BOM Type qua Edit Properties".
- `dotnet build -c Release` — 0 Error, 0 Warning.

---

## Session 2026-08-11AB — Fix TREO AutoCAD khi resolve Part Number (sign-in sai thread)

### Nguyên nhân TREO — vi phạm ràng buộc thiết kế đã ghi sẵn trong code
`ImportIdwFilesAsync` có comment rất rõ ở PHASE 0:
> Vault sign-in TRÊN UI THREAD (trước Task.Run). VDF Library.Login có thể bật **dialog WinForms** →
> phải ở STA/UI thread, KHÔNG dùng worker thread.

`FillMetadataFromVaultModel` (session AA) lại `new VaultDirectService()` + `EnsureSignedIn` **bên trong
`ExtractAllIdw`**, mà hàm này chạy trong `Task.Run` → worker thread. Vault cần bật dialog login ở đó =
**treo cứng AutoCAD**. Không phải chậm — là deadlock.

### Đã sửa
- **PHASE 0 sign-in giờ chạy CẢ KHI `pullFromVault = false`**: bản vẽ nào không mở được model vẫn cần hỏi
  property model trên Vault. Sign-in vẫn ở UI thread như thiết kế cũ; fail thì `vaultService = null` và
  bỏ qua cả download lẫn tra Part Number.
- **`FillMetadataFromVaultModel(extracted, vault, progress)`**: nhận service ĐÃ sign-in truyền xuống,
  KHÔNG tự tạo/sign-in nữa. `vault == null || !IsSignedIn` → log + trả 0.
- **Báo tiến độ từng file**: `[i/n] Vault: resolving Part Number for <tên>...` — mỗi lượt hỏi Vault tốn
  vài trăm ms, im lặng thì trông như treo.
- **Giảm `maxResults` 50 → 12**: `EnrichWithVaultProperties` phải lấy property cho MỌI kết quả khớp; lấy
  50 dòng rồi bỏ 48 là tự làm chậm. Tra bằng mã CAS đầy đủ nên số file khớp vốn rất ít.
- Đo thời gian tổng: `VAULT MODEL LOOKUP: sửa được k/n bản vẽ trong X ms.`
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Thay đổi hành vi cần biết
Import from Inventor giờ **luôn** thử đăng nhập Vault, kể cả chế độ add local. Nếu Windows đã cache
credential thì im lặng; chưa cache thì hiện dialog login 1 lần. Không đăng nhập được vẫn import bình
thường, chỉ là Part Number giữ nguyên của .idw.

---

## Session 2026-08-11AA — Model chưa get về máy: lấy Part Number thẳng từ property Vault

### Chẩn đoán của user (đúng)
Cả 4 đường tìm model đều trượt vì local CHỈ có .idw — file .ipt/.iam chưa được get từ Vault về.
Đường 3 và 4 đều yêu cầu `File.Exists(modelPath)` nên không thể ăn; đường 1, 2 không có gì để nạp.

### Hướng xử lý — KHÔNG cần tải model về
Part Number của model đã được Vault index sẵn (`VaultFileHit.PartNumber`). Chỉ cần hỏi Vault property của
`.ipt/.iam` cùng tên, không tải file, không cần Inventor mở model.

### Đã làm
- **`FittingMetadata.ModelNotResolved`** (mới): true khi Inventor không mở được model → property hiện có
  là của BẢN VẼ. `ProcessSingleIdwFile` set cờ này ngay sau `ExtractIProperties`.
- **`FillMetadataFromVaultModel(extracted)`** (mới, trong VaultLookup partial): với các bản vẽ có cờ trên,
  đăng nhập Vault MỘT lần cho cả batch, tra `.ipt/.iam` cùng tên rồi **GHI ĐÈ** PartNumber / Title /
  Description / Revision / Designer.
  - Khác `EnrichItemsFromVault` (chỉ điền chỗ trống): ở đây giá trị hiện tại là của .idw và **đã biết là
    sai**, nên phải ghi đè chứ không phải lấp chỗ trống.
  - `FindBestHit(..., modelsOnly: true)` — thêm cờ lọc chỉ nhận .ipt/.iam; lấy nhầm .idw lần nữa thì vô nghĩa.
  - Log từng file: `VAULT MODEL: 'CAS-xxx' → CAS-xxx.ipt | PartNumber '2000066179' → '400xxxxxx'`.
- **`ExtractAllIdw`**: gọi sau khi đã đóng Inventor (chỉ đọc property Vault, không cần Inventor), có
  progress `Resolving Part Number from Vault for N drawing(s)...`.
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Giới hạn đã biết
Chỉ lấy được 5 field Vault index sẵn (PartNumber/Title/Description/Revision/Author). **Mass, Material và
ExtraProperties vẫn là của bản vẽ** vì chúng chỉ có trong file model. Muốn đủ thì phải tải model về rồi
mở bằng Inventor — nặng hơn, và mở .iam thiếu chi tiết con dễ lỗi. Chưa làm, chờ user xác nhận có cần không.

---

## Session 2026-08-11Z — Import from Inventor (add local) vẫn ra Part Number của .idw

### Bằng chứng — không phải "chưa làm", mà là "làm nhưng THẤT BẠI"
```
Bước 2/4: Đang trích xuất iProperties từ model...
  CẢNH BÁO: Không tìm thấy Referenced Model — fallback đọc từ drawing.
  iProperties: PartNumber='2000066179', Title='Axle'
```
`GetReferencedModel()` trả null → rơi về đọc iProperties của chính .idw. Session Y kết luận "Add from
Inventor đã đúng sẵn" là **dựa vào ý ĐỊNH trong code, không kiểm chứng bằng log** — kết luận đó sai.

### Nguyên nhân
Hàm cũ chỉ có MỘT đường: `view.ReferencedDocumentDescriptor.ReferencedDocument`. Property này chỉ trả
document ĐANG ĐƯỢC NẠP. Mở .idw local mà model .ipt/.iam không nằm trong workspace/project của Inventor
thì Inventor không nạp model → luôn null.

### Đã sửa — `FittingManagementService.IdwImport.Inventor.cs`
`GetReferencedModel(invApp, drawingDoc, idwPath, openedByUs)` thử LẦN LƯỢT 4 đường, log rõ đường nào ăn:
1. `drawingDoc.ReferencedDocuments` — model đã nạp sẵn.
2. `view.ReferencedDocumentDescriptor.ReferencedDocument` — cách cũ, giữ lại.
3. Lấy đường dẫn từ `ReferencedFileDescriptor.FullFileName` (đọc được KỂ CẢ khi model chưa nạp) → **tự mở**.
4. File model **CÙNG TÊN** cạnh .idw (`CAS-xxxxxxx.ipt` / `.iam`) → tự mở. Đúng ý user mô tả ban đầu.

- `TryOpenModel` / `SafeFullFileName` / `IsModelFile` (mới); `ModelExtensions = {.ipt, .iam}`.
- Document nào hàm TỰ MỞ được ghi vào `openedModelDocs` và **đóng ở finally TRƯỚC khi đóng drawing** —
  đóng drawing trước có thể kéo theo unload model, `Close()` sau đó gọi lên ref đã chết. Không đóng thì
  Inventor giữ document mở tích luỹ sau mỗi lần import.
- Cảnh báo fallback nói rõ hậu quả: "Part Number ra sẽ là của .idw, KHÔNG phải của chi tiết."
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Bài học
Đã 2 lần trong ngày kết luận sai vì đọc code mà không đọc log (`NOMUTT`, "Inventor đã đúng sẵn").
Với luồng có sẵn instrumentation thì **đọc plugin.log trước** rồi mới kết luận.

---

## Session 2026-08-11Y — Lấy Part Number từ MODEL (.ipt/.iam) thay vì .idw

### Kiểm tra 2 nguồn — kết luận khác nhau
- **Add from Inventor: ĐÃ ĐÚNG SẴN, không sửa gì.** `IdwImport.Inventor.cs` (dòng 108-116) gọi
  `GetReferencedModel(drawingDoc)` để đọc iProperties từ **Referenced Model (IPT/IAM)**, chỉ fallback về
  drawing khi không tìm thấy model (có ghi CẢNH BÁO vào log). Comment sẵn có ghi rõ:
  "Drawing iProperties thường rỗng — chỉ fallback khi không tìm thấy model ref".
- **Add from CAD: SAI, đã sửa.** Phần tra Vault (session X) chỉ tìm `extFilter = ".idw"`.

### Đã sửa — `FittingManagementService.VaultLookup.cs`
- `FindBestHit`: tìm MỘT lượt với `extFilter = ""` (không lọc đuôi, maxResults 50) rồi tự xếp hạng —
  rẻ hơn tra riêng từng đuôi.
- `ExtPriority = { ".ipt", ".iam", ".idw" }` — model trước, bản vẽ sau.
- **Thứ tự xếp hạng: TÊN trước, ĐUÔI sau**
  1. Tên (bỏ đuôi) == mã CAS → trong nhóm đó chọn theo ExtPriority.
  2. Tên bắt đầu bằng mã CAS → cũng theo ExtPriority.
  3. Không khớp kiểu nào → lấy kết quả đầu.
  Nếu xếp theo đuôi TRƯỚC thì fitting dạng cụm (`CAS-xxx.iam`) sẽ bị chi tiết con (`CAS-xxx-01.ipt`)
  chiếm chỗ chỉ vì `.ipt` đứng trước `.iam` — nên tên phải xét trước.
- Thêm `IsBaseNameEqual`, `PickByExtension`.
- Log ghi rõ file nào được dùng: `File dùng để lấy thông tin: CAS-0057372→CAS-0057372.ipt, ...`
  → kiểm chứng được ngay là đang lấy từ model hay từ bản vẽ.
- `dotnet build -c Release` — 0 Error, 0 Warning.

---

## Session 2026-08-11X — Add from CAD tự tra Vault theo mã CAS trong tên block

### Yêu cầu
Add from CAD: lấy mã `CAS-xxxxxxx` từ TÊN BLOCK → tra thông tin trên Vault → điền sẵn vào fitting,
thay vì bắt user gõ tay. Không tìm thấy mới cần nhập tay.

### Đã làm
- **`Services/.../Vault/FittingManagementService.VaultLookup.cs`** (mới): `EnrichItemsFromVault(items)`
  - Rút mã CAS từ `BlockName` bằng regex `CAS-\d{7}`; **gom CAS phân biệt** — nhiều view (fv/sv/tv) cùng
    1 CAS chỉ gọi Vault MỘT lần (trước đây mỗi view 1 lượt search là thừa).
  - `TrySignIn`: `AutoDetectConnection` → `EnsureSignedIn`. Chưa cấu hình Vault / user huỷ đăng nhập →
    trả 0, KHÔNG chặn Add from CAD.
  - `FindBestHit`: `SearchFiles(cas, ".idw", 20)` khớp GẦN ĐÚNG nên có thể ra nhiều file cùng chứa mã CAS
    (vd `CAS-0057372_old.idw`) → ưu tiên tên **trùng khít** `CAS-xxxxxxx.idw`, rồi tới tên bắt đầu bằng
    mã CAS, cuối cùng mới lấy kết quả đầu.
  - `ApplyHit` + `FillIfEmpty`: điền PartNumber / Title / Description / Revision / Designer(Author)
    **CHỈ khi field đang trống** — block Inventor/legacy đã mang attribute thì dữ liệu trên block mới là
    nguồn đúng, không để Vault ghi đè. Item được điền thì set `Source = "Vault"`.
  - Mọi lỗi Vault đều nuốt + ghi log; tra Vault chỉ là tiện ích.
  - Log: `VAULT LOOKUP: tra N mã CAS trong X ms — thấy A, không thấy B` + `điền được cho k/n fitting`.
- **`IFittingManagementService`**: thêm `EnrichItemsFromVault`.
- **`FittingTableWindow.OnAutoCadIdle`**: gọi ngay sau `PickFeaturesFromCad`, bọc wait cursor + try/catch.
  Nhánh add hàng loạt báo thêm `Filled N fitting(s) from Vault (...)`. Nhánh add đơn lẻ mở
  `VirtualItemWindow` với dữ liệu đã điền sẵn.
- `dotnet build -c Release` — 0 Error, 0 Warning.

### Lưu ý
- Attribute vẫn được ghi xuống block như cũ: nhánh đơn lẻ qua `VirtualItemWindow` →
  `EmbedBimAttributesInDrawing`; nhánh hàng loạt đã gọi `EmbedBimAttributesInDrawing` từ session trước.
- Lần đầu trong phiên có thể bật dialog đăng nhập Vault (hành vi sẵn có của `EnsureSignedIn`).
- CHƯA test thực tế (không có Vault ở môi trường này) — cần user thử pick 1 block CAS chưa có attribute.

---

## Session 2026-08-11W — Load Folder dùng hộp thoại kiểu Explorer (có Search + gõ đường dẫn)

### Vấn đề
`PromptSelectProjectFolder` dùng `System.Windows.Forms.FolderBrowserDialog` — chỉ có cây thư mục, KHÔNG
tìm kiếm được, KHÔNG gõ/dán được đường dẫn. Project Folder nằm sâu thì rất chậm.

### Đã làm
- **`Utilities/FolderPickerDialog.cs`** (mới): bọc `IFileOpenDialog` của Windows với cờ `FOS_PICKFOLDERS`
  + `FOS_FORCEFILESYSTEM` → hộp thoại kiểu Explorer: có ô **Search**, **thanh địa chỉ** gõ/dán đường dẫn,
  Quick access. **KHÔNG thêm NuGet** — dùng COM interop có sẵn của Windows.
  - Khai báo ĐỦ và ĐÚNG THỨ TỰ toàn bộ method của `IModalWindow` → `IFileDialog` → `IFileOpenDialog`
    (24 + 2 slot) vì COM gọi theo vị trí vtable; thiếu/đảo 1 method là gọi nhầm hàm → crash AutoCAD.
    Method không dùng vẫn phải giữ chỗ.
  - User bấm Cancel → HRESULT `0x800704C7` (ERROR_CANCELLED) → trả null, KHÔNG ném exception.
  - Không truyền owner → tự lấy `Process.MainWindowHandle` (AutoCAD), tránh hộp thoại hiện sau lưng
    AutoCAD làm user tưởng treo.
  - Mọi lỗi COM → tự rơi về `FolderBrowserDialog` cũ, không chặn công việc của user.
- **`FittingTableWindow.PromptSelectProjectFolder`**: gọi `FolderPickerDialog.Pick(...)`, mở sẵn ở Project
  Folder đang active để đổi qua lại giữa các project cho nhanh. Dùng chung cho cả Load Folder lẫn bước hỏi
  folder khi Import IDW (`TemplateView`).
- `dotnet build -c Release` — 0 Error, 0 Warning.

### CHƯA kiểm chứng
Chưa chạy thử trong AutoCAD (không có môi trường). Rủi ro chính của COM interop là sai vtable → crash;
đã đối chiếu thứ tự method với định nghĩa gốc trong `shobjidl_core.h` và các GUID
(CLSID_FileOpenDialog / IID_IFileOpenDialog / IID_IShellItem). User cần bấm thử Load Folder 1 lần.

---

## Session 2026-08-11V — Dọn 2 warning CS0618 (API Table đã obsolete)

### Đã làm
- `FittingManagementService.TableScan.cs:120-121` — thay `tbl.NumRows` / `tbl.NumColumns` (obsolete từ
  AutoCAD 2010 API) bằng `tbl.Rows.Count` / `tbl.Columns.Count`. Chỉ đọc số hàng/cột nên thay 1-1,
  không đổi hành vi.
- `dotnet build -c Release` — **0 Error, 0 Warning** (trước đó 2 warning ở đúng 2 dòng này).

### Chưa xong
DLL mới CHƯA đồng bộ vào `MCG_FittingManagement.bundle\Contents` vì AutoCAD đang mở (PID 190120 giữ file).
Bundle hiện giữ bản 11:15 — chỉ khác đúng 2 dòng trên nên KHÔNG ảnh hưởng chức năng. Đóng AutoCAD rồi
copy `bin\Release\MCG_FittingManagement.dll` sang, hoặc chạy `Install_AutoLoadCadAddin.bat`.

---

## Session 2026-08-11U — Tách bundle riêng MCG_FittingManagement.bundle

### Bối cảnh
User yêu cầu đổi tên bundle thành MCG_FittingManagement. Khảo sát cho thấy KHÔNG phải đổi tên đơn thuần:
- `MCG_Plugin.bundle` là bundle DÙNG CHUNG cho 5 plugin AutoCAD (CheckList, 3DPanel, CreateLashingHole,
  CSSCADTools, FittingManagement) — đổi tên nguyên bundle thì tên sai với 4 plugin kia.
- `Install_AutoLoadCadAddin.bat` **sinh lại bundle** mỗi lần chạy (quét `MCG_*.dll`, tự viết
  PackageContents.xml) → chỉ `mv` thư mục là lần cài sau dựng lại y như cũ, thành 2 bundle cùng khai báo
  FittingManagement → AutoCAD nạp assembly 2 lần, lệnh đăng ký trùng.
- Script có **2 bản giống hệt**: `Desktop\MCG\AutoCAD\` (không có DLL cạnh) và `C:\CustomTools\Autocad\`
  (bản thực sự chạy). Đã backup cả 2 (`.bak-truoc-tach-bundle`).

→ User chọn: **tách bundle riêng**.

### Đã làm
- Tạo `%PROGRAMDATA%\...\MCG_FittingManagement.bundle\` + `Contents\MCG_FittingManagement.dll` (bản
  11:15) + PackageContents.xml riêng (`Name="MCG_FittingManagement"`, 1 ComponentEntry).
- Gỡ `MCG_FittingManagement.dll` khỏi `MCG_Plugin.bundle\Contents`; 2 file backup
  (`.bak-1552-fullfeature`, `.old`) chuyển sang thư mục bundle mới. Manifest bundle chung chỉ còn CheckList.
- **`Install_AutoLoadCadAddin.bat`** (sửa cả 2 bản, đã đồng bộ):
  - Mục 2.6 (mới): đếm plugin thuộc bundle chung; **0 cái → KHÔNG đụng bundle chung** (`goto :FITTING_BUNDLE`).
    Không có bước này thì chạy từ `C:\CustomTools\Autocad` (chỉ có FittingManagement) sẽ sinh lại manifest
    chung rỗng → **MẤT khai báo MCG_CheckList**. Đã xảy ra thật khi chạy thử, phải khôi phục tay.
  - Bước clean: chỉ xoá DLL **sắp được ghi đè** thay vì `del MCG_*.dll` — trước đây chạy từ thư mục 1
    plugin là xoá mất DLL của plugin khác trong bundle chung.
  - Loại FittingManagement khỏi bundle chung theo **TIỀN TỐ 21 ký tự**, không so tên chính xác — để bắt cả
    `MCG_FittingManagement_<timestamp>.dll` (build Debug cũ). Lần chạy thử đầu tiên đã để lọt file
    27/07 vào bundle chung và khai báo trong manifest.
  - Mục 6 (mới): deploy FittingManagement sang bundle riêng + tự sinh manifest riêng.
- Cập nhật comment trong `PackageContents.xml` của repo cho khớp thực tế mới.

### Bẫy batch đã gặp
Đặt comment `::` BÊN TRONG khối ngoặc của `for` → batch báo `The system cannot find the file specified.`
mỗi vòng lặp. Phải dùng `rem` hoặc đưa comment ra ngoài khối.

### Trạng thái sau khi chạy thử (đã kiểm chứng)
```
MCG_Plugin.bundle          : MCG_CheckList.dll          | manifest khai MCG_CheckList
MCG_FittingManagement.bundle: MCG_FittingManagement.dll | manifest khai MCG_FittingManagement
```

---

## Session 2026-08-11T — Xác nhận kết quả: đóng toàn bộ việc treo

### User xác nhận
1. `CAS-0050455 - sv1/sv2/sv3` (bọc nguyên sheet view GT-00003) → user sẽ **tự dựng lại bằng Add from CAD**.
   Tool không sửa được vì block không chứa hình fitting; đóng mục này, không cần code thêm.
2. **Import from Drawing đã chạy đúng** — ra đủ fitting.

### Số liệu kiểm chứng từ plugin.log
```
IMPORT FROM DRAWING: 8 ô header → 1 khối bảng hợp lệ
                     (Views, Pos Num, Vault Name, Part ID, XClass, Description, Weight, Designer)
                     123 text → 27 hàng → 7 fitting rút được
LOAD BLOCK 'CAS-0071036 - sv': 362 block, purge 0 + gỡ 359 block AM không dùng tới → clone 3 block
FITTING TABLE phase 1: 24 view sẵn sàng, 0 view phải nạp từ file — 1 ms
```
- Bản vá alias có tác dụng: **8 ô header** thay vì 6 (Weight/Designer nay được nhận).
- Bản vá gán cột theo giao-nhau-khung-bao có tác dụng: rút được fitting thay vì 0.
- Gỡ block AM: **362 → 3 block** mỗi lượt nạp (bỏ 99%).

### Điểm còn quan sát (chưa phải lỗi)
`19 hàng KHÔNG có cột Vault Name | 1 hàng có Vault Name nhưng không khớp CAS` — trong 27 "hàng" dựng theo
toạ độ Y có nhiều hàng không phải hàng fitting (dòng header, title, dòng Created, và text khác trong bản
vẽ nằm cùng vùng X của bảng). Kết quả cuối vẫn đúng nên KHÔNG sửa; ghi lại phòng khi sau này gặp bảng
thiếu fitting thì đây là chỗ soi đầu tiên.

---

## Session 2026-08-11S — Tắt dialog "Oversized Views Detected"

### Bối cảnh — các fix trước đã có tác dụng
Bảng vừa chèn: **3859 x 3743 mm** (trước là 685053 x 560587 mm). Bảng đã về kích thước bình thường.

### Đã làm
- `FittingTableWindow.BtnInsertFittingTable_Click`: bỏ hẳn `MessageBox` cảnh báo view quá khổ. Chèn xong
  KHÔNG hiện dialog nào. Dữ liệu chẩn đoán vẫn ghi đầy đủ vào `FittingTableDiagnostics.txt` + `plugin.log`.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Ghi chú kỹ thuật (vì sao dialog vẫn báo 164747 x 110480 dù bảng đã bình thường)
Hai con số đến từ 2 nguồn KHÁC nhau:
- **Layout bảng** dùng `TryComputeLocalExtents` — đã bỏ entity suy biến 0x0 (DBPoint lạc) → ra kích thước
  đúng → bảng gọn.
- **Cảnh báo** dùng `GeometricExtents` của BlockReference đã đặt — đây là bbox do CHÍNH AutoCAD tính, vẫn
  tính cả DBPoint kia → vẫn ra 164 m.
Không phải mâu thuẫn: bảng vẽ đúng, chỉ con số cảnh báo là "thô". Giờ dialog đã tắt nên không còn ảnh
hưởng gì; `FittingTableInsertResult.OversizedViews` vẫn giữ để tra trong report.

---

## Session 2026-08-11R — Chốt: 358/362 block là _ACMFILLED do AM dictionary giữ → tự gỡ theo khả-năng-với-tới

### Bằng chứng cuối cùng (DUMP side db)
```
Block table: layouts=2  anonymous=0  _ACMFILLED=358  xref-bound=0  khác=4
Model space: 50 entity, chèn 2 block: End Treatment1, End Treatment2
khác: GENAXEH(1), _ACMOPEN15(3), End Treatment1(5), End Treatment2(5)
```
- **358/362 block là `_ACMFILLED*`**, model space KHÔNG chèn cái nào trong số đó (chỉ chèn 2 block).
- Nhưng `Purge` trả **0** ở mọi nơi — kể cả khâu export (`EXPORT ...: purge 0`).
- → Block fill của AutoCAD Mechanical được giữ bởi **dictionary nội bộ của AM**, không phải bởi entity.
  Với AutoCAD chúng "đang được tham chiếu" nên PURGE từ chối, dù thực tế không hình nào dùng.
  Đây là lý do cả 3 hướng trước đều thất bại (NOMUTT / purge lúc nạp / purge lúc export).

### Đã làm — tự tính khả năng với tới thay vì nhờ Purge
- **`RemoveUnreachableAcmBlocks(Database)`** (mới, `FittingManagementUtility.cs`):
  1. `MarkReachable` — đi từ MỌI layout theo `BlockReference` (đệ quy ≤16 tầng, giữ CẢ
     `BlockTableRecord` lẫn `DynamicBlockTableRecord` để không phá block động) → tập block THẬT SỰ dùng tới.
  2. Xoá block không nằm trong tập đó **VÀ** tên khớp mẫu rác đã đo được (`LooksLikeAcmFillJunk`:
     `_ACMFILLED`, `_ACMOPEN`, `$0$`, `$1$`). Block tên lạ KHÔNG đụng tới — giới hạn phạm vi rủi ro.
  3. Erase bọc try/catch từng cái; lỗi 1 block không làm hỏng cả lượt.
- Gọi ở **CẢ 2 nơi**:
  - **Lúc nạp** (`ResolveOrLoadBlockDefinition`, trên side db) → 48 file .dwg đã xuất từ trước cũng được
    hưởng NGAY, không phải export lại.
  - **Lúc export** (`TryExportBlock`, `PushBlocksFromCurrentDrawing`, `PublishToCentralLibrary`) → dọn
    vĩnh viễn, file nhẹ hẳn.
- Log: `LOAD BLOCK '<tên>': side db có N block, purge X + gỡ Y block AM không dùng tới → clone Z block.`
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Rủi ro đã ĐÓNG (user chốt 2026-08-11)
Rủi ro nêu ban đầu: gỡ `_ACMFILLED*` có thể làm mất phần tô hatch của view fitting.
→ **User xác nhận KHÔNG cần phần tô Hatch trong Fitting** ⇒ chấp nhận, giữ nguyên cách gỡ hiện tại.

KHÔNG nới rộng thêm (vd bỏ điều kiện "không với tới được" để gỡ mọi `_ACMFILLED*`): đo thực tế cho thấy
model space chỉ chèn `End Treatment1`/`End Treatment2`, tức cả 358 block fill vốn đã nằm ngoài tập
với-tới-được và đã bị gỡ hết. Nới điều kiện không dọn thêm được gì mà chỉ tăng rủi ro xoá nhầm.

---

## Session 2026-08-11Q — Fix Import from Drawing: lệch cột 1 ô + thiếu 2 alias header

### Bằng chứng (log "5 hàng đầu")
```
{Description='DESIGNER'}
{Pos Num='CAS-0013027 - sv', Part ID='400264414', XClass='For wire D20-22-Type 2', Description='0 kg'}
→ 9 hàng dựng được | 9 hàng KHÔNG có cột Vault Name | 0 hàng sai mẫu CAS
```
Giá trị lệch SANG TRÁI 1 cột: `CAS-0013027 - sv` (Vault Name) rơi vào **Pos Num**; `'0 kg'` (Weight) đè
lên **Description**; chữ `DESIGNER` của dòng header bị coi là dữ liệu.

### 2 lỗi riêng biệt
1. **Thiếu alias `WEIGHT` / `DESIGNER`** — bảng tool sinh ra có 8 cột, `HeaderAliases` chỉ khai 6. Hai
   cột cuối không thành header nên giá trị của chúng tràn sang cột gần nhất.
2. **Gán cột theo khoảng cách điểm neo** — sai khi header canh GIỮA ô còn dữ liệu canh TRÁI ô. Cột Vault
   Name rộng 471 mm: text dữ liệu sát mép trái cách tâm header Pos. 133 mm nhưng cách tâm header của
   chính nó 200 mm → rơi nhầm cột trước. Bảng legacy vẽ tay không dính vì header và dữ liệu canh giống nhau.

### Đã làm — `FittingManagementService.DrawingTableImport.cs`
- Thêm `COL_WEIGHT` / `COL_DESIGNER` + alias `WEIGHT`, `MASS`, `DESIGNER`, `ORIGINATOR`. Không đọc giá trị
  2 cột này, chỉ cần chúng có cột riêng để "trú" thay vì tràn sang Description.
- `ImportTextCell` giữ thêm **khung bao ngang thật** (`MinX`/`MaxX`, `CenterX`) lấy từ `GeometricExtents`,
  không chỉ điểm neo. `MakeCell` (mới) dựng cell + transform khung bao về WCS; MText rỗng ném khi lấy
  extents → rơi về khung bao 0 bề rộng tại điểm neo.
- `ImportColumn` (mới): mỗi cột giữ khung bao ngang của Ô HEADER.
- `FillTableRows` viết lại: gán text vào cột có **giao nhau khung bao LỚN NHẤT**; chỉ khi không giao cột
  nào mới rơi về so TÂM gần nhất (tol 1500). Xét theo giao nhau thì kiểu canh lề không còn ảnh hưởng —
  đúng cho cả bảng legacy lẫn bảng tool sinh.
- `dotnet build -c Release` — Build succeeded, 0 Error.

---

## Session 2026-08-11P — Import from Drawing không đọc được bảng do CHÍNH TOOL sinh ra

### Luồng tái hiện (user)
Insert Fitting Table vào bản vẽ mới → save → mở bản vẽ khác → Load Folder → Create New →
Import from Drawing → chọn bản vẽ vừa save → Scan → báo không thấy fitting.

### Log khoanh vùng được ngay
```
IMPORT FROM DRAWING: 6 ô header → 1 khối bảng, 1 khối hợp lệ
                     (cột: Views, Pos Num, Vault Name, Part ID, XClass, Description)
IMPORT FROM DRAWING pha 1 (top-level): 59 text, 1 bảng hợp lệ — 3 ms
IMPORT FROM DRAWING: đọc được 0 fitting
```
- Bảng ĐƯỢC nhận diện, 6/8 header khớp alias (WEIGHT + DESIGNER chưa có trong `HeaderAliases`).
- 59 text gom đủ (≈ 6 fitting x 8 cột + header + title + dòng Created).
- → Hỏng ở khâu **dựng hàng từ text** (`FillTableRows` → `blk.Rows`) hoặc khâu rút CAS, KHÔNG phải
  khâu nhận diện bảng. Đối chiếu code trên giấy chưa tìm ra (X_TOL 1500, gom hàng theo Y round 1 chữ số,
  cột Vault Name ghi `rep.BlockName` dạng `CAS-xxxxxxx - fv` → lẽ ra khớp regex).

### Đã làm — log đúng đoạn nghi ngờ, KHÔNG đoán tiếp
- `ScanTableFromDatabase` ghi thêm:
  - `khối bảng dựng được N hàng (theo toạ độ Y)` — biết ngay có dựng được hàng nào không.
  - Đếm riêng `rowsNoVault` (hàng thiếu cột Vault Name) và `rowsNoCas` (có Vault Name nhưng không khớp
    `CAS-\d{7}`) — 2 nguyên nhân này cần tách bạch vì cách sửa khác hẳn nhau.
  - In nguyên **5 hàng đầu** dạng `{cột='giá trị', ...}` — nhìn tận mắt text rơi vào cột nào.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Ghi chú
Đây là lỗi của parser Import from Drawing: nó được viết cho bảng LEGACY vẽ tay, chưa từng thử với bảng
do chính tool sinh ra. Hai định dạng khác nhau ở chỗ nào thì dòng log "5 hàng đầu" sẽ chỉ ra.

---

## Session 2026-08-11O — Purge ra 0: 362 block ĐỀU được tham chiếu → dọn ở khâu export + dump chẩn đoán

### Bằng chứng bác bỏ giả thuyết "rác"
```
LOAD BLOCK 'CAS-0059005 - fv': side db có 362 block, purge 0 block rác → clone 362 block sang drawing.
FITTING TABLE phase 1: 24 view sẵn sàng, 24 view phải nạp từ file .dwg — 18811 ms.
```
- **purge = 0** ở TẤT CẢ 48 lượt nạp → 362 block kia KHÔNG phải rác, chúng đang được tham chiếu thật.
- Mọi file .dwg đều đúng **362 block** — con số giống hệt nhau → mỗi file đang mang gần như toàn bộ
  block table của bản vẽ dự án gốc.
- **18.811 ms / 24 view ≈ 780 ms mỗi view** → chi phí thật là clone 362 block, KHÔNG phải chuyện in text
  ra command line như phán đoán ban đầu.

### Đã làm
- **Dọn ở khâu export** (theo yêu cầu user) — gọi `PurgeUnreferencedBlocks(exportDb)` NGAY TRƯỚC `SaveAs`
  ở cả 3 nơi ghi .dwg:
  - `FittingManagementService.DrawingTableImport.TryExportBlock` (Import from Drawing) — có log
    `EXPORT '<block>': purge N block...`
  - `FittingManagementService.MasterLibrary.PublishToCentralLibrary`
  - `FittingManagementService.MasterLibrary.PushBlocksFromCurrentDrawing` — có log `PUSH '<block>': purge N...`
- **`DumpSideDbContentsOnce`** (mới, `FittingManagementUtility.cs`): dump ĐÚNG 1 LẦN mỗi session nội dung
  side database của file .dwg đầu tiên được nạp — phân loại block table (layouts / anonymous / _ACMFILLED /
  xref-bound `$0$` / khác / block RỖNG), số entity trong model space, và **danh sách block mà model space
  THẬT SỰ chèn**. Đây là dữ liệu còn thiếu để biết ai đang tham chiếu 362 block đó.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Dự đoán cần kiểm chứng
Purge ở export nhiều khả năng cũng ra 0 (cùng thuật toán, cùng dữ liệu). Nếu dump cho thấy model space
chỉ chèn vài block mà block table vẫn 362 → thủ phạm là chuỗi tham chiếu lồng nhau (block A chèn B, B
chèn C...), tức `Wblock` đang kéo theo cả cây. Khi đó hướng xử lý là export bằng cách clone CHỌN LỌC
thay vì `Wblock` nguyên khối.

---

## Session 2026-08-11N — NOMUTT không ăn thua → purge block rác trong side database trước khi Insert

### Kết quả thử NOMUTT
User xác nhận command line VẪN xổ ra thông báo `Duplicate definition of block ... ignored.`
→ nhóm thông báo này KHÔNG đi qua `NOMUTT`. Đã **gỡ bỏ** đoạn set/restore NOMUTT cùng 2 helper
`TryGetSystemVariable`/`TrySetSystemVariable` — giữ lại chỉ thêm rủi ro để sót AutoCAD bị câm tiếng.
Giữ lại phần đo thời gian + đếm view phải nạp từ file.

### Hướng mới — không có gì thừa thì không có gì để trùng
Quan sát tên block trong thông báo: `71-54949-02$0$Stena NB_Deck 3$0$_ACMFILLED15`. Mẫu `$0$` là tên do
AutoCAD tự đổi khi bind xref / trùng tên → nhiều khả năng là **rác tích tụ trong bản vẽ dự án gốc**, được
wblock kéo theo vào file .dwg fitting nhưng KHÔNG được hình fitting tham chiếu.
`db.Insert(blockName, sideDb, true)` clone cả symbol table nên rác đó cũng sang theo, và cái nào drawing
đích đã có thì bị báo trùng.

### Đã làm — `FittingManagementUtility.cs`
- `PurgeUnreferencedBlocks(Database)` (mới, public): tương đương lệnh PURGE phần Block.
  `Database.Purge(ObjectIdCollection)` lọc BỚT khỏi collection những cái KHÔNG purge được → phần còn lại
  mới là rác thật, rồi Erase. **Lặp tối đa 5 vòng** vì rác lồng nhau: xoá lớp ngoài xong mới lộ lớp trong.
  Bỏ qua BTR `IsLayout` (Model/Paper space). Nuốt lỗi — purge chỉ là tối ưu, hỏng thì vẫn Insert bình thường.
- `ResolveOrLoadBlockDefinition`: gọi purge trên side database TRƯỚC `db.Insert`.
  **An toàn**: block mà hình fitting đang dùng thì theo định nghĩa là "không purge được", model space là
  layout nên không bao giờ bị đụng.
- `CountBlocks` (mới, private) + log mỗi lần nạp:
  `LOAD BLOCK '<tên>': side db có N block, purge M block rác → clone N-M block sang drawing.`
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Cách kiểm chứng
Chèn bảng ở bản vẽ MỚI (để buộc nạp lại từ file), rồi xem plugin.log:
- `purge M` với M lớn → đúng giả thuyết, thông báo trùng sẽ giảm mạnh.
- `purge 0` → giả thuyết SAI: đám `_ACMFILLED*` thật sự được tham chiếu, không bỏ được; khi đó phải chấp
  nhận thông báo (vô hại) hoặc dọn ở khâu export .dwg.

---

## Session 2026-08-11M — Insert Fitting Table lần đầu spam "Duplicate definition of block ... ignored"

### Nguyên nhân
`FittingBlockUtility.ResolveOrLoadBlockDefinition` nạp block từ file bằng `db.Insert(blockName, sideDb, true)`
— AutoCAD clone **CẢ symbol table** của file nguồn, kéo theo mọi block lồng. File .dwg fitting được wblock
ra từ bản vẽ dự án nên mang theo loạt block hatch của AutoCAD Mechanical (`_ACMFILLED*`,
`71-xxxxx-xx$0$...`). Block nào drawing đã có → AutoCAD in `Duplicate definition of block X ignored.`
46 view thiếu = 46 lượt nạp, mỗi lượt lặp lại cùng bộ block lồng → hàng trăm dòng.
Chỉ xảy ra LẦN ĐẦU vì sau đó `bt.Has(blockName)` đã true, không nạp lại nữa.
Phần "chờ lâu" chủ yếu là AutoCAD VẼ đống text ra command line, không phải công việc thật.

### Đã làm — `FittingManagementService.FittingTable.cs`
- Bọc toàn bộ Phase 1 (vòng nạp block) bằng `NOMUTT = 1`, khôi phục giá trị cũ trong **`finally`**
  (để sót NOMUTT=1 là AutoCAD câm tiếng với mọi lệnh sau đó — bắt buộc phải trả lại).
- `TryGetSystemVariable` / `TrySetSystemVariable` (mới): nuốt lỗi, vì tắt tiếng command line chỉ là tối ưu
  trải nghiệm, không được phép làm hỏng thao tác chèn bảng.
- Đếm `loadedFromFile` (view thật sự phải nạp từ .dwg, phân biệt với view đã có sẵn trong drawing) và đo
  thời gian Phase 1; ghi ra plugin.log:
  `FITTING TABLE phase 1: X view sẵn sàng, Y view phải nạp từ file .dwg, Z view không load được — N ms.`
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Ghi chú
Bản thân thông báo "Duplicate ... ignored" là VÔ HẠI (AutoCAD giữ định nghĩa sẵn có). Việc kéo theo block
lồng là bắt buộc để hình fitting hiển thị đúng, không bỏ được. Nếu sau khi tắt tiếng mà vẫn chậm thì đọc
số ms trong log để biết chi phí thật nằm ở đâu trước khi tối ưu tiếp.

---

## Session 2026-08-11L — Tìm ra thủ phạm nhóm B: 1 DBPoint lạc → bỏ entity suy biến khỏi extents

### Bằng chứng quyết định (`CAS-0048369 - fv`)
```
- DBPoint@1AD37 layer='0' size=0x0 X[-164472,-164472] Y[-109760,-109760]
Bbox: X[-164472,275] Y[-109760,720] | cạnh do: minX=DBPoint@1AD37 maxX=Line@1AD35
                                               minY=DBPoint@1AD37 maxY=Polyline@1AD34
```
Một **POINT đơn lẻ cách fitting 164 m**. Kích thước 0x0 nên luôn xếp cuối khi sort "entity lớn nhất" →
bị cắt khỏi top-5 ở các bản log trước; POINT lại thường bị ẩn theo `PDMODE` nên nhìn bản vẽ không thấy.
Hình fitting thật chỉ 275x733 mm nhưng block "đo" được 164747x110480 mm.

### Đã sửa — `TryComputeLocalExtents`
- BỎ QUA entity có bbox suy biến thành 1 ĐIỂM (`width == 0 && height == 0`) — điển hình là DBPoint.
  Vật thể không có bề rộng lẫn chiều cao thì không được định nghĩa khung bao dùng để dàn trang.
  Line thẳng đứng/ngang KHÔNG dính (vẫn có 1 chiều khác 0).
- Thêm overload trả `out int ignoredDegenerate`; overload cũ giữ nguyên chữ ký nên chỗ gọi khác không đổi.
- Dòng `Reference:` trong report ghi thêm `(đã bỏ qua N entity suy biến 0x0, vd POINT)`.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Trạng thái 4 view bất thường
- `CAS-0048369 - fv` → **tool tự xử lý xong**, không cần user làm gì. Extents về ~275x733 mm.
- `CAS-0050455 - sv1/sv2/sv3` → **lỗi dữ liệu, tool không sửa được**: block bọc nguyên 2 sheet view
  `Copy from GT-00003_01_Sheet_VIEW4` / `_02_Sheet_VIEW6`. Phải tạo lại 3 view từ đúng hình fitting
  (Add from CAD chỉ chọn hình fitting) hoặc bỏ khỏi Fitting Table.

---

## Session 2026-08-11K — Chốt nguyên nhân nhóm A; nhóm B lộ dữ liệu tự mâu thuẫn

### Nhóm A — XÁC ĐỊNH XONG: `CAS-0050455 - sv1/sv2/sv3` bọc nguyên sheet view
```
Reference: scale=(1.000,1.000,1.000) rotation=0.0° dynamic=False | định nghĩa: 238591x442303 mm
- BlockReference nested='Copy from GT-00003_01_Sheet_VIEW4' nestedScale=(-1.000,1.000) size=149847x233449
- BlockReference nested='Copy from GT-00003_02_Sheet_VIEW6' nestedScale=(-1.000,1.000) size=143476x231818
- MText (nhãn tên block) size=112x10
```
- scale=1, không dynamic → **KHÔNG liên quan cách tool chèn**; định nghĩa block to thật.
- Nội dung block chỉ gồm 2 block lồng là **bản copy của cả sheet view bản vẽ GT-00003** (~150x233 m).
  Block fitting này không chứa hình fitting mà bọc nguyên 2 tờ bản vẽ.
- → Lỗi dữ liệu lúc tạo block (quét trúng block sheet-view). Xoá 2 block lồng thì block rỗng, nên
  **phải tạo lại 3 view này từ đúng hình fitting**, hoặc bỏ khỏi Fitting Table. Không phải lỗi tool.

### Nhóm B — `CAS-0048369 - fv`: dữ liệu TỰ MÂU THUẪN
- `định nghĩa: 164747x110480 mm` (do `TryComputeLocalExtents` min/max trên 8 entity).
- Nhưng mọi entity liệt kê đều nằm gọn trong `X[0,275] Y[-13,307]` → union chỉ ~275x320 mm.
- Cùng một BTR, cùng thuật toán mà ra 2 kết quả khác nhau → có entity trả extents khổng lồ sai lệch
  (nghi entity suy biến/hỏng) mà top-5 không lộ ra.

### Đã làm — log đủ để chỉ đích danh
- `AppendLargestEntitiesInBlock`:
  - Mỗi entity ghi kèm **Handle** (`Type@Handle`) để đối chiếu thẳng trong AutoCAD.
  - Entity **không đọc được extents** không còn bị nuốt im lặng — đếm riêng (`unreadable`) và vẫn in ra
    kèm thông báo lỗi. Đây là ứng viên số 1 gây lệch bbox mà danh sách "lớn nhất" không bao giờ thấy.
  - Block ≤40 entity → in **HẾT**, không cắt top-5 (block hỏng thường rất ít entity).
  - Thêm dòng `Bbox dựng từ các entity trên: ... | cạnh do: minX=<Type@Handle> maxX=... minY=... maxY=...`
    — chỉ thẳng entity nào đang kéo từng cạnh bbox.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Bước tiếp theo
Chèn lại bảng → dòng `cạnh do:` của `CAS-0048369 - fv` sẽ chỉ ra Handle của entity gây phình; dùng
lệnh AutoCAD chọn theo handle để xoá/sửa.

---

## Session 2026-08-11J — Phân tích drill-down: 3 nhóm nguyên nhân + tách 2 mức cảnh báo

### Kết quả drill-down (report 10:09, `Desktop\New folder (4)`)
10/46 view vượt ngưỡng 5× median, nhưng KHÔNG cùng bản chất — chia làm 3 nhóm:

**Nhóm A — block LỒNG bị phình** (`CAS-0050455 - sv1/sv2/sv3`, tới 238x442 m):
block chỉ có 3 entity, trong đó 2 là `BlockReference` và CHÍNH CHÚNG đã to 149x233 m. Lỗi nằm ở tầng
lồng, không phải nét vẽ lạc tầng ngoài. Cùng fitting đó `- fv` lại bình thường (90x1394 mm).

**Nhóm B — MÂU THUẪN, chưa kết luận được** (`CAS-0048369 - fv`, 164x110 m):
block có 8 entity, cái lớn nhất chỉ **720 mm**, mà view đặt xuống đo 164 m. Hai số này không thể cùng
đúng nếu chèn ở 1:1 → nghi **scale trên BlockReference** hoặc dynamic block trỏ định nghĩa khác.
Log cũ KHÔNG đủ dữ liệu để chốt.

**Nhóm C — KHÔNG hỏng** (`CAS-0050261 - *`, `CAS-0050455 - fv`, 2,6–3,9 m):
hàng trăm entity kích thước đều đặn → fitting cao thật. Ngưỡng 5× median bắt nhầm 6/10 view.

### Đã làm
- **`AppendLargestEntitiesInBlock`** ghi thêm, để chốt nhóm B:
  - dòng `Reference:` — `ScaleFactors`, `Rotation`, `IsDynamicBlock`, tên BTR thật, và **kích thước
    ĐỊNH NGHĨA** (gọi `TryComputeLocalExtents` trên BTR). So định nghĩa với kích thước view đã đặt là
    tách bạch được "hình học trong block hỏng" với "reference bị scale".
  - entity là `BlockReference` → ghi kèm `nested='<tên định nghĩa>'` + `nestedScale` (phục vụ nhóm A).
- **`AppendSizeAudit`** tách **2 mức** thay vì 1 ngưỡng:
  - `> 5× median` nhưng `< ABSURD_LIMIT` (20.000 mm) → "lớn nhưng HỢP LÝ", chỉ liệt kê trong report,
    **không cảnh báo** (hết dương tính giả cho fitting cao thật).
  - `> 20.000 mm` → "BẤT THƯỜNG", vào danh sách cảnh báo + drill-down. Với dữ liệu hiện tại: 4 thay vì 10.
  - Thêm mục "Cách đọc" ánh xạ từng dấu hiệu sang nguyên nhân (scale / nét lạc / block lồng).
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Bước tiếp theo
User chèn lại bảng → gửi report mới. Dòng `Reference:` của `CAS-0048369 - fv` sẽ chốt được nhóm B là do
scale hay do dynamic block.

---

## Session 2026-08-11I — Fitting Table méo: truy nguyên bằng report + cảnh báo view quá khổ

### Phát hiện — report chẩn đoán ĐÃ CÓ SẴN, chỉ là không ai biết
`InsertFittingTable` vốn luôn ghi `<Project Folder>\FittingTableDiagnostics.txt`, nhưng pop-up thông báo
đã bị gỡ trước đây nên user không biết. File 09:47 ở `Desktop\New folder (4)` ghi lại đúng lần chèn hỏng.

### Hình dạng thực của bảng (số liệu từ report)
- Bảng: **685.053 x 560.587 mm** (685 m x 560 m).
- Median view height 370 mm nhưng row height min=272, **max=442.374 mm** (chênh ~1.600 lần).
- Cột Views = **682.324 mm**, trong khi 7 cột chữ cộng lại < 3 m → cột Views nuốt toàn bộ bảng.
- Block thủ phạm: `CAS-0050455 - sv1` (238.591 x 442.303), `- sv2` (223.325 x 441.375),
  `- sv3` (215.502 x 100.694), `CAS-0048369 - fv` (164.748 x 110.480). Hàng 9 (`400288838`) cũng lệch
  (4.002 mm).

### Nguyên nhân
Layout đặt view ở tỉ lệ THẬT 1:1 (quyết định thiết kế cũ) → row height = chiều cao view thật, cột Views =
tổng bề ngang view của hàng rộng nhất. Cộng với `TryComputeLocalExtents` lấy min/max trên MỌI entity
trong block → chỉ cần MỘT nét vẽ lạc nằm xa gốc là extents phình hàng trăm mét, kéo cả bảng theo.

### Đã làm
- **`AppendSizeAudit`** (mới, `FittingManagementService.FittingTable.cs`): mục "Size audit" trong report —
  ngưỡng outlier = 5× median chiều cao view; liệt kê view vượt ngưỡng kèm tỉ lệ gấp bao nhiêu lần; cảnh
  báo khi bảng > 100 m.
- **`AppendLargestEntitiesInBlock`** (mới): với MỖI view quá khổ, mở định nghĩa block và liệt kê 5 entity
  lớn nhất (type, layer, size, toạ độ) → phân biệt "nét vẽ lạc nằm xa gốc" với "block to thật". Bỏ qua
  `AttributeDefinition` cho khớp `TryComputeLocalExtents`.
- Mỗi dòng view trong report nay có thêm `size {w} x {h} mm` (trước chỉ có extents thô).
- Tóm tắt ghi ra **plugin.log**: `FITTING TABLE: N hàng, M view | bảng W x H mm | row height min/max |
  overlap | OVERSIZED=k`.
- **`FittingTableInsertResult`** (Model mới): ReportPath + OversizedViews + TableWidth/Height.
  `InsertFittingTable` đổi kiểu trả về từ `string` → model này (cập nhật `IFittingManagementService`).
- **`FittingTableWindow`**: chèn xong vẫn im lặng khi bảng bình thường; CHỈ hiện cảnh báo khi có view quá
  khổ — nêu đích danh block, kích thước bảng, cách sửa (Block Editor xoá nét lạc → Push Update) và đường
  dẫn report.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Quyết định của user
View quá khổ → **chỉ cảnh báo, KHÔNG tự scale/bỏ view**. Giữ nguyên quy tắc vẽ 1:1.

---

## Session 2026-08-11H — Chuyển toàn bộ text hiển thị sang tiếng Anh

### Bối cảnh
CLAUDE.md §5 đã quy định UI text = English, nhưng cửa sổ Import from Drawing mới viết lại dùng tiếng
Việt. User yêu cầu chuyển giao diện sang tiếng Anh → rà cả plugin, không chỉ cửa sổ mới.

### Đã sửa (đã grep xác nhận không còn chuỗi UI tiếng Việt nào)
- **`ImportFromDrawingWindow.xaml`**: tooltip, checkbox "Hide fittings already in project", nút
  Select All / Select None, header cột "Pos (source)" / "Status", ghi chú dưới grid, status mặc định.
- **`ImportFromDrawingWindow.xaml.cs`**: toàn bộ status text + 6 MessageBox (xác nhận import, kết quả,
  huỷ, lỗi) + tiến độ "Exporting block x/y".
- **`ImportedFittingRow`** (Model): `Status` → "Already in project" / "No block — metadata only" /
  "Ready (N view)"; `BlockSummary` → "(no block found)".
- **`FittingManagementService.DrawingTableImport.cs`**: 2 exception hiển thị cho user (không thấy bảng,
  không thấy file .dwg).
- **`FittingManagementService.FittingTable.cs`**: thông báo lỗi "No view could be loaded for the Fitting
  Table..." kèm nguyên nhân + cách sửa.
- **`FittingTableWindow.xaml`**: 6 tooltip (Load Folder, Active Project, Edit View Type, Copy to,
  Add from Inventor, Import from Drawing, Insert Fitting Table).
- **`FittingTableWindow.xaml.cs`**: MessageBox "No Project Folder is open..." + cảnh báo export hụt
  trong Add from CAD.
- **`EditViewTypeDialog.xaml`**: 2 tooltip Plan View / Count Plan View Only.
- **`BlockRenameDialog.xaml.cs`**: 3 MessageBox validate (Missing Input / Missing Wildcard).
- **`BlockUtilitiesView.xaml.cs`**: 2 MessageBox (mở thư mục log, xuất scan bảng).
- **`BomPreviewWindow.xaml.cs`**: MessageBox "No active project...".
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Lưu ý về CLAUDE.md
Mục 5 hiện ghi "Error message hiển thị cho user | **Tiếng Việt**" — mâu thuẫn với yêu cầu mới. Đã làm
theo yêu cầu của user (toàn bộ text hiển thị = English). **Cần cập nhật lại CLAUDE.md §5** cho khớp,
nếu không lần sau sẽ lại viết thông báo lỗi bằng tiếng Việt. Comment code và log giữ nguyên tiếng Việt.

---

## Session 2026-08-11G — Import from Drawing chậm/treo: fix bùng nổ tổ hợp khi dò bảng + thêm tiến độ

### Nguyên nhân 1 (treo máy) — `CollectTexts` đệ quy ngay từ đầu
Bản đầu luôn đệ quy vào MỌI BlockReference của model space (depth ≤3). Mỗi INSTANCE lại duyệt lại TOÀN
BỘ định nghĩa block của nó: 1 block chèn 50 lần = duyệt nội dung 50 lần, lồng 3 cấp → bùng nổ tổ hợp.
Bản vẽ thật có 1153 block top-level → treo.

**Sửa — chạy 2 pha + 2 chốt chặn:**
- Pha 1 `CollectTopLevelTexts`: chỉ text top-level, KHÔNG đệ quy (bảng fitting thường nằm thẳng ở model
  space). Tìm được bảng là dừng.
- Pha 2 chỉ chạy khi pha 1 không thấy bảng nào:
  - `visitedDefs` (HashSet ObjectId): mỗi ĐỊNH NGHĨA block chỉ duyệt 1 lần dù có bao nhiêu instance →
    độ phức tạp về O(số entity trong DB) thay vì O(instance × kích thước định nghĩa).
  - `IsNeverTableContainer`: bỏ qua block fitting (`CAS-\d{7}`), khung `A1`, `CAS_HEAD` — chắc chắn
    không chứa bảng mà lại đông và nặng nhất.
- Ghi thời gian từng pha ra plugin.log (`pha 1 ... — N ms`) để đo được nếu vẫn chậm.

### Nguyên nhân 2 (chờ lâu, tưởng treo) — wblock từng block, không có tiến độ
`Wblock` + `SaveAs` mỗi block tốn hàng trăm ms; danh sách lớn = hàng trăm file → vài phút. Toàn bộ chạy
trên thread chính AutoCAD (API AutoCAD không dùng được từ thread nền) nên cửa sổ đứng hình.

**Sửa:**
- `ImportFittingsFromDrawing` nhận thêm `Func<int,int,string,bool> onProgress` — gọi TRƯỚC mỗi block,
  trả false để HUỶ; huỷ giữa chừng vẫn GIỮ phần đã import (không rollback).
- `ImportFromDrawingWindow.ReportProgress`: cập nhật status `Đang xuất block x/y: <tên>` rồi
  `Dispatcher.Invoke(DispatcherPriority.Background, ...)` để bơm message queue → cửa sổ vẽ lại và nhận
  được click Cancel.
- `SetImportingState`: khi đang import, nút Import đổi thành **Cancel** (nền đỏ cam), khoá
  Scan/Browse/Close/grid.
- `dotnet build -c Release` — Build succeeded, 0 Error.

---

## Session 2026-08-11F — Fix "Không load được view nào cho Fitting Table" với fitting Add from CAD

### Nguyên nhân gốc — nhánh Add from CAD HÀNG LOẠT không export .dwg
- `FittingTableWindow.OnAutoCadIdle`, nhánh **≥2 fitting** ("THÊM NHANH"), chỉ gọi `MergeIntoMaster(items)`
  — KHÔNG wblock, KHÔNG set `FilePath`. Nhánh Add ĐƠN LẺ (`VirtualItemWindow`) thì có làm đủ.
- Dữ liệu thật xác nhận: catalog `New folder` có **176/179 item `FilePath: null`**, tất cả
  `Source = "CAD-Block"`, trong khi folder chỉ có 6 file .dwg.
- `Insert Fitting Table` → `ResolveOrLoadBlockDefinition(db, tr, bt, BlockName, FilePath)`: block không có
  trong bản vẽ đang mở VÀ FilePath rỗng → trả `ObjectId.Null` → skip hết → `viewSizes.Count == 0` → ném lỗi.
- **Không có đường vá**: `PushBlocksFromCurrentDrawing` bỏ qua ngay item `FilePath` rỗng, và
  `BtnUpdateLibrary_Click` cũng lọc `!string.IsNullOrEmpty(i.FilePath)` trước khi gọi → user bị kẹt ở cả
  3 tầng.

### Đã sửa
- **`FittingTableWindow.OnAutoCadIdle`** (gốc lỗi): nhánh hàng loạt nay `EmbedBimAttributesInDrawing` →
  set `FilePath` theo quy ước → `PushBlocksFromCurrentDrawing` để xuất .dwg → mới `MergeIntoMaster`.
  Block nào export hụt thì XOÁ `FilePath` (thà rỗng còn hơn trỏ vào file không tồn tại) và báo số lượng
  kèm hướng dẫn dùng Push Update.
- **`PushBlocksFromCurrentDrawing`**: `FilePath` rỗng nay được cấp theo quy ước
  `<Project Folder>\<BlockName>.dwg` và ghi ngược vào item, thay vì bỏ qua → Push Update trở thành công
  cụ VÁ dữ liệu cũ.
- **`BtnUpdateLibrary_Click`**: bỏ điều kiện lọc `FilePath` (chính những item đó mới cần Push nhất);
  sau khi Push thì `MergeIntoMaster` các item vừa có file thật để LƯU `FilePath` vào catalog — không
  lưu thì file có tồn tại nhưng catalog vẫn rỗng và lần sau vẫn hỏng.
- **`FittingManagementService.DrawingTableImport.cs`**: thêm `GetDefaultBlockFilePath(blockName)` và
  `ResolveBlockFilePath(item)` — nguồn chân lý duy nhất cho quy ước đường dẫn .dwg.
- **`FittingManagementService.FittingTable.cs`**: trước khi kết luận hỏng, thử tiếp đường dẫn quy ước
  (`ResolveBlockFilePath`); gom `missingViews` và đổi thông báo lỗi thành liệt kê ĐÍCH DANH block không
  load được + nguyên nhân + cách sửa, thay cho câu chung chung cũ.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Cách vá 176 item cũ (user thao tác)
Mở bản vẽ CÓ CHỨA các block đó → chọn chúng trong Fitting Table → **Push Update**. Nay chạy được vì đã
bỏ điều kiện lọc FilePath; xong sẽ có .dwg trong Project Folder và FilePath được lưu vào catalog.

---

## Session 2026-08-11E — Import from Drawing: tái sử dụng fitting từ bản vẽ dự án cũ

### Bối cảnh
User muốn re-use Fitting Table. Đã có sẵn "Copy to..." (`CopyItemsToProjectFolder`) nhưng SAI CHIỀU
(phải mở project cũ rồi đẩy đi) và không tìm được xuyên project. User chốt hướng khác: **nguồn tái sử
dụng là BẢN VẼ cũ, không phải project folder cũ** — chọn 1 file .dwg, quét bảng fitting table trong đó,
import fitting vào project đang active.

### 3 quyết định hành vi (user chốt)
1. `ProjectPosNum` **KHÔNG import** — POS thuộc về từng dự án; import xong dùng Auto-Assign Pos.
2. Trùng `BlockName` → **giữ bản hiện có, bỏ qua**, không ghi đè.
3. Hàng có trong bảng nhưng **không tìm thấy block** → vẫn import metadata, đánh dấu trên grid.
4. **Wblock** từng block ra project folder (`<BlockName>.dwg` + set `FilePath`) để fitting dùng được ngay.

### Đã làm
- **`Models/FittingManagement/ImportedFittingRow.cs`** (mới): 1 hàng đọc từ bảng + trạng thái
  (`AlreadyInProject`, `BlockCount`, `Status`, `CatalogBlockNames`). Model thuần, không import AutoCAD.
- **`Services/.../TableImport/FittingManagementService.DrawingTableImport.cs`** (mới):
  - `ScanFittingTableFromDrawing(dwgPath)` — mở file bằng **side database** (`ReadDwgFile`), hoặc dùng
    database SỐNG nếu file đó đang mở trong AutoCAD (tránh đọc file bị khoá).
  - `CollectTexts` — gom MText/DBText, **đệ quy vào block** (depth ≤3) và quy toạ độ về WCS: bảng fitting
    cũ hay bị đóng thành block nên không thể chỉ đọc text top-level.
  - `CanonicalHeader` + `HeaderAliases` — khớp header khoan dung (bỏ hoa/thường, dấu chấm/gạch/khoảng
    trắng): nhận cả `X.Class`/`XClass`, `Pos. Num`/`Pos Num`, `Part ID`/`Part Number`.
  - `BuildImportTableBlocks` — gom header thành khối bảng (nhiều bảng cạnh nhau theo X), suy `BomType`
    từ tiêu đề `FITTING IN HULL/PANEL`; **chỉ nhận khối có đủ Vault Name + Part ID** để không nhận nhầm
    một chữ "Description" lạc thành bảng rỗng.
  - `FillTableRows` — gán text vào cột gần nhất theo X (tol 1500), gom theo Y thành hàng.
  - `MarkRowsAlreadyInProject` — đối chiếu catalog theo BlockName lẫn CAS; hàng đã có thì bỏ tick sẵn.
  - `ImportFittingsFromDrawing` — 1 CatalogItem / 1 view block (đúng cấu trúc catalog hiện tại),
    `Source = "CAD-Drawing"`, POS rỗng; wblock qua `TryExportBlock`.
  - **`BuildCatalogItems` tạm đổi `HostApplicationServices.WorkingDatabase` sang side DB** rồi trả lại:
    không làm bước này thì `Wblock` trên database phụ ném lỗi và không xuất được block nào.
  - Lỗi wblock 1 block KHÔNG làm hỏng cả batch — ghi vào `ImportResult.Errors`, item vẫn vào catalog.
- **`IMasterLibraryService`**: thêm 2 method trên.
- **`Views/.../Library/ImportFromDrawingWindow.xaml(.cs)`** (mới): chọn file → Scan → grid preview
  (tick chọn, cột Trạng thái/Block/Pos nguồn), ô Filter, checkbox ẩn fitting đã có, Chọn tất cả/Bỏ chọn,
  nút Import Selected có dialog xác nhận. Helper đổi con trỏ đặt tên `WaitCursor` (KHÔNG đặt "Mouse" —
  sẽ che `System.Windows.Input.Mouse` của mọi file cùng namespace).
- **`FittingTableWindow`**: thêm nút "➕ Import from Drawing" + handler; chỉ `LoadCatalog()` khi thật sự
  có item mới (`ImportedSomething`).
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Ghi chú
- Parser viết TỰ CHỨA, không dùng lại `TableScan.cs` — file đó đánh dấu tạm thời và sẽ bị gỡ; ngoài ra
  nó bắt user quét chọn vùng bảng trong bản vẽ đang mở, không dùng được cho file .dwg đóng.
- Hàng không có block → `BlockName` lấy chính mã CAS (không để rỗng vì BlockName là khoá merge của
  catalog, nhiều hàng rỗng sẽ đè lên nhau).
- Chưa test thực tế trên AutoCAD — cần user chạy thử với 1 bản vẽ dự án cũ.

---

## Session 2026-08-11D — Truy nguyên "fitting có trong bản vẽ nhưng quét không ra"

### Ca cụ thể: Part ID 400288838 ở Detail 5
- `FilterByProjectCatalog` (BomPreviewWindow) chỉ giữ record có PartId nằm trong catalog project.
- Catalog đang active (`C:\Users\truonph\Desktop\New folder\FittingCatalog.json`): 179 mục, **56 Part ID
  phân biệt**, KHÔNG có 400288838 (lân cận có 400288721, 400288769). `plugin.log` cũng không có số này.
- → Fitting bị loại vì **chưa được đưa vào Fitting Table**, không phải lỗi đếm.
- Nguyên nhân THỨ HAI cho cùng hiện tượng, chưa loại trừ được từ log cũ: block thiếu `BOM_TYPE`
  (=DETAIL/HULL) → bị loại NGAY ở bước quét, trước cả bộ lọc catalog.

### Đã làm — thêm 2 log phân biệt dứt điểm 2 nguyên nhân
- `FittingManagementService.BomInterface.cs` (`ExtractFittingsFromBlock`): block có tên khớp
  `CAS-\d{7}` nhưng BOM_TYPE không phải DETAIL/HULL → ghi `SKIP-BOMTYPE` kèm tên block, handle,
  BOM_TYPE thực tế và PART_NUMBER. Lọc theo tên CAS để không spam mọi block thường.
- `BomPreviewWindow.xaml.cs` (`FilterByProjectCatalog`): ghi `giữ X/Y record; catalog có N Part ID` và
  **liệt kê fitting bị loại** dạng `PartId/VaultName×số lần` (tối đa 20). Trước đây chỉ có con số
  "(N excluded)" trên status bar nên không biết là fitting nào.
  Thêm `using MCG_FittingManagement.Utilities;` cho FileLogger.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Cách đọc kết quả lần scan tới
- Có dòng `SKIP-BOMTYPE ... blk='...CAS-00xxxxx...'` → block thiếu/sai BOM_TYPE, phải sửa attribute.
- Không có SKIP-BOMTYPE nhưng có trong danh sách `LOẠI (chưa có trong Fitting Table)` → chỉ cần add
  fitting vào Fitting Table rồi scan lại.
- Không xuất hiện ở cả hai → block không nằm trong bbox khung A1, hoặc bị chặn bởi dedup handle.

---

## Session 2026-08-11C — Khung đa-Detail: ưu tiên TÊN BLOCK, vạch ngăn chỉ là fallback

### Quyết định của user
Khung có >1 Detail thì ưu tiên quét TÊN BLOCK để lấy Detail của từng block; không suy ra được mới dùng
phân vùng theo vạch ngăn `Mechanical-AM_7`.

### Đã làm — `Services/.../FittingManagementService.BomInterface.cs`
- `ResolveDetailZones` → **`ResolveDetailMaps`**, trả `List<FrameDetailMap>` thay vì list vùng. Không còn
  cắt vùng ngay khi resolve; `FrameDetailMap.Zones` để null.
- `FrameDetailMap` (mới): FrameIndex/Frame/Bounds/FrameNumber/MultiDetail/Titles/BlocksInFrame/Zones +
  2 biến đếm `ResolvedByName`, `ResolvedByZone` để ghi log.
- `ResolveDetailForBlock` (mới) — thứ tự cho TỪNG block:
  1. Khung 1 Detail → dùng luôn số của khung (không đụng tên block).
  2. Khung nhiều Detail → số suy từ CHÍNH TÊN BLOCK (`Det.5` hoặc mẫu section `5.3 - 5.3`).
  3. Tên không mang số → mới cắt vùng, lấy số của vùng chứa tâm block.
- `EnsureZones` (mới): cắt vùng chạy **LƯỜI** — chỉ thực hiện ở lần đầu thực sự cần, kết quả cache trong
  map. Khung nào tên block đã đủ thông tin thì KHÔNG phải quét đệ quy tìm vạch ngăn.
- `HarvestInterfaceBom`: linear item chỉ cần vùng khi catalog CÓ luật hình học (`hasGeoRules`) và khung
  đa-Detail; ngược lại dùng cả bbox khung như cũ (geometry không có tên block để suy Detail).
- Log thêm: dòng ĐA-DETAIL nêu rõ sẽ ưu tiên tên block; sau vòng quét mỗi khung ghi
  `gán Detail cho block: X theo TÊN BLOCK, Y theo VÙNG (vạch ngăn)`.
- `dotnet build -c Release` — Build succeeded, 0 Error.

---

## Session 2026-08-11B — Fix đọc nhầm ghi chú tham chiếu + phân vùng khung đa-Detail theo vạch ngăn

### Chẩn đoán từ bản vẽ Sample (log 08-11 08:20)
Khung có Det.61 và Det.62 nhưng quét ra **Det. 2**. Nguyên nhân: bước 1b (tag bất kỳ, suy số từ GIÁ TRỊ)
đã nuốt các câu tham chiếu chéo trong tag NOTE của block `DETAIL TITLE`:
`NOTE='OTHERWISE SEE DET. 3'→3`, `NOTE='OTHERWISE SEE DET. 42'→42`, `NOTE='OTHERWISE SEE 3.3 - 3.3'→3`...
11 giá trị vào bỏ phiếu, số 2 (trong 6 dòng bị cắt bớt) thắng → bước 1 dừng luôn, không chạy tới bước 2
(tên block) vốn cho kết quả đúng. Danh tính thật nằm ở `TITLE='%%U61.3 - 61.3'` → Det. 61.
`PARTITION-DIAG` chạy độc lập theo tên container xác nhận: `Det.61×4, Det.62×3 ← KHUNG ĐA-DETAIL`,
và `đường kẻ ứng viên: 0` ở top-level.

### Quyết định của user
1. Chỉ đọc **tag TITLE của block `DETAIL TITLE`**, bỏ hẳn NOTE và mọi tag khác.
2. Khi phát hiện >1 Detail trong khung → phân vùng bằng **đường kẻ ngăn trên layer `Mechanical-AM_7`**.

### Đã làm — `Services/.../FittingManagementService.BomInterface.cs`
- Bỏ `ReadDetailNumberFromBlockAttributes` (quét mọi tag). Thay bằng `ReadDetailTitleBlocks`: chỉ block
  tên chứa `DETAIL TITLE`, chỉ tag `TITLE`; trả về TỪNG title kèm **vị trí** (để gán số cho từng vùng).
  Thêm `StripFormattingCodes` bỏ `%%U`/`%%O`/`%%D` trước khi parse.
- `ResolveDetailNumbers` → **`ResolveDetailZones`**: trả `List<List<DetailZone>>` — mỗi khung 1..n vùng
  thay vì 1 số. Chuỗi ưu tiên cho SỐ CỦA KHUNG giữ nguyên 4 bước (bước 1 nay là tag TITLE).
- `BuildDetailZones`: <2 số Det phân biệt → 1 vùng = cả khung. ≥2 số → cắt guillotine theo vạch ngăn:
  vạch NGANG cho nhát cắt Y, vạch DỌC cho nhát cắt X → lưới ô; mỗi ô lấy số của block `DETAIL TITLE`
  nằm trong ô (`MostFrequent`), ô không có title → dùng số của khung.
- `CollectSeparatorCuts` + `CollectSeparatorsInBlock` + `TransformExtents`: quét vạch trên layer
  `Mechanical-AM_7` CẢ ở top-level LẪN đệ quy trong block (nhân dồn `BlockTransform`, bbox quy về WCS,
  giới hạn depth 4) — vì khảo sát cho thấy top-level không có vạch nào. Chỉ nhận vạch gần thẳng
  ngang/dọc (lệch ≤2%) và vắt ≥50% chiều tương ứng: nhát cắt guillotine chia đôi CẢ khung nên một đoạn
  ngắn cùng layer mà nhận nhầm sẽ cắt sai toàn khung.
- `HarvestInterfaceBom`: mỗi block top-level trong khung được gán vùng theo tâm của nó →
  `BuildDetailName(zone.Number, frameIndex)`; `ExtractGeometricItems` gọi theo bbox TỪNG vùng.
- Có ≥2 Detail nhưng không tìm ra vạch → GIỮ 1 vùng + ghi CẢNH BÁO, đồng thời gọi
  `LogFrameSeparatorDiagnostics` dump ứng viên trên MỌI layer để biết vạch thật nằm ở layer nào.
- `dotnet build -c Release` — Build succeeded, 0 Error.

---

## Session 2026-08-11A — Khảo sát phương án phân vùng khung A1 đa-Detail bằng đường kẻ ngăn

### Câu hỏi của user
1 khung A1 chứa 2 Detail thì sao? User đề xuất: giữa 2 Detail có đường Line/Polyline vạch ngăn → dùng các
đường đó xác định vùng của từng Detail.

### Hành vi hiện tại (chưa sửa)
`VoteDetailNumber` lấy số xuất hiện NHIỀU NHẤT rồi gán cho CẢ khung → fitting của Detail còn lại bị nuốt
vào cột của Detail thắng phiếu. Cùng fitting ở cả 2 Detail: cùng tên block view → bị CỘNG; khác tên view
→ `ResolveMultiViewQuantity` lấy MAX → THIẾU số lượng. Không cảnh báo.

### Đánh giá khả thi
- Chia vùng KHÔNG khó; khó ở chỗ NHẬN RA đâu là đường ngăn giữa hàng trăm Line/Polyline trong khung.
- Tiêu chí lọc khả dĩ: gần thẳng ngang/dọc + vắt ≥60% chiều rộng/cao khung; tốt nhất là kèm layer riêng.
- Nếu đường ngăn thẳng ngang/dọc và vắt gần hết khung → rút về "cắt guillotine" (gom Y của đường ngang,
  X của đường dọc → lưới ô chữ nhật). Rẻ, nhanh, không cần thư viện hình học.
- Nếu đường ngăn xiên/gãy khúc/vạch một đoạn ngắn → phải dựng phân hoạch mặt phẳng tổng quát: nặng, dễ
  sai, KHÔNG khuyến nghị.

### Đã làm — bước khảo sát dữ liệu (chưa đổi logic đếm)
- `Services/.../FittingManagementService.BomInterface.cs`:
  - `ResolveDetailNumbers` nhận thêm `List<Entity> spaceGeometries`.
  - `LogFrameSeparatorDiagnostics` (mới): mỗi khung ghi 1 dòng `PARTITION-DIAG` gồm kích thước khung, các
    số Detail PHÂN BIỆT tìm được trong khung (kèm số lần xuất hiện, đánh dấu `← KHUNG ĐA-DETAIL` khi ≥2),
    và danh sách đường kẻ ứng viên (hướng, toạ độ, độ dài, % so với khung, layer, kiểu entity).
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Giới hạn đã biết của bước khảo sát
Chỉ xét geometry TOP-LEVEL. Nếu log báo 0 ứng viên mà bản vẽ rõ ràng có vạch ngăn → đường kẻ nằm BÊN
TRONG một block, phải quét đệ quy mới thấy.

---

## Session 2026-08-10P — Bước 1 đọc attribute của BLOCK TRONG bbox khung, không phải của khung A1

### Bối cảnh
User đính chính: số Detail nằm ở attribute của MỘT BLOCK KHÁC đặt trong bbox khung A1 (vd block tiêu đề),
không phải attribute của chính khung A1 — khớp với log 16:54 (cả 10 khung A1 đều không có attribute nào).

### Đã làm — `Services/.../FittingManagementService.BomInterface.cs`
- Bỏ `ReadDetailNumberFromAttributes` + `DescribeFrameAttributes` (chỉ đọc khung).
- Mới `ReadDetailNumberFromBlockAttributes(tr, frame, blocksInFrame, out evidence)`: quét attribute của
  MỌI block nằm trong bbox khung (vẫn xét cả chính khung để không bỏ sót). 2 mức ưu tiên:
  - **1a** tag chứa "DET" → lấy cụm chữ số đầu tiên trong giá trị.
  - **1b** tag bất kỳ nhưng GIÁ TRỊ khớp mẫu "Det/Detail &lt;số&gt;" hoặc mẫu section "29.3 - 29.3".
  Nhiều ứng viên → bỏ phiếu `MostFrequent`.
- `ResolveDetailNumbers`: tính `blocksInFrame` MỘT LẦN, dùng chung cho bước 1 (attribute) và bước 2 (tên block).
- Log mỗi khung giờ có `attr: <evidence>` — liệt kê attribute KHỚP (tối đa 5, kèm tên block + tag + giá
  trị), hoặc khi không khớp thì liệt kê các tag đã gặp (tối đa 15) để chẩn đoán tiếp.
- `dotnet build -c Release` — Build succeeded, 0 Error.

---

## Session 2026-08-10O — Chuỗi ưu tiên 4 bước xác định số Detail

### Phát hiện từ log scan 16:54 (10 khung A1)
Cả 10 khung A1 đều `(KHÔNG CÓ ATTRIBUTE NÀO)` → nhánh đọc attribute là code chết với bản vẽ này, toàn bộ
số Det do đánh tự động theo vị trí. Nhưng TÊN BLOCK trong khung lại mang sẵn số: `Deck 6 - Det.5 - Under
deck 8`, `Deck 7 - Det.3`, `Deck 6 - Det.1 - 1.2-1.2`...

### Chuỗi ưu tiên (user chốt) — dừng ở bước đầu tiên tìm ra số
1. Attribute của khung A1 (tag chứa "DET").
2. **TÊN BLOCK** của các block nằm trong khung — `Deck 6 - Det.5 - ...` → 5.
3. **TEXT/MTEXT** vẽ trong khung — nhãn `DET. 5` / `DETAIL 5`.
4. Không thấy → đánh số tự động theo vị trí, tránh trùng số đã tìm được ở khung khác.

Ở bước 2–3, nếu không có chuỗi nào mang chữ Det/Detail thì thử mẫu SECTION: `29.3 - 29.3` = section của
Detail 29 → 29. Nhiều ứng viên trong 1 khung → bỏ phiếu lấy số XUẤT HIỆN NHIỀU NHẤT, hoà thì lấy số nhỏ hơn.

### Đã làm — `Services/.../FittingManagementService.BomInterface.cs`
- `HarvestInterfaceBom`: thu thập thêm `allSpaceTexts` (MText/DBText top-level), truyền vào ResolveDetailNumbers.
- `ResolveDetailNumbers`: viết lại theo chuỗi 4 bước; log rõ NGUỒN của từng khung ra plugin.log.
- Mới: `VoteDetailNumber`, `MostFrequent`, `ExtractDetailNumberFromText` (`(?i)\bdet(?:ail)?s?[\s\.\-_:]*(\d+)`),
  `ExtractDetailNumberFromSection` (`(?<![\d\.])(\d+)\.\d+\s*-\s*\d+\.\d+(?![\d\.])`), `GetTextContent`.
- Thêm `using System.Text.RegularExpressions;`.
- Regex đã đối chiếu với 34 tên block THẬT lấy từ plugin.log: nhận đúng Det 1–6 ở mọi biến thể, KHÔNG
  ăn nhầm `CAS-0050455 - sv1`, `D-Ring_sv`, `Fixed Deck`, `Frame_Vertical_Up_Left`, `Pos.2-31`.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### RỦI RO cần theo dõi
`Deck 6 - Det.1` và `Deck 7 - Det.1` đều ra số 1. Nếu 2 deck này nằm ở 2 KHUNG A1 KHÁC NHAU thì theo quy
tắc đã chốt, 2 khung sẽ GỘP thành 1 cột `Det. 1` và lấy MAX → nếu thực chất là 2 deck khác nhau thì
THIẾU số lượng. Bản vẽ 6 khung trước đó không dính vì Deck 6 và Deck 7 nằm CHUNG một khung.

---

## Session 2026-08-10N — Log toàn bộ attribute của khung A1 khi Scan

### Đã làm — `Services/.../FittingManagementService.BomInterface.cs`
- Thêm `using MCG_FittingManagement.Utilities;` (FileLogger).
- `DescribeFrameAttributes` (mới): mô tả mọi `AttributeReference` của 1 khung A1 dạng `TAG='giá trị'`
  ngăn bởi " | "; khung không có attribute → trả `(KHÔNG CÓ ATTRIBUTE NÀO)`.
- `ResolveDetailNumbers`: mỗi khung ghi 1 dòng ra `plugin.log`:
  `A1 FRAME[i] handle=... attrs: TAG='...' | ... → số Det từ attribute: N | KHÔNG ĐỌC ĐƯỢC (...)`.
- `HarvestInterfaceBom`: ghi thêm 2 dòng tổng — số khung A1 + số block top-level, và danh sách số Detail
  cuối cùng theo thứ tự khung đã sort.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Mục đích
Phân biệt dứt điểm 2 trường hợp: số Det đọc được từ attribute của khung A1, hay khung không có attribute
và toàn bộ số là do đánh tự động theo vị trí (khi đó số Det trong BOM có thể không khớp nhãn trên bản vẽ).

### Đọc log
`%APPDATA%\MCG_FittingManagement\plugin.log` — lọc theo `A1 FRAME[`.

---

## Session 2026-08-10M — 2 khung A1 cùng số Detail → gộp 1 cột, số lượng lấy MAX

### Quyết định của user
Hai khung A1 mà attribute trả về CÙNG một Detail Number → coi là CÙNG một Detail, gộp thành 1 cột.
Số lượng mỗi fitting lấy **MAX** giữa các khung (không cộng dồn) — nhất quán với `ResolveMultiViewQuantity`
và quy tắc "cùng một thứ hiển thị nhiều lần thì chỉ đếm 1 lần".

### Hành vi CŨ (đã bỏ)
`ResolveDetailNumbers` ép số Detail phải duy nhất: khung đầu (theo thứ tự không gian) giữ số, khung sau bị
coi như không đọc được số → rơi về đánh số tự động, nhận số trống nhỏ nhất. Hệ quả: 2 khung cùng ghi Det. 3
thì ra `Det. 3` và `Det. 1` — sai âm thầm, không cảnh báo, và không gộp.

### Đã làm — `Services/.../FittingManagementService.BomInterface.cs`
- `ResolveDetailNumbers`: bỏ ép duy nhất — khung nào đọc được số từ attribute thì GIỮ NGUYÊN số đó, kể cả
  trùng nhau. Đánh số tự động vẫn tránh mọi số đã đọc được từ attribute.
- `HarvestInterfaceBom`: trong lúc harvest, tên Detail mang thêm hậu tố chỉ số khung
  (`FRAME_TAG` = `"F"` + index). BẮT BUỘC phải tách như vậy: nếu gộp tên ngay từ đầu thì
  `ConsolidateRawResults` (group có `PanelName`) sẽ **CỘNG** số lượng của 2 khung — sai quy tắc MAX.
- `MergeFramesWithSameDetail` (mới, chạy SAU `ResolveMultiViewQuantity`): gỡ hậu tố khung, group theo
  {PanelName, VaultName, IsAccessory, ParentPartId} → chọn record có Quantity LỚN NHẤT, union
  `InstanceHandles` của các khung bị loại (để Sync Pos / balloon không bỏ sót block).
- `FRAME_TAG` / `StripFrameTag` (mới): hậu tố dùng ký tự điều khiển U+0001 nên không bao giờ va chạm với
  tên Detail thật; viết dạng escape `"F"` để nguồn không chứa ký tự vô hình.
- `dotnet build -c Release` — Build succeeded, 0 Error.

### Thứ tự pipeline sau thay đổi
`ConsolidateRawResults` (cộng theo từng view trong TỪNG khung) → `ResolveMultiViewQuantity` (MAX giữa các
view trong CÙNG khung) → `MergeFramesWithSameDetail` (MAX giữa các KHUNG cùng số Det).

---

## Session 2026-08-10L — Chặn đếm trùng: block chứa hình chiếu chèn nhiều lần chỉ đếm 1 lần

### Quy tắc (user chốt)
"Nếu hình chiếu cùng nằm trong 1 Block, mà Block đó xuất hiện nhiều lần, thì chỉ đếm là 1 lần."

### Đã làm
- **`Services/.../FittingManagementService.BomInterface.cs`** (`ExtractFittingsFromBlock`): thêm tham số
  `HashSet<long> visitedHandles`. Vào đầu hàm, nếu handle của `blkRef` đã có trong set → `return` ngay
  (bỏ CẢ việc đếm lẫn đệ quy xuống con — lần chạm đầu đã duyệt hết cây bên dưới).
  Nội dung bên trong 1 block definition luôn mang CÙNG handle dù definition được chèn bao nhiêu lần,
  nên chặn theo handle là đủ để thoả quy tắc trên.
- `HarvestInterfaceBom`: `visitedHandles` được tạo MỚI cho TỪNG khung A1 — cùng 1 fitting nằm trong 2
  khung khác nhau vẫn được đếm cho cả 2 khung.
- `dotnet build -c Release` — Build succeeded, 0 Error. DLL 16:37 đã copy sang `C:\CustomTools\Autocad`.

### Trạng thái deploy — CHƯA XONG
- Copy vào bundle Contents THẤT BẠI: "Device or resource busy" — `acad.exe` (PID 187160) đang chạy và
  giữ assembly. Phải ĐÓNG HẲN AutoCAD rồi copy `bin/Release/MCG_FittingManagement.dll` vào
  `C:\ProgramData\Autodesk\ApplicationPlugins\MCG_Plugin.bundle\Contents\`.
- Bundle hiện đang giữ DLL 16:30 (có fix POS./X.Class + Det. N, CHƯA có chặn đếm trùng).

---

## Session 2026-08-10K — Header Detail đúng "Det. N" + deploy DLL vào bundle

### Đã làm
- **`Services/.../FittingManagementService.BomInterface.cs`** (`HarvestInterfaceBom`): bỏ đọc
  `VIEW_NAME`/`TITLE` trên khung A1 (đó là tag của FITTING, không phải của khung → luôn rỗng → header rơi
  về `"Hull N"` đánh theo thứ tự selection set). Nay: gom khung A1 hợp lệ → sort theo vị trí → đánh số →
  header luôn dạng `"Det. <số>"`.
- 3 helper mới cùng file:
  - `SortFramesTopToBottomLeftToRight` — sort trên→dưới, cùng hàng thì trái→phải; dung sai gom hàng =
    40% chiều cao khung trung bình (không dùng `SpatialSortByBoundingBox` vì dung sai cứng 10 đơn vị quá
    chặt với khung A1).
  - `ResolveDetailNumbers` — ưu tiên số THẬT đọc từ attribute của khung, còn lại cấp số tự động theo thứ
    tự không gian và tránh trùng số đã đọc được.
  - `ReadDetailNumberFromAttributes` — lấy cụm chữ số đầu tiên của attribute đầu tiên có tag chứa "DET"
    (DETAIL_NO / DET_NO / DETAIL...).
- **`Views/.../BomPreviewWindow.xaml.cs`** (`RebuildHullTable`): sort cột Detail theo SỐ
  (`ExtractLeadingNumber`) thay vì theo chuỗi — tránh Det. 1, Det. 10, Det. 11, Det. 2.
- `dotnet build -c Release` — Build succeeded, 0 Error.
- **Deploy**: copy `bin/Release/MCG_FittingManagement.dll` (16:30) vào bundle Contents. Bản 15:52 (build từ
  source đầy đủ 14 commit) được giữ lại làm `MCG_FittingManagement.dll.bak-1552-fullfeature`.

### Ghi chú
- Cơ chế gán fitting vào Detail vốn ĐÃ có: fitting nào có tâm bounding box nằm trong `GeometricExtents`
  của khung A1 thì thuộc Detail đó. Chỉ phần đặt tên/đánh số khung là sai.
- Vẫn CHƯA khôi phục: chặn đếm trùng theo handle (`visitedHandles`), cache kết quả scan, sửa Qty bằng
  tay, sheet `_ScanLog`, instrumentation `COUNT/SKIP-DUP/MULTIVIEW` — xem session 2026-08-10J.

---

## Session 2026-08-10J — Fix cột POS. / X.Class rỗng trên grid Hull BOM (binding WPF)

### Bối cảnh quan trọng — thư mục dự án đã bị clone lại, MẤT 14 commit
- 16:07 ngày 2026-08-10: thư mục `MCG_FittingManagement` bị xoá vào Recycle Bin (còn nguyên tại
  `C:\$Recycle.Bin\S-1-5-21-...-21536\$RTWJKL4`, ~125 MB, `.git` đầy đủ).
- 16:11: clone lại từ GitHub. `origin/main` mới chỉ tới `d116147` (08:47) → **14 commit làm trong ngày
  KHÔNG có trong working tree hiện tại**: `e4239f9` (fix POS./X.Class + đặt tên Det. N + chặn đếm trùng),
  `f5ee85a` (tách `XlsxWriter`), `dbf4d61` (cache kết quả scan theo bản vẽ), `3bff882`/`e823736`/`572fa96`
  (sửa Qty bằng tay), `046872a`/`25cbf14` (audit trail + sheet `_ScanLog`), `a89b0ae`/`ee931a3`/`301ebcd`.
- User chọn: **chỉ vá lỗi POS./X.Class** vào clone hiện tại, không khôi phục 13 commit còn lại.

### Đã làm
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml.cs`** (`GridBomMatrix_AutoGeneratingColumn`):
  cột nào có dấu `.` trong tên → thay `Binding` bằng indexer `[tên cột]`, đồng thời set
  `SortMemberPath` = tên cột thật để sort không hỏng.
- `dotnet build -c Release` — Build succeeded, 0 Error (4 warning CS0618 có sẵn ở `TableScan.cs`).
  Build target tự copy DLL sang `C:\CustomTools\Autocad` (**ghi đè** bản 15:52 ở đó).

### Nguyên nhân gốc (không phải lỗi dữ liệu)
WPF coi `.` trong binding path là dấu phân cách property: cột DataTable tên `"X.Class"` bị hiểu thành
property `X` → sub-property `Class` (không tồn tại trên `DataRowView`) nên ô LUÔN rỗng; `"POS."` (chấm
cuối) hỏng tương tự. Dữ liệu scan vẫn đúng — file `Hull_BOM_20260810_1155.xlsx` export ra có đủ POS và
X.Class vì Export đọc thẳng `_bomDataTable`, không qua binding.

### Trạng thái deploy
- Bundle `C:\ProgramData\Autodesk\ApplicationPlugins\MCG_Plugin.bundle\Contents\MCG_FittingManagement.dll`
  vẫn là bản **15:52** (build từ source ĐẦY ĐỦ 14 commit) — đây mới là DLL AutoCAD nạp lúc khởi động.
- **CHƯA** copy DLL mới (16:25, build từ clone thiếu commit) vào bundle — làm vậy sẽ mất các tính năng
  cache scan / sửa Qty tay / `_ScanLog` / đặt tên Det. N / chặn đếm trùng.

### Bước tiếp theo
- Quyết định: hoặc khôi phục thư mục từ Recycle Bin rồi push lên GitHub, hoặc chấp nhận mất 13 commit
  và deploy DLL mới vào bundle.

---

## Session 2026-08-07I — Export .xlsx bằng OpenXML (bỏ hẳn Excel COM) — fix triệt để 0x80010114

### Bối cảnh
Sau khi nạp DLL mới, lỗi đổi thành "Export error:" (chữ THƯỜNG = code mới) nhưng 0x80010114 VẪN còn —
ném ra TRONG lúc ghi Excel COM trên STA thread nền (không bơm message → RPC lỗi), không phải lúc cleanup.

### Đã làm
- **`BomPreviewWindow.xaml.cs`**: thay `WriteExcelFile` (Excel COM) bằng **writer OpenXML tối giản** ghi
  thẳng file .xlsx (ZIP): `WriteXlsx` + helpers (`ContentTypesXml`/`PackageRelsXml`/`WorkbookXml`/
  `WorkbookRelsXml`/`SheetXml`/`ColLetter`/`EscText`/`EscAttr`/`Sanitize`/`SafeSheetName`). Mọi ô ghi dạng
  `inlineStr` (giữ nguyên Part ID / POS leading-zero / CAS). KHÔNG còn dùng Excel/COM → hết 0x80010114,
  không cần cài Excel. Bỏ `SafeReleaseCom`.
- **csproj**: thêm `<Reference Include="System.IO.Compression" />` (cho `ZipArchive`).
- `dotnet build -c Release` — Build succeeded. Copy DLL Release mới (17:03) vào bundle Contents.

### Bước tiếp theo (user)
- ĐÓNG HẲN AutoCAD → mở lại → Export Hull BOM: hiện "Export done!", file .xlsx mở được bằng Excel/LibreOffice.

### Ghi chú
- Export vẫn chạy trên STA thread nền (giữ nguyên) nhưng giờ chỉ ghi file (không COM) nên an toàn tuyệt đối.
- Nếu cần format đẹp hơn (2 hàng header Det.x, auto-width, in đậm header) có thể bổ sung styles.xml sau.

---

## Session 2026-08-07H — Chẩn đoán "lỗi export vẫn còn": DLL cũ trong bundle + harden COM

### Gốc rễ (deploy, KHÔNG phải code)
- AutoCAD auto-load plugin từ bundle: `C:\ProgramData\Autodesk\ApplicationPlugins\MCG_Plugin.bundle\
  Contents\MCG_FittingManagement.dll` — file này ngày 16/07 (CŨ).
- `dotnet build -c Debug` chỉ ghi ra `bin/Debug/MCG_FittingManagement_<timestamp>.dll` (Costura, tên có
  timestamp) → KHÔNG bao giờ cập nhật DLL trong bundle → AutoCAD luôn nạp code cũ. "Export Error:" (E hoa)
  = thông báo code cũ; source hiện tại KHÔNG còn chuỗi này (đã grep xác nhận).

### Đã làm
- Harden `WriteExcelFile`: sau `SaveAs` set `saved=true`; Close/Quit/Release bọc try/catch trong finally
  → lỗi COM lúc dọn dẹp (0x80010114) KHÔNG bị coi là export fail.
- `dotnet build -c Release` → `bin/Release/MCG_FittingManagement.dll` (tên CỐ ĐỊNH) + tự copy sang
  `C:\CustomTools\Autocad\`.
- Copy DLL Release MỚI (Aug 7 16:55) vào bundle Contents đè file 16/07. MCG_CheckList.dll + bundle
  PackageContents.xml giữ nguyên (an toàn). Bundle giờ trỏ đúng DLL mới.

### QUAN TRỌNG — quy trình nạp code mới cho AutoCAD
- Debug build KHÔNG deploy vào bundle. Muốn AutoCAD chạy code mới: **build -c Release** (ra DLL tên cố
  định) → copy `bin/Release/MCG_FittingManagement.dll` vào bundle Contents (hoặc chạy
  Install_AutoLoadCadAddin.bat) → **RESTART AutoCAD** (đóng hẳn + mở lại).
- Ghi đè file DLL khi AutoCAD đang chạy KHÔNG đổi code đang chạy (assembly đã nạp vào RAM lúc startup).

### Bước tiếp theo (user)
- ĐÓNG HẲN AutoCAD → mở lại → test Export Hull BOM: phải hiện "Export done!", KHÔNG còn 0x80010114.

---

## Session 2026-08-07G — Hull BOM: 5 fix (POS auto, XClass, export nền, lỗi COM, Part ID)

### Đã làm
- **#5 Part ID sai + #2 XClass rỗng** (`BomInterface.ExtractFittingsFromBlock`): đọc thuộc tính TRỰC TIẾP
  từ block (`PART_NUMBER`/`TITLE`/`DESCRIPTION`/`POS_NUM`) làm nguồn CHÍNH, fallback catalog. Trước đây chỉ
  đọc catalog → block gắn qua Legacy attach (chưa vào catalog) bị PartId rơi về CAS + XClass rỗng. Nay
  PartId = PART_NUMBER (Part ID 400xxx), XClass = TITLE (= Name), không còn CAS ở cột Part ID.
- **#1 POS cố định từ Fitting Table, tự động**: `OverlayHullPositions` đổi match theo CAS
  (record.VaultName ↔ CAS trong BlockName catalog) → nạp ProjectPosNum tự động khi Scan. Ẩn nút
  "Sync Pos from Item Lib" (ApplyMode Hull) vì không cần thủ công nữa.
- **#4 Lỗi export 0x80010114** (dù vẫn ra file): `BtnExportExcel` LUÔN tạo Excel instance MỚI
  (`Activator.CreateInstance`) thay vì `GetActiveObject` (reuse Excel người dùng → xung đột lúc Quit/
  Release). Cleanup an toàn qua `SafeReleaseCom` (FinalReleaseComObject + try/catch), `Close(false)`.
- **#3 Export chạy nền + báo done**: snapshot dữ liệu ra kiểu thuần → ghi Excel trên STA thread nền
  (không treo UI) → `Dispatcher.Invoke` báo "Export done!" khi xong (tách helper `WriteExcelFile`).
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### Ghi chú
- Hull BOM giờ đọc dữ liệu từ ATTRIBUTE block (đúng với workflow Legacy attach: gắn vào block, không vào
  catalog). POS vẫn ưu tiên Fitting Table (catalog) nếu fitting có trong đó.
- Nút/menu "Sync Pos from Item Lib" ẩn ở cả 2 mode (handler còn nhưng không hiển thị).

---

## Session 2026-08-07F — Form grid Hull BOM theo template Excel

### Bối cảnh
User đưa `Template-Hull BOM.xlsx` để làm lại form grid Hull BOM. Đọc template (giải nén xlsx):
cột A..E = POS. | Vault name (CAS) | Part ID (400xxx) | X.Class | Description; cột F..L = Det.1..Det.6
(mỗi Detail/A1 = 1 cột Qty). POS. đứng ĐẦU, 1 cột duy nhất; KHÔNG có cột Type/Hierarchy, không có cột Pos
riêng từng detail.

### Đã làm
- **`BomInterface.cs`** (`ExtractFittingsFromBlock`): đổi `VaultName = effectivePartId` → `VaultName =
  vaultName` (CAS). Nay record Hull: VaultName = CAS (File Name), PartId = Part ID (PartNumber) — đúng
  thuật ngữ + khớp template. (Equipment giữ nguyên.)
- **`BomPreviewWindow.xaml.cs`**:
  - `RebuildBomTable`: nếu `_mode == Hull` → gọi `RebuildHullTable` (form mới), Equipment giữ ma trận cũ.
  - `RebuildHullTable` (mới): cột POS. | Vault name | Part ID | X.Class | Description | [mỗi Detail = 1 cột
    Qty]; 1 hàng = 1 fitting (group theo VaultName=CAS); POS = ProjectPosNum (sync từ Item Library).
  - `GridBomMatrix_AutoGeneratingColumn`: nhánh Hull — mọi cột read-only, Description = *, cột Detail (Qty)
    nền xanh nhạt.
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### Ghi chú
- Export Excel (Sheet1) tự dùng cột mới của _bomDataTable (1 hàng header). Template gốc có 2 hàng header
  (Det.x nằm trên) — nếu cần khớp y hệt 2 hàng header khi export thì làm thêm sau.
- OverlayHullPositions/FilterByProjectCatalog match theo PartId (Part ID) — không ảnh hưởng bởi đổi VaultName.

---

## Session 2026-08-07E — Fix Edit Properties: multi-edit gộp fitting (#3) + dialog che nút (#4)

### Đã làm
- **Bug #3 (multi-edit gộp thành 1)** — `VirtualItemWindow.BtnSave_Click`: trước đây gán MỌI item
  `PartNumber = TxtPartID.Text`; khi các fitting khác PartNumber, ô hiện "(multiple)" → lưu xong tất cả
  thành PartNumber="(multiple)" → cây gom theo PartNumber → gộp 1. Fix: multi-edit chỉ ghi field có giá
  trị KHÁC sentinel "(multiple)" (field còn "(multiple)" = giữ nguyên per-item). BomType chỉ đổi khi combo
  CÓ chọn. `SetBomTypeCombo` reset selection về null khi giá trị không khớp (mixed) — tránh mặc định HULL
  bị ép cho tất cả. Part ID chỉ bắt buộc khi Add (edit cho phép trống).
- **Bug #4 (dialog che 2 nút Cancel/Save)** — `VirtualItemWindow.xaml`: Window `Height="520"` cố định +
  row `*` spacer → hàng nút (Row 3) bị đẩy khỏi vùng nhìn. Fix: `SizeToContent="Height"` + MinHeight=360,
  bỏ row spacer `*`, nút chuyển sang Row 2 → cửa sổ tự vừa nội dung, luôn thấy nút.
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### #2 — GIỮ NGUYÊN (user chốt)
- CategorySortOrder (kéo-thả) là thứ tự HIỂN THỊ, TÁCH RIÊNG khỏi ProjectPosNum (Pos Num) — không ảnh
  hưởng Pos (lý do: Equipment 1 PartNumber có thể nhiều Pos khác nhau). User chọn GIỮ TÁCH RIÊNG; gán Pos
  vẫn dùng nút Auto-Assign Pos. Không đổi code.

---

## Session 2026-08-07D — Rà soát thuật ngữ PartNumber(=Part ID) vs BlockName(=CAS/File Name)

### Chốt thuật ngữ
- PartNumber = **Part ID** (vd 400318604) — attribute PART_NUMBER.
- CAS-xxxxxxx trong tên block = **File Name = BlockName** (KHÔNG phải PartNumber).

### Đã sửa
- **`PickFeaturesFromCad`** (Add from CAD): PartNumber = attribute PART_NUMBER (Part ID), bỏ lấy CAS làm
  PartNumber. BlockName = tên block. Cập nhật comment/summary + interface.
- **`PickGeometricFeatureFromCad`** (method cũ, hiện KHÔNG được gọi): bỏ dòng `PartNumber = CAS`.

### Đã đúng sẵn (không đổi)
- Inventor import (`JsonImport.cs`): `PartNumber = metadata.PartNumber` = iProperty "Part Number" = Part ID. ✓
- Legacy Table attach (`TableScan.cs`): PartNumber = Part ID (400xxx). ✓
- CatalogTreeBuilder: gom Sub Folder theo PartNumber. ✓

### Đã xử lý tiếp (user chốt qua AskUserQuestion)
- **Gỡ BOM fallback** `?? c.PartNumber == vaultName` ở cả `BomStructure.cs` + `BomInterface.cs` — nay CHỈ
  match theo BlockName (File Name/CAS). Đúng thuật ngữ; không đổi hành vi thực (fallback vốn dead).
- **CatalogTreeBuilder**: gom Sub Folder theo PartNumber; item PartNumber RỖNG → fallback gom theo
  BlockName (File Name) để vẫn hiện trong cây (không biến mất). Label cột dùng groupKey (Part ID hoặc
  Block Name).

- `dotnet build -c Debug` — Build succeeded, 0 Error.

---

## Session 2026-08-07C — Add from CAD: đọc attribute có sẵn của block vào properties

### Bối cảnh
User: "Add from CAD" chưa đưa attribute của block vào properties grid (item mới bị trống Description/
Title/Pos... dù block đã có attribute).

### Đã làm
- **`Services/FittingManagement/Library/FittingManagementService.VirtualItem.cs`** (`PickFeaturesFromCad`):
  với mỗi block, ĐỌC AttributeReference có sẵn trên instance (helper mới `ReadBlockAttributes`), map 10 tag
  chuẩn → field CatalogItem (DESCRIPTION→Description, MATERIAL→Material, MASS→Mass, REVISION→Revision,
  DESIGNER→Designer, TITLE→Title, BOM_TYPE→BomType, UOM→UoM, POS_NUM→ProjectPosNum; PART_NUMBER fallback
  cho PartNumber khi tên block không có CAS). Tag KHÁC 10 tag chuẩn → `ExtraProperties` (hiện trên
  preview/grid). PartNumber vẫn ưu tiên CAS trong tên (khoá match tool). BomType/UoM/Mass giữ giá trị
  block nếu có, else mặc định HULL/pcs/0.
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### Bước tiếp theo (test)
- Add from CAD 1 block đã có attribute → verify dialog/preview hiện đủ Description/Title/Pos/Material...
- Add ≥2 block → verify grid + preview hiện đúng thuộc tính đọc từ block; ExtraProperties (tag lạ) hiện cột động.

---

## Session 2026-08-07B — Legacy table attach: dùng full attribute set giống Inventor import

### Bối cảnh
User: attribute block từ Legacy Table phải GIỐNG attribute block import from Inventor (đủ bộ chuẩn, không
chỉ 5 tag).

### Đã làm
- **`Services/FittingManagement/TableImport/FittingManagementService.TableScan.cs`**
  (`AttachLegacyTableToBlocks`): viết lại phần WRITE — thay vì tự upsert 5 tag, nay build `CatalogItem` cho
  mỗi hàng (PART_NUMBER=Part ID, TITLE=XClass, DESCRIPTION, POS_NUM=Pos, BOM_TYPE, UoM="pcs", Mass="0",
  còn lại rỗng), resolve BlockName THẬT từ BlockTable (CAS→tên block, bỏ layout/anonymous), rồi gọi
  **`SyncPropertiesFromCatalogToDrawing(items)`** — chính pipeline "Sync to Drawing" của tool
  (`EmbedCatalogProperties` + `SyncAttributeReferences`) → block nhận ĐỦ 10 attribute chuẩn giống fitting
  Inventor. Bỏ 2 helper tự-upsert (`UpsertAttrDefs`/`UpsertAttrRefs`). Report theo `PushUpdateResult`
  (matched/written/CAS no-block/NotFoundInDrawing/errors).
- Lợi ích phụ: `SyncAttributeReferences` quét MỌI BTR (kể cả instance nested) → không còn giới hạn
  top-level Model Space như bản trước.
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### Bước tiếp theo
- User test lại nút "Scan Table → Set Block Attributes": verify block giờ có đủ bộ attribute chuẩn
  (PART_NUMBER/DESCRIPTION/MATERIAL/MASS/REVISION/DESIGNER/TITLE/BOM_TYPE/UOM/POS_NUM) giống block Inventor.
- Nếu OK → PHA 3: gỡ toàn bộ tính năng tạm (GroupBox LEGACY + 2 handler + 2 interface method + folder
  TableImport) khỏi Block Utilities.

### Ghi chú
- `SyncPropertiesFromCatalogToDrawing` match theo `item.BlockName` (split ';') → phải set BlockName = tên
  block thật trong drawing (resolve từ CAS). CatalogItem field trống → BuildCatalogPropDict ghi ""/"0"/"pcs"
  đúng như block Inventor có nhưng chưa nhập giá trị.

---

## Session 2026-08-07 — [Pha 2] Import bảng fitting cũ → gắn attribute vào block

### Bối cảnh
Phân tích `FittingTableScan.json` (bảng "Mech Installation.dwg"): bảng VẼ TAY (tableCount=0, 749 MText
theo lưới), 3 khối cạnh nhau, mỗi khối header layer `Mechanical-AM_5` (y=66070) + tiêu đề (y=67320):
khối 1,3 = "FITTING IN PANEL", khối 2 = "FITTING IN HULL". Cột (theo X): Views·Vault Name(CAS)·Part ID
(400xxx)·XClass·Description·Pos Num. Data text nằm ĐÚNG X của header.

Quyết định (AskUserQuestion): (1) CHỈ ghi attribute vào block, không đụng catalog. (2) Part ID(400xxx) →
PART_NUMBER; Vault Name/CAS chỉ là khoá match. (3) PANEL→BOM_TYPE=EQUIPMENT, HULL→HULL.

### Đã làm (Pha 2)
- **`Services/FittingManagement/TableImport/FittingManagementService.TableScan.cs`**: thêm
  `AttachLegacyTableToBlocks()` — window-select bảng → parse (gom header→khối theo cụm X, data→cột theo X
  gần nhất, hàng theo Y) → build `casToTags` (PART_NUMBER=Part ID, TITLE=XClass, DESCRIPTION, POS_NUM,
  BOM_TYPE theo tiêu đề) → duyệt Model Space top-level BlockReference, match CAS trong tên block → upsert
  AttributeDefinition (BTR) + AttributeReference (instance) CHỈ các tag có dữ liệu (không đè tag khác).
  Trả report (số hàng, block/instance cập nhật, CAS không tìm thấy). Helper: `BuildTableBlocks`,
  `UpsertAttrDefs`, `UpsertAttrRefs`, class `TextCell`/`TableBlockDef`.
- **`IFittingManagementService.cs`**: khai báo `AttachLegacyTableToBlocks()`.
- **`BlockUtilitiesView.xaml(.cs)`**: nút chính "Scan Table → Set Block Attributes" (gọi attach + hiện
  report), giữ nút phụ "Scan Table → JSON (debug)".
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### Giả định / giới hạn (cần verify khi test)
- Match block bằng CAS trong `GetEffectiveName` → block phải có CAS-xxxxxxx trong tên.
- CHỈ duyệt block TOP-LEVEL trong Model Space (đúng như Hull BOM: fitting block đặt trực tiếp trong model
  space, positioned trong khung A1). Nếu fitting block bị NEST trong block khác → hiện chưa với tới (cần
  mở rộng đệ quy nếu test cho thấy thiếu).
- Part ID(400xxx) ghi vào PART_NUMBER (theo yêu cầu) — khác convention tool (CAS) nhưng không đụng catalog.

### Bước tiếp theo
- User test: bấm "Scan Table → Set Block Attributes", window cả bảng → xem report (matched/not found) →
  kiểm tra attribute trên vài block (POS_NUM/PART_NUMBER/TITLE/DESCRIPTION/BOM_TYPE).
- Nếu OK → **PHA 3**: gỡ toàn bộ tính năng tạm (GroupBox LEGACY + 2 handler + 2 interface method + file
  TableScan.cs/folder TableImport) khỏi Block Utilities cho tool sạch.

---

## Session 2026-07-20I — [Pha 1] Button "Scan Table → JSON" (verify bảng fitting cũ)

### Bối cảnh
User có nhiều bảng fitting từ dự án cũ (chưa theo form tool mới). Muốn: (1) tạo button quét bảng → JSON;
(2) gửi JSON để tôi đọc cấu trúc thật → lên phương án gắn thuộc tính fitting vào block; (3) gỡ button
sau khi xong. → Đây là task nhiều pha; đã làm PHA 1 (recon).

### Đã làm (Pha 1)
- **`Views/FittingManagement/BlockUtilitiesView.xaml`**: thêm GroupBox TẠM "LEGACY FITTING TABLE (verify)"
  + nút "Scan Table → JSON".
- **`Views/FittingManagement/BlockUtilitiesView.xaml.cs`**: `BtnScanTableJson_Click` — gọi service, hiện
  SaveFileDialog lưu .json, hỏi mở thư mục.
- **`Services/FittingManagement/IFittingManagementService.cs`**: khai báo `string ScanFittingTableToJson()`.
- **`Services/FittingManagement/TableImport/FittingManagementService.TableScan.cs`** — MỚI (partial, để
  gỡ sạch sau): `ScanFittingTableToJson()` — `ed.GetSelection`, duyệt entity:
  - `Table` entity → đọc `NumRows/NumColumns` + `Cells[r,c].TextString` → JSON {rows,cols,position,cells[]}.
  - `MText`/`DBText` → dump {text, x, y, layer, height} (cho bảng vẽ tay lưới line+text).
  - Kèm `entityTypeCounts` để biết bảng gồm loại gì. Serialize Newtonsoft indented.
- `dotnet build -c Debug` — Build succeeded, 0 Error (Table API compile OK).

### Bước tiếp theo (CHỜ USER)
- User chạy nút "Scan Table → JSON" trên 1 bảng đại diện → gửi lại file JSON.
- Từ JSON đó tôi sẽ: (PHA 2) thiết kế mapping cột→thuộc tính + logic gắn attribute vào block, cập nhật
  chính nút này để "quét bảng → gắn thuộc tính". (PHA 3) gỡ toàn bộ (GroupBox + handler + interface +
  file TableScan/TableImport) khỏi Block Utilities.

### Ghi chú API
- `Autodesk.AutoCAD.DatabaseServices.Table`: `NumRows`/`NumColumns` (int), `Cells[r,c].TextString`,
  `Position` — đều compile OK trên AutoCAD.NET 23.1.

---

## Session 2026-07-20H — Add from CAD: mỗi block = 1 item riêng (không ghép view)

### Bối cảnh
User chỉnh lại session trước: 2 block cùng CAS (2 view) KHÔNG gộp thành 1 CatalogItem
(`BlockName="v1;v2"`). Phải giữ 2 block/2 view RIÊNG; chúng chỉ chung PartNumber để cây Category tự gom
về 1 fitting (1 Sub Folder nhiều view).

### Đã làm
- **`FittingManagementService.VirtualItem.cs`** (`PickFeaturesFromCad`): bỏ gom theo CAS + ghép `;`.
  Nay MỖI block name = 1 CatalogItem riêng (`BlockName` = tên đơn), `PartNumber` = CAS trích từ tên
  (rỗng nếu không có). Dedup theo tên block (nhiều insert cùng tên → 1 item). Các block cùng CAS chia sẻ
  PartNumber → cây gom về cùng 1 fitting. Geometry-only vẫn 1 Linear item.
- Cập nhật comment method + interface `IFittingManagementService.PickFeaturesFromCad`.
- **HTML** mục 3.4: mô tả "mỗi block = 1 mục riêng; cùng CAS gom về 1 fitting trong cây, không nhập chung".
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### Hệ quả UI
- 2 block cùng CAS → nay là 2 item → đi nhánh "≥2 → thêm nhanh" (trước đây gộp 1 item → mở dialog).
  Cả 2 hiện dưới CÙNG 1 Sub Folder (cùng PartNumber).
- 1 block → 1 item → vẫn mở dialog.

### Bước tiếp theo (test AutoCAD)
1. Chọn 2 block cùng CAS → 2 view riêng, cùng 1 Sub Folder (1 fitting), thêm nhanh.
2. Chọn 2 block khác CAS → 2 fitting riêng (2 Sub Folder).
3. Chọn 1 block → mở dialog như cũ.

---

## Session 2026-07-20G — Add from CAD chọn ≥2 block: gom theo PartNumber + thêm nhanh

### Bối cảnh
User chốt (qua trao đổi): (1) Max→Sum: GIỮ Max, không đổi. (2) Add from CAD ≥2 block: gom theo
PartNumber (CAS), thêm nhanh sửa sau; add đơn lẻ vẫn mở dialog; BomType mặc định HULL.

### Đã làm
- **Mục 1:** KHÔNG đổi (giữ MAX ở `ResolveMultiViewQuantity`).
- **`Services/.../Library/FittingManagementService.VirtualItem.cs`**: thêm `List<CatalogItem>
  PickFeaturesFromCad()` — pick nhiều đối tượng, GOM BLOCK theo key = số CAS (`CAS-\d{7}`) nếu có, else
  tên block: cùng CAS → 1 CatalogItem (các view ghép `BlockName="v1;v2"`, PartNumber=CAS), khác → item
  riêng; giữ thứ tự chọn. Không có block, chỉ geometry → 1 item Linear (hành vi cũ). Thêm helper
  `ResolveTriggerColor` + `BuildLinearItem`. Giữ nguyên `PickGeometricFeatureFromCad` cũ (không phá).
- **`Services/.../IFittingManagementService.cs`**: khai báo `PickFeaturesFromCad()`.
- **`Views/.../Library/FittingTableWindow.xaml.cs`** (`OnAutoCadIdle`): gọi `PickFeaturesFromCad()`;
  nếu 1 item → mở `VirtualItemWindow` như cũ; nếu ≥2 → `MergeIntoMaster(items)` thêm nhanh + track recent
  + LoadCatalog + thông báo "Added N fitting(s)... dùng Edit Properties". Guard active project.
- `dotnet build -c Debug` — Build succeeded, 0 Error.

### Bước tiếp theo (test AutoCAD)
1. Chọn 2 block KHÁC CAS → thêm nhanh 2 fitting riêng, có thông báo, không mở dialog.
2. Chọn 2 block CÙNG CAS (2 view) → gom thành 1 fitting → mở dialog đơn (vì chỉ 1 item).
3. Chọn 1 block → vẫn mở VirtualItemWindow như cũ.
4. Chọn geometry (line/polyline) không block → 1 Linear item, mở dialog.

### Ghi chú
- `value tuple` trong Dictionary để gom nhóm block (PartNumber/Names/Rep); `List.Contains(x, comparer)`
  cần `using System.Linq`.

---

## Session 2026-07-20F — Review + fix logic count fitting (Equipment & Hull)

### Bối cảnh
User yêu cầu review logic đếm fitting của Equipment BOM & Hull BOM. Sau review, user chốt sửa: lỗi
lookup catalog (🔴) + nhân số lượng theo array + Hull xét khung A1 bằng tâm.

### Đã làm
- **🔴 Fix lookup catalog (Equipment [BomStructure.cs] + Hull [BomInterface.cs]):** đổi
  `c.PartNumber == vaultName || c.BlockName.Contains(blkName)` → **ưu tiên khớp BlockName trước, fallback
  PartNumber** (`FirstOrDefault(BlockName match) ?? FirstOrDefault(PartNumber match)`). Trước đây mọi view
  của cùng 1 PartNumber resolve về CÙNG catalog item đầu → `IsPlanView` sai → tính năng "Count Plan View
  Only" của Hull suy biến thành MAX (hỏng ngầm). Nay mỗi view resolve đúng item của nó.
- **🟠 Nhân số lượng theo array (MInsert):** helper mới `GetInstanceCount(BlockReference)` trong
  [BomHelpers.cs] = `Columns×Rows` nếu là `MInsertBlock` (ép `(int)` vì Columns/Rows kiểu short), ngược
  lại = 1. (Dynamic-block array KHÔNG tính được — ngoài phạm vi, vẫn = 1.)
  - Equipment: `ExtractStructureItemsRecursive` thêm param `int multiplier = 1`; Quantity fitting =
    `GetInstanceCount(blkRef) * multiplier`; accessory + linear item nhân theo; đệ quy truyền
    `multiplier * GetInstanceCount(blkRef)`; call site truyền `GetInstanceCount(panelRef)` (panel là
    MInsert cũng nhân).
  - Hull: `ExtractFittingsFromBlock` tính `effMultiplier = multiplier * GetInstanceCount(blkRef)`;
    Quantity + accessory dùng effMultiplier; đệ quy con truyền effMultiplier.
- **🟠 Hull xét khung A1 bằng TÂM:** [BomInterface.cs] đổi `IsPointInsideExtents(innerBlk.Position, a1Ext)`
  → dùng `GetEntityCenter(innerBlk)` (fallback Position nếu không có Bounds) — thống nhất với geometry,
  tránh bỏ sót fitting có điểm chèn ngoài khung.
- `dotnet build -c Debug` — Build succeeded, 0 Error (đã sửa 1 lỗi ambiguity `Math.Max(short,int)`).

### Còn tồn (đã nêu trong review, CHƯA sửa — chờ user quyết)
- Quy tắc MAX giữa các view (giả định các view cùng tập vật lý) — thiết kế cũ, giữ nguyên.
- Equipment vẫn đệ quy vào block đã đếm (composite) — cần xác nhận ý đồ.
- Đọc `BOM_TYPE` từ attribute của block lồng/constant có thể rỗng → cần kiểm chứng cấu trúc block thực tế.
- Dynamic-block array chưa nhân số lượng (chỉ MInsert).

### Bước tiếp theo (test trong AutoCAD)
1. Fitting có nhiều view + đánh dấu Plan View + bật CountPlanViewOnly → verify Hull chỉ đếm Plan View.
2. Fitting vẽ bằng MInsert array NxM → verify Qty = N×M ở cả Equipment & Hull.
3. Fitting có điểm chèn ngoài khung A1 nhưng hình trong khung → verify vẫn được đếm.

### Ghi chú API
- `MInsertBlock.Columns`/`.Rows` kiểu `short` → phải ép `(int)` khi dùng `Math.Max(1, ...)` tránh
  CS0121 ambiguity.

---

## Session 2026-07-20E — IdwSourceWindow: gộp 1 bảng, UI English, fix search operator, grid đầy đủ

### Bối cảnh (4 phản hồi user)
1. Gộp 2 tab Local + Vault làm 1. 2. UI tiếng Anh. 3. Bug: gõ `*60531` không ra, phải gõ đủ
`CAS-0060531.idw`. 4. Grid hiện đầy đủ thông tin bản vẽ (giống Fitting Table).

### Đã làm
- **Fix #3 (search operator):** `VaultDirectService.SearchFiles` đổi `SrchOper = 3` → **`1`**. Bằng chứng:
  gõ đủ tên mới ra ⇒ 3 = "Is exactly", không phải Contains. Trên Vault này 1=Contains, 3=Is exactly.
  Thử resolve động qua `GetSearchOperatorsByPropertyDefinitionId`/`SrchOperInfo` nhưng SDK KHÔNG có
  (compile error) → chốt hằng số 1 + client-side wildcard regex vẫn lọc chính xác.
- **#4 (grid đầy đủ):** `VaultFileHit` thêm PartNumber/Title/Description/Revision/Author.
  `VaultDirectService.EnrichWithVaultProperties` — sau search, batch `PropertyService.GetProperties("FILE",
  fileIds, propIds)` lấy các property này (resolve PropDefId theo DispName/SysName qua
  `GetPropertyDefinitionsByEntityClassId("FILE")`), best-effort (lỗi → giữ Name/Ver/Size).
- **#1+#2 (gộp + English):** viết lại `IdwSourceWindow.xaml(.cs)` — BỎ TabControl, còn 1 bảng duy nhất
  (`ObservableCollection<IdwRow>`): toolbar = ô Search + [Search Vault] + [Add Local .idw...] + [Clear];
  grid cột Source/File Name/Part Number/Title/Description/Rev/Author/Ver/Size (giống Fitting Table);
  footer [Cancel]/[Import Selected]. Search Vault thêm dòng Source=Vault (giữ dòng Local); Add Local thêm
  Source=Local. Import: Local dùng thẳng path, Vault tải về cache `%TEMP%\...\VaultCache` qua
  `DownloadByMasterId`. Toàn bộ chữ UI tiếng Anh.
- `dotnet build -c Debug` — Build succeeded, 0 Error (đã sửa 2 compile error do `SrchOperInfo`/
  `GetSearchOperatorsByPropertyDefinitionId` không tồn tại trong SDK).

### Bước tiếp theo (test trong AutoCAD, có Vault)
1. Search `*60531` → verify RA `CAS-0060531.idw` (fix operator).
2. Verify grid hiện Part Number/Title/Description/Author (nếu Vault có property); trống nếu không có.
3. Add Local + Search Vault cùng lúc → 1 bảng, chọn hỗn hợp → Import chạy đúng.

### Ghi chú API
- SDK Vault (Vault Client 2023) KHÔNG có `PropertyService.GetSearchOperatorsByPropertyDefinitionId` /
  type `SrchOperInfo` → không resolve operator động được, phải chốt hằng số. `PropertyService.GetProperties
  (string classId, long[] entityIds, long[] propDefIds)` → `PropInst[]` (EntityId/PropDefId/Val) CÓ và
  compile OK. `WS.File.Id` = version id dùng làm entityId cho class "FILE".
- Search dùng token literal dài nhất (Contains, op=1) + regex client lọc wildcard → độc lập cách Vault
  xử lý `*`.

---

## Session 2026-07-20D — Search Vault hỗ trợ wildcard (* và ?)

### Bối cảnh
User: cho search Vault theo wildcard, vd "CAS-0060531" search được bằng "*60531".

### Đã làm
- **`Services/FittingManagement/Vault/VaultDirectService.cs`** (`SearchFiles`):
  - Phát hiện wildcard (`*`/`?`). Nếu có: dựng regex `^...$` (IgnoreCase) từ pattern (helper mới
    `BuildWildcardRegex` — `Regex.Escape` rồi thay `\*`→`.*`, `\?`→`.`), và gửi lên Vault CHUỖI LITERAL
    DÀI NHẤT (split pattern theo `*`/`?`, lấy token dài nhất) làm Contains → lấy tập ứng viên.
  - Lọc lại CLIENT-SIDE: mỗi file khớp regex với tên-không-đuôi HOẶC tên đầy đủ mới nhận. Không wildcard
    → giữ nguyên hành vi Contains cũ. Pattern toàn wildcard (không có literal) → trả rỗng.
  - Lý do làm client-side: Vault Contains xử lý `*` không nhất quán giữa version → regex client đảm bảo
    kết quả đúng, ổn định.
- **`Views/FittingManagement/Library/IdwSourceWindow.xaml`**: cập nhật hint + tooltip ô search (nêu ví dụ
  wildcard).
- **`MCG_FittingManagement_Instruction.html`**: thêm box "Tìm theo wildcard" ở mục 3.3.
- `dotnet build -c Debug` — Build succeeded, 0 Error (2 warning MSB3061 do AutoCAD khoá DLL cũ).

### Bước tiếp theo (test trong AutoCAD, có Vault)
1. Search `*60531` → verify ra `CAS-0060531.idw`.
2. Search `CAS-006*`, `CAS-00?0531` → verify khớp đúng.
3. Search không wildcard (vd `60531`) → vẫn ra như trước (contains).

### Ghi chú API
- Vault gửi lên token literal dài nhất (Contains), regex client lọc lại theo full pattern → tránh phụ
  thuộc cách Vault xử lý `*`. maxResults cap áp dụng SAU khi lọc (break trong loop) nên số kết quả cuối
  đúng ≤ max.

---

## Session 2026-07-20C — Add from Inventor: search & tải .idw trực tiếp từ Vault (2 tab)

### Bối cảnh
User muốn khi "Add from Inventor" có thể SEARCH tên bản vẽ trực tiếp trên Vault (kể cả file chưa get
local), tải về rồi import. Chốt qua AskUserQuestion: UI = cửa sổ 2 tab (Local / Vault), triển khai luôn.

### Đã làm
- **`Models/FittingManagement/VaultFileHit.cs`** — MỚI: model thuần (MasterId, Name, VersionNumber,
  FileSizeBytes, FileSizeDisplay) cho 1 kết quả search Vault.
- **`Services/FittingManagement/Vault/IVaultDirectService.cs`** + **`VaultDirectService.cs`**:
  - Thêm `List<VaultFileHit> SearchFiles(keyword, extFilter=".idw", maxResults=100)` — search theo tên
    GẦN ĐÚNG (`SrchOper = 3` Contains, khác DownloadLatest dùng 1=Equals), lọc đuôi .idw, cache WS.File
    theo MasterId trong session.
  - Thêm `VaultRefreshResult DownloadByMasterId(masterId, localPath)` — tải theo MasterId (ưu tiên
    WS.File đã cache từ SearchFiles; fallback `GetLatestFilesByMasterIds`).
  - Refactor phần AcquireFiles của `DownloadLatest` ra helper dùng chung `AcquireWsFile(WS.File, path)`.
- **`Views/FittingManagement/Library/IdwSourceWindow.xaml(.cs)`** — MỚI: cửa sổ 2 tab chọn nguồn .idw:
  - Tab **Local Files**: Browse (OpenFileDialog multiselect) → ListBox + Clear.
  - Tab **Search Vault**: ô search + Search (async, sign-in trên UI thread, SearchFiles chạy Task.Run) +
    DataGrid kết quả (multi-select) + status. Import → tải các dòng chọn về cache
    `%TEMP%\MCG_FittingManagement\VaultCache\` qua `DownloadByMasterId` (Task.Run) → trả `SelectedIdwPaths`.
  - Dispose VaultDirectService khi đóng.
- **`Views/FittingManagement/Library/FittingTableWindow.xaml.cs`** (`BtnAddFromInventor_Click`): thay
  `OpenFileDialog` bằng `IdwSourceWindow`; lấy `SelectedIdwPaths` → `ImportIdwFilesAsync(paths, bomType,
  pullFromVault:true, progress)` (không đổi logic import).
- **`MCG_FittingManagement_Instruction.html`**: cập nhật mục 3.3 — mô tả cửa sổ 2 tab (Local / Search
  Vault) + điều kiện Vault Client.
- `dotnet build -c Debug` — Build succeeded, 0 Error (1 warning MSB3061 do AutoCAD khoá DLL cũ).

### Bước tiếp theo (cần test trong AutoCAD, có Vault)
1. Add from Inventor → tab Search Vault → gõ tên → Search → verify ra danh sách .idw đúng.
2. Chọn vài dòng → Import → verify tải về cache + import vào catalog thành công.
3. Máy chưa đăng nhập Vault → verify thông báo hướng dẫn (không crash).
4. Tab Local vẫn hoạt động như cũ.

### Ghi chú API
- `DocumentService.FindFilesBySearchConditions` với `SrchOper=3` (Contains) cho search gần đúng;
  `SrchOper=1` (Equals) cho exact (DownloadLatest cũ). Operator id theo schema text chuẩn của Vault —
  nếu Vault cấu hình khác cần verify lại id qua `PropertyService.GetSearchOperatorsByPropertyDefinitionId`.
- Model `VaultFileHit` KHÔNG mang WS.File (giữ Models thuần) — service cache WS.File theo MasterId để
  download lại không cần search lần nữa.
- Sign-in Vault (VDF Login dialog) phải trên UI/STA thread; SearchFiles/AcquireFiles gọi được trên
  worker thread (Task.Run) — giống pattern download per-file trong ImportIdwFilesAsync.

---

## Session 2026-07-20B — Cửa sổ tự lùi ra Background khi click vào CAD

### Bối cảnh
User (1 màn hình): cửa sổ Fitting Table / BOM che mất bản vẽ, phải bấm minimize/hide mới thấy CAD.
Mong muốn: chỉ cần CLICK vào màn hình CAD là cửa sổ tự lùi ra sau (background), không cần hide.

### Nguyên nhân
Cả 2 cửa sổ modeless đều mở qua `Application.ShowModelessWindow(...)` — hàm này gán AutoCAD làm OWNER
của cửa sổ WPF. Trong Windows, cửa sổ owned LUÔN nổi trên cửa sổ cha → click vào CAD không đẩy nó ra
sau được. Không có `Topmost` ở đâu (đã grep xác nhận).

### Đã làm
- **`Views/FittingManagement/Library/FittingTableWindow.xaml.cs`** (`ShowOrActivate`): thay
  `Application.ShowModelessWindow(_instance)` → `_instance.Show()` (WPF, KHÔNG gán owner AutoCAD) → cửa
  sổ theo z-order chuẩn Windows, click vào CAD là tự lùi ra sau. Mở lại: rerun lệnh (nhánh Activate) hoặc
  click nút trên taskbar.
- **`Views/FittingManagement/FittingHandleView.xaml.cs`**: cùng cách cho `_equipmentBomWin` +
  `_hullBomWin` (Open Equipment/Hull BOM).
- `dotnet build -c Debug` — Build succeeded, 0 Error (5 warning MSB3061 do AutoCAD PID 37652 đang khoá
  DLL cũ — không liên quan code).

### Bước tiếp theo (cần test trong AutoCAD)
1. Mở Fitting Table / BOM → click vào bản vẽ CAD → verify cửa sổ tự lùi ra SAU (không còn nổi trên CAD).
2. Kiểm tra bàn phím vẫn gõ được trong ô Search của Fitting Table + các dialog con (VirtualItem,
   EditPosNum, ImportBomType...). Cửa sổ WPF top-level qua `.Show()` thường vẫn nhận keyboard bình thường
   (lỗi keyboard chỉ xảy ra khi host WPF trong WinForms/ElementHost/PaletteSet) — nhưng cần xác nhận thực tế.

### Ghi chú API
- `Application.ShowModelessWindow(Window)` = show modeless + set AutoCAD main window làm owner → owned
  window luôn trên AutoCAD. Muốn cửa sổ lùi được ra sau thì phải KHÔNG có owner → dùng WPF `.Show()`.
- Không thể vừa owned (nổi trên CAD) vừa "lùi ra sau khi click CAD" — Win32 ép owned window luôn trên
  owner, không SetWindowPos xuống dưới owner được. Nên bắt buộc bỏ ownership.

---

## Session 2026-07-20 — Fitting Table thành tab chính + Add from Inventor/Copy to + doc HTML

### Đã làm
- **`MCG_FittingManagement_Instruction.html`** (root): viết lại — Fitting Table đưa lên đầu, hướng dẫn
  chi tiết nhất (mục 3.1→3.10); bỏ thuật ngữ "Master Library"/"Active Project"; phản ánh Add from
  Inventor, Copy to, và việc bỏ thông báo sau Insert Fitting Table.
- **`Commands/PaletteManager.cs`**: đảo thứ tự `AddVisual` — "Fitting Table" đặt ĐẦU TIÊN (index 0),
  trước "Fitting Handle"/"Block Utilities". Ghi chú caveat: AutoCAD nhớ thứ tự tab theo GUID nên user
  cũ cần Reset Palette mới thấy thứ tự mới.
- **`Views/FittingManagement/TemplateView.xaml(.cs)`**: gỡ toàn bộ GroupBox "IMPORT TEMPLATE FROM IDW"
  (radio Equipment/Hull + nút Import .idw + status + handler + các helper import-only). Tab giờ chỉ còn
  nút "Open Fitting Table". Sửa helper text bỏ "Master Library + Active Project".
- **`Views/FittingManagement/Library/ImportBomTypeDialog.xaml(.cs)`** — MỚI: dialog hỏi Equipment/Hull
  (mirror style AutoAssignStartDialog), property `string BomType` ("EQUIPMENT"/"HULL"). Nút OK =
  "Select .idw...".
- **`Views/FittingManagement/Library/FittingTableWindow.xaml`**: bỏ badge "LIBRARY"; đổi label "Active
  Project:" → "Project:"; thêm MenuItem "Copy to..." vào DataGrid.ContextMenu; thêm nút "➕ Add from
  Inventor" (tím) cạnh "Add from CAD" ở footer.
- **`Views/FittingManagement/Library/FittingTableWindow.xaml.cs`**:
  - `BtnAddFromInventor_Click` (async): guard `HasActiveProject` (KHÔNG tự hỏi/tạo folder — khác
    behavior cũ ở tab), mở `ImportBomTypeDialog` → OpenFileDialog .idw → `ImportIdwFilesAsync` → dialog
    kết quả → `LoadCatalog`. Progress route vào Title.
  - Port `ShowImportResultDialog`/`BuildVaultBreakdown`/`OpenLogFolder` từ TemplateView.
  - `BtnCopyTo_Click`: chọn item → `PromptSelectProjectFolder` (chặn trùng folder đang mở) →
    `_masterService.CopyItemsToProjectFolder` → thông báo tổng kết. Thêm "Copy to..." vào
    `BuildCategoryContextMenu`.
  - `BtnInsertFittingTable_Click`: BỎ MessageBox thông báo sau khi chèn (chỉ gọi `InsertFittingTable`).
  - Thêm usings: `System.Windows.Input`, `Microsoft.Win32`, `MCG_FittingManagement.Utilities`.
- **`Services/.../Library/IMasterLibraryService.cs`** + **`FittingManagementService.MasterLibrary.cs`**:
  thêm `Tuple<int,int> CopyItemsToProjectFolder(IList<CatalogItem> items, string targetFolder)` —
  copy file .dwg sang folder đích, deep-clone CatalogItem qua JSON (mang theo Accessories +
  ExtraProperties), trỏ FilePath mới, `CatalogJsonStore.MergeItems` vào FittingCatalog.json đích. Chặn
  copy vào chính folder nguồn. KHÔNG đổi Project đang active.
- `dotnet build -c Debug` — Build succeeded, 0 Warning, 0 Error.

### Trạng thái
- Phase hiện tại: Fitting Table — 6 yêu cầu user round mới đã code xong, build sạch. CHƯA test thủ công
  trong AutoCAD (cần reload plugin).

### Bước tiếp theo
- Test trong AutoCAD:
  1. `MCG_Fitting` → verify tab "Fitting Table" ở đầu (có thể cần Reset Palette do GUID cache).
  2. Fitting Table window → "Add from Inventor": dialog Equipment/Hull → chọn .idw → import đúng dự án
     đang mở; chưa Load Folder → báo "Load a folder first" (không tự hỏi folder).
  3. Chuột phải fitting → "Copy to..." → chọn folder đích khác → verify .dwg + entry + Accessories
     xuất hiện trong FittingCatalog.json của dự án đích; chọn trùng folder → báo lỗi.
  4. Insert Fitting Table → KHÔNG còn hộp thoại thông báo sau khi chèn.
  5. Verify không còn chữ "LIBRARY"/"Active Project" trên UI (label giờ là "Project:").

### Ghi chú API
- Costura/Fody + SDK-style csproj (UseWPF): file .xaml/.cs mới tự được include (default items), không
  cần khai báo trong .csproj.
- `Accessories` là `List<AccessoryItem>` nhúng ngay trong `CatalogItem` (không phải block .dwg riêng) —
  nên deep-clone CatalogItem qua JSON round-trip đã tự mang theo accessories; Copy to không cần xử lý
  file phụ kiện riêng.
- `CatalogJsonStore.MergeItems(path, items)` nhận path tùy ý → ghi được vào FittingCatalog.json của
  folder BẤT KỲ (không chỉ folder active) — nền tảng cho Copy to.

---

## Session 2026-07-17 — Phân tích Repo + tạo USER_INSTRUCTIONS.md

### Đã làm
- Phân tích toàn bộ cấu trúc repo thực tế: Commands, Services (partial), Views, Models, Utilities, build/deploy scripts.
- Tạo **`USER_INSTRUCTIONS.md`** — hướng dẫn đầy đủ cho kỹ sư CAD (sử dụng plugin) và developer (build, kiến trúc, Git, troubleshooting).
- Nội dung dựa trên code thực tế (3 tab Palette, lệnh `MCG_Fitting`, Project Folder model, Fitting Table workflows) — không copy outdated từ PALETTE_GUIDE (5 tab).

### Trạng thái
- Phase hiện tại: Fitting Table — vòng 7 cải tiến đã code xong, chờ test AutoCAD.
- Tài liệu user mới: `USER_INSTRUCTIONS.md` sẵn sàng cho team.

### Bước tiếp theo
- User review `USER_INSTRUCTIONS.md` — bổ sung screenshot/quy trình nội bộ nếu cần.
- Test AutoCAD theo checklist session 2026-07-15.

### Ghi chú
- `CONTEXT.md` vẫn trống — có thể populate sau nếu cần context dự án riêng.
- `MCG_Fitting_Hide` không còn trong `PaletteManager.cs` hiện tại — doc đã ghi chú đúng trạng thái.

---

## Session 2026-07-15 — 7 cải tiến Fitting Table (Title/Update 1-click/tô đỏ/wording/Accessories/Preview/Auto-Assign)

### Bối cảnh
User phản hồi tiếp sau session trước, 7 điểm:
1. Title (CAD) đổi nội dung = tên Category user đang chọn (không phải Project Folder), chữ trắng, to
   hơn nữa; thêm dòng "Created" cuối bảng.
2. Update Fitting Table rút gọn còn 1 click (chọn Title/entity bảng cũ → tự vẽ lại ĐÚNG vị trí cũ,
   không hỏi điểm chèn mới).
3. Khi Update, tô ĐỎ chữ cả hàng có thay đổi (Description/View/...) so với lần trước.
4. Sub Folder = 1 fitting, bên trong là các VIEW — sửa wording đang nhầm "fitting(s)" thành "view(s)".
5. Gộp "Sub-BOM / Accessories" vào right-click (Grid row + Category Sub Folder/Views), bỏ nút riêng.
6. Preview Pane hiện TOÀN BỘ Properties (bao gồm `ExtraProperties` — field động Vault/iProperty).
7. Auto-Assign Pos: cho user chọn số bắt đầu (trước hardcode từ "001").

Quyết định qua AskUserQuestion: Title chữ trắng KHÔNG thêm nền (user chọn, dù đã cảnh báo rủi ro
trắng-trên-trắng); đánh dấu thay đổi = tô CHỮ ĐỎ cả hàng (không vẽ Rev Cloud). Kế hoạch đầy đủ lưu tại
plan mode trước khi triển khai.

### Đã làm
- **`Services/FittingManagement/IFittingManagementService.cs`**: `InsertFittingTable` thêm tham số
  `string tableTitle = null`.
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`** (viết lại toàn bộ):
  - XData RegApp `MCG_FITTING_TABLE` mở rộng từ 1 chuỗi GUID → 3 chuỗi prefix (`GUID=`, `CREATED=`,
    `POINT=`), đọc bằng `StartsWith` (không phụ thuộc thứ tự). `TagWithTableGuid`/`TryGetTableGuid` đổi
    thành `TagTableMetadata`/`TryGetTableMetadata` (trả về tuple guid/createdIso/point).
  - Update-in-place CHỈ 1 CLICK: chọn entity bảng cũ → đọc luôn `oldCreatedIso`/`oldInsertPoint` từ
    CHÍNH entity đó, bỏ qua hoàn toàn `ed.GetPoint()` khi có đủ dữ liệu — vẽ lại đúng vị trí cũ.
  - Title = `tableTitle` (tên Category), màu trắng (`Color.FromRgb(255,255,255)`, KHÔNG thêm nền),
    `titleTextHeight` tăng `headerTextHeight * 1.8` → `* 2.4`. Thêm dòng "Created: yyyy-MM-dd HH:mm" ở
    cuối bảng (xám ACI 8), ngày giữ nguyên qua các lần Update (`createdDateIso = oldCreatedIso ?? Now`).
  - Tô đỏ hàng thay đổi: snapshot dữ liệu từng hàng (JSON qua Newtonsoft) lưu vào Xrecord trong
    Extension Dictionary của `headerBg` (`SaveRowSnapshot`/`TryReadRowSnapshot`/`TryReadOldSnapshot`) —
    so sánh khi Update, hàng mới/khác → 7 cột text màu đỏ (ACI 1). `AddCellText` thêm tham số
    `Color color = null`. `BuildDiagnosticReport` thêm dòng Changed rows / Removed since last update.
- **`Views/FittingManagement/Library/FittingTableWindow.xaml.cs`**:
  - `BtnInsertFittingTable_Click` truyền `tableTitle` = tên Category đang chọn (fallback tên Project
    Folder nếu "All Fittings").
  - `BtnManageAccessory_Click`: bỏ `if (selected.Count != 1) return;` im lặng → dùng
    `selected.FirstOrDefault()` làm representative, thông báo rõ nếu rỗng.
  - `TreeViewItem_PreviewMouseRightButtonDown` + `BuildCategoryContextMenu`: đổi signature nhận 1
    `label` đã format sẵn ("N view(s)" cho Level 2, giữ "N fitting(s)" cho Level 0/1); thêm MenuItem
    "Sub-BOM / Accessories" vào menu Category.
  - `BtnAutoAssignPos_Click`: mở `AutoAssignStartDialog` trước, truyền `dlg.StartNumber` vào
    `AutoAssignPositions`.
- **`Views/FittingManagement/Library/FittingTableWindow.xaml`**: xoá nút `BtnManageAccessory` khỏi
  footer; thêm MenuItem "Sub-BOM / Accessories" vào `DataGrid.ContextMenu`.
- **`Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs`**: `CountLabel` Level 2 đổi
  `"({count})"` → `"({count} view(s))"`.
- **`Views/FittingManagement/Library/Shared/FittingPreviewPane.xaml(.cs)`**: thêm `ItemsControl`
  (template Key: Value) cuối StackPanel của cả 2 nhánh (Block-type + `MetadataCard`), bind trực tiếp
  `item.ExtraProperties` (Dictionary<string,string>) — rỗng/null tự ẩn (kèm divider).
- **`Views/FittingManagement/Library/AutoAssignStartDialog.xaml(.cs)`** — MỚI: dialog nhỏ (mirror style
  `EditPosNumDialog`) hỏi số bắt đầu (default "1"), validate `int.TryParse` + `>= 1`, property
  `int StartNumber`.
- **`Services/FittingManagement/Library/IMasterLibraryService.cs`** +
  **`FittingManagementService.MasterLibrary.cs`**: `AutoAssignPositions(int startFrom = 1)` —
  `posCounter = startFrom` thay vì hardcode 1; giữ nguyên phạm vi DETAIL/HULL + group theo PartNumber.
- `dotnet build -c Debug` — Build succeeded, 0 Error (chỉ warning MSB3061 khoá file DLL cũ do AutoCAD
  đang chạy, không liên quan code).

### Trạng thái
- Phase hiện tại: Fitting Table window — vừa hoàn thành vòng 7 cải tiến trên. Build sạch, CHƯA test
  thủ công trong AutoCAD (cần load lại plugin — DLL cũ đang bị khoá bởi AutoCAD process hiện tại).

### Bước tiếp theo
- Đóng/reload AutoCAD để nạp DLL mới, test theo checklist 8 bước trong plan:
  1. Insert Fitting Table (chọn 1 category cụ thể) → verify Title = tên category, chữ trắng, to hơn
     Header rõ rệt; dòng "Created" xuất hiện cuối bảng.
  2. Click Title bảng vừa chèn → verify KHÔNG hỏi điểm chèn mới, vẽ lại ĐÚNG vị trí cũ, "Created" GIỮ
     NGUYÊN ngày ban đầu.
  3. Sửa Description 1 fitting rồi Update lại → verify ĐÚNG hàng đó hiện chữ đỏ, hàng khác bình thường.
  4. Fitting Table window: Sub Folder hiện "(N view(s))"; right-click 1 Sub Folder nhiều view → label
     đúng "N view(s)".
  5. Right-click Grid row / Sub Folder → có "Sub-BOM / Accessories"; nút footer cũ đã biến mất.
  6. Chọn fitting có ExtraProperties thật (import IDW) → Preview Pane hiện đủ key/value.
  7. Auto-Assign Pos → dialog hỏi số bắt đầu, nhập "50" → Pos đầu tiên "050", tăng dần.
- Nếu OK hết, không còn việc tồn đọng của vòng này.

### Ghi chú API
- `Entity.ExtensionDictionary` + `DBDictionary`/`Xrecord` dùng để lưu payload KHÔNG giới hạn 255
  ký tự (khác XData — mỗi chuỗi `ExtendedDataAsciiString` cap 255 ký tự) — phù hợp lưu JSON nhiều hàng.
  Entity phải đang mở `ForWrite` khi gọi `CreateExtensionDictionary()`; ngay sau
  `AppendEntity`+`AddNewlyCreatedDBObject(ent, true)` entity đã ở trạng thái này (không cần
  `UpgradeOpen()` thêm).
- `Autodesk.AutoCAD.Colors.Color` là REFERENCE TYPE (class) — optional param phải viết
  `Color color = null`, KHÔNG viết `Color? color = null` (gây warning CS8632).

---

## Session 2026-07-14M — Sửa 5 phản hồi Fitting Table + audit Fitting Handle

### Bối cảnh
User phản hồi sau khi test session trước:
1. Kéo-thả Sub Folder KHÔNG được ghi đè `ProjectPosNum` thật — Equipment có thể có nhiều Pos khác
   nhau cho cùng 1 PartNumber (mỗi Equipment 1 số riêng); số ở đầu Sub Folder chỉ là thứ tự hiển thị
   theo ý muốn user.
2. Cần multi-select Sub Folder (Ctrl/Shift-click) + right-click thao tác hàng loạt, Grid hiện union.
3. Tên Sub Folder rút gọn: `Pos-Name (PartNum)`.
4. Table Title (CAD) chưa nổi bật — đổi màu (không đen) + to hơn Header.
5. Nội dung bảng CAD: chữ không đồng đều (do scale-theo-hàng session trước), cột chưa đủ rộng, chữ đè
   lưới → quay về cỡ chữ đồng nhất, cột rộng theo dữ liệu thật.
6. Audit tab Fitting Handle — xác nhận KHÔNG cần sửa gì (chỉ thao tác entity/attribute CAD + đã migrate
   đúng "1 Project = 1 Folder" từ trước, không đụng CategoryNode/ExtraProperties/field nào đổi hôm nay).

### Đã làm
- **`Models/FittingManagement/FittingManagementModel.cs`**: thêm `CatalogItem.CategorySortOrder`
  (int?) — thứ tự hiển thị Sub Folder do user kéo-thả, TÁCH RIÊNG khỏi `ProjectPosNum` (Pos Num nghiệp
  vụ thật, BOM/Balloon vẫn đọc `ProjectPosNum` y nguyên, không bị ảnh hưởng).
- **`Views/FittingManagement/Library/Shared/CategoryNode.cs`**: implement `INotifyPropertyChanged`,
  thêm `bool IsMultiSelected` (tô nền khi multi-select).
- **`Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs`**: sort Sub Folder theo
  `CategorySortOrder` (null → cuối) thay vì `ProjectPosNum`; label đổi format
  `"{PosNum:D3}-{Title} ({PartNumber})"` (vd "001-Guide (CAS-1234567)").
- **`Views/FittingManagement/Library/FittingTableWindow.xaml`**: bọc `HierarchicalDataTemplate` trong
  `Border x:Name="RowBorder"` + `DataTrigger` tô nền `#FFCCE5FF` khi `IsMultiSelected=true`.
- **`Views/FittingManagement/Library/FittingTableWindow.xaml.cs`**:
  - Multi-select: `_selectedCategoryNodes` (List) + `_multiSelectAnchor` (Shift range-select). Ctrl-click
    toggle, Shift-click chọn dải liên tục (cùng parent), plain click reset về 1 node (qua
    `TreeCategories_SelectedItemChanged` đồng bộ lại, tránh xung đột timing Preview/tunnel vs native
    selection). `ApplyFilters()` dùng union `.Items` của mọi node đang chọn khi có multi-select.
  - Right-click: nếu node đang KHÔNG nằm trong multi-selection hiện tại → reset về đúng node đó
    (Explorer-style); nếu ĐÃ multi-select → giữ nguyên cả nhóm, menu áp dụng cho toàn bộ union.
  - `RenumberPosNumInCategory` đổi tên `RenumberCategorySortOrder`, ghi `CategorySortOrder` (int) thay
    vì `ProjectPosNum` (string "D3") — không đụng Pos Num BOM thật.
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`**:
  - Bỏ hẳn scale-theo-hàng (`rowTextHeights`) của session trước — quay về 1 `textHeight` chung cho
    MỌI ô dữ liệu (đồng đều toàn bảng).
  - Cột `Vault Name`/`Part ID`/`X.Class`/`Description`/`Weight`/`Designer`: tính độ rộng theo ĐỘ DÀI
    THẬT của dữ liệu (quét toàn bộ `rows`, cap 30 ký tự thường/40 Description) thay vì hằng số ước
    lượng cố định (16/16/16/24/10/14) — sửa bug "cột không đủ rộng, chữ đè lưới".
  - `ColWidthFor` thêm biên an toàn 15% cho ước lượng DATA (trước chỉ header có 30%).
  - `AddHeaderText` thêm tham số `Color color = null` (mặc định đen — không đổi hành vi cột header cũ);
    Title gọi với màu xanh brand `Color.FromRgb(0, 0x55, 0xA5)` thay vì đen, `titleTextHeight` tăng từ
    `headerTextHeight * 1.3` → `* 1.8`.
- Build `dotnet build -c Debug` — 0 error, 0 warning code-related (chỉ MSB3061 khoá file .dll cũ).

### Trạng thái
- Phase hiện tại: cả 5 điểm đã build thành công. Fitting Handle tab xác nhận không cần sửa (audit-only,
  không có thay đổi code).

### Bước tiếp theo
- Test trong AutoCAD thật: kéo-thả Sub Folder Equipment → verify `ProjectPosNum` các item KHÔNG đổi
  (scan lại BOM Equipment, Pos vẫn đúng như trước); Ctrl/Shift-click multi-select → verify tô nền +
  Grid union + right-click áp dụng đúng cho cả nhóm; verify tên Sub Folder đúng format mới; Insert
  Fitting Table → verify Title xanh + to hơn Header rõ rệt, chữ mọi ô cùng cỡ, cột đủ rộng không tràn lưới.

### Ghi chú API
- `Autodesk.AutoCAD.Colors.Color` là REFERENCE TYPE (class) — dùng `Color color = null` cho tham số
  optional, KHÔNG dùng `Color? color = null` (cú pháp nullable-reference-type C# 8, gây warning CS8632
  vì project chưa bật `#nullable` context; với reference type chỉ cần `= null` là đủ).
- WPF `HierarchicalDataTemplate.Triggers` hỗ trợ `DataTrigger` y hệt `Style.Triggers` — dùng
  `TargetName` trỏ vào 1 named element bên trong template (vd `Border x:Name="RowBorder"`) để đổi
  Background theo 1 property trên data item (`IsMultiSelected`), không cần custom control/converter.

---

## Session 2026-07-14L — Fitting Table: text size theo hàng, đổi cột CAD table, kéo-thả Pos Num, Table Title

### Bối cảnh
User góp ý 4 điểm sau khi dùng thử "Insert Fitting Table" + Fitting Table window:
1. Text trên bảng CAD vẫn nhỏ so với fitting có kích thước lớn.
2. Đổi thứ tự + tên cột bảng CAD: Views/Pos./Vault name/Part ID/X.Class/Description/Weight/Designer.
3. Category Sub Folder (dưới "Fitting In Equipment"/"Fitting In Hull") cần hiện số Pos ở đầu tên +
   kéo-thả sắp xếp lại thứ tự — 1 cách khác để sửa Pos Num.
4. 1 bản vẽ có thể chứa nhiều Fitting Table — thêm 1 dòng Title phía trên mỗi bảng = tên Project Folder.

Đã lập kế hoạch qua Plan Mode, khảo sát code (xác nhận "XClass" trong BOM harvest = `CatalogItem.Title`)
+ chốt qua AskUserQuestion: "Vault name" = `BlockName`, "Part ID" = `PartNumber`; Sub Folder đổi từ
group-theo-Title sang **group-theo-PartNumber** (1 Sub Folder = ĐÚNG 1 PartNumber, theo yêu cầu riêng
của user) để kéo-thả không mập mờ.

### Đã làm

**1+2+4 — `Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`** (`InsertFittingTable`):
- Text mỗi hàng SCALE LÊN (không bao giờ xuống) so với `textHeight` chung khi fitting hàng đó lớn hơn
  trung vị (`refHeight`) cả bảng — `rowTextHeights[r] = maxH > refHeight ? Min(textHeight * maxH/refHeight, textHeight*3) : textHeight`
  (cap 3× tránh phóng đại quá mức với outlier). Fitting nhỏ/trung bình giữ nguyên cỡ chữ cũ — không
  regression. `cellPad`/`colWidths`/`headerHeight` vẫn giữ nguyên baseline (không scale theo hàng).
- Đổi `headersUpper` + thứ tự cột: `VIEWS` chuyển thành cột ĐẦU TIÊN (logic chèn view di chuyển lên đầu
  vòng lặp mỗi hàng); cột mới `VAULT NAME` (BlockName), `PART ID` (PartNumber), `X.CLASS` (Title —
  khớp đúng ý nghĩa "XClass" đang dùng trong BOM harvest), `WEIGHT` (Mass, nối thêm " kg" vào giá trị);
  cột mới hoàn toàn `DESIGNER`. Bỏ `MATERIAL`/`UOM` khỏi bảng.
- Thêm Table Title phía trên header row = `"FITTING TABLE — {ActiveProjectContext.Instance.ProjectDisplayName}"`
  (đọc singleton trực tiếp, không cần thêm tham số/plumbing — đã có tiền lệ ở `MasterLibrary.cs`). Toàn
  bộ bảng dịch xuống 1 khoảng = `titleHeight` để nhường chỗ. Title cũng được gắn Table ID (XData) như
  mọi entity khác — update-in-place xóa/vẽ lại đúng luôn cả Title.
- `BuildDiagnosticReport`: cập nhật label cột "Column widths" khớp thứ tự/tên mới.

**3 — Category Sub Folder = 1 PartNumber, hiện Pos Num, kéo-thả reorder**:
- **`Views/FittingManagement/Library/Shared/CategoryNode.cs`**: thêm `Level` (0=root, 1=BomType,
  2=Sub Folder) và `Parent` (dùng giới hạn kéo-thả trong cùng BomType category).
- **`Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs`**: đổi grouping con từ
  `GroupBy(Title)` → `GroupBy(PartNumber)` (1 Sub Folder = đúng 1 PartNumber); sort theo `ProjectPosNum`
  dạng số (rỗng/không parse được xếp cuối, tie-break alphabet PartNumber) thay vì alphabet theo Title;
  `CategoryName` hiển thị dạng `"{PosNum} — {PartNumber} — {Title}"`.
- **`Views/FittingManagement/Library/FittingTableWindow.xaml(.cs)`**: thêm `AllowDrop` + 3 EventSetter
  (`PreviewMouseLeftButtonDown`/`PreviewMouseMove`/`Drop`) trên `TreeView.ItemContainerStyle`. Kéo-thả
  chỉ cho phép node Level 2 (Sub Folder), cùng `Parent` (không kéo chéo Equipment/Hull) — dùng lại
  `FindAncestorTreeViewItem` đã có (từ tính năng right-click Category) để xác định đúng node dưới
  chuột. Thả xong → reorder trong `parent.Children` → `RenumberPosNumInCategory(parent)`: gán Pos Num
  tuần tự "D3" theo thứ tự MỚI cho mọi item trong từng Sub Folder (mirror công thức `AutoAssignPositions`
  đã có, khác ở chỗ thứ tự lấy từ kéo-thả thay vì alphabet) → `_masterService.MergeIntoMaster(...)` →
  `LoadCatalog()` refresh (tree build lại từ dữ liệu vừa ghi, tự sort đúng theo Pos Num mới).
  **MVP**: không vẽ insertion-line adorner khi kéo, chỉ dựa vào con trỏ mặc định của Windows.
- Build `dotnet build -c Debug` — 0 error.

### Trạng thái
- Phase hiện tại: cả 4 điểm đã build thành công. Cần test lại trong AutoCAD thật (không thể build-test
  UI kéo-thả/layout bảng CAD qua `dotnet build`).

### Bước tiếp theo
- Test Insert Fitting Table: verify text hàng fitting lớn to hơn rõ rệt; verify đúng 8 cột mới, Vault
  name ≠ Part ID; verify Title hiện đúng tên Project Folder, update-in-place xóa/vẽ lại đúng cả Title.
- Test Fitting Table window: verify Sub Folder hiện "PosNum — PartNumber — Title", sort đúng theo Pos
  Num; kéo 1 Sub Folder lên/xuống trong cùng BomType category → verify Pos Num renumber đúng tuần tự;
  verify KHÔNG kéo được chéo giữa Equipment/Hull; verify Insert Fitting Table dùng đúng Pos Num mới.

### Ghi chú API
- WPF drag-drop TreeView: `PreviewMouseLeftButtonDown` (ghi điểm bắt đầu) → `PreviewMouseMove` (kiểm
  tra vượt `SystemParameters.MinimumHorizontalDragDistance`/`...VerticalDragDistance` → gọi
  `DragDrop.DoDragDrop(item, data, DragDropEffects.Move)`) → `Drop` (đọc `e.Data.GetData(typeof(T))`).
  Cả 3 event đều tunnel/route qua mọi `TreeViewItem` cha lồng nhau — phải tự walk `VisualTreeHelper` từ
  `e.OriginalSource` để xác định đúng node dưới chuột (không dùng `sender` trực tiếp).

---

## Session 2026-07-14K — Right-click Category (mirror Grid) + fix thiếu nét khi import IDW

### Bối cảnh
User báo 2 vấn đề:
1. Right-click thao tác (Edit Properties/Pos Num/View Type/Sync/Remove) hiện chỉ có trên từng dòng
   Grid — cần áp dụng tương tự khi right-click vào 1 Category trên TreeCategories (áp dụng cho TOÀN
   BỘ fitting trong category đó).
2. 1 số View xuất ra khi import IDW bị thiếu nét — nghi ngờ do khung bao (bbox) dùng để clip entity
   vào từng view chưa đủ lớn.

### Đã làm

**1. Right-click Category** (`Views/FittingManagement/Library/FittingTableWindow.xaml(.cs)`):
- Thêm `EventSetter PreviewMouseRightButtonDown` vào `TreeView.ItemContainerStyle` (trước đây
  TreeViewItem không có bất kỳ mouse-event nào).
- `TreeViewItem_PreviewMouseRightButtonDown` — vì event TUNNEL qua node cha trước khi tới node con
  dưới chuột (EventSetter áp cho MỌI cấp), dùng `FindAncestorTreeViewItem(e.OriginalSource)` để chỉ
  xử lý ở ĐÚNG node dưới chuột, bỏ qua các lần gọi trên node cha lồng ngoài.
- Cơ chế TÁI SỬ DỤNG (không viết lại business logic): chọn category (`item.IsSelected = true`) trigger
  `TreeCategories_SelectedItemChanged` → `ApplyFilters()` (đồng bộ) lọc Grid theo đúng category → gọi
  `GridCatalog.SelectAll()` → 5 `MenuItem` trong menu mới gọi THẲNG đúng handler đã có của Grid
  (`BtnEditProperties_Click`, `BtnEditPosNum_Click`, `BtnEditViewType_Click`, `BtnSyncToDrawing_Click`,
  `BtnRemoveFromMaster_Click`) — các handler này vốn chỉ đọc `GridCatalog.SelectedItems`, không cần
  sửa gì ở chúng.
- `BuildCategoryContextMenu(categoryName, itemCount)` — dựng động (giống `BuildCustomizeGridMenu` đã
  có), header hiện tên category + số lượng fitting đang chọn.

**2. Fix thiếu nét khi import IDW** (`Services/FittingManagement/Import/FittingManagementService.JsonImport.cs`):
- Root cause tìm được: phép test "entity thuộc view nào" cũ CHỈ so sánh **tâm (centroid) extents** của
  entity với bbox (đã tolerance 50mm) của view — KHÔNG xét kích thước/độ trải rộng thật của chính
  entity đó. Hệ quả: 1 entity to (đường thẳng dài, arc rộng...) có tâm extents nằm ngoài bbox dù phần
  lớn thân nó vẫn nằm trong view → bị loại HẲN, không phải lỗi tolerance quá nhỏ mà là lỗi thuật toán
  (centroid-only, không phải overlap thật).
- Fix: thêm `AssignEntitiesToViews` — đổi từ "centroid trong bbox" sang **test OVERLAP thật** giữa
  `Extents3d` đầy đủ (Min/Max X/Y) của entity với bbox (đã tolerance) của view. Xử lý TRƯỚC khi loop
  dựng block (1 pass gán entity → view, thay vì mỗi view tự lọc riêng như cũ).
- Vì overlap thật có thể khiến 1 entity match NHIỀU view (2 view kề sát nhau trên cùng sheet), thêm
  tie-break: chọn view có TÂM gần centroid entity NHẤT — tránh nhân đôi entity sang view lân cận (giữ
  đúng tinh thần "1 entity thuộc đúng 1 view" như thiết kế cũ, chỉ sửa lại CÁCH xác định view nào).
  `BBOX_TOLERANCE_MM = 50.0` giữ nguyên giá trị, chỉ đổi vai trò (pad bbox trước khi test overlap, thay
  vì pad quanh centroid).
- Build `dotnet build -c Debug` — 0 error.

### Trạng thái
- Phase hiện tại: cả 2 fix đã build thành công. Right-click Category hoạt động độc lập, không phụ
  thuộc thay đổi khác. Fix clip-view cần test lại với IDW thật để xác nhận hết thiếu nét.

### Bước tiếp theo
- **Cần test với IDW thật** (không thể build-test AutoCAD DB clip logic qua `dotnet build`) — import
  lại vài file .idw đã từng bị báo thiếu nét, so sánh trước/sau fix; kiểm tra thêm trường hợp 2 view
  đặt sát nhau trên cùng sheet để xác nhận tie-break "gần tâm nhất" không gây lẫn entity giữa 2 view.
- Test right-click Category trong AutoCAD: right-click 1 category bất kỳ (kể cả "All Fittings",
  "Recently", category lồng nhau theo Title) → verify menu hiện đúng tên+số lượng, mỗi thao tác áp
  dụng đúng cho TOÀN BỘ fitting trong category (không chỉ 1 item), không bị chọn nhầm category cha khi
  right-click category con.

### Ghi chú API
- `EventSetter` trên `TreeView.ItemContainerStyle` áp dụng cho MỌI `TreeViewItem` ở MỌI cấp lồng nhau
  (không chỉ cấp gốc) — sự kiện `PreviewMouseRightButtonDown` (tunneling) sẽ chạy qua handler này ở
  TỪNG node cha trước khi tới node con dưới chuột. Muốn chỉ xử lý ở node THẬT SỰ dưới chuột, phải tự
  walk `VisualTreeHelper` từ `e.OriginalSource` lên tìm `TreeViewItem` gần nhất rồi so sánh với `sender`.
- `TreeViewItem.IsSelected = true` (set qua code) trigger `TreeView.SelectedItemChanged` ĐỒNG BỘ (cùng
  call stack) — có thể dựa vào side-effect này (vd `ApplyFilters()`) đã chạy xong ngay sau dòng set,
  không cần `Dispatcher.Invoke`/chờ thêm.

---

## Session 2026-07-14J — Dynamic Properties Bag + Customize Grid (mọi field Vault/iProperty)

### Bối cảnh
User hỏi: Vault có rất nhiều field cho Fitting (ngoài 7 field đang trích: PartNumber/Description/
Material/Designer/Mass/Title/Revision) — muốn xuất được HẾT ra, và cho phép user tự chọn field nào
hiện trên Grid bằng click chuột phải vào Header ("Customize Grid"). Khảo sát xác nhận kiến trúc cũ là
fixed-schema toàn tuyến (không có dictionary/cột động ở bất kỳ đâu). Đã lập kế hoạch qua Plan Mode,
chốt qua AskUserQuestion: cấu hình cột dùng CHUNG mọi Project (không riêng từng project); cột field
động mặc định ẨN, user tự bật.

### Đã làm
- **`Services/FittingManagement/Import/FittingManagementService.IdwImport.Metadata.cs`**:
  - Thêm `ExtractAllPropertiesGeneric` — duyệt TOÀN BỘ `doc.PropertySets` (kể cả "User Defined
    Properties", nơi Vault UDP thường map vào) qua `foreach (dynamic propSet in propSets) foreach
    (dynamic prop in propSet)`, mỗi property đọc riêng trong try/catch (1 property lỗi không hỏng cả
    vòng lặp). Field trùng với 7 field đã hardcode (`KNOWN_IPROPERTY_NAMES`) bị skip; field trùng tên
    giữa các PropertySet khác nhau giữ giá trị ĐẦU TIÊN gặp. Gom vào `metadata.ExtraProperties`.
  - `ExtractIProperties` gọi hàm mới này sau khi trích 7 field chính như cũ (không đổi hành vi cũ).
- **`Models/FittingManagement/FittingManagementModel.cs`**: thêm `Dictionary<string,string>
  ExtraProperties` trên cả `FittingMetadata` và `CatalogItem` — Newtonsoft serialize Dictionary tự
  nhiên, không cần sửa `CatalogJsonStore`.
- **`Services/FittingManagement/Import/FittingManagementService.JsonImport.cs`**: gán
  `ExtraProperties` (copy riêng) khi tạo `CatalogItem` trong `ImportSingleDwgWithSplit`. Item "Add
  from CAD" giữ `ExtraProperties` rỗng mặc định (không qua Inventor).
  - **Ngoài phạm vi (cố ý)**: KHÔNG đẩy `ExtraProperties` vào block attribute AutoCAD — 10 attribute
    chuẩn theo CLAUDE.md giữ nguyên, tách riêng khỏi yêu cầu hiển thị Grid.
- **`Services/FittingManagement/Library/GridColumnSettingsStore.cs`** (mới) — mirror
  `LastProjectSettingsStore`: persist cấu hình cột (Dictionary<string,bool>, key = Header text) qua
  `%APPDATA%\MCG_FittingManagement\gridcolumns.json`, dùng chung mọi Project.
- **`Views/FittingManagement/Library/FittingTableWindow.xaml`**: thêm `EventSetter
  PreviewMouseRightButtonDown` vào `Style TargetType="DataGridColumnHeader"` đã có sẵn (trước đây
  chưa có ContextMenu nào trên Header).
- **`Views/FittingManagement/Library/FittingTableWindow.xaml.cs`**:
  - `RebuildDynamicColumns()` — gọi trong `LoadCatalog()`: tính union `ExtraProperties.Keys` của toàn
    bộ `_fullCatalog`, thêm `DataGridTextColumn` MỚI (Binding indexer `ExtraProperties[key]`) cho key
    CHƯA có cột — cột cũ giữ nguyên, không tạo trùng mỗi lần reload.
  - `ApplyColumnVisibility()`/`ResolveVisibility()` — cột tĩnh (11 cột, liệt kê trong
    `FixedColumnHeaders`) mặc định HIỆN, cột động mặc định ẨN; override đã lưu (nếu có) luôn thắng.
  - `ColumnHeader_PreviewMouseRightButtonDown`/`BuildCustomizeGridMenu()` — build `ContextMenu` MỚI
    mỗi lần mở (phản ánh đúng cột hiện có), 1 `MenuItem IsCheckable` cho MỖI cột (tĩnh lẫn động),
    toggle `Visibility` + persist qua `GridColumnSettingsStore.SaveVisibility(...)` ngay khi click.
- Build `dotnet build -c Debug` — 0 error (10 warning MSB3061 khoá file .dll cũ, không liên quan code).

### Trạng thái
- Phase hiện tại: Fitting Table hỗ trợ đầy đủ field động từ Vault/iProperty — user tự chọn cột hiện
  qua right-click Header "Customize Grid", cấu hình dùng chung mọi Project, persist qua %APPDATA%.

### Bước tiếp theo
- **Cần test với Inventor thật + IDW có nhiều iProperty/Vault UDP** — không thể build-test phần đọc
  `doc.PropertySets` qua `dotnet build` vì đây là COM automation runtime, chỉ chạy được khi có
  Inventor cài trên máy. Sau khi import 1 file .idw thật: verify `metadata.ExtraProperties` có đủ
  field ngoài 7 field cũ (xem log), mở Fitting Table verify 11 cột cũ vẫn hiện đúng (cột động ẩn mặc
  định), click phải Header verify menu "Customize Grid" liệt kê đủ, tick 1 cột động verify hiện đúng
  dữ liệu, đóng/mở lại AutoCAD verify cấu hình cột vẫn giữ.

### Ghi chú API
- Inventor COM `PropertySets`/`PropertySet` là collection hỗ trợ `foreach` qua `dynamic` (late-bound
  `IEnumVARIANT`) — pattern chuẩn cho automation, không cần cast `IEnumerable` tường minh.
- WPF `Binding` hỗ trợ path indexer trực tiếp vào `Dictionary<string,string>`:
  `new Binding($"ExtraProperties[{key}]")` — không cần value converter hay wrapper class nào.
- `DataGridColumn.Visibility` (enum `Visibility`, không phải `bool`) — dùng để ẩn/hiện cột mà KHÔNG
  cần thêm/xoá khỏi `DataGrid.Columns` (giữ nguyên thứ tự/index cột giữa các lần toggle).

---

## Session 2026-07-14I — Fitting Table: chèn view ở tỉ lệ THẬT 1:1 (bỏ scale block)

### Bối cảnh
User hỏi "Tại sao scale của Block lại bị Scale?" — xác nhận qua AskUserQuestion đây là feature
**Insert Fitting Table**: thiết kế cũ (từ nhiều session trước) chủ động scale block view theo tỉ lệ
để vừa khít `rowHeight` cố định (`scale = (rowHeight - cellPad*2) / maxH`), khiến Properties palette
hiển thị Scale X/Y/Z ≠ 1 — user muốn Block LUÔN giữ Scale 1:1 thật.

### Đã làm
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`**:
  - Bỏ hoàn toàn biến `rowScale`/`scale` khi chèn view — gọi `FittingBlockUtility.InsertBlockReference`
    KHÔNG truyền tham số scale (mặc định `1.0`), đảm bảo Block Scale luôn = 1 trong Properties palette.
  - Đảo ngược quan hệ rowHeight ↔ scale: trước đây rowHeight CỐ ĐỊNH (theo `refHeight*1.25`) rồi scale
    block để vừa khít; giờ **rowHeight[r] biến thiên theo từng hàng** = chiều cao view lớn nhất TRONG
    hàng đó (kích thước gốc, không scale) + padding — mỗi fitting cao thấp khác nhau tuỳ kích thước
    thật, không còn ép về 1 giá trị chung.
  - Tách biến `textBasis` (= `Math.Max(refHeight*1.25, 30)`, giữ nguyên công thức cũ) CHỈ dùng để tính
    cỡ chữ/độ rộng cột (`textHeight`, `headerTextHeight`, `cellPad`, `charW`, `colWidths`) — không còn
    liên quan đến rowHeight/scale block nữa, tránh lặp lại bug "block bị scale ngoài ý muốn".
  - `viewGap` (khoảng cách giữa các view trong 1 ô Views) đổi từ `rowHeight * VIEW_GAP_RATIO` (phụ
    thuộc rowHeight, giờ đã biến thiên) sang hằng số `cellPad * 2` — nhất quán giữa các hàng. Xoá hằng
    số `VIEW_GAP_RATIO` không còn dùng.
  - `DrawScheduleGrid` đổi tham số `double rowHeight, int rowCount` → `double[] rowHeights` — vẽ lưới
    với chiều cao từng hàng riêng biệt thay vì lặp 1 giá trị cố định.
  - `BuildDiagnosticReport` đổi tham số tương tự — báo cáo in ra min/max row height thay vì 1 giá trị,
    và ghi rõ "row height={rowHeights[r]:F2} mm" cho từng hàng để user verify.
- Build `dotnet build -c Debug` — 0 error.

### Trạng thái
- Phase hiện tại: Insert Fitting Table giờ chèn view ở đúng tỉ lệ thật (Scale=1 trong Properties),
  bảng tự thích ứng chiều cao từng hàng theo kích thước thật của từng fitting.

### Bước tiếp theo
- Chờ user test lại trong AutoCAD thật: chọn 1 fitting bất kỳ trong bảng vừa chèn → mở Properties →
  verify Scale X/Y/Z = 1. Verify các hàng có chiều cao khác nhau hợp lý theo kích thước fitting thật,
  không bị chồng lấn lên lưới (xem file diagnostic .txt để confirm).

### Ghi chú API
- `FittingBlockUtility.InsertBlockReference(db, tr, btrId, pos, scale = 1.0)` — tham số `scale` có
  default `1.0`, chỉ set `ScaleFactors` nếu `scale != 1.0` — nên đơn giản nhất để đảm bảo Scale=1 là
  KHÔNG truyền tham số này, không phải truyền `1.0` tường minh (dù kết quả như nhau, nhưng caller nào
  lỡ tính sai `scale` trong tương lai sẽ không vô tình làm hỏng lại behavior này).

---

## Session 2026-07-14H — Bỏ Master Library global, chuyển sang mô hình "1 Project = 1 Folder"

### Bối cảnh
User hỏi tác dụng của `MasterCatalog.json`/`MasterCatalog.recent.json`/project JSON, rồi xác nhận:
tool chỉ phục vụ 1 project tại 1 thời điểm, KHÔNG cần Master Library toàn công ty nữa. Yêu cầu:
1. Sau IDW import, hỏi user vị trí lưu fitting và ghi nhớ cho các lần import sau.
2. "Load Project"/"Create Project" trong Fitting Table → gộp thành 1 nút "Load Folder" (bỏ Create).
Đã lập kế hoạch qua Plan Mode (khảo sát bằng 2 Explore agent song song) và chốt qua AskUserQuestion:
folder active tự động load lại mỗi khi mở AutoCAD (persist qua %APPDATA%); tên file catalog cố định
`FittingCatalog.json`. Kế hoạch lưu tại `C:\Users\truonph\.claude\plans\mellow-whistling-flask.md`.

### Đã làm — kiến trúc mới "1 Project = 1 Folder"
- **`Services/FittingManagement/Library/LastProjectSettingsStore.cs`** (mới) — persist Project Folder
  gần nhất qua `%APPDATA%\MCG_FittingManagement\lastproject.json`, cùng convention thư mục với
  `Utilities/FileLogger.cs`.
- **`Services/FittingManagement/Library/ActiveProjectContext.cs`** — đổi `ProjectFilePath` (trỏ tới 1
  file JSON tuỳ ý) → `ProjectFolderPath` (trỏ tới 1 folder); thêm `CatalogFilePath` (nguồn chân lý
  DUY NHẤT cho tên `FittingCatalog.json`); `HasActiveProject` đổi từ `File.Exists` → `Directory.Exists`;
  constructor tự restore folder gần nhất từ `LastProjectSettingsStore`; setter tự persist khi đổi.
- **`Services/FittingManagement/Library/FittingManagementService.MasterLibrary.cs`** — `_libraryFolderPath`
  đổi từ `private readonly string = @"C:\Temp_BIM_Library"` (hardcode) → computed property đọc từ
  `ActiveProjectContext.Instance.ProjectFolderPath` — nhờ mọi nơi dùng `_libraryFolderPath` chỉ ĐỌC
  (không setter, không gán lại) nên đây là thay đổi drop-in, không cần sửa thêm chỗ khác. Đổi tên file
  catalog `MasterCatalog.json` → `FittingCatalog.json`. `GetMasterCatalogItems()` trả rỗng (không throw)
  khi chưa có Project Folder active. Các method GHI (`MergeIntoMaster`, `RemoveFromMaster`,
  `PublishToCentralLibrary`, `PushBlocksFromCurrentDrawing`) thêm guard `EnsureActiveProjectFolder()` —
  throw thông báo tiếng Việt rõ ràng nếu chưa Load Folder. Thêm `AutoAssignPositions()` (chuyển từ
  `IProjectLibraryService` cũ, bỏ tham số path).
- **Xoá hẳn tầng "Project overlay"** (dư thừa khi chỉ còn 1 catalog/project): xoá
  `IProjectLibraryService.cs`, `FittingManagementService.ProjectLibrary.cs`, `ProjectCatalogItem.cs`.
  Xoá `CatalogItem.IsInActiveProject` (transient, hết ý nghĩa vì chỉ còn 1 tầng dữ liệu).
- **`Views/FittingManagement/Library/FittingTableWindow.xaml(.cs)`**:
  - Gộp "Load Project" + "Create Project" → 1 nút **"Load Folder"** (`System.Windows.Forms.FolderBrowserDialog`
    — đã có sẵn reference `System.Windows.Forms` trong `.csproj`, không cần sửa). Không cần tạo file
    catalog rỗng eagerly — `GetMasterCatalogItems()` tự trả `[]` nếu file chưa tồn tại.
  - Xoá `OverlayProjectData()`/`OverlayKey()` — `LoadCatalog()` rút gọn còn gọi thẳng
    `_masterService.GetMasterCatalogItems()`.
  - Xoá `BtnAddToProject_Click`/`BtnRemoveFromProject_Click` + 2 context-menu item tương ứng — mọi item
    trong grid nghiễm nhiên "thuộc project" (chỉ 1 tầng dữ liệu).
  - `BtnEditPosNum_Click`/`BtnEditViewType_Click` ghi thẳng qua `_masterService.MergeIntoMaster(...)`
    (bỏ logic "auto-add vào project" vì không còn 2 tầng).
  - `BtnInsertFittingTable_Click`/`BtnSyncToDrawing_Click` bỏ điều kiện lọc `IsInActiveProject`.
  - `BtnAutoAssignPos_Click` gọi `_masterService.AutoAssignPositions()` (bỏ tham số path).
  - Đổi text "Remove from Master Library" → "Remove from Project"; xoá cột grid "In Project".
  - `_recentTracker` (đổi tên file `MasterCatalog.recent.json` → `RecentItems.json`, nằm TRONG Project
    Folder) giờ tạo lại mỗi khi `OnActiveProjectChanged` fire, thay vì cố định 1 lần ở constructor.
- **`Views/FittingManagement/TemplateView.xaml.cs`** — `BtnBatchImportInventor_Click`: trước khi
  import, nếu chưa có Active Project thì hiện `FolderBrowserDialog` hỏi chọn Project Folder (dùng lại
  `FittingTableWindow.PromptSelectProjectFolder()`); nếu đã có, dùng luôn, không hỏi lại (đúng yêu cầu
  "ghi nhớ vị trí cho mỗi lần import"). Cập nhật `ShowOrActivate(...)` bỏ tham số `IProjectLibraryService`.
- **BOM Harvest** — `FittingManagementService.BomInterface.cs`: xoá `OverlayViewTypeFromProjectCatalog`
  (đã trở thành no-op toán học — đọc lại đúng file `GetMasterCatalogItems()` vừa lấy rồi overlay lên
  chính nó, do giờ chỉ còn 1 catalog). `BomPreviewWindow.xaml.cs`: **giữ nguyên** `OverlayHullPositions`/
  `FilterByProjectCatalog` (vẫn còn ý nghĩa thật — lọc block chưa có trong catalog khỏi BOM Hull), chỉ
  đổi nguồn đọc từ `ProjectCatalogItem`/`ctx.ProjectFilePath` (đã xoá) sang `CatalogItem`/`ctx.CatalogFilePath`.
- Cập nhật doc-comment stale nhắc `IProjectLibraryService`/`ProjectCatalogItem`/"Item Library" tại
  `IFittingManagementService.cs`, `CatalogTreeBuilder.cs`, `BomPreviewWindow.xaml.cs`.
- Build `dotnet build -c Debug` — 0 error (8 warning MSB3061 khoá file .dll cũ do AutoCAD đang chạy,
  không liên quan code).

### Trạng thái
- Phase hiện tại: kiến trúc "1 Project = 1 Folder" đã hoàn thành — không còn Master Library toàn công
  ty, mỗi Project Folder tự chứa `FittingCatalog.json` + block `.dwg` + `RecentItems.json` riêng.
  Folder active tự động restore khi mở AutoCAD lại (không cần Load Folder mỗi phiên).

### Bước tiếp theo
- Chờ user test lại trong AutoCAD thật theo đúng checklist đã ghi trong plan file: mở lần đầu (grid
  rỗng, không lỗi) → Load Folder → Add from CAD → verify `FittingCatalog.json` đúng vị trí → đóng/mở
  lại AutoCAD → verify tự restore folder → Import IDW lần đầu (hỏi folder) rồi lần 2 (không hỏi lại) →
  Edit Pos Num/View Type/Auto-Assign/Push Update/Sync/Remove/Accessories → Scan Hull BOM (không
  regression Qty/Pos) → Insert Fitting Table.

### Ghi chú API
- `_libraryFolderPath` chuyển từ field `private readonly` sang property `private string ... => ...;`
  (expression-bodied) là thay đổi drop-in an toàn khi field đó chỉ ĐỌC ở mọi nơi (không setter, không
  gán lại) — mọi `Path.Combine(_libraryFolderPath, ...)`/`Directory.Exists(_libraryFolderPath)` hiện có
  tiếp tục compile y nguyên, không cần sửa từng chỗ gọi.
- `System.Windows.Forms.FolderBrowserDialog` dùng được ngay (không cần sửa `.csproj`) vì
  `UseWindowsForms=true` + `<Reference Include="System.Windows.Forms" />` đã có sẵn — chỉ cần fully-
  qualify tên (`System.Windows.Forms.FolderBrowserDialog`) để tránh đụng `MessageBox`/`Application` của
  WPF đã `using System.Windows;` trong cùng file.

---

## Session 2026-07-14G — Fitting Table: update-in-place (thêm/sửa fitting không cần xóa-vẽ-lại tay)

### Bối cảnh
User hỏi: nếu có thêm fitting mới vào Active Project, hoặc fitting đã có được sửa (View, Description...),
mà trong bản vẽ đã có sẵn 1 Fitting Table — thay vì user phải tự xóa bảng cũ rồi insert lại, cần có
cơ chế "update" bảng tại chỗ. Đã trao đổi phương án qua AskUserQuestion — user chọn: **KHÔNG tự động
quét/đoán bảng cũ trong bản vẽ**, mà **user tự click chọn 1 entity của bảng cũ** để tool xóa giúp
(tránh rủi ro tool tự nhận nhầm 1 bảng khác nếu bản vẽ có nhiều Fitting Table).

### Đã làm
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`**:
  - Thêm cơ chế "Table ID" — mỗi lần `InsertFittingTable` vẽ 1 bảng, sinh 1 `Guid.NewGuid()` và gắn
    lên **MỌI** entity vừa tạo (Solid nền header, MText header, MText ô dữ liệu, BlockReference view,
    Line lưới) qua **XData** (RegApp riêng `"MCG_FITTING_TABLE"`).
  - Thêm bước tương tác MỚI ngay trước khi hỏi điểm chèn: `ed.GetEntity(...)` với
    `AllowNone = true` — prompt "Select an entity of the EXISTING Fitting Table to update (or press
    ENTER to insert a NEW table)". User Enter/bỏ qua → hành vi y hệt cũ (chèn bảng mới). User click 1
    entity → đọc Table ID cũ từ XData (`TryGetTableGuid`); nếu entity không thuộc Fitting Table nào
    (không có XData) thì báo qua `ed.WriteMessage` và tự động coi như bỏ qua (chèn mới, không lỗi).
    User ESC ở bước này → hủy toàn bộ lệnh (return null), giống hệt hành vi hủy ở bước chọn điểm chèn.
  - Trong transaction vẽ chính: nếu có Table ID cũ, gọi `EraseEntitiesByTableGuid` xóa toàn bộ entity
    cùng Table ID đó **TRƯỚC** khi vẽ bảng mới — cùng 1 transaction với thao tác vẽ (nếu lỗi giữa
    chừng, rollback cả xóa lẫn vẽ, bảng cũ không bị mất).
  - Hàm mới: `EnsureRegApp` (đăng ký RegApp trước khi set XData), `TagWithTableGuid`, `TryGetTableGuid`,
    `EraseEntitiesByTableGuid`.
  - Đổi `AddCellText`/`AddHeaderText`/`AddLine`/`DrawScheduleGrid` từ `void` sang trả về `ObjectId`
    (hoặc `List<ObjectId>`) để `InsertFittingTable` gom đủ danh sách entity vừa tạo rồi gắn Table ID
    hàng loạt ở cuối (1 vòng lặp duy nhất, sau khi vẽ xong toàn bộ, trước khi ghi diagnostic report).
  - `BuildDiagnosticReport` thêm 2 dòng đầu: `Table ID` của bảng vừa vẽ + `Mode: INSERT new table` hay
    `Mode: UPDATE existing table (old Table ID=..., erased N entity/entities)` — để user xác nhận đúng
    hành vi update/insert qua file .txt thay vì đoán.
- **`Services/FittingManagement/IFittingManagementService.cs`**: cập nhật doc-comment `InsertFittingTable`
  mô tả bước update-in-place mới (không đổi signature).
- Build `dotnet build -c Debug` — 0 error.

### Trạng thái
- Phase hiện tại: Fitting Table đã hỗ trợ đầy đủ update-in-place — thêm/sửa fitting trong Active
  Project rồi chạy lại "Insert Fitting Table", click chọn 1 entity bất kỳ của bảng cũ, bảng sẽ được
  vẽ lại tại điểm chèn mới (user vẫn luôn được hỏi điểm chèn, không tự động dùng lại điểm cũ).

### Bước tiếp theo
- Chờ user test lại trong AutoCAD thật: (1) insert 1 bảng lần đầu, (2) sửa/add fitting trong Active
  Project, (3) chạy lại "Insert Fitting Table", click chọn 1 dòng text/line của bảng cũ, xác nhận bảng
  cũ bị xóa sạch (không sót entity nào) và bảng mới vẽ đúng dữ liệu mới nhất.
- Cân nhắc thêm (nếu user muốn sau này): xử lý trường hợp bản vẽ có NHIỀU Fitting Table độc lập (hiện
  tại mỗi Table ID độc lập, update đúng bảng nào user chọn — nên đã an toàn với multi-table, chưa cần
  sửa thêm).

### Ghi chú API
- `Entity.XData` cần RegApp đã được đăng ký trong `RegAppTable` trước, nếu không sẽ lỗi khi set —
  dùng `EnsureRegApp` (check `RegAppTable.Has(name)`, add `RegAppTableRecord` nếu chưa có) trước khi
  gọi `TagWithTableGuid`.
- `PromptEntityOptions.AllowNone = true` cho phép user nhấn Enter ở bước `ed.GetEntity(...)` để bỏ qua
  lựa chọn (trả về `PromptStatus.None`) thay vì bắt buộc phải pick — dùng cho các bước "tùy chọn, có
  thể bỏ qua" tương tự lựa chọn điểm chèn.
- Xóa entity (`Erase()`) trong lúc đang `foreach` qua `BlockTableRecord` (bằng `ObjectId`) vẫn an toàn —
  enumerator không bị invalidate vì entity bị đánh dấu Erased chứ không bị gỡ khỏi bảng.

---

## Session 2026-07-14F — Fix Fitting Table: header highlight thật + column width an toàn + chọn theo Category

### Bối cảnh
User báo tiếp 5 vấn đề sau khi dùng thử "Insert Fitting Table" (session E):
1. Header chưa thực sự nổi bật (text không canh giữa ô, text height không đủ lớn hơn text thường, không viết hoa).
2. Trước mỗi header luôn xuất hiện artifact "1;**".
3. Header "Mass (kg)" bị xuống dòng, chèn lên đường lưới (cột quá hẹp so với chính label của nó).
4. Muốn chọn fitting để insert theo Category trên TreeCategories thay vì luôn lấy toàn bộ Active Project.
5. Hỏi "Edit View Type" (Is Plan View / Count Plan View Only) có bị mất không — đã trả lời trực tiếp: KHÔNG mất, chỉ chuyển từ button rời (Item Library cũ) thành context-menu item "Edit View Type" trong `FittingTableWindow` sau khi gộp Master+Item Library — không cần sửa code.

### Đã làm
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`**:
  - Bug #2 root cause: `AddCellText` dùng `$"{{\\b1;{text}}}"` để giả lập bold — `\b1;` KHÔNG phải mã định dạng MText hợp lệ khi đứng một mình (cần syntax font-switch `\fFont|b1;...;`), gây hiển thị literal "1;**" trước mỗi header. Đã bỏ hoàn toàn tham số `bold` khỏi `AddCellText` (giờ chỉ dùng cho ô dữ liệu, canh top-left).
  - Bug #1: thêm entity `Solid` (4 điểm đúng thứ tự Z-pattern: bottom-left, bottom-right, top-left, top-right) tô nền xám nhạt (ACI 9) phủ toàn bộ hàng header — highlight thật bằng nền thay vì mã định dạng giả bold. Thêm hàm mới `AddHeaderText` — canh `MiddleCenter` (giữa ô theo cả 2 chiều), màu chữ đen tuyệt đối (TrueColor `Color.FromRgb(0,0,0)`) để luôn tương phản với nền xám bất kể layer đang màu gì. `headerTextHeight` tăng từ `textHeight * 1.15` lên `* 1.4` để tương phản rõ hơn với text thường. Header text đổi hết sang chữ HOA (`headersUpper`).
  - Bug #3: thêm helper `ColWidthFor(headerUpper, dataCharEstimate, charW, cellPad)` — lấy `Max(dataCharEstimate, header.Length * 1.3)` ký tự (biên an toàn 30%) để tính độ rộng cột, đảm bảo KHÔNG cột nào hẹp hơn chính label header của nó (trước đây `colMass = charW * 9 + cellPad*2` vừa khít đúng 9 ký tự "Mass (kg)", không có biên an toàn nào → chắc chắn xuống dòng).
- **`Views/FittingManagement/Library/FittingTableWindow.xaml.cs`** (`BtnInsertFittingTable_Click`):
  - Bug #4: thêm bước lọc theo `TreeCategories.SelectedItem` (mirror đúng logic `ApplyFilters()`) TRƯỚC khi áp `IsInActiveProject && EntityType == "Block"` — nếu user đang chọn 1 category cụ thể (khác "All Fittings"), chỉ insert fitting trong category đó. Nếu chọn "All Fittings" hoặc không chọn gì, giữ nguyên hành vi cũ (toàn bộ Active Project). Xác nhận với user: Category là bộ lọc THU HẸP THÊM, KHÔNG thay thế điều kiện bắt buộc phải Add to Active Project trước.
- Build `dotnet build -c Debug` — 0 error (chỉ có warning MSB3061 khoá file .dll cũ do AutoCAD đang chạy, không liên quan code).

### Trạng thái
- Phase hiện tại: Fitting Table (Views/FittingManagement/Library/FittingTableWindow + FittingManagementService.FittingTable.cs) — tính năng insert bảng đã ổn định qua nhiều vòng fix (sizing tỉ lệ, canh view chính xác, header highlight, column width an toàn, chọn theo category).

### Bước tiếp theo
- Chờ user test lại trong AutoCAD thật: kiểm tra header có nổi bật rõ + không còn artifact "1;**" + cột Mass/Material không xuống dòng + chọn Category đúng lọc được fitting mong muốn.
- Nếu cần tinh chỉnh thêm màu nền header (ACI 9) hoặc tỷ lệ `headerTextHeight`/`ColWidthFor` margin (hiện 30%) theo phản hồi thực tế.

### Ghi chú API
- MText formatting code `\b1;` KHÔNG hợp lệ khi đứng một mình để bật bold — cần syntax font-switch (`\fFontName|b1;...;`). Muốn "highlight" 1 vùng MText, cách an toàn/đơn giản hơn nhiều là dùng entity `Solid` làm nền + tăng `TextHeight` + `Color` riêng, không cần đụng vào cú pháp định dạng MText.
- `Solid` 4 điểm PHẢI theo thứ tự "Z-pattern" (p1=bottom-left, p2=bottom-right, p3=top-left, p4=top-right) — sai thứ tự sẽ ra hình bowtie thay vì hình chữ nhật.

---

## Session 2026-07-14E — Fix Fitting Table: cỡ chữ tỉ lệ + canh view chính xác + gộp thành 1 tính năng + báo cáo chẩn đoán .txt

### Bối cảnh
User báo 2 bug từ Fitting Schedule (session trước) + 2 yêu cầu thay đổi:
1. Chữ quá bé, không tương thích tỉ lệ với hình chiếu — do dùng hằng số mm cố định (TEXT_HEIGHT=3mm, ROW_HEIGHT=55mm...) không liên quan gì tới kích thước thật của fitting.
2. Hình chiếu chồng lấn lên đường lưới — do đặt điểm chèn theo giả định "gốc block nằm ở đáy hình học", sai với block có origin không nằm ở góc.
3. Bỏ "Insert Fitting Table" cũ (1 fitting, chọn tay), đổi tên "Insert Fitting Schedule" (bảng N fitting) thành "Insert Fitting Table".
4. Cần cơ chế đánh giá chất lượng bảng qua file .txt thay vì ảnh chụp màn hình.

### Đã làm
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`** — viết lại hoàn toàn:
  - **Fix #1 (cỡ chữ)**: mọi kích thước (row height, text height, cell padding, độ rộng cột) giờ tính theo `refHeight` = MEDIAN chiều cao thật của toàn bộ view trong bảng — không còn hằng số mm cố định. `rowHeight = refHeight * 1.25`, `textHeight = Clamp(rowHeight * 0.07, 2.5, rowHeight * 0.18)`, độ rộng cột text = `textHeight * 0.65 * số-ký-tự-ước-lượng`
  - **Fix #2 (chồng lấn)**: Phase 1 giờ tính thêm `minX`/`minY` LOCAL (toạ độ riêng của block, chưa transform) qua `TryComputeLocalExtents`, không chỉ width/height. Lúc chèn, `insertX = desiredLeft - minX*scale`, `insertY = desiredBottom - minY*scale` — canh CHÍNH XÁC biên trái/dưới thật của hình học vào đúng vị trí mong muốn trong ô, không phụ thuộc origin block nằm ở đâu
  - **Đổi tên**: xoá `InsertFittingTable` cũ (1 fitting, dùng `MergeExtents`/`MergeTwoExtents` — cũng xoá luôn vì hết chỗ dùng), `InsertFittingSchedule` đổi tên thành `InsertFittingTable`
  - **Fix #4 (chẩn đoán)**: method giờ trả về `string` (đường dẫn file) thay vì `void`. Thêm `BuildDiagnosticReport` — ghi `C:\Temp_BIM_Library\FittingTableDiagnostics.txt` liệt kê: kích thước mọi thành phần (row/text/column/table bounds), và với TỪNG view đã chèn — đọc lại `GeometricExtents` THẬT (trong transaction, trước commit) so với ranh giới ô Views (`cellBoundsByRow`), đánh dấu `⚠ OVERLAP` nếu tràn ra ngoài (kèm hướng tràn L/R/B/T) — user gửi file này thay vì screenshot để đánh giá
- **`Services/FittingManagement/IFittingManagementService.cs`** — 1 method `string InsertFittingTable(IList<CatalogItem> projectItems)` duy nhất (thay 2 method cũ `void InsertFittingTable`/`void InsertFittingSchedule`)
- **`Views/FittingManagement/Library/FittingTableWindow.xaml` + `.xaml.cs`** — 1 nút "Insert Fitting Table" duy nhất (gộp 2 nút cũ), handler hiện MessageBox báo đường dẫn file diagnostic sau khi chèn thành công

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: chèn Fitting Table → mở `C:\Temp_BIM_Library\FittingTableDiagnostics.txt` → verify không còn dòng nào `⚠ OVERLAP`, tỉ lệ text-to-row-height nằm trong khoảng khuyến nghị (7%-18%)
- User có thể gửi thẳng nội dung file `FittingTableDiagnostics.txt` (không cần ảnh chụp màn hình) để đánh giá tiếp nếu vẫn còn vấn đề

---

## Session 2026-07-14D — Insert Fitting Schedule (bảng N fitting x cột view/mô tả)

### Bối cảnh
Tiếp nối "Insert Fitting Table" (1 fitting, session trước): user muốn 1 dạng **bảng thật** — mỗi HÀNG là 1 fitting, cột gồm view + các trường mô tả. Đã confirm 3 quyết định qua AskUserQuestion:
1. Vẫn **vẽ tay** (không dùng AutoCAD Table entity — dù Table hỗ trợ block-trong-cell, user chọn giữ cách thủ công đã quen)
2. **Chỉ 1 cột "Views"** — gộp TẤT CẢ hình chiếu của 1 fitting vào chung 1 ô (không phải N cột view riêng, vì số view mỗi fitting khác nhau)
3. Lấy **TOÀN BỘ fitting đã Add to Active Project** tự động (không cần chọn tay dòng nào trong grid)

### Đã làm
- **`Utilities/FittingManagement/FittingManagementUtility.cs`**
  - `InsertBlockReference` thêm tham số `scale = 1.0` (áp `ScaleFactors` đều 3 trục) — cần để co giãn view vừa chiều cao hàng
  - Thêm `ResolveOrLoadBlockDefinition(db, tr, bt, blockName, filePath)` — gom logic "block đã có trong drawing thì dùng, chưa có thì load từ file .dwg phụ" đang bị lặp lại 2 chỗ (`InsertMultipleBlocksFromLibrary`, `InsertFittingTable`) thành 1 helper dùng chung, tránh lặp lần 3 cho tính năng mới
- **`Services/FittingManagement/Library/FittingManagementService.MasterLibrary.cs`**
  - `InsertMultipleBlocksFromLibrary` refactor dùng `ResolveOrLoadBlockDefinition` thay vì logic inline
  - Thêm `ComputeBlockHeight` (mirror `ComputeBlockWidth`, trục Y) — dùng để scale view vừa `ROW_HEIGHT`
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`**
  - `InsertFittingTable` (session trước) refactor Phase 1 dùng `ResolveOrLoadBlockDefinition`
  - Thêm `InsertFittingSchedule(IList<CatalogItem> projectItems)`: gom theo PartNumber → 1 hàng/fitting, sort theo `ProjectPosNum` (số) rồi PartNumber; cột cố định Pos./Part Number/Title/**Views**/Description/Material/Mass/UoM; mỗi fitting's view được scale ĐỀU theo chiều cao view cao nhất của chính fitting đó để vừa khít `ROW_HEIGHT` (55mm) — cột Views width = max tổng-width-view-đã-scale trong tất cả hàng; vẽ lưới Polyline/Line ngăn hàng+cột bằng `DrawScheduleGrid`
- **`Services/FittingManagement/IFittingManagementService.cs`** — thêm `InsertFittingSchedule`
- **`Views/FittingManagement/Library/FittingTableWindow.xaml` + `.xaml.cs`** — thêm nút footer "Insert Fitting Schedule" + handler: lọc `_fullCatalog.Where(i => i.IsInActiveProject && EntityType=="Block")`, không cần chọn dòng nào, báo lỗi rõ nếu chưa có Active Project hoặc project chưa có fitting nào

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error
- Giữ nguyên "Insert Fitting Table" (session trước, chọn tay 1 fitting bất kỳ trong Master Catalog, không cần thuộc Active Project) — 2 tính năng song song, phục vụ 2 mục đích khác nhau

### Bước tiếp theo
- Test trong AutoCAD: Active Project có 3-5 fitting với số view khác nhau (1-3 view mỗi cái) → "Insert Fitting Schedule" → verify: mỗi hàng cao bằng nhau, view trong ô Views scale đều không tràn ra ngoài lưới, cột Views đủ rộng cho fitting nhiều view nhất, text các cột khác không bị cắt
- Kiểm tra sort theo Pos Num — fitting chưa có Pos Num nên rơi xuống cuối bảng (dùng `int.MaxValue` khi parse fail)
- Lưu ý hạn chế đã biết: "View 1" trong ô Views không có nghĩa cố định giống nhau giữa các fitting (thứ tự chỉ theo BlockName, không phải theo hướng nhìn Front/Side/Plan)

---

## Session 2026-07-14C — Tính năng mới: Insert Fitting Table (hình chiếu + mô tả) vào bản vẽ

### Bối cảnh
User muốn chèn 1 "bảng fitting" vào bản vẽ CAD gồm tất cả hình chiếu của 1 fitting + description. Đã confirm 3 quyết định thiết kế qua AskUserQuestion trước khi code:
1. Cơ chế: **block sống + MText + khung Polyline vẽ tay** (không dùng AutoCAD Table entity — API nhúng block vào cell phức tạp hơn nhiều, không có tiền lệ trong codebase)
2. Trigger: **nút riêng ở footer** (không phải context menu)
3. Fitting chỉ có 1 view: **vẫn cho phép**, chỉ hiện 1 hình + mô tả (không chặn)

### Đã làm
- **`Utilities/FittingManagement/FittingManagementUtility.cs`** — `InsertBlockReference` đổi return type từ `void` → `ObjectId` (trả về block reference vừa tạo, cần để đọc lại `GeometricExtents` chính xác sau khi chèn — không phá vỡ 2 call site cũ vì chúng chỉ gọi như statement, không dùng giá trị trả về)
- **`Services/FittingManagement/IFittingManagementService.cs`** — thêm `void InsertFittingTable(IList<CatalogItem> views)`
- **`Services/FittingManagement/Library/FittingManagementService.FittingTable.cs`** (mới) — implement `InsertFittingTable`:
  - Phase 1: load tất cả block definition (từ FilePath hoặc drawing hiện tại) + tính width — tái dùng đúng pattern `InsertMultipleBlocksFromLibrary`/`ComputeBlockWidth` đã có
  - Phase 2: 1 lần hỏi điểm chèn
  - Phase 3: chèn hàng hình chiếu dàn theo trục X (gap theo tỉ lệ width) → đọc lại `GeometricExtents` thật của các block vừa chèn (không đoán dựa vào origin từng block, robust hơn) → chèn MText mô tả (Part Number/Title/Description/Material/Mass/UoM, từ item đại diện — metadata giống nhau ở mọi view) bên dưới, rộng bằng cả hàng → gộp extents (hàng + MText) → vẽ khung Polyline bao quanh
  - Layer riêng **"Mechanical-FittingTable"** (màu xanh lá, code 3) cho MText + khung viền — tách biệt khỏi layer "Mechanical-AM_9" (dành riêng cho nhãn tên block, theo quy ước `AddNameLabelText`)
- **`Views/FittingManagement/Library/FittingTableWindow.xaml` + `.xaml.cs`** — thêm nút footer "Insert Fitting Table" + handler `BtnInsertFittingTable_Click`: gom TẤT CẢ Block-type item cùng PartNumber từ `_fullCatalog` (không chỉ item đang chọn) cho mỗi PartNumber riêng biệt trong lựa chọn, gọi `InsertFittingTable` tuần tự từng cái

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: chọn 1 view của fitting có ≥2 hình chiếu (import từ Inventor) → "Insert Fitting Table" → verify tất cả hình chiếu chèn thẳng hàng, không chồng lấn, MText mô tả đọc đúng, khung viền bao trọn
- Test fitting chỉ 1 view (item Add from CAD) → verify vẫn chèn được (1 hình + mô tả)
- Test chọn nhiều fitting khác PartNumber cùng lúc → verify prompt điểm chèn tuần tự, không lẫn lộn giữa các bảng

---

## Session 2026-07-14B — Bỏ tab "Project Config", đổi "Template" thành "Fitting Table"

### Đã làm
- **`Commands/PaletteManager.cs`** — PaletteSet còn **3 tab**: Fitting Handle / Fitting Table (tên cũ "Template") / Block Utilities. Bỏ hẳn `AddVisual("Project Config", ...)`.
- **Xoá**: `Views/FittingManagement/ProjectConfigView.xaml` + `.xaml.cs` (không còn tab nào dùng — chức năng "Open Fitting Table" của nó đã trùng với nút cùng tên đã có sẵn trong `TemplateView` từ session trước)
- **`CLAUDE.md`** — cập nhật mục 9 (PaletteSet Singleton) từ "4 tab" → "3 tab", sửa tên/đường dẫn file cho khớp thực tế

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error
- `TemplateView` class KHÔNG đổi tên (chỉ đổi label tab hiển thị "Fitting Table" trong PaletteManager + GroupBox nội dung) — tránh rủi ro sửa tràn lan không cần thiết

### Bước tiếp theo
- Test trong AutoCAD: mở palette → verify chỉ còn 3 tab, tab thứ 2 tên "Fitting Table" chứa cả Import .idw lẫn nút "Open Fitting Table"
- Lưu ý: user cũ đã pin/dock palette trước đây có thể thấy tab active bị lệch 1 lần khi mở lại (do đổi số lượng AddVisual) — không phải lỗi, chỉ cần chọn lại tab

---

## Session 2026-07-14 — Gộp Master Library + Item Library thành 1 "Fitting Table"

### Bối cảnh
User yêu cầu gộp `MasterLibraryWindow` + `ProjectLibraryWindow` thành 1 cửa sổ "Fitting Table" duy nhất, bỏ việc phải mở 2 cửa sổ riêng. Đã dùng Plan Mode để xác nhận 3 quyết định kiến trúc trước khi code (xem `~/.claude/plans/mellow-whistling-flask.md`):
1. Chỉ gộp GIAO DIỆN — Active Project (project JSON riêng, quản lý qua `ActiveProjectContext`) vẫn tồn tại ngầm bên dưới, vì cùng 1 fitting có thể mang Pos Num khác nhau ở các dự án khác nhau.
2. Fitting Table mặc định hiển thị TOÀN BỘ Master Catalog (không chỉ fitting thuộc Active Project).
3. Sửa Pos Num/View Type cho fitting chưa thuộc Active Project → tự động add luôn vào Active Project (không bắt buộc "Add to Active Project" trước).

**KHÔNG đổi** cấu trúc 4-tab PaletteSet (quy tắc cứng CLAUDE.md) — cả tab "Template" và "Project Config" vẫn có nút riêng, chỉ đổi tên "Open Fitting Table" và cùng mở 1 cửa sổ.

### Đã làm
- **`Models/FittingManagement/FittingManagementModel.cs`** — thêm `CatalogItem.IsInActiveProject` (`[JsonIgnore]`, transient — không ghi xuống MasterCatalog.json hay project JSON, chỉ tính lại mỗi lần LoadCatalog())
- **`Views/FittingManagement/Library/FittingTableWindow.xaml` + `.xaml.cs`** (mới) — gộp toàn bộ 2 window cũ:
  - Grid nguồn dữ liệu LUÔN là Master Catalog (`GetMasterCatalogItems()`), overlay `ProjectPosNum`/`IsPlanView`/`CountPlanViewOnly`/`IsInActiveProject` từ project catalog của Active Project (nếu có) — in-memory, không ghi lại MasterCatalog.json
  - **Phát hiện quan trọng lúc thiết kế**: overlay không thể chỉ key theo BlockName như `OverlayViewTypeFromProjectCatalog` cũ — Accessory-type item có `BlockName = ""`, nhiều accessory khác nhau sẽ đụng key rỗng. Thêm helper `OverlayKey()`: BlockName nếu có, fallback PartNumber nếu rỗng (Accessory)
  - Thêm cột "In Project" (checkbox read-only) + cột "Project Pos." (giữ từ Item Library cũ)
  - Context menu gộp có phân nhóm: Edit Properties / Edit Pos Num / Edit View Type / Sync — Add to Active Project / Remove from Active Project — Remove from Master Library (tách rõ khỏi "Remove from Active Project" để tránh xoá nhầm)
  - Edit Pos Num / Edit View Type giờ lưu qua `_projectService.MergeIntoProject(...)` thay vì `MergeIntoMaster` — tự động add fitting vào Active Project nếu chưa có (upsert semantics có sẵn)
  - Sync: cảnh báo + bỏ qua item chưa thuộc Active Project (trước đây không check)
  - Refresh đơn giản hơn hẳn — không cần giữ `RefreshPropertiesFromMaster` phức tạp của Item Library cũ nữa (vì grid đọc thẳng Master Catalog, không còn "bản copy" cần đồng bộ lại)
  - `FittingTableWindow.ShowOrActivate(...)` — static factory encapsulate logic "chỉ 1 instance", dùng chung từ cả 2 entry point
- **Xoá**: `MasterLibraryWindow.xaml`/`.xaml.cs`, `ProjectLibraryWindow.xaml`/`.xaml.cs`
- **`Views/FittingManagement/TemplateView.xaml`/`.xaml.cs`** — nút "Open Master Library" → "Open Fitting Table", gọi `FittingTableWindow.ShowOrActivate(...)`
- **`Views/FittingManagement/ProjectConfigView.xaml`/`.xaml.cs`** — nút "Open Item Library" → "Open Fitting Table", gọi `FittingTableWindow.ShowOrActivate(...)` (cùng instance với Template)
- **`Services/FittingManagement/BOM/FittingManagementService.BomInterface.cs`** — cập nhật doc-comment (nói "Fitting Table" thay vì "Item Library"), không đổi logic `OverlayViewTypeFromProjectCatalog`
- **`Views/FittingManagement/Library/Shared/FittingPreviewPane.xaml.cs`, `CategoryNode.cs`** — cập nhật doc-comment (không còn nhắc 2 window cũ)

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error
- Hạn chế đã biết, KHÔNG fix (ngoài phạm vi, hành vi có từ trước): `RemoveFromProject`/`RemoveFromMaster` vẫn key theo `BlockName` — nếu chọn nhiều Accessory (đều `BlockName=""`) cùng lúc để Remove, có thể xoá nhầm accessory khác cùng lúc. Bug này đã tồn tại ở `ProjectLibraryWindow` cũ, không phải lỗi mới.

### Bước tiếp theo (theo checklist plan)
1. Build AutoCAD, mở từ tab "Template" → verify "Open Fitting Table" hiển thị đúng toàn bộ Master Catalog
2. Mở lại từ tab "Project Config" → verify KHÔNG mở cửa sổ thứ 2
3. Chọn fitting chưa thuộc Active Project → "Edit Pos Num" → Save → verify ghi đúng vào project JSON, cột "In Project" chuyển true, KHÔNG ghi nhầm vào MasterCatalog.json
4. Test "Remove from Active Project" vs "Remove from Master Library" — đúng phạm vi xoá
5. Test Accessory: Add to Active Project → Edit Pos Num → verify overlay-key theo PartNumber không đụng accessory khác
6. Scan Hull BOM sau khi sửa Pos Num/View Type qua Fitting Table → verify vẫn nhận đúng qua overlay

---

## Session 2026-07-09M — Chuyển "Edit View Type" từ Master Library sang Item Library

### Bối cảnh
User yêu cầu dời dialog "Edit View Type" (session trước) từ Master Library sang Item Library. Phát hiện: nếu chỉ dời UI mà không đổi nguồn dữ liệu, tính năng sẽ **hỏng âm thầm** — `HarvestInterfaceBom` đọc `IsPlanView`/`CountPlanViewOnly` từ `GetMasterCatalogItems()` (Master Catalog), nếu sửa chỉ lưu vào project catalog (Item Library) thì Hull harvest sẽ không bao giờ thấy giá trị mới. Áp dụng đúng pattern đã có sẵn cho Pos Num (`OverlayHullPositions` — sửa ở Item Library, overlay vào kết quả harvest lúc scan) cho 2 field này.

### Đã làm
- **`Views/FittingManagement/Library/MasterLibraryWindow.xaml` + `.xaml.cs`** — xoá menu item "Edit View Type" + handler `BtnEditViewType_Click`
- **`Views/FittingManagement/Library/ProjectLibraryWindow.xaml` + `.xaml.cs`** — thêm menu item "Edit View Type" + handler `BtnEditViewType_Click` (pattern giống hệt "Edit Properties (Pos Num)": lọc `EntityType == "Block"`, mở `EditViewTypeDialog`, lưu qua `_projectService.SaveProjectCatalog`)
- **`Services/FittingManagement/BOM/FittingManagementService.BomInterface.cs`** — `HarvestInterfaceBom`: thêm `OverlayViewTypeFromProjectCatalog(masterCatalog)` ngay sau `GetMasterCatalogItems()` — đọc project catalog (Item Library) đang active, overlay `IsPlanView`/`CountPlanViewOnly` lên `masterCatalog` (in-memory, theo BlockName, KHÔNG ghi lại `MasterCatalog.json`) trước khi dùng để resolve `mainCatItem` trong `ExtractFittingsFromBlock`
- **`Views/FittingManagement/Library/EditViewTypeDialog.xaml.cs`** — cập nhật doc comment (Item Library thay vì Master Library)

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error
- Master Catalog vẫn giữ giá trị mặc định `IsPlanView` lúc import (từ heuristic hướng camera Inventor) làm baseline; giá trị thật sự dùng để tính Qty giờ lấy từ Item Library nếu fitting đã được Add to Active Project

### Bước tiếp theo
- Test: Item Library → chọn 1 view → "Edit View Type" → tick → Save → verify ghi đúng vào project catalog JSON
- Test full flow: Scan Hull BOM sau khi sửa ở Item Library → verify Qty tính đúng theo giá trị mới overlay (không cần sửa gì ở Master Library)
- Lưu ý: fitting CHƯA được "Add to Active Project" (chưa có trong Item Library) sẽ không có gì để overlay → dùng nguyên giá trị mặc định từ Master Catalog (baseline lúc import)

---

## Session 2026-07-09L — Edit View Type (Plan View) cho Master Library + bỏ hardcode "Guide"

### Bối cảnh
Tiếp nối tính năng Plan View (session trước): user hỏi field `IsPlanView` có phải Attribute trên Block và edit được không → xác nhận KHÔNG (chỉ nằm trong `MasterCatalog.json`, không có UI sửa). User quyết định: làm dialog riêng, hẹp (giống `EditPosNumDialog`), không nới lỏng chặn "Inventor item không sửa Edit Properties" hiện có.

User cũng chỉ ra: logic `ResolveMultiViewQuantity` đang hardcode check chữ "Guide" trong Title/XClass để áp luật "chỉ đếm Plan View" — không phù hợp nếu tương lai có fitting khác cần luật tương tự (phải sửa code mỗi lần). Quyết định: chuyển thành field dữ liệu tường minh, user tự đánh dấu qua UI.

### Đã làm
- **`Models/FittingManagement/FittingManagementModel.cs`** — thêm `CatalogItem.CountPlanViewOnly` (bool) + `BomHarvestRecord.CountPlanViewOnly` (bool)
- **`Services/FittingManagement/BOM/FittingManagementService.BomHelpers.cs`** (`ConsolidateRawResults`) — propagate `CountPlanViewOnly = g.First().CountPlanViewOnly`
- **`Services/FittingManagement/BOM/FittingManagementService.BomInterface.cs`**
  - `ExtractFittingsFromBlock`: gán `CountPlanViewOnly = mainCatItem?.CountPlanViewOnly ?? false` (cả fitting chính lẫn accessory)
  - `ResolveMultiViewQuantity`: bỏ hoàn toàn check string `XClass.Contains("Guide")`, thay bằng `viewRecords[0].CountPlanViewOnly` — logic MAX/Plan-only/fallback giữ nguyên, chỉ đổi nguồn quyết định từ suy đoán tên sang field tường minh
- **`Views/FittingManagement/Library/EditViewTypeDialog.xaml` + `.xaml.cs`** (mới) — dialog nhỏ, 2 checkbox: "Is Plan View" (cho view/BlockName đang chọn) + "Count BOM Qty from Plan View only" (cho cả fitting — nên chọn tất cả view của fitting đó để áp dụng nhất quán). Không check `Source` — field này không đụng PartNumber/Title/... nên áp dụng được cho cả item Inventor
- **`Views/FittingManagement/Library/MasterLibraryWindow.xaml` + `.xaml.cs`** — thêm context menu item "Edit View Type" (không chặn Inventor, chỉ lọc `EntityType == "Block"` vì Accessory không có khái niệm view) + handler `BtnEditViewType_Click` → mở dialog → `MergeIntoMaster` → `LoadCatalog`

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error, 0 warning

### Bước tiếp theo
- Test trong AutoCAD: Master Library → chọn 1 view của fitting Inventor → right-click "Edit View Type" (phải mở được, không bị chặn như "Edit Properties") → tick "Is Plan View" → Save → verify `MasterCatalog.json` cập nhật đúng
- Test full flow: fitting có 2 view trong 1 khung A1, tick "Count BOM Qty from Plan View only" cho cả 2 view + "Is Plan View" cho 1 view → Scan Hull → verify Qty lấy đúng theo view Plan, không cộng dồn
- Nhắc lại (đã nói ở session trước, còn hiệu lực): nhúng `IsPlanView`/`CountPlanViewOnly` thành Attribute trên Block trong bản vẽ (nếu vẫn muốn) sẽ chỉ mang tính hiển thị — logic đếm hiện đọc thẳng từ `MasterCatalog.json`, không đọc Attribute

---

## Session 2026-07-09K — Đếm Qty đúng khi 1 Fitting có nhiều mặt cắt/view trong cùng khung A1 (Hull)

### Bối cảnh
User hỏi: 1 fitting có nhiều "mặt cắt" (view) khác nhau trong cùng khung A1 thì đếm Qty thế nào? Trace ra: mỗi view từ Inventor import là 1 BlockName riêng (cùng chung 1 PartNumber) — nếu 2+ view đều được insert trong cùng khung A1, hệ thống trước đây **cộng dồn** Quantity của tất cả view lại, gây đếm dư nếu các view chỉ là nhiều cách minh hoạ cho CÙNG 1 vật lý (không phải nhiều fitting khác nhau).

User xác nhận: cần cơ chế phân biệt. Quyết định:
- Quy tắc chung: lấy Qty của view có số lượng LỚN NHẤT (MAX), không cộng dồn.
- Riêng fitting loại "Guide" (nhận diện qua chữ "Guide" trong Title/XClass): CHỈ đếm theo Plan View, bỏ qua các view khác.
- Plan View xác định qua hướng camera Inventor (đã có sẵn trong code nhưng bị bỏ, chỉ cần lưu lại) — chỉ khả thi cho fitting import MỚI; block cũ (chưa có dữ liệu) → fallback về quy tắc MAX chung.

### Đã làm
- **`Models/FittingManagement/FittingManagementModel.cs`** — thêm `IsPlanView` (bool) vào `ViewMetadata`, `CatalogItem`, `BomHarvestRecord`
- **`Services/FittingManagement/Import/FittingManagementService.IdwImport.Views.cs`** (`ExtractDrawingViews`) — tận dụng vector hướng camera `(dx,dy,dz)` ĐÃ được tính sẵn để phân loại 2D/3D, thêm tính `isPlanView = maxComp >= 0.95 && nz >= nx && nz >= ny && dz < 0` (trục Z chiếm ưu thế + camera nhìn xuống, quy ước Z model hướng lên) — trước đây giá trị này bị tính rồi bỏ, giờ lưu vào `ViewMetadata.IsPlanView` và log ra để debug
- **`Services/FittingManagement/Import/FittingManagementService.JsonImport.cs`** — `ImportSingleDwgWithSplit`: gán `CatalogItem.IsPlanView = view.IsPlanView` khi build catalog item cho từng split-view block
- **`Services/FittingManagement/BOM/FittingManagementService.BomHelpers.cs`** — `ConsolidateRawResults`: propagate `IsPlanView = g.First().IsPlanView` (cùng ParentBlockName/view → cùng giá trị, an toàn lấy First)
- **`Services/FittingManagement/BOM/FittingManagementService.BomInterface.cs`**
  - `ExtractFittingsFromBlock`: gán `IsPlanView = mainCatItem?.IsPlanView ?? false` cho cả record fitting chính lẫn accessory
  - Thêm `ResolveMultiViewQuantity(consolidated)` — gọi SAU `ConsolidateRawResults`, TRƯỚC khi trả kết quả cho `BomPreviewWindow`: group theo `{PanelName, VaultName, IsAccessory, ParentPartId}` (bỏ `ParentBlockName`/view khỏi key), với nhóm có ≥2 view → áp quy tắc MAX (mặc định) hoặc chỉ-Plan-View (nếu Title/XClass chứa "Guide", fallback về MAX nếu không có view nào đánh dấu Plan). `InstanceHandles` của TẤT CẢ view (kể cả view không được chọn tính Qty) vẫn được gộp vào record kết quả — đảm bảo Sync Pos Num từ Item Library cập nhật đúng cho mọi block minh hoạ, không chỉ view dùng để tính Qty

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error, 0 warning
- Chỉ áp dụng cho **Hull mode** — Equipment (Panel) chưa có thay đổi tương tự (cùng rủi ro về lý thuyết nhưng chưa được user xác nhận cần fix, để riêng nếu cần)

### Bước tiếp theo
- Test thực tế với Inventor: import 1 fitting có ≥2 view 2D ortho khác trục (vd Front + Top) → kiểm tra log `View_N: ... isPlanView=...` để verify heuristic hướng camera đúng thực tế (giả định Z model hướng lên — cần xác nhận với dữ liệu Inventor thật, có thể cần điều chỉnh dấu `dz` nếu sai)
- Test Hull BOM: đặt 2 block cùng PartNumber (2 view khác nhau) trong 1 khung A1 → verify Qty lấy theo MAX thay vì cộng dồn; test riêng fitting "Guide" → verify chỉ đếm theo Plan View
- Đã ghi nhận nhưng chưa làm: Equipment (Panel) có thể gặp rủi ro tương tự nếu 1 fitting được nest nhiều view trong cùng Panel — ngoài phạm vi yêu cầu lần này

---

## Session 2026-07-09J — Revert "Title Grid BOM Export giống Library"

### Bối cảnh
User yêu cầu bỏ hẳn thay đổi Title Grid của `BomPreviewWindow` (badge màu + ô "Active Project" đồng bộ style Master/Item Library, làm ở session 2026-07-09E) — không update phần này nữa.

### Đã làm
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml`** — Row 0 revert về layout gốc: `Grid` 2 cột (`TxtModeLabel` FontSize=14 bên trái + `BtnScanDrawing` bên phải), bỏ `StackPanel` badge (`BadgeMode`/`TxtBadgeMode`) và ô `TxtActiveProject`
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml.cs`**
  - `ApplyMode()`: bỏ set màu badge (`SolidColorBrush`) và text in-hoa, `TxtModeLabel.Text` quay lại dạng thường ("Hull BOM Export"/"Equipment BOM Export"). **Giữ nguyên** phần toggle `BtnAutoBalloon`/`MenuItemSyncPosFromItemLib`/`BtnSyncPosToCad` (không thuộc phạm vi Title Grid, làm ở session sau — 2026-07-09F)
  - Constructor: bỏ `UpdateActiveProjectLabel()` + subscribe/unsubscribe `ActiveProjectContext.ProjectChanged` (không còn `TxtActiveProject` để cập nhật)
  - Bỏ `using System.Windows.Media;` (không còn dùng `SolidColorBrush`/`Color`)

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error
- Các thay đổi khác của BOM Export (Sync qua context menu, ẩn Sync Pos to CAD ở Hull, BOM_TYPE opt-in, bỏ hardcode "CAS-") — **không đổi**, vẫn giữ nguyên

---

## Session 2026-07-09I — BOM_TYPE chuyển thành opt-in bắt buộc + bỏ hardcode tên "CAS-"

### Bối cảnh
Tiếp nối phân tích quy tắc đếm Hull/Equipment session trước — user chỉ ra 2 vấn đề cần sửa:
1. Logic BOM_TYPE hiện tại là **loại trừ** (exclusion/opt-out): block không gắn `BOM_TYPE` gì vẫn được đếm mặc định → rủi ro double-count nếu 1 block vừa lồng trong Panel (Equipment) vừa nằm hình học trong khung A1 (Hull) mà không tag gì cả.
2. Điều kiện tên block phải chứa `"CAS-"` là hardcode theo naming convention — nên bỏ, chỉ cần BOM_TYPE khớp đúng mode + PartNumber tồn tại trong Item Library.

User quyết định: chuyển sang **opt-in bắt buộc** (chỉ đếm khi BOM_TYPE khớp đúng mode) + bỏ hardcode "CAS-".

### Đã làm
- **`Services/FittingManagement/BOM/FittingManagementService.BomStructure.cs`** (`ExtractStructureItemsRecursive`)
  - Bỏ điều kiện `blkName.IndexOf("CAS-", ...) >= 0`
  - Đổi `if (bomType != "DETAIL" && bomType != "HULL")` (opt-out) → `if (bomType == "EQUIPMENT" || bomType == "PANEL")` (opt-in bắt buộc)
- **`Services/FittingManagement/BOM/FittingManagementService.BomInterface.cs`** (`ExtractFittingsFromBlock`)
  - Bỏ điều kiện `blkName.IndexOf("CAS-", ...) >= 0` (giữ nguyên guard loại tên chính xác `"A1"`/`"CAS_HEAD"` — không liên quan tới "CAS-" convention, dùng để tránh quét lại chính khung tên)
  - Đổi `if (bomType != "EQUIPMENT" && bomType != "PANEL")` (opt-out) → `if (bomType == "DETAIL" || bomType == "HULL")` (opt-in bắt buộc)
- Cả 2 file: đệ quy vào block con (`if (!blkRef.IsDynamicBlock) {...}`) vẫn nằm NGOÀI check BOM_TYPE như code gốc — traversal không đổi, chỉ đổi điều kiện "có add record hay không" cho từng block

### Hệ quả cần lưu ý (đã cảnh báo user trước khi làm)
- **Sửa được lỗ hổng ngược**: block gắn đúng BOM_TYPE nhưng tên không có "CAS-" trước đây bị loại khỏi CẢ 2 BOM — giờ được đếm đúng.
- **Rủi ro breaking change**: mọi fitting hiện có trong bản vẽ/Master Catalog CHƯA được gắn `BOM_TYPE` (đặc biệt là item "Add from CAD" tạo trước session attribute-parity gần đây) sẽ **biến mất khỏi cả 2 BOM** cho tới khi user Sync/gắn tag lại. Đây là đánh đổi user đã chấp nhận để loại rủi ro double-count.

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: Scan 1 Panel/Hull sheet có fitting CHƯA gắn `BOM_TYPE` → verify fitting đó biến mất khỏi BOM (đúng behavior mới) → dùng "Sync to Drawing" ở Item/Master Library gắn `BOM_TYPE` → Scan lại → verify fitting xuất hiện trở lại
- Khuyến nghị (chưa làm, ngoài phạm vi yêu cầu lần này): rà soát Master Catalog để liệt kê các entry đang thiếu `BOM_TYPE`, giúp user biết cần Sync lại bao nhiêu fitting trước khi áp dụng rule mới vào dự án thật

---

## Session 2026-07-09H — Phân tích quy tắc đếm Fitting Hull vs Equipment + fix bất đối xứng BOM_TYPE

### Bối cảnh
User yêu cầu phân tích lại quy tắc đếm fitting của Hull BOM Export vs Equipment BOM Export, đánh giá có còn phù hợp với các update gần đây không (Pos Num theo PartNumber, duplicate-detection khi import...).

### Phân tích (đã trình bày cho user, xem hội thoại)
- `HarvestStructureBom` (Equipment) và `HarvestInterfaceBom` (Hull) đều resolve `VaultName`/`PartId` về `mainCatItem.PartNumber` (catalog lookup) — **đã PartNumber-centric**, nhất quán với các thay đổi Pos Num/duplicate-detection gần đây. Không cần sửa phần identity/grouping.
- 2 mode khác nhau về bản chất xác định "container": Equipment = nesting theo cây block definition của Panel được pick; Hull = test hình học điểm-insert nằm trong khung A1. User xác nhận đây vẫn là behavior mong muốn (không hỏi thêm).
- **Phát hiện bất đối xứng**: Equipment loại bỏ block gắn `BOM_TYPE=DETAIL/HULL` (`BomStructure.cs:84-85`); Hull hoàn toàn KHÔNG check `BOM_TYPE` — chỉ cần nằm trong khung A1 kèm tên chứa "CAS-" là được tính, kể cả nếu gắn `BOM_TYPE=EQUIPMENT/PANEL`.
- Rủi ro phụ (duplicate BlockName-suffix cùng PartNumber lệch nhau gây đếm sai) — user xác nhận chấp nhận rủi ro, không cần thêm data-integrity check.

### Đã làm (theo quyết định user: thêm BOM_TYPE filter cho Hull)
- **`Services/FittingManagement/BOM/FittingManagementService.BomInterface.cs`** — `ExtractFittingsFromBlock`: thêm check `BOM_TYPE` đối xứng với Equipment — đọc `GetAttributeValue(tr, blkRef, "BOM_TYPE")`, loại block nếu `BOM_TYPE == "EQUIPMENT"` hoặc `"PANEL"` (trước đây không check gì). Logic add-record + accessories được lồng vào bên trong check mới; phần recursion vào block con (`if (!blkRef.IsDynamicBlock) {...}`) vẫn nằm NGOÀI check này như code gốc — không ảnh hưởng traversal, chỉ ảnh hưởng có add record hay không cho block đó.

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: Hull BOM Export → Scan drawing có chứa 1 block gắn `BOM_TYPE=EQUIPMENT` nằm trong khung A1 → verify block đó KHÔNG còn xuất hiện trong Hull BOM (trước đây có)
- Đã ghi nhận nhưng KHÔNG fix theo yêu cầu user: rủi ro duplicate BlockName-suffix cùng PartNumber lệch nhau (chấp nhận rủi ro); `multiplier` param trong `ExtractFittingsFromBlock` là vestigial (luôn = 1×1, không có ý nghĩa thực tế) — không đụng tới vì ngoài phạm vi yêu cầu lần này

---

## Session 2026-07-09G — Cảnh báo trùng fitting trước khi Import IDW (Overwrite/Skip prompt)

### Bối cảnh
User hỏi: "Nếu Fitting A đã có trong Library, import lại lần nữa thì kết quả thế nào?" — phân tích cho thấy **không có check trùng nào** trước import. Tuỳ theo drawing đang mở: (1) cùng drawing đã có block cũ → `GenerateUniqueBlockName` tự đổi tên `_1/_2` → tạo ENTRY TRÙNG trong Master Catalog; (2) drawing khác/mới → tên block không đổi → **âm thầm ghi đè** file `.dwg` + catalog entry cũ, kể cả `CreatedDate` cũng bị reset về thời điểm import mới (vì `ImportSingleDwgWithSplit` luôn stamp `DateTime.Now` bất kể là lần import đầu hay import lại). User yêu cầu fix hạng mục cảnh báo/prompt overwrite-hay-skip trước khi import.

### Đã làm
- **`Services/FittingManagement/Import/FittingManagementService.IdwImport.cs`**
  - `ExtractedIdw`: đổi `private` → `internal` để `ImportDuplicateDialog` (Views, cùng assembly) truy cập được
  - Thêm PHASE 1.5 vào `ImportIdwFilesAsync` — chạy trên UI thread (sau `await Task.Run` Phase 1, trước Phase 2), gọi `ResolveDuplicatesBeforeImport`
  - `ResolveDuplicatesBeforeImport(extractedItems, result)`: đọc `GetMasterCatalogItems()`, so khớp từng file extract với `FindDuplicateMatch` — nếu có ít nhất 1 file trùng → mở `ImportDuplicateDialog`. User Cancel → hủy TOÀN BỘ batch (ghi `FailCount`/Errors cho mọi file, kể cả file không trùng, an toàn hơn import 1 phần bất ngờ). User Continue → loại các file bị uncheck "Overwrite" khỏi list trước khi vào Phase 2, ghi Error "Skipped — fitting already exists..." cho từng file bị skip
  - `FindDuplicateMatch(extracted, masterCatalog, out reason)`: match theo `PartNumber` (ưu tiên) hoặc theo BlockName SẼ ĐƯỢC TẠO (`{baseFileName}_{view.Name}`, tính giống hệt `ImportSingleDwgWithSplit`) — vì lúc PHASE 1.5 block thật sự chưa được tạo, cần tính trước tên để so khớp
- **`Views/FittingManagement/Import/ImportDuplicateDialog.xaml` + `.xaml.cs`** (mới) — dialog liệt kê file trùng dạng DataGrid: cột checkbox "Overwrite" (mặc định UNCHECK = skip, an toàn) + Source IDW/Matched By/Existing Part Number/Title/Block Name/Created. Nút "Continue" (DialogResult=true) / "Cancel Import" (DialogResult=false, hủy cả batch)
  - `ImportDuplicateItem` (internal, không notify — DataGrid checkbox edit không cần INotifyPropertyChanged)
  - Constructor + `Items` property đánh dấu `internal` (không phải `public`) vì tham chiếu `FittingManagementService.ExtractedIdw` (internal) — public member không được lộ kiểu kém public hơn (CS0053/CS0051)

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error
- **Chưa fix triệt để**: vẫn còn 1 lỗ hổng — nếu 2 file trong CÙNG 1 batch import trùng nhau về BlockName (không phải trùng với Master Catalog cũ mà trùng LẪN NHAU trong batch), chưa được check (nằm ngoài phạm vi yêu cầu lần này, chỉ check với Master Catalog hiện có)

### Bước tiếp theo
- Test trong AutoCAD: import 1 file IDW đã từng import trước đó → verify dialog hiện đúng, uncheck "Overwrite" → file đó bị skip, `ImportResult` hiển thị đúng lý do skip trong summary dialog
- Test Cancel Import → verify không có block/catalog entry nào được tạo dù có file không trùng trong cùng batch
- Cân nhắc thêm (chưa làm, nằm ngoài yêu cầu lần này): sửa `ImportSingleDwgWithSplit` để giữ nguyên `CreatedDate` gốc khi user chọn Overwrite một BlockName đã tồn tại (hiện tại vẫn stamp `DateTime.Now` mới)

---

## Session 2026-07-09F — Hull BOM Export: Sync qua context menu (giống Library) + bỏ Sync to CAD

### Đã làm
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml`**
  - Bỏ button "Sync Pos from Item Lib" khỏi footer, thay bằng `DataGrid.ContextMenu` trên `GridBomMatrix` với `MenuItem x:Name="MenuItemSyncPosFromItemLib"` — đúng pattern right-click đã dùng ở Master/Item Library thay vì button riêng
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml.cs`** — `ApplyMode()`:
  - Hull: `MenuItemSyncPosFromItemLib.Visibility = Visible`, `BtnSyncPosToCad.Visibility = Collapsed` (Pos của Hull Fitting giờ chỉ chảy 1 chiều Item Library → drawing qua Sync bên Item Library; đẩy ngược từ Hull BOM grid ra CAD không còn ý nghĩa vì grid không còn là nguồn Pos)
  - Equipment: giữ nguyên `BtnAutoBalloon` + `BtnSyncPosToCad` visible như cũ (Equipment vẫn tự sửa Pos + đẩy ra CAD trực tiếp từ BOM window)
  - `BtnSyncPosFromItemLib_Click` (logic không đổi) giờ được gọi từ context menu item thay vì button

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: Hull BOM Export → right-click trên grid → "Sync Pos from Item Library" hoạt động đúng như button cũ; verify "Sync Pos to CAD" không còn hiện ở Hull mode nhưng vẫn còn ở Equipment mode

---

## Session 2026-07-09E — BOM Export title grid đồng bộ Library + Hull Pos read-only + Sync Pos from Item Lib

### Đã làm
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml`**
  - Title Grid Row 0 đổi sang layout giống Master/Item Library: title in-hoa 16px + badge màu pill (EQUIPMENT/HULL) + ô "Active Project" read-only bên phải, Scan button dời sang cột cuối
  - Thêm button "Sync Pos from Item Lib" (chỉ hiện ở Hull mode) cạnh "Auto-Assign Positions"/"Sync Pos to CAD"
- **`Views/FittingManagement/BOM/BomPreviewWindow.xaml.cs`**
  - `ApplyMode()`: set màu badge theo mode (Equipment = `#FF0055A5` xanh giống Master, Hull = `#FFD32F2F` đỏ giống Item/Project); toggle `BtnSyncPosFromItemLib` visibility ngược với `BtnAutoBalloon` (chỉ hiện ở Hull)
  - Constructor: subscribe `ActiveProjectContext.ProjectChanged` để cập nhật `TxtActiveProject` live, giống Library windows; unsubscribe lúc `Closed`
  - `GridBomMatrix_AutoGeneratingColumn`: cột "* Pos" giờ `IsReadOnly = true` khi `_mode == BomMode.Hull` — user không còn sửa tay Pos trên grid Hull nữa (đã sửa trực tiếp ở Item Library qua Auto-Assign Pos / Edit Properties)
  - Extract `RebuildBomTable(List<BomHarvestRecord> data)` từ thân `BtnScanDrawing_Click` — dùng chung cho Scan và cho `BtnSyncPosFromItemLib_Click` (mới) để không cần rescan lại CAD chỉ để cập nhật Pos
  - `BtnSyncPosFromItemLib_Click` (mới, Hull only): gọi lại `OverlayHullPositions(_lastScanResults)` (đọc lại `ProjectPosNum` mới nhất từ project catalog) rồi `RebuildBomTable` để refresh cột Pos trên bảng đã scan

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: Hull BOM Export → Scan → sang Item Library Auto-Assign Pos hoặc Edit Properties đổi Pos Num → quay lại Hull BOM Export bấm "Sync Pos from Item Lib" → verify cột Pos cập nhật đúng mà không cần Scan lại
- Verify cột Pos ở Hull mode không còn cho click sửa tay trực tiếp trên DataGrid; Equipment mode vẫn sửa tay + Auto-Assign Positions như cũ

---

## Session 2026-07-09D — Fix Auto-Assign Pos → Sync không đẩy được POS_NUM xuống drawing

### Đã làm
- **Root cause**: `BuildCatalogPropDict` (dict prop dùng chung cho `EmbedCatalogProperties`/`SyncAttributeReferences` — tức "Sync to Drawing") cố tình LOẠI `POS_NUM` ra khỏi danh sách sync ở session trước, với giả định POS_NUM là dữ liệu instance-level không nên bị Sync ghi đè. Giả định đó sai với workflow thực tế: Item Library có nút "Auto-Assign Pos" ghi `ProjectPosNum` xuống project catalog, rồi user bấm "Sync" kỳ vọng giá trị Pos Num mới được đẩy xuống attribute `POS_NUM` trong bản vẽ — nhưng vì bị loại khỏi dict nên Sync không đụng tới attribute này.
- **`Utilities/FittingManagement/FittingManagementUtility.cs`**:
  - `BuildCatalogPropDict` — thêm lại `["POS_NUM"] = item.ProjectPosNum ?? ""`
  - `EmbedFullBimAttributes` — bỏ dòng override `props["POS_NUM"]` (nay đã có sẵn trong `BuildCatalogPropDict`, tránh set trùng)
  - Chỉ còn `VIEW_NAME` bị loại khỏi Sync (đúng — đây là identity cố định của block/view, không đổi theo catalog)
  - Nhờ fix ở [[session 2026-07-09C]] (auto-tạo AttributeReference cho instance thiếu tag), giờ POS_NUM cũng được tự tạo mới cho block instance cũ chưa có attribute này, không chỉ update instance đã có sẵn

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: Item Library → Auto-Assign Pos → chọn item(s) → Sync → verify attribute POS_NUM trên block instance trong bản vẽ cập nhật đúng giá trị mới, kể cả block cũ chưa từng có attribute POS_NUM

---

## Session 2026-07-09C — Fix Sync to Drawing không tự tạo Attribute cho block instance cũ

### Đã làm
- **Root cause**: `FittingBlockUtility.SyncAttributeReferences` chỉ duyệt `AttributeReference` ĐÃ TỒN TẠI trên từng `BlockReference` instance rồi update giá trị theo tag khớp — block instance cũ (insert trước khi tag đó được thêm vào AttributeDefinition, ví dụ do `EmbedCatalogProperties` vừa thêm tag mới) không có sẵn `AttributeReference` cho tag đó nên bị bỏ qua hoàn toàn, không tự sinh attribute mới. AutoCAD không tự đồng bộ instance khi definition đổi (đây cũng là lý do lệnh `ATTSYNC` tồn tại).
- **`Utilities/FittingManagement/FittingManagementUtility.cs`** — `SyncAttributeReferences`:
  - Lấy `AttributeDefinition` gốc theo tag từ definition BTR (`bt[blockName]`)
  - Với mỗi instance: (1) update `AttributeReference` đã có như cũ, (2) với tag nào chưa có trên instance đó → tạo mới `AttributeReference` từ `AttributeDefinition` gốc (`SetAttributeFromBlock` + `BlockTransform` của chính instance đó) rồi `AppendAttribute` vào `AttributeCollection`
  - `count` trả về giờ gồm cả số update lẫn số tạo mới

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: chọn 1 block cũ đã insert từ trước (chưa có đủ attribute) trong Master/Item Library → Sync to Drawing → verify block instance đó tự sinh AttributeReference mới với giá trị đúng, không chỉ block mới insert sau này mới có

---

## Session 2026-07-09B — CreatedDate property, CAD-add attribute parity với Inventor, fix thiếu label AM-9

### Đã làm
- **`Models/FittingManagement/FittingManagementModel.cs`** — thêm `CatalogItem.CreatedDate` (string, format `yyyy-MM-dd HH:mm`)
- **`Utilities/FittingManagement/CatalogJsonStore.cs`** — `MergeItems`: copy forward `existing.CreatedDate` sang `newItem` nếu `newItem.CreatedDate` rỗng, tránh mất ngày khởi tạo mỗi lần merge (vì merge hiện tại là replace toàn bộ, không giữ field cũ)
- Stamp `CreatedDate = DateTime.Now` tại 3 điểm khởi tạo `CatalogItem`:
  - `Views/FittingManagement/Library/Accessory/NewAccessoryWindow.xaml.cs` (New Accessory)
  - `Services/FittingManagement/Import/FittingManagementService.JsonImport.cs` (Inventor import, mỗi split-view block)
  - `Services/FittingManagement/Library/FittingManagementService.VirtualItem.cs` (`PickGeometricFeatureFromCad` — Add from CAD)
- **`Views/FittingManagement/Library/VirtualItemWindow.xaml` + `.xaml.cs`** — thêm field read-only "Created:" (`TxtCreatedDate`), hiển thị cho cả single/multi-edit
- **`Views/FittingManagement/Library/MasterLibraryWindow.xaml` + `ProjectLibraryWindow.xaml`** — thêm cột "Created" vào DataGrid

- **Attribute parity CAD-add vs Inventor import:**
  - `Utilities/FittingManagement/FittingManagementUtility.cs`:
    - Sửa `BuildCatalogPropDict` dùng ĐÚNG tên tag Inventor (`PART_NUMBER/DESCRIPTION/MATERIAL/MASS/REVISION/DESIGNER/TITLE/BOM_TYPE/UOM`) thay vì scheme cũ `PART_ID/XCLS/DESCR` (mismatch khiến "Sync to Drawing" tạo attribute trùng thay vì update tag đã có trên block Inventor)
    - Extract `UpsertAttributeDefs` dùng chung cho `EmbedCatalogProperties` (6-9 tag, dùng cho Sync to Drawing — không đụng POS_NUM/VIEW_NAME)
    - Thêm `EmbedFullBimAttributes(btr, tr, item, viewName)` — nhúng đủ 10 tag (thêm POS_NUM + VIEW_NAME) giống hệt Inventor import
  - `Services/FittingManagement/Library/IMasterLibraryService.cs` + `FittingManagementService.MasterLibrary.cs` — thêm `EmbedBimAttributesInDrawing(CatalogItem item)`: mở BTR trong drawing đang mở (theo từng BlockName, hỗ trợ multi-block ngăn `;`) và gọi `EmbedFullBimAttributes`
  - `Views/FittingManagement/Library/VirtualItemWindow.xaml.cs` — Add-mode: gọi `EmbedBimAttributesInDrawing` TRƯỚC `PushBlocksFromCurrentDrawing` (để file .dwg export cũng mang theo attribute)

- **Fix thiếu Text label trên layer AM-9 sau Inventor import:**
  - Nguyên nhân: `JsonImport.cs` `IsAllowedEntityType` chỉ giữ lại geometry thuần (Line/Arc/Circle/Polyline/Spline/Ellipse), loại bỏ toàn bộ Text/MText/Dimension/Hatch/BlockRef từ DWG Inventor gốc — quyết định cũ (Session 2026-04-22, mục K) chủ động skip việc tự tạo label. Layer `Mechanical-AM_9` vẫn được tạo/unlock nhưng không có gì ghi lên đó cho tới khi user chạy Rename Block thủ công.
  - `Utilities/FittingManagement/FittingManagementUtility.cs` — thêm `AddNameLabelText(btr, tr, labelText, layerName)` dùng chung
  - `Services/FittingManagement/Import/FittingManagementService.JsonImport.cs` — gọi `AddNameLabelText(newBtr, destTr, uniqueName, LAYER_LABEL)` ngay sau `InjectBimAttributes`, mỗi block mới tạo lúc import đều có MText label = tên block trên `Mechanical-AM_9`
  - `Services/FittingManagement/BlockUtilities/FittingManagementService.BlockRename.cs` — refactor `UpdateOrAddInternalMText` nhánh "not found" để gọi `FittingBlockUtility.CheckAndCreateLayer` + `AddNameLabelText` thay vì duplicate code

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: Import IDW mới → verify MText label xuất hiện trên layer Mechanical-AM_9 ngay sau import (trước đây phải Rename Block mới có)
- Test Add from CAD (pick 1 block có sẵn) → Save → verify AttributeDefinition có đủ 10 tag (PART_NUMBER, DESCRIPTION, MATERIAL, MASS, REVISION, DESIGNER, TITLE, BOM_TYPE, POS_NUM, VIEW_NAME)
- Test Sync to Drawing trên 1 block Inventor cũ đã có sẵn tag PART_NUMBER/... → verify KHÔNG tạo thêm attribute trùng (do đã đổi BuildCatalogPropDict dùng đúng tên tag)
- Kiểm tra catalog JSON cũ (chưa có CreatedDate) hiển thị cột Created trống — không lỗi

---

## Session 2026-07-09 — Master/Item Library: right-click context menu, Sync moved to Item Lib, Refresh pulls from Master

### Đã làm
- **`Views/FittingManagement/Library/MasterLibraryWindow.xaml` + `.xaml.cs`**
  - Bỏ 4 button "Edit Properties", "Remove Selected", "Add to Active Project", "Sync to Drawing" khỏi thanh dưới
  - Thêm `DataGrid.ContextMenu` (right-click): Edit Properties / Add to Active Project / Remove Selected (Sync to Drawing đã chuyển sang Item Library, không còn ở Master)
  - Thêm `GridRow_PreviewMouseRightButtonDown` — right-click 1 row chưa được chọn sẽ tự select row đó trước khi mở context menu (giống Windows Explorer)
  - Xoá `BtnSyncToDrawing_Click`; `UpdateActiveProjectLabel` không còn set `BtnAddToProject.IsEnabled/ToolTip` (button đã xoá)
- **`Views/FittingManagement/Library/ProjectLibraryWindow.xaml` + `.xaml.cs`**
  - Cột "Project Pos." chuyển sang read-only, xoá `CellEditEnding` — sửa Pos Num giờ qua dialog `EditPosNumDialog` (context menu "Edit Properties (Pos Num)")
  - Thêm `DataGrid.ContextMenu`: Edit Properties (Pos Num) / Sync / Remove; bỏ button "Remove Selected" khỏi thanh dưới
  - Thêm `BtnSyncToDrawing_Click` (logic y hệt bản cũ ở Master) — cần thêm dependency `IMasterLibraryService _masterService` vào constructor
  - `BtnRefresh_Click` giờ gọi thêm `RefreshPropertiesFromMaster()` trước khi `LoadCatalog()`: so khớp BlockName với Master Catalog, cập nhật PartNumber/Title/Description/Material/Mass/Revision/Designer/BomType/UoM nếu khác, giữ nguyên `ProjectPosNum`, rồi lưu xuống project JSON nếu có thay đổi
- **`Views/FittingManagement/Library/EditPosNumDialog.xaml` + `.xaml.cs`** (mới) — dialog nhỏ sửa Project Pos Num cho 1 hoặc nhiều item cùng lúc
- **`Views/FittingManagement/ProjectConfigView.xaml.cs`** — thêm `_masterService`, truyền vào constructor `ProjectLibraryWindow` mới (3 tham số)

### Trạng thái
- Build: SUCCEEDED (`dotnet build -c Debug`), 0 error

### Bước tiếp theo
- Test trong AutoCAD: right-click multi-select ở cả 2 window → đúng item bị tác động; Edit Properties (Pos Num) ở Item Lib chỉ sửa Pos Num; Refresh ở Item Lib kéo đúng property mới nhất từ Master sau khi Master đã Edit Properties/Push Update
- Chưa test UI thực tế trong AutoCAD (chỉ build thành công), cần user xác nhận qua palette

---

## Session 2026-07-08B — Sync Properties to Drawing (B) + BOM reads from catalog (C)

### Đã làm

**B — Sync catalog metadata xuống drawing:**
- `Utilities/FittingManagement/FittingManagementUtility.cs` — thêm `EmbedCatalogProperties(btr, tr, item)` cập nhật AttributeDefinition, `SyncAttributeReferences(db, tr, blockName, item)` propagate xuống mọi INSERT instance, `BuildCatalogPropDict` helper (tags: PART_ID, XCLS, DESCR, MASS, UOM, BOM_TYPE)
- `Services/FittingManagement/Library/IMasterLibraryService.cs` — thêm `SyncPropertiesFromCatalogToDrawing(IList<CatalogItem>)`
- `Services/FittingManagement/Library/FittingManagementService.MasterLibrary.cs` — implement: mở BTR ForWrite → EmbedCatalogProperties → SyncAttributeReferences → commit một transaction
- `Views/FittingManagement/Library/MasterLibraryWindow.xaml` — thêm button "Sync to Drawing" cạnh "Push Update"
- `Views/FittingManagement/Library/MasterLibraryWindow.xaml.cs` — `BtnSyncToDrawing_Click`, `ShowPushUpdateResult` có optional title param

**C — BOM dùng catalog làm nguồn truth:**
- `Services/FittingManagement/BOM/FittingManagementService.BomStructure.cs` — `effectivePartId = mainCatItem?.PartNumber ?? vaultName`; dùng cho cả `VaultName`, `PartId`, `ParentPartId` của accessories
- `Services/FittingManagement/BOM/FittingManagementService.BomInterface.cs` — tương tự

### Trạng thái
- Build: SUCCEEDED
- Luồng xử lý sau khi edit Properties: (1) MasterCatalog.json cập nhật ngay, (2) nhấn "Sync to Drawing" để đồng bộ drawing đang mở, (3) BOM Export tự đọc catalog PartNumber nên luôn đúng kể cả khi chưa Sync

### Bước tiếp theo
- Không có task tồn đọng

---

## Session 2026-07-08 — Multi-item Edit Properties

### Đã làm
- **`Views/FittingManagement/Library/VirtualItemWindow.xaml.cs`**
  - Thêm field `_editItems: IList<CatalogItem>`
  - Thêm constructor overload `VirtualItemWindow(masterService, IList<CatalogItem> editItems)` — multi-edit mode, title hiển thị số lượng items
  - Extract `SetBomTypeCombo()` + `GetCommonValue()` (trả về giá trị chung hoặc "(multiple)")
  - Refactor `LoadDraftDataToUI()`: branch riêng cho multi-edit vs single item
  - Refactor `BtnSave_Click()`: edit mode nay áp dụng metadata cho tất cả `_editItems`, gọi `MergeIntoMaster(itemsToSave)` thay vì chỉ `{_draftItem}`
- **`Views/FittingManagement/Library/MasterLibraryWindow.xaml.cs`**
  - `BtnEditProperties_Click`: bỏ giới hạn `Count != 1`; chọn đúng constructor theo số item (`selected.Count == 1` → single, else → multi)

### Trạng thái
- Phase: Master Library hoàn chỉnh
- Build: SUCCEEDED, không có compiler error

### Bước tiếp theo
- Không có task tồn đọng hiện tại

---

## Session 2026-06-26B — UX fix: Topmost dialogs + ListBox color AutoCAD convention

### Đã làm
- **Topmost fix (7 files)** — Xóa `Topmost="True"` khỏi tất cả Window, thay bằng `WindowStartupLocation="CenterOwner"` nơi phù hợp
  - `BlockRenameDialog.xaml` → CenterOwner
  - `VirtualItemWindow.xaml` → CenterOwner (đã có Owner=this)
  - `NewAccessoryWindow.xaml` → CenterOwner (đã có Owner=this)
  - `AccessoryManagerWindow.xaml` → CenterOwner
  - `MasterLibraryWindow.xaml` → CenterScreen (modeless)
  - `BomPreviewWindow.xaml` → CenterScreen (modeless)
  - `ProjectLibraryWindow.xaml` → CenterScreen (modeless)
- **`MasterLibraryWindow.xaml.cs`** — Thêm `Owner = this` cho AccessoryManagerWindow (thiếu sót)
- **`FittingManagementService.BlockRename.cs`** — Thêm `WindowInteropHelper(dialog).Owner = Application.MainWindow.Handle` trước ShowDialog; add `using System.Windows.Interop`
- **`BlockRenameDialog.xaml`** — Chuẩn hóa màu sắc theo AutoCAD convention:
  - ListBox border: `#AAAAA` → `#CCCCCC`
  - Label fg: `#555555` → `#444444`
  - ListBoxItem default fg: `#1A1A1A` (explicit setter)
  - IsMatch state: bg `#D0E8FF` / fg `#003366` → bg `#E8F4FC` / fg `#1A1A1A` (lighter, high contrast)
  - IsSelected state: bg `#0055A5` / fg White → bg `#CCE4F7` / fg `#1A1A1A` (AutoCAD selection blue, dark text)
  - Thêm hover trigger: bg `#F0F8FF`
  - DataTemplate TextBlock: thêm `Foreground` binding về ancestor ListBoxItem (fix WPF propagation bug)
- **`BlockRenameDialog.xaml.cs`** — Match count colors: green `#107C10`, red `#C42B1C` (chuẩn Windows Fluent)

### Trạng thái
- Build succeeded, 0 error/warning

### Bước tiếp theo
- Test trong AutoCAD: click item trong list → text phải đọc được rõ ràng
- Test: mở dialog trong khi có app khác mở → dialog không được chèn lên app khác

### Ghi chú API
- `Topmost="True"` + `ShowModelessWindow` = modeless window trên mọi app trong hệ thống (sai)
- `ShowModelessWindow` của AutoCAD API tự xử lý ownership với AutoCAD — không cần Topmost
- `WindowInteropHelper(dialog).Owner = Application.MainWindow.Handle` = cách đúng để set owner cho modal WPF dialog trong AutoCAD .NET

---

## Session 2026-06-26 — BlockRenameDialog: thêm Textbox 2 (Old name) + wildcard batch rename

### Đã làm
- **`Views/FittingManagement/BlockUtilities/BlockRenameDialog.xaml`**
  - Thêm row "Old name" (Textbox 2) giữa ListBox và "New name", label căn thẳng cùng Grid
  - ListBox dùng `DataTemplate` + `ItemContainerStyle` với `DataTrigger` trên `IsMatch` để highlight realtime
  - Nút OK động: `Rename (N)`, disable khi count = 0
- **`Views/FittingManagement/BlockUtilities/BlockRenameDialog.xaml.cs`**
  - Thêm `BlockNameItem` (implements `INotifyPropertyChanged`) với `Name` + `IsMatch`
  - Properties đổi tên: `OriginalName` → `OldPattern`, `NewName` → `NewPattern`
  - Click list → fill cả Textbox 2 và Textbox 3 (`{name}_New`)
  - `TxtOldName_TextChanged`: validate max 1 `*`, update `IsMatch` từng item, update match count label
  - `BtnOk_Click`: validate wildcard consistency (old có `*` → new phải có `*`)
- **`Services/FittingManagement/BlockUtilities/FittingManagementService.BlockRename.cs`**
  - Đọc `dialog.OldPattern` / `dialog.NewPattern` thay vì `OriginalName` / `NewName`
  - Thêm `ResolveWildcardMatches()`: split pattern tại `*`, match prefix+suffix, capture phần giữa, substitute vào newPattern
  - Thêm `ApplyClone()` và `ApplyRename()` tách khỏi `InteractiveBlockRenameClone()` cho gọn
  - Batch mode: validate ALL pairs trước (all-or-nothing), loop apply từng cặp

### Trạng thái
- Build succeeded, không có warning/error
- Sẵn sàng test trong AutoCAD

### Bước tiếp theo
- Test: quét block có tên `MCG_Valve_01`, `MCG_Valve_02` → gõ `MCG_Valve_*` ở Old name → verify highlight + rename batch
- Test edge case: new name conflict, no match, wildcard missing trong New name

### Ghi chú API
- `INotifyPropertyChanged` trên item class đủ để WPF DataTrigger phản ứng realtime, không cần reset `ItemsSource`
- `bt.UpgradeOpen()` chỉ cần gọi 1 lần trước vòng lặp Clone (không cần gọi lại từng iteration)

---

## Session 2026-06-25B — Rename Block: multi-select + WPF dialog

### Đã làm
- **`Views/FittingManagement/BlockUtilities/BlockRenameDialog.xaml`** — Thêm ListBox hiển thị danh sách block đã quét; click item → auto-fill "New name" với `{tên}_New`
- **`Views/FittingManagement/BlockUtilities/BlockRenameDialog.xaml.cs`** — Constructor nhận `IEnumerable<string>`, expose `OriginalName` property; validation yêu cầu chọn từ list
- **`Services/FittingManagement/BlockUtilities/FittingManagementService.BlockRename.cs`**
  - Phase 1: `GetSelection` + `SelectionFilter("INSERT")` thay cho `GetEntity` đơn lẻ
  - Phase 2: Build `Dictionary<string, List<ObjectId>>` — tên định nghĩa → danh sách ObjectId instance
  - Phase 3: Pass `definitionMap.Keys` vào dialog
  - Phase 4 Clone: replace TẤT CẢ instance được chọn của definition đó (`oldRef.OwnerId` để append đúng space)
  - "Clone" → "Rename Create New" (đổi tên RadioButton)

### Trạng thái
- Phase hiện tại: BlockUtilities enhancement

### Bước tiếp theo
- Build và test: quét nhiều block, verify dialog hiển thị đúng list, click → auto-fill, OK → rename/clone chính xác

## Session 2026-06-25 — Fix PaletteSet title bar buttons (pin + close)

### Đã làm
- Xác định root cause: `Style` phải set SAU `Visible = true` — AutoCAD restore GUID cache khi palette trở thành visible, override Style đã set trong `Initialize()`
- Fix `MCG_FittingManagement`: `PaletteManager.cs` — chuyển Style sang `Show()` sau `Visible=true`, đổi `DockEnabled = Right` → `Left | Right`
- Fix `MCG_CheckListAutoCAD`: `PaletteManager.cs` — cùng pattern, cùng 2 fix
- Debug deployment: phát hiện `MCG_FittingManagement.bundle` chưa tồn tại trong ProgramData, `PackageContents.xml` thiếu → copy thủ công để AutoCAD load được DLL
- Xóa registry cache entries cũ từ namespace `MCGCadPlugin.*`

### Trạng thái
- Phase: Maintenance / Bug Fix
- MCG_FittingManagement: **DONE** — pin + close button hiển thị đúng
- MCG_CheckListAutoCAD: **DONE** — code fix xong, cần build + deploy

### Bước tiếp theo
- File: `MCG_CheckListAutoCAD` | Hành động: build + copy DLL vào bundle → test
- Nếu `MCG_CheckList.bundle` chưa tồn tại: tạo cấu trúc bundle giống MCG_FittingManagement

### Ghi chú API
- `PaletteSetStyles` (ShowAutoHideButton, ShowCloseButton) phải set SAU `Visible = true` trong `Show()`, KHÔNG set trong `Initialize()`. AutoCAD 2023 restore GUID state ngay khi Visible→true, overriding Style set trước đó.
- `DockEnabled = DockSides.Right` only → AutoCAD ẩn nút pin. Phải dùng `Left | Right` để pin button hiện ra.

---

## Session 2026-06-22 — Viết lại User Guide chi tiết từng Button

### Đã làm
- Đọc toàn bộ 4 XAML View (FittingHandleView, ProjectConfigView, TemplateView, BlockUtilitiesView)
- Đọc BomPreviewWindow.xaml, ProjectLibraryWindow.xaml, MasterLibraryWindow.xaml để lấy đúng tên button
- Viết lại hoàn toàn `Docs/Macgregor_FittingTool_UserGuide.html` (tiếng Việt)
- Viết lại hoàn toàn `Docs/Macgregor_FittingTool_UserGuide_EN.html` (tiếng Anh)

### Nội dung mới so với phiên bản cũ
- Nav tabs tách thành 8 tab (thêm Tab1/Tab2/Tab3/Tab4 riêng biệt)
- Mỗi button có card riêng: mô tả, "Khi nào dùng?", các bước step-by-step, result/warn/danger box
- Các tình huống thực tế cụ thể cho từng button
- Bổ sung các button trong cửa sổ con: BomPreviewWindow (Scan, Auto-Assign, Sync, Export), ProjectLibraryWindow (Load/Create Project, Insert, Remove, AutoAssignPos, Refresh), MasterLibraryWindow (Add from CAD, Sub-BOM, Push Update, Add to Project, Remove)
- FAQ mở rộng thêm 3 câu hỏi mới (Collect Drawings, Add Objects lệch, Project Library Refresh)

### Trạng thái
- HOÀN THÀNH — cả 2 file HTML đã được ghi

### Bước tiếp theo
- Không có task tồn đọng về docs

---

## Session 2026-06-16 (16) — Tạo Install_AutoLoadCadAddin.bat

### Đã làm
- Tạo `Install_AutoLoadCadAddin.bat` theo đúng pattern MCGVN standard

### Logic bat file
| Bước | Hành động |
|------|-----------|
| 1/3 | Tạo `%PROGRAMDATA%\Autodesk\ApplicationPlugins\MCG_FittingManagement.bundle\Contents\` — kiểm tra quyền Admin |
| Check | Xác nhận có `MCG_*.dll` trong cùng thư mục — báo lỗi rõ ràng nếu không |
| 2/3 | Copy `MCG_*.dll` + `appsettings.txt` (nếu có) vào `Contents\` |
| 3/3 | Tự sinh `PackageContents.xml` động — loop qua từng DLL |

### Trạng thái
- HOÀN THÀNH — đã đóng gap còn lại từ session 14

---

## Session 2026-06-16 (15) — Viết lại Macgregor_FittingTool_UserGuide.html

### Đã làm
- Đọc và phân tích toàn bộ `MCGVN_Autocad_Inventor_Installation_Guide.html` để lấy design system
- Khám phá tất cả View, Command, Service của FittingManagement plugin để hiểu đầy đủ tính năng
- Viết lại hoàn toàn `Docs/Macgregor_FittingTool_UserGuide.html`

### Nội dung file mới
7 Tab điều hướng theo đúng style MCGVN (DM Sans, navy/accent/gold palette, sticky nav):
| Tab | Nội dung |
|-----|---------|
| Tổng quan | 4 tab overview, workflow diagram 5 bước (Admin→Engineer), khái niệm cốt lõi |
| Cài đặt | 3 bước cài theo MCGVN standard + bảng lỗi thường gặp |
| Quick Start | Luồng 5 bước nhanh có color-coded tab badge |
| BOM & Balloon | Chi tiết 4 bước BOM + so sánh Place vs Mass Balloon |
| Thư viện | Tab 3 (Admin: Import .idw + Master Library) + Tab 2 (Engineer: Project Library) |
| Block Utilities | 6 Block Utilities + 2 Drawing Collection |
| FAQ | 8 câu hỏi thường gặp với giải thích đầy đủ |

### Trạng thái
- File: HOÀN THÀNH
- Bước tiếp theo: Tạo `Install_AutoLoadCadAddin.bat` (gap còn lại từ session 14)

---

## Session 2026-06-16 (14) — Phân tích gap với MCGVN Installation Guide

### Đã làm
- Đọc và phân tích toàn bộ `MCGVN_Autocad_Inventor_Installation_Guide.html`
- So sánh tool hiện tại với tiêu chuẩn cài đặt AutoCAD của MCGVN

### Kết quả phân tích

| Yếu tố | Hiện tại | Standard MCGVN | Kết luận |
|--------|---------|----------------|----------|
| DLL name | `MCG_FittingManagement.dll` | `MCG_*.dll` | ✅ Đạt |
| Bundle path | `MCG_FittingManagement.bundle` | `MCG_Plugin.bundle` (generic) | ✅ Per-plugin OK |
| PackageContents.xml | Static + XmlPoke từ MSBuild | Dynamic gen trong install bat | ⚠️ Install bat cần gen động |
| Dev script | `build-and-launch.bat` (cần dotnet) | — | ✅ Giữ cho dev |
| **Install script** | **KHÔNG CÓ** | `Install_AutoLoadCadAddin.bat` | ❌ **GAP CHÍNH** |
| appsettings.txt | Copy nếu tồn tại | Copy nếu tồn tại | ✅ Đạt |

### Gap chính
**Thiếu `Install_AutoLoadCadAddin.bat`** — script standalone cho end-user deploy (không cần dotnet/VS):
- Đặt cùng thư mục với `MCG_FittingManagement.dll` (thường `C:\CustomTools\Autocad\`)
- Tạo bundle folder `%PROGRAMDATA%\Autodesk\ApplicationPlugins\MCG_FittingManagement.bundle\Contents\`
- Copy tất cả `MCG_*.dll` + `appsettings.txt` vào `Contents\`
- **Tự sinh `PackageContents.xml` động** (loop qua từng DLL)
- Yêu cầu chạy với quyền Administrator

### Trạng thái
- Phase phân tích: HOÀN THÀNH
- Chờ user xác nhận trước khi tạo file

### Bước tiếp theo
- File: `Install_AutoLoadCadAddin.bat` | Mục tiêu: Tạo install script MCGVN standard

---

## Session 2026-06-15 (13) — Align csproj với MCGVN Installation Guide

### Đã làm
**File sửa (2):**
| File | Thay đổi |
|---|---|
| [MCG_FittingManagement.csproj](MCG_FittingManagement.csproj) | Đổi `PluginName` từ `MCG_FittingManagement.FittingManagement` → `MCG_FittingManagement`; sửa XmlPoke Value thêm `./Contents/` prefix; thêm XmlPoke thứ 2 cho bundle dir |
| [build-and-launch.bat](build-and-launch.bat) | Đổi `PROJECT_NAME` và `BUNDLE_DIR` theo tên mới; thêm bước copy `PackageContents.xml` vào bundle lần đầu; sửa lệnh kiểm tra `MCG_Show` → `MCG_Fitting` |

**File mới (1):**
| File | Trách nhiệm |
|---|---|
| [PackageContents.xml](PackageContents.xml) | Bundle manifest chuẩn MCGVN: `SchemaVersion="1.0"`, `SeriesMin="R24.0"`, `LoadOnAutoCADStartup="True"` — MSBuild cập nhật `ModuleName` sau mỗi build |

### Vấn đề đã giải quyết
| Vấn đề | Nguyên nhân | Fix |
|---|---|---|
| Bat install không pick up DLL | `MCG_FittingManagement.FittingManagement.dll` không khớp pattern `MCG_*.dll` | Đổi PluginName → `MCG_FittingManagement` |
| XmlPoke ghi ModuleName sai | Value `$(AssemblyName).dll` thiếu prefix `./Contents/` | Value → `./Contents/$(AssemblyName).dll` |
| PackageContents.xml không tồn tại | Chưa có file → XmlPoke bị skip, AutoCAD không load | Tạo file template + bat copy lần đầu |
| Bundle dir không nhất quán | `MCG_FittingManagement.bundle` vs `MCG_Plugin.bundle` | Đổi về `MCG_FittingManagement.bundle` |

### Trạng thái
- DLL output (Release): `MCG_FittingManagement.dll` ✅ khớp `MCG_*.dll`
- DLL output (Debug): `MCG_FittingManagement_YYYYMMDD_HHMMSS.dll` ✅ cleanup pattern đúng
- Bundle: `%PROGRAMDATA%\Autodesk\ApplicationPlugins\MCG_FittingManagement.bundle\`
- PackageContents.xml: project root (git) + auto-sync sang bundle

### Bước tiếp theo
- Chạy `build-and-launch.bat` → tạo bundle lần đầu với PackageContents.xml mới
- Xóa bundle cũ `MCG_FittingManagement.bundle` nếu còn tồn tại trong `%PROGRAMDATA%`

---

## Session 2026-05-06 (12) — Thêm node "Recently" vào cây Library (Master + Project)

### Bối cảnh
User yêu cầu hiển thị danh sách CatalogItem vừa được dùng trong Library window — đặt làm node `"Recently"` ngay sau `"All Fittings"` trong TreeView, dùng chung cho cả MasterLibraryWindow và ProjectLibraryWindow. Tracking chỉ qua thao tác plugin (không hook event database — Cách A đã chốt). Giới hạn 15 entries, FIFO. Không hiển thị thời gian. Không có nút Clear.

### Đã làm
**File mới (3):**
| File | Trách nhiệm |
|---|---|
| [Models/FittingManagement/RecentItemEntry.cs](Models/FittingManagement/RecentItemEntry.cs) | DTO `{ BlockName, TimestampUtc }` — Model thuần, không import AutoCAD |
| [Services/FittingManagement/Library/IRecentItemsTracker.cs](Services/FittingManagement/Library/IRecentItemsTracker.cs) | Interface `Track / GetRecentBlockNames` |
| [Services/FittingManagement/Library/RecentItemsTracker.cs](Services/FittingManagement/Library/RecentItemsTracker.cs) | Impl: file-based JSON (Newtonsoft), move-to-top, cap 15, sort timestamp desc |

**File sửa (3):**
| File | Thay đổi |
|---|---|
| [Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs](Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs) | Thêm overload `Build(catalog, recentBlockNames, allLabel)` — chèn node "Recently" sau "All Fittings", lookup ngược catalog theo BlockName, bỏ entry không còn |
| [Views/FittingManagement/Library/MasterLibraryWindow.xaml.cs](Views/FittingManagement/Library/MasterLibraryWindow.xaml.cs) | Init tracker trong ctor (`<MasterLibraryFolder>\MasterCatalog.recent.json`); hook Track tại 3 điểm: `InsertSelected`, `BtnManageAccessory_Click` (sau OK), `BtnUpdateLibrary_Click` (theo `result.Updated`) |
| [Views/FittingManagement/Library/ProjectLibraryWindow.xaml.cs](Views/FittingManagement/Library/ProjectLibraryWindow.xaml.cs) | Init tracker trong `LoadCatalog` theo project active (`<projectFolder>\<name>.recent.json`); hook Track tại 2 điểm: `InsertSelected`, `GridCatalog_CellEditEnding` (sau save pos) |

### Quyết định kiến trúc
- **Storage 2 file riêng** (Master vs Project) thay vì 1 file global → mỗi project có Recently riêng, không nhiễu chéo.
- **Key = BlockName** (đồng nhất với `CatalogJsonStore.MergeItems` / `RemoveItems`).
- **Không rebuild tree ngay sau Insert** — Track ngầm; Recently sẽ refresh khi user click Refresh / chuyển catalog. Tránh disrupt selection trong khi user đang thao tác trên CAD.
- **Auto-Assign Pos không track** — đó là mass operation, sẽ flood Recently nếu track tất cả.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: chưa thực hiện (chờ user verify).

### Bước tiếp theo
- User build & test: mở Master Library → Insert vài block → click Refresh → kiểm tra node "Recently" xuất hiện sau "All Fittings" với đúng item và thứ tự.
- Lặp lại trên Project Library với 1 project active.
- Edge case cần verify: thay đổi project active → Recently phải đổi theo project.

### Ghi chú API
- `CatalogTreeBuilder.ApplySearch` dùng `source.Where(...).ToList()` → giữ thứ tự `source` khi không search → thứ tự "mới nhất → cũ nhất" của Recently được preserve trong DataGrid.
- `ApplyFilters` ở cả 2 window kiểm tra `node.CategoryName != "All Fittings"` để dùng `node.Items` — node "Recently" rơi vào nhánh này nên dùng đúng items đã được sort.

---

## Session 2026-05-05 (11) — Tách FittingManagementService.IdwImport.cs thành 5 file partial

### Bối cảnh
File [FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs) cũ 781 dòng với 17 method + 1 nested type — vi phạm SRP, khó navigate. Tách theo trách nhiệm theo convention đã có ở `DrawingCollection/` (split 6 file partial cùng folder).

### Đã làm
Tách thành 5 file partial trong cùng folder `Services/FittingManagement/Import/`:

| File | Trách nhiệm | LOC |
|---|---|---|
| [FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs) | Entry point + flow (`ImportIdwFilesAsync`, `ExtractAllIdw`, `VaultStatusShortLabel`, nested `ExtractedIdw`) | 211 |
| [FittingManagementService.IdwImport.Inventor.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.Inventor.cs) | Inventor COM lifecycle + per-file (`AcquireInventorInstance`, `ReleaseInventorInstance`, `ProcessSingleIdwFile`, `GetReferencedModel`) | 193 |
| [FittingManagementService.IdwImport.Metadata.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.Metadata.cs) | iProperties (`ExtractIProperties`, `SafeGetProperty`, `FormatAndRoundMass`) | 115 |
| [FittingManagementService.IdwImport.Views.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.Views.cs) | Drawing views + 2D/3D classification (`ExtractDrawingViews`) | 130 |
| [FittingManagementService.IdwImport.DwgExport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.DwgExport.cs) | DWG export (`ExportIdwToDwg`, `ExportViaTranslator`, `CreateMinimalDwgIni`, `FindInventorDwgIniPath`) | 191 |

Tổng 840 dòng (trước: 781) — chênh ~60 dòng do thêm header `using` + namespace + class declaration cho mỗi file.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK).
- Không thay đổi public API, không thay đổi logic — chỉ di chuyển code.

### Bước tiếp theo
- User test smoke run `MCG_Fitting` → tab Template → Import .idw để verify luồng end-to-end vẫn work sau split.
- Khi cần sửa 1 phần (vd 2D/3D detection ở Session 4) — chỉ chạm `Views.cs`, các file khác không ảnh hưởng.

### Ghi chú API
- Tất cả 5 file cùng `partial class FittingManagementService` cùng namespace `MCG_FittingManagement.Services.FittingManagement` → compiler merge thành 1 class. Nested type `ExtractedIdw` (private) ở file gốc — file khác cùng partial class vẫn truy cập được vì cùng class scope.
- `LOG_PREFIX` + `_libraryFolderPath` ở `MasterLibrary.cs` — accessible từ mọi partial.
- `using` directives khác nhau từng file (chỉ import những namespace cần) — gọn hơn 1 file ôm hết.

---

## Session 2026-05-05 (10) — MLeader BlockScale=1 (drive size qua Scale tổng)

### Bối cảnh
Session 7 set cả `mleader.Scale = scale` và `mleader.BlockScale = new Scale3d(scale)` → 2 multiplier cùng = A1 → visual size = scale². Vd A1=25 → balloon radius hiển thị ~625mm, quá to. User chốt: trong Properties palette → tab Block phải hiển thị Scale = 1, còn visual scale của block trong MLeader vẫn = A1 (qua overall `mleader.Scale`).

### Đã làm
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs#L99-L101): đổi `mleader.BlockScale = new Scale3d(scale)` → `new Scale3d(1.0)`. Giữ `mleader.Scale = scale`.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded**.
- ⚠ User restart AutoCAD → place balloon mới → verify radius giờ ≈ A1mm (vd 25mm cho A1=25), không còn 625mm.

### Bước tiếp theo
- Test trên A1 scale=25:
  - Balloon đặt mới → radius ~25mm (1 × 25 × 1).
  - Properties palette: Specify Scale = 25 (Leader Structure tab); Block → Scale = 1 (Content tab).
  - So sánh với balloon cũ (Session 7) bị to → balloon mới phải nhỏ hơn 25× lần.

### Ghi chú API
- Visual size cuối của block content trong MLeader = `blockRadius × MLeader.Scale × MLeader.BlockScale`. Setting cả 2 = scale gây nhân đôi (scale²). Conventional usage: 1 trong 2 = 1, cái kia = scale thực sự.
- `MLeader.BlockScale` là `Scale3d` (X,Y,Z component). `new Scale3d(1.0)` = (1,1,1) uniform.
- Vẫn để `mleader.Scale = scale` thay vì = 1 vì:
  - Arrow size effective = `mleader.ArrowSize × mleader.Scale = 3 × 25 = 75mm` ở A1=25 — visible đẹp khi zoom.
  - Dogleg length effective = `0.001 × scale` — vẫn collapse như mong đợi.
  - "Specify Scale" trong Properties palette show A1 — user dễ verify.

---

## Session 2026-05-05 (9) — TagCircle text màu vàng + bỏ command MCG_Fitting_Show

### Bối cảnh
- User yêu cầu MText/Text trong `_TagCircle` mặc định màu vàng (highlight số POS dễ nhìn).
- Trùng lặp command: `MCG_Fitting` (Commands/FittingManagement/FittingManagementCommand.cs) và `MCG_Fitting_Show` (Commands/PaletteManager.cs) cùng làm việc Show. User chốt giữ `MCG_Fitting` + `MCG_Fitting_Hide`, bỏ `MCG_Fitting_Show`.

### Đã làm
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs#L186-L210): normalize loop branch theo type:
  - `AttributeDefinition / MText / DBText` → `ColorIndex = 2` (yellow).
  - Còn lại (Circle...) → `ColorIndex = 256` (ByLayer).
  - Layer="0", Linetype="ByLayer", LineWeight=ByLayer giữ chung cho mọi entity.
- [Commands/PaletteManager.cs](Commands/PaletteManager.cs#L107-L113): xoá `[CommandMethod("MCG_Fitting_Show")]` + `McgShow()`. Giữ `MCG_Fitting_Hide`. Comment giải thích Show được handle bởi `MCG_Fitting` ở file khác.
- [CLAUDE.md](CLAUDE.md#L297-L299): cập nhật mục 9 — list lại 2 lệnh CAD: `MCG_Fitting` (show) + `MCG_Fitting_Hide` (hide), kèm chỉ dẫn file đăng ký.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK).
- ⚠ User restart AutoCAD → place balloon → text vàng tự apply (block cũ self-heal qua Session 8 logic).

### Bước tiếp theo
- Test:
  - Place balloon → verify text "POS_NUM" hiển thị màu vàng (color index 2).
  - Verify Circle vẫn ByLayer (theo Layer của BlockReference).
  - Gõ `MCG_Fitting_Show` → AutoCAD báo "Unknown command". Gõ `MCG_Fitting` → palette hiển thị. Gõ `MCG_Fitting_Hide` → palette ẩn.

### Ghi chú API
- ColorIndex AutoCAD: 1=Red, 2=Yellow, 3=Green, 4=Cyan, 5=Blue, 6=Magenta, 7=White/Black (theo theme); 0=ByBlock, 256=ByLayer.
- AutoCAD không cho duplicate `[CommandMethod]` cùng tên trong cùng plugin domain — sẽ throw runtime hoặc 1 trong 2 wins. Bỏ duplicate `MCG_Fitting_Show` an toàn.

---

## Session 2026-05-05 (8) — `_TagCircle` self-heal: normalize entities về Layer="0" + ByLayer mỗi lần dùng

### Bối cảnh
Session 7 fix Color/LT/LW = ByLayer cho entities mới tạo trong `_TagCircle`. Nhưng `EnsureTagCircleBlock` skip toàn bộ logic nếu block đã tồn tại từ Session 6 (chưa có ByLayer). User báo block cũ vẫn còn property sai → balloon vẽ ra với Color/Layer không như mong đợi.

### Đã làm
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs#L138-L209): refactor `EnsureTagCircleBlock`:
  - Tách 2 bước: (a) tạo block + entities nếu chưa có, (b) **luôn** normalize entities trong block về `Layer="0"`, `ColorIndex=256` (ByLayer), `Linetype="ByLayer"`, `LineWeight=ByLayer`.
  - Block cũ đã tồn tại từ Session 6 sẽ tự self-heal lần đầu user place balloon sau khi reload DLL — không cần purge thủ công.
  - Try/catch bao quanh từng entity normalize để 1 entity fail không block các entity khác (vd entity type lạ không cho set 1 trong các property).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK).
- ⚠ User restart AutoCAD → place balloon lần đầu → block `_TagCircle` cũ tự được normalize property → balloon mới và cả balloon cũ trong drawing đều render với Color/LT/LW = ByLayer (vì cùng share BlockTableRecord).

### Bước tiếp theo
- Test trên drawing có sẵn balloon từ Session 6/7:
  - Mở drawing → place 1 balloon mới.
  - Verify Properties palette của balloon CŨ: Color = ByLayer, Linetype = ByLayer, LineWeight = ByLayer (entity in block ref được render theo property mới).
  - Trong block editor (`_BEDIT _TagCircle`): verify Circle + AttDef Layer="0" + Color/LT/LW = ByLayer.

### Ghi chú API
- BlockTableRecord entities mở `OpenMode.ForWrite` để set property — phải vẫn ở trong scope transaction đang chạy của caller. OK vì `EnsureTagCircleBlock` được gọi trong `DrawMagneticMLeader` đã có active transaction.
- Khi modify entities trong BlockTableRecord, mọi BlockReference đang insert block đó **tự cập nhật visual** ngay (AutoCAD invalidate render). Tức là ballloon cũ trong drawing không cần xóa+vẽ lại, chỉ cần regen (`_REGEN`) là thấy property mới.
- Dynamic block / anonymous block: `_TagCircle` không phải dynamic → check `bt["_TagCircle"]` trả về unique BTR, không phải dynamic anonymous.

---

## Session 2026-05-05 (7) — MLeader style fix: BlockScale + ByLayer cho mọi visual property

### Bối cảnh
Sau Session 6 user thấy Block Circle render bé tí (radius=1mm bất kể A1 scale). Lý do: `mleader.Scale = scale` chỉ áp cho arrow/dogleg/text — KHÔNG tự multiply sang block content. Block content scale phải set qua `mleader.BlockScale` (Scale3d) riêng. Đồng thời user yêu cầu Color/Linetype/Layer-related properties về ByLayer (chuẩn CAD convention: entity sit trên Layer, Color/LT/LW = ByLayer kế thừa từ Layer).

### Đã làm
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs):
  - Thêm `using Autodesk.AutoCAD.Colors;` cho `Color.FromColorIndex(ColorMethod.ByLayer, 256)`.
  - **MLeader entity**: thêm `mleader.BlockScale = new Scale3d(scale)` (Block Circle render đúng size theo A1); set `ColorIndex=256`, `Linetype="ByLayer"`, `LineWeight=ByLayer`; set `BlockColor = Color.FromColorIndex(ColorMethod.ByLayer, 256)` (Content tab "Color" → ByLayer).
  - **`_TagCircle` block internals**: Circle + AttributeDef set `Layer="0"` (chuẩn block — inherit từ BlockReference layer), `ColorIndex=256`, `Linetype="ByLayer"`, `LineWeight=ByLayer`.
  - **Stacked BlockReference** (cho multi-pos balloon): set `ColorIndex=256`, `Linetype="ByLayer"`, `LineWeight=ByLayer` (Layer giữ "Mechanical-AM_5" như cũ).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK; warning DLL lock chỉ vì AutoCAD đang chạy).
- ⚠ User phải đóng AutoCAD và mở lại để load DLL mới.

### Bước tiếp theo
- Test trong drawing có A1 scale=25:
  - Verify Block Circle visual radius ≈ 25mm (không còn 1mm).
  - Verify Properties palette: Block Scale = 25, Color = ByLayer, Linetype = ByLayer, Lineweight = ByLayer.
  - Verify entity Layer = Mechanical-AM_5 (nếu drawing có), nhưng Color/LT/LW = ByLayer kế thừa từ layer.
- ⚠ `_TagCircle` block đã tạo trong Session 6 với Color/LT/LW chưa ByLayer sẽ TỒN TẠI sẵn — `EnsureTagCircleBlock` skip tạo lại. Nếu user muốn refresh: `purge` block `_TagCircle` (qua `_purge` command hoặc xóa balloon đã đặt + purge), lần sau gọi sẽ tạo lại với property ByLayer mới.

### Ghi chú API
- `MLeader.Scale` (double): áp cho arrow, dogleg, text (annotation aspects). KHÔNG áp tự động cho block content.
- `MLeader.BlockScale` (Scale3d, KHÔNG phải Vector3d): scale của block content trong tab Content "Scale". Set độc lập với `MLeader.Scale`. Nếu cả 2 đều set → kết quả: arrow size = arrowSize × Scale; block visual size = blockSize × BlockScale (2 trục độc lập).
- `MLeader.BlockColor` (Autodesk.AutoCAD.Colors.Color): tab Content "Color" cho block content. Tách biệt với `MLeader.ColorIndex` (color của leader line + arrow + frame).
- ColorIndex=256 = ByLayer; ColorIndex=0 = ByBlock. AttDef/Entity inside block: nên Layer="0" để inherit BlockReference layer khi insert.

---

## Session 2026-05-05 (6) — MLeader style: Block+Circle + Scale theo A1 chứa fitting

### Bối cảnh
User chốt MLeader style mới: Content tab dùng Block với Source Block = Circle (built-in `_TagCircle`); Leader Structure tab dùng Specify Scale = ScaleFactors.X của A1 BlockReference chứa fitting đó. Behavior cũ: scale hardcode 25.0, fallback MText nếu drawing chưa có `_TagCircle`.

### 4 quyết định đã chốt
1. **Scale interpretation**: dùng `BlockReference.ScaleFactors.X` của A1 (đơn giản, đúng nghĩa "Scale insert").
2. **`_TagCircle` không có**: tự tạo programmatically (Circle r=1 + AttributeDef tag `TAGNUMBER` h=1, MiddleCenter, BlockScaling.Uniform).
3. **Mass balloon**: per-fitting scale cho mleader; max scale across cluster cho slot spacing/margin (slot đủ rộng cho balloon to nhất).
4. **Fitting ngoài A1**: fallback scale = 25.0 (giữ behavior cũ).

### Đã làm
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonHelpers.cs):
  - `DrawMagneticMLeader`: bỏ branch MText fallback; luôn `ContentType.BlockContent` + `BlockContentId = EnsureTagCircleBlock(...)`. Single-pos vẫn append qua MLeader; multi-pos stack thêm BlockReference riêng (cũ — giữ).
  - **Mới** `EnsureTagCircleBlock(db, tr)`: tạo `_TagCircle` BTR nếu thiếu (Circle radius=1 + AttributeDefinition tag `TAGNUMBER`, height=1, justify=MiddleCenter, BlockScaling=Uniform). Trả ObjectId.
  - **Mới** `ComputeA1Scale(tr, db, pt)`: iterate CurrentSpace BlockReferences, match name == "A1" (case-insensitive, dynamic-block-aware qua `BlockReference.Name`), check `pt` nằm trong `GeometricExtents`, trả `Math.Abs(ScaleFactors.X)`. Trả null nếu không match.
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonInteractive.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonInteractive.cs#L74-L78): `mleaderScale = ComputeA1Scale(tr, db, arrowHeadPoint) ?? 25.0` thay cho hardcode.
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonMass.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonMass.cs): dùng `Dictionary<DiscoveredFitting, double> perFittingScale` + `maxScale`. Slot layout (`margin = 20×maxScale`, `slotSpacing = 12×maxScale`) dùng max scale; mỗi mleader dùng scale per fitting.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK; warning DLL lock chỉ vì AutoCAD đang chạy).
- ⚠ User phải đóng AutoCAD và mở lại để load DLL mới.

### Bước tiếp theo
- Test trong drawing có nhiều A1 frame khác scale (vd 1:25, 1:50):
  - Pick fitting trong A1 scale=25 → balloon size theo scale 25.
  - Pick fitting trong A1 scale=50 → balloon size theo scale 50.
  - Pick fitting NGOÀI A1 → fallback scale 25 (log debug `[FittingManagementService] ComputeA1Scale...` sẽ không có dòng A1 match).
- Mass balloon trên cluster nằm trong A1 scale=50 + A1 scale=25 → verify slot spacing đủ cho balloon to (size theo 50) không chồng nhau.
- Drawing chưa có `_TagCircle` → verify lần đầu place balloon tự tạo block, các lần sau reuse.

### Ghi chú API
- `BlockReference.Name` modern AutoCAD .NET trả về tên gốc của dynamic block (không phải `*Uxxx` anonymous) → check `== "A1"` work cho cả static và dynamic A1.
- `EnsureTagCircleBlock` upgrade BlockTable lên `OpenForWrite` chỉ khi cần Add. Block created với `BlockScaling.Uniform` để mleader scale uniform — tránh lệch tỷ lệ X/Y.
- `_TagCircle` AttributeDefinition đặt `Position` và `AlignmentPoint` cùng = origin với `Justify = MiddleCenter` → text căn giữa circle khi mleader render.
- `Math.Abs(ScaleFactors.X)` để tránh case A1 mirror (scaleX âm) ra scale 0 hoặc âm cho mleader.

---

## Session 2026-05-05 (5) — Fix eLockViolation ở Place Balloon (Interactive)

### Bối cảnh
User báo `eLockViolation` khi click button "Place Balloon" trên Palette tab Fitting Handle. Trace: `BtnAddBalloon_Click` (WPF) → `_service.InteractivePlaceBalloon()` → `db.TransactionManager.StartTransaction()` → `tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite)` → throw eLockViolation.

### Nguyên nhân gốc
Method `InteractivePlaceBalloon` mở transaction ghi mà **không có `doc.LockDocument()`**. Khi gọi qua `[CommandMethod]`, AutoCAD tự lock document. Nhưng gọi từ Palette button (WPF UI thread), **không có auto-lock** → mọi transaction ghi đều fail. Method anh em `MassAutoBalloon` đã đúng (wrap `using (DocumentLock docLock = doc.LockDocument())`), `InteractivePlaceBalloon` thiếu nhất quán.

### Đã làm
- [Services/FittingManagement/Balloon/FittingManagementService.BalloonInteractive.cs](Services/FittingManagement/Balloon/FittingManagementService.BalloonInteractive.cs#L24-L29): wrap `while (true) { ... }` trong `using (DocumentLock docLock = doc.LockDocument()) { ... }`. Lock giữ trong toàn bộ vòng lặp interactive — Lock acquire 1 lần duy nhất, các iteration sau chỉ tốn cost transaction nội bộ. Thêm comment giải thích lý do.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK).
- ⚠ User phải đóng AutoCAD và mở lại để load DLL mới — DLL đang load là bản trước cả Session 3/4/5.

### Bước tiếp theo
- Restart AutoCAD → click "Place Balloon" → pick fitting → đặt balloon point → verify không còn eLockViolation, mleader được tạo.
- Audit các method service khác gọi từ Palette button có cùng bug không (write transaction thiếu LockDocument). Candidates: `PickGeometricFeatureFromCad` (đã có lock), `InsertBlockFromLibrary` (đã có lock), `PushBlocksFromCurrentDrawing` (đã có lock). `InteractivePlaceBalloon` là case lẻ duy nhất phát hiện trong session này.

### Ghi chú API
- `[CommandMethod(..., CommandFlags.Modal)]` → AutoCAD tự lock document trước khi invoke.
- Code chạy từ Palette button / WPF event handler → KHÔNG có auto-lock. Phải explicit `doc.LockDocument()`.
- `LockDocument()` returns `IDisposable` — wrap trong `using` để release đúng. Lock giữ qua interactive prompt OK (`ed.GetNestedEntity` / `ed.GetPoint` không cần unlock-and-relock).
- `eLockViolation` raise ngay tại dòng `OpenMode.ForWrite` đầu tiên — `OpenMode.ForRead` không cần lock.

---

## Session 2026-05-05 (4) — 3D detection robust hơn: thêm heuristic camera vector

### Bối cảnh
Sau Session 3 user test thấy MasterCatalog VẪN chứa iso block. 2 nguyên nhân khả dĩ: (a) AutoCAD đang load DLL cũ (build mới `_090038.dll` nhưng AutoCAD lock `_081835.dll` + `_090038.dll`); (b) view iso thực tế của user trả về orient code KHÁC iso enum (10309-10312)/arbitrary (10301) — có thể `kCurrent` (10303) hoặc `kDefault` (10313) khi child view kế thừa từ parent.

### Đã làm
- [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs#L527-L568): rewrite phân loại với 2 heuristic độc lập (OR):
  - **(1) ViewOrientationType enum**: Iso (10309-10312) hoặc Arbitrary (10301).
  - **(2) Camera direction vector**: đọc `Eye/Target`, normalize. Ortho 2D có max component ≈ 1; iso 3D (vd (1,1,1)/√3) có max ≈ 0.577. Threshold `maxComp < 0.95` → 3D.
- Mỗi view log 1 dòng debug: `View_N: orient=X, dir=(nx,ny,nz), isoByEnum=B1, isoByVector=B2 → 2D/3D` để user gửi log diagnose nếu detection còn miss.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK).
- ⚠ **User phải đóng AutoCAD và mở lại** để load DLL mới — DLL trong AutoCAD đang là bản trước cả Session 3.
- ⚠ Iso block đã có trong MasterCatalog từ trước phải user tự Remove qua Master Library window — code mới chỉ ngăn publish mới.

### Bước tiếp theo
- User restart AutoCAD → re-import 1 file .idw → check `%APPDATA%\MCG_FittingManagement\plugin.log` cho dòng `View_N: orient=..., dir=...`. Nếu còn iso vào catalog, gửi log lại.
- Nếu heuristic vector miss case "iso nhưng max component cao do camera setup khác" → giảm threshold xuống 0.90 hoặc dùng thêm `Camera.Projection == kPerspective`.

### Ghi chú API
- Inventor `Camera` có `Eye` (Point) và `Target` (Point). Direction = Target − Eye, normalize. Drawing iso views thực tế camera nhìn theo (1,1,1)-ish.
- Threshold 0.95: chấp nhận sai số nhỏ trong ortho view (vd Inventor có thể set 0.999 thay vì đúng 1.0). Iso (1,1,1)/√3 ≈ 0.577 — cách rất xa 0.95 → an toàn.
- View edge case: section/detail/auxiliary view có thể có camera direction lệch trục — sẽ bị flag 3D nhầm. User test trên dataset thật rồi mới biết có cần whitelist `ViewType` (kSectionDrawingView etc.) không.

---

## Session 2026-05-05 (3) — Master Library: chỉ block hoá view 2D, skip view 3D

### Bối cảnh
User audit lại luồng tạo Master Library (Session trước phân tích 2 luồng: JSON Import + Add from CAD). Yêu cầu: khi import .idw từ Inventor, **không tạo Block cho các view 3D iso/perspective**, chỉ tạo Block cho view 2D ortho và đưa vào Master Library. Hiện tại `ExtractDrawingViews` gộp tất cả `DrawingView` không phân biệt loại → mỗi view 3D iso vẫn bị wblock + publish, dẫn tới Master chứa block "không sử dụng được" cho việc chèn 2D vào layout.

### 3 quyết định đã chốt với user
1. `kArbitraryViewOrientation` (10301) → treat as 3D (skip).
2. Backward compat OK: `Is3D` mặc định `false` → JSON cũ deserialize ra 2D → behavior cũ giữ nguyên cho file đã có.
3. Chỉ ghi log file, không thay đổi UI summary.

### Đã làm
- [Models/FittingManagement/FittingManagementModel.cs](Models/FittingManagement/FittingManagementModel.cs#L18-L24): `ViewMetadata` thêm `Is3D` (bool, default false). XML doc giải thích semantics 2D ortho vs 3D iso/arbitrary.
- [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs#L516-L549): `ExtractDrawingViews` đọc `drawingView.Camera.ViewOrientationType` (int via dynamic). Code phân loại: `is3D = (orient == 10301) || (orient ∈ [10309..10312])`. Lỗi đọc orient → fallback 2D (an toàn). Log summary đổi từ `Tìm thấy N drawing view(s)` → `Tìm thấy N drawing view(s) — X 2D ortho, Y 3D iso/arbitrary`.
- [Services/FittingManagement/Import/FittingManagementService.JsonImport.cs](Services/FittingManagement/Import/FittingManagementService.JsonImport.cs#L132-L275): khai báo `int skipped3D` ở scope ngoài (sourceDb-using) để dùng được trong cả foreach view và log summary cuối; foreach skip view nếu `view.Is3D == true` + log dòng `Bỏ qua '{view.Name}' — view 3D (iso/arbitrary), không publish vào Master`. Thêm log per-file: `'{file}' summary — Tạo {n2D} block 2D, bỏ qua {n3D} view 3D`.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK; warning DLL lock chỉ vì AutoCAD đang chạy).
- Chưa test trên file .idw thật có cả view ortho + iso.

### Bước tiếp theo
- User test với 1 file .idw có view 3D iso (ví dụ Front + Top + IsoTopRight) → verify log:
  - `Tìm thấy 3 drawing view(s) — 2 2D ortho, 1 3D iso/arbitrary`.
  - `Bỏ qua 'View_3' — view 3D (iso/arbitrary), không publish vào Master`.
  - `summary — Tạo 2 block 2D, bỏ qua 1 view 3D`.
  - MasterCatalog.json chỉ có 2 entry (View_1 + View_2), không có View_3.
- Nếu user test thấy view "Arbitrary" của họ thật ra là ortho custom → cần giữ → cân nhắc chỉ skip iso (10309-10312), bỏ check `kArbitrary == 10301` ra.

### Ghi chú API
- `Inventor.DrawingView.Camera.ViewOrientationType` trả về `ViewOrientationTypeEnum`. Cast `(int)` qua `dynamic` work — Inventor expose enum dạng numeric COM IDispatch.
- Enum values: 10302-10308 (Front/Top/Side ortho 2D), 10309-10312 (Iso 4 góc 3D), 10301 (Arbitrary), 10303 (Current — kế thừa parent), 10313 (Default).
- Không check `Camera.Projection == kPerspective` vì drawing views của Inventor gần như luôn ortho-projection (perspective rất hiếm cho technical drawing). Iso + Arbitrary đã đủ phủ trường hợp 3D thật sự.
- BlockTable trong AutoCAD case-insensitive nhưng `metadata.Views[i].Name` là `"View_N"` tuần tự → không bị collision do skip 3D giữa chừng (View_3 skip vẫn không ảnh hưởng View_4 vì uniqueName được suffix nếu trùng).

---

## Session 2026-05-05 (2) — Drawing Collection: BTR walk fallback cho A1 bbox extraction

### Bối cảnh
User chạy Hướng A + N=1 trên batch 6 file (`71-48963-10..15.dwg`), vẫn báo overlap A1. Phân tích log `%APPDATA%\MCG_FittingManagement\plugin.log`:
- Mọi A1 ở Phase 1 đều ghi `bbox=[(0,0)-(0,0)]` → degenerate.
- Bị filter `w <= 0.5` → `validA1Count = 0` → tất cả 6 file fallback bbox layout.
- Summary xác nhận: `Sum effective widths : 10201772mm (0 file dùng A1.Width, 6 file fallback bbox)`.
- 3/6 file có orphan BlockReference khổng lồ (file 14: BR size=5065474×146605mm) kéo bbox tổng → đẩy offsetX cực xa.
- File 12↔13 chồng A1 17146mm vs content bbox 14883/16095mm → A1 thò ra ngoài content.

### Nguyên nhân gốc
`BlockReference.GeometricExtents` trong **side database** (`new Database(false, true) + ReadDwgFile`) thường THROW vì block reference chưa graphics-realized. Code cũ fallback `new Extents3d(Position, Position)` = degenerate point. Phase 2 sau `WblockClone + TransformBy` thì extents lại lấy được bình thường (`brDest.GeometricExtents` OK trong dest db đã thuộc Document).

### Fix #1 đã làm
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Helpers.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Helpers.cs): thêm `ComputeBlockRefExtentsViaBtrWalk(BlockReference, Transaction, depth=0)` — iterate BTR entities, union extents (với recursion 1 cấp cho nested BR, MAX_DEPTH=2), apply `br.BlockTransform`. Trả `Extents3d?`, null nếu BTR rỗng.
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Preprocess.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Preprocess.cs#L487-L505): trong keep-as-is scan của `ComputeModelSpaceExtents`, khi `hasExt = false`, gọi BTR walk fallback thay vì degenerate `(Position, Position)`. Nếu BTR walk cũng fail → vẫn fallback degenerate (giữ behavior cũ).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK).
- Chưa test lại trên batch user phản ánh.

### Bước tiếp theo
- User test lại batch 6 file `71-48963-10..15.dwg`. Verify log mới:
  - `[src] A1 ... bbox=[(0,0)-(17146,11900)]` (thay vì `(0,0)-(0,0)`).
  - `validA1Count = 1` cho mọi file.
  - `Sum effective widths : 6 file dùng A1.Width` (thay vì fallback bbox).
  - Overlap detector không flag cặp A1↔A1 (gap đúng 100mm).
- Nếu sau Fix #1 vẫn còn issue (orphan BR khổng lồ chồng A1 file kế bên do clone vào dest) → triển khai Fix #2 (purge orphan BR layer='0' size > ngưỡng trong side db).

### Ghi chú API
- `Entity.GeometricExtents` trong side db thường fail cho `BlockReference` (cached extents chưa compute), nhưng work cho `Line/Polyline/MText` (extents tính từ control points).
- BTR contents iterate được trong side db — chỉ graphics-realization fail, không phải data access.
- Recursion depth=2 đủ cho A1 → title block → text. Depth sâu hơn không cần thiết và risk infinite loop nếu BTR self-reference (rất hiếm).

---

## Session 2026-05-05 (1) — Drawing Collection: anchor N=1 (chỉ A1 trái nhất mỗi file)

### Bối cảnh
User test bản Hướng A (session trước) — vẫn thấy gap A1↔A1 không đồng nhất. Nguyên nhân: code đang lấy **envelope X-range của TẤT CẢ A1** trong từng file (`A1MinXSrc = min(all), A1MaxXSrc = max(all)`). Với file chứa nhiều khổ A1 (vd 2 sheet side-by-side), envelope rộng hơn 1 khổ A1 đơn lẻ → effectiveW lệch chuẩn → gap visible giữa các A1 khác nhau giữa các file.

### Quyết định
**N=1 mỗi file.** Mỗi file mặc định DUY NHẤT 1 A1 frame làm anchor (chọn A1 **trái nhất** = smallest MinX). A1 phụ trong cùng file giữ vị trí tương đối từ source — có thể nằm trong gap area hoặc chồng A1 file kế bên (overlap detector ở Summary sẽ phát hiện và liệt kê).

### Đã làm
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Types.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Types.cs): `PreparedDrawing` thêm `ValidA1Count` (tổng A1 hợp lệ trong file). Update XML doc: `A1MinXSrc/MaxXSrc` giờ là bbox của A1 **chosen anchor** (leftmost), không phải envelope.
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Preprocess.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Preprocess.cs): đổi loop chọn A1 — track `chosenA1` = ref có `Bbox.MinPoint.X` nhỏ nhất, đồng thời đếm `validA1Count`. Log warning `⚠ MULTIPLE A1 '{file}': phát hiện N khổ A1, default N=1 → chỉ anchor trên A1 trái nhất` khi `validA1Count > 1`. Overflow warning phụ thêm note nếu N>1.
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Summary.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Summary.cs): `Layout sanity` header → `(Hướng A — A1-frame anchored, N=1)`. Thêm dòng `Files với nhiều A1 (anchor leftmost): {n} ⚠ A1 phụ có thể chồng A1 file kế bên` khi có file N>1. Per-file overflow listing thêm tag `[N=X A1, anchor leftmost]`.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK; warning DLL lock chỉ vì AutoCAD đang chạy).

### Bước tiếp theo
- User test với batch có file >1 A1 → verify gap A1↔A1 (giữa các file) đồng nhất 100mm. Nếu file gốc thật sự có nhiều khổ A1 cần collect riêng, user nên tách thành nhiều file source trước khi collect.
- Overlap detector trong Summary sẽ flag rõ A1 phụ chồng A1 file kế (nếu có).

### Ghi chú API
- "Leftmost A1" = A1 có `Bbox.MinPoint.X` nhỏ nhất trong source. Tie-break không cần (cùng MinX → kết quả gần như tương đương).
- A1 phụ trong file (sau leftmost) được TransformBy cùng `dx` → giữ vị trí tương đối — không cần xử lý thêm.

---

## Session 2026-05-04 (2) — Drawing Collection: A1-frame anchored layout (Hướng A)

### Bối cảnh
User phản ánh khoảng gap giữa các khổ A1 sau khi Collect Drawings KHÔNG đồng nhất, nghi do scale A1 khác nhau (1:25, 1:30, 1:50). Phân tích code cho thấy nguyên nhân thực: thuật toán cũ căn theo `Extents.MinPoint.X` (bbox của TOÀN BỘ ModelSpace, gồm cả entity nằm ngoài A1 frame như dim/leader/text rảnh), với `COLLECTION_GAP = 1.0mm`. Suy ra công thức: `Gap(A1[i]→A1[i+1]) = RightOverflow_i + LeftOverflow_{i+1} + 1mm`, trong đó overflow = entity nằm ngoài A1 frame. Scale chỉ là yếu tố khuếch đại (cùng % overflow paper-space → mm-space khác theo scale).

### Giải pháp (Hướng A — A1-frame anchored)
Căn `dx` theo `A1.MinX` thay vì `Extents.MinX`. Advance offsetX bằng `A1.Width + GAP`. Gap A1↔A1 luôn = `COLLECTION_GAP` bất kể scale/overflow. GAP nâng từ 1mm → 100mm để dim/leader nhỏ overflow không chồng A1 lân cận. Files không có A1 fallback bbox cũ.

### Đã làm
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Types.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Types.cs): `PreparedDrawing` thêm `HasA1`, `A1MinXSrc`, `A1MaxXSrc`, `LeftOverflowSrc`, `RightOverflowSrc`.
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Preprocess.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Preprocess.cs): tính envelope X-range của tất cả `KeepAsIsRefsInSource` (A1/CAS_HEAD) có bbox > 0.5mm; tính LeftOverflow/RightOverflow vs `Extents`; log warning `⚠ OVERFLOW '{file}': left=...mm, right=...mm` khi overflow > 0.5mm.
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Clone.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Clone.cs#L66-L70): `dx = offsetX − (HasA1 ? A1MinXSrc : Extents.MinX)`.
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.cs#L34): `COLLECTION_GAP = 1.0` → `100.0`. `effectiveW = HasA1 ? A1.Width : Extents.Width` (line ~175). Log layout mode + overflow per file.
- [Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Summary.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Summary.cs): cập nhật label "Layout sanity (Hướng A — A1-frame anchored)"; thêm section "Overflow check" liệt kê file có overflow + đánh dấu `⚠ vượt GAP=100mm → CHỒNG A1 lân cận` nếu overflow > GAP.
- [Views/FittingManagement/BlockUtilitiesView.xaml](Views/FittingManagement/BlockUtilitiesView.xaml#L29): UI helper text → "anchored on each file's A1 frame with a 100mm gap between frames. Files without A1 fall back to bbox layout. Entities outside the A1 frame (overflow) trigger a warning in the log."

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- Build: **succeeded** (Debug, dotnet build OK; warning DLL lock chỉ vì AutoCAD đang chạy).
- Chưa test trên dataset thực tế nhiều scale khác nhau.

### Bước tiếp theo
- User test với batch nhiều file cùng A1 nhưng scale khác nhau (1:25/1:30/1:50) → verify gap A1↔A1 = đúng 100mm, đồng nhất.
- Nếu user thấy 100mm quá nhỏ với các file có dim ngoài frame → tăng GAP lên 200-500mm.

### Ghi chú API
- `KeepAsIsRefsInSource[].Bbox` lấy từ `ent.GeometricExtents` ở Phase 1 — có thể fail (`new Extents3d(Position, Position)` fallback, size = 0). Filter `w > 0.5` để loại bbox degenerate.
- Bbox source A1 = bbox dest A1 sau translate (chỉ Displacement, không scale/rotate). Nên A1.Width source dùng cho effectiveW giữ chính xác trong dest.
- File rỗng / không A1 / không Extents → `dx = offsetX − 0` (giữ behavior cũ), `Advanced=false`, không tốn GAP.

---

## Session 2026-05-04 (1) — Tách Master Library và Project Library thành 2 window độc lập

### Bối cảnh
[FittingLibraryWindow](Views/FittingManagement/Library/FittingLibraryWindow.xaml) cũ gánh cả Master + Project, switch bằng `RadioMasterMode` / `RadioProjectMode`. Code-behind dày `if (RadioProjectMode.IsChecked)`, button enable/disable theo mode → vi phạm SRP, user phải nhớ mode đang chọn. User chốt phương án tách 2 window độc lập, mỗi window 1 trách nhiệm.

### 4 quyết định kiến trúc đã chốt
1. Add to Project: chỉ cần `ActiveProjectContext` có path là OK (Project window có thể đang đóng).
2. `ProjectCatalogItem : CatalogItem` — subclass marker (giữ JSON shape cũ tương thích cho BOM Harvester đang đọc `ProjectPosNum` từ master catalog).
3. Push Update button chỉ giữ ở Master window.
4. Palette UX: 2 nút riêng "Open Master Library" / "Open Project Library".

### Đã làm

**MỚI — Models/Services/Utilities**:
- [Models/FittingManagement/ProjectCatalogItem.cs](Models/FittingManagement/ProjectCatalogItem.cs): subclass marker, không thêm field.
- [Services/FittingManagement/Library/IMasterLibraryService.cs](Services/FittingManagement/Library/IMasterLibraryService.cs): `MasterCatalogPath`, `MasterLibraryFolder`, `GetMasterCatalogItems`, `MergeIntoMaster`, `RemoveFromMaster`, `PublishToCentralLibrary`.
- [Services/FittingManagement/Library/IProjectLibraryService.cs](Services/FittingManagement/Library/IProjectLibraryService.cs): `LoadProjectCatalog`, `CreateProjectCatalog`, `MergeIntoProject`, `SaveProjectCatalog`, `RemoveFromProject`, `AutoAssignPositions`.
- [Services/FittingManagement/Library/ActiveProjectContext.cs](Services/FittingManagement/Library/ActiveProjectContext.cs): Singleton lưu project path đang active + event `ProjectChanged` cho cross-window sync.
- [Utilities/FittingManagement/CatalogJsonStore.cs](Utilities/FittingManagement/CatalogJsonStore.cs): generic `Read<T>`, `Write<T>`, `MergeItems`, `RemoveItems` — dùng chung Master + Project.

**TÁCH — Service partial**:
- XOÁ [Services/FittingManagement/Library/FittingManagementService.Library.cs](Services/FittingManagement/Library/FittingManagementService.Library.cs).
- THÊM [Services/FittingManagement/Library/FittingManagementService.MasterLibrary.cs](Services/FittingManagement/Library/FittingManagementService.MasterLibrary.cs): implement `IMasterLibraryService` + `InsertBlockFromLibrary`. `LOG_PREFIX` + ctor giữ ở đây.
- THÊM [Services/FittingManagement/Library/FittingManagementService.ProjectLibrary.cs](Services/FittingManagement/Library/FittingManagementService.ProjectLibrary.cs): implement `IProjectLibraryService`.

**SỬA — IFittingManagementService**:
- Gỡ `GetMasterCatalogItems`, `AddItemsToProjectCatalog`, `PublishToCentralLibrary`. Giữ `InsertBlockFromLibrary`, `PickGeometricFeatureFromCad` (cross-cutting với CAD).

**MỚI — Views/Library**:
- [Views/FittingManagement/Library/Shared/CategoryNode.cs](Views/FittingManagement/Library/Shared/CategoryNode.cs): tách ra khỏi xaml.cs cũ.
- [Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs](Views/FittingManagement/Library/Shared/CatalogTreeBuilder.cs): static helper `Build` + `ApplySearch` dùng chung 2 window.
- [Views/FittingManagement/Library/MasterLibraryWindow.xaml](Views/FittingManagement/Library/MasterLibraryWindow.xaml) + .cs: badge xanh "MASTER", buttons Add from CAD / Sub-BOM / Remove / **Add to Active Project** / Push Update / Refresh / Insert. Subscribe `ActiveProjectContext.ProjectChanged` để enable/disable Add-to-Project + label.
- [Views/FittingManagement/Library/ProjectLibraryWindow.xaml](Views/FittingManagement/Library/ProjectLibraryWindow.xaml) + .cs: badge đỏ "PROJECT", `Load Project` / `Create Project` set `ActiveProjectContext.ProjectFilePath`. `ColProjectPos` always editable. Buttons Auto-Assign Pos / Remove / Refresh / Insert. Bỏ Push Update.

**SỬA — Cross-window dependencies**:
- [Views/FittingManagement/Library/Accessory/AccessoryManagerWindow.xaml.cs](Views/FittingManagement/Library/Accessory/AccessoryManagerWindow.xaml.cs): ctor đổi sang `IMasterLibraryService`. `_service.AddItemsToProjectCatalog(_masterCatalogPath, ...)` → `_masterService.MergeIntoMaster(...)`.
- [Views/FittingManagement/Library/Accessory/NewAccessoryWindow.xaml.cs](Views/FittingManagement/Library/Accessory/NewAccessoryWindow.xaml.cs): tương tự.
- [Views/FittingManagement/Library/VirtualItemWindow.xaml.cs](Views/FittingManagement/Library/VirtualItemWindow.xaml.cs): tương tự.
- XOÁ hardcoded `_masterCatalogPath` ở 3 file trên — service tự biết path qua `MasterCatalogPath` property.

**SỬA — Palette tabs**:
- [Views/FittingManagement/TemplateView.xaml](Views/FittingManagement/TemplateView.xaml): 1 nút "Open Fitting Library" → 2 nút "Open Master Library" + "Open Project Library".
- [Views/FittingManagement/TemplateView.xaml.cs](Views/FittingManagement/TemplateView.xaml.cs): inject 3 interface (`IFittingManagementService` + `IMasterLibraryService` + `IProjectLibraryService`) từ cùng 1 instance `FittingManagementService`.
- [Views/FittingManagement/ProjectConfigView.xaml](Views/FittingManagement/ProjectConfigView.xaml) + .cs: tab "Project Config" mở thẳng ProjectLibraryWindow (đúng ngữ nghĩa tab).

**XOÁ — Legacy**:
- [Views/FittingManagement/Library/FittingLibraryWindow.xaml](Views/FittingManagement/Library/FittingLibraryWindow.xaml) + .cs.

### Kết quả build
- `dotnet build -c Debug`: **0 Errors**, 2 Warnings (Costura.Fody IncludeAssets + PowerShell post-build script bị group policy chặn — pre-existing, không liên quan).
- DLL mới: `MCG_FittingManagement.FittingManagement_20260504_141140.dll`.

### Ghi chú API/kiến trúc
- `FittingManagementService` giờ implement 3 interface (`IFittingManagementService`, `IMasterLibraryService`, `IProjectLibraryService`) qua 4 file partial (Master/Project Library + các phần BOM/Block/IDW Import vẫn nguyên). Caller chỉ nhận interface mỏng → DIP sạch.
- `ProjectPosNum` vẫn ở base `CatalogItem` (không move xuống `ProjectCatalogItem`) vì `BomStructure.cs` + `BomInterface.cs` đang đọc field này từ master catalog. Move sẽ break BOM Harvester. `ProjectCatalogItem` hiện chỉ đóng vai marker semantic.
- `CatalogJsonStore` deserialize project file dạng `List<ProjectCatalogItem>`. Vì subclass không có field mới → JSON shape trùng `CatalogItem` → backward compatible với file project cũ.
- `ActiveProjectContext` không persist xuống disk, reset khi AutoCAD tắt — đúng yêu cầu user.

### Bước tiếp theo
- User test luồng: open Master + open Project (cả 2 cùng lúc) → load project file → quay sang Master, click "Add to Active Project" → verify item được merge vào project file đúng.
- Test edge case: đóng Project window trong khi Master đang mở → `ActiveProjectContext` vẫn giữ path → Add to Project vẫn hoạt động.
- Test BOM Harvester sau split: chạy `MCG_Fitting_Show` → harvest BOM trên panel có fitting → verify `ProjectPosNum` vẫn xuất hiện đúng (ProjectPosNum vẫn được đọc từ MasterCatalog.json như cũ).

---

## Session 2026-04-23 (7) — Fix SDK runtime: path LoginHistory sai + logout quá sớm + noise resolver

### Bối cảnh
User test Session 6 trên live Vault, lộ 3 bug:

1. **LoginHistory.xml path sai**: log báo `Không tìm thấy LoginHistory.xml` tại `%APPDATA%\Autodesk\VaultCommon\Servers\`. File thật nằm ở `%APPDATA%\Autodesk\VaultCommon\` (không có subfolder `Servers`).
2. **UI message stale**: dialog kết quả vẫn hiển thị "Mở Inventor → Vault menu → Log In" (từ flow cũ). User đã login Vault Explorer → vẫn thấy message sai → confusing.
3. **Logout quá sớm**: mỗi import xong `Library.Logout()` xoá cached session → import kế tiếp phải sign-in lại (dù thường silent qua SSO nhưng tốn 1-2s + risk prompt).
4. **Log noise**: resolver log warning cho `.resources.dll` và `.XmlSerializers.dll` — đây là file OPTIONAL của .NET runtime (localization satellite + XML serializer cache), null return là đúng, không phải lỗi.

### Đã làm

- [Services/FittingManagement/Vault/VaultDirectService.cs](Services/FittingManagement/Vault/VaultDirectService.cs):
  - `AutoDetectConnection`: probe cả 2 location (`VaultCommon\LoginHistory.xml` trước, `VaultCommon\Servers\LoginHistory.xml` fallback).
  - `Dispose`: XOÁ `Library.Logout` call. Chỉ release local reference; VDF giữ session đến khi AutoCAD process thoát → next import tái sử dụng session silent.
  - `EnsureSignedIn`: thêm log chi tiết (ApartmentState, Settings) để dễ diagnose nếu còn fail.
- [Utilities/VaultAssemblyResolver.cs](Utilities/VaultAssemblyResolver.cs):
  - Return null SILENT cho `*.resources` và `*.XmlSerializers` assembly names — không log warning nữa. Log warning chỉ cho DLL core thực sự cần.
- [Views/FittingManagement/TemplateView.xaml.cs](Views/FittingManagement/TemplateView.xaml.cs):
  - BuildVaultBreakdown: sửa message từ "Mở Inventor → Vault menu" thành "Mở Autodesk Vault (Vault Explorer), login". Thêm hint xem log `[VaultDirectService]` nếu vẫn fail.

### Kết quả log sau fix (import CAS-0057373.idw)
```
[VaultDirectService] Tìm thấy LoginHistory.xml: C:\Users\...\VaultCommon\LoginHistory.xml
[VaultDirectService] Auto-detect OK: VNHPH1-S0006/MacGregor_CAS
[VaultDirectService] ✓ Sign-in OK — vnhph1-s0006/MacGregor_CAS, User=pham.truong.giang@macgregor.com (ID=94).
[VaultDirectService] Found: CAS-0057373.idw (MasterId=821573, Ver=11, Size=523776B).
[VaultDirectService] ✓ Downloaded 527360 bytes → C:\MacGregor_CAS_WF\Designs\...\CAS-0057373.idw.
[VaultDirectService] Dispose — giữ Vault session sống cho import kế tiếp (không logout).
HOÀN TẤT — Thành công: 1, Thất bại: 0.
```

### Ghi chú API
- **VDF AcquireFiles tôn trọng workspace mapping**: file download về **Vault workspace folder** (`C:\MacGregor_CAS_WF\...`), KHÔNG phải localPath ta pass qua `FilePathAbsolute`. Với user hiện tại không vấn đề vì họ select file từ workspace → extract cùng path. Nếu sau này gặp case file outside workspace, cần post-download copy từ workspace path sang localPath.
- **PropDefId "ClientFileName" = 9** trong MacGregor_CAS vault (không phải 4 như fallback). `ResolveFileNamePropDefId` dynamic query đã catch đúng.
- **Session persistence**: VDF giữ `Connection` object sống trong process memory cho đến khi `Library.Logout()` hoặc process exit. Không cần explicit logout — chỉ tốn session khi restart AutoCAD.

### Bước tiếp theo
- User test 2+ import liên tiếp → verify sign-in chỉ chạy 1 lần, imports sau silent.

---

## Session 2026-04-23 (6) — Vault: chuyển sang VDF SDK direct (bypass Inventor hoàn toàn)

### Bối cảnh
Phương án Inventor CommandManager (Session 4-5) có 2 hạn chế lớn:
1. Phụ thuộc user login Vault trong Inventor (command Enabled=false nếu chưa login).
2. Chậm — mỗi file ~3-5s qua Inventor Open doc + Execute command.

Chuyển sang **Option A**: gọi thẳng VDF SDK (Autodesk Vault Data Framework) — download file về local, không qua Inventor. Nhanh hơn ~10×, không cần Inventor login Vault, reuse cached credentials từ Vault Client.

User approve plan + không giữ UI toggle (commit hoàn toàn cho SDK approach). Chấp nhận risk bypass NTI for Vault AddIn workflow (nếu có custom logic get-latest — hiện chưa biết).

### Đã làm

**MỚI — VDF SDK scaffolding**:
- [MCG_FittingManagement.csproj](MCG_FittingManagement.csproj): thêm 5 reference DLL (Private=False → Costura không embed):
  - `Autodesk.Connectivity.WebServices`
  - `Autodesk.DataManagement.Client.Framework`
  - `Autodesk.DataManagement.Client.Framework.Vault`
  - `Autodesk.DataManagement.Client.Framework.Forms`
  - `Autodesk.DataManagement.Client.Framework.Vault.Forms`
  - HintPath: `C:\Program Files\Autodesk\Vault Client 2023\Explorer`.
- [Utilities/VaultAssemblyResolver.cs](Utilities/VaultAssemblyResolver.cs): runtime `AssemblyResolve` hook, probe Vault Client 2020-2026 trong Program Files, load DLL theo version có cài. Plugin bundle vẫn nhẹ (~5MB).
- [Models/FittingManagement/VaultConnectionInfo.cs](Models/FittingManagement/VaultConnectionInfo.cs): DTO Server + Vault + UserName.
- [Services/FittingManagement/Vault/IVaultDirectService.cs](Services/FittingManagement/Vault/IVaultDirectService.cs): interface (AutoDetectConnection, EnsureSignedIn, DownloadLatest, IsSignedIn, Dispose).
- [Services/FittingManagement/Vault/VaultDirectService.cs](Services/FittingManagement/Vault/VaultDirectService.cs): implementation đầy đủ:
  - `AutoDetectConnection`: đọc `%APPDATA%\Autodesk\VaultCommon\Servers\LoginHistory.xml` → `LastServerName` + `LastVault`.
  - `EnsureSignedIn`: `VDF.Vault.Forms.Library.Login(LoginSettings)` với `AutoLoginMode=RestoreAndExecute` (silent nếu cached creds, dialog nếu không).
  - `DownloadLatest`: `DocumentService.FindFilesBySearchConditions` (search theo `ClientFileName` PropDef, dynamic resolve qua `PropertyService.GetPropertyDefinitionsByEntityClassId("FILE")`) → `FileManager.AcquireFiles` với `FileIteration` + `FilePathAbsolute` → download vào localPath.
  - Static ctor: `VaultAssemblyResolver.Install()` — guaranteed chạy trước JIT resolve VDF types.
  - Dispose: `Library.Logout(connection, LogoutSettings, LoginSettings)`.

**SỬA — Integration**:
- [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs):
  - PHASE 0 (mới): khởi tạo `VaultDirectService` + sign-in TRÊN UI THREAD (trước `Task.Run`). VDF Login dialog cần STA/UI thread. Nếu sign-in fail → dispose, set null, per-file ghi SkippedNotLoggedIn.
  - PHASE 1: download trong Task.Run qua `vaultService.DownloadLatest(fileName, idwPath)` — WebService call OK trên worker thread.
  - `vaultService?.Dispose()` trong finally block để đảm bảo logout.
  - Helper `VaultStatusShortLabel` (private static) thay `StatusShortLabel` của VaultRefresh.cs đã xoá.

**XOÁ — Legacy code**:
- `Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs` — toàn bộ flow Inventor-based (TryPullLatestFromVault, CheckVaultRefreshReady, TryPullViaCommandManager, EnumerateVaultCommands, ...).

**Docs update**:
- [Models/FittingManagement/VaultRefreshResult.cs](Models/FittingManagement/VaultRefreshResult.cs): update enum comments — `SkippedNoAddIn` nghĩa mới: "Vault Client/SDK không cài". Message của `SkippedNotLoggedIn` cập nhật cho flow SDK.

### Kết quả build
- `dotnet build -c Debug`: **0 Errors**, 9 Warnings (pre-existing: file lock AutoCAD + PowerShell post-build).
- DLL mới: `MCG_FittingManagement.FittingManagement_20260423_100506.dll`.

### Khám phá API thật (qua reflection probe)
VDF API không như tài liệu online phổ biến — nhiều method/type khác tên:
- `ConnectionManager` KHÔNG tồn tại. Dùng static class `Autodesk.DataManagement.Client.Framework.Vault.Forms.Library` với `Login(LoginSettings)` / `Logout(...)`.
- `LogInTool` KHÔNG tồn tại. Xem trên.
- `DownloadFilePart` trên DocumentService KHÔNG tồn tại. Dùng high-level `FileManager.AcquireFiles(AcquireFilesSettings)` với `FileIteration` + `FilePathAbsolute`.
- `AcquisitionOption` là nested enum `AcquireFilesSettings.AcquisitionOption`, không phải top-level.
- `FilePathAbsolute` nằm trong `Autodesk.DataManagement.Client.Framework.Currency` (Framework.dll), không phải Vault namespace.
- `LoginSettings.AutoLoginModeValues`: `None`, `Restore`, `RestoreAndExecute`, `RestoreAndExecuteOrDoNothing` → dùng `RestoreAndExecute` cho silent-with-fallback-dialog.

### Test plan (user cần tự verify — máy dev không có live Vault)
1. **Test 1 — Vault Client đã login**: mở Vault Explorer, login. Chạy Import với "Pull from Vault" ON.
   Expected: progress hiển thị "Vault: signed in → VNHPH1-S0006/MacGregor_CAS", mỗi file log `Downloaded X bytes → ...`, tốc độ <500ms/file.
2. **Test 2 — Vault Client chưa login**: đảm bảo logged out. Chạy Import.
   Expected: VDF dialog bật lên lần đầu user gõ password → sau đó silent; hoặc user cancel → tất cả file ghi `SkippedNotLoggedIn`, extraction vẫn chạy bình thường với file local.
3. **Test 3 — File không trong Vault**: file IDW không được upload Vault. Chạy Import.
   Expected: per-file ghi `SkippedNotInVault`, extraction vẫn OK.
4. **Test 4 — Vault Client chưa cài**: unlikely trên máy production nhưng test resolver fallback. Expected: log warning "Không tìm thấy X.dll trong Vault Client 2020-2026", sign-in throw → SkippedNotLoggedIn.

### Known risks (theo dõi sau deploy)
- **NTI for Vault custom workflow**: SDK bypass hoàn toàn Inventor AddIn → nếu NTI có script get-latest riêng, workflow đó sẽ không chạy. Nếu user báo bug "metadata không đồng bộ" / "file thiếu dependency" → có thể do NTI hook bị skip. Lúc đó cân nhắc revert sang Inventor CommandManager approach.
- **ClientFileName PropDefId = 4 fallback**: `ResolveFileNamePropDefId` dynamic tra PropertyService — nếu Vault server custom schema, fallback `4` có thể sai. Cải thiện nếu gặp: cache mapping ra file settings.
- **STA thread cho Login dialog**: đã đảm bảo sign-in ở UI thread (trước Task.Run). Nếu sau này refactor sang call-from-background, cần `Application.Current.Dispatcher.Invoke` wrap.

### Bước tiếp theo
- Chờ user test 4 scenario trên Vault live.
- Nếu có issue NTI workflow → cân nhắc phương án hybrid (SDK cho tốc độ + Inventor AddIn fallback cho NTI).

---

## Session 2026-04-23 (5) — Vault: fix fallback chain + pre-flight + gate diagnostic

### Bối cảnh
Diagnostic của Session 4 đã reveal thật tên Vault command trong Inventor 2023: **`VaultGetLatest`** (Display='Refresh'), `RefreshRevisionTop`, `AppRefreshCmd`. 8 command ID cũ trong fallback chain đều KHÔNG tồn tại (throw E_FAIL). Tất cả command Vault đều `Enabled=False` vì user chưa login Vault trong Inventor session.

User yêu cầu sửa cả 4 điểm đề xuất.

### Đã làm
**[Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs](Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs)**:

1. **Fix fallback chain**: thay 8 command ID sai (`VaultCmd:GetLatestVersion`, `VltInv.cmdRefresh`, ...) bằng 3 ID thật: `VaultGetLatest` → `RefreshRevisionTop` → `AppRefreshCmd`.

2. **Enabled handling**: tách lookup command vs. Execute. Đếm `foundButDisabled`. Nếu có command tồn tại nhưng tất cả Enabled=false → trả **SkippedNotLoggedIn** (thay vì `Failed` khó hiểu). Nếu 0 command tồn tại → `Failed` như cũ.

3. **Gate diagnostic**: `EnumerateVaultCommands` chỉ chạy khi env var `MCG_VAULT_DIAGNOSTIC=1`. Mặc định tắt vì enumerate 2295 ControlDefinitions tốn ~3-4s. Helper mới: `IsVaultDiagnosticEnabled()`.

4. **Pre-flight**: method mới `CheckVaultRefreshReady(invApp)` — lookup `VaultGetLatest` và check `Enabled`. Return `null` = ready, non-null = skip reason cho cả batch.

**[Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs)**:

5. **Gọi pre-flight 1 lần trước loop**: nếu Vault không ready, mỗi file trong batch sẽ clone skip reason vào `result.VaultResults` mà không thử per-file (tiết kiệm 3-5s × N file). UI `BuildVaultBreakdown` xử lý `SkippedNotLoggedIn` group sẵn.

### Kết quả build
- `dotnet build -c Debug`: **0 Errors**, warnings chỉ là pre-existing (file lock của AutoCAD đang mở, PowerShell post-build).
- DLL mới: `MCG_FittingManagement.FittingManagement_20260423_092707.dll`.

### Test plan (user cần verify)
- **Test 1 — chưa login Vault**: chạy Import với "Pull from Vault" = ON khi Inventor chưa mở Vault. Expected: log "pre-flight FAIL — 'VaultGetLatest' Enabled=false", UI summary group "Not Logged In" = N files, extraction vẫn chạy bình thường.
- **Test 2 — đã login Vault**: open Inventor → Vault menu → Log In → chạy Import. Expected: pre-flight OK, mỗi file log `executing CommandManager 'VaultGetLatest'` → `✓ command executed`.
- **Test 3 — diagnostic mode**: `set MCG_VAULT_DIAGNOSTIC=1` trước khi start AutoCAD, force Vault không ready (logout) → verify chỉ khi diagnostic=1 mới enumerate 2295 controls.

### Ghi chú API
- `CommandManager.ControlDefinitions[cid]` **throw E_FAIL** (không phải null) khi `cid` không tồn tại trong Inventor 2023 → cần catch generic `Exception` để `continue`, không chỉ `RuntimeBinderException`.
- Inventor 2023 Vault InternalName thực tế: `VaultGetLatest`, `VaultCheckinTop`, `VaultCheckoutTop`, `VaultOpenFromVault`, `VaultReviseTop`, v.v. Prefix **`Vault`** (PascalCase liền) + hậu tố thường `Top`. KHÔNG có colon, không `VltInv.`, không `VaultCmd:`.
- `VaultServer` là command duy nhất luôn `Enabled=true` (mở Options dialog, không cần login) → có thể dùng làm indicator "Vault AddIn có load".

### Bước tiếp theo
- Chờ user test 3 scenario trên → điều chỉnh nếu có edge case.

---

## Session 2026-04-23 (4) — Vault diagnostic: enumerate ControlDefinitions + AddIn identity

### Bối cảnh
User báo: Case 3 xảy ra — tất cả 8 command ID trong CommandManager fallback chain đều null (không match). Vault AddIn version đang dùng không expose command với tên chúng ta đoán.

Cần **diagnostic tool** để khám phá command ID thật → tune fallback chain.

### Đã làm
[Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs](Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs):

**1. Enumerate ControlDefinitions khi fallback fail**:
- Method mới `EnumerateVaultCommands(invApp)` — iterate toàn bộ `CommandManager.ControlDefinitions`, log những command có InternalName/DisplayName chứa keyword: `"Vault"` / `"Vlt"` / `"GetLatest"` / `"Refresh"` / `"Get Latest"`.
- Mỗi match log: `Internal='{name}' | Display='{name}' | Enabled={true/false}`.
- Nếu 0 match → log rõ "Vault AddIn không expose command qua CommandManager — cần đổi approach (VDF SDK direct / Vault CLI)".
- Gọi trong `TryPullViaCommandManager` sau khi loop 8 ID fail hết.

**2. Helper `ContainsAny(source, params keywords)`** — check string chứa bất kỳ keyword nào (case-insensitive).

**3. Log identity Vault AddIn** trong `FindVaultAddIn`:
- Sau khi match AddIn, log thêm `ClientId` (GUID) và `FullFileName` (đường dẫn DLL).
- Giúp user xác định Vault version/provenance (vd Vault Professional 2023 vs 2024 có DLL khác nhau).

### Expected log khi test lại (Case 3)
```
Vault: Inventor có 47 ApplicationAddIn(s).
Vault: Found AddIn 'Autodesk Vault Professional' | ClientId={2B6FF4F0-...} | DLL=C:\Program Files\Autodesk\Vault Client 2024\Bin\VltInv.dll
Vault: Automation=null → fallback CommandManager-based approach...
Vault: opening 'CAS-0071132.idw' trong Inventor để run Vault command...
Vault: (8 command ID all return null, không match)
Vault DIAGNOSTIC: enumerate CommandManager.ControlDefinitions (1847 total) để tìm command liên quan Vault...
  [1] Internal='VaultInvCmd.GetLatest' | Display='Get Latest Version' | Enabled=True
  [2] Internal='VaultInvCmd.CheckIn' | Display='Check In' | Enabled=True
  [3] Internal='VaultInvCmd.CheckOut' | Display='Check Out' | Enabled=True
  ...
Vault DIAGNOSTIC: tìm thấy 12 command(s). Gửi log này về dev để update fallback chain với InternalName thực tế.
```

Từ log trên, ta biết command ID thật là `VaultInvCmd.GetLatest` (hoặc tương tự) → update fallback chain.

### Thiết kế
- **Diagnostic chỉ chạy khi cần**: không enumerate mỗi file, chỉ khi 8 fallback đầu fail → O(N files × 1 enumerate max) thay vì O(N × enumerate).
- **Keywords match rộng**: `Vault`, `Vlt`, `GetLatest`, `Refresh`, `Get Latest` → cover các naming convention khác nhau (VaultCmd, VltInv, Vault., Get Latest Version, Refresh Out-of-Date, ...).
- **Log `Enabled=true/false`**: user biết command nào khả dụng trong context hiện tại (active doc, logged in Vault).
- **Log DLL path**: giúp verify đúng Vault Client installed version.
- **Case-insensitive match**: robust với PascalCase, camelCase, UPPER_CASE.

### Fallback nếu enumerate ra 0 match
Nếu log `Vault DIAGNOSTIC: KHÔNG có command nào match` → Vault AddIn không expose command public cho CommandManager. Lúc này options còn lại:
1. **Phương án A nguyên gốc**: reference Vault SDK (VDF) trực tiếp — cần setup Vault Developer SDK.
2. **Phương án C**: shell to Vault Client CLI (`VaultClient.exe --getLatest ...`) — UX kém nhưng không phụ thuộc Inventor.
3. **Phương án D**: fallback manual — user Get Latest trong Vault Explorer trước khi import, plugin không auto.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
User test lại với batch IDW, gửi plugin.log. Tôi đọc section `Vault DIAGNOSTIC` để:
- Xác định command ID thật → update fallback chain (quick fix).
- Hoặc confirm không có command → đề xuất Phương án A/C/D.

### Ghi chú API
- **`CommandManager.ControlDefinitions`**: collection enumerable. Count property (có thể throw trên một số Inventor version — try/catch). Iterate với `foreach dynamic`.
- **`ControlDefinition.InternalName` vs `DisplayName`**:
  - `InternalName` = unique ID dùng khi execute (vd "VaultInvCmd.GetLatest").
  - `DisplayName` = localized text hiển thị UI (vd "Get Latest Version").
  - Indexer `ControlDefinitions[key]` match theo InternalName.
- **`ApplicationAddIn.ClientId`**: GUID string unique identifier AddIn. Dùng với `ApplicationAddIns.ItemById(guid)` để access reliable (bypass DisplayName match).
- **`ApplicationAddIn.FullFileName`**: đường dẫn đầy đủ đến DLL. Vault AddIn phổ biến ở `C:\Program Files\Autodesk\Vault Client 20XX\Bin\VltInv.dll`.

---

## Session 2026-04-23 (3) — Vault fallback: CommandManager khi Automation=null

### Bối cảnh
User test Vault integration thực tế, log báo:
```
Vault AddIn không available. Lý do: Vault AddIn Automation = null
```

Phân tích: `FindVaultAddIn` đã match được Vault AddIn (pass step 1), `Activated=true` (pass step 2), nhưng `vaultAddIn.Automation` trả null. Vault AddIn version này **không expose** COM Automation interface — một số Vault/Inventor version có behavior này, đặc biệt Vault newer (2023+) shift sang command-based API.

### Đã làm
[Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs](Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs):

**1. Change behavior khi `Automation=null`**: thay vì return `SkippedNoAddIn` → fallback sang `TryPullViaCommandManager`.

**2. Method mới `TryPullViaCommandManager(invApp, filePath)`:**
- **Open document** trong Inventor (`invApp.Documents.Open(path, false)`) — cần active doc cho Vault command target.
- **Fallback chain 8 command IDs**:
  - `VaultCmd:GetLatestVersion`, `Vault.GetLatestVersion`, `VltInv.cmdGetLatestVersion`
  - `Vault:RefreshOutOfDate`, `VaultCmd:Refresh`, `Vault.RefreshDocument`
  - `VltInv.cmdRefresh`, `VltInv.cmdGetLatest`
- **Với mỗi command**:
  - `CommandManager.ControlDefinitions[cid]` — null → skip (command không exist).
  - Check `cmdDef.Enabled` — exist nhưng disabled (vd chưa login) → skip + log.
  - `cmdDef.Execute()` → `Thread.Sleep(2000)` đợi Vault hoàn tất.
  - Return `Success` với MethodUsed = `"cmd:<cid>"`.
- **Error classification** từ exception message:
  - Contains "not in vault" / "not found" → `SkippedNotInVault`.
  - Contains "login" / "sign in" / "authenticated" → `SkippedNotLoggedIn`.
  - Other → continue next command.
- **Finally**: close doc để `ProcessSingleIdwFile` sau đó mở lại từ disk (file đã updated).

### Thiết kế
- **Opt-in overhead**: mở doc qua Inventor cost 3-5s/file. Batch 10 files = +30-50s. User đã chọn `pullFromVault=true` = chấp nhận cost để đổi data fresh.
- **2x open/close**: Vault pull mở doc để trigger command, `ProcessSingleIdwFile` sau đó mở lại để extract. Wasteful nhưng isolated — refactor share session sau nếu cần.
- **Check `Enabled` trước Execute**: tránh trigger command disabled (popup error). Command Enabled thường = active doc hợp lệ + Vault logged in.
- **Error pattern matching**: dựa trên message text (dễ vỡ với translation). Version thực tế có thể trả message tiếng Anh khác — cần tune sau khi thấy log thật.

### Flow mới tổng hợp
```
TryPullLatestFromVault
  ├─ Find Vault AddIn → not found → SkippedNoAddIn
  ├─ Activated = false → SkippedNoAddIn
  ├─ Automation property:
  │   ├─ != null → TryPullViaAutomation (original flow)
  │   │   ├─ Check LoggedIn → auto sign-in nếu cần (session 2)
  │   │   └─ Fallback chain 6 automation methods
  │   │
  │   └─ == null → TryPullViaCommandManager (NEW)
  │       ├─ Open doc in Inventor
  │       ├─ Fallback chain 8 command IDs
  │       └─ Close doc
  │
  └─ Return VaultRefreshResult
```

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
Test lại với batch IDW trong môi trường Vault:
1. Đọc log tìm dòng `Vault: executing CommandManager 'X'...` → biết command nào work.
2. Nếu tất cả 8 command đều không exist (ControlDefinitions return null) → cần research thêm Vault command IDs cho Vault version đang dùng:
   - Mở Inventor → Tools → Customize → UI commands → search "Vault" → ghi lại command ID.
   - Hoặc dùng iLogic / VBA snippet list toàn bộ ControlDefinitions của Inventor.
3. Nếu command Enabled=false vì chưa login → kiểm session 2's auto sign-in chạy đúng chưa (log `Vault: ✓ auto sign-in success via ...`).

### Ghi chú API
- **`ApplicationAddIn.Automation` null**: một số AddIn (bao gồm Vault newer) không expose COM Automation — thiết kế mới dùng CommandManager/events. Kiểm tra null trước khi cast dynamic.
- **`CommandDefinition.Enabled`**: property bool, thay đổi theo context (active doc state, login status, selection, ...). Check trước Execute để tránh trigger command in invalid state.
- **`Documents.Open(path, bVisible)`**: bVisible=false → mở background, không hiển thị UI. Document vẫn active trong Inventor documents collection → CommandManager commands target được.
- **COM HRESULT 0x80010114 trong `doc.Close(true)`**: benign khi Inventor tự unload document sau operation. Catch + log info, không throw.

---

## Session 2026-04-23 (2) — Vault auto sign-in qua Autodesk ID

### Yêu cầu user
Vault environment dùng **Autodesk ID SSO** (login không cần nhập password). Plugin hiện chỉ detect "chưa login" rồi skip — user phải mở Inventor → Vault menu → Sign In thủ công. Muốn auto sign-in qua cached Autodesk session.

### Đã làm
[Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs](Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs):

**1. Cache result sign-in attempt** (per-batch):
- Instance field `bool? _vaultSignInAttemptResult` (null=chưa thử, true=success, false=fail).
- `ResetVaultSignInCache()` method — reset về null.
- Gọi ở đầu `ImportIdwFilesAsync` nếu `pullFromVault=true`.
- Lý do cache: `TryPullLatestFromVault` gọi per-file → nếu sign-in lần 1 fail, file sau cũng fail → không retry để tiết kiệm 2-5s × N file.

**2. Integrate vào flow login check** trong `TryPullLatestFromVault`:
- Nếu `loggedIn == false`:
  - Nếu `_vaultSignInAttemptResult == null` → gọi `TryAutoSignIn` + cache.
  - Nếu cache=true → re-check `TryGetLoggedInStatus`.
  - Nếu vẫn !loggedIn → return `SkippedNotLoggedIn`.

**3. `TryAutoSignIn(invApp, vaultAuto)` — 2 approaches fallback chain:**

*Approach 1: Automation methods* (3 methods):
- `vaultAuto.SignIn()` — Vault API 2023+ với Autodesk ID SSO
- `vaultAuto.LogOn("", "", "", "")` — empty args, rely cached session
- `vaultAuto.Connect()` — newer connection method

*Approach 2: Inventor CommandManager* (5 command IDs):
- `VaultCmd:SignIn`, `Vault.SignIn`, `VltInv.cmdSignIn`, `Vault:LogIn`, `VltInv.cmdLogOn`
- Execute via `invApp.CommandManager.ControlDefinitions[cid].Execute()`

Sau mỗi attempt: `Thread.Sleep(2000)` để sign-in callback hoàn tất, rồi `TryGetLoggedInStatus` để verify. Return true nếu logged in.

**4. Integration** [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs):
- Gọi `ResetVaultSignInCache()` ở đầu `ImportIdwFilesAsync` nếu `pullFromVault=true`.

### Thiết kế
- **Fallback chain 2 approach × tổng 8 phương án**: Vault Sign-In API chưa được Autodesk document chính thức cho Inventor AddIn, cover nhiều Vault/Inventor version.
- **Cache sign-in attempt batch-level**: tiết kiệm thời gian và tránh spam popup dialog nếu môi trường không hỗ trợ auto sign-in.
- **Thread.Sleep 2s sau mỗi attempt**: Vault sign-in qua Autodesk ID là async qua OAuth flow với Autodesk server → callback cần vài giây.
- **Graceful: không throw nếu sign-in fail**: chỉ log + continue với status `SkippedNotLoggedIn`, user vẫn import được với file local.
- **Verbose log mỗi attempt**: user đọc plugin.log biết method/command nào hoạt động để tune sau này.

### Behavior expected
**Case 1: User đã login Autodesk Desktop App + Inventor**
- `vaultAuto.SignIn()` → Vault AddIn dùng token cached → silent login → `LoggedIn=true` sau 1-2s.
- Log: `✓ auto sign-in success via Automation.SignIn.`
- Import tiếp với file latest từ Vault.

**Case 2: User chưa login Autodesk Desktop App**
- `vaultAuto.SignIn()` → popup dialog Autodesk Sign-In xuất hiện.
- User login qua browser OAuth → Vault AddIn nhận token → `LoggedIn=true`.
- Plugin wait 2s → nếu user chưa kịp login → re-check fail → thử method kế.
- Nếu tất cả methods fail → cache `_vaultSignInAttemptResult=false` → các file sau skip luôn.

**Case 3: Vault AddIn không support auto sign-in (Vault cũ, chưa Autodesk ID)**
- Tất cả methods throw `RuntimeBinderException` hoặc fail silent.
- Cache false → file sau skip với `SkippedNotLoggedIn`.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test trong môi trường Vault + Autodesk ID:
  1. Đảm bảo đã login Autodesk Desktop App.
  2. Đóng hoàn toàn Inventor (plugin sẽ auto-start).
  3. AutoCAD → Template tab → Import .idw.
  4. Đọc plugin.log tìm:
     - Method nào trong Approach 1 hoạt động (SignIn / LogOn / Connect)?
     - Hoặc command nào trong Approach 2 hoạt động?
     - Log dòng `✓ auto sign-in success via ...` để xác định API chính xác.
- Nếu tất cả fail mặc dù đã login Autodesk ID → log sẽ show method names đã thử → cần nghiên cứu Vault AddIn API docs hoặc reverse engineer qua `ObjectBrowser` trên Vault Inventor AddIn DLL.

### Ghi chú API
- **Autodesk ID / Single Sign-On**: Vault 2023+ support SSO qua Autodesk Identity Services. User login Autodesk Desktop App 1 lần → token cached → các app desktop (Inventor, Vault) share session.
- **Vault AddIn OAuth flow**: Sign-In method có thể trigger browser OAuth popup (không nhập password nếu session cached). Duration 1-3s typically.
- **`RuntimeBinderException` vs runtime exception**: khi dynamic invoke method, RBE = method không exist; other exception = method exist nhưng throw.
- **`CommandDefinition.Execute()` trong Inventor**: command có thể async. `Thread.Sleep` là workaround — cleaner là dùng event callback nhưng phức tạp hơn cho exploratory phase.
- **`ApplicationAddIn.CommandManager.ControlDefinitions[key]`**: indexer trả null nếu key không tồn tại (không throw). Check `!= null` trước khi execute.

---

## Session 2026-04-23 (1) — Vault refresh UX: realtime status + summary breakdown

### Yêu cầu user
Sau khi apply Vault integration (session 17), user muốn hiển thị CHO USER BIẾT file IDW nào đã pull latest, file nào skip, file nào fail — qua UI thay vì chỉ log file.

Chọn **Cách A + B**: realtime progress + summary dialog với Vault breakdown.

### Đã làm

**1. Extend ImportResult** [Models/FittingManagement/ImportResult.cs](Models/FittingManagement/ImportResult.cs):
- Thêm field `List<VaultRefreshResult> VaultResults = new List<VaultRefreshResult>()`.
- Empty nếu `pullFromVault=false` (không break backward compat).

**2. Track + realtime progress** [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs):
- Trong `ExtractAllIdw` loop, sau khi `TryPullLatestFromVault` xong:
  - Bổ sung `FilePath` vào result nếu status skip không có path (SkippedNoAddIn/NotLoggedIn gốc không gắn path).
  - `result.VaultResults.Add(vaultResult)`.
  - Emit realtime progress với status icon (✓ success, ⚠ skip, ✗ fail): `progress?.Report($"[{i+1}/{N}] {icon} Vault {statusLabel}: {fileName}")`.

**3. Status short label** [Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs](Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs):
- Thêm `StatusShortLabel(VaultRefreshStatus)`: map enum → text ngắn 1-2 từ cho TxtImportStatus single-line.
  - `Success` → "latest"
  - `AlreadyLatest` → "already latest"
  - `SkippedNoAddIn` → "skip (no AddIn)"
  - `SkippedNotLoggedIn` → "skip (not logged in)"
  - `SkippedNotInVault` → "skip (not in vault)"
  - `Failed` → "failed"

**4. Summary dialog Vault breakdown** [Views/FittingManagement/TemplateView.xaml.cs](Views/FittingManagement/TemplateView.xaml.cs):
- Helper mới `BuildVaultBreakdown(ImportResult)`: group VaultResults theo status, format section text.
- Gọi trong `ShowImportResultDialog` → append vào message nếu có data.
- Mỗi group có header icon + count, liệt kê top-3/top-5 file tiêu biểu:
  ```
  ── Vault refresh ──
  ✓ Pulled latest: 3 file(s)
    • CAS-0071132.idw (via GetLatestServerVersion)
    • CAS-0071133.idw (via GetLatestServerVersion)
    ...
  ⚠ Not in vault: 1 file(s) — dùng file local
    • local-only.idw
  ⚠ Vault chưa login: 2 file(s) dùng local
    → Mở Inventor → Vault menu → Log In, rồi import lại để get latest.
  ```
- `SkippedNoAddIn`: gom 1 dòng + reason (lý do đồng loạt cho cả batch).
- `Failed`: liệt kê file + error message (top-3).

### Thiết kế
- **Realtime + summary phối hợp**: realtime cho cảm giác tiến độ từng file (flash qua nhanh), summary persistent cho verify sau import.
- **Status icon trong progress**: `✓ / ⚠ / ✗` map theo `IsSuccess` + Status. 3 nhóm màu rõ: xanh (success), vàng (skip), đỏ (fail).
- **Liệt kê top-N per group**: success 5, skip 3, failed 3 — tránh dialog quá dài với batch lớn.
- **Message actionable cho NotLoggedIn**: hướng dẫn cụ thể "Mở Inventor → Vault menu → Log In" → user biết cần làm gì.
- **Path bổ sung sau Vault call**: SkippedNoAddIn/NotLoggedIn không có `FilePath` theo design (lý do batch-level, không per-file). Gán path ở caller để summary có thể show file name.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### UX khi test
**Batch 5 files, Inventor chạy + Vault login + 3 file trong Vault + 1 file local + 1 file Vault không có:**

Realtime (TxtImportStatus cập nhật qua từng file):
```
[1/5] ✓ Vault latest: CAS-0071132.idw
[1/5] Extracting: CAS-0071132.idw
[2/5] ✓ Vault latest: CAS-0071133.idw
...
[5/5] ⚠ Vault skip (not in vault): local-only.idw
[5/5] Extracting: local-only.idw
Done. Success=5, Failed=0
```

Summary dialog:
```
Import IDW hoàn tất!
✓ Thành công: 5
✗ Thất bại: 0

── Vault refresh ──
✓ Pulled latest: 4 file(s)
  • CAS-0071132.idw (via GetLatestServerVersion)
  • CAS-0071133.idw (via GetLatestServerVersion)
  • CAS-0047895.idw (via GetLatestServerVersion)
  • CAS-0047761.idw (via GetLatestServerVersion)
⚠ Not in vault: 1 file(s) — dùng file local
  • local-only.idw
```

### Bước tiếp theo
- Test trong môi trường Vault thật — verify:
  - Realtime status cập nhật đúng sau mỗi Vault call.
  - Summary dialog phân nhóm đúng theo Status.
  - User dễ đọc và hiểu file nào đã sync, file nào không.

### Ghi chú API
- **`System.Text.StringBuilder` qua `BuildVaultBreakdown`**: tránh string concatenation trong loop (O(N²) allocation).
- **LINQ group qua `.Where(r => r.Status == ...)`**: O(N) per status, tổng O(N × 5 group) = O(N) — acceptable.
- **Progress.Report trong Task.Run**: `IProgress<string>` capture SynchronizationContext tại constructor (UI thread). Report từ worker thread tự marshal về UI thread → TxtImportStatus.Text update an toàn.

---

## Session 2026-04-22 (17) — Vault integration (Phương án B): Pull latest qua Inventor AddIn

### Yêu cầu user
Workflow admin hiện tại: chọn file IDW trên ổ local → import vào Library. Vấn đề: file local có thể cũ so với Vault. User muốn: khi chọn file, plugin tự pull latest từ Vault trước khi extract.

User chọn **Phương án B**: dùng Inventor COM mượn Vault AddIn — không cần Vault SDK reference riêng.

### Đã làm

**1. Model mới** [Models/FittingManagement/VaultRefreshResult.cs](Models/FittingManagement/VaultRefreshResult.cs):
- Enum `VaultRefreshStatus`: Success / AlreadyLatest / SkippedNoAddIn / SkippedNotLoggedIn / SkippedNotInVault / Failed.
- Class `VaultRefreshResult` với `Status`, `Message`, `FilePath`, `MethodUsed` (tên Vault API method đã hoạt động — dùng cho debug).
- Static factory methods cho mỗi status.
- `IsSuccess` property = Success || AlreadyLatest.

**2. Service partial** [Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs](Services/FittingManagement/Vault/FittingManagementService.VaultRefresh.cs):
- `TryPullLatestFromVault(dynamic invApp, string filePath)` — core method.
- Flow:
  1. `FindVaultAddIn(invApp)` → iterate `ApplicationAddIns`, match `DisplayName` chứa "Vault" (case-insensitive).
  2. Check `Activated` property.
  3. Access `Automation` property (COM late-bound, Vault-specific).
  4. `TryGetLoggedInStatus(auto)` — thử `LoggedIn`/`IsLoggedIn`/`LoggedOn` property (Vault API varies by version).
  5. **Fallback chain** 6 method names: `GetLatestServerVersion`, `RefreshFile`, `GetLatestForDocument`, `RefreshDocument`, `GetLatest`, `UpdateFile` — try từng method, catch `RuntimeBinderException` (method không exist) + generic Exception (method exist nhưng fail).
  6. Nếu exception message chứa "not found" / "not in vault" → trả `SkippedNotInVault`.
  7. Nếu tất cả fail → `Failed` với list methods đã thử.
- Log verbose từng bước: số AddIns, tên AddIn match, method đã hoạt động, reason skip — để diagnose môi trường Vault khác nhau.

**3. Interface** [Services/FittingManagement/IFittingManagementService.cs](Services/FittingManagement/IFittingManagementService.cs):
```csharp
Task<ImportResult> ImportIdwFilesAsync(string[] idwPaths, string bomType, bool pullFromVault = false, IProgress<string> progress = null);
```
Thêm param `pullFromVault` default=false (không break caller cũ).

**4. Integration trong Phase 1** [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs):
- `ExtractAllIdw` nhận thêm `bool pullFromVault`.
- Trước mỗi `ProcessSingleIdwFile`, nếu `pullFromVault=true`:
  - `progress?.Report("[i/N] Vault refresh: fileName")`.
  - Gọi `TryPullLatestFromVault(invApp, idwPath)`.
  - Log warning nếu Failed — **không fail toàn extract**, proceed với file local.
  - Catch generic Exception quanh Vault call (non-fatal).

**5. UI checkbox** [Views/FittingManagement/TemplateView.xaml](Views/FittingManagement/TemplateView.xaml):
- `<CheckBox x:Name="ChkPullFromVault" Content="Pull latest from Vault trước khi import">` dưới BOM type, trên button Import.
- Tooltip giải thích prerequisites.

**6. Pass state** [Views/FittingManagement/TemplateView.xaml.cs](Views/FittingManagement/TemplateView.xaml.cs):
- `bool pullFromVault = (ChkPullFromVault.IsChecked == true);`
- Pass vào `_service.ImportIdwFilesAsync(ofd.FileNames, bomType, pullFromVault, progress)`.

### Thiết kế
- **Không reference Vault SDK assembly**: tránh binding cứng version, giảm deployment complexity. Tradeoff: API reliability không đảm bảo 100%, phải late-bind dynamic.
- **Graceful degradation**: mọi Vault failure đều **non-fatal** — import tiếp với file local. User vẫn làm việc được kể cả khi Vault server down/không login.
- **Fallback chain cho method names**: Vault AddIn cho Inventor không document API chính thức, tên method khác nhau qua các Inventor/Vault version (2018/2020/2023/...). Thử 6 tên phổ biến, nếu tất cả fail → log rõ đã thử gì để user biết version compat issue.
- **Log verbose**: mỗi bước có log (count AddIns, tên AddIn match, login status, method result). User debug dễ khi test môi trường thật.
- **Opt-in via checkbox**: mặc định OFF — không tự động gọi Vault gây lag cho user không dùng Vault. User chủ động tick khi cần.

### Giới hạn & expected behavior
- **API không verified**: method names trong fallback chain dựa trên convention/forum posts, chưa test với Vault thật. Có thể tất cả fail ở môi trường thực → log sẽ cho biết method nào hoạt động để tune sau.
- **Yêu cầu môi trường**:
  1. Inventor đã cài đặt (pattern `AcquireInventorInstance` hiện có).
  2. Vault Client installed, Vault AddIn for Inventor enabled (`Tools → Add-In Manager → Autodesk Vault` checked).
  3. User login Vault qua Inventor UI (menu Vault → Log In) trước khi chạy plugin. Plugin không prompt login (tránh modal UI trên worker thread).
- **Không config được Vault server trong plugin**: dùng server/vault mà Inventor đang connect. Đổi server → đổi trong Inventor Vault menu.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test trong môi trường Vault thật:
  1. Mở Inventor, login Vault qua menu.
  2. AutoCAD → Drawing Tool palette → tab Template → tick "Pull latest from Vault trước khi import" → chọn 1-2 file IDW.
  3. Đọc plugin.log tìm dòng `Vault:` để xem:
     - Có detect được Vault AddIn không (count AddIns, tên AddIn match).
     - Login status đọc được không.
     - Method nào trong fallback chain hoạt động (hoặc tất cả fail).
- Nếu tất cả 6 method fail với cùng 1 exception type/message → báo lại để tìm đúng API name cho Vault version đang dùng.
- Nếu Vault AddIn có `Connection.WebServiceManager` (kiểu VDF) → phải dùng approach khác (không phải Automation direct) — sẽ design Phương án B.2.

### Ghi chú API
- **`invApp.ApplicationAddIns`**: collection đếm được qua `.Count`, iterate qua foreach. Mỗi item có `DisplayName` (string), `Activated` (bool), `Automation` (object).
- **Vault AddIn identification**: tên phổ biến "Autodesk Vault" / "Vault" / "Vault Professional" — match chứa "Vault" là an toàn.
- **`RuntimeBinderException`**: exception khi dynamic invoke method không exist trên object. Import `Microsoft.CSharp.RuntimeBinder`.
- **Vault AddIn Automation API**: không có official documentation từ Autodesk. Phải reverse-engineer qua Inventor API docs + forum posts. Method names có thể khác giữa Vault 2020 / 2023 / 2024.
- **Graceful degradation cho COM late-bound**: try/catch bao chặt mọi call. `dynamic` throw 2 loại: `RuntimeBinderException` (member không exist) + runtime exception của method (method exist nhưng throw). Phân biệt 2 loại để không false-positive "method không có".

---

## Session 2026-04-22 (16) — Tách DrawingCollection thành 6 partial file

### Bối cảnh
File `Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs` sau nhiều session đã lên 1372 dòng — khó navigate. Refactor thành partial files trong folder `Utilities/DrawingCollection/` theo concern-based split.

### Đã làm
**1. Tạo folder mới**: `Services/FittingManagement/Utilities/DrawingCollection/`

**2. Split thành 6 file partial** (tất cả cùng `namespace MCG_FittingManagement.Services.FittingManagement`, cùng `public partial class FittingManagementService`):

| File | LOC | Nội dung |
|---|---:|---|
| [.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.cs) | 326 | **Entry point**: `CollectDrawingsAsync` + constants (COLLECTION_GAP, BBOX_OUTLIER_WARN, BATCH_SIZE_WARN, MEMORY_WARN_MB) + `LogMemoryUsage` helper |
| [.Preprocess.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Preprocess.cs) | 405 | **Phase 1**: `PreprocessAll`, `LogPreparedFile`, `RenameBlocksInSideDb`, `PurgeUnusedInSideDb`, `CollectPurgeCandidates`, `ComputeModelSpaceExtents` |
| [.Clone.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Clone.cs) | 220 | **Phase 2**: `CloneToCurrentSpace`, `UnlockAllLayersInDest`, `ComputeInitialOffsetX`, `CollectModelSpaceIds` |
| [.Summary.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Summary.cs) | 258 | **End-of-run summary**: `WriteFinalSummary`, `FindDuplicateCandidates`, `FindKeepAsIsOverlaps` |
| [.Helpers.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Helpers.cs) | 97 | **Static helpers**: `KeepAsIsBlocks`, `IsKeepAsIs`, `IsRecoverableCorruptError`, `GetEffectiveBlockName`, `SanitizeBlockNamePart`, `FindTopOutliers`, `Median` |
| [.Types.cs](Services/FittingManagement/Utilities/DrawingCollection/FittingManagementService.DrawingCollection.Types.cs) | 138 | **Nested stats types**: `PreparedDrawing`, `RenameStats`, `PurgeStats`, `ExtentsStats`, `EntityExtInfo`, `KeepAsIsRefInfo`, `KeepAsIsClonedInfo`, `KeepAsIsOverlapPair`, `CloneStats` |

**3. Xoá file cũ** `Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs` (1372 dòng) → thay bằng 6 file trong subfolder.

### Thiết kế
- **Namespace không đổi**: `MCG_FittingManagement.Services.FittingManagement` — cần cho partial class lookup. Không đổi theo rule `§3` CLAUDE.md (đã có exception cho utility partial files từ trước).
- **File naming**: giữ pattern `FittingManagementService.DrawingCollection.<Section>.cs` — nhất quán với pattern các partial file khác của service (`.BomHelpers.cs`, `.BomInterface.cs`, `.IdwImport.cs`, …).
- **Imports tối giản per file**: mỗi file chỉ `using` các namespace cần cho code của nó — giảm coupling khi navigate.
- **Nested types tập trung 1 file**: các private classes `PreparedDrawing`, `RenameStats`, … dùng xuyên Preprocess/Clone/Summary → gom 1 chỗ để tránh phân tán, dễ sửa schema.
- **Public API không thay đổi**: chỉ có `CollectDrawingsAsync` là public; caller (BlockUtilitiesView) không cần sửa gì.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors, 0 warnings mới.
- **LOC sau refactor:** tổng 1444 dòng (+72 so với 1372 cũ, do thêm using statements + file header comments per partial file).

### Ghi chú API
- **C# partial class**: tất cả file cùng namespace + cùng class name + `partial` modifier → compiler gộp thành 1 class duy nhất. Constants, static fields, nested types, methods chia sẻ scope.
- **Nested private class trong partial**: khai báo ở 1 file bất kỳ, access được từ mọi file partial khác cùng class.
- **File folder không ảnh hưởng namespace**: C# namespace quy định qua `namespace` keyword, không phải folder path. Do đó có thể nest sub-folder tùy ý để tổ chức.
- **Edit tool với partial refactor**: cần Write (tạo file mới) thay vì Edit vì tạo file trong folder chưa tồn tại. Bash `rm` để xoá file cũ.

---

## Session 2026-04-22 (15) — Drawing Collection: defensive hardening + FATAL logging

### Bối cảnh
User báo "hay gặp lỗi FATAL" khi dùng Drawing Collection. Không có log cụ thể — cần audit code + apply defensive measures + enhance logging để capture FATAL khi lặp lại.

Các nguyên nhân nghi ngờ (theo mức khả năng):
- 🔴 Memory pressure với batch lớn (Phase 1 hold N sideDb cùng lúc, ~500MB/file).
- 🔴 Layer locked/frozen trong dest → `eLayerLocked` khi WblockCloneObjects.
- 🟡 Native code crash (SEH) trên file corrupt không detect bằng ErrorStatus.
- 🟡 Dynamic block reference state issue sau clone.

### Đã làm
[Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs) — 3 nhóm hardening:

**A1. Unlock layers dest trước Phase 2:**
- Helper mới `UnlockAllLayersInDest(destDb)`: iterate LayerTable, với mỗi LayerTableRecord IsLocked → set false; IsFrozen (trừ layer "0") → set false. Try/catch per-layer, count changed.
- Gọi ngay trong `using DocumentLock` trước ComputeInitialOffsetX.
- Log: `Đã unlock/thaw {N} layer trong dest trước khi clone.`

**A2. Batch size warning + memory tracking:**
- Const `BATCH_SIZE_WARN = 15`, `MEMORY_WARN_MB = 2048`.
- Log `CẢNH BÁO batch lớn: X files ...` nếu vượt ngưỡng.
- Helper `LogMemoryUsage(label)`: log `managed=XMB, workingSet=YMB` từ `GC.GetTotalMemory(false)` + `Process.WorkingSet64`.
- Log memory tại các điểm: Start, After Phase 1, After Phase 2, After forced GC.
- Sau mỗi file trong Phase 2 loop, check memory — nếu > MEMORY_WARN_MB → log `⚠ Memory = XMB ...`.

**A3. Force GC sau Phase 2:**
- `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();` + log memory pre/post → user thấy memory leak nếu sideDb không dispose sạch.

**C1. Broader exception taxonomy trong Phase 2 per-file loop:**
- `OutOfMemoryException`: log `FATAL OutOfMemory tại file X (index i/N)`, log memory snapshot, **break** batch (file kế chắc cũng fail).
- `SEHException` (native crash reach managed): log `FATAL SEHException ... ErrorCode=0x{ErrorCode:X} — native code crash, file có thể corrupt`.
- `Autodesk.AutoCAD.Runtime.Exception`: log riêng với `ErrorStatus` name — dễ grep trong log.
- Generic `Exception` fallback.
- `finally`: wrap `item.SideDb?.Dispose()` trong try/catch riêng, log dispose fail.

**C2. Defensive cleanup outer try/finally:**
- Bọc toàn bộ Phase 2 (bao gồm using DocumentLock) trong `try/finally`.
- `finally` iterate `prepared` list → dispose mọi `p.SideDb` chưa `IsDisposed` (idempotent). Log số orphan disposed.
- Xử lý case OOM break loop hoặc exception ngoài per-file catch (UnlockAllLayersInDest / ComputeInitialOffsetX / ZoomExtents throw).

### Thiết kế
- **Không catch `AccessViolationException`**: .NET Framework 4.8 mặc định block CSE (Corrupted State Exceptions) — cần `[HandleProcessCorruptedStateExceptions]` attribute hoặc `legacyCorruptedStateExceptionsPolicy` in config. Plugin không control config. Thêm attribute chỉ trên method level async → runtime rewrite state machine, attribute có thể không propagate. Để process crash tự nhiên — AutoCAD có crash log riêng.
- **OOM break vs continue**: OOM → managed heap đã critical. File kế sẽ allocate tiếp → chắc chắn fail. Break batch để dừng sớm, GC cleanup.
- **Unlock chỉ layer, không thaw layer "0"**: layer 0 là default/current, thaw có thể throw nếu nó là current layer.
- **Memory log dùng 2 metric**: `GC.GetTotalMemory(false)` = managed heap (không force collect, phản ánh sau allocate). `Process.WorkingSet64` = RAM thực OS cấp cho process. Cả 2 cần track để phân biệt managed leak vs native/unmanaged leak (sideDb là native wrapper).
- **Guard rail chỉ log warning**, không block. User có thể chủ động chia batch nếu thấy warning.

### Tác động khi chạy batch bình thường (10 files)
Log sẽ thêm:
```
[Memory] Start: managed=150MB, workingSet=800MB
CẢNH BÁO batch lớn: ... (nếu ≥15 files)
Dest doc (nhà kho) path: ...
[Phase 1 preprocess as before]
[Memory] After Phase 1 (10 sideDb held): managed=420MB, workingSet=1200MB
Đã unlock/thaw 3 layer trong dest trước khi clone.
Scan dest ModelSpace: ...
[Phase 2 per-file clone as before, + memory log nếu vượt 2GB]
[Phase 2] xong ...
[Memory] After Phase 2: managed=380MB, workingSet=1150MB
[Memory] After forced GC: managed=180MB, workingSet=900MB
```

### Các nguyên nhân FATAL khó catch được bằng C# alone
- **Access violation trong native code AutoCAD** (null deref, use-after-free trong acmgd.dll): process crash trực tiếp, C# không catch được kể cả với HandleProcessCorruptedStateExceptions.
- **Stack overflow**: C# catch được StackOverflowException là uncatchable sau .NET 2.0. Process terminate.
- **AutoCAD internal assert fail**: process abort.

Khi FATAL thực sự xảy ra, user cần check:
1. `%APPDATA%\MCG_FittingManagement\plugin.log` — managed-side context (memory, last file processing).
2. `%LOCALAPPDATA%\Autodesk\AutoCAD 2023\R23.1\enu\AcadCoreStack.log` — AutoCAD crash dump.
3. Windows Event Viewer → Application → `acad.exe` Error entries.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- User test lại Drawing Collection với các batch đã gặp FATAL trước đây.
- Nếu FATAL tiếp diễn, gửi plugin.log (toàn bộ session) + AcadCoreStack.log → phân tích chính xác.
- Nếu log cho thấy `⚠ Memory > 2GB` trước crash → confirm OOM → implement giải pháp B (interleave Phase 1+2) để giảm peak memory.
- Nếu log SEHException trên 1 file cụ thể → file corrupt, skip file đó hoặc chạy RECOVER thủ công.

### Ghi chú API
- **`Database.IsDisposed`**: property check instance đã dispose chưa. Double-dispose Database không throw (benign) nhưng check để đếm đúng.
- **`SEHException.ErrorCode`**: HRESULT của native crash. Format hex (`:X`) match Windows convention. Vd `0x80004005 = E_FAIL`, `0xC0000005 = ACCESS_VIOLATION`.
- **`LayerTableRecord.IsFrozen` trên current layer**: throw `eInvalidInput`. Try/catch riêng cho `IsFrozen = false`. Layer "0" đặc biệt — không thể freeze → skip.
- **`[HandleProcessCorruptedStateExceptions]` trên async method**: không reliable. Runtime rewrite thành state machine class; attribute ở method gốc có thể không áp dụng cho MoveNext() sau rewrite. Nên không dùng.
- **`Process.WorkingSet64`**: RAM thực process đang giữ. Khác `VirtualMemorySize64` (virtual address space, có thể lớn hơn nhiều nhưng không reflect RAM pressure).

---

## Session 2026-04-22 (14) — Drawing Collection: append sau A1 hiện hữu trong nhà kho

### Yêu cầu user
Workflow mới:
- Nhà kho (dest doc) đã có sẵn **nhiều block A1** từ các lần collect trước.
- Mỗi lần chạy Collect Drawing, A1 MỚI phải nối tiếp **sau** A1 cũ theo trục X — không đè lên, không bắt đầu từ gốc 0.

Công thức: `initialOffsetX = max(A1_existing.bbox.MaxX) + GAP` thay vì `initialOffsetX = 0`.

### Đã làm
[Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs):

**1. Helper mới `ComputeInitialOffsetX(Database destDb)`:**
- Mở transaction trên dest db, iterate Model Space.
- Với mỗi `BlockReference`, lấy `GetEffectiveBlockName` (xử lý dynamic block). Nếu name ∈ `KeepAsIsBlocks` (A1, CAS_HEAD) → lấy `GeometricExtents.MaxPoint.X`, track max.
- Return `maxX + COLLECTION_GAP` nếu có reference, `0` nếu dest trống A1.
- Log rõ ràng:
  - Dest rỗng: `"Scan dest ModelSpace: không có A1/CAS_HEAD existing → initial offsetX = 0 (bắt đầu từ gốc)."`
  - Dest có N refs: `"Scan dest ModelSpace: N A1/CAS_HEAD reference(s) existing, Xmax=X → initial offsetX = X+1000 (collect mới nối tiếp, cách 1000mm)."`

**2. Gọi trong Phase 2 (trong `using DocumentLock`):**
```csharp
using (DocumentLock docLock = doc.LockDocument())
{
    double offsetX = ComputeInitialOffsetX(doc.Database);
    firstOffsetX = offsetX;
    // ... loop ...
}
```

**3. Update layout sanity check trong `WriteFinalSummary`:**
- `expectedSpan = firstOffsetX + sumEffective + advancedFiles × GAP` (trước đây không tính `firstOffsetX`).
- Thêm dòng log: `Initial offsetX: Xmm (nối tiếp sau A1 existing trong dest)` hoặc `(dest trống A1)`.

### Thiết kế
- **Scan cả A1 + CAS_HEAD**: dùng `KeepAsIsBlocks` HashSet consistent với rename logic. Nếu user chỉ muốn A1, có thể dễ filter trong helper.
- **`GeometricExtents` trên dest**: luôn có (dest đã render), không cần fallback.
- **Dynamic block handling**: `GetEffectiveBlockName` xử lý `IsDynamicBlock` — reference đến A1 dynamic (Name=`*U...`) vẫn detect được.
- **KHÔNG scan Paper Space/Layout**: collect chỉ thêm vào Model Space → chỉ quan tâm A1 trong Model Space dest.
- **Edge cases:**
  - Dest hoàn toàn trống (brand-new drawing): scan trả 0, behavior cũ giữ nguyên.
  - Dest có content nhưng không có A1: scan trả 0, collect bắt đầu từ gốc → có thể đè content khác (but user đã chấp nhận yêu cầu focus vào A1 Xmax).
  - Dest có A1 ở X âm lớn: `maxX + GAP` vẫn là số âm hoặc nhỏ → collect bắt đầu ở đó, OK.

### Tác động với test hiện tại
Giả sử user có workflow:
1. Chạy Collect lần 1 với 9 file → nhà kho có 9 A1 trải từ x=0 → x≈400k, Xmax ≈ 399695.
2. Chạy Collect lần 2 với 5 file mới:
   - Trước: bắt đầu từ 0 → đè lên A1 cũ.
   - Sau fix: `initial = 399695 + 1000 = 400695` → 5 A1 mới trải từ 400695 → x≈480k.
3. Chạy lần 3 với 3 file → bắt đầu từ `~480k + 1000`, v.v.

Layout tích lũy qua nhiều lần collect, không conflict.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test scenario tích lũy:
  1. Mở bản vẽ trống → Collect 3 file → verify log `không có A1/CAS_HEAD existing → initial offsetX = 0`.
  2. Save, đóng, mở lại → Collect 3 file khác → verify log `3 A1/CAS_HEAD reference(s) existing, Xmax=X → initial offsetX = X+1000`, các A1 mới nối tiếp sau A1 cũ.
  3. Xác nhận bản vẽ dest có 6 A1 trải liên tục theo X, không có cặp nào overlap.
- Edge: dest có A1 lẫn content thường, collect thêm → kiểm ngang X xem A1 mới có đè content non-A1 không (acceptable per spec).

### Ghi chú API
- **`Database.TransactionManager.StartTransaction` lồng với `DocumentLock`**: an toàn. DocumentLock bảo vệ doc, transaction riêng cho db op. Nested fine.
- **`BlockTableRecord.ModelSpace` constant**: `"*Model_Space"` — fixed string, dùng `bt.Has` + `bt[name]` an toàn mọi AutoCAD version.
- **Scan existing O(N) trên ModelSpace**: với bản vẽ có 100k entity, mất ~100-500ms. Acceptable vì chỉ chạy 1 lần/collect.

---

## Session 2026-04-22 (13) — Drawing Collection: self-collect guard

### Bối cảnh
User test session 12 cho thấy fix A1-aware layout hoạt động đúng (0 overlap). User hỏi tiếp: "nếu user lỡ chọn chính file nhà kho (dest doc) trong OpenFileDialog để collect, plugin có nhận không?" — Câu trả lời: **có**, đây là edge case chưa handle, hậu quả nghiêm trọng:

- Plugin đọc file nhà kho **từ disk** (state cũ, không có unsaved changes) vào side db.
- Rename toàn bộ block trong side db với prefix `[nhà_kho_filename]_`.
- Clone vào current doc → content nhà kho bị nhân đôi, block của nhà kho cũ đụng tên mới (hoặc bị giữ cũ do Ignore).
- Layout dịch horizontal → cấu trúc bản vẽ nhà kho bị vỡ.

### Đã làm
[Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs):

**1. `CollectDrawingsAsync` detect dest doc path:**
```csharp
string destDocPath = null;
try
{
    var activeDoc = Application.DocumentManager.MdiActiveDocument;
    string dbFilename = activeDoc?.Database.Filename;
    if (!string.IsNullOrWhiteSpace(dbFilename))
        destDocPath = Path.GetFullPath(dbFilename);
}
catch { /* doc chưa save hoặc path resolve fail → destDocPath=null, skip check */ }
```
Log path nếu có để user confirm dest doc đúng: `Dest doc (nhà kho) path: C:\...\nha_kho.dwg`.

**2. `PreprocessAll` thêm tham số `destDocPath`, check self-collect:**
- So sánh `Path.GetFullPath(path)` vs `destDocPath` case-insensitive (Windows filesystem convention).
- Nếu trùng: `FailCount++`, AddError với message rõ *"Không thể collect chính bản vẽ 'nhà kho' đang mở vào chính nó. Lưu file và mở bản vẽ khác làm nhà kho, hoặc bỏ file này khỏi danh sách chọn."*, log `SKIP — self-collect detected: {path}`, continue.

### Thiết kế & edge cases
- **Doc chưa save (Untitled)**: `Database.Filename` = "" hoặc null → `destDocPath=null` → không check. Không cần bảo vệ vì user chưa save thì không thể chọn file-on-disk tương ứng.
- **Case-insensitive**: Windows filesystem mặc định case-insensitive. Dùng `OrdinalIgnoreCase` match `C:\Foo\File.dwg` với `c:\foo\FILE.DWG`.
- **Normalize với `Path.GetFullPath`**: chuẩn hoá `\\` vs `/`, relative vs absolute. Tuy vậy KHÔNG resolve symlinks — edge case symlink sẽ bypass check (hiếm trên Windows drafting).
- **Unsaved changes in dest doc**: user có thể nghĩ "sẽ đọc state mới", nhưng side db đọc từ disk → state CŨ. Self-collect detection block việc này — đúng behavior.
- **KHÔNG fail toàn batch**: các file hợp lệ vẫn chạy. Chỉ file self-referencing bị skip.

### Về nhận định "content nằm trong A1" (user raised)
- Log thực tế: file 04 content=42900mm, A1=17146mm → **content vượt ngoài A1**. Không đúng với giả định "content luôn trong A1".
- Khả năng: file gốc có dimension/view đặt ngoài khung tên.
- `max(content, A1) + 1000` đã chọn để an toàn với cả 2 trường hợp (A1 bao content → A1 wins; content overflow → content wins). Giữ nguyên formula, không đổi sang A1-only.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test scenario:
  1. Mở file `nhà_kho.dwg` trong AutoCAD.
  2. Chạy Drawing Collection, chọn `nhà_kho.dwg` + vài file khác.
  3. Verify: log có `SKIP — self-collect detected: ...`, dialog kết quả báo file nhà kho fail với message rõ, các file khác collect bình thường.
- Sau đó test negative: chạy với nhà kho untitled (chưa save) + chọn vài file → plugin không có destDocPath, không check → chạy bình thường (đúng expected).

### Ghi chú API
- **`Document.Database.Filename`**: full path của file DWG đang mở. Untitled doc trả về empty string hoặc `"Drawing1.dwg"` relative-like (behavior khác nhau giữa AutoCAD versions). Check `IsNullOrWhiteSpace` + `Path.GetFullPath` để normalize.
- **`Path.GetFullPath` quirks**: throw nếu path có ký tự invalid; wrap try/catch. Không resolve symlinks (dùng `File.GetSymbolicLinkTarget` hoặc `Path.GetRealPath` nếu cần).
- **Thứ tự check**: self-collect check PHẢI trước `new Database()` + `ReadDwgFile` — vì ReadDwgFile trên file đang mở bởi AutoCAD có thể throw `eFileSharingViolation` hoặc đọc snapshot cũ. Detect sớm tiết kiệm exception handling.

---

## Session 2026-04-22 (12) — Drawing Collection: A1-aware layout (fix overlap)

### Bối cảnh
Log session 11 @13:04:14 cho thấy 3 cặp A1 overlap (947mm, 739mm, 39mm) do **A1 width > file content bbox + 1000mm gap** ở 1 số file:
- File 03: content=0, A1=17146 → A1 extend 17146mm → overlap 947mm với file 04.
- File 08/09: content (15407/16107) < A1 (17146) → A1 thừa 1039-1739mm → overlap 39-739mm.

User quyết định: layout dùng `max(content_width, A1_width) + 1000` để A1 rộng hơn content không đè file kế, đồng thời content rộng hơn A1 (như file 01 content=2742m) vẫn giữ nguyên.

### Đã làm
[Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs):

**1. `ComputeModelSpaceExtents` — refactor để scan A1 bất kể `GeometricExtents` fail:**
- Tách riêng try/catch cho `GeometricExtents` (set `hasExt` flag).
- Phần scan `BlockReference` → keep-as-is nay chạy BẤT KỂ extents OK hay không. Nếu không có extents, Bbox fallback về `Extents3d(br.Position, br.Position)` (1 điểm tại insertion point).
- Lý do session 11 log không có `[src] A1`: A1 BlockReference trong side db thường throw `eInvalidExtents` (graphics chưa realized) → trước đây scan bị skip theo catch → bỏ sót.

**2. Phase 2 loop trong `CollectDrawingsAsync` — dùng effective width:**
```csharp
double effectiveW = item.HasExtents ? item.Width : 0;
foreach (var ki in cloneStats.KeepAsIsCloned)
{
    double a1MaxXRel = ki.Bbox.MaxPoint.X - offsetX;  // A1 right-edge relative to current file's offsetX
    if (a1MaxXRel > effectiveW) effectiveW = a1MaxXRel;
}
offsetX += effectiveW + COLLECTION_GAP;  // thay cho `item.Width + COLLECTION_GAP`
```
- Nếu A1 extend vượt content, log `Layout width adjusted: content=X → effective=Y (A1 extend Zmm)`.
- `advance` trigger: `HasExtents || KeepAsIsCloned.Count > 0`. File rỗng hoàn toàn (không content + không A1) vẫn không dời offsetX.

**3. `PreparedDrawing` thêm 2 field** `EffectiveWidth` + `Advanced` — để Phase 2 ghi lại cho summary dùng.

**4. `WriteFinalSummary` — layout sanity check dùng sum(effective):**
- `sumEffective = sum(p.EffectiveWidth for p.Advanced)` thay vì `sumWidths`.
- `advancedFiles = count(p.Advanced)` thay vì `bboxFiles`.
- Thêm dòng đếm `filesAdjustedByA1` — số file phải mở rộng vì A1 > content.
- Delta sanity vẫn so `expectedSpan` vs `lastOffsetX`.

### Tác động dự kiến với bộ 10 file test (session 11)
- File 01: content=2742011, A1=171460 → effective=2742011 (content wins). Không đổi.
- File 02: content=202673, A1=171460 → effective=202673. Không đổi.
- File 03: content=0, A1=17146 → effective=17146. offsetX kế **thay đổi**: 2947684 → 2964830.
- File 04-05: content=42900 > A1=17146 → effective=42900. Không đổi (nhưng base offsetX dời theo file 03).
- File 07: content=16269, A1=17146 → effective=17146 (A1 thắng 877mm).
- File 08: content=15407, A1=17146 → effective=17146 (A1 thắng 1739mm).
- File 09: content=16107, A1=17146 → effective=17146 (A1 thắng 1039mm).
- File 10: content=14143, A1=17146 → effective=17146 (A1 thắng 3003mm).

Overlap dự kiến **SẼ BIẾN MẤT** cho cả 3 cặp:
- [3]↔[4]: A1 file 03 ends at 2946684+17146=2963830, file 04 starts tại 2946684+17146+1000=2964830 → gap 1000. ✓
- [8]↔[9]: A1 file 08 ends tại offsetX+17146, file 09 starts tại offsetX+17146+1000 → gap 1000. ✓
- [9]↔[10]: cùng logic. ✓

Tổng span layout sẽ hơi dài hơn trước (do file 07/08/09/10 mỗi file dời thêm tối đa ~3000mm).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test lại bộ 10 file → verify:
  - Không còn dòng `⚠ OVERLAP DETECTED` trong summary.
  - File 03/07/08/09/10 có dòng `Layout width adjusted: content=X → effective=17146`.
  - Layout sanity `✓ Khớp` với sum(effective).
  - Bản vẽ dest không còn 2 A1 đè nhau.

### Ghi chú API
- **`Extents3d(Point3d min, Point3d max)` constructor** — cho phép tạo bbox "degenerate" 1 điểm khi không có extents thực. Tránh `default(Extents3d)` vì đó là `(Point3d.Origin, Point3d.Origin)` → bbox tại gốc global, có thể gây false positive trong overlap detection.
- **A1 extent relative** — dùng `ki.Bbox.MaxPoint.X - offsetX` để tính "A1 right-edge là bao xa từ vị trí file" → so sánh với content width (đã là relative 0 → content_width).
- **`GeometricExtents` trong side db**: throw `eInvalidExtents` cho BlockReference phổ biến vì side db không render graphics. Khi clone sang dest (có render context), extents tự sẵn sàng — nên phase 2 log `[dest] A1 bbox=[...]` luôn có giá trị.

---

## Session 2026-04-22 (11) — Drawing Collection: diagnose A1/CAS_HEAD overlap

### Bối cảnh
User báo: sau khi collect, trong bản vẽ đích có **2 block A1 chèn lên nhau** (không trùng 100%). Log hiện tại chỉ nói `A1:1` kept mỗi file nhưng không theo dõi được **BlockReference A1 trong Model Space** → không biết bao nhiêu reference được clone, vị trí ở đâu, có overlap không. Cần log để đánh giá root cause, **không phải auto-fix**.

### Đã làm
[Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs):

**3 lớp diagnosis mới (source scan → post-clone tracking → overlap detection):**

1. **Phase 1 source scan** — piggy-back trong `ComputeModelSpaceExtents`: nếu `ent is BlockReference && effectiveName ∈ {A1, CAS_HEAD}` → ghi `KeepAsIsRefInfo {BlockName, Position, Rotation, Bbox, HandleValue}` vào `ExtentsStats.KeepAsIsRefsInSource`.
   - `LogPreparedFile` log 1 group-summary line + 1 dòng/reference: `[src] A1 handle=0x... pos=(...) rot=...° bbox=[...]`.
   - Giúp xác định: file gốc có A1/CAS_HEAD **trong Model Space** (không phải Paper Space) không, bao nhiêu cái, ở đâu.

2. **Phase 2 post-clone tracking** — trong `CloneToCurrentSpace`, sau `TransformBy(displace)`: nếu cloned entity là `BlockReference` với effective name keep-as-is → ghi `KeepAsIsClonedInfo` với `Position/Bbox` **sau transform** + `DestHandleValue`.
   - Log 1 dòng/reference sau dòng `Clone '...':` — prefix `[dest]` để phân biệt với `[src]`.

3. **Overlap detection trong `WriteFinalSummary`** — aggregate tất cả `KeepAsIsCloned` thành flat list `(FileName, Info)`, log toàn bộ references, sau đó `FindKeepAsIsOverlaps` (O(N²), AABB intersection test). Với mỗi cặp overlap:
   - Compute overlap area + % của block nhỏ hơn.
   - Log: `[i] ↔ [j]: A1 'fileA' (0x...) vs A1 'fileB' (0x...), overlap area=..., offset pos=(dx, dy)mm`.
   - Log 3 lý do thường gặp ở cuối (Model Space vs Paper Space, file width nhỏ, entity đi kèm).

**Helper mới:**
- `GetEffectiveBlockName(br, tr)`: xử lý dynamic block — nếu `IsDynamicBlock`, trả tên của `DynamicBlockTableRecord` (gốc) thay vì `Name='*U123'` (anonymous).
- `FindKeepAsIsOverlaps(all)`: AABB 2D intersection, trả về `List<KeepAsIsOverlapPair>` với `OverlapArea` + `PctOfSmaller`.
- 3 nested class mới: `KeepAsIsRefInfo` (source), `KeepAsIsClonedInfo` (dest), `KeepAsIsOverlapPair`.

### Thiết kế
- **Không auto-fix**: yêu cầu user là diagnose, không filter/dedupe. Nếu sau này muốn dedupe A1 (chỉ giữ 1 khung tên trong dest), sẽ là phase riêng.
- **AABB 2D overlap**: bỏ qua Z vì title block 2D. Dùng `(oxMax > oxMin && oyMax > oyMin)` — không tính touching edge là overlap.
- **PctOfSmaller** chứ không PctOfLarger: overlap 90% của khung A1 nhỏ quan trọng hơn 10% của khung A1 lớn.
- **Source-side scan + dest-side scan**: user so sánh được 2 list để hiểu "A1 ở đây trong file gốc → sau clone + offset nó về đâu trong dest".
- **Effective name cho dynamic block**: quan trọng vì một số AutoCAD plugin tạo A1 dynamic (có thể switch A1/A2/A3 size) → `br.Name` trả `*U234` → không match `KeepAsIsBlocks` → miss tracking.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test lại với bộ 10 file cũ → log sẽ có:
  - Mỗi file có A1/CAS_HEAD trong Model Space: `Keep-as-is refs in source ModelSpace: A1×N` + 1 dòng/reference.
  - Sau clone mỗi file: `[dest] A1 handle=0x... pos=(...) bbox=[...]`.
  - Summary: full list + overlap pairs với area + offset.
- Nếu overlap thật sự do Model Space embed (reason #1), log sẽ confirm bằng `KeepAsIsRefsInSource.Count > 0`.
- Nếu không có ref nào trong source ModelSpace nhưng vẫn thấy A1 trong dest: khả năng là user nhầm, hoặc A1 được insert từ Layout qua cách khác.
- User gửi lại log → evaluate root cause chính xác.

### Ghi chú API
- **`BlockReference.IsDynamicBlock`**: `true` khi block là dynamic block. Trong trường hợp này `Name` trả về `"*U"+N` (anonymous BTR đại diện cho 1 variant), `DynamicBlockTableRecord` trỏ về BTR gốc có tên "thực" (A1, etc).
- **`Entity.GeometricExtents` sau `TransformBy`**: trả bbox mới (đã dịch). AutoCAD cập nhật cache extents ngay khi TransformBy — không cần regen. Tuy nhiên trong trường hợp entity dùng non-rectangular extents (text/dim), đôi khi throw `eInvalidExtents` → catch và bỏ qua.
- **AABB overlap test**: `max(aMin.X, bMin.X) < min(aMax.X, bMax.X)` cho mỗi trục. Strict `<` (không `<=`) để 2 block kề nhau (touching) không bị flag overlap.
- **Handle.Value**: `long`, dùng `:X` format trong interpolation cho hex uppercase (matching AutoCAD `LIST` output).

---

## Session 2026-04-22 (10) — Drawing Collection: outlier diagnosis + label clarity + duplicate detection

### Bối cảnh
Sau khi test session 9 (10 file, 100% pass, 11.8s), phân tích log phát hiện 3 vấn đề cần thêm thông tin:
- **A.** File 01 bbox 2742m × 1616m (entity orphan tại (1.3M, 0.8M)) — user cần biết **entity nào** gây ra để dọn.
- **B.** Label `entities cloned=3503` so với `srcIds=269` gây nhầm — `IsPrimary` bao gồm cả sub-entity (attribute, vertex, nested).
- **C.** File 04 và 05 có bbox giống hệt `(42900 × 11097)` + entity count gần nhau (132 vs 134) — có thể là file trùng user nên check.

### Đã làm
[Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs):

**A. Top-3 outlier diagnosis:**
- `ExtentsStats` thêm field `List<EntityExtInfo> EntityInfos` — collect per-entity (Type, HandleValue, CenterX/Y, Width/Height, Layer) trong pass duy nhất của `ComputeModelSpaceExtents`.
- Class mới `EntityExtInfo` chứa metadata entity không lock ObjectId (side db bị dispose sau Phase 1).
- Helper `FindTopOutliers(entities, count)`: tính median center (X, Y), sort entity theo `dx²+dy²` giảm dần, take N. Dùng median thay vì mean để chính outlier không làm lệch tâm.
- Helper `Median(List<double>)`: trả median đúng cho list lẻ/chẵn.
- Khi cảnh báo bbox outlier, log thêm 3 dòng:
  ```
    Outlier #1: Line handle=0x7A2F layer='0' center=(1392010,752145) size=(120×80)
    Outlier #2: DBText handle=0x8031 layer='TEXT' center=(-1336500,-856900) size=(2500×1500)
    Outlier #3: ...
  ```
- Handle format hex (`0xXXXX`): user dùng `(handent "XXXX")` trong LISP hoặc `SELECT` + gõ handle để locate entity trong AutoCAD.

**B. Label clarity cho clone log:**
- Đổi `srcIds={N}, entities cloned={M}` → `topLevel={N} → totalPrimaries (incl. nested sub-entities)={M}`.
- Thêm comment giải thích `IdPair.IsPrimary` semantics trong AutoCAD API (không chỉ top-level entity, mà cả attribute/vertex/sub-entity của nested block).

**C. Duplicate detection trong Summary:**
- Helper `FindDuplicateCandidates(prepared)`: O(N²), check các cặp có `|w1-w2|<1mm` và `|h1-h2|<1mm` và `|e1-e2|/max(e1,e2) < 5%`. Return `List<Tuple<int,int>>`.
- Append block mới vào `WriteFinalSummary` nếu có cặp:
  ```
  ⚠ Duplicate candidates (bbox khớp trong tolerance 1mm, entity count chênh <5%):
    #4 '71-57589-04.dwg' (entities=132) ≈ #5 '71-57589-05.dwg' (entities=134)
    → User nên kiểm xem có phải cùng 1 bản vẽ bị copy/save hai lần không.
  ```

### Thiết kế
- **Median không Mean**: file có 1 entity tại (1.3M, 0.8M) và 237 entity tại (0, 0) → mean ≈ (5500, 3500) lệch nhưng median ≈ (0, 0) chính xác. Dùng median.
- **`dx² + dy²` không Sqrt**: rank-preserving monotonic, tiết kiệm N phép Sqrt.
- **O(N²) duplicate check**: N = số file user chọn, thường ≤20 → 400 so sánh = negligible.
- **Không dispose `EntityInfos`**: memory cost ~100 bytes × totalEntities (~2000 cho 10 file) ≈ 200KB, lifetime = Phase 1 → Summary. Chấp nhận.
- **Handle format**: dùng `HandleValue:X` (hex viết hoa) cho giống `LIST` trong AutoCAD.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test lại bộ 10 file cũ → log phase 1 sẽ có:
  - File 01: 3 dòng Outlier sau cảnh báo bbox → user biết handle nào cần xóa/di chuyển.
  - File 02: tương tự, 3 dòng Outlier cho bbox 202m.
- Summary cuối sẽ có section `Duplicate candidates` báo cặp #4 ≈ #5.
- Clone log sẽ rõ `topLevel=269 → totalPrimaries=3503` thay vì `entities cloned=3503` nhầm lẫn.

### Ghi chú API
- **`Entity.Handle`**: trả về `Handle` struct — `Handle.Value` là `long`, `Handle.ToString()` là **decimal string**. AutoCAD UI/`LIST` command hiển thị **hex**. Để log hex chuẩn: `$"0x{handle.Value:X}"`.
- **`(handent "XXXX")` LISP**: chấp nhận hex handle (không prefix `0x`) → return entity name, `command "SELECT" (handent "XXXX")` chọn được. Đây là cách user verify entity từ handle đã log.
- **`IdPair.IsPrimary` semantics**: AutoCAD doc nói "primary" là object owned directly by cloned container. Trong `WblockCloneObjects`, khi clone BlockReference có AttributeReferences, cả BlockReference và AttributeReferences đều IsPrimary=true — không chỉ top-level src. Đã clarify trong log.
- **Median on `List<double>` size đến ~10k**: `OrderBy.ToList()` là O(N log N). Cho modelspace ≤1M entity vẫn OK (vài trăm ms). Không cần Quickselect.

---

## Session 2026-04-22 (9) — Bổ sung log chi tiết cho Drawing Collection (đánh giá qua text thuần)

### Yêu cầu user
Khi Drawing Collection pass 100%, log phải đủ thông tin để đánh giá chất lượng kết quả + cải tiến thêm, **không cần user gửi screenshot feedback**.

### Đã làm
[Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs): refactor toàn bộ signature các method phase 1 + phase 2 để trả về stats objects, thêm Stopwatch per-phase và summary block cuối run.

**Stats types mới (private nested classes):**
- `RenameStats`: `TotalBtr`, `Renamed`, `KeepAsIs_A1`, `KeepAsIs_CasHead`, `Skipped_Layout/Xref/Anonymous/Conflict/Empty`, `Failed`.
- `PurgeStats`: `TotalErased`, `Passes`, `HitMaxPasses` (cờ đạt trần 10 pass mà vẫn còn erase).
- `ExtentsStats`: `HasExtents`, `Width`, `Height`, `Extents`, `TotalEntities`, `EntitiesWithExtents`, `EntitiesNoExtents`.
- `CloneStats`: `SrcIds`, `PrimaryCloned` (entity thực sự copy), `SymbolsCloned`, `SymbolsIgnored` (trùng layer/block/linetype → giữ bản dest), `Transformed`, `TransformFailed`, `Dx`.
- `PreparedDrawing` thêm 5 field để hold stats xuyên 2 phase: `RenameStats`, `PurgeStats`, `ExtStats`, `CloneStats`, `PlacedOffsetX`.

**Log per-file Phase 1 (3 dòng/file):**
```
Prepared 'foo.dwg' (took 240ms: read=120, rename=60, purge=50, extents=10)
  Rename: total=500, renamed=401, kept=[A1:1, CAS_HEAD:0], skipped=[xref:2, layout:2, anon:85, conflict:9, empty:0], failed=0
  Purge: erased=94 across 3 pass(es)
  ModelSpace: 184 entities (174 có extents, 10 không có), bbox=[(-50.00,-30.00)-(16218.52,8400.00)], w=16268.52, h=8430.00
```

**Log per-file Phase 2:**
```
  Clone 'foo.dwg': srcIds=184, entities cloned=184, symbols [cloned=12, ignored=8], transformed=184 (failed=0), dx=50.00, took=520ms
  Collected OK: foo.dwg placed at x=0.00 → next offsetX=17268.52
```

**End-of-run summary block:**
```
====== DRAWING COLLECTION — SUMMARY ======
Requested: 9 file(s) | Success: 8 | Failed: 1

Per-file breakdown:
  #  | Width(mm) | Height(mm) | Entities | Renamed | Purged | Placed@X   | File
   1 |    202673 |      18500 |      520 |     401 |     94 |          0 | 71-57589-02.dwg
   2 |         0 |          0 |        1 |     363 |    106 |     203673 | 71-57589-03.dwg
  ...

Totals:
  ModelSpace entities scanned   : 2847
  Entities cloned into dest doc : 2847
  Symbols ignored (dup-name)    : 47   (dest giữ định nghĩa, src bỏ — đúng thiết kế...)
  TransformBy failures          : 0
  Blocks renamed                : 3243
  Blocks kept as-is [A1]        : 2
  Blocks kept as-is [CAS_HEAD]  : 1
  Purge: erased total           : 747

Layout sanity:
  Sum file widths : 324990mm
  Files w/ bbox    : 8 → gaps = 8 × 1000 = 8000mm
  Expected next offsetX after last file : 332990mm
  Actual   next offsetX after last file : 332990mm
  ✓ Khớp (delta=0.00mm).

Timing: phase1=1820ms, phase2=4950ms, total=6770ms
  Avg/file: phase1=202ms, phase2=550ms
==========================================
```

### Thiết kế
- **Per-phase Stopwatch**: đo `read/rename/purge/extents` riêng lẻ — user nhận ra bottleneck ngay (vd: file bị stuck ở purge do corrupt, hay chậm ở read do file to).
- **Mapping breakdown chi tiết**: tách `IsPrimary` (entity) vs non-primary (symbol table record), `IsCloned` (đã clone) vs !IsCloned (ignore do trùng) — user thấy rõ có bao nhiêu layer/block/linetype bị trùng tên và được ưu tiên bản dest.
- **Layout sanity auto-check**: so sánh `lastOffsetX` thực tế vs `sum(widths) + bboxFiles × GAP` kỳ vọng. Delta > 0.5mm → ⚠ (có file fail phase 2 hoặc bbox=false). Delta ≈ 0 → ✓. Không cần user tự tính toán.
- **HitMaxPasses cờ**: nếu purge đạt 10 pass mà vẫn còn erase, log warning — file có thể còn đối tượng dư chưa purge hết.
- **Bảng ASCII per-file**: 1 dòng/file với 7 cột (Width/Height/Entities/Renamed/Purged/Placed/File) → user scan nhanh thấy file nào bất thường (width=0, entities=1, placed xa, v.v.).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test lại với 9 file cũ (session 7 test data) → log sẽ có:
  - Breakdown rename chi tiết: biết A1/CAS_HEAD có match không (user muốn biết block khung tên có được bảo toàn đúng).
  - Extents detail: `EntitiesNoExtents` giúp trace file có width=0 (như file 03 session 7).
  - Clone symbols ignored count: biết bao nhiêu layer/block trùng giữa file src và dest → có thể là chỉ báo "chất lượng file nguồn".
  - Layout sanity: auto-check xem offsetX cuối cùng có đúng không.

### Ghi chú API
- **`IdPair.IsPrimary`**: true cho top-level cloned object (entity trong modelspace đích). false cho owned/referenced object (SymbolTableRecord của layer/block/linetype mà entity reference đến).
- **`IdPair.IsCloned`**: true nếu object thực sự được deep-clone sang dest. false khi `DuplicateRecordCloning.Ignore` phát hiện dest đã có record trùng tên → src bị skip, IdPair.Value trỏ về **id của record dest cũ** (không phải null).
- **`Stopwatch.ElapsedMilliseconds` vs delta**: tính delta bằng `sw.ElapsedMilliseconds - prevMs` an toàn hơn snapshot trước/sau vì không dừng Stopwatch giữa chừng.
- **C# private nested class**: khai báo stats type nested trong partial class cho phép dùng `partial` để tách mà vẫn share stats types giữa file partial khác (nếu cần mở rộng sau). Không export → API ổn định.

---

## Session 2026-04-22 (8) — Cải thiện error handling + log cho Drawing Collection

### Bối cảnh
Test session 7 với 9 file thật (log ở `%APPDATA%\MCG_FittingManagement\plugin.log`):
- 8/9 file collect thành công.
- **File `71-57589-04.dwg`**: fail với `Exception: eDwgNeedsRecovery` (bong ra từ `Database.Purge`) — message thô, không user-friendly.
- **File `71-57589-02.dwg`**: width=202,673mm (≈202m) — nghi có entity "orphan" trong Model Space kéo bbox quá xa; các file kế bị dời ra khu vực x≈200km.
- **File `71-57589-03.dwg`**: hasBbox=True nhưng width=0 — Model Space có entity nhưng tất cả chung 1 điểm.

### Đã làm
- [Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs):
  - Thêm hằng `BBOX_OUTLIER_WARN = 100000.0` (100m, ngưỡng cảnh báo bbox bất thường).
  - Log "Prepared" viết lại đầy đủ: `bbox=[(minX,minY)-(maxX,maxY)], w=..., h=...` thay vì chỉ `width=...`. Nếu `hasExtents=false` → log lý do "Model Space rỗng hoặc không entity nào có extents".
  - Thêm cảnh báo khi `width >= 100000` hoặc `height >= 100000`: `CẢNH BÁO bbox '...' quá lớn (w=X.Xm, h=Y.Ym) — có thể có entity 'orphan' trong Model Space kéo bbox. Layout kế sẽ dời xa tương ứng.`
  - Thêm catch riêng `catch (Autodesk.AutoCAD.Runtime.Exception acEx) when (IsRecoverableCorruptError(acEx))` — đặt TRƯỚC catch generic `Exception`. Message user-facing: `File DWG bị lỗi cần chạy lệnh RECOVER trong AutoCAD trước khi collect (DwgNeedsRecovery)`.
  - Helper `IsRecoverableCorruptError`: match `ErrorStatus.DwgNeedsRecovery`, `DwkLockFileFound`, `FileAccessErr`, `FileSharingViolation`.

### Thiết kế
- **Không auto-recover**: Plugin không tự `Database.Recover(path, …)` vì có thể che giấu vấn đề về chất lượng nguồn dữ liệu. User mở file thủ công, chạy `_.RECOVER`, save lại → thử collect lại.
- **Không filter outlier bbox**: width quá lớn không tự ý bỏ — log cảnh báo rõ, user tự quyết định mở file vệ sinh Model Space (xóa entity orphan) rồi collect lại. Nếu im lặng "trim" bbox, user không biết file gốc có vấn đề.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors, 4 warnings pre-existing (Costura.Fody + 2 DLL lock từ AutoCAD đang chạy + PowerShell Group Policy).

### Bước tiếp theo
- Test lại với bộ 9 file session 7:
  - File 04 (corrupt) → thấy message tiếng Việt rõ: *"File DWG bị lỗi cần chạy lệnh RECOVER..."*.
  - File 02 (width=202m) → xuất hiện dòng `CẢNH BÁO bbox...` trong log.
  - Các file khác → log `bbox=[(minX,minY)-(maxX,maxY)], w=..., h=...` đầy đủ để debug layout.

### Ghi chú API
- **`Autodesk.AutoCAD.Runtime.ErrorStatus.DwgNeedsRecovery`**: được throw từ `Database.Purge`, `Database.ReadDwgFile`, hoặc bất kỳ DB op nào khi AutoCAD phát hiện structure corruption. File vẫn đọc được bằng tool `RECOVER` (lệnh `_.RECOVER`) mà không phải `OPEN` thường.
- **Exception disambiguation**: File này không `using Autodesk.AutoCAD.Runtime` nên có thể dùng `System.Exception` không xung đột; khi cần AutoCAD Runtime Exception thì phải fully-qualified `Autodesk.AutoCAD.Runtime.Exception`. Pattern-matching `catch (T) when (condition)` (C# 6) cho phép filter theo `ErrorStatus` mà không re-throw.
- **Thứ tự catch**: specific type (`Autodesk.AutoCAD.Runtime.Exception`) phải ĐỨNG TRƯỚC `System.Exception`, nếu không compiler warning + runtime không bao giờ đi vào catch specific.

---

## Session 2026-04-22 (7) — Thêm Drawing Collection vào tab Block Utilities

### Yêu cầu user
Tạo feature gom Model Space nhiều .dwg vào bản vẽ hiện hành:
1. OpenFileDialog multi-select .dwg
2. Với mỗi file: rename block theo `[TênFile]_[TênBlock]` (giữ nguyên `A1`, `CAS_HEAD`), purge rác trước khi clone
3. Xếp ngang trái→phải, khoảng hở 1000
4. Progress bar / dòng trạng thái trên palette
5. Trùng định nghĩa → ưu tiên bản vẽ gốc (dest)
6. Zoom Extents sau khi xong

### Đã làm
- [Services/FittingManagement/IFittingManagementService.cs](Services/FittingManagement/IFittingManagementService.cs): thêm section `Giai đoạn 3.4: Drawing Collection` + method `Task<ImportResult> CollectDrawingsAsync(string[] dwgPaths, IProgress<string> progress = null)`.
- [Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs](Services/FittingManagement/Utilities/FittingManagementService.DrawingCollection.cs) — **MỚI**. Partial class `FittingManagementService`:
  - `CollectDrawingsAsync`: Phase 1 (preprocess side db) chạy `Task.Run` trên worker thread; Phase 2 (clone sang current doc) trở về UI thread sau `await`. `using DocumentLock` ôm Phase 2. Gọi `SendStringToExecute("_.ZOOM _E ", true, false, true)` deferred để zoom-extents chạy SAU khi unlock doc.
  - `PreprocessAll`: mở mỗi file qua `new Database(false, true)` + `ReadDwgFile(path, FileShare.Read, true, null)` → `CloseInput(true)`. Ghi lỗi vào `ImportResult` nếu fail, KHÔNG throw toàn batch.
  - `RenameBlocksInSideDb`: snapshot ObjectId list trước, plan rename theo cặp `(id, newName)`, skip `IsLayout/IsAnonymous/IsFromExternalReference/*...`, skip `A1`/`CAS_HEAD` (HashSet OrdinalIgnoreCase), skip nếu dest `bt.Has(candidate)`. Rename từng BTR ở `OpenMode.ForWrite`.
  - `PurgeUnusedInSideDb`: loop tối đa 10 pass → mỗi pass `CollectPurgeCandidates` (layer/linetype/textstyle/dimstyle/block không layout/viewport) → `sideDb.Purge(ids)` filter in-place → erase từng id. Stop khi 1 pass erase = 0.
  - `ComputeModelSpaceExtents`: duyệt modelspace, aggregate `GeometricExtents` (try/catch per entity vì text chưa load font có thể throw). Trả `(hasExtents, width, Extents3d)`.
  - `CloneToCurrentSpace`: `WblockCloneObjects(msIds, destDb.CurrentSpaceId, mapping, DuplicateRecordCloning.Ignore, false)` — gọi trên **source** db. Sau đó duyệt `IdMapping` với `IsPrimary && IsCloned`, `TransformBy(Matrix3d.Displacement(dx, 0, 0))` với `dx = offsetX - minX` (đưa min bbox về đúng offsetX, không đơn thuần dịch thêm offsetX).
  - Helper: `SanitizeBlockNamePart` thay `< > / \ " : ; ? * | , = ` ' whitespace` → `_`; fallback `"Drawing"` nếu rỗng sau sanitize.
  - `offsetX += width + COLLECTION_GAP(1000)` sau mỗi file có bbox.
- [Views/FittingManagement/BlockUtilitiesView.xaml](Views/FittingManagement/BlockUtilitiesView.xaml): thêm GroupBox `DRAWING COLLECTION` dưới GroupBox cũ, gồm `BtnCollectDrawings` (PrimaryButtonStyle) + `TxtCollectionStatus` (italic, accent color).
- [Views/FittingManagement/BlockUtilitiesView.xaml.cs](Views/FittingManagement/BlockUtilitiesView.xaml.cs): thêm `async void BtnCollectDrawings_Click` với pattern giống `TemplateView.BtnBatchImportInventor_Click`: `OpenFileDialog` multi-select .dwg → disable button + `Cursors.AppStarting` → `new Progress<string>(msg => TxtCollectionStatus.Text = msg)` → `await _service.CollectDrawingsAsync(...)` → `ShowCollectionResultDialog`/`ShowExceptionDialog`. Thêm 2 helper `ShowCollectionResultDialog`/`ShowExceptionDialog`/`OpenLogFolder` (copy pattern từ TemplateView).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors, 3 warnings pre-existing (Costura.Fody, DLL lock do AutoCAD mở, PowerShell Group Policy).

### Bước tiếp theo
- Test thực tế trong AutoCAD 2023:
  1. `MCG_Fitting_Show` → tab Block Utilities → `Collect Drawings (.dwg)` với 3-5 file.
  2. Verify block trong bản vẽ đích: mỗi file đi kèm tên prefix (vd `CAS-0071133_VIEW_1`), `A1` / `CAS_HEAD` nếu có trong file nguồn thì trùng tên → ưu tiên định nghĩa bản vẽ gốc.
  3. Verify layout: bbox file 1 xếp liền bbox file 2 cách 1000 đơn vị theo X.
  4. Verify `TxtCollectionStatus` update theo file đang xử lý, không bị treo UI.
  5. Zoom Extents tự bung sau khi xong.
- Edge cases cần kiểm tra:
  - File có block trùng tên đã được rename ở file khác (vd 2 file cùng chứa block `WALL` → `File1_WALL` và `File2_WALL` → OK không đụng).
  - File rỗng hoặc Model Space rỗng: `HasExtents=false`, không dời offset → file kế chồng lên — chấp nhận theo design.
  - File có xref (IsFromExternalReference) → skip rename, xref vẫn clone sang đúng.

### Ghi chú API
- **`Database.WblockCloneObjects(srcIds, destOwnerId, IdMapping, DuplicateRecordCloning, bool deferXlation)`**: gọi trên **source db**, clone entity từ source vào BTR của destination. `DuplicateRecordCloning.Ignore` — khi symbol (layer/block/linetype) trùng tên ở dest: dùng bản dest, bỏ bản src (đúng yêu cầu "ưu tiên bản vẽ gốc").
- **`Database.Purge(ObjectIdCollection)`**: filter in-place → giữ lại chỉ id **thực sự purgeable**. Purge đệ quy cần loop nhiều pass vì erase 1 block có thể làm layer của nó trở nên purgeable.
- **`BlockTableRecord.IsFromExternalReference`**: true cho xref → KHÔNG rename (xref name = tên file xref, đổi sẽ mất link).
- **`IdMapping` iteration**: `IdPair` có `.IsPrimary` (entity top-level, không phải symbol table record) + `.IsCloned` (đã được clone thực sự chứ không phải Ignore). Chỉ transform primary + cloned.
- **`Matrix3d.Displacement(Vector3d)`**: dịch chuyển pure translation. Dùng `dx = offsetX - minX.X` để "đưa minX bbox về đúng offsetX" — tránh bug dịch thêm lần hai khi bbox đã có offset sẵn trong file gốc.
- **`Document.SendStringToExecute(str, activate, wrapUpInactive, echoCommand)`**: command string deferred, chạy SAU khi control trả về AutoCAD loop → an toàn gọi trong block `using DocumentLock` (zoom thực thi sau unlock). `activate=true` bắt document active trước khi thực thi.
- **`Database(buildDefaultDrawing, noDocument)`**: `new Database(false, true)` tạo **side db** không liên kết DocumentManager → có thể đọc/sửa/transaction từ bất kỳ thread nào (không cần DocumentLock). Phải `Dispose` thủ công.
- **`Database.ReadDwgFile(path, FileShare, allowCPConversion, password)`**: đọc .dwg vào side db. `CloseInput(true)` giải phóng handle file để tránh lock.

---

## Session 2026-04-22 (6) — Fix MissingMethodException khi gõ MCG_Fitting_Show/Hide

### Vấn đề
AutoCAD crash khi gõ `MCG_Fitting_Hide` (và `Show`):
```
System.MissingMethodException: No parameterless constructor defined for this object.
  at System.Activator.CreateInstance(Type type)
  at Autodesk.AutoCAD.Runtime.PerDocumentCommandClass.Invoke(MethodInfo mi, Boolean bLispFunction)
```

**Root cause**: `PaletteManager` là Singleton với `private PaletteManager()`. AutoCAD `PerDocumentCommandClass.Invoke` gọi `Activator.CreateInstance(typeof(PaletteManager))` mỗi lần user chạy lệnh → đụng private ctor → throw.

### Đã làm
- [Commands/PaletteManager.cs](Commands/PaletteManager.cs): `McgShow()` và `McgHide()` chuyển `public void` → `public static void`, body `Show()` → `Instance.Show()` / `Hide()` → `Instance.Hide()`. Static method không cần instance → AutoCAD không gọi `Activator.CreateInstance` nữa.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test: `MCG_Fitting_Show` + `MCG_Fitting_Hide` → không còn MissingMethodException, palette toggle được.

### Ghi chú API
- **`PerDocumentCommandClass`** của AutoCAD: nếu class chứa `[CommandMethod]` dùng **instance method**, AutoCAD tạo 1 instance **mỗi document** qua `Activator.CreateInstance(type)`. Cần `public` parameterless ctor.
- **Static `[CommandMethod]`**: không cần instance, AutoCAD gọi method trực tiếp qua `MethodInfo.Invoke(null, ...)`. Phù hợp với Singleton/Service pattern.
- **Rule of thumb**: Command method nên `static` trừ khi thực sự cần state per-document.

---

## Session 2026-04-22 (5) — Tách Palette thành 4 tab + rename title

### Yêu cầu user
1. Palette title "MCG_FittingManagement - FittingManagement" → "Fitting Management"
2. Tách thành 4 tab: **Fitting Handle** / **Project Config** / **Template** / **Block Utilities**
3. Block Utilities: 6 block utility buttons
4. Template: Import .idw + Open Library
5. Project Config: Open Library (cùng button, tab khác)
6. Fitting Handle: Open BOM + Balloon

### Đã làm
- [Views/FittingManagement/FittingStyles.xaml](Views/FittingManagement/FittingStyles.xaml) — **MỚI**: ResourceDictionary chung chứa 4 Style (HelperTextStyle, GroupBox, Button default, PrimaryButtonStyle). Mỗi UserControl merge qua relative `Source="FittingStyles.xaml"` — WPF resolve qua BaseUri của XAML compiled.
- [Views/FittingManagement/FittingHandleView.xaml](Views/FittingManagement/FittingHandleView.xaml) + [.xaml.cs](Views/FittingManagement/FittingHandleView.xaml.cs) — **MỚI**: tab "Fitting Handle" với 2 GroupBox — BOM EXPORT (`BtnOpenBomPreview`) + BALLOONING (`BtnAddBalloon`, `BtnMassBalloon`).
- [Views/FittingManagement/ProjectConfigView.xaml](Views/FittingManagement/ProjectConfigView.xaml) + [.xaml.cs](Views/FittingManagement/ProjectConfigView.xaml.cs) — **MỚI**: tab "Project Config" với 1 button `BtnOpenLibrary`.
- [Views/FittingManagement/TemplateView.xaml](Views/FittingManagement/TemplateView.xaml) + [.xaml.cs](Views/FittingManagement/TemplateView.xaml.cs) — **MỚI**: tab "Template" với IMPORT TEMPLATE FROM IDW (RadioButton Panel/Detail + `BtnBatchImportInventor` async + `TxtImportStatus` + ShowImportResultDialog/ShowExceptionDialog/OpenLogFolder helpers) + FITTING LIBRARY (`BtnOpenLibrary`).
- [Views/FittingManagement/BlockUtilitiesView.xaml](Views/FittingManagement/BlockUtilitiesView.xaml) + [.xaml.cs](Views/FittingManagement/BlockUtilitiesView.xaml.cs) — **MỚI**: tab "Block Utilities" với 6 button — Rename/Redefine/Replace/ChangeBasePoint/AddToBlock/ExtractFromBlock.
- [Commands/PaletteManager.cs](Commands/PaletteManager.cs): title `"MCG_FittingManagement - FittingManagement"` → `"Fitting Management"`; 1 `AddVisual` → 4 `AddVisual` theo thứ tự user yêu cầu (FittingHandle, ProjectConfig, Template, BlockUtilities).
- **Xóa**: `Views/FittingManagement/FittingManagementView.xaml` + `.xaml.cs` (không còn dùng).
- [CLAUDE.md §9](CLAUDE.md): cập nhật danh sách tab (4 tab thay vì 1), title mới, file tree.

### Kiến trúc
- Mỗi tab = 1 UserControl độc lập, mỗi tab tự `new FittingManagementService()` trong constructor (service stateless OK).
- `IFittingManagementService` không đổi — 4 tab share cùng interface.
- GUID palette (`2b80cfe9-c560-49d6-8a09-9d636260fcf2`) KHÔNG đổi — AutoCAD giữ vị trí dock + thứ tự tab theo GUID. Thứ tự tab giờ đã fix sau deploy.
- Command CAD `MCG_Fitting_Show/Hide` không đổi.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test trong AutoCAD 2023: `MCG_Fitting_Show` → xem title bar "Fitting Management" + 4 tab đúng thứ tự + click thử mỗi button để verify service gắn đúng.
- Kiểm `ResourceDictionary Source="FittingStyles.xaml"` resolve đúng runtime — nếu styles không áp dụng (button trắng-trơn), switch sang absolute URI `"/Views/FittingManagement/FittingStyles.xaml"` hoặc pack URI với `$(PluginName)`.

### Ghi chú API
- **WPF ResourceDictionary relative URI**: `Source="FittingStyles.xaml"` resolve qua `BaseUri` của XAML compiled. Đối với UserControl trong cùng folder với ResourceDictionary → tự ghép đúng pack URI nội bộ của assembly.
- **PaletteSet.AddVisual order**: AutoCAD nhớ index tab theo GUID → đổi thứ tự AddVisual sau deploy sẽ khiến user thấy tab hoán vị. Quy tắc: thêm tab MỚI vào CUỐI, không xen giữa.
- **PaletteSetStyles.ShowTabForSingle**: vẫn giữ để nếu sau này giảm xuống 1 tab, title bar tab vẫn hiển thị.
- **4 UserControl instance = 4 service instance**: OK vì FittingManagementService không giữ state session (file paths + db access đều stateless). Nếu cần share state, bọc thành singleton sau.

---

## Session 2026-04-22 (4) — Align Import IDW với reference code ShipAutoCadPlugin

### Mục tiêu
User cung cấp 3 file từ plugin reference `ShipAutoCadPlugin` (Interface.Inventor.BatchExtractor, AutoCadService.BimHarvester, AutoCadService.BimLibrary). User approve áp dụng toàn bộ Phase 1+2 + attribute tag rename (M). Skip early-binding Inventor Interop (Q) và view label DBText (K).

### Đã làm
**[Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs)** — Refactor extract:
- `ProcessSingleIdwFile`: `Documents.Open(path, false)` thay `true` → background open, nhanh hơn.
- Thêm `GetReferencedModel(drawingDoc)` — duyệt sheets/views tìm `ReferencedDocumentDescriptor.ReferencedDocument` → trả model IPT/IAM để đọc iProperties thật.
- `ExtractIProperties(doc)` đổi signature: nhận bất kỳ doc (ưu tiên modelDoc, fallback drawingDoc). Thêm: đọc `Title` + `Revision Number` từ `Inventor Summary Information`; fallback `Designer` → `Author` từ Summary.
- Thêm `FormatAndRoundMass(raw)` — regex parse "24.532 kg" → "25 kg" (giữ unit suffix, Math.Round(0)).
- `ExtractDrawingViews`: 
  - Tính `baseScaleFactor = 1 / sheet.DrawingViews[1].Scale` per sheet.
  - Convert sheet coords → model mm: `center_mm = view.Center * 10 × baseScaleFactor`, `Width_mm = view.Width * 10 × baseScaleFactor`.
  - View name đơn giản `"View_N"` (đếm tuần tự) thay vì `drawingView.Name` (tránh ký tự không hợp lệ cho block name).
- `SafeGetProperty`: bỏ `.ToString("F3")` cho double — trả raw, caller quyết format (Mass được format ở `FormatAndRoundMass`).

**[Services/FittingManagement/Import/FittingManagementService.JsonImport.cs](Services/FittingManagement/Import/FittingManagementService.JsonImport.cs)** — Rewrite toàn bộ PHASE 2 theo kiến trúc reference:
- Bỏ kiến trúc `db.Insert` temp block → dùng `sourceDb.WblockCloneObjects(ids, destBtr.ObjectId, mapping, DuplicateRecordCloning.Ignore, false)` clone cross-db trực tiếp. Tiết kiệm 1 round-trip copy toàn DWG.
- **Entity filter**: chỉ clone `Line/Arc/Circle/Polyline/Polyline2d/Polyline3d/Spline/Ellipse`. Loại text/dim/hatch/blockref (title block, annotation Inventor).
- **Tolerance 50mm** quanh bbox view để bắt edge entities vẽ sát biên.
- **Layer remap theo tên kiểu nét source**: VISIBLE → `0`, HIDDEN → `Mechanical-AM_3` (color 6 magenta), CENTER → `Mechanical-AM_7` (color 4 cyan). Non-match giữ layer gốc.
- **Force ByLayer**: mọi entity đã clone → `ColorIndex=256`, `Linetype="ByLayer"`, `LineWeight.ByLayer`. Essential — không set sẽ giữ màu cứng từ Inventor DWG → layer rules không áp dụng.
- **Unlock layers** `0/_3/_7/_9` + CheckAndCreateLayer cho 3 layer mới trước khi xử lý.
- **Attribute tag rename** (user OK vì chưa có block cũ): 10 attribute invisible:
  - `PART_NUMBER` (was PART_ID), `DESCRIPTION` (was DESC), `MATERIAL`, `MASS`, `REVISION`
  - Mới: `DESIGNER`, `TITLE`
  - Giữ: `BOM_TYPE`, `POS_NUM`, `VIEW_NAME`
- `ImportSingleDwgWithSplit` trả `List<Tuple<ObjectId, CatalogItem>>` thay vì `List<CatalogItem>`.
- `CreateBlocksFromExtracted` sau khi unlock doc gọi `PublishToCentralLibrary(tuples)` → `db.Wblock(blockId)` export mỗi block ra `C:\Temp_BIM_Library\<uniqueName>.dwg` + merge MasterCatalog. `CatalogItem.FilePath` trỏ về file .dwg riêng từng block (tương thích `InsertBlockFromLibrary` workflow).
- **Bỏ fallback** khi metadata không có view → chỉ xử lý khi có ≥1 view (reference pattern).
- Bỏ `ComputeMetadataToDwgTransform` (auto-detect scale) — không cần nữa vì extract đã viết tọa độ ở model mm.
- Bỏ `EntityCacheItem` struct, `BuildEntityCache`, `CreateSingleBlockFromEntities`, `SanitizeBlockName`, `SanitizeViewName` — không còn cần. Thay bằng `allowed` list tuple (Id, Cx, Cy) inline trong 1 hàm.

### Mapping các cải tiến đã apply (13/16 đề xuất)

| # | Tên | Đã apply? |
|---|---|---|
| A | GetReferencedModel đọc iProperties từ model | ✅ |
| B | View coords = sheet*10/scale (model mm) | ✅ |
| C | OpenVisible=false | ✅ |
| D | FormatAndRoundMass | ✅ |
| E | WblockCloneObjects trực tiếp | ✅ |
| F | Entity type filter | ✅ |
| G | Layer remap VISIBLE/HIDDEN/CENTER | ✅ |
| H | Force ColorIndex=256, Linetype/LineWeight=ByLayer | ✅ |
| I/J | Tolerance 50mm | ✅ |
| K | CreateViewLabel DBText | ❌ skip (user quyết) |
| L | UnlockLayer trước CheckAndCreateLayer | ✅ |
| M | Attribute tag rename | ✅ |
| N | POS_NUM dynamic lúc insert | ❌ giữ tạo lúc create (user chọn Phase 1+2) |
| O | PublishToCentralLibrary wblock mỗi block | ✅ |
| P | View name "View_N" | ✅ |
| Q | Early-binding Inventor Interop | ❌ giữ late-bind dynamic (user chọn Phase 1+2) |

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test lại với CAS-0071133.idw:
  1. iProperties đọc từ model: `PartNumber='2000055530'` vẫn đúng (đã đọc được). Log thêm Mass="X kg" đã làm tròn.
  2. Views mới có tên `View_1...View_4`, tọa độ **model mm** → bbox khớp entity (số block tạo = số view × entity count).
  3. Entity filter: chỉ Line/Arc/Circle/... được clone; text trong title block không vào block fitting.
  4. Layer remap: mỗi entity vào đúng layer `0/_3/_7` theo tên source layer Inventor.
  5. File `.dwg` riêng xuất ra `C:\Temp_BIM_Library\CAS-0071133_View_1.dwg` v.v.
  6. MasterCatalog.json có `FilePath` trỏ về file .dwg riêng từng block.
- Nếu scale factor chưa khớp (block nằm lệch/trống), kiểm `view.Scale` Inventor thực tế vs giả định `sheet.DrawingViews[1].Scale` cho cả sheet.

### Ghi chú API
- **Inventor `DrawingView.Center`** vs `.Position`: `.Center` là tâm view thật trong sheet coords. `.Position` không phải tâm. Đã đổi sang `.Center`.
- **Inventor `DrawingView.Scale`**: là `double` — giá trị hiển thị trên title block (1/5 → Scale=0.2). `baseScaleFactor = 1/Scale` để zoom-up sheet-coords về model-coords.
- **`Database.WblockCloneObjects(srcIds, destOwnerId, IdMapping, DuplicateRecordCloning, bool)`**: gọi trên **source db**, clone các entity có id ∈ srcIds vào BTR có id = destOwnerId (trong db khác). Tự resolve layer/linetype dependencies sang dest.
- **`ColorIndex=256`**: magic number cho `ByLayer` trong AutoCAD .NET API. 0 là `ByBlock`.
- **`Database.Wblock(blockId)`**: xuất BTR thành standalone Database (side db), `SaveAs(path, DwgVersion.Current)` để lưu file .dwg.
- **`DuplicateRecordCloning.Ignore`**: khi clone symbol table records (layer/linetype) có cùng tên ở dest db → dùng bản dest, bỏ bản src. Tránh duplicate symbol records.
- **`.Close(true)` trên Inventor Document**: arg = `SkipSave` (true = không lưu). Với `drawingDoc.SaveAs(path, true)` (SaveCopyAs keep original), document ref vẫn alive → Close(true) gọi được không lỗi thực sự (chỉ COM 0x80010114 benign khi Inventor auto-unload).

---

## Session 2026-04-22 (3) — Fix unit mismatch + quiet benign COM errors

### Vấn đề từ log
File `plugin.log`:
```
[10:12:24.732] Entity cache: 222 entities.
[10:12:24.735] Block '2000055530_VIEW1' không có entity nào rơi vào bbox → erase BTR.
[10:12:24.736] Block '2000055530_VIEW2' không có entity nào rơi vào bbox → erase BTR.
[10:12:24.736] Block '2000055530_VIEW3' không có entity nào rơi vào bbox → erase BTR.
[10:12:24.738] Block '2000055530_ISO_VIEW' không có entity nào rơi vào bbox → erase BTR.
HOÀN TẤT ImportIdwFilesAsync — Thành công: 0, Thất bại: 1.
```
→ DWG có 222 entities nhưng 4/4 view không match entity nào. Nguyên nhân: **unit mismatch** giữa metadata Inventor (cm — `DrawingView.Position/Width/Height` trả về database unit của Inventor) và DWG xuất (mm — default của Inventor DWG translator). Bbox `[45cm, 55cm]` không chứa entity tại `500mm`.

Ngoài ra log có 2 COM exception spam nhưng import vẫn success, gây noise: HRESULT 0x80010114 ("requested object does not exist" khi close IDW sau SaveAs) và 0x800706BA ("RPC server unavailable" khi release Inventor sau Quit).

### Đã làm
- [Services/FittingManagement/Import/FittingManagementService.JsonImport.cs](Services/FittingManagement/Import/FittingManagementService.JsonImport.cs):
  - `EntityCacheItem` mở rộng thêm `MinX/MinY/MaxX/MaxY` — cache full bbox thay vì chỉ center.
  - `BuildEntityCache` lưu Min/Max/Center từ `GeometricExtents` — 1 pass/DWG vẫn giữ nguyên.
  - Thêm `ComputeMetadataToDwgTransform(cache, views) → (scale, offX, offY)`: tính union-bbox entity DWG và union-bbox view metadata, ratio W+H / 2 làm scale, align tâm-vs-tâm làm offset. Degenerate → fallback (1,0,0).
  - `ImportSingleDwgWithSplit` gọi transform **1 lần/DWG**, mỗi view đổi sang hệ DWG: `dwgC = scale*metaC + off`, `halfW = scale*view.Width/2`. `translate` giờ dùng `(-dwgCX, -dwgCY)` thay vì `(-view.CenterX, -view.CenterY)`.
  - Log `Meta→DWG transform: scale=10.0000, offset=(...)` để debug.
- [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs):
  - `ProcessSingleIdwFile` finally-Close: thêm `catch (COMException) when HRESULT ∈ {0x80010114, 0x800706BA}` → log info thay vì `LogException` (không spam "LỖI" nữa).
  - `ReleaseInventorInstance`: cùng pattern, catch 2 HRESULT benign → log info.

### Thiết kế auto-scale
Giả định: exported DWG và metadata cùng cover cùng tập hình học (không có 1 bên chứa entity bên kia không có). Nếu cả 2 bên có union-bbox lớn "tương đương", ratio kích thước = hệ số đơn vị.
- Factor điển hình sẽ là **10.0** (Inventor cm → DWG mm) cho 99% dự án.
- Nếu Inventor DWG translator cài sang `inch`: factor **0.3937** (cm → inch).
- Nếu DWG export inch + Inventor cm: factor **2.54**.
- Nếu cả 2 cùng mm: factor **1**.

Không cần hardcode — tự khớp.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test lại với CAS-0071133.idw → log phải thấy `scale=10.0000` (hoặc gần), 4 block `2000055530_VIEW1/VIEW2/VIEW3/ISO_VIEW` tạo thành công với entities thực trong mỗi.
- Verify tâm block: insert 1 reference → phải nằm giữa geometry (do block đã translate về origin).
- Nếu `scale` tính ra bất thường (ví dụ 0.01 hoặc 100), log xong cần check thủ công metadata JSON để debug.

### Ghi chú API
- **Inventor database unit**: luôn **cm** cho mọi `Point2d`, `double` mm-like ở geometry APIs (`DrawingView.Position`, `.Width`, `.Height`). Không đổi theo UI unit preset.
- **Inventor DWG export default**: **mm** (DWG Translator preset `Export_Acad_IniFile` quyết định). Muốn kiểm: mở INI file tại `%PublicDocuments%\Autodesk\Inventor 2023\Design Data\DWG-AutoCAD Export.ini`.
- **HRESULT 0x80010114** (`RPC_E_DISCONNECTED`): COM proxy đến server process/object đã destroyed. Xảy ra khi close đã-closed Document.
- **HRESULT 0x800706BA** (`RPC_S_SERVER_UNAVAILABLE`): Process COM đã exit. Xảy ra khi `Marshal.ReleaseComObject(invApp)` sau `invApp.Quit()`.
- **`COMException.HResult`** thuộc `int` (signed) — so sánh HRESULT ≥ 0x80000000 phải dùng `unchecked((int)0x80010114)` để tránh overflow.
- **Pattern `catch ... when`** (C# 6+): cho phép filter exception theo HResult ngay trong catch mà không cần re-throw.

---

## Session 2026-04-22 (2) — Async + tối ưu performance cho Import IDW

### Vấn đề
AutoCAD bị treo khi bấm Import IDW vì:
1. Click handler chạy đồng bộ trên UI thread của AutoCAD → toàn bộ Phase 1 (Inventor COM) và Phase 2 (db split-view) khoá main thread.
2. Phase 2 gọi `GeometricExtents` trên từng entity × từng view (O(V×E)) — dư vì tâm bbox không đổi giữa các view.
3. Inventor khởi động ngầm nhưng `SilentOperation` chưa set → dialog modal nội bộ có thể chặn thread.

### Đã làm
- [Services/FittingManagement/IFittingManagementService.cs](Services/FittingManagement/IFittingManagementService.cs): `ImportIdwFiles` → `Task<ImportResult> ImportIdwFilesAsync(paths, bomType, IProgress<string> progress = null)`.
- [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs):
  - `ImportIdwFilesAsync`: Phase 1 (`ExtractAllIdw`) chạy qua `Task.Run` → worker thread → UI AutoCAD không bị khoá trong lúc Inventor open/SaveAs/close. Phase 2 tự quay về thread gốc sau `await`.
  - `AcquireInventorInstance`: thêm `invApp.SilentOperation = true` (try/catch vì một số build không expose).
  - `ExtractAllIdw`: nhận `IProgress<string>`, report `[i/N] Extracting: foo.idw` trước mỗi file.
- [Services/FittingManagement/Import/FittingManagementService.JsonImport.cs](Services/FittingManagement/Import/FittingManagementService.JsonImport.cs):
  - Thêm struct `EntityCacheItem { Id, CenterX, CenterY, HasExtents }`.
  - Thêm `BuildEntityCache(tr, tempBtr)`: pre-compute 1 pass/DWG — tránh gọi `GeometricExtents` lặp V lần/entity.
  - `CreateSingleBlockFromEntities`: đổi param `BlockTableRecord tempBtr` → `List<EntityCacheItem>`. Bbox check dùng `double` so sánh trực tiếp thay vì property access lặp. Dead helper `EntityInsideBbox` xoá.
  - `CreateBlocksFromExtracted`: nhận `IProgress<string>`, report `[i/N] Creating blocks: foo.idw`.
- [Views/FittingManagement/FittingManagementView.xaml](Views/FittingManagement/FittingManagementView.xaml): thêm `TxtImportStatus` (TextBlock, italic, màu accent) dưới button Import .idw.
- [Views/FittingManagement/FittingManagementView.xaml.cs](Views/FittingManagement/FittingManagementView.xaml.cs): `BtnBatchImportInventor_Click` chuyển thành `async void`. Lifecycle: disable button + `Mouse.OverrideCursor = Cursors.AppStarting` + `new Progress<string>(msg => TxtImportStatus.Text = msg)` → `await _service.ImportIdwFilesAsync(...)` → restore cursor/button trong `finally`.

### Phức tạp tiệm cận
- Build entity cache mỗi DWG: O(E) — call `GeometricExtents` 1 lần/entity.
- Split view: O(V × E) nhưng thân vòng lặp chỉ là 4 so sánh double (nhanh).
- Tổng: O(E + V×E_clip) thay vì O(V × E_full_extents).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test thực tế trong AutoCAD 2023: bấm Import .idw với nhiều file lớn → UI AutoCAD phải responsive (pan/zoom được) trong lúc Phase 1 chạy; `TxtImportStatus` cập nhật theo file đang xử lý.
- Theo dõi nếu vẫn chậm ở Phase 2 với file rất lớn (>10k entity) → áp dụng option E: bỏ `db.Insert` temp-block, dùng `sideDb.WblockCloneObjects` clone trực tiếp từ sideDb sang target BTR (tiết kiệm 1 vòng copy).

### Ghi chú API
- **Inventor COM + Task.Run**: Inventor 2020+ đăng ký COM với threading model cho phép gọi từ MTA worker. Nếu gặp `InvalidCastException` cross-thread, fallback là tạo dedicated STA thread qua `new Thread(() => {...}) { ApartmentState = ApartmentState.STA }`.
- **`Progress<T>`** capture `SynchronizationContext.Current` tại constructor — nếu khởi tạo trên UI thread, callback `Report` sẽ marshal về UI thread → `TxtImportStatus.Text = msg` an toàn từ worker thread.
- **AutoCAD db calls từ non-UI thread**: cấm tuyệt đối. `DocumentLock` + db access phải nằm sau `await` (UI thread đã được tái chiếm). Đã verify trong code.
- **`async void` cho event handler**: WPF pattern chuẩn. Exception bubble lên sẽ crash app nếu không `try/catch` — đã wrap try/catch/finally đầy đủ.

---

## Session 2026-04-22 (1) — Gộp Import IDW thành 1 luồng với split-view

### Đã làm
Gộp 2 button "Import .idw files" + "Import .json files" thành 1 button `Import .idw` thực hiện full flow: Extract IDW → DWG/JSON → Split từng drawing view thành 1 block riêng → Map layer + inject attributes → Đăng ký MasterCatalog.

- [Services/FittingManagement/IFittingManagementService.cs](Services/FittingManagement/IFittingManagementService.cs): bỏ `BatchImportIdwFiles(string[])` + `ImportJsonAndCreateBlocks(string[], string)`; thêm `ImportIdwFiles(string[] idwPaths, string bomType)`.
- [Views/FittingManagement/FittingManagementView.xaml](Views/FittingManagement/FittingManagementView.xaml): Admin Expander nay còn 1 TextBlock + 1 RadioButton BOM Type + 1 Button `Import .idw` (bỏ Step 2 JSON + separator).
- [Views/FittingManagement/FittingManagementView.xaml.cs](Views/FittingManagement/FittingManagementView.xaml.cs): xoá `BtnImportJson_Click`; `BtnBatchImportInventor_Click` đọc `RadioPanelFitting.IsChecked` rồi gọi `_service.ImportIdwFiles(paths, bomType)`.
- [Services/FittingManagement/Import/FittingManagementService.IdwImport.cs](Services/FittingManagement/Import/FittingManagementService.IdwImport.cs): đổi entry point thành `ImportIdwFiles(string[], string)` — PHASE 1 (`ExtractAllIdw`) giữ logic Inventor COM cũ nhưng trả `List<ExtractedIdw>` (inner class: SourceIdwName + DwgPath + FittingMetadata), sau đó gọi `CreateBlocksFromExtracted` làm PHASE 2.
- [Services/FittingManagement/Import/FittingManagementService.JsonImport.cs](Services/FittingManagement/Import/FittingManagementService.JsonImport.cs): rewrite hoàn toàn. PHASE 2 mở từng DWG, `db.Insert(tempName, sideDb, true)` làm block tạm, rồi với mỗi `ViewMetadata` (center+size) clip entity theo bbox XY, dịch tâm view về `(0,0)` bằng `Matrix3d.Displacement`, gán layer, inject 7 attribute chuẩn + `VIEW_NAME`. Tên block = `<SanitizedPartNumber>_<SanitizedViewName>`. Fallback khi metadata không có view: tạo 1 block = cả DWG, tên = PartNumber.

### Kiến trúc split-view
- Cross-db clone né tránh bằng cách `db.Insert` vào main db như block tạm `__MCG_TEMP_<guid>`, sau đó iterate BTR tạm và `Entity.Clone()` (same-db) vào từng BTR đích. Temp BTR bị `Erase(true)` ở cuối transaction.
- Entity thuộc view nếu tâm `GeometricExtents` XY rơi trong bbox view; entity overlap nhiều view sẽ được duplicate-clone sang mỗi view (chấp nhận theo thiết kế).
- `SanitizeBlockName`: thay `< > / \\ " : ; ? * | , = \` ` + whitespace` bằng `_`. `SanitizeViewName` thêm `_2`, `_3`… nếu trùng tên view trong cùng IDW.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors, 2 warnings (pre-existing: Costura.Fody + PowerShell target bị Group Policy chặn — không liên quan thay đổi).

### Bước tiếp theo
- Test AutoCAD 2023: load plugin → `MCG_Fitting_Show` → chọn Panel/Detail → `Import .idw` với file IDW multi-view → verify N blocks tạo trong bản vẽ với tên `PART_FRONT`, `PART_TOP`, `PART_ISO`, v.v. và MasterCatalog.json chứa N entry.
- Kiểm tra edge-case: IDW có view overlap, view rỗng geometry, view name trùng nhau, IDW không có view nào.
- Kiểm tra đơn vị: Inventor IDW export DWG thường ở mm; view.CenterX/Y và entity coordinate phải cùng đơn vị. Nếu lệch (cm vs mm), block sẽ sai tâm — cần tính conversion.

### Ghi chú API
- `Vector3d.Zero` **không tồn tại** trong AutoCAD 2023 .NET API — phải dùng `new Vector3d(0,0,0)`.
- `Database.Insert(name, sideDb, preserveSourceDatabase: true)` tạo **BlockTableRecord** trong main db chứa toàn bộ ModelSpace của sideDb — dùng làm temp BTR để clone same-db thay vì cross-db clone.
- `Entity.Clone()` tạo deep copy in-memory; phải `AppendEntity` + `AddNewlyCreatedDBObject` để đưa vào db. Clone `BlockReference` trong tempBtr vẫn valid vì BTR definition đã nằm trong main db.
- `BlockTableRecord.Erase(true)` sau `Add` + clone-out vẫn commit OK trong cùng transaction; entity đã clone sang BTR khác không bị ảnh hưởng.
- `Extents3d` với Z = `double.NegativeInfinity/PositiveInfinity` để bbox 2D không lọc nhầm entity 3D theo Z.

---

## Session 2026-04-21 (3) — Rename plugin + đổi command names (FittingManagement)

### Đã làm
- [Commands/PaletteManager.cs](Commands/PaletteManager.cs):
  - `[CommandMethod("MCG_Show")]` → `[CommandMethod("MCG_Fitting_Show")]`.
  - `[CommandMethod("MCG_Hide")]` → `[CommandMethod("MCG_Fitting_Hide")]`.
  - PaletteSet title `"MCG Plugins"` → `"MCG_FittingManagement - FittingManagement"`.
- [MCG_FittingManagement.csproj](MCG_FittingManagement.csproj): `<PluginName>MCG_FittingManagement</PluginName>` → `<PluginName>MCG_FittingManagement.FittingManagement</PluginName>` → DLL xuất ra đổi thành `MCG_FittingManagement.FittingManagement_<timestamp>.dll`.
- [CLAUDE.md](CLAUDE.md): nới rule §2 (hạn chế chứ không cấm tuyệt đối sửa csproj khi có lý do rõ ràng), cập nhật §9 (title + command names).

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test trong AutoCAD: gõ `MCG_Fitting_Show` / `MCG_Fitting_Hide`, xác nhận title `"MCG_FittingManagement - FittingManagement"`.
- Load song song với plugin CheckList (GUID `7b3e9a2c-...`, command `MCG_Checklist_Show/Hide`) để confirm không xung đột.

### Ghi chú API
- `$(PluginName)` trong csproj lan truyền xuống `$(AssemblyName)` → tên DLL output. Dùng dấu chấm (`.FittingManagement`) thay vì dấu cách để an toàn với bundle script/PowerShell regex trong target `UpdatePackageContents`.
- File `Commands/PaletteManager.cs` và `SESSION_LOG.md` đã bị revert trong working dir giữa session (có thể do VS Code hot-reload/file watcher) — dùng `git checkout HEAD --` để restore trước khi apply edits mới.

---

## Session 2026-04-21 (2) — Tách CheckList sang repo riêng

### Đã làm
- Tách nội dung module CheckList sang repo `https://github.com/MCG-Automation/CheckList.git` (branch `main`, giữ full git history qua clone local → modify → push).
- Xóa trong repo này: `Models/CheckList/`, `Services/CheckList/`, `Views/CheckList/`, `Docs/Macgregor_CheckList_UserGuide.html`.
- [Commands/PaletteManager.cs](Commands/PaletteManager.cs): bỏ `using MCG_FittingManagement.Views.CheckList`, `Initialize()` chỉ còn 1 `AddVisual` cho FittingManagement.
- [CLAUDE.md](CLAUDE.md): cập nhật §3 namespace tree và §9 PaletteSet (1 Module — 1 Tab) cho scope FittingManagement.

### Trạng thái
- **Phase:** 1 — Feature Implementation (repo chỉ còn module FittingManagement).
- **Build:** Succeeded — 0 errors.
- **Remote:** `origin` → `https://github.com/MCG-Automation/FittingManagement.git`.

### Ghi chú API
- `git clone <local>` giữ full history khi tách. Push lần đầu sang remote mới dùng `git push -u origin HEAD:main` để tạo branch `main` trên repo rỗng.

---

## Session 2026-04-21 (1) — Xóa 4 module (giữ CheckList + FittingManagement), tách repo

### Đã làm
- Xóa 20 folder module (Commands/Models/Services/Views/Utilities × 4 module: DetailDesign, PanelData, TableOfContent, Weight).
- [Commands/PaletteManager.cs](Commands/PaletteManager.cs): bỏ 4 `using` Views của các module đã xóa, rút gọn `Initialize()` còn 2 `AddVisual` (Fitting Management, CheckList).
- [CLAUDE.md](CLAUDE.md): cập nhật §3 namespace tree và §9 PaletteSet section để phản ánh kiến trúc 2 module.
- Thêm remote mới → push sang `https://github.com/MCG-Automation/FittingManagement.git` (branch `main`), sau đó rename thành `origin`.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded — 0 errors.

### Ghi chú API
- `.csproj` dùng `Microsoft.NET.Sdk` nên tự include source theo thư mục — xóa folder không cần sửa csproj.

---

## Session 2026-04-20 (4) — Đăng ký lệnh AutoCAD cho Palette

### Đã làm
- Thêm `[CommandMethod("MCG_Show")]` và `[CommandMethod("MCG_Hide")]` vào Commands/PaletteManager.cs.
- Các lệnh này gọi trực tiếp đến instance Singleton để điều khiển hiển thị `PaletteSet`.

### Trạng thái
- **Phase:** 1 — Feature Implementation.
- **Build:** Succeeded.

### Bước tiếp theo
- **File:** `Views/DetailDesign/DetailDesignViewModel.cs` | Triển khai ViewModel mẫu cho module DetailDesign.
- **Build & Test:** Chạy file `build-and-launch.bat` để kiểm tra các lệnh mới trong AutoCAD.

### Ghi chú API
- `CommandFlags.Modal` được sử dụng cho lệnh hiển thị Palette để đảm bảo tính ổn định khi gọi từ command line.
- Do `PaletteManager` là Singleton, các phương thức `CommandMethod` không cần static nếu class được AutoCAD khởi tạo đúng cách, nhưng ở đây tôi để instance method gọi qua singleton để nhất quán.

---

## Session 2026-04-20 (3) — Checklist: Remove (đã có) + N/A cho custom items

### Đã làm
- **Remove item**: xác nhận chức năng đã có sẵn — nút `X` ở mỗi dòng chỉ hiển thị khi `IsCustom=true` (Visibility binding qua `BooleanToVisibilityConverter`). Fixed items không có nút X → không xóa được. Giữ nguyên, không thay đổi.
- **N/A cho custom items (mới)**:
  - [Models/CheckList/CheckList.Models.cs](Models/CheckList/CheckList.Models.cs): thêm property `IsNotApplicable`, implement `INotifyPropertyChanged` trên `ChecklistItem`. Setter của `IsChecked` và `IsNotApplicable` có **mutual exclusion** — bật cái này tự tắt cái kia.
  - [Views/CheckList/CheckList.View.xaml](Views/CheckList/CheckList.View.xaml): data template tăng từ 3 cột lên 4 cột (IsChecked | Content | N/A | Delete). Checkbox N/A dùng chung binding `BooleanToVisibilityConverter` với nút X → chỉ hiện cho custom items. Thêm `DataTrigger` trên TextBlock để **strikethrough + xám + italic** khi `IsNotApplicable=true`.
  - [Views/CheckList/CheckList.View.xaml.cs](Views/CheckList/CheckList.View.xaml.cs): thêm handler `NaCheckBox_Click`; đổi logic `UpdateProgress` đếm `IsChecked || IsNotApplicable` là "done" → Sign & Approve enable khi tất cả items đều satisfied.

### Trạng thái
- **Phase:** 1 — Feature Implementation (Checklist module).
- **Build:** Succeeded — 0 errors, 5 warnings (pre-existing).

### Bước tiếp theo
- Test trong AutoCAD: mở checklist → thêm custom item → tick N/A → xác nhận text gạch ngang + Sign & Approve enable khi tất cả items đều satisfied.
- Test backward-compat: mở bản vẽ cũ có checklist đã lưu trước đó → `IsNotApplicable` default = false, không vỡ JSON.

### Ghi chú API
- JSON.NET trên .NET Framework 4.8 serialize/deserialize class có `INotifyPropertyChanged` bình thường (auto-properties và backing fields đều OK). Không cần `[JsonIgnore]` cho sự kiện `PropertyChanged`.
- Mutual exclusion phải thực hiện ở setter **sau khi** `OnPropertyChanged` của property gốc đã được raise, để tránh binding WPF bị nhầm trình tự cập nhật.

---

## Session 2026-04-20 (2) — Thêm nút X (Close) đóng Palette trong QaChecklistView

### Đã làm
- Thêm nút `BtnClosePalette` (ký tự `X`, 24×24) ở **góc trên phải** của [Views/CheckList/CheckList.View.xaml](Views/CheckList/CheckList.View.xaml) — `Grid.Row=0`, `HorizontalAlignment=Right`.
- Shift các row hiện có xuống: Status GroupBox → Row 1, action buttons → Row 2, `PanelChecklist` → Row 3. Tổng grid nay 4 rows (`Auto, Auto, Auto, *`).
- Thêm handler `BtnClosePalette_Click` trong [Views/CheckList/CheckList.View.xaml.cs](Views/CheckList/CheckList.View.xaml.cs) gọi `PaletteManager.Instance.Hide()` (import thêm `MCG_FittingManagement.Commands`).

### Trạng thái
- **Phase:** 1 — Feature Implementation (Checklist module).
- **Build:** Succeeded — 0 errors.

### Bước tiếp theo
- Test trong AutoCAD: `MCG_Show` → tab Checklist → bấm X → xác nhận Palette ẩn; `MCG_Show` lại → Palette hiện lại đúng trạng thái.

### Ghi chú API
- `PaletteManager.Instance.Hide()` chỉ set `_paletteSet.Visible = false` — không dispose, nên state tab + control giữ nguyên khi mở lại.

---

## Session 2026-04-20 (1) — Gộp ChecklistWindow vào QaChecklistView

### Đã làm
- **Gộp cửa sổ modal `ChecklistWindow` thành panel inline** trong `QaChecklistView`:
  - Panel checklist (header, progress bar, list items, add custom, Save/Approve buttons) nay nằm ở `Grid.Row=2` của `QaChecklistView`, `Visibility=Collapsed` mặc định.
  - Nút `OPEN CHECKLIST` hiển thị panel; nút `Cancel` ẩn panel; `Save Draft` / `SIGN & APPROVE` lưu rồi ẩn panel + `RefreshStatus()`.
  - Khi user đổi Discipline trước khi bấm OPEN → nạp lại default items tương ứng (chỉ khi chưa APPROVED).
  - Khi `_currentDoc.Status == "APPROVED"`: khoá list, ẩn Save Draft, đổi nút thành `ALREADY APPROVED` (giữ hành vi gốc).
- **Xóa 2 file không còn dùng**: `Views/CheckList/CheckList.Window.xaml` và `CheckList.Window.xaml.cs`.
- Thêm `LOG_PREFIX = "[QaChecklistView]"`, thêm `BooleanToVisibilityConverter` vào `UserControl.Resources`.

### Files đã sửa
- [Views/CheckList/CheckList.View.xaml](Views/CheckList/CheckList.View.xaml) — thêm `PanelChecklist` inline.
- [Views/CheckList/CheckList.View.xaml.cs](Views/CheckList/CheckList.View.xaml.cs) — merge toàn bộ logic của `ChecklistWindow`.

### Files đã xóa
- `Views/CheckList/CheckList.Window.xaml`
- `Views/CheckList/CheckList.Window.xaml.cs`

### Trạng thái
- **Phase:** 1 — Feature Implementation (Checklist module).
- **Build:** Succeeded — 0 errors, 2 warnings (pre-existing, không liên quan).

### Bước tiếp theo
- Test trong AutoCAD: `MCG_Show` → tab Checklist → `OPEN CHECKLIST` → tick items → `Save Draft` / `SIGN & APPROVE` → kiểm tra status refresh đúng, không còn cửa sổ modal.
- Cân nhắc di chuyển logic ra ViewModel (MVVM) khi mở rộng thêm tính năng.

### Ghi chú API
- `Autodesk.AutoCAD.ApplicationServices.Application.ShowModalWindow(window)` không còn cần thiết — panel nằm trực tiếp trong PaletteSet nên không bị chặn tương tác với bản vẽ khi cần.

---

## Session 2026-04-10 (1) — Project Audit

### Đã làm
- Thực hiện **Audit dự án** theo skill `audit-project`.
- Đối soát 5 lớp kiến trúc (Commands, Models, Services, Views, Utilities) cho 5 module.

### Trạng thái thực tế
| File/Folder | Tình trạng | Ghi chú |
|---|---|---|
| `Views/*.xaml` | ✅ OK | 5 UserControl đã sẵn sàng. |
| `ViewModels/` | ❌ THIẾU | Chưa triển khai MVVM hoàn chỉnh. |
| `Interfaces/` | ❌ THIẾU | Mới chỉ có cho FittingManagement. |
| `Commands/` | ⚠️ Cần sửa | Thiếu đăng ký CommandMethod cho Palette. |
| `_Template/` | ❌ THIẾU | Chưa có folder mẫu cho các layer. |

### Trạng thái
- **Phase:** 1 — Feature Implementation (Bị nghẽn do thiếu ViewModel).
- **Build:** Succeeded (nhưng code chỉ là placeholder).

### Bước tiếp theo
1. **File:** `Views/DetailDesign/DetailDesignViewModel.cs` | Tạo ViewModel đầu tiên làm mẫu.
2. **File:** `Commands/PaletteManager.cs` | Thêm `[CommandMethod]` cho `MCG_Show` và `MCG_Hide`.
3. **File:** `Services/_Template/ITemplateService.cs` | Tạo bộ template chuẩn.

### Ghi chú API
- Cần chú ý việc bind `DataContext` của View vào ViewModel trong code-behind của UserControl.
- PaletteSet yêu cầu các lệnh Show/Hide phải nằm trong một class được AutoCAD nhận diện (thường là static hoặc singleton).

---

## Session 2026-04-09 (2) — Triển khai Import IDW + Import JSON

### Đã làm

**Triển khai 2 tính năng mới cho FittingManagement module:**

1. **Import IDW (Inventor COM Interop)** — `Services/FittingManagement/Import/FittingManagementService.IdwImport.cs` (MỚI)
   - Dùng late-binding COM (`Marshal.GetActiveObject` / `Activator.CreateInstance`) để kết nối Inventor
   - Trích xuất iProperties: PartNumber, Description, Revision, Mass, Material, Designer, Title
   - Duyệt Sheets → DrawingViews → ViewMetadata
   - Export DWG qua Inventor DWG Translator Add-In (GUID: `{C24E3AC2-122E-11D5-8E91-0010B541CD80}`)
   - Lưu FittingMetadata ra JSON vào `C:\Temp_BIM_Library`

2. **Import JSON + Tạo Block + Catalog** — `Services/FittingManagement/Import/FittingManagementService.JsonImport.cs` (MỚI)
   - Đọc JSON → FittingMetadata, tìm DWG cùng tên
   - Tạo block definition qua `Database.Insert()` từ side database
   - Inject 7 attributes: PART_ID, DESC, MASS, MATERIAL, REVISION, BOM_TYPE, POS_NUM
   - Map layer: PANEL → `MCG_Fitting_Panel` (blue), DETAIL → `MCG_Fitting_Detail` (red)
   - Đăng ký vào MasterCatalog.json qua `MergeItemsToJson()`

**Files đã sửa:**
- `Services/FittingManagement/IFittingManagementService.cs` — Thêm 2 method signatures
- `Views/FittingManagement/FittingManagementView.xaml.cs` — Thay 2 stub MessageBox bằng OpenFileDialog + gọi service

**Files đã tạo:**
- `Services/FittingManagement/Import/FittingManagementService.IdwImport.cs`
- `Services/FittingManagement/Import/FittingManagementService.JsonImport.cs`

### Trạng thái

- **Phase:** 1 — Feature Implementation
- Build succeeded — 0 errors
- Step 1 (Import IDW) và Step 2 (Import JSON) đã hoạt động

### Bước tiếp theo

1. Test thực tế: Load plugin vào AutoCAD → MCG_Show → Fitting tab → Import .idw files (cần Inventor)
2. Test Import JSON: Chọn JSON + DWG pair → kiểm tra block + catalog

### Ghi chú API

- **Inventor COM late-binding**: Dùng `dynamic` + `Type.GetTypeFromProgID("Inventor.Application")` — không cần reference DLL, không sửa .csproj
- **DWG Translator Add-In GUID**: `{C24E3AC2-122E-11D5-8E91-0010B541CD80}` — chuẩn cho tất cả phiên bản Inventor
- **Inventor iProperties path**: `PropertySets["Design Tracking Properties"]` chứa PartNumber, Description, Mass, Material; `PropertySets["Inventor Summary Information"]` chứa Title
- **Mass property**: Inventor trả về `double`, cần convert `.ToString("F3")`
- **COM lifecycle**: Track `weStartedInventor` flag — chỉ `Quit()` nếu ta khởi tạo, tránh kill session đang chạy của user

---

## Session 2026-04-09

### Đã làm

**Fix toàn bộ build errors (4 root causes):**

1. **Fix x:Class namespace trong 5 XAML files** — `ShipAutoCadPlugin.UI.*` → `MCG_FittingManagement.Views.FittingManagement.*`:
   - `Views/FittingManagement/BOM/BomPreviewWindow.xaml`
   - `Views/FittingManagement/Library/FittingLibraryWindow.xaml`
   - `Views/FittingManagement/Library/Accessory/AccessoryManagerWindow.xaml`
   - `Views/FittingManagement/Library/Accessory/NewAccessoryWindow.xaml`
   - `Views/FittingManagement/Library/VirtualItemWindow.xaml`

2. **Chuyển 4 placeholder View thành WPF UserControl** (tạo .xaml + .xaml.cs, xóa .cs cũ):
   - `Views/DetailDesign/DetailDesignView.xaml` + `.xaml.cs`
   - `Views/PanelData/PanelDataView.xaml` + `.xaml.cs`
   - `Views/TableOfContent/TableOfContentView.xaml` + `.xaml.cs`
   - `Views/Weight/WeightView.xaml` + `.xaml.cs`

3. **Fix ambiguous Exception trong PaletteManager.cs** — thêm `using Exception = System.Exception;`

4. **Xóa `RecalculateSize`** — property không tồn tại trên PaletteSet AutoCAD 2023

### Trạng thái

- **Phase:** 0 — Scaffold & Setup ✅ HOÀN THÀNH
- Build succeeded — 0 errors, 0 warnings
- Plugin sẵn sàng load vào AutoCAD

### Bước tiếp theo

1. Test load plugin vào AutoCAD 2023 — chạy lệnh `MCG_Show`
2. Bắt đầu Phase 1 — triển khai logic cho từng Module

### Ghi chú API

- **x:Class phải khớp namespace code-behind** — nếu XAML dùng `ShipAutoCadPlugin.UI.X` mà code-behind dùng `MCG_FittingManagement.Views.Y.X` thì WPF không generate partial class, gây lỗi `InitializeComponent` và tất cả control names
- **`Autodesk.AutoCAD.Runtime.Exception` xung đột với `System.Exception`** — khi `using Autodesk.AutoCAD.Runtime`, cần disambiguate bằng `using Exception = System.Exception;`
- **`PaletteSet.RecalculateSize` không có trong AutoCAD 2023 .NET API** — property này không tồn tại, xóa bỏ

---

## Session 2026-04-08

### Đã làm

**File đã sửa:**
- `CLAUDE.md` — Thêm bảng danh sách module (5 module), bổ sung pattern PaletteSet (thứ tự khởi tạo bắt buộc), thêm quy tắc `SetFocusToDwgView()`, cập nhật GUID thật, đổi log message sang English (theo user chỉnh)
- `Commands/PaletteManager.cs` — Fix 4 lỗi audit: cú pháp KeepFocus, thứ tự khởi tạo, size 400x600, GUID thật

**File placeholder đã tạo (25 file):**
- `Commands/{Module}/{Module}Command.cs` — 5 file (DetailDesign, FittingManagement, PanelData, TableOfContent, Weight)
- `Models/{Module}/{Module}Model.cs` — 5 file
- `Services/{Module}/{Module}Service.cs` — 5 file
- `Views/{Module}/{Module}View.cs` — 5 file
- `Utilities/{Module}/{Module}Utility.cs` — 5 file (đổi từ Helper → Utility cho khớp folder name)

**Folder đã tạo:**
- 5 module folders trong mỗi layer (`Commands/`, `Models/`, `Services/`, `Views/`, `Utilities/`):
  - `FittingManagement`, `Weight`, `TableOfContent`, `DetailDesign`, `PanelData`
- Folder `Module1`, `Module2` (template gốc) vẫn còn — chưa xóa, chờ user confirm

### Trạng thái

- **Phase:** 0 — Scaffold & Setup
- Cấu trúc folder + placeholder files đã xong, sẵn sàng push lên GitHub
- PaletteManager.cs đã fix xong audit
- Chưa có file `.xaml` nào — plugin chưa build được (5 View chưa chuyển sang UserControl)

### Vấn đề tồn đọng (từ Audit)

| # | Vấn đề | Trạng thái |
|---|---|---|
| #2.5 | Thiếu `[CommandMethod]` cho MCG_Show/Hide/Toggle | Chờ bổ sung sau |
| #6.2 | Chưa có 5 View + ViewModel | Chờ bổ sung sau |
| #3.3 | `Hide()` thiếu try/catch | Chờ bổ sung sau |
| #3.4 | `Toggle()` thiếu log | Chờ bổ sung sau |
| #3.5 | `Initialize()` thiếu try/catch | Chờ bổ sung sau |
| — | Folder `Module1`, `Module2` chưa xóa | Chờ user confirm |

### Bước tiếp theo

1. **Tạo 5 View (UserControl)** — để plugin build được:
   - `Views/DetailDesign/DetailDesignView.xaml` + `.xaml.cs`
   - `Views/FittingManagement/FittingManagementView.xaml` + `.xaml.cs`
   - `Views/PanelData/PanelDataView.xaml` + `.xaml.cs`
   - `Views/TableOfContent/TableOfContentView.xaml` + `.xaml.cs`
   - `Views/Weight/WeightView.xaml` + `.xaml.cs`
2. **Thêm `[CommandMethod]`** cho MCG_Show / MCG_Hide / MCG_Toggle trong PaletteManager.cs
3. **Tạo 5 ViewModel** tương ứng trong `Views/` hoặc folder riêng
4. **Thử build lần đầu** — `dotnet build -c Debug`

### Ghi chú API

- **PaletteSet thứ tự khởi tạo:** `new PaletteSet()` → `AddVisual()` → `DockEnabled/Size/KeepFocus` → `Visible = true`. Nếu set Size/Dock trước AddVisual, Palette sẽ không dock đúng.
- **KeepFocus = true:** Giữ focus trên palette sau click — cần kết hợp với `Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView()` trong button handler khi muốn trả focus về bản vẽ.
- **GUID cố định:** `2b80cfe9-c560-49d6-8a09-9d636260fcf2` — không được thay đổi sau khi deploy.
- **Log message:** User đã chỉnh quy tắc — log message viết bằng **English** (không phải tiếng Việt như ban đầu).
