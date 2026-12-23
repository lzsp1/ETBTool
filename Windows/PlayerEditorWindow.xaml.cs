using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using ETBTool.Models;
using ETBTool.Utils;

namespace ETBTool.Windows
{
    public sealed class PlayerOption
    {
        public PlayerRecord Record { get; set; } = new();
        public string Label { get; set; } = "";
        public string ShortKey { get; set; } = "";
    }

    public sealed class InventorySlot
    {
        public int Index { get; set; }
        public string IndexText => (Index + 1).ToString("00");
        public string ItemId { get; set; } = "";
        public string Name { get; set; } = "";
        public string ImagePath { get; set; } = "";
    }

    public partial class PlayerEditorWindow : Window
    {
        private readonly string _savePath;
        private readonly string _saveName;
        private readonly List<PlayerOption> _players = new();
        private readonly HashSet<string> _dirty = new();
        private PlayerRecord? _current;
        private bool _loading;

        public PlayerEditorWindow(string savePath, string saveName)
        {
            InitializeComponent();
            _savePath = savePath;
            _saveName = saveName;
            TitleText.Text = LanguageManager.IsChinese ? "玩家物品 — " + saveName : "Players — " + saveName;
            SubText.Text = LanguageManager.IsChinese
                ? "编辑玩家背包物品与理智值；修改前请先退出游戏。"
                : "Edit player inventory and sanity. Close the game before editing.";
            BtnAddItem.Content = LanguageManager.IsChinese ? "添加物品…" : "Add item…";
            BtnRemoveItem.Content = LanguageManager.IsChinese ? "移除选中" : "Remove";
            BtnSave.Content = LanguageManager.IsChinese ? "保存玩家数据" : "Save";
            HintText.Text = LanguageManager.IsChinese ? "修改前会自动备份为 .etbtool.bak" : "A .etbtool.bak backup is created automatically";
            Loaded += (_, _) => Init();
        }

        private void Init()
        {
            var records = UE4PlayerData.Read(_savePath, out var error);
            if (records.Count == 0)
            {
                MessageBox.Show(this, error != "" ? error : (LanguageManager.IsChinese ? "这个存档里没有可编辑的玩家数据。" : "No editable player data found."),
                    "ETB Tool", MessageBoxButton.OK, MessageBoxImage.Information);
                DialogResult = false;
                Close();
                return;
            }
            for (int i = 0; i < records.Count; i++)
            {
                var rec = records[i];
                while (rec.Inventory.Count < 12) rec.Inventory.Add("None");
                if (rec.Inventory.Count > 12) rec.Inventory = rec.Inventory.Take(12).ToList();
                string key = rec.Key;
                string shortKey = key.Length > 36 ? key.Substring(0, 16) + "…" + key.Substring(key.Length - 10) : key;
                _players.Add(new PlayerOption
                {
                    Record = rec,
                    Label = (LanguageManager.IsChinese ? "玩家 " : "Player ") + (i + 1),
                    ShortKey = shortKey
                });
            }
            _loading = true;
            PlayerList.ItemsSource = _players;
            PlayerList.SelectedIndex = 0;
            _loading = false;
            LoadCurrentPlayer();
        }

        private void PlayerList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            LoadCurrentPlayer();
        }

        private void LoadCurrentPlayer()
        {
            if (PlayerList.SelectedItem is not PlayerOption opt) return;
            _current = opt.Record;
            _loading = true;
            SanitySlider.Value = Math.Clamp(_current.Sanity, 0f, 100f);
            SanityText.Text = ((int)Math.Round(_current.Sanity)).ToString();
            _loading = false;
            RefreshInventory();
        }

        private void RefreshInventory(int select = -1)
        {
            if (_current == null) return;
            var slots = new List<InventorySlot>();
            for (int i = 0; i < Math.Min(12, _current.Inventory.Count); i++)
            {
                string id = _current.Inventory[i] ?? "None";
                var info = ItemCatalog.Find(id);
                bool empty = string.Equals(id, "None", StringComparison.OrdinalIgnoreCase) || info == null;
                slots.Add(new InventorySlot
                {
                    Index = i,
                    ItemId = empty ? "None" : info!.Id,
                    Name = empty ? "空" : info!.Name,
                    ImagePath = empty ? "" : info!.ImagePath
                });
            }
            InventoryList.ItemsSource = slots;
            if (select >= 0 && select < slots.Count) InventoryList.SelectedIndex = select;
        }

        private void SanitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (SanityText == null) return;
            SanityText.Text = ((int)Math.Round(e.NewValue)).ToString();
            if (_loading || _current == null) return;
            _current.Sanity = (float)e.NewValue;
            _dirty.Add(_current.Key);
        }

        private void AddItem_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            int target = InventoryList.SelectedIndex;
            bool targetEmpty = target >= 0 && target < _current.Inventory.Count && string.Equals(_current.Inventory[target], "None", StringComparison.OrdinalIgnoreCase);
            if (!targetEmpty)
            {
                target = _current.Inventory.FindIndex(x => string.Equals(x, "None", StringComparison.OrdinalIgnoreCase));
            }
            if (target < 0)
            {
                MessageBox.Show(this, LanguageManager.IsChinese ? "背包已经满了，请先移除一个物品。" : "Inventory is full. Remove an item first.",
                    "ETB Tool", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var picker = new ItemPickerWindow { Owner = this };
            if (picker.ShowDialog() != true || string.IsNullOrEmpty(picker.SelectedItemId)) return;
            _current.Inventory[target] = picker.SelectedItemId;
            _dirty.Add(_current.Key);
            RefreshInventory(target);
        }

        private void RemoveItem_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null) return;
            int idx = InventoryList.SelectedIndex;
            if (idx < 0 || idx >= _current.Inventory.Count) return;
            if (string.Equals(_current.Inventory[idx], "None", StringComparison.OrdinalIgnoreCase)) return;
            _current.Inventory[idx] = "None";
            _dirty.Add(_current.Key);
            RefreshInventory(idx);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            if (_players.Count == 0) return;
            try
            {
                // 把当前界面上的理智值同步回记录。
                if (_current != null) _current.Sanity = (float)SanitySlider.Value;
                foreach (var opt in _players)
                {
                    if (!_dirty.Contains(opt.Record.Key)) continue;
                    if (!UE4PlayerData.Save(_savePath, opt.Record.Key, opt.Record.Inventory, opt.Record.Sanity, out var error))
                    {
                        MessageBox.Show(this, (LanguageManager.IsChinese ? "保存失败：" : "Save failed: ") + error,
                            "ETB Tool", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }
                }
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "ETB Tool", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
