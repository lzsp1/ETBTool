using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ETBTool.Models;
using ETBTool.Utils;
using ETBTool.Windows;

namespace ETBTool.Views
{
    public class SaveItem
    {
        public string Difficulty { get; set; } = "";
        public string DiffColor { get; set; } = "#888888";
        public string SaveName { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string Size { get; set; } = "";
        public string Modified { get; set; } = "";
        public string FilePath { get; set; } = "";
        public string SlotKey { get; set; } = "";  // MAINSAVE 中的槽位键
        public string CurrentLevelKey { get; set; } = "";
        public string LevelDisplay { get; set; } = "";
    }

    public partial class SaveManagerPage : Page
    {
        private SaveItem[] _items = Array.Empty<SaveItem>();
        private UE4SaveReader? _mainSave;
        private static readonly string[] SaveExts = { ".sav", ".sav1", ".sav2", ".sav3" };
        private const string MainSaveName = "MAINSAVE.sav";

        private (string tag, string cn, string en, string color)[] Diffs => new[]
        {
            ("Easy","简单",LanguageManager.DiffEasy,"#2ECC71"),
            ("Normal","普通",LanguageManager.DiffNormal,"#3498DB"),
            ("Hard","困难",LanguageManager.DiffHard,"#E67E22"),
            ("Nightmare","噩梦",LanguageManager.DiffNight,"#E74C3C"),
            ("Practice","练习",LanguageManager.DiffPractice,"#9B59B6"),
            ("Tutorial","教程",LanguageManager.DiffTutorial,"#1ABC9C"),
        };

        public SaveManagerPage()
        {
            InitializeComponent();
            LanguageManager.LanguageChanged += RefreshText;
            SavePathBox.Text = GamePaths.SavePath;
            LoadFiles();
            RefreshText();
        }

        private void RefreshText()
        {
            PageTitle.Text = LanguageManager.SaveTitle;
            PageSub.Text = LanguageManager.SaveSub;
            LblPath.Text = LanguageManager.SavePath;
            LblList.Text = LanguageManager.SaveList;
            BtnOpen.Content = LanguageManager.BtnOpen;
            BtnCopy.Content = LanguageManager.BtnCopy;
            HDiff.Text = LanguageManager.ColDiff;
            HName.Text = LanguageManager.ColSaveName;
            HLevel.Text = LanguageManager.IsChinese ? "当前关卡" : "Current level";
            HSize.Text = LanguageManager.ColSize;
            HMod.Text = LanguageManager.ColModified;
            BtnCreate.Content = LanguageManager.IsChinese ? "创建存档" : "Create save";
            BtnRefresh.Content = LanguageManager.BtnRefresh;
            BtnLevel.Content = LanguageManager.IsChinese ? "设置关卡" : "Set level";
            BtnPlayers.Content = LanguageManager.IsChinese ? "玩家物品" : "Players";
            BtnDel.Content = LanguageManager.BtnDelete;
            BtnClear.Content = LanguageManager.BtnClearAll;
        }

        /// <summary>
        /// 从文件名解析难度和存档名
        /// </summary>
        private (string name, string diff, string color) ParseSaveFile(string fileName)
        {
            string raw = Path.GetFileNameWithoutExtension(fileName);
            if (!raw.StartsWith("MULTIPLAYER_", StringComparison.OrdinalIgnoreCase))
                return ("", "", "");
            foreach (var (tag, cn, en, color) in Diffs)
            {
                var suffix = "_" + tag;
                if (raw.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    var saveName = raw.Substring("MULTIPLAYER_".Length,
                        raw.Length - "MULTIPLAYER_".Length - suffix.Length);
                    return (saveName, LanguageManager.IsChinese ? cn : en, color);
                }
            }
            var name = raw.Substring("MULTIPLAYER_".Length);
            return (name, "?", "#888888");
        }

        private void LoadFiles()
        {
            FileListBox.Items.Clear();
            _items = Array.Empty<SaveItem>();
            _mainSave = null;
            EmptyState.Text = LanguageManager.IsChinese ? "没有存档文件" : "No save files";
            EmptyState.Visibility = Visibility.Visible;

            try
            {
                if (!Directory.Exists(GamePaths.SavePath))
                {
                    _items = Array.Empty<SaveItem>();
                    return;
                }

                // 读取 MAINSAVE.sav
                var mainSavePath = Path.Combine(GamePaths.SavePath, MainSaveName);
                if (File.Exists(mainSavePath))
                {
                    _mainSave = new UE4SaveReader();
                    if (!_mainSave.Load(mainSavePath))
                    {
                        Logger.Log("MAINSAVE.sav 解析失败，使用文件名模式显示");
                        _mainSave = null;
                    }
                    else
                    {
                        Logger.Log($"MAINSAVE.sav 已加载，{_mainSave.Entries.Count} 个条目");
                    }
                }

                // 扫描 .sav 文件
                var saveFiles = Directory.GetFiles(GamePaths.SavePath)
                    .Where(f => SaveExts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .Where(f => !Path.GetFileName(f).Equals(MainSaveName, StringComparison.OrdinalIgnoreCase))
                    .ToArray();

                var items = new List<SaveItem>();

                foreach (var f in saveFiles)
                {
                    var fi = new FileInfo(f);
                    var (parsedName, diff, color) = ParseSaveFile(fi.Name);

                    // 尝试从 MAINSAVE 获取显示名
                    string displayName = parsedName;
                    string slotKey = "";

                    if (_mainSave != null)
                    {
                        var entry = _mainSave.FindBySlotName(fi.Name);
                        if (entry != null)
                        {
                            if (!string.IsNullOrWhiteSpace(entry.DisplayName))
                                displayName = entry.DisplayName;
                            slotKey = entry.SlotFileName;
                        }
                    }

                    // Settings and Mod saves are not user save slots.
                    if (string.IsNullOrEmpty(parsedName)) continue;

                    // 读取存档里的 CurrentLevel；读取失败只影响关卡展示，不影响存档列表。
                    string currentLevel = "";
                    try
                    {
                        var saveReader = new UE4SaveReader();
                        if (saveReader.Load(f)) currentLevel = saveReader.CurrentLevelKey;
                    }
                    catch (Exception ex) { Logger.Log($"[SaveManager] 读取关卡失败 {fi.Name}: {ex.Message}"); }

                    items.Add(new SaveItem
                    {
                        Difficulty = diff,
                        DiffColor = color,
                        SaveName = parsedName,
                        DisplayName = displayName,
                        Size = $"{fi.Length / 1024.0:F1} KB",
                        Modified = fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"),
                        FilePath = f,
                        SlotKey = slotKey,
                        CurrentLevelKey = currentLevel,
                        LevelDisplay = LevelCatalog.DisplayName(currentLevel)
                    });
                }

                _items = items.OrderByDescending(x => x.Modified).ToArray();
                foreach (var item in _items) FileListBox.Items.Add(item);

                EmptyState.Visibility = _items.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                Logger.Log(LanguageManager.MsgSaveLoaded(_items.Length));
            }
            catch (Exception ex)
            {
                EmptyState.Text = LanguageManager.IsChinese ? "无法读取存档目录，请检查路径与访问权限" : "Cannot read save folder. Check its path and permissions.";
                EmptyState.Visibility = Visibility.Visible;
                Logger.Log(ex.Message);
            }
        }

        private SaveItem[] GetSelectedItems()
        {
            var r = new List<SaveItem>();
            foreach (var o in FileListBox.SelectedItems)
                if (o is SaveItem si) r.Add(si);
            return r.ToArray();
        }

        private void OpenFolder(object s, RoutedEventArgs e)
        {
            ExternalLauncher.OpenFolder(GamePaths.SavePath);
        }

        private void CopyPath(object s, RoutedEventArgs e)
        {
            bool ok = Logger.SafeSetClipboard(GamePaths.SavePath);
            Toast.Show(ok ? LanguageManager.MsgCopied : LanguageManager.MsgCopyFail,
                ok ? ToastType.Success : ToastType.Error);
        }

        private void Refresh(object s, RoutedEventArgs e)
        {
            LoadFiles();
            Toast.Show(LanguageManager.MsgRefreshed, ToastType.Info);
        }

        private void Create(object s, RoutedEventArgs e)
        {
            var win = new CreateSaveWindow { Owner = Window.GetWindow(this) };
            if (win.ShowDialog() == true)
            {
                LoadFiles();
                Toast.Show(LanguageManager.IsChinese ? "已创建存档：" + win.CreatedName : "Save created: " + win.CreatedName, ToastType.Success);
            }
        }

        private void Players_Click(object s, RoutedEventArgs e)
        {
            var sel = GetSelectedItems();
            if (sel.Length != 1)
            {
                Toast.Show(LanguageManager.IsChinese ? "请先选择一个存档" : "Select one save first", ToastType.Info);
                return;
            }
            var win = new PlayerEditorWindow(sel[0].FilePath, sel[0].DisplayName) { Owner = Window.GetWindow(this) };
            if (win.ShowDialog() == true) LoadFiles();
        }

        private void SetLevel(object s, RoutedEventArgs e)
        {
            var sel = GetSelectedItems();
            if (sel.Length != 1)
            {
                Toast.Show(LanguageManager.IsChinese ? "请先选择一个存档" : "Select one save first", ToastType.Info);
                return;
            }
            var item = sel[0];
            var picker = new LevelPickerWindow(item.CurrentLevelKey, item.FilePath) { Owner = Window.GetWindow(this) };
            var pickerResult = picker.ShowDialog();
            if (picker.HubUnlocked) LoadFiles();
            if (pickerResult != true || string.IsNullOrEmpty(picker.SelectedLevelKey)) return;
            if (string.Equals(picker.SelectedLevelKey, item.CurrentLevelKey, StringComparison.OrdinalIgnoreCase))
            {
                Toast.Show(LanguageManager.IsChinese ? "当前已经是这一关" : "Already on this level", ToastType.Info);
                return;
            }
            var newName = LevelCatalog.DisplayName(picker.SelectedLevelKey);
            var msg = LanguageManager.IsChinese
                ? $"把存档“{item.DisplayName}”的当前关卡设置为：\n\n{newName}\n\n请先退出游戏再继续。修改前会自动备份 MAINSAVE/存档。确定吗？"
                : $"Set the current level of \"{item.DisplayName}\" to:\n\n{newName}\n\nClose the game first. A backup will be created. Continue?";
            if (ThemedDialog.Show(Window.GetWindow(this), msg, LanguageManager.BtnConfirm, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                if (!UE4SaveWriter.SetCurrentLevel(item.FilePath, picker.SelectedLevelKey, out var err))
                {
                    Toast.Show((LanguageManager.IsChinese ? "修改失败：" : "Failed: ") + err, ToastType.Error);
                    return;
                }
                LoadFiles();
                Toast.Show(LanguageManager.IsChinese ? $"已设置为：{newName}" : $"Level set: {newName}", ToastType.Success);
            }
            catch (Exception ex) { Toast.Show(ex.Message, ToastType.Error); }
        }

        private void Delete(object s, RoutedEventArgs e)
        {
            var sel = GetSelectedItems();
            if (sel.Length == 0) return;
            if (ThemedDialog.Show(Window.GetWindow(this),
                LanguageManager.MsgConfirmDelete(sel.Length),
                LanguageManager.BtnConfirm, MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                // 删除物理文件
                foreach (var item in sel)
                {
                    if (!string.IsNullOrEmpty(item.FilePath) && File.Exists(item.FilePath))
                        File.Delete(item.FilePath);
                }

                // 同步删除 MAINSAVE 里的存档显示名索引，避免游戏仍认为同名存档存在。
                var cleaned = UE4SaveWriter.RemoveStaleDisplayNames(GamePaths.SavePath, out var cleanupError);
                LoadFiles();
                Toast.Show(LanguageManager.MsgSaveDeleted(sel.Length) + (cleaned < 0 ? "（名称索引清理失败：" + cleanupError + "）" : ""),
                    cleaned < 0 ? ToastType.Error : ToastType.Success);
            }
            catch (Exception ex) { Toast.Show(ex.Message, ToastType.Error); }
        }

        private void ClearAll(object s, RoutedEventArgs e)
        {
            if (ThemedDialog.Show(Window.GetWindow(this),
                LanguageManager.MsgConfirmClear, LanguageManager.BtnConfirm,
                MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
            try
            {
                // 只删除 MULTIPLAYER_ 开头的存档文件
                foreach (var f in Directory.GetFiles(GamePaths.SavePath)
                    .Where(f => SaveExts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .Where(f => Path.GetFileNameWithoutExtension(f)
                        .StartsWith("MULTIPLAYER_", StringComparison.OrdinalIgnoreCase)))
                {
                    File.Delete(f);
                }


                var cleaned = UE4SaveWriter.RemoveStaleDisplayNames(GamePaths.SavePath, out var cleanupError);
                LoadFiles();
                Toast.Show(LanguageManager.MsgCleared + (cleaned < 0 ? "（名称索引清理失败：" + cleanupError + "）" : ""),
                    cleaned < 0 ? ToastType.Error : ToastType.Success);
            }
            catch (Exception ex) { Toast.Show(ex.Message, ToastType.Error); }
        }
    }
}