using System;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ETBTool.Models;
using ETBTool.Utils;

namespace ETBTool.Themes
{
    public enum AppThemeStyle { Glass, Minimal, GlassMorphism, Neumorphism, ThreeD, Neon }
    public enum AppColorMode { Light, Dark, System }

    public class ThemeManager : INotifyPropertyChanged
    {
        private static ThemeManager? _instance;
        public static ThemeManager Instance => _instance ??= new ThemeManager();

        private AppThemeStyle _style = AppThemeStyle.Minimal;
        private AppColorMode _mode = AppColorMode.Light;
        private bool _isSystemDark;
        private string? _customAccent;
        private string? _hoverColor;
        private string? _bgImagePath;

        private static readonly string[] StyleFiles =
        {
            "GlassTheme.xaml","MinimalTheme.xaml","GlassMorphismTheme.xaml",
            "NeumorphismTheme.xaml","ThreeDTheme.xaml","NeonTheme.xaml"
        };

        public static readonly AppThemeStyle[] AvailableStyles = { AppThemeStyle.Minimal, AppThemeStyle.GlassMorphism };
        public int StyleIndex => Math.Max(0, Array.IndexOf(AvailableStyles, CurrentStyle));
        public void SetStyleIndex(int index) { if (index >= 0 && index < AvailableStyles.Length) CurrentStyle = AvailableStyles[index]; }
        public bool IsLiquidGlass => CurrentStyle == AppThemeStyle.GlassMorphism;
        public bool UsesAcrylicBackground => IsLiquidGlass;
        public bool UsesDesktopBlur => UsesAcrylicBackground;

        public AppThemeStyle CurrentStyle
        {
            get => _style;
            set { _style = value; OnPropertyChanged(nameof(CurrentStyle)); ApplyTheme(); }
        }

        public AppColorMode CurrentMode
        {
            get => _mode;
            set { _mode = value; OnPropertyChanged(nameof(CurrentMode)); ApplyTheme(); }
        }

        public bool IsCurrentlyDark => _mode switch
        {
            AppColorMode.Light => false,
            AppColorMode.Dark => true,
            AppColorMode.System => _isSystemDark,
            _ => false
        };

        public string[] ThemeNames => new[] { "极简留白", "液态玻璃（暂未实现）" };
        public string[] ModeNames => new[] { "浅色", "深色", "跟随系统" };
        public string? BackgroundImagePath => _bgImagePath;
        public bool HasBackgroundImage => !string.IsNullOrEmpty(_bgImagePath) && File.Exists(_bgImagePath);
        public bool IsBackgroundVideo => IsVideoPath(_bgImagePath);

        public static bool IsVideoPath(string? path) =>
            !string.IsNullOrWhiteSpace(path) && Path.GetExtension(path).Equals(".mp4", StringComparison.OrdinalIgnoreCase);

        public event PropertyChangedEventHandler? PropertyChanged;
        public event Action? ThemeChanged;

        private ThemeManager()
        {
            _isSystemDark = ReadSystemDark();
            SystemEvents.UserPreferenceChanged += (_, _) =>
            {
                if (_mode != AppColorMode.System) return;
                var now = ReadSystemDark();
                _isSystemDark = now;
                Application.Current?.Dispatcher.Invoke(() =>
                {
                    ApplyTheme();
                    ThemeChanged?.Invoke();
                });
            };
        }

        public void LoadSavedTheme()
        {
            try
            {
                if (File.Exists(GamePaths.SettingsFile))
                {
                    var r = JsonDocument.Parse(File.ReadAllText(GamePaths.SettingsFile)).RootElement;
                    if (r.TryGetProperty("ThemeStyle", out var s))
                        _style = Enum.Parse<AppThemeStyle>(s.GetString() ?? "Minimal");
                    if (r.TryGetProperty("ColorMode", out var m))
                        _mode = Enum.Parse<AppColorMode>(m.GetString() ?? "Light");
                    if (r.TryGetProperty("CustomAccent", out var ca))
                    {
                        var hex = ca.GetString();
                        if (!string.IsNullOrWhiteSpace(hex) && !IsYellowHex(hex)) _customAccent = hex;
                    }
                    if (r.TryGetProperty("HoverColor", out var hc))
                    {
                        var hhex = hc.GetString();
                        if (!string.IsNullOrWhiteSpace(hhex) && !IsYellowHex(hhex)) _hoverColor = hhex;
                    }
                    if (r.TryGetProperty("BgImagePath", out var bi))
                        _bgImagePath = bi.GetString();
                }
            }
            catch { }
            if (_style != AppThemeStyle.Minimal && _style != AppThemeStyle.GlassMorphism) _style = AppThemeStyle.Minimal;
            ApplyTheme();
        }

        public void SaveSettings()
        {
            try
            {
                var dir = Path.GetDirectoryName(GamePaths.SettingsFile);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                var dict = new System.Collections.Generic.Dictionary<string, JsonElement>();
                if (File.Exists(GamePaths.SettingsFile))
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(GamePaths.SettingsFile));
                    foreach (var p in document.RootElement.EnumerateObject())
                        dict[p.Name] = p.Value.Clone();
                }

                dict["ThemeStyle"] = JsonSerializer.SerializeToElement(_style.ToString());
                dict["ColorMode"] = JsonSerializer.SerializeToElement(_mode.ToString());
                dict["CustomAccent"] = JsonSerializer.SerializeToElement(_customAccent ?? "");
                dict["HoverColor"] = JsonSerializer.SerializeToElement(_hoverColor ?? "");
                dict["BgImagePath"] = JsonSerializer.SerializeToElement(_bgImagePath ?? "");

                File.WriteAllText(GamePaths.SettingsFile,
                    JsonSerializer.Serialize(dict, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { }
        }

        public void ApplyTheme()
        {
            var app = Application.Current;
            if (app == null) return;
            var rd = app.Resources;

            if (_mode == AppColorMode.System) _isSystemDark = ReadSystemDark();

            // 移除旧样式主题
            for (int i = rd.MergedDictionaries.Count - 1; i >= 0; i--)
            {
                var src = rd.MergedDictionaries[i].Source;
                if (src != null && Array.Exists(StyleFiles, f => f == Path.GetFileName(src.OriginalString)))
                    rd.MergedDictionaries.RemoveAt(i);
            }

            string uri = _style switch
            {
                AppThemeStyle.Glass => "Themes/GlassTheme.xaml",
                AppThemeStyle.Minimal => "Themes/MinimalTheme.xaml",
                AppThemeStyle.GlassMorphism => "Themes/GlassMorphismTheme.xaml",
                AppThemeStyle.Neumorphism => "Themes/NeumorphismTheme.xaml",
                AppThemeStyle.ThreeD => "Themes/ThreeDTheme.xaml",
                AppThemeStyle.Neon => "Themes/NeonTheme.xaml",
                _ => "Themes/MinimalTheme.xaml"
            };
            rd.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(uri, UriKind.Relative) });

            bool dark = IsCurrentlyDark;
            var pre = dark ? "Dark" : "Light";
            rd["WindowBackground"] = rd[$"{pre}Background"];
            rd["SurfaceColor"] = rd[$"{pre}Surface"];
            rd["TextPrimary"] = rd[$"{pre}TextPrimary"];
            rd["TextSecondary"] = rd[$"{pre}TextSecondary"];
            rd["BorderColor"] = rd[$"{pre}Border"];
            rd["ButtonBackground"] = rd[$"{pre}ButtonBg"];
            rd["ButtonHoverBackground"] = rd[$"{pre}ButtonHover"];
            rd["CardBackground"] = rd[$"{pre}CardBg"];
            rd["CardHoverBackground"] = rd[$"{pre}CardHover"];
            rd["SidebarBackground"] = rd[$"{pre}Sidebar"];
            rd["HoverTintColor"] = rd[$"{pre}HoverTintColor"];

            // 强调色：用户选定值全程锁定，主题/明暗切换都不改写；未选择或为黄色时回退默认蓝
            Color accent = ResolveAccent();
            var accentBrush = new SolidColorBrush(accent);
            rd["AccentColor"] = accentBrush;
            rd["AccentHoverColor"] = accentBrush;
            // HoverTintColor 必须是 Color（XAML 中用于 SolidColorBrush.Color）；
            // HoverTintBrush 才是 Brush（用于 Background 等 Brush 属性）。两者类型不能混用。
            Color hoverColor = ResolveHoverColor();
            rd["HoverTintColor"] = hoverColor;
            rd["HoverTintBrush"] = new SolidColorBrush(hoverColor);
            // 兜底：即使旧主题/旧配置把 HoverTintColor 写成了字符串或 Brush，也强制纠正为 Color，
            // 避免 XAML 的 SolidColorBrush.Color 收到非法类型而崩溃。
            switch (rd["HoverTintColor"])
            {
                case string hs:
                    rd["HoverTintColor"] = ColorUtil.ParseOr(hs, Color.FromArgb(20, 255, 255, 255));
                    break;
                case SolidColorBrush hb:
                    rd["HoverTintColor"] = hb.Color;
                    break;
            }
            rd["OverlayDimBrush"] = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
            rd[SystemColors.HighlightBrushKey] = accentBrush;
            rd[SystemColors.HighlightTextBrushKey] = Brushes.White;
            rd[SystemColors.InactiveSelectionHighlightBrushKey] = accentBrush;
            rd[SystemColors.InactiveSelectionHighlightTextBrushKey] = Brushes.White;

            bool hasImage = !string.IsNullOrEmpty(_bgImagePath) && File.Exists(_bgImagePath);
            bool hasVideo = hasImage && IsVideoPath(_bgImagePath);

            if (CurrentStyle == AppThemeStyle.GlassMorphism)
            {
                // 液态玻璃：主窗口底层永远是原生 Acrylic（实时桌面），无论是否保存背景图都绝不渲染用户图片
                rd["WindowBackground"] = Brushes.Transparent;
                byte a = (byte)(dark ? 0x26 : 0x70);
                Color gb = dark ? Color.FromArgb(a, 10, 10, 16) : Color.FromArgb(a, 255, 255, 255);
                var g = new SolidColorBrush(gb);
                rd["SurfaceColor"] = g;
                rd["SidebarBackground"] = g;
                rd["CardBackground"] = g;
                rd["ButtonBackground"] = new SolidColorBrush(Color.FromArgb((byte)(a - 8), gb.R, gb.G, gb.B));
                rd["BorderColor"] = new SolidColorBrush(Color.FromArgb(0x1F, 255, 255, 255));
            }
            else
            {
                // 极简留白：MP4 透明让主窗口的 MediaElement 播放循环动图；图片仍用 ImageBrush。
                if (hasVideo)
                {
                    rd["WindowBackground"] = Brushes.Transparent;
                    ApplyFrostedPanels(rd, dark, glassFrost: false);
                }
                else if (hasImage)
                {
                    SetImageBackground(rd, _bgImagePath);
                    ApplyFrostedPanels(rd, dark, glassFrost: false);
                }
                else
                {
                    rd["WindowBackground"] = rd[$"{pre}Background"];
                }
                rd["BorderColor"] = rd[$"{pre}Border"];
            }

            SaveSettings();
        }

        public void SetCustomAccent(string? hex)
        {
            if (!string.IsNullOrWhiteSpace(hex) && IsYellowHex(hex)) hex = null;
            _customAccent = string.IsNullOrWhiteSpace(hex) ? null : hex;
            ApplyTheme();
            ThemeChanged?.Invoke();
        }

        public void SetHoverColor(string? hex)
        {
            if (!string.IsNullOrWhiteSpace(hex) && IsYellowHex(hex)) hex = null;
            _hoverColor = string.IsNullOrWhiteSpace(hex) ? null : hex;
            ApplyTheme();
            ThemeChanged?.Invoke();
        }

        public string? HoverColor => _hoverColor;

        public void SetCustomBgImage(string? path)
        {
            // 选择后立即应用：图片直接显示，MP4 由主窗口的 MediaElement 循环播放。
            // 选择 MP4 时默认切回极简留白，保证背景一定能显示为动态画面。
            _bgImagePath = path;
            if (IsVideoPath(path) && _style != AppThemeStyle.Minimal)
            {
                _style = AppThemeStyle.Minimal;
                OnPropertyChanged(nameof(CurrentStyle));
            }
            SaveSettings();
            ApplyTheme();
            ThemeChanged?.Invoke();
        }

        private const string DefaultAccentHex = "#5B8DEF";

        private static bool IsYellowHex(string hex)
        {
            try
            {
                if (!ColorUtil.TryParse(hex, out var c)) return false;
                return c.R > 200 && c.G > 130 && c.B < 120;
            }
            catch { return false; }
        }

        private Color ResolveHoverColor()
        {
            if (!string.IsNullOrWhiteSpace(_hoverColor))
            {
                if (ColorUtil.TryParse(_hoverColor, out var c) && !IsYellowHex(_hoverColor)) return c;
            }
            return Color.FromArgb(20, 255, 255, 255);
        }

        private Color ResolveAccent()
        {
            if (!string.IsNullOrWhiteSpace(_customAccent))
            {
                if (ColorUtil.TryParse(_customAccent, out var c) && !IsYellowHex(_customAccent)) return c;
            }
            return ColorUtil.ParseOr(DefaultAccentHex, Colors.SteelBlue);
        }

        private static void SetImageBackground(ResourceDictionary rd, string path)
        {
            try
            {
                var bmp = new BitmapImage(new Uri(path, UriKind.Absolute));
                rd["WindowBackground"] = new ImageBrush(bmp) { Stretch = Stretch.UniformToFill };
            }
            catch { }
        }

        private static void ApplyFrostedPanels(ResourceDictionary rd, bool dark, bool glassFrost)
        {
            byte panelAlpha = glassFrost ? (byte)(dark ? 0x5A : 0x9E) : (byte)(dark ? 0xB4 : 0xC8);
            Color panel = dark ? Color.FromArgb(panelAlpha, 18, 18, 26) : Color.FromArgb(panelAlpha, 255, 255, 255);
            rd["SurfaceColor"] = new SolidColorBrush(panel);
            rd["SidebarBackground"] = new SolidColorBrush(Color.FromArgb((byte)(panelAlpha + 8), panel.R, panel.G, panel.B));
            rd["CardBackground"] = new SolidColorBrush(panel);
            rd["ButtonBackground"] = new SolidColorBrush(Color.FromArgb((byte)(panelAlpha - 16), panel.R, panel.G, panel.B));
        }

        private bool ReadSystemDark()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch { return true; }
        }

        protected void OnPropertyChanged(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
