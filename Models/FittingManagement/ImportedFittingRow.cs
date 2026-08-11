using System.Collections.Generic;
using System.Linq;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Một hàng fitting đọc được từ bảng fitting table vẽ trong 1 file .dwg nguồn (chức năng
    /// "Import from Drawing"). Đây là dữ liệu THÔ để user xem trước và tick chọn — chỉ hàng được
    /// chọn mới được ghi vào FittingCatalog.json của project đang active.
    /// Model thuần, KHÔNG import namespace AutoCAD.
    /// </summary>
    public class ImportedFittingRow
    {
        /// <summary>User tick chọn import hàng này hay không. Mặc định true, trừ hàng đã có trong project.</summary>
        public bool Selected { get; set; } = true;

        /// <summary>Vault Name — mã CAS-xxxxxxx, khoá định danh của fitting.</summary>
        public string Cas { get; set; }

        /// <summary>Part ID (400xxx) đọc từ cột Part ID.</summary>
        public string PartNumber { get; set; }

        /// <summary>Name — đọc từ cột XClass.</summary>
        public string Title { get; set; }

        public string Description { get; set; }

        /// <summary>HULL / EQUIPMENT — suy từ tiêu đề bảng ("FITTING IN HULL" / "... PANEL").</summary>
        public string BomType { get; set; }

        /// <summary>
        /// Pos Num đọc được từ bảng nguồn. CHỈ để hiển thị đối chiếu — KHÔNG import vào project
        /// (POS là số riêng của từng dự án, xem quyết định ở SESSION_LOG; import xong dùng Auto-Assign Pos).
        /// </summary>
        public string SourcePosNum { get; set; }

        /// <summary>Tên các block trong bản vẽ nguồn khớp CAS này — mỗi tên là 1 view riêng.</summary>
        public List<string> BlockNames { get; set; } = new List<string>();

        /// <summary>True nếu project đang active đã có fitting này (khớp theo BlockName hoặc CAS).</summary>
        public bool AlreadyInProject { get; set; }

        /// <summary>Số view (block) tìm được trong bản vẽ nguồn.</summary>
        public int BlockCount => BlockNames?.Count ?? 0;

        /// <summary>Chuỗi tên block để hiển thị trên grid (text hiển thị cho user → tiếng Anh).</summary>
        public string BlockSummary =>
            BlockCount == 0 ? "(no block found)" : string.Join(" ; ", BlockNames);

        /// <summary>Trạng thái hiển thị trên grid preview (text hiển thị cho user → tiếng Anh).</summary>
        public string Status =>
            AlreadyInProject ? "Already in project"
            : BlockCount == 0 ? "No block — metadata only"
            : $"Ready ({BlockCount} view)";

        /// <summary>
        /// Khoá dùng làm BlockName trong catalog cho hàng KHÔNG tìm thấy block nào: lấy chính mã CAS.
        /// Không để rỗng vì BlockName là khoá merge của catalog — nhiều hàng rỗng sẽ đè lên nhau.
        /// </summary>
        public string FallbackBlockName => Cas;

        /// <summary>Tên block sẽ ghi vào catalog — 1 item / 1 view, hoặc 1 item mang mã CAS nếu thiếu block.</summary>
        public IEnumerable<string> CatalogBlockNames =>
            BlockCount > 0 ? BlockNames : new List<string> { FallbackBlockName };

        /// <summary>Bản sao rút gọn để log.</summary>
        public override string ToString() =>
            $"{Cas} | {PartNumber} | {Title} | blocks={BlockCount}" + (AlreadyInProject ? " | ĐÃ CÓ" : "");
    }
}
