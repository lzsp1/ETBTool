using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Readers;

namespace ETBTool.Utils
{
    /// <summary>通用压缩包解压：支持 zip / rar / 7z / tar / gz / bz2 / xz 等。</summary>
    public static class ArchiveHelper
    {
        private static readonly string[] Extensions =
        {
            ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz", ".xz", ".txz"
        };

        public static bool IsArchive(string path)
        {
            if (!File.Exists(path)) return false;
            return Extensions.Contains(Path.GetExtension(path).ToLowerInvariant());
        }

        public static string DialogFilter =>
            "压缩包|*.zip;*.rar;*.7z;*.tar;*.gz;*.tgz;*.bz2;*.tbz;*.xz;*.txz|所有文件|*.*";


        /// <summary>
        /// 安装 Mod 压缩包：只要包内任意位置有 LogicMods 文件夹，就把全部内容解压到 Paks\LogicMods
        /// （去掉 LogicMods 之前的目录前缀）；没有 LogicMods 时按调用方默认目录安装。
        /// 所有 .txt 说明文档会被跳过（相当于自动删除），不写入磁盘。
        /// </summary>
        public static string ExtractModArchive(string archivePath, string pakRoot, string defaultDestination, bool defaultToLogicMods, out int removedTxt)
        {
            removedTxt = 0;
            var partsList = new List<string[]>();
            using var archive = ArchiveFactory.Open(archivePath);
            var entries = archive.Entries.ToList();
            bool hasLogicMods = false;
            foreach (var entry in entries)
            {
                if (entry.IsDirectory) continue;
                var parts = (entry.Key ?? "").Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                partsList.Add(parts);
                if (parts.Any(p => p.Equals("LogicMods", StringComparison.OrdinalIgnoreCase))) hasLogicMods = true;
            }
            bool toLogicMods = hasLogicMods || defaultToLogicMods;
            string destination = toLogicMods ? Path.Combine(pakRoot, "LogicMods") : defaultDestination;
            Directory.CreateDirectory(destination);
            var root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            int index = 0;
            foreach (var entry in entries)
            {
                var parts = partsList[index++];
                if (parts.Length == 0) continue;
                string[] relativeParts = parts;
                if (hasLogicMods)
                {
                    int logicAt = Array.FindIndex(parts, p => p.Equals("LogicMods", StringComparison.OrdinalIgnoreCase));
                    // 位于 LogicMods 内部的文件去掉 LogicMods 及之前的前缀；包内其它文件也统一放进 LogicMods。
                    relativeParts = logicAt >= 0 ? parts.Skip(logicAt + 1).ToArray() : parts;
                }
                if (relativeParts.Length == 0) continue;
                var relative = string.Join("/", relativeParts);
                if (relative.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                {
                    removedTxt++;
                    continue;
                }
                var target = Path.GetFullPath(Path.Combine(destination, relative));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.OpenEntryStream();
                using var output = File.Create(target);
                input.CopyTo(output);
            }
            return destination;
        }

        public static void ExtractToDirectory(string archivePath, string destination)
        {
            Directory.CreateDirectory(destination);
            var root = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            using var archive = ArchiveFactory.Open(archivePath);
            foreach (var entry in archive.Entries)
            {
                if (entry.IsDirectory) continue;
                var relative = (entry.Key ?? "").Replace('\\', '/');
                if (string.IsNullOrWhiteSpace(relative)) continue;
                var target = Path.GetFullPath(Path.Combine(destination, relative));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                using var input = entry.OpenEntryStream();
                using var output = File.Create(target);
                input.CopyTo(output);
            }
        }
    }
}
