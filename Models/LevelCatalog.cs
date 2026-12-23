using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ETBTool.Models
{
    public sealed class LevelInfo
    {
        public string Key { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string EnglishName { get; set; } = "";
        public string ImagePath { get; set; } = "";
        public string SearchText { get; set; } = "";
    }

    /// <summary>
    /// Escape the Backrooms 关卡（保存文件里的 CurrentLevel 键）与中文展示名。
    /// 中文名采用“名称（Level X）”格式，方便中文玩家在存档管理里直接识别。
    /// 图片放在程序目录 Assets/Levels 下，随安装包一起发布。
    /// </summary>
    public static class LevelCatalog
    {
        private static readonly (string Key, string Zh, string En)[] Raw =
        {
            ("Level0", "教学关卡（Level 0）", "Level 0"),
            ("TopFloor", "宜居地带 1（Level 1）", "Level 1 - Habitable Zone (1)"),
            ("MiddleFloor", "宜居地带 2（Level 1）", "Level 1 - Habitable Zone (2)"),
            ("GarageLevel2", "宜居地带 3（Level 1）", "Level 1 - Habitable Zone (3)"),
            ("BottomFloor", "宜居地带 4（Level 1）", "Level 1 - Habitable Zone (4)"),
            ("TheHub", "枢纽（The Hub）", "The Hub"),
            ("Pipes1", "废弃公共带（Level 2）", "Level 2 - Pipe Dreams"),
            ("ElectricalStation", "发电站（Level 3）", "Level 3 - Electrical Station"),
            ("Office", "废弃办公室（Level 4）", "Level 4 - Abandoned Office"),
            ("Hotel", "恐怖旅馆 1（Level 5）", "Level 5 - Terror Hotel (1)"),
            ("Floor3", "恐怖旅馆 2（Level 5）", "Level 5 - Terror Hotel (2)"),
            ("BoilerRoom", "恐怖旅馆 3（Level 5）", "Level 5 - Terror Hotel (3)"),
            ("Pipes2", "废弃公共带（Level 2）", "Level 2 - Pipe Dreams"),
            ("LevelFun", "享乐层（Level Fun）", "Level Fun"),
            ("L_AfterParty", "派对残响（The Afterparty）", "The Afterparty"),
            ("Poolrooms", "崇高（Level 37）", "Level 37 - The Poolrooms"),
            ("LevelRun", "快跑（Level !）", "Level ! - Run For Your Life!"),
            ("TheEnd", "终末（The End）", "The End"),
            ("Level94", "动画 1（Level 94）", "Level 94 (1)"),
            ("AnimatedKingdom", "动画 2（Level 94）", "Level 94 (2)"),
            ("LightsOut", "熄灯（Level 6）", "Level 6 - Lights Out"),
            ("OceanMap", "深海恐惧症（Level 7）", "Level 7 - Thalassophobia"),
            ("CaveLevel", "岩洞系统（Level 8）", "Level 8 - Cave System"),
            ("Level05", "腐烂的前厅（Level 0.11）", "Level 0.11"),
            ("Level9", "郊区 1（Level 9）", "Level 9 - Darkened Suburbs (1)"),
            ("AbandonedBase", "郊区 2（Level 9）", "Level 9 - Darkened Suburbs (2)"),
            ("Level10", "丰裕（Level 10）", "Level 10"),
            ("Level3999", "游戏厅（Level 3999）", "Level 3999"),
            ("Level07", "重塑的混乱（Level 0.2）", "Level 0.2"),
            ("Snackrooms", "零食室（Level 6.1）", "The Snackrooms"),
            ("LevelDash", "灵魂终末（Level !-!）", "Level !-! - Hotel Chase"),
            ("Level188_Expanded", "百叶庭（Level 188）", "Level 188"),
            ("Poolrooms_Expanded", "暗池 1（Level 37.2）", "Level 37.2 - Dark Poolrooms (1)"),
            ("WaterPark_Level01_P", "暗池 2（Level 37.2）", "Level 37.2 - Dark Poolrooms (2)"),
            ("WaterPark_Level02_P", "暗池 3（Level 37.2）", "Level 37.2 - Dark Poolrooms (3)"),
            ("WaterPark_Level03_P", "暗池 4（Level 37.2）", "Level 37.2 - Dark Poolrooms (4)"),
            ("LevelFun_Expanded", "享乐层+ 1（Level Fun+）", "Level Fun+ (1)"),
            ("Zone1_Modified", "享乐层+ 2（Level Fun+）", "Level Fun+ (2)"),
            ("Zone2_Modified", "享乐层+ 3（Level Fun+）", "Level Fun+ (3)"),
            ("Zone3_Baked", "享乐层+ 4（Level Fun+）", "Level Fun+ (4)"),
            ("Zone4", "享乐层+ 5（Level Fun+）", "Level Fun+ (5)"),
            ("LD_WinterPark", "冬日游乐场（Level 298）", "Level 298 - Winter Playpark"),
            ("L_B25", "家具商店（Level B25）", "Level B25 - Furniture Store"),
            ("Level52", "学校大厅（Level 52）", "Level 52"),
            ("TunnelLevel", "隧道（Level 55.1）", "Level 55.1"),
            ("Bunker", "地堡（The Bunker）", "The Bunker"),
            ("LP_LevelPlasticMariana", "塑料马里亚纳（Level 421）", "Level 421 - Plastic Mariana"),
            ("GraffitiLevel", "过度生长（Overgrowth）", "Overgrowth"),
            ("Grassrooms_Expanded", "草室（The Grassrooms）", "The Grassrooms"),
            ("Level922", "无尽的结局（Level 922）", "Level 922... The Endless Ending"),
            ("Level974", "Kitty之家（Level 974）", "Level 974 - Kitty's House"),
            ("LevelCheat", "你被欺骗了（Level You Cheated）", "Level You Cheated"),
        };

        public static readonly IReadOnlyList<LevelInfo> All = Build();

        private static IReadOnlyList<LevelInfo> Build()
        {
            var list = new List<LevelInfo>();
            var imageDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Levels");
            foreach (var (key, zh, en) in Raw)
            {
                string image = Path.Combine(imageDir, key + ".jpg");
                if (!File.Exists(image)) image = Path.Combine(imageDir, "None.jpg");
                list.Add(new LevelInfo
                {
                    Key = key,
                    DisplayName = zh,
                    EnglishName = en,
                    ImagePath = image,
                    SearchText = (key + " " + zh + " " + en).ToLowerInvariant()
                });
            }
            return list;
        }

        public static LevelInfo? Find(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            return All.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
        }

        public static string DisplayName(string key)
        {
            // 游戏里没有 CurrentLevel 字段时默认在 Level0；Pipes1/Pipes2 在引擎里统一写 Pipes。
            if (string.IsNullOrWhiteSpace(key) || string.Equals(key, "None", StringComparison.OrdinalIgnoreCase)) key = "Level0";
            if (string.Equals(key, "Pipes", StringComparison.OrdinalIgnoreCase)) key = "Pipes1";
            var info = Find(key);
            return info != null ? info.DisplayName : key;
        }
    }
}
