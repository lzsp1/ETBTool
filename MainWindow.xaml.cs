using System;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using ETBTool.Models;
using ETBTool.Services;
using ETBTool.Themes;
using ETBTool.Utils;
using ETBTool.Views;
using ETBTool.Windows;

namespace ETBTool
{
    public partial class MainWindow : Window
    {
        public static readonly DependencyProperty IsNavigationExpandedProperty =
            DependencyProperty.Register(nameof(IsNavigationExpanded), typeof(bool), typeof(MainWindow), new PropertyMetadata(true));
        public bool IsNavigationExpanded
        {
            get => (bool)GetValue(IsNavigationExpandedProperty);
            private set => SetValue(IsNavigationExpandedProperty, value);
        }
        private bool _initDone;
        private bool _usageNoticeShown;
        private bool _startupUpdateCheckStarted;
        private bool _updateInProgress;
        private bool _retryUpdates;
        private bool _closingForUpdate;
        private string _lastPromptedUpdate = "";
        private readonly CancellationTokenSource _updateLifetime = new();
        private readonly System.Windows.Threading.DispatcherTimer _updateRetryTimer = new();

        public MainWindow()
        {
            InitializeComponent();
            RootBorder.IsEnabled = false;
            _updateRetryTimer.Tick += RetryUpdateCheck;
            NetworkChange.NetworkAvailabilityChanged += UpdateNetworkAvailabilityChanged;
            NetworkChange.NetworkAddressChanged += UpdateNetworkAddressChanged;
            Closed += CloseUpdateChecks;
            Closed += (_, _) => StopWallpaperVideo(true);
            Loaded += OnLoaded;
            SourceInitialized += Window_SourceInitializedForMaximize;
            LanguageManager.LanguageChanged += RefreshNav;
        ThemeManager.Instance.ThemeChanged += UpdateGlass;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            LanguageManager.LoadLanguage();
            ThemeManager.Instance.LoadSavedTheme();

            _initDone = true;
            NavSettings.IsChecked = true;
            Title = $"ETB Tool v{GamePaths.DisplayVersion}";
            TitleVersionText.Text = $"v{GamePaths.DisplayVersion}";
            RefreshNav();
            LiquidGlass.EnableRoundedCorners(this);
            UpdateGlass();
            Logger.Log("应用已启动");
            Toast.Show(LanguageManager.MsgStarted, ToastType.Success);

            CheckInjectorFiles();

            if (!_startupUpdateCheckStarted)
            {
                _startupUpdateCheckStarted = true;
                await CheckUpdateOnStart();
            }
        }

        private sealed class NoticeState
        {
            public bool Opened { get; set; }
        }

    

        private void UpdateWindowRegion()
        {
            try { LiquidGlass.SetRoundedRegion(this, WindowState == WindowState.Maximized ? 0 : 14); }
            catch { }
        }

        private void UpdateGlass()
        {
            try
            {
                StopWallpaperVideo(true);
                WallpaperImage.Effect = null;
                WallpaperImage.Source = null;
                WallpaperImage.Visibility = Visibility.Collapsed;
                LiquidGlass.DisableAcrylic(this);
                LiquidGlass.DisableSystemBackdrop(this);
                RootBorder.SetResourceReference(Border.BackgroundProperty, "WindowBackground");

                if (ThemeManager.Instance.UsesAcrylicBackground)
                {
                    RootBorder.Background = Brushes.Transparent;
                    if (LiquidGlass.EnableAcrylic(this, ThemeManager.Instance.IsCurrentlyDark, 0.4)) return;
                    if (LiquidGlass.TryEnableSystemBackdrop(this)) return;
                    RootBorder.Background = new SolidColorBrush(Color.FromRgb(0x1A, 0x1A, 0x20));
                    return;
                }

                // 极简留白：MP4 背景按动图循环播放；图片仍由 WindowBackground 的 ImageBrush 绘制。
                var bg = ThemeManager.Instance.BackgroundImagePath;
                if (ThemeManager.Instance.IsBackgroundVideo && !string.IsNullOrWhiteSpace(bg) && File.Exists(bg))
                {
                    RootBorder.Background = Brushes.Transparent;
                    WallpaperVideo.Source = new Uri(bg, UriKind.Absolute);
                    WallpaperVideo.Visibility = Visibility.Visible;
                    WallpaperVideo.Volume = 0;
                    WallpaperVideo.IsMuted = true;
                    WallpaperVideo.Play();
                }
            }
            catch
            {
                WallpaperImage.Visibility = Visibility.Collapsed;
                StopWallpaperVideo(true);
            }
        }

        private void StopWallpaperVideo(bool clearSource)
        {
            try
            {
                WallpaperVideo.Stop();
                WallpaperVideo.Visibility = Visibility.Collapsed;
                if (clearSource) WallpaperVideo.Source = null;
            }
            catch { }
        }

        private void WallpaperVideo_MediaEnded(object sender, RoutedEventArgs e)
        {
            // MP4 背景始终循环播放。
            try
            {
                WallpaperVideo.Position = TimeSpan.Zero;
                WallpaperVideo.Play();
            }
            catch { }
        }

        private void WallpaperVideo_MediaFailed(object sender, ExceptionRoutedEventArgs e)
        {
            Logger.Log("背景 MP4 播放失败：" + e.ErrorException?.Message);
            StopWallpaperVideo(true);
            WallpaperImage.Visibility = Visibility.Collapsed;
            RootBorder.Background = new SolidColorBrush(Color.FromRgb(0x11, 0x11, 0x16));
        }

    private void LoadStaticWallpaperFallback()
    {
        try
        {
            var wallpaper = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) as string;
            if (string.IsNullOrWhiteSpace(wallpaper) || !File.Exists(wallpaper))
            {
                var transcoded = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
                if (File.Exists(transcoded)) wallpaper = transcoded;
            }
            if (!string.IsNullOrWhiteSpace(wallpaper) && File.Exists(wallpaper))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new System.Uri(wallpaper, System.UriKind.Absolute);
                bmp.EndInit();
                bmp.Freeze();
                WallpaperImage.Effect = new BlurEffect { Radius = 42, RenderingBias = RenderingBias.Performance };
                WallpaperImage.Source = bmp;
                WallpaperImage.Visibility = Visibility.Visible;
            }
            else
            {
                WallpaperImage.Visibility = Visibility.Collapsed;
            }
        }
        catch { WallpaperImage.Visibility = Visibility.Collapsed; }
    }

    private void RefreshNav()
        {
            NavSave.Content = LanguageManager.NavSave;
            NavCrash.Content = LanguageManager.NavCrash;
            NavUE4.Content = LanguageManager.NavUE4;
            NavMod.Content = LanguageManager.NavMod;
            NavDownload.Content = LanguageManager.NavDownload;
        NavInjector.Content = LanguageManager.NavInjector;
            NavPaths.Content = LanguageManager.NavPaths;
            NavLog.Content = LanguageManager.NavLog;
            NavSettings.Content = LanguageManager.NavSettings;
            NavAbout.Content = LanguageManager.NavAbout;
            NavUpdate.Content = LanguageManager.NavUpdate;
            double fs = LanguageManager.IsChinese ? 14 : 13;
            foreach (var rb in new[] { NavSave, NavCrash, NavUE4, NavMod, NavDownload, NavInjector, NavPaths, NavLog, NavSettings, NavAbout, NavUpdate })
                rb.FontSize = fs;
        }

        /// <summary>启动时检查已保存的 DLL 是否仍然存在，缺失则提示。</summary>
    private void CheckInjectorFiles()
    {
        try
        {
            var missing = ETBTool.Injector.InjectorStore.GetMissing();
            if (missing.Count == 0) return;
            var text = "以下已保存的 DLL 文件已不存在，将从注入列表中移除：\n\n" + string.Join("\n", missing);
            MessageBox.Show(this, text, "DLL 文件缺失", MessageBoxButton.OK, MessageBoxImage.Warning);
            ETBTool.Injector.InjectorStore.RemoveMissing();
        }
        catch { }
    }

    private Task<UpdateResult> CheckUpdateOnStart() => CheckForUpdatesAsync(true, initial: true);

        private void UpdateNetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
        {
            if (e.IsAvailable) QueueUpdateRetry();
        }

        private void UpdateNetworkAddressChanged(object? sender, EventArgs e) => QueueUpdateRetry();

        private void QueueUpdateRetry()
        {
            if (_updateLifetime.IsCancellationRequested || Dispatcher.HasShutdownStarted) return;
            try
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_updateLifetime.IsCancellationRequested) return;
                    _retryUpdates = true;
                    ScheduleUpdateRetry(TimeSpan.FromSeconds(3));
                }));
            }
            catch (InvalidOperationException) when (Dispatcher.HasShutdownStarted) { }
        }

        private void ScheduleUpdateRetry(TimeSpan delay)
        {
            if (_updateLifetime.IsCancellationRequested) return;
            _updateRetryTimer.Stop();
            _updateRetryTimer.Interval = delay;
            _updateRetryTimer.Start();
        }

        private async void RetryUpdateCheck(object? sender, EventArgs e)
        {
            _updateRetryTimer.Stop();
            if (!_retryUpdates || _updateLifetime.IsCancellationRequested) return;
            if (_updateInProgress || !_startupUpdateCheckStarted)
            {
                ScheduleUpdateRetry(TimeSpan.FromSeconds(3));
                return;
            }
            await CheckForUpdatesAsync(true, reconnect: true);
        }

        private void CloseUpdateChecks(object? sender, EventArgs e)
        {
            _closingForUpdate = true;
            _updateRetryTimer.Stop();
            _updateRetryTimer.Tick -= RetryUpdateCheck;
            NetworkChange.NetworkAvailabilityChanged -= UpdateNetworkAvailabilityChanged;
            NetworkChange.NetworkAddressChanged -= UpdateNetworkAddressChanged;
            _updateLifetime.Cancel();
        }

        internal async Task<UpdateResult> CheckForUpdatesAsync(bool offerInstall, bool initial = false, bool reconnect = false)
        {
            if (_updateInProgress || _updateLifetime.IsCancellationRequested)
                return new UpdateResult { message = LanguageManager.IsChinese ? "更新检查正在进行中。" : "An update check is already running." };
            _updateInProgress = true;
            RootBorder.IsEnabled = false;
            try
            {
                var result = await UpdateChecker.CheckAsync(_updateLifetime.Token);
                if (_updateLifetime.IsCancellationRequested) return result;
                Logger.Log($"更新检查: {result.message}");
                _retryUpdates = !result.Succeeded;
                if (!result.Succeeded)
                {
                    if (result.forceUpdate || UpdateChecker.HasMandatoryUpdate)
                    {
                        ThemedDialog.Show(this, "已知有必须安装的更新。当前无法连接更新服务，不能继续使用此版本。请恢复网络连接后重新启动工具。", "必须更新",
                            primaryLabel: "退出工具");
                        ExitForUpdate();
                    }
                    else if (initial)
                    {
                        ThemedDialog.Show(this, "未检测到有效的网络连接，暂时无法检查更新。联网后会自动检查并通知新版本；延迟更新可能影响使用体验。当前没有已知的强制更新，可以继续使用。", "暂时无法检查更新",
                            primaryLabel: "继续使用");
                    }
                    if (!_closingForUpdate) ScheduleUpdateRetry(TimeSpan.FromSeconds(30));
                    return result;
                }
                _updateRetryTimer.Stop();
                if (!result.hasUpdate) return result;
                result.forceUpdate |= UpdateChecker.HasMandatoryUpdate;
                if (result.forceUpdate || (offerInstall && (!reconnect || _lastPromptedUpdate != result.latest)))
                    await OfferUpdateAsync(result);
                return result;
            }
            catch (OperationCanceledException) when (_updateLifetime.IsCancellationRequested)
            {
                return new UpdateResult { message = "更新检查已取消。" };
            }
            catch (Exception ex)
            {
                Logger.Log($"更新流程失败: {ex.Message}");
                if (!_closingForUpdate)
                {
                    ThemedDialog.Show(this, ex.Message, LanguageManager.IsChinese ? "更新失败" : "Update failed");
                    if (UpdateChecker.HasMandatoryUpdate) ExitForUpdate();
                }
                return new UpdateResult { message = ex.Message };
            }
            finally
            {
                _updateInProgress = false;
                if (!_closingForUpdate) RootBorder.IsEnabled = !UpdateChecker.HasMandatoryUpdate;
            }
        }

        private void ExitForUpdate()
        {
            if (_closingForUpdate) return;
            _closingForUpdate = true;
            Application.Current.Shutdown();
        }

        private async Task OfferUpdateAsync(UpdateResult update)
        {
            _lastPromptedUpdate = update.latest;
            var log = string.IsNullOrWhiteSpace(update.changelog) ? "" : $"\n\n{(LanguageManager.IsChinese ? "更新日志：" : "Changelog:")}\n{update.changelog}";
            var prompt = update.message + log + "\n\n" + (update.forceUpdate
                ? (LanguageManager.IsChinese ? "这是强制更新，必须更新后才能继续使用。取消或关闭将退出工具。" : "This update is required. Canceling or closing will exit ETBTool.")
                : (LanguageManager.IsChinese ? "现在下载并安装更新吗？" : "Download and install this update now?"));
            var choice = ThemedDialog.Show(this, prompt, LanguageManager.IsChinese ? "发现新版本" : "Update", MessageBoxButton.YesNo,
                LanguageManager.IsChinese ? "下载并安装" : "Download and install",
                update.forceUpdate ? (LanguageManager.IsChinese ? "退出工具" : "Exit ETBTool") : (LanguageManager.IsChinese ? "稍后更新" : "Update later"));
            if (choice != MessageBoxResult.Yes)
            {
                if (update.forceUpdate) ExitForUpdate();
                return;
            }
            try
            {
                await DownloadUpdateAsync(update);
                ThemedDialog.Show(this,
                    LanguageManager.IsChinese
                        ? "更新文件已下载完成。\n\n程序即将关闭以完成安装，安装后会自动重新启动。\n请在此期间不要手动启动程序，以免更新失败。"
                        : "The update has been downloaded.\n\nETBTool will close to finish installing and start again automatically.\nPlease do not start it manually during this time.",
                    LanguageManager.IsChinese ? "即将关闭更新" : "Ready to restart",
                    MessageBoxButton.OK,
                    LanguageManager.IsChinese ? "开始更新" : "Continue");
                ExitForUpdate();
            }
            catch (OperationCanceledException)
            {
                if (update.forceUpdate && !_closingForUpdate) ExitForUpdate();
            }
            catch (Exception ex)
            {
                Logger.Log($"更新下载失败: {ex.Message}");
                if (!_closingForUpdate && UpdateChecker.LooksLikeRiskControl(ex))
                {
                    var risk = LanguageManager.IsChinese
                        ? "更新包下载失败，下载方式可能已被风控拦截（HTTP 404）。\n\n可在第二天重新下载，或现在通过直链下载：浏览器下载完成后，回到程序点击「选择文件」选择刚下载的 ZIP，程序会自动安装更新。"
                        : "The update download was blocked (HTTP 404).\n\nYou can retry tomorrow, or use the direct link now: after the browser finishes downloading, choose the ZIP with \"Select file\" to install automatically.";
                    var ask = ThemedDialog.Show(this, risk, LanguageManager.IsChinese ? "下载方式已被风控" : "Download blocked",
                        MessageBoxButton.YesNo,
                        LanguageManager.IsChinese ? "直链下载" : "Direct download",
                        LanguageManager.IsChinese ? "取消" : "Cancel");
                    if (ask == MessageBoxResult.Yes)
                    {
                        try
                        {
                            var directUrl = await UpdateChecker.GetDirectUpdateUrlAsync(_updateLifetime.Token);
                            if (string.IsNullOrWhiteSpace(directUrl)) throw new InvalidOperationException("服务器未返回直链地址");
                            if (!ExternalLauncher.OpenWebsite(directUrl)) throw new InvalidOperationException("无法打开浏览器");
                            var pick = ThemedDialog.Show(this,
                                LanguageManager.IsChinese
                                    ? "请等待浏览器下载完成，然后点击「选择文件」选择刚才下载的 EXE 安装包，程序会自动运行它。"
                                    : "Wait for the browser download to finish, then click \"Select file\" and choose the downloaded installer EXE. It will run automatically.",
                                LanguageManager.IsChinese ? "选择更新包" : "Select update package",
                                MessageBoxButton.OK,
                                LanguageManager.IsChinese ? "选择文件" : "Select file");
                            if (pick == MessageBoxResult.OK)
                            {
                                var dlg = new Microsoft.Win32.OpenFileDialog
                                {
                                    Title = LanguageManager.IsChinese ? "选择更新安装包" : "Select update installer",
                                    Filter = "EXE|*.exe"
                                };
                                if (dlg.ShowDialog() == true)
                                {
                                    await UpdateChecker.InstallFromPackageAsync(dlg.FileName, update, _updateLifetime.Token);
                                    ThemedDialog.Show(this,
                                        LanguageManager.IsChinese
                                            ? "安装程序已启动。ETBTool 即将退出，请在安装向导中点击「升级」完成安装。"
                                            : "The installer has started. ETBTool will close now; click Upgrade in the setup wizard to finish.",
                                        LanguageManager.IsChinese ? "正在运行安装程序" : "Installer started",
                                        MessageBoxButton.OK,
                                        LanguageManager.IsChinese ? "知道了" : "OK");
                                    _closingForUpdate = true;
                                    ExitForUpdate();
                                    return;
                                }
                            }
                        }
                        catch (Exception inner)
                        {
                            Logger.Log($"直链更新失败: {inner.Message}");
                            ThemedDialog.Show(this, inner.Message, LanguageManager.IsChinese ? "更新失败" : "Update failed");
                        }
                    }
                }
                else if (!_closingForUpdate)
                {
                    ThemedDialog.Show(this, ex.Message, LanguageManager.IsChinese ? "更新失败" : "Update failed",
                        primaryLabel: update.forceUpdate ? "退出工具" : "返回工具");
                }
                if (update.forceUpdate && !_closingForUpdate) ExitForUpdate();
            }
        }

        private async Task DownloadUpdateAsync(UpdateResult update)
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_updateLifetime.Token);
            cancel.CancelAfter(TimeSpan.FromMinutes(15));
            var finished = false;
            var dialog = new Window
            {
                Owner = this, Width = 460, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                WindowStyle = WindowStyle.ToolWindow, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Title = LanguageManager.IsChinese ? "正在更新" : "Updating"
            };
            var panel = new StackPanel { Margin = new Thickness(24) };
            var label = new TextBlock { Text = LanguageManager.IsChinese ? "正在下载更新..." : "Downloading update...", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            var bar = new ProgressBar { Height = 8, Minimum = 0, Maximum = 100 };
            var cancelButton = new Button
            {
                Content = update.forceUpdate ? (LanguageManager.IsChinese ? "取消并退出" : "Cancel and exit") : (LanguageManager.IsChinese ? "取消下载" : "Cancel download"),
                HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 16, 0, 0)
            };
            cancelButton.Click += (_, _) => dialog.Close();
            dialog.Closing += (_, _) =>
            {
                if (finished) return;
                cancel.Cancel();
                if (update.forceUpdate && !_closingForUpdate) Dispatcher.BeginInvoke(new Action(ExitForUpdate));
            };
            panel.Children.Add(label); panel.Children.Add(bar); panel.Children.Add(cancelButton);
            dialog.Content = panel;
            dialog.Show();
            var progress = new Progress<DownloadProgress>(p =>
            {
                if (finished || cancel.IsCancellationRequested) return;
                bar.IsIndeterminate = p.Percent < 0;
                if (p.Percent >= 0) bar.Value = p.Percent;
                label.Text = p.StatusText;
            });
            try
            {
                await UpdateChecker.DownloadAndInstallAsync(update, progress, cancel.Token);
                // 安装程序已自动启动：关闭当前工具，避免占用待升级的 ETBTool 文件。
                _closingForUpdate = true;
                finished = true;
                dialog.Close();
                ExitForUpdate();
            }
            finally { finished = true; if (dialog.IsVisible) dialog.Close(); }
        }

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (!_initDone || sender is not RadioButton rb || rb.IsChecked != true) return;
            Page? page = rb.Name switch
            {
                "NavSave" => new SaveManagerPage(),
                "NavCrash" => new CrashLogPage(),
                "NavUE4" => new UE4ManagerPage(),
                "NavMod" => new ModManagerPage(),
                "NavDownload" => new DownloadModPage(),
            "NavInjector" => new DllInjectorPage(),
                "NavPaths" => new PathsPage(),
                "NavLog" => new LogPage(),
                "NavAbout" => new AboutPage(),
                "NavSettings" => new SettingsPage(),
                "NavUpdate" => new UpdatePage(),
                _ => null
            };
            if (page != null) { ContentFrame.Navigate(page); AnimateIn(); }
        }

        private void ToggleNav(object sender, RoutedEventArgs e)
        {
            IsNavigationExpanded = !IsNavigationExpanded;
            double target = IsNavigationExpanded ? 220 : 64;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Sidebar.BeginAnimation(WidthProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        }

        private void AnimateIn()
        {
            ContentFrame.Opacity = 0;
            var tt = ContentFrame.RenderTransform as TranslateTransform;
            if (tt != null) tt.Y = 12;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ContentFrame.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(250)) { EasingFunction = ease });
            tt?.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(250)) { EasingFunction = ease });
        }

        private void TitleBar_MouseDown(object s, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) Max_Click(s, e); else DragMove();
        }

        private void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private const int WmGetMinMaxInfo = 0x0024;
        private const uint MonitorDefaultToNearest = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X, Y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public NativeRect Monitor;
            public NativeRect Work;
            public uint Flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMinMaxInfo
        {
            public NativePoint Reserved;
            public NativePoint MaxSize;
            public NativePoint MaxPosition;
            public NativePoint MinTrackSize;
            public NativePoint MaxTrackSize;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        private void Window_SourceInitializedForMaximize(object? sender, EventArgs e)
        {
            if (PresentationSource.FromVisual(this) is HwndSource source) source.AddHook(MaximizeProc);
        }

        /// <summary>
        /// 让原生最大化按“工作区”计算（任务栏可见），而不是整块显示器。
        /// 这样底部菜单不会被任务栏盖住，也不会出现黑边。
        /// </summary>
        private IntPtr MaximizeProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg != WmGetMinMaxInfo) return IntPtr.Zero;
            try
            {
                var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
                {
                    var workWidth = info.Work.Right - info.Work.Left;
                    var workHeight = info.Work.Bottom - info.Work.Top;
                    if (workWidth > 0 && workHeight > 0)
                    {
                        var mmi = Marshal.PtrToStructure<NativeMinMaxInfo>(lParam);
                        mmi.MaxSize.X = workWidth;
                        mmi.MaxSize.Y = workHeight;
                        mmi.MaxPosition.X = info.Work.Left - info.Monitor.Left;
                        mmi.MaxPosition.Y = info.Work.Top - info.Monitor.Top;
                        mmi.MaxTrackSize.X = workWidth;
                        mmi.MaxTrackSize.Y = workHeight;
                        Marshal.StructureToPtr(mmi, lParam, false);
                        handled = true;
                    }
                }
            }
            catch { }
            return IntPtr.Zero;
        }

        private void Max_Click(object s, RoutedEventArgs e)
        {
            // 使用系统原生最大化：由 Windows 处理工作区尺寸、多显示器与 DPI 切换，
            // 窗口不会留下黑边，也不会在还原时改变尺寸。
            if (WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;
            else
                WindowState = WindowState.Maximized;
            SetMaxButtonIcon(WindowState == WindowState.Maximized);
        }

        private void Window_StateChanged(object? sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized) return;
            var maximized = WindowState == WindowState.Maximized;
            SetMaxButtonIcon(maximized);
            // 最大化/还原由 Windows 原生窗口动画处理，不再自定义缩放动画
        }

        private void SetMaxButtonIcon(bool isMaximized)
        {
            var template = BtnMax.Template;
            if (template == null) return;

            BtnMax.ApplyTemplate();
            var icoMax = template.FindName("icoMax", BtnMax) as TextBlock;
            var icoRestore = template.FindName("icoRestore", BtnMax) as TextBlock;

            if (icoMax != null && icoRestore != null)
            {
                icoMax.Visibility = isMaximized ? Visibility.Collapsed : Visibility.Visible;
                icoRestore.Visibility = isMaximized ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void Close_Click(object s, RoutedEventArgs e) => Close();
    }
}
