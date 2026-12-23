using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ETBTool.Injector;
using ETBTool.Utils;
using Microsoft.Win32;

namespace ETBTool.Views;

public partial class DllInjectorPage : Page
{
    private readonly ObservableCollection<DllEntry> _entries = new();
    private bool _busy;

    public DllInjectorPage()
    {
        InitializeComponent();
        DllList.ItemsSource = _entries;
        foreach (var entry in InjectorStore.Load()) _entries.Add(entry);
        LanguageManager.LanguageChanged += RefreshText;
        Unloaded += (_, _) => LanguageManager.LanguageChanged -= RefreshText;
        RefreshText();
    }

    private void RefreshText()
    {
        bool zh = LanguageManager.IsChinese;
        TitleText.Text = zh ? LanguageManager.IsChinese ? "DLL 注入" : "DLL Injector" : "DLL Injector";
        SubtitleText.Text = zh
            ? "将 DLL 拖入下方区域，选择一项后自动启动 Steam / 游戏并注入。修改器类 DLL 通常需要以管理员身份运行本工具。"
            : "Drag a DLL into the area below, select it, then ETBTool will start Steam / the game and inject automatically. Injector DLLs usually require running ETBTool as administrator.";
        DropTitle.Text = zh ? "把 DLL 文件拖到这里" : "Drop DLL files here";
        DropHint.Text = zh ? "支持一次拖入多个 .dll 文件" : "Multiple .dll files are supported";
        BtnAdd.Content = zh ? "添加 DLL..." : "Add DLL...";
        BtnRemove.Content = zh ? "移除选中" : "Remove selected";
        BtnInject.Content = zh ? "确认注入" : "Inject";
        if (!_busy) StatusText.Text = zh ? "就绪" : "Ready";
    }

    private void DropZone_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void DropZone_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            AddFiles(files);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "DLL 文件|*.dll",
            Multiselect = true,
            Title = "选择要注入的 DLL"
        };
        if (dialog.ShowDialog() == true) AddFiles(dialog.FileNames);
    }

    private void AddFiles(IEnumerable<string> files)
    {
        foreach (var file in files)
        {
            if (!file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
            if (!File.Exists(file)) continue;
            if (_entries.Any(e => string.Equals(e.Path, file, StringComparison.OrdinalIgnoreCase))) continue;
            _entries.Add(new DllEntry { Path = file });
        }
        InjectorStore.Save(_entries);
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (DllList.SelectedItem is DllEntry entry)
        {
            _entries.Remove(entry);
            InjectorStore.Save(_entries);
        }
    }

    private async void Inject_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var selected = DllList.SelectedItems.Cast<DllEntry>().ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show(Window.GetWindow(this),
                LanguageManager.IsChinese ? "请先在列表中选择一个或多个 DLL" : "Select one or more DLLs from the list first",
                LanguageManager.IsChinese ? "DLL 注入" : "DLL Injector",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _busy = true;
        DllList.IsEnabled = false;
        InjectProgress.Value = 0;
        var errors = new List<string>();
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                var entry = selected[i];
                entry.Progress = 0;
                entry.Status = LanguageManager.IsChinese ? "等待注入..." : "Waiting...";
                if (!File.Exists(entry.Path))
                {
                    entry.Status = LanguageManager.IsChinese ? "文件不存在" : "File not found";
                    errors.Add(entry.Path + ": " + entry.Status);
                    continue;
                }
                int index = i;
                IProgress<(string Text, double Value)> progress = new Progress<(string Text, double Value)>(p =>
                {
                    entry.Status = p.Text;
                    entry.Progress = p.Value;
                    InjectProgress.Value = (index + p.Value / 100.0) / selected.Count * 100;
                });
                try
                {
                    await DllInjector.EnsureGameAndInjectAsync(entry.Path,
                        (text, value) => progress.Report((text, value)));
                    entry.Status = LanguageManager.IsChinese ? "注入成功" : "Injected";
                    entry.Progress = 100;
                }
                catch (Exception ex)
                {
                    entry.Status = (LanguageManager.IsChinese ? "失败：" : "Failed: ") + ex.Message;
                    errors.Add(Path.GetFileName(entry.Path) + ": " + ex.Message);
                }
            }
            InjectProgress.Value = 100;
            StatusText.Text = errors.Count == 0
                ? (LanguageManager.IsChinese ? $"已完成 {selected.Count} 个 DLL 的注入" : $"Injected {selected.Count} DLL(s)")
                : (LanguageManager.IsChinese ? $"完成，{errors.Count} 个失败" : $"Finished with {errors.Count} failure(s)");
            if (errors.Count > 0)
                MessageBox.Show(Window.GetWindow(this), string.Join("\n", errors),
                    LanguageManager.IsChinese ? "部分 DLL 注入失败" : "Some DLLs failed",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            DllList.IsEnabled = true;
        }
    }
}
