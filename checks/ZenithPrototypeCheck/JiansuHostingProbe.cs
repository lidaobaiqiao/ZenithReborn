using System.Collections;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.GameInput;
using Terraria.ID;
using Terraria.ModLoader.IO;
using ZenithReborn;

namespace ZenithPrototypeCheck;

// 由实际输入钩子处理拖拽；用对象引用核对寄宿武器与背包中的同一件物品。
// 同一套流程按当前排版走三种操作：紧凑档和列表档用原来的列表与顶栏，
// 剑珠界面用筛选菜单、更多与设置菜单、点选剑珠打开剑籍、移过阈值才起拖。
internal static class JiansuHostingProbe
{
    private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly MethodInfo ReadNodes = typeof(SoulUI).GetMethod("JiansuSlots", Hidden);
    private static readonly MethodInfo ReadLibrary = typeof(SoulUI).GetMethod("ReadJiansuLibrary", Hidden);
    private static readonly MethodInfo VisibleRow = typeof(SoulUI).GetMethod("VisibleJiansuRow", Hidden);
    private static readonly FieldInfo HostingDrag = typeof(SoulUI).GetField("jiansuHostDrag", Hidden);
    // 剑珠界面的入口与状态：是否宽屏剑珠、当前视图、剑籍点选、界面时钟和两个菜单的开合。
    private static readonly Type Placement = typeof(SoulUI).Assembly.GetType("ZenithReborn.SoulJiansuPlacement");
    private static readonly FieldInfo Wide = Placement.GetField("WideSky", Hidden);
    private static readonly FieldInfo SkyView = typeof(SoulUI).GetField("jView", Hidden);
    private static readonly FieldInfo Codex = typeof(SoulUI).GetField("jCodex", Hidden);
    private static readonly FieldInfo Clock = typeof(SoulUI).GetField("jClock", Hidden);
    private static readonly FieldInfo FilterOpen = typeof(SoulUI).GetField("jFilterOpen", Hidden);
    private static readonly FieldInfo MoreOpen = typeof(SoulUI).GetField("jMoreOpen", Hidden);
    private static readonly FieldInfo GearOpen = typeof(SoulUI).GetField("jGearOpen", Hidden);
    private static readonly MethodInfo FilterChoice = typeof(SoulUI).GetMethod("JFilterChoice", Hidden);
    private static readonly MethodInfo MenuRow = typeof(SoulUI).GetMethod("JMenuRow", Hidden);
    private static readonly Vector2 Sky = new(1150, 780);

    internal static void RunInput(Action<bool, string> check)
    {
        bool domain = SoulUI.DomainMode;
        Item cursor = Main.mouseItem;
        var player = Main.LocalPlayer;
        Item[] inventory = player.inventory.ToArray();
        int selected = player.selectedItem;
        var toggle = typeof(SoulUI).GetMethod("ToggleJiansuPreview", Hidden);
        try
        {
            SoulUI.DomainMode = true;
            Main.mouseItem = new Item();
            var soul = JiansuWorldRenderCheck.CreateLoadout(player, true, false, false);
            SoulUI.Open(soul);
            toggle.Invoke(null, null);
            foreach (int width in new[] { 1920, 640 })
            {
                Run(soul, player, width, width == 640 ? 720 : 1080, _ => { }, check);
            }
        }
        finally
        {
            if (SoulUI.EditingSoul != null)
            {
                toggle.Invoke(null, null);
                SoulUI.Toggle(SoulUI.EditingSoul);
            }
            SoulUI.DomainMode = domain;
            Main.mouseItem = cursor;
            Array.Copy(inventory, player.inventory, inventory.Length);
            player.selectedItem = selected;
        }
    }

    internal static object Run(SoulItem soul, Player player, int width, int height, Action<string> capture, Action<bool, string> check = null, Action<string, Point, bool> pageInput = null)
    {
        var savedSoul = new TagCompound();
        soul.SaveData(savedSoul);
        Item[] before = player.inventory.ToArray();
        var results = new Dictionary<string, bool>();
        bool beads = false;
        Rectangle[] filters = null;
        try
        {
            var page = typeof(SoulUI).GetField("page", Hidden);
            bool Sorted()
            {
                object stars = ReadNodes.Invoke(null,[soul,false]);
                object library = ReadLibrary.Invoke(null,[stars,player]);
                var rows = (IEnumerable)library.GetType().GetProperty("Rows").GetValue(library);
                var values = new List<int>();
                foreach (object row in rows)
                {
                    object entry = row.GetType().GetProperty("Entry").GetValue(row);
                    values.Add(((Item)entry.GetType().GetProperty("Item").GetValue(entry)).damage);
                }
                return values.Count > 2 && values.SequenceEqual(values.OrderByDescending(n => n));
            }
            Move(new Vector2(670,2),false); // 先按本轮视口计算布局。
            beads = Beads();
            filters = (Rectangle[])typeof(SoulUI).GetProperty("JiansuLibraryFilters", Hidden).GetValue(null);
            Filter(2);
            results["arrangeFilter"] = !TrySource(4, out _);
            Filter(0);
            // 剑珠界面的剑籍按钮依赖绘制建立的详情，无界面的回归没有绘制，点不到这些按钮。
            // 关联剑、图鉴入口和取回按钮只在能绘制时核对，其余步骤不依赖它们留下的状态。
            if (CanUseCodex())
            {
                if (beads)
                {
                    ShowCodex(0);
                    results["beadOpensCodex"] = CodexSlot() == 0;
                }
                var linkedCenter = (Vector2)typeof(SoulUI).GetMethod("LinkedSwordCenter",Hidden).Invoke(null,[0]);
                Tap(new Rectangle((int)linkedCenter.X-21, (int)linkedCenter.Y-21, 42, 42));
                results["linkedSword"] = SoulUI.SelectedSlot == 2;
            }
            int selection = SoulUI.SelectedSlot;
            foreach (int destination in SoulUI.NavigationPages.Skip(1))
            {
                int index = SoulUIPages.Index(destination);
                Tap((Rectangle)typeof(SoulUI).GetMethod("JTabBounds", Hidden).Invoke(null,[index]));
                bool opened = (int)page.GetValue(null) == destination;
                if (opened) capture(SoulUIPages.Name(destination));
                Tap(Button("JBackButton"));
                results["tab" + destination] = opened && (int)page.GetValue(null) == SoulUIPages.Weapons && SoulUI.SelectedSlot == selection;
            }
            int[] tools = [SoulUIPages.BuildNotes, SoulUIPages.BuildGuide, SoulUIPages.CombatReview];
            for (int i = 0; i < tools.Length; i++)
            {
                Tool(i);
                results["tool" + tools[i]] = (int)page.GetValue(null) == tools[i];
                capture(SoulUIPages.Name(tools[i]));
            }
            for (int i = tools.Length - 1; i >= 0; i--)
            {
                Tap(Button("JBackButton"));
                results["back" + tools[i]] = (int)page.GetValue(null) == (i > 0 ? tools[i - 1] : SoulUIPages.Weapons);
            }
            if (CanUseCodex())
            {
                if (beads) ShowCodex(0);
                Tap(Button("JInspectWeapon"));
                // 剑籍显示哪把剑，图鉴入口就打开哪把：列表档是当前选中的剑位，剑珠档是点选的剑珠。
                var shown = beads ? CodexItem() : soul.ItemAt(2);
                results["inspectSelected"] = (int)page.GetValue(null) == SoulUIPages.Catalogue &&
                    WeaponCatalogue.TryGet(shown.type, out var entry) &&
                    (int)typeof(SoulUI).GetField("weaponFocus", Hidden).GetValue(null) == entry.Number;
                Tap(Button("JBackButton"));
                results["inspectReturn"] = (int)page.GetValue(null) == SoulUIPages.Weapons && SoulUI.SelectedSlot == selection;
            }
            Tap(Button("JHostModeButton"));
            Tap(Button("JTargetButton"));
            int target = (int)typeof(SoulUI).GetField("jTargetSlot", Hidden).GetValue(null);
            results["targetChoice"] = target >= 0 && soul.ItemAt(target).IsAir;
            Move(Source(4), true, true);
            MoveSky(Sky, true);
            results["targetPreview"] = DropSlot() == target;
            Move(new Vector2(90, 450), false);
            Tap(Button("JTargetButton"));
            Tap(Button("JCloseButton"));
            results["close"] = !SoulUI.IsEditing(soul);
            SoulUI.Open(soul);
            Item frost = player.inventory[4], incoming = player.inventory[7];
            Vector2 from = Source(4);
            Move(from, true, true);
            if (beads)
            {
                // 剑珠按下只记住来源，移过阈值才开始拖背包剑。
                results["pressArmsOnly"] = HostingDrag.GetValue(null) == null;
                Move(from + new Vector2(Px(12), 0), true);
            }
            results["libraryStartsHosting"] = HostingDrag.GetValue(null) != null;
            MoveSky(Sky, true);
            bool right = Main.mouseRight, rightRelease = Main.mouseRightRelease;
            Main.mouseRight = Main.mouseRightRelease = true;
            try { MoveSky(Sky, true); }
            finally { Main.mouseRight = right; Main.mouseRightRelease = rightRelease; }
            MoveSky(Sky, false);
            results["rightCancel"] = HostingDrag.GetValue(null) == null && soul.ItemAt(12).IsAir &&
                !(bool)typeof(SoulUI).GetField("jiansuHosting", Hidden).GetValue(null) &&
                ReferenceEquals(player.inventory[4], frost);
            Move(from, true, true);
            MoveSky(Sky, true);
            results["readOnlyWhileDragging"] = ReferenceEquals(player.inventory[4], frost) && soul.ItemAt(12).IsAir;
            results["supportPreview"] = DropAllowed() && DropSlot() == 12;
            var projected = (SoulItem)Drop().GetType().GetProperty("Preview").GetValue(Drop());
            results["supportComparison"] = projected != null && projected != soul && projected.ItemAt(12).type == frost.type &&
                projected.ItemAt(12).prefix == frost.prefix && !ReferenceEquals(projected.ItemAt(12),frost) &&
                JiansuArrangementProbe.ReadPositions(projected).Length == 1 && soul.ItemAt(12).IsAir;
            capture("B3-拖入天幕");
            MoveSky(Sky, false);
            results["hosted"] = player.inventory[4].IsAir && ReferenceEquals(soul.ItemAt(12), frost) &&
                frost.favorited && frost.prefix != 0 && SoulUI.SelectedSlot == 12;
            var placed = JiansuArrangementProbe.ReadPositions(soul);
            var hosted = JiansuArrangementProbe.Nodes(soul)[12];
            results["dropPlacement"] = placed.Single().Slot == 12 && Vector2.Distance(hosted, Sky) < 5;
            capture("松手寄宿");

            Move(Source(7), true, true);
            MoveSky(hosted, true);
            results["exchangePreview"] = DropAllowed() && DropSlot() == 12;
            var exchange = (SoulItem)Drop().GetType().GetProperty("Preview").GetValue(Drop());
            results["compareBeforeDrop"] = exchange != null && exchange.ItemAt(12).type == incoming.type &&
                ReferenceEquals(soul.ItemAt(12),frost) && ReferenceEquals(player.inventory[7],incoming);
            capture("交换预览");
            MoveSky(hosted, false);
            results["exchanged"] = ReferenceEquals(soul.ItemAt(12), incoming) && ReferenceEquals(player.inventory[7], frost) &&
                JiansuArrangementProbe.ReadPositions(soul).SequenceEqual(placed);

            results["compareAfterDrop"] = exchange != null && exchange.SupportCapacity == soul.SupportCapacity &&
                exchange.Active.Count() == soul.Active.Count() && exchange.ItemAt(12).damage == soul.ItemAt(12).damage &&
                exchange.ItemAt(12).crit == soul.ItemAt(12).crit;
            Item[] withSpaces = player.inventory.ToArray();
            for (int slot = 0; slot < 50; slot++)
                if (player.inventory[slot].IsAir) player.inventory[slot] = new Item(ItemID.DirtBlock);
            // 能绘制时走剑籍里的「取回剑库」。无界面的回归点不到剑籍按钮，改走剑珠的 Shift 快捷取回，
            // 两种结果分开记，不把快捷取回当成按钮通过。
            bool codexActions = CanUseCodex();
            if (beads && codexActions) ShowCodex(12);
            if (codexActions) Tap(Button("JReturnButton")); else ShiftClick(Bead(12));
            results[codexActions ? "fullBackpackProtected" : "quickReturnFullBagProtected"] = ReferenceEquals(soul.ItemAt(12), incoming) &&
                !player.inventory.Take(50).Any(item => ReferenceEquals(item, incoming));
            Array.Copy(withSpaces, player.inventory, withSpaces.Length);
            Tap(Button("JArrangeModeButton"));
            if (codexActions) Tap(Button("JReturnButton")); else ShiftClick(Bead(12));
            results[codexActions ? "returned" : "quickReturned"] = soul.ItemAt(12).IsAir && ReferenceEquals(player.inventory[4], incoming) &&
                player.inventory.Take(50).Count(item => ReferenceEquals(item, incoming)) == 1;
            capture("取回背包");

            var locked = soul.ItemAt(13);
            Vector2 darkStar = JiansuArrangementProbe.Nodes(soul)[13];
            Move(Source(7), true, true);
            MoveSky(darkStar, true);
            bool blocked = !DropAllowed() && DropSlot() == 13;
            MoveSky(darkStar, false);
            results["lockedSlotRejected"] = blocked && ReferenceEquals(locked, soul.ItemAt(13)) &&
                ReferenceEquals(player.inventory[7], frost) && soul.ItemAt(12).IsAir;

            Move(Source(7), true, true);
            Move(new Vector2(Button("JReturnButton").Center.X, 710), false);
            results["outsideRejected"] = ReferenceEquals(player.inventory[7], frost) && soul.ItemAt(12).IsAir;

            var replacement = frost.Clone();
            Move(Source(7), true, true);
            player.inventory[7] = replacement;
            MoveSky(Sky, true);
            MoveSky(Sky, false);
            results["changedSourceRejected"] = ReferenceEquals(player.inventory[7], replacement) && soul.ItemAt(12).IsAir;

            // 在本机 2560×1600 的游戏逻辑视口内直接操作正式页面。
            if (pageInput != null && width == 2560 && height == 1600 && Math.Abs(Main.UIScale - 1.6296296f) < .001f)
            {
                int Value(string name) => (int)typeof(SoulUI).GetField(name, Hidden).GetValue(null);
                void Click(int x,int y) => pageInput(null, new Point(x,y), true);
                void Key(params Keys[] keys)
                {
                    var old = Main.oldKeyState;
                    var current = Main.keyState;
                    try
                    {
                        Main.oldKeyState = default;
                        Main.keyState = new KeyboardState(keys);
                        Move(Vector2.Zero,false);
                    }
                    finally { Main.oldKeyState = old; Main.keyState = current; }
                }
                Key(Keys.LeftControl,Keys.Tab);
                bool forward = Value("page") == SoulUIPages.Traits;
                Key(Keys.LeftControl,Keys.LeftShift,Keys.Tab);
                results["keyboardTabs"] = forward && Value("page") == SoulUIPages.Weapons;
                // 走游戏的字符队列和正式输入框，不经操作系统剪贴板。
                void TypeText(string chars, string shot)
                {
                    const BindingFlags fields = Hidden | BindingFlags.Public;
                    var count = typeof(Main).GetField("keyCount", fields);
                    var codes = (int[])typeof(Main).GetField("keyInt", fields)?.GetValue(null);
                    var letters = (string[])typeof(Main).GetField("keyString", fields)?.GetValue(null);
                    if (count == null || codes == null || letters == null)
                        throw new InvalidOperationException("游戏输入缓冲区不可用：" +
                            string.Join(",", typeof(Main).GetFields(fields).Where(f => f.Name.Contains("key",StringComparison.OrdinalIgnoreCase)).Select(f=>f.Name+f.FieldType)));
                    Main.clrInput();
                    for (int i=0; i<chars.Length; i++) { codes[i]=chars[i]; letters[i]=chars[i].ToString(); }
                    count.SetValue(null,chars.Length);
                    capture(shot);
                }
                string Query(int id) => (string)typeof(SoulUI).GetMethod("JQuery",Hidden).Invoke(null,[id]);
                void ClearQuery(int id) => typeof(SoulUI).GetMethod("ChangeJQuery",Hidden).Invoke(null,[id,""]);
                Key(Keys.LeftControl,Keys.F);
                results["findFocus"] = Main.blockInput && Value("jSearchPage") == SoulUIPages.Weapons;
                TypeText("木剑\r","剑库查找");
                results["findLibrary"] = Query(SoulUIPages.Weapons) == "木剑" && !Main.blockInput && Value("jSearchPage") == -1;
                if (!results["findLibrary"]) throw new InvalidOperationException($"剑库输入失败 {Query(SoulUIPages.Weapons)} / {Value("jSearchPage")} / {Main.blockInput}");
                Vector2 found = Source(1);
                Move(found,true,true);
                if (beads) Move(found + new Vector2(Px(12), 0), true);
                results["findDrag"] = HostingDrag.GetValue(null) != null;
                Move(new Vector2(12,12),false);
                var quickWood = player.inventory[1];
                var customPositions = JiansuArrangementProbe.ReadPositions(soul);
                Vector2 foundRow = Source(1);
                ShiftClick(foundRow);
                results["quickHost"] = ReferenceEquals(soul.ItemAt(12),quickWood) && player.inventory[1].IsAir &&
                    HostingDrag.GetValue(null) == null && SoulUI.SelectedSlot == 12 &&
                    JiansuArrangementProbe.ReadPositions(soul).SequenceEqual(customPositions);
                capture("查找后快捷寄宿");
                ShiftClick(foundRow);
                results["quickReturn"] = ReferenceEquals(player.inventory[1],quickWood) && soul.ItemAt(12).IsAir &&
                    Query(SoulUIPages.Weapons) == "木剑" && Value("locatedBackpackSlot") == 1;
                Tap(Button("JHostModeButton"));
                Tap(Button("JTargetButton"));
                int picked = Value("jTargetSlot");
                ShiftClick(Source(1));
                results["quickTarget"] = picked >= 0 && ReferenceEquals(soul.ItemAt(picked),quickWood) && Value("jTargetSlot") == -1;
                if (beads) ShowCodex(picked);
                Tap(Button("JReturnButton"));
                Tap(Button("JArrangeModeButton"));
                Tap(Button("JLibraryFind"));
                TypeText("松","输入查找");
                TypeText("\u001b","取消查找");
                results["findEscape"] = !Main.blockInput && Query(SoulUIPages.Weapons) == "木剑";
                SoulUI.SelectPage(SoulUIPages.Catalogue);
                Click(1370,102);
                TypeText("珍珠木\r","图鉴查找");
                results["findCatalogue"] = Value("weaponFocus") == 50 && Query(SoulUIPages.Catalogue) == "珍珠木";
                Key(Keys.LeftControl,Keys.F);
                Key(Keys.Back);
                results["findBackspace"] = Value("page") == SoulUIPages.Catalogue && Value("jSearchPage") == SoulUIPages.Catalogue;
                Tap(Button("JBackButton"));
                results["findReturn"] = !Main.blockInput && Value("page") == SoulUIPages.Weapons && Query(SoulUIPages.Weapons) == "木剑";
                bool oldRight = Main.mouseRight, oldEdge = Main.mouseRightRelease;
                try
                {
                    Main.mouseRight = Main.mouseRightRelease = true;
                    Move(Button("JLibraryFind").Center.ToVector2(),false);
                }
                finally { Main.mouseRight = oldRight; Main.mouseRightRelease = oldEdge; }
                results["findClear"] = Query(SoulUIPages.Weapons).Length == 0;
                SoulUI.SelectPage(SoulUIPages.Traits);
                SoulUI.SelectTraitScope(false);
                Key(Keys.LeftControl,Keys.F);
                TypeText("自然之力\r","特性查找");
                results["findTrait"] = SoulUI.TraitEntries(soul).Any(t=>t.Key == SoulUI.SelectedTraitKey && t.Title.Contains("自然之力"));
                ClearQuery(SoulUIPages.Traits);
                SoulUI.SelectTraitScope(true);
                SoulUI.SelectPage(SoulUIPages.Environments);
                Click(1370,102);
                TypeText("地牢\r","环境查找");
                results["findEnvironment"] = Value("environmentFocus") == (int)SwordEnvironment.Dungeon;
                ClearQuery(SoulUIPages.Environments);
                typeof(SoulUI).GetField("environmentFocus", Hidden).SetValue(null,1);
                SoulUI.SelectPage(SoulUIPages.Weapons);
                string Family() => typeof(SoulUI).GetField("catalogueFamily",Hidden).GetValue(null).ToString();
                SoulUI.SelectSlot(0);
                if (beads) ShowCodex(0);
                Tap(Button("JFamilyButton"));
                capture("同族图鉴");
                results["familyCatalogue"] = Value("page") == SoulUIPages.Catalogue && Family() == "Ore" &&
                    Value("catalogueType") == ItemID.CopperShortsword;
                Click(980,156);
                capture("木质族筛选");
                results["familyFilter"] = Family() == "Wood" && Value("weaponFocus") == 10;
                Click(620,512);
                results["familyTraits"] = Value("page") == SoulUIPages.Traits && !SoulUI.ActiveTraitsOnly &&
                    SoulUI.TraitCategoryFilter == 1+(int)TraitCategory.Wood;
                if (Value("page") == SoulUIPages.Traits)
                {
                    capture("同族特性");
                    Tap(Button("JBackButton"));
                }
                results["familyBack"] = Value("page") == SoulUIPages.Catalogue && Family() == "Wood" && Value("weaponFocus") == 10;
                Click(154,634);
                capture("多族武器");
                bool pearlwood = Value("weaponFocus") == 50;
                Click(620,511);
                results["dualFamilyTraits"] = pearlwood && Value("page") == SoulUIPages.Traits &&
                    SoulUI.TraitCategoryFilter == 1+(int)TraitCategory.Heaven;
                if (Value("page") == SoulUIPages.Traits) Tap(Button("JBackButton"));
                Click(980,156);
                results["dualFamilyFilter"] = Family() == "Holy" && Value("weaponFocus") == 50;
                Click(1350,156);
                results["familyReset"] = Family() == "None";
                SoulUI.SelectPage(SoulUIPages.Weapons);
                Sort();
                results["damageOrder"] = Sorted();
                capture("剑库按伤害排序");
                Sort();
                Vector2 lookup = Source(1);
                bool savedRight = Main.mouseRight, savedRelease = Main.mouseRightRelease;
                try
                {
                    Main.mouseRight = Main.mouseRightRelease = true;
                    Move(lookup,false);
                }
                finally { Main.mouseRight = savedRight; Main.mouseRightRelease = savedRelease; }
                results["libraryCatalogue"] = Value("page") == SoulUIPages.Catalogue &&
                    Value("catalogueType") == player.inventory[1].type && HostingDrag.GetValue(null) == null;
                Tap(Button("JBackButton"));
                // 剑珠界面把「旧界面」收进设置菜单。
                if (beads) Gear(2); else Tap(Button("JLegacyButton"));
                var mode = typeof(SoulUI).GetField("jiansuPreview", Hidden);
                bool oldVisible = mode.GetValue(null) is false;
                Click(1115,34);
                results["switchByMouse"] = oldVisible && mode.GetValue(null) is true;
                // 剑珠界面只在暂停剑位的剑籍里给出下一目标入口。
                if (beads) ShowCodex(13);
                Tap(Button("JObjectiveButton"));
                results["nextObjective"] = Value("page") == SoulUIPages.Memories && Value("growthScroll") == 0;
                soul.AwakeningMemory = true;
                SoulUI.SelectPage(SoulUIPages.SurvivalTrial);
                Click(980,93);
                bool gauntlet = Value("page") == SoulUIPages.GauntletTrial;
                Click(1320,93);
                bool precision = Value("page") == SoulUIPages.PrecisionTrial;
                capture("精确御剑");
                Click(580,93);
                bool survival = Value("page") == SoulUIPages.SurvivalTrial;
                Tap(Button("JBackButton"));
                results["trialTabs"] = gauntlet && precision && survival && Value("page") == SoulUIPages.Memories;
                soul.AwakeningMemory = false;
                Tap(Button("JBackButton"));
                Tap(new Rectangle(568,12,66,42));
                Click(502,216);
                pageInput("拖动图鉴滚动条",new Point(502,880),false);
                results["dragCatalogue"] = Value("weaponListScroll") > 3500 && Value("weaponDetailScroll") == 0;
                capture("图鉴滚动后");
                Tap(Button("JBackButton"));
                Tool(1);
                var pending = typeof(SoulUI).GetField("guidePlacement", Hidden);
                var wood = player.inventory[1];
                Click(278,354);
                capture("构筑寄宿预览");
                results["guidePreview"] = pending.GetValue(null) != null && ReferenceEquals(player.inventory[1],wood);
                Click(278,425);
                results["guideCancel"] = pending.GetValue(null) == null && ReferenceEquals(player.inventory[1],wood);
                Click(278,354);
                Click(128,425);
                results["guideConfirm"] = pending.GetValue(null) == null && !ReferenceEquals(player.inventory[1],wood) &&
                    soul.Stored.Any(item => ReferenceEquals(item,wood)) && Value("page") == SoulUIPages.BuildGuide;
                capture("构筑确认后");
                Tap(Button("JBackButton"));
                soul.LoadData(savedSoul);
                soul.RefreshStats();
                Array.Copy(before, player.inventory, before.Length);
                var notes = player.GetModPlayer<SoulBuildNotes>();
                var savedNotes = new TagCompound();
                notes.SaveData(savedNotes);
                try
                {
                    SoulUI.SelectPage(SoulUIPages.BuildNotes);
                    Click(160,240);
                    var plan = notes.Read(soul,0);
                    results["noteRecorded"] = plan.Count > 2 && plan[0].Slot == 0;
                    SoulUI.SelectSlot(0);
                    var copper = soul.ItemAt(0);
                    bool removed = SoulUI.ReturnSelected(player, out _);
                    int copperSlot = Array.IndexOf(player.inventory,copper);
                    Click(1400,240);
                    capture("笔记未就位");
                    Click(1340,309);
                    results["noteLocate"] = removed && copperSlot >= 0 && Value("page") == SoulUIPages.Weapons &&
                        Value("jTargetSlot") == 0 && Value("locatedBackpackSlot") == copperSlot && TrySource(copperSlot,out _);
                    capture("笔记定位背包");
                    if (copperSlot >= 0)
                    {
                        Move(Source(copperSlot), true, true);
                        MoveSky(Sky,true);
                        MoveSky(Sky,false);
                        Key(Keys.Back);
                        results["noteRestore"] = ReferenceEquals(soul.ItemAt(0),copper) && Value("page") == SoulUIPages.BuildNotes &&
                            SoulBuildNotes.Compare(soul,player,plan).All(s => s == SoulBuildAvailability.InPlace);
                        capture("笔记补齐");
                    }
                    SoulUI.SelectPage(SoulUIPages.Weapons);
                    (soul.Hosts[0],soul.Hosts[1]) = (soul.Hosts[1],soul.Hosts[0]);
                    SoulUI.SelectPage(SoulUIPages.BuildNotes);
                    Click(1340,309);
                    results["noteMoved"] = Value("page") == SoulUIPages.Weapons && SoulUI.SelectedSlot == 1 &&
                        ReferenceEquals(soul.ItemAt(1),copper);
                    (soul.Hosts[0],soul.Hosts[1]) = (soul.Hosts[1],soul.Hosts[0]);
                    SoulUI.SelectPage(SoulUIPages.Weapons);
                    SoulUI.SelectSlot(0);
                    SoulUI.ReturnSelected(player,out _);
                    if (copperSlot >= 0) player.inventory[copperSlot] = new Item();
                    SoulUI.SelectPage(SoulUIPages.BuildNotes);
                    Click(1340,309);
                    results["missingCatalogue"] = Value("page") == SoulUIPages.Catalogue && Value("catalogueType") == ItemID.CopperShortsword;
                }
                finally
                {
                    notes.LoadData(savedNotes);
                    soul.LoadData(savedSoul);
                    soul.RefreshStats();
                    Array.Copy(before, player.inventory, before.Length);
                    SoulUI.SelectPage(SoulUIPages.Weapons);
                }
                SoulUI.SelectPage(SoulUIPages.Environments);
                capture("共鸣武器入口");
                Click(630,452);
                capture("共鸣武器列表");
                results["regionList"] = Value("page") == SoulUIPages.Catalogue &&
                    typeof(SoulUI).GetField("catalogueRegion", Hidden).GetValue(null) is SwordEnvironment.Forest &&
                    Value("weaponFocus") == 10;
                Click(620,312);
                results["regionBag"] = Value("page") == SoulUIPages.Weapons && Value("locatedBackpackSlot") == 1;
                Tap(Button("JSourceButton"));
                Tap(Button("JBackButton"));
                results["regionReturn"] = Value("page") == SoulUIPages.Environments && Value("environmentFocus") == 1;
                SoulUI.SelectPage(SoulUIPages.Weapons);
                SoulUI.SelectPage(SoulUIPages.Traits);
                SoulUI.SelectTraitScope(false);
                Click(107,155);
                results["traitAllAfterFamily"] = SoulUI.TraitCategoryFilter == 0;
                var curse = SoulUI.TraitEntries(soul).First(t => SoulBossUnlocks.TryCurse(t.Key, out _));
                typeof(SoulUI).GetField("traitSelection",Hidden).SetValue(null,curse.Key);
                capture("个人铭刻入口");
                Click(620,392);
                results["traitSeal"] = Value("page") == SoulUIPages.Memories && Value("memoryTab") == 2 && Value("sealFocus") >= 0;
                capture("封印定位");
                SoulUI.SelectPage(SoulUIPages.Weapons);
                var review = player.GetModPlayer<SoulCombatReview>();
                var history = (List<SoulCombatReviewResult>)typeof(SoulCombatReview).GetField("results", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(review);
                var sample = new SoulCombatReviewResult(soul.SoulId,[new(0,ItemID.CopperShortsword,0,4,false)],
                    [new(0,ItemID.CopperShortsword,40,0,10)], [NPCID.BlueSlime], 5);
                history.Insert(0,sample);
                try
                {
                    SoulUI.SelectPage(SoulUIPages.CombatReview);
                    capture("记录查阅入口");
                    Click(1440,418);
                    results["reviewCatalogue"] = Value("page") == SoulUIPages.Catalogue && Value("catalogueType") == ItemID.CopperShortsword;
                }
                finally
                {
                    history.Remove(sample);
                    SoulUI.SelectPage(SoulUIPages.Weapons);
                }
                var firstLegacy = new Item(ItemID.TinShortsword);
                var lastLegacy = new Item(ItemID.LeadShortsword);
                soul.Hosts[11] = firstLegacy;
                soul.SupportHosts[8] = lastLegacy;
                Tool(3);
                results["legacyAutoSelect"] = Value("page") == SoulUIPages.Recovery && SoulUI.SelectedSlot == 18;
                capture("旧物取回");
                var restoreBag = player.inventory.ToArray();
                try
                {
                    for (int i=0; i<50; i++) if (player.inventory[i].IsAir) player.inventory[i] = new Item(ItemID.DirtBlock);
                    Click(630,472);
                    results["legacyFullBag"] = ReferenceEquals(soul.Hosts[11],firstLegacy) &&
                        ReferenceEquals(soul.SupportHosts[8],lastLegacy) && SoulUI.SelectedSlot == 18;
                }
                finally { Array.Copy(restoreBag, player.inventory, restoreBag.Length); }
                Click(630,444);
                results["legacyAdvance"] = SoulUI.SelectedSlot == 22 && player.inventory.Contains(firstLegacy) && soul.Hosts[11].IsAir;
                Click(630,444);
                results["legacyLast"] = !soul.HasLegacyExpansion && Value("page") == SoulUIPages.Weapons &&
                    player.inventory.Count(item => ReferenceEquals(item,lastLegacy)) == 1 &&
                    Value("locatedBackpackSlot") == Array.IndexOf(player.inventory,lastLegacy);
                SoulUI.SelectPage(SoulUIPages.Weapons);
                soul.LoadData(savedSoul);
                soul.RefreshStats();
                Array.Copy(before, player.inventory, before.Length);

                // 仅在专用隔离世界执行。用原生传奇开关验证同一件暂停物品的亮起和回退。
                if (Main.ActiveWorldFileData?.Name != "测试" || Main.netMode != NetmodeID.SinglePlayer ||
                    SoulDifficulty.Instance.Applied || SoulDifficulty.Legendary ||
                    !Path.GetFileName(Path.TrimEndingDirectorySeparator(Main.SavePath)).StartsWith("jiansu-b1-profile-",StringComparison.Ordinal))
                    throw new InvalidOperationException("难度交互检查需要独立的普通测试世界。");
                int initialMode = Main.GameMode;
                bool initialWorthy = Main.getGoodWorld;
                bool initialWorldFlag = Main.ActiveWorldFileData.ForTheWorthy;
                var legendary = soul.LegendaryHost;
                double Age() => (double)typeof(SoulUI).GetMethod("JNewStarAge",Hidden).Invoke(null,[legendary]);
                bool Confirming() => (bool)typeof(SoulUI).GetProperty("JConfirmDifficulty",Hidden).GetValue(null);
                try
                {
                    Filter(0);
                    if (beads)
                    {
                        // 剑珠界面的暂停筛选只列暂停剑位，选中靠点选剑珠，不再自动聚焦第一颗暂停星。
                        Filter(3);
                        ShowCodex(13);
                        results["pausedFilter"] = Value("jiansuLibraryFilter") == 3 && CodexSlot() == 13 && TryBead(13, out _);
                    }
                    else
                    {
                        Tap(Button("JPausedFilter"));
                        results["pausedFilter"] = Value("jiansuLibraryFilter") == 3 && SoulUI.SelectedSlot == 13;
                    }
                    capture("暂停剑位");
                    if (beads) Filter(0); else Tap(Button("JPausedFilter"));
                    SoulUI.SelectSlot(15);
                    Difficulty();
                    capture("传奇难度确认");
                    results["difficultyPrompt"] = Confirming() && Main.GameMode == initialMode &&
                        Main.getGoodWorld == initialWorthy && double.IsPositiveInfinity(Age());
                    Tap(Button("JHostModeButton"));
                    results["difficultyCancel"] = !Confirming() && !SoulDifficulty.Instance.Applied && Main.GameMode == initialMode;
                    Difficulty();
                    Tap(Button("JArrangeModeButton"));
                    capture("B4-新星亮起");
                    results["starLit"] = SoulDifficulty.Instance.Applied && soul.LegendaryOn && Age() >= 0 && Age() < 2.4 &&
                        SoulUI.SelectedSlot == 15 && ReferenceEquals(legendary,soul.LegendaryHost) && soul.Active.Contains(legendary);
                    Difficulty();
                    Tap(Button("JArrangeModeButton"));
                    capture("恢复难度后");
                    results["difficultyRestored"] = !SoulDifficulty.Instance.Applied && Main.GameMode == initialMode &&
                        Main.getGoodWorld == initialWorthy && Main.ActiveWorldFileData.ForTheWorthy == initialWorldFlag &&
                        ReferenceEquals(legendary,soul.LegendaryHost) && !soul.Active.Contains(legendary) && double.IsPositiveInfinity(Age());
                    if (beads) Filter(3); else Tap(Button("JPausedFilter"));
                    var paused = soul.ItemAt(beads ? 13 : SoulUI.SelectedSlot);
                    if (beads) ShowCodex(13);
                    Tap(Button("JReturnButton"));
                    results["pausedNext"] = player.inventory.Count(item => ReferenceEquals(item,paused)) == 1 &&
                        SoulUI.SelectedSlot == SoulItem.LegendarySlotId && Value("jiansuLibraryFilter") == 3;
                    // 剑籍不会跟着选中剑位走，取回后下一颗暂停星也要点选它的剑珠。
                    if (beads) ShowCodex(15);
                    Tap(Button("JReturnButton"));
                    results["pausedLast"] = Value("jiansuLibraryFilter") == 0 && soul.LegendaryHost.IsAir &&
                        player.inventory.Count(item => ReferenceEquals(item,legendary)) == 1 &&
                        Value("locatedBackpackSlot") == Array.IndexOf(player.inventory,legendary);
                    capture("暂停物品归还");
                }
                finally
                {
                    if (SoulDifficulty.Instance.Applied) SoulDifficulty.Toggle(out _);
                    soul.LoadData(savedSoul);
                    soul.RefreshStats();
                    Array.Copy(before,player.inventory,before.Length);
                }
            }
            // 填充同族可寄宿武器，验证列表末端行能实际滚到并拖拽。
            for (int slot = 1; slot < 49; slot++)
                player.inventory[slot] = new Item(ItemID.Starfury);
            var duplicate = new Item(ItemID.Starfury);
            player.inventory[49] = duplicate;
            Filter(1);
            bool startsBelow = !TrySource(49, out _);
            if (beads)
            {
                // 剑珠列没有滚动条，滚轮直接把末端的剑珠滚进视野。
                Source(49);
                results["wheelLibrary"] = startsBelow && TrySource(49, out _);
            }
            else
            {
                Rectangle track = Button("JLibraryTrack");
                Move(new Vector2(track.Center.X, track.Top + 17), true, true);
                Move(new Vector2(track.Center.X, track.Bottom - 1), true);
                Move(new Vector2(track.Center.X, track.Bottom - 1), false);
                results["dragLibrary"] = TrySource(49, out _) && HostingDrag.GetValue(null) == null;
            }
            Move(Source(49), true, true);
            MoveSky(Sky, true);
            bool duplicateRejected = !DropAllowed();
            MoveSky(Sky, false);
            results["scrolledLastSlot"] = startsBelow;
            results["duplicateRejected"] = duplicateRejected && ReferenceEquals(player.inventory[49], duplicate) && soul.ItemAt(12).IsAir;
        }
        finally
        {
            Array.Copy(before, player.inventory, before.Length);
            soul.LoadData(savedSoul);
            soul.RefreshStats();
            SoulUI.SelectSlot(0);
            Tap(Button("JArrangeModeButton"));
            if (beads) Filter(0);
            else Tap(((Rectangle[])typeof(SoulUI).GetProperty("JiansuLibraryFilters", Hidden).GetValue(null))[0]);
        }

        foreach (var result in results) check?.Invoke(result.Value, $"剑宿 {width}×{height} {result.Key}");
        bool passed = results.Values.All(result => result);
        if (!passed)
            throw new InvalidOperationException("剑宿寄宿验证失败：" + string.Join("、", results.Where(result => !result.Value).Select(result => result.Key)));
        return new { passed, targetSupportSlot = 12, checks = results };

        // 剑珠界面是宽屏且不是紧凑排版。紧凑档仍是原来的列表，筛选、工具页和滚动条沿用列表的操作。
        float Unit()
        {
            object view = SkyView.GetValue(null);
            return (float)view.GetType().GetProperty("Scale").GetValue(view) * Main.UIScale;
        }
        bool Beads() => (bool)Wide.GetValue(null) && Unit() >= .75f;
        int Px(float display) => (int)(display / Math.Max(.1f, Unit()));
        // 剑籍里的按钮依赖绘制建立的详情和入场时长，无界面的回归没有绘制，点不到这些按钮。
        bool CanUseCodex() => !beads || !Main.dedServ;

        void Move(Vector2 point, bool held, bool pressed = false) => JiansuArrangementProbe.Input(point, width, height, held, pressed, sky: false);
        void MoveSky(Vector2 point, bool held) => JiansuArrangementProbe.Input(point, width, height, held, false);
        void Tap(Rectangle rectangle) => TapAt(rectangle.Center.ToVector2());
        void TapAt(Vector2 point)
        {
            Move(point, true, true);
            Move(point, false);
        }
        void ShiftClick(Vector2 point)
        {
            var keys = Main.keyState;
            try
            {
                Main.keyState = new KeyboardState(Keys.LeftShift);
                Move(point,true,true);
                Move(point,false);
            }
            finally { Main.keyState = keys; }
        }

        // 筛选行紧跟筛选按钮右侧，按显示像素换算。点之前用正式命中函数核对，位置变了就报错，不悄悄点空。
        Vector2 Choice(int choice)
        {
            Rectangle button = Button("JFilterButton");
            var point = new Point(button.Right + Px(40), button.Top + Px(15) + choice * Px(32));
            if ((int)FilterChoice.Invoke(null, [point]) != choice)
                throw new InvalidOperationException($"剑宿筛选第 {choice} 行与正式界面不符：{point}");
            return point.ToVector2();
        }
        void OpenFilter()
        {
            if (!(bool)FilterOpen.GetValue(null)) Tap(Button("JFilterButton"));
        }
        // 0 全部、1 待寄宿、2 已在阵中、3 暂停。剑珠界面从筛选菜单进入，列表档点原来的筛选按钮。
        void Filter(int choice)
        {
            if (!beads)
            {
                Tap(filters[choice]);
                return;
            }
            OpenFilter();
            TapAt(Choice(choice));
        }
        // 剑珠界面把「按伤害」并进筛选菜单。
        void Sort()
        {
            if (!beads)
            {
                Tap(Button("JLibrarySort"));
                return;
            }
            OpenFilter();
            TapAt(Choice(4));
        }
        // 剑珠界面把笔记、推荐、记录收进「更多」，世界难度、动效和旧界面收进设置。
        void Tool(int index)
        {
            if (!beads)
            {
                Tap((Rectangle)typeof(SoulUI).GetMethod("JToolBounds", Hidden).Invoke(null, [index]));
                return;
            }
            if (!(bool)MoreOpen.GetValue(null)) Tap(Button("JMoreButton"));
            Tap((Rectangle)MenuRow.Invoke(null, [index]));
        }
        void Gear(int row)
        {
            if (!(bool)GearOpen.GetValue(null)) Tap(Button("JGearButton"));
            Tap((Rectangle)MenuRow.Invoke(null, [row]));
        }
        // 确认提示出现后，确认和取消仍是排布、寄宿两个按钮，两种排版共用。
        void Difficulty()
        {
            if (beads) Gear(1);
            else Tap(Button("JDifficultyButton"));
        }

        // 滚到某个剑位的剑珠并返回中心。剑珠列只用滚轮，没有可拖的滚动条。
        Vector2 Bead(int slot)
        {
            for (int i = 0; i < 58; i++)
            {
                if (TryBead(slot, out Vector2 center)) return center;
                int previous = PlayerInput.ScrollWheelDelta;
                try
                {
                    PlayerInput.ScrollWheelDelta = center.Y < Button("JiansuLibraryList").Center.Y ? 120 : -120;
                    Move(new Vector2(40, 550), false);
                }
                finally { PlayerInput.ScrollWheelDelta = previous; }
            }
            throw new InvalidOperationException("剑珠未能滚进剑库：" + slot);
        }

        bool TryBead(int slot, out Vector2 center)
        {
            object stars = ReadNodes.Invoke(null, [soul, false]);
            object library = ReadLibrary.Invoke(null, [stars, player]);
            var rows = (IEnumerable)library.GetType().GetProperty("Rows").GetValue(library);
            foreach (object row in rows)
            {
                object entry = row.GetType().GetProperty("Entry").GetValue(row);
                object star = entry.GetType().GetProperty("Slot").GetValue(entry);
                if (star == null || (int)star.GetType().GetProperty("Id").GetValue(star) != slot) continue;
                Rectangle box = (Rectangle)row.GetType().GetProperty("Bounds").GetValue(row);
                center = box.Center.ToVector2();
                return VisibleRow.Invoke(null, [box]) is true;
            }
            center = default;
            return false;
        }

        int CodexSlot()
        {
            object pick = Codex.GetValue(null);
            return pick == null ? int.MinValue : (int)pick.GetType().GetProperty("Slot").GetValue(pick);
        }
        Item CodexItem() => (Item)Codex.GetValue(null).GetType().GetProperty("Item").GetValue(Codex.GetValue(null));
        // 现行交互：剑籍只跟随主动点选的剑珠，再点一次会收起，所以只在没显示这把剑时点。
        // 点开后重画一次正式界面并拨动界面时钟，等详情建立、入场时长走完，剑籍里的按钮才会响应。
        void ShowCodex(int slot)
        {
            object pick = Codex.GetValue(null);
            bool shown = pick != null && (int)pick.GetType().GetProperty("Slot").GetValue(pick) == slot &&
                ReferenceEquals(pick.GetType().GetProperty("Item").GetValue(pick), soul.ItemAt(slot));
            if (!shown) TapAt(Bead(slot));
            if (Main.dedServ || pageInput == null) return;
            pageInput(null, new Point(-100, -100), false);
            Clock.SetValue(null, (double)Clock.GetValue(null) + .3);
        }

        Vector2 Source(int index)
        {
            for (int i = 0; i < 58; i++)
            {
                if (TrySource(index, out Vector2 center)) return center;
                int previous = PlayerInput.ScrollWheelDelta;
                try
                {
                    PlayerInput.ScrollWheelDelta = center.Y < Button("JiansuLibraryList").Center.Y ? 120 : -120;
                    Move(new Vector2(40, 550), false);
                }
                finally { PlayerInput.ScrollWheelDelta = previous; }
            }
            throw new InvalidOperationException("背包武器未能滚入剑库：" + index);
        }

        bool TrySource(int index, out Vector2 center)
        {
            object stars = ReadNodes.Invoke(null, [soul, false]);
            object library = ReadLibrary.Invoke(null, [stars, player]);
            var rows = (IEnumerable)library.GetType().GetProperty("Rows").GetValue(library);
            foreach (object row in rows)
            {
                object entry = row.GetType().GetProperty("Entry").GetValue(row);
                if ((int)entry.GetType().GetProperty("BackpackSlot").GetValue(entry) != index) continue;
                Rectangle box = (Rectangle)row.GetType().GetProperty("Bounds").GetValue(row);
                center = box.Center.ToVector2();
                return VisibleRow.Invoke(null, [box]) is true;
            }
            center = default;
            return false;
        }
    }

    private static Rectangle Button(string name) => (Rectangle)typeof(SoulUI).GetProperty(name, Hidden).GetValue(null);
    private static object Drop()
    {
        object drag = HostingDrag.GetValue(null);
        return drag?.GetType().GetProperty("Drop").GetValue(drag);
    }
    private static bool DropAllowed() => Drop() is { } target && (bool)target.GetType().GetProperty("Allowed").GetValue(target);
    private static int DropSlot() => Drop() is { } target ? (int)target.GetType().GetProperty("Slot").GetValue(target) : -1;
}
