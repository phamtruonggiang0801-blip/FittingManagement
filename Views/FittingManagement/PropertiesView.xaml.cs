using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Utilities.FittingManagement;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Tab "Properties" — chọn 1 đối tượng trên bản vẽ và xem toàn bộ properties, Xrecord trên
    /// block, entry NOD, kèm mục ĐỐI CHIẾU 2 nơi lưu.
    ///
    /// Đây là công cụ CHẨN ĐOÁN chính cho tầng lưu trữ mới: chỗ duy nhất nhìn thấy được dữ liệu
    /// fitting đang thực sự nằm gì trên block và có khớp với NOD không.
    /// </summary>
    public partial class PropertiesView : UserControl
    {
        #region Fields

        private const string LOG_PREFIX = "[PropertiesView]";

        /// <summary>
        /// Instance đang sống trong PaletteSet. PaletteManager chỉ tạo DUY NHẤT 1 PropertiesView
        /// nên biến static này an toàn. Dùng để lệnh MCG_GetFittingProperties (chạy ở tầng Command,
        /// không giữ tham chiếu tới View) đẩy kết quả lên palette.
        /// Null nếu palette chưa từng được mở.
        /// </summary>
        private static PropertiesView _current;

        #endregion

        #region Constructor

        public PropertiesView()
        {
            InitializeComponent();
            _current = this;

            // Kết quả Inspect là ảnh chụp của MỘT đối tượng trong MỘT bản vẽ. Đổi bản vẽ mà vẫn
            // để nguyên là đang trưng dữ liệu của bản vẽ khác — nguy hiểm hơn tab Fitting Manager
            // vì đây là công cụ CHẨN ĐOÁN, user tin vào nó để kết luận dữ liệu đúng hay sai.
            FittingDocumentState.ActiveDocumentChanged += OnActiveDocumentChanged;
            Unloaded += OnViewUnloaded;
        }

        private void OnViewUnloaded(object sender, RoutedEventArgs e)
        {
            FittingDocumentState.ActiveDocumentChanged -= OnActiveDocumentChanged;
            Unloaded -= OnViewUnloaded;
        }

        /// <summary>
        /// Đổi bản vẽ ⇒ dọn sạch bảng. KHÔNG giữ lại kết quả theo từng bản vẽ: đối tượng đã chọn
        /// có thể đã bị xoá/sửa trong lúc user đi làm việc khác, mà tab này tồn tại để nói SỰ THẬT
        /// hiện tại — trưng lại ảnh chụp cũ còn tệ hơn là để trống.
        /// </summary>
        private void OnActiveDocumentChanged()
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(OnActiveDocumentChanged);
                return;
            }

            GridProperties.ItemsSource = null;
            TxtStatus.Text = "Drawing changed — pick an object again to inspect it.";
            Debug.WriteLine($"{LOG_PREFIX} Đổi bản vẽ — đã dọn bảng properties.");
        }

        #endregion

        #region Public — nhận kết quả từ Command

        /// <summary>
        /// Đổ kết quả Inspect lên bảng. Gọi được từ bất kỳ thread nào — tự marshal về UI thread.
        /// Không làm gì nếu palette chưa mở (View chưa tồn tại).
        /// </summary>
        public static void PushResult(List<PropertyEntry> rows)
        {
            PropertiesView view = _current;
            if (view == null)
            {
                Debug.WriteLine($"{LOG_PREFIX} Palette chưa mở — bỏ qua PushResult.");
                return;
            }

            if (!view.Dispatcher.CheckAccess())
            {
                view.Dispatcher.Invoke(() => view.ShowRows(rows));
                return;
            }
            view.ShowRows(rows);
        }

        #endregion

        #region Private

        private void ShowRows(List<PropertyEntry> rows)
        {
            rows = rows ?? new List<PropertyEntry>();

            // Gom nhóm theo Section — tên section đã có tiền tố số nên thứ tự hiển thị đúng
            // mà không cần custom sort.
            var view = new ListCollectionView(rows);
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(PropertyEntry.Section)));
            GridProperties.ItemsSource = view;

            int warnings = rows.FindAll(r => r.IsWarning).Count;
            TxtStatus.Text = warnings > 0
                ? $"{rows.Count} properties — {warnings} WARNING(S), see the RECONCILIATION section."
                : $"{rows.Count} properties. Everything looks normal.";
        }

        private void BtnSelectObject_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var doc = AcadApp.DocumentManager.MdiActiveDocument;
                if (doc == null)
                {
                    TxtStatus.Text = "No drawing is open.";
                    return;
                }

                // Trả focus về bản vẽ TRƯỚC khi pick — bắt buộc khi hành động tiếp theo cần
                // tương tác với bản vẽ (CLAUDE.md §9).
                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();

                // Chạy qua command thay vì gọi thẳng ed.GetEntity: pick từ event handler của WPF
                // nằm ngoài command context của AutoCAD, dễ vướng document lock. SendStringToExecute
                // đưa việc pick về đúng ngữ cảnh lệnh — đồng thời tái dùng đúng lệnh mà spec yêu cầu.
                doc.SendStringToExecute("MCG_GetFittingProperties ", true, false, true);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"{LOG_PREFIX} LỖI: {ex.Message}");
                MessageBox.Show(FittingErrorText.Describe(ex), "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion
    }
}
