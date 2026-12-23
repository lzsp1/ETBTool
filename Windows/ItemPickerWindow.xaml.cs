using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ETBTool.Models;

namespace ETBTool.Windows
{
    public partial class ItemPickerWindow : Window
    {
        private readonly string _currentId;
        private bool _ready;
        public string SelectedItemId { get; private set; } = "";

        public ItemPickerWindow(string currentId = "")
        {
            InitializeComponent();
            _currentId = currentId ?? "";
            Loaded += (_, _) =>
            {
                _ready = true;
                ApplyFilter("");
                var info = ItemCatalog.Find(_currentId);
                if (info != null) { ItemList.SelectedItem = info; ItemList.ScrollIntoView(info); }
                UpdateSelection();
            };
        }

        private void ApplyFilter(string query)
        {
            var list = string.IsNullOrWhiteSpace(query)
                ? ItemCatalog.All
                : ItemCatalog.All.Where(x => x.SearchText.Contains(query.Trim().ToLowerInvariant())).ToList();
            ItemList.ItemsSource = list;
            var sel = list.FirstOrDefault(x => string.Equals(x.Id, _currentId, StringComparison.OrdinalIgnoreCase));
            if (sel != null) ItemList.SelectedItem = sel;
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            var info = ItemList.SelectedItem as ItemInfo;
            BtnConfirm.IsEnabled = info != null;
            SelectionHint.Text = info != null ? "将加入：" + info.Name : "";
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_ready) ApplyFilter(SearchBox.Text);
        }

        private void ItemList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelection();

        private void ItemList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (ItemList.SelectedItem is ItemInfo) Confirm();
        }

        private void Confirm_Click(object sender, RoutedEventArgs e) => Confirm();

        private void Confirm()
        {
            if (ItemList.SelectedItem is not ItemInfo info) return;
            SelectedItemId = info.Id;
            DialogResult = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
