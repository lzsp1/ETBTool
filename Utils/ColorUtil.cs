using System;
using System.Globalization;
using System.Windows.Media;

namespace ETBTool.Utils
{
    /// <summary>
    /// 安全颜色解析：不依赖 WPF ColorConverter，避免低透明度 Hex（如 #14FFFFFF）
    /// 在部分 WPF 版本中解析失败导致 SolidColorBrush.Color 异常。
    /// 支持 #RGB / #ARGB / #RRGGBB / #AARRGGBB。
    /// </summary>
    public static class ColorUtil
    {
        public static bool TryParse(string? text, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var s = text.Trim();
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s[1..];
            if (s.Length != 3 && s.Length != 4 && s.Length != 6 && s.Length != 8) return false;

            try
            {
                static byte ByteAt(string hex, int index)
                {
                    var part = hex.Substring(index, 2);
                    return byte.Parse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }
                static byte Dup(char c) => byte.Parse(new string(c, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

                switch (s.Length)
                {
                    case 3:
                        color = Color.FromRgb(Dup(s[0]), Dup(s[1]), Dup(s[2]));
                        return true;
                    case 4:
                        color = Color.FromArgb(Dup(s[0]), Dup(s[1]), Dup(s[2]), Dup(s[3]));
                        return true;
                    case 6:
                        color = Color.FromRgb(ByteAt(s, 0), ByteAt(s, 2), ByteAt(s, 4));
                        return true;
                    case 8:
                        color = Color.FromArgb(ByteAt(s, 0), ByteAt(s, 2), ByteAt(s, 4), ByteAt(s, 6));
                        return true;
                }
            }
            catch { }
            return false;
        }

        public static Color ParseOr(string? text, Color fallback) =>
            TryParse(text, out var c) ? c : fallback;

        public static SolidColorBrush BrushOr(string? text, Color fallback) =>
            new(ParseOr(text, fallback));
    }
}
