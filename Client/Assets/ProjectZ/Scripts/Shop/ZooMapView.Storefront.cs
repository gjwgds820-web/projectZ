using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        // All renderers and buttons live under the additive shop scene. This controller
        // only holds references for the duration of one visit.
        sealed partial class Storefront
        {
            readonly ZooMapView park;
            readonly ZooShopScene scene;
            readonly Canvas canvas;
            readonly RectTransform root, top, sections, window, belt, previous, next, track, thumb, empty;
            readonly ZooShopRail rail;
            readonly Text zoo, field, office, premium, money, gems, emptyText;
            static readonly Shelf[] zooShelves = { Shelf.All, Shelf.Land, Shelf.Buildings, Shelf.Decor, Shelf.Garden, Shelf.Feed };
            static readonly Shelf[] openingShelves = { Shelf.Land };
            static readonly Shelf[] huntShelves = { Shelf.All, Shelf.Grounds, Shelf.Rope, Shelf.Ammo, Shelf.Lures,
                Shelf.Traps, Shelf.Wire, Shelf.Upgrade };
            static readonly Shelf[] officeShelves = { Shelf.Furniture, Shelf.OfficeExpansion, Shelf.Incubators };
            static readonly Shelf[] paidShelves = { Shelf.Diamonds };
            readonly bool firstOrder, shelterOrder;
            bool GuidedOrder => firstOrder || shelterOrder;
            bool LandOnly => firstOrder || park.herd.Data.NeedsLand;
            Shelf[] Shelves => LandOnly ? openingShelves : department switch
            {
                Department.Office => officeShelves,
                Department.Hunting => huntShelves,
                Department.Premium => paidShelves,
                _ => zooShelves
            };
            readonly Text[] filters = new Text[huntShelves.Length];
            readonly RawImage[] shelfIcons = new RawImage[huntShelves.Length];
            readonly List<Tile> cards = new();
            readonly List<Tile> shown = new();
            Department department;
            Shelf section;
            int columns, steps;
            float width, height, cardWidth, cardHeight;
            long balance = -1, diamonds = -1;
            ZooWorkKind listedWork;
            bool returning;
            string T(string kr, string en) => park.Word(kr, en);
            static readonly Color Milk = new Color32(255,253,238,255);
            static readonly Color Sea = new Color32(204,237,233,255);
            static readonly Color Apricot = new Color32(255,227,189,255);
            static readonly Color Blush = new Color32(255,222,210,255);
            static readonly Color Lime = new Color32(223,240,200,255);
            static readonly Color Lavender = new Color32(229,225,249,255);

            sealed class Tile
            {
                public Product Item;
                public RectTransform Box, Art, Label;
                public Text State, Badge;
                public ZooGlyph Symbol;
                public RawImage Preview;
            }

            public Storefront(ZooMapView owner, ZooShopScene host, Product focus)
            {
                park = owner;
                scene = host;
                // Keep the introductory shelf locked through payment and the
                // receipt. NeedsFirstPurchase itself changes while it is open.
                firstOrder = park.herd.Data.NeedsFirstPurchase;
                shelterOrder = park.GuidingShelter && focus?.Facility == ProjectZ.MapAuthoring.MapFacilityKind.Shelter;
                if (firstOrder) focus = null;
                var surface = new GameObject("Shop canvas", typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
                surface.transform.SetParent(host.transform, false);
                canvas = surface.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.pixelPerfect = true;
                canvas.sortingOrder = 30;
                var scaler = surface.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1440,810);
                scaler.matchWidthOrHeight = .5f;
                var sky = At(surface.transform, "Meadow", Mid, 0,0,0,0);
                sky.anchorMin = BL; sky.anchorMax = TR;
                sky.gameObject.AddComponent<ZooMarketLandscape>().raycastTarget = false;
                root = At(surface.transform, "Shop safe area", Mid,0,0,0,0);
                top = At(root, "Departments", new Vector2(.5f,1),0,-64,0,72);
                if (!GuidedOrder)
                {
                    var back = Panel(top,"Back to zoo",new Vector2(0,.5f),32,0,62,62,Milk,30);
                    Glyph(back,ZooIcon.Arrow,0,0,29,Ink).rectTransform.localRotation = Quaternion.Euler(0,0,180);
                    Action(back, Back);
                }
                var title = At(top,"Title",new Vector2(0,.5f),GuidedOrder ? 87 : 166,0,174,70);
                Glyph(title,ZooIcon.Shop,-49,1,56,Ink);
                park.Copy(title,T("상점","Shop"),34,1,91,58,35,Ink);
                var bar = Panel(top,"Main categories",Mid,0,0,640,74,Forest,35);
                Text Tab(Department tab, string name, ZooIcon icon, float x) =>
                    park.ButtonAt(bar, tab.ToString(), name, icon, x, 1, 150, 59, Forest, Cream, () => Switch(tab), 23);
                zoo = Tab(Department.Zoo, T("동물원","Zoo"), ZooIcon.Paw, -234);
                field = Tab(Department.Hunting, T("사냥터","Hunting"), ZooIcon.Map, -78);
                office = Tab(Department.Office, T("사무실","Office"), ZooIcon.Keeper, 78);
                premium = Tab(Department.Premium, T("유료재화","Premium"), ZooIcon.Diamond, 234);
                var purse = Panel(top,"Wallet",Right,-142,0,284,59,Ink,29,true);
                Glyph(purse,ZooIcon.Coin,-113,0,36,Honey);
                money = park.Copy(purse,"",-42,0,100,43,23,Milk,TextAnchor.MiddleCenter);
                Panel(purse,"Divider",Mid,16,0,2,27,new Color(1,1,1,.23f),1,true);
                Glyph(purse,ZooIcon.Diamond,45,0,32,Milk);
                gems = park.Copy(purse,"",96,0,66,43,23,Milk,TextAnchor.MiddleCenter);
                sections = At(root,"Subcategories",new Vector2(.5f,1),0,-152,756,55);
                for(int i=0;i<filters.Length;i++)
                {
                    int index = i;
                    filters[i] = park.ButtonAt(sections,"Filter "+i,"",ZooIcon.Home,(i-1.5f)*188,0,176,53,Milk,Forest,
                        ()=>Choose(Shelves[index]),21);
                    var offer = Catalogue.FirstOrDefault(p => p.Section == huntShelves[index])?.Hunt;
                    if (offer != null)
                    {
                        var icon = At(filters[i].transform.parent,"Preview",new Vector2(0,.5f),25,1,34,34).gameObject.AddComponent<RawImage>();
                        offer.Art(icon);
                        shelfIcons[i] = icon;
                    }
                }

                window = At(root,"Showcase",Mid,0,0,0,0);
                window.gameObject.AddComponent<Image>().color = Color.clear;
                window.gameObject.AddComponent<RectMask2D>();
                belt = At(window, "Goods",new Vector2(0,.5f),0,0,0,0);
                belt.pivot = new Vector2(0,.5f);
                rail = window.gameObject.AddComponent<ZooShopRail>();
                rail.viewport = window;
                rail.content = belt;
                rail.vertical = false;
                rail.inertia = true;
                rail.decelerationRate = .075f;
                rail.movementType = ScrollRect.MovementType.Clamped;
                rail.onValueChanged.AddListener(_=>PositionIndicator());
                previous = Arrow(-1);
                next = Arrow(1);
                track = Panel(root,"Scroll position",Bottom,0,43,230,16,Forest,8,true);
                thumb = Panel(track,"Handle",Mid,0,0,130,8,Honey,4,true);

                empty = Panel(root,"Empty storage",Mid,0,-53,516,239,Milk,35);
                Glyph(empty,ZooIcon.Home,0,64,55,Emerald);
                emptyText = park.Copy(empty,"",0,0,470,54,23,Ink,TextAnchor.MiddleCenter);
                park.ButtonAt(empty,"Browse",T("상품 둘러보기","Browse"),ZooIcon.Shop,0,-65,245,58,Emerald,Color.white,
                    ()=>Choose(Shelves[0]),21);
                BuildPopup();
                department = !LandOnly && park.returnAction == ShopReturn.Office ? Department.Office : focus?.Shop ?? Department.Zoo;
                Canvas.ForceUpdateCanvases();
                Resize();
                RefreshBalance();
                Choose(focus?.Section ?? (park.landShelf ? Shelf.Land : Shelves[0]));
                if (firstOrder) IntroduceHabitats();
                else if (focus != null)
                {
                    // A shortcut opens the shelf. Only a deliberate tap on a card opens its price dialog.
                    var tile = shown.Find(t => t.Item.Sku == focus.Sku);
                    if (tile == null) return;
                    if (steps > 0)
                        Arrange(Mathf.Clamp(Mathf.FloorToInt(tile.Box.anchoredPosition.x / cardWidth) - columns / 2, 0, steps));
                    if (shelterOrder) ZooSpotlight.Focus(canvas.transform, tile.Box);
                }
            }

            RectTransform Arrow(int direction)
            {
                var arrow = Panel(root,direction<0 ? "Previous column" : "Next column",Mid,0,0,56,70,Forest,26);
                var icon = Glyph(arrow,ZooIcon.Arrow,0,0,32,Milk);
                if (direction<0) icon.rectTransform.localRotation = Quaternion.Euler(0,0,180);
                Action(arrow,()=>rail.Step(direction));
                return arrow;
            }

            string Name(Shelf s) => s switch
            {
                Shelf.Upgrade => T("확장","Upgrades"),
                Shelf.Incubators => T("알 부화기", "Incubators"),
                Shelf.OfficeExpansion => T("휴게실 확장", "Expand lounge"),
                Shelf.Diamonds => T("다이아","Diamonds"),
                Shelf.Grounds => T("지역","Islands"),
                Shelf.Rope => T("로프","Ropes"),
                Shelf.Ammo => T("탄약","Ammo"),
                Shelf.Lures => T("유인","Lures"),
                Shelf.Traps => T("함정","Traps"),
                Shelf.Wire => T("와이어","Wire"),
                Shelf.Land => T("사육장 땅","Habitats"),
                Shelf.Buildings => T("건물","Buildings"),
                Shelf.Decor or Shelf.Furniture => T("꾸미기","Decor"),
                Shelf.Garden => T("조경","Garden"),
                Shelf.Feed => T("사료","Feed"),
                _ => T("전체","All")
            };

            static ZooIcon Symbol(Shelf s) => s switch
            {
                Shelf.Incubators => ZooIcon.Egg,
                Shelf.Upgrade or Shelf.OfficeExpansion => ZooIcon.Upgrade,
                Shelf.Diamonds => ZooIcon.Diamond,
                Shelf.Land => ZooIcon.Map,
                Shelf.Buildings => ZooIcon.Home,
                Shelf.Decor or Shelf.Furniture => ZooIcon.Star,
                Shelf.Garden => ZooIcon.Leaf,
                Shelf.Feed => ZooIcon.Carrot,
                _ => ZooIcon.Grid
            };

            void Switch(Department tab)
            {
                if (GuidedOrder || LandOnly && tab != Department.Zoo) return;
                department = tab;
                width = -1;
                Resize();
                Choose(Shelves[0]);
            }

            void Choose(Shelf filter)
            {
                if (firstOrder && filter != Shelf.Land || shelterOrder && filter != Shelf.Buildings) return;
                section = filter;
                Change(zoo,zoo.text,ZooIcon.Paw,department==Department.Zoo?Honey:Forest,department==Department.Zoo?Ink:Cream,!GuidedOrder);
                Change(field,field.text,ZooIcon.Map,department==Department.Hunting?Honey:Forest,department==Department.Hunting?Ink:Cream,!LandOnly);
                Change(office,office.text,ZooIcon.Keeper,department==Department.Office?Honey:Forest,department==Department.Office?Ink:Cream,!LandOnly);
                Change(premium,premium.text,ZooIcon.Diamond,department==Department.Premium?Honey:Forest,department==Department.Premium?Ink:Cream,!LandOnly);
                for (int i=0;i<Shelves.Length;i++)
                {
                    var s = Shelves[i];
                    Change(filters[i],Name(s),Symbol(s),
                        s==section ? Emerald : Milk,s==section ? Color.white : Forest,!GuidedOrder);
                }
                if (!cards.Any(c=>c.Item.Shop==department))
                {
                    var products = department == Department.Office ? OfficeCatalogue : Catalogue;
                    foreach (var item in products.Where(p=>p.Shop==department && (!firstOrder || p.Land)))
                        cards.Add(CreateTile(item));
                }
                shown.Clear();
                foreach (var tile in cards)
                {
                    var item = tile.Item;
                    bool show = (!item.Land || ZooStore.LandLimit(item.Environment.Value) > 0 || park.Stored(item)) &&
                        (!LandOnly || item.Land) && item.Shop == department &&
                        (section == Shelf.All || section == item.Section);
                    tile.Box.gameObject.SetActive(show);
                    if (!show) continue;
                    shown.Add(tile);
                    Paint(tile);
                    if (shelterOrder) tile.Box.GetComponent<Button>().interactable =
                        item.Facility == ProjectZ.MapAuthoring.MapFacilityKind.Shelter;
                }
                empty.gameObject.SetActive(shown.Count==0);
                emptyText.text = T("판매 중인 상품이 없어요","No items for sale");
                Arrange(0);
            }

            static Color Tint(Product item) => item.Feed != null ? FeedTint(item.Feed) :
                item.Hunt != null ? (item.Hunt.Shelf switch
            {
                HuntingShelf.Grounds => item.Hunt.Variant == 0 ? Sea : item.Hunt.Variant == 2 ? Apricot : Lavender,
                HuntingShelf.Rope => (item.Hunt.Tile / 3) switch { 0 => Lime, 1 => Sea, 2 => Lavender, _ => Apricot },
                HuntingShelf.Ammo => item.Hunt.Tile % 2 == 0 ? Sea : Apricot,
                HuntingShelf.Traps => Lavender,
                HuntingShelf.Lures => Lime,
                _ => Blush
            }) : item.Sku switch
            {
                "OfficeBed" => Lavender,
                "OfficeDesk" => Sea,
                "OfficeSofa" => Apricot,
                "OfficePlants" => Lime,
                "OfficeExpansion1" => Sea,
                "OfficeExpansion2" => Apricot,
                "LandGrassland" => Apricot,
                "LandForest" => Lime,
                "LandWaterside" => Sea,
                "Diamonds30" => Sea,
                "Diamonds100" => Lavender,
                "Diamonds300" => Apricot,
                "CaptureLimit" => Lime,
                "JuiceBar" or "CranePair" or "CherryTree" or "TrailMap" => Apricot,
                "ShadeRest" or "LilyPond" or "RoseArch" or "PawHedge" => Lavender,
                "GiftShop" or "Gazebo" or "FlowerCart" or "Pennants" => Lime,
                "PicnicTable" or "BirchGrove" or "BambooGrove" => Sea,
                "Kiosk" or "FlowerBed_03" => Apricot,
                "StaffOffice" or "StreetLight" or "FlowerBed_09" => Sea,
                "RestRoom" or "FlowerBed_01" or "Shelter" => Lime,
                "FlowerBed_02" => Lavender,
                _ => Blush
            };

            Texture2D ProductArt(Product item) => item.HasParkModel ?
                ZooAmenityArt.On(park.map).Preview(item.Sku) : Resources.Load<Texture2D>("ZooShop/" + item.Sku);

            Tile CreateTile(Product item)
            {
                bool officeItem = item.OfficeItem;
                var box = Panel(belt, item.Sku, new Vector2(0,.5f),0,0,272,officeItem ? 305 : 275,Milk,26);
                Action(box,()=>Detail(item));
                var art = At(box,"Content",Mid,0,officeItem ? 15 : 0,272,275);
                var sky = Panel(art,"Display",Mid,0,46,248,157,Tint(item),20,true);
                // A shallow plinth grounds each transparent cutout.
                bool lamp = item.Sku == "StreetLight";
                bool low = item.Sku == "FlowerBed_03" || item.Sku == "FlowerBed_09" || item.Sku == "FlowerBed_12";
                float y = lamp ? -62 : -51;
                Panel(sky,"Shade",Mid,0,y,lamp?54:158,19,new Color32(65,105,72,37),10,true);
                Panel(sky,"Light",Mid,0,y+2,lamp?35:131,13,new Color32(65,105,72,32),7,true);
                var picture = At(sky, "Model", Mid,0,low?-9:1,198,148.5f).gameObject.AddComponent<RawImage>();
                Text badge = null;
                if (item.Feed != null)
                {
                    FeedArt(picture, item.Feed);
                    var tag = Panel(sky,"Stock",Mid,80,55,78,33,Forest,16,true);
                    badge = park.Copy(tag,"",0,1,70,29,17,Milk,TextAnchor.MiddleCenter);
                }
                else if (item.Hunt != null)
                {
                    item.Hunt.Art(picture);
                    var tag = Panel(sky,"Stock",Mid,80,55,78,33,Forest,16,true);
                    badge = park.Copy(tag,"",0,1,70,29,17,Milk,TextAnchor.MiddleCenter);
                }
                else if (item.Incubator) SetIncubatorArt(picture, 141);
                else if (item.ExpansionStage > 0) SetExpansionArt(picture, item.ExpansionStage, false);
                else if (item.Furniture.HasValue) SetFurnitureArt(picture, item.Furniture.Value, 218, 141);
                else if (item.Land) PlotArt(picture, item, 155);
                else if (item.Special) RewardArt(picture,ArtIndex(item),160);
                else if (!item.HasParkModel) picture.texture = ProductArt(item);
                picture.raycastTarget = false;
                if (firstOrder && item.Land)
                {
                    if (StarterPlot(item))
                    {
                        var badgeBox = Panel(sky,"Starter habitat",Mid,-61,54,104,32,Forest,16,true);
                        park.Copy(badgeBox,T("첫 사육장","Start here"),0,0,96,27,17,Milk,TextAnchor.MiddleCenter);
                    }
                    else box.GetComponent<Button>().interactable = false;
                }
                park.Copy(art,park.ProductName(item),0,officeItem ? -54 : -58,246,officeItem ? 35 : 40,25,Ink,TextAnchor.MiddleCenter);
                if (item.Incubator)
                    badge = park.Copy(art,"",0,-88,242,25,19,Forest,TextAnchor.MiddleCenter);
                else if (officeItem)
                {
                    var bonus = item.ExpansionStage > 0 ? BedroomChange(item.ExpansionStage) : park.FurnitureBonus(item.Furniture.Value);
                    park.Copy(art,bonus,0,-88,242,25,19,Forest,TextAnchor.MiddleCenter);
                }
                bool wide=item.Special || item.Land || item.Prop || officeItem || item.Feed != null;
                var label = Panel(art,"Price",Mid,0,officeItem ? -130 : -103,wide ? 189 : 153,41,Lime,20,true);
                var icon = Glyph(label,ZooIcon.Coin,wide ? -70 : -51,0,27,Forest);
                var state = park.Copy(label,"",16,1,wide ? 137 : 103,34,21,Forest,TextAnchor.MiddleCenter);
                return new Tile{Item=item,Box=box,Art=art,Label=label,Symbol=icon,State=state,Badge=badge,
                    Preview=item.HasParkModel ? picture : null};
            }

            string Cost(Product item) => item.Price == 0 ? T("무료","Free") : $"{item.Price:N0} G";

            void Paint(Tile tile)
            {
                if (tile.Item.Feed != null) { PaintFeed(tile); return; }
                if (tile.Item.Incubator) { PaintIncubator(tile); return; }
                if (tile.Item.ExpansionStage > 0) { PaintExpansion(tile); return; }
                if (tile.Item.Furniture.HasValue) { PaintFurniture(tile); return; }
                if (tile.Item.Special) { PaintSpecial(tile); return; }
                if (tile.Item.Hunt != null) { PaintHunt(tile); return; }
                if (park.BuildingInProgress(tile.Item))
                {
                    tile.State.text = T("공사 중","Building");
                    tile.State.color = Ink;
                    tile.Symbol.icon = ZooIcon.Clock;
                    tile.Symbol.color = Forest;
                    tile.Symbol.SetVerticesDirty();
                    tile.Label.GetComponent<ZooPlate>().color = Honey;
                    return;
                }
                bool stored = FromStorage(tile.Item, false), live = park.Operating(tile.Item);
                bool locked = park.PlotLocked(tile.Item) && !stored;
                tile.State.text = stored ? T("보관 중","Stored") : live ? T("운영 중","Open") : Cost(tile.Item);
                if (tile.Item.Retail && !stored)
                    tile.State.text = $"{ZooKiosk.BuildCost}–{ZooKiosk.TopSitePrice} G";
                if (tile.Item.Land)
                {
                    var type = tile.Item.Environment.Value;
                    if (stored) tile.State.text += "  ×" + park.PlotStock(tile.Item);
                    else if (live) tile.State.text = T("구매 한도", "Limit reached");
                    else tile.State.text += $"  ·  {park.herd.Store.LandOwned(type)}/{park.herd.Store.LandAvailable(type)}";
                }
                if (tile.Item.Prop && !stored)
                {
                    int count=park.herd.Data.DecorationCount(tile.Item.Sku);
                    tile.State.text=count>=ZooDecoration.Limit ? T("구매 한도","Limit reached") : Cost(tile.Item)+$"  ·  {count}/{ZooDecoration.Limit}";
                }
                if (locked)
                {
                    var type = tile.Item.Environment.Value;
                    int next = park.herd.Store.NextLandExpansion(type);
                    tile.State.text = !park.herd.Data.hunting.HasHabitat(type)
                        ? HuntingShop.GroundName(HuntingShop.GroundFor(type),park.ko)
                        : T($"지도 확장 {next}회",$"Expand ×{next}");
                }
                tile.State.color = locked ? Faded : live ? Color.white : Ink;
                tile.Symbol.icon = locked ? ZooIcon.Lock : stored ? ZooIcon.Storage : live ? ZooIcon.Check : ZooIcon.Coin;
                tile.Symbol.color = live ? Mint : Forest;
                tile.Symbol.SetVerticesDirty();
                tile.Label.GetComponent<ZooPlate>().color = locked ? Mist : stored ? Honey : live ? Emerald : new Color32(255,234,173,255);
            }

            void Resize()
            {
                var area = Screen.safeArea;
                if (area.width>0 && area.height>0 && Screen.width>0 && Screen.height>0)
                {
                    var min = new Vector2(area.xMin/Screen.width,area.yMin/Screen.height);
                    var max = new Vector2(area.xMax/Screen.width,area.yMax/Screen.height);
                    if (root.anchorMin != min) root.anchorMin = min;
                    if (root.anchorMax != max) root.anchorMax = max;
                }
                if (width == root.rect.width && height == root.rect.height) return;
                width = root.rect.width;
                height = root.rect.height;
                bool vertical = height > width * 1.12f;
                columns = vertical ? 2 : 4;
                float headScale = Mathf.Min(1,width/1300f,height/730f);
                bool hunting = department == Department.Hunting;
                bool split = hunting && width < 1050;
                int tabsPerRow = split ? 6 : Shelves.Length;
                int spacing = !hunting ? 188 : split ? 153 : 131;
                int tabWidth = spacing - (hunting ? 8 : 12);
                float tabScale = Mathf.Min(1,(width-24)/(spacing*tabsPerRow),height/730f);
                for (int i=0;i<filters.Length;i++)
                {
                    var tab = (RectTransform)filters[i].transform.parent;
                    tab.gameObject.SetActive(i<Shelves.Length);
                    if (i>=Shelves.Length) continue;
                    int row = i/tabsPerRow;
                    int rowSize = Mathf.Min(tabsPerRow, Shelves.Length - row*tabsPerRow);
                    tab.anchoredPosition = new Vector2((i%tabsPerRow-(rowSize-1)*.5f)*spacing,-64*row);
                    tab.sizeDelta = new Vector2(tabWidth,53);
                    filters[i].rectTransform.sizeDelta = new Vector2(tabWidth-48,30);
                    var glyph = tab.GetComponentInChildren<ZooGlyph>(true);
                    glyph.rectTransform.anchoredPosition = new Vector2(25-tabWidth*.5f,0);
                    glyph.gameObject.SetActive(!hunting || !shelfIcons[i]);
                    if (shelfIcons[i]) shelfIcons[i].gameObject.SetActive(hunting);
                }
                top.localScale = Vector3.one*headScale;
                top.sizeDelta = new Vector2(width/headScale-60,72);
                top.anchoredPosition = new Vector2(0,-64*headScale);
                sections.localScale = Vector3.one*tabScale;
                sections.anchoredPosition = new Vector2(0,-110*headScale-42*tabScale);
                float header = 110*headScale + (split ? 150 : 86)*tabScale;
                float footer = vertical ? 112 : 77;
                float rowsHeight = Mathf.Min(height-header-footer,vertical ? 940 : 700);
                cardWidth = Mathf.Min((width-(vertical?108:152))/columns,rowsHeight*.59f);
                cardHeight = Mathf.Min(rowsHeight/2, cardWidth*(vertical?1.23f:1.08f));
                window.sizeDelta = new Vector2(columns*cardWidth,rowsHeight);
                window.anchoredPosition = new Vector2(0,(footer-header)/2);
                previous.anchoredPosition = window.anchoredPosition + Vector2.left*(window.sizeDelta.x/2+(vertical?24:36));
                next.anchoredPosition = new Vector2(-previous.anchoredPosition.x,previous.anchoredPosition.y);
                previous.localScale = next.localScale = Vector3.one*(vertical?.77f:1);
                track.anchoredPosition = new Vector2(0,Mathf.Max(33,height*.5f+window.anchoredPosition.y-cardHeight-35));
                // Leave room for the hand below the CTA, away from the price and receipt.
                float handSpace = GuidedOrder ? Mathf.Min(92, height * .11f) : 0;
                popup.anchoredPosition = Vector2.up * (handSpace * .5f);
                popup.localScale = Vector3.one*Mathf.Min(1.12f,(width-40)/514,(height-36-handSpace)/635);
                empty.localScale = Vector3.one*Mathf.Min(1,width/550);
                Arrange(0);
            }

            void Arrange(int first)
            {
                int count = shown.Count;
                bool single = count <= columns;
                int total = single ? count : (count+1)/2;
                steps = Mathf.Max(0,total-columns);
                float stride = single ? Mathf.Min(window.sizeDelta.x/Mathf.Max(count,1),cardWidth*1.27f) : cardWidth;
                float start = Mathf.Max(0,(window.sizeDelta.x-stride*total)/2);
                float tileHeight = count == 0 ? 275f : shown[0].Box.sizeDelta.y;
                float tileScale = Mathf.Min((stride-17)/272f,(cardHeight*(single?1.45f:1)-20)/tileHeight);
                belt.sizeDelta = new Vector2(Mathf.Max(window.sizeDelta.x,total*stride),window.sizeDelta.y);
                for (int i=0;i<count;i++)
                {
                    int group = i / (2*columns);
                    int across = Mathf.Min(columns,total-group*columns);
                    int column = group*columns + (i % (2*columns)) % across;
                    int row = (i % (2*columns))/across;
                    var tile = shown[i];
                    float x = start+(column+.5f)*stride;
                    if (columns == 2 && row == 1 && count == 3) x += stride*.5f;
                    tile.Box.anchoredPosition = new Vector2(x,single ? 0 : (.5f-row)*cardHeight);
                    tile.Box.localScale = Vector3.one*tileScale;
                }
                rail.Configure(steps,first);
                track.gameObject.SetActive(steps>0);
                thumb.sizeDelta = new Vector2(219f*columns/(columns+steps),8);
                PositionIndicator();
            }

            void PositionIndicator()
            {
                if (!previous || !next) return;
                // Render only the visible shelf and its incoming edge. Land-only
                // opening visits don't need the garden meshes or their cutouts.
                float edge = window.sizeDelta.x;
                foreach (var tile in shown)
                {
                    if (!tile.Preview || tile.Preview.texture) continue;
                    float x = tile.Box.anchoredPosition.x + belt.anchoredPosition.x;
                    if (x >= -cardWidth*.72f && x <= edge+cardWidth*.72f)
                        tile.Preview.texture = ProductArt(tile.Item);
                }
                float p = Mathf.Clamp01(rail.horizontalNormalizedPosition);
                previous.gameObject.SetActive(steps>0 && p>.005f);
                next.gameObject.SetActive(steps>0 && p<.995f);
                thumb.anchoredPosition = new Vector2((219-thumb.sizeDelta.x)*(p-.5f),0);
            }

            void RefreshBalance()
            {
                // A building can finish while browsing without a change in either currency.
                var work = park.herd.Data.work.kind;
                bool changed = listedWork != work;
                if (!FeedStockChanged() && !changed && balance==park.herd.Data.Gold && diamonds==park.herd.Data.diamonds) return;
                if (changed)
                {
                    listedWork = work;
                    foreach (var tile in shown) Paint(tile);
                }
                diamonds = park.herd.Data.diamonds;
                gems.text = $"{diamonds:N0}";
                balance = park.herd.Data.Gold;
                money.text = $"{balance:N0} G";
                if (dialog.gameObject.activeSelf) RefreshDetail();
            }

            public void Tick()
            {
                if (returning) return;
                Resize();
                RefreshBalance();
                AnimatePurchase();
                if (GuidedOrder) return;
                var keys = Keyboard.current;
                if (keys==null) return;
                if (keys.escapeKey.wasPressedThisFrame) Back();
                else if (!dialog.gameObject.activeSelf)
                {
                    if (keys.leftArrowKey.wasPressedThisFrame) rail.Step(-1);
                    if (keys.rightArrowKey.wasPressedThisFrame) rail.Step(1);
                }
            }
        }
    }
}
