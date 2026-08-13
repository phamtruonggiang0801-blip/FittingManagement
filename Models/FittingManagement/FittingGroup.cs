using System;
using System.Collections.Generic;

namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// MỘT fitting logic — gom từ nhiều <see cref="FittingRecord"/> có cùng
    /// <see cref="FittingRecord.FittingGuid"/> (mỗi record là 1 view block: tv/sv/fv).
    ///
    /// Đây là đơn vị hiển thị của grid tab **Fitting Manager** (1 dòng / fitting).
    /// Ngược lại, **Fitting Database** hiển thị thẳng từng <see cref="FittingRecord"/>
    /// (nhiều dòng / fitting) — xem spec mục 2.1.
    ///
    /// Model thuần — KHÔNG import namespace AutoCAD (CLAUDE.md §6).
    /// </summary>
    public class FittingGroup
    {
        /// <summary>GUID chung của cả nhóm — khóa định danh fitting.</summary>
        public string FittingGuid { get; set; }

        #region Thuộc tính chung của nhóm (lấy từ view đại diện)

        /// <summary>Tên file đã bỏ hậu tố view — cột "File Name" trên grid.</summary>
        public string FileName { get; set; }

        public string PartCompleteId { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Mass { get; set; }
        public string Material { get; set; }
        public string Designer { get; set; }
        public string Revision { get; set; }
        public string UoM { get; set; }

        /// <summary>"HULL" | "EQUIPMENT" — quyết định fitting thuộc nhóm filter nào.</summary>
        public string BomType { get; set; }

        /// <summary>
        /// Position của cả nhóm. Mọi view của cùng fitting luôn mang CÙNG một Position,
        /// nên khi ghi phải ghi xuống TẤT CẢ record trong <see cref="Views"/>.
        /// </summary>
        public string Position { get; set; }

        public string Source { get; set; }
        public string CreatedDate { get; set; }

        #endregion

        #region View block thành phần

        /// <summary>
        /// Các view block thuộc fitting này, đã sắp xếp ổn định theo ViewType.
        /// Dùng cho zoom/highlight (theo <see cref="FittingRecord.BlockGuid"/>) và cho việc
        /// ghi Position xuống toàn bộ view.
        /// </summary>
        public List<FittingRecord> Views { get; set; } = new List<FittingRecord>();

        /// <summary>Số view block — hiển thị phụ trên grid, giúp user biết fitting có mấy hình chiếu.</summary>
        public int ViewCount => Views?.Count ?? 0;

        /// <summary>
        /// Tên block của view đại diện — hiển thị ở dòng "Block Name" trên Properties pane.
        /// Rỗng nếu nhóm không có view nào (không nên xảy ra).
        /// </summary>
        public string BlockName => (Views != null && Views.Count > 0) ? Views[0].BlockName : "";

        #endregion

        /// <summary>
        /// Trạng thái tô màu sau lần gán Position gần nhất — TẠM THỜI, chỉ phục vụ hiển thị,
        /// KHÔNG được lưu xuống Xrecord/NOD.
        /// 🔵 Primary = nhóm user chọn, 🔴 Bumped = dòng bị đẩy số do trùng.
        /// Bị reset mỗi lần scan lại (View tự gán lại từ kế hoạch gần nhất).
        /// </summary>
        public PositionChangeKind PositionHighlight { get; set; } = PositionChangeKind.None;

        /// <summary>
        /// Fitting này vừa được ADD LẠI (đã có sẵn trong catalog mà user vẫn thêm lần nữa) —
        /// grid chấm dấu ● vàng ở cột ngoài cùng. TẠM THỜI như <see cref="PositionHighlight"/>:
        /// chỉ phục vụ hiển thị, KHÔNG lưu xuống Xrecord/NOD, mất khi user bấm Scan Fitting Table.
        /// Nguồn sự thật là <c>FittingReAddMarker</c>; View gán lại giá trị này mỗi lần nạp bảng.
        /// </summary>
        public bool IsReAdded { get; set; }

        /// <summary>
        /// Fitting này đang LỆCH giữa bảng đã vẽ và bản vẽ/catalog — grid tô nền ĐỎ nhạt.
        ///
        /// Dùng NỀN chứ không dùng màu chữ vì màu chữ đã dành cho trạng thái Position
        /// (<see cref="PositionHighlight"/>); một dòng có thể vừa trùng số vừa lệch bảng, phải
        /// thấy được cả hai.
        ///
        /// Trạng thái TẠM như <see cref="IsReAdded"/>: View gán lại mỗi lần nạp bảng, tự hết khi
        /// lần Scan sau không còn thấy khác biệt nữa.
        /// </summary>
        public bool TableDiffers { get; set; }

        /// <summary>Danh sách ViewType gộp lại, vd "tv, sv, fv" — hiển thị tóm tắt trên Properties pane.</summary>
        public string ViewTypeSummary
        {
            get
            {
                if (Views == null || Views.Count == 0) return "";
                var types = new List<string>();
                foreach (FittingRecord v in Views)
                {
                    if (!string.IsNullOrWhiteSpace(v.ViewType)) types.Add(v.ViewType);
                }
                return string.Join(", ", types);
            }
        }
    }

    /// <summary>Kết quả một lần chạy Scan Fitting Table.</summary>
    public class FittingScanResult
    {
        /// <summary>Toàn bộ record đọc được từ NOD catalog (1 record / view block).</summary>
        public List<FittingRecord> Records { get; set; } = new List<FittingRecord>();

        /// <summary>Record đã gom theo FittingGuid — nguồn dữ liệu cho grid Fitting Manager.</summary>
        public List<FittingGroup> Groups { get; set; } = new List<FittingGroup>();

        /// <summary>
        /// Số block "lạ" vừa được đăng ký bổ sung vào NOD trong lần scan này — block có Xrecord
        /// nhưng chưa có entry NOD, thường do user copy block từ bản vẽ khác sang.
        /// </summary>
        public int ReconciledCount { get; set; }

        /// <summary>
        /// Số block vừa được gắn hard pointer chống PURGE trong lần scan này. Bình thường là 0;
        /// khác 0 nghĩa là catalog vừa tự vá cho dữ liệu ghi bởi bản cũ.
        /// </summary>
        public int ProtectedCount { get; set; }

        /// <summary>Thời điểm scan — hiển thị trên status bar để user biết số liệu cũ tới đâu.</summary>
        public DateTime ScannedAt { get; set; }
    }
}
