using System.Linq;
using UnityEngine;
using Habitat = ProjectZ.MapAuthoring.HabitatEnvironment;
using Kind = ProjectZ.MapAuthoring.MapFacilityKind;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        enum Department { Zoo, Hunting, Premium }
        enum Shelf { All, Land, Buildings, Decor, Garden, Shelter, Grounds, Rope, Ammo, Lures, Traps, Wire, Upgrade, Diamonds }
        enum ShopReturn { Back, Place, Locate, Depart, Storage }
        sealed class Product
        {
            internal readonly string Sku;
            internal readonly Kind? Facility;
            internal readonly Habitat? Environment;
            internal bool Land => Environment.HasValue;
            internal readonly HuntingOffer Hunt;
            internal readonly Shelf Section;
            internal readonly int Gems;
            internal bool Special => Gems > 0 || Section == Shelf.Upgrade;
            internal Department Shop => Gems > 0 ? Department.Premium : Section == Shelf.Upgrade || Hunt != null || Section == Shelf.Shelter ? Department.Hunting : Department.Zoo;
            internal bool Prop => Section is Shelf.Decor or Shelf.Garden;
            internal readonly ZooKioskKind Kiosk;
            internal bool HasParkModel => Prop ? ZooDecoration.DesignOf(Sku).price > 0 : Kiosk != ZooKioskKind.Snack;
            internal int Price => Land ? ZooStore.LandPrice(Environment.Value) : Hunt != null ? Hunt.Price : Prop ? ZooStore.DecorationPrice(Sku) :
                Facility.HasValue ? ZooStore.BuildingPrice(Facility.Value) : ZooKiosk.Cost(Kiosk);

            internal Product(string sku, Shelf section = Shelf.Decor)
            {
                Sku = sku;
                Section = section;
            }

            internal Product(Habitat type) : this("Land" + type, Shelf.Land) => Environment = type;
            internal Product(ZooKioskKind type) : this(ZooAmenityArt.Sku(type), Shelf.Buildings) => Kiosk = type;
            internal Product(int gems) : this("Diamonds" + gems, Shelf.Diamonds) => Gems = gems;
            internal Product(Kind kind, Shelf section) : this(kind.ToString(), section) => Facility = kind;
            internal Product(HuntingOffer item) : this(item.Key, item.Shelf switch
            {
                HuntingShelf.Grounds => Shelf.Grounds,
                HuntingShelf.Rope => Shelf.Rope,
                HuntingShelf.Ammo => Shelf.Ammo,
                HuntingShelf.Lures => Shelf.Lures,
                HuntingShelf.Traps => Shelf.Traps,
                _ => Shelf.Wire
            }) => Hunt = item;
        }

        static readonly Product[] Catalogue = new Product[]
        {
            new(Habitat.Grassland), new(Habitat.Forest), new(Habitat.Waterside),
            new(ZooKioskKind.Snack), new(Kind.StaffOffice, Shelf.Buildings),
            new(Kind.Transport, Shelf.Buildings), new(ZooKioskKind.Juice), new(ZooKioskKind.Gift), new(ZooKioskKind.Rest),
            new("Bench"), new("StreetLight"), new("FlowerBed_01"), new("FlowerBed_02"), new("FlowerBed_03"),
            new("FlowerBed_09"), new("FlowerBed_12")
        }.Concat(ZooDecoration.Designs.Select(d=>new Product(d.sku, d.garden ? Shelf.Garden : Shelf.Decor)))
         .Concat(HuntingShop.Offers.Where(h=>h.Ground).Select(h=>new Product(h)))
         .Append(new Product(Kind.Shelter, Shelf.Shelter))
         .Append(new Product("CaptureLimit", Shelf.Upgrade))
         .Concat(new[] { new Product(30), new Product(100), new Product(300) })
         .Concat(HuntingShop.Offers.Where(h=>!h.Ground).Select(h=>new Product(h))).ToArray();

        bool Shopping;
        Storefront market;
        Product requested;
        ShopReturn returnAction;
        int PendingOrders => herd.Data.landOrders.Count + herd.Data.orders.Count + herd.Data.KioskStock + herd.Data.decorations.Count(d => !d.installed);
        ZooPlacement.Item Building(Kind kind)
        {
            if (kind == Kind.StaffOffice && herd.Data.installed.Contains(Kind.RestRoom) &&
                !herd.Data.installed.Contains(Kind.StaffOffice)) kind = Kind.RestRoom;
            return placement.Items.First(i => i.facility && i.facility.kind == kind);
        }

        string DecorName(string sku) => sku switch
        {
            "Bench" => Word("나무 벤치","Wooden bench"),
            "StreetLight" => Word("공원 가로등","Park lamp"),
            "FlowerBed_01" => Word("노을 화단","Sunset planter"),
            "FlowerBed_02" => Word("분홍 화단","Pink planter"),
            "FlowerBed_03" => Word("귤빛 화단","Citrus planter"),
            "FlowerBed_09" => Word("눈꽃 화단","Snowdrop planter"),
            "FlowerBed_12" => Word("꽃길 화단","Blossom border"),
            _ => ZooDecoration.DesignOf(sku) is { price: > 0 } d ? Word(d.ko, d.en) : Word("장식","Decoration")
        };

        bool landShelf;
        void OpenLandMarket()
        {
            BrowseMarket(null);
            landShelf = Shopping;
        }

        ZooPen Plot(Product p) => herd.Pens.First(h => h.Region.environment == p.Environment &&
            ZooStore.LandNumber(h.Region.habitatId) == 1);
        ZooPen InStorage(Product p) => herd.Pens.FirstOrDefault(h => h.Region.environment == p.Environment &&
            herd.Data.landOrders.Contains(h.Region.habitatId));
        int PlotStock(Product p) => herd.Pens.Count(h => h.Region.environment == p.Environment &&
            herd.Data.landOrders.Contains(h.Region.habitatId));
        bool BuyPlot(Product p)
        {
            if (!herd.Store.CanBuyLand(p.Environment.Value)) return false;
            var pen = herd.Pens.Where(h => h.Region.environment == p.Environment && !herd.Data.IsLandPurchased(h.Region))
                .OrderBy(h => ZooStore.LandNumber(h.Region.habitatId)).FirstOrDefault();
            return pen != null && herd.PurchaseLand(pen);
        }
        static string PlotSku(ZooPen p) => "Land" + p.Region.environment;
        string ProductName(Product p) => p.Land ? RegionName(Plot(p).Region) + Word(" 사육장"," habitat") : p.Gems > 0 ? Word($"다이아 {p.Gems}개",$"{p.Gems} diamonds") :
            p.Special ? Word("포획 한도", "Capture limit") : p.Hunt != null ? p.Hunt.Name(ko) : p.Prop ? DecorName(p.Sku) :
            p.Facility.HasValue ? FacilityName(Building(p.Facility.Value).facility) : ZooKiosk.NameOf(p.Kiosk, ko);

        bool Stored(Product p) => p.Land ? InStorage(p) != null : p.Special ? false : p.Hunt != null ? !p.Hunt.Ground && herd.Data.hunting.Count(p.Hunt) > 0 :
            p.Prop ? herd.Data.decorations.Exists(d => !d.installed && d.sku == p.Sku) :
            p.Facility.HasValue ? herd.Data.orders.Contains(p.Facility.Value) : herd.Data.HasKioskOrder(p.Kiosk);

        bool NeedsExpansion(Product p) => p.Land &&
            herd.Store.LandOwned(p.Environment.Value) >= herd.Store.LandAvailable(p.Environment.Value) &&
            herd.Store.LandOwned(p.Environment.Value) < ZooStore.LandLimit(p.Environment.Value);
        bool PlotLocked(Product p) => p.Land && (!herd.Data.hunting.HasHabitat(p.Environment.Value) || NeedsExpansion(p));
        bool Operating(Product p) => p.Land ? !Stored(p) && herd.Store.LandOwned(p.Environment.Value)>=ZooStore.LandLimit(p.Environment.Value) : p.Facility.HasValue && herd.Data.IsInstalled(p.Facility.Value);
        bool BuyProduct(Product p) => p.Land ? BuyPlot(p) : p.Prop ? herd.Store.PurchaseDecoration(p.Sku) :
            p.Facility.HasValue ? herd.Store.PurchaseBuilding(p.Facility.Value) : herd.Store.PurchaseKiosk(p.Kiosk);

        bool CanPlace(Product p) => p.Land || p.Prop || p.Facility.HasValue ||
            guests.Roads.Sites.Any(c => placement.CanHostKiosk(c,guests.Roads));

        void OpenMarket() => BrowseMarket(null);
        void OpenProduct(Kind? kind) => BrowseMarket(kind?.ToString() ?? ZooAmenityArt.Sku(
            page == Page.Shops && shopIndex < Visits.kiosks.Count ? Visits.kiosks[shopIndex].kind : herd.Data.pendingKioskKind));

        void BrowseMarket(string sku)
        {
            if (!savingEnabled || Shopping || switchingScene || editing || offer != null) return;
            if (herd.Data.FirstHunt && (!herd.Data.NeedsLand || sku != null)) return;
            requested = Catalogue.FirstOrDefault(p => p.Sku == sku);
            returnAction = ShopReturn.Back;
            if (!ZooShopScene.Open(this))
            {
                Notify(Word("상점을 열 수 없습니다", "Cannot open shop"));
                return;
            }
            Close();
            Shopping = true;
            tracking = false;
            navigation.enabled = false;
            canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>().enabled = false;
        }

        internal void EnterMarket(ZooShopScene scene)
        {
            if (!savingEnabled || switchingScene || editing || offer != null ||
                herd.Data.FirstHunt && !herd.Data.NeedsLand) { scene.Leave(); return; }
            if (!Shopping) Close(); // Play directly from the shop scene.
            Shopping = true;
            tracking = false;
            navigation.enabled = false;
            canvas.enabled = false;
            view.enabled = false;
            market = new Storefront(this, scene, requested);
        }

        internal void ExitMarket()
        {
            var item = requested;
            var action = returnAction;
            requested = null;
            returnAction = ShopReturn.Back;
            landShelf = false;
            market = null;
            if (canvas && goldText && savingEnabled) RefreshGold(herd.Data.Gold);
            Shopping = false;
            // During editor shutdown the park's canvas can be destroyed before
            // the additive shop receives OnDisable.
            if (!canvas || !view || !navigation) return;
            view.enabled = true;
            navigation.enabled = true;
            canvas.enabled = true;
            canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>().enabled = true;
            if (!savingEnabled) return;
            if (!Mathf.Approximately(view.aspect, framedAspect)) FitScreen();
            UpdateLifeUI();
            if (herd.Data.FirstHunt)
            {
                if (action == ShopReturn.Place && item?.Environment == Habitat.Grassland && Stored(item))
                    PlaceProduct(item);
                return;
            }
            if (action == ShopReturn.Storage) { OpenStorage(); return; }
            if (action == ShopReturn.Depart && item?.Hunt?.Ground == true)
            {
                Depart();
                if (switchingScene) ZooTravel.RequestDestination(item.Hunt.Variant);
                return;
            }
            if (item == null || action == ShopReturn.Back || item.Hunt != null) return;
            PlaceProduct(item,action);
        }

        void PlaceProduct(Product item,ShopReturn action=ShopReturn.Place, ZooDecoration copy=null)
        {
            if (item.Land)
            {
                var pen = InStorage(item);
                if (action == ShopReturn.Locate) Visit(Page.Regions);
                else if (action == ShopReturn.Place && Stored(item))
                    BeginInstall(placement.Items.First(i => i.habitat == pen.Region));
                return;
            }
            if (action == ShopReturn.Locate && Operating(item))
            {
                Fly(Building(item.Facility.Value).Position, 7.5f, false);
                Notify(ProductName(item) + Word("  ·  운영 중", "  ·  Open"));
                return;
            }
            if (!Stored(item)) return;
            if (item.Prop)
            {
                var order = copy ?? herd.Data.decorations.Last(d=>!d.installed && d.sku==item.Sku);
                var prop = placement.Decoration(order.id);
                if (prop == null) { Notify(Word("장식을 불러오지 못해 보관함에 남겼어요", "Could not load this decoration. Kept in storage.")); return; }
                BeginInstall(prop);
            }
            else if (item.Facility.HasValue) BeginInstall(Building(item.Facility.Value));
            else
            {
                herd.Data.pendingKioskKind = item.Kiosk;
                StartShop();
            }
        }
    }
}
