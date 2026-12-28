using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectZ.MapEdit
{
    public sealed partial class ZooMapView
    {
        RectTransform storageShade;
        Text storageButton;

        void CloseStorage()
        {
            if(!storageShade) return;
            storageShade.gameObject.SetActive(false);
            Destroy(storageShade.gameObject);
            storageShade=null;
            tracking=false;
        }

        // The first paid order uses the same stored plot and installation as regular storage.
        void ChooseFirstHabitat(ZooPlacement.Item item)
        {
            tracking = false;
            bool controls = navigation.enabled;
            navigation.enabled = false;
            firstSteps.gameObject.SetActive(false);
            storageShade = Panel(lifeUI, "Storage shade", Mid, 0, 0, 0, 0, new Color(.02f,.13f,.11f,.22f), 0, true);
            storageShade.anchorMin = BL;
            storageShade.anchorMax = TR;
            storageShade.GetComponent<Image>().raycastTarget = true;
            var panel = Panel(storageShade, "First habitat", Mid, 0, 0, 604, 278, Cream, 34);
            panel.localScale = Vector3.one * Mathf.Min(1.1f, (safe.rect.width - 42) / 604, (safe.rect.height - 42) / 278);
            Glyph(panel, ZooIcon.Storage, -239, 86, 42, Forest);
            Copy(panel, Word("배치할 사육장 선택", "Choose a habitat"), 23, 86, 444, 48, 28, Ink);
            var row = Panel(panel, "Choose meadow", Mid, 0, -36, 540, 152, Mist, 24);
            var image = At(row, "Meadow", Mid, -186, 0, 140, 140).gameObject.AddComponent<RawImage>();
            var product = Catalogue.First(p => p.Environment == item.habitat.environment);
            Storefront.PlotArt(image, product, 144);
            Copy(row, ProductName(product), 18, 21, 232, 44, 27, Ink);
            int capacity = item.habitat.capacity;
            Copy(row, Word($"같은 종 최대 {capacity}마리", $"Up to {capacity} of one species"), 18, -21, 232, 39, 19, Forest);
            var badge = Panel(row, "Select", Mid, 190, 0, 112, 56, Emerald, 22, true);
            Copy(badge, Word("선택", "Select"), -10, 0, 74, 40, 21, Color.white, TextAnchor.MiddleCenter);
            Glyph(badge, ZooIcon.Arrow, 32, 0, 19, Color.white);
            Action(row, () =>
            {
                if (!storageShade || editing || !herd.Data.landOrders.Contains(item.habitat.habitatId)) return;
                ZooSpotlight.Clear(canvas.transform);
                navigation.enabled = controls;
                BeginInstall(item);
                CloseStorage();
                if (!editing) UpdateLifeUI();
            });
            ZooSpotlight.Focus(canvas.transform, row);
        }

        // The park owns storage. No shop scene, prices or purchases are involved.
        void OpenStorage()
        {
            if(!savingEnabled || editing || Shopping || switchingScene || storageShade || herd.Data.NeedsLand) return;
            HideParkMenu();
            Close();
            tracking=false;
            storageShade=Panel(lifeUI,"Storage shade",Mid,0,0,0,0,new Color(.02f,.13f,.11f,.61f),0,true);
            storageShade.anchorMin=BL;
            storageShade.anchorMax=TR;
            storageShade.GetComponent<Image>().raycastTarget=true;
            Action(storageShade,CloseStorage);
            storageShade.GetComponent<Button>().transition=Selectable.Transition.None;
            var panel=Panel(storageShade,"Park storage",Mid,0,0,712,582,Cream,34);
            panel.gameObject.AddComponent<UnityEngine.EventSystems.EventTrigger>();
            panel.localScale=Vector3.one*Mathf.Min(1.12f,(lastWidth-36)/712,(lastHeight-36)/582);
            Glyph(panel,ZooIcon.Storage,-294,235,42,Forest);
            Copy(panel,Word($"보관함   {PendingOrders}개",$"Storage   {PendingOrders}"),-67,235,386,49,29,Ink);
            var close=ButtonAt(panel,"Close storage","",ZooIcon.Cross,297,235,51,51,Mist,Forest,CloseStorage,17);
            IconTile(close,51,51,22,false);
            var viewport=At(panel,"Stored items",Mid,0,-32,664,468);
            viewport.gameObject.AddComponent<Image>().color=Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var list=viewport.gameObject.AddComponent<ScrollRect>();
            list.horizontal=false;
            list.viewport=viewport;
            list.movementType=ScrollRect.MovementType.Clamped;
            var top=new Vector2(.5f,1);
            list.content=At(viewport,"Orders",top,0,0,664,468);
            list.content.pivot=top;
            int index=0;

            void AddRow(Product product,int count,ZooDecoration copy, ZooKiosk service = null)
            {
                var row=Panel(list.content,product.Sku+(service!=null || copy?.rewarded==true ? " returned" : ""),top,0,-56-index++*116,650,104,Color.white,21,true);
                var image=At(row,"Model",Mid,-263,0,100,90).gameObject.AddComponent<RawImage>();
                image.raycastTarget=false;
                if(product.Land) Storefront.PlotArt(image,product,88);
                else image.texture=product.HasParkModel ? ZooAmenityArt.On(map).Preview(product.Sku) :
                    Resources.Load<Texture2D>("ZooShop/"+product.Sku);
                Copy(row,ProductName(product)+(service!=null ? $"  Lv.{service.level}" : "  ×"+count),-34,18,348,40,23,Ink);
                string state=service!=null ?
                    (service.kind==ZooKioskKind.Rest ? Word($"회수한 시설  ·  이용 {service.orders:N0}명",$"Returned  ·  {service.orders:N0} visits") :
                        Word($"회수한 시설  ·  누적 매출 {service.revenue:N0} G",$"Returned  ·  {service.revenue:N0} G earned")) :
                    copy==null ? Word("배치하면 사용할 수 있어요","Ready to place") :
                    copy.rewarded ? Word("회수한 상품  ·  경험치 지급 완료","Returned  ·  XP already earned") :
                    Word($"첫 배치 보상 가능  ·  경험치 +{ZooDecoration.FirstPlacementXp}",$"First placement  ·  +{ZooDecoration.FirstPlacementXp} XP");
                Copy(row,state,-34,-18,348,34,18,copy!=null && !copy.rewarded ? Emerald : Faded);
                ButtonAt(row,"Place",Word("배치","Place"),ZooIcon.Move,225,0,151,60,Emerald,Color.white,()=>
                {
                    if(!storageShade || (service!=null ? !herd.Data.storedKiosks.Contains(service) : !Stored(product))) return;
                    if(!CanPlace(product)) { CloseStorage(); Notify(Word("배치할 수 있는 길을 먼저 만들어 주세요","Make room along a path first")); return; }
                    CloseStorage();
                    if(service!=null) StartShop(service);
                    else PlaceProduct(product,ShopReturn.Place,copy);
                },21);
            }
            foreach(var item in Catalogue)
            {
                if(item.Hunt!=null || item.Special || item.Feed!=null) continue;
                if(!item.Land && !item.Prop && !item.Facility.HasValue)
                    foreach(var service in herd.Data.storedKiosks)
                        if(service.kind==item.Kiosk) AddRow(item,1,null,service);
                if(!Stored(item)) continue;
                if(!item.Prop) AddRow(item,item.Land ? PlotStock(item) : 1,null);
                else
                {
                    var held=herd.Data.decorations.Where(d=>d.sku==item.Sku && !d.installed);
                    foreach(var group in held.GroupBy(d=>d.rewarded).OrderByDescending(g=>g.Key))
                        AddRow(item,group.Count(),group.First());
                }
            }
            list.content.sizeDelta=new Vector2(664,Mathf.Max(468,index*116));
            if(index==0)
            {
                Glyph(viewport,ZooIcon.Storage,0,83,90,Emerald);
                Copy(viewport,Word("보관 중인 상품이 없어요","Storage is empty"),0,-7,600,48,26,Ink,TextAnchor.MiddleCenter);
                Copy(viewport,Word("구매하거나 회수한 시설과 장식을 여기서 배치할 수 있어요","Place purchased or returned facilities and decorations here"),0,-54,620,38,18,Faded,TextAnchor.MiddleCenter);
            }
        }
    }
}
