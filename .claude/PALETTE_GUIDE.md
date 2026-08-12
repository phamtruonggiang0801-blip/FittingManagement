# PALETTE_GUIDE.md — Kiến trúc PaletteSet

> Quyết định kiến trúc đã được chốt. Không thảo luận lại.
> Đây là tài liệu tham chiếu duy nhất cho mọi vấn đề liên quan đến PaletteSet.
> Đồng bộ với CLAUDE.md §9 — nếu 2 tài liệu lệch nhau, code thật (`Commands/PaletteManager.cs`) là nguồn đúng.

---

## Nguyên tắc cốt lõi

```
Toàn plugin có DUY NHẤT 1 PaletteSet — title "Fitting Management".
Mọi thứ liên quan PaletteSet đều đi qua PaletteManager (Singleton).
```

---

## Kiến trúc tổng quan

```
┌──────────────────────────────────────────────────┐
│            Fitting Management (PaletteSet)        │
│  ┌──────────────┬──────────────┬────────────────┐ │
│  │ Fitting Table│Fitting Handle│Block Utilities │ │
│  │  (index 0)   │              │                │ │
│  └──────────────┴──────────────┴────────────────┘ │
└──────────────────────────────────────────────────┘
           ▲
           │ .Show() / .Hide() / .Toggle()
           │
  ┌─────────────────┐
  │  PaletteManager  │  ← Singleton — Commands/PaletteManager.cs
  │    (Singleton)   │
  └─────────────────┘
           ▲
           │
    FittingManagementCommand.cs
    [CommandMethod("MCG_Fitting")]
```

> Chỉ có **1 module** (Fitting Management) triển khai tính đến hiện tại. Các module khác
> (Detail Design, Panel Data, Table of Content, Weight) được đặt tên trong namespace convention
> ở CLAUDE.md §3 nhưng **chưa có code** — khi tạo module mới, thêm tab theo hướng dẫn ở cuối file này.

---

## Cấu trúc file thực tế

```
MCG_FittingManagement/
├── Commands/
│   ├── PaletteManager.cs                        ← NGUỒN GỐC DUY NHẤT, Singleton
│   └── FittingManagement/
│       └── FittingManagementCommand.cs          ← [CommandMethod("MCG_Fitting")]
└── Views/
    └── FittingManagement/
        ├── FittingStyles.xaml                   ← ResourceDictionary dùng chung 3 tab
        ├── FittingHandleView.xaml(.cs)          ← Tab "Fitting Handle"
        ├── TemplateView.xaml(.cs)               ← Tab "Fitting Table" (tên class giữ legacy)
        └── BlockUtilitiesView.xaml(.cs)         ← Tab "Block Utilities"
```

---

## GUID — Quy tắc vàng

```
GUID được tạo 1 lần duy nhất khi setup project.
Sau khi commit lên GitHub → KHÔNG BAO GIỜ thay đổi.
```

AutoCAD dùng GUID để nhớ:
- Vị trí dock (trái/phải)
- Kích thước cửa sổ
- Thứ tự tab

**GUID hiện tại đang dùng** (`Commands/PaletteManager.cs:43-44`):
```csharp
private static readonly Guid PaletteGuid =
    new Guid("2b80cfe9-c560-49d6-8a09-9d636260fcf2");
```
> Đây là GUID thật đã deploy — **không tạo GUID mới**, không copy giá trị khác vào đây.

---

## Cách Command gọi PaletteManager

### Pattern chuẩn cho mọi Command file

```csharp
// Commands/FittingManagement/FittingManagementCommand.cs
namespace MCG_FittingManagement.Commands.FittingManagement
{
    public class FittingManagementCommand
    {
        private const string LOG_PREFIX = "[FittingCommand]";

        [CommandMethod("MCG_Fitting", CommandFlags.Modal)]
        public void ShowFittingTools()
        {
            Debug.WriteLine($"{LOG_PREFIX} Kích hoạt lệnh MCG_Fitting...");
            // Chỉ 1 dòng — gọi qua Singleton, KHÔNG tự tạo PaletteSet
            PaletteManager.Instance.Show();
        }
    }
}
```

> ⚠️ Nếu `[CommandMethod]` nằm trong `PaletteManager.cs` (ví dụ khi thêm lại lệnh ẩn palette),
> method đó **PHẢI là static** — AutoCAD `PerDocumentCommandClass.Invoke` dùng
> `Activator.CreateInstance(type)` để tạo instance chứa `[CommandMethod]`; ctor của
> `PaletteManager` là `private` (Singleton) nên instance method sẽ crash `MissingMethodException`.

---

## Danh sách lệnh CAD hiện tại

| Lệnh | Command file | Chức năng |
|---|---|---|
| `MCG_Fitting` | `Commands/FittingManagement/FittingManagementCommand.cs` | Hiển thị PaletteSet "Fitting Management" |

> `MCG_Fitting_Hide` **hiện chưa được triển khai** trong code (region `AutoCAD Commands` trong
> `PaletteManager.cs` đang để trống với comment giải thích lý do kỹ thuật — xem mục "Pattern chuẩn"
> ở trên). `Hide()` vẫn tồn tại như public method của `PaletteManager` và có thể gọi được từ code,
> chỉ chưa có lệnh CAD user-facing để ẩn palette qua command line. Khi thêm lại lệnh này, nhớ
> đăng ký static method và cập nhật bảng này.

---

## Quy tắc bắt buộc

```
✅ ĐƯỢC phép
- Gọi PaletteManager.Instance.Show() / Hide() / Toggle()
- Thêm logic vào UserControl (View) của từng tab
- Thêm tab mới vào PaletteManager.Initialize() khi có Module mới — LUÔN thêm ở CUỐI danh sách

❌ KHÔNG được phép
- Tạo PaletteSet mới ở bất kỳ file nào ngoài PaletteManager.cs
- Thay đổi PaletteGuid sau khi đã commit lên GitHub
- Thay đổi thứ tự tab đã deploy cho user (AutoCAD nhớ thứ tự theo GUID cache)
- Để logic nghiệp vụ trong PaletteManager (chỉ quản lý UI)
```

---

## Khi cần thêm Module mới

Chỉ cần 3 bước:

**1. Tạo View mới:**
```
Views/TenModule/TenModuleView.xaml
```

**2. Thêm 1 dòng vào cuối `AddVisual` trong `PaletteManager.Initialize()`:**
```csharp
_paletteSet.AddVisual("Ten Module", new TenModuleView());
```

**3. Tạo Command file:**
```
Commands/TenModule/TenModuleCommand.cs
```
Nội dung: gọi `PaletteManager.Instance.Show()` như pattern chuẩn ở trên.

> ⚠️ Thêm tab vào **cuối danh sách** để không làm xáo trộn index các tab cũ.
> AutoCAD có thể cần Reset Palette (hoặc máy mới) để user cũ thấy đúng thứ tự mới.

---

## Troubleshooting

| Vấn đề | Nguyên nhân | Giải pháp |
|---|---|---|
| Palette không nhớ vị trí dock | GUID bị thay đổi | Khôi phục GUID gốc từ Git (`2b80cfe9-...`) |
| Palette mở 2 lần | Tạo PaletteSet ngoài PaletteManager | Xóa, dùng Singleton |
| Tab bị đổi thứ tự | Thay đổi thứ tự `AddVisual` | Không đổi thứ tự sau deploy |
| NullReferenceException khi Show | View chưa được khởi tạo | Kiểm tra constructor của View |
| Title bar (pin/close button) không hiện đúng | `Style` bị set trước `Visible = true` | Set `Style` trong `Show()` SAU khi `Visible = true` (xem `PaletteManager.cs:72-80`) |
| Command CommandMethod crash MissingMethodException | Method instance trong class có ctor private (Singleton) | Đổi method thành `static` |
