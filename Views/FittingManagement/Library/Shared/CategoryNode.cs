using System.Collections.Generic;
using System.ComponentModel;
using MCG_FittingManagement.Models.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Node hiển thị trong TreeView của Library window — group theo BomType → PartNumber.
    /// Dùng trong FittingTableWindow.
    /// </summary>
    public class CategoryNode : INotifyPropertyChanged
    {
        public string CategoryName { get; set; }

        /// <summary>
        /// Khoá ổn định của Sub Folder (Level 2) = Part ID, fallback Block Name. Dùng để tìm lại node sau
        /// khi cây dựng lại — KHÔNG dùng <see cref="CategoryName"/> vì tên có POS ở đầu, mà POS thay đổi
        /// ngay sau khi dời thứ tự nên khớp theo tên sẽ trượt.
        /// </summary>
        public string Key { get; set; }

        public string CountLabel { get; set; }
        public List<CategoryNode> Children { get; set; } = new List<CategoryNode>();
        public List<CatalogItem> Items { get; set; } = new List<CatalogItem>();

        /// <summary>0 = root ("All Fittings"/"Recently"); 1 = BomType category ("Fitting In
        /// Equipment"/"Fitting In Hull"); 2 = Sub Folder (1 PartNumber duy nhất) — chỉ Level 2 mới cho
        /// phép kéo-thả sắp xếp lại (xem FittingTableWindow.xaml.cs).</summary>
        public int Level { get; set; }

        /// <summary>Node cha — null nếu Level 0/1. Dùng để giới hạn kéo-thả chỉ trong cùng 1 BomType
        /// category (không cho kéo chéo giữa Equipment/Hull).</summary>
        public CategoryNode Parent { get; set; }

        private bool _isExpanded = true;
        /// <summary>
        /// Node đang mở hay đóng. Bind TwoWay với <c>TreeViewItem.IsExpanded</c> (xem FittingTableWindow.xaml)
        /// để user đóng/mở tới đâu thì giữ nguyên tới đó — trước đây style set cứng <c>IsExpanded=True</c>
        /// nên mỗi lần cây dựng lại (sau mọi thao tác ghi) là bung hết trở lại.
        /// </summary>
        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value) return;
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }

        private bool _isMultiSelected;
        /// <summary>true khi node đang nằm trong tập multi-select (Ctrl/Shift-click) — dùng để tô nền
        /// TreeViewItem qua DataTrigger trong XAML (xem FittingTableWindow.xaml).</summary>
        public bool IsMultiSelected
        {
            get => _isMultiSelected;
            set
            {
                if (_isMultiSelected == value) return;
                _isMultiSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMultiSelected)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
