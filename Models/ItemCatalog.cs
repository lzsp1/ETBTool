using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ETBTool.Models
{
    public sealed class ItemInfo
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string NameEn { get; set; } = "";
        public string ImagePath { get; set; } = "";
        public string SearchText { get; set; } = "";
    }

    /// <summary>Escape the Backrooms 背包物品（与 ETBSaveManager 的物品列表同步）。</summary>
    public static class ItemCatalog
    {
        private static readonly (string Id, string Zh, string En)[] Raw =
        {
            ("AlmondConcentrate", "杏仁浓缩液", "Almond Concentrate"),
            ("BugSpray", "杀虫剂", "Bug Spray"),
            ("Camera", "相机", "Camera"),
            ("AlmondWater", "杏仁水", "Almond Water"),
            ("Chainsaw", "电锯", "Chainsaw"),
            ("Crowbar", "撬棍", "Crowbar"),
            ("DivingHelmet", "潜水头盔", "Diving Helmet"),
            ("EnergyBar", "能量棒", "Energy Bar"),
            ("Firework", "烟花", "Firework"),
            ("Flaregun", "信号枪", "Flare Gun"),
            ("Flashlight", "手电筒", "Flashlight"),
            ("GlowstickBlue", "蓝色荧光棒", "Blue Glow Stick"),
            ("GlowStick", "绿色荧光棒", "Green Glow Stick"),
            ("GlowstickRed", "红色荧光棒", "Red Glow Stick"),
            ("GlowstickYellow", "黄色荧光棒", "Yellow Glow Stick"),
            ("Knife", "刀具", "Knife"),
            ("LiquidPain", "液体痛苦", "Liquid Sorrow"),
            ("Juice", "果汁", "Juice"),
            ("Rope", "绳索", "Rope"),
            ("LiDAR", "扫描仪", "Scanner"),
            ("Thermometer", "温度计", "Thermometer"),
            ("Ticket", "票", "Ticket"),
            ("Toy", "泰迪熊", "Teddy Bear"),
            ("WalkieTalkie", "对讲机", "Walkie Talkie"),
            ("MothJelly", "飞蛾果冻", "Moth Jelly"),
            ("SnowBall", "雪球", "Snow Ball"),
            ("Crampon", "冰爪", "Crampon"),
            ("VestLight", "背心灯", "Vest Light"),
            ("BirdSeed", "小型鸟类饲料", "Small Bird Feed"),
            ("AudioFrequencyDevice", "声频仪", "Audio Frequency Device"),
            ("FirePit_Page_Barn", "毛绒玩具（谷仓）", "Plushie (Barn)"),
            ("FirePit_Page_Farm", "毛绒玩具（农场）", "Plushie (Farm)"),
            ("FirePit_Page_FirePlace", "毛绒玩具（壁炉）", "Plushie (Fireplace)"),
            ("FirePit_Page_Forest", "毛绒玩具（森林）", "Plushie (Forest)"),
            ("FirePit_Page_GasStation", "毛绒玩具（加油站）", "Plushie (Gas Station)"),
            ("FirePit_Page_Lightfield", "毛绒玩具（灯场）", "Plushie (Lightfield)"),
            ("FirePit_Page_Maze", "毛绒玩具（迷宫）", "Plushie (Maze)"),
        };

        public static readonly IReadOnlyList<ItemInfo> All = Build();

        private static IReadOnlyList<ItemInfo> Build()
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "Assets", "Items");
            var list = new List<ItemInfo>();
            foreach (var (id, zh, en) in Raw)
            {
                string image = Path.Combine(dir, id + ".png");
                list.Add(new ItemInfo
                {
                    Id = id, Name = zh, NameEn = en, ImagePath = image,
                    SearchText = (id + " " + zh + " " + en).ToLowerInvariant()
                });
            }
            return list;
        }

        public static ItemInfo? Find(string id) => All.FirstOrDefault(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
        public static string Name(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || string.Equals(id, "None", StringComparison.OrdinalIgnoreCase)) return "空";
            return Find(id)?.Name ?? id;
        }
    }
}
