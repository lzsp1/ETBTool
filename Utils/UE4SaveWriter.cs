using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ETBTool.Utils
{
    /// <summary>
    /// 对 UE4 GVAS 存档做“保留其它字节”的最小修改：
    /// 1) 从 MAINSAVE 的 SaveDisplayNamesLookup 移除已不存在/已删除的存档名称；
    /// 2) 修改单个 MULTIPLAYER 存档的 CurrentLevel。
    /// 不改动 MissionData/PlayerData 等其它属性。
    /// </summary>
    public static class UE4SaveWriter
    {
        private static readonly string[] SaveExts = { ".sav", ".sav1", ".sav2", ".sav3" };
        private const string MainSaveName = "MAINSAVE.sav";
        private const string DisplayMapName = "SaveDisplayNamesLookup";
        private const string CurrentLevelName = "CurrentLevel";

        public static int RemoveStaleDisplayNames(string saveDir, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrWhiteSpace(saveDir) || !Directory.Exists(saveDir)) return 0;
                var mainPath = Path.Combine(saveDir, MainSaveName);
                if (!File.Exists(mainPath)) return 0;
                var data = File.ReadAllBytes(mainPath);
                var result = RemoveDisplayNamesCore(data, saveDir, out var removed);
                if (removed == 0 || result == null) return 0;
                WriteAtomic(mainPath, result);
                Logger.Log($"[SaveRegistry] 已清理 {removed} 个失效的存档名称索引");
                return removed;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Logger.Log($"[SaveRegistry] 清理失效名称失败：{ex.Message}");
                return -1;
            }
        }

        /// <summary>创建存档后，把新存档登记到 MAINSAVE 的 SaveDisplayNamesLookup。</summary>
        public static bool AddDisplayName(string saveDir, string slotKey, string displayName, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrWhiteSpace(saveDir) || !Directory.Exists(saveDir)) throw new DirectoryNotFoundException("存档目录不存在");
                var mainPath = Path.Combine(saveDir, MainSaveName);
                if (!File.Exists(mainPath)) throw new FileNotFoundException("MAINSAVE.sav 不存在，请先启动一次游戏生成它", mainPath);
                string key = Path.GetFileNameWithoutExtension(slotKey);
                var data = File.ReadAllBytes(mainPath);
                var result = UpsertDisplayNameCore(data, key, displayName, out error);
                if (result == null || error != "") return false;
                WriteAtomic(mainPath, result);
                Logger.Log($"[SaveRegistry] 已登记存档名称：{key} -> {displayName}");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Logger.Log($"[SaveRegistry] 登记存档名称失败：{ex.Message}");
                return false;
            }
        }

        private static byte[]? UpsertDisplayNameCore(byte[] data, string slotKey, string displayName, out string error)
        {
            error = "";
            int pos = 0;
            try
            {
                if (!ReadHeader(data, ref pos)) { error = "不是有效的 GVAS 存档"; return null; }
                while (pos < data.Length)
                {
                    string name = ReadFString(data, ref pos);
                    if (name == "None") break;
                    string type = ReadFString(data, ref pos);
                    long size = ReadInt64(data, ref pos);
                    int sizePos = pos - 8;
                    if (type == "MapProperty") { ReadFString(data, ref pos); ReadFString(data, ref pos); }
                    else if (type is "ArrayProperty" or "SetProperty" or "ByteProperty" or "EnumProperty") ReadFString(data, ref pos);
                    else if (type == "StructProperty") { ReadFString(data, ref pos); pos += 16; }
                    else if (type == "BoolProperty") pos += 1;
                    byte hasGuid = data[pos++];
                    if (hasGuid == 1) pos += 16;
                    if (size < 0 || size > data.Length - pos) throw new InvalidDataException("属性大小异常");
                    int valueStart = pos;
                    int valueEnd = checked(pos + (int)size);
                    if (name != DisplayMapName) { pos = valueEnd; continue; }
                    if (type != "MapProperty") { error = "显示名索引不是 MapProperty"; return null; }

                    int p = valueStart;
                    int removedCount = ReadInt32(data, ref p);
                    var removed = new List<string>();
                    for (int i = 0; i < removedCount; i++) removed.Add(ReadFString(data, ref p));
                    int count = ReadInt32(data, ref p);
                    var entries = new List<(string key, string value)>();
                    bool replaced = false;
                    for (int i = 0; i < count; i++)
                    {
                        string k = ReadFString(data, ref p);
                        string v = ReadFString(data, ref p);
                        if (string.Equals(k, slotKey, StringComparison.Ordinal))
                        {
                            entries.Add((k, displayName));
                            replaced = true;
                        }
                        else entries.Add((k, v));
                    }
                    if (!replaced) entries.Add((slotKey, displayName));
                    var payload = BuildDisplayNamePayload(removed, entries);
                    var merged = new byte[data.Length - (valueEnd - valueStart) + payload.Length];
                    Buffer.BlockCopy(data, 0, merged, 0, valueStart);
                    Buffer.BlockCopy(payload, 0, merged, valueStart, payload.Length);
                    Buffer.BlockCopy(data, valueEnd, merged, valueStart + payload.Length, data.Length - valueEnd);
                    WriteInt64(merged, sizePos, payload.Length);
                    return merged;
                }
                error = "MAINSAVE 中没有 SaveDisplayNamesLookup";
                return null;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        /// <summary>
        /// 解锁全部枢纽门：参考 ETBSaveManager 的 unlock_all_hub_doors。
        /// 将 LevelsCompleted 中每条记录的 Bool 字段（HasCompleted / HasUnlockedHub 等）设为 true，
        /// 并补齐缺失的 HUB_DOOR_LEVELS 关卡记录；只改 LevelsCompleted，不动玩家与当前关卡。
        /// </summary>
        public static bool UnlockAllHubDoors(string savePath, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(savePath)) throw new FileNotFoundException("存档文件不存在", savePath);
                var data = File.ReadAllBytes(savePath);
                var result = UnlockAllHubDoorsCore(data, out error, out int added, out int existingCount);
                if (result == null || error != "") return false;
                WriteAtomic(savePath, result);
                Logger.Log($"[SaveEditor] 已解锁全部枢纽门：{Path.GetFileName(savePath)}（原 {existingCount} 条，新增 {added} 条）");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Logger.Log("[SaveEditor] 解锁枢纽门失败：" + ex.Message);
                return false;
            }
        }

        private static byte[]? UnlockAllHubDoorsCore(byte[] data, out string error, out int added, out int existingCount)
        {
            error = ""; added = 0; existingCount = 0;
            int pos = 0;
            try
            {
                if (!ReadHeader(data, ref pos)) { error = "不是有效的 GVAS 存档"; return null; }
                int rootNonePos = -1, levelsStart = -1, levelsEnd = -1, levelsSizePos = -1;
                string levelsType = "";
                while (pos < data.Length)
                {
                    int entryStart = pos;
                    string name = ReadFString(data, ref pos);
                    if (name == "None") { rootNonePos = entryStart; break; }
                    string type = ReadFString(data, ref pos);
                    long size = ReadInt64(data, ref pos);
                    int sizePos = pos - 8;
                    if (type == "MapProperty") { ReadFString(data, ref pos); ReadFString(data, ref pos); }
                    else if (type is "ArrayProperty" or "SetProperty" or "ByteProperty" or "EnumProperty") ReadFString(data, ref pos);
                    else if (type == "StructProperty") { ReadFString(data, ref pos); pos += 16; }
                    else if (type == "BoolProperty") pos += 1;
                    byte hasGuid = data[pos++];
                    if (hasGuid == 1) pos += 16;
                    if (size < 0 || size > data.Length - pos) throw new InvalidDataException("属性大小异常");
                    int valueStart = pos;
                    int valueEnd = checked(pos + (int)size);
                    if (name == "LevelsCompleted") { levelsType = type; levelsStart = valueStart; levelsEnd = valueEnd; levelsSizePos = sizePos; }
                    pos = valueEnd;
                }
                if (rootNonePos < 0) { error = "GVAS 缺少结束标记"; return null; }

                // LevelsCompleted 不存在：在根 None 之前插入完整的新数组（count + 一个 Struct 标签 + 各元素体）。
                if (levelsStart < 0)
                {
                    var newPayload = BuildUnlockedHubPayload(new List<byte[]>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase), null, 0, out added);
                    using var propMs = new MemoryStream();
                    using (var pw = new BinaryWriter(propMs, Encoding.UTF8, true))
                    {
                        WriteFString(pw, "LevelsCompleted"); WriteFString(pw, "ArrayProperty"); pw.Write((long)newPayload.Length);
                        WriteFString(pw, "StructProperty"); pw.Write((byte)0); pw.Write(newPayload);
                    }
                    var prop = propMs.ToArray();
                    var mergedMissing = new byte[data.Length + prop.Length];
                    Buffer.BlockCopy(data, 0, mergedMissing, 0, rootNonePos);
                    Buffer.BlockCopy(prop, 0, mergedMissing, rootNonePos, prop.Length);
                    Buffer.BlockCopy(data, rootNonePos, mergedMissing, rootNonePos + prop.Length, data.Length - rootNonePos);
                    return mergedMissing;
                }

                if (levelsType != "ArrayProperty") { error = "LevelsCompleted 不是 ArrayProperty，无法解锁"; return null; }
                int p = levelsStart;
                int count = ReadInt32(data, ref p);
                if (count < 0 || count > 2048) throw new InvalidDataException("LevelsCompleted 数量异常");

                // 真实存档格式：count 之后只有一个 StructProperty 标签，标签的 size 覆盖所有元素体；
                // 每个元素体是连续字段 + None，全部依次排在标签体里。
                int tagStart = p;
                string tagName = ReadFString(data, ref p);
                if (tagName != "LevelsCompleted") throw new InvalidDataException("LevelsCompleted 标签名称异常");
                string tagType = ReadFString(data, ref p);
                if (tagType != "StructProperty") throw new InvalidDataException("LevelsCompleted 元素不是 StructProperty");
                long tagSize = ReadInt64(data, ref p);
                int tagSizePos = p - 8;
                ReadFString(data, ref p); // S_LevelStats
                p += 16;
                byte tagHasGuid = data[p++];
                if (tagHasGuid == 1) p += 16;
                int bodyStart = p;
                int bodyEnd = checked(p + (int)tagSize);
                if (bodyEnd != levelsEnd) throw new InvalidDataException("LevelsCompleted 结构长度异常");
                var tagHeader = new byte[bodyStart - tagStart];
                Buffer.BlockCopy(data, tagStart, tagHeader, 0, tagHeader.Length);
                int tagSizeOffset = tagSizePos - tagStart;

                var elements = new List<byte[]>();
                var existingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int q = bodyStart;
                for (int i = 0; i < count; i++)
                {
                    int elementStart = q;
                    var boolPositions = new List<int>();
                    string levelName = "";
                    while (q < bodyEnd)
                    {
                        string fn = ReadFString(data, ref q);
                        if (fn == "None") break;
                        string ft = ReadFString(data, ref q);
                        long fs = ReadInt64(data, ref q);
                        if (ft == "MapProperty") { ReadFString(data, ref q); ReadFString(data, ref q); }
                        else if (ft is "ArrayProperty" or "SetProperty" or "ByteProperty" or "EnumProperty") ReadFString(data, ref q);
                        else if (ft == "StructProperty") { ReadFString(data, ref q); q += 16; }
                        else if (ft == "BoolProperty") { boolPositions.Add(q); q += 1; }
                        byte fg = data[q++];
                        if (fg == 1) q += 16;
                        if (fs < 0 || fs > bodyEnd - q) throw new InvalidDataException("关卡字段大小异常");
                        int fstart = q;
                        int fend = checked(q + (int)fs);
                        if (fn.StartsWith("LevelName", StringComparison.Ordinal) && ft == "NameProperty")
                        {
                            int np = fstart;
                            levelName = ReadFString(data, ref np);
                        }
                        q = fend;
                    }
                    if (q > bodyEnd) throw new InvalidDataException("关卡体越界");
                    if (levelName.Length > 0) existingKeys.Add(levelName);
                    var blob = new byte[q - elementStart];
                    Buffer.BlockCopy(data, elementStart, blob, 0, blob.Length);
                    foreach (int bp in boolPositions)
                    {
                        int rel = bp - elementStart;
                        if (rel >= 0 && rel < blob.Length) blob[rel] = 1;
                    }
                    elements.Add(blob);
                }
                if (q != bodyEnd) throw new InvalidDataException("LevelsCompleted 元素数量与长度不一致");
                existingCount = elements.Count;

                var payload = BuildUnlockedHubPayload(elements, existingKeys, tagHeader, tagSizeOffset, out added);
                var merged = new byte[data.Length - (levelsEnd - levelsStart) + payload.Length];
                Buffer.BlockCopy(data, 0, merged, 0, levelsStart);
                Buffer.BlockCopy(payload, 0, merged, levelsStart, payload.Length);
                Buffer.BlockCopy(data, levelsEnd, merged, levelsStart + payload.Length, data.Length - levelsEnd);
                WriteInt64(merged, levelsSizePos, payload.Length);
                return merged;
            }
            catch (Exception ex) { error = ex.Message; return null; }
        }

        private static byte[] BuildUnlockedHubPayload(List<byte[]> elements, HashSet<string> existingKeys,
            byte[]? tagHeader, int tagSizeOffset, out int added)
        {
            added = 0;
            foreach (var (display, key) in UE4NewSave.HubDoorLevels)
            {
                if (existingKeys.Contains(key)) continue;
                elements.Add(UE4NewSave.BuildLevelBodyBytes(display, key, true));
                existingKeys.Add(key);
                added++;
            }
            int total = elements.Sum(e => e.Length);
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, true))
            {
                bw.Write(elements.Count);
                if (tagHeader != null)
                {
                    var header = (byte[])tagHeader.Clone();
                    WriteInt64(header, tagSizeOffset, total);
                    bw.Write(header);
                }
                else
                {
                    WriteFString(bw, "LevelsCompleted"); WriteFString(bw, "StructProperty"); bw.Write((long)total);
                    WriteFString(bw, "S_LevelStats"); bw.Write(GuidBytes("06e675d4-4bbd-2e16-2f43-dbb447d5d692")); bw.Write((byte)0);
                }
                foreach (var e in elements) bw.Write(e);
            }
            return ms.ToArray();
        }

        private static byte[] GuidBytes(string guid)
        {
            string hex = guid.Replace("-", "");
            var result = new byte[16];
            for (int i = 0; i < 4; i++)
                Buffer.BlockCopy(BitConverter.GetBytes(Convert.ToUInt32(hex.Substring(i * 8, 8), 16)), 0, result, i * 4, 4);
            return result;
        }

        public static bool SetCurrentLevel(string savePath, string levelKey, out string error)
        {
            error = "";
            try
            {
                if (string.IsNullOrWhiteSpace(levelKey) || !Regex.IsMatch(levelKey, @"^[A-Za-z0-9_]+$"))
                    throw new InvalidDataException("关卡名称无效");
                if (!File.Exists(savePath)) throw new FileNotFoundException("存档文件不存在", savePath);
                var data = File.ReadAllBytes(savePath);
                var result = PatchCurrentLevelCore(data, levelKey, out error);
                if (result == null || error != "") return false;
                WriteAtomic(savePath, result);
                Logger.Log($"[SaveEditor] {Path.GetFileName(savePath)} 当前关卡设置为 {levelKey}");
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Logger.Log($"[SaveEditor] 设置关卡失败：{ex.Message}");
                return false;
            }
        }

        private static byte[]? RemoveDisplayNamesCore(byte[] data, string saveDir, out int removedCount)
        {
            removedCount = 0;
            int pos = 0;
            try
            {
                if (!ReadHeader(data, ref pos)) return null;
                var result = data;
                while (pos < data.Length)
                {
                    string name = ReadFString(result, ref pos);
                    if (name == "None") break;
                    string type = ReadFString(result, ref pos);
                    long size = ReadInt64(result, ref pos);
                    int sizePos = pos - 8;
                    if (type == "MapProperty") { ReadFString(result, ref pos); ReadFString(result, ref pos); }
                    else if (type is "ArrayProperty" or "SetProperty" or "ByteProperty" or "EnumProperty") ReadFString(result, ref pos);
                    else if (type == "StructProperty") { ReadFString(result, ref pos); pos += 16; }
                    else if (type == "BoolProperty") pos += 1;
                    byte hasGuid = result[pos++];
                    if (hasGuid == 1) pos += 16;
                    if (size < 0 || size > result.Length - pos) throw new InvalidDataException("属性大小异常");
                    int valueStart = pos;
                    int valueEnd = checked(pos + (int)size);
                    if (name != DisplayMapName) { pos = valueEnd; continue; }

                    if (type != "MapProperty") throw new InvalidDataException("显示名索引不是 MapProperty");
                    int p = valueStart;
                    int removedEntries = ReadInt32(result, ref p);
                    var removedStrings = new List<string>();
                    for (int i = 0; i < removedEntries; i++) removedStrings.Add(ReadFString(result, ref p));
                    int count = ReadInt32(result, ref p);
                    var kept = new List<(string key, string value)>();
                    for (int i = 0; i < count; i++)
                    {
                        string key = ReadFString(result, ref p);
                        string value = ReadFString(result, ref p);
                        if (ShouldKeep(key, saveDir)) kept.Add((key, value)); else removedCount++;
                    }
                    if (removedCount == 0) return null;
                    var payload = BuildDisplayNamePayload(removedStrings, kept);
                    var merged = new byte[result.Length - (valueEnd - valueStart) + payload.Length];
                    Buffer.BlockCopy(result, 0, merged, 0, valueStart);
                    Buffer.BlockCopy(payload, 0, merged, valueStart, payload.Length);
                    Buffer.BlockCopy(result, valueEnd, merged, valueStart + payload.Length, result.Length - valueEnd);
                    WriteInt64(merged, sizePos, payload.Length);
                    return merged;
                }
                return null;
            }
            catch (Exception ex)
            {
                Logger.Log($"[SaveRegistry] MAINSAVE 解析失败：{ex.Message}");
                return null;
            }
        }

        private static bool ShouldKeep(string key, string saveDir)
        {
            string baseKey = Path.GetFileNameWithoutExtension(key);
            if (!baseKey.StartsWith("MULTIPLAYER_", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var ext in SaveExts)
                if (File.Exists(Path.Combine(saveDir, baseKey + ext))) return true;
            return false;
        }

        private static byte[] BuildDisplayNamePayload(List<string> removed, List<(string key, string value)> entries)
        {
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms, Encoding.UTF8, true);
            bw.Write(removed.Count);
            foreach (var s in removed) WriteFString(bw, s);
            bw.Write(entries.Count);
            foreach (var (key, value) in entries) { WriteFString(bw, key); WriteFString(bw, value); }
            bw.Flush();
            return ms.ToArray();
        }

        private static byte[]? PatchCurrentLevelCore(byte[] data, string newLevel, out string error)
        {
            error = "";
            int pos = 0;
            try
            {
                if (!ReadHeader(data, ref pos)) { error = "不是有效的 GVAS 存档"; return null; }
                while (pos < data.Length)
                {
                    string name = ReadFString(data, ref pos);
                    if (name == "None") break;
                    string type = ReadFString(data, ref pos);
                    long size = ReadInt64(data, ref pos);
                    int sizePos = pos - 8;
                    if (type == "MapProperty") { ReadFString(data, ref pos); ReadFString(data, ref pos); }
                    else if (type is "ArrayProperty" or "SetProperty" or "ByteProperty" or "EnumProperty") ReadFString(data, ref pos);
                    else if (type == "StructProperty") { ReadFString(data, ref pos); pos += 16; }
                    else if (type == "BoolProperty") pos += 1;
                    byte hasGuid = data[pos++];
                    if (hasGuid == 1) pos += 16;
                    if (size < 0 || size > data.Length - pos) throw new InvalidDataException("属性大小异常");
                    int valueStart = pos;
                    int valueEnd = checked(pos + (int)size);
                    if (name != CurrentLevelName) { pos = valueEnd; continue; }
                    if (type != "NameProperty") { error = "CurrentLevel 不是 NameProperty"; return null; }
                    int vp = valueStart;
                    string old = ReadFString(data, ref vp);
                    int oldLen = vp - valueStart;
                    if (old == newLevel) return data;
                    var encoded = EncodeFString(newLevel);
                    var merged = new byte[data.Length - oldLen + encoded.Length];
                    Buffer.BlockCopy(data, 0, merged, 0, valueStart);
                    Buffer.BlockCopy(encoded, 0, merged, valueStart, encoded.Length);
                    Buffer.BlockCopy(data, valueEnd, merged, valueStart + encoded.Length, data.Length - valueEnd);
                    WriteInt64(merged, sizePos, size - oldLen + encoded.Length);
                    return merged;
                }
                error = "存档中没有 CurrentLevel 字段";
                return null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        private static bool ReadHeader(byte[] data, ref int pos)
        {
            if (data.Length < 24 || BitConverter.ToUInt32(data, 0) != 0x53415647) return false;
            pos = 4;
            int version = ReadInt32(data, ref pos);
            if (version != 2) return false;
            ReadInt32(data, ref pos); // package version
            pos += 10;
            ReadFString(data, ref pos);
            int customFormat = ReadInt32(data, ref pos);
            if (customFormat != 3) return false;
            int customCount = ReadInt32(data, ref pos);
            if (customCount < 0 || customCount > 4096) return false;
            pos += customCount * 20;
            ReadFString(data, ref pos); // class name
            return true;
        }

        private static int ReadInt32(byte[] d, ref int p) { Need(d, p, 4); int v = BitConverter.ToInt32(d, p); p += 4; return v; }
        private static long ReadInt64(byte[] d, ref int p) { Need(d, p, 8); long v = BitConverter.ToInt64(d, p); p += 8; return v; }
        private static void Need(byte[] d, int p, int n) { if (p < 0 || n < 0 || p + n > d.Length) throw new EndOfStreamException(); }
        private static void WriteInt64(byte[] d, int p, long v) { Need(d, p, 8); Buffer.BlockCopy(BitConverter.GetBytes(v), 0, d, p, 8); }

        private static string ReadFString(byte[] data, ref int pos)
        {
            int length = ReadInt32(data, ref pos);
            if (length == 0) return "";
            if (length == int.MinValue || Math.Abs(length) > 1024 * 1024) throw new InvalidDataException("FString 长度异常");
            bool wide = length < 0;
            int chars = Math.Abs(length);
            int bytes = checked(chars * (wide ? 2 : 1));
            Need(data, pos, bytes);
            string text = wide
                ? Encoding.Unicode.GetString(data, pos, bytes)
                : Encoding.UTF8.GetString(data, pos, bytes);
            pos += bytes;
            int term = wide ? 2 : 1;
            return text.Length > 0 ? text.Substring(0, text.Length - (text.EndsWith('\0') ? 1 : 0)) : "";
        }

        private static byte[] EncodeFString(string value)
        {
            bool wide = value.Any(c => c > 0x7F);
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms, Encoding.UTF8, true);
            if (wide)
            {
                var bytes = Encoding.Unicode.GetBytes(value + "\0");
                bw.Write(-((value.Length + 1)));
                bw.Write(bytes);
            }
            else
            {
                var bytes = Encoding.UTF8.GetBytes(value + "\0");
                bw.Write(bytes.Length);
                bw.Write(bytes);
            }
            bw.Flush();
            return ms.ToArray();
        }

        private static void WriteFString(BinaryWriter bw, string value)
        {
            if (value.Length == 0) { bw.Write(0); return; }
            bool wide = value.Any(c => c > 0x7F);
            if (wide)
            {
                bw.Write(-(value.Length + 1));
                bw.Write(Encoding.Unicode.GetBytes(value + "\0"));
            }
            else
            {
                var bytes = Encoding.UTF8.GetBytes(value + "\0");
                bw.Write(bytes.Length);
                bw.Write(bytes);
            }
        }

        private static void WriteAtomic(string path, byte[] content)
        {
            string backup = path + ".etbtool.bak";
            string temp = path + ".etbtool.tmp";
            try
            {
                if (File.Exists(path)) File.Copy(path, backup, true);
                File.WriteAllBytes(temp, content);
                File.Move(temp, path, true);
            }
            finally
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
            }
        }
    }
}
