using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ETBTool.Utils
{
    public sealed class PlayerRecord
    {
        public string Key { get; set; } = "";
        public float Sanity { get; set; } = 100f;
        public List<string> Inventory { get; set; } = new();
    }

    /// <summary>
    /// 读取/修改 Escape the Backrooms 多人存档的 PlayerData：
    /// 玩家 SteamID、Sanity 浮点值和 12 格 Inventory 物品。
    /// 只改这些字段的原始字节，保留存档其它内容。
    /// </summary>
    public static class UE4PlayerData
    {
        private const string SanityPrefix = "Sanity_";
        private const string InventoryPrefix = "Inventory_";
        private const int InventorySlots = 12;

        private sealed class Slot
        {
            public PlayerRecord Record { get; } = new();
            public int SanityValueOffset = -1;
            public int SanitySizeOffset = -1;
            public int InventoryValueStart = -1;
            public int InventoryValueEnd = -1;
            public int InventorySizeOffset = -1;
            public int InventoryCount;
        }

        public static List<PlayerRecord> Read(string savePath, out string error)
        {
            error = "";
            try
            {
                var data = File.ReadAllBytes(savePath);
                if (!TryParse(data, out var slots, out error, out _)) return new List<PlayerRecord>();
                return slots.Select(x => x.Record).ToList();
            }
            catch (Exception ex) { error = ex.Message; return new List<PlayerRecord>(); }
        }

        public static bool Save(string savePath, string playerKey, IReadOnlyList<string>? inventory, float? sanity, out string error)
        {
            error = "";
            try
            {
                if (!File.Exists(savePath)) throw new FileNotFoundException("存档文件不存在", savePath);
                var data = File.ReadAllBytes(savePath);
                if (!TryParse(data, out var slots, out error, out int playerDataSizePos)) return false;
                var slot = slots.FirstOrDefault(x => x.Record.Key == playerKey);
                if (slot == null) throw new InvalidDataException("找不到该玩家记录");

                var patches = new List<(int start, int end, int sizePos, byte[] bytes)>();
                if (inventory != null)
                {
                    int count = Math.Max(InventorySlots, slot.InventoryCount);
                    if (inventory.Count > count) throw new InvalidDataException($"背包最多 {count} 格");
                    if (slot.InventoryValueStart < 0 || slot.InventoryValueEnd < 0 || slot.InventorySizeOffset < 0)
                        throw new InvalidDataException("该存档没有可编辑的 Inventory 数组");
                    var payload = BuildInventoryPayload(inventory, count);
                    patches.Add((slot.InventoryValueStart, slot.InventoryValueEnd, slot.InventorySizeOffset, payload));
                }
                if (sanity.HasValue)
                {
                    if (slot.SanityValueOffset < 0) throw new InvalidDataException("该存档没有可编辑的 Sanity 字段");
                    float value = Math.Clamp(sanity.Value, 0f, 100f);
                    var bytes = new byte[4];
                    BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
                    patches.Add((slot.SanityValueOffset, slot.SanityValueOffset + 4, slot.SanitySizeOffset, bytes));
                }
                if (patches.Count == 0) return true;

                // 从后往前替换，避免前面的长度变化影响后面的偏移。
                var result = data;
                foreach (var patch in patches.OrderByDescending(x => x.start))
                {
                    var merged = new byte[result.Length - (patch.end - patch.start) + patch.bytes.Length];
                    Buffer.BlockCopy(result, 0, merged, 0, patch.start);
                    Buffer.BlockCopy(patch.bytes, 0, merged, patch.start, patch.bytes.Length);
                    Buffer.BlockCopy(result, patch.end, merged, patch.start + patch.bytes.Length, result.Length - patch.end);
                    if (patch.sizePos >= 0)
                        BinaryPrimitives.WriteInt64LittleEndian(merged.AsSpan(patch.sizePos), patch.bytes.Length);
                    result = merged;
                }
                // Inventory 数组增删物品会改变 PlayerData 的总长度；
                // 必须同步更新顶层 PlayerData MapProperty 的 size，否则父级边界错位。
                int delta = result.Length - data.Length;
                if (delta != 0 && playerDataSizePos >= 0)
                {
                    long oldSize = BinaryPrimitives.ReadInt64LittleEndian(result.AsSpan(playerDataSizePos));
                    BinaryPrimitives.WriteInt64LittleEndian(result.AsSpan(playerDataSizePos), oldSize + delta);
                }
                WriteAtomic(savePath, result);
                Logger.Log($"[SaveEditor] {Path.GetFileName(savePath)} 玩家 {playerKey} 数据已更新");
                return true;
            }
            catch (Exception ex) { error = ex.Message; Logger.Log("[SaveEditor] 更新玩家数据失败：" + ex.Message); return false; }
        }

        private static byte[] BuildInventoryPayload(IReadOnlyList<string> items, int count)
        {
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms, Encoding.UTF8, true);
            bw.Write(count);
            for (int i = 0; i < count; i++)
            {
                string name = i < items.Count && !string.IsNullOrWhiteSpace(items[i]) ? items[i].Trim() : "None";
                WriteFString(bw, name);
            }
            bw.Flush();
            return ms.ToArray();
        }

        private static bool TryParse(byte[] data, out List<Slot> slots, out string error, out int playerDataSizePos)
        {
            slots = new List<Slot>();
            error = "";
            playerDataSizePos = -1;
            int pos = 0;
            try
            {
                if (!ReadHeader(data, ref pos)) { error = "不是有效的 GVAS 存档"; return false; }
                while (pos < data.Length)
                {
                    string name = ReadFString(data, ref pos);
                    if (name == "None") break;
                    string type = ReadFString(data, ref pos);
                    long size = ReadInt64(data, ref pos);
                    int sizePos = pos - 8;
                    ReadTagExtras(data, ref pos, type);
                    byte hasGuid = data[pos++];
                    if (hasGuid == 1) pos += 16;
                    if (size < 0 || size > data.Length - pos) throw new InvalidDataException("属性大小异常");
                    int valueStart = pos;
                    int valueEnd = checked(pos + (int)size);
                    if (name == "PlayerData")
                    {
                        if (type != "MapProperty") throw new InvalidDataException("PlayerData 不是 MapProperty");
                        playerDataSizePos = sizePos;
                        ParsePlayerData(data, valueStart, valueEnd, slots);
                    }
                    pos = valueEnd;
                }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        private static void ParsePlayerData(byte[] data, int start, int end, List<Slot> slots)
        {
            int p = start;
            int removed = ReadInt32(data, ref p);
            for (int i = 0; i < removed; i++) ReadFString(data, ref p);
            int count = ReadInt32(data, ref p);
            if (count < 0 || count > 64) throw new InvalidDataException("PlayerData 数量异常");
            for (int i = 0; i < count; i++)
            {
                string key = ReadFString(data, ref p);
                var slot = new Slot { Record = { Key = key, Sanity = 100f, Inventory = new List<string>() } };
                while (p < end)
                {
                    string fname = ReadFString(data, ref p);
                    if (fname == "None") break;
                    string ftype = ReadFString(data, ref p);
                    long fsize = ReadInt64(data, ref p);
                    int fsizePos = p - 8;
                    string inner = "";
                    if (ftype == "MapProperty") { ReadFString(data, ref p); ReadFString(data, ref p); }
                    else if (ftype is "ArrayProperty" or "SetProperty" or "ByteProperty" or "EnumProperty") inner = ReadFString(data, ref p);
                    else if (ftype == "StructProperty") { ReadFString(data, ref p); p += 16; }
                    else if (ftype == "BoolProperty") p += 1;
                    byte hasGuid = data[p++];
                    if (hasGuid == 1) p += 16;
                    if (fsize < 0 || fsize > data.Length - p) throw new InvalidDataException("玩家属性大小异常");
                    int fstart = p;
                    int fend = checked(p + (int)fsize);
                    if (fname.StartsWith(SanityPrefix, StringComparison.Ordinal) && ftype == "FloatProperty" && fsize == 4)
                    {
                        slot.Record.Sanity = BitConverter.ToSingle(data, fstart);
                        slot.SanityValueOffset = fstart;
                        slot.SanitySizeOffset = fsizePos;
                    }
                    else if (fname.StartsWith(InventoryPrefix, StringComparison.Ordinal) && ftype == "ArrayProperty" && inner == "NameProperty")
                    {
                        int ap = fstart;
                        int n = ReadInt32(data, ref ap);
                        if (n < 0 || n > 256) throw new InvalidDataException("背包格数异常");
                        var names = new List<string>();
                        for (int j = 0; j < n; j++) names.Add(ReadFString(data, ref ap));
                        slot.Record.Inventory = names;
                        slot.InventoryValueStart = fstart;
                        slot.InventoryValueEnd = fend;
                        slot.InventorySizeOffset = fsizePos;
                        slot.InventoryCount = n;
                    }
                    p = fend;
                }
                if (!string.Equals(key, "ERROR, BAD UNIQUE NET ID", StringComparison.Ordinal))
                    slots.Add(slot);
            }
        }

        private static void ReadTagExtras(byte[] data, ref int pos, string type)
        {
            if (type == "MapProperty") { ReadFString(data, ref pos); ReadFString(data, ref pos); }
            else if (type is "ArrayProperty" or "SetProperty" or "ByteProperty" or "EnumProperty") ReadFString(data, ref pos);
            else if (type == "StructProperty") { ReadFString(data, ref pos); pos += 16; }
            else if (type == "BoolProperty") pos += 1;
            else if (type is "IntProperty" or "Int64Property" or "UInt32Property" or "UInt64Property" or "FloatProperty" or "DoubleProperty" or "StrProperty" or "NameProperty" or "TextProperty" or "ObjectProperty" or "SoftObjectProperty") { }
            else throw new InvalidDataException("不支持的属性类型：" + type);
        }

        private static bool ReadHeader(byte[] data, ref int pos)
        {
            if (data.Length < 24 || BitConverter.ToUInt32(data, 0) != 0x53415647) return false;
            pos = 4;
            int version = ReadInt32(data, ref pos);
            if (version != 2) return false;
            ReadInt32(data, ref pos);
            pos += 10;
            ReadFString(data, ref pos);
            if (ReadInt32(data, ref pos) != 3) return false;
            int customCount = ReadInt32(data, ref pos);
            if (customCount < 0 || customCount > 4096) return false;
            pos += customCount * 20;
            ReadFString(data, ref pos);
            return true;
        }

        private static int ReadInt32(byte[] d, ref int p) { Need(d, p, 4); int v = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(p)); p += 4; return v; }
        private static long ReadInt64(byte[] d, ref int p) { Need(d, p, 8); long v = BinaryPrimitives.ReadInt64LittleEndian(d.AsSpan(p)); p += 8; return v; }
        private static void Need(byte[] d, int p, int n) { if (p < 0 || n < 0 || p + n > d.Length) throw new EndOfStreamException(); }

        private static string ReadFString(byte[] data, ref int pos)
        {
            int length = ReadInt32(data, ref pos);
            if (length == 0) return "";
            if (length == int.MinValue || Math.Abs(length) > 1024 * 1024) throw new InvalidDataException("FString 长度异常");
            bool wide = length < 0;
            int chars = Math.Abs(length);
            int bytes = checked(chars * (wide ? 2 : 1));
            Need(data, pos, bytes);
            string text = wide ? Encoding.Unicode.GetString(data, pos, bytes) : Encoding.UTF8.GetString(data, pos, bytes);
            pos += bytes;
            if (text.EndsWith('\0')) text = text.Substring(0, text.Length - 1);
            return text;
        }

        private static void WriteFString(BinaryWriter bw, string value)
        {
            if (value.Length == 0) { bw.Write(0); return; }
            bool wide = value.Any(c => c > 0x7F);
            if (wide) { bw.Write(-(value.Length + 1)); bw.Write(Encoding.Unicode.GetBytes(value + "\0")); }
            else { var bytes = Encoding.UTF8.GetBytes(value + "\0"); bw.Write(bytes.Length); bw.Write(bytes); }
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
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }
    }
}
