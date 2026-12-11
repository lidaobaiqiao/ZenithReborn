using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Terraria;
using Terraria.ID;
using Terraria.IO;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithSaveRoundTrip;

// 通过游戏的角色和世界读写入口验证跨版本落盘。只允许独立测试档和本地文件。
public sealed partial class SaveRoundTripProbe : ModSystem
{
    private string Phase=>Environment.GetEnvironmentVariable("ZENITH_SAVE_ROUNDTRIP_PHASE")??"";
    private string Output=>Environment.GetEnvironmentVariable("ZENITH_SAVE_ROUNDTRIP_OUTPUT")??"";
    private static readonly int[] PausedSlots=[9,14,15,16,17,18,19,24,25,34,35,36];
    private sealed record ItemState(int Type,int Prefix,int Damage,int Stack,bool Favorite);
    private sealed record SlotState(int Slot,ItemState Item,bool Active);
    private sealed record SoulState(int Inventory,string Identity,int Kills,int Cores,int Seals,int Legacy,int Environments,
        int Blessings,int Domain,int Ore,int Charge,bool Attached,bool KingMemory,bool Awakened,int Capacity,
        int SupportCapacity,ItemState Item,int[] VisibleSlots,SlotState[] Slots);
    private sealed record WorldState(int GameMode,bool Worthy,bool LegendaryApplied,int PreviousMode,bool PreviousWorthy,
        bool WorldEyeDowned,int LunarSeen,int LunarDefeated,int MoonPending,int MoonMaximum);
    private sealed record SavedState(SoulState[] Souls,ItemState Backpack,ItemState Bank,WorldState World);

    public override void PostWorldLoad()
    {
        if(!Main.dedServ||Output.Length==0||!Main.SavePath.Contains("save-roundtrip-profile",StringComparison.OrdinalIgnoreCase))return;
        Netplay.SaveOnServerExit=false;
        Main.OnTickForThirdPartySoftwareOnly+=RunOnce;
    }

    public override void Unload()=>Main.OnTickForThirdPartySoftwareOnly-=RunOnce;

    private void RunOnce()
    {
        Main.OnTickForThirdPartySoftwareOnly-=RunOnce;
        try
        {
            Main.LoadPlayers();
            var file=Main.PlayerList.Single(item=>item.Name=="测试"&&!item.IsCloudSave);
            AssertProfileFile(file.Path,".plr");
            AssertProfileFile(Main.ActiveWorldFileData.Path,".wld");
            file.SetAsActive();
            Player player=file.Player;
            var production=ModLoader.GetMod("ZenithReborn");
            bool save=Phase is "seed" or "upgrade" or "downgrade-save";
            if(Phase=="seed")Seed(player);

            var paused=Phase=="upgrade"?CheckPausedSlots((SoulItem)player.inventory[1].ModItem):[];
            var jiansu=ReadJiansuProgress(player);
            if(Phase=="upgrade")SeedCandidateProgress(player,production);
            var common=Snapshot(player);
            var progress=ReadCandidateProgress(player,production);
            if(save)
            {
                // 专服没有客户端成就和地图对象。直接进入 SavePlayer 使用的原生双文件写入流程。
                var writePlayer=typeof(Player).GetMethod("InternalSavePlayerFile",BindingFlags.NonPublic|BindingFlags.Static)
                    ??throw new InvalidOperationException("当前加载器没有原生角色写入入口");
                writePlayer.Invoke(null,[file]);
                WorldFile.SaveWorld();
            }
            Write(new{passed=true,phase=Phase,version=production.Version.ToString(),save,common,progress,paused,jiansu,
                packageSha256=Hash(Path.Combine(Main.SavePath,"Mods/ZenithReborn.tmod")),
                playerFile=Path.GetFileName(file.Path),worldFile=Path.GetFileName(Main.ActiveWorldFileData.Path)});
        }
        catch(Exception error){Write(new{passed=false,phase=Phase,error=error.ToString()});}
        finally{Netplay.SaveOnServerExit=false;Netplay.Disconnect=true;}
    }

    private static void AssertProfileFile(string path,string extension)
    {
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Main.SavePath))+Path.DirectorySeparatorChar;
        if(!Path.GetFullPath(path).StartsWith(root,StringComparison.OrdinalIgnoreCase)||Path.GetExtension(path)!=extension)
            throw new InvalidOperationException("角色或世界的实际文件不在隔离档内");
    }

    private static Item Gear(int type,int prefix,bool favorite=false)
    {
        var item=new Item(type);
        if(!item.Prefix(prefix))throw new InvalidOperationException("不能为测试武器应用词缀："+type);
        item.favorited=favorite;
        return item;
    }

    private static SoulItem Soul(string id)
    {
        var soul=(SoulItem)new Item(ModContent.ItemType<SoulItem>()).ModItem;
        soul.SoulId=id;soul.Attached=true;soul.KingMemory=true;
        return soul;
    }

    private static void Seed(Player player)
    {
        var advanced=Soul("a4694972b5414615aab4232de230ed01");
        advanced.Kills=SoulProgress.All;advanced.Cores=37;advanced.Seals=SoulCurses.All;
        advanced.AwakeningMemory=true;advanced.YujianCharge=103;
        advanced.EnvironmentCollection=3;advanced.EnvironmentBlessings=1;
        advanced.Hosts[0]=Gear(ItemID.IronBroadsword,PrefixID.Legendary);
        advanced.Hosts[1]=Gear(ItemID.LightsBane,PrefixID.Godly);
        advanced.SupportHosts[0]=Gear(ItemID.WoodenSword,PrefixID.Keen);
        advanced.LegendaryHost=Gear(ItemID.Starfury,PrefixID.Ruthless);
        advanced.RefreshStats();player.inventory[0]=advanced.Item;

        var legacy=Soul("8710254e94cc45f193d09464b607ed02");
        legacy.Kills=0;legacy.Cores=0;legacy.Seals=1;legacy.LegacyReleased=2;
        legacy.YujianCharge=51;
        legacy.Hosts[0]=Gear(ItemID.TinBroadsword,PrefixID.Keen);
        legacy.Hosts[9]=Gear(ItemID.SilverBroadsword,PrefixID.Legendary);
        legacy.Hosts[10]=Gear(ItemID.CandyCaneSword,PrefixID.Godly);
        legacy.Hosts[11]=Gear(ItemID.FalconBlade,PrefixID.Ruthless);
        legacy.SupportHosts[4]=Gear(ItemID.PlatinumBroadsword,PrefixID.Godly);
        legacy.SupportHosts[5]=Gear(ItemID.BoneSword,PrefixID.Legendary);
        legacy.SupportHosts[10]=Gear(ItemID.Katana,PrefixID.Legendary);
        legacy.ForestHosts[0]=Gear(ItemID.CactusSword,PrefixID.Ruthless);
        legacy.ForestHosts[1]=Gear(ItemID.BorealWoodSword,PrefixID.Keen);
        legacy.CrownHosts[0]=Gear(ItemID.IceBlade,PrefixID.Legendary);
        legacy.CrownHosts[1]=Gear(ItemID.Muramasa,PrefixID.Godly);
        legacy.AdditionalSupports.Add(Gear(ItemID.BeeKeeper,PrefixID.Ruthless));
        legacy.LegendaryHost=Gear(ItemID.EnchantedSword,PrefixID.Legendary);
        legacy.RefreshStats();player.inventory[1]=legacy.Item;
        player.inventory[5]=Gear(ItemID.CopperBroadsword,PrefixID.Legendary,true);
        player.bank.item[0]=Gear(ItemID.TungstenBroadsword,PrefixID.Godly);
        player.selectedItem=0;

        // 用真正的传奇难度切换规则准备世界数据，再走原生世界存盘。
        int mode=Main.netMode;
        try
        {
            Main.netMode=NetmodeID.SinglePlayer;
            if(!SoulDifficulty.Toggle(out string message))throw new InvalidOperationException("不能准备隔离传奇世界："+message);
        }
        finally{Main.netMode=mode;}
        NPC.downedBoss1=true;
        var lunar=ModContent.GetInstance<LunarSummonRecovery>();
        lunar.ObserveSpawn(NPCID.LunarTowerSolar);lunar.ObserveKill(NPCID.LunarTowerSolar);lunar.ObserveSpawn(NPCID.LunarTowerVortex);
    }

    private static ItemState State(Item item)=>new(item.type,item.prefix,item.damage,item.stack,item.favorited);

    private static SavedState Snapshot(Player player)
    {
        var souls=player.inventory.Select((item,slot)=>(item,slot)).Where(x=>x.item.ModItem is SoulItem&&x.slot<2).Select(x=>
        {
            var soul=(SoulItem)x.item.ModItem;
            var active=new HashSet<Item>(soul.Active.Concat(soul.Supports),ReferenceEqualityComparer.Instance);
            var slots=soul.SlotItems().Select((item,slot)=>new SlotState(slot,State(item),active.Contains(item))).Where(slot=>slot.Item.Type>0).ToArray();
            return new SoulState(x.slot,soul.SoulId,soul.Kills,soul.Cores,soul.Seals,soul.LegacyReleased,soul.EnvironmentCollection,
                soul.EnvironmentBlessings,(int)soul.DomainEnvironment,soul.OreCollectionMask,soul.YujianCharge,soul.Attached,soul.KingMemory,
                soul.Awakened,soul.Capacity,soul.SupportCapacity,State(soul.Item),soul.VisibleSlotIds.ToArray(),slots);
        }).ToArray();
        if(souls.Length!=2)throw new InvalidOperationException("角色档中没有两枚测试剑魂");
        var difficulty=new TagCompound();SoulDifficulty.Instance.SaveWorldData(difficulty);
        var lunar=ModContent.GetInstance<LunarSummonRecovery>();
        var world=new WorldState(Main.GameMode,Main.getGoodWorld,SoulDifficulty.Instance.Applied,difficulty.GetInt("previousMode"),
            difficulty.GetBool("previousWorthy"),NPC.downedBoss1,lunar.SeenPillars,lunar.DefeatedPillars,lunar.PendingFrames,lunar.PendingMaximum);
        return new(souls,State(player.inventory[5]),State(player.bank.item[0]),world);
    }

    private static int[] CheckPausedSlots(SoulItem original)
    {
        bool worthy=Main.getGoodWorld;
        try
        {
            Main.getGoodWorld=false;
            foreach(int slot in PausedSlots)
            {
                var copy=(SoulItem)original.Item.Clone().ModItem;
                ItemState expected=State(copy.ItemAt(slot));
                var incoming=Gear(ItemID.GoldBroadsword,PrefixID.Godly);
                if(expected.Type<=0||copy.TrySwapHost(slot,ref incoming,out _)||State(copy.ItemAt(slot))!=expected)
                    throw new InvalidOperationException("暂停槽允许覆盖或物品缺失："+slot);
                var cursor=new Item();
                if(!copy.TrySwapHost(slot,ref cursor,out _)||State(cursor)!=expected||!copy.ItemAt(slot).IsAir)
                    throw new InvalidOperationException("暂停槽无法原样取回："+slot);
            }
            return PausedSlots;
        }
        finally{Main.getGoodWorld=worthy;}
    }

    private static ModPlayer PlayerData(Player player,Mod production,string name)=>
        production.TryFind<ModPlayer>(name,out var template)?player.GetModPlayer(template):null;

    private static void SeedCandidateProgress(Player player,Mod production)
    {
        var notes=PlayerData(player,production,"SoulBuildNotes");
        var record=notes.GetType().GetMethod("Record",[typeof(SoulItem),typeof(int)]);
        for(int index=0;index<2;index++)
            if(record?.Invoke(notes,[player.inventory[index].ModItem,index]) is not true)
                throw new InvalidOperationException("候选包不能记录测试配阵："+index);
        PlayerData(player,production,"SoulSurvivalTrial").LoadData(new(){["survivalClears"]=2,["survivalBestHurt"]=1});
        PlayerData(player,production,"SoulGauntletTrial").LoadData(new(){["gauntletClears"]=3,["gauntletBestFrames"]=600});
        PlayerData(player,production,"SoulPrecisionTrial").LoadData(new(){["precisionClears"]=4,["precisionMisses"]=1,["precisionFrames"]=420});
    }

    private static object ReadCandidateProgress(Player player,Mod production)
    {
        var notes=PlayerData(player,production,"SoulBuildNotes");
        if(notes==null)return null;
        var tag=new TagCompound();notes.SaveData(tag);
        var plans=tag.GetList<TagCompound>("plans").Select(plan=>new{soul=plan.GetString("soul"),number=plan.GetInt("plan"),
            slots=plan.GetList<TagCompound>("slots").Select(slot=>new{number=slot.GetInt("slot"),weapon=slot.GetString("weapon")}).ToArray()}).ToArray();
        var scores=new TagCompound();
        foreach(string name in new[]{"SoulSurvivalTrial","SoulGauntletTrial","SoulPrecisionTrial"})PlayerData(player,production,name).SaveData(scores);
        var statistics=scores.OrderBy(pair=>pair.Key,StringComparer.Ordinal).ToDictionary(pair=>pair.Key,pair=>pair.Value);
        return new{plans,statistics};
    }

    private static string Hash(string path)
    {
        using var file=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
    }

    private void Write(object report)=>File.WriteAllText(Path.Combine(Output,Phase+".json"),JsonSerializer.Serialize(report,
        new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true}));
}
