using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ETBTool.Models;
using ETBTool.Utils;

namespace ETBTool.Windows
{
    public partial class CreateSaveWindow : Window
    {
        private readonly List<string> _inventory = Enumerable.Repeat("None", 12).ToList();
        private readonly Border[] _cards = new Border[12];
        private readonly Image[] _images = new Image[12];
        private readonly TextBlock[] _names = new TextBlock[12];
        private readonly string _hostKey;
        private string _levelKey = "Level0";
        private int _selectedSlot = -1;

        public string CreatedName { get; private set; } = "";

        public CreateSaveWindow()
        {
            InitializeComponent();
            _hostKey = UE4NewSave.ResolveHostKey(GamePaths.SavePath);

            // 默认普通难度；顺序：简单 / 普通 / 困难 / 噩梦
            foreach (var label in new[] { "简单", "普通", "困难", "噩梦" })
                DifficultyBox.Items.Add(new ComboBoxItem { Content = label });
            DifficultyBox.SelectedIndex = 1;

            BtnLevel.Content = LevelCatalog.DisplayName(_levelKey);

            if (_hostKey == UE4NewSave.PlaceholderHost)
            {
                HostNote.Text = "未找到历史房主记录：将使用占位房主。进入游戏后若默认物品没有绑定，请在本页创建完成后用“玩家物品”重新设置。";
            }
            else
            {
                string shortKey = _hostKey.Length > 34 ? _hostKey.Substring(0, 14) + "…" + _hostKey.Substring(_hostKey.Length - 10) : _hostKey;
                HostNote.Text = "已自动识别本机房主，无需填写 ID：\n" + shortKey + "\n创建后房主进入游戏会绑定到这个背包与理智值。";
            }

            BuildInventoryCards();
            RefreshCards();
            Loaded += (_, _) => NameBox.Focus();
        }

        private void BuildInventoryCards()
        {
            for (int i = 0; i < 12; i++)
            {
                int index = i;
                var num = new TextBlock { Text = (i + 1).ToString("00"), Width = 24, FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(0xA9, 0xB0, 0xC0)), VerticalAlignment = VerticalAlignment.Center };
                var img = new Image { Width = 32, Height = 32, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center };
                var name = new TextBlock { Text = "空", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xEB, 0xF2)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(num); row.Children.Add(img); row.Children.Add(name);
                var card = new Border
                {
                    Height = 44, Margin = new Thickness(3), Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(7),
                    Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1F, 0x2B)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x34, 0x39, 0x4B)), BorderThickness = new Thickness(1),
                    Child = row, Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = "点击选中这一格"
                };
                card.MouseLeftButtonDown += (_, _) => { _selectedSlot = index; RefreshCards(); };
                Grid.SetRow(card, i / 2); Grid.SetColumn(card, i % 2);
                InventoryGrid.Children.Add(card);
                _cards[i] = card; _images[i] = img; _names[i] = name;
            }
        }

        private void RefreshCards()
        {
            for (int i = 0; i < 12; i++)
            {
                string id = _inventory[i] ?? "None";
                var info = ItemCatalog.Find(id);
                bool empty = string.Equals(id, "None", StringComparison.OrdinalIgnoreCase) || info == null;
                _names[i].Text = empty ? "空" : info!.Name;
                _images[i].Source = null;
                if (!empty)
                {
                    try
                    {
                        if (System.IO.File.Exists(info!.ImagePath))
                        {
                            var bmp = new BitmapImage();
                            bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(info.ImagePath, UriKind.Absolute); bmp.EndInit(); bmp.Freeze();
                            _images[i].Source = bmp;
                        }
                    }
                    catch { }
                }
                bool selected = i == _selectedSlot;
                _cards[i].Background = new SolidColorBrush(selected ? Color.FromRgb(0x2A, 0x3D, 0x66) : Color.FromRgb(0x1C, 0x1F, 0x2B));
                _cards[i].BorderBrush = new SolidColorBrush(selected ? Color.FromRgb(0x5B, 0x8D, 0xEF) : Color.FromRgb(0x34, 0x39, 0x4B));
            }
        }

        private void ChooseLevel_Click(object sender, RoutedEventArgs e)
        {
            var picker = new LevelPickerWindow(_levelKey) { Owner = this };
            if (picker.ShowDialog() == true && !string.IsNullOrEmpty(picker.SelectedLevelKey))
            {
                _levelKey = picker.SelectedLevelKey;
                BtnLevel.Content = LevelCatalog.DisplayName(_levelKey);
            }
        }

        private void SanitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (SanityText != null) SanityText.Text = ((int)Math.Round(e.NewValue)).ToString();
        }

        private void AddItem_Click(object sender, RoutedEventArgs e)
        {
            int target = _selectedSlot;
            bool targetEmpty = target >= 0 && string.Equals(_inventory[target], "None", StringComparison.OrdinalIgnoreCase);
            if (!targetEmpty) target = _inventory.FindIndex(x => string.Equals(x, "None", StringComparison.OrdinalIgnoreCase));
            if (target < 0)
            {
                MessageBox.Show(this, "背包已经满了，请先移除一个物品。", "ETB Tool", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var picker = new ItemPickerWindow { Owner = this };
            if (picker.ShowDialog() != true || string.IsNullOrEmpty(picker.SelectedItemId)) return;
            _inventory[target] = picker.SelectedItemId;
            _selectedSlot = target;
            RefreshCards();
        }

        private void RemoveItem_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedSlot < 0 || _selectedSlot >= 12) return;
            if (string.Equals(_inventory[_selectedSlot], "None", StringComparison.OrdinalIgnoreCase)) return;
            _inventory[_selectedSlot] = "None";
            RefreshCards();
        }

        private void Create_Click(object sender, RoutedEventArgs e)
        {
            string difficulty = DifficultyBox.SelectedIndex switch
            {
                0 => "Easy",
                2 => "Hard",
                3 => "Nightmare",
                _ => "Normal"
            };
            try
            {
                if (!UE4NewSave.Create(GamePaths.SavePath, NameBox.Text, difficulty, _levelKey, _inventory, (float)SanitySlider.Value, out var path, out var error))
                {
                    MessageBox.Show(this, error, "创建存档失败", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                CreatedName = System.IO.Path.GetFileNameWithoutExtension(path);
                DialogResult = true;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "创建存档失败", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
