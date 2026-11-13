using System.Reflection;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 刷新四剑在当前引擎的真实ItemCheck生成值和弹体生命周期，不将历史矩阵当作本轮证据。
internal static class EarlySwordNativeCheck
{
    internal static List<object> Spawned;
    internal static void Observe(Projectile p,IEntitySource source)
    {
        Spawned?.Add(new{p.type,name=ProjectileID.Search.GetName(p.type),p.aiStyle,p.width,p.height,p.timeLeft,p.penetrate,p.usesLocalNPCImmunity,
            p.localNPCHitCooldown,p.usesIDStaticNPCImmunity,p.idStaticNPCHitCooldown,p.damage,p.knockBack,velocity=new[]{p.velocity.X,p.velocity.Y},ai=p.ai.ToArray(),source=source.GetType().Name});
    }
    internal static void Run(Action<bool,string> check)
    {
        int oldMode=Main.netMode,oldOwner=Main.myPlayer;bool oldMenu=Main.gameMenu;Player player=Main.player[0];
        var oldRand=Main.rand;var rows=new List<object>();var nativeSamples=new Dictionary<int,JsonElement>();
        try
        {
            Lighting.Initialize();
            foreach(int type in new[]{ItemID.CactusSword,ItemID.IceBlade,ItemID.BladeofGrass,ItemID.FieryGreatsword})
            {
                Spawned=[];var trial=JsonSerializer.SerializeToElement(LivingMeleeMatrix.Trial(type,false));
                check(trial.GetProperty("error").GetString()==""&&trial.GetProperty("hits").GetInt32()>0,"当期原版ItemCheck实际挥砍/发射无错误："+ItemID.Search.GetName(type));
                var template=new Item(type);var samples=Spawned.ToArray();
                foreach(var sample in samples)
                {var data=JsonSerializer.SerializeToElement(sample);nativeSamples.TryAdd(data.GetProperty("type").GetInt32(),data);}
                rows.Add(new{type,name=ItemID.Search.GetName(type),template.damage,template.shoot,template.shootSpeed,template.useTime,template.useAnimation,trial,spawns=samples});
            }
            var update=typeof(Projectile).GetMethod("Update",BindingFlags.Public|BindingFlags.Instance,null,new[]{typeof(int)},null);
            check(update!=null,"当期引擎提供真实Projectile.Update入口");
            foreach(int type in new[]{ProjectileID.IceBolt,ProjectileID.BladeOfGrass,ProjectileID.Volcano})
            {
                foreach(var p in Main.projectile)p.active=false;
                var owner=Main.player[0];var target=Main.npc[20];owner.inventory[0]=new Item(ItemID.IceBlade);owner.selectedItem=0;
                Array.Clear(target.buffType);Array.Clear(target.buffTime);Spawned=[];
                var sample=nativeSamples[type];var velocity=sample.GetProperty("velocity");var ai=sample.GetProperty("ai");
                Vector2 initial=new(velocity[0].GetSingle(),velocity[1].GetSingle());
                int index=Projectile.NewProjectile(owner.GetSource_ItemUse(owner.HeldItem),target.Center-new Vector2(type==ProjectileID.Volcano?0:80,0),initial,
                    type,100,0,0,ai[0].GetSingle(),ai[1].GetSingle(),ai[2].GetSingle());
                var shot=Main.projectile[index];int before=target.life,frames=0;var positions=new List<object>();
                for(int frame=0;frame<90&&shot.active;frame++)
                {
                    if(target.immune[0]>0)target.immune[0]--;
                    update.Invoke(shot,new object[]{index});frames++;
                    if(frame%10==0)positions.Add(new{frame,x=shot.Center.X,y=shot.Center.Y,vx=shot.velocity.X,vy=shot.velocity.Y,shot.timeLeft,shot.active});
                }
                check(frames>0,"当期原版弹体实际更新而非只读取模板："+ProjectileID.Search.GetName(type));
                rows.Add(new{projectile=type,name=ProjectileID.Search.GetName(type),frames,damage=before-target.life,positions,
                    buffs=target.buffType.Zip(target.buffTime).Where(p=>p.First>0&&p.Second>0).Select(p=>new{type=p.First,time=p.Second}).ToArray(),spawns=Spawned.ToArray()});
            }
            string output=Path.GetFullPath("artifacts/early-sword-native-140.json");
            // 引擎进程工作目录是安装目录，报告始终跟随既有检查报告所在的隔离工作区。
            string report=Environment.GetEnvironmentVariable("ZENITH_CHECK_REPORT");
            if(!string.IsNullOrEmpty(report))output=Path.Combine(Path.GetDirectoryName(report),"early-sword-native-140.json");
            File.WriteAllText(output,JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
        }
        finally
        {
            Spawned=null;foreach(var p in Main.projectile)p.active=false;foreach(var n in Main.npc)n.active=false;
            Main.player[0]=player;Main.netMode=oldMode;Main.myPlayer=oldOwner;Main.gameMenu=oldMenu;Main.rand=oldRand;
        }
    }
}

// 仅记录上方受控场景中的真实出生，不改变任何生产弹体参数。
public class EarlySwordNativeProbe : GlobalProjectile
{
    public override void OnSpawn(Projectile projectile,IEntitySource source)=>EarlySwordNativeCheck.Observe(projectile,source);
}
