namespace MCG_FittingManagement.Models.FittingManagement
{
    /// <summary>
    /// Một dòng trên bảng của tab "Properties" — cặp tên/giá trị kèm nhóm để gom theo mục
    /// (ENTITY / BLOCK / ATTRIBUTES / XRECORD / NOD / ĐỐI CHIẾU).
    ///
    /// Model thuần — KHÔNG import namespace AutoCAD (CLAUDE.md §6).
    /// </summary>
    public class PropertyEntry
    {
        /// <summary>Tên mục, dùng để gom nhóm trên DataGrid.</summary>
        public string Section { get; set; }

        public string Key { get; set; }
        public string Value { get; set; }

        /// <summary>
        /// true nếu dòng này là CẢNH BÁO (dữ liệu lệch, thiếu...) — View tô đỏ để nổi bật.
        /// Chỉ dùng ở mục ĐỐI CHIẾU.
        /// </summary>
        public bool IsWarning { get; set; }

        public PropertyEntry() { }

        public PropertyEntry(string section, string key, string value, bool isWarning = false)
        {
            Section = section;
            Key = key;
            Value = value;
            IsWarning = isWarning;
        }
    }
}
