using System.IO;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;
public class ZenithPrototypeCheck : Mod { }
public class Check : ModSystem
{
    private int checks;
    private bool ran;
    private void Assert(bool ok, string message)
    { if (!ok) throw new Exception(message); checks++; }
    // 菜单出现后在主线程运行；PostAddRecipes使用加载线程，设置鼠标后再点槽位时，
    // 客户端更新可能已覆盖Main.mouseX/Y或Main.UIScale，导致夹具结果不稳定。
    public override void PostUpdateEverything()
    {
        if (ran) return;
        ran = true;
        RunChecks();
    }
    // 无窗口服务端没有菜单更新循环，从独立服务端入口执行检查。
    public override void PostAddRecipes()
    {
        if (!Main.dedServ || ran) return;
        ran = true;
        RunChecks();
    }
    private void RunChecks()
    {
        string path = Environment.GetEnvironmentVariable("ZENITH_CHECK_REPORT");
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if(Environment.GetEnvironmentVariable("ZENITH_MAINLINE_SWORD")=="1")
            {
                CurseFixture.NeutralDefaults=true;NativeMainlineCheck.Run(Assert);MainlineSwordCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} mainline sword checks; isolated engine fixture only.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_FLYING_CONTRACTS")=="1")
            {
                CurseFixture.NeutralDefaults=true;FlyingContractsCheck.Run(Assert);FlyingContractProtocolCheck.Run(Assert);FlyingHitRelayCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} flying contract checks; isolated engine fixture only.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_CAVERN_SWORD")=="1")
            {
                CurseFixture.NeutralDefaults=true;CavernSwordCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} cavern sword checks; isolated engine fixture only.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_EARLY_SWORD")=="1")
            {
                CurseFixture.NeutralDefaults=true;EarlySwordCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} early sword checks; isolated engine fixture only.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_EARLY_SWORD_NATIVE")=="1")
            {
                CurseFixture.NeutralDefaults=true;EarlySwordNativeCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} early sword engine checks; isolated native behavior inspection.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_FLYING_BIRTH")=="1")
            {
                CurseFixture.NeutralDefaults=true;FlyingBirthCheck.Run(Assert);FlyingBreachCheck.Run(Assert);FlyingBirthServerCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} flying birth checks; isolated engine fixture only.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_WEAPON_SPECIAL")=="1")
            {
                CurseFixture.NeutralDefaults=true;SwordSpecialCheck.Run(Assert);WoodBondContractCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} weapon special checks; isolated engine fixture only.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_JOURNEY")=="1")
            {
                CurseFixture.NeutralDefaults=true;SoulJourneyCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} journey checks; isolated engine fixture only.\n");Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_PREHARD_ORE")=="1")
            {
                CurseFixture.NeutralDefaults=true;PrehardOreCheck.Run(Assert);SoulProjectileTrafficCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} prehard ore checks; isolated engine fixture only.\n");
                Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_FLYING_BLADE_CHECK")=="1")
            {
                CurseFixture.NeutralDefaults=true;FlyingBladeCheck.Run(Assert);FlyingBladeNetworkCheck.Run(Assert);FlyingBladeLifecycleCheck.Run(Assert);FlyingBladeMarkCheck.Run(Assert);FlyingBladeCrossCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} flying blade checks; isolated server fixture, no live gameplay or multiplayer validation.\n");
                Console.WriteLine("ZENITH_FLYING_BLADE_CHECK_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_FLYING_BLADE")=="1")
            {
                FlyingBladeSurveyCheck.Run(Environment.GetEnvironmentVariable("ZENITH_FLYING_BLADE_OUTPUT"));
                File.WriteAllText(path,"飞刃族候选普查完成；逐项数据见 flying-blade-survey.json。只读引擎数据，未改游戏行为或存档。\n");
                Console.WriteLine("ZENITH_FLYING_BLADE_DONE");
                Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_SWORD_MATRIX")=="1")
            {
                SwordMatrixCheck.Run(Environment.GetEnvironmentVariable("ZENITH_SWORD_MATRIX_OUTPUT"));
                File.WriteAllText(path,"剑矩阵普查完成；逐项数据见 sword-matrix.json。只读引擎数据，未改游戏行为或存档。\n");
                Console.WriteLine("ZENITH_SWORD_MATRIX_DONE");
                Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_MELEE_MATRIX")=="1")
            {
                CurseFixture.NeutralDefaults=true;LivingMeleeMatrix.Run();
                File.WriteAllText(path,"矩阵已执行，逐武器结果见旁边的 matrix.json。\n");
                Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_LIVING_ARMAMENT")=="1")
            {
                CurseFixture.NeutralDefaults=true;LivingArmamentCheck.Run(Assert);LivingBatHealCheck.Run(Assert);LivingProjectileOwnershipCheck.Run(Assert);LivingWallCollisionCheck.Run(Assert);LivingParryCheck.Run(Assert);
                LivingChildSightCheck.Run(Assert);LivingEquipmentCheck.Run(Assert);LivingProgressionCheck.Run(Assert);LivingRemotePresentationCheck.Run(Assert);SoulProjectileTrafficCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} living armament checks; isolated fixture only, no live gameplay or multiplayer.\n");
                Console.WriteLine("ZENITH_LIVING_ARMAMENT_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_HEAVEN")=="1")
            {
                CurseFixture.NeutralDefaults=true;HolyHeavenCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused holy heaven checks; isolated server fixture, no natural gameplay or multiplayer validation.\n");
                Console.WriteLine("ZENITH_HEAVEN_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_GLASS")=="1")
            {
                RibbonCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused checks; sword trail geometry, shared normals, lifecycle coverage and camera translation. Glass optical behavior is verified separately on the actual GPU; no full combat regression or live multiplayer validation.\n");
                Console.WriteLine("ZENITH_GLASS_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_INFORMATION_UI")=="1")
            {
                CurseFixture.NeutralDefaults=true;SoulUI.DomainMode=false;
                UiCheck.Run(Assert);UiInputCheck.Run(Assert);WindowDragCheck.Run(Assert);
                if (Main.dedServ) JiansuHostingProbe.RunInput(Assert);
                TraitCheck.Run(Assert);DomainCheck.Run(Assert);InformationUiCheck.Run(Assert);WeaponCatalogueCheck.Run(Assert);ArmoryUiCheck.Run(Assert);BossUnlockUiCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused checks; information layouts, narrow viewport, catalogue filters and read-only browsing, UI input shields, hidden-slot rejection, exact inventory exchange and recovery, existing domain controls. Graphical capture recorded separately; no live multiplayer validation.\n");
                Console.WriteLine("ZENITH_INFORMATION_UI_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_ECHO_ORE")=="1")
            {
                CurseFixture.NeutralDefaults=true;
                EchoDamageCheck.Run(Assert);OreStackCheck.Run(Assert);OreCheck.Run(Assert);
                CurseFixture.NeutralDefaults=false;
                CurseCheck.Run(Assert);BlessingCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused checks; native body/three-echo damage across four curse stages, copper per-unit ore eligibility, tin per-formation damage and smooth brightness, independent volleys, network snapshots; existing ore, six curse progress and other blessing paths. No graphical client or live multiplayer validation.\n");
                Console.WriteLine("ZENITH_ECHO_ORE_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_LEGENDARY")=="1")
            {
                LegendaryCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused checks; legendary-only slot identity, active weapon, save/network, paused retrieval and insertion rejection. No graphical client validation.\n");
                Console.WriteLine("ZENITH_LEGENDARY_PASS "+checks); Environment.Exit(0); return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_ORE")=="1")
            {
                StageOneCheck.Run(Assert);
                RibbonCheck.Run(Assert);
                OreCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused checks; ore family, fourteen-material count, generic support and ordinary expansion, save/load and network. No graphical client or live multiplayer validation.\n");
                Console.WriteLine("ZENITH_ORE_PASS "+checks); Environment.Exit(0); return;
            }
            // 只测量不判定：把剑影相位一致性的实测数据写出，供人工判断。
            if(Environment.GetEnvironmentVariable("ZENITH_TRAIL_MOTION")=="1")
            {
                SoulTrailMotionCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused moving trail and echo collision checks.\n");
                Console.WriteLine("ZENITH_TRAIL_MOTION_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_REMOVE_SYSTEMS")=="1")
            {
                CurseFixture.NeutralDefaults=true;
                RemovedSystemsCheck.Run(Assert);SwingCheck.Run(Assert);StageOneCheck.Run(Assert);WoodCheck.Run(Assert);WoodV2Check.Run(Assert);OreCheck.Run(Assert);OreStackCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused removed systems, native attacks, save compatibility, wood and ore checks.\n");
                Console.WriteLine("ZENITH_REMOVE_SYSTEMS_PASS "+checks);Environment.Exit(0);return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_ECHO_PHASE")=="1")
            {
                File.WriteAllText(path,EchoPhaseProbe.Run()+"\n");
                Console.WriteLine("ZENITH_ECHO_PHASE_DONE"); Environment.Exit(0); return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_WOOD")=="1")
            {
                CurseFixture.NeutralDefaults=true;
                SoulUI.DomainMode=false;
                StageOneCheck.Run(Assert);
                RibbonCheck.Run(Assert);
                WoodCheck.Run(Assert);
                WoodV2Check.Run(Assert);
                ProgressionCheck.Run(Assert);
                SwingCheck.Run(Assert);
                JiansuTrackCheck.Run(Assert);
                DamageBalanceCheck.Run(Assert);
                VanillaReturnCheck.Run(Assert);
                EchoDamageCheck.Run(Assert);
                OreStackCheck.Run(Assert);
                SparkCheck.Run(Assert);
                NativeParticleCheck.Run(Assert);
                HardOreCheck.Run(Assert);
                LunarCheck.Run(Assert);
                UiCheck.Run(Assert);
                UiInputCheck.Run(Assert);
                WindowDragCheck.Run(Assert);
                TraitCheck.Run(Assert);
                OreCheck.Run(Assert);
                OreRewardCheck.Run(Assert);
                SupportIntegrationCheck.Run(Assert);BuildCompositionCheck.Run(Assert);
                CurseFixture.NeutralDefaults=false;
                CurseCheck.Run(Assert);
                DeviationCheck.Run(Assert);
                ThinbladeCheck.Run(Assert);
                DomainCheck.Run(Assert);
                JiansuPositionCheck.Run(Assert);
                LegendaryCheck.Run(Assert);
                FollowupCheck.Run(Assert);
                BlessingCheck.Run(Assert);
                BlessingCameraCheck.Run(Assert);
                EnvironmentAttributeCheck.Run(Assert);
                EnvironmentCombatCheck.Run(Assert);
                FlowParticleCheck.Run(Assert);
                OrePierceCheck.Run(Assert);
                FlyingBladeCheck.Run(Assert);
                FlyingBladeNetworkCheck.Run(Assert);FlyingBladeLifecycleCheck.Run(Assert);FlyingBladeMarkCheck.Run(Assert);
                FlyingBladeCrossCheck.Run(Assert);PrehardOreCheck.Run(Assert);SoulProjectileTrafficCheck.Run(Assert);
                InformationUiCheck.Run(Assert);SoulBuildNotesCheck.Run(Assert);SoulBuildGuideCheck.Run(Assert);WeaponCatalogueCheck.Run(Assert);SoulJourneyCheck.Run(Assert);SwordSpecialCheck.Run(Assert);WoodBondContractCheck.Run(Assert);
                FlyingBirthCheck.Run(Assert);FlyingBreachCheck.Run(Assert);FlyingBirthServerCheck.Run(Assert);EarlySwordCheck.Run(Assert);CavernSwordCheck.Run(Assert);FlyingContractsCheck.Run(Assert);FlyingContractProtocolCheck.Run(Assert);FlyingHitRelayCheck.Run(Assert);NativeMainlineCheck.Run(Assert);MainlineSwordCheck.Run(Assert);
                SoulCombatReviewCheck.Run(Assert);
                SoulSurvivalTrialCheck.Run(Assert);
                SoulGauntletTrialCheck.Run(Assert);
                SoulPrecisionTrialCheck.Run(Assert);
                SoulSurvivalNetworkCheck.Run(Assert);
                SoulGauntletNetworkCheck.Run(Assert);
                SoulPrecisionNetworkCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused checks; fullscreen domain layout, direct inventory sword exchange/return and loss protection, native legendary toggle/restoration/world-state persistence; six curse groups and distinct personal boss stages, actual blessed ItemCheck cadence up to ten blades, direct-hit limits and terrain interception, legacy migration and HERO/reforge/save/network preservation; active-only traits/codex, ten primary slots, additive shared supports and legacy recovery, UI click-through shielding, drag/viewport/slot mappings; six hardmode ore mechanisms, independent damage, cumulative ore mastery and piercing multi-target frame damage; actual native ItemCheck cadence across prefixes/speed modifiers, native two-update flight without phase rescaling, seeded actual vanilla dust comparison, tip flare envelope; compact tooltips, palettes, lunar recovery, progression, wood and DoT regressions. Graphical checks recorded separately; no live multiplayer validation.\n");
                Console.WriteLine("ZENITH_WOOD_PASS "+checks); Environment.Exit(0); return;
            }
            if(Environment.GetEnvironmentVariable("ZENITH_STAGE_ONE")=="1")
            {
                StageOneCheck.Run(Assert);
                RibbonCheck.Run(Assert);
                File.WriteAllText(path,$"PASS: {checks} focused checks; first-stage progression, save/network, reforge preservation, ribbon bounds, alpha fade, camera translation and teleport rejection. Graphical playtest recorded separately.\n");
                Console.WriteLine("ZENITH_STAGE_ONE_PASS "+checks); Environment.Exit(0); return;
            }
            Terraria.Localization.LanguageManager.Instance.SetLanguage(Terraria.Localization.GameCulture.FromName("zh-Hans"));
            Assert(Terraria.Localization.Language.GetTextValue("Mods.ZenithReborn.Items.DawnCore.DisplayName")=="初光魂芯","Chinese soul-core localization loads");
            var item = new Item(ModContent.ItemType<SoulItem>());
            var soul = (SoulItem)item.ModItem;
            Assert(soul.Capacity == 1 && !soul.Active.Any() && !soul.Awakened,"Empty starting soul cannot attack");
            Assert(soul.SoulId != ((SoulItem)new Item(item.type).ModItem).SoulId,"Independent soul IDs");
            Assert(SoulItem.CanHost(new Item(ItemID.CopperShortsword)),"Copper sword is a valid initial host");
            Assert(!SoulItem.CanHost(new Item(ItemID.CopperPickaxe)) && !SoulItem.CanHost(new Item(ItemID.Zenith)) && !SoulItem.CanHost(item),"Reject tools, Zenith and recursive souls");
            Assert(!SoulItem.CanHost(new Item(ItemID.WoodenBow)),"Reject non-melee hosts");
            int crimsonSigil = ModContent.ItemType<CrimsonSigil>();
            int corruptionLure = ModContent.ItemType<CorruptionLure>();
            Assert(crimsonSigil > 0 && corruptionLure > 0,"Cross-biome summon items registered");
            Assert(new Item(crimsonSigil).Name == "猩红之脊" && new Item(corruptionLure).Name == "腐化之饵","Cross-biome summon names localize");
            // 重置鼠标与光标物品，避免继承此前断言或上一轮的输入状态。
            Main.mouseLeft=false; Main.mouseLeftRelease=false; Main.mouseItem=new Item();
            // 使用引擎真实界面坐标变换，包括用户的1.6296296缩放，再调用面板实际点击入口。
            foreach (float scale in new[]{1f,1.25f,1.6296296f,2f})
            {
                // GameInterfaceLayer.Draw在面板前已调用PlayerInput.SetZoom_UI，因此传入界面空间鼠标坐标。
                // 保持非一倍UIScale，仍能检测重复除以界面缩放的回归。
                Main.UIScale=scale; Main.screenWidth=2560; Main.screenHeight=1600;
                Point center=SoulUI.SlotBounds(0).Center;
                Main.mouseX=center.X; Main.mouseY=center.Y;
                var uiSoul=(SoulItem)new Item(item.type).ModItem;
                Main.mouseItem=new Item(ItemID.CopperShortsword); Main.mouseItem.Prefix(PrefixID.Legendary);
                Main.mouseLeft=Main.mouseLeftRelease=true;
                Assert(SoulUI.TryClickHost(uiSoul,out _) && Main.mouseItem.IsAir && uiSoul.Hosts[0].type==ItemID.CopperShortsword,"Visible slot click inserts sword at UI scale "+scale);
                Assert(uiSoul.Hosts[0].prefix==PrefixID.Legendary,"UI insertion preserves prefix: "+scale);
                Main.mouseLeftRelease=true;
                Assert(SoulUI.TryClickHost(uiSoul,out _) && uiSoul.Hosts[0].IsAir && Main.mouseItem.type==ItemID.CopperShortsword,"Click returns the exact host at UI scale "+scale);
                Main.mouseItem=new Item(ItemID.WoodenBow); Main.mouseLeftRelease=true;
                Assert(!SoulUI.TryClickHost(uiSoul,out var error) && error.Length>0 && Main.mouseItem.type==ItemID.WoodenBow && uiSoul.Hosts[0].IsAir,"Rejected item remains on cursor: "+scale);
            }
            Main.UIScale=1f; Main.mouseItem=new Item(); Main.mouseLeft=false;
            soul.Hosts[0] = new Item(ItemID.CopperShortsword); soul.Hosts[0].Prefix(PrefixID.Legendary);
            var copy = (SoulItem)item.Clone().ModItem; copy.Hosts[0].TurnToAir();
            Assert(!soul.Hosts[0].IsAir,"Host inventory clone is deep");
            var tag = new TagCompound(); soul.SaveData(tag);
            var restored = (SoulItem)new Item(item.type).ModItem; restored.LoadData(tag);
            Assert(restored.Hosts[0].type == ItemID.CopperShortsword && restored.Hosts[0].prefix == soul.Hosts[0].prefix && restored.SoulId == soul.SoulId,"Stored weapon and prefix persist");
            using var bytes = new MemoryStream();
            soul.NetSend(new BinaryWriter(bytes)); bytes.Position = 0;
            restored.NetReceive(new BinaryReader(bytes));
            Assert(restored.Hosts[0].type == ItemID.CopperShortsword && restored.SoulId == soul.SoulId,"Soul network serialization");
            var reforgeSoul = (SoulItem)new Item(item.type).ModItem;
            reforgeSoul.Hosts[0] = new Item(ItemID.CopperShortsword);
            reforgeSoul.RefreshStats();
            ItemLoader.PreReforge(reforgeSoul.Item);
            reforgeSoul.Item.ResetPrefix();
            reforgeSoul.Item.Prefix(-2);
            ItemLoader.PostReforge(reforgeSoul.Item);
            var reforged = (SoulItem)reforgeSoul.Item.ModItem;
            Assert(!reforged.Hosts[0].IsAir && reforged.Hosts[0].type == ItemID.CopperShortsword,"Reforge keeps hosted weapon");
            var legendarySoul = (SoulItem)new Item(item.type).ModItem;
            legendarySoul.Hosts[0] = new Item(ItemID.CopperShortsword);
            legendarySoul.RefreshStats();
            ItemLoader.PreReforge(legendarySoul.Item);
            Assert(legendarySoul.Item.CanApplyPrefix(PrefixID.Legendary),"Soul accepts Legendary prefix");
            Assert(legendarySoul.Item.Prefix(PrefixID.Legendary) && legendarySoul.Item.prefix == PrefixID.Legendary,"Soul can be reforged to Legendary");
            ItemLoader.PostReforge(legendarySoul.Item);
            var legendaryAfter = (SoulItem)legendarySoul.Item.ModItem;
            Assert(!legendaryAfter.Hosts[0].IsAir && legendaryAfter.Item.prefix == PrefixID.Legendary,"Legendary reforge keeps hosted weapon and prefix");
            Assert(SoulProgress.Mechs(SoulProgress.Retinazer)==0 && SoulProgress.Mechs(SoulProgress.Retinazer|SoulProgress.Spazmatism)==1,"Both Twins required for one mechanical seal");
            var player = new Player { active = true, whoAmI = 0 }; Main.player[0] = player; Main.myPlayer = 0;
            player.ResetEffects(); player.inventory[0] = item;
            var heldSoul = (SoulItem)new Item(item.type).ModItem;
            heldSoul.Hosts[0] = new Item(ItemID.CopperShortsword);
            heldSoul.Kills = SoulProgress.Eye; heldSoul.Cores = 1;
            Main.mouseItem = heldSoul.Item;
            player.GetModPlayer<SoulPlayer>().PostUpdate();
            Main.mouseItem = new Item();
            var rebuiltItem = new Item();
            rebuiltItem.netDefaults(heldSoul.Item.netID);
            rebuiltItem.Prefix(PrefixID.Legendary);
            var rebuiltSoul = (SoulItem)rebuiltItem.ModItem;
            Assert(!rebuiltSoul.Hosts[0].IsAir && rebuiltSoul.Hosts[0].type == ItemID.CopperShortsword,"HEROsMod prefix rebuild keeps hosted weapon");
            Assert(rebuiltSoul.Kills == SoulProgress.Eye && rebuiltSoul.Cores == 1,"HEROsMod prefix rebuild keeps progression");
            var rebuiltClone = (SoulItem)rebuiltItem.Clone().ModItem;
            Assert(!rebuiltClone.Hosts[0].IsAir,"HEROsMod prefix clone keeps hosted weapon");
            typeof(SoulPlayer).GetField("Flow",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(player.GetModPlayer<SoulPlayer>(),1f);
            int mask = 0; float previous = 0;
            foreach (int bit in new[]{0,SoulProgress.Destroyer,SoulProgress.Retinazer|SoulProgress.Spazmatism,SoulProgress.Prime})
            {
                mask |= bit; soul.Kills = mask; float speed = soul.UseSpeedMultiplier(player);
                Assert(speed > previous,"Mechanical curse weakens after each unique group"); previous=speed;
            }
            Assert(Math.Abs(previous-1.2f)<.001f,"Three mechanical groups reverse curse to blessing");
            soul.Kills = SoulProgress.All; soul.Cores = 0;
            Assert(soul.Capacity==1,"Boss flags alone do not replace soul cores");
            soul.Cores=63; Assert(soul.Capacity==10,"All progression opens ten slots");
            for(int i=0;i<10;i++) soul.Hosts[i]=new Item(SoulProgress.ZenithWeapons[i]);
            Assert(soul.Awakened,"All ten recipe swords, cores and victories awaken Zenith");
            soul.RefreshStats(); Assert(soul.Item.Name.Contains("复生"),"Awakened form changes item name");
            soul.SaveData(tag); restored.LoadData(tag); Assert(restored.Awakened,"Completed progression persists");
            soul.Kills=0; soul.Cores=0;
            var credit=new SoulBossCredit();
            foreach(int type in new[]{NPCID.TheDestroyer,NPCID.Retinazer,NPCID.Spazmatism,NPCID.SkeletronPrime})
            {
                var npc=new NPC(); npc.SetDefaults(type);
                var p=new Projectile(); p.SetDefaults(ModContent.ProjectileType<SoulBlade>()); p.owner=0;
                p.GetGlobalProjectile<SoulSource>().SoulId=soul.SoulId;
                var modifiers=npc.GetIncomingStrikeModifiers(DamageClass.Melee,1);
                credit.ModifyHitByProjectile(npc,p,ref modifiers); credit.OnKill(npc);
                Assert((soul.Kills & SoulProgress.BossBit(type))!=0,"Sword hit credits mechanical boss: "+type);
            }
            Assert(SoulProgress.Mechs(soul.Kills)==3,"Actual boss-credit hooks clear all mechanical seals");
            Assert(Main.item.Any(i=>i.active && i.type==SoulCore.TypeFor(2)),"Mechanical soul core spawned");
            foreach(int type in SoulProgress.ZenithWeapons)
            {
                int index=Projectile.NewProjectile(player.GetSource_Misc("PrototypeCheck"),player.Center,Vector2.Zero,
                    ModContent.ProjectileType<SoulBlade>(),20,2,0,type,30,0);
                var p=Main.projectile[index]; var blade=(SoulBlade)p.ModProjectile;
                blade.TargetOffset=new Vector2(160,20); p.GetGlobalProjectile<SoulSource>().SoulId=soul.SoulId;
                for(int tick=0;tick<15;tick++) blade.AI();
                Assert(p.active && p.Center.X>player.Center.X,"Sword trajectory and special dispatch: "+type);
                float expectedRotation = (p.Center - player.Center).ToRotation() + MathHelper.PiOver4;
                Assert(Math.Abs(MathHelper.WrapAngle(p.rotation - expectedRotation)) < .05f,"Blade tip points outward: "+type);
                Assert(blade.CanDamage()!=false,"Blade can hit after launch: "+type);
                p.Kill();
            }
            int SigilCount() => Main.item.Where(i => i.active && i.type == crimsonSigil).Sum(i => i.stack);
            int LureCount() => Main.item.Where(i => i.active && i.type == corruptionLure).Sum(i => i.stack);
            WorldGen.crimson = false;
            var eaterNpc = new NPC(); eaterNpc.SetDefaults(NPCID.EaterofWorldsHead);
            var brainNpc = new NPC(); brainNpc.SetDefaults(NPCID.BrainofCthulhu);
            int sigils = SigilCount(), lures = LureCount();
            new CrossSummonDrops().OnKill(eaterNpc);
            Assert(SigilCount() == sigils + 1,"Corruption EoW drops Crimson Sigil");
            new CrossSummonDrops().OnKill(brainNpc);
            Assert(LureCount() == lures,"Corruption Brain drops no lure");
            WorldGen.crimson = true;
            new CrossSummonDrops().OnKill(brainNpc);
            Assert(LureCount() == lures + 1,"Crimson Brain drops Corrupted Lure");
            int sigilsAfter = SigilCount();
            new CrossSummonDrops().OnKill(eaterNpc);
            Assert(SigilCount() == sigilsAfter,"Crimson EoW drops no sigil");
            WorldGen.crimson = false;
            File.WriteAllText(path,$"PASS: {checks} focused prototype checks. Real tModLoader load; UI-space slot click at 100/125/163/200 percent scaling (the GameInterfaceLayer.Draw contract), host insert/retrieve/reject with prefixes, independent IDs, item clone/save/network preservation, ten-slot awakening, grouped mechanical curse and boss credit/core drop, cross-biome evil summons and drops, all ten blade trajectories and special dispatch. No graphical rendering, combat balance or live multiplayer test.\n");
            Console.WriteLine("ZENITH_PROTOTYPE_PASS "+checks); Environment.Exit(0);
        }
        catch(Exception error)
        { File.WriteAllText(path,"FAIL: "+error); Console.WriteLine(error); Environment.Exit(1); }
    }
}
