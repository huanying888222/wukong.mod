namespace WkAccess.A11yMod.Assist;

internal static class GameAssistRules
{
    // Check once per session. A mounted pak cannot be turned off by a live C# preference.
    public static bool ExternalDropTable(string baseDirectory)
    {
        for (DirectoryInfo? dir=new DirectoryInfo(baseDirectory);dir!=null;dir=dir.Parent)
            if (string.Equals(dir.Name,"b1",StringComparison.OrdinalIgnoreCase))
                return File.Exists(Path.Combine(dir.FullName,"Content","Paks","~mods","GuaranteedRareItemDropRates_P.pak"));
        return false;
    }

    // Only a complete match to a reviewed single-item roll may opt into the higher probability.
    public static bool Matches(int rule,int item,int roll,int group,int chance,int min,int max,int count) =>
        count==1 && min==1 && max==1 && (rule switch
    {
        8101 => item == 6012 && roll == 3 && group == 500 && chance == 500,
        8103 => item == 6001 && roll == 3 && group == 500 && chance == 500,
        8105 => item == 6004 && roll == 3 && group == 500 && chance == 500,
        8107 => item == 6005 && roll == 3 && group == 500 && chance == 500,
        8108 => item == 6017 && roll == 3 && group == 500 && chance == 500,
        8109 => item == 6006 && roll == 3 && group == 500 && chance == 500,
        8110 => item == 6007 && roll == 3 && group == 500 && chance == 500,
        8111 => item == 6015 && roll == 3 && group == 500 && chance == 500,
        8112 => item == 6018 && roll == 3 && group == 500 && chance == 500,
        8201 => item == 2325 && roll == 3 && group == 210 && chance == 0,
        8202 => item == 2326 && roll == 3 && group == 210 && chance == 0,
        8203 => item == 2327 && roll == 3 && group == 210 && chance == 0,
        10502 => item == 17003 && roll == 0 && group == 10000 && chance == 500,
        51051 => item == 3003 && roll == 0 && group == 10000 && chance == 900,
        52051 => item == 3003 && roll == 0 && group == 10000 && chance == 500,
        92015 => item == 17007 && roll == 3 && group == 360 && chance == 360,
        92020 => item == 17011 && roll == 3 && group == 1800 && chance == 1800,
        92026 => item == 17005 && roll == 3 && group == 240 && chance == 0,
        92029 => item == 2308 && roll == 3 && group == 360 && chance == 0,
        92040 => item == 2320 && roll == 3 && group == 180 && chance == 0,
        92042 => item == 2321 && roll == 3 && group == 240 && chance == 0,
        92043 => item == 17003 && roll == 3 && group == 810 && chance == 0,
        92054 => item == 16025 && roll == 3 && group == 360 && chance == 0,
        92073 => item == 16032 && roll == 3 && group == 360 && chance == 0,
        92074 => item == 16033 && roll == 3 && group == 360 && chance == 0,
        92075 => item == 16034 && roll == 3 && group == 100 && chance == 0,
        92076 => item == 16034 && roll == 3 && group == 360 && chance == 0,
        92077 => item == 16027 && roll == 3 && group == 240 && chance == 0,
        92078 => item == 16035 && roll == 3 && group == 360 && chance == 0,
        92079 => item == 16036 && roll == 3 && group == 100 && chance == 0,
        92080 => item == 16036 && roll == 3 && group == 100 && chance == 0,
        92081 => item == 16037 && roll == 3 && group == 360 && chance == 0,
        951011 => item == 3003 && roll == 0 && group == 10000 && chance == 300,
        951012 => item == 3003 && roll == 0 && group == 10000 && chance == 900,
        951021 => item == 3003 && roll == 0 && group == 10000 && chance == 450,
        951022 => item == 3003 && roll == 0 && group == 10000 && chance == 900,
        951031 => item == 3003 && roll == 0 && group == 10000 && chance == 600,
        951032 => item == 3003 && roll == 0 && group == 10000 && chance == 900,
        951041 => item == 3003 && roll == 0 && group == 10000 && chance == 750,
        951042 => item == 3003 && roll == 0 && group == 10000 && chance == 900,
        952011 => item == 3003 && roll == 0 && group == 10000 && chance == 100,
        952012 => item == 3003 && roll == 0 && group == 10000 && chance == 500,
        952021 => item == 3003 && roll == 0 && group == 10000 && chance == 150,
        952022 => item == 3003 && roll == 0 && group == 10000 && chance == 500,
        952031 => item == 3003 && roll == 0 && group == 10000 && chance == 250,
        952032 => item == 3003 && roll == 0 && group == 10000 && chance == 500,
        952041 => item == 3003 && roll == 0 && group == 10000 && chance == 350,
        952042 => item == 3003 && roll == 0 && group == 10000 && chance == 500,
        _ => false
    });

    public static int Scale(int item, int quantity, int experienceId, int willId, int experience, int will)
    {
        if (experienceId<=0 || willId<=0 || experienceId==willId || quantity<=0) return quantity;
        int factor=item==experienceId ? experience : item==willId ? will : 1;
        if (factor is not (2 or 3 or 5 or 10) || quantity>int.MaxValue/factor) return quantity;
        return quantity*factor;
    }
}
