using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MCG_FittingManagement.Views.FittingManagement
{
    /// <summary>
    /// Hộp thoại nhỏ nhập số lượng cho 1 ô trên grid BOM.
    ///
    /// Vì sao không sửa thẳng trên DataGrid: cột Detail của Hull BOM có dấu chấm trong tên ("Det. 1") nên
    /// phải bind kiểu indexer "[Det. 1]"; khi DataGrid commit ô kiểu này, BindingGroup của dòng ném
    /// NullReferenceException — exception trong event handler WPF làm AutoCAD tắt luôn. Nhập qua hộp thoại
    /// rồi tự ghi vào DataTable thì không đụng tới edit transaction của DataGrid.
    ///
    /// Dựng bằng code (không XAML) cho gọn — cửa sổ chỉ có 1 ô nhập.
    /// </summary>
    public class QtyInputWindow : Window
    {
        private readonly TextBox _input;

        /// <summary>Số lượng user nhập (chỉ hợp lệ khi DialogResult == true).</summary>
        public int Quantity { get; private set; }

        /// <param name="caption">Mô tả ô đang sửa, vd "CAS-0057372 — Det. 5".</param>
        /// <param name="currentQty">Giá trị hiện tại để điền sẵn.</param>
        public QtyInputWindow(string caption, int currentQty)
        {
            Title = "Edit Quantity";
            Width = 340;
            SizeToContent = SizeToContentMode();
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
            Background = System.Windows.Media.Brushes.WhiteSmoke;
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI");
            FontSize = 13;

            var root = new StackPanel { Margin = new Thickness(16) };

            root.Children.Add(new TextBlock
            {
                Text = caption,
                TextWrapping = TextWrapping.Wrap,
                Foreground = System.Windows.Media.Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 10)
            });

            _input = new TextBox
            {
                Text = currentQty.ToString(),
                Height = 28,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 0, 6, 0)
            };
            _input.SelectAll();
            _input.PreviewTextInput += (s, e) => e.Handled = !IsAllDigits(e.Text);
            _input.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) Accept();
                else if (e.Key == Key.Escape) { DialogResult = false; Close(); }
            };
            root.Children.Add(_input);

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 14, 0, 0)
            };

            var ok = new Button { Content = "OK", Width = 80, Height = 28, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
            ok.Click += (s, e) => Accept();
            buttons.Children.Add(ok);

            var cancel = new Button { Content = "Cancel", Width = 80, Height = 28, IsCancel = true };
            cancel.Click += (s, e) => { DialogResult = false; Close(); };
            buttons.Children.Add(cancel);

            root.Children.Add(buttons);
            Content = root;

            Loaded += (s, e) => { _input.Focus(); _input.SelectAll(); };
        }

        private static SizeToContent SizeToContentMode()
        {
            return SizeToContent.Height;
        }

        private static bool IsAllDigits(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (char c in text) if (!char.IsDigit(c)) return false;
            return true;
        }

        private void Accept()
        {
            string text = (_input.Text ?? "").Trim();
            if (text.Length == 0) text = "0";   // để trống = 0

            int qty;
            if (!int.TryParse(text, out qty) || qty < 0)
            {
                MessageBox.Show("Enter a whole number (0 or greater).", "Edit Quantity",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                _input.Focus();
                _input.SelectAll();
                return;
            }

            Quantity = qty;
            DialogResult = true;
            Close();
        }
    }
}
