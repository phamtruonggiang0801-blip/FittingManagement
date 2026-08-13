using System.Globalization;
using System.Windows;
using System.Windows.Input;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Hỏi số Position bắt đầu cho nhóm fitting đang chọn (menu chuột phải trên grid Fitting Manager).
    ///
    /// Trả về NGUYÊN CHUỖI user gõ chứ không phải int — khác với
    /// <see cref="AutoAssignStartDialog"/>. Số chữ số chính là thông tin: "005" ⇒ 005,006,007
    /// còn "01" ⇒ 01,02,03. Ép về int là mất cách zero-pad mà user đã chọn.
    /// </summary>
    public partial class SetPositionDialog : Window
    {
        /// <summary>Chuỗi Position bắt đầu — chỉ hợp lệ khi DialogResult == true.</summary>
        public string StartPosition { get; private set; }

        /// <param name="fittingCount">Số fitting đang chọn — hiển thị để user biết sẽ ảnh hưởng mấy dòng.</param>
        /// <param name="suggested">Giá trị điền sẵn, thường là Position hiện tại của dòng đầu.</param>
        public SetPositionDialog(int fittingCount, string suggested)
        {
            InitializeComponent();

            TxtHeader.Text = $"Assign Position to {fittingCount} selected fitting(s)";
            TxtStartPosition.Text = string.IsNullOrWhiteSpace(suggested) ? "001" : suggested.Trim();

            Loaded += (s, e) =>
            {
                TxtStartPosition.Focus();
                TxtStartPosition.SelectAll();
            };
        }

        private void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            string text = TxtStartPosition.Text.Trim();

            // Chặn ngay tại đây thay vì để service báo lỗi sau — user còn đang nhìn ô nhập,
            // sửa lại tại chỗ dễ hơn nhiều so với đọc thông báo lỗi ở status bar.
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) || value < 0)
            {
                MessageBox.Show("Position must be a non-negative whole number, e.g. 001 or 12.",
                    "Invalid value", MessageBoxButton.OK, MessageBoxImage.Information);
                TxtStartPosition.SelectAll();
                TxtStartPosition.Focus();
                return;
            }

            StartPosition = text;
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }

        private void TxtStartPosition_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnOk_Click(sender, e);
        }
    }
}
