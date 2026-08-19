using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Newtonsoft.Json;
using MCG_FittingManagement.Models.FittingManagement;
using MCG_FittingManagement.Services.FittingManagement;

namespace MCG_FittingManagement.Views.FittingManagement
{
    public partial class AccessoryManagerWindow : Window
    {
        private readonly IMasterLibraryService _masterService;
        private CatalogItem _parentItem;
        private List<CatalogItem> _fullCatalog;
        private ObservableCollection<AccessoryItem> _localAccessories;

        public class ComboItem
        {
            public string PartNumber { get; set; }
            public string DisplayLabel { get; set; }
        }

        public AccessoryManagerWindow(IMasterLibraryService masterService, CatalogItem parentItem)
        {
            InitializeComponent();
            _masterService = masterService;
            _parentItem = parentItem;

            if (_parentItem.Accessories == null) _parentItem.Accessories = new List<AccessoryItem>();
            LoadMasterCatalog();

            // 1 fitting = NHIỀU CatalogItem (mỗi hình chiếu 1 item, cùng Part ID). Trước đây accessory chỉ
            // ghi vào ĐÚNG item được chọn trên grid, nên mở lại từ view khác là thấy trống / thấy danh sách
            // cũ chưa xoá. Đọc gộp từ CẢ fitting: item nào có accessory thì lấy của item đó.
            var existing = _parentItem.Accessories.Count > 0
                ? _parentItem.Accessories
                : (SiblingItems().FirstOrDefault(s => s.Accessories != null && s.Accessories.Count > 0)?.Accessories
                   ?? new List<AccessoryItem>());

            _localAccessories = new ObservableCollection<AccessoryItem>(existing);
            GridAccessories.ItemsSource = _localAccessories;

            TxtParentName.Text = $"[{_parentItem.PartNumber}] - {_parentItem.Description}";
        }

        /// <summary>Các CatalogItem CÙNG fitting (cùng Part ID) — tức các hình chiếu khác của nó.</summary>
        private List<CatalogItem> SiblingItems()
        {
            if (_fullCatalog == null || string.IsNullOrWhiteSpace(_parentItem.PartNumber))
                return new List<CatalogItem>();

            return _fullCatalog
                .Where(c => string.Equals(c.PartNumber, _parentItem.PartNumber, StringComparison.OrdinalIgnoreCase))
                .Where(c => !string.Equals(c.BlockName, _parentItem.BlockName, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        private void LoadMasterCatalog()
        {
            _fullCatalog = _masterService.GetMasterCatalogItems();
            var distinctCatalog = _fullCatalog
                .Where(x => x.PartNumber != _parentItem.PartNumber && !string.IsNullOrEmpty(x.PartNumber))
                .GroupBy(x => x.PartNumber).Select(g => g.First()).ToList();

            var comboList = new List<ComboItem>();
            foreach (var item in distinctCatalog)
            {
                string desc = string.IsNullOrEmpty(item.Description) ? item.Title : item.Description;
                comboList.Add(new ComboItem { PartNumber = item.PartNumber, DisplayLabel = $"[{item.PartNumber}] - {desc}" });
            }
            CboAccessories.ItemsSource = comboList.OrderBy(x => x.PartNumber).ToList();
        }

        private void CboAccessories_KeyUp(object sender, KeyEventArgs e)
        {
            var cmb = sender as ComboBox;
            if (cmb == null || cmb.ItemsSource == null) return;
            if (e.Key == Key.Up || e.Key == Key.Down || e.Key == Key.Enter || e.Key == Key.Escape) return;

            string searchText = cmb.Text;
            var view = CollectionViewSource.GetDefaultView(cmb.ItemsSource);
            
            if (string.IsNullOrEmpty(searchText)) view.Filter = null;
            else
            {
                view.Filter = item => ((ComboItem)item).DisplayLabel.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0;
                cmb.IsDropDownOpen = true; 
            }
        }

        private void BtnCreateNew_Click(object sender, RoutedEventArgs e)
        {
            NewAccessoryWindow newAccWin = new NewAccessoryWindow(_masterService) { Owner = this };
            if (newAccWin.ShowDialog() == true)
            {
                LoadMasterCatalog();
                CboAccessories.SelectedValue = newAccWin.CreatedPartId;
            }
        }

        private void BtnAdd_Click(object sender, RoutedEventArgs e)
        {
            string selectedPartId = (CboAccessories.SelectedValue != null) ? CboAccessories.SelectedValue.ToString() : "";
            if (string.IsNullOrEmpty(selectedPartId) && !string.IsNullOrWhiteSpace(CboAccessories.Text))
            {
                var match = System.Text.RegularExpressions.Regex.Match(CboAccessories.Text, @"\[(.*?)\]");
                selectedPartId = match.Success ? match.Groups[1].Value : CboAccessories.Text.Trim();
            }

            if (string.IsNullOrEmpty(selectedPartId) || !int.TryParse(TxtQty.Text, out int qty) || qty <= 0) return;

            var existingAcc = _localAccessories.FirstOrDefault(a => a.PartId.Equals(selectedPartId, StringComparison.OrdinalIgnoreCase));
            if (existingAcc != null) { existingAcc.Quantity += qty; GridAccessories.Items.Refresh(); }
            else _localAccessories.Add(new AccessoryItem { PartId = selectedPartId, Quantity = qty });

            TxtQty.Text = "1"; 
        }

        private void BtnRemove_Click(object sender, RoutedEventArgs e)
        {
            var selectedItems = GridAccessories.SelectedItems.Cast<AccessoryItem>().ToList();
            foreach (var item in selectedItems) _localAccessories.Remove(item);
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var list = _localAccessories.ToList();
            _parentItem.Accessories = list;

            // Ghi cho MỌI hình chiếu của fitting, không riêng view đang mở — nếu không thì xoá/thêm ở view
            // này mà view kia vẫn giữ dữ liệu cũ, và BOM đếm accessory theo view nào khớp block trước.
            var siblings = SiblingItems();
            foreach (var s in siblings)
                s.Accessories = list.Select(a => new AccessoryItem { PartId = a.PartId, Quantity = a.Quantity }).ToList();

            try
            {
                var toSave = new List<CatalogItem> { _parentItem };
                toSave.AddRange(siblings);
                _masterService.MergeIntoMaster(toSave);
                this.DialogResult = true; this.Close();
            }
            catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error); }
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false; this.Close();
        }
    }
}