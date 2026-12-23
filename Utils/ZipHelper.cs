using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ETBTool.Utils
{
    /// <summary>ZIP 解压工具：兼容 Windows 资源管理器/旧工具生成的非 UTF-8 中文文件名。</summary>
    public static class ZipHelper
    {
        public static void ExtractToDirectory(string zipPath, string destination)
        {
            Directory.CreateDirectory(destination);
            var root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using var archive = ZipFile.OpenRead(zipPath);
            foreach (var entry in archive.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                var fixedName = RecoverName(name);
                var target = Path.GetFullPath(Path.Combine(destination, fixedName));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;

                if (name.EndsWith("/", StringComparison.Ordinal))
                {
                    Directory.CreateDirectory(target);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }
        }

        /// <summary>尝试把被错误按 CP437 解码的 GBK 文件名还原。</summary>
        private static string RecoverName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            try
            {
                var cp437 = Encoding.GetEncoding(437);
                var gbk = Encoding.GetEncoding(936);
                var bytes = cp437.GetBytes(name);
                var recovered = gbk.GetString(bytes);
                if (recovered.Contains('\uFFFD')) return name;
                // 只有还原后包含中文且原文不是正常 UTF-8 中文时才采用
                var originalHasCjk = HasCjk(name);
                var recoveredHasCjk = HasCjk(recovered);
                return (!originalHasCjk && recoveredHasCjk) ? recovered : name;
            }
            catch { return name; }
        }

        private static bool HasCjk(string s)
        {
            foreach (var c in s)
                if (c >= 0x4E00 && c <= 0x9FFF) return true;
            return false;
        }
    }
}
