using System;
using System.IO;
using ETBTool.Models;

namespace ETBTool.Services
{
    /// <summary>Mod 翻译开关（默认开启），保存在配置目录。</summary>
    public static class ModTranslationSettings
    {
        private sealed class Settings
        {
            public bool Enabled { get; set; } = true;
        }

        private static readonly string FilePath = Path.Combine(GamePaths.AppConfigPath, "translation.json");
        private static bool? _enabled;

        public static bool Enabled
        {
            get
            {
                if (_enabled.HasValue) return _enabled.Value;
                try
                {
                    var settings = ConfigPersistence.Read<Settings>(FilePath);
                    _enabled = settings.Enabled;
                }
                catch { _enabled = true; }
                return _enabled.Value;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            _enabled = enabled;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                ConfigPersistence.Write(FilePath, new Settings { Enabled = enabled });
            }
            catch { }
        }
    }
}
