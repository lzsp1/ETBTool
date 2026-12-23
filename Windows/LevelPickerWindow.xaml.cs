using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ETBTool.Models;

namespace ETBTool.Windows
{
    public partial class LevelPickerWindow : Window
    {
        private readonly string _currentKey;
        private readonly string _savePath;
        private bool _ready;
        public string SelectedLevelKey { get; private set; } = "";
        public bool HubUnlocked { get; private set; }

        public LevelPickerWindow(string currentKey, string savePath = "")
        {
            InitializeComponent();
            _currentKey = currentKey ?? "";
            _savePath = savePath ?? "";
            BtnUnlockHub.Visibility = string.IsNullOrWhiteSpace(_savePath) ? Visibility.Collapsed : Visibility.Visible;
            Loaded += (_, _) =>
            {
                _ready = true;
                ApplyFilter("");
                var info = LevelCatalog.Find(_currentKey);
                if (info != null)
                {
                    LevelList.SelectedItem = info;
                    LevelList.ScrollIntoView(info);
                }
                SelectionHint.Text = info != null
                    ? "当前关卡：" + info.DisplayName
                    : "当前存档没有可识别的关卡字段";
            };
        }

        private void ApplyFilter(string query)
        {
            var list = string.IsNullOrWhiteSpace(query)
                ? LevelCatalog.All
                : LevelCatalog.All.Where(x => x.SearchText.Contains(query.Trim().ToLowerInvariant())).ToList();
            LevelList.ItemsSource = list;
            var selected = list.FirstOrDefault(x => string.Equals(x.Key, _currentKey, StringComparison.OrdinalIgnoreCase));
            if (selected != null) LevelList.SelectedItem = selected;
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            var info = LevelList.SelectedItem as LevelInfo;
            BtnConfirm.IsEnabled = info != null;
            if (info != null) SelectionHint.Text = "将设为：" + info.DisplayName;
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_ready) return;
            ApplyFilter(SearchBox.Text);
        }

        private void LevelList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateSelection();

        private void LevelList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (LevelList.SelectedItem is LevelInfo) Confirm();
        }

        private void UnlockHub_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_savePath)) return;
            var msg = "解锁这个存档的全部枢纽门？\n\n会把所有关卡标记为已完成并解锁枢纽门，缺失的枢纽关卡记录也会补齐。\n\n请先退出游戏；修改前会自动备份为 .etbtool.bak。";
            if (ThemedDialog.Show(this, msg, "解锁全部枢纽门", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            if (!ETBTool.Utils.UE4SaveWriter.UnlockAllHubDoors(_savePath, out var error))
            {
                MessageBox.Show(this, "解锁失败：" + error, "ETBTool", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            HubUnlocked = true;
            ETBTool.Utils.Toast.Show("已解锁全部枢纽门", ETBTool.Utils.ToastType.Success);
        }

        private void Confirm_Click(object sender, RoutedEventArgs e) => Confirm();

        private void Confirm()
        {
            if (LevelList.SelectedItem is not LevelInfo info) return;
            SelectedLevelKey = info.Key;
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
