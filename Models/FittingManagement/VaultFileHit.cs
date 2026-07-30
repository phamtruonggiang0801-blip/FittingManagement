namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Một kết quả tìm kiếm file trên Vault (từ <c>IVaultDirectService.SearchFiles</c>). Model thuần —
    /// KHÔNG mang type của Vault SDK (WS.File...) theo quy tắc Models. Service tự cache WS.File theo
    /// <see cref="MasterId"/> để download lại (xem VaultDirectService).
    /// </summary>
    public class VaultFileHit
    {
        /// <summary>MasterId của file trong Vault — dùng để download đúng file này (không phụ thuộc tên).</summary>
        public long MasterId { get; set; }

        /// <summary>Tên file (có đuôi, không path), vd "CAS-0057372.idw".</summary>
        public string Name { get; set; }

        /// <summary>Số version mới nhất trên Vault.</summary>
        public long VersionNumber { get; set; }

        /// <summary>Dung lượng file (byte).</summary>
        public long FileSizeBytes { get; set; }

        // --- Property đọc từ Vault (UDP/iProperty đã sync) — best-effort, có thể rỗng nếu Vault không có. ---
        /// <summary>Part Number (nếu Vault có property tương ứng).</summary>
        public string PartNumber { get; set; }
        /// <summary>Title.</summary>
        public string Title { get; set; }
        /// <summary>Description.</summary>
        public string Description { get; set; }
        /// <summary>Revision.</summary>
        public string Revision { get; set; }
        /// <summary>Người tạo / thiết kế (Author/Designer).</summary>
        public string Author { get; set; }

        /// <summary>Hiển thị dung lượng dạng thân thiện (KB/MB) — computed, không phụ thuộc lib ngoài.</summary>
        public string FileSizeDisplay
        {
            get
            {
                if (FileSizeBytes <= 0) return "";
                double kb = FileSizeBytes / 1024.0;
                if (kb < 1024) return $"{kb:0.#} KB";
                return $"{kb / 1024.0:0.#} MB";
            }
        }
    }
}
