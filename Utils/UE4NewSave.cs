using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ETBTool.Utils
{
    /// <summary>
    /// 从零创建 Escape the Backrooms 多人存档。
    /// 结构参考 ETBSaveManager 的 BasicArchive 模板：PlayerData（房主默认背包 / 理智）、
    /// CurrentLevel、Difficulty、LevelsCompleted、MEG 状态；写入后登记 MAINSAVE 显示名称。
    /// </summary>
    public static class UE4NewSave
    {
        public const string PlaceholderHost = "76561198000000000_+_|0000000000000000";

        // 与当前游戏版本一致的 GVAS 头（引擎 4.27、custom version、保存类名），来自一份正常存档。
        private const string HeaderBase64 = @"R1ZBUwIAAAAKAgAABAAbAAIAAAAAABMAAAArK1VFNCtSZWxlYXNlLTQuMjcAAwAAADgAAABOG5On30wIbLkozLPSBxNFAQAAAKf70kDlTEhLdVo4sJ5JTogHAAAA+nr1/INCdlBY5qm5Mi2g/0QAAADtCjERYU1VLqOaZ68sCKHFEQAAAPN6uySDT0ZWwi0vH/+WrUkFAAAAKSOldrVFIwlB2K6Y2GovzwUAAAAHabxfrkDIVYTxZ44/8f9eAQAAABLkJvtNSxUfClVyk3AvHZYDAAAATnzngqVDIzPFE2u08w0xlwAAAAAi1VScvk8mqEYHIZTQgrRhKwAAAOQy2LANT4kft37PrKJK/TYKAAAAKEPG4VNNLKKGjmyjjL0XZAAAAAA8wV43+0jkBvCEALV+cSomBAAAAO1osOTpQpT0C9oxokG7Ri4oAAAAP3T8z4BEsEPfFJGTcyAdFyUAAAC1SSuw6UQgu7cyBKNgA+RSAwAAAFwQ5KS1SaFZxEDFp+7fflQAAAAAyTHIOdxH5loXnESafI4cPgAAAAAzG/B4mE/q6+qEtLmiWrnMDgAAAA84MWbgQ00tJ88JgFqpVmkAAAAAn4v4EvxKdYgM2XymKb06OC0AAABM51p7EExw0phXWKlaKiELDQAAABhpKdfdS9YdqGTinYQ4wTwDAAAAeFKhwv5K57//kBdsVfcdUwEAAADUo6xuwUzsQO2LhrfFj0IJAwAAAN115SknRqPgdtIQnercLCMRAAAAXaZDr0dJ03+OPnOYBbvB2Q8AAADsbCZrj0vHHtnkC6MH/EIJAQAAAGE99w3qRz+i6Yknt5pJQQwBAAAAhhgdYIRPZKze0xaq1sfqDS8AAABoYwjnWEwja3AbOYSRXiYWAQAAANa8/51YAU9JghIh4oiokjwKAAAArNCu8m9B/pp/qmSG/NYm+gEAAAALH08XpUXGtOguP7F9kfvQCgAAAINK+TVsQFji9QkYo3wkEJYpAAAAbsGPtuJCG4tcIVO0/kSIBQEAAAAGheGyws9zQrv0TqUHuot1AQAAADaJ9WS6Qhv9iXKWuk760NUBAAAAJ9gOb5VICaaNmZGcpA4YkAIAAADnnn9xOkmw6TKRs4gHgTgbCAAAAFAyaFSvSJmAlpjIi7f5rfsAAAAAGU0MQ3BJVHFpm2mH5bCQ3w8AAAC9Mv6qFEyVUyVearbd0TIQAQAAAI7hryNYTuFMUsJhjbe+U7kLAAAA6rdipDpOmfQf7MGZsuEkggQAAAC9/bUuEE2sAY/zNoHapZMzBQAAAE81nVAvSeb2soVJpxxjPAcAAAAAQOtWStwR9RB+NNOS52rJsgIAAAAASorXl0ZY6LUZqLq0Rn1IEgAAAIb4eVUfTDqTewi6gy+5YWMCAAAAUr4vYQtAU9qRTw2RfIWxnwEAAAA2eiOkyUHqyvgYoo/zG2hYBAAAAHU/ToBJS4hwBozWpNy2fjwFAAAA8gpo+6NL71m1Gai6PUTIcwIAAAAOt1CZF04atA36zLvWf4FXAQAAAJZRlqv8CNhFjSLXt55WrXgBAAAAMwAAAC9HYW1lL1NhdmVTeXN0ZW0vQlBfTmV3X1NhdmVHYW1lLkJQX05ld19TYXZlR2FtZV9DAA==";

            private static readonly (string Display, string Key)[] MainStoryLevels =
    {
        ("Level 0", "Level0"),
        ("Habitable Zone", "TopFloor"),
        ("Habitable Zone", "MiddleFloor"),
        ("Habitable Zone", "GarageLevel2"),
        ("Habitable Zone", "BottomFloor"),
        ("The Hub", "TheHub"),
        ("Pipe Dreams", "Pipes1"),
        ("Electrical Station", "ElectricalStation"),
        ("Abandoned Office", "Office"),
        ("Terror Hotel", "Hotel"),
        ("Terror Hotel", "Floor3"),
        ("Terror Hotel", "BoilerRoom"),
        ("Pipe Dreams", "Pipes2"),
        ("Level Fun", "LevelFun"),
        ("Afterparty", "L_AfterParty"),
        ("The Poolrooms", "Poolrooms"),
        ("Run for your Life!", "LevelRun"),
        ("The End", "TheEnd"),
    };

    private static readonly (string Display, string Key)[] AllLevels =
    {
        ("Level 0", "Level0"),
        ("Habitable Zone", "TopFloor"),
        ("Habitable Zone", "MiddleFloor"),
        ("Habitable Zone", "GarageLevel2"),
        ("Habitable Zone", "BottomFloor"),
        ("The Hub", "TheHub"),
        ("Pipe Dreams", "Pipes1"),
        ("Electrical Station", "ElectricalStation"),
        ("Abandoned Office", "Office"),
        ("Terror Hotel", "Hotel"),
        ("Terror Hotel", "Floor3"),
        ("Terror Hotel", "BoilerRoom"),
        ("Pipe Dreams", "Pipes2"),
        ("Level Fun", "LevelFun"),
        ("Afterparty", "L_AfterParty"),
        ("The Poolrooms", "Poolrooms"),
        ("Run for your Life!", "LevelRun"),
        ("The End", "TheEnd"),
        ("Level 94", "Level94"),
        ("Level 94", "AnimatedKingdom"),
        ("Lights Out", "LightsOut"),
        ("Thalassophobia", "OceanMap"),
        ("Cave System", "CaveLevel"),
        ("Level 188", "Level05"),
        ("Level 9", "Level9"),
        ("Level 9", "AbandonedBase"),
        ("Level 10", "Level10"),
        ("Level 3999", "Level3999"),
        ("Level 0.2", "Level07"),
        ("Snackrooms", "Snackrooms"),
        ("Level !~!", "LevelDash"),
        ("Level 188 Expanded", "Level188_Expanded"),
        ("The Poolrooms Expanded", "Poolrooms_Expanded"),
        ("The Poolrooms Expanded", "WaterPark_Level01_P"),
        ("The Poolrooms Expanded", "WaterPark_Level02_P"),
        ("The Poolrooms Expanded", "WaterPark_Level03_P"),
        ("Level Fun Expanded", "LevelFun_Expanded"),
        ("Level Fun Expanded", "Zone1_Modified"),
        ("Level Fun Expanded", "Zone2_Modified"),
        ("Level Fun Expanded", "Zone3_Baked"),
        ("Level Fun Expanded", "Zone4"),
        ("Level 298", "LD_WinterPark"),
        ("Level B25 - Furniture Store", "L_B25"),
        ("Level 52", "Level52"),
        ("Level 55.1", "TunnelLevel"),
    };


        // 与 ETBSaveManager 的 HUB_DOOR_LEVELS 保持一致：解锁全部枢纽门时补齐这些关卡记录。
        internal static readonly (string Display, string Key)[] HubDoorLevels =
        {
            ("Level 0", "Level0"), ("Habitable Zone", "TopFloor"), ("Habitable Zone", "MiddleFloor"),
            ("Habitable Zone", "GarageLevel2"), ("Habitable Zone", "BottomFloor"), ("The Hub", "TheHub"),
            ("Pipe Dreams", "Pipes"), ("Electrical Station", "ElectricalStation"), ("Abandoned Office", "Office"),
            ("Terror Hotel", "Hotel"), ("Terror Hotel", "Floor3"), ("Terror Hotel", "BoilerRoom"),
            ("Level Fun", "LevelFun"), ("Afterparty", "L_AfterParty"), ("The Poolrooms", "Poolrooms"),
            ("Run for your Life!", "LevelRun"), ("The End", "TheEnd"), ("Level 94", "Level94"),
            ("Level 94", "AnimatedKingdom"), ("Lights Out", "LightsOut"), ("Thalassophobia", "OceanMap"),
            ("Cave System", "CaveLevel"), ("Level 188", "Level05"), ("Level 9", "Level9"),
            ("Level 9", "AbandonedBase"), ("Level 10", "Level10"), ("Level 3999", "Level3999"),
            ("Level 0.2", "Level07"), ("Snackrooms", "Snackrooms"), ("Level !~!", "LevelDash"),
            ("Level 188 Expanded", "Level188_Expanded"), ("The Poolrooms Expanded", "Poolrooms_Expanded"),
            ("Level Fun Expanded", "LevelFun_Expanded"), ("Level 298", "LD_WinterPark"),
            ("Level B25 - Furniture Store", "L_B25"), ("Level 52", "Level52"),
            ("Level 55.1", "TunnelLevel"), ("LP_LevelPlasticMariana", "LP_LevelPlasticMariana"),
        };

        /// <summary>生成 LevelsCompleted 数组里的一个 StructProperty 元素（供解锁枢纽门补齐缺失关卡）。</summary>
        /// <summary>生成 LevelsCompleted 数组中一个元素的结构体内容（字段 + None，不含数组层的 StructProperty 标签）。</summary>
        internal static byte[] BuildLevelBodyBytes(string display, string key, bool completed)
        {
            using var fields = new MemoryStream();
            using (var f = new BinaryWriter(fields, Encoding.UTF8, true))
            {
                WriteStrProp(f, "DisplayName_24_E62A59304187EE5783D725B3DCDE520C", display);
                WriteBoolProp(f, "HasCompleted_4_EA1ED1B4409DB7F46F5846B1CB695EF3", completed);
                WriteBoolProp(f, "HasUnlockedHub_21_7FD307464C90A6868642B3AEBCDA508D", completed);
                WriteNameProp(f, "LevelName_8_4C45C1AA462CC6194F50ADAADFB106A8", key);
                WriteFloatProp(f, "Time_2_59B2BD3A4F00EEBB9DEECCA10EEA1022", -1f);
                WriteWorldProp(f);
                WriteFString(f, "None");
            }
            return fields.ToArray();
        }

        private static readonly string[] SaveExts = { ".sav", ".sav1", ".sav2", ".sav3" };

        public static string ResolveHostKey(string saveDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(saveDir) || !Directory.Exists(saveDir)) return PlaceholderHost;
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                var order = new List<string>();
                foreach (var file in Directory.GetFiles(saveDir, "MULTIPLAYER_*.sav").OrderByDescending(File.GetLastWriteTimeUtc))
                {
                    var players = UE4PlayerData.Read(file, out _);
                    var first = players.FirstOrDefault()?.Key;
                    if (string.IsNullOrWhiteSpace(first) || first.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!counts.ContainsKey(first)) { counts[first] = 0; order.Add(first); }
                    counts[first]++;
                }
                return order.OrderByDescending(k => counts[k]).FirstOrDefault() ?? PlaceholderHost;
            }
            catch { return PlaceholderHost; }
        }

        public static string DifficultyLabel(string difficulty) => difficulty switch
        {
            "Easy" => "E_Difficulty::NewEnumerator0",
            "Hard" => "E_Difficulty::NewEnumerator1",
            "Nightmare" => "E_Difficulty::NewEnumerator2",
            _ => "E_Difficulty::NewEnumerator0"
        };

        public static bool Create(string saveDir, string archiveName, string difficulty, string levelKey,
            IReadOnlyList<string> inventory, float sanity, out string createdPath, out string error)
        {
            error = "";
            createdPath = "";
            try
            {
                archiveName = (archiveName ?? "").Trim();
                if (archiveName.Length == 0) { error = "请输入存档名称"; return false; }
                if (archiveName.Length > 40) { error = "存档名称不能超过 40 个字符"; return false; }
                foreach (char c in archiveName)
                {
                    if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ' ' || c == '(' || c == ')'))
                    { error = "存档名称只能包含中文/英文、数字、空格、-、_、(、)"; return false; }
                }
                if (archiveName.EndsWith(".") || archiveName.EndsWith(" ")) { error = "存档名称不能以点或空格结尾"; return false; }
                if (archiveName.Equals("MAINSAVE", StringComparison.OrdinalIgnoreCase)) { error = "该名称不可用，请换一个"; return false; }

                difficulty = (difficulty ?? "Normal").Trim();
                if (difficulty is not ("Easy" or "Normal" or "Hard" or "Nightmare"))
                { error = "难度无效"; return false; }
                levelKey = (levelKey ?? "").Trim();
                if (levelKey.Length == 0 || !System.Text.RegularExpressions.Regex.IsMatch(levelKey, @"^[A-Za-z0-9_]+$"))
                { error = "起始关卡无效"; return false; }

                if (string.IsNullOrWhiteSpace(saveDir) || !Directory.Exists(saveDir)) { error = "存档目录不存在"; return false; }
                var mainPath = Path.Combine(saveDir, "MAINSAVE.sav");
                if (!File.Exists(mainPath)) { error = "没有找到 MAINSAVE.sav，请先启动一次游戏让它生成后再创建存档"; return false; }

                string slotKey = "MULTIPLAYER_" + archiveName + "_" + difficulty;
                string savePath = Path.Combine(saveDir, slotKey + ".sav");
                foreach (var ext in SaveExts)
                    if (File.Exists(Path.Combine(saveDir, slotKey + ext))) { error = "同名同难度存档已存在：" + slotKey; return false; }

                var items = new List<string>();
                for (int i = 0; i < 12; i++)
                {
                    string id = inventory != null && i < inventory.Count ? (inventory[i] ?? "").Trim() : "";
                    items.Add(id.Length == 0 ? "None" : id);
                }
                string hostKey = ResolveHostKey(saveDir);
                var entries = BuildLevelEntries(levelKey, out bool sideStory);
                var bytes = Build(hostKey, items, Math.Clamp(sanity, 0f, 100f), levelKey, difficulty, entries, sideStory);

                string temp = savePath + ".tmp";
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, savePath, true);
                createdPath = savePath;
                if (!UE4SaveWriter.AddDisplayName(saveDir, slotKey, archiveName, out var regError))
                {
                    try { File.Delete(savePath); } catch { }
                    createdPath = "";
                    error = "存档文件已生成，但写入 MAINSAVE 名称索引失败：" + regError;
                    return false;
                }
                Logger.Log($"[SaveCreate] 已创建存档 {slotKey}.sav，房主键：{hostKey}，关卡：{levelKey}，难度：{difficulty}");
                return true;
            }
            catch (Exception ex) { error = ex.Message; Logger.Log("[SaveCreate] 创建失败：" + ex.Message); return false; }
        }

        private static List<(string Display, string Key, bool Completed)> BuildLevelEntries(string levelKey, out bool sideStory)
        {
            sideStory = false;
            int mainIdx = Array.FindIndex(MainStoryLevels, x => x.Key == levelKey);
            if (mainIdx >= 0)
                return MainStoryLevels.Take(mainIdx + 1).Select((x, i) => (x.Display, x.Key, i < mainIdx)).ToList();
            int allIdx = Array.FindIndex(AllLevels, x => x.Key == levelKey);
            if (allIdx >= 0)
                return AllLevels.Take(allIdx + 1).Select((x, i) => (x.Display, x.Key, i < allIdx)).ToList();

            // 分支关卡（Bunker / Level 922 / Grassrooms 等）：按支线处理，全部已完成。
            sideStory = true;
            var list = AllLevels.Select(x => (x.Display, x.Key, true)).ToList();
            var info = ETBTool.Models.LevelCatalog.Find(levelKey);
            if (info != null && !list.Any(x => x.Key == levelKey))
                list.Add((info.EnglishName, levelKey, true));
            return list;
        }

        private static string[] CurrentLevelKey(string levelKey) => new[] { levelKey is "Pipes1" or "Pipes2" ? "Pipes" : levelKey };

        private static byte[] Build(string hostKey, List<string> inventory, float sanity, string levelKey, string difficulty,
            List<(string Display, string Key, bool Completed)> entries, bool sideStory)
        {
            using var ms = new MemoryStream();
            using var bw = new BinaryWriter(ms, Encoding.UTF8, true);
            bw.Write(Convert.FromBase64String(HeaderBase64));

            // PlayerData：只有一个“默认房主”记录，不要求用户填写 Steam ID。
            WritePlayerData(bw, hostKey, inventory, sanity);
            WriteBoolProp(bw, "IsMEGUnlocked", true);
            WriteBoolProp(bw, "IsMEGPowerOn", true);
            WriteBoolProp(bw, "IsMEGSecurityUnlocked", true);
            if (!string.Equals(levelKey, "Level0", StringComparison.OrdinalIgnoreCase))
                WriteNameProp(bw, "CurrentLevel", CurrentLevelKey(levelKey)[0]);
            WriteBoolProp(bw, "HasCompletedMainEnding", sideStory);
            if (!string.Equals(difficulty, "Normal", StringComparison.Ordinal))
                WriteEnumByteProp(bw, "Difficulty", "E_Difficulty", DifficultyLabel(difficulty));
            WriteLevelsCompleted(bw, entries);

            WriteFString(bw, "None");
            bw.Write(0u); // GVAS trailer
            bw.Flush();
            return ms.ToArray();
        }

        private static void WritePlayerData(BinaryWriter bw, string hostKey, List<string> inventory, float sanity)
        {
            using var payload = new MemoryStream();
            using (var p = new BinaryWriter(payload, Encoding.UTF8, true))
            {
                p.Write(0); // removed entries
                p.Write(1); // one player
                WriteFString(p, hostKey);
                WriteFloatProp(p, "Sanity_6_A5AFAB454F51CC63745A669BD7E629F6", sanity);
                WriteArrayNameProp(p, "Inventory_12_EFA3897B4BF0E95A13FE30BACF8B1DB4", inventory);
                WriteFString(p, "None");
            }
            var bytes = payload.ToArray();
            WriteFString(bw, "PlayerData"); WriteFString(bw, "MapProperty"); bw.Write((long)bytes.Length);
            WriteFString(bw, "StrProperty"); WriteFString(bw, "StructProperty"); bw.Write((byte)0);
            bw.Write(bytes);
        }

        private static void WriteLevelsCompleted(BinaryWriter bw, List<(string Display, string Key, bool Completed)> entries)
        {
            // 真实游戏格式：ArrayProperty 值是 count + 一个 StructProperty 标签 + 连续的各元素字段(+None)。
            // 标签的 size = 所有元素体的总长度，而不是每个元素各写一个标签。
            using var bodies = new MemoryStream();
            foreach (var (display, key, completed) in entries)
                bodies.Write(BuildLevelBodyBytes(display, key, completed));
            var bodyBytes = bodies.ToArray();
            using var payload = new MemoryStream();
            using (var p = new BinaryWriter(payload, Encoding.UTF8, true))
            {
                p.Write(entries.Count);
                WriteFString(p, "LevelsCompleted"); WriteFString(p, "StructProperty"); p.Write((long)bodyBytes.Length);
                WriteFString(p, "S_LevelStats"); p.Write(GuidBytes("06e675d4-4bbd-2e16-2f43-dbb447d5d692")); p.Write((byte)0);
                p.Write(bodyBytes);
            }
            var bytes = payload.ToArray();
            WriteFString(bw, "LevelsCompleted"); WriteFString(bw, "ArrayProperty"); bw.Write((long)bytes.Length);
            WriteFString(bw, "StructProperty"); bw.Write((byte)0);
            bw.Write(bytes);
        }

        private static void WriteWorldProp(BinaryWriter bw)
        {
            const string worldGuid = "40fb9965-4c4e-9edc-2fdf-a68d06fdf380";
            using var payload = new MemoryStream();
            using (var p = new BinaryWriter(payload, Encoding.UTF8, true))
            {
                // Items：空 Struct 数组
                using (var items = new MemoryStream())
                using (var ib = new BinaryWriter(items, Encoding.UTF8, true)) ib.Write(0);
                var itemsBytes = new byte[4];
                WriteFString(p, "Items_19_783746F14C74611D03643BB2DF689058"); WriteFString(p, "ArrayProperty"); p.Write((long)itemsBytes.Length);
                WriteFString(p, "StructProperty"); p.Write((byte)0); p.Write(itemsBytes);
                WriteFloatProp(p, "SanityLevel_16_3DCC15864CC44BF25D86A09EED0B2065", 100f);
                WriteFString(p, "None");
            }
            var body = payload.ToArray();
            WriteFString(bw, "World_14_07F9F91140BC22FA10EDBA9F6EED48E9"); WriteFString(bw, "StructProperty"); bw.Write((long)body.Length);
            WriteFString(bw, "S_WorldCommon"); bw.Write(GuidBytes(worldGuid)); bw.Write((byte)0);
            bw.Write(body);
        }

        private static void WriteArrayNameProp(BinaryWriter bw, string name, IReadOnlyList<string> values)
        {
            using var payload = new MemoryStream();
            using (var p = new BinaryWriter(payload, Encoding.UTF8, true))
            {
                p.Write(values.Count);
                foreach (var v in values) WriteFString(p, v);
            }
            var bytes = payload.ToArray();
            WriteFString(bw, name); WriteFString(bw, "ArrayProperty"); bw.Write((long)bytes.Length);
            WriteFString(bw, "NameProperty"); bw.Write((byte)0); bw.Write(bytes);
        }

        private static void WriteFloatProp(BinaryWriter bw, string name, float value)
        {
            WriteFString(bw, name); WriteFString(bw, "FloatProperty"); bw.Write(4L); bw.Write((byte)0); bw.Write(value);
        }

        private static void WriteBoolProp(BinaryWriter bw, string name, bool value)
        {
            WriteFString(bw, name); WriteFString(bw, "BoolProperty"); bw.Write(0L); bw.Write((byte)(value ? 1 : 0)); bw.Write((byte)0);
        }

        private static void WriteNameProp(BinaryWriter bw, string name, string value)
        {
            var data = FStringBytes(value);
            WriteFString(bw, name); WriteFString(bw, "NameProperty"); bw.Write((long)data.Length); bw.Write((byte)0); bw.Write(data);
        }

        private static void WriteStrProp(BinaryWriter bw, string name, string value)
        {
            var data = FStringBytes(value);
            WriteFString(bw, name); WriteFString(bw, "StrProperty"); bw.Write((long)data.Length); bw.Write((byte)0); bw.Write(data);
        }

        private static void WriteEnumByteProp(BinaryWriter bw, string name, string enumType, string label)
        {
            var data = FStringBytes(label);
            WriteFString(bw, name); WriteFString(bw, "ByteProperty"); bw.Write((long)data.Length);
            WriteFString(bw, enumType); bw.Write((byte)0); bw.Write(data);
        }

        private static byte[] FStringBytes(string value)
        {
            using var ms = new MemoryStream();
            using (var bw = new BinaryWriter(ms, Encoding.UTF8, true)) WriteFString(bw, value);
            return ms.ToArray();
        }

        private static void WriteFString(BinaryWriter bw, string value)
        {
            value ??= "";
            if (value.Length == 0) { bw.Write(0); return; }
            bool wide = value.Any(c => c > 0x7F);
            if (wide) { bw.Write(-(value.Length + 1)); bw.Write(Encoding.Unicode.GetBytes(value + "\0")); }
            else { var bytes = Encoding.UTF8.GetBytes(value + "\0"); bw.Write(bytes.Length); bw.Write(bytes); }
        }

        private static byte[] GuidBytes(string guid)
        {
            string hex = guid.Replace("-", "");
            var result = new byte[16];
            for (int i = 0; i < 4; i++)
            {
                uint part = Convert.ToUInt32(hex.Substring(i * 8, 8), 16);
                BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(i * 4), part);
            }
            return result;
        }
    }
}
