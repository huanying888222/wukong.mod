namespace WkAccess.A11yMod;

/// <summary>
/// 两份“出厂默认布局”的只读数据：类型一（MH）与类型二（DS）。
/// 按游戏输入映射整理，不读取 MOD 改键、当前游戏手柄布局或玩家对换结果，也不写任何配置。
/// 协作版曾改动的长按/组合习惯不在本表内。
/// </summary>
internal sealed class NativeGamepadKeyList
{
    readonly (string Name, string[] Rows)[] _groups;
    int _group, _index;

    internal NativeGamepadKeyList(bool typeTwo)
    {
        string chord = typeTwo ? "LT" : "RT";
        _groups = new (string, string[])[]
        {
            ("移动与镜头", new[] {
                "移动，左摇杆", "转动镜头，右摇杆", "跳跃，A", "闪避，B",
                typeTwo ? "疾奔，按下左摇杆 L3" : "疾奔，按住 RB，或按下左摇杆 L3",
                "锁定或解除锁定，按下右摇杆 R3", "锁定时切换目标，拨动右摇杆",
                typeTwo ? "互动，X" : "互动，RT", "召唤或收起筋斗云，十字键下",
                "筋斗云移动，左摇杆", "筋斗云视角，右摇杆", "筋斗云自由观察，LT", "筋斗云上升，A"
            }),
            ("战斗", new[] {
                typeTwo ? "轻攻击，RB" : "轻攻击，X", typeTwo ? "重攻击，RT，按住蓄力" : "重攻击，Y，按住蓄力",
                typeTwo ? "棍花，按住 Y" : "棍花，按住 LT", "劈棍式，十字键左", "立棍式，十字键上", "戳棍式，十字键右",
                "解除冰冻，摇动左摇杆或连按攻击、跳跃、闪避键"
            }),
            ("法术与变身", new[] {
                "奇术，" + chord + "+X", "身法，" + chord + "+Y", "毫毛，" + chord + "+A", "变身，" + chord + "+B",
                typeTwo ? "使用精魄，LT+RT" : "使用精魄，RT+LT", typeTwo ? "使用法宝，LT+R3" : "使用法宝，RT+L3"
            }),
            ("葫芦与随身物品", new[] {
                "葫芦饮酒，LB", "使用左侧随身物品，" + chord + "+十字键左", "使用上方随身物品，" + chord + "+十字键上",
                "使用右侧随身物品，" + chord + "+十字键右", "使用下方随身物品，" + chord + "+十字键下"
            }),
            ("菜单与浏览", new[] {
                "打开菜单，Menu 键", "移动焦点，十字键或左摇杆", "确认，A", "返回，B", "上一页签，LB", "下一页签，RB",
                "上一分类，LT", "下一分类，RT", "滚动内容，右摇杆", "调整滑条，十字键左右或左摇杆左右",
                "调整数量，十字键上下或左摇杆上下", "查看提示，View 键", "排序，L3", "对比，R3", "重置，X",
                "查看故事，Y", "查看演示，X", "翻到下一页，A", "跳过对话，A", "跳过可略过的剧情，按住 A",
                "加载界面上一条，LB", "加载界面下一条，RB", "加载完成后继续，A"
            }),
            ("地图", new[] {
                "打开地图，View 键", "移动光标，左摇杆", "缩放地图，右摇杆上下", "地图标记，R3", "重置地图，L3",
                "上一张图，十字键上", "下一张图，十字键下", "上一个标记，十字键左", "下一个标记，十字键右",
                "显示或收起土地庙列表，Menu 键", "前往如意画轴，Y"
            }),
            ("拍照模式", new[] {
                "进入拍照模式，" + chord + "+View 键", "移动相机，左摇杆", "升高相机，RT", "降低相机，LT",
                "重置相机，R3", "显示或隐藏界面，X", "切换网格，Y", "上一页签，LB", "下一页签，RB", "退出拍照模式，B"
            }),
            ("其他界面", new[] {
                "修行，重修当前页，按住 X", "修行，全部重修，按住 Y", "播放音乐，A", "上一曲，十字键左", "下一曲，十字键右",
                "漫游镜头，左摇杆", "漫游放大，LT", "漫游缩小，RT", "进入连战挑战，Y"
            })
        };
    }

    internal int Count => _groups.Sum(g => g.Rows.Length);
    internal string Current => _groups[_group].Name + "。" + _groups[_group].Rows[_index] + "。";

    internal string Browse(string command)
    {
        if (command == "Left" || command == "Right")
        {
            _group = (_group + (command == "Left" ? -1 : 1) + _groups.Length) % _groups.Length;
            _index = 0;
        }
        else if (command == "Up" || command == "Down")
        {
            int count = _groups[_group].Rows.Length;
            _index = (_index + (command == "Up" ? -1 : 1) + count) % count;
        }
        return Current;
    }
}
