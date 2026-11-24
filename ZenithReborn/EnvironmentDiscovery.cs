using E=ZenithReborn.SwordEnvironment;

namespace ZenithReborn;

// 自然发现提示与新增收藏名称集中管理；实际判定仍以环境规则为准。
public static class EnvironmentDiscovery
{
    public static string Hint(E environment)=>environment switch {
        E.Forest=>"地表纯净森林。",
        E.Underground=>"丛林、邪恶、神圣、雪原、沙漠、蘑菇、地牢和神庙以外的地下层。",
        E.Caverns=>"丛林、邪恶、神圣、雪原、沙漠、蘑菇、地牢和神庙以外的洞穴层。",
        E.Underworld=>"世界底部的地狱层。",
        E.Space=>"高空太空层。",
        E.Snow=>"非地下层及洞穴层的雪原。",
        E.Ice=>"地下层或洞穴层的雪原。",
        E.Desert=>"非地下层及洞穴层的沙漠。",
        E.UndergroundDesert=>"地下沙漠，或地下层的沙漠。",
        E.Ocean=>"世界两端的海滩。",
        E.Jungle=>"非地下层及洞穴层的丛林。",
        E.UndergroundJungle=>"地下层或洞穴层的丛林。",
        E.JungleTemple=>"丛林神庙内，可与地下丛林同时发现。",
        E.GlowingMushroom=>"发光蘑菇群系。",
        E.Corruption=>"非地下层及洞穴层的腐化之地。",
        E.UndergroundCorruption=>"地下层或洞穴层的腐化之地。",
        E.Crimson=>"非地下层及洞穴层的猩红之地。",
        E.UndergroundCrimson=>"地下层或洞穴层的猩红之地。",
        E.Hallow=>"非地下层及洞穴层的神圣之地。",
        E.UndergroundHallow=>"地下层或洞穴层的神圣之地。",
        E.Dungeon=>"地牢群系范围内。",
        _=>""
    };
    public static string NewNames(int before,int after)=>string.Join("、",EnvironmentAttributes.All
        .Where(d=>!EnvironmentRules.Has(before,d.Id)&&EnvironmentRules.Has(after,d.Id)).Select(d=>d.Name));
}
